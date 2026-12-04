using DentalPro.Domain.Treatments;

namespace DentalPro.Domain.Patients;

public enum DentalConditionCode
{
    Healthy,
    Caries,
    Restoration,
    Crown,
    Fracture,
    Missing,
    Implant,
    Endodontics,
    Sealant
}

public sealed record DentalConditionDefinition(
    DentalConditionCode Code,
    string Description,
    bool AllowsWholeTooth,
    bool AllowsSurface,
    bool RequiresWholeTooth);

public static class DentalConditionCatalog
{
    private static readonly IReadOnlyDictionary<DentalConditionCode, DentalConditionDefinition> Definitions =
        new Dictionary<DentalConditionCode, DentalConditionDefinition>
        {
            [DentalConditionCode.Healthy] = new(DentalConditionCode.Healthy, "Pieza sana", true, false, true),
            [DentalConditionCode.Caries] = new(DentalConditionCode.Caries, "Caries", true, true, false),
            [DentalConditionCode.Restoration] = new(DentalConditionCode.Restoration, "Restauración", true, true, false),
            [DentalConditionCode.Crown] = new(DentalConditionCode.Crown, "Corona", true, false, true),
            [DentalConditionCode.Fracture] = new(DentalConditionCode.Fracture, "Fractura", true, true, false),
            [DentalConditionCode.Missing] = new(DentalConditionCode.Missing, "Pieza ausente", true, false, true),
            [DentalConditionCode.Implant] = new(DentalConditionCode.Implant, "Implante", true, false, true),
            [DentalConditionCode.Endodontics] = new(DentalConditionCode.Endodontics, "Tratamiento endodóntico", true, false, true),
            [DentalConditionCode.Sealant] = new(DentalConditionCode.Sealant, "Sellador", false, true, false)
        };

    public static IReadOnlyCollection<DentalConditionDefinition> All => Definitions.Values.ToArray();

    public static DentalConditionDefinition Get(DentalConditionCode code) =>
        Definitions.TryGetValue(code, out var definition)
            ? definition
            : throw new ArgumentOutOfRangeException(nameof(code), code, "Dental condition code is not in the catalog.");

    public static void Validate(DentalConditionCode code, ToothNumber tooth, DentalSurface? surface)
    {
        tooth.EnsureValid();
        var definition = Get(code);
        if (surface is null)
        {
            if (!definition.AllowsWholeTooth)
                throw new ArgumentException($"Condition {code} requires a surface.", nameof(surface));
            return;
        }

        if (!definition.AllowsSurface || definition.RequiresWholeTooth)
            throw new ArgumentException($"Condition {code} does not allow a surface.", nameof(surface));
        DentalSurfaceRules.ValidateFor(surface.Value, tooth);
    }
}
