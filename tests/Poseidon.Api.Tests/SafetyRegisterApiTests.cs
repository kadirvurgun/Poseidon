using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT5 design 004 "Emniyet kayıtları": menu rule without a database.
public sealed class SafetyRegisterAccessTests
{
    private static TrustedActor Actor(params string[] extra) => new(Guid.NewGuid(), Guid.Parse("10000000-0000-0000-0000-000000000001"), ["directory.read", .. extra], true, false, []) { RoleContext = "role" };
    private static bool Offered(TrustedActor a) => WorkspaceEndpoints.Destinations(a).Any(d => d.Key == "safety-register" && d.Href == "/app/safety-register");

    [Fact]
    [Trait("Requirement", "UAT5-SAFETY-LIST")]
    public void The_list_opens_with_the_read_right_of_any_one_of_its_modules_and_never_with_a_write_right_alone()
    {
        Assert.False(Offered(Actor()));
        foreach (var right in new[] { "hse.risk.read", SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission, MocPolicy.ReadPermission, PermitToWorkPolicy.ReadPermission, IdeaPolicy.SubmitPermission })
            Assert.True(Offered(Actor(right)), right);
        Assert.False(Offered(Actor(MocPolicy.WritePermission, MocPolicy.ApprovePermission, PermitToWorkPolicy.WritePermission, PermitToWorkPolicy.ApprovePermission)));
    }

    [Fact]
    [Trait("Requirement", "UAT5-SAFETY-LIST")]
    public void Every_event_category_has_exactly_one_list_type()
    {
        Assert.Equal("INCIDENT", SafetyRegisterEndpoints.EventType("ACCIDENT"));
        Assert.Equal("NEAR_MISS", SafetyRegisterEndpoints.EventType("NEAR_MISS"));
        Assert.Equal("OBSERVATION", SafetyRegisterEndpoints.EventType("UNSAFE_CONDITION"));
        // A report without a category yet is not guessed into a type.
        Assert.Equal("OTHER_EVENT", SafetyRegisterEndpoints.EventType(null));
        Assert.All(SafetyEventPolicy.Categories, c => Assert.Contains(SafetyRegisterEndpoints.EventType(c), SafetyRegisterEndpoints.Types));
    }
}

// Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only. Runs in CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string RegisterPath = "/api/v1/hse/safety-register";
    private static string[] RegisterSources(SafetyRegisterView view) => [.. view.Sources.Select(s => s.Type + ":" + s.State)];

    [Fact]
    [Trait("Requirement", "UAT5-SAFETY-LIST")]
    public async Task The_safety_register_keeps_each_type_behind_its_own_read_right_and_never_shows_a_confidential_report()
    {
        await using var host = Host(); using var c = Client(host);
        Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid(), reviewer = Guid.NewGuid(), owner = Guid.NewGuid(), riskOnly = Guid.NewGuid();
        var named = await TrackedSafetyEvent(c, host.Services, SafetyEventPolicy.Named, reporter, lead, reviewer, owner);
        var hidden = await TrackedSafetyEvent(c, host.Services, SafetyEventPolicy.Confidential, reporter, lead, reviewer, owner);

        // A reader of safety events: the near miss and its corrective action, on the seed vessel; the other modules are not readable.
        HseActor(host.Services, lead, SafetyPermissions); await Token(c);
        var all = (await c.GetFromJsonAsync<SafetyRegisterView>(RegisterPath, Ct))!;
        Assert.Equal(["PERMIT:ACCESS_REQUIRED", "RISK_ASSESSMENT:ACCESS_REQUIRED", "INCIDENT:AVAILABLE", "NEAR_MISS:AVAILABLE", "OBSERVATION:AVAILABLE", "OTHER_EVENT:AVAILABLE",
            "CAPA:AVAILABLE", "MOC:ACCESS_REQUIRED", "IDEA:ACCESS_REQUIRED"], RegisterSources(all));
        var near = Assert.Single(all.Items, i => i.Id == named.Id);
        Assert.Equal(("NEAR_MISS", named.EventNo, SeedVessel.Id, SeedVessel.Code), (near.Type, near.Reference, near.VesselId!.Value, near.VesselCode));
        var capa = Assert.Single(all.Items, i => i.Type == "CAPA" && i.EventId == named.Id);
        Assert.Equal((named.Actions[0].Id, named.EventNo, named.Actions[0].DueDate), (capa.Id, capa.Reference, capa.DueDate!.Value));
        Assert.DoesNotContain(all.Items, i => i.Id == hidden.Id || i.EventId == hidden.Id || i.Reference == hidden.EventNo);
        Assert.All(all.Items, i => Assert.Contains(i.Type, new[] { "INCIDENT", "NEAR_MISS", "OBSERVATION", "OTHER_EVENT", "CAPA" }));

        // One vessel and a date window narrow the list; a window before the records leaves the types available but empty.
        var one = (await c.GetFromJsonAsync<SafetyRegisterView>(RegisterPath + "?vesselId=" + SeedVessel.Id, Ct))!;
        Assert.Equal(SeedVessel.Id, one.VesselId); Assert.Contains(one.Items, i => i.Id == named.Id);
        var old = (await c.GetFromJsonAsync<SafetyRegisterView>(RegisterPath + "?from=2020-01-01&to=2020-01-31", Ct))!;
        Assert.Empty(old.Items); Assert.Equal(RegisterSources(all), RegisterSources(old));

        // A reader of risk only: no event, no action, no event number in the whole body.
        HseActor(host.Services, riskOnly, "hse.risk.read"); await Token(c);
        using (var response = await c.GetAsync(RegisterPath, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode); var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(named.EventNo, body); Assert.DoesNotContain(named.Id.ToString(), body); Assert.DoesNotContain(named.Actions[0].Id.ToString(), body);
        }
        var risk = (await c.GetFromJsonAsync<SafetyRegisterView>(RegisterPath, Ct))!;
        Assert.Equal("RISK_ASSESSMENT:AVAILABLE", Assert.Single(RegisterSources(risk), s => s.EndsWith(":AVAILABLE", StringComparison.Ordinal)));
        Assert.All(risk.Items, i => Assert.Equal("RISK_ASSESSMENT", i.Type));

        // Refusals: a foreign vessel reads like an unknown one, an extra or malformed parameter is refused, and no module right opens nothing.
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(RegisterPath + "?vesselId=" + Guid.NewGuid(), Ct)).StatusCode);
        foreach (var query in new[] { "?tenantId=" + Guid.NewGuid(), "?from=07.12.2026", "?from=2026-12-07&to=2026-12-01", "?vesselId=x" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync(RegisterPath + query, Ct)).StatusCode);
        HseActor(host.Services, riskOnly); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(RegisterPath, Ct)).StatusCode);

        await using var db = Db();
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "SafetyRegisterRead" && e.Result == "Success", Ct));
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "SafetyRegisterRead" && e.Result == "permission_denied", Ct));
    }
}
