using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UX-OPS-REMOVE without a database: which links hold an operational record, and that every one of them is a query the provider can run.
[Trait("Requirement", "UX-OPS-REMOVE")]
public sealed class RecordCancellationLinkContractTests
{
    [Fact]
    public void Every_link_family_is_one_query_in_the_database()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql("Host=localhost");
        using var db = new PoseidonDbContext(options.Options, Guid.NewGuid(), new("synthetic-links", "System", "synthetic-links"));
        foreach (var family in RecordCancellationLinks.Families)
        {
            var sql = family.Read(db, [Guid.NewGuid()], Guid.NewGuid().ToString("D")).ToQueryString();
            Assert.Contains("SELECT", sql, StringComparison.Ordinal); Assert.Contains("TenantId", sql, StringComparison.Ordinal); Assert.Contains("VesselId", sql, StringComparison.Ordinal);
        }
        // A record that is cancelled itself holds nothing: the families over cancellable records read the cancellations.
        Assert.All(RecordCancellationLinks.Families.Where(f => f.Name is "downtime-origin" or "downtime-field" or "engine-log-reference" or "engine-log-field" or "fuel-or-port-origin" or "noon-port"),
            f => Assert.Contains("RecordCancellations", f.Read(db, [Guid.NewGuid()], "x").ToQueryString(), StringComparison.Ordinal));
        Assert.Equal(RecordCancellationLinks.Families.Length, RecordCancellationLinks.Families.Select(f => (f.Name, f.Module)).Distinct().Count());
        Assert.All(RecordCancellationLinks.Families, f => Assert.Contains(f.Module, RecordCancellationPolicy.Modules));
    }

    // A reference field that can name a cancellable record has to be known here. A new field, or a new reader of such records, makes this fail until RecordCancellationLinks covers it.
    [Fact]
    public void Every_reference_field_to_a_cancellable_record_has_its_decision()
    {
        Dictionary<string, string[]> sources = new() { ["work-order"] = ["Engine.work_orders", "Downtime.linked_work_order", "Risk.work_order"], ["defect"] = ["Downtime.linked_defect", "Risk.defect", "LOAD_LINE.defect_ref"],
            ["downtime"] = ["Risk.operational_event"], ["port-call"] = ["Noon.from_port", "Noon.to_port"], ["weather-log"] = ["SafetyRecord.weather_log"] };
        sources["defect"] = [.. sources["defect"].Select(f => f.Replace("LOAD_LINE", ShipRecordPolicy.LoadLine, StringComparison.Ordinal))];
        var readers = typeof(IDailyReferenceReader).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(IDailyReferenceReader).IsAssignableFrom(t)).Select(t => (IDailyReferenceReader)RuntimeHelpers.GetUninitializedObject(t)).Where(r => r.Source != null).ToArray();
        var found = readers.Where(r => sources.ContainsKey(r.Source)).ToDictionary(r => r.Source, r => RecordReferences.Kinds.SelectMany(k => RecordReferences.Fields(k).Where(f => r.Supports(k, f)).Select(f => k + "." + f)).Order().ToArray());
        Assert.Equal(sources.OrderBy(s => s.Key).SelectMany(s => s.Value.Order().Select(f => s.Key + ":" + f)), found.OrderBy(s => s.Key).SelectMany(s => s.Value.Select(f => s.Key + ":" + f)));
        // The two readers of a company list (ports, suppliers) take their name from their constructor. The other readers name masters, people, voyages, evidence and safety records. A new one is looked at once: can it name a cancellable record?
        Assert.Equal(KnownSources.Order(), readers.Select(r => r.Source).Except(sources.Keys).Distinct().Order());
        // Nothing names a fuel entry or a watch handover.
        Assert.DoesNotContain(RecordCancellationLinks.Families, f => f.Module is RecordCancellationPolicy.Fuel or RecordCancellationPolicy.WatchHandover);
        // The closed link kinds of the two modules with a pin shape of their own.
        Assert.Equal(["TugJob", "WorkOrder", "Defect", "OperationalEvent", "Evidence"], RiskPolicy.LinkKinds); Assert.Equal(["WORK_ORDER", "DEFECT", "CERTIFICATE", "SURVEY_CHECKLIST"], DrydockPolicy.LinkKinds);
        Assert.Equal(["Defect", "WorkOrder", "Engine"], DowntimePolicy.OriginKinds); Assert.Equal(["WorkOrder", "Defect"], DailyEngineReferencePolicy.Kinds);
    }
    private static readonly string[] KnownSources = ["crew-assignment", "evidence", "voyage", "voyage-port-call", "equipment", "safety-event", "maintenance-job", "critical-spare", "crew-position", "competence-definition", "controlled-document", "requirement", "muster-list", "risk-assessment", "tug-job"];

    [Fact]
    public void The_ids_of_a_link_are_read_from_any_pin_shape()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        Assert.Equal([a, b], RecordCancellationLinks.Ids($$"""{"x":"work-order:{{a}}@3","y":[{"Id":"{{b}}"}]}"""));
        Assert.Empty(RecordCancellationLinks.Ids("[]"));
    }
}

// The refusal on the actual host and real PostgreSQL. AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    // Rows of modules that cannot be cancelled by this command are written as they are stored; records with their own API are made there.
    private static readonly string LinkHash = new('a', 64);
    private async Task<bool> OutOfUseLink(string link, string module, Guid id) { await using var db = Db(); if (!await StoreLink(db, link, module, id, live: false)) return false; await db.SaveChangesAsync(Ct); return true; }
    private async Task<bool> StoreLink(PoseidonDbContext db, string link, string module, Guid id, bool live)
    {
        Guid tenant = SeedVessel.TenantId, vessel = SeedVessel.Id, row = Guid.NewGuid(), person = Guid.NewGuid(); var now = DateTimeOffset.UtcNow; var work = module == "work-orders"; var today = DateOnly.FromDateTime(DateTime.UtcNow);
        switch (link) {
            case "postponement": { var plan = await db.MaintenancePlans.FirstAsync(p => p.VesselId == vessel, Ct);
                db.MaintenancePostponements.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, PlanId = plan.Id, PlanRevision = 1, AssetId = plan.AssetId, WorkOrderId = work ? id : null, DefectIdsJson = work ? "[]" : JsonSerializer.Serialize(new[] { id }),
                    OriginalDue = today, RequestedDeadline = today.AddDays(3), ExtensionDays = 3, Reason = "FICTIONAL reason", State = live ? "REQUESTED" : "REJECTED", RequestedBy = person, RequestedAt = now,
                    DecidedBy = live ? null : Guid.NewGuid(), DecidedAt = live ? null : now, DecisionReason = live ? null : "FICTIONAL refusal" }); return true; }
            case "purchase-requisition": db.PurchaseRequisitions.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, Number = Math.Abs(BitConverter.ToInt32(row.ToByteArray())) + 1L, Title = "FICTIONAL requisition", State = live ? "DRAFT" : "CANCELLED",
                    Origin = PurchasePolicy.FromWorkOrder, WorkOrderId = id, AuthorsJson = JsonSerializer.Serialize(new[] { person }), CreatedBy = person, SavedAt = now }); return true;
            case "stock-movement" when live: { Guid place = Guid.NewGuid(), part = Guid.NewGuid(); var code = "F" + row.ToString("N")[..10].ToUpperInvariant();
                db.StockLocations.Add(new() { TenantId = tenant, VesselId = vessel, Id = place, Code = code, Name = "FICTIONAL store" }); db.PartCatalogItems.Add(new() { TenantId = tenant, Id = part, Code = code, Name = "FICTIONAL part", Unit = "PCS" });
                // Only an issue names a work order, and only what was counted before can be issued.
                db.StockMovements.Add(new() { TenantId = tenant, VesselId = vessel, Id = Guid.NewGuid(), LocationId = place, ItemId = part, Sequence = 1, Kind = StockPolicy.Stocktake, Quantity = 1, BalanceAfter = 1, Unit = "PCS", GroupId = Guid.NewGuid(), OccurredAt = now, ActorId = person, RecordedAt = now });
                db.StockMovements.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, LocationId = place, ItemId = part, Sequence = 2, Kind = StockPolicy.Issue, Quantity = -1, BalanceAfter = 0, Unit = "PCS", GroupId = row, WorkOrderId = id, OccurredAt = now, ActorId = person, RecordedAt = now }); return true; }
            case "service-report" when live: db.ServiceReports.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, ReportNo = "FICTIONAL-" + row, WorkOrderId = work ? id : null, WorkOrderRevision = work ? 1 : null,
                    DefectLinksJson = work ? "[]" : $$"""[{"Id":"{{id}}","Revision":1}]""", Hash = LinkHash, CreatedBy = person, ActorId = person, SavedAt = now }); return true;
            case "risk-assessment" when live: db.RiskAssessments.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, AssessmentNo = "F-" + row, Hash = LinkHash, CreatedBy = person, ActorId = person, SavedAt = now,
                    LinksJson = JsonSerializer.Serialize(new[] { new RiskLinkPin(work ? "WorkOrder" : module == "defects" ? "Defect" : "OperationalEvent", id, 1) }, RiskCommands.Json) }); return true;
            case "drydock": db.DrydockPackages.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, State = live ? DrydockPolicy.Draft : DrydockPolicy.Cancelled, Hash = LinkHash, ActorId = person, SavedAt = now,
                    ContentJson = JsonSerializer.Serialize(new { items = new[] { new { links = new[] { new { kind = work ? "WORK_ORDER" : "DEFECT", targetId = id, pinnedRevision = 1 } } } } }) }); return true;
            case "load-line-record": { var state = live ? ShipRecordPolicy.Draft : ShipRecordPolicy.Withdrawn; var content = JsonSerializer.Serialize(new { fields = new { defect_ref = new { state = "Known", value = $"defect:{id:D}@1" } } });
                db.ShipRecords.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, Kind = ShipRecordPolicy.LoadLine, State = state, ContentJson = content, Hash = LinkHash, SavedAt = now });
                db.ShipRecordRevisions.Add(new() { TenantId = tenant, VesselId = vessel, RecordId = row, Revision = 1, State = state, Action = live ? ShipRecordPolicy.Save : ShipRecordPolicy.Withdraw, Reason = live ? null : "FICTIONAL reason", ContentJson = content, Hash = LinkHash, ActorId = person, SavedAt = now }); return true; }
            // A correction without the defect is being written while the verified version that names it stays in force; an accepted retraction ends both.
            case "load-line-record-in-force": { var state = live ? ShipRecordPolicy.Draft : ShipRecordPolicy.Retracted; const string head = """{"fields":{}}"""; var named = JsonSerializer.Serialize(new { fields = new { defect_ref = new { state = "Known", value = $"defect:{id:D}@1" } } });
                db.ShipRecords.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, Kind = ShipRecordPolicy.LoadLine, State = state, ContentJson = head, Hash = LinkHash, AcceptedRevision = 1, Revision = 2, OccurredAt = now, SavedAt = now });
                db.ShipRecordRevisions.Add(new() { TenantId = tenant, VesselId = vessel, RecordId = row, Revision = 1, State = ShipRecordPolicy.Verified, Action = ShipRecordPolicy.Verify, ContentJson = named, Hash = LinkHash, ActorId = Guid.NewGuid(), SavedAt = now });
                db.ShipRecordRevisions.Add(new() { TenantId = tenant, VesselId = vessel, RecordId = row, Revision = 2, State = state, Action = live ? ShipRecordPolicy.Correct : ShipRecordPolicy.AcceptRetraction, Reason = "FICTIONAL reason", ContentJson = head, Hash = LinkHash, ActorId = person, SavedAt = now }); return true; }
            case "tug-daily-log" when live: db.TugDailyLogs.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, LogDate = today, ContentJson = $$"""{"defectIds":["{{id}}"]}""", Hash = LinkHash, ActorId = person, SyncedAt = now, SavedAt = now }); return true;
            case "pilot-evidence" when live: db.PilotPrograms.Add(new() { TenantId = tenant, Id = row, Name = "FICTIONAL pilot", ShipVesselId = vessel, StartDate = today, TimeZone = "UTC", CatalogVersion = PilotProgramCatalog.Version, CreatedBy = person, CreatedAt = now });
                db.PilotChecklistLinks.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), ProgramId = row, Week = PilotProgramCatalog.W2, ItemCode = work ? "W2_WORK_ORDER" : "W2_DEFECT_SAFEGUARD", RecordType = work ? PilotProgramCatalog.WorkOrder : PilotProgramCatalog.Defect,
                    RecordId = id, RecordVesselId = vessel, ActorId = person, LinkedAt = now }); return true;
            case "departure-weather" when live: { var kind = SafetyRecordPolicy.Departure; var content = JsonSerializer.Serialize(new { departure = new { weatherLog = $"weather-log:{id:D}@1" } });
                db.SafetyRecords.Add(new() { TenantId = tenant, VesselId = vessel, Id = row, Kind = kind, State = SafetyRecordPolicy.Start(kind), ContentJson = content, Hash = LinkHash, CreatedBy = person, CreatedAt = now, SavedAt = now });
                db.SafetyRecordRevisions.Add(new() { TenantId = tenant, VesselId = vessel, RecordId = row, Revision = 1, State = SafetyRecordPolicy.Start(kind), ContentJson = content, Hash = LinkHash, ActorId = person, SavedAt = now }); return true; }
            default: return false;
        }
    }

    public static TheoryData<string, string> StoredLinks => new() {
        { "stock-movement", "work-orders" }, { "purchase-requisition", "work-orders" }, { "postponement", "work-orders" }, { "postponement", "defects" }, { "service-report", "work-orders" }, { "service-report", "defects" }, { "risk-assessment", "work-orders" }, { "risk-assessment", "defects" }, { "risk-assessment", "operational-downtime" },
        { "drydock", "work-orders" }, { "drydock", "defects" }, { "load-line-record", "defects" }, { "load-line-record-in-force", "defects" }, { "tug-daily-log", "defects" }, { "pilot-evidence", "work-orders" }, { "pilot-evidence", "defects" }, { "departure-weather", "noon-reports" }, { "departure-weather", "deck-daily-logs" } };

    [Theory]
    [MemberData(nameof(StoredLinks))]
    public async Task A_record_that_another_record_in_use_names_is_not_cancelled(string link, string module)
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (id, version, _) = await OpenRecord(client, module); await Token(client); var path = CancelPath(module, id);
        // A link from a record that is itself out of use holds nothing.
        if (await OutOfUseLink(link, module, id)) Assert.Null((await Read<RecordCancellationView>(client, path)).Refusal);
        await using (var db = Db()) { Assert.True(await StoreLink(db, link, module, id, live: true)); await db.SaveChangesAsync(Ct); }
        await Held(client, path, version);
    }
    private async Task Held(HttpClient client, string path, uint version)
    {
        var view = await Read<RecordCancellationView>(client, path); Assert.Equal((false, "record_in_use"), (view.CanCancel, view.Refusal));
        Assert.Contains("record_in_use", await Refused(client, path, new RecordCancellationCommand(version, "FICTIONAL reason"), HttpStatusCode.Conflict));
        await using var db = Db(); Assert.False(await db.RecordCancellations.AnyAsync(c => c.RecordId == view.RecordId, Ct));
    }

    // The linking record is cancellable itself: while it counts it holds the other one, and its cancellation lets it go.
    [Theory]
    [InlineData("work-orders", "origin")] [InlineData("defects", "origin")] [InlineData("engine-daily-logs", "origin")] [InlineData("work-orders", "field")] [InlineData("defects", "field")]
    public async Task A_downtime_holds_its_origin_and_its_links_until_it_is_cancelled(string module, string how)
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (id, version, _) = await OpenRecord(client, module); var path = CancelPath(module, id); DowntimeDraftCommand draft;
        if (how == "origin") draft = DowntimeDraft() with { Origin = (await client.GetFromJsonAsync<DowntimeOriginDto>(DowntimeOriginPath(module switch { "work-orders" => "WorkOrder", "defects" => "Defect", _ => "Engine" }, id), Ct))!.Pin };
        else draft = DowntimeDraft() with { Fields = new() { [module == "defects" ? "linked_defect" : "linked_work_order"] = new("Known", $"{(module == "defects" ? "defect" : "work-order")}:{id:D}@1") } };
        using var saved = await DowntimeSend(client, draft); Assert.Equal(HttpStatusCode.OK, saved.StatusCode); var downtime = (await saved.Content.ReadFromJsonAsync<DowntimeRecordDto>(Ct))!; await Token(client);
        await Held(client, path, version);
        await Accepted(client, CancelPath("operational-downtime", downtime.Id), new RecordCancellationCommand(downtime.Version, "FICTIONAL made twice")); await Accepted(client, path, new RecordCancellationCommand(version, "FICTIONAL made twice"));
    }

    [Theory]
    [InlineData("noon-reports", "Noon", "Port")] [InlineData("noon-reports", "Noon", "Fuel")] [InlineData("engine-daily-logs", "Engine", "Fuel")]
    public async Task A_log_that_a_fuel_or_port_record_was_started_from_stays(string module, string kind, string started)
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (id, version, _) = await OpenRecord(client, module); ShipOperationOriginPin pin;
        await using (var db = Db()) { var log = await db.DailyOperations.SingleAsync(d => d.Id == id, Ct); pin = new(kind, id, log.Revision, log.Version, log.Hash, log.SourceVersion); }
        using var saved = await ShipOpsSend(client, started, new ShipOpsDraftCommand(Guid.NewGuid(), 0, [], "INITIAL_AUTHORING") { Origin = pin }); Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var json = JsonDocument.Parse(await saved.Content.ReadAsStringAsync(Ct)); var (entry, entryVersion) = (json.RootElement.GetProperty("id").GetGuid(), json.RootElement.GetProperty("version").GetUInt32()); await Token(client);
        await Held(client, CancelPath(module, id), version);
        await Accepted(client, CancelPath(started == "Fuel" ? "fuel-bunker-logs" : "port-activity-sof", entry), new RecordCancellationCommand(entryVersion, "FICTIONAL made twice"));
        await Accepted(client, CancelPath(module, id), new RecordCancellationCommand(version, "FICTIONAL made twice"));
    }

    [Theory]
    [InlineData("port-activity-sof", "noon-reports", "from_port", "port-call")] [InlineData("work-orders", "engine-daily-logs", "work_orders", "work-order")]
    public async Task A_record_that_a_daily_log_names_stays_until_the_log_is_cancelled(string module, string log, string field, string source)
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (id, version, _) = await OpenRecord(client, module);
        using var saved = await DailySend(client, log, new DailyDraftCommand(Guid.NewGuid(), 0, new() { [field] = new("Known", $"{source}:{id:D}@1") }, "INITIAL_AUTHORING"), Guid.NewGuid().ToString("D"));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode); var row = (await saved.Content.ReadFromJsonAsync<DailyRecordDto>(Ct))!; await Token(client);
        await Held(client, CancelPath(module, id), version);
        await Accepted(client, CancelPath(log, row.Id), new RecordCancellationCommand(row.Version, "FICTIONAL made twice")); await Accepted(client, CancelPath(module, id), new RecordCancellationCommand(version, "FICTIONAL made twice"));
    }

    [Theory]
    [InlineData("work-orders", "WorkOrder")] [InlineData("defects", "Defect")]
    public async Task An_engine_log_reference_holds_the_record_until_it_is_taken_out(string module, string kind)
    {
        await using var host = Host(); using var client = Client(host); CancelActor(host.Services); await Token(client);
        var (id, version, _) = await OpenRecord(client, module); var log = await EngineDraft(client); DailyEngineReferencePin pin;
        await using (var db = Db()) pin = kind == "WorkOrder" ? await db.WorkOrders.Where(w => w.Id == id).Select(w => new DailyEngineReferencePin(kind, w.Id, w.Revision, w.Version, w.Hash, w.SourceVersion)).SingleAsync(Ct)
            : await db.Defects.Where(w => w.Id == id).Select(w => new DailyEngineReferencePin(kind, w.Id, w.Revision, w.Version, w.Hash, w.SourceVersion)).SingleAsync(Ct);
        async Task<DailyEngineReferencesDto> references() => (await client.GetFromJsonAsync<DailyEngineReferencesDto>(EngineRefPath(log.Id), Ct))!;
        async Task step(string operation) { var now = await references(); using var done = await EngineRefSend(client, log.Id, new DailyEngineReferenceCommand(log.Version, log.Revision, now.ReferenceVersion, operation, pin)); Assert.Equal(HttpStatusCode.OK, done.StatusCode); await Token(client); }
        await step("LINK"); await Held(client, CancelPath(module, id), version);
        await step("UNLINK"); await Accepted(client, CancelPath(module, id), new RecordCancellationCommand(version, "FICTIONAL made twice"));
    }

    [Fact]
    public async Task A_port_activity_in_a_survey_plan_stays()
    {
        await using var host = Host(); using var client = Client(host); CertificatePermissions(host.Services); await Token(client); var certificate = await CertificateForRenewal(client);
        CancelActor(host.Services); await Token(client); var (id, version, _) = await OpenRecord(client, "port-activity-sof"); await Token(client);
        await using (var db = Db()) {
            var list = new PreSurveyChecklist { TenantId = SeedVessel.TenantId, VesselId = SeedVessel.Id, Id = Guid.NewGuid(), CertificateId = certificate.Id }; db.PreSurveyChecklists.Add(list); await db.SaveChangesAsync(Ct);
            db.PreSurveyChecklistRevisions.Add(new() { TenantId = list.TenantId, VesselId = list.VesselId, ChecklistId = list.Id, CertificateId = certificate.Id, CertificateRevision = certificate.Revision, CertificateVersion = certificate.Version, Revision = 1, RecordVersion = list.Version,
                TemplateCode = "STARTER-ANNUAL", Hash = LinkHash, SourceVersion = "FICTIONAL", PortCallId = id, PortCallRevision = 1, ActorId = Guid.NewGuid(), SavedAt = DateTimeOffset.UtcNow }); await db.SaveChangesAsync(Ct);
        }
        await Held(client, CancelPath("port-activity-sof", id), version);
    }

    // A log that was sent into an approval run waits for that run. The run is stored as the module starts it, with the pins of a published definition.
    [Theory]
    [InlineData("deck-daily-logs", "DECK_LOG")] [InlineData("engine-daily-logs", "ENGINE_LOG")]
    public async Task A_log_in_an_open_approval_run_is_not_cancelled_until_the_run_has_ended(string module, string subject)
    {
        await using var host = Host(); using var client = Client(host); var stage = await PublishedRunStage(host, client);
        CancelActor(host.Services); await Token(client); var (id, version, _) = await OpenRecord(client, module); await Token(client); var path = CancelPath(module, id); var run = Guid.NewGuid();
        await using (var db = Db()) {
            var publication = await db.WorkflowPublications.SingleAsync(p => p.DefinitionId == stage.Published.Id && p.EndedAt == null, Ct); var settings = await db.WorkflowSettings.Where(s => s.Id == stage.Calendar.Id || s.Id == stage.Approvers.Id).ToDictionaryAsync(s => s.Id, s => s.ApprovedRevision!.Value, Ct);
            db.WorkflowInstances.Add(new() { TenantId = SeedVessel.TenantId, CompanyId = SeedVessel.CompanyId, Id = run, PublicationId = publication.Id, DefinitionId = publication.DefinitionId, DefinitionRevision = publication.DefinitionRevision, VersionNo = 1,
                CalendarId = stage.Calendar.Id, CalendarRevision = settings[stage.Calendar.Id], ApproversId = stage.Approvers.Id, ApproversRevision = settings[stage.Approvers.Id], SubjectType = subject, SubjectId = id, VesselId = SeedVessel.Id, Cycle = "1",
                StartedBy = stage.Operator, StartedAt = DateTimeOffset.UtcNow, SavedAt = DateTimeOffset.UtcNow }); await db.SaveChangesAsync(Ct);
        }
        var view = await Read<RecordCancellationView>(client, path); Assert.Equal((false, "record_in_review"), (view.CanCancel, view.Refusal)); var command = new RecordCancellationCommand(version, "FICTIONAL made twice");
        Assert.Contains("record_in_review", await Refused(client, path, command, HttpStatusCode.Conflict));
        await using (var db = Db()) {
            Assert.False(await db.RecordCancellations.AnyAsync(c => c.RecordId == id, Ct));
            var open = await db.WorkflowInstances.SingleAsync(i => i.Id == run, Ct); open.State = "CANCELLED"; open.EndedAt = open.SavedAt = DateTimeOffset.UtcNow; open.Revision++; await db.SaveChangesAsync(Ct);
        }
        await Accepted(client, path, command);
    }
}
