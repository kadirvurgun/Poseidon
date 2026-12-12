using System.Net;
using System.Net.Http.Json;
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
}
