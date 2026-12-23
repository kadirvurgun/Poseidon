using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// OP-06 (docs/analysis/product-ux-gap-20261211.md §2.2): the recommendation inbox and the voice event drafts open on every vessel the reader
// may see. Real host, antiforgery and owned PostgreSQL; synthetic memberships and FICTIONAL content only. The all-vessel read is the union of
// the single-vessel reads of the same actor: never a row or a field more. AUTHORED; execution DEFERRED to CI when Docker is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "OP-06")]
    public async Task Recommendation_inbox_without_a_vessel_reads_every_vessel_in_scope_and_nothing_outside_it()
    {
        await using var host = Host(); using var c = Client(host);
        await FollowActor(host.Services, c, Guid.NewGuid(), FollowRights);
        RecommendationCreateCommand Person(string title) => new(Guid.NewGuid(), "PERSON", null, null, title, "FICTIONAL text: inspect the FICTIONAL item.", "CREW", "LOW");
        var first = await RiskOk<RecommendationDto>(await Send(c, "recommendation-reviews?vesselId=" + SeedVessel.Id, Person("FICTIONAL OP06 one")));
        var second = await RiskOk<RecommendationDto>(await Send(c, "recommendation-reviews?vesselId=" + SecondVessel.Id, Person("FICTIONAL OP06 two")));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (second.Row.VesselId, second.Row.VesselCode, second.Row.VesselName));

        var all = (await c.GetFromJsonAsync<RecommendationInboxDto>("/api/v1/recommendation-inbox", Ct))!;
        Assert.Null(all.VesselId); Assert.False(all.HasMore); Assert.Empty(all.Coverage); Assert.Empty(all.Reports); Assert.Equal("NOT_CONFIGURED", all.AiOrigin);
        var a = Assert.Single(all.Items, i => i.Id == first.Row.Id); var b = Assert.Single(all.Items, i => i.Id == second.Row.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], all.Vessels.Select(v => v.Id).Order());
        Assert.DoesNotContain(all.Vessels, v => v.Id == ForeignVessel.Id);
        Assert.All(all.Vessels, v => Assert.True(v.CanWrite)); Assert.True(all.CanWrite);

        // The all-vessel inbox is the union of the single-vessel inboxes of the same actor, row for row.
        var each = new List<RecommendationRowDto>();
        foreach (var v in new[] { SeedVessel.Id, SecondVessel.Id })
        {
            var one = (await c.GetFromJsonAsync<RecommendationInboxDto>($"/api/v1/recommendation-inbox?vesselId={v}", Ct))!;
            Assert.Equal(v, one.VesselId); Assert.All(one.Items, i => Assert.Equal(v, i.VesselId)); each.AddRange(one.Items);
        }
        Assert.Equal(each.Select(i => i.Id).Order(), all.Items.Select(i => i.Id).Order());
        Assert.Equal(JsonSerializer.Serialize(each.OrderBy(i => i.Id)), JsonSerializer.Serialize(all.Items.OrderBy(i => i.Id)));

        await AssertTechnicalScope(c, "/api/v1/recommendation-inbox");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/recommendation-inbox?offset=-1", Ct)).StatusCode);
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<RecommendationInboxDto>("/api/v1/recommendation-inbox", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Row.Id); Assert.DoesNotContain(narrow.Items, i => i.VesselId != SeedVessel.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/recommendation-inbox?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        // A reader without the write right sees the rows but may create on no vessel.
        await FollowActor(host.Services, c, Guid.NewGuid(), [RecommendationPolicy.ReadPermission]);
        var reader = (await c.GetFromJsonAsync<RecommendationInboxDto>("/api/v1/recommendation-inbox", Ct))!;
        Assert.False(reader.CanWrite); Assert.All(reader.Vessels, v => Assert.False(v.CanWrite)); Assert.Empty(reader.Reports);
        await FollowActor(host.Services, c, Guid.NewGuid(), ["equipment.read"]);
        await AssertCode(await c.GetAsync("/api/v1/recommendation-inbox", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "OP-06")]
    public async Task Voice_draft_list_without_a_vessel_reads_every_vessel_in_scope_and_nothing_outside_it()
    {
        await using var host = Host(); using var c = Client(host);
        S9Actor(host.Services, Guid.NewGuid(), "Human", "voice.draft.read", "voice.draft.write"); await Token(c);
        VoiceDraftCreateCommand Typed() => new(Guid.NewGuid(), "FICTIONAL near miss on the main deck, a FICTIONAL line slipped. Area cordoned off.", "TYPED", DateOnly.FromDateTime(DateTime.UtcNow), null);
        var first = await TechOk<VoiceDraftDto>(await Send(c, $"voice-event-drafts?vesselId={SeedVessel.Id}", Typed()));
        var second = await TechOk<VoiceDraftDto>(await Send(c, $"voice-event-drafts?vesselId={SecondVessel.Id}", Typed()));
        Assert.Equal(SecondVessel.Id, second.VesselId);

        var all = (await c.GetFromJsonAsync<VoiceDraftPageDto>("/api/v1/voice-event-drafts", Ct))!;
        Assert.False(all.HasMore); Assert.Empty(all.Coverage);
        var a = Assert.Single(all.Items, i => i.Id == first.Id); var b = Assert.Single(all.Items, i => i.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        Assert.Equal([SeedVessel.Id, SecondVessel.Id], all.Vessels.Select(v => v.Id).Order());
        Assert.DoesNotContain(all.Vessels, v => v.Id == ForeignVessel.Id);
        Assert.All(all.Vessels, v => Assert.True(v.CanWrite)); Assert.True(all.CanWrite);

        var each = new List<VoiceDraftListItemDto>();
        foreach (var v in new[] { SeedVessel.Id, SecondVessel.Id })
        {
            var one = (await c.GetFromJsonAsync<VoiceDraftPageDto>($"/api/v1/voice-event-drafts?vesselId={v}", Ct))!;
            Assert.All(one.Items, i => Assert.Equal(v, i.VesselId)); each.AddRange(one.Items);
        }
        Assert.Equal(each.Select(i => i.Id).Order(), all.Items.Select(i => i.Id).Order());
        Assert.Equal(JsonSerializer.Serialize(each.OrderBy(i => i.Id)), JsonSerializer.Serialize(all.Items.OrderBy(i => i.Id)));
        Assert.Contains(first.Id, (await c.GetFromJsonAsync<VoiceDraftPageDto>("/api/v1/voice-event-drafts?state=DRAFT", Ct))!.Items.Select(i => i.Id));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/voice-event-drafts?state=UNKNOWN", Ct)).StatusCode);

        await AssertTechnicalScope(c, "/api/v1/voice-event-drafts");
        OnlySeedVessel(host.Services); await Token(c);
        var narrow = (await c.GetFromJsonAsync<VoiceDraftPageDto>("/api/v1/voice-event-drafts", Ct))!;
        Assert.Contains(narrow.Items, i => i.Id == first.Id); Assert.DoesNotContain(narrow.Items, i => i.VesselId != SeedVessel.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await c.GetAsync($"/api/v1/voice-event-drafts?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        S9Actor(host.Services, Guid.NewGuid(), "Human", "voice.draft.read"); await Token(c);
        var reader = (await c.GetFromJsonAsync<VoiceDraftPageDto>("/api/v1/voice-event-drafts", Ct))!;
        Assert.False(reader.CanWrite); Assert.All(reader.Vessels, v => Assert.False(v.CanWrite));
        S9Actor(host.Services, Guid.NewGuid(), "Human", "equipment.read"); await Token(c);
        await AssertCode(await c.GetAsync("/api/v1/voice-event-drafts", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }
}
