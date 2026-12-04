using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DentalPro.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDentalConditionIntegrityGuards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION "ProtectDentalConditionMutation"()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF TG_OP IN ('DELETE', 'TRUNCATE') THEN
                        RAISE EXCEPTION 'Dental conditions are immutable and cannot be deleted.'
                            USING ERRCODE = '55000';
                    END IF;

                    IF OLD."Status" IS DISTINCT FROM 'Active'
                        OR NEW."Status" IS DISTINCT FROM 'Resolved' THEN
                        RAISE EXCEPTION 'The only permitted dental condition update is Active to Resolved.'
                            USING ERRCODE = '55000';
                    END IF;

                    IF NEW."Id" IS DISTINCT FROM OLD."Id"
                        OR NEW."OdontogramId" IS DISTINCT FROM OLD."OdontogramId"
                        OR NEW."ToothNumber" IS DISTINCT FROM OLD."ToothNumber"
                        OR NEW."Surface" IS DISTINCT FROM OLD."Surface"
                        OR NEW."Code" IS DISTINCT FROM OLD."Code"
                        OR NEW."Notes" IS DISTINCT FROM OLD."Notes"
                        OR NEW."OriginClinicalEntryId" IS DISTINCT FROM OLD."OriginClinicalEntryId"
                        OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt" THEN
                        RAISE EXCEPTION 'Original dental condition data is immutable.'
                            USING ERRCODE = '55000';
                    END IF;

                    IF OLD."ResolvedClinicalEntryId" IS NOT NULL
                        OR OLD."ResolvedAt" IS NOT NULL
                        OR NEW."ResolvedClinicalEntryId" IS NULL
                        OR NEW."ResolvedAt" IS NULL THEN
                        RAISE EXCEPTION 'A dental condition resolution must be set exactly once.'
                            USING ERRCODE = '55000';
                    END IF;

                    RETURN NEW;
                END;
                $$;

                CREATE FUNCTION "ValidateDentalConditionHistoryConsistency"()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                DECLARE
                    condition_id uuid;
                    current_condition "DentalConditions"%ROWTYPE;
                    initial_count bigint;
                    resolution_count bigint;
                    initial_matches boolean;
                    resolution_matches boolean;
                BEGIN
                    IF TG_TABLE_NAME = 'DentalConditions' THEN
                        condition_id := NEW."Id";
                    ELSE
                        condition_id := NEW."DentalConditionId";
                    END IF;

                    SELECT * INTO current_condition
                    FROM "DentalConditions"
                    WHERE "Id" = condition_id;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'Dental condition % does not exist at transaction commit.', condition_id
                            USING ERRCODE = '23514';
                    END IF;

                    SELECT
                        COUNT(*) FILTER (WHERE "PreviousStatus" IS NULL AND "NewStatus" = 'Active'),
                        COUNT(*) FILTER (WHERE "PreviousStatus" = 'Active' AND "NewStatus" = 'Resolved'),
                        BOOL_OR("ClinicalEntryId" = current_condition."OriginClinicalEntryId"
                            AND "ChangedAt" = current_condition."CreatedAt")
                            FILTER (WHERE "PreviousStatus" IS NULL AND "NewStatus" = 'Active'),
                        BOOL_OR("ClinicalEntryId" = current_condition."ResolvedClinicalEntryId"
                            AND "ChangedAt" = current_condition."ResolvedAt")
                            FILTER (WHERE "PreviousStatus" = 'Active' AND "NewStatus" = 'Resolved')
                    INTO initial_count, resolution_count, initial_matches, resolution_matches
                    FROM "DentalConditionStatusHistory"
                    WHERE "DentalConditionId" = condition_id;

                    IF current_condition."Status" = 'Active' THEN
                        IF initial_count <> 1 OR resolution_count <> 0
                            OR initial_matches IS DISTINCT FROM TRUE THEN
                            RAISE EXCEPTION 'Active dental condition % must have exactly one matching initial event and no resolution event.', condition_id
                                USING ERRCODE = '23514';
                        END IF;
                    ELSIF current_condition."Status" = 'Resolved' THEN
                        IF initial_count <> 1 OR resolution_count <> 1
                            OR initial_matches IS DISTINCT FROM TRUE
                            OR resolution_matches IS DISTINCT FROM TRUE THEN
                            RAISE EXCEPTION 'Resolved dental condition % must have exactly one matching initial event and one matching resolution event.', condition_id
                                USING ERRCODE = '23514';
                        END IF;
                    ELSE
                        RAISE EXCEPTION 'Dental condition % has an unsupported current status.', condition_id
                            USING ERRCODE = '23514';
                    END IF;

                    RETURN NULL;
                END;
                $$;

                CREATE TRIGGER "TR_DentalConditions_ProtectMutation"
                BEFORE UPDATE OR DELETE ON "DentalConditions"
                FOR EACH ROW EXECUTE FUNCTION "ProtectDentalConditionMutation"();

                CREATE TRIGGER "TR_DentalConditions_ProtectTruncate"
                BEFORE TRUNCATE ON "DentalConditions"
                FOR EACH STATEMENT EXECUTE FUNCTION "ProtectDentalConditionMutation"();

                CREATE TRIGGER "TR_DentalConditionStatusHistory_ProtectTruncate"
                BEFORE TRUNCATE ON "DentalConditionStatusHistory"
                FOR EACH STATEMENT EXECUTE FUNCTION "PreventDentalConditionStatusHistoryMutation"();

                CREATE CONSTRAINT TRIGGER "CT_DentalConditions_HistoryConsistency"
                AFTER INSERT OR UPDATE ON "DentalConditions"
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION "ValidateDentalConditionHistoryConsistency"();

                CREATE CONSTRAINT TRIGGER "CT_DentalConditionStatusHistory_HistoryConsistency"
                AFTER INSERT ON "DentalConditionStatusHistory"
                DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION "ValidateDentalConditionHistoryConsistency"();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "CT_DentalConditions_HistoryConsistency" ON "DentalConditions";
                DROP TRIGGER IF EXISTS "CT_DentalConditionStatusHistory_HistoryConsistency" ON "DentalConditionStatusHistory";
                DROP TRIGGER IF EXISTS "TR_DentalConditions_ProtectMutation" ON "DentalConditions";
                DROP TRIGGER IF EXISTS "TR_DentalConditions_ProtectTruncate" ON "DentalConditions";
                DROP TRIGGER IF EXISTS "TR_DentalConditionStatusHistory_ProtectTruncate" ON "DentalConditionStatusHistory";
                DROP FUNCTION IF EXISTS "ValidateDentalConditionHistoryConsistency"();
                DROP FUNCTION IF EXISTS "ProtectDentalConditionMutation"();
                """);
        }
    }
}
