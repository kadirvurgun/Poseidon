using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// Two packages of wave 8 each replaced the list of rule kinds. A rollback and the way up again must keep the rules of every kind.
[Trait("Category", "Integration")]
[Trait("Requirement", "FIELDS-WORK")]
public sealed class Wave8MigrationTests
{
    [Fact]
    public async Task Rules_of_every_kind_survive_the_way_back_and_up_again()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18.6").Build(); await postgres.StartAsync(ct);
        await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, ActorContext.SeedImport(), true);
        var migrator = db.GetService<IMigrator>(); await migrator.MigrateAsync(null, ct); await SeedImporter.ImportAsync(db, SeedValidationTests.Demo(), ct); db.ChangeTracker.Clear();
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await CompanyRuleFixtures.AddMissingAsync(db, await db.Tenants.AsNoTracking().ToArrayAsync(ct), ct); await tx.CommitAsync(ct); db.ChangeTracker.Clear();
        }
        var before = await Rows(); Assert.Equal(CompanyRulePolicy.Kinds.Order(StringComparer.Ordinal), before.Keys.Order(StringComparer.Ordinal));
        // First only the last steps, then every step of wave 8 (the guards of wave 7 lie between them).
        await migrator.MigrateAsync("20261204214217_Wave8CompanyRuleKinds", ct); Assert.Equal(before, await Rows());
        await migrator.MigrateAsync("20261204175317_Wave7QaGuards", ct); Assert.Equal(before, await Rows());
        await migrator.MigrateAsync("20261204163549_HrPlacementChecklist", ct); Assert.Equal(before, await Rows());
        await migrator.MigrateAsync(null, ct); Assert.Equal(before, await Rows());
        // The complete list is checked again at the end, also for the rows that were kept.
        Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT convalidated AS \"Value\" FROM pg_constraint WHERE conname = 'CK_CompanyRule_State'").SingleAsync(ct));

        // The model is newer than a rolled back table, so the rows are counted directly.
        async Task<Dictionary<string, int>> Rows() => (await db.Database.SqlQueryRaw<string>("SELECT \"Kind\" AS \"Value\" FROM config.\"CompanyRules\"").ToArrayAsync(ct)).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
    }
}
