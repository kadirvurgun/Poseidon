using System.Reflection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Poseidon.Persistence.Tests;

public sealed class MigrationRollbackTests
{
    // A rollback that drops a foreign key its own Up never created removes it from another module for good.
    [Fact]
    public void A_rollback_drops_only_foreign_keys_of_its_own_migration()
    {
        var foreign = new List<string>();
        foreach (var type in typeof(PoseidonDbContext).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Migration)) && !t.IsAbstract))
        {
            var migration = (Migration)Activator.CreateInstance(type)!; migration.ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL";
            var own = migration.UpOperations.OfType<AddForeignKeyOperation>().Concat(migration.UpOperations.OfType<CreateTableOperation>().SelectMany(t => t.ForeignKeys))
                .Select(k => (k.Schema, k.Table, k.Name)).ToHashSet();
            IReadOnlyList<MigrationOperation> down;
            // A few protected migrations refuse a rollback on purpose.
            try { down = migration.DownOperations; } catch (NotSupportedException) { continue; }
            foreign.AddRange(down.OfType<DropForeignKeyOperation>().Where(k => !own.Contains((k.Schema, k.Table, k.Name)))
                .Select(k => $"{type.GetCustomAttribute<MigrationAttribute>()!.Id}: {k.Schema}.{k.Table} {k.Name}"));
        }
        Assert.Empty(foreign);
    }

    [Fact]
    public void The_guards_of_wave_7_exist_in_the_database_and_a_rollback_keeps_the_earlier_ones()
    {
        var migration = new Migrations.Wave7QaGuards { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        static string Sql(IEnumerable<MigrationOperation> operations) => string.Join(Environment.NewLine, operations.OfType<SqlOperation>().Select(o => o.Sql)); string up = Sql(migration.UpOperations), down = Sql(migration.DownOperations);
        foreach (var table in new[] { "workflow.\"InstanceEvents\"", "integration.\"RunEvents\"", "workflow.\"Tasks\"" }) Assert.Contains("ON " + table, up, StringComparison.Ordinal);
        // Votes, the cancellation of own work, the closing by a sender and the minutes of a recorded attendance.
        foreach (var rule in new[] { "OLD.\"State\"<>'OPEN'", "IN ('CLOSE','CANCEL')", "s.\"Action\"='SUBMIT' AND s.\"ActorId\"=NEW.\"ActorId\"", "f.\"Kind\"='ATTENDANCE'" }) Assert.Contains(rule, up, StringComparison.Ordinal);
        Assert.DoesNotContain("DROP FUNCTION governance", down, StringComparison.Ordinal); Assert.DoesNotContain("DROP FUNCTION config", down, StringComparison.Ordinal); Assert.Contains("CREATE OR REPLACE FUNCTION governance.guard_review_step()", down, StringComparison.Ordinal);
    }

    // The packages of wave 9 each replaced the list of rule kinds. The joining migration must hold every kind, and going back must keep the rows.
    [Fact]
    public void The_joined_rule_kinds_are_complete_and_their_rollback_keeps_the_rows()
    {
        var migration = new Migrations.Wave9CompanyRuleKinds { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        var up = Assert.Single(migration.UpOperations.OfType<AddCheckConstraintOperation>(), o => o.Table == "CompanyRules").Sql; Assert.All(Poseidon.Domain.CompanyRulePolicy.Kinds, kind => Assert.Contains($"'{kind}'", up, StringComparison.Ordinal));
        Assert.DoesNotContain(migration.DownOperations, o => o is AddCheckConstraintOperation or DeleteDataOperation);
        Assert.EndsWith("NOT VALID;", Assert.Single(migration.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql);
    }

    // The drill rule kind is added here; Wave9CompanyRuleKinds joins it with the kinds of the other packages.
    [Fact]
    public void The_drill_rule_joins_the_other_kinds_and_the_rollback_keeps_rules_and_receipts()
    {
        var migration = new Migrations.FieldsSafety { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        var up = Assert.Single(migration.UpOperations.OfType<AddCheckConstraintOperation>(), o => o.Table == "CompanyRules").Sql; Assert.Contains("'DRILL_INTERVAL_RULE'", up, StringComparison.Ordinal);
        Assert.DoesNotContain(migration.DownOperations, o => o is AddCheckConstraintOperation or DeleteDataOperation);
        Assert.Equal(2, migration.DownOperations.OfType<SqlOperation>().Count(o => o.Sql.EndsWith("NOT VALID;", StringComparison.Ordinal)));
        Assert.Contains(migration.UpOperations.OfType<SqlOperation>(), o => o.Sql.Contains("OR TRUNCATE ON hse.\"SafetyRecordRevisions\"", StringComparison.Ordinal));
        // QA M2: the record needs its revision at commit, and the leader of a drill does not review it.
        Assert.Contains(migration.UpOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CREATE CONSTRAINT TRIGGER safety_record_change AFTER INSERT OR UPDATE ON hse.\"SafetyRecords\" DEFERRABLE INITIALLY DEFERRED", StringComparison.Ordinal) &&
            o.Sql.Contains("'{drill,leader}'", StringComparison.Ordinal));
        // QA L4: the rollback is refused first, before anything is dropped, while rows exist that the older version cannot read.
        var first = Assert.IsType<SqlOperation>(migration.DownOperations[0]).Sql;
        Assert.Contains("RAISE EXCEPTION", first, StringComparison.Ordinal); Assert.Contains("DRILL_INTERVAL_RULE", first, StringComparison.Ordinal); Assert.Contains("SafetyEventFiles", first, StringComparison.Ordinal);
    }

    // FIELDS-WORK QA L6: approved port and supplier lists exist by then. The older rule must not be checked against them, or the rollback stops halfway.
    [Fact]
    public void The_rollback_of_the_company_lists_keeps_their_rows()
    {
        var migration = new Migrations.RecordReferences { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        Assert.DoesNotContain(migration.DownOperations, o => o is AddCheckConstraintOperation { Table: "CompanyRules" } or DeleteDataOperation);
        var sql = Assert.Single(migration.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql;
        Assert.EndsWith("NOT VALID;", sql); Assert.DoesNotContain("PORT_LIST", sql);
    }
}
