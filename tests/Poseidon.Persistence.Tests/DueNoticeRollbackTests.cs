using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// QA of NP-03: going back must work while reminders of due dates are in the inboxes, keep them, and the way up must accept them again.
[Trait("Category", "Integration")]
[Trait("Requirement", "NP-03")]
public sealed class DueNoticeRollbackTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Step = "20261215180631_DueNotices";

    [Fact]
    public async Task The_rollback_keeps_the_reminders_of_the_inbox_and_the_way_up_accepts_them()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18.6").Build(); await postgres.StartAsync(Ct);
        await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, ActorContext.SeedImport(), true);
        var all = db.Database.GetMigrations().ToList(); var before = all[all.IndexOf(Step) - 1]; var migrator = db.GetService<IMigrator>(); await migrator.MigrateAsync(Step, Ct);
        await using var connection = new NpgsqlConnection(postgres.GetConnectionString()); await connection.OpenAsync(Ct);
        async Task<long> Number(string sql) { await using var command = new NpgsqlCommand(sql, connection); return (long)(await command.ExecuteScalarAsync(Ct))!; }
        // Controlled migration fixture, not a business write.
        async Task Notice(string topic, string kind, string key)
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO engagement."InboxNotices" ("TenantId","Id","RecipientId","Topic","RecordKind","RecordId","RecordState","Route","DedupeKey","CreatedAt")
                VALUES (gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),@topic,@kind,gen_random_uuid(),'D30','/app/fictional',@key,now())
                """, connection);
            command.Parameters.AddWithValue("topic", topic); command.Parameters.AddWithValue("kind", kind); command.Parameters.AddWithValue("key", key); await command.ExecuteNonQueryAsync(Ct);
        }
        await Notice("DUE_SOON", "VESSEL_CERTIFICATE", "FICTIONAL-DUE"); await Notice("RECORD_APPROVED", "MOC", "FICTIONAL-OTHER");

        await migrator.MigrateAsync(before, Ct); Assert.Equal(before, (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        Assert.Equal(2L, await Number("SELECT count(*) FROM engagement.\"InboxNotices\"")); Assert.Equal(0L, await Number("SELECT count(*) FROM information_schema.tables WHERE table_schema='engagement' AND table_name LIKE '%Notice%' AND table_name IN ('DueNoticeRules','DueNoticeEmissions','NoticeDeliveries','NoticeChannelPreferences')"));
        // New rows follow the list of the earlier version again.
        Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => Notice("DUE_SOON", "VESSEL_CERTIFICATE", "FICTIONAL-NEW"))).SqlState);

        await migrator.MigrateAsync(null, Ct); Assert.Equal(all[^1], (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        Assert.Equal(2L, await Number("SELECT count(*) FROM engagement.\"InboxNotices\"")); Assert.Equal(1L, await Number("SELECT count(*) FROM pg_constraint WHERE conname='CK_InboxNotice_Shape' AND convalidated"));
    }
}
