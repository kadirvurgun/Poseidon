using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_statement_of_facts_and_a_downtime_are_not_made_final_with_a_withdrawn_or_cancelled_link()
    {
        await using var host = Host(); using var c = Client(host); ShipOpsPermissions(host.Services); DowntimePermissions(host.Services); var plan = await Itinerary(c, host.Services); var root = VesselPath(SeedVessel.Id) + "/voyages"; ShipOpsFact known(string v) => new("Known", v);
        async Task<ShipOpsRecordDto> Activity()
        {
            var command = new ShipOpsDraftCommand(Guid.NewGuid(), 0, new() { ["activity_type"] = known("Berthing"), ["event_start"] = known("2026-01-01T10:00:00Z"), ["voyage_id"] = known(plan.Voyage), ["port"] = known(plan.Port), ["port_call_id"] = known(plan.Call) }, "INITIAL_AUTHORING");
            using (var r = await ShipOpsSend(c, "Port", command)) Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await c.GetFromJsonAsync<ShipOpsRecordDto>(ShipOpsPath("Port", command.Id), Ct))!;
        }
        async Task<DowntimeRecordDto> Interruption()
        {
            var draft = DowntimeDraft() with { Fields = new(CompleteDowntime) { ["voyage_id"] = new("Known", plan.Voyage) } };
            using (var r = await DowntimeSend(c, draft)) Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await c.GetFromJsonAsync<DowntimeRecordDto>(DowntimePath(draft.Id), Ct))!;
        }
        ShipOpsRecordDto one = await Activity(), two = await Activity(); DowntimeRecordDto early = await Interruption(), late = await Interruption(); var grant = OpsAppointment(host.Services, ShipOperationsLifecycle.SofScope, "Master", "operations.port.finalize");
        Task<HttpResponseMessage> Finalize(ShipOpsRecordDto r) => OpsPost(c, ShipOpsPath("Port", r.Id, "/finalize"), new PortSofFinalizeCommand(r.Version, grant.Id, ShipOperationsLifecycle.SofReason, []));
        Task<HttpResponseMessage> Submit(DowntimeRecordDto r) => OpsPost(c, DowntimePath(r.Id, "/lifecycle"), new DowntimeLifecycleCommand(r.Version, "SUBMIT_FOR_REVIEW", OperationalDowntimeEndpoints.LifecycleReason));
        async Task Broken(HttpResponseMessage response, string field)
        {
            using (response) { Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode); var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct); Assert.Equal("linked_resource_unavailable", body.GetProperty("code").GetString()); Assert.Equal(field, Assert.Single(body.GetProperty("errors").EnumerateObject()).Name); }
        }
        // The voyage was planned in the meantime: a newer revision is shown, and it is no obstacle.
        var voyage = (await Read<VoyageView>(c, $"{root}/{plan.VoyageId}")).Voyage; await Accepted(c, $"{root}/{voyage.Id}/state", new VoyageStateCommand(voyage.Version, "PLAN", null));
        Assert.Equal("CHANGED", Assert.Single(await Names(c, "Port", ("voyage_id", plan.Voyage))).State);
        using (var r = await Finalize(one)) Assert.Equal(HttpStatusCode.OK, r.StatusCode); using (var r = await Submit(early)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var call = Assert.Single((await Read<VoyageView>(c, $"{root}/{plan.VoyageId}")).PortCalls); await Accepted(c, $"{root}/{plan.VoyageId}/port-calls", new VoyagePortCallCommand(call.Id, call.Version, call.Content, true, "FICTIONAL port omitted"));
        await Broken(await Finalize(two), "port_call_id"); Assert.Equal("REVIEW_REQUIRED", Assert.Single(await Names(c, "Port", ("port_call_id", plan.Call))).State);
        voyage = (await Read<VoyageView>(c, $"{root}/{plan.VoyageId}")).Voyage; await Accepted(c, $"{root}/{voyage.Id}/state", new VoyageStateCommand(voyage.Version, "CANCEL", "FICTIONAL cancelled"));
        await Broken(await Submit(late), "voyage_id"); var cancelled = Assert.Single(await Names(c, "Port", ("voyage_id", plan.Voyage))); Assert.Equal("REVIEW_REQUIRED", cancelled.State); Assert.NotNull(cancelled.Label);
        // The person who finalizes needs no right to read the voyages: it is a check of the record.
        Assert.DoesNotContain((await Choices(c, "Port", "voyage_id")).Items, i => i.Id == plan.VoyageId); Assert.Equal("DRAFT", (await c.GetFromJsonAsync<ShipOpsRecordDto>(ShipOpsPath("Port", two.Id), Ct))!.Fields["sof_state"].Value);
        // A revision that never existed is no link to the record.
        var invented = new DailyReferencePin("voyage", plan.VoyageId, 999).Token; Assert.Equal(("UNAVAILABLE", (string?)null), (await Names(c, "Port", ("voyage_id", invented))).Select(n => (n.State, n.Label)).Single());
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task Choices_and_names_stop_at_the_vessel_and_the_tenant()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, "operations.fuel.read", "operations.fuel.write", "equipment.read"); await Token(c); Guid ship = Guid.NewGuid(), tank = Guid.NewGuid();
        await using (var add = Db())
        {
            add.Vessels.Add(new() { TenantId = SeedVessel.TenantId, Id = ship, CompanyId = SeedVessel.CompanyId, Code = "SYN-REF-" + ship.ToString("N")[..6], Name = "FICTIONAL ship", Kind = VesselKind.Ship }); await add.SaveChangesAsync(Ct);
            add.Assets.Add(new() { TenantId = add.TenantId, Id = tank, VesselId = ship, Level = "Equipment", Code = "FIC-FOREIGN-TK", Name = "FICTIONAL tank of another ship" }); await add.SaveChangesAsync(Ct);
        }
        // Another ship of the company and equipment of another tenant: never offered, never named, never linked.
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id; string[] pins = [new DailyReferencePin("equipment", tank, 1).Token, new DailyReferencePin("equipment", foreign, 1).Token];
        Assert.Empty((await Choices(c, "Fuel", "tank_id", "&search=FIC-FOREIGN")).Items); Assert.DoesNotContain((await Choices(c, "Fuel", "tank_id")).Items, i => i.Id == tank || i.Id == foreign);
        Assert.All(await Names(c, "Fuel", [.. pins.Select(p => ("tank_id", p))]), n => Assert.Equal(("UNAVAILABLE", (string?)null), (n.State, n.Label)));
        foreach (var pin in pins)
            using (var r = await ShipOpsSend(c, "Fuel", new ShipOpsDraftCommand(Guid.NewGuid(), 0, new() { ["tank_id"] = new("Known", pin) }, "INITIAL_AUTHORING"))) await AssertCode(r, HttpStatusCode.BadRequest, "linked_resource_unavailable");
        // The vessel of the request is checked as well, and a refusal says nothing about its records.
        foreach (var vessel in new[] { foreign, Guid.NewGuid() })
            foreach (var path in new[] { "options?kind=Fuel&field=tank_id", "labels?kind=Fuel&pins=tank_id~" + pins[0] })
                using (var r = await c.GetAsync($"/api/v1/record-references/{path}&vesselId={vessel}", Ct)) { Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound }); Assert.DoesNotContain("FICTIONAL", await r.Content.ReadAsStringAsync(Ct)); }
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_crew_assignment_is_named_without_the_person_when_the_identity_right_is_missing()
    {
        await using var host = OfficerHost(); using var c = Client(host); DailyPermissions(host.Services); Grant(host.Services, "crew.read", "crew.write", "crew.assignment.declare", "crew.identity.write", "crew.identity.read", "crew.profile.identity.read", "crew.profile.identity.write"); await Token(c);
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var declared = NewCrew() with { FullName = "FICTIONAL PRIVATE PERSON", From = today, To = today.AddDays(2), PositionId = SeedVessel.Id, PositionPolicyVersion = "synthetic-position-v1", DeclaredStatus = "FICTIONAL-onboard",
            AssignmentPolicyVersion = "FICTIONAL-oow-assignment-v1", SourceObservedAt = DateTimeOffset.UtcNow.AddSeconds(-1) };
        using (var r = await Send(c, CrewUrl, declared)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        async Task<(string Token, string Option, RecordReferenceLabelDto Name)> Seen()
        {
            var option = (await Choices(c, "Deck", "officer_of_watch", "&date=" + Iso(today))).Items.Single(i => i.Id == declared.Id); return (option.Token, option.Label, Assert.Single(await Names(c, "Deck", ("officer_of_watch", option.Token))));
        }
        var full = await Seen(); Assert.Contains("FICTIONAL PRIVATE PERSON", full.Option); Assert.Contains("FICTIONAL PRIVATE PERSON", full.Name.Label); Assert.Equal("CURRENT", full.Name.State);
        // Writing a name needs the identity right, so the former person is recorded before the right is taken away.
        var former = declared with { Id = Guid.NewGuid(), FullName = "FICTIONAL FORMER PERSON", From = today.AddDays(-10), To = today.AddDays(-1) }; using (var r = await Send(c, CrewUrl, former)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var settings = host.Services.GetRequiredService<FederationSettings>(); settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Except(["crew.identity.read", "crew.profile.identity.read"])] };
        var unnamed = await Seen(); Assert.Equal(full.Token, unnamed.Token); Assert.DoesNotContain("PRIVATE", unnamed.Option + unnamed.Name.Label); Assert.False(string.IsNullOrWhiteSpace(unnamed.Name.Label));
        // A person who has left the ship stays the person of an older work order. That is said in its own words, and it is no fault of the link.
        Grant(host.Services, "workorder.read", "equipment.read", "maintenance.read");
        var left = Assert.Single(await Names(c, "WorkOrder", ("assigned_to", new DailyReferencePin("crew-assignment", former.Id, 1).Token))); Assert.Equal("NOT_ASSIGNED_NOW", left.State); Assert.NotNull(left.Label);
        Assert.Equal("CURRENT", Assert.Single(await Names(c, "WorkOrder", ("assigned_to", full.Token))).State);
        // Searching for the name finds nobody either.
        Assert.Empty((await Choices(c, "Deck", "officer_of_watch", "&search=PRIVATE&date=" + Iso(today))).Items);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task The_search_reaches_every_record_and_a_record_without_a_name_does_not_break_the_list()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, "workorder.read", "workorder.write", "equipment.read", "maintenance.read", "operations.downtime.read", "operations.downtime.write"); await Token(c);
        var oldest = WorkOrderDraft() with { Fields = new() { ["work_order_no"] = new("Known", "FIC-OLDEST") } }; using (var r = await WorkOrderSend(c, oldest)) Assert.Equal(HttpStatusCode.OK, r.StatusCode); Guid bare = Guid.NewGuid(), wordy = Guid.NewGuid();
        await using (var add = Db())
        {
            var row = await add.WorkOrders.AsNoTracking().SingleAsync(w => w.Id == oldest.Id, Ct);
            add.WorkOrders.AddRange(Enumerable.Range(1, 320).Select(n => new WorkOrder { TenantId = row.TenantId, VesselId = row.VesselId, Id = Guid.NewGuid(), FieldsJson = row.FieldsJson.Replace("FIC-OLDEST", "FIC-LATER-" + n, StringComparison.Ordinal), SourceVersion = row.SourceVersion, Hash = row.Hash, ActorId = row.ActorId, SavedAt = row.SavedAt.AddSeconds(n) }));
            add.Assets.AddRange(new Asset { TenantId = add.TenantId, Id = bare, VesselId = SeedVessel.Id, Level = "Equipment" }, new Asset { TenantId = add.TenantId, Id = wordy, VesselId = SeedVessel.Id, Level = "Equipment", Code = "FIC-WORDY", Name = new string('x', 1990) }); await add.SaveChangesAsync(Ct);
        }
        var page = await Choices(c, "Downtime", "linked_work_order"); Assert.Equal((50, true), (page.Items.Length, page.HasMore)); Assert.DoesNotContain(page.Items, i => i.Id == oldest.Id);
        var found = await Choices(c, "Downtime", "linked_work_order", "&search=fic-oldest"); Assert.Equal((oldest.Id, false), (Assert.Single(found.Items).Id, found.HasMore));
        Assert.Equal((50, true), (await Choices(c, "Downtime", "linked_work_order", "&search=FIC-LATER")) is var later ? (later.Items.Length, later.HasMore) : default);

        var equipment = (await Choices(c, "WorkOrder", "equipment_id")).Items; Assert.All(equipment, i => Assert.InRange(i.Label.Length, 1, 301)); Assert.Equal("r1", equipment.Single(i => i.Id == bare).Label);
        var names = await Names(c, "WorkOrder", ("equipment_id", new DailyReferencePin("equipment", bare, 1).Token), ("equipment_id", new DailyReferencePin("equipment", wordy, 1).Token));
        Assert.Equal("r1", names[0].Label); Assert.StartsWith("FIC-WORDY", names[1].Label); Assert.EndsWith("…", names[1].Label); Assert.InRange(names[1].Label!.Length, 1, 301);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task An_offline_daily_report_brings_a_new_link_and_is_refused_when_the_target_is_gone()
    {
        var clock = new DailyOfflineClock(); var settings = SyntheticDailyOffline(clock); var noon = settings.Policies.Single(p => p.Kind == "Noon"); noon.Fields = [noon.Fields[0] with { Key = "voyage_id" }];
        await using var host = Host().WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<DailyOfflineSettings>(); s.AddSingleton(settings); s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); }));
        using var c = Client(host); DailyOfflinePermissions(host.Services); Grant(host.Services, VoyageAll); await Token(c); var root = VesselPath(SeedVessel.Id) + "/voyages"; var start = DateTimeOffset.UtcNow.AddDays(1);
        var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-OFFLINE", "A", "B", start, start.AddDays(2), null)); var saved = await Accepted(c, root, voyage);
        var pin = (await Choices(c, "Noon", "voyage_id")).Items.Single(i => i.Id == voyage.Id).Token; Guid kept = Guid.NewGuid(), gone = Guid.NewGuid();
        var first = await EnrollDailyOffline(c, "Noon", kept); var second = await EnrollDailyOffline(c, "Noon", gone);
        using (var r = await DeliverDaily(c, first, DailyCaptured(first, new("Known", pin)))) { Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.Equal("Committed", (await r.Content.ReadFromJsonAsync<DailyOfflineResult>(Ct))!.Result); }
        Assert.Equal(pin, (await c.GetFromJsonAsync<DailyRecordDto>(DailyPath("noon-reports", kept), Ct))!.Fields["voyage_id"].Value);
        // The voyage was cancelled while the ship was offline: the report is refused with its reason and stays on the device.
        await Accepted(c, $"{root}/{voyage.Id}/state", new VoyageStateCommand(saved.Version, "CANCEL", "FICTIONAL cancelled")); await Token(c);
        using (var r = await DeliverDaily(c, second, DailyCaptured(second, new("Known", pin)))) { Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode); var body = await r.Content.ReadFromJsonAsync<JsonElement>(Ct); Assert.Equal("linked_resource_unavailable", body.GetProperty("code").GetString()); Assert.True(body.GetProperty("errors").TryGetProperty("voyage_id", out _)); }
        await using var db = Db(); Assert.False(await db.DailyOperations.AnyAsync(r => r.Id == gone, Ct)); Assert.False(await db.DailyOfflineOutcomes.AnyAsync(o => o.RecordId == gone, Ct));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_verified_downtime_whose_link_breaks_goes_back_for_correction_and_can_then_be_closed()
    {
        await using var host = Host(); using var c = Client(host); ShipOpsPermissions(host.Services); DowntimePermissions(host.Services); var plan = await Itinerary(c, host.Services); var root = VesselPath(SeedVessel.Id) + "/voyages";
        var draft = DowntimeDraft() with { Fields = new(CompleteDowntime) { ["voyage_id"] = new("Known", plan.Voyage) } }; using (var r = await DowntimeSend(c, draft)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var grant = OpsAppointment(host.Services, ShipOperationsLifecycle.DowntimeScope, "ChiefEngineer", "operations.downtime.review"); Guid recorder = host.Services.GetRequiredService<FederationSettings>().Memberships[0].ActorId, reviewer = Guid.NewGuid();
        async Task<DowntimeRecordDto> Now() => (await c.GetFromJsonAsync<DowntimeRecordDto>(DowntimePath(draft.Id), Ct))!;
        async Task<HttpResponseMessage> Act(string action) => await OpsPost(c, DowntimePath(draft.Id, "/lifecycle"), new DowntimeLifecycleCommand((await Now()).Version, action, OperationalDowntimeEndpoints.LifecycleReason, ShipOperationsLifecycle.ReviewActions.Contains(action) ? grant.Id : null));
        async Task Done(string action, string state) { using var r = await Act(action); Assert.Equal(HttpStatusCode.OK, r.StatusCode); Assert.Equal(state, (await Now()).Lifecycle!.State); }
        async Task<string[]> Allowed() => (await c.GetFromJsonAsync<DowntimeLifecycleViewDto>(DowntimePath(draft.Id, "/lifecycle"), Ct))!.AllowedActions;
        await Done("SUBMIT_FOR_REVIEW", "IN_REVIEW"); OpsSwitchActor(host.Services, reviewer); await Done("VERIFY", "VERIFIED");
        var voyage = (await Read<VoyageView>(c, $"{root}/{plan.VoyageId}")).Voyage; await Token(c); await Accepted(c, $"{root}/{voyage.Id}/state", new VoyageStateCommand(voyage.Version, "CANCEL", "FICTIONAL cancelled"));
        await AssertCode(await Act("CLOSE"), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable"); Assert.Equal("VERIFIED", (await Now()).Lifecycle!.State);

        // The recorder does not undo the verification of another person.
        OpsSwitchActor(host.Services, recorder); Assert.DoesNotContain("RETURN_FOR_CORRECTION", await Allowed()); await AssertCode(await Act("RETURN_FOR_CORRECTION"), HttpStatusCode.Forbidden, "separation_of_duties");
        OpsSwitchActor(host.Services, reviewer); Assert.Contains("RETURN_FOR_CORRECTION", await Allowed()); await Done("RETURN_FOR_CORRECTION", "OPEN");
        OpsSwitchActor(host.Services, recorder); using (var r = await DowntimeSend(c, draft with { ExpectedVersion = (await Now()).Version, Fields = new(CompleteDowntime) }, update: true)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        await Done("SUBMIT_FOR_REVIEW", "IN_REVIEW"); OpsSwitchActor(host.Services, reviewer); await Done("VERIFY", "VERIFIED"); await Done("CLOSE", "CLOSED");
    }
}
