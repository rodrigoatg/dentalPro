namespace DentalPro.Domain.Patients;

/// <summary>An immutable state transition for a dental condition.</summary>
public sealed class DentalConditionStatusHistory
{
    private DentalConditionStatusHistory(Guid id, Guid dentalConditionId, DentalConditionStatus? previousStatus,
        DentalConditionStatus newStatus, DateTimeOffset changedAt, Guid clinicalEntryId, Guid changedByUserId)
    {
        Id = id;
        DentalConditionId = dentalConditionId;
        PreviousStatus = previousStatus;
        NewStatus = newStatus;
        ChangedAt = changedAt.ToUniversalTime();
        ClinicalEntryId = clinicalEntryId;
        ChangedByUserId = changedByUserId;
    }

    public Guid Id { get; }
    public Guid DentalConditionId { get; }
    public DentalConditionStatus? PreviousStatus { get; }
    public DentalConditionStatus NewStatus { get; }
    public DateTimeOffset ChangedAt { get; }
    public Guid ClinicalEntryId { get; }
    public Guid ChangedByUserId { get; }

    internal static DentalConditionStatusHistory Create(Guid conditionId, DentalConditionStatus? previousStatus,
        DentalConditionStatus newStatus, DateTimeOffset changedAt, Guid clinicalEntryId, Guid changedByUserId)
    {
        return Rehydrate(Guid.NewGuid(), conditionId, previousStatus, newStatus, changedAt, clinicalEntryId, changedByUserId);
    }

    public static DentalConditionStatusHistory Rehydrate(Guid id, Guid conditionId,
        DentalConditionStatus? previousStatus, DentalConditionStatus newStatus, DateTimeOffset changedAt,
        Guid clinicalEntryId, Guid changedByUserId)
    {
        if (id == Guid.Empty) throw new ArgumentException("History ID is required.", nameof(id));
        if (conditionId == Guid.Empty) throw new ArgumentException("Dental condition is required.", nameof(conditionId));
        if (clinicalEntryId == Guid.Empty) throw new ArgumentException("Clinical entry is required.", nameof(clinicalEntryId));
        if (changedByUserId == Guid.Empty) throw new ArgumentException("Actor is required.", nameof(changedByUserId));
        if (changedAt == default) throw new ArgumentOutOfRangeException(nameof(changedAt), "History date is required.");
        if (!Enum.IsDefined(newStatus) || previousStatus is { } previous && !Enum.IsDefined(previous))
            throw new ArgumentOutOfRangeException(nameof(newStatus));
        if (previousStatus is null && newStatus != DentalConditionStatus.Active ||
            previousStatus == DentalConditionStatus.Active && newStatus != DentalConditionStatus.Resolved ||
            previousStatus == DentalConditionStatus.Resolved)
            throw new ArgumentException("Dental condition status transition is invalid.", nameof(newStatus));
        return new(id, conditionId, previousStatus, newStatus, changedAt, clinicalEntryId, changedByUserId);
    }
}

public enum DentalConditionStatus { Active, Resolved }
