using DentalPro.Domain.Patients;
using DentalPro.Domain.Treatments;

namespace DentalPro.UnitTests;

public sealed class OdontogramTests
{
    private static readonly Guid EntryId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();

    [Fact]
    public void ToothNumber_accepts_all_32_permanent_fdi_teeth_and_rejects_out_of_range_values()
    {
        var teeth = Enumerable.Range(1, 4).SelectMany(quadrant => Enumerable.Range(1, 8)
            .Select(position => ToothNumber.Create(quadrant * 10 + position))).ToArray();

        Assert.Equal(32, teeth.Length);
        Assert.Equal(32, teeth.Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => ToothNumber.Create(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToothNumber.Create(19));
        Assert.Throws<ArgumentOutOfRangeException>(() => ToothNumber.Create(51));
        Assert.Throws<ArgumentOutOfRangeException>(() => Register(DentalConditionCode.Caries, default));
    }

    [Theory]
    [InlineData(16, DentalSurface.Palatina, true)]
    [InlineData(16, DentalSurface.Lingual, false)]
    [InlineData(36, DentalSurface.Lingual, true)]
    [InlineData(36, DentalSurface.Palatina, false)]
    [InlineData(11, DentalSurface.Incisal, true)]
    [InlineData(13, DentalSurface.Incisal, true)]
    [InlineData(14, DentalSurface.Incisal, false)]
    [InlineData(14, DentalSurface.Oclusal, true)]
    [InlineData(18, DentalSurface.Oclusal, true)]
    [InlineData(13, DentalSurface.Oclusal, false)]
    [InlineData(16, DentalSurface.Mesial, true)]
    [InlineData(46, DentalSurface.Distal, true)]
    [InlineData(21, DentalSurface.Vestibular, true)]
    public void Dental_surface_rules_validate_anatomical_compatibility(int tooth, DentalSurface surface, bool expected)
    {
        Assert.Equal(expected, DentalSurfaceRules.IsValidFor(surface, ToothNumber.Create(tooth)));
        if (expected)
            DentalSurfaceRules.ValidateFor(surface, ToothNumber.Create(tooth));
        else
            Assert.Throws<ArgumentException>(() => DentalSurfaceRules.ValidateFor(surface, ToothNumber.Create(tooth)));
    }

    [Fact]
    public void Catalog_contains_only_the_nine_defined_codes_with_scope_metadata()
    {
        Assert.Equal(9, DentalConditionCatalog.All.Count);
        Assert.Equal(9, Enum.GetValues<DentalConditionCode>().Length);
        Assert.All(DentalConditionCatalog.All, definition => Assert.Equal(definition.Code, DentalConditionCatalog.Get(definition.Code).Code));
        Assert.Throws<ArgumentOutOfRangeException>(() => DentalConditionCatalog.Get((DentalConditionCode)999));
        Assert.Throws<ArgumentException>(() => Register(DentalConditionCode.Healthy, 16, DentalSurface.Oclusal));
        Assert.Throws<ArgumentException>(() => Register(DentalConditionCode.Crown, 16, DentalSurface.Oclusal));
        Assert.Throws<ArgumentException>(() => Register(DentalConditionCode.Missing, 16, DentalSurface.Oclusal));
        Assert.Throws<ArgumentException>(() => Register(DentalConditionCode.Sealant, 16));
    }

    [Fact]
    public void New_condition_is_active_and_has_immutable_origin_history_and_optional_notes()
    {
        var odontogram = CreateOdontogram();
        var result = odontogram.RecordClinicalChanges([new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Oclusal,
            "  Lesión observada  ")], [], EntryId, ActorId, DateTimeOffset.Parse("2026-01-02T03:04:05-03:00"));
        var condition = Assert.Single(result.CreatedConditions);
        var initial = Assert.Single(condition.StatusHistory);

        Assert.Equal(DentalConditionStatus.Active, condition.Status);
        Assert.Equal("Lesión observada", condition.Notes);
        Assert.Equal(EntryId, condition.OriginClinicalEntryId);
        Assert.Null(condition.ResolvedClinicalEntryId);
        Assert.Null(initial.PreviousStatus);
        Assert.Equal(DentalConditionStatus.Active, initial.NewStatus);
        Assert.Equal(EntryId, initial.ClinicalEntryId);
        Assert.Equal(ActorId, initial.ChangedByUserId);
        Assert.Equal(TimeSpan.Zero, initial.ChangedAt.Offset);
        Assert.Null(typeof(DentalConditionStatusHistory).GetProperty(nameof(initial.NewStatus))!.SetMethod);
    }

    [Fact]
    public void Resolve_preserves_condition_and_records_terminal_transition()
    {
        var odontogram = CreateOdontogram();
        var condition = Register(odontogram, DentalConditionCode.Caries, 16, DentalSurface.Oclusal);
        var resolvedByEntryId = Guid.NewGuid();

        var result = odontogram.RecordClinicalChanges([], [condition.Id], resolvedByEntryId, ActorId, DateTimeOffset.UtcNow);

        Assert.Same(condition, Assert.Single(result.ResolvedConditions));
        Assert.Equal(DentalConditionStatus.Resolved, condition.Status);
        Assert.Equal(resolvedByEntryId, condition.ResolvedClinicalEntryId);
        Assert.NotNull(condition.ResolvedAt);
        Assert.Equal(DentalConditionStatus.Active, condition.StatusHistory[1].PreviousStatus);
        Assert.Equal(DentalConditionStatus.Resolved, condition.StatusHistory[1].NewStatus);
        Assert.Equal(resolvedByEntryId, condition.StatusHistory[1].ClinicalEntryId);
        Assert.Throws<InvalidOperationException>(() => odontogram.RecordClinicalChanges([], [condition.Id], Guid.NewGuid(), ActorId, DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentOutOfRangeException>(() => DentalConditionCatalog.Get((DentalConditionCode)999));

        var replacement = Register(odontogram, DentalConditionCode.Caries, 16, DentalSurface.Oclusal);
        Assert.NotEqual(condition.Id, replacement.Id);
        Assert.Equal(DentalConditionStatus.Active, replacement.Status);
    }

    [Fact]
    public void Rejects_duplicate_scope_but_allows_different_surfaces()
    {
        var odontogram = CreateOdontogram();
        Register(odontogram, DentalConditionCode.Caries, 16, DentalSurface.Mesial);

        Register(odontogram, DentalConditionCode.Restoration, 16, DentalSurface.Oclusal);
        Assert.Throws<InvalidOperationException>(() => odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Fracture, ToothNumber.Create(16), DentalSurface.Mesial)], [], Guid.NewGuid(), ActorId, DateTimeOffset.UtcNow));
        Assert.Equal(2, odontogram.ActiveConditions.Count);
    }

    [Fact]
    public void Whole_tooth_registration_requires_explicit_surface_resolutions()
    {
        var odontogram = CreateOdontogram();
        var surfaceCondition = Register(odontogram, DentalConditionCode.Caries, 16, DentalSurface.Oclusal);

        Assert.Throws<InvalidOperationException>(() => odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Missing, ToothNumber.Create(16))], [], Guid.NewGuid(), ActorId, DateTimeOffset.UtcNow));
        var changed = odontogram.RecordClinicalChanges([new(DentalConditionCode.Missing, ToothNumber.Create(16))],
            [surfaceCondition.Id], Guid.NewGuid(), ActorId, DateTimeOffset.UtcNow);

        Assert.Equal(DentalConditionStatus.Resolved, surfaceCondition.Status);
        Assert.Equal(DentalConditionCode.Missing, Assert.Single(changed.CreatedConditions).Code);
        Assert.Single(odontogram.ActiveConditions);
    }

    [Fact]
    public void Localized_condition_auto_resolves_Healthy_only_and_reports_the_resolution()
    {
        var odontogram = CreateOdontogram();
        var healthy = Register(odontogram, DentalConditionCode.Healthy, 16);
        var entryId = Guid.NewGuid();
        var resolvedAt = DateTimeOffset.Parse("2026-02-03T04:05:06-03:00");

        var changed = odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Oclusal)], [], entryId, ActorId, resolvedAt);

        Assert.Contains(healthy, changed.ResolvedConditions);
        Assert.Equal(DentalConditionStatus.Resolved, healthy.Status);
        Assert.Equal(DentalConditionStatus.Resolved, healthy.StatusHistory[^1].NewStatus);
        Assert.Equal(DentalConditionStatus.Active, healthy.StatusHistory[^1].PreviousStatus);
        Assert.Equal(entryId, healthy.ResolvedClinicalEntryId);
        Assert.Equal(entryId, healthy.StatusHistory[^1].ClinicalEntryId);
        Assert.Equal(ActorId, healthy.StatusHistory[^1].ChangedByUserId);
        Assert.Equal(resolvedAt.ToUniversalTime(), healthy.StatusHistory[^1].ChangedAt);
        Assert.Single(odontogram.ActiveConditions);
    }

    [Theory]
    [InlineData(DentalConditionCode.Healthy, DentalConditionCode.Caries, 16, DentalSurface.Mesial, false)]
    [InlineData(DentalConditionCode.Healthy, DentalConditionCode.Caries, 16, DentalSurface.Mesial, true)]
    [InlineData(DentalConditionCode.Crown, DentalConditionCode.Restoration, 16, DentalSurface.Mesial, false)]
    [InlineData(DentalConditionCode.Crown, DentalConditionCode.Restoration, 16, DentalSurface.Mesial, true)]
    [InlineData(DentalConditionCode.Missing, DentalConditionCode.Restoration, 16, DentalSurface.Oclusal, false)]
    [InlineData(DentalConditionCode.Missing, DentalConditionCode.Restoration, 16, DentalSurface.Oclusal, true)]
    [InlineData(DentalConditionCode.Caries, DentalConditionCode.Restoration, 16, DentalSurface.Vestibular, false)]
    [InlineData(DentalConditionCode.Caries, DentalConditionCode.Restoration, 16, DentalSurface.Vestibular, true)]
    public void Mixed_whole_tooth_and_surface_conditions_are_rejected_in_either_order(
        DentalConditionCode wholeToothCode, DentalConditionCode surfaceCode, int tooth,
        DentalSurface surface, bool reverseOrder)
    {
        var odontogram = CreateOdontogram();
        var wholeTooth = new DentalConditionRegistration(wholeToothCode, ToothNumber.Create(tooth));
        var localized = new DentalConditionRegistration(surfaceCode, ToothNumber.Create(tooth), surface);
        DentalConditionRegistration[] registrations = reverseOrder
            ? [localized, wholeTooth]
            : [wholeTooth, localized];

        Assert.Throws<InvalidOperationException>(() => odontogram.RecordClinicalChanges(
            registrations, [], EntryId, ActorId, DateTimeOffset.UtcNow));

        Assert.Empty(odontogram.Conditions);
        Assert.Empty(odontogram.ActiveConditions);
    }

    [Fact]
    public void Invalid_mixed_batch_does_not_partially_mutate_existing_aggregate_state()
    {
        var odontogram = CreateOdontogram();
        var existing = Register(odontogram, DentalConditionCode.Healthy, 17);
        var originalUpdatedAt = odontogram.UpdatedAt;
        var originalHistoryCount = existing.StatusHistory.Count;

        Assert.Throws<InvalidOperationException>(() => odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Healthy, ToothNumber.Create(16)),
             new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Mesial)],
            [existing.Id], Guid.NewGuid(), ActorId, DateTimeOffset.UtcNow));

        Assert.Single(odontogram.Conditions);
        Assert.Same(existing, Assert.Single(odontogram.ActiveConditions));
        Assert.Equal(DentalConditionStatus.Active, existing.Status);
        Assert.Equal(originalHistoryCount, existing.StatusHistory.Count);
        Assert.Equal(originalUpdatedAt, odontogram.UpdatedAt);
    }

    [Fact]
    public void Localized_condition_does_not_auto_resolve_non_Healthy_whole_tooth_condition()
    {
        var odontogram = CreateOdontogram();
        var crown = Register(odontogram, DentalConditionCode.Crown, 16);

        Assert.Throws<InvalidOperationException>(() => odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Oclusal)], [], Guid.NewGuid(), ActorId, DateTimeOffset.UtcNow));
        Assert.Equal(DentalConditionStatus.Active, crown.Status);
        Assert.Single(odontogram.ActiveConditions);
    }

    [Fact]
    public void Batch_registration_is_atomic_when_a_later_registration_is_invalid()
    {
        var odontogram = CreateOdontogram();
        var originalUpdatedAt = odontogram.UpdatedAt;

        Assert.Throws<ArgumentException>(() => odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Mesial),
             new(DentalConditionCode.Sealant, ToothNumber.Create(17))], [], EntryId, ActorId, DateTimeOffset.UtcNow));

        Assert.Empty(odontogram.Conditions);
        Assert.Equal(originalUpdatedAt, odontogram.UpdatedAt);
    }

    [Fact]
    public void Healthy_and_Missing_are_whole_tooth_only_and_missing_rejects_active_surface_conditions()
    {
        var odontogram = CreateOdontogram();
        var activeSurface = Register(odontogram, DentalConditionCode.Sealant, 16, DentalSurface.Oclusal);
        Assert.Throws<InvalidOperationException>(() => odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Missing, ToothNumber.Create(16))], [], Guid.NewGuid(), ActorId, DateTimeOffset.UtcNow));
        Assert.Equal(DentalConditionStatus.Active, activeSurface.Status);
        Assert.Throws<ArgumentException>(() => Register(odontogram, DentalConditionCode.Healthy, 16, DentalSurface.Mesial));
    }

    [Fact]
    public void Dental_condition_exposes_no_public_property_setters()
    {
        Assert.All(typeof(DentalCondition).GetProperties(), property => Assert.False(property.SetMethod?.IsPublic ?? false));
    }

    [Fact]
    public void Registering_multiple_surfaces_creates_independent_conditions_in_one_result()
    {
        var odontogram = CreateOdontogram();

        var result = odontogram.RecordClinicalChanges(
            [new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Mesial),
             new(DentalConditionCode.Caries, ToothNumber.Create(16), DentalSurface.Distal)],
            [], EntryId, ActorId, DateTimeOffset.UtcNow);

        Assert.Equal(2, result.CreatedConditions.Count);
        Assert.Equal<DentalSurface?[]>([DentalSurface.Mesial, DentalSurface.Distal],
            result.CreatedConditions.Select(x => x.Surface).ToArray());
        Assert.NotEqual(result.CreatedConditions[0].Id, result.CreatedConditions[1].Id);
    }

    private static Odontogram CreateOdontogram()
    {
        var recordId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        return Odontogram.Rehydrate(Guid.NewGuid(), recordId, now, now);
    }

    private static DentalCondition Register(DentalConditionCode code, int tooth, DentalSurface? surface = null) =>
        Register(CreateOdontogram(), code, tooth, surface);

    private static DentalCondition Register(Odontogram odontogram, DentalConditionCode code, int tooth, DentalSurface? surface = null) =>
        Assert.Single(odontogram.RecordClinicalChanges(
            [new DentalConditionRegistration(code, ToothNumber.Create(tooth), surface)], [], EntryId, ActorId, DateTimeOffset.UtcNow).CreatedConditions);
}
