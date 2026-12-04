using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// The text of a company rule changes only while it is a draft; every refusal comes before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "OPEN-GOVERNANCE")]
public sealed class CompanyRuleStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static PoseidonDbContext Context() => new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static CompanyRule Rule(string state) => new() { TenantId = Tenant, Id = Guid.NewGuid(), Kind = CompanyRulePolicy.Arrival, State = state, ApprovedBy = state == "DRAFT" ? null : Guid.NewGuid() };
    private static void Refused(CompanyRule rule, Action<CompanyRule> change)
    { using var db = Context(); db.Attach(rule); change(rule); Assert.Contains("immutable", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal); }

    [Fact]
    public void An_approved_or_ended_rule_is_never_rewritten()
    {
        Refused(Rule("APPROVED"), r => r.ContentJson = "{\"title\":\"changed\"}"); Refused(Rule("APPROVED"), r => r.State = "DRAFT"); Refused(Rule("SUPERSEDED"), r => r.State = "APPROVED"); Refused(Rule("WITHDRAWN"), r => r.EndReason = "changed");
        // An approval never changes the text in the same step, and a draft keeps its number.
        Refused(Rule("DRAFT"), r => { r.State = "APPROVED"; r.ContentJson = "{\"title\":\"changed\"}"; }); Refused(Rule("DRAFT"), r => r.Revision = 2);
        using var db = Context(); db.Entry(Rule("DRAFT")).State = EntityState.Deleted; Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task Every_example_is_a_complete_draft_and_the_fixture_refuses_a_normal_tenant_context()
    {
        foreach (var kind in CompanyRulePolicy.Kinds) { var example = CompanyRuleFixtures.Example(kind); Assert.True(CompanyRulePolicy.ValidDraft(kind, example)); Assert.Empty(CompanyRulePolicy.Missing(kind, example)); Assert.StartsWith("FICTIONAL", example.Title); }
        using var db = Context(); await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CompanyRuleFixtures.AddMissingAsync(db, [], TestContext.Current.CancellationToken));
    }
}
