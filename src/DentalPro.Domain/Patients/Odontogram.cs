using DentalPro.Domain.Treatments;

namespace DentalPro.Domain.Patients;

public sealed class Odontogram
{
    private readonly List<DentalCondition> _conditions = [];

    private Odontogram(Guid id, Guid medicalRecordId, DateTimeOffset createdAt)
    {
        Id = id;
        MedicalRecordId = medicalRecordId;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; }
    public Guid MedicalRecordId { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyList<DentalCondition> Conditions => _conditions.AsReadOnly();
    public IReadOnlyList<DentalCondition> ActiveConditions =>
        _conditions.Where(condition => condition.Status == DentalConditionStatus.Active).ToArray();

    internal static Odontogram Create(Guid medicalRecordId, DateTimeOffset createdAt)
    {
        if (medicalRecordId == Guid.Empty)
        {
            throw new ArgumentException("Medical record is required.", nameof(medicalRecordId));
        }

        return new Odontogram(Guid.NewGuid(), medicalRecordId, createdAt);
    }

    public static Odontogram Rehydrate(Guid id, Guid medicalRecordId, DateTimeOffset createdAt,
        DateTimeOffset updatedAt) => Rehydrate(id, medicalRecordId, createdAt, updatedAt, []);

    public static Odontogram Rehydrate(Guid id, Guid medicalRecordId, DateTimeOffset createdAt,
        DateTimeOffset updatedAt, IReadOnlyCollection<DentalCondition> conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        if (id == Guid.Empty || medicalRecordId == Guid.Empty)
            throw new ArgumentException("Persisted odontogram identifiers are invalid.");
        var odontogram = new Odontogram(id, medicalRecordId, createdAt);
        odontogram.UpdatedAt = updatedAt.ToUniversalTime();
        if (conditions.Any(condition => condition is null || condition.OdontogramId != id))
            throw new ArgumentException("Every dental condition must belong to the rehydrated odontogram.", nameof(conditions));
        if (conditions.Select(condition => condition.Id).Distinct().Count() != conditions.Count)
            throw new ArgumentException("Dental condition IDs must be unique within an odontogram.", nameof(conditions));

        var activeConditions = conditions.Where(condition => condition.Status == DentalConditionStatus.Active).ToArray();
        if (activeConditions.GroupBy(condition => (condition.ToothNumber, condition.Surface)).Any(group => group.Count() > 1))
            throw new ArgumentException("An odontogram cannot contain duplicate active conditions in the same scope.", nameof(conditions));
        if (activeConditions.GroupBy(condition => condition.ToothNumber)
            .Any(group => group.Any(condition => condition.Surface is null) && group.Any(condition => condition.Surface is not null)))
            throw new ArgumentException("Active whole-tooth and surface conditions cannot coexist.", nameof(conditions));

        odontogram._conditions.AddRange(conditions);
        return odontogram;
    }

    public OdontogramChangeResult RecordClinicalChanges(IEnumerable<DentalConditionRegistration> registrations,
        IEnumerable<Guid> conditionIdsToResolve, Guid clinicalEntryId, Guid actorId, DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        ArgumentNullException.ThrowIfNull(conditionIdsToResolve);
        if (clinicalEntryId == Guid.Empty) throw new ArgumentException("Clinical entry is required.", nameof(clinicalEntryId));
        if (actorId == Guid.Empty) throw new ArgumentException("Actor is required.", nameof(actorId));

        var additions = registrations.ToArray();
        var stagedAdditions = additions.Select(registration => DentalCondition.Create(Id, registration.Code,
            registration.ToothNumber, registration.Surface, registration.Notes, clinicalEntryId, actorId, changedAt)).ToArray();
        if (stagedAdditions.GroupBy(condition => condition.ToothNumber)
            .Any(group => group.Any(condition => condition.Surface is null) && group.Any(condition => condition.Surface is not null)))
            throw new InvalidOperationException("Whole-tooth and surface conditions cannot be registered for the same tooth in one operation.");

        var requestedResolutionIds = conditionIdsToResolve.ToArray();
        if (requestedResolutionIds.Any(id => id == Guid.Empty) || requestedResolutionIds.Distinct().Count() != requestedResolutionIds.Length)
            throw new ArgumentException("Resolved condition IDs must be non-empty and unique.", nameof(conditionIdsToResolve));

        var resolvedExisting = requestedResolutionIds.Select(id => _conditions.SingleOrDefault(condition => condition.Id == id)
            ?? throw new ArgumentException("A dental condition does not belong to this odontogram.", nameof(conditionIdsToResolve))).ToArray();
        if (resolvedExisting.Any(condition => condition.Status != DentalConditionStatus.Active))
            throw new InvalidOperationException("Only active dental conditions can be resolved.");

        var plan = _conditions.Select(condition => new PlannedCondition(condition, condition.Status == DentalConditionStatus.Active)).ToList();
        var toResolve = new List<DentalCondition>(resolvedExisting);
        foreach (var condition in resolvedExisting)
            plan.Single(item => item.Condition.Id == condition.Id).IsActive = false;

        var created = new List<DentalCondition>();
        foreach (var staged in stagedAdditions)
        {
            var conflicting = plan.Where(item => item.IsActive && item.Condition.ToothNumber == staged.ToothNumber).ToArray();

            if (staged.Surface is null)
            {
                if (conflicting.Any(item => item.Condition.Surface is not null))
                    throw new InvalidOperationException("Active surface conditions must be explicitly resolved before registering a whole-tooth condition.");
            }
            else
            {
                var wholeTooth = conflicting.SingleOrDefault(item => item.Condition.Surface is null);
                if (wholeTooth is not null)
                {
                    if (wholeTooth.Condition.Code == DentalConditionCode.Healthy && staged.Code != DentalConditionCode.Healthy)
                    {
                        wholeTooth.IsActive = false;
                        toResolve.Add(wholeTooth.Condition);
                    }
                    else
                    {
                        throw new InvalidOperationException("An active whole-tooth condition must be resolved before registering a surface condition.");
                    }
                }
            }

            if (conflicting.Any(item => item.IsActive && item.Condition.Surface == staged.Surface))
                throw new InvalidOperationException("An active condition already exists in this tooth scope.");

            plan.Add(new PlannedCondition(staged, true));
            created.Add(staged);
        }

        foreach (var condition in toResolve.DistinctBy(condition => condition.Id))
            condition.Resolve(clinicalEntryId, actorId, changedAt);
        _conditions.AddRange(created);
        if (created.Count > 0 || toResolve.Count > 0) UpdatedAt = changedAt.ToUniversalTime();

        return new OdontogramChangeResult(created.AsReadOnly(), toResolve.DistinctBy(condition => condition.Id).ToArray());
    }

    private sealed class PlannedCondition(DentalCondition condition, bool isActive)
    {
        public DentalCondition Condition { get; } = condition;
        public bool IsActive { get; set; } = isActive;
    }
}
