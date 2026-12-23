using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT4 shell badges (menu v2 PO sheet "Sayı rozetleri"): pure rules run without PostgreSQL; the host case is Integration.
public sealed class WorkspaceBadgePolicyTests
{
    private static TrustedActor Actor(params string[] permissions) => new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. permissions], false, false, [new(Guid.NewGuid())]);

    [Fact]
    public void Badges_follow_the_menu_projection_of_the_caller()
    {
        Assert.Empty(WorkspaceBadgeEndpoints.Keys(new TrustedActor(Guid.NewGuid(), Guid.NewGuid(), [], false, false, [])));
        var crew = Actor("crew.read");
        Assert.Equal(SyncConflictCenterEndpoints.CanOpen(crew), WorkspaceBadgeEndpoints.Keys(crew).Contains(WorkspaceBadgeEndpoints.ConflictKey));
        Assert.Contains(WorkspaceBadgeEndpoints.ConflictKey, WorkspaceBadgeEndpoints.Keys(crew));
        Assert.DoesNotContain(WorkspaceBadgeEndpoints.TaskKey, WorkspaceBadgeEndpoints.Keys(crew));
        var flow = Actor(WorkflowPolicy.ReadPermission);
        Assert.Equal(WorkflowEndpoints.CanReadTasks(flow), WorkspaceBadgeEndpoints.Keys(flow).Contains(WorkspaceBadgeEndpoints.TaskKey));
        // A badge key is always a destination the same caller's menu holds.
        foreach (var actor in new[] { crew, flow, Actor("crew.read", WorkflowPolicy.ReadPermission) })
            Assert.All(WorkspaceBadgeEndpoints.Keys(actor), key => Assert.Contains(WorkspaceEndpoints.Destinations(actor), d => d.Key == key));
    }

    [Fact]
    public void Approval_and_safety_badges_need_the_decision_or_triage_right_and_a_granted_destination()
    {
        // A reader without any decision right gets no approval badge, a reader without triage no safety badge.
        var reader = Actor("hse.safety_event.read", "hse.risk.read", "hse.ptw.read", "hse.moc.read");
        Assert.DoesNotContain(WorkspaceBadgeEndpoints.ApprovalKey, WorkspaceBadgeEndpoints.Keys(reader));
        Assert.DoesNotContain(WorkspaceBadgeEndpoints.SafetyKey, WorkspaceBadgeEndpoints.Keys(reader));
        var triager = Actor("hse.safety_event.read", "hse.safety_event.triage");
        Assert.Contains(WorkspaceBadgeEndpoints.SafetyKey, WorkspaceBadgeEndpoints.Keys(triager));
        // A write-attributed approver gets the approval badge only where the decision centre is in the same caller's menu.
        var approver = new TrustedActor(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", "hse.ptw.read", "hse.ptw.approve", "hse.risk.read"], false, false, [new(Guid.NewGuid())]) { RoleContext = Guid.NewGuid().ToString() };
        Assert.Equal(WorkspaceEndpoints.Destinations(approver).Any(d => d.Key == WorkspaceBadgeEndpoints.ApprovalKey),
            WorkspaceBadgeEndpoints.Keys(approver).Contains(WorkspaceBadgeEndpoints.ApprovalKey));
        foreach (var actor in new[] { reader, triager, approver })
            Assert.All(WorkspaceBadgeEndpoints.Keys(actor), key => Assert.Contains(WorkspaceEndpoints.Destinations(actor), d => d.Key == key));
    }

    [Fact]
    public void Role_landing_is_a_granted_role_view_of_the_callers_bundle_or_none()
    {
        TrustedActor WithRoles(string[] permissions, params string[] codes) =>
            new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. permissions], true, false, []) { RoleContext = string.Join(',', codes.Select(c => MembershipRoleBundles.Find(c)!.RoleId)) };
        // Every mapped landing key is a menu v2 role view or a real destination key.
        Assert.All(WorkspaceEndpoints.RoleLandings.Keys, code => Assert.Contains(code, MembershipRoleBundles.Codes));
        var none = new TrustedActor(Guid.NewGuid(), Guid.NewGuid(), ["directory.read"], true, false, []);
        Assert.Null(WorkspaceEndpoints.Landing(none, WorkspaceEndpoints.Destinations(none)));
        var tug = WithRoles(["mode.tug", "tug.read"], "tug-master");
        Assert.Equal("tug-job-board", WorkspaceEndpoints.Landing(tug, WorkspaceEndpoints.Destinations(tug)));
        // A role view the caller's projection does not grant is never offered.
        var ungranted = WithRoles([], "tug-master");
        Assert.Null(WorkspaceEndpoints.Landing(ungranted, WorkspaceEndpoints.Destinations(ungranted)));
        foreach (var code in MembershipRoleBundles.Codes)
        {
            var bundle = MembershipRoleBundles.Find(code)!;
            var actor = WithRoles(bundle.Permissions, code);
            var destinations = WorkspaceEndpoints.Destinations(actor);
            var landing = WorkspaceEndpoints.Landing(actor, destinations);
            Assert.True(landing == null || destinations.Any(d => d.Key == landing), code);
        }
    }

    [Fact]
    public async Task A_failed_source_is_unknown_never_zero_and_counts_are_capped()
    {
        var ct = TestContext.Current.CancellationToken;
        var failed = await WorkspaceBadgeEndpoints.Badge("offline-conflict-center", () => throw new InvalidOperationException("source down"), ct);
        Assert.Equal(("UNKNOWN", (int?)null), (failed.State, failed.Count));
        var zero = await WorkspaceBadgeEndpoints.Badge("workflow-engine", () => Task.FromResult(0), ct);
        Assert.Equal(("KNOWN", (int?)0), (zero.State, zero.Count));
        var many = await WorkspaceBadgeEndpoints.Badge("workflow-engine", () => Task.FromResult(5000), ct);
        Assert.Equal(WorkspaceBadgeEndpoints.CountCap, many.Count);
    }

    [Fact]
    public async Task Request_cancellation_is_not_reported_as_an_unknown_source()
    {
        using var cancelled = new CancellationTokenSource(); await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            WorkspaceBadgeEndpoints.Badge("workflow-engine", () => Task.FromCanceled<int>(cancelled.Token), cancelled.Token));
    }
}

public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    public async Task Workspace_badges_count_own_open_conflicts_reject_selectors_and_audit_the_read()
    {
        await using var host = OfflineHost(); using var c = Client(host); using var anonymous = Client(host, false); await Token(c);
        using var unauthenticated = await anonymous.GetAsync("/api/v1/workspace/badges", Ct); Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var forged = await c.GetAsync("/api/v1/workspace/badges?actorId=" + Guid.NewGuid(), Ct); Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        var before = (await c.GetFromJsonAsync<WorkspaceBadgesDto>("/api/v1/workspace/badges", Ct))!;
        Assert.Equal(("KNOWN", (int?)0), before.Badges.Where(b => b.Key == "offline-conflict-center").Select(b => (b.State, b.Count)).Single());

        var first = await EnrollOffline(c); var other = await EnrollOffline(c);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(c, other, Captured(other, "SYNTHETIC-B"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(c, first, Captured(first))).StatusCode);
        var after = (await c.GetFromJsonAsync<WorkspaceBadgesDto>("/api/v1/workspace/badges", Ct))!;
        Assert.Equal(("KNOWN", (int?)1), after.Badges.Where(b => b.Key == "offline-conflict-center").Select(b => (b.State, b.Count)).Single());

        await using var db = Db();
        var events = await db.Set<SecurityEvent>().Where(e => e.Action == "WorkspaceRead").ToArrayAsync(Ct);
        Assert.Contains(events, e => e.Result == "Success"); Assert.Contains(events, e => e.Result == "Invalid");
    }
}
