using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// 54.03 §6: decided texts, history and authorship are immutable in the audited SaveChanges path before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-WORKFLOW")]
public sealed class WorkflowStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000c510");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static void Refused(object row, Action change)
    {
        using var db = Context();
        db.Attach(row); change(); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear(); db.Attach(row); db.Remove(row); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }
    private static WorkflowDefinition Head(string state = "DRAFT") => new() { TenantId = Tenant, CompanyId = Guid.NewGuid(), Id = Guid.NewGuid(), SubjectType = "RISK_ASSESSMENT", Code = "FICTIONAL_C", Revision = 2, State = state, AuthorsJson = "[\"11111111-1111-4111-8111-111111111111\"]" };

    [Fact]
    public void Revisions_and_decisions_cannot_be_rewritten_or_deleted()
    {
        var revision = new WorkflowDefinitionRevision { TenantId = Tenant, DefinitionId = Guid.NewGuid(), Revision = 1, ReasonCode = "CREATE" }; Refused(revision, () => revision.ContentJson = "{\"tampered\":true}");
        var decision = new WorkflowDefinitionDecision { TenantId = Tenant, Id = Guid.NewGuid(), DefinitionId = Guid.NewGuid(), Revision = 1, Decision = "RETURN" }; Refused(decision, () => decision.Decision = "APPROVE");
    }

    [Fact]
    public void The_head_moves_one_revision_at_a_time_and_keeps_its_identity_and_authors()
    {
        var skipped = Head(); Refused(skipped, () => skipped.Revision = 4);
        var silent = Head(); Refused(silent, () => silent.State = "APPROVED");
        var renamed = Head(); Refused(renamed, () => { renamed.Revision = 3; renamed.Code = "OTHER"; });
        var other = Head(); Refused(other, () => { other.Revision = 3; other.SubjectType = "CYBER_CONTROL"; });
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
    }

    [Fact]
    public void The_database_refuses_an_author_as_approver_and_knows_no_active_definition()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        string Checks<T>() => string.Join("\n", model.FindEntityType(typeof(T))!.GetCheckConstraints().Select(c => c.Sql));
        const string notAuthor = "NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))";
        Assert.Contains(notAuthor, Checks<WorkflowDefinition>()); Assert.Contains(notAuthor, Checks<WorkflowDefinitionDecision>()); Assert.Contains("\"ActorId\"<>\"SubmittedBy\"", Checks<WorkflowDefinitionDecision>());
        foreach (var running in new[] { "'ACTIVE'", "'PUBLISHED'", "'RUNNING'", "'WORKFLOW_DEFINITION'", "SAFETY_INVESTIGATION" }) Assert.DoesNotContain(running, Checks<WorkflowDefinition>()); Assert.Contains("\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED')", Checks<WorkflowDefinition>());
        Assert.Equal("workflow", model.FindEntityType(typeof(WorkflowDefinition))!.GetSchema());
    }

    [Fact]
    public async Task Fixture_refuses_a_normal_tenant_context()
    {
        using var db = Context();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => WorkflowFixtures.AddMissingAsync(db, [], TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => WorkflowFixtures.AddMissingSettingsAsync(db, [], TestContext.Current.CancellationToken));
    }

    // OPEN-AUTOMATION: a run keeps the versions it started with, and a task keeps its person, its times and its one decision.
    [Fact]
    public void Settings_publications_runs_and_tasks_keep_what_people_relied_on()
    {
        Guid person = Guid.Parse("11111111-1111-4111-8111-111111111111"), other = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        WorkflowSetting Setting(string state = "DRAFT") => new() { TenantId = Tenant, CompanyId = Guid.NewGuid(), Id = Guid.NewGuid(), Revision = 2, State = state, AuthorsJson = $"[\"{person}\"]" };
        var kind = Setting(); Refused(kind, () => { kind.Revision = 3; kind.Kind = "APPROVERS"; }); var forgotten = Setting(); Refused(forgotten, () => { forgotten.Revision = 3; forgotten.AuthorsJson = "[]"; });
        foreach (var state in new[] { "IN_REVIEW", "APPROVED", "REJECTED", "RETIRED" }) { var text = Setting(state); Refused(text, () => { text.Revision = 3; text.ContentJson = "{\"name\":\"FICTIONAL\"}"; }); }
        var revision = new WorkflowSettingRevision { TenantId = Tenant, SettingId = Guid.NewGuid(), Revision = 1, ReasonCode = "CREATE" }; Refused(revision, () => revision.ContentJson = "{\"tampered\":true}");
        var decision = new WorkflowSettingDecision { TenantId = Tenant, Id = Guid.NewGuid(), Revision = 1, Decision = "RETURN" }; Refused(decision, () => decision.Decision = "APPROVE");
        var entry = new WorkflowInstanceEvent { TenantId = Tenant, InstanceId = Guid.NewGuid(), Revision = 1, Kind = "VOTED" }; Refused(entry, () => entry.Code = "APPROVE");

        var publication = new WorkflowPublication { TenantId = Tenant, Id = Guid.NewGuid(), VersionNo = 1 }; Refused(publication, () => publication.VersionNo = 2);
        var ended = new WorkflowPublication { TenantId = Tenant, Id = Guid.NewGuid(), EndedAt = now, EndedBy = person }; Refused(ended, () => (ended.EndedAt, ended.EndedBy) = (null, null));
        WorkflowInstance Run(DateTimeOffset? end = null) => new() { TenantId = Tenant, Id = Guid.NewGuid(), Revision = 2, VersionNo = 1, EndedAt = end, State = end == null ? "RUNNING" : "REJECTED" };
        foreach (var change in new Action<WorkflowInstance>[] { r => r.VersionNo = 2, r => r.DefinitionRevision = 9, r => r.CalendarRevision = 9, r => r.ApproversRevision = 9, r => r.AuthorsJson = "[\"x\"]", r => r.Cycle = "9", r => r.FactsJson = "{\"a\":null}" }) { var run = Run(); Refused(run, () => { run.Revision = 3; change(run); }); }
        var over = Run(now); Refused(over, () => { over.Revision = 3; over.State = "APPROVED"; }); var silent = Run(); Refused(silent, () => silent.State = "BLOCKED");
        WorkflowTask Task(string state = "OPEN") => new() { TenantId = Tenant, Id = Guid.NewGuid(), State = state, AssigneeId = person, DueAt = now };
        var handed = Task(); Refused(handed, () => handed.AssigneeId = other); var late = Task(); Refused(late, () => late.DueAt = now.AddDays(1)); var done = Task("DONE"); Refused(done, () => done.Outcome = "APPROVE");
        // UAT-WF-02: whether a decision was given as deputy is fixed with the decision.
        var flagged = Task("DONE"); Refused(flagged, () => flagged.DecidedAsDeputy = true);
    }
}
