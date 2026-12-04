using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// The reference fields of the operation records (11.01 rows 2128-2239; 60.01 paragraphs 261-266, 1502, 1555, 1676): real host and owned PostgreSQL,
// synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<RecordReferenceOptionsDto> Choices(HttpClient c, string kind, string field, string more = "") =>
        (await c.GetFromJsonAsync<RecordReferenceOptionsDto>($"/api/v1/record-references/options?vesselId={SeedVessel.Id}&kind={kind}&field={field}{more}", Ct))!;
    private async Task<RecordReferenceLabelDto[]> Names(HttpClient c, string kind, params (string Field, string Token)[] pins) =>
        (await c.GetFromJsonAsync<RecordReferenceLabelsDto>($"/api/v1/record-references/labels?vesselId={SeedVessel.Id}&kind={kind}&pins={string.Join(',', pins.Select(p => p.Field + "~" + p.Token))}", Ct))!.Items;
    private static void Grant(IServiceProvider services, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorKind = "Human", Permissions = [.. m.Permissions.Except(permissions), .. permissions] };
    }
    // A voyage with one port call of the approved port list; the pins are the ones the pickers of a port activity offer.
    private async Task<(Guid VoyageId, Guid CallId, string Voyage, string Port, string Call)> Itinerary(HttpClient c, IServiceProvider services)
    {
        await OpenRule(c, services, CompanyRulePolicy.Ports); Grant(services, [.. VoyageAll, "operations.port.read", "operations.port.write"]); await Token(c);
        var code = CompanyRuleFixtures.Example(CompanyRulePolicy.Ports).Items[0].Key; var start = DateTimeOffset.UtcNow.AddDays(1); var root = VesselPath(SeedVessel.Id) + "/voyages";
        var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-REF", "FICTIONAL port A", "FICTIONAL port B", start, start.AddDays(2), null)); await Accepted(c, root, voyage);
        var call = new VoyagePortCallCommand(Guid.NewGuid(), null, new(1, code, "FICTIONAL terminal", start, null, null), false, null); await Accepted(c, $"{root}/{voyage.Id}/port-calls", call);
        string pick(RecordReferenceOptionsDto o, Guid? id = null) { Assert.Equal("AVAILABLE", o.State); return (id == null ? o.Items[0] : o.Items.Single(i => i.Id == id)).Token; }
        var pin = pick(await Choices(c, "Port", "voyage_id"), voyage.Id); var port = (await Choices(c, "Port", "port")).Items.Single(i => i.Id == RecordReferences.ListItemId(CompanyRulePolicy.Ports, code)).Token;
        return (voyage.Id, call.Id, pin, port, pick(await Choices(c, "Port", "port_call_id", $"&voyage={Uri.EscapeDataString(pin)}&port={Uri.EscapeDataString(port)}"), call.Id));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task Port_calls_use_the_approved_port_list_and_keep_every_revision()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, VoyageAll); await Token(c);
        var root = VesselPath(SeedVessel.Id) + "/voyages"; var start = DateTimeOffset.UtcNow.AddDays(1); var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-CALLS", "A", "B", start, start.AddDays(3), null));
        await Accepted(c, root, voyage); var path = $"{root}/{voyage.Id}/port-calls"; var items = CompanyRuleFixtures.Example(CompanyRulePolicy.Ports).Items;
        var first = new VoyagePortCallCommand(Guid.NewGuid(), null, new(1, items[0].Key, null, start, start.AddHours(8), null), false, null);
        Assert.Contains("rule_not_approved", await Refused(c, path, first, HttpStatusCode.UnprocessableEntity)); Assert.Null((await Read<VoyageView>(c, $"{root}/{voyage.Id}")).PortList);
        await OpenRule(c, host.Services, CompanyRulePolicy.Ports);
        Assert.Contains("port_not_in_list", await Refused(c, path, first with { Content = first.Content with { PortCode = "FICTIONAL-UNLISTED" } }, HttpStatusCode.UnprocessableEntity));
        var saved = await Accepted(c, path, first); Assert.Contains("version_conflict", await Refused(c, path, first, HttpStatusCode.Conflict));
        Assert.Contains("sequence_already_used", await Refused(c, path, first with { Id = Guid.NewGuid() }, HttpStatusCode.Conflict));
        saved = await Accepted(c, path, first with { ExpectedVersion = saved.Version, Content = first.Content with { Terminal = "FICTIONAL berth 4" } });
        var view = await Read<VoyageView>(c, $"{root}/{voyage.Id}"); var row = Assert.Single(view.PortCalls); Assert.Equal((items[0].Text, true, false, 2L), (row.PortName, row.PortInList, row.Withdrawn, row.Revision)); Assert.NotNull(view.PortList);
        // Another ship or another voyage cannot change this call, and a withdrawal needs its reason.
        Assert.Contains("version_conflict", await Refused(c, $"{root}/{await OtherVoyage(c, root, start)}/port-calls", first with { ExpectedVersion = saved.Version }, HttpStatusCode.Conflict));
        await Refused(c, path, first with { ExpectedVersion = saved.Version, Withdraw = true }, HttpStatusCode.BadRequest);
        saved = await Accepted(c, path, first with { ExpectedVersion = saved.Version, Withdraw = true, Reason = "FICTIONAL port omitted" });
        Assert.Contains("invalid_transition", await Refused(c, path, first with { ExpectedVersion = saved.Version }, HttpStatusCode.Conflict));
        await Accepted(c, path, first with { Id = Guid.NewGuid() }); // The number is free again.
        Grant(host.Services); VoyageActor(host.Services, actorId, "operations.voyage.read"); await Token(c); Assert.Contains("permission_denied", await Refused(c, path, first with { Id = Guid.NewGuid() }, HttpStatusCode.Forbidden));
        await using var db = Db(); Assert.Equal(3, await db.VoyagePortCallRevisions.CountAsync(r => r.PortCallId == first.Id, Ct)); var id = first.Id;
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == voyage.Id || e.ResourceId == id).ToArrayAsync(Ct)));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE ship."VoyagePortCallRevisions" SET "Terminal"='changed' WHERE "PortCallId"={id}""", Ct));
    }
    private async Task<Guid> OtherVoyage(HttpClient c, string root, DateTimeOffset start) { var v = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-OTHER", "A", "B", start, start.AddDays(1), null)); await Accepted(c, root, v); return v.Id; }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_port_activity_stores_chosen_links_and_refuses_the_port_call_of_another_voyage()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, [.. VoyageAll, "operations.port.read", "operations.port.write"]); await Token(c);
        var closed = await Choices(c, "Port", "port"); Assert.Equal(("LIST_NOT_APPROVED", CompanyRulePolicy.Ports, 0), (closed.State, closed.CompanyList, closed.Items.Length));
        var plan = await Itinerary(c, host.Services); ShipOpsFact known(string v) => new("Known", v);
        var command = new ShipOpsDraftCommand(Guid.NewGuid(), 0, new() { ["voyage_id"] = known(plan.Voyage), ["port"] = known(plan.Port), ["port_call_id"] = known(plan.Call) }, "INITIAL_AUTHORING");
        using (var r = await ShipOpsSend(c, "Port", command)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var names = await Names(c, "Port", ("voyage_id", plan.Voyage), ("port", plan.Port), ("port_call_id", plan.Call)); Assert.All(names, n => Assert.Equal("CURRENT", n.State));
        Assert.Contains("FICTIONAL-REF", names[0].Label); Assert.Equal("UNAVAILABLE", (await Names(c, "Port", ("voyage_id", new DailyReferencePin("voyage", Guid.NewGuid(), 1).Token)))[0].State);
        // The call belongs to another voyage: the link is not accepted and nothing is written.
        var root = VesselPath(SeedVessel.Id) + "/voyages"; var other = await OtherVoyage(c, root, DateTimeOffset.UtcNow.AddDays(9)); var foreign = (await Choices(c, "Port", "voyage_id", "&search=FICTIONAL-OTHER")).Items.Single(i => i.Id == other).Token;
        var wrong = command with { Id = Guid.NewGuid(), Fields = new(command.Fields) { ["voyage_id"] = known(foreign) } };
        using (var r = await ShipOpsSend(c, "Port", wrong)) { Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode); Assert.Contains("linked_resource_unavailable", await r.Content.ReadAsStringAsync(Ct)); }
        Assert.Empty((await Choices(c, "Port", "port_call_id", "&voyage=" + Uri.EscapeDataString(foreign))).Items);
        // Without the right to the linked module there is no choice and no name; the stored draft can still be changed elsewhere.
        var settings = host.Services.GetRequiredService<FederationSettings>(); settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Except(VoyageAll)] }; await Token(c);
        Assert.Equal("ACCESS_REQUIRED", (await Choices(c, "Port", "voyage_id")).State); Assert.Equal(("UNAVAILABLE", (string?)null), (await Names(c, "Port", ("voyage_id", plan.Voyage))).Select(n => (n.State, n.Label)).Single());
        var head = (await c.GetFromJsonAsync<ShipOpsRecordDto>(ShipOpsPath("Port", command.Id), Ct))!; var edit = command with { ExpectedVersion = head.Version, ReasonCode = "AUTHORING_CORRECTION", Fields = new(command.Fields) { ["remarks"] = known("FICTIONAL remark") } };
        using (var r = await ShipOpsSend(c, "Port", edit, update: true)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Except(["operations.port.write"])] }; await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync($"/api/v1/record-references/options?vesselId={SeedVessel.Id}&kind=Port&field=voyage_id", Ct)).StatusCode);
        foreach (var bad in new[] { "kind=Port&field=remarks", "kind=Invented&field=port", "kind=Port&field=port&date=2026-99-99", "kind=Port&field=port&more=1" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/record-references/options?vesselId={SeedVessel.Id}&{bad}", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task Fuel_and_downtime_records_link_tanks_suppliers_evidence_and_named_events_only()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, "operations.fuel.read", "operations.fuel.write", "operations.downtime.read", "operations.downtime.write", "equipment.read", "evidence.read", SafetyEventPolicy.ReadPermission); await Token(c);
        var tank = Guid.NewGuid(); Guid named = Guid.NewGuid(), confidential = Guid.NewGuid(), draft = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        await using (var add = Db())
        {
            add.Assets.Add(new() { TenantId = add.TenantId, Id = tank, VesselId = SeedVessel.Id, Level = "Equipment", Code = "FIC-TK-1", Name = "FICTIONAL tank" });
            await add.SaveChangesAsync(Ct);
        }
        Assert.Equal("LIST_NOT_APPROVED", (await Choices(c, "Fuel", "supplier")).State); await OpenRule(c, host.Services, CompanyRulePolicy.Suppliers); await Token(c);
        var supplier = (await Choices(c, "Fuel", "supplier")).Items[0]; var tanks = await Choices(c, "Fuel", "tank_id", "&search=fic-tk"); Assert.Contains("FIC-TK-1", Assert.Single(tanks.Items).Label);
        var fuel = new ShipOpsDraftCommand(Guid.NewGuid(), 0, new() { ["supplier"] = new("Known", supplier.Token), ["tank_id"] = new("Known", tanks.Items[0].Token) }, "INITIAL_AUTHORING");
        using (var r = await ShipOpsSend(c, "Fuel", fuel)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        // A technical id alone is no link.
        using (var r = await ShipOpsSend(c, "Fuel", fuel with { Id = Guid.NewGuid(), Fields = new() { ["tank_id"] = new("Known", tank.ToString("D")) } })) Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);

        // Only a named and submitted safety report can be linked; a confidential one and a draft never appear, not even as a count.
        SafetyActor(host.Services, actorId, [.. SafetyPermissions]); await Token(c); var fields = NearMiss(now.AddHours(-3));
        async Task Report(Guid id, string mode, bool submit)
        {
            var saved = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(id, mode, fields, mode == SafetyEventPolicy.Confidential ? "IN_APP_FOLLOW_UP" : null)));
            if (submit) await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{id}/submit"), new SafetyEventSubmitCommand(saved.Version, saved.Hash)));
        }
        await Report(named, SafetyEventPolicy.Named, true); await Report(confidential, SafetyEventPolicy.Confidential, true); await Report(draft, SafetyEventPolicy.Named, false);
        var events = await Choices(c, "Downtime", "linked_event"); Assert.Contains(events.Items, i => i.Id == named); Assert.DoesNotContain(events.Items, i => i.Id == draft || i.Id == confidential);
        var down = DowntimeDraft() with { Fields = new() { ["linked_event"] = new("Known", events.Items.Single(i => i.Id == named).Token), ["loss_of_hire_flag"] = new("Known", "YES") } };
        using (var r = await DowntimeSend(c, down)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var row = (await c.GetFromJsonAsync<DowntimeRecordDto>(DowntimePath(down.Id), Ct))!; Assert.Equal("YES", row.Fields["loss_of_hire_flag"].Value);
        foreach (var refused in new[] { draft, confidential, Guid.NewGuid() })
            using (var r = await DowntimeSend(c, DowntimeDraft() with { Fields = new() { ["linked_event"] = new("Known", new DailyReferencePin("safety-event", refused, 1).Token) } })) Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }
}
