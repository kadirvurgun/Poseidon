using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// QA M7 of OPEN-CYBER-CREW: the rollback stops before it changes anything while records use the new steps; without them it goes down and up again.
// AUTHORED; execution DEFERRED (no Docker in this package).
[Trait("Category", "Integration")]
[Trait("Requirement", "OPEN-CYBER-CREW")]
public sealed class CyberCrewRollbackTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Before = "20261204214217_Wave8CompanyRuleKinds";
    // The migration under test. Later migrations have their own way back, so the database stops at this one and the refusal is its own.
    private const string Steps = "20261205001000_CyberCrewSteps";

    [Fact]
    public async Task The_rollback_is_refused_whole_while_a_new_step_exists_and_works_without_one()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18.6").Build(); await postgres.StartAsync(Ct);
        await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, ActorContext.SeedImport(), true);
        var migrator = db.GetService<IMigrator>(); await migrator.MigrateAsync(Steps, Ct); Assert.Equal(Steps, (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        var (tenant, record) = (Guid.NewGuid(), Guid.NewGuid());
        async Task Sql(string sql) {
            await using var connection = new NpgsqlConnection(postgres.GetConnectionString()); await connection.OpenAsync(Ct);
            // Controlled migration fixture, not a business write: foreign keys and history guards are off for this one statement.
            await using var command = new NpgsqlCommand("SET session_replication_role = replica; " + sql + " SET session_replication_role = origin;", connection); await command.ExecuteNonQueryAsync(Ct);
        }
        await Sql($"""
            INSERT INTO cyber."CyberRevisions" ("TenantId","Kind","RecordId","Revision","VesselId","State","Action","ContentJson","EvidenceJson","Reason","ActorId","SavedAt")
            VALUES ('{tenant}','INCIDENT','{record}',2,'{Guid.NewGuid()}','TRIAGED','REOPEN','{"{}"}','[]','FICTIONAL reason of the reopening','{Guid.NewGuid()}',now());
            """);
        // The refusal is not a transient fault, so the migrator does not retry it.
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Before, Ct)); Assert.Equal("P0001", refused.SqlState);
        Assert.Contains("cannot be taken back", refused.MessageText, StringComparison.Ordinal);
        // Nothing was changed: the migration is still applied and its column still exists.
        Assert.Equal(Steps, (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        await using (var check = new NpgsqlConnection(postgres.GetConnectionString())) {
            await check.OpenAsync(Ct); await using var exists = new NpgsqlCommand("""SELECT count(*) FROM information_schema.columns WHERE table_schema='cyber' AND table_name='CyberContainments' AND column_name='NeedsOt'""", check);
            Assert.Equal(1L, (long)(await exists.ExecuteScalarAsync(Ct))!);
        }
        await Sql($"""DELETE FROM cyber."CyberRevisions" WHERE "RecordId"='{record}';""");
        await migrator.MigrateAsync(Before, Ct); Assert.Equal(Before, (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        await migrator.MigrateAsync(Steps, Ct); Assert.Equal(Steps, (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        // The way up continues through every later migration.
        await migrator.MigrateAsync(null, Ct); Assert.Equal(db.Database.GetMigrations().Last(), (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
    }
}
