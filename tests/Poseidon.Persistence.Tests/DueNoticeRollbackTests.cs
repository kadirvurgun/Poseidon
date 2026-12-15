using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// QA of NP-03: going back must work while reminders of due dates are in the inboxes, leave an inbox the earlier version can use, and lose nothing.
[Trait("Category", "Integration")]
[Trait("Requirement", "NP-03")]
public sealed class DueNoticeRollbackTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Step = "20261215180631_DueNotices";

    [Fact]
    public async Task The_rollback_leaves_a_usable_inbox_and_the_way_up_brings_every_reminder_back()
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

        // A rule, a reminder, its delivery and a preference. 
        Guid tenant = Guid.NewGuid(), rule = Guid.NewGuid(), emission = Guid.NewGuid();
        async Task Run(string sql) { await using var command = new NpgsqlCommand(sql, connection); Assert.True(await command.ExecuteNonQueryAsync(Ct) != 0); }
        await Run($"""INSERT INTO core."Tenants" ("Id","Code","Name") VALUES ('{tenant}','FICTIONAL','FICTIONAL tenant')""");
        await Run($"""INSERT INTO engagement."DueNoticeRules" ("TenantId","Id","RuleKey","Revision","State","ContentJson","Hash","AuthorsJson","ActorId","SavedAt","Provenance") VALUES ('{tenant}','{rule}','{rule}',1,'DRAFT','FICTIONAL','x','[]','{rule}',now(),'UserDeclaredUnverified')""");
        await Run($"""INSERT INTO engagement."DueNoticeEmissions" ("TenantId","Id","RuleId","RuleKey","Source","RecordId","DueDate","Step","Level","Role","OccurrenceKey","State","RecipientCount","Mandatory","Route","RaisedAt") VALUES ('{tenant}','{emission}','{rule}','{rule}','DRILL','{rule}','2027-01-01','D30','PRIMARY','dpa-hseq','FICTIONAL','RAISED',1,true,'/app/fictional',now())""");
        await Run($"""INSERT INTO engagement."NoticeDeliveries" ("TenantId","Id","EmissionId","RecipientId","Channel","DeliveryKey","State","Attempts","CreatedAt","CompletedAt") VALUES ('{tenant}',gen_random_uuid(),'{emission}','{rule}','IN_APP','FICTIONAL-DUE','SENT',0,now(),now())""");
        await Run($"""INSERT INTO engagement."NoticeChannelPreferences" ("TenantId","ActorId","MutedInApp","MutedEmail","Revision","SavedAt") VALUES ('{tenant}','{rule}',ARRAY['DRILL'],ARRAY[]::text[],1,now())""");
        const string Kept = "SELECT count(*) FROM information_schema.tables WHERE table_schema='engagement' AND table_name LIKE 'Kept\\_%'", Read = "UPDATE engagement.\"InboxNotices\" SET \"ReadAt\"=now()";

        await migrator.MigrateAsync(before, Ct); Assert.Equal(before, (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        // The version before works with what is left in the inboxes, marking as read included; the rest is put aside and not lost.
        Assert.Equal(0L, await Number("SELECT count(*) FROM engagement.\"InboxNotices\" WHERE \"Topic\" LIKE 'DUE%'")); Assert.Equal(1L, await Number("SELECT count(*) FROM engagement.\"InboxNotices\"")); await Run(Read);
        Assert.Equal(5L, await Number(Kept)); Assert.Equal(1L, await Number("SELECT count(*) FROM engagement.\"Kept_InboxNotices\" WHERE \"DedupeKey\"='FICTIONAL-DUE' AND \"Topic\"='DUE_SOON'"));
        Assert.Equal(0L, await Number("SELECT count(*) FROM information_schema.tables WHERE table_schema='engagement' AND table_name IN ('DueNoticeRules','DueNoticeEmissions','NoticeDeliveries','NoticeChannelPreferences')"));
        Assert.Equal("23514", (await Assert.ThrowsAsync<PostgresException>(() => Notice("DUE_SOON", "VESSEL_CERTIFICATE", "FICTIONAL-NEW"))).SqlState);

        await migrator.MigrateAsync(null, Ct); Assert.Equal(all[^1], (await db.Database.GetAppliedMigrationsAsync(Ct)).Last());
        Assert.Equal(0L, await Number(Kept)); Assert.Equal(2L, await Number("SELECT count(*) FROM engagement.\"InboxNotices\"")); await Run(Read);
        foreach (var table in new[] { "DueNoticeRules", "DueNoticeEmissions", "NoticeDeliveries", "NoticeChannelPreferences" }) Assert.Equal(1L, await Number($"SELECT count(*) FROM engagement.\"{table}\""));
        // Without such rows nothing is put aside, and going back and up again still works.
        await Run("DELETE FROM engagement.\"NoticeDeliveries\"; DELETE FROM engagement.\"DueNoticeEmissions\"; DELETE FROM engagement.\"DueNoticeRules\"; DELETE FROM engagement.\"NoticeChannelPreferences\"; DELETE FROM engagement.\"InboxNotices\"");
        await migrator.MigrateAsync(before, Ct); Assert.Equal(0L, await Number(Kept)); await migrator.MigrateAsync(null, Ct);
    }
}
