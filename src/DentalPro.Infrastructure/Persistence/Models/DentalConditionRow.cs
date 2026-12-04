using DentalPro.Domain.Patients;
using DentalPro.Infrastructure.Identity;

namespace DentalPro.Infrastructure.Persistence.Models;

public sealed class DentalConditionRow
{
    public Guid Id { get; set; }
    public Guid OdontogramId { get; set; }
    public int ToothNumber { get; set; }
    public DentalSurface? Surface { get; set; }
    public DentalConditionCode Code { get; set; }
    public string? Notes { get; set; }
    public DentalConditionStatus Status { get; set; }
    public Guid OriginClinicalEntryId { get; set; }
    public Guid? ResolvedClinicalEntryId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public OdontogramRow Odontogram { get; set; } = null!;
    public ClinicalEntryRow OriginClinicalEntry { get; set; } = null!;
    public ClinicalEntryRow? ResolvedClinicalEntry { get; set; }
    public List<DentalConditionStatusHistoryRow> StatusHistory { get; set; } = [];
}

public sealed class DentalConditionStatusHistoryRow
{
    public Guid Id { get; set; }
    public Guid DentalConditionId { get; set; }
    public DentalConditionStatus? PreviousStatus { get; set; }
    public DentalConditionStatus NewStatus { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public Guid ClinicalEntryId { get; set; }
    public Guid ChangedByUserId { get; set; }
    public DentalConditionRow DentalCondition { get; set; } = null!;
    public ClinicalEntryRow ClinicalEntry { get; set; } = null!;
    public ApplicationUser ChangedByUser { get; set; } = null!;
}
