using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-COMPLIANCE-1 (13.05 compliance, code library and change screens). Real host and owned PostgreSQL; FICTIONAL
// records only, no legal text and no human sign-off. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string RegulatoryPath = "/api/v1/regulatory-screens/";
    private async Task<RegulatoryScreenDto> Regulatory(HttpClient client, string path)
    {
        using var response = await client.GetAsync(RegulatoryPath + path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<RegulatoryScreenDto>(Ct))!;
    }
    private static RegisterContent Instrument(string value) => new() { Instrument = new("Known", value) };

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-1")]
    public async Task Regulatory_screens_need_the_register_permission_and_refuse_unknown_screens_vessels_and_queries()
    {
        await using (var denied = Host())
        {
            using var reader = Client(denied);
            Assert.DoesNotContain((await reader.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!.Destinations, d => RegulatoryScreens.Find(d.Key) != null);
            using var refused = await reader.GetAsync(RegulatoryPath + "regulatory-library", Ct); Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }
        await using var host = Host(regulatoryRead: true); using var client = Client(host);
        Assert.Equal(RegulatoryScreens.Screens.Select(s => s.Id), (await client.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!.Destinations.Select(d => d.Key).Where(k => RegulatoryScreens.Find(k) != null));
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        foreach (var path in new[] { "regulatory-ai-governance", $"regulatory-library?vesselId={foreign.Id}", $"regulatory-versioning?sourceId={RegulatoryRegisterFixtures.SourceId(foreign.TenantId)}",
            $"regulatory-versioning?sourceId={RegulatoryRegisterFixtures.RequirementId(SeedVessel.TenantId)}" })
            await AssertCode(await client.GetAsync(RegulatoryPath + path, Ct), HttpStatusCode.NotFound, "resource_not_found");
        foreach (var path in new[] { "regulatory-library?vesselId=x", "regulatory-library?tenantId=" + foreign.TenantId, "ism-requirements?family=SOLAS", "regulatory-library?family=ism", "regulatory-library?offset=2001",
            "regulatory-library?offset=-1", "regulatory-schema?q=x", "regulatory-library?q=a&q=b", "regulatory-library?sourceId=" + Guid.NewGuid() })
            await AssertCode(await client.GetAsync(RegulatoryPath + path, Ct), HttpStatusCode.BadRequest, "invalid_query");
        foreach (var screen in RegulatoryScreens.Screens) Assert.Equal(screen.Id, (await Regulatory(client, screen.Id)).ScreenId);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-1")]
    public async Task Code_libraries_filter_one_register_and_missing_values_stay_missing()
    {
        await using var host = Host(regulatoryRead: true, regulatoryWrite: true); using var client = Client(host); await Token(client);
        Assert.Empty((await Regulatory(client, "solas-control")).Requirements!.Items);
        var source = RegulatoryRegisterFixtures.SourceId(SeedVessel.TenantId);
        var solas = await CreateRegister(client, "requirement-drafts", Instrument("FICTIONAL SOLAS Chapter III"), source, 1);
        var ism = await CreateRegister(client, "requirement-drafts", Instrument("FICTIONAL ISM Code 7"));
        var library = await Regulatory(client, "solas-control");
        var row = Assert.Single(library.Requirements!.Items);
        Assert.Equal((solas.Current.Id, "SOLAS", "III", "DRAFT", "VESSEL_NOT_SELECTED", "VESSEL_NOT_SELECTED"), (row.Id, row.Family, row.Clause, row.Lifecycle, row.Applicability, row.Status));
        Assert.Contains("EDITION_MISSING", row.Gaps); Assert.Contains("QUALIFICATION_NOT_RECORDED", row.Gaps); Assert.DoesNotContain("SOURCE_NOT_PINNED", row.Gaps);
        Assert.Null(library.Summary!.Applicability); Assert.Null(library.Summary.Binding);
        Assert.Equal(ism.Current.Id, Assert.Single((await Regulatory(client, "ism-requirements")).Requirements!.Items).Id);
        Assert.Equal(solas.Current.Id, Assert.Single((await Regulatory(client, "regulatory-library?family=SOLAS&q=chapter")).Requirements!.Items).Id);

        // The chapter map keeps a planned chapter without a requirement visible, with no applicability claim.
        var map = (await Regulatory(client, "solas-chapters")).Coverage!;
        Assert.Equal((1, 0), (map.Single(c => c.Clause == "III").Recorded, map.Single(c => c.Clause == "IV").Recorded));
        Assert.All(map, c => { Assert.Equal("SOLAS", c.Family); Assert.Null(c.Applicability); Assert.Null(c.Binding); });
        var schema = (await Regulatory(client, "regulatory-schema")).Schema!.ToDictionary(f => f.Key);
        Assert.True(schema["edition"].Missing >= 2); Assert.Null(schema["applicability"].Known); Assert.Equal("NOT_STORED", schema["effectiveness"].Owner);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-1")]
    public async Task A_new_source_revision_appears_in_the_timeline_impact_and_radar_without_changing_the_requirement()
    {
        await using var host = Host(regulatoryRead: true, regulatoryWrite: true); using var client = Client(host); await Token(client);
        var source = await CreateRegister(client, content: new() { Title = new("Known", "FICTIONAL MARPOL source"), Amendment = new("Known", "FICTIONAL 1") });
        var requirement = await CreateRegister(client, "requirement-drafts", Instrument("FICTIONAL MARPOL Annex I"), source.Current.Id, 1);
        Assert.DoesNotContain((await Regulatory(client, "regulatory-impact")).Impact!.Items, x => x.Id == requirement.Current.Id);
        var future = DateTime.UtcNow.AddYears(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await UpdateRegister(client, source, "source-drafts", source.Current.Content with { Amendment = new("Known", "FICTIONAL 2"), EffectiveDate = new("Known", future) });

        var impact = Assert.Single((await Regulatory(client, "regulatory-impact")).Impact!.Items, x => x.Id == requirement.Current.Id);
        Assert.Equal(("REQUIREMENT", "SOURCE", 1L, 2L), (impact.Kind, impact.UpstreamKind, impact.PinnedRevision, impact.CurrentRevision));
        var row = Assert.Single((await Regulatory(client, "marpol-control")).Requirements!.Items);
        Assert.Equal((1L, (long?)2L), (row.Source!.Revision, row.Source.CurrentRevision)); Assert.Contains("SOURCE_REVISION_SUPERSEDED", row.Gaps);

        var timeline = (await Regulatory(client, "regulatory-versioning?sourceId=" + source.Current.Id)).Changes!.Items;
        Assert.Equal(3, timeline.Length); // two source revisions and the requirement revision bound to it
        var latest = timeline.Single(x => x.Kind == "SOURCE_REVISION" && x.Revision == 2);
        Assert.Equal(["amendment", "effectiveDate"], latest.Changes.Select(c => c.Field));
        Assert.Equal(("FICTIONAL 1", "FICTIONAL 2"), (latest.Changes[0].Before.Value, latest.Changes[0].After.Value));
        Assert.Empty(timeline.Single(x => x.Kind == "SOURCE_REVISION" && x.Revision == 1).Changes);

        var radar = (await Regulatory(client, "regulatory-change-radar")).Radar!.Items.Where(x => x.Id == source.Current.Id).ToArray();
        Assert.Equal(["FUTURE_SOURCE", "SOURCE_NOT_ADOPTED"], radar.Select(x => x.Kind));
        var governed = (await Regulatory(client, "regulatory-source-governance")).Sources!.Items.Single(x => x.Id == source.Current.Id);
        Assert.Equal((1, 1, "DRAFT", "NO_QUALIFIED_RULE"), (governed.Requirements, governed.OutdatedRequirements, governed.Lifecycle, governed.LifecycleBasis));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-1")]
    public async Task Vessel_trace_is_withheld_without_control_access_and_a_linked_control_is_not_a_verification()
    {
        await using (var limited = Host(regulatoryRead: true))
        {
            using var reader = Client(limited);
            var withheld = await Regulatory(reader, "compliance-workspace?vesselId=" + SeedVessel.Id);
            Assert.Equal("WITHHELD", withheld.Assessment.State); Assert.Null(withheld.Summary!.Applicability);
            Assert.All(withheld.Requirements!.Items, r => { Assert.Equal("WITHHELD", r.Status); Assert.Empty(r.Controls); });
        }
        await using var host = Host(); using var client = Client(host); GraphPermissionsForTest(host.Services); await Token(client);
        var none = await Regulatory(client, "regulatory-library?vesselId=" + SeedVessel.Id);
        Assert.Equal("NOT_ASSESSED", none.Assessment.State); Assert.All(none.Requirements!.Items, r => Assert.Equal("NOT_ASSESSED", r.Status));

        var (rule, _, _) = await AdmittedByCommands(client, host.Services);
        async Task<RegulatoryRequirementRowDto> Row() => (await Regulatory(client, "regulatory-trace?vesselId=" + SeedVessel.Id)).Requirements!.Items.Single(r => r.Id == rule.Current.RequirementId);
        var before = await Row();
        Assert.Equal(("APPLICABLE", "UNBOUND"), (before.Applicability, before.Status));
        var passport = (await client.GetFromJsonAsync<CompliancePassportDto>(CompliancePath("passport"), Ct))!;
        using (var created = await Send(client, $"vessels/{SeedVessel.Id}/compliance-control-plan/candidates",
            new ControlCandidateCommand(passport.Applicability.EvaluationId!.Value, passport.Applicability.InputHash!, passport.Applicability.RuleSetHash!)))
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var linked = await Row();
        Assert.Equal("NOT_VERIFIED", linked.Status); Assert.Equal(1, linked.ControlCount);
        var control = Assert.Single(linked.Controls);
        Assert.Equal(("DRAFT", "UNVERIFIED", "UNKNOWN", (DateTimeOffset?)null), (control.State, control.Verification, control.Effectiveness, control.LastVerifiedAt));
        // A changed vessel profile makes the recorded evaluation stale; the old result is not repeated as applicable.
        var profile = await Profile(client); await SaveProfile(client, profile, profile.Content with { Flag = new("Unknown") });
        var stale = await Regulatory(client, "applicability?vesselId=" + SeedVessel.Id);
        Assert.Equal("REVIEW_REQUIRED", stale.Assessment.State); Assert.NotEmpty(stale.Assessment.Blockers);
        Assert.Equal("REVIEW_REQUIRED", stale.Requirements!.Items.Single(r => r.Id == rule.Current.RequirementId).Status);
        Assert.Equal("UNKNOWN", stale.Profile!.Single(f => f.Key == "flag").State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-1")]
    public async Task Regulatory_read_is_audited_and_stores_nothing()
    {
        await using var host = Host(regulatoryRead: true); using var client = Client(host);
        await using var db = Db();
        var before = await db.RegisterRevisions.CountAsync(Ct);
        await Regulatory(client, "regulatory-corpus"); await Regulatory(client, "regulatory-control?vesselId=" + SeedVessel.Id);
        Assert.Equal(before, await db.RegisterRevisions.CountAsync(Ct));
        var audited = await db.Database.SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM audit."SecurityEvents" WHERE "Action"='RegulatoryScreenRead' AND "Result"='Success'""").SingleAsync(Ct);
        Assert.Equal(2, audited);
    }
}
