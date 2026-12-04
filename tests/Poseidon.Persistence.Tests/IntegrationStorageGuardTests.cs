using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// 63.02 §3, §6 and §18: decided texts, history and authorship are immutable in the audited SaveChanges path before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-INTEGRATION")]
public sealed class IntegrationStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000c50e");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static void Refused(object row, Action change)
    {
        using var db = Context();
        db.Attach(row); change(); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear(); db.Attach(row); db.Remove(row); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }
    private static IntegrationDefinition Head(string state = "DRAFT") => new() { TenantId = Tenant, CompanyId = Guid.NewGuid(), Id = Guid.NewGuid(), Code = "FICTIONAL-C", Revision = 2, State = state, AuthorsJson = "[\"11111111-1111-4111-8111-111111111111\"]" };

    [Fact]
    public void Revisions_and_decisions_cannot_be_rewritten_or_deleted()
    {
        var revision = new IntegrationDefinitionRevision { TenantId = Tenant, DefinitionId = Guid.NewGuid(), Revision = 1, ReasonCode = "CREATE" }; Refused(revision, () => revision.ContentJson = "{\"tampered\":true}");
        var decision = new IntegrationDefinitionDecision { TenantId = Tenant, Id = Guid.NewGuid(), DefinitionId = Guid.NewGuid(), Revision = 1, Decision = "RETURN" }; Refused(decision, () => decision.Decision = "APPROVE");
    }

    [Fact]
    public void The_head_moves_one_revision_at_a_time_and_keeps_its_identity_and_authors()
    {
        var skipped = Head(); Refused(skipped, () => skipped.Revision = 4);
        var silent = Head(); Refused(silent, () => silent.State = "APPROVED");
        var renamed = Head(); Refused(renamed, () => { renamed.Revision = 3; renamed.Code = "OTHER"; });
        var moved = Head(); Refused(moved, () => { moved.Revision = 3; moved.CompanyId = Guid.NewGuid(); });
        var forgotten = Head(); Refused(forgotten, () => { forgotten.Revision = 3; forgotten.AuthorsJson = "[]"; });
    }

    [Theory]
    [InlineData("IN_REVIEW")]
    [InlineData("APPROVED")]
    [InlineData("REJECTED")]
    [InlineData("RETIRED")]
    public void The_text_changes_only_while_a_draft_is_open(string state)
    {
        var text = Head(state); Refused(text, () => { text.Revision = 3; text.ContentJson = "{\"name\":\"FICTIONAL\"}"; });
        var pin = Head(state); Refused(pin, () => { pin.Revision = 3; pin.Pin = "https://other.example.invalid"; });
    }

    [Fact]
    public void The_database_refuses_an_author_as_approver_and_knows_no_active_definition()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        string Checks<T>() => string.Join("\n", model.FindEntityType(typeof(T))!.GetCheckConstraints().Select(c => c.Sql));
        const string notAuthor = "NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))";
        Assert.Contains(notAuthor, Checks<IntegrationDefinition>()); Assert.Contains(notAuthor, Checks<IntegrationDefinitionDecision>()); Assert.Contains("\"ActorId\"<>\"SubmittedBy\"", Checks<IntegrationDefinitionDecision>());
        Assert.DoesNotContain("'ACTIVE'", Checks<IntegrationDefinition>()); Assert.Contains("\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED')", Checks<IntegrationDefinition>());
        Assert.Equal("integration", model.FindEntityType(typeof(IntegrationDefinition))!.GetSchema());
        Assert.Contains(model.FindEntityType(typeof(IntegrationDefinition))!.GetForeignKeys(), k => k.GetConstraintName() == "FK_IntegrationDefinition_Connector" && k.Properties.Any(p => p.Name == "CompanyId"));
    }

    [Fact]
    public async Task Fixture_refuses_a_normal_tenant_context()
    {
        using var db = Context();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => IntegrationFixtures.AddMissingAsync(db, [], "test|pin", TestContext.Current.CancellationToken));
    }
}
