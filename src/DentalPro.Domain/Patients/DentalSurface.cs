using DentalPro.Domain.Treatments;

namespace DentalPro.Domain.Patients;

public enum DentalSurface
{
    Mesial,
    Distal,
    Vestibular,
    Palatina,
    Lingual,
    Incisal,
    Oclusal
}

public static class DentalSurfaceRules
{
    public static bool IsValidFor(DentalSurface surface, ToothNumber tooth)
    {
        if (!Enum.IsDefined(surface)) return false;
        try { tooth.EnsureValid(); }
        catch (ArgumentOutOfRangeException) { return false; }

        return surface switch
        {
            DentalSurface.Palatina => tooth.IsMaxilla,
            DentalSurface.Lingual => tooth.IsMandible,
            DentalSurface.Incisal => tooth.Position is >= 1 and <= 3,
            DentalSurface.Oclusal => tooth.Position is >= 4 and <= 8,
            DentalSurface.Mesial or DentalSurface.Distal or DentalSurface.Vestibular => true,
            _ => false
        };
    }

    public static void ValidateFor(DentalSurface surface, ToothNumber tooth)
    {
        if (!IsValidFor(surface, tooth))
            throw new ArgumentException($"Surface {surface} is not anatomically valid for FDI tooth {tooth.Value}.", nameof(surface));
    }
}
