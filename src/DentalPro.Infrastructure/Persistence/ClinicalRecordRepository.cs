using DentalPro.Application.ClinicalRecords;
using DentalPro.Domain.Patients;
using DentalPro.Domain.Treatments;
using DentalPro.Infrastructure.Identity;
using DentalPro.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace DentalPro.Infrastructure.Persistence;

public sealed class ClinicalRecordRepository(DentalProDbContext dbContext) : IClinicalRecordRepository
{
    private readonly Dictionary<Guid, LockedOdontogram> _lockedOdontograms = [];

    public async Task<MedicalRecord?> GetForUpdateAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        var transaction = dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException("GetForUpdateAsync requires an active database transaction.");

        var odontogramId = await dbContext.Odontograms.AsNoTracking()
            .Where(item => item.MedicalRecord.PatientId == patientId)
            .Select(item => item.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (odontogramId == Guid.Empty) return null;

        if (_lockedOdontograms.TryGetValue(odontogramId, out var cached) &&
            ReferenceEquals(cached.Transaction, transaction))
            return cached.MedicalRecord;

        // The lock query is deliberately NoTracking. After it waits, the following
        // graph query runs as a new READ COMMITTED statement and sees the committed state.
        OdontogramRow? lockedRow;
        try
        {
            lockedRow = await dbContext.Odontograms
                .FromSqlInterpolated($"SELECT * FROM \"Odontograms\" WHERE \"Id\" = {odontogramId} FOR UPDATE")
                .AsNoTracking()
                .SingleOrDefaultAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState is PostgresErrorCodes.DeadlockDetected
            or PostgresErrorCodes.SerializationFailure)
        {
            throw new ClinicalOdontogramConcurrencyException();
        }
        if (lockedRow is null)
        {
            _lockedOdontograms.Remove(odontogramId);
            return null;
        }

        DetachUnchangedOdontogramRows(odontogramId);
        var row = await dbContext.MedicalRecords
            .AsNoTrackingWithIdentityResolution()
            .Include(x => x.Odontogram)
                .ThenInclude(x => x.Conditions)
                    .ThenInclude(x => x.StatusHistory)
            .SingleOrDefaultAsync(x => x.Id == lockedRow.MedicalRecordId && x.PatientId == patientId,
                cancellationToken);
        if (row is null) return null;

        var medicalRecord = MedicalRecord.Rehydrate(row.Id, row.PatientId, row.MedicalRecordNumber, row.StartedAt,
            row.LastClinicalActivityAt, row.CreatedAt, row.UpdatedAt,
            Odontogram.Rehydrate(row.Odontogram.Id, row.Odontogram.MedicalRecordId,
                row.Odontogram.CreatedAt, row.Odontogram.UpdatedAt,
                row.Odontogram.Conditions.Select(MapDentalCondition).ToArray()));
        _lockedOdontograms[odontogramId] = new LockedOdontogram(medicalRecord, transaction);
        return medicalRecord;
    }

    public async Task<ClinicalRecordDetails?> GetAsync(Guid patientId, CancellationToken cancellationToken = default)
    {
        var record = await dbContext.MedicalRecords.AsNoTracking()
            .Where(x => x.PatientId == patientId)
            .Select(x => new { x.Id, x.PatientId, PatientFirstName = x.Patient.FirstName,
                PatientLastName = x.Patient.LastName, x.MedicalRecordNumber, x.StartedAt, x.LastClinicalActivityAt })
            .SingleOrDefaultAsync(cancellationToken);
        if (record is null) return null;

        var entries = await dbContext.ClinicalEntries.AsNoTracking().AsSplitQuery()
            .Where(x => x.MedicalRecordId == record.Id)
            .Include(x => x.Treatments).ThenInclude(x => x.Treatment).ThenInclude(x => x.Teeth)
            .Include(x => x.Versions).ThenInclude(x => x.Treatments).ThenInclude(x => x.Treatment).ThenInclude(x => x.Teeth)
            .OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.Id)
            .ToListAsync(cancellationToken);

        var odontogram = await dbContext.Odontograms.AsNoTrackingWithIdentityResolution().AsSplitQuery()
            .Where(item => item.MedicalRecordId == record.Id)
            .Include(item => item.Conditions)
                .ThenInclude(condition => condition.StatusHistory)
            .SingleOrDefaultAsync(cancellationToken);
        var conditionHistory = (odontogram?.Conditions ?? [])
            .SelectMany(condition => condition.StatusHistory)
            .OrderByDescending(history => history.ChangedAt)
            .ThenByDescending(history => history.Id)
            .ToArray();

        var peopleIds = entries.Select(x => x.DentistId)
            .Concat(entries.SelectMany(x => x.Treatments.Select(t => t.Treatment.DentistId)))
            .Concat(entries.SelectMany(x => x.Versions.Select(v => v.CreatedBy)))
            .Concat(conditionHistory.Select(history => history.ChangedByUserId))
            .Distinct().ToArray();
        var people = await dbContext.Users.AsNoTracking().Where(x => peopleIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => new AppointmentName(x.FirstName, x.LastName), cancellationToken);

        var odontogramDetails = odontogram is null ? null : new ClinicalOdontogramDetails(odontogram.Id,
            odontogram.Conditions.OrderBy(condition => condition.ToothNumber)
                .ThenBy(condition => condition.Surface).ThenBy(condition => condition.Id)
                .Select(condition => new ClinicalDentalConditionDetails(condition.Id, condition.ToothNumber,
                    condition.Code, condition.Surface, condition.Notes, condition.Status, condition.CreatedAt,
                    condition.OriginClinicalEntryId, condition.ResolvedAt, condition.ResolvedClinicalEntryId))
                .ToArray(),
            conditionHistory.Select(history => new ClinicalDentalConditionHistoryDetails(history.Id,
                history.DentalConditionId, history.DentalCondition.ToothNumber, history.DentalCondition.Code,
                history.DentalCondition.Surface, history.PreviousStatus, history.NewStatus, history.ChangedAt,
                history.ClinicalEntryId, history.ChangedByUserId,
                Name(history.ChangedByUserId).FirstName, Name(history.ChangedByUserId).LastName)).ToArray());

        return new ClinicalRecordDetails(record.Id, record.PatientId, record.PatientFirstName, record.PatientLastName,
            record.MedicalRecordNumber,
            record.StartedAt, record.LastClinicalActivityAt,
            entries.Select(entry => new ClinicalEntryDetails(entry.Id, entry.Type, entry.DentistId,
                Name(entry.DentistId).FirstName, Name(entry.DentistId).LastName, entry.AppointmentId,
                entry.OccurredAt, entry.Diagnosis, entry.Notes,
                entry.Versions.OrderBy(v => v.VersionNumber).Select(version => new ClinicalEntryVersionDetails(
                    version.VersionNumber, version.DentistId, version.AppointmentId, version.Type,
                    version.OccurredAt, version.Diagnosis, version.Notes,
                    version.Treatments.Select(link => link.TreatmentId).ToArray(), version.CreatedAt,
                    version.CreatedBy, Name(version.CreatedBy).FirstName, Name(version.CreatedBy).LastName,
                    version.ChangeReason)).ToArray(),
                entry.Treatments.Select(link => MapTreatment(link.Treatment)).ToArray())).ToArray(),
            odontogramDetails);

        AppointmentName Name(Guid id) => people.TryGetValue(id, out var name) ? name : new AppointmentName("", "");
        ClinicalTreatmentDetails MapTreatment(TreatmentRow row) =>
            new(row.Id, row.DentistId, Name(row.DentistId).FirstName, Name(row.DentistId).LastName,
                row.Type.ToString(), row.OccurredAt, row.Description, row.Priority.ToString(), row.Status.ToString(),
                row.Cost, row.Teeth.OrderBy(x => x.ToothNumber).Select(x => new ClinicalTreatmentToothDetails(
                    x.ToothNumber, x.Status.ToString(), x.CompletedAt, x.Notes, x.ResultingToothState)).ToArray());
    }

    public async Task<bool> HasPatientScopeAsync(Guid patientId, Guid dentistId, CancellationToken cancellationToken = default)
    {
        var recordId = await dbContext.MedicalRecords.AsNoTracking()
            .Where(x => x.PatientId == patientId).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(cancellationToken);
        if (recordId is null) return false;
        var hasAppointment = await dbContext.Appointments.AsNoTracking()
            .AnyAsync(x => x.PatientId == patientId && x.DentistId == dentistId, cancellationToken);
        return hasAppointment || await dbContext.ClinicalEntries.AsNoTracking()
            .AnyAsync(x => x.MedicalRecordId == recordId && x.DentistId == dentistId, cancellationToken);
    }

    public Task<bool> AppointmentIsConfirmedForAsync(Guid appointmentId, Guid patientId, Guid dentistId,
        CancellationToken cancellationToken = default) => dbContext.Appointments.AsNoTracking()
        .AnyAsync(x => x.Id == appointmentId && x.PatientId == patientId && x.DentistId == dentistId &&
            x.Status == DentalPro.Domain.Appointments.AppointmentStatus.Confirmed, cancellationToken);

    public Task UpdateMedicalRecordAsync(MedicalRecord medicalRecord, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(medicalRecord);
        cancellationToken.ThrowIfCancellationRequested();
        var locked = GetLockedOdontogram(medicalRecord.Odontogram);
        if (!ReferenceEquals(locked.MedicalRecord, medicalRecord))
            throw new InvalidOperationException("The medical record must be loaded under its odontogram lock in the current unit of work.");

        DetachUnchangedMedicalRecordRow(medicalRecord.Id);
        var row = new MedicalRecordRow
        {
            Id = medicalRecord.Id,
            LastClinicalActivityAt = medicalRecord.LastClinicalActivityAt,
            UpdatedAt = medicalRecord.UpdatedAt
        };
        dbContext.Attach(row);
        var entry = dbContext.Entry(row);
        entry.Property(item => item.LastClinicalActivityAt).IsModified = true;
        entry.Property(item => item.UpdatedAt).IsModified = true;
        return Task.CompletedTask;
    }

    public async Task SaveOdontogramAsync(Odontogram odontogram, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(odontogram);
        var locked = GetLockedOdontogram(odontogram);
        if (!ReferenceEquals(locked.MedicalRecord.Odontogram, odontogram))
            throw new InvalidOperationException("The odontogram must be loaded and locked by this repository in the current unit of work.");

        var row = await dbContext.Odontograms
            .AsNoTrackingWithIdentityResolution()
            .Include(item => item.Conditions)
                .ThenInclude(condition => condition.StatusHistory)
            .SingleOrDefaultAsync(item => item.Id == odontogram.Id, cancellationToken)
            ?? throw new InvalidOperationException("The odontogram does not exist in the current persistence context.");
        if (row.MedicalRecordId != odontogram.MedicalRecordId)
            throw new InvalidOperationException("The odontogram medical record cannot be changed.");

        var incoming = odontogram.Conditions.ToDictionary(condition => condition.Id);
        var persisted = row.Conditions.ToDictionary(condition => condition.Id);
        if (persisted.Keys.Except(incoming.Keys).Any())
            throw new InvalidOperationException("Persisted dental conditions cannot be removed.");

        DetachUnchangedOdontogramRows(odontogram.Id);
        foreach (var condition in odontogram.Conditions)
        {
            if (persisted.TryGetValue(condition.Id, out var existing))
            {
                EnsureConditionIdentityMatches(existing, condition);
                EnsureConditionTransitionMatchesHistory(existing, condition);
                var newHistory = GetNewHistoryRows(existing, condition);
                if (existing.Status != condition.Status)
                {
                    var update = new DentalConditionRow
                    {
                        Id = existing.Id,
                        OdontogramId = odontogram.Id
                    };
                    dbContext.Attach(update);
                    var entry = dbContext.Entry(update);
                    entry.Property(item => item.Status).CurrentValue = condition.Status;
                    entry.Property(item => item.Status).IsModified = true;
                    entry.Property(item => item.ResolvedClinicalEntryId).CurrentValue = condition.ResolvedClinicalEntryId;
                    entry.Property(item => item.ResolvedClinicalEntryId).IsModified = true;
                    entry.Property(item => item.ResolvedAt).CurrentValue = condition.ResolvedAt;
                    entry.Property(item => item.ResolvedAt).IsModified = true;
                }
                dbContext.DentalConditionStatusHistory.AddRange(newHistory);
            }
            else
            {
                dbContext.DentalConditions.Add(MapDentalConditionRow(condition));
            }
        }

        var odontogramUpdate = new OdontogramRow { Id = odontogram.Id };
        dbContext.Attach(odontogramUpdate);
        var odontogramEntry = dbContext.Entry(odontogramUpdate);
        odontogramEntry.Property(item => item.UpdatedAt).CurrentValue = odontogram.UpdatedAt;
        odontogramEntry.Property(item => item.UpdatedAt).IsModified = true;
    }

    public Task AddEntryAsync(ClinicalEntry entry, ClinicalEntryVersion initialVersion,
        IReadOnlyList<Treatment> treatments, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(initialVersion);
        ArgumentNullException.ThrowIfNull(treatments);
        cancellationToken.ThrowIfCancellationRequested();
        var treatmentRows = treatments.Select(MapTreatment).ToArray();
        var entryRow = new ClinicalEntryRow
        {
            Id = entry.Id, MedicalRecordId = entry.MedicalRecordId, DentistId = entry.DentistId,
            AppointmentId = entry.AppointmentId, Type = entry.Type, OccurredAt = entry.OccurredAt,
            Diagnosis = entry.Diagnosis, Notes = entry.Notes, CreatedAt = entry.CreatedAt,
            UpdatedAt = entry.UpdatedAt,
            Treatments = treatmentRows.Select(x => new ClinicalEntryTreatmentRow { ClinicalEntryId = entry.Id, Treatment = x }).ToList(),
            Versions = [new ClinicalEntryVersionRow
            {
                Id = initialVersion.Id, ClinicalEntryId = entry.Id, VersionNumber = initialVersion.VersionNumber,
                MedicalRecordId = initialVersion.MedicalRecordId, DentistId = initialVersion.DentistId,
                AppointmentId = initialVersion.AppointmentId, Type = initialVersion.Type,
                OccurredAt = initialVersion.OccurredAt, Diagnosis = initialVersion.Diagnosis,
                Notes = initialVersion.Notes, CreatedAt = initialVersion.CreatedAt,
                CreatedBy = initialVersion.CreatedBy, ChangeReason = initialVersion.ChangeReason,
                Treatments = initialVersion.TreatmentIds.Select(id => new ClinicalEntryVersionTreatmentRow
                { ClinicalEntryVersionId = initialVersion.Id, Treatment = treatmentRows.Single(x => x.Id == id) }).ToList()
            }]
        };
        dbContext.ClinicalEntries.Add(entryRow);
        return Task.CompletedTask;
    }

    private static TreatmentRow MapTreatment(Treatment treatment) => new()
    {
        Id = treatment.Id, MedicalRecordId = treatment.MedicalRecordId, DentistId = treatment.DentistId,
        Type = treatment.TreatmentType, OccurredAt = treatment.OccurredAt, RecordedAt = treatment.RecordedAt,
        Description = treatment.Description, Priority = treatment.Priority, Status = treatment.Status,
        IsFinalized = treatment.IsFinalized, FinalizedAt = treatment.FinalizedAt, Cost = treatment.Cost,
        CreatedAt = treatment.CreatedAt, UpdatedAt = treatment.UpdatedAt,
        Teeth = treatment.Teeth.Select(tooth => new TreatmentToothRow
        {
            ToothNumber = tooth.ToothNumber.Value, Status = tooth.Status, CompletedAt = tooth.CompletedAt,
            Notes = tooth.Notes, ResultingToothState = tooth.ResultingToothState
        }).ToList()
    };

    private static DentalCondition MapDentalCondition(DentalConditionRow row) => DentalCondition.Rehydrate(
        row.Id, row.OdontogramId, row.Code, ToothNumber.Create(row.ToothNumber), row.Surface, row.Notes,
        row.Status, row.OriginClinicalEntryId, row.ResolvedClinicalEntryId, row.CreatedAt, row.ResolvedAt,
        row.StatusHistory.Select(MapDentalConditionHistory).ToArray());

    private static DentalConditionStatusHistory MapDentalConditionHistory(DentalConditionStatusHistoryRow row) =>
        DentalConditionStatusHistory.Rehydrate(row.Id, row.DentalConditionId, row.PreviousStatus,
            row.NewStatus, row.ChangedAt, row.ClinicalEntryId, row.ChangedByUserId);

    private static DentalConditionRow MapDentalConditionRow(DentalCondition condition) => new()
    {
        Id = condition.Id,
        OdontogramId = condition.OdontogramId,
        ToothNumber = condition.ToothNumber.Value,
        Surface = condition.Surface,
        Code = condition.Code,
        Notes = condition.Notes,
        Status = condition.Status,
        OriginClinicalEntryId = condition.OriginClinicalEntryId,
        ResolvedClinicalEntryId = condition.ResolvedClinicalEntryId,
        CreatedAt = condition.CreatedAt,
        ResolvedAt = condition.ResolvedAt,
        StatusHistory = condition.StatusHistory.Select(MapDentalConditionHistoryRow).ToList()
    };

    private static DentalConditionStatusHistoryRow MapDentalConditionHistoryRow(DentalConditionStatusHistory history) => new()
    {
        Id = history.Id,
        DentalConditionId = history.DentalConditionId,
        PreviousStatus = history.PreviousStatus,
        NewStatus = history.NewStatus,
        ChangedAt = history.ChangedAt,
        ClinicalEntryId = history.ClinicalEntryId,
        ChangedByUserId = history.ChangedByUserId
    };

    private static void EnsureConditionIdentityMatches(DentalConditionRow row, DentalCondition condition)
    {
        if (row.OdontogramId != condition.OdontogramId || row.ToothNumber != condition.ToothNumber.Value ||
            row.Surface != condition.Surface || row.Code != condition.Code || row.Notes != condition.Notes ||
            row.OriginClinicalEntryId != condition.OriginClinicalEntryId || row.CreatedAt != condition.CreatedAt)
            throw new InvalidOperationException("Dental condition identity and origin fields cannot be changed.");
    }

    private static IReadOnlyList<DentalConditionStatusHistoryRow> GetNewHistoryRows(
        DentalConditionRow row, DentalCondition condition)
    {
        var persisted = row.StatusHistory.ToDictionary(history => history.Id);
        var incoming = condition.StatusHistory.ToDictionary(history => history.Id);
        if (persisted.Keys.Except(incoming.Keys).Any())
            throw new InvalidOperationException("Dental condition status history cannot be removed.");

        var additions = new List<DentalConditionStatusHistoryRow>();
        foreach (var history in condition.StatusHistory)
        {
            if (persisted.TryGetValue(history.Id, out var existing))
            {
                if (existing.DentalConditionId != history.DentalConditionId ||
                    existing.PreviousStatus != history.PreviousStatus || existing.NewStatus != history.NewStatus ||
                    existing.ChangedAt != history.ChangedAt || existing.ClinicalEntryId != history.ClinicalEntryId ||
                    existing.ChangedByUserId != history.ChangedByUserId)
                    throw new InvalidOperationException("Persisted dental condition history cannot be changed.");
            }
            else
            {
                additions.Add(MapDentalConditionHistoryRow(history));
            }
        }
        return additions;
    }

    private static void EnsureConditionTransitionMatchesHistory(
        DentalConditionRow persisted, DentalCondition incoming)
    {
        if (persisted.Status == incoming.Status) return;
        if (persisted.Status != DentalConditionStatus.Active || incoming.Status != DentalConditionStatus.Resolved)
            throw new InvalidOperationException("A persisted dental condition cannot be reactivated or otherwise transition to this status.");

        var latest = incoming.StatusHistory.OrderBy(history => history.ChangedAt).LastOrDefault();
        if (latest is null || latest.PreviousStatus != DentalConditionStatus.Active ||
            latest.NewStatus != DentalConditionStatus.Resolved ||
            latest.ClinicalEntryId != incoming.ResolvedClinicalEntryId ||
            latest.ChangedAt != incoming.ResolvedAt)
            throw new InvalidOperationException("A dental condition status transition requires its matching history event.");
    }

    private LockedOdontogram GetLockedOdontogram(Odontogram odontogram)
    {
        var transaction = dbContext.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Odontogram persistence requires an active database transaction.");
        if (!_lockedOdontograms.TryGetValue(odontogram.Id, out var locked) ||
            !ReferenceEquals(locked.Transaction, transaction))
            throw new InvalidOperationException("The odontogram must be locked and loaded in the current transaction before it can be changed.");
        return locked;
    }

    private void DetachUnchangedOdontogramRows(Guid odontogramId)
    {
        var conditionIds = dbContext.ChangeTracker.Entries<DentalConditionRow>()
            .Where(entry => entry.Entity.OdontogramId == odontogramId)
            .Select(entry => entry.Entity.Id)
            .ToHashSet();
        var entries = dbContext.ChangeTracker.Entries()
            .Where(entry => entry.Entity switch
            {
                OdontogramRow row => row.Id == odontogramId,
                DentalConditionRow row => row.OdontogramId == odontogramId,
                DentalConditionStatusHistoryRow row => conditionIds.Contains(row.DentalConditionId),
                _ => false
            })
            .ToArray();

        if (entries.Any(entry => entry.State != EntityState.Unchanged))
            throw new InvalidOperationException("Tracked odontogram rows have pending changes; reload and lock the aggregate before saving.");
        foreach (var entry in entries) entry.State = EntityState.Detached;
    }

    private void DetachUnchangedMedicalRecordRow(Guid medicalRecordId)
    {
        var entry = dbContext.ChangeTracker.Entries<MedicalRecordRow>()
            .SingleOrDefault(item => item.Entity.Id == medicalRecordId);
        if (entry is null) return;
        if (entry.State != EntityState.Unchanged)
            throw new InvalidOperationException("The medical record row has pending changes outside this repository operation.");
        entry.State = EntityState.Detached;
    }

    private sealed record LockedOdontogram(MedicalRecord MedicalRecord, IDbContextTransaction Transaction);

    private sealed record AppointmentName(string FirstName, string LastName);
}
