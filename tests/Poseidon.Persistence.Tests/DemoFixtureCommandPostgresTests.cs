using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// USER-GUIDE-01 UG-2 / D5: the screenshot demo command is idempotent, audited and seeds no decision.
[Trait("Category", "Integration")]
public sealed class DemoFixtureCommandPostgresTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6").Build();
    public async ValueTask InitializeAsync() => await container.StartAsync(TestContext.Current.CancellationToken);
    public async ValueTask DisposeAsync() => await container.DisposeAsync();

    [Fact]
    public async Task Demo_fixture_command_requires_seed_is_idempotent_attributed_and_seeds_no_decision_or_grant()
    {
        var ct = TestContext.Current.CancellationToken;
        var seed = SeedValidationTests.Demo();
        var connection = container.GetConnectionString();
        await using (var migrate = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await migrate.Database.MigrateAsync(ct);
        // Without the synthetic seed the command refuses instead of inventing vessels.
        await Assert.ThrowsAsync<InvalidOperationException>(() => DemoFixtureCommand.RunAsync(connection, "Development", seed, ct));
        await using (var setup = new PoseidonDbContext(SeedImporter.Options(connection, seed), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await setup.Database.MigrateAsync(ct);

        await DemoFixtureCommand.RunAsync(connection, "Development", seed, ct);
        await using var first = new PoseidonDbContext(SeedImporter.Options(connection), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true);
        var audits = await first.AuditEvents.CountAsync(a => a.ActorId == "system:synthetic-demo-fixture", ct);
        Assert.True(audits > 0);
        await DemoFixtureCommand.RunAsync(connection, "Test", seed, ct);
        Assert.Equal(audits, await first.AuditEvents.CountAsync(a => a.ActorId == "system:synthetic-demo-fixture", ct));

        var tugs = seed.Vessels.Where(v => v.Kind == VesselKind.Tug).Select(v => v.Id).ToArray();
        Assert.All(await first.TowagePlans.Where(p => tugs.Contains(p.VesselId)).ToArrayAsync(ct), p => Assert.Equal("DRAFT", p.State));
        Assert.All(await first.TowageBriefings.Where(b => tugs.Contains(b.VesselId)).ToArrayAsync(ct), b => Assert.Equal("DRAFT", b.State));
        Assert.Empty(await first.TowageExecutions.Where(x => tugs.Contains(x.VesselId)).ToArrayAsync(ct));
        var rules = await first.CompanyRules.ToArrayAsync(ct); Assert.Equal(seed.Tenants.Count() * Poseidon.Domain.CompanyRulePolicy.Kinds.Length, rules.Length);
        Assert.All(rules, r => Assert.Equal(("DRAFT", "SyntheticUnverified", (Guid?)null), (r.State, r.Provenance, r.ApprovedBy)));
        var musters = await first.SafetyRecords.ToArrayAsync(ct); Assert.Equal(seed.Vessels.Count(), musters.Length); Assert.All(musters, m => Assert.Equal(("MUSTER", "DRAFT", 1L), (m.Kind, m.State, m.Revision)));
        // U-13: untouched synthetic profiles get one FICTIONAL, still Synthetic (unverified) revision; a second run adds none.
        var profiles = await first.RegulatoryDrafts.ToArrayAsync(ct);
        Assert.All(profiles, p => Assert.Equal((2L, "Synthetic"), (p.Revision, p.Provenance)));
        Assert.All(profiles, p => { var c = RegulatoryDraftStorage.Deserialize(p.ContentJson); Assert.Equal("Known", c.Imo.State); Assert.Equal("Unknown", c.SourceObservedAt.State);
            Assert.Contains("FICTIONAL", c.Declaration.Value, StringComparison.Ordinal); });
        Assert.Equal(seed.Vessels.Count() * 2, await first.RegulatoryDraftRevisions.CountAsync(ct));
        // U-18: one incomplete record per vessel in the dashboard modules; nothing released, closed or verified.
        Assert.Equal(seed.Vessels.Count(), await first.Defects.CountAsync(d => d.Provenance == "SyntheticUnverified", ct));
        Assert.Equal(seed.Vessels.Count(), await first.WorkOrders.CountAsync(w => w.Provenance == "SyntheticUnverified", ct));
        Assert.Empty(await first.WorkOrderExecutions.ToArrayAsync(ct));
        Assert.Equal(seed.Vessels.Count(), await first.CriticalSpares.CountAsync(ct));
        Assert.Equal(seed.Vessels.Count(), await first.VesselCertificates.CountAsync(ct));
        var hrRules = await first.HrRuleSets.ToArrayAsync(ct);
        Assert.NotEmpty(hrRules);
        Assert.All(hrRules, r => { Assert.Equal("Draft", r.State); Assert.Null(r.ApprovedBy); Assert.StartsWith("FICTIONAL", r.Name, StringComparison.Ordinal); });
        Assert.Empty(await first.HrLeaveBalanceEntries.ToArrayAsync(ct));
        var memberships = await first.AccountMemberships.Where(m => m.Source == "SyntheticUnverified").ToArrayAsync(ct);
        Assert.Equal(seed.Tenants.Count(), memberships.Length);
        Assert.All(memberships, m => Assert.Equal(0, m.AccessRevision));
        Assert.All(await first.UserAccounts.Where(a => a.Source == "SyntheticUnverified").ToArrayAsync(ct),
            a => Assert.Equal(AccountMembershipFixtures.SyntheticIssuer, a.Issuer));
    }
}
