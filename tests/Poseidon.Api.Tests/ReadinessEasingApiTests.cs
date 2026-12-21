using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Safety decision of 16.12.2026: what one person makes less strict waits for a second person, whatever the record is. Every path that the third safety QA used alone is a step here;
// the same paths on the two decision gates are in ReadinessEndToEndApiTests. FICTIONAL content only.
public sealed partial class DirectoryWorkspaceTests
{
    private static string ChangePath(string kind, Guid vessel, Guid id) => $"readiness-changes/{vessel}/{kind}/{id}";
    private async Task<ReadinessChangesDto> Changes(HttpClient c, string kind, Guid vessel, Guid id) => (await c.GetFromJsonAsync<ReadinessChangesDto>("/api/v1/" + ChangePath(kind, vessel, id), Ct))!;
    // NP-01 QA4 finding 6: the second person is a person. An account the test made up gets an approved person link first, unless it has one (an ended link stays as it is);
    // ReadinessQa4ApiTests.An_account_without_a_person_link_cannot_confirm_an_easing tests the refusal with link: false.
    private async Task LinkCurrent(HttpClient c)
    {
        var actor = (await c.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!.ActorId;
        bool linked; await using (var db = Db()) linked = await db.HrPersonAccounts.AnyAsync(l => l.AccountId == actor && l.State == "Active" && l.ApprovedBy != null, Ct);
        if (!linked) await SamePerson(actor);
    }
    private async Task<HttpResponseMessage> ConfirmChange(HttpClient c, string kind, Guid vessel, Guid id, string reason = FullReason, bool link = true)
    {
        if (link) await LinkCurrent(c);
        return await Send(c, ChangePath(kind, vessel, id) + "/confirm", new ReadinessConfirmCommand((await Changes(c, kind, vessel, id)).Sequence, reason));
    }
    private async Task ConfirmedChange(HttpClient c, string kind, Guid vessel, Guid id)
    {
        await LinkCurrent(c);
        Assert.Equal((true, true, (string?)null), await Can(c, kind, vessel, id)); using var ok = await ConfirmChange(c, kind, vessel, id); Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync(Ct));
        Assert.Equal((false, false, (string?)null), await Can(c, kind, vessel, id)); await AssertCode(await ConfirmChange(c, kind, vessel, id), HttpStatusCode.Conflict, "invalid_state");
    }
    private async Task<(bool Waiting, bool Can, string? Blocked)> Can(HttpClient c, string kind, Guid vessel, Guid id) { var x = await Changes(c, kind, vessel, id); return (x.Waiting, x.CanConfirm, x.Blocked); }
    // Neither the program nor the database takes the word of the person who made the change.
    private async Task RefusedChange(HttpClient c, string kind, Guid vessel, Guid id, Func<Task>? author = null)
    {
        if (author != null) await author(); Assert.Equal((true, false, "separation_of_duties"), await Can(c, kind, vessel, id)); await AssertCode(await ConfirmChange(c, kind, vessel, id), HttpStatusCode.Forbidden, "separation_of_duties");
        await RefusedByDatabase(kind, vessel, id, (await Changes(c, kind, vessel, id)).Sequence, (await c.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!.ActorId);
    }
    private async Task RefusedByDatabase(string kind, Guid vessel, Guid id, long sequence, Guid actor)
    {
        await using var db = Db(); var e = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(
            $"INSERT INTO core.\"ReadinessConfirmations\" (\"TenantId\",\"Kind\",\"RecordId\",\"Sequence\",\"VesselId\",\"ActorId\",\"Reason\",\"RecordedAt\") VALUES ({db.TenantId},{kind},{id},{sequence},{vessel},{actor},'FICTIONAL',now())", Ct));
        Assert.Contains("cannot confirm the change", e.MessageText);
    }

    [Fact]
    [Trait("Requirement", "NP-01")]
    [Trait("Requirement", "NP-02")]
    public async Task Whatever_one_person_makes_less_strict_waits_for_a_second_person_and_never_for_a_second_account()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var c = Client(host); var services = host.Services; Guid author = Guid.NewGuid(), other = Guid.NewGuid(), second = Guid.NewGuid(), ship = SeedVessel.Id;
        await SamePerson(author, other); async Task As(Guid who) { Be(services, who); await Token(c); }
        // Held for the author, for the other account of the same person (an ended link counts) and in the database; a second person ends it with a reason.
        async Task Settled(string kind, Guid id, Func<Task<bool>> waits)
        {
            await As(author); Assert.True(await waits(), kind + " shows in the list that it waits"); await RefusedChange(c, kind, ship, id); await RefusedChange(c, kind, ship, id, () => As(other));
            await As(second); await AssertCode(await ConfirmChange(c, kind, ship, id, "short"), HttpStatusCode.UnprocessableEntity, "invalid_reason"); Assert.NotEmpty((await Changes(c, kind, ship, id)).Changes[^1].Facts);
            await ConfirmedChange(c, kind, ship, id); Assert.False(await waits(), kind + " no longer waits");
        }
        async Task<Asset> Equipment(Guid id) => (await c.GetFromJsonAsync<EquipmentSnapshot>("/api/v1/" + EquipmentUrl, Ct))!.Items.Single(a => a.Id == id);
        async Task Rated(Guid id, string criticality) { var a = await Equipment(id); await PmsOk<TechnicalSaved>(await Send(c, EquipmentUrl, NewEquipment(id, SeedVessel.Id) with { BaseVersion = a.Version, Code = a.Code, Criticality = criticality })); }
        async Task<MaintenanceRow> Plan(Guid id) => (await c.GetFromJsonAsync<MaintenancePage>("/api/v1/" + PlansUrl, Ct))!.Items.Single(p => p.Id == id);
        // A plan with a job and a role: without them it would be unclear for another reason.
        var job = new MaintenanceJobCommand(Guid.NewGuid(), "FICTIONAL-EASING", "FICTIONAL job"); Be(services, author, m => m with { Permissions = [.. m.Permissions, "directory.read", "maintenance.owner.eligible"] }); await Token(c);
        using (var named = await Send(c, $"maintenance-plan/{ship}/jobs", job)) Assert.True(named.IsSuccessStatusCode, await named.Content.ReadAsStringAsync(Ct));
        var role = Guid.Parse(services.GetRequiredService<FederationSettings>().Memberships[0].RoleReferences![0]);
        async Task<Guid> Planned(Guid? id, Guid asset, MaintenanceInputs inputs, DateTimeOffset? at = null)
        {
            var plan = id ?? Guid.NewGuid(); using var saved = await Send(c, PlansUrl, new MaintenanceCommand(plan, id == null ? null : (await Plan(plan)).Version, asset, job.Id, role, inputs, at ?? DateTimeOffset.UtcNow.AddMinutes(-1)));
            Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct)); return plan;
        }
        // What the readers say on a later day: the earlier state is judged then, not when it was edited.
        async Task<MaintenanceRow> Later(Guid id, int days) { await using var db = Db(); return (await MaintenanceCurrentReader.ReadOwned(ship, db, [role], services.GetRequiredService<MaintenanceObservationSettings>(), DateTimeOffset.UtcNow.AddDays(days), Ct, planId: id)).Single().Row; }

        // Equipment: a lower criticality, also from UNKNOWN. Up needs nobody.
        await As(author); var asset = await PmsAsset(c, "CRITICAL"); await Rated(asset, "STANDARD"); var plan = await Planned(null, asset, DoneDaysAgo(5, "NonCritical"));
        Assert.Equal("CRITICAL", (await Plan(plan)).AssetCriticality); Assert.Contains(new ReadinessWaitingRef(ReadinessEasingPolicy.Equipment, asset), (await Plan(plan)).Waiting!);
        await Settled(ReadinessEasingPolicy.Equipment, asset, async () => (await c.GetFromJsonAsync<EquipmentSnapshot>("/api/v1/" + EquipmentUrl, Ct))!.Waiting!.Contains(asset)); Assert.Equal("STANDARD", (await Plan(plan)).AssetCriticality);
        await As(author); await Rated(asset, "CRITICAL"); Assert.False((await Changes(c, ReadinessEasingPolicy.Equipment, ship, asset)).Waiting);

        // A plan that is not due yet: the date is moved, the interval is longer. Nothing changes today, and in 26 days it is due as it was planned.
        await Planned(plan, asset, DoneDaysAgo(1, "NonCritical", "90")); Assert.Equal("NotDue", (await Plan(plan)).Due.State); Assert.Equal(("Due", ReadinessEasingPolicy.Reason), ((await Later(plan, 26)).Due.State, (await Later(plan, 26)).Due.Reason));
        await Settled(ReadinessEasingPolicy.Plan, plan, async () => (await Plan(plan)).Waiting?.Contains(new(ReadinessEasingPolicy.Plan, plan)) == true); Assert.Equal("NotDue", (await Later(plan, 26)).Due.State);
        // Shorter or earlier asks for more; a note asks for nothing; the own edit put back is no change.
        await As(author); await Planned(plan, asset, DoneDaysAgo(3, "NonCritical", "60")); await Planned(plan, asset, DoneDaysAgo(3, "NonCritical", "60") with { ApplicableRequirement = "FICTIONAL note" }); Assert.Null((await Plan(plan)).Waiting);
        await Planned(plan, asset, DoneDaysAgo(3, "NonCritical", "600")); Assert.NotNull((await Plan(plan)).Waiting); await Planned(plan, asset, DoneDaysAgo(3, "NonCritical", "60")); Assert.Null((await Plan(plan)).Waiting);
        // A plan whose inputs say nothing that can be calculated is unclear, and one person does not call it not due.
        var unclear = await Planned(null, asset, new(TriggerType: "Calendar", TimeZone: "UTC", Provenance: "FICTIONAL", Criticality: "NonCritical")); await Planned(unclear, asset, DoneDaysAgo(1, "NonCritical")); Assert.Equal("ReviewRequired", (await Plan(unclear)).Due.State);
        await Settled(ReadinessEasingPolicy.Plan, unclear, async () => (await Plan(unclear)).Waiting != null);

        // A temperature in alarm: the next reading is normal, the plan becomes a calendar plan, the point gets a code with wider limits.
        await As(author); string code = "FICTIONAL-" + asset.ToString("N")[..6], wide = code + "-WIDE"; var settings = services.GetRequiredService<MaintenanceObservationSettings>();
        settings.MeasurementPolicies = [new(SeedVessel.TenantId, ship, code, "synthetic-threshold-v1", "FICTIONAL manual", 60, NormalMin: "200", NormalMax: "420", WarningMax: "450", AlarmMax: "500"), new(SeedVessel.TenantId, ship, wide, "synthetic-threshold-v1", "FICTIONAL manual", 60, NormalMin: "200", NormalMax: "600", WarningMax: "650", AlarmMax: "680")];
        var point = (await PmsOk<MeasurementPointOutcome>(await Send(c, PointsUrl, new MeasurementPointSaveCommand(Guid.NewGuid(), null, asset, code, "TEMPERATURE", "CEL", "MANUAL", 1, "-50", "700")))).Point;
        async Task Measured(string value, int minutes) => await PmsOk<MeasurementReadingOutcome>(await Send(c, $"{PointsUrl}/{point.Id}/readings", new MeasurementReadingCommand(Guid.NewGuid(), value, DateTimeOffset.UtcNow.AddMinutes(-minutes), "MANUAL")));
        async Task<MeasurementPointDto> Point() => (await c.GetFromJsonAsync<MeasurementPage>($"/api/v1/{PointsUrl}", Ct))!.Items.Single(p => p.Id == point.Id);
        var hot = new MaintenanceInputs(TriggerType: "Condition", TimeZone: "UTC", Provenance: "FICTIONAL", Criticality: "NonCritical", MeasurementPointId: point.Id, TriggerOn: "WARNING");
        await Measured("490.0", 9); var alarm = await Planned(null, asset, hot, DateTimeOffset.UtcNow.AddSeconds(-1)); Assert.Equal("Due", (await Plan(alarm)).Due.State); Assert.Null((await Plan(alarm)).Waiting);
        await Measured("300.0", 5); Assert.Equal(("Due", ReadinessEasingPolicy.Reason), ((await Plan(alarm)).Due.State, (await Plan(alarm)).Due.Reason)); Assert.Contains(new ReadinessWaitingRef(ReadinessEasingPolicy.Measurement, point.Id), (await Plan(alarm)).Waiting!);
        // The calendar plan that takes the place of the alarm plan inherits the alarm.
        await Planned(alarm, asset, DoneDaysAgo(1, "NonCritical")); Assert.Equal("Due", (await Plan(alarm)).Due.State); await As(second); await ConfirmedChange(c, ReadinessEasingPolicy.Plan, ship, alarm); Assert.Equal("NotDue", (await Plan(alarm)).Due.State);
        await As(author); await Planned(alarm, asset, hot, DateTimeOffset.UtcNow.AddSeconds(-1)); Assert.Equal("Due", (await Plan(alarm)).Due.State);
        await Settled(ReadinessEasingPolicy.Measurement, point.Id, async () => (await Point()).Waiting); Assert.Equal("NotDue", (await Plan(alarm)).Due.State);
        await As(author); await Measured("490.0", 2); var known = await Point(); await PmsOk<MeasurementPointOutcome>(await Send(c, PointsUrl, new MeasurementPointSaveCommand(point.Id, known.Version, asset, wide, "TEMPERATURE", "CEL", "MANUAL", 1, "-50", "700")));
        Assert.Equal("Due", (await Plan(alarm)).Due.State); await Settled(ReadinessEasingPolicy.Measurement, point.Id, async () => (await Point()).Waiting); Assert.NotEqual("Due", (await Plan(alarm)).Due.State);

        // A critical spare below its minimum: the minimum is lowered, it is called not critical, it is counted again and higher. A lower count needs nobody.
        await As(author); var low = await SpareCreate(c, "2", "6", "1"); async Task<CriticalSpareDto> Spare(Guid id) => (await c.GetFromJsonAsync<CriticalSpareDto>($"/api/v1/critical-spares/{id}{AtVessel}", Ct))!;
        async Task Spares(Func<CriticalSpareDto, CriticalSpareSaveCommand> edit) { var s = await Spare(low.Id); await RiskOk<CriticalSpareDto>(await Send(c, $"critical-spares/{s.Id}{AtVessel}", edit(s), update: true)); }
        CriticalSpareSaveCommand Edit(CriticalSpareDto s, CriticalSpareDefinition? d = null, string? count = null) => new(s.Id, s.Version, s.Revision, d ?? s.Definition, count == null ? s.Count : new(count, DateTimeOffset.UtcNow.AddSeconds(-1)));
        async Task<PmsCommandItem?> Gap(Guid id) => (await c.GetFromJsonAsync<PmsCommandCenterDto>($"/api/v1/pms/command-center?vesselId={ship}", Ct))!.Sections.Single(x => x.Key == "critical_spare_gaps").Items.SingleOrDefault(i => i.SourceId == id);
        await Spares(s => Edit(s, count: "0")); Assert.False((await Spare(low.Id)).Waiting); await Spares(s => Edit(s, count: "1")); Assert.Equal("CRITICAL", (await Gap(low.Id))!.Severity); await Settled(ReadinessEasingPolicy.Spare, low.Id, async () => (await Spare(low.Id)).Waiting);
        foreach (var ease in new Func<CriticalSpareDto, CriticalSpareSaveCommand>[] { s => Edit(s, s.Definition with { MinQuantity = "0" }), s => Edit(s, s.Definition with { Criticality = "NON_CRITICAL_DECLARED" }), s => Edit(s, count: "9") })
        { await As(author); await Spares(ease); var gap = await Gap(low.Id); Assert.Equal("CRITICAL", gap!.Severity); Assert.Contains(gap.Why, w => w.Code == ReadinessEasingPolicy.Why); }
        await Settled(ReadinessEasingPolicy.Spare, low.Id, async () => (await Spare(low.Id)).Waiting); Assert.Null(await Gap(low.Id));
        // With the stock ledger: linking to it, a stocktake and an adjustment upwards wait; an issue is taken off at once.
        await As(author); low = await SpareCreate(c, "2", "6", "1"); var (part, store) = await StockRoom(c); await RiskOk<SpareStockLinkDto>(await Send(c, $"stock/spare-links/{low.Id}{AtVessel}", new SpareStockLinkCommand(part)));
        await RiskOk<StockMovementDto>(await Move(c, "STOCKTAKE", store, part, "5", 0)); Assert.Equal("CRITICAL", (await Gap(low.Id))!.Severity); await Settled(ReadinessEasingPolicy.Spare, low.Id, async () => (await Spare(low.Id)).Waiting); Assert.Null(await Gap(low.Id));
        await As(author); await RiskOk<StockMovementDto>(await Move(c, "ISSUE", store, part, "4", 1)); Assert.Equal("CRITICAL", (await Gap(low.Id))!.Severity); await RiskOk<StockMovementDto>(await Move(c, "ADJUSTMENT", store, part, "8", 2, FullReason));
        Assert.Equal("CRITICAL", (await Gap(low.Id))!.Severity); await Settled(ReadinessEasingPolicy.Spare, low.Id, async () => (await Spare(low.Id)).Waiting); Assert.Null(await Gap(low.Id));

        // A crew requirement: optional instead of mandatory, narrowed to a vessel type, for a shorter time, retired.
        await As(author); Guid position; await using (var db = Db()) position = await db.CrewPositions.Where(p => p.VesselId == ship).Select(p => p.Id).FirstAsync(Ct); var demand = Guid.NewGuid();
        async Task<CrewCompetenceRequirementDto> Demand() => (await c.GetFromJsonAsync<CrewCompetenceMatrix>($"/api/v1/vessels/{ship}/crew/competence-matrix", Ct))!.Items.Single(r => r.Id == demand);
        async Task Asked(bool mandatory = true, string? type = null, DateOnly? until = null, string state = "ACTIVE", bool first = false) => await Accepted(c, $"vessels/{ship}/crew/competence-matrix", new CrewCompetenceRequirementCommand(demand, first ? null : (await Demand()).Version, position,
            CrewRequirementTypes.Competence, "FICTIONAL-" + demand.ToString("N")[..6], mandatory, null, type, null, null, null, state) { EffectiveTo = until });
        await Asked(first: true); Assert.False((await Demand()).Waiting);
        foreach (var ease in new Func<Task>[] { () => Asked(mandatory: false), () => Asked(type: "FICTIONAL-OTHER"), () => Asked(until: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1)), () => Asked(state: "RETIRED") })
        { await As(author); await ease(); Assert.True((await Demand()).Waiting); await Asked(); Assert.False((await Demand()).Waiting); }
        await Asked(state: "RETIRED"); await Settled(ReadinessEasingPolicy.Requirement, demand, async () => (await Demand()).Waiting);

        // A safety event: a lower severity than before, and a closure by the person who alone assessed it. Neither the writer nor the reporter confirms.
        var witness = Guid.NewGuid(); await As(witness); var happened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)))));
        happened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{happened.Id}/submit"), new SafetyEventSubmitCommand(happened.Version, happened.Hash)));
        async Task Triaged(string severity) { await As(author); happened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{happened.Id}/triage"), new SafetyEventTriageCommand(happened.Version, "TRIAGE", severity, "NO", "FICTIONAL triage for this test"))); }
        async Task<SafetyEventPageDto> Events() => (await c.GetFromJsonAsync<SafetyEventPageDto>("/api/v1/" + SafetyPath(), Ct))!; async Task<SafetyEventBlocker?> Blocker() => (await Events()).Blockers!.Items.SingleOrDefault(b => b.EventId == happened.Id);
        async Task<bool> Listed() => (await Events()).Items.Single(i => i.Id == happened.Id).Waiting;
        await Triaged("HIGH"); var high = (await Blocker())!.Reason; await Triaged("LOW"); Assert.Equal((high, true), ((await Blocker())!.Reason, (await Blocker())!.Waiting));
        await As(witness); Assert.Equal((true, false, "separation_of_duties"), await Can(c, ReadinessEasingPolicy.SafetyEvent, ship, happened.Id)); await Settled(ReadinessEasingPolicy.SafetyEvent, happened.Id, Listed); Assert.NotEqual(high, (await Blocker())?.Reason);
        await Triaged("HIGH"); happened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{happened.Id}/close"), new SafetyEventReasonCommand(happened.Version, "FICTIONAL closed for this test"))); Assert.Equal(("CLOSED", high), (happened.State, (await Blocker())!.Reason));
        await Settled(ReadinessEasingPolicy.SafetyEvent, happened.Id, Listed); Assert.Null(await Blocker());

        // The type of the vessel decides which requirements apply.
        VesselType[] types = [.. new[] { "A", "B" }.Select(x => new VesselType { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), Code = "FICTIONAL-" + x + demand.ToString("N")[..4].ToUpperInvariant(), Name = "FICTIONAL", Kind = SeedVessel.Kind })]; await using (var db = Db()) { db.VesselTypes.AddRange(types); await db.SaveChangesAsync(Ct); }
        async Task Typed(Guid? type) { Vessel v; await using (var db = Db()) v = await db.Vessels.AsNoTracking().SingleAsync(x => x.Id == ship, Ct); await Accepted(c, $"vessels/{ship}/classification", new VesselClassificationCommand(v.FleetGroupId, type, v.Version)); }
        await As(author); await Typed(types[0].Id); await Settled(ReadinessEasingPolicy.VesselType, ship, async () => (await Changes(c, ReadinessEasingPolicy.VesselType, ship, ship)).Waiting); await As(author); await Typed(types[1].Id); Assert.Equal((types[0].Code, types[1].Code), (await Changes(c, ReadinessEasingPolicy.VesselType, ship, ship)).Changes.Select(x => (x.Facts[0].Before, x.Facts[0].Now)).Single());

        // No dead end: a change whose writer is not known can be confirmed by anybody with the right, and the record of both never changes.
        await using (var db = Db()) { await ReadinessEasing.Note(db, ReadinessEasingPolicy.Equipment, ship, asset, new EquipmentBefore("CRITICAL"), null, DateTimeOffset.UtcNow, Ct); await db.Assets.Where(a => a.Id == asset).ExecuteUpdateAsync(x => x.SetProperty(a => a.Criticality, "STANDARD"), Ct); await db.SaveChangesAsync(Ct); }
        Assert.Equal("CRITICAL", (await Plan(plan)).AssetCriticality); await ConfirmedChange(c, ReadinessEasingPolicy.Equipment, ship, asset); Assert.Equal("STANDARD", (await Plan(plan)).AssetCriticality);
        await using var last = Db(); foreach (var delete in new FormattableString[] { $"DELETE FROM core.\"ReadinessChanges\"", $"DELETE FROM core.\"ReadinessConfirmations\"" }) Assert.Matches("append-only|immutable", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => last.Database.ExecuteSqlAsync(delete, Ct))).MessageText);
        // Another vessel, another tenant's record and a kind that does not exist.
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/" + ChangePath(ReadinessEasingPolicy.Equipment, Tug.Id, asset), Ct)).StatusCode); Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/" + ChangePath("ANYTHING", ship, asset), Ct)).StatusCode);
    }

    private static MaintenanceInputs DoneDaysAgo(int days, string criticality = "DeclaredCritical", string interval = "30") => new(TriggerType: "Calendar", IntervalValue: interval, IntervalUnit: "day",
        LastDoneDate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-days), TimeZone: "UTC", Provenance: "FICTIONAL work record", Criticality: criticality);

    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task Due_maintenance_ends_with_independently_verified_work_and_not_with_an_edit()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var client = Client(host); Guid planner = Guid.NewGuid(), engineer = Guid.NewGuid(), id = Guid.NewGuid();
        async Task As(Guid who, params string[] extra) { ExecutionActor(host.Services, who, "Human", ["maintenance.write", .. extra]); await Token(client); }
        async Task<MaintenanceRow> Row() => (await client.GetFromJsonAsync<MaintenancePage>("/api/v1/" + PlansUrl, Ct))!.Items.Single(p => p.Id == id);
        async Task Save(uint? version, MaintenanceInputs inputs) { using var saved = await Send(client, PlansUrl, new MaintenanceCommand(id, version, SeedVessel.Id, null, null, inputs, DateTimeOffset.UtcNow.AddMinutes(-1))); Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct)); }
        async Task<HttpResponseMessage> Confirm(string reason = "FICTIONAL looked at the equipment", long? sequence = null) { await LinkCurrent(client); return await Send(client, ChangePath(ReadinessEasingPolicy.Plan, SeedVessel.Id, id) + "/confirm", new ReadinessConfirmCommand(sequence ?? (await Changes(client, ReadinessEasingPolicy.Plan, SeedVessel.Id, id)).Sequence, reason)); }
        await As(planner); await Save(null, DoneDaysAgo(90)); Assert.Null((await Row()).Waiting);

        // The work order of the due plan: written, done and verified by three people. Until it is verified the edit changes nothing.
        var pin = (await client.GetFromJsonAsync<WorkOrderPlanContextDto>(WorkOrderPlanPath(id), Ct))!.Pin; using var created = await WorkOrderSend(client, WorkOrderDraft() with { Plan = pin }); Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct)); var order = (await created.Content.ReadFromJsonAsync<WorkOrderRecordDto>(Ct))!;
        await Save((await Row()).Version, DoneDaysAgo(1)); var waiting = await Row(); Assert.Equal(("Due", ReadinessEasingPolicy.Reason, new ReadinessWaitingRef(ReadinessEasingPolicy.Plan, id)), (waiting.Due.State, waiting.Due.Reason, Assert.Single(waiting.Waiting!)));
        // Writing plans is not the right to confirm, and a short reason is no reason.
        Assert.Equal((true, false, "permission_denied"), await Can(client, ReadinessEasingPolicy.Plan, SeedVessel.Id, id)); await AssertCode(await Confirm(), HttpStatusCode.Forbidden, "permission_denied"); await SamePerson(engineer); await As(engineer, "maintenance.postponement.decide"); Assert.Equal((true, true, (string?)null), await Can(client, ReadinessEasingPolicy.Plan, SeedVessel.Id, id)); await AssertCode(await Confirm("short"), (HttpStatusCode)422, "invalid_reason"); await AssertCode(await Confirm(sequence: 2), HttpStatusCode.Conflict, "version_conflict");
        await As(Guid.NewGuid(), "workorder.release"); var step = await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/transitions"), new WorkOrderExecutionTransitionCommand(order.Id, "RELEASE", 0, 0, order.Revision, order.Version, ["WORK_DONE"])));
        await As(engineer, "workorder.execute"); step = await ExecutionOk(await ExecutionTransition(client, step, "START")); step = await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, step.Version, step.Revision, new([], [], [], "FICTIONAL filter replaced", null)), update: true));
        step = await ExecutionOk(await ExecutionTransition(client, step, "SUBMIT", step.EvidenceHash)); Assert.NotNull((await Row()).Waiting);
        await As(Guid.NewGuid(), "workorder.verify"); Assert.Equal("VERIFIED", (await ExecutionOk(await ExecutionTransition(client, step, "VERIFY", step.EvidenceHash))).State);
        var done = await Row(); Assert.Null(done.Waiting); Assert.NotEqual("Due", done.Due.State);

        // Later the plan is due again and edited again: the old work says nothing about that. The confirmation is stored once and never changes.
        await As(planner); await Save(done.Version, DoneDaysAgo(60)); await Save((await Row()).Version, DoneDaysAgo(1)); waiting = await Row(); Assert.Equal(("Due", 2L), (waiting.Due.State, (await Changes(client, ReadinessEasingPolicy.Plan, SeedVessel.Id, id)).Sequence));
        await As(engineer, "maintenance.postponement.decide"); using (var ok = await Confirm()) { Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync(Ct)); Assert.False((await ok.Content.ReadFromJsonAsync<ReadinessChangesDto>(Ct))!.Waiting); } Assert.Null((await Row()).Waiting);
        await AssertCode(await Confirm(), HttpStatusCode.Conflict, "invalid_state");
        await using var db = Db(); var kept = await db.ReadinessConfirmations.SingleAsync(x => x.RecordId == id, Ct); Assert.Equal((ReadinessEasingPolicy.Plan, 2L, engineer), (kept.Kind, kept.Sequence, kept.ActorId));
    }
    // The crew, spare and safety paths of the third safety QA on the RELEASE gate, with complete facts around them.
    private async Task Eased(HttpClient c, Guid ship, Func<Task> first, Func<Task> second, Func<string, Func<Task>, Func<Task>?, Task> without)
    {
        Guid position; Vessel vessel; await using (var db = Db()) { position = await db.CrewPositions.Where(p => p.VesselId == ship).Select(p => p.Id).SingleAsync(Ct); vessel = await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == ship, Ct); }
        var type = new VesselType { TenantId = vessel.TenantId, Id = Guid.NewGuid(), Code = "FICTIONAL-TYPE-1", Name = "FICTIONAL", Kind = vessel.Kind }; var next = new VesselType { TenantId = vessel.TenantId, Id = Guid.NewGuid(), Code = "FICTIONAL-TYPE-2", Name = "FICTIONAL", Kind = vessel.Kind };
        await using (var db = Db()) { db.VesselTypes.AddRange(type, next); await db.SaveChangesAsync(Ct); }
        async Task Typed(Guid to) { uint version; await using (var db = Db()) version = await db.Vessels.Where(v => v.Id == ship).Select(v => v.Version).SingleAsync(Ct); await Accepted(c, $"vessels/{ship}/classification", new VesselClassificationCommand(vessel.FleetGroupId, to, version)); }
        var demand = Guid.NewGuid(); async Task Asked(bool mandatory, string? scope, string state)
        {
            await first(); uint? version; await using (var db = Db()) version = await db.CrewCompetenceRequirements.Where(r => r.Id == demand).Select(r => (uint?)r.Version).SingleOrDefaultAsync(Ct);
            await Accepted(c, $"vessels/{ship}/crew/competence-matrix", new CrewCompetenceRequirementCommand(demand, version, position, CrewRequirementTypes.Competence, "FICTIONAL-EXTRA", mandatory, null, scope, null, null, null, state));
        }
        // A competence that nobody on board has: optional, narrowed to another vessel type or retired, it stays required until the second person confirms.
        await without("CREW_MEMBER_", () => Asked(true, null, "ACTIVE"), null); await without("CREW_MEMBER_", () => Asked(false, null, "ACTIVE"), null); await without("CREW_MEMBER_", () => Asked(true, next.Code, "ACTIVE"), null);
        await without("CREW_MEMBER_", () => Asked(true, null, "RETIRED"), async () => { await RefusedChange(c, ReadinessEasingPolicy.Requirement, ship, demand, first); await second(); await ConfirmedChange(c, ReadinessEasingPolicy.Requirement, ship, demand); });
        // The same through the type of the vessel. The requirement names the type by its id: a free-text scope never switches a requirement off (NP-02 QA4).
        await first(); await Typed(type.Id); await second(); await ConfirmedChange(c, ReadinessEasingPolicy.VesselType, ship, ship); await without("CREW_MEMBER_", () => Asked(true, type.Id.ToString("D"), "ACTIVE"), null);
        await without("CREW_MEMBER_", async () => { await first(); await Typed(next.Id); }, async () => { await RefusedChange(c, ReadinessEasingPolicy.VesselType, ship, ship, first); await second(); await ConfirmedChange(c, ReadinessEasingPolicy.VesselType, ship, ship); });
        // A critical spare below its minimum, then with a lower minimum and a higher count.
        await first(); CriticalSpareDto spare = null!; async Task Spare(CriticalSpareDefinition d, string count) { await first(); spare = await RiskOk<CriticalSpareDto>(await Send(c, $"critical-spares/{spare.Id}?vesselId={ship}", new CriticalSpareSaveCommand(spare.Id, spare.Version, spare.Revision, d, new(count, DateTimeOffset.UtcNow.AddSeconds(-1))), update: true)); }
        await without("CRITICAL_SPARE_GAPS:", async () => { await first(); spare = await SpareCreate(c, "2", "6", "1"); }, null); await without("CRITICAL_SPARE_GAPS:", () => Spare(spare.Definition with { MinQuantity = "0" }, "1"), null);
        await without("CRITICAL_SPARE_GAPS:", () => Spare(spare.Definition, "9"), async () => { await RefusedChange(c, ReadinessEasingPolicy.Spare, ship, spare.Id, first); await second(); await ConfirmedChange(c, ReadinessEasingPolicy.Spare, ship, spare.Id); });
        // An event of high severity that the same person calls low. Its reporter is not the second person.
        await first(); var e = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(DateTimeOffset.UtcNow.AddHours(-2))))); e = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{e.Id}/submit"), new SafetyEventSubmitCommand(e.Version, e.Hash)));
        async Task Triaged(string severity) { await second(); e = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{e.Id}/triage"), new SafetyEventTriageCommand(e.Version, "TRIAGE", severity, "NO", "FICTIONAL triage for this test"))); }
        await without("", () => Triaged("HIGH"), null); await without("", () => Triaged("LOW"), null); await first(); await AssertCode(await ConfirmChange(c, ReadinessEasingPolicy.SafetyEvent, ship, e.Id), HttpStatusCode.Forbidden, "separation_of_duties");
    }
}
