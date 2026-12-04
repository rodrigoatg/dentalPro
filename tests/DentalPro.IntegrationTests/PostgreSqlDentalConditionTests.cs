using DentalPro.Application.AccessControl;
using DentalPro.Application.Appointments;
using DentalPro.Application.ClinicalRecords;
using DentalPro.Domain.Appointments;
using DentalPro.Domain.Patients;
using DentalPro.Domain.Treatments;
using DentalPro.Infrastructure.Identity;
using DentalPro.Infrastructure.Persistence;
using DentalPro.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace DentalPro.IntegrationTests;

[Collection("Appointment PostgreSQL")]
public sealed class PostgreSqlDentalConditionTests
{
    private static readonly DateTimeOffset Now = new(2042, 5, 10, 9, 0, 0, TimeSpan.Zero);

    [PostgreSqlAppointmentFact]
    public async Task Repository_RoundTripsConditionHistoryAndOnlyAppendsResolution()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        var repository = new ClinicalRecordRepository(context);
        await using (var transaction = await context.Database.BeginTransactionAsync())
        {
        var record = await repository.GetForUpdateAsync(ids.PatientId);

        Assert.NotNull(record);
        var odontogram = record.Odontogram;
        var condition = Assert.Single(odontogram.ActiveConditions);
        Assert.Equal(DentalConditionCode.Caries, condition.Code);
        Assert.Equal(DentalSurface.Mesial, condition.Surface);
        Assert.Single(condition.StatusHistory);
        var result = odontogram.RecordClinicalChanges([], [condition.Id], ids.ResolutionEntryId,
            ids.ActorId, Now.AddDays(1));
        Assert.Single(result.ResolvedConditions);

        await repository.SaveOdontogramAsync(odontogram);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        }
        context.ChangeTracker.Clear();

        await using var verifyTransaction = await context.Database.BeginTransactionAsync();
        var restored = await new ClinicalRecordRepository(context).GetForUpdateAsync(ids.PatientId);
        Assert.NotNull(restored);
        var resolved = Assert.Single(restored.Odontogram.Conditions);
        Assert.Equal(DentalConditionStatus.Resolved, resolved.Status);
        Assert.Equal(ids.ResolutionEntryId, resolved.ResolvedClinicalEntryId);
        Assert.Equal(Now.AddDays(1), resolved.ResolvedAt);
        Assert.Equal(2, resolved.StatusHistory.Count);
        Assert.Equal(DentalConditionStatus.Active, resolved.StatusHistory[1].PreviousStatus);
        Assert.Equal(DentalConditionStatus.Resolved, resolved.StatusHistory[1].NewStatus);
        Assert.Equal(ids.ResolutionEntryId, resolved.StatusHistory[1].ClinicalEntryId);
        Assert.Equal(ids.ActorId, resolved.StatusHistory[1].ChangedByUserId);
        await verifyTransaction.CommitAsync();
    }

    [PostgreSqlAppointmentFact]
    public async Task Repository_ReadModelIncludesOdontogramConditionsAndChronologicalHistory()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        await using (var transaction = await context.Database.BeginTransactionAsync())
        {
            var repository = new ClinicalRecordRepository(context);
            var record = await repository.GetForUpdateAsync(ids.PatientId);
            Assert.NotNull(record);
            record.Odontogram.RecordClinicalChanges([], [ids.ConditionId], ids.ResolutionEntryId,
                ids.ActorId, Now.AddDays(1));
            await repository.SaveOdontogramAsync(record.Odontogram);
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        context.ChangeTracker.Clear();

        var details = await new ClinicalRecordRepository(context).GetAsync(ids.PatientId);

        Assert.NotNull(details?.Odontogram);
        var condition = Assert.Single(details.Odontogram.Conditions);
        Assert.Equal(DentalConditionStatus.Resolved, condition.Status);
        Assert.Equal(ids.ResolutionEntryId, condition.ResolvedClinicalEntryId);
        Assert.Equal(2, details.Odontogram.History.Count);
        Assert.Equal(DentalConditionStatus.Resolved, details.Odontogram.History[0].NewStatus);
        Assert.Equal(DentalConditionStatus.Active, details.Odontogram.History[1].NewStatus);
        Assert.Equal("Condition", details.Odontogram.History[0].ChangedByFirstName);
        Assert.Equal("Test", details.Odontogram.History[0].ChangedByLastName);
    }

    [PostgreSqlAppointmentFact]
    public async Task CreateClinicalEntry_PersistsConditionAndHistoryWithTheCreatedEntryAtomically()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        context.ChangeTracker.Clear();
        var useCase = CreateClinicalEntryUseCase(context, new ClinicalRecordRepository(context));

        var entryId = await useCase.ExecuteAsync(ids.ActorId, new CreateClinicalEntryCommand(ids.PatientId, null,
            ClinicalEntryType.Consultation, Now.AddDays(2), null, "Odontogram update", [],
            [new(DentalConditionCode.Fracture, 27, DentalSurface.Distal, "clinical note")]));

        context.ChangeTracker.Clear();
        var condition = await context.DentalConditions.AsNoTracking()
            .SingleAsync(item => item.OriginClinicalEntryId == entryId);
        var history = await context.DentalConditionStatusHistory.AsNoTracking()
            .SingleAsync(item => item.DentalConditionId == condition.Id);
        Assert.Equal(entryId, history.ClinicalEntryId);
        Assert.Equal(ids.ActorId, history.ChangedByUserId);
        Assert.Equal(1, await context.ClinicalEntries.CountAsync(item => item.Id == entryId));
    }

    [PostgreSqlAppointmentFact]
    public async Task CreateClinicalEntry_RollsBackEntryWhenOdontogramPersistenceFails()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        context.ChangeTracker.Clear();
        var entryCountBefore = await context.ClinicalEntries.CountAsync(item => item.MedicalRecordId == ids.RecordId);
        var conditionCountBefore = await context.DentalConditions.CountAsync(item => item.OdontogramId == ids.OdontogramId);
        var failingRepository = new FailingOdontogramSaveRepository(new ClinicalRecordRepository(context));
        var useCase = CreateClinicalEntryUseCase(context, failingRepository);

        await Assert.ThrowsAsync<InvalidOperationException>(() => useCase.ExecuteAsync(ids.ActorId,
            new CreateClinicalEntryCommand(ids.PatientId, null, ClinicalEntryType.Consultation,
                Now.AddDays(2), null, "Must roll back", [],
                [new(DentalConditionCode.Fracture, 27, DentalSurface.Distal)])));

        Assert.NotEqual(Guid.Empty, failingRepository.StagedEntryId);
        Assert.Equal(entryCountBefore, await context.ClinicalEntries.AsNoTracking()
            .CountAsync(item => item.MedicalRecordId == ids.RecordId));
        Assert.Equal(conditionCountBefore, await context.DentalConditions.AsNoTracking()
            .CountAsync(item => item.OdontogramId == ids.OdontogramId));
    }

    [PostgreSqlAppointmentFact]
    public async Task Lock_WaitsForTheSameOdontogramAndReloadsTheCommittedAggregate()
    {
        await using var seedContext = await CreateContextAsync();
        var ids = await SeedAsync(seedContext);
        await using var firstContext = await CreateContextAsync();
        await using var secondContext = await CreateContextAsync();
        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync();
        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync();
        var firstRepository = new ClinicalRecordRepository(firstContext);
        var secondRepository = new ClinicalRecordRepository(secondContext);

        var firstRecord = await firstRepository.GetForUpdateAsync(ids.PatientId);
        Assert.NotNull(firstRecord);
        firstRecord.Odontogram.RecordClinicalChanges([], [ids.ConditionId], ids.ResolutionEntryId,
            ids.ActorId, Now.AddDays(1));
        await firstRepository.SaveOdontogramAsync(firstRecord.Odontogram);
        await firstContext.SaveChangesAsync();

        var secondBackendPid = await GetBackendPidAsync(secondContext);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRead = Task.Run(async () =>
        {
            started.SetResult();
            return await secondRepository.GetForUpdateAsync(ids.PatientId);
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await WaitUntilBlockedByAnotherTransactionAsync(firstContext, secondBackendPid);
        Assert.False(secondRead.IsCompleted);

        await firstTransaction.CommitAsync();
        var refreshed = await secondRead.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(refreshed);
        var resolved = Assert.Single(refreshed.Odontogram.Conditions);
        Assert.Equal(DentalConditionStatus.Resolved, resolved.Status);
        Assert.Equal(2, resolved.StatusHistory.Count);
        await secondTransaction.CommitAsync();
    }

    [PostgreSqlAppointmentFact]
    public async Task LockingDifferentOdontogramsDoesNotBlock()
    {
        await using var seedContext = await CreateContextAsync();
        var firstIds = await SeedAsync(seedContext);
        var secondIds = await SeedAsync(seedContext);
        await using var firstContext = await CreateContextAsync();
        await using var secondContext = await CreateContextAsync();
        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync();
        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync();

        var first = await new ClinicalRecordRepository(firstContext).GetForUpdateAsync(firstIds.PatientId);
        Assert.NotNull(first);
        var secondRead = new ClinicalRecordRepository(secondContext).GetForUpdateAsync(secondIds.PatientId);
        var second = await secondRead.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(second);
        Assert.NotEqual(first.Odontogram.Id, second.Odontogram.Id);
        await secondTransaction.CommitAsync();
        await firstTransaction.CommitAsync();
    }

    [PostgreSqlAppointmentFact]
    public async Task ConcurrentGeneralAndLocalizedChangesCannotLeaveBothScopesActive()
    {
        await using var seedContext = await CreateContextAsync();
        var ids = await SeedAsync(seedContext);
        await using var firstContext = await CreateContextAsync();
        await using var secondContext = await CreateContextAsync();
        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync();
        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync();
        var firstRepository = new ClinicalRecordRepository(firstContext);
        var secondRepository = new ClinicalRecordRepository(secondContext);

        var first = await firstRepository.GetForUpdateAsync(ids.PatientId);
        Assert.NotNull(first);
        first.Odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Crown, ToothNumber.Create(16))], [ids.ConditionId],
            ids.ResolutionEntryId, ids.ActorId, Now.AddDays(1));
        await firstRepository.SaveOdontogramAsync(first.Odontogram);
        await firstContext.SaveChangesAsync();

        var secondBackendPid = await GetBackendPidAsync(secondContext);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRead = Task.Run(async () =>
        {
            started.SetResult();
            return await secondRepository.GetForUpdateAsync(ids.PatientId);
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await WaitUntilBlockedByAnotherTransactionAsync(firstContext, secondBackendPid);
        await firstTransaction.CommitAsync();

        var second = await secondRead.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(second);
        var activeGeneral = Assert.Single(second.Odontogram.ActiveConditions);
        Assert.Null(activeGeneral.Surface);
        Assert.Equal(DentalConditionCode.Crown, activeGeneral.Code);
        Assert.Throws<InvalidOperationException>(() => second.Odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Distal)], [],
            ids.ResolutionEntryId, ids.ActorId, Now.AddDays(2)));
        await secondTransaction.CommitAsync();
    }

    [PostgreSqlAppointmentFact]
    public async Task ConcurrentDifferentSurfacesOnOneOdontogramBothComplete()
    {
        await using var seedContext = await CreateContextAsync();
        var ids = await SeedAsync(seedContext);
        await using var firstContext = await CreateContextAsync();
        await using var secondContext = await CreateContextAsync();
        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync();
        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync();
        var firstRepository = new ClinicalRecordRepository(firstContext);
        var secondRepository = new ClinicalRecordRepository(secondContext);

        var first = await firstRepository.GetForUpdateAsync(ids.PatientId);
        Assert.NotNull(first);
        first.Odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Distal)], [],
            ids.ResolutionEntryId, ids.ActorId, Now.AddDays(1));
        await firstRepository.SaveOdontogramAsync(first.Odontogram);
        await firstContext.SaveChangesAsync();

        var secondBackendPid = await GetBackendPidAsync(secondContext);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRead = Task.Run(async () =>
        {
            started.SetResult();
            return await secondRepository.GetForUpdateAsync(ids.PatientId);
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await WaitUntilBlockedByAnotherTransactionAsync(firstContext, secondBackendPid);
        await firstTransaction.CommitAsync();

        var second = await secondRead.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(second);
        second.Odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Vestibular)], [],
            ids.ResolutionEntryId, ids.ActorId, Now.AddDays(2));
        await secondRepository.SaveOdontogramAsync(second.Odontogram);
        await secondContext.SaveChangesAsync();
        await secondTransaction.CommitAsync();

        Assert.Equal(3, await seedContext.DentalConditions.CountAsync(item =>
            item.OdontogramId == ids.OdontogramId && item.Status == DentalConditionStatus.Active));
    }

    [PostgreSqlAppointmentFact]
    public async Task FailedUnitOfWorkRollsBackChangesAndReleasesTheOdontogramLock()
    {
        await using var seedContext = await CreateContextAsync();
        var ids = await SeedAsync(seedContext);
        await using var firstContext = await CreateContextAsync();
        await using var secondContext = await CreateContextAsync();
        await using var secondTransaction = await secondContext.Database.BeginTransactionAsync();
        var firstRepository = new ClinicalRecordRepository(firstContext);
        var firstSaved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failFirstOperation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unitOfWork = new AppointmentUnitOfWork(firstContext, NullLogger<AppointmentUnitOfWork>.Instance);
        var firstOperation = unitOfWork.ExecuteAsync<Guid>(async cancellationToken =>
        {
            var first = await firstRepository.GetForUpdateAsync(ids.PatientId, cancellationToken);
            Assert.NotNull(first);
            first.Odontogram.RecordClinicalChanges(
                [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Distal)], [],
                ids.ResolutionEntryId, ids.ActorId, Now.AddDays(1));
            await firstRepository.SaveOdontogramAsync(first.Odontogram, cancellationToken);
            await firstContext.SaveChangesAsync(cancellationToken);
            firstSaved.SetResult();
            await failFirstOperation.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            throw new InvalidOperationException("Simulated clinical operation failure.");
        });

        try
        {
            await firstSaved.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var secondRepository = new ClinicalRecordRepository(secondContext);
            var secondBackendPid = await GetBackendPidAsync(secondContext);
            var secondRead = Task.Run(() => secondRepository.GetForUpdateAsync(ids.PatientId));
            await WaitUntilBlockedByAnotherTransactionAsync(firstContext, secondBackendPid);
            failFirstOperation.SetResult();
            await Assert.ThrowsAsync<InvalidOperationException>(() => firstOperation);

            var second = await secondRead.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.NotNull(second);
            Assert.Single(second.Odontogram.ActiveConditions);
            second.Odontogram.RecordClinicalChanges(
                [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Distal)], [],
                ids.ResolutionEntryId, ids.ActorId, Now.AddDays(2));
            await secondRepository.SaveOdontogramAsync(second.Odontogram);
            await secondContext.SaveChangesAsync();
            await secondTransaction.CommitAsync();
        }
        finally
        {
            failFirstOperation.TrySetResult();
            if (!firstOperation.IsCompleted)
            {
                try { await firstOperation; }
                catch (InvalidOperationException) { }
            }
        }

        Assert.Equal(2, await seedContext.DentalConditions.CountAsync(item =>
            item.OdontogramId == ids.OdontogramId && item.Status == DentalConditionStatus.Active));
        Assert.Equal(1, await seedContext.DentalConditions.CountAsync(item =>
            item.OdontogramId == ids.OdontogramId && item.Surface == DentalSurface.Distal &&
            item.Status == DentalConditionStatus.Active));
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsUpdatesAndDeletesOfDentalConditionHistory()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        var initialHistoryId = ids.HistoryId;
        var changed = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"DentalConditionStatusHistory\" SET \"ChangedAt\" = {Now.AddMinutes(1)} WHERE \"Id\" = {initialHistoryId}"));
        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, changed.SqlState);

        await using var deleteContext = await CreateContextAsync();
        var deleted = await Assert.ThrowsAsync<PostgresException>(() => deleteContext.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM \"DentalConditionStatusHistory\" WHERE \"Id\" = {initialHistoryId}"));
        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, deleted.SqlState);
        await using var truncateContext = await CreateContextAsync();
        var truncated = await Assert.ThrowsAsync<PostgresException>(() => truncateContext.Database.ExecuteSqlRawAsync(
            "TRUNCATE TABLE \"DentalConditionStatusHistory\""));
        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, truncated.SqlState);
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_DefersConditionCreationValidationUntilCommit()
    {
        var conditionId = Guid.NewGuid();
        var ids = default(SeedIds);
        await using (var context = await CreateContextAsync())
        {
            ids = await SeedAsync(context);
            await using var transaction = await context.Database.BeginTransactionAsync();
            context.DentalConditions.Add(NewCondition(conditionId, ids));
            await context.SaveChangesAsync();
            await AssertCommitFailsAsync(transaction, PostgresErrorCodes.CheckViolation);
        }

        await using var verify = await CreateContextAsync();
        Assert.False(await verify.DentalConditions.AnyAsync(item => item.Id == conditionId));
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_AllowsConditionAndInitialEventInOneTransaction()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        var condition = NewCondition(Guid.NewGuid(), ids);
        await using var transaction = await context.Database.BeginTransactionAsync();
        context.DentalConditions.Add(condition);
        context.DentalConditionStatusHistory.Add(NewInitialEvent(condition.Id, ids));
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        Assert.True(await context.DentalConditionStatusHistory.AnyAsync(item => item.DentalConditionId == condition.Id));
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsDuplicateInitialEvents()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        var condition = NewCondition(Guid.NewGuid(), ids);
        await using var transaction = await context.Database.BeginTransactionAsync();
        context.DentalConditions.Add(condition);
        context.DentalConditionStatusHistory.AddRange(
            NewInitialEvent(condition.Id, ids), NewInitialEvent(condition.Id, ids));
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        await transaction.RollbackAsync();
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsInitialEventsWithWrongClinicalEntryOrDate()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        var wrongEntry = NewCondition(Guid.NewGuid(), ids);
        var wrongEntryEvent = NewInitialEvent(wrongEntry.Id, ids);
        wrongEntryEvent.ClinicalEntryId = ids.ResolutionEntryId;
        await using (var wrongEntryTransaction = await context.Database.BeginTransactionAsync())
        {
            context.DentalConditions.Add(wrongEntry);
            context.DentalConditionStatusHistory.Add(wrongEntryEvent);
            await context.SaveChangesAsync();
            await AssertCommitFailsAsync(wrongEntryTransaction, PostgresErrorCodes.CheckViolation);
        }

        context.ChangeTracker.Clear();
        var wrongDate = NewCondition(Guid.NewGuid(), ids);
        var wrongDateEvent = NewInitialEvent(wrongDate.Id, ids);
        wrongDateEvent.ChangedAt = Now.AddSeconds(1);
        await using (var wrongDateTransaction = await context.Database.BeginTransactionAsync())
        {
            context.DentalConditions.Add(wrongDate);
            context.DentalConditionStatusHistory.Add(wrongDateEvent);
            await context.SaveChangesAsync();
            await AssertCommitFailsAsync(wrongDateTransaction, PostgresErrorCodes.CheckViolation);
        }
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_AllowsActiveToResolvedWithMatchingTerminalEventInOneTransaction()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        await using var transaction = await context.Database.BeginTransactionAsync();
        await ResolveBySqlAsync(context, ids.ConditionId, ids.ResolutionEntryId, Now.AddDays(1));
        context.DentalConditionStatusHistory.Add(NewResolutionEvent(ids.ConditionId, ids, ids.ResolutionEntryId, Now.AddDays(1)));
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        context.ChangeTracker.Clear();
        var resolved = await context.DentalConditions.SingleAsync(item => item.Id == ids.ConditionId);
        Assert.Equal(DentalConditionStatus.Resolved, resolved.Status);
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsResolutionWithoutTerminalEventAndRollsBackAtCommit()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        await using (var transaction = await context.Database.BeginTransactionAsync())
        {
            await ResolveBySqlAsync(context, ids.ConditionId, ids.ResolutionEntryId, Now.AddDays(1));
            await AssertCommitFailsAsync(transaction, PostgresErrorCodes.CheckViolation);
        }

        context.ChangeTracker.Clear();
        var persisted = await context.DentalConditions.SingleAsync(item => item.Id == ids.ConditionId);
        Assert.Equal(DentalConditionStatus.Active, persisted.Status);
        Assert.Null(persisted.ResolvedClinicalEntryId);
        Assert.Null(persisted.ResolvedAt);
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsTerminalEventWithoutConditionResolution()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        await using var transaction = await context.Database.BeginTransactionAsync();
        context.DentalConditionStatusHistory.Add(
            NewResolutionEvent(ids.ConditionId, ids, ids.ResolutionEntryId, Now.AddDays(1)));
        await context.SaveChangesAsync();
        await AssertCommitFailsAsync(transaction, PostgresErrorCodes.CheckViolation);
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsTerminalEventsWithWrongClinicalEntryOrDate()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        await using (var wrongEntryTransaction = await context.Database.BeginTransactionAsync())
        {
            await ResolveBySqlAsync(context, ids.ConditionId, ids.ResolutionEntryId, Now.AddDays(1));
            context.DentalConditionStatusHistory.Add(
                NewResolutionEvent(ids.ConditionId, ids, ids.OriginEntryId, Now.AddDays(1)));
            await context.SaveChangesAsync();
            await AssertCommitFailsAsync(wrongEntryTransaction, PostgresErrorCodes.CheckViolation);
        }

        context.ChangeTracker.Clear();
        await using (var wrongDateTransaction = await context.Database.BeginTransactionAsync())
        {
            await ResolveBySqlAsync(context, ids.ConditionId, ids.ResolutionEntryId, Now.AddDays(1));
            context.DentalConditionStatusHistory.Add(
                NewResolutionEvent(ids.ConditionId, ids, ids.ResolutionEntryId, Now.AddDays(2)));
            await context.SaveChangesAsync();
            await AssertCommitFailsAsync(wrongDateTransaction, PostgresErrorCodes.CheckViolation);
        }
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RollsBackConditionAndInitialEventWhenTransactionIsAborted()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        var conditionId = Guid.NewGuid();
        await using (var transaction = await context.Database.BeginTransactionAsync())
        {
            context.DentalConditions.Add(NewCondition(conditionId, ids));
            context.DentalConditionStatusHistory.Add(NewInitialEvent(conditionId, ids));
            await context.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        context.ChangeTracker.Clear();
        Assert.False(await context.DentalConditions.AnyAsync(item => item.Id == conditionId));
        Assert.False(await context.DentalConditionStatusHistory.AnyAsync(item => item.DentalConditionId == conditionId));
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsConditionDeletionReactivationAndResolvedUpdates()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        await using var transaction = await context.Database.BeginTransactionAsync();
        await ResolveBySqlAsync(context, ids.ConditionId, ids.ResolutionEntryId, Now.AddDays(1));
        context.DentalConditionStatusHistory.Add(
            NewResolutionEvent(ids.ConditionId, ids, ids.ResolutionEntryId, Now.AddDays(1)));
        await context.SaveChangesAsync();
        await transaction.CommitAsync();

        await AssertStatementRejectedAsync(context,
            $"UPDATE \"DentalConditions\" SET \"Status\" = 'Active', \"ResolvedAt\" = NULL, \"ResolvedClinicalEntryId\" = NULL WHERE \"Id\" = {ids.ConditionId}");
        await AssertStatementRejectedAsync(context,
            $"UPDATE \"DentalConditions\" SET \"Status\" = 'Resolved' WHERE \"Id\" = {ids.ConditionId}");
        await AssertStatementRejectedAsync(context,
            $"UPDATE \"DentalConditions\" SET \"Notes\" = 'rewritten' WHERE \"Id\" = {ids.ConditionId}");
        await AssertStatementRejectedAsync(context,
            $"DELETE FROM \"DentalConditions\" WHERE \"Id\" = {ids.ConditionId}");
        await AssertStatementRejectedAsync(context,
            "TRUNCATE TABLE \"DentalConditions\" CASCADE");
    }

    [PostgreSqlAppointmentFact]
    public async Task Database_RejectsChangingOriginalConditionFieldsDuringResolution()
    {
        await using var context = await CreateContextAsync();
        var ids = await SeedAsync(context);
        var prefix = $"UPDATE \"DentalConditions\" SET \"Status\" = 'Resolved', \"ResolvedClinicalEntryId\" = '{ids.ResolutionEntryId}', \"ResolvedAt\" = '{Now.AddDays(1):O}'";
        var suffix = $" WHERE \"Id\" = '{ids.ConditionId}'";
        var updates = new[]
        {
            $"{prefix}, \"ToothNumber\" = 17{suffix}",
            $"{prefix}, \"Surface\" = 'Distal'{suffix}",
            $"{prefix}, \"Code\" = 'Restoration'{suffix}",
            $"{prefix}, \"Notes\" = 'rewritten'{suffix}",
            $"{prefix}, \"OdontogramId\" = '{Guid.NewGuid()}'{suffix}",
            $"{prefix}, \"OriginClinicalEntryId\" = '{Guid.NewGuid()}'{suffix}",
            $"{prefix}, \"CreatedAt\" = '{Now.AddMinutes(1):O}'{suffix}",
            $"{prefix}, \"Id\" = '{Guid.NewGuid()}'{suffix}"
        };
        foreach (var update in updates)
            await AssertStatementRejectedAsync(context, update);
    }

    private static async Task<SeedIds> SeedAsync(
        DentalProDbContext context)
    {
        var actorId = Guid.NewGuid();
        var patientId = Guid.NewGuid();
        var recordId = Guid.NewGuid();
        var odontogramId = Guid.NewGuid();
        var originEntryId = Guid.NewGuid();
        var resolutionEntryId = Guid.NewGuid();
        var conditionId = Guid.NewGuid();
        var historyId = Guid.NewGuid();

        var user = new ApplicationUser
        {
            Id = actorId, UserName = $"dental-condition-{Guid.NewGuid():N}",
            FirstName = "Condition", LastName = "Test"
        };
        var patient = new PatientRow
        {
            Id = patientId, DocumentType = "TEST", DocumentNumber = Guid.NewGuid().ToString("N"),
            FirstName = "Condition", LastName = "Test", IsActive = true, CreatedAt = Now, UpdatedAt = Now
        };
        var record = new MedicalRecordRow
        {
            Id = recordId, PatientId = patientId, MedicalRecordNumber = Random.Shared.NextInt64(1, long.MaxValue),
            StartedAt = Now, CreatedAt = Now, UpdatedAt = Now
        };
        var odontogram = new OdontogramRow { Id = odontogramId, MedicalRecordId = recordId, CreatedAt = Now, UpdatedAt = Now };
        var origin = Entry(originEntryId, recordId, actorId);
        var resolution = Entry(resolutionEntryId, recordId, actorId);
        var condition = new DentalConditionRow
        {
            Id = conditionId, OdontogramId = odontogramId, ToothNumber = 16, Surface = DentalSurface.Mesial,
            Code = DentalConditionCode.Caries, Status = DentalConditionStatus.Active,
            OriginClinicalEntryId = originEntryId, CreatedAt = Now
        };
        var history = new DentalConditionStatusHistoryRow
        {
            Id = historyId, DentalConditionId = conditionId, NewStatus = DentalConditionStatus.Active,
            ChangedAt = Now, ClinicalEntryId = originEntryId, ChangedByUserId = actorId
        };
        context.AddRange(user, patient, record, odontogram, origin, resolution, condition, history);
        await context.SaveChangesAsync();
        return new SeedIds(patientId, actorId, recordId, odontogramId, originEntryId,
            resolutionEntryId, conditionId, historyId);
    }

    private static CreateClinicalEntry CreateClinicalEntryUseCase(
        DentalProDbContext context, IClinicalRecordRepository repository) => new(repository,
        new ActiveClinicalParticipants(), new AllowedClinicalPermissions(),
        new AppointmentUnitOfWork(context, NullLogger<AppointmentUnitOfWork>.Instance),
        new AuditEventWriter(context));

    private sealed class ActiveClinicalParticipants : IAppointmentParticipantQuery
    {
        public Task<AppointmentPatientStatus> GetPatientStatusAsync(Guid patientId,
            CancellationToken cancellationToken = default) => Task.FromResult(AppointmentPatientStatus.Active);
        public Task<AppointmentDentistStatus> GetDentistStatusAsync(Guid dentistId,
            CancellationToken cancellationToken = default) => Task.FromResult(AppointmentDentistStatus.ActiveDentist);
        public Task<IReadOnlyDictionary<Guid, AppointmentParticipantName>> GetPatientNamesAsync(
            IReadOnlyCollection<Guid> patientIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, AppointmentParticipantName>>(new Dictionary<Guid, AppointmentParticipantName>());
        public Task<IReadOnlyDictionary<Guid, AppointmentParticipantName>> GetDentistNamesAsync(
            IReadOnlyCollection<Guid> dentistIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, AppointmentParticipantName>>(new Dictionary<Guid, AppointmentParticipantName>());
        public Task<IReadOnlyList<AppointmentDentistOption>> ListActiveDentistsAsync(
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AppointmentDentistOption>>([]);
    }

    private sealed class AllowedClinicalPermissions : IEffectivePermissionQuery
    {
        public Task<IReadOnlySet<string>> GetForUserAsync(Guid userId,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
        public Task<bool> HasPermissionAsync(Guid userId, string permissionCode,
            CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class FailingOdontogramSaveRepository(IClinicalRecordRepository inner) : IClinicalRecordRepository
    {
        public Guid StagedEntryId { get; private set; }
        public Task<MedicalRecord?> GetForUpdateAsync(Guid patientId, CancellationToken cancellationToken = default) =>
            inner.GetForUpdateAsync(patientId, cancellationToken);
        public Task<ClinicalRecordDetails?> GetAsync(Guid patientId, CancellationToken cancellationToken = default) =>
            inner.GetAsync(patientId, cancellationToken);
        public Task<bool> HasPatientScopeAsync(Guid patientId, Guid dentistId, CancellationToken cancellationToken = default) =>
            inner.HasPatientScopeAsync(patientId, dentistId, cancellationToken);
        public Task<bool> AppointmentIsConfirmedForAsync(Guid appointmentId, Guid patientId, Guid dentistId,
            CancellationToken cancellationToken = default) => inner.AppointmentIsConfirmedForAsync(appointmentId,
                patientId, dentistId, cancellationToken);
        public Task UpdateMedicalRecordAsync(MedicalRecord medicalRecord, CancellationToken cancellationToken = default) =>
            inner.UpdateMedicalRecordAsync(medicalRecord, cancellationToken);
        public Task AddEntryAsync(ClinicalEntry entry, ClinicalEntryVersion initialVersion,
            IReadOnlyList<Treatment> treatments, CancellationToken cancellationToken = default)
        {
            StagedEntryId = entry.Id;
            return inner.AddEntryAsync(entry, initialVersion, treatments, cancellationToken);
        }
        public Task SaveOdontogramAsync(Odontogram odontogram, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected odontogram persistence failure.");
    }

    private static DentalConditionRow NewCondition(Guid id, SeedIds ids) => new()
    {
        Id = id, OdontogramId = ids.OdontogramId, ToothNumber = 27, Surface = DentalSurface.Mesial,
        Code = DentalConditionCode.Caries, Status = DentalConditionStatus.Active,
        OriginClinicalEntryId = ids.OriginEntryId, CreatedAt = Now
    };

    private static DentalConditionStatusHistoryRow NewInitialEvent(Guid conditionId, SeedIds ids) => new()
    {
        Id = Guid.NewGuid(), DentalConditionId = conditionId, NewStatus = DentalConditionStatus.Active,
        ChangedAt = Now, ClinicalEntryId = ids.OriginEntryId, ChangedByUserId = ids.ActorId
    };

    private static DentalConditionStatusHistoryRow NewResolutionEvent(Guid conditionId, SeedIds ids,
        Guid clinicalEntryId, DateTimeOffset changedAt) => new()
    {
        Id = Guid.NewGuid(), DentalConditionId = conditionId, PreviousStatus = DentalConditionStatus.Active,
        NewStatus = DentalConditionStatus.Resolved, ChangedAt = changedAt,
        ClinicalEntryId = clinicalEntryId, ChangedByUserId = ids.ActorId
    };

    private static Task<int> ResolveBySqlAsync(DentalProDbContext context, Guid conditionId,
        Guid resolutionEntryId, DateTimeOffset resolvedAt) => context.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE \"DentalConditions\" SET \"Status\" = 'Resolved', \"ResolvedClinicalEntryId\" = {resolutionEntryId}, \"ResolvedAt\" = {resolvedAt} WHERE \"Id\" = {conditionId}");

    private static Task<int> GetBackendPidAsync(DentalProDbContext context) => context.Database
        .SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"")
        .SingleAsync();

    private static async Task WaitUntilBlockedByAnotherTransactionAsync(
        DentalProDbContext observer, int blockedBackendPid)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!timeout.IsCancellationRequested)
        {
            var isBlocked = await observer.Database
                .SqlQuery<bool>($"SELECT cardinality(pg_blocking_pids({blockedBackendPid})) > 0 AS \"Value\"")
                .SingleAsync(timeout.Token);
            if (isBlocked) return;
            await Task.Delay(TimeSpan.FromMilliseconds(25), timeout.Token);
        }
        throw new TimeoutException($"PostgreSQL backend {blockedBackendPid} never waited on a row lock.");
    }

    private static async Task AssertCommitFailsAsync(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction, string expectedSqlState)
    {
        var exception = await Record.ExceptionAsync(() => transaction.CommitAsync());
        Assert.NotNull(exception);
        var postgresException = exception as PostgresException ?? exception.InnerException as PostgresException;
        Assert.NotNull(postgresException);
        Assert.Equal(expectedSqlState, postgresException.SqlState);
    }

    private static async Task AssertStatementRejectedAsync(DentalProDbContext context, string sql)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlRawAsync(sql));
        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, exception.SqlState);
    }

    private sealed record SeedIds(Guid PatientId, Guid ActorId, Guid RecordId, Guid OdontogramId,
        Guid OriginEntryId, Guid ResolutionEntryId, Guid ConditionId, Guid HistoryId);

    private static ClinicalEntryRow Entry(Guid id, Guid recordId, Guid dentistId) => new()
    {
        Id = id, MedicalRecordId = recordId, DentistId = dentistId, Type = ClinicalEntryType.Consultation,
        OccurredAt = Now, Notes = string.Empty, CreatedAt = Now, UpdatedAt = Now
    };

    private static async Task<DentalProDbContext> CreateContextAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            PostgreSqlAppointmentTests.ConnectionStringEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("The isolated PostgreSQL test connection string is required.");
        var connection = new NpgsqlConnectionStringBuilder(connectionString);
        if (!string.Equals(connection.Database, "dentalpro_appointments_test", StringComparison.OrdinalIgnoreCase) ||
            connection.Host is not ("localhost" or "127.0.0.1" or "::1"))
            throw new InvalidOperationException("Dental condition persistence tests require the dedicated local test database.");

        var options = new DbContextOptionsBuilder<DentalProDbContext>().UseNpgsql(connectionString).Options;
        var context = new DentalProDbContext(options);
        await context.Database.MigrateAsync();
        return context;
    }
}
