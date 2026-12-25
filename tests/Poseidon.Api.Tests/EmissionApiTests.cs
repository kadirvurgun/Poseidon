using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-05 energy and emissions. FICTIONAL content and synthetic people only; the proposed factor drafts are approved here only inside the test database.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] EmissionAll = [EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.DraftPermission, EmissionFactorPolicy.ApprovePermission,
        EmissionReportPolicy.ReadPermission, EmissionReportPolicy.WritePermission, EmissionReportPolicy.VerifyPermission];
    private const string EmissionWhy = "FICTIONAL reason of the synthetic person";
    private async Task EmissionActor(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except(EmissionAll), .. permissions] };
        await Token(c);
    }
    private static string ReportPath(Guid vessel, string suffix = "") => $"emissions/reports{suffix}?vesselId={vessel}";
    private Task<HttpResponseMessage> SetStep(HttpClient c, EmissionFactorSetDto s, string action) => Send(c, $"emissions/factor-sets/{s.Id}/steps", new EmissionStepCommand(action, s.Version, EmissionWhy));
    private Task<HttpResponseMessage> ReportStep(HttpClient c, EmissionReportDto r, string action, string? reason = null) => Send(c, ReportPath(r.VesselId, $"/{r.Id}/steps"), new EmissionStepCommand(action, r.Version, reason));
    private async Task<EmissionFactorSetDto> ApprovedSet(IServiceProvider services, HttpClient c, string kind, EmissionFactorContent content, Guid drafter, Guid approver)
    {
        await EmissionActor(services, c, drafter, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.DraftPermission);
        var draft = await RiskOk<EmissionFactorSetDto>(await Send(c, "emissions/factor-sets", new EmissionFactorSetCreateCommand(Guid.NewGuid(), kind, content)));
        await EmissionActor(services, c, approver, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        return await RiskOk<EmissionFactorSetDto>(await SetStep(c, draft, EmissionFactorPolicy.Approve));
    }

    [Fact]
    [Trait("Requirement", "NP-05")]
    public async Task A_factor_set_is_drafted_by_one_person_approved_by_another_and_replaced_by_a_new_version()
    {
        await using var host = OfficerHost(); using var c = Client(host); Guid drafter = Guid.NewGuid(), approver = Guid.NewGuid();
        // Every account is linked by HR to its own person (the second-person check compares persons, not accounts).
        await SamePerson(drafter); await SamePerson(approver);
        var proposal = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReduction);
        await EmissionActor(host.Services, c, drafter, EmissionFactorPolicy.ReadPermission);
        await AssertCode(await Send(c, "emissions/factor-sets", new EmissionFactorSetCreateCommand(Guid.NewGuid(), EmissionFactorPolicy.CiiReduction, proposal)), HttpStatusCode.Forbidden, "permission_denied");
        var proposals = (await c.GetFromJsonAsync<EmissionFactorProposalDto[]>("/api/v1/emissions/factor-sets/proposals", Ct))!;
        Assert.Equal(EmissionFactorPolicy.Kinds, proposals.Select(p => p.Kind));

        await EmissionActor(host.Services, c, drafter, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.DraftPermission, EmissionFactorPolicy.ApprovePermission);
        var create = new EmissionFactorSetCreateCommand(Guid.NewGuid(), EmissionFactorPolicy.CiiReduction, proposal); var key = Guid.NewGuid().ToString();
        var draft = await RiskOk<EmissionFactorSetDto>(await Send(c, "emissions/factor-sets", create, key));
        Assert.Equal((EmissionFactorPolicy.Draft, 1, 0), (draft.State, draft.Number, draft.Missing.Length));
        Assert.Equal(draft.Version, (await RiskOk<EmissionFactorSetDto>(await Send(c, "emissions/factor-sets", create, key))).Version);
        await AssertCode(await Send(c, "emissions/factor-sets", create with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "emission_factor_draft_exists");
        await AssertCode(await Send(c, "emissions/factor-sets", create with { Id = Guid.NewGuid(), Kind = "NOT_A_KIND" }), HttpStatusCode.BadRequest, "invalid_request");
        // The person who wrote the draft never approves it, whatever rights it holds.
        await AssertCode(await SetStep(c, draft, EmissionFactorPolicy.Approve), HttpStatusCode.Forbidden, "separation_of_duties");

        await EmissionActor(host.Services, c, approver, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        await AssertCode(await Send(c, $"emissions/factor-sets/{draft.Id}", new EmissionFactorSetSaveCommand(draft.Version, proposal), update: true), HttpStatusCode.Forbidden, "permission_denied");
        var approved = await RiskOk<EmissionFactorSetDto>(await SetStep(c, draft, EmissionFactorPolicy.Approve));
        Assert.Equal((EmissionFactorPolicy.Approved, approver), (approved.State, approved.ApprovedBy!.Value));
        await AssertCode(await SetStep(c, approved, EmissionFactorPolicy.Approve), HttpStatusCode.Conflict, "invalid_state");

        // A new version replaces the approved one; the old one stays readable as superseded.
        var second = await ApprovedSet(host.Services, c, EmissionFactorPolicy.CiiReduction, proposal with { Note = "FICTIONAL second version" }, drafter, approver);
        Assert.Equal(2, second.Number);
        var list = (await c.GetFromJsonAsync<EmissionFactorSetsDto>("/api/v1/emissions/factor-sets", Ct))!;
        Assert.Equal(EmissionFactorPolicy.Superseded, list.Items.Single(i => i.Id == draft.Id).State);
        await AssertCode(await Send(c, $"emissions/factor-sets/{draft.Id}", new EmissionFactorSetSaveCommand(approved.Version, proposal), update: true), HttpStatusCode.Forbidden, "permission_denied");
        var withdrawn = await RiskOk<EmissionFactorSetDto>(await SetStep(c, second, EmissionFactorPolicy.Withdraw)); Assert.Equal(EmissionFactorPolicy.Withdrawn, withdrawn.State);

        // The proposed fuel set still has empty values: it is not approved as it is.
        await EmissionActor(host.Services, c, drafter, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.DraftPermission);
        var fuels = await RiskOk<EmissionFactorSetDto>(await Send(c, "emissions/factor-sets", new EmissionFactorSetCreateCommand(Guid.NewGuid(), EmissionFactorPolicy.Fuel, EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Fuel))));
        var fixedFuels = await RiskOk<EmissionFactorSetDto>(await Send(c, $"emissions/factor-sets/{fuels.Id}", new EmissionFactorSetSaveCommand(fuels.Version, fuels.Content with { Fuels = [.. fuels.Content.Fuels.Take(4)] }), update: true));
        Assert.Empty(fixedFuels.Missing);
        await EmissionActor(host.Services, c, approver, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        await AssertCode(await Send(c, $"emissions/factor-sets/{fuels.Id}/steps", new EmissionStepCommand("APPROVE", fuels.Version, EmissionWhy)), HttpStatusCode.Conflict, "version_conflict");
        Assert.Equal(EmissionFactorPolicy.Approved, (await RiskOk<EmissionFactorSetDto>(await SetStep(c, fixedFuels, EmissionFactorPolicy.Approve))).State);
    }

    [Fact]
    [Trait("Requirement", "NP-05")]
    public async Task Two_accounts_of_one_person_never_approve_each_others_factor_set_and_unlinked_accounts_are_refused()
    {
        await using var host = OfficerHost(); using var c = Client(host);
        Guid drafter = Guid.NewGuid(), approver = Guid.NewGuid(), unlinked = Guid.NewGuid(), twinAuthor = Guid.NewGuid(), twinApprover = Guid.NewGuid();
        await SamePerson(approver);
        // An author without an approved person link: the approver cannot know who wrote it.
        await EmissionActor(host.Services, c, drafter, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.DraftPermission);
        var ets = await RiskOk<EmissionFactorSetDto>(await Send(c, "emissions/factor-sets", new EmissionFactorSetCreateCommand(Guid.NewGuid(), EmissionFactorPolicy.Ets, EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Ets))));
        await EmissionActor(host.Services, c, approver, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        await AssertCode(await SetStep(c, ets, EmissionFactorPolicy.Approve), HttpStatusCode.Conflict, "writer_person_link_required");
        // A decider without an approved person link is refused as well.
        await EmissionActor(host.Services, c, unlinked, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        await AssertCode(await SetStep(c, ets, EmissionFactorPolicy.Approve), HttpStatusCode.Conflict, "person_link_required_to_decide");
        // Once HR links the author to a different person, the approval goes through.
        await SamePerson(drafter);
        await EmissionActor(host.Services, c, approver, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        Assert.Equal(EmissionFactorPolicy.Approved, (await RiskOk<EmissionFactorSetDto>(await SetStep(c, ets, EmissionFactorPolicy.Approve))).State);
        // Accounts A and B confirmed for one person (B's link has ended but was approved): B never approves A's draft.
        await SamePerson(twinApprover, twinAuthor);
        await EmissionActor(host.Services, c, twinAuthor, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.DraftPermission);
        var fuelEu = await RiskOk<EmissionFactorSetDto>(await Send(c, "emissions/factor-sets", new EmissionFactorSetCreateCommand(Guid.NewGuid(), EmissionFactorPolicy.FuelEu, EmissionFactorPolicy.Proposal(EmissionFactorPolicy.FuelEu))));
        await EmissionActor(host.Services, c, twinApprover, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        Assert.DoesNotContain(EmissionFactorPolicy.Approve, (await c.GetFromJsonAsync<EmissionFactorSetDto>($"/api/v1/emissions/factor-sets/{fuelEu.Id}", Ct))!.Steps);
        await AssertCode(await SetStep(c, fuelEu, EmissionFactorPolicy.Approve), HttpStatusCode.Forbidden, "separation_of_duties");
        // A person other than both may approve it.
        await EmissionActor(host.Services, c, approver, EmissionFactorPolicy.ReadPermission, EmissionFactorPolicy.ApprovePermission);
        Assert.Equal(EmissionFactorPolicy.Approved, (await RiskOk<EmissionFactorSetDto>(await SetStep(c, fuelEu, EmissionFactorPolicy.Approve))).State);
    }

    [Fact]
    [Trait("Requirement", "NP-05")]
    public async Task A_finished_year_reported_only_for_its_first_quarter_is_unknown_with_a_coverage_gap()
    {
        // The QA example: one verified report 01.01-31.03 of a finished year. The tail to 31.12 is a gap: no CII rating, ETS and FuelEU not known.
        await using var host = OfficerHost(); using var c = Client(host); var vessel = SeedVessel.Id; Guid writer = Guid.NewGuid(), verifier = Guid.NewGuid();
        var year = DateTimeOffset.UtcNow.Year - 1; var jan = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await SamePerson(verifier);
        await EmissionActor(host.Services, c, writer, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.WritePermission);
        var content = new EmissionReportContent(jan, jan.AddMonths(3), EmissionReportPolicy.IntraEu, null, "FICTIONAL A", "FICTIONAL B", new("Known", 3000m, null),
            new("Known", 20000m, null), [new("HFO", "Known", 250m, null)], [], null);
        var draft = await RiskOk<EmissionReportDto>(await Send(c, ReportPath(vessel), new EmissionReportCreateCommand(Guid.NewGuid(), content)));
        var sent = await RiskOk<EmissionReportDto>(await ReportStep(c, draft, EmissionReportPolicy.Submit));
        // The writer has no person link yet: the verifier is refused until HR links it.
        await EmissionActor(host.Services, c, verifier, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.VerifyPermission);
        await AssertCode(await ReportStep(c, sent, EmissionReportPolicy.Verify), HttpStatusCode.Conflict, "writer_person_link_required");
        await SamePerson(writer);
        Assert.Equal(EmissionReportPolicy.Verified, (await RiskOk<EmissionReportDto>(await ReportStep(c, sent, EmissionReportPolicy.Verify))).State);

        var summary = (await c.GetFromJsonAsync<EmissionSummaryDto>($"/api/v1/emissions/vessels/{vessel}/summary?year={year}", Ct))!;
        Assert.True(summary.Coverage.Finished); Assert.Null(summary.Coverage.Tail);
        Assert.Contains(summary.Coverage.Gaps, g => g.From == jan.AddMonths(3) && g.To == jan.AddYears(1));
        Assert.Equal(EmissionCalculations.Unknown, summary.Finality); Assert.Contains(EmissionCalculations.CoverageGap, summary.FinalityReasons);
        Assert.Null(summary.Cii.Rating);
        Assert.Equal(EmissionCalculations.Unknown, summary.Totals.Co2.State); Assert.Contains(EmissionCalculations.CoverageGap, summary.Totals.Co2.Reasons);
        Assert.True(summary.Ets.Applicability == EmissionCalculations.NotApplicable || summary.Ets.Emissions.Reasons.Contains(EmissionCalculations.CoverageGap));
        Assert.True(summary.FuelEu.Applicability == EmissionCalculations.NotApplicable || summary.FuelEu.Balance.Reasons.Contains(EmissionCalculations.CoverageGap));
    }

    [Fact]
    [Trait("Requirement", "RAD-013")]
    public async Task The_cost_scenario_prices_the_year_with_the_assumed_price_splits_it_by_the_contract_share_and_stores_nothing()
    {
        // A verified report for the whole previous year, the proposed fuel, ETS and FuelEU drafts approved inside the test database only.
        await using var host = OfficerHost(); using var c = Client(host); var vessel = SeedVessel.Id; Guid writer = Guid.NewGuid(), verifier = Guid.NewGuid(), drafter = Guid.NewGuid();
        var year = DateTimeOffset.UtcNow.Year - 1; var jan = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await SamePerson(writer); await SamePerson(verifier); await SamePerson(drafter);
        foreach (var kind in new[] { EmissionFactorPolicy.Fuel, EmissionFactorPolicy.Ets, EmissionFactorPolicy.FuelEu })
        {
            // The fuel proposal leaves the gaseous and alcohol fuels open; the four complete ones can be approved.
            var proposal = EmissionFactorPolicy.Proposal(kind);
            await ApprovedSet(host.Services, c, kind, kind == EmissionFactorPolicy.Fuel ? proposal with { Fuels = [.. proposal.Fuels.Take(4)] } : proposal, drafter, verifier);
        }
        await EmissionActor(host.Services, c, writer, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.WritePermission);
        var content = new EmissionReportContent(jan, jan.AddYears(1), EmissionReportPolicy.IntraEu, null, "FICTIONAL A", "FICTIONAL B", new("Known", 30000m, null),
            new("Known", 20000m, null), [new("HFO", "Known", 1000m, null)], [], null);
        var sent = await RiskOk<EmissionReportDto>(await ReportStep(c, await RiskOk<EmissionReportDto>(await Send(c, ReportPath(vessel), new EmissionReportCreateCommand(Guid.NewGuid(), content))), EmissionReportPolicy.Submit));
        await EmissionActor(host.Services, c, verifier, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.VerifyPermission);
        await RiskOk<EmissionReportDto>(await ReportStep(c, sent, EmissionReportPolicy.Verify));

        await EmissionActor(host.Services, c, verifier, EmissionReportPolicy.ReadPermission);
        var path = $"/api/v1/emissions/vessels/{vessel}/cost-scenario?year={year}";
        var r = (await c.GetFromJsonAsync<EmissionScenarioDto>($"{path}&switches=HFO>LNG:50&euaPrice=80&chartererEts=100&chartererFuelEu=50", Ct))!;
        Assert.Equal((vessel, year, EmissionCalculations.Final), (r.VesselId, r.Year, r.Finality));
        Assert.Equal([new EmissionFuelSwitch("HFO", "LNG", 50)], r.Input.Switches); Assert.Equal(80m, r.Input.EuaPriceEur);
        Assert.Contains(EmissionScenarios.PriceAssumed, r.Assumptions); Assert.Contains(EmissionScenarios.EnergyEquivalent, r.Assumptions); Assert.Contains(EmissionScenarios.FuelCostNotIncluded, r.Assumptions);
        Assert.Contains("NOT_A_SURRENDER_OR_POOLING_DECISION", r.Limits); Assert.Contains("NOT_A_CHARTER_PARTY_INTERPRETATION", r.Limits);
        // The seed vessel's declared facts decide whether the EU regimes apply; either way nothing is silently zero.
        if (r.Baseline.EtsCost.State == EmissionCalculations.Known)
        {
            Assert.Equal(decimal.Round(r.Baseline.EtsSurrender.Value!.Value * 80m, 2), r.Baseline.EtsCost.Value);
            Assert.Equal(r.Baseline.EtsCost.Value, r.BaselineAllocation.ChartererEts.Value); Assert.Equal(0m, r.BaselineAllocation.OwnerEts.Value);
        }
        else Assert.True(r.Baseline.EtsCost.State == EmissionCalculations.NotApplicable || r.Baseline.EtsCost.Value == null);
        // Without a price the ETS cost is unknown with its reason.
        var noPrice = (await c.GetFromJsonAsync<EmissionScenarioDto>(path, Ct))!;
        Assert.True(noPrice.Baseline.EtsCost.State == EmissionCalculations.NotApplicable || noPrice.Baseline.EtsCost.Reasons.Contains(EmissionScenarios.PriceNotGiven));
        Assert.Contains(EmissionScenarios.NoContract, noPrice.Hints);
        // Nothing was stored: the reports and the sets are as they were.
        var fleet = (await c.GetFromJsonAsync<OperationFleetPage<EmissionReportRow>>("/api/v1/emissions/reports?vesselId=" + vessel, Ct))!;
        Assert.Single(fleet.Items, x => x.Id == sent.Id && x.State == EmissionReportPolicy.Verified);

        foreach (var bad in new[] { "&switches=HFO>LNG", "&switches=HFO>BIO:10", "&euaPrice=-1", "&chartererEts=101", "&unknown=1", "&year=1990" })
            await AssertCode(await c.GetAsync(path + bad, Ct), HttpStatusCode.BadRequest, "invalid_query");
        await AssertCode(await c.GetAsync($"/api/v1/emissions/vessels/{Guid.NewGuid()}/cost-scenario", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await EmissionActor(host.Services, c, verifier, EmissionFactorPolicy.ReadPermission);
        await AssertCode(await c.GetAsync(path, Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "NP-05")]
    public async Task A_fuel_report_is_verified_by_another_person_and_the_figures_say_unknown_where_data_or_an_approval_is_missing()
    {
        await using var host = OfficerHost(); using var c = Client(host); var vessel = SeedVessel.Id; Guid writer = Guid.NewGuid(), verifier = Guid.NewGuid(), drafter = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow; var jan = new DateTimeOffset(now.Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await SamePerson(writer); await SamePerson(verifier); await SamePerson(drafter);
        await EmissionActor(host.Services, c, writer, EmissionReportPolicy.ReadPermission);
        await AssertCode(await Send(c, ReportPath(vessel), new EmissionReportCreateCommand(Guid.NewGuid(), EmissionReportContent.Empty)), HttpStatusCode.Forbidden, "permission_denied");

        await EmissionActor(host.Services, c, writer, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.WritePermission, EmissionReportPolicy.VerifyPermission);
        var draft = await RiskOk<EmissionReportDto>(await Send(c, ReportPath(vessel), new EmissionReportCreateCommand(Guid.NewGuid(), EmissionReportContent.Empty)));
        await AssertCode(await ReportStep(c, draft, EmissionReportPolicy.Submit), (HttpStatusCode)422, "emission_report_incomplete");
        await AssertCode(await Send(c, ReportPath(vessel, $"/{draft.Id}"), new EmissionReportSaveCommand(draft.Version, EmissionReportContent.Empty with { Records = [Guid.NewGuid()] }), update: true),
            (HttpStatusCode)422, "linked_resource_unavailable");
        await AssertCode(await Send(c, ReportPath(vessel, $"/{draft.Id}"), new EmissionReportSaveCommand(draft.Version, EmissionReportContent.Empty with { Distance = new("Known", -5m, null) }), update: true),
            HttpStatusCode.BadRequest, "validation_failed");
        var content = new EmissionReportContent(jan, now.AddMinutes(-10), EmissionReportPolicy.IntraEu, null, "FICTIONAL A", "FICTIONAL B", new("Known", 1200m, null),
            new("Unknown", null, "FICTIONAL cargo papers not received"), [new("HFO", "Known", 100m, null)], [], null);
        var saved = await RiskOk<EmissionReportDto>(await Send(c, ReportPath(vessel, $"/{draft.Id}"), new EmissionReportSaveCommand(draft.Version, content), update: true));
        Assert.Empty(saved.Missing);
        var sent = await RiskOk<EmissionReportDto>(await ReportStep(c, saved, EmissionReportPolicy.Submit)); Assert.Equal(EmissionReportPolicy.Submitted, sent.State); Assert.False(sent.CanSave);
        // The writer holds the verify right too, and still cannot verify the own report.
        await AssertCode(await ReportStep(c, sent, EmissionReportPolicy.Verify), HttpStatusCode.Forbidden, "separation_of_duties");
        // A second report over the same hours would count the fuel twice.
        var other = await RiskOk<EmissionReportDto>(await Send(c, ReportPath(vessel), new EmissionReportCreateCommand(Guid.NewGuid(), content)));
        await AssertCode(await ReportStep(c, other, EmissionReportPolicy.Submit), HttpStatusCode.Conflict, "emission_report_overlap");
        Assert.Equal(EmissionReportPolicy.Withdrawn, (await RiskOk<EmissionReportDto>(await ReportStep(c, other, EmissionReportPolicy.Withdraw, EmissionWhy))).State);

        await EmissionActor(host.Services, c, verifier, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.VerifyPermission);
        await AssertCode(await ReportStep(c, sent, EmissionReportPolicy.Return), HttpStatusCode.BadRequest, "invalid_reason");
        var verified = await RiskOk<EmissionReportDto>(await ReportStep(c, sent, EmissionReportPolicy.Verify));
        Assert.Equal((EmissionReportPolicy.Verified, verifier), (verified.State, verified.VerifiedBy!.Value));
        var fleet = (await c.GetFromJsonAsync<OperationFleetPage<EmissionReportRow>>("/api/v1/emissions/reports?vesselId=" + vessel, Ct))!;
        Assert.Contains(fleet.Items, r => r.Id == verified.Id && r.State == EmissionReportPolicy.Verified);

        // Without any approved factor set every figure is UNKNOWN, never zero.
        var empty = (await c.GetFromJsonAsync<EmissionSummaryDto>($"/api/v1/emissions/vessels/{vessel}/summary", Ct))!;
        Assert.Equal(EmissionCalculations.Unknown, empty.Totals.Co2.State); Assert.Contains("NO_APPROVED_FUEL_FACTORS", empty.Totals.Co2.Reasons); Assert.Null(empty.Totals.Co2.Value);
        Assert.All(empty.Sets, s => Assert.Null(s.Id)); Assert.Equal(1, empty.Coverage.Reports); Assert.Empty(empty.Coverage.Gaps);
        // The EEOI needs the cargo, which nobody knows.
        Assert.Equal(EmissionCalculations.Unknown, empty.Eeoi.State);

        var fuels = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Fuel);
        await ApprovedSet(host.Services, c, EmissionFactorPolicy.Fuel, fuels with { Fuels = [.. fuels.Fuels.Take(4)] }, drafter, verifier);
        await EmissionActor(host.Services, c, verifier, EmissionReportPolicy.ReadPermission);
        var summary = (await c.GetFromJsonAsync<EmissionSummaryDto>($"/api/v1/emissions/vessels/{vessel}/summary?year={now.Year}", Ct))!;
        // The current year is not over: the figures are year to date and PROVISIONAL, and never rated.
        Assert.Equal((EmissionCalculations.Provisional, 311.4m), (summary.Totals.Co2.State, summary.Totals.Co2.Value)); Assert.Equal(1200m, summary.Totals.Distance.Value);
        Assert.Equal(EmissionCalculations.Provisional, summary.Finality); Assert.Contains(EmissionCalculations.YearToDate, summary.FinalityReasons); Assert.False(summary.Coverage.Finished); Assert.NotNull(summary.Coverage.Tail);
        Assert.Equal(EmissionCalculations.Unknown, summary.Totals.TransportWork.State);
        await AssertCode(await c.GetAsync($"/api/v1/emissions/vessels/{vessel}/summary?year=1990", Ct), HttpStatusCode.BadRequest, "invalid_query");
        await AssertCode(await c.GetAsync($"/api/v1/emissions/vessels/{Guid.NewGuid()}/summary", Ct), HttpStatusCode.NotFound, "resource_not_found");

        // The waste view reads the books; with no sounding the sludge generated is UNKNOWN.
        var waste = (await c.GetFromJsonAsync<WasteBalanceDto>($"/api/v1/emissions/vessels/{vessel}/waste-balance?from={now.Year}-01-01&to={now:yyyy-MM-dd}", Ct))!;
        var generated = waste.Epi.Single(e => e.Stream == WasteBalancePolicy.OilStream && e.Measure == WasteBalancePolicy.Generated);
        Assert.Equal(EmissionCalculations.Unknown, generated.Quantity.State); Assert.Contains("NO_RETENTION_RECORD", generated.Quantity.Reasons);
        await AssertCode(await c.GetAsync($"/api/v1/emissions/vessels/{vessel}/waste-balance?from=2026-02-01&to=2026-01-01", Ct), HttpStatusCode.BadRequest, "invalid_query");
    }

    [Fact]
    [Trait("Requirement", "NP-05")]
    public async Task A_tug_is_never_rated_for_cii_and_the_verifier_reopens_a_report_with_a_reason()
    {
        await using var host = OfficerHost(); using var c = Client(host); Guid writer = Guid.NewGuid(), verifier = Guid.NewGuid();
        await SamePerson(writer); await SamePerson(verifier);
        var tug = seed.Vessels.First(v => v.TenantId == SeedVessel.TenantId && v.Kind == Poseidon.Persistence.VesselKind.Tug).Id;
        await EmissionActor(host.Services, c, writer, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.WritePermission);
        var summary = (await c.GetFromJsonAsync<EmissionSummaryDto>($"/api/v1/emissions/vessels/{tug}/summary", Ct))!;
        Assert.Equal(EmissionCalculations.NotApplicable, summary.Cii.Applicability); Assert.Equal(["TUG_NOT_CII_SHIP_TYPE"], summary.Cii.ApplicabilityReasons); Assert.Null(summary.Cii.Rating);
        Assert.Equal(EmissionCalculations.NotApplicable, summary.Ets.Applicability); Assert.Equal(EmissionCalculations.NotApplicable, summary.FuelEu.Applicability);

        var now = DateTimeOffset.UtcNow; var start = now.AddHours(-6);
        var content = new EmissionReportContent(start, now.AddHours(-1), EmissionReportPolicy.NonEu, null, null, null, new("Known", 12m, null), new("Known", 0m, null), [new("MDO_MGO", "Known", 1.5m, null)], [], null);
        var draft = await RiskOk<EmissionReportDto>(await Send(c, ReportPath(tug), new EmissionReportCreateCommand(Guid.NewGuid(), content)));
        var sent = await RiskOk<EmissionReportDto>(await ReportStep(c, draft, EmissionReportPolicy.Submit));
        await EmissionActor(host.Services, c, verifier, EmissionReportPolicy.ReadPermission, EmissionReportPolicy.VerifyPermission);
        var verified = await RiskOk<EmissionReportDto>(await ReportStep(c, sent, EmissionReportPolicy.Verify));
        await AssertCode(await ReportStep(c, verified, EmissionReportPolicy.Reopen), HttpStatusCode.BadRequest, "invalid_reason");
        var reopened = await RiskOk<EmissionReportDto>(await ReportStep(c, verified, EmissionReportPolicy.Reopen, EmissionWhy));
        Assert.Equal(EmissionReportPolicy.Returned, reopened.State); Assert.Null(reopened.VerifiedBy);
        Assert.Contains(reopened.History, x => x.Action == EmissionReportPolicy.Reopen && x.Reason == EmissionWhy);
    }
}
