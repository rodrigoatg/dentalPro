using DentalPro.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace DentalPro.IntegrationTests;

public sealed class DentalConditionMigrationTests
{
    [Fact]
    public void Up_adds_only_dental_condition_tables_with_restricted_foreign_keys_and_immutable_history()
    {
        var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        new InspectableMigration().ApplyUp(builder);

        var created = builder.Operations.OfType<CreateTableOperation>().ToArray();
        Assert.True(new[] { "DentalConditionStatusHistory", "DentalConditions" }
            .ToHashSet(StringComparer.Ordinal).SetEquals(created.Select(item => item.Name)));
        var foreignKeys = created.SelectMany(table => table.ForeignKeys).ToArray();
        Assert.NotEmpty(foreignKeys);
        Assert.All(foreignKeys, fk => Assert.Equal(ReferentialAction.Restrict, fk.OnDelete));
        Assert.Contains(foreignKeys, fk => fk.PrincipalTable == "Odontograms");
        Assert.Contains(foreignKeys, fk => fk.PrincipalTable == "ClinicalEntries");
        Assert.Contains(foreignKeys, fk => fk.PrincipalTable == "AspNetUsers");

        var condition = created.Single(table => table.Name == "DentalConditions");
        Assert.Contains(condition.CheckConstraints, check => check.Name == "CK_DentalConditions_FdiPermanent");
        Assert.Contains(condition.CheckConstraints, check => check.Name == "CK_DentalConditions_SurfaceAnatomy");
        Assert.Contains(condition.CheckConstraints, check => check.Name == "CK_DentalConditions_CatalogScope");
        Assert.Contains(condition.CheckConstraints, check => check.Name == "CK_DentalConditions_Resolution");

        var sql = string.Join("\n", builder.Operations.OfType<SqlOperation>().Select(item => item.Sql));
        Assert.Contains("TR_DentalConditionStatusHistory_Immutable", sql, StringComparison.Ordinal);
        Assert.Contains("BEFORE UPDATE OR DELETE ON \"DentalConditionStatusHistory\"", sql, StringComparison.Ordinal);
        Assert.Contains("ERRCODE = '55000'", sql, StringComparison.Ordinal);
        Assert.DoesNotContain(builder.Operations.OfType<DropTableOperation>(), _ => true);
        Assert.DoesNotContain(builder.Operations.OfType<AlterTableOperation>(), _ => true);
    }

    [Fact]
    public void Down_drops_only_new_tables_and_the_history_guard()
    {
        var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        new InspectableMigration().ApplyDown(builder);

        Assert.True(new[] { "DentalConditionStatusHistory", "DentalConditions" }
            .ToHashSet(StringComparer.Ordinal).SetEquals(
                builder.Operations.OfType<DropTableOperation>().Select(item => item.Name)));
        Assert.DoesNotContain(builder.Operations.OfType<DropTableOperation>(), item =>
            item.Name is "Odontograms" or "ClinicalEntries" or "MedicalRecords" or "Patients");
        var sql = string.Join("\n", builder.Operations.OfType<SqlOperation>().Select(item => item.Sql));
        Assert.Contains("DROP TRIGGER IF EXISTS \"TR_DentalConditionStatusHistory_Immutable\"", sql, StringComparison.Ordinal);
        Assert.Contains("DROP FUNCTION IF EXISTS \"PreventDentalConditionStatusHistoryMutation\"()", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Integrity_guard_migration_adds_only_protection_functions_and_deferred_triggers()
    {
        var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        new IntegrityGuardMigration().ApplyUp(builder);

        Assert.DoesNotContain(builder.Operations.OfType<CreateTableOperation>(), _ => true);
        Assert.DoesNotContain(builder.Operations.OfType<DropTableOperation>(), _ => true);
        var sql = string.Join("\n", builder.Operations.OfType<SqlOperation>().Select(item => item.Sql));
        Assert.Contains("CREATE FUNCTION \"ProtectDentalConditionMutation\"()", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE FUNCTION \"ValidateDentalConditionHistoryConsistency\"()", sql, StringComparison.Ordinal);
        Assert.Contains("BEFORE UPDATE OR DELETE ON \"DentalConditions\"", sql, StringComparison.Ordinal);
        Assert.Contains("BEFORE TRUNCATE ON \"DentalConditions\"", sql, StringComparison.Ordinal);
        Assert.Contains("BEFORE TRUNCATE ON \"DentalConditionStatusHistory\"", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE CONSTRAINT TRIGGER \"CT_DentalConditions_HistoryConsistency\"", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE CONSTRAINT TRIGGER \"CT_DentalConditionStatusHistory_HistoryConsistency\"", sql, StringComparison.Ordinal);
        Assert.Equal(2, CountOccurrences(sql, "DEFERRABLE INITIALLY DEFERRED"));
        Assert.Contains("AFTER INSERT OR UPDATE ON \"DentalConditions\"", sql, StringComparison.Ordinal);
        Assert.Contains("AFTER INSERT ON \"DentalConditionStatusHistory\"", sql, StringComparison.Ordinal);
        Assert.Contains("initial_count <> 1 OR resolution_count <> 0", sql, StringComparison.Ordinal);
        Assert.Contains("initial_count <> 1 OR resolution_count <> 1", sql, StringComparison.Ordinal);
        Assert.Contains("ResolvedClinicalEntryId", sql, StringComparison.Ordinal);
        Assert.Contains("ResolvedAt", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Integrity_guard_down_drops_only_its_own_triggers_and_functions()
    {
        var builder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
        new IntegrityGuardMigration().ApplyDown(builder);

        Assert.DoesNotContain(builder.Operations.OfType<CreateTableOperation>(), _ => true);
        Assert.DoesNotContain(builder.Operations.OfType<DropTableOperation>(), _ => true);
        var sql = string.Join("\n", builder.Operations.OfType<SqlOperation>().Select(item => item.Sql));
        Assert.Contains("DROP TRIGGER IF EXISTS \"CT_DentalConditions_HistoryConsistency\"", sql, StringComparison.Ordinal);
        Assert.Contains("DROP TRIGGER IF EXISTS \"CT_DentalConditionStatusHistory_HistoryConsistency\"", sql, StringComparison.Ordinal);
        Assert.Contains("DROP TRIGGER IF EXISTS \"TR_DentalConditions_ProtectMutation\"", sql, StringComparison.Ordinal);
        Assert.Contains("DROP TRIGGER IF EXISTS \"TR_DentalConditions_ProtectTruncate\"", sql, StringComparison.Ordinal);
        Assert.Contains("DROP TRIGGER IF EXISTS \"TR_DentalConditionStatusHistory_ProtectTruncate\"", sql, StringComparison.Ordinal);
        Assert.Contains("DROP FUNCTION IF EXISTS \"ValidateDentalConditionHistoryConsistency\"()", sql, StringComparison.Ordinal);
        Assert.Contains("DROP FUNCTION IF EXISTS \"ProtectDentalConditionMutation\"()", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("PreventDentalConditionStatusHistoryMutation", sql, StringComparison.Ordinal);
    }

    private static int CountOccurrences(string source, string value) =>
        (source.Length - source.Replace(value, string.Empty, StringComparison.Ordinal).Length) / value.Length;

    private sealed class InspectableMigration : AddOdontogramDentalConditions
    {
        public void ApplyUp(MigrationBuilder builder) => Up(builder);
        public void ApplyDown(MigrationBuilder builder) => Down(builder);
    }

    private sealed class IntegrityGuardMigration : AddDentalConditionIntegrityGuards
    {
        public void ApplyUp(MigrationBuilder builder) => Up(builder);
        public void ApplyDown(MigrationBuilder builder) => Down(builder);
    }
}
