using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UX-OPS-REMOVE without a database: the cancellation row passes the unchanged critical-write rule and its reason is never in the audit.
[Trait("Requirement", "UX-OPS-REMOVE")]
public sealed class RecordCancellationAuditContractTests
{
    [Fact]
    public void A_cancellation_proves_its_write_and_withholds_the_reason()
    {
        Guid tenant = Guid.NewGuid(), vessel = Guid.NewGuid(), record = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql(_ => { });
        using var db = new PoseidonDbContext(options.Options, tenant, new("synthetic-projection", "System", "synthetic-projection"));
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        foreach (var module in RecordCancellationPolicy.Modules)
        {
            var entry = db.Entry((object)new RecordCancellation { TenantId = tenant, VesselId = vessel, Module = module, RecordId = record, RecordRevision = 2, RecordVersion = 17, Reason = "FICTIONAL reason", ActorId = Guid.NewGuid() });
            entry.State = EntityState.Added;
            var reason = S1SecurityContract.Operations.Single(o => o.OperationId == "RecordCancellationCreate").ReasonCode!;
            var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [entry, null, new AuditCommandContext("RecordCancellationCreate", reason), true])!;
            T? get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
            var row = new AuditEvent { Id = Guid.NewGuid(), TenantId = tenant, ActorId = "synthetic", ActorType = "User", Action = "Added", EntityType = nameof(RecordCancellation), EntityId = "synthetic", CorrelationId = "synthetic-cancel-correlation",
                ResourceId = get<Guid?>("ResourceId"), VesselId = get<Guid?>("VesselId"), BeforeRevision = get<long?>("BeforeRevision"), AfterRevision = get<long?>("AfterRevision"), ChangeSummary = get<string>("Summary") };
            Assert.Equal((record, vessel), (row.ResourceId, row.VesselId)); Assert.DoesNotContain("FICTIONAL", row.ChangeSummary, StringComparison.Ordinal); Assert.Contains("CANCELLED", row.ChangeSummary, StringComparison.Ordinal);
            using var summary = JsonDocument.Parse(row.ChangeSummary!);
            Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal)), module);
            entry.State = EntityState.Detached;
        }
    }

    [Fact]
    public void Every_refusal_and_both_actions_are_security_codes()
    {
        Assert.All(RecordCancellationPolicy.Refusals, code => Assert.Contains(code, SecurityEventCodes.Results));
        Assert.Contains("RecordCancellationCommand", SecurityEventCodes.Actions); Assert.Contains("RecordCancellationRead", SecurityEventCodes.Actions);
    }
}

// The command on the actual host and real PostgreSQL. AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] CancelRights = ["equipment.read", "maintenance.read", "workorder.read", "workorder.write", "defect.read", "defect.write", "daily.noon.read", "daily.noon.write", "daily.deck.read", "daily.deck.write",
        "daily.engine.read", "daily.engine.write", "operations.fuel.read", "operations.fuel.write", "operations.port.read", "operations.port.write", "operations.downtime.read", "operations.downtime.write", "operations.watch.read", "operations.watch.prepare"];
    private void CancelActor(IServiceProvider services, string kind = "Human", params string[] without) {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actorId, ActorKind = kind, Permissions = [.. m.Permissions.Except(CancelRights), .. CancelRights.Except(without)] };
    }
    private string CancelPath(string module, Guid id, Guid? vessel = null) => $"{VesselPath(vessel ?? SeedVessel.Id)}/record-cancellations/{module}/{id}";
    // One open record of the family: its id, its version and a later edit of it.
    private async Task<(Guid Id, uint Version, Func<uint, Task<HttpStatusCode>> Edit)> OpenRecord(HttpClient client, string module)
    {
        async Task<(Guid, uint)> row(HttpResponseMessage response) { using (response) { Assert.Equal(HttpStatusCode.OK, response.StatusCode); using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)); return (json.RootElement.GetProperty("id").GetGuid(), json.RootElement.GetProperty("version").GetUInt32()); } }
        static async Task<HttpStatusCode> code(Task<HttpResponseMessage> sent) { using var response = await sent; return response.StatusCode; }
        switch (module) {
            case "work-orders": { var c = WorkOrderDraft() with { Fields = new() { ["description"] = new("Known", "FICTIONAL mistake") } }; var (id, v) = await row(await WorkOrderSend(client, c)); return (id, v, n => code(WorkOrderSend(client, c with { ExpectedVersion = n }, update: true))); }
            case "defects": { var c = DefectDraft() with { Fields = new() { ["criticality"] = new("Known", "Low") } }; var (id, v) = await row(await DefectSend(client, c)); return (id, v, n => code(DefectSend(client, c with { ExpectedVersion = n }, update: true))); }
            case "port-activity-sof" or "fuel-bunker-logs": { var kind = module == "port-activity-sof" ? "Port" : "Fuel"; var c = new ShipOpsDraftCommand(Guid.NewGuid(), 0, new() { [kind == "Port" ? "remarks" : "bdn_no"] = new("Known", "FICTIONAL cancel target") }, "INITIAL_AUTHORING"); var (id, v) = await row(await ShipOpsSend(client, kind, c));
                return (id, v, n => code(ShipOpsSend(client, kind, c with { ExpectedVersion = n, ReasonCode = "AUTHORING_CORRECTION" }, update: true))); }
            case "operational-downtime": { var c = DowntimeDraft(); var (id, v) = await row(await DowntimeSend(client, c)); return (id, v, n => code(DowntimeSend(client, c with { ExpectedVersion = n }, update: true))); }
            case "watch-handovers": { var c = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1))); var path = VesselPath(SeedVessel.Id) + "/watch-handovers"; var saved = await Accepted(client, path, c);
                return (saved.Id, saved.Version, n => code(Send(client, path, c with { ExpectedVersion = n }))); }
            default: { var c = new DailyDraftCommand(Guid.NewGuid(), 0, [], "INITIAL_AUTHORING"); var (id, v) = await row(await DailySend(client, module, c, Guid.NewGuid().ToString("D")));
                return (id, v, n => code(DailySend(client, module, c with { ExpectedVersion = n, ReasonCode = "AUTHORING_CORRECTION" }, Guid.NewGuid().ToString("D"), true))); }
        }
    }

    public static TheoryData<string> CancelModules => [.. RecordCancellationPolicy.Routes.Keys];

    [Theory]
    [MemberData(nameof(CancelModules))]
    public async Task An_open_record_is_cancelled_once_with_audit_and_keeps_its_content(string module)
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (id, version, edit) = await OpenRecord(client, module); await Token(client); var path = CancelPath(module, id);
        var view = await Read<RecordCancellationView>(client, path); Assert.True(view.CanCancel); Assert.Null(view.Refusal); Assert.Null(view.Cancellation);

        // Stale, without a reason, of another company, on another ship and under another family: nothing is written.
        Assert.Contains("version_conflict", await Refused(client, path, new RecordCancellationCommand(version + 1000, "FICTIONAL made twice"), HttpStatusCode.Conflict));
        foreach (var reason in new[] { "", "  ", "x", new string('x', 1001) }) await Refused(client, path, new RecordCancellationCommand(version, reason), HttpStatusCode.BadRequest);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id; var command = new RecordCancellationCommand(version, "FICTIONAL made twice");
        var sister = seed.Vessels.First(v => v.TenantId == SeedVessel.TenantId && v.Id != SeedVessel.Id).Id;
        foreach (var other in new[] { CancelPath(module, id, foreign), CancelPath(module, id, sister), CancelPath(module, Guid.NewGuid()) })
        {
            using var refused = await Send(client, other, command); Assert.True(refused.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);
            Assert.True((await client.GetAsync("/api/v1/" + other, Ct)).StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden);
        }
        await Refused(client, CancelPath("not-a-module", id), command, HttpStatusCode.Forbidden);
        await using (var db = Db()) Assert.False(await db.RecordCancellations.AnyAsync(c => c.RecordId == id, Ct));

        var key = Guid.NewGuid().ToString("D");
        using (var done = await Send(client, path, command, key)) { Assert.Equal(HttpStatusCode.OK, done.StatusCode); Assert.Equal(version, (await done.Content.ReadFromJsonAsync<CrewCommandOutcome>(Ct))!.Version); }
        using (var replay = await Send(client, path, command, key)) { Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.True((await replay.Content.ReadFromJsonAsync<CrewCommandOutcome>(Ct))!.Replayed); }
        Assert.Contains("record_cancelled", await Refused(client, path, command, HttpStatusCode.Conflict));

        // The record is still there and no later step changes it.
        view = await Read<RecordCancellationView>(client, path);
        Assert.False(view.CanCancel); Assert.Equal("record_cancelled", view.Refusal); Assert.Equal(("FICTIONAL made twice", true), (view.Cancellation!.Reason, view.Cancellation.ByCurrentActor));
        Assert.Equal(HttpStatusCode.Conflict, await edit(version));
        // The list of one ship is what the week strip and other modules read: there a cancelled record is no record. Its own grid shows it, marked.
        var list = module switch { "work-orders" => WorkOrderPath(), "defects" => DefectPath(), "operational-downtime" => DowntimePath(), "noon-reports" or "deck-daily-logs" or "engine-daily-logs" => DailyPath(module), _ => null };
        if (list != null) Assert.DoesNotContain(id.ToString("D"), await client.GetStringAsync(list, Ct));
        await using (var db = Db()) {
            var audit = await db.AuditEvents.Where(e => e.EntityType == nameof(RecordCancellation) && e.ResourceId == id).ToArrayAsync(Ct); var row = Assert.Single(audit);
            Assert.Equal(("Added", "WebCommand", (Guid?)SeedVessel.Id), (row.Action, row.Source, row.VesselId)); Assert.DoesNotContain("FICTIONAL", row.ChangeSummary ?? "", StringComparison.Ordinal);
            Assert.Equal(1, await db.CommandReceipts.CountAsync(r => r.Action == "RecordCancellation" && r.ResourceId == id, Ct));
            var kept = await db.RecordCancellations.SingleAsync(c => c.RecordId == id, Ct); kept.Reason = "changed"; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
        await using (var raw = Db()) await Assert.ThrowsAnyAsync<System.Data.Common.DbException>(() => raw.Database.ExecuteSqlAsync($"""UPDATE operations."RecordCancellations" SET "Reason"='changed' WHERE "RecordId"={id}""", Ct));
    }

    [Fact]
    public async Task Only_a_person_with_the_write_right_cancels_and_a_holding_record_stays()
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        // A critical defect keeps the vessel back: writing it down to low does not open the cancellation.
        var defect = DefectDraft() with { Fields = new() { ["criticality"] = new("Known", "Critical"), ["restriction"] = new("Known", "FICTIONAL no departure") } };
        var first = (await (await DefectSend(client, defect)).Content.ReadFromJsonAsync<DefectRecordDto>(Ct))!;
        var low = (await (await DefectSend(client, defect with { ExpectedVersion = first.Version, Fields = new() { ["criticality"] = new("Known", "Low") } }, update: true)).Content.ReadFromJsonAsync<DefectRecordDto>(Ct))!; await Token(client);
        Assert.Contains("defect_restricts_vessel", await Refused(client, CancelPath("defects", defect.Id), new RecordCancellationCommand(low.Version, "FICTIONAL reason"), HttpStatusCode.Conflict));
        // Recorded work stays.
        var work = WorkOrderDraft() with { Fields = new() { ["work_done"] = new("Known", "FICTIONAL work") } }; var order = (await (await WorkOrderSend(client, work)).Content.ReadFromJsonAsync<WorkOrderRecordDto>(Ct))!; await Token(client);
        Assert.Contains("work_already_recorded", await Refused(client, CancelPath("work-orders", work.Id), new RecordCancellationCommand(order.Version, "FICTIONAL reason"), HttpStatusCode.Conflict));
        // An offered handover waits for its second signature.
        var handover = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1))); var saved = await Accepted(client, VesselPath(SeedVessel.Id) + "/watch-handovers", handover);
        saved = await Accepted(client, $"{VesselPath(SeedVessel.Id)}/watch-handovers/{handover.Id}/state", new WatchHandoverStateCommand(saved.Version, "OFFER", null, false, null));
        Assert.Contains("record_signed", await Refused(client, CancelPath("watch-handovers", handover.Id), new RecordCancellationCommand(saved.Version, "FICTIONAL reason"), HttpStatusCode.Conflict));
        // The relieving officer sends it back: that decision stays with the record, also after the outgoing officer saved the text again.
        var settings = host.Services.GetRequiredService<FederationSettings>(); var mine = settings.Memberships[0]; var state = $"{VesselPath(SeedVessel.Id)}/watch-handovers/{handover.Id}";
        settings.Memberships[0] = mine with { ActorId = Guid.NewGuid(), Permissions = [.. mine.Permissions, "operations.watch.accept"] }; await Token(client);
        saved = await Accepted(client, state + "/state", new WatchHandoverStateCommand(saved.Version, "RETURN", "FICTIONAL wrong watch", false, null));
        settings.Memberships[0] = mine; await Token(client);
        Assert.Contains("record_reviewed", await Refused(client, CancelPath("watch-handovers", handover.Id), new RecordCancellationCommand(saved.Version, "FICTIONAL reason"), HttpStatusCode.Conflict));
        saved = await Accepted(client, VesselPath(SeedVessel.Id) + "/watch-handovers", handover with { ExpectedVersion = saved.Version });
        Assert.Contains("record_reviewed", await Refused(client, CancelPath("watch-handovers", handover.Id), new RecordCancellationCommand(saved.Version, "FICTIONAL reason"), HttpStatusCode.Conflict));
        var still = await Read<WatchHandoverView>(client, state); Assert.Equal(("DRAFT", false, true), (still.Handover.State, still.Handover.Cancelled, still.CanPrepare));

        var (id, version, _) = await OpenRecord(client, "noon-reports"); var command = new RecordCancellationCommand(version, "FICTIONAL reason");
        CancelActor(host.Services, "Human", "daily.noon.write"); await Token(client);
        Assert.False((await Read<RecordCancellationView>(client, CancelPath("noon-reports", id))).CanCancel); await Refused(client, CancelPath("noon-reports", id), command, HttpStatusCode.Forbidden);
        CancelActor(host.Services, "Integration"); await Token(client); await Refused(client, CancelPath("noon-reports", id), command, HttpStatusCode.Forbidden);
        await using var db = Db(); Assert.False(await db.RecordCancellations.AnyAsync(c => c.RecordId == id || c.RecordId == defect.Id || c.RecordId == work.Id || c.RecordId == handover.Id, Ct));
    }

    [Fact]
    public async Task Work_order_and_defect_fleet_rows_offer_only_what_the_record_allows()
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        var (order, orderVersion, _) = await OpenRecord(client, "work-orders"); var (defect, _, _) = await OpenRecord(client, "defects"); await Token(client);
        var row = Assert.Single((await Read<OperationFleetPage<WorkOrderFleetRow>>(client, "work-orders/fleet")).Items, r => r.Id == order);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, "DRAFT", true, true, false, "FICTIONAL mistake"), (row.VesselId, row.VesselCode, row.State, row.CanEdit, row.CanCancel, row.Cancelled, row.Description.Value));
        var low = Assert.Single((await Read<OperationFleetPage<DefectFleetRow>>(client, $"defects/fleet?vesselId={SeedVessel.Id}")).Items, r => r.Id == defect); Assert.Equal((null, "Low", true), (low.Stage, low.Criticality.Value, low.CanCancel));
        await Accepted(client, CancelPath("work-orders", order), new RecordCancellationCommand(orderVersion, "FICTIONAL made twice"));
        row = Assert.Single((await Read<OperationFleetPage<WorkOrderFleetRow>>(client, "work-orders/fleet")).Items, r => r.Id == order); Assert.Equal((true, false, false), (row.Cancelled, row.CanEdit, row.CanCancel));
        foreach (var path in new[] { "work-orders/fleet", "defects/fleet" }) {
            foreach (var unknown in new[] { foreign, Guid.NewGuid() }) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={unknown}", Ct)).StatusCode);
            foreach (var query in new[] { "vesselId=x", "vessel=" + SeedVessel.Id, "offset=0" }) Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}?{query}", Ct)).StatusCode);
            Assert.DoesNotContain((await Read<OperationFleetPage<FleetRowId>>(client, path)).Fleet, v => v.Id == foreign);
        }
        CancelActor(host.Services, "Human", "workorder.write", "defect.write"); await Token(client);
        row = Assert.Single((await Read<OperationFleetPage<WorkOrderFleetRow>>(client, "work-orders/fleet")).Items, r => r.Id == order); Assert.False(row.CanEdit || row.CanCancel);
        CancelActor(host.Services, "Human", "workorder.read", "defect.read"); await Token(client);
        foreach (var path in new[] { "work-orders/fleet", "defects/fleet" }) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
    }

    // UAT QA-001 (29.12.2026): a saved defect never reached the list, because one record of the same vessel whose pin no longer held
    // withheld every record of that vessel. Review fix: the record that holds is listed as it is; one whose linked source alone no longer
    // holds is listed marked, without steps; one whose own revision/hash does not hold is withheld. Both name DefectsWithheld.
    [Fact]
    [Trait("Requirement", "QA-001")]
    public async Task Defect_fleet_lists_the_saved_record_marks_a_lost_linked_source_and_withholds_a_record_that_does_not_hold()
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (mine, _, _) = await OpenRecord(client, "defects"); var (linked, _, _) = await OpenRecord(client, "defects"); var (stale, _, _) = await OpenRecord(client, "defects"); await Token(client);
        Assert.Single((await Read<OperationFleetPage<DefectFleetRow>>(client, "defects/fleet")).Items, r => r.Id == linked);
        // Test-only fault injection (guard triggers set aside for this transaction only): one defect pins an equipment revision the
        // reader cannot read, the other's head no longer matches its recorded revision.
        await using (var raw = Db()) {
            await using var tx = await raw.Database.BeginTransactionAsync(Ct);
            await raw.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica", Ct);
            var missingAsset = Guid.NewGuid(); var hash = new string('A', 64);
            await raw.Database.ExecuteSqlAsync($"""UPDATE technical."Defects" SET "AssetId"={missingAsset}, "AssetRevision"=1, "AssetVersion"=1, "AssetHash"={hash} WHERE "Id"={linked}""", Ct);
            // The UPDATE gives the head a new xmin (Defect.Version is the row version). Its current revision row is moved with it, so the
            // record itself still holds (head = revision) and only the pinned linked source is lost.
            await raw.Database.ExecuteSqlAsync($"""UPDATE technical."DefectRevisions" r SET "RecordVersion"=d.xmin::text::bigint, "AssetId"=d."AssetId", "AssetRevision"=d."AssetRevision", "AssetVersion"=d."AssetVersion", "AssetHash"=d."AssetHash" FROM technical."Defects" d WHERE d."Id"={linked} AND r."DefectId"=d."Id" AND r."Revision"=d."Revision" """, Ct);
            await raw.Database.ExecuteSqlAsync($"""UPDATE technical."Defects" SET "Hash"=repeat('0',64) WHERE "Id"={stale}""", Ct);
            await tx.CommitAsync(Ct);
        }
        foreach (var path in new[] { "defects/fleet", $"defects/fleet?vesselId={SeedVessel.Id}" }) {
            var page = await Read<OperationFleetPage<DefectFleetRow>>(client, path);
            var shown = Assert.Single(page.Items, r => r.Id == mine); Assert.Equal((false, true), (shown.LinkedSourceWithheld, shown.CanEdit));
            var marked = Assert.Single(page.Items, r => r.Id == linked); Assert.Equal((true, false, false), (marked.LinkedSourceWithheld, marked.CanEdit, marked.CanCancel));
            Assert.DoesNotContain(page.Items, r => r.Id == stale);
            Assert.Contains("DefectsWithheld", page.Coverage);
        }
        // A reader whose defect read right is gone gets no rows at all (the vessel check comes first).
        CancelActor(host.Services, "Human", "defect.read"); await Token(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/defects/fleet", Ct)).StatusCode);
    }

    // The state of the record row does not change, so departure readiness has to ask for the cancellation itself. What holds the ship stays; what is cancelled proves nothing.
    [Fact]
    [Trait("Requirement", "DEV-058")]
    public async Task Departure_readiness_keeps_its_holds_and_ignores_a_cancelled_defect_and_handover()
    {
        await using var host = DepartureHost(false); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var day = DateOnly.FromDateTime(DateTime.UtcNow); var url = $"departure-readiness?vessel={SeedVessel.Id}&from={Day(day)}&to={Day(day.AddDays(1))}";
        async Task<Guid> defect(string state, string? value) { var c = DefectDraft() with { Fields = new() { ["criticality"] = new(state, value), ["notes"] = new("Known", "FICTIONAL declared defect") } }; using var saved = await DefectSend(client, c); Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            var version = (await saved.Content.ReadFromJsonAsync<DefectRecordDto>(Ct))!.Version; await Token(client);
            await Refused(client, CancelPath("defects", c.Id), new RecordCancellationCommand(version, "FICTIONAL reason"), HttpStatusCode.Conflict); return c.Id; }
        // An unknown and a critical defect hold the ship and cannot be cancelled away.
        var unknown = await defect("Unknown", null); var critical = await defect("Known", "Critical");
        var before = await Read<DepartureReadinessView>(client, url);
        Assert.Equal(DepartureReadinessEngine.Unknown, Assert.Single(before.Why, w => w.SourceId == unknown).Result); Assert.Equal(DepartureReadinessEngine.Fail, Assert.Single(before.Why, w => w.SourceId == critical).Result);
        foreach (var module in new[] { "defects", "watch-handovers", "work-orders", "noon-reports" })
        {
            var (id, version, _) = await OpenRecord(client, module); await Token(client);
            await Accepted(client, CancelPath(module, id), new RecordCancellationCommand(version, "FICTIONAL made twice"));
            var after = await Read<DepartureReadinessView>(client, url);
            // The same holds for the same reasons in every category, and nothing in the assessment relies on the cancelled record.
            Assert.DoesNotContain(after.Why, w => w.SourceId == id); Assert.Equal(before.State, after.State);
            Assert.Equal(before.Why.Select(w => (w.Category, w.Result, w.Reason, w.SourceId)), after.Why.Select(w => (w.Category, w.Result, w.Reason, w.SourceId)));
            Assert.Equal(before.Categories.Select(c => (c.Category, c.Result)), after.Categories.Select(c => (c.Category, c.Result)));
        }
        Assert.Contains("defect_restricts_vessel", (await Read<RecordCancellationView>(client, CancelPath("defects", unknown))).Refusal);
    }

    [Fact]
    public async Task A_cancelled_watch_handover_leaves_the_dashboard_and_stays_on_its_own_page()
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (id, version, _) = await OpenRecord(client, "watch-handovers"); await Token(client); var dashboard = $"/api/v1/command-dashboards/watch-handover?vesselId={SeedVessel.Id}";
        Assert.Contains(id.ToString("D"), await client.GetStringAsync(dashboard, Ct));
        await Accepted(client, CancelPath("watch-handovers", id), new RecordCancellationCommand(version, "FICTIONAL made twice"));
        Assert.DoesNotContain(id.ToString("D"), await client.GetStringAsync(dashboard, Ct));
        Assert.True(Assert.Single((await Read<OperationFleetPage<WatchHandoverFleetRow>>(client, "watch-handovers")).Items, r => r.Id == id).Cancelled);
        // The list and the page of one vessel say it too, and the page offers no step although the reader keeps the rights.
        var own = await Read<WatchHandoverList>(client, VesselPath(SeedVessel.Id) + "/watch-handovers"); Assert.True(own.CanPrepare && own.CanSign); Assert.True(Assert.Single(own.Items, r => r.Id == id).Cancelled);
        var page = await Read<WatchHandoverView>(client, $"{VesselPath(SeedVessel.Id)}/watch-handovers/{id}"); Assert.True(page.Handover.Cancelled); Assert.False(page.CanPrepare || page.CanSign || page.CanAccept);
    }

    [Theory]
    [InlineData("fuel-bunker-logs", "ledger")]
    [InlineData("port-activity-sof", "timeline")]
    public async Task A_cancelled_entry_leaves_the_ledger_and_is_counted(string module, string view)
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client); var path = $"/api/v1/{module}/{view}?vesselId={SeedVessel.Id}";
        async Task<(int Cancelled, string Text)> ledger() { var text = await client.GetStringAsync(path, Ct); using var json = JsonDocument.Parse(text); return (json.RootElement.GetProperty("cancelled").GetInt32(), text); }
        var (id, version, _) = await OpenRecord(client, module); await Token(client); var before = await ledger(); Assert.Contains(id.ToString("D"), before.Text);
        await Accepted(client, CancelPath(module, id), new RecordCancellationCommand(version, "FICTIONAL made twice"));
        var after = await ledger(); Assert.DoesNotContain(id.ToString("D"), after.Text); Assert.Equal(before.Cancelled + 1, after.Cancelled);
    }

    [Fact]
    [Trait("Requirement", "DEV-097")]
    public async Task An_offline_draft_never_reaches_a_cancelled_log_and_says_so()
    {
        var clock = new DailyOfflineClock(); await using var host = DailyOfflineHost(clock); using var c = Client(host); DailyOfflinePermissions(host.Services); await Token(c);
        var (id, version, _) = await OpenRecord(c, "noon-reports"); var e = await EnrollDailyOffline(c, "Noon", id); await Token(c);
        await Accepted(c, CancelPath("noon-reports", id), new RecordCancellationCommand(version, "FICTIONAL made twice"));
        using (var late = await DeliverDaily(c, e, DailyCaptured(e, new("Known", "1.5")))) { Assert.Equal(HttpStatusCode.Conflict, late.StatusCode); Assert.Contains("record_cancelled", await late.Content.ReadAsStringAsync(Ct)); }
        await Token(c); using (var again = await Send(c, DailyOfflinePath("Noon", id), new { })) { Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); Assert.Contains("record_cancelled", await again.Content.ReadAsStringAsync(Ct)); }
        await using var db = Db(); Assert.Equal(1, (await db.DailyOperations.SingleAsync(r => r.Id == id, Ct)).Revision); Assert.False(await db.DailyOfflineOutcomes.AnyAsync(o => o.RecordId == id, Ct));
    }
}
