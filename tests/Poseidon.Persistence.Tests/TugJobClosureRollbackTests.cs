using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// FIELDS-TUG-CREW QA M3 on real PostgreSQL: going back over the closing of tug jobs is refused while closing history exists, and works without it.
[Trait("Category", "Integration")]
[Trait("Requirement", "FIELDS-TUG-CREW")]
public sealed class TugJobClosureRollbackTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Before = "20261204214217_Wave8CompanyRuleKinds";

    private static async Task Sql(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection); await c.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, c); await command.ExecuteNonQueryAsync(Ct);
    }
    private static async Task<bool> Exists(string connection, string table)
    {
        await using var c = new NpgsqlConnection(connection); await c.OpenAsync(Ct);
        await using var command = new NpgsqlCommand($"SELECT to_regclass('{table}') IS NOT NULL", c); return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }

    [Fact]
    public async Task Going_back_is_refused_while_closing_steps_exist_and_works_without_them()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18.6").Build(); await postgres.StartAsync(Ct); var connection = postgres.GetConnectionString();
        await using var db = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty, ActorContext.SeedImport(), true);
        var migrator = db.GetService<IMigrator>(); await migrator.MigrateAsync(null, Ct);
        // A stored closing step (controlled test arrangement: the session skips triggers and foreign keys; the CHECK constraint still applies).
        var step = Guid.NewGuid();
        await Sql(connection, $"""
            SET session_replication_role = replica;
            INSERT INTO tug."JobClosures" ("TenantId","Id","VesselId","JobId","Sequence","JobRevision","Action","Outcome","Note","Reason","RuleId","RuleRevision","AnswersJson","ExecutionsJson","AuthorsJson","ActorId","RecordedAt")
            VALUES (gen_random_uuid(),'{step}',gen_random_uuid(),gen_random_uuid(),1,1,'REQUEST','COMPLETED','FICTIONAL work ended',NULL,gen_random_uuid(),1,'[]','[]','[]',gen_random_uuid(),now());
            """);
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => migrator.MigrateAsync(Before, Ct));
        Assert.Contains("tug_job_closure_rollback_refused", refused.ToString(), StringComparison.Ordinal);
        // Nothing was half done: the table, its guard and the row are still there, and the migration is still applied.
        Assert.True(await Exists(connection, "tug.\"JobClosures\""));
        Assert.Contains("20261205010000_FieldsTugCrew", await db.Database.GetAppliedMigrationsAsync(Ct));
        await Assert.ThrowsAsync<PostgresException>(() => Sql(connection, $"""DELETE FROM tug."JobClosures" WHERE "Id"='{step}'"""));

        await Sql(connection, $"""SET session_replication_role = replica; DELETE FROM tug."JobClosures" WHERE "Id"='{step}';""");
        await migrator.MigrateAsync(Before, Ct);
        Assert.False(await Exists(connection, "tug.\"JobClosures\""));
        await migrator.MigrateAsync(null, Ct);
        Assert.True(await Exists(connection, "tug.\"JobClosures\""));
    }
}
