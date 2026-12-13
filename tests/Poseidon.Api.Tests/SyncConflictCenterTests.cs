using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using Poseidon.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// DEV-035 / T-S4-003 (18.01 Backlog row 36): material conflict center index. Pure projection/query
// rules run without PostgreSQL; the host/PG cases below are Integration (DirectoryWorkspaceTests trait).
public sealed class SyncConflictCenterProjectionTests
{
    private static QueryCollection Q(params (string Key, string[] Values)[] items) =>
        new(items.ToDictionary(i => i.Key, i => new StringValues(i.Values)));
    private static readonly Guid Vessel = Guid.Parse("7c1e3b0a-1111-4f00-8000-000000000035");

    [Fact]
    public void Query_is_closed_canonical_and_bounded()
    {
        Assert.True(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("D")])), out var v, out var o));
        Assert.Equal(Vessel, v); Assert.Equal(0, o);
        Assert.True(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("D")]), ("offset", ["25"])), out _, out o)); Assert.Equal(25, o);
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(), out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Guid.Empty.ToString("D")])), out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("N")])), out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("D"), Vessel.ToString("D")])), out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("D")]), ("actorId", [Guid.NewGuid().ToString()])), out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("D")]), ("offset", ["-25"])), out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("D")]), ("offset", ["7"])), out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryQuery(Q(("vesselId", [Vessel.ToString("D")]), ("offset", ["1025"])), out _, out _));
    }

    [Fact]
    public void Projection_lists_open_first_never_marks_a_conflict_resolved_by_another_conflict_and_pages_deterministically()
    {
        var t0 = new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero); var enrollment = Guid.NewGuid();
        var resolved = new SyncConflictRow("crewAssignment", Guid.NewGuid(), null, enrollment, Guid.NewGuid(), 1, 2, t0, t0.AddMinutes(1));
        var superseded = new SyncConflictRow("tugPlan", Guid.NewGuid(), null, enrollment, Guid.NewGuid(), 3, 4, t0, t0.AddMinutes(2));
        var open = new SyncConflictRow("dailyRecord", Guid.NewGuid(), "Noon", enrollment, Guid.NewGuid(), 5, 6, null, t0);
        var successors = new[] {
            new SyncConflictSuccessor(enrollment, resolved.CommandId, Guid.NewGuid(), "Committed"),
            new SyncConflictSuccessor(enrollment, superseded.CommandId, Guid.NewGuid(), "MaterialConflict"),
            // Same parent id under another enrollment never resolves this one.
            new SyncConflictSuccessor(Guid.NewGuid(), open.CommandId, Guid.NewGuid(), "Committed") };
        var (items, more) = SyncConflictCenterEndpoints.Project([resolved, superseded, open], successors, 0);
        Assert.False(more);
        Assert.Equal([open.CommandId, superseded.CommandId, resolved.CommandId], items.Select(i => i.CommandId));
        Assert.Equal(["Open", "Superseded", "Resolved"], items.Select(i => i.State));
        Assert.Null(items[0].CapturedAt); Assert.Null(items[0].ResolutionCommandId); Assert.Equal("Noon", items[0].ResourceKind);
        Assert.Equal("Committed", items[2].ResolutionResult);

        var many = Enumerable.Range(0, 30).Select(i => new SyncConflictRow("crewAssignment", Guid.NewGuid(), null, enrollment,
            Guid.Parse($"00000000-0000-4000-8000-{i:D12}"), 1, 2, t0, t0)).ToArray();
        var first = SyncConflictCenterEndpoints.Project(many.Reverse(), [], 0); var second = SyncConflictCenterEndpoints.Project(many, [], 25);
        Assert.True(first.HasMore); Assert.Equal(25, first.Items.Length); Assert.False(second.HasMore); Assert.Equal(5, second.Items.Length);
        Assert.Empty(first.Items.Select(i => i.CommandId).Intersect(second.Items.Select(i => i.CommandId)));
    }

    // OFF-08 (RAD-002-AC2): reviewer query, state rule, reviewer right and value-free contract (pure; PG cases below).
    [Fact]
    public void Review_query_is_closed_requires_a_state_and_rejects_actor_or_tenant_selectors()
    {
        var v = ("vesselId", new[] { Vessel.ToString("D") });
        Assert.True(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["Open"])), out var vessel, out var state, out var offset));
        Assert.Equal((Vessel, "Open", 0), (vessel, state, offset));
        Assert.True(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["Resolved"]), ("offset", ["50"])), out _, out state, out offset));
        Assert.Equal(("Resolved", 50), (state, offset));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(v), out _, out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["open"])), out _, out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["All"])), out _, out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["Open", "Resolved"])), out _, out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["Open"]), ("actorId", [Guid.NewGuid().ToString()])), out _, out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["Open"]), ("tenantId", [Guid.NewGuid().ToString()])), out _, out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(v, ("state", ["Open"]), ("offset", ["7"])), out _, out _, out _));
        Assert.False(SyncConflictCenterEndpoints.TryReviewQuery(Q(("vesselId", [Vessel.ToString("N")]), ("state", ["Open"])), out _, out _, out _));
    }

    [Fact]
    public void Review_state_rule_matches_the_owner_projection_and_never_crosses_vessels_or_chains()
    {
        var other = Guid.NewGuid(); var key = Guid.NewGuid(); var t0 = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
        SyncConflictOutcomeRow Row(Guid actor, Guid vessel, Guid chain, string result, Guid? parent = null) => new() { ActorId = actor, VesselId = vessel, Key = chain,
            CommandId = Guid.NewGuid(), ParentCommandId = parent, Result = result, ResourceId = Guid.NewGuid(), ReceivedAt = t0 };
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var open = Row(a, Vessel, key, "MaterialConflict");
        var resolved = Row(b, Vessel, key, "MaterialConflict"); var resolution = Row(b, Vessel, key, "Committed", resolved.CommandId);
        var superseded = Row(a, Vessel, key, "MaterialConflict"); var again = Row(a, Vessel, key, "MaterialConflict", superseded.CommandId);
        var foreign = Row(a, other, key, "MaterialConflict");
        // A successor in another chain (enrollment/snapshot) never resolves this one.
        var crossChain = Row(a, Vessel, Guid.NewGuid(), "Committed", open.CommandId);
        var committed = Row(a, Vessel, key, "Committed");
        var rows = new[] { open, resolved, resolution, superseded, again, foreign, crossChain, committed }.AsQueryable();
        Assert.Equal(new[] { open.CommandId, again.CommandId }.Order(), SyncConflictCenterEndpoints.InState(rows, Vessel, null, "Open").Select(r => r.CommandId).Order());
        Assert.Equal([superseded.CommandId], SyncConflictCenterEndpoints.InState(rows, Vessel, null, "Superseded").Select(r => r.CommandId));
        Assert.Equal([resolved.CommandId], SyncConflictCenterEndpoints.InState(rows, Vessel, null, "Resolved").Select(r => r.CommandId));
        // The owner filter keeps only that actor's captures; the reviewer (null) sees every actor of the vessel, never another vessel.
        Assert.Empty(SyncConflictCenterEndpoints.InState(rows, Vessel, b, "Open"));
        Assert.DoesNotContain(foreign.CommandId, SyncConflictCenterEndpoints.InState(rows, Vessel, null, "Open").Select(r => r.CommandId));
        Assert.Equal([foreign.CommandId], SyncConflictCenterEndpoints.InState(rows, other, null, "Open").Select(r => r.CommandId));
    }

    [Fact]
    public void Review_right_is_a_known_settings_permission_outside_every_bundle_and_never_a_source_read_right()
    {
        Assert.Contains(SyncConflictCenterEndpoints.ReviewPermission, ActorResolver.KnownPermissions);
        Assert.Equal(("settings", AccessLevel.Approve), TenantRolePolicy.Classify(SyncConflictCenterEndpoints.ReviewPermission));
        Assert.All(MembershipRoleBundles.All, b => Assert.DoesNotContain(SyncConflictCenterEndpoints.ReviewPermission, b.Permissions));
        TrustedActor Actor(params string[] p) => new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. p], false, false, [new(Vessel)]);
        var onlyReview = Actor(SyncConflictCenterEndpoints.ReviewPermission);
        Assert.True(SyncConflictCenterEndpoints.Reviewer(onlyReview));
        Assert.False(SyncConflictCenterEndpoints.Reviewer(Actor("crew.read")));
        // The reviewer right alone opens no source: every source stays NotPermitted without its ordinary read right.
        Assert.All(SyncConflictCenterEndpoints.ReviewSourceStates(onlyReview), s => Assert.Equal("NotPermitted", s.State));
        Assert.False(SyncConflictCenterEndpoints.CanOpen(onlyReview));
        var crewReviewer = Actor(SyncConflictCenterEndpoints.ReviewPermission, "crew.read", "hse.safety_event.read");
        var states = SyncConflictCenterEndpoints.ReviewSourceStates(crewReviewer).ToDictionary(s => s.Source, s => s.State);
        Assert.Equal("Included", states["crewAssignment"]); Assert.Equal("NotPermitted", states["riskAssessment"]);
        // Safety event offline capture only creates new drafts: never "Included" with a silent zero.
        Assert.Equal("CreateOnly", states["safetyEvent"]);
        Assert.Equal(9, states.Count);
    }

    [Fact]
    public void Review_item_contract_carries_no_value_version_or_resolution_payload()
    {
        var names = typeof(SyncConflictReviewItemDto).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "ActorId", "ActorName", "ActorNameState", "CapturedAt", "CommandId", "ReceivedAt", "ResourceId", "ResourceKind", "Source", "State" }, names);
    }

    // OFF-08 QA finding 2: a successor counts only in the same chain of the same capture owner.
    [Fact]
    public void A_successor_of_another_actor_never_resolves_or_supersedes_a_conflict()
    {
        var t0 = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero); var key = Guid.NewGuid(); var owner = Guid.NewGuid(); var stranger = Guid.NewGuid();
        var conflict = new SyncConflictOutcomeRow { ActorId = owner, VesselId = Vessel, Key = key, CommandId = Guid.NewGuid(), Result = "MaterialConflict", ReceivedAt = t0 };
        var foreignCommitted = new SyncConflictOutcomeRow { ActorId = stranger, VesselId = Vessel, Key = key, CommandId = Guid.NewGuid(), ParentCommandId = conflict.CommandId, Result = "Committed", ReceivedAt = t0 };
        var foreignConflict = new SyncConflictOutcomeRow { ActorId = stranger, VesselId = Vessel, Key = key, CommandId = Guid.NewGuid(), ParentCommandId = conflict.CommandId, Result = "MaterialConflict", ReceivedAt = t0 };
        var rows = new[] { conflict, foreignCommitted, foreignConflict }.AsQueryable();
        Assert.Contains(conflict.CommandId, SyncConflictCenterEndpoints.InState(rows, Vessel, null, "Open").Select(r => r.CommandId));
        Assert.DoesNotContain(conflict.CommandId, SyncConflictCenterEndpoints.InState(rows, Vessel, null, "Superseded").Select(r => r.CommandId));
        Assert.DoesNotContain(conflict.CommandId, SyncConflictCenterEndpoints.InState(rows, Vessel, null, "Resolved").Select(r => r.CommandId));
        Assert.Contains(conflict.CommandId, SyncConflictCenterEndpoints.OpenConflictsOf(rows).Select(r => r.CommandId));
        var own = new SyncConflictOutcomeRow { ActorId = owner, VesselId = Vessel, Key = key, CommandId = Guid.NewGuid(), ParentCommandId = conflict.CommandId, Result = "Committed", ReceivedAt = t0 };
        var withOwn = new[] { conflict, foreignCommitted, own }.AsQueryable();
        Assert.DoesNotContain(conflict.CommandId, SyncConflictCenterEndpoints.OpenConflictsOf(withOwn).Select(r => r.CommandId));
        Assert.Equal([conflict.CommandId], SyncConflictCenterEndpoints.InState(withOwn, Vessel, null, "Resolved").Select(r => r.CommandId));
    }

    // OFF-08 QA finding 3: the reviewer merge is deterministic for equal receipt times, pages without overlap and reports hasMore exactly.
    [Fact]
    public void Reviewer_page_order_is_deterministic_for_equal_receipts_and_hasMore_is_exact()
    {
        var t0 = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
        SyncConflictCenterEndpoints.ReviewRow Row(string source, int i, DateTimeOffset at) => new(source, new SyncConflictOutcomeRow { ActorId = Guid.NewGuid(), VesselId = Vessel,
            Key = Guid.NewGuid(), CommandId = Guid.Parse($"00000000-0000-4000-8000-{i:D12}"), Result = "MaterialConflict", ReceivedAt = at });
        var rows = Enumerable.Range(0, 30).Select(i => Row(i % 2 == 0 ? "crewAssignment" : "riskAssessment", i, t0))
            .Append(Row("tugPlan", 99, t0.AddMinutes(1)))
            // The same command id from two sources keeps a stable source order.
            .Append(Row("workOrderEvidence", 5, t0)).ToArray();
        var first = SyncConflictCenterEndpoints.ReviewPage(rows, 0); var shuffled = SyncConflictCenterEndpoints.ReviewPage(rows.Reverse().OrderBy(r => r.Row.Key), 0);
        Assert.Equal(first.Page.Select(r => (r.Source, r.Row.CommandId)), shuffled.Page.Select(r => (r.Source, r.Row.CommandId)));
        Assert.Equal("tugPlan", first.Page[0].Source); // newest receipt first
        var five = first.Page.Concat(SyncConflictCenterEndpoints.ReviewPage(rows, 25).Page).Where(r => r.Row.CommandId == Guid.Parse("00000000-0000-4000-8000-000000000005")).Select(r => r.Source).ToArray();
        Assert.Equal(["riskAssessment", "workOrderEvidence"], five);
        Assert.True(first.HasMore); Assert.Equal(25, first.Page.Length);
        var second = SyncConflictCenterEndpoints.ReviewPage(rows, 25);
        Assert.False(second.HasMore); Assert.Equal(7, second.Page.Length);
        Assert.Empty(first.Page.Select(r => (r.Source, r.Row.CommandId)).Intersect(second.Page.Select(r => (r.Source, r.Row.CommandId))));
        Assert.False(SyncConflictCenterEndpoints.ReviewPage(rows.Take(25), 0).HasMore); // exactly one page: no phantom next page
        Assert.True(SyncConflictCenterEndpoints.ReviewPage(rows.Take(26), 0).HasMore);
        Assert.Empty(SyncConflictCenterEndpoints.ReviewPage(rows, 50).Page);
    }

    // OFF-08 QA finding 1: per-vessel landing counts merge every source, cap like the badge and order deterministically.
    [Fact]
    public void Scope_vessels_merge_sources_cap_counts_and_list()
    {
        var a = Guid.Parse("00000000-0000-4000-8000-00000000000a"); var b = Guid.Parse("00000000-0000-4000-8000-00000000000b");
        var (vessels, more) = SyncConflictCenterEndpoints.ScopeVessels([(b, 2), (a, 1), (a, 1), (Vessel, 80), (Vessel, 80)]);
        Assert.False(more);
        Assert.Equal([(Vessel, 100), (a, 2), (b, 2)], vessels.Select(v => (v.VesselId, v.OpenCount)));
        var many = Enumerable.Range(1, 60).Select(i => (Guid.Parse($"00000000-0000-4000-8000-{i:D12}"), 1));
        var capped = SyncConflictCenterEndpoints.ScopeVessels(many);
        Assert.True(capped.HasMore); Assert.Equal(SyncConflictCenterEndpoints.ScopeVesselCap, capped.Vessels.Length);
        Assert.Empty(SyncConflictCenterEndpoints.ScopeVessels([]).Vessels);
        var names = typeof(SyncConflictScopeDto).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "Basis", "CanReview", "HasMore", "ReadAt", "Vessels" }, names);
    }
}

public sealed partial class DirectoryWorkspaceTests
{
    private string ConflictCenterPath => $"/api/v1/sync/conflicts?vesselId={SeedVessel.Id:D}";

    [Fact]
    public async Task Conflict_center_lists_only_own_scoped_conflicts_without_values_and_tracks_reasoned_resolution()
    {
        await using var host = OfflineHost(); using var c = Client(host); using var anonymous = Client(host, false); await Token(c);
        using var unauthenticated = await anonymous.GetAsync(ConflictCenterPath, Ct); Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        var empty = (await c.GetFromJsonAsync<SyncConflictPageDto>(ConflictCenterPath, Ct))!;
        Assert.Empty(empty.Items); Assert.Contains(empty.Sources, s => s.Source == "crewAssignment" && s.State == "Included");

        var first = await EnrollOffline(c); var other = await EnrollOffline(c);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(c, other, Captured(other, "SYNTHETIC-B"))).StatusCode);
        var local = Captured(first); using var conflicted = await Deliver(c, first, local);
        var conflict = (await conflicted.Content.ReadFromJsonAsync<OfflineOutcomeDto>(Ct))!; Assert.Equal("MaterialConflict", conflict.Result);

        using var listed = await c.GetAsync(ConflictCenterPath, Ct); var raw = await listed.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.DoesNotContain("SYNTHETIC-A", raw); Assert.DoesNotContain("SYNTHETIC-B", raw); // values stay behind the protected detail
        var page = (await listed.Content.ReadFromJsonAsync<SyncConflictPageDto>(Ct))!;
        var item = Assert.Single(page.Items);
        Assert.Equal(("crewAssignment", local.CommandId, first.Id, "Open"), (item.Source, item.CommandId, item.EnrollmentId, item.State));
        Assert.Equal(local.BaseVersion, item.BaseVersion); Assert.Equal(conflict.ServerVersion, item.ServerVersionAtConflict);

        // Listing never resolves: the conflict stays open until an explicit reasoned expected-version command.
        Assert.Equal("Open", Assert.Single((await c.GetFromJsonAsync<SyncConflictPageDto>(ConflictCenterPath, Ct))!.Items).State);
        var resolution = Captured(first, null) with { ParentCommandId = local.CommandId, BaseVersion = conflict.ServerVersion,
            ExpectedServerVersion = conflict.ServerVersion, Choice = "keepServer", Reason = "FICTIONAL explicit human reconciliation" };
        Assert.Equal(HttpStatusCode.OK, (await Deliver(c, first, resolution)).StatusCode);
        var after = Assert.Single((await c.GetFromJsonAsync<SyncConflictPageDto>(ConflictCenterPath, Ct))!.Items);
        Assert.Equal(("Resolved", resolution.CommandId, "Committed"), (after.State, after.ResolutionCommandId, after.ResolutionResult));

        await using var db = Db();
        Assert.Contains(await db.Set<SecurityEvent>().Where(e => e.Action == "SyncConflictList").ToArrayAsync(Ct), e => e.Result == "Success" && e.ResourceId == SeedVessel.Id);
    }

    [Fact]
    public async Task Conflict_center_rejects_foreign_vessel_and_forged_query_and_never_lists_committed_receipts()
    {
        await using var host = OfflineHost(); using var c = Client(host); await Token(c);
        var e = await EnrollOffline(c); var other = await EnrollOffline(c);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(c, other, Captured(other, "SYNTHETIC-B"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(c, e, Captured(e))).StatusCode);
        using var spoof = await c.GetAsync(ConflictCenterPath + "&actorId=" + Guid.NewGuid(), Ct); Assert.Equal(HttpStatusCode.BadRequest, spoof.StatusCode);
        using var badOffset = await c.GetAsync(ConflictCenterPath + "&offset=3", Ct); Assert.Equal(HttpStatusCode.BadRequest, badOffset.StatusCode);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        using var hidden = await c.GetAsync($"/api/v1/sync/conflicts?vesselId={foreign.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode); Assert.DoesNotContain("commandId", await hidden.Content.ReadAsStringAsync(Ct));
        // Committed receipts are never listed as conflicts; only the actor's own MaterialConflict row appears.
        var page = (await c.GetFromJsonAsync<SyncConflictPageDto>(ConflictCenterPath, Ct))!;
        var only = Assert.Single(page.Items); Assert.Equal(e.Id, only.EnrollmentId);
        await using var db = Db();
        Assert.Equal(await db.OfflineOutcomes.Where(o => o.Result == "MaterialConflict").Select(o => o.CommandId).SingleAsync(Ct), only.CommandId);
        Assert.Contains(await db.Set<SecurityEvent>().Where(x => x.Action == "SyncConflictList").ToArrayAsync(Ct), x => x.Result == "Invalid");
        Assert.Contains(await db.Set<SecurityEvent>().Where(x => x.Action == "SyncConflictList").ToArrayAsync(Ct), x => x.Result == "NotFound");
    }

    // OFF-08 (RAD-002-AC2): a second, independent account of the same synthetic membership configuration. Only the
    // actor id, permissions and scope differ; nothing is seeded as verified evidence or as a signed decision.
    private WebApplicationFactory<Program> ReviewerHost(Guid reviewer, bool review = true, Guid? tenant = null, Vessel? vessel = null, bool crewRead = true, params string[] extra)
    {
        var scoped = vessel ?? SeedVessel;
        var config = new Dictionary<string, string?>
        {
            ["Authentication:Oidc:Memberships:0:ActorId"] = reviewer.ToString(),
            ["Authentication:Oidc:Memberships:0:TenantId"] = (tenant ?? seed.Tenants[0].Id).ToString(),
            ["Authentication:Oidc:Memberships:0:ActiveCompanyId"] = scoped.CompanyId.ToString(),
            ["Authentication:Oidc:Memberships:0:TenantWideManage"] = "False",
            ["Authentication:Oidc:Memberships:0:TenantWideRead"] = "False",
            ["Authentication:Oidc:Memberships:0:VesselGrants:0:VesselId"] = scoped.Id.ToString(),
            ["Authentication:Oidc:Memberships:0:VesselGrants:0:CanEdit"] = "False",
            ["Authentication:Oidc:Memberships:0:Permissions:7"] = "unused", // no crew.write: a shore reviewer, not a capture owner
            ["Authentication:Oidc:Memberships:0:Permissions:44"] = review ? SyncConflictCenterEndpoints.ReviewPermission : "unused",
        };
        // OFF-08 QA: a reviewer without the ordinary crew read right, and extra source read rights at free indexes.
        if (!crewRead) { config["Authentication:Oidc:Memberships:0:Permissions:6"] = "unused"; config["Authentication:Oidc:Memberships:0:Permissions:10"] = "unused"; }
        for (var i = 0; i < extra.Length; i++) config[$"Authentication:Oidc:Memberships:0:Permissions:{45 + i}"] = extra[i];
        return OfflineHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(config)));
    }
    private const string ScopePath = "/api/v1/sync/conflicts/scope";
    private string ReviewPath(string state, Guid? vessel = null) => $"/api/v1/sync/conflicts/review?vesselId={vessel ?? SeedVessel.Id:D}&state={state}";

    [Fact]
    [Trait("Requirement", "RAD-002-AC2")]
    public async Task Reviewer_lists_every_actors_scoped_conflicts_value_free_cannot_read_values_and_never_resolves()
    {
        await using var host = OfflineHost(); using var owner = Client(host); await Token(owner);
        var first = await EnrollOffline(owner); var other = await EnrollOffline(owner);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, other, Captured(other, "SYNTHETIC-B"))).StatusCode);
        var local = Captured(first); using var conflicted = await Deliver(owner, first, local);
        var conflict = (await conflicted.Content.ReadFromJsonAsync<OfflineOutcomeDto>(Ct))!; Assert.Equal("MaterialConflict", conflict.Result);

        var reviewerId = Guid.NewGuid();
        await using var reviewerHost = ReviewerHost(reviewerId); using var reviewer = Client(reviewerHost); await Token(reviewer);
        using var listed = await reviewer.GetAsync(ReviewPath("Open"), Ct); var raw = await listed.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        // Value-free: no captured or server value, no version, no enrollment and no resolution payload.
        Assert.DoesNotContain("SYNTHETIC-A", raw); Assert.DoesNotContain("SYNTHETIC-B", raw);
        Assert.DoesNotContain("baseVersion", raw); Assert.DoesNotContain("enrollmentId", raw); Assert.DoesNotContain("resolution", raw);
        var page = (await listed.Content.ReadFromJsonAsync<SyncConflictReviewPageDto>(Ct))!;
        var item = Assert.Single(page.Items);
        Assert.Equal(("crewAssignment", local.CommandId, actorId, "Open"), (item.Source, item.CommandId, item.ActorId, item.State));
        // Without hr.employment.read + crew.read the person behind the capture stays Restricted (crew identity policy).
        Assert.Equal(("Restricted", (string?)null), (item.ActorNameState, item.ActorName));
        Assert.Contains(page.Sources, s => s.Source == "safetyEvent" && s.State is "CreateOnly" or "NotPermitted");
        // The reviewer's own list stays own-captures only.
        Assert.Empty((await reviewer.GetFromJsonAsync<SyncConflictPageDto>(ConflictCenterPath, Ct))!.Items);
        // Values stay behind the owning source's protected detail, which re-checks ownership and the ordinary command right.
        using var detail = await reviewer.GetAsync($"/api/v1/{OfflinePath}/{first.Id}/conflicts/{local.CommandId}", Ct);
        Assert.NotEqual(HttpStatusCode.OK, detail.StatusCode);
        var detailRaw = await detail.Content.ReadAsStringAsync(Ct); Assert.DoesNotContain("SYNTHETIC-A", detailRaw); Assert.DoesNotContain("SYNTHETIC-B", detailRaw);
        // The reviewer cannot replay a resolution through the owner's enrollment (device key and ownership).
        var forged = Captured(first, null) with { ParentCommandId = local.CommandId, BaseVersion = conflict.ServerVersion,
            ExpectedServerVersion = conflict.ServerVersion, Choice = "keepServer", Reason = "FICTIONAL reviewer attempt" };
        using var refused = await Deliver(reviewer, first, forged); Assert.NotEqual(HttpStatusCode.OK, refused.StatusCode);
        // Shore-side alert: the reviewer's badge counts the other actor's open conflict (count only).
        var badges = (await reviewer.GetFromJsonAsync<WorkspaceBadgesDto>("/api/v1/workspace/badges", Ct))!;
        Assert.Equal(("KNOWN", (int?)1), badges.Badges.Where(b => b.Key == "offline-conflict-center").Select(b => (b.State, b.Count)).Single());
        Assert.DoesNotContain(local.CommandId.ToString(), await (await reviewer.GetAsync("/api/v1/workspace/badges", Ct)).Content.ReadAsStringAsync(Ct));

        // Only the owner's explicit reasoned resolution moves it from Open to Resolved; listing never resolves.
        Assert.Single((await reviewer.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Open"), Ct))!.Items);
        var resolution = Captured(first, null) with { ParentCommandId = local.CommandId, BaseVersion = conflict.ServerVersion,
            ExpectedServerVersion = conflict.ServerVersion, Choice = "keepServer", Reason = "FICTIONAL explicit human reconciliation" };
        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, first, resolution)).StatusCode);
        Assert.Empty((await reviewer.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Open"), Ct))!.Items);
        Assert.Empty((await reviewer.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Superseded"), Ct))!.Items);
        var done = Assert.Single((await reviewer.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Resolved"), Ct))!.Items);
        Assert.Equal((local.CommandId, "Resolved"), (done.CommandId, done.State));

        await using var db = Db();
        // Attributed audit of the resolution (owner, reason retained in the owner's outcome) and of every reviewer read.
        Assert.Contains(await db.Set<SecurityEvent>().Where(e => e.Action == "SyncConflictReview").ToArrayAsync(Ct), e => e.Result == "Success" && e.ResourceId == SeedVessel.Id);
        var outcome = await db.OfflineOutcomes.SingleAsync(o => o.ParentCommandId == local.CommandId, Ct);
        Assert.Equal(actorId, outcome.ActorId); Assert.NotEqual(reviewerId, outcome.ActorId);
    }

    [Fact]
    [Trait("Requirement", "RAD-002-AC2")]
    public async Task Reviewer_never_sees_another_vessel_or_tenant_and_needs_the_review_right()
    {
        await using var host = OfflineHost(); using var owner = Client(host); await Token(owner);
        var first = await EnrollOffline(owner); var other = await EnrollOffline(owner);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, other, Captured(other, "SYNTHETIC-B"))).StatusCode);
        Assert.Equal("MaterialConflict", (await (await Deliver(owner, first, Captured(first))).Content.ReadFromJsonAsync<OfflineOutcomeDto>(Ct))!.Result);

        // Same tenant, scope limited to the sibling vessel: the conflict vessel is out of scope (404, nothing listed).
        var sibling = seed.Vessels.First(v => v.TenantId == seed.Tenants[0].Id && v.Id != SeedVessel.Id);
        await using var siblingHost = ReviewerHost(Guid.NewGuid(), vessel: sibling); using var siblingReviewer = Client(siblingHost); await Token(siblingReviewer);
        using var outOfScope = await siblingReviewer.GetAsync(ReviewPath("Open"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, outOfScope.StatusCode); Assert.DoesNotContain("commandId", await outOfScope.Content.ReadAsStringAsync(Ct));
        Assert.Empty((await siblingReviewer.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Open", sibling.Id), Ct))!.Items);
        var siblingBadges = (await siblingReviewer.GetFromJsonAsync<WorkspaceBadgesDto>("/api/v1/workspace/badges", Ct))!;
        Assert.All(siblingBadges.Badges.Where(b => b.Key == "offline-conflict-center"), b => Assert.Equal(0, b.Count));

        // Another tenant: the conflict vessel does not exist for it; its own vessel lists nothing of tenant 0.
        var foreign = seed.Vessels.First(v => v.TenantId != seed.Tenants[0].Id);
        await using var foreignHost = ReviewerHost(Guid.NewGuid(), tenant: foreign.TenantId, vessel: foreign); using var foreignReviewer = Client(foreignHost); await Token(foreignReviewer);
        using var crossTenant = await foreignReviewer.GetAsync(ReviewPath("Open"), Ct);
        Assert.Equal(HttpStatusCode.NotFound, crossTenant.StatusCode); Assert.DoesNotContain("commandId", await crossTenant.Content.ReadAsStringAsync(Ct));
        // OFF-08 QA: one expected outcome. The foreign reviewer is a valid reviewer of its own tenant's vessel: 200 with no row of tenant 0.
        using var own = await foreignReviewer.GetAsync(ReviewPath("Open", foreign.Id), Ct);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Empty((await own.Content.ReadFromJsonAsync<SyncConflictReviewPageDto>(Ct))!.Items);
        var foreignScope = (await foreignReviewer.GetFromJsonAsync<SyncConflictScopeDto>(ScopePath, Ct))!;
        Assert.True(foreignScope.CanReview); Assert.Empty(foreignScope.Vessels);

        // Without the review right: 403, never an empty "all clear" list. Forged selectors are rejected.
        await using var plainHost = ReviewerHost(Guid.NewGuid(), review: false); using var plain = Client(plainHost); await Token(plain);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync(ReviewPath("Open"), Ct)).StatusCode);
        await using var reviewerHost = ReviewerHost(Guid.NewGuid()); using var reviewer = Client(reviewerHost); await Token(reviewer);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.GetAsync(ReviewPath("Open") + "&actorId=" + actorId, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.GetAsync($"/api/v1/sync/conflicts/review?vesselId={SeedVessel.Id:D}", Ct)).StatusCode);

        await using var db = Db();
        var events = await db.Set<SecurityEvent>().Where(e => e.Action == "SyncConflictReview").ToArrayAsync(Ct);
        Assert.Contains(events, e => e.Result == "Denied"); Assert.Contains(events, e => e.Result == "NotFound"); Assert.Contains(events, e => e.Result == "Invalid");
    }

    // OFF-08 QA finding 3: the reviewer right never widens a source. A source without its ordinary read right is absent from the
    // reviewer list, the landing scope and the badge, whoever captured the conflict.
    [Fact]
    [Trait("Requirement", "RAD-002-AC2")]
    public async Task Reviewer_sees_crew_and_risk_conflicts_only_with_their_ordinary_read_rights_and_the_landing_scope_matches_the_badge()
    {
        // A crew assignment conflict of the default capture owner.
        await using var host = OfflineHost(); using var owner = Client(host); await Token(owner);
        var first = await EnrollOffline(owner); var other = await EnrollOffline(owner);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, other, Captured(other, "SYNTHETIC-B"))).StatusCode);
        var crewCapture = Captured(first);
        Assert.Equal("MaterialConflict", (await (await Deliver(owner, first, crewCapture)).Content.ReadFromJsonAsync<OfflineOutcomeDto>(Ct))!.Result);
        // A risk assessment draft conflict of a second, independent capture owner.
        var clock = new DailyOfflineClock(); var riskOwner = Guid.NewGuid(); await using var riskHost = RiskOfflineHost(clock, riskOwner); using var rc = Client(riskHost);
        RiskActor(riskHost.Services, riskOwner, RiskWritePermissions); await Token(rc);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(rc, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], OfflineContent(), [])));
        var e = await EnrollRiskOffline(rc);
        var riskCapture = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { Content = draft.Content with { Hazards = [OfflineHazard()] }, Links = [] };
        await RiskOk<RiskAssessmentDto>(await Send(rc, RiskPath($"/{draft.Id}"), new RiskAssessmentUpdateCommand(draft.Version, draft.Content with { Title = "FICTIONAL online title" }, []), update: true));
        Assert.Equal(RiskAssessmentOfflineRules.MaterialConflict, (await RiskOfflineOutcome(await DeliverRisk(rc, e, riskCapture))).Result);

        // Review right + risk read, no crew read: only the risk conflict, never the crew one.
        await using var riskReviewerHost = ReviewerHost(Guid.NewGuid(), crewRead: false, extra: "hse.risk.read"); using var riskReviewer = Client(riskReviewerHost); await Token(riskReviewer);
        var riskPage = (await riskReviewer.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Open"), Ct))!;
        var riskRow = Assert.Single(riskPage.Items);
        Assert.Equal(("riskAssessment", riskCapture.CommandId, riskOwner, RiskAssessmentOfflineRules.Edit), (riskRow.Source, riskRow.CommandId, riskRow.ActorId, riskRow.ResourceKind));
        Assert.Contains(riskPage.Sources, s => s.Source == "crewAssignment" && s.State == "NotPermitted");
        Assert.DoesNotContain(crewCapture.CommandId.ToString(), await (await riskReviewer.GetAsync(ReviewPath("Open"), Ct)).Content.ReadAsStringAsync(Ct));
        var riskScope = (await riskReviewer.GetFromJsonAsync<SyncConflictScopeDto>(ScopePath, Ct))!;
        Assert.Equal((true, "AllActors"), (riskScope.CanReview, riskScope.Basis));
        Assert.Equal((SeedVessel.Id, 1), riskScope.Vessels.Select(v => (v.VesselId, v.OpenCount)).Single());
        var riskBadge = (await riskReviewer.GetFromJsonAsync<WorkspaceBadgesDto>("/api/v1/workspace/badges", Ct))!;
        Assert.Equal(("KNOWN", (int?)1), riskBadge.Badges.Where(b => b.Key == "offline-conflict-center").Select(b => (b.State, b.Count)).Single());

        // Review right + crew read, no risk read: only the crew conflict.
        await using var crewReviewerHost = ReviewerHost(Guid.NewGuid()); using var crewReviewer = Client(crewReviewerHost); await Token(crewReviewer);
        var crewPage = (await crewReviewer.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Open"), Ct))!;
        Assert.Equal(("crewAssignment", crewCapture.CommandId), crewPage.Items.Select(i => (i.Source, i.CommandId)).Single());
        Assert.Contains(crewPage.Sources, s => s.Source == "riskAssessment" && s.State == "NotPermitted");
        Assert.Equal(1, (await crewReviewer.GetFromJsonAsync<SyncConflictScopeDto>(ScopePath, Ct))!.Vessels.Single().OpenCount);

        // Review right alone: an explicit, empty, all-NotPermitted page (no source), no badge, no vessel in the landing scope.
        await using var bareHost = ReviewerHost(Guid.NewGuid(), crewRead: false); using var bare = Client(bareHost); await Token(bare);
        var barePage = (await bare.GetFromJsonAsync<SyncConflictReviewPageDto>(ReviewPath("Open"), Ct))!;
        Assert.Empty(barePage.Items); Assert.All(barePage.Sources.Where(s => s.Source != "safetyEvent"), s => Assert.Equal("NotPermitted", s.State));
        Assert.DoesNotContain((await bare.GetFromJsonAsync<WorkspaceBadgesDto>("/api/v1/workspace/badges", Ct))!.Badges, b => b.Key == "offline-conflict-center");
        Assert.Empty((await bare.GetFromJsonAsync<SyncConflictScopeDto>(ScopePath, Ct))!.Vessels);

        // The capture owner (no review right) counts only the own conflict, the same as the own badge; closed query.
        var ownScope = (await owner.GetFromJsonAsync<SyncConflictScopeDto>(ScopePath, Ct))!;
        Assert.Equal((false, "Own", 1), (ownScope.CanReview, ownScope.Basis, ownScope.Vessels.Single().OpenCount));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.GetAsync($"{ScopePath}?vesselId={SeedVessel.Id:D}", Ct)).StatusCode);
        await using var db = Db();
        var events = await db.Set<SecurityEvent>().Where(x => x.Action == "SyncConflictScope").ToArrayAsync(Ct);
        Assert.Contains(events, x => x.Result == "Success"); Assert.Contains(events, x => x.Result == "Invalid");
    }

    [Fact]
    [Trait("Requirement", "RAD-002-AC2")]
    public async Task Deck_only_daily_reviewer_never_sees_engine_or_noon_conflicts()
    {
        var clock = new DailyOfflineClock(); await using var dailyHost = DailyOfflineHost(clock); using var dc = Client(dailyHost); DailyOfflinePermissions(dailyHost.Services); await Token(dc);
        var deck = await EnrollDailyOffline(dc, "Deck", Guid.NewGuid()); var engine = await EnrollDailyOffline(dc, "Engine", Guid.NewGuid()); var noon = await EnrollDailyOffline(dc, "Noon", Guid.NewGuid());
        // Explicit owned list-only conflict fixtures (the list reads metadata only; no value or protected context is opened).
        var commands = new Dictionary<string, Guid>();
        await using (var db = Db())
        {
            foreach (var e in new[] { deck, engine, noon })
            {
                commands[e.Kind] = Guid.NewGuid();
                db.DailyOfflineOutcomes.Add(new() { TenantId = e.TenantId, ActorId = e.ActorId, VesselId = e.VesselId, Kind = e.Kind, RecordId = e.RecordId, EnrollmentId = e.Id,
                    CommandId = commands[e.Kind], Digest = new string('A', 64), Result = "MaterialConflict", BaseVersion = 0, ServerVersion = 0, Revision = 0, OutcomeJson = "{}",
                    ProtectedContext = "synthetic-list-only-fixture", ReceivedAt = clock.Current });
            }
            await db.SaveChangesAsync(Ct);
        }
        await using var deckHost = ReviewerHost(Guid.NewGuid(), crewRead: false, extra: "daily.deck.read"); using var deckReviewer = Client(deckHost); await Token(deckReviewer);
        using var listed = await deckReviewer.GetAsync(ReviewPath("Open"), Ct); var raw = await listed.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        var page = (await listed.Content.ReadFromJsonAsync<SyncConflictReviewPageDto>(Ct))!;
        var row = Assert.Single(page.Items);
        Assert.Equal(("dailyRecord", "Deck", commands["Deck"], deck.RecordId), (row.Source, row.ResourceKind, row.CommandId, row.ResourceId));
        Assert.Null(row.CapturedAt); // daily outcomes keep no client capture time: unknown, never invented
        Assert.DoesNotContain(commands["Engine"].ToString(), raw); Assert.DoesNotContain(commands["Noon"].ToString(), raw);
        Assert.Contains(page.Sources, s => s.Source == "dailyRecord" && s.State == "Partial");
        Assert.Equal(1, (await deckReviewer.GetFromJsonAsync<SyncConflictScopeDto>(ScopePath, Ct))!.Vessels.Single().OpenCount);
        var badge = (await deckReviewer.GetFromJsonAsync<WorkspaceBadgesDto>("/api/v1/workspace/badges", Ct))!;
        Assert.Equal(("KNOWN", (int?)1), badge.Badges.Where(b => b.Key == "offline-conflict-center").Select(b => (b.State, b.Count)).Single());
    }
}
