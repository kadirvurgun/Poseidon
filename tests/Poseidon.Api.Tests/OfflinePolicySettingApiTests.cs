using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-09 (docs/analysis/rad-001-002-gap-20261213.md OFF-09): offline policies as a tenant setting with a second person's approval.
// Real PostgreSQL (DirectoryWorkspaceTests host, Category=Integration). Every account here is a separate synthetic membership of the
// same configuration; nothing is seeded as an approval, a verified record or a signed decision.
public sealed partial class DirectoryWorkspaceTests
{
    private const string PolicySettingsPath = "offline-policy-settings";

    private WebApplicationFactory<Program> PolicyHost(Guid person, bool draft, bool approve, Vessel? vessel = null) =>
        OfflineHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Oidc:Memberships:0:ActorId"] = person.ToString(),
            ["Authentication:Oidc:Memberships:0:ActorKind"] = "Human",
            ["Authentication:Oidc:Memberships:0:TenantId"] = (vessel ?? SeedVessel).TenantId.ToString(),
            ["Authentication:Oidc:Memberships:0:ActiveCompanyId"] = (vessel ?? SeedVessel).CompanyId.ToString(),
            ["Authentication:Oidc:Memberships:0:VesselGrants:0:VesselId"] = (vessel ?? SeedVessel).Id.ToString(),
            ["Authentication:Oidc:Memberships:0:Permissions:200"] = OfflinePolicySettingsPolicy.ReadPermission,
            ["Authentication:Oidc:Memberships:0:Permissions:201"] = draft ? OfflinePolicySettingsPolicy.DraftPermission : "unused",
            ["Authentication:Oidc:Memberships:0:Permissions:202"] = approve ? OfflinePolicySettingsPolicy.ApprovePermission : "unused",
        })));

    private static OfflinePolicySettingContent PolicyTable(bool crew = true, int? crewLease = 1800) => new([.. OfflinePolicySettingsPolicy.ModuleKeys.Select(k =>
        k == OfflinePolicySettingsPolicy.CrewWatch
            ? new OfflineModuleSetting(k, crew, crew ? crewLease : null, null, crew ? "KURGUSAL-SINIF-OFF09" : null)
            : new OfflineModuleSetting(k, false, null, null, null))]);

    private async Task<OfflinePolicyRevisionDto> Propose(HttpClient client, OfflinePolicySettingContent content, uint? expectedApproved = null)
    {
        using var response = await Send(client, PolicySettingsPath, new { id = Guid.NewGuid(), expectedApprovedVersion = expectedApproved, content,
            reason = "KURGUSAL çevrimdışı politika değişikliği gerekçesi" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OfflinePolicyRevisionDto>(Ct))!;
    }
    private Task<HttpResponseMessage> DecidePolicy(HttpClient client, OfflinePolicyRevisionDto r, string decision) =>
        Send(client, $"{PolicySettingsPath}/{r.Id}/decision", new { expectedVersion = r.Version, contentHash = r.Hash, decision,
            reason = "KURGUSAL ikinci kişi karar gerekçesi" });

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public async Task Approved_setting_change_forces_renewal_old_enrollment_replay_is_refused_and_server_data_is_kept()
    {
        await using var host = OfflineHost(); using var owner = Client(host); await Token(owner);
        var old = await EnrollOffline(owner);
        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, old, Captured(old))).StatusCode);

        var proposerId = Guid.NewGuid(); var approverId = Guid.NewGuid();
        await using var proposerHost = PolicyHost(proposerId, draft: true, approve: true); using var proposer = Client(proposerHost); await Token(proposer);
        await using var approverHost = PolicyHost(approverId, draft: false, approve: true); using var approver = Client(approverHost); await Token(approver);
        var proposal = await Propose(proposer, PolicyTable());
        Assert.Equal("PROPOSED", proposal.State); Assert.True(proposal.ProposedByMe); Assert.False(proposal.CanApprove);
        Assert.Equal("separation_of_duties", proposal.ApproveBlockedReason);
        // A proposal enables or changes nothing: the old enrollment still replays.
        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, old, Captured(old, "SYNTHETIC-B"))).StatusCode);

        using var approved = await DecidePolicy(approver, proposal, "APPROVE"); Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var revision = (await approved.Content.ReadFromJsonAsync<OfflinePolicyRevisionDto>(Ct))!;
        Assert.Equal("APPROVED", revision.State); Assert.True(revision.DecidedByMe); Assert.False(revision.ProposedByMe);

        // The fingerprint changed: replay and renewal of the old enrollment are refused with the existing code; nothing is applied.
        using var refused = await Deliver(owner, old, Captured(old));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode); Assert.Contains("offline_policy_denied", await refused.Content.ReadAsStringAsync(Ct));
        using var renew = await Send(owner, $"{OfflinePath}/{old.Id}/renew", new { }); Assert.Equal(HttpStatusCode.Forbidden, renew.StatusCode);
        await using (var db = Db())
        {
            // Server data is kept: the old enrollment is neither deleted nor revoked and its committed outcomes remain.
            var enrollment = await db.OfflineEnrollments.SingleAsync(e => e.Id == old.Id, Ct);
            Assert.Null(enrollment.RevokedAt); Assert.Equal(old.PolicyVersion, enrollment.PolicyVersion);
            Assert.Equal(2, await db.OfflineOutcomes.CountAsync(o => o.EnrollmentId == old.Id, Ct));
            var setting = await db.OfflinePolicySettings.SingleAsync(r => r.Id == proposal.Id, Ct);
            Assert.Equal((proposerId, (Guid?)approverId, "APPROVED"), (setting.ProposedBy, setting.DecidedBy, setting.State));
            // Audited path: the revision rows carry attributed audit events; the content is a revision reference, never copied.
            var events = await db.AuditEvents.Where(a => a.EntityType == nameof(OfflinePolicySetting)).ToArrayAsync(Ct);
            Assert.Equal(2, events.Length);
            Assert.All(events, e => Assert.DoesNotContain("KURGUSAL", e.ChangeSummary));
            Assert.Contains(events, e => e.ActorId == approverId.ToString());
        }
        // A new enrollment under the restricted policy works; its lease is the shorter tenant value.
        var renewed = await EnrollOffline(owner);
        Assert.True(renewed.ExpiresAt <= renewed.ServerTime.AddSeconds(1800));
        Assert.Equal(HttpStatusCode.OK, (await Deliver(owner, renewed, Captured(renewed, "SYNTHETIC-B"))).StatusCode);

        var view = (await proposer.GetFromJsonAsync<OfflinePolicySettingsDto>("/api/v1/" + PolicySettingsPath, Ct))!;
        var crew = view.Modules.Single(m => m.Module == OfflinePolicySettingsPolicy.CrewWatch);
        Assert.Equal(("TENANT_SETTING", true, (int?)1800), (crew.Source, crew.EffectiveEnabled, crew.EffectiveLeaseSeconds));
        Assert.All(view.Modules.Where(m => m.Module != OfflinePolicySettingsPolicy.CrewWatch), m => Assert.False(m.EffectiveEnabled));
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public async Task Self_approval_is_refused_one_open_proposal_and_a_disabled_module_closes_enrollment()
    {
        var proposerId = Guid.NewGuid(); var approverId = Guid.NewGuid();
        await using var proposerHost = PolicyHost(proposerId, draft: true, approve: true); using var proposer = Client(proposerHost); await Token(proposer);
        await using var approverHost = PolicyHost(approverId, draft: true, approve: true); using var approver = Client(approverHost); await Token(approver);
        var empty = (await proposer.GetFromJsonAsync<OfflinePolicySettingsDto>("/api/v1/" + PolicySettingsPath, Ct))!;
        // No seeded approval: every module follows the operator configuration until a person approves a setting.
        Assert.Null(empty.Approved); Assert.Null(empty.Pending); Assert.All(empty.Modules, m => Assert.Equal("OPERATOR", m.Source));

        var proposal = await Propose(proposer, PolicyTable(crew: false));
        foreach (var decision in new[] { "APPROVE", "REJECT" })
        {
            using var self = await DecidePolicy(proposer, proposal, decision);
            Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode); Assert.Contains("separation_of_duties", await self.Content.ReadAsStringAsync(Ct));
        }
        using (var second = await Send(approver, PolicySettingsPath, new { id = Guid.NewGuid(), expectedApprovedVersion = (uint?)null, content = PolicyTable(),
                   reason = "KURGUSAL ikinci öneri gerekçesi" }))
        { Assert.Equal(HttpStatusCode.Conflict, second.StatusCode); Assert.Contains("pending_change_exists", await second.Content.ReadAsStringAsync(Ct)); }
        // Another person cannot withdraw it; a changed hash is a conflict.
        Assert.Equal(HttpStatusCode.Forbidden, (await DecidePolicy(approver, proposal, "WITHDRAW")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await DecidePolicy(approver, proposal with { Hash = new string('0', 64) }, "APPROVE")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DecidePolicy(approver, proposal, "APPROVE")).StatusCode);

        // The approved table closes the crew module: enrollment is refused with the existing policy code.
        await using var host = OfflineHost(); using var owner = Client(host); await Token(owner);
        using var enroll = await Send(owner, OfflinePath, new { });
        Assert.Equal(HttpStatusCode.Forbidden, enroll.StatusCode); Assert.Contains("offline_policy_denied", await enroll.Content.ReadAsStringAsync(Ct));
        await using var db = Db();
        Assert.Equal(0, await db.OfflinePolicySettings.CountAsync(r => r.State == "PROPOSED", Ct));
        var row = await db.OfflinePolicySettings.SingleAsync(r => r.Id == proposal.Id, Ct);
        row.ProposalReason = "rewritten"; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public async Task Foreign_tenant_cannot_read_or_decide_and_a_reader_without_the_right_is_denied()
    {
        var proposerId = Guid.NewGuid();
        await using var proposerHost = PolicyHost(proposerId, draft: true, approve: false); using var proposer = Client(proposerHost); await Token(proposer);
        var proposal = await Propose(proposer, PolicyTable());

        var foreignVessel = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        await using var foreignHost = PolicyHost(Guid.NewGuid(), draft: true, approve: true, foreignVessel); using var foreign = Client(foreignHost); await Token(foreign);
        var foreignView = (await foreign.GetFromJsonAsync<OfflinePolicySettingsDto>("/api/v1/" + PolicySettingsPath, Ct))!;
        Assert.Null(foreignView.Pending); Assert.Empty(foreignView.History);
        Assert.DoesNotContain(proposal.Id.ToString(), await (await foreign.GetAsync("/api/v1/" + PolicySettingsPath, Ct)).Content.ReadAsStringAsync(Ct));
        using var decided = await DecidePolicy(foreign, proposal, "APPROVE");
        Assert.Equal(HttpStatusCode.NotFound, decided.StatusCode);

        await using var plainHost = OfflineHost(); using var plain = Client(plainHost); await Token(plain);
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync("/api/v1/" + PolicySettingsPath, Ct)).StatusCode);
        await using var db = Db();
        Assert.Equal("PROPOSED", (await db.OfflinePolicySettings.SingleAsync(r => r.Id == proposal.Id, Ct)).State);
        Assert.Contains(await db.Set<SecurityEvent>().Where(e => e.Action == "OfflinePolicySettingRead").ToArrayAsync(Ct), e => e.Result == "permission_denied");
    }
    // QA fixes (PRODUCT-UX-17 "QA düzeltmeleri"): an unreadable row, per-decision rights and concurrent decisions.
    [Fact]
    [Trait("Requirement", "OFF-09")]
    public async Task Unreadable_setting_row_is_shown_as_unreadable_and_a_decision_on_it_is_an_audited_conflict()
    {
        var corrupt = Guid.NewGuid(); var proposerId = Guid.NewGuid();
        await using (var db = Db(SeedVessel.TenantId))
        {
            var revision = (await db.OfflinePolicySettings.MaxAsync(r => (long?)r.Revision, Ct) ?? 0) + 1;
            db.OfflinePolicySettings.Add(new() { TenantId = SeedVessel.TenantId, Id = corrupt, Revision = revision, State = "PROPOSED",
                ContentJson = "{\"modules\":\"broken\"}", Hash = new string('a', 64), ProposedBy = proposerId, ProposedAt = DateTimeOffset.UtcNow,
                ProposalReason = "KURGUSAL bozuk içerik", Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(Ct);
        }
        await using var approverHost = PolicyHost(Guid.NewGuid(), draft: true, approve: true); using var approver = Client(approverHost); await Token(approver);
        using var read = await approver.GetAsync("/api/v1/" + PolicySettingsPath, Ct);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var view = (await read.Content.ReadFromJsonAsync<OfflinePolicySettingsDto>(Ct))!;
        Assert.Equal(("UNREADABLE", (OfflinePolicySettingContent?)null, false, false), (view.Pending!.ContentState, view.Pending.Content, view.Pending.CanApprove, view.Pending.CanReject));
        Assert.Equal("offline_policy_setting_unreadable", view.Pending.ApproveBlockedReason);
        using var decided = await DecidePolicy(approver, view.Pending, "APPROVE");
        Assert.Equal(HttpStatusCode.Conflict, decided.StatusCode); Assert.Contains("offline_policy_setting_unreadable", await decided.Content.ReadAsStringAsync(Ct));
        await using var check = Db(SeedVessel.TenantId);
        Assert.Equal("PROPOSED", (await check.OfflinePolicySettings.SingleAsync(r => r.Id == corrupt, Ct)).State);
        Assert.Contains(await check.Set<SecurityEvent>().Where(e => e.Action == "OfflinePolicySettingCommand").ToArrayAsync(Ct), e => e.Result == "offline_policy_setting_unreadable");
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public async Task Decision_rights_are_checked_per_decision()
    {
        var proposerId = Guid.NewGuid();
        await using var proposerHost = PolicyHost(proposerId, draft: true, approve: false); using var proposer = Client(proposerHost); await Token(proposer);
        var proposal = await Propose(proposer, PolicyTable());
        // The same person without the draft right cannot withdraw even with the approve right.
        await using var approveOnlyHost = PolicyHost(proposerId, draft: false, approve: true); using var approveOnly = Client(approveOnlyHost); await Token(approveOnly);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecidePolicy(approveOnly, proposal, "WITHDRAW")).StatusCode);
        // Another person with only the draft right cannot reject or approve.
        await using var drafterHost = PolicyHost(Guid.NewGuid(), draft: true, approve: false); using var drafter = Client(drafterHost); await Token(drafter);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecidePolicy(drafter, proposal, "REJECT")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecidePolicy(drafter, proposal, "APPROVE")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DecidePolicy(proposer, proposal, "WITHDRAW")).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public async Task Concurrent_approve_and_withdraw_record_exactly_one_decision()
    {
        var proposerId = Guid.NewGuid();
        await using var proposerHost = PolicyHost(proposerId, draft: true, approve: false); using var proposer = Client(proposerHost); await Token(proposer);
        await using var approverHost = PolicyHost(Guid.NewGuid(), draft: false, approve: true); using var approver = Client(approverHost); await Token(approver);
        var proposal = await Propose(proposer, PolicyTable());
        var responses = await Task.WhenAll(DecidePolicy(approver, proposal, "APPROVE"), DecidePolicy(proposer, proposal, "WITHDRAW"));
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
            await using var db = Db(SeedVessel.TenantId);
            var row = await db.OfflinePolicySettings.SingleAsync(r => r.Id == proposal.Id, Ct);
            Assert.Equal(responses[0].StatusCode == HttpStatusCode.OK ? "APPROVED" : "WITHDRAWN", row.State);
        }
        finally { foreach (var r in responses) r.Dispose(); }
    }
}
