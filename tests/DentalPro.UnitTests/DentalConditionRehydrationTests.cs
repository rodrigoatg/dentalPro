using DentalPro.Domain.Patients;
using DentalPro.Domain.Treatments;

namespace DentalPro.UnitTests;

public sealed class DentalConditionRehydrationTests
{
    [Fact]
    public void Rehydrate_active_condition_preserves_history_without_creating_events()
    {
        var original = CreateCondition(DentalConditionCode.Caries, 16, DentalSurface.Mesial);
        var historyIds = original.StatusHistory.Select(item => item.Id).ToArray();

        var restored = Rehydrate(original);

        Assert.Equal(DentalConditionStatus.Active, restored.Status);
        Assert.Null(restored.ResolvedAt);
        Assert.Null(restored.ResolvedClinicalEntryId);
        Assert.Equal(historyIds, restored.StatusHistory.Select(item => item.Id));
        Assert.Single(restored.StatusHistory);
    }

    [Fact]
    public void Rehydrate_resolved_condition_preserves_initial_and_resolution_events()
    {
        var owner = NewOdontogram();
        var original = CreateCondition(DentalConditionCode.Healthy, 16, null, owner);
        var resolutionEntryId = Guid.NewGuid();
        owner.RecordClinicalChanges([], [original.Id], resolutionEntryId, ActorId, Now.AddDays(1));

        var restored = Rehydrate(original);

        Assert.Equal(DentalConditionStatus.Resolved, restored.Status);
        Assert.Equal(resolutionEntryId, restored.ResolvedClinicalEntryId);
        Assert.Equal(Now.AddDays(1), restored.ResolvedAt);
        Assert.Equal(2, restored.StatusHistory.Count);
        Assert.Equal(DentalConditionStatus.Active, restored.StatusHistory[1].PreviousStatus);
        Assert.Equal(DentalConditionStatus.Resolved, restored.StatusHistory[1].NewStatus);
    }

    [Fact]
    public void Rehydrate_rejects_illegal_transitions_and_duplicate_events()
    {
        var condition = CreateCondition(DentalConditionCode.Caries, 16, DentalSurface.Oclusal);
        var originalInitial = Assert.Single(condition.StatusHistory);

        Assert.Throws<ArgumentException>(() => DentalConditionStatusHistory.Rehydrate(
            Guid.NewGuid(), condition.Id, DentalConditionStatus.Resolved, DentalConditionStatus.Active,
            Now.AddDays(1), Guid.NewGuid(), ActorId));

        var duplicateInitial = DentalConditionStatusHistory.Rehydrate(Guid.NewGuid(), condition.Id,
            null, DentalConditionStatus.Active, Now, condition.OriginClinicalEntryId, ActorId);
        Assert.Throws<ArgumentException>(() => DentalCondition.Rehydrate(condition.Id, condition.OdontogramId,
            condition.Code, condition.ToothNumber, condition.Surface, condition.Notes, DentalConditionStatus.Active,
            condition.OriginClinicalEntryId, null, condition.CreatedAt, null, [originalInitial, duplicateInitial]));
    }

    [Fact]
    public void Rehydrate_rejects_wrong_condition_origin_and_resolution_dates_or_state()
    {
        var condition = CreateCondition(DentalConditionCode.Caries, 16, DentalSurface.Oclusal);
        var initial = Assert.Single(condition.StatusHistory);
        var wrongOrigin = DentalConditionStatusHistory.Rehydrate(Guid.NewGuid(), condition.Id, null,
            DentalConditionStatus.Active, Now, Guid.NewGuid(), ActorId);
        Assert.Throws<ArgumentException>(() => DentalCondition.Rehydrate(condition.Id, condition.OdontogramId,
            condition.Code, condition.ToothNumber, condition.Surface, condition.Notes, DentalConditionStatus.Active,
            condition.OriginClinicalEntryId, null, condition.CreatedAt, null, [wrongOrigin]));

        var resolutionEntryId = Guid.NewGuid();
        var earlyResolution = DentalConditionStatusHistory.Rehydrate(Guid.NewGuid(), condition.Id,
            DentalConditionStatus.Active, DentalConditionStatus.Resolved, Now.AddDays(-1), resolutionEntryId, ActorId);
        Assert.Throws<ArgumentException>(() => DentalCondition.Rehydrate(condition.Id, condition.OdontogramId,
            condition.Code, condition.ToothNumber, condition.Surface, condition.Notes, DentalConditionStatus.Resolved,
            condition.OriginClinicalEntryId, resolutionEntryId, condition.CreatedAt, Now.AddDays(-1), [initial, earlyResolution]));

        var validResolution = DentalConditionStatusHistory.Rehydrate(Guid.NewGuid(), condition.Id,
            DentalConditionStatus.Active, DentalConditionStatus.Resolved, Now.AddDays(1), Guid.NewGuid(), ActorId);
        Assert.Throws<ArgumentException>(() => DentalCondition.Rehydrate(condition.Id, condition.OdontogramId,
            condition.Code, condition.ToothNumber, condition.Surface, condition.Notes, DentalConditionStatus.Resolved,
            condition.OriginClinicalEntryId, Guid.NewGuid(), condition.CreatedAt, Now.AddDays(1), [initial, validResolution]));
    }

    [Fact]
    public void Rehydrate_odontogram_rejects_foreign_conditions_duplicate_scopes_and_general_surface_conflicts()
    {
        var owner = NewOdontogram();
        var whole = CreateCondition(DentalConditionCode.Healthy, 16, null, owner);
        var foreign = CreateCondition(DentalConditionCode.Caries, 17, DentalSurface.Mesial);
        Assert.Throws<ArgumentException>(() => Odontogram.Rehydrate(owner.Id, owner.MedicalRecordId,
            owner.CreatedAt, owner.UpdatedAt, [foreign]));

        var duplicateScope = CloneWithNewIds(whole, owner.Id);
        Assert.Throws<ArgumentException>(() => Odontogram.Rehydrate(owner.Id, owner.MedicalRecordId,
            owner.CreatedAt, owner.UpdatedAt, [whole, duplicateScope]));

        var localized = CloneWithNewIds(
            CreateCondition(DentalConditionCode.Caries, 16, DentalSurface.Mesial), owner.Id);
        var incompatibleWhole = CloneWithNewIds(
            CreateCondition(DentalConditionCode.Healthy, 16, null), owner.Id);
        Assert.Throws<ArgumentException>(() => Odontogram.Rehydrate(owner.Id, owner.MedicalRecordId,
            owner.CreatedAt, owner.UpdatedAt, [incompatibleWhole, localized]));
    }

    [Fact]
    public void Rehydrate_preserves_valid_conditions_and_the_aggregate_does_not_append_history()
    {
        var owner = NewOdontogram();
        var mesial = CreateCondition(DentalConditionCode.Caries, 16, DentalSurface.Mesial, owner);
        var distal = CreateCondition(DentalConditionCode.Restoration, 16, DentalSurface.Distal, owner);
        var historyIds = mesial.StatusHistory.Select(item => item.Id).ToArray();

        var restored = Odontogram.Rehydrate(owner.Id, owner.MedicalRecordId, owner.CreatedAt,
            owner.UpdatedAt, [mesial, distal]);

        Assert.Equal(2, restored.Conditions.Count);
        Assert.Equal(historyIds, Assert.Single(restored.Conditions, item => item.Id == mesial.Id).StatusHistory.Select(item => item.Id));
        Assert.Equal(2, restored.ActiveConditions.Count);
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid ActorId = Guid.NewGuid();
    private static Odontogram NewOdontogram() => Odontogram.Rehydrate(Guid.NewGuid(), Guid.NewGuid(), Now, Now);

    private static DentalCondition CreateCondition(DentalConditionCode code, int tooth,
        DentalSurface? surface, Odontogram? owner = null)
    {
        owner ??= NewOdontogram();
        return Assert.Single(owner.RecordClinicalChanges(
            [new(code, ToothNumber.Create(tooth), surface)], [], Guid.NewGuid(), ActorId, Now).CreatedConditions);
    }

    private static DentalCondition Rehydrate(DentalCondition condition) => DentalCondition.Rehydrate(
        condition.Id, condition.OdontogramId, condition.Code, condition.ToothNumber, condition.Surface,
        condition.Notes, condition.Status, condition.OriginClinicalEntryId, condition.ResolvedClinicalEntryId,
        condition.CreatedAt, condition.ResolvedAt, condition.StatusHistory);

    private static DentalCondition CloneWithNewIds(DentalCondition condition, Guid odontogramId)
    {
        var id = Guid.NewGuid();
        var history = condition.StatusHistory.Select(item => DentalConditionStatusHistory.Rehydrate(
            Guid.NewGuid(), id, item.PreviousStatus, item.NewStatus, item.ChangedAt, item.ClinicalEntryId,
            item.ChangedByUserId)).ToArray();
        return DentalCondition.Rehydrate(id, odontogramId, condition.Code, condition.ToothNumber,
            condition.Surface, condition.Notes, condition.Status, condition.OriginClinicalEntryId,
            condition.ResolvedClinicalEntryId, condition.CreatedAt, condition.ResolvedAt, history);
    }
}
