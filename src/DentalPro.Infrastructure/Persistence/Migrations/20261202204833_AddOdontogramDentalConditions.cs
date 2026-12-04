using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentalPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOdontogramDentalConditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DentalConditions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OdontogramId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToothNumber = table.Column<int>(type: "integer", nullable: false),
                    Surface = table.Column<string>(type: "text", nullable: true),
                    Code = table.Column<string>(type: "text", nullable: false),
                    Notes = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    OriginClinicalEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResolvedClinicalEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DentalConditions", x => x.Id);
                    table.CheckConstraint("CK_DentalConditions_CatalogScope", "(\"Code\" IN ('Healthy','Crown','Missing','Implant','Endodontics') AND \"Surface\" IS NULL)\nOR (\"Code\" = 'Sealant' AND \"Surface\" IS NOT NULL)\nOR \"Code\" IN ('Caries','Restoration','Fracture')");
                    table.CheckConstraint("CK_DentalConditions_Code", "\"Code\" IN ('Healthy','Caries','Restoration','Crown','Fracture','Missing','Implant','Endodontics','Sealant')");
                    table.CheckConstraint("CK_DentalConditions_FdiPermanent", "\"ToothNumber\" / 10 BETWEEN 1 AND 4 AND \"ToothNumber\" % 10 BETWEEN 1 AND 8");
                    table.CheckConstraint("CK_DentalConditions_Resolution", "(\"Status\" = 'Active' AND \"ResolvedAt\" IS NULL AND \"ResolvedClinicalEntryId\" IS NULL)\nOR (\"Status\" = 'Resolved' AND \"ResolvedAt\" IS NOT NULL\n    AND \"ResolvedClinicalEntryId\" IS NOT NULL AND \"ResolvedAt\" >= \"CreatedAt\")");
                    table.CheckConstraint("CK_DentalConditions_Status", "\"Status\" IN ('Active','Resolved')");
                    table.CheckConstraint("CK_DentalConditions_Surface", "\"Surface\" IS NULL OR \"Surface\" IN ('Mesial','Distal','Vestibular','Palatina','Lingual','Incisal','Oclusal')");
                    table.CheckConstraint("CK_DentalConditions_SurfaceAnatomy", "\"Surface\" IS NULL\nOR \"Surface\" IN ('Mesial','Distal','Vestibular')\nOR (\"Surface\" = 'Palatina' AND \"ToothNumber\" / 10 IN (1,2))\nOR (\"Surface\" = 'Lingual' AND \"ToothNumber\" / 10 IN (3,4))\nOR (\"Surface\" = 'Incisal' AND \"ToothNumber\" % 10 BETWEEN 1 AND 3)\nOR (\"Surface\" = 'Oclusal' AND \"ToothNumber\" % 10 BETWEEN 4 AND 8)");
                    table.ForeignKey(
                        name: "FK_DentalConditions_ClinicalEntries_OriginClinicalEntryId",
                        column: x => x.OriginClinicalEntryId,
                        principalTable: "ClinicalEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DentalConditions_ClinicalEntries_ResolvedClinicalEntryId",
                        column: x => x.ResolvedClinicalEntryId,
                        principalTable: "ClinicalEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DentalConditions_Odontograms_OdontogramId",
                        column: x => x.OdontogramId,
                        principalTable: "Odontograms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DentalConditionStatusHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DentalConditionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousStatus = table.Column<string>(type: "text", nullable: true),
                    NewStatus = table.Column<string>(type: "text", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    ClinicalEntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DentalConditionStatusHistory", x => x.Id);
                    table.CheckConstraint("CK_DentalConditionStatusHistory_StatusValues", "(\"PreviousStatus\" IS NULL OR \"PreviousStatus\" IN ('Active','Resolved'))\nAND \"NewStatus\" IN ('Active','Resolved')");
                    table.CheckConstraint("CK_DentalConditionStatusHistory_Transition", "(\"PreviousStatus\" IS NULL AND \"NewStatus\" = 'Active')\nOR (\"PreviousStatus\" IS NOT NULL AND \"PreviousStatus\" = 'Active' AND \"NewStatus\" = 'Resolved')");
                    table.ForeignKey(
                        name: "FK_DentalConditionStatusHistory_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DentalConditionStatusHistory_ClinicalEntries_ClinicalEntryId",
                        column: x => x.ClinicalEntryId,
                        principalTable: "ClinicalEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DentalConditionStatusHistory_DentalConditions_DentalConditionId",
                        column: x => x.DentalConditionId,
                        principalTable: "DentalConditions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DentalConditions_OdontogramId",
                table: "DentalConditions",
                column: "OdontogramId");

            migrationBuilder.CreateIndex(
                name: "IX_DentalConditions_OriginClinicalEntryId",
                table: "DentalConditions",
                column: "OriginClinicalEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_DentalConditions_ResolvedClinicalEntryId",
                table: "DentalConditions",
                column: "ResolvedClinicalEntryId",
                filter: "\"ResolvedClinicalEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_DentalConditions_ActiveSurface",
                table: "DentalConditions",
                columns: new[] { "OdontogramId", "ToothNumber", "Surface" },
                unique: true,
                filter: "\"Status\" = 'Active' AND \"Surface\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_DentalConditions_ActiveWholeTooth",
                table: "DentalConditions",
                columns: new[] { "OdontogramId", "ToothNumber" },
                unique: true,
                filter: "\"Status\" = 'Active' AND \"Surface\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DentalConditionStatusHistory_ChangedByUserId",
                table: "DentalConditionStatusHistory",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DentalConditionStatusHistory_ClinicalEntryId",
                table: "DentalConditionStatusHistory",
                column: "ClinicalEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_DentalConditionStatusHistory_Condition_ChangedAt",
                table: "DentalConditionStatusHistory",
                columns: new[] { "DentalConditionId", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_DentalConditionStatusHistory_Condition_NewStatus",
                table: "DentalConditionStatusHistory",
                columns: new[] { "DentalConditionId", "NewStatus" },
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION "PreventDentalConditionStatusHistoryMutation"()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    RAISE EXCEPTION 'Dental condition status history is immutable.'
                        USING ERRCODE = '55000';
                END;
                $$;

                CREATE TRIGGER "TR_DentalConditionStatusHistory_Immutable"
                BEFORE UPDATE OR DELETE ON "DentalConditionStatusHistory"
                FOR EACH ROW EXECUTE FUNCTION "PreventDentalConditionStatusHistoryMutation"();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "TR_DentalConditionStatusHistory_Immutable" ON "DentalConditionStatusHistory";
                DROP FUNCTION IF EXISTS "PreventDentalConditionStatusHistoryMutation"();
                """);

            migrationBuilder.DropTable(
                name: "DentalConditionStatusHistory");

            migrationBuilder.DropTable(
                name: "DentalConditions");
        }
    }
}
