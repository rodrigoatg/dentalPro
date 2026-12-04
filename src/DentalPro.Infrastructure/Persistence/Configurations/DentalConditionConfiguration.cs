using DentalPro.Domain.Patients;
using DentalPro.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DentalPro.Infrastructure.Persistence.Configurations;

public sealed class DentalConditionConfiguration : IEntityTypeConfiguration<DentalConditionRow>
{
    public void Configure(EntityTypeBuilder<DentalConditionRow> builder)
    {
        builder.ToTable("DentalConditions", table =>
        {
            table.HasCheckConstraint("CK_DentalConditions_Code",
                "\"Code\" IN ('Healthy','Caries','Restoration','Crown','Fracture','Missing','Implant','Endodontics','Sealant')");
            table.HasCheckConstraint("CK_DentalConditions_Status", "\"Status\" IN ('Active','Resolved')");
            table.HasCheckConstraint("CK_DentalConditions_FdiPermanent",
                "\"ToothNumber\" / 10 BETWEEN 1 AND 4 AND \"ToothNumber\" % 10 BETWEEN 1 AND 8");
            table.HasCheckConstraint("CK_DentalConditions_Surface",
                "\"Surface\" IS NULL OR \"Surface\" IN ('Mesial','Distal','Vestibular','Palatina','Lingual','Incisal','Oclusal')");
            table.HasCheckConstraint("CK_DentalConditions_SurfaceAnatomy", """
                "Surface" IS NULL
                OR "Surface" IN ('Mesial','Distal','Vestibular')
                OR ("Surface" = 'Palatina' AND "ToothNumber" / 10 IN (1,2))
                OR ("Surface" = 'Lingual' AND "ToothNumber" / 10 IN (3,4))
                OR ("Surface" = 'Incisal' AND "ToothNumber" % 10 BETWEEN 1 AND 3)
                OR ("Surface" = 'Oclusal' AND "ToothNumber" % 10 BETWEEN 4 AND 8)
                """);
            table.HasCheckConstraint("CK_DentalConditions_CatalogScope", """
                ("Code" IN ('Healthy','Crown','Missing','Implant','Endodontics') AND "Surface" IS NULL)
                OR ("Code" = 'Sealant' AND "Surface" IS NOT NULL)
                OR "Code" IN ('Caries','Restoration','Fracture')
                """);
            table.HasCheckConstraint("CK_DentalConditions_Resolution", """
                ("Status" = 'Active' AND "ResolvedAt" IS NULL AND "ResolvedClinicalEntryId" IS NULL)
                OR ("Status" = 'Resolved' AND "ResolvedAt" IS NOT NULL
                    AND "ResolvedClinicalEntryId" IS NOT NULL AND "ResolvedAt" >= "CreatedAt")
                """);
        });

        builder.HasKey(condition => condition.Id).HasName("PK_DentalConditions");
        builder.Property(condition => condition.Id).HasColumnType("uuid").ValueGeneratedNever();
        builder.Property(condition => condition.OdontogramId).HasColumnType("uuid").IsRequired();
        builder.Property(condition => condition.ToothNumber).HasColumnType("integer").IsRequired();
        builder.Property(condition => condition.Surface).HasConversion<string>().HasColumnType("text");
        builder.Property(condition => condition.Code).HasConversion<string>().HasColumnType("text").IsRequired();
        builder.Property(condition => condition.Notes).HasColumnType("text");
        builder.Property(condition => condition.Status).HasConversion<string>().HasColumnType("text").IsRequired();
        builder.Property(condition => condition.OriginClinicalEntryId).HasColumnType("uuid").IsRequired();
        builder.Property(condition => condition.ResolvedClinicalEntryId).HasColumnType("uuid");
        builder.Property(condition => condition.CreatedAt).HasColumnType("timestamptz").IsRequired();
        builder.Property(condition => condition.ResolvedAt).HasColumnType("timestamptz");

        builder.HasOne(condition => condition.OriginClinicalEntry).WithMany()
            .HasForeignKey(condition => condition.OriginClinicalEntryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_DentalConditions_ClinicalEntries_OriginClinicalEntryId");
        builder.HasOne(condition => condition.ResolvedClinicalEntry).WithMany()
            .HasForeignKey(condition => condition.ResolvedClinicalEntryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_DentalConditions_ClinicalEntries_ResolvedClinicalEntryId");
        builder.HasMany(condition => condition.StatusHistory).WithOne(history => history.DentalCondition)
            .HasForeignKey(history => history.DentalConditionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_DentalConditionStatusHistory_DentalConditions_DentalConditionId");

        builder.HasIndex(condition => condition.OdontogramId)
            .HasDatabaseName("IX_DentalConditions_OdontogramId");
        builder.HasIndex(condition => condition.OriginClinicalEntryId)
            .HasDatabaseName("IX_DentalConditions_OriginClinicalEntryId");
        builder.HasIndex(condition => condition.ResolvedClinicalEntryId)
            .HasDatabaseName("IX_DentalConditions_ResolvedClinicalEntryId")
            .HasFilter("\"ResolvedClinicalEntryId\" IS NOT NULL");
        builder.HasIndex(condition => new { condition.OdontogramId, condition.ToothNumber })
            .IsUnique()
            .HasDatabaseName("UX_DentalConditions_ActiveWholeTooth")
            .HasFilter("\"Status\" = 'Active' AND \"Surface\" IS NULL");
        builder.HasIndex(condition => new { condition.OdontogramId, condition.ToothNumber, condition.Surface })
            .IsUnique()
            .HasDatabaseName("UX_DentalConditions_ActiveSurface")
            .HasFilter("\"Status\" = 'Active' AND \"Surface\" IS NOT NULL");
    }
}

public sealed class DentalConditionStatusHistoryConfiguration : IEntityTypeConfiguration<DentalConditionStatusHistoryRow>
{
    public void Configure(EntityTypeBuilder<DentalConditionStatusHistoryRow> builder)
    {
        builder.ToTable("DentalConditionStatusHistory", table =>
        {
            table.HasCheckConstraint("CK_DentalConditionStatusHistory_Transition", """
                ("PreviousStatus" IS NULL AND "NewStatus" = 'Active')
                OR ("PreviousStatus" IS NOT NULL AND "PreviousStatus" = 'Active' AND "NewStatus" = 'Resolved')
                """);
            table.HasCheckConstraint("CK_DentalConditionStatusHistory_StatusValues", """
                ("PreviousStatus" IS NULL OR "PreviousStatus" IN ('Active','Resolved'))
                AND "NewStatus" IN ('Active','Resolved')
                """);
        });

        builder.HasKey(history => history.Id).HasName("PK_DentalConditionStatusHistory");
        builder.Property(history => history.Id).HasColumnType("uuid").ValueGeneratedNever();
        builder.Property(history => history.DentalConditionId).HasColumnType("uuid").IsRequired();
        builder.Property(history => history.PreviousStatus).HasConversion<string>().HasColumnType("text");
        builder.Property(history => history.NewStatus).HasConversion<string>().HasColumnType("text").IsRequired();
        builder.Property(history => history.ChangedAt).HasColumnType("timestamptz").IsRequired();
        builder.Property(history => history.ClinicalEntryId).HasColumnType("uuid").IsRequired();
        builder.Property(history => history.ChangedByUserId).HasColumnType("uuid").IsRequired();

        builder.HasOne(history => history.ClinicalEntry).WithMany()
            .HasForeignKey(history => history.ClinicalEntryId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_DentalConditionStatusHistory_ClinicalEntries_ClinicalEntryId");
        builder.HasOne(history => history.ChangedByUser).WithMany()
            .HasForeignKey(history => history.ChangedByUserId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_DentalConditionStatusHistory_AspNetUsers_ChangedByUserId");

        builder.HasIndex(history => new { history.DentalConditionId, history.ChangedAt })
            .HasDatabaseName("IX_DentalConditionStatusHistory_Condition_ChangedAt");
        builder.HasIndex(history => history.ClinicalEntryId)
            .HasDatabaseName("IX_DentalConditionStatusHistory_ClinicalEntryId");
        builder.HasIndex(history => history.ChangedByUserId)
            .HasDatabaseName("IX_DentalConditionStatusHistory_ChangedByUserId");
        builder.HasIndex(history => new { history.DentalConditionId, history.NewStatus })
            .IsUnique()
            .HasDatabaseName("UX_DentalConditionStatusHistory_Condition_NewStatus");
    }
}
