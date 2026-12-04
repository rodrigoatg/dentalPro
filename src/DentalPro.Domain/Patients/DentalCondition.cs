using DentalPro.Domain.Treatments;

namespace DentalPro.Domain.Patients;

public sealed class DentalCondition
{
    private readonly List<DentalConditionStatusHistory> _statusHistory = [];

    private DentalCondition(Guid id, Guid odontogramId, DentalConditionCode code, ToothNumber toothNumber,
        DentalSurface? surface, string? notes, Guid originClinicalEntryId, DateTimeOffset createdAt)
    {
        Id = id;
        OdontogramId = odontogramId;
        Code = code;
        ToothNumber = toothNumber;
        Surface = surface;
        Notes = CleanOptional(notes);
        Status = DentalConditionStatus.Active;
        OriginClinicalEntryId = originClinicalEntryId;
        CreatedAt = createdAt.ToUniversalTime();
    }

    public Guid Id { get; }
    public Guid OdontogramId { get; }
    public DentalConditionCode Code { get; }
    public ToothNumber ToothNumber { get; }
    public DentalSurface? Surface { get; }
    public string? Notes { get; }
    public DentalConditionStatus Status { get; private set; }
    public Guid OriginClinicalEntryId { get; }
    public Guid? ResolvedClinicalEntryId { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public IReadOnlyList<DentalConditionStatusHistory> StatusHistory => _statusHistory.AsReadOnly();

    internal static DentalCondition Create(Guid odontogramId, DentalConditionCode code, ToothNumber toothNumber,
        DentalSurface? surface, string? notes, Guid clinicalEntryId, Guid actorId, DateTimeOffset at)
    {
        if (odontogramId == Guid.Empty) throw new ArgumentException("Odontogram is required.", nameof(odontogramId));
        if (clinicalEntryId == Guid.Empty) throw new ArgumentException("Clinical entry is required.", nameof(clinicalEntryId));
        if (actorId == Guid.Empty) throw new ArgumentException("Actor is required.", nameof(actorId));
        DentalConditionCatalog.Validate(code, toothNumber, surface);

        var condition = new DentalCondition(Guid.NewGuid(), odontogramId, code, toothNumber, surface,
            notes, clinicalEntryId, at);
        condition._statusHistory.Add(DentalConditionStatusHistory.Create(condition.Id, null,
            DentalConditionStatus.Active, at, clinicalEntryId, actorId));
        return condition;
    }

    public static DentalCondition Rehydrate(Guid id, Guid odontogramId, DentalConditionCode code,
        ToothNumber toothNumber, DentalSurface? surface, string? notes, DentalConditionStatus status,
        Guid originClinicalEntryId, Guid? resolvedClinicalEntryId, DateTimeOffset createdAt,
        DateTimeOffset? resolvedAt, IReadOnlyCollection<DentalConditionStatusHistory> statusHistory)
    {
        if (id == Guid.Empty) throw new ArgumentException("Dental condition ID is required.", nameof(id));
        if (odontogramId == Guid.Empty) throw new ArgumentException("Odontogram is required.", nameof(odontogramId));
        if (originClinicalEntryId == Guid.Empty) throw new ArgumentException("Origin clinical entry is required.", nameof(originClinicalEntryId));
        if (!Enum.IsDefined(status)) throw new ArgumentOutOfRangeException(nameof(status));
        if (createdAt == default) throw new ArgumentOutOfRangeException(nameof(createdAt), "Creation date is required.");
        ArgumentNullException.ThrowIfNull(statusHistory);
        DentalConditionCatalog.Validate(code, toothNumber, surface);

        var history = statusHistory.ToArray();
        if (history.Any(item => item is null || item.DentalConditionId != id))
            throw new ArgumentException("Every history item must belong to the rehydrated condition.", nameof(statusHistory));
        if (history.Select(item => item.Id).Distinct().Count() != history.Length)
            throw new ArgumentException("History event IDs must be unique.", nameof(statusHistory));

        var initialEvents = history.Where(item => item.PreviousStatus is null && item.NewStatus == DentalConditionStatus.Active).ToArray();
        var resolutionEvents = history.Where(item => item.PreviousStatus == DentalConditionStatus.Active &&
            item.NewStatus == DentalConditionStatus.Resolved).ToArray();
        if (initialEvents.Length != 1 || history.Length != (status == DentalConditionStatus.Active ? 1 : 2) ||
            (status == DentalConditionStatus.Resolved && resolutionEvents.Length != 1) ||
            (status == DentalConditionStatus.Active && resolutionEvents.Length != 0))
            throw new ArgumentException("Condition history does not represent exactly one valid lifecycle.", nameof(statusHistory));

        var initial = initialEvents[0];
        if (initial.ClinicalEntryId != originClinicalEntryId || initial.ChangedAt != createdAt.ToUniversalTime())
            throw new ArgumentException("Origin data must match the initial history event.", nameof(statusHistory));

        if (status == DentalConditionStatus.Active)
        {
            if (resolvedClinicalEntryId is not null || resolvedAt is not null)
                throw new ArgumentException("Active conditions cannot contain resolution data.", nameof(resolvedClinicalEntryId));
        }
        else
        {
            if (resolvedClinicalEntryId is null || resolvedClinicalEntryId == Guid.Empty || resolvedAt is null ||
                resolvedAt == default || resolvedAt.Value.ToUniversalTime() < createdAt.ToUniversalTime())
                throw new ArgumentException("Resolved conditions require valid resolution data.", nameof(resolvedClinicalEntryId));

            var resolution = resolutionEvents[0];
            if (resolution.ClinicalEntryId != resolvedClinicalEntryId ||
                resolution.ChangedAt != resolvedAt.Value.ToUniversalTime())
                throw new ArgumentException("Resolution data must match the terminal history event.", nameof(statusHistory));
        }

        var condition = new DentalCondition(id, odontogramId, code, toothNumber, surface, notes,
            originClinicalEntryId, createdAt)
        {
            Status = status,
            ResolvedClinicalEntryId = resolvedClinicalEntryId,
            ResolvedAt = resolvedAt?.ToUniversalTime()
        };
        condition._statusHistory.AddRange(history.OrderBy(item => item.PreviousStatus is not null));
        return condition;
    }

    internal void Resolve(Guid clinicalEntryId, Guid actorId, DateTimeOffset at)
    {
        if (Status != DentalConditionStatus.Active)
            throw new InvalidOperationException("Only an active dental condition can be resolved.");
        var history = DentalConditionStatusHistory.Create(Id, Status, DentalConditionStatus.Resolved,
            at, clinicalEntryId, actorId);
        Status = DentalConditionStatus.Resolved;
        ResolvedClinicalEntryId = clinicalEntryId;
        ResolvedAt = at.ToUniversalTime();
        _statusHistory.Add(history);
    }

    private static string? CleanOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record DentalConditionRegistration(
    DentalConditionCode Code,
    ToothNumber ToothNumber,
    DentalSurface? Surface = null,
    string? Notes = null);

public sealed record OdontogramChangeResult(
    IReadOnlyList<DentalCondition> CreatedConditions,
    IReadOnlyList<DentalCondition> ResolvedConditions);
