using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// OP-01 (docs/analysis/product-ux-gap-20261211.md §2.2): operation lists open on every vessel the reader may see. Real host, antiforgery and
// owned PostgreSQL; synthetic memberships and FICTIONAL content only. The all-vessel read is the union of the single-vessel reads of the same
// actor: never a row or a field more.
public sealed partial class DirectoryWorkspaceTests
{
    private Persistence.Vessel SecondVessel => seed.Vessels.First(v => v.TenantId == seed.Tenants[0].Id && v.Id != SeedVessel.Id);
    private Persistence.Vessel ForeignVessel => seed.Vessels.First(v => v.TenantId != seed.Tenants[0].Id);

    private void OnlySeedVessel(IServiceProvider services)
    {
        var settings = services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { TenantWideManage = false, TenantWideRead = false, VesselGrants = [new(SeedVessel.Id, true)] };
    }

    [Fact]
    [Trait("Requirement", "OP-01")]
    public async Task Risk_assessment_list_without_a_vessel_reads_every_vessel_in_scope_and_nothing_outside_it()
    {
        await using var host = Host(); using var c = Client(host);
        RiskActor(host.Services, Guid.NewGuid(), RiskPermissions); await Token(c);
        RiskAssessmentCreateCommand Create(string no) => new(Guid.NewGuid(), no, new("FICTIONAL all-vessel " + no, null, null, null, null, [], null, [], []), [], null);
        var first = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), Create("FICTIONAL-OP01-1")));
        var second = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath("", SecondVessel.Id), Create("FICTIONAL-OP01-2")));

        var all = (await c.GetFromJsonAsync<RiskAssessmentPageDto>("/api/v1/hse/risk-assessments", Ct))!;
        var a = Assert.Single(all.Items, i => i.Id == first.Id); var b = Assert.Single(all.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], all.Vessels.Select(v => v.Id).Order());
        Assert.DoesNotContain(all.Vessels, v => v.Id == ForeignVessel.Id);
        Assert.All(all.Vessels, v => Assert.True(v.CanWrite));
        Assert.True(all.CanWrite); Assert.Empty(all.Coverage);
        Assert.Equal(all.Items.OrderByDescending(i => i.SavedAt).ThenBy(i => i.Id).Select(i => i.Id), all.Items.Select(i => i.Id));

        // With a vessel the page is the vessel-scoped read of before: only that vessel's rows, the same item values.
        var one = (await c.GetFromJsonAsync<RiskAssessmentPageDto>("/api/v1/" + RiskPath(), Ct))!;
        Assert.Equal(all.Items.Where(i => i.VesselId == SeedVessel.Id), one.Items);
        Assert.True(one.CanWrite);

        // A foreign tenant's or an unknown vessel is one generic 404; malformed or extra keys are 400.
        await AssertCode(await c.GetAsync($"/api/v1/hse/risk-assessments?vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.GetAsync($"/api/v1/hse/risk-assessments?vesselId={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/risk-assessments?vesselId=not-a-guid", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/hse/risk-assessments?tenantId={SeedVessel.TenantId}", Ct)).StatusCode);

        // A reader granted one vessel sees that vessel only; the other vessel of the tenant is out of scope (404 as a filter).
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<RiskAssessmentPageDto>("/api/v1/hse/risk-assessments", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.DoesNotContain(narrow.Items, i => i.Id == second.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/hse/risk-assessments?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        RiskActor(host.Services, Guid.NewGuid(), "hse.risk_template.read"); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/hse/risk-assessments", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "OP-01")]
    [Trait("Requirement", "DEV-060")]
    public async Task Safety_event_list_without_a_vessel_applies_the_same_reporter_and_confidentiality_rules_to_every_row()
    {
        await using var host = Host(); using var c = Client(host);
        var reporter = Guid.NewGuid(); var lead = Guid.NewGuid(); var reader = Guid.NewGuid(); var at = DateTimeOffset.UtcNow.AddHours(-2);
        string On(Guid vessel, string suffix = "") => "safety-events" + suffix + "?vesselId=" + vessel;
        async Task<SafetyEventDto> Report(Guid vessel, string mode, bool submit)
        {
            var draft = await RiskOk<SafetyEventDto>(await Send(c, On(vessel), new SafetyEventCreateCommand(Guid.NewGuid(), mode, NearMiss(at),
                mode == SafetyEventPolicy.Confidential ? "IN_APP_FOLLOW_UP" : null)));
            return submit ? await RiskOk<SafetyEventDto>(await Send(c, On(vessel, $"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash))) : draft;
        }

        SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        var confidential = await Report(SeedVessel.Id, SafetyEventPolicy.Confidential, true);
        var confidentialDraft = await Report(SeedVessel.Id, SafetyEventPolicy.Confidential, false);
        var named = await Report(SeedVessel.Id, SafetyEventPolicy.Named, true);
        var draftElsewhere = await Report(SecondVessel.Id, SafetyEventPolicy.Named, false);
        var submittedElsewhere = await Report(SecondVessel.Id, SafetyEventPolicy.Named, true);
        SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, On(SeedVessel.Id, $"/{named.Id}/triage"),
            new SafetyEventTriageCommand(named.Version, "TRIAGE", "HIGH", "NO", "FICTIONAL triage for the all-vessel list test")));

        async Task<SafetyEventPageDto> Page(string query) => (await c.GetFromJsonAsync<SafetyEventPageDto>("/api/v1/safety-events" + query, Ct))!;
        // The all-vessel page holds exactly the rows (with every field) of the single-vessel pages of the same actor and filter.
        async Task<SafetyEventPageDto> SameAsPerVessel(string filter)
        {
            var all = await Page(filter.Length == 0 ? "" : "?" + filter[1..]);
            var each = new List<SafetyEventListItemDto>();
            foreach (var v in new[] { SeedVessel.Id, SecondVessel.Id }) each.AddRange((await Page($"?vesselId={v}{filter}")).Items);
            Assert.Equal(each.OrderBy(i => i.Id), all.Items.OrderBy(i => i.Id));
            Assert.Null(all.Blockers); Assert.Null(all.Capabilities);
            return all;
        }

        // A reporter without the read right: only the own reports, drafts and the vaulted confidential ones included, never a severity.
        SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        var own = await SameAsPerVessel("");
        Assert.Equal(new[] { confidential.Id, confidentialDraft.Id, named.Id, draftElsewhere.Id, submittedElsewhere.Id }.Order(), own.Items.Select(i => i.Id).Order());
        Assert.All(own.Items, i => { Assert.True(i.Mine); Assert.Null(i.Severity); });
        Assert.All(own.Vessels, v => Assert.True(v.CanWrite));

        // A reader: other people's drafts stay hidden on every vessel, severity is shown, no row is "mine", no reporter id is in the page.
        SafetyActor(host.Services, reader, SafetyEventPolicy.ReadPermission); await Token(c);
        var read = await SameAsPerVessel("");
        Assert.Equal(new[] { confidential.Id, named.Id, submittedElsewhere.Id }.Order(), read.Items.Select(i => i.Id).Order());
        Assert.DoesNotContain(read.Items, i => i.Id == confidentialDraft.Id || i.Id == draftElsewhere.Id);
        Assert.Equal("HIGH", Assert.Single(read.Items, i => i.Id == named.Id).Severity);
        Assert.All(read.Items, i => Assert.False(i.Mine));
        Assert.All(read.Vessels, v => Assert.False(v.CanWrite));
        Assert.DoesNotContain(reporter.ToString(), await c.GetStringAsync("/api/v1/safety-events", Ct));
        Assert.Empty((await SameAsPerVessel("&mine=true")).Items);
        await SameAsPerVessel("&state=SUBMITTED");

        // With a vessel the page keeps the vessel facts (blockers, capabilities); outside the scope the filter is one generic 404.
        var one = await Page($"?vesselId={SeedVessel.Id}");
        Assert.NotNull(one.Blockers); Assert.Equal(SeedVessel.Id, one.Capabilities!.VesselId);
        await AssertCode(await c.GetAsync($"/api/v1/safety-events?vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/safety-events?vesselIds=x", Ct)).StatusCode);
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = await Page("");
        Assert.DoesNotContain(narrow.Items, i => i.Id == submittedElsewhere.Id); Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/safety-events?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        // The action register follows the same scope: readers only, every vessel without a filter, 404 outside the scope.
        var actions = (await c.GetFromJsonAsync<SafetyActionRegisterDto>("/api/v1/safety-events/actions", Ct))!;
        Assert.Null(actions.VesselId); Assert.Equal(SeedVessel.Id, Assert.Single(actions.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/safety-events/actions?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/safety-events/actions", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "OP-01")]
    public async Task Management_of_change_list_without_a_vessel_reads_the_changes_led_by_every_vessel_in_scope()
    {
        await using var host = MocHost(new()); using var c = Client(host);
        HseActor(host.Services, Guid.NewGuid(), [.. RiskPermissions, .. MocPermissions]); await Token(c);
        MocContent Draft(Guid lead) => new(null, null, null, null, null, [lead], [], [], null, null, null, null, [], [], null, null, [], null, []);
        string Lead(Guid vessel, string suffix = "") => "hse/mocs" + suffix + "?vesselId=" + vessel;
        var first = await RiskOk<MocDto>(await Send(c, Lead(SeedVessel.Id), new MocCreateCommand(Guid.NewGuid(), MocNumber(), Draft(SeedVessel.Id))));
        var second = await RiskOk<MocDto>(await Send(c, Lead(SecondVessel.Id), new MocCreateCommand(Guid.NewGuid(), MocNumber(), Draft(SecondVessel.Id))));

        var all = (await c.GetFromJsonAsync<MocPageDto>("/api/v1/hse/mocs", Ct))!;
        var a = Assert.Single(all.Items, i => i.Id == first.Id); var b = Assert.Single(all.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], all.Fleet.Select(v => v.Id).Order());
        Assert.All(all.Fleet, v => Assert.True(v.CanWrite)); Assert.True(all.CanWrite); Assert.Empty(all.Coverage);
        // Approved risks are links of one lead vessel's editor: none without a vessel.
        Assert.Empty(all.ApprovedRisks);

        // With a vessel the page is the vessel-scoped read of before.
        var one = (await c.GetFromJsonAsync<MocPageDto>("/api/v1/" + Lead(SeedVessel.Id), Ct))!;
        Assert.Contains(one.Items, i => i.Id == first.Id); Assert.DoesNotContain(one.Items, i => i.Id == second.Id);
        await AssertCode(await c.GetAsync($"/api/v1/hse/mocs?vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/mocs?vesselId=not-a-guid", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/mocs?lead=x", Ct)).StatusCode);

        // A reader granted one vessel sees the changes that vessel leads only.
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<MocPageDto>("/api/v1/hse/mocs", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.DoesNotContain(narrow.Items, i => i.Id == second.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Fleet).Id);
    }

    // OP-02: the shared checks of an all-vessel technical list: a foreign and an unknown vessel are one generic 404, a malformed vessel and an
    // unknown key are 400, and a reader granted one vessel sees only that vessel's rows and that vessel in the filter.
    private async Task AssertTechnicalScope(HttpClient c, string path)
    {
        var join = path.Contains('?') ? "&" : "?";
        await AssertCode(await c.GetAsync($"{path}{join}vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.GetAsync($"{path}{join}vesselId={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{path}{join}vesselId=not-a-guid", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{path}{join}tenantId={SeedVessel.TenantId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{path}{join}vesselId={SeedVessel.Id}&vesselId={SecondVessel.Id}", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "OP-02")]
    public async Task Job_pool_without_a_vessel_reads_the_jobs_of_every_vessel_in_scope()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, TechnicalFieldRights); await Token(c);
        var first = await JobSaved(c, $"pms/jobs?vesselId={SeedVessel.Id}", new MaintenanceJobSaveCommand(Guid.NewGuid(), null, "FIC-OP02-J1", "FICTIONAL all-vessel job", new()));
        var second = await JobSaved(c, $"pms/jobs?vesselId={SecondVessel.Id}", new MaintenanceJobSaveCommand(Guid.NewGuid(), null, "FIC-OP02-J2", "FICTIONAL all-vessel job", new()));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (second.VesselId, second.VesselCode, second.VesselName));

        var all = (await c.GetFromJsonAsync<MaintenanceJobPool>("/api/v1/pms/jobs", Ct))!;
        Assert.Null(all.VesselId); Assert.False(all.HasMore); Assert.Empty(all.Coverage);
        var a = Assert.Single(all.Items, i => i.Id == first.Id); var b = Assert.Single(all.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], all.Vessels.Select(v => v.Id).Order());
        Assert.All(all.Vessels, v => Assert.True(v.CanWrite)); Assert.True(all.CanWrite);

        // The all-vessel pool is the union of the single-vessel pools of the same actor, card for card.
        var each = new List<MaintenanceJobCard>();
        foreach (var v in new[] { SeedVessel.Id, SecondVessel.Id })
        {
            var one = (await c.GetFromJsonAsync<MaintenanceJobPool>($"/api/v1/pms/jobs?vesselId={v}", Ct))!;
            Assert.Equal(v, one.VesselId); Assert.All(one.Items, i => Assert.Equal(v, i.VesselId)); each.AddRange(one.Items);
        }
        Assert.Equal(each.Select(i => i.Id).Order(), all.Items.Select(i => i.Id).Order());
        Assert.Equal(JsonSerializer.Serialize(each.OrderBy(i => i.Id)), JsonSerializer.Serialize(all.Items.OrderBy(i => i.Id)));

        await AssertTechnicalScope(c, "/api/v1/pms/jobs");
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<MaintenanceJobPool>("/api/v1/pms/jobs", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.DoesNotContain(narrow.Items, i => i.VesselId != SeedVessel.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/pms/jobs?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        ScreenActor(host.Services, "equipment.read"); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/pms/jobs", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "OP-02")]
    public async Task Maintenance_history_without_a_vessel_merges_the_verified_work_of_every_vessel_in_scope()
    {
        await using var host = Host(); using var c = Client(host);
        var (order, released) = await ReleasedWorkOrder(c, host.Services, Guid.NewGuid(), ["WORK_DONE"]);
        ExecutionActor(host.Services, Guid.NewGuid(), "Human", "workorder.execute"); await Token(c);
        var started = await ExecutionOk(await ExecutionTransition(c, released, "START"));
        var evidence = new WorkOrderEvidence([], [], [], "FICTIONAL all-vessel overhaul", null);
        var saved = await ExecutionOk(await Send(c, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, started.Version, started.Revision, evidence), update: true));
        var submitted = await ExecutionOk(await ExecutionTransition(c, saved, "SUBMIT", saved.EvidenceHash));
        ExecutionActor(host.Services, Guid.NewGuid(), "Human", "workorder.verify"); await Token(c);
        await ExecutionOk(await ExecutionTransition(c, submitted, "VERIFY", submitted.EvidenceHash));

        var all = (await c.GetFromJsonAsync<MaintenanceHistoryView>("/api/v1/pms/maintenance-history", Ct))!;
        Assert.Null(all.VesselId); Assert.Equal("AVAILABLE", all.State); Assert.Empty(all.Coverage);
        var row = Assert.Single(all.Items, i => i.WorkOrderId == order.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (row.VesselId, row.VesselCode, row.VesselName));
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], all.Vessels.Select(v => v.Id).Order());
        // History is a projection: nothing is created on it, on any vessel.
        Assert.All(all.Vessels, v => Assert.False(v.CanWrite));
        var each = new List<MaintenanceHistoryEntry>();
        foreach (var v in new[] { SeedVessel.Id, SecondVessel.Id }) each.AddRange((await c.GetFromJsonAsync<MaintenanceHistoryView>(PmsPath("maintenance-history", v), Ct))!.Items);
        Assert.Equal(JsonSerializer.Serialize(each.OrderBy(i => i.WorkOrderId)), JsonSerializer.Serialize(all.Items.OrderBy(i => i.WorkOrderId)));
        Assert.Equal(SeedVessel.Id, (await c.GetFromJsonAsync<MaintenanceHistoryView>(PmsPath("maintenance-history"), Ct))!.VesselId);

        await AssertTechnicalScope(c, "/api/v1/pms/maintenance-history");
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<MaintenanceHistoryView>("/api/v1/pms/maintenance-history", Ct))!;
        Assert.Contains(narrow.Items, i => i.WorkOrderId == order.Id); Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync(PmsPath("maintenance-history", SecondVessel.Id), Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "OP-02")]
    [Trait("Requirement", "DEV-110")]
    public async Task Critical_spares_and_requisitions_without_a_vessel_read_every_vessel_in_scope_with_its_own_rights()
    {
        await using var host = Host(technicalRead: true); using var c = Client(host);
        ExecutionActor(host.Services, Guid.NewGuid(), "Human", "spare.write", "requisition.propose"); await Token(c);
        async Task<CriticalSpareDto> Spare(Guid vessel)
        {
            var command = new CriticalSpareSaveCommand(Guid.NewGuid(), 0, 0, new("FICTIONAL-OP02-" + Guid.NewGuid().ToString("N")[..6], "FICTIONAL seal kit", "pcs", "CRITICAL_DECLARED", null, "2", null),
                new("1", DateTimeOffset.UtcNow.AddHours(-1)));
            using var response = await Send(c, "critical-spares?vesselId=" + vessel, command); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<CriticalSpareDto>(Ct))!;
        }
        var first = await Spare(SeedVessel.Id); var second = await Spare(SecondVessel.Id);
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (second.VesselId, second.VesselCode, second.VesselName));
        using (var proposed = await Send(c, "technical-requisitions?vesselId=" + SecondVessel.Id, new TechnicalRequisitionProposeCommand(Guid.NewGuid(), second.Id, second.Revision)))
            Assert.Equal(HttpStatusCode.OK, proposed.StatusCode);

        var spares = (await c.GetFromJsonAsync<CriticalSparePageDto>("/api/v1/critical-spares", Ct))!;
        var a = Assert.Single(spares.Items, i => i.Id == first.Id); var b = Assert.Single(spares.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.NotNull(b.OpenRequisitionId); Assert.Null(a.OpenRequisitionId);
        // Propose and approve are decided for one vessel: unknown (null) without one, never a blanket yes.
        Assert.Null(spares.CanPropose); Assert.Null(spares.CanApprove); Assert.True(spares.CanWrite); Assert.Empty(spares.Coverage);
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], spares.Vessels.Select(v => v.Id).Order()); Assert.All(spares.Vessels, v => Assert.True(v.CanWrite));
        var one = (await c.GetFromJsonAsync<CriticalSparePageDto>("/api/v1/critical-spares?vesselId=" + SeedVessel.Id, Ct))!;
        Assert.Equal(JsonSerializer.Serialize(spares.Items.Where(i => i.VesselId == SeedVessel.Id)), JsonSerializer.Serialize(one.Items));
        Assert.True(one.CanPropose); Assert.False(one.CanApprove);

        var requisitions = (await c.GetFromJsonAsync<TechnicalRequisitionPageDto>("/api/v1/technical-requisitions", Ct))!;
        var r = Assert.Single(requisitions.Items, i => i.SpareId == second.Id);
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (r.VesselId, r.VesselCode, r.VesselName));
        Assert.All(requisitions.Vessels, v => Assert.True(v.CanWrite)); Assert.Empty(requisitions.Coverage);
        Assert.Equal(requisitions.Items.OrderByDescending(i => i.SavedAt).ThenBy(i => i.Id).Select(i => i.Id), requisitions.Items.Select(i => i.Id));
        Assert.DoesNotContain((await c.GetFromJsonAsync<TechnicalRequisitionPageDto>("/api/v1/technical-requisitions?vesselId=" + SeedVessel.Id, Ct))!.Items, i => i.Id == r.Id);

        await AssertTechnicalScope(c, "/api/v1/critical-spares");
        await AssertTechnicalScope(c, "/api/v1/technical-requisitions");
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<CriticalSparePageDto>("/api/v1/critical-spares", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.DoesNotContain(narrow.Items, i => i.Id == second.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        Assert.DoesNotContain((await c.GetFromJsonAsync<TechnicalRequisitionPageDto>("/api/v1/technical-requisitions", Ct))!.Items, i => i.Id == r.Id);
        await AssertCode(await c.GetAsync("/api/v1/technical-requisitions?vesselId=" + SecondVessel.Id, Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "OP-02")]
    public async Task Service_report_list_without_a_vessel_reads_the_reports_of_every_vessel_in_scope()
    {
        await using var host = Host(); using var c = Client(host); TechActor(host.Services, Guid.NewGuid(), TechnicalRecordPermissions); await Token(c);
        async Task<ServiceReportDto> Report(Guid vessel) => await TechOk<ServiceReportDto>(await Send(c, $"service-reports?vesselId={vessel}",
            new ServiceReportCreateCommand(Guid.NewGuid(), "FICTIONAL-OP02-" + Guid.NewGuid().ToString("N")[..6], FictionalService(), new(null, null, [], []))));
        var first = await Report(SeedVessel.Id); var second = await Report(SecondVessel.Id);

        var all = (await c.GetFromJsonAsync<ServiceReportPageDto>("/api/v1/service-reports", Ct))!;
        var a = Assert.Single(all.Items, i => i.Id == first.Id); var b = Assert.Single(all.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], all.Vessels.Select(v => v.Id).Order());
        Assert.All(all.Vessels, v => Assert.True(v.CanWrite)); Assert.True(all.CanWrite); Assert.Empty(all.Coverage);
        Assert.Equal(all.Items.OrderByDescending(i => i.SavedAt).ThenBy(i => i.Id).Select(i => i.Id), all.Items.Select(i => i.Id));
        var one = (await c.GetFromJsonAsync<ServiceReportPageDto>($"/api/v1/service-reports?vesselId={SeedVessel.Id}", Ct))!;
        Assert.Equal(all.Items.Where(i => i.VesselId == SeedVessel.Id), one.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/service-reports?assetId=not-a-guid", Ct)).StatusCode);

        await AssertTechnicalScope(c, "/api/v1/service-reports");
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<ServiceReportPageDto>("/api/v1/service-reports", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.DoesNotContain(narrow.Items, i => i.Id == second.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/service-reports?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "OP-04")]
    public async Task Pre_survey_checklist_list_without_a_vessel_reads_the_checklists_of_every_vessel_in_scope()
    {
        await using var host = Host(); using var c = Client(host); CertificatePermissions(host.Services);
        SurveyActor(host.Services, host.Services.GetRequiredService<FederationSettings>().Memberships[0].ActorId); await Token(c);
        async Task<(PreSurveyChecklistDto Checklist, CertificateDto Certificate)> Checklist(Guid vessel)
        {
            using var saved = await Send(c, CertificatePath(vessel: vessel), new CertificateSaveCommand(Guid.NewGuid(), 0, new(new(new()), DocumentName: "FICTIONAL OP-04 survey source"), "INITIAL_AUTHORING"));
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode); var certificate = (await saved.Content.ReadFromJsonAsync<CertificateDto>(Ct))!;
            using var created = await Send(c, SurveyPath(vessel: vessel), new PreSurveyCreateCommand(Guid.NewGuid(), 0, certificate.Id, certificate.Revision, certificate.Version, "STARTER-ANNUAL", new()));
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
            return ((await created.Content.ReadFromJsonAsync<PreSurveyChecklistDto>(Ct))!, certificate);
        }
        var (first, _) = await Checklist(SeedVessel.Id); var (second, secondCertificate) = await Checklist(SecondVessel.Id);

        var all = (await c.GetFromJsonAsync<PreSurveyListPageDto>("/api/v1/pre-survey-checklists", Ct))!;
        var a = Assert.Single(all.Items, i => i.Id == first.Id); var b = Assert.Single(all.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Contains(all.Vessels, v => v.Id == SeedVessel.Id); Assert.Contains(all.Vessels, v => v.Id == SecondVessel.Id);
        Assert.DoesNotContain(all.Vessels, v => v.Id == ForeignVessel.Id); Assert.All(all.Vessels, v => Assert.True(v.CanWrite)); Assert.Empty(all.Coverage);
        Assert.Equal(all.Items.OrderByDescending(i => i.SavedAt).ThenBy(i => i.Id).Select(i => i.Id), all.Items.Select(i => i.Id));
        // The certificate filter applies on every vessel.
        var byCertificate = (await c.GetFromJsonAsync<PreSurveyListPageDto>($"/api/v1/pre-survey-checklists?certificateId={secondCertificate.Id}", Ct))!;
        Assert.Equal(second.Id, Assert.Single(byCertificate.Items).Id);

        // With a vessel the page is the vessel-scoped read of before; detail answers keep their shape (no vessel naming).
        var one = (await c.GetFromJsonAsync<PreSurveyListPageDto>("/api/v1/" + SurveyPath(), Ct))!;
        Assert.Contains(one.Items, i => i.Id == first.Id); Assert.DoesNotContain(one.Items, i => i.Id == second.Id);
        Assert.All(one.Items, i => Assert.Equal(SeedVessel.Code, i.VesselCode));
        Assert.DoesNotContain("vesselCode", await c.GetStringAsync("/api/v1/" + SurveyPath(first.Id), Ct));
        await AssertCode(await c.GetAsync($"/api/v1/pre-survey-checklists?vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.GetAsync($"/api/v1/pre-survey-checklists?vesselId={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/pre-survey-checklists?vesselId=not-a-guid", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/pre-survey-checklists?vessel={SeedVessel.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/pre-survey-checklists?certificateId=x", Ct)).StatusCode);

        // A reader granted one vessel sees that vessel's checklists only.
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<PreSurveyListPageDto>("/api/v1/pre-survey-checklists", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.All(narrow.Items, i => Assert.Equal(SeedVessel.Id, i.VesselId));
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/pre-survey-checklists?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "OP-04")]
    public async Task Regulatory_review_list_without_a_vessel_reads_the_reviews_of_every_vessel_whose_kind_fits_the_scope()
    {
        using var host = ReviewHost(); using var c = Client(host); await Token(c);
        var ship = (await ReviewOk<RegulatoryReviewDetailDto>(await Send(c, "regulatory-reviews", new RegulatoryReviewCreateCommand(ReviewShip.Id, "SHIP")))).Campaign;
        var tug = (await ReviewOk<RegulatoryReviewDetailDto>(await Send(c, "regulatory-reviews", new RegulatoryReviewCreateCommand(Tug.Id, "TUG")))).Campaign;

        var all = (await c.GetFromJsonAsync<RegulatoryReviewListDto>("/api/v1/regulatory-reviews", Ct))!;
        var a = Assert.Single(all.Items, i => i.Id == ship.Id); var b = Assert.Single(all.Items, i => i.Id == tug.Id);
        Assert.Equal((ReviewShip.Id, ReviewShip.Code, ReviewShip.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((Tug.Id, Tug.Code, Tug.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Contains(all.Vessels, v => v.Id == ReviewShip.Id && v.CanWrite); Assert.Contains(all.Vessels, v => v.Id == Tug.Id && v.CanWrite);
        Assert.DoesNotContain(all.Vessels, v => v.Id == ForeignVessel.Id);
        Assert.True(all.CanManage); Assert.False(all.HasMore); Assert.Empty(all.Coverage);
        Assert.Equal(all.Items.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id).Select(i => i.Id), all.Items.Select(i => i.Id));

        // A scope reads (and offers for New) only the vessels whose kind fits it.
        var ships = (await c.GetFromJsonAsync<RegulatoryReviewListDto>("/api/v1/regulatory-reviews?scope=SHIP", Ct))!;
        Assert.Contains(ships.Items, i => i.Id == ship.Id); Assert.DoesNotContain(ships.Items, i => i.Id == tug.Id);
        Assert.All(ships.Vessels, v => Assert.Equal("Ship", v.Kind)); Assert.All(ships.Items, i => Assert.Equal("SHIP", i.Scope));

        // With a vessel the list is the vessel-scoped read of before; the detail keeps its shape (no vessel naming).
        var one = (await c.GetFromJsonAsync<RegulatoryReviewListDto>($"/api/v1/regulatory-reviews?vessel={ReviewShip.Id}&scope=SHIP", Ct))!;
        Assert.Contains(one.Items, i => i.Id == ship.Id); Assert.DoesNotContain(one.Items, i => i.Id == tug.Id); Assert.True(one.CanManage);
        Assert.DoesNotContain("vesselCode", await c.GetStringAsync($"/api/v1/regulatory-reviews/{ship.Id}", Ct));
        await ReviewRefused(await c.GetAsync($"/api/v1/regulatory-reviews?vessel={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await ReviewRefused(await c.GetAsync($"/api/v1/regulatory-reviews?vessel={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/regulatory-reviews?vessel=not-a-guid", Ct)).StatusCode);
        // The public key stays "vessel": "vesselId" is an unknown key.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/regulatory-reviews?vesselId={ReviewShip.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/regulatory-reviews?scope=PLATFORM", Ct)).StatusCode);

        // A reader granted one vessel sees that vessel's reviews only.
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<RegulatoryReviewListDto>("/api/v1/regulatory-reviews", Ct))!;
        Assert.All(narrow.Items, i => Assert.Equal(SeedVessel.Id, i.VesselId)); Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        if (Tug.Id != SeedVessel.Id) Assert.DoesNotContain(narrow.Items, i => i.Id == tug.Id);
        if (ReviewShip.Id != SeedVessel.Id) Assert.DoesNotContain(narrow.Items, i => i.Id == ship.Id);
    }

    [Theory]
    [Trait("Requirement", "OP-05")]
    [InlineData("Fuel", "bdn_no")][InlineData("Port", "remarks")]
    public async Task Ship_operation_list_without_a_vessel_reads_every_ship_in_scope_with_the_one_vessel_fence(string kind, string field)
    {
        await using var host = Host(); using var c = Client(host); ShipOpsPermissions(host.Services); await Token(c);
        var route = "/api/v1/" + (kind == "Fuel" ? "fuel-bunker-logs" : "port-activity-sof");
        var second = seed.Vessels.FirstOrDefault(v => v.TenantId == SeedVessel.TenantId && v.Kind == Persistence.VesselKind.Ship && v.Id != SeedVessel.Id);
        async Task<ShipOpsRecordDto> Draft(Guid vessel)
        {
            using var r = await ShipOpsSend(c, kind, new ShipOpsDraftCommand(Guid.NewGuid(), 0, new() { [field] = new("Known", "FICTIONAL OP-05 fleet row") }, "INITIAL_AUTHORING"), vessel: vessel);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await r.Content.ReadFromJsonAsync<ShipOpsRecordDto>(Ct))!;
        }
        var first = await Draft(SeedVessel.Id); var other = second == null ? null : await Draft(second.Id);

        var all = (await c.GetFromJsonAsync<ShipOpsPageDto>(route, Ct))!;
        Assert.Contains(all.Items, i => i.Id == first.Id && i.VesselId == SeedVessel.Id);
        if (other != null) Assert.Contains(all.Items, i => i.Id == other.Id && i.VesselId == second!.Id);
        Assert.All(all.Fleet, v => Assert.Equal("Ship", v.Kind)); Assert.DoesNotContain(all.Fleet, v => v.Id == ForeignVessel.Id);
        Assert.Contains(all.Fleet, v => v.Id == SeedVessel.Id && v.Code == SeedVessel.Code && v.Name == SeedVessel.Name && v.CanWrite);
        Assert.All(all.Items, i => Assert.Contains(all.Fleet, v => v.Id == i.VesselId));
        Assert.True(all.CanWrite); Assert.Empty(all.Coverage); Assert.Equal(25, all.Limit);
        Assert.All(all.Items, i => { Assert.Equal("DRAFT", i.State); Assert.Equal("UserDeclaredUnverified", i.Provenance); });

        // With a vessel the page is the vessel-scoped read of before; the all-vessel rows of that vessel carry the same values.
        var one = (await c.GetFromJsonAsync<ShipOpsPageDto>(ShipOpsPath(kind), Ct))!;
        Assert.All(one.Items, i => Assert.Equal(SeedVessel.Id, i.VesselId));
        var mine = all.Items.Where(i => i.VesselId == SeedVessel.Id).ToArray();
        Assert.Equal(JsonSerializer.Serialize(mine), JsonSerializer.Serialize(one.Items.Where(i => mine.Any(m => m.Id == i.Id)).ToArray()));
        Assert.True(one.CanWrite); Assert.Empty(one.Coverage);

        // A foreign tenant's or an unknown vessel is one generic 404; malformed or extra keys are 400.
        await AssertCode(await c.GetAsync($"{route}?vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.GetAsync($"{route}?vesselId={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{route}?vesselId=not-a-guid", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{route}?tenantId={SeedVessel.TenantId}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{route}?offset=x", Ct)).StatusCode);

        // A reader granted one vessel sees that vessel only; another Ship of the tenant is out of scope (404 as a filter).
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<ShipOpsPageDto>(route, Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.All(narrow.Items, i => Assert.Equal(SeedVessel.Id, i.VesselId));
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Fleet).Id);
        if (second != null) await AssertCode(await c.GetAsync($"{route}?vesselId={second.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        // Without the module read permission the all-vessel list is refused like the one-vessel list.
        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => !p.StartsWith("operations.", StringComparison.Ordinal))] };
        await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(route, Ct)).StatusCode);
    }

    [Theory]
    [Trait("Requirement", "OP-05")]
    [InlineData("noon-reports", "Noon", "report_date", "deck-daily-logs")]
    [InlineData("deck-daily-logs", "Deck", "log_date", "engine-daily-logs")]
    [InlineData("engine-daily-logs", "Engine", "log_date", "noon-reports")]
    public async Task Daily_report_fleet_list_reads_every_vessel_in_scope_with_the_one_vessel_rows_and_mode_fence(string route, string kind, string day, string otherRoute)
    {
        await using var host = Host(); using var c = Client(host); DailyPermissions(host.Services); await Token(c);
        async Task<DailyRecordDto> Draft(Guid vessel, string date)
        {
            var command = new DailyDraftCommand(Guid.NewGuid(), 0, new() { [day] = new("Known", date) }, "INITIAL_AUTHORING");
            using var saved = await DailySend(c, route, command, Guid.NewGuid().ToString("D"), vessel: vessel);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode); return (await saved.Content.ReadFromJsonAsync<DailyRecordDto>(Ct))!;
        }
        // The tenant's ship and its tug (readable here through mode.cross); FICTIONAL dates only.
        var first = await Draft(SeedVessel.Id, "2026-11-20"); var second = await Draft(SecondVessel.Id, "2026-11-21");
        var path = $"/api/v1/{route}/fleet";

        var all = (await c.GetFromJsonAsync<DailyFleetPageDto>(path, Ct))!;
        var a = Assert.Single(all.Items, i => i.Id == first.Id); var b = Assert.Single(all.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.All(all.Items, i => { Assert.Equal(kind, i.Kind); Assert.Equal("PENDING", i.ReviewState); Assert.NotEqual("Verified", i.Provenance); });
        Assert.Equal(new DailyValue("Known", "2026-11-20"), a.Day);
        Assert.Contains(all.Fleet, v => v.Id == SeedVessel.Id && v.CanWrite); Assert.Contains(all.Fleet, v => v.Id == SecondVessel.Id && v.CanWrite);
        Assert.DoesNotContain(all.Fleet, v => v.Id == ForeignVessel.Id);
        Assert.True(all.CanWrite); Assert.False(all.Truncated); Assert.Empty(all.Coverage);
        Assert.Equal(all.Items.OrderByDescending(i => i.SavedAt).ThenBy(i => i.Id).Select(i => i.Id), all.Items.Select(i => i.Id));
        // Another kind's page never lists these drafts.
        var other = (await c.GetFromJsonAsync<DailyFleetPageDto>($"/api/v1/{otherRoute}/fleet", Ct))!;
        Assert.DoesNotContain(other.Items, i => i.Id == first.Id || i.Id == second.Id);

        // The filtered page holds exactly the rows (and values) of the one-vessel list of that vessel.
        var filtered = (await c.GetFromJsonAsync<DailyFleetPageDto>($"{path}?vesselId={SeedVessel.Id}", Ct))!;
        var one = (await c.GetFromJsonAsync<DailyPageDto>(DailyPath(route), Ct))!;
        Assert.Equal(one.Items.Select(i => (i.Id, i.Revision, i.SavedAt, i.ReviewState, i.Provenance, i.Fields[day])),
            filtered.Items.Take(one.Items.Length).Select(i => (i.Id, i.Revision, i.SavedAt, i.ReviewState, i.Provenance, i.Day)));
        Assert.All(filtered.Items, i => Assert.Equal(SeedVessel.Id, i.VesselId)); Assert.Equal(one.CanWrite, filtered.CanWrite);
        Assert.Equal(all.Items.Where(i => i.VesselId == SeedVessel.Id).Select(i => i.Id), filtered.Items.Select(i => i.Id));

        // Unknown and foreign vessels are one generic 404; malformed, repeated or extra keys are 400.
        await AssertCode(await c.GetAsync($"{path}?vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.GetAsync($"{path}?vesselId={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{path}?vesselId=not-a-guid", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{path}?vesselId={SeedVessel.Id}&vesselId={SeedVessel.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{path}?offset=0", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"{path}?tenantId={SeedVessel.TenantId}", Ct)).StatusCode);

        // A ship-mode reader (neither mode.tug nor mode.cross) reads ships only: the tug, its rows and its filter disappear as on the
        // one-vessel read. (mode.tug without mode.cross is a tug-only reader who sees no ship at all, FoundationIdentity.CanSeeShip.)
        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => p is not ("mode.cross" or "mode.tug"))] }; await Token(c);
        var ships = (await c.GetFromJsonAsync<DailyFleetPageDto>(path, Ct))!;
        Assert.Contains(ships.Items, i => i.Id == first.Id); Assert.DoesNotContain(ships.Items, i => i.Id == second.Id);
        Assert.All(ships.Fleet, v => Assert.Equal("Ship", v.Kind));
        await AssertCode(await c.GetAsync($"{path}?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(DailyPath(route, vessel: SecondVessel.Id), Ct)).StatusCode);

        // A reader granted one vessel sees that vessel only; without the read permission the page is 403.
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions, "mode.tug", "mode.cross"] };
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<DailyFleetPageDto>(path, Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.All(narrow.Items, i => Assert.Equal(SeedVessel.Id, i.VesselId));
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Fleet).Id);
        await AssertCode(await c.GetAsync($"{path}?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        var read = "daily." + kind.ToLowerInvariant() + ".read";
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => p != read)] }; await Token(c);
        await AssertCode(await c.GetAsync(path, Ct), HttpStatusCode.Forbidden, "permission_denied");
    }
}
