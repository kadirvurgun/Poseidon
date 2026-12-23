using System.Reflection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace Poseidon.Persistence.Tests;

public sealed class MigrationRollbackTests
{
    // The list of rule kinds an intermediate step adds without checking the existing rows (rows of later kinds stay after a rollback).
    private static string UncheckedRuleList(Migration migration)
    {
        Assert.DoesNotContain(migration.UpOperations, o => o is AddCheckConstraintOperation { Table: "CompanyRules" });
        var sql = Assert.Single(migration.UpOperations.OfType<SqlOperation>(), o => o.Sql.Contains("ADD CONSTRAINT \"CK_CompanyRule_State\"", StringComparison.Ordinal)).Sql;
        Assert.EndsWith("NOT VALID;", sql, StringComparison.Ordinal); return sql;
    }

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
    // Wave 10: PermitToWork and IdeasRiskReviews each wrote their own list; Wave10CompanyRuleKinds is the latest one and carries every kind.
    public void The_joined_rule_kinds_are_complete_and_their_rollback_keeps_the_rows()
    {
        var migration = new Migrations.Wave10CompanyRuleKinds { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        // Kinds added after wave 10 (CyberInventoryRuleKind, QA RAD-005; SmsReview, NP-11; TugWeather and CrewRest, NP-02) are not in its list.
        var up = UncheckedRuleList(migration); Assert.All(Poseidon.Domain.CompanyRulePolicy.Kinds.Except([Poseidon.Domain.CompanyRulePolicy.CyberInventory, Poseidon.Domain.CompanyRulePolicy.SmsReview, Poseidon.Domain.CompanyRulePolicy.TugWeather, Poseidon.Domain.CompanyRulePolicy.CrewRest, Poseidon.Domain.CompanyRulePolicy.ReportSchedule]), kind => Assert.Contains($"'{kind}'", up, StringComparison.Ordinal));
        // The newest step checks the complete list against every row, so a rollback and the way up again keep the rules of later kinds.
        // NP-10 adds REPORT_SCHEDULE_RULE (ReportSchedulePauseMasterSignature), the newest complete list.
        var latest = new Migrations.ReportSchedulePauseMasterSignature { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        var check = Assert.Single(latest.UpOperations.OfType<AddCheckConstraintOperation>(), o => o.Table == "CompanyRules").Sql; Assert.All(Poseidon.Domain.CompanyRulePolicy.Kinds, kind => Assert.Contains($"'{kind}'", check, StringComparison.Ordinal));
        var newest = new Migrations.TugWeather { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        // The previous complete list (TugWeather) is unchecked since REPORT_SCHEDULE_RULE exists, so the way back and up again keeps those rows (CI Wave8MigrationTests).
        Assert.DoesNotContain("'REPORT_SCHEDULE_RULE'", UncheckedRuleList(newest), StringComparison.Ordinal);
        Assert.Contains("rest_signature_authority_rollback_refused", Assert.IsType<SqlOperation>(latest.DownOperations[0]).Sql, StringComparison.Ordinal);
        Assert.DoesNotContain(migration.DownOperations, o => o is AddCheckConstraintOperation or DeleteDataOperation);
        Assert.EndsWith("NOT VALID;", Assert.Single(migration.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql);
        // Going back over the weather package loses history and brings withdrawn drafts back to life: it refuses first while either exists (second safety QA).
        var refusal = Assert.IsType<SqlOperation>(newest.DownOperations[0]).Sql; Assert.Contains("tug_weather_rollback_refused", refusal, StringComparison.Ordinal); Assert.Contains("evidence_withdrawal_rollback_refused", refusal, StringComparison.Ordinal); Assert.Contains("readiness_change_rollback_refused", refusal, StringComparison.Ordinal);
        // Going back over the inventory rule kind keeps its rows, and so does going back over the weather limits (NP-02): the older list holds for new and changed rows only.
        foreach (var (last, kind) in new (Migration, string)[] { (latest, "REPORT_SCHEDULE_RULE"), (newest, "TUG_WEATHER_LIMITS"), (newest, "CREW_REST_RULE"), (new Migrations.SmsReviewsAndCrewAppraisals { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" }, "SMS_REVIEW_INTERVAL"), (new Migrations.CyberInventoryRuleKind { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" }, "CYBER_INVENTORY_RULE") })
        {
            Assert.DoesNotContain(last.DownOperations, o => o is AddCheckConstraintOperation { Table: "CompanyRules" } or DeleteDataOperation);
            var back = Assert.Single(last.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql;
            Assert.EndsWith("NOT VALID;", back); Assert.DoesNotContain($"'{kind}'", back, StringComparison.Ordinal);
        }
        // Going back over either package keeps the rows of the other package's kinds too.
        foreach (var previous in new Migration[] { new Migrations.PermitToWork { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" }, new Migrations.IdeasRiskReviews { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" } })
        {
            Assert.DoesNotContain(previous.DownOperations, o => o is AddCheckConstraintOperation { Table: "CompanyRules" } or DeleteDataOperation);
            Assert.EndsWith("NOT VALID;", Assert.Single(previous.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql);
        }
    }

    // The drill rule kind is added here; Wave9CompanyRuleKinds joins it with the kinds of the other packages.
    [Fact]
    public void The_drill_rule_joins_the_other_kinds_and_the_rollback_keeps_rules_and_receipts()
    {
        var migration = new Migrations.FieldsSafety { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        var up = UncheckedRuleList(migration); Assert.Contains("'DRILL_INTERVAL_RULE'", up, StringComparison.Ordinal);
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

    // The tug job closure rule kind is added here; Wave9CompanyRuleKinds joins it with the kinds of the other packages. Going back must keep the rows.
    [Fact]
    public void The_tug_closure_rule_kind_is_added_and_its_rollback_keeps_the_rows()
    {
        var migration = new Migrations.FieldsTugCrew { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        var up = UncheckedRuleList(migration); Assert.Contains("'TUG_JOB_CLOSURE_RULE'", up, StringComparison.Ordinal);
        foreach (var previous in new Migration[] { migration, new Migrations.Wave8CompanyRuleKinds { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" } })
        {
            Assert.DoesNotContain(previous.DownOperations, o => o is AddCheckConstraintOperation { Table: "CompanyRules" or "Jobs" or "JobRevisions" } or DeleteDataOperation);
            Assert.EndsWith("NOT VALID;", Assert.Single(previous.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql);
        }
    }

    // Closed tug jobs stay readable after a rollback, and the steps, the closed job and the sign-offs are guarded in the database too.
    [Fact]
    public void Closing_a_tug_job_and_signing_off_competence_are_guarded_in_the_database()
    {
        var migration = new Migrations.FieldsTugCrew { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        var up = string.Concat(migration.UpOperations.OfType<SqlOperation>().Select(o => o.Sql)); var down = string.Concat(migration.DownOperations.OfType<SqlOperation>().Select(o => o.Sql));
        foreach (var rule in new[] { "BEFORE UPDATE OR DELETE OR TRUNCATE ON tug.\"JobClosures\"", "BEFORE UPDATE OR DELETE OR TRUNCATE ON crew.\"CompetenceSignOffs\"", "IN ('TugSave','TugSubmit','TugCancel')", "e.\"StartedBy\"=NEW.\"ActorId\"",
                     "OLD.\"Status\"='Closed'", "NEW.\"Action\"='WITHDRAW' AND NEW.\"ActorId\"<>last_actor", "c.\"Action\"='CrewCompetenceRecordSave'" }) Assert.Contains(rule, up, StringComparison.Ordinal);
        foreach (var name in new[] { "CK_TugJob_State", "CK_TugJobRevision_State" }) Assert.EndsWith("NOT VALID;", Assert.Single(migration.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains(name + "\"", StringComparison.Ordinal)).Sql);
        Assert.Contains("DROP FUNCTION tug.guard_closed_job()", down, StringComparison.Ordinal);
        // QA M3: the very first step of Down refuses while closing history exists, so nothing is half done.
        Assert.Contains("tug_job_closure_rollback_refused", Assert.IsType<SqlOperation>(migration.DownOperations[0]).Sql, StringComparison.Ordinal);
    }

    // Both packages of wave 8 replaced the list of rule kinds and SHIP-RECORD-BOOKS added the record codes. Every step up to wave 10 adds its list
    // unchecked, so going back and up again keeps the rows of later kinds; the newest step (SmsReviewsAndCrewAppraisals) checks the complete list.
    [Fact]
    public void The_record_book_rule_kinds_are_added_and_the_wave_8_list_is_unchecked()
    {
        var wave8 = new Migrations.Wave8CompanyRuleKinds { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        Assert.DoesNotContain(wave8.UpOperations, o => o is AddCheckConstraintOperation or DeleteDataOperation);
        Assert.EndsWith("NOT VALID;", Assert.Single(wave8.UpOperations.OfType<SqlOperation>()).Sql);
        Assert.DoesNotContain(wave8.DownOperations, o => o is AddCheckConstraintOperation or DeleteDataOperation);
        Assert.EndsWith("NOT VALID;", Assert.Single(wave8.DownOperations.OfType<SqlOperation>()).Sql);
        var books = new Migrations.ShipRecordBooks { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        Assert.DoesNotContain(books.UpOperations, o => o is AddCheckConstraintOperation { Table: "CompanyRules" });
        var up = UncheckedRuleList(books); Assert.Contains("'RECORD_BOOK_CODES'", up, StringComparison.Ordinal); Assert.Contains("'LOADLINE_METHODS'", up, StringComparison.Ordinal);
        Assert.DoesNotContain(books.DownOperations, o => o is AddCheckConstraintOperation or DeleteDataOperation);
        var down = Assert.Single(books.DownOperations.OfType<SqlOperation>(), o => o.Sql.Contains("CK_CompanyRule_State", StringComparison.Ordinal)).Sql;
        Assert.EndsWith("NOT VALID;", down); Assert.DoesNotContain("RECORD_BOOK_CODES", down, StringComparison.Ordinal);
    }

    // SHIP-RECORD-BOOKS: history, book lines and page signatures cannot be changed, removed or truncated, and a decision by an author is refused.
    [Fact]
    public void The_ship_record_guards_cover_update_delete_and_truncate()
    {
        var migration = new Migrations.ShipRecordBooks { ActiveProvider = "Npgsql.EntityFrameworkCore.PostgreSQL" };
        var up = string.Join(Environment.NewLine, migration.UpOperations.OfType<SqlOperation>().Select(o => o.Sql));
        foreach (var table in new[] { "\"ShipRecordRevisions\"", "\"ShipRecordEntries\"", "\"ShipRecordPages\"" }) Assert.Contains("ON ship." + table, up, StringComparison.Ordinal);
        Assert.Contains("TRUNCATE", up, StringComparison.Ordinal);
        foreach (var function in new[] { "guard_ship_record()", "guard_ship_record_decision()", "guard_ship_record_entry()", "guard_ship_record_page()", "check_ship_record_head()" }) Assert.Contains("FUNCTION ship." + function, up, StringComparison.Ordinal);
        // QA M5: the head is checked against its newest version at commit, so raw SQL cannot claim a verification.
        Assert.Contains("CREATE CONSTRAINT TRIGGER ship_record_head_check AFTER INSERT OR UPDATE ON ship.\"ShipRecords\" DEFERRABLE INITIALLY DEFERRED", up, StringComparison.Ordinal);
        // QA L4: going back refuses at the start while ship records exist.
        var first = Assert.IsType<SqlOperation>(migration.DownOperations[0]).Sql;
        Assert.Contains("RAISE EXCEPTION", first, StringComparison.Ordinal); Assert.Contains("FROM ship.\"ShipRecords\"", first, StringComparison.Ordinal);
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
