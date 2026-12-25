using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// QA NP-01/02: RELEASE by the Master and GO by the assigned Tug Master from start to end, on real PostgreSQL, by the ordinary commands and through the sources that the product
// registers. Nothing is replaced by a stub and no verified record is written straight into the database. FICTIONAL content, synthetic people and appointments only.
public sealed partial class DirectoryWorkspaceTests
{
    private const string FullReason = "FICTIONAL compared with the record on board";
    private WebApplicationFactory<Program> FullHost(string root, int port) => PersonFileHost(root, port).WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["CrewPositionPolicy:Positions:1:TenantId"] = Tug.TenantId.ToString(), ["CrewPositionPolicy:Positions:1:VesselId"] = Tug.Id.ToString(), ["CrewPositionPolicy:Positions:1:PositionId"] = Tug.Id.ToString(),
        ["CrewPositionPolicy:Positions:1:Code"] = "SYNTHETIC-UNVERIFIED", ["CrewPositionPolicy:Positions:1:Provenance"] = "SyntheticUnverified"
    })).ConfigureTestServices(s => s.AddSingleton(new CrewAssignmentPolicy
    { Version = "FICTIONAL-full-assignment-v1", TimeZone = "UTC", EffectiveStatuses = ["FICTIONAL-onboard"], PlannedStatuses = ["FICTIONAL-planned"], Provenances = ["UserDeclaredUnverified"], SuitabilityGate = CrewAssignmentPolicy.GateAdvisory })));

    // The signed-in person. Everybody else keeps the own account and appointments, because a verification counts only as long as the appointment of the verifier does.
    private static void Be(IServiceProvider services, Guid actor, Func<Membership, Membership>? change = null)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var list = settings.Memberships.ToList(); var me = list[0];
        if (me.ActorId != actor)
        {
            var at = list.FindIndex(1, m => m.ActorId == actor);
            var next = at > 0 ? list[at] : me with { ActorId = actor, HumanAuthorities = [], RegulatoryAuthorities = [], CrewAuthorities = [], CertificateAssertionAuthorities = [], DepartureAuthorities = [], TugOperationsAuthorities = [] };
            if (at > 0) list.RemoveAt(at);
            list[0] = next with { Subject = me.Subject }; if (list.All(m => m.ActorId != me.ActorId)) list.Add(me with { Subject = "fictional-retained-" + Guid.NewGuid().ToString("N") });
        }
        list[0] = list[0] with { ActorKind = "Human", SystemAdministrator = true }; if (change != null) list[0] = change(list[0]); settings.Memberships = [.. list];
    }

    // One person does not edit due maintenance away, on neither gate: several edits, an edit back, lower criticality, other equipment and a new plan all leave the due state in force until a second person confirms.
    private async Task EditedAway(HttpClient c, Guid vessel, Func<Task> author, Func<Task> second, Func<string, Func<Task>, Func<Task>?, Task> without, string due, string removed)
    {
        async Task<MaintenanceRow[]> Rows() => (await c.GetFromJsonAsync<MaintenancePage>($"/api/v1/maintenance-plans?vessel={vessel}", Ct))!.Items; Guid id; Guid elsewhere; MaintenancePlan first;
        await using (var db = Db()) { first = await db.MaintenancePlans.AsNoTracking().FirstAsync(x => x.VesselId == vessel, Ct); id = first.Id; elsewhere = await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel && a.Id != first.AssetId).Select(a => a.Id).FirstOrDefaultAsync(Ct); }
        async Task Save(MaintenanceInputs inputs, Guid? asset = null) { await author(); var row = (await Rows()).Single(r => r.Id == id); using var saved = await Send(c, $"maintenance-plans?vessel={vessel}", new MaintenanceCommand(id, row.Version, asset ?? first.AssetId, first.JobId, first.OwnerRoleId, inputs, DateTimeOffset.UtcNow.AddMinutes(-1))); Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct)); }
        async Task<HttpResponseMessage> Confirm() => await ConfirmChange(c, ReadinessEasingPolicy.Plan, vessel, id);
        async Task Refused()
        {
            await author(); Assert.Contains((await Rows()).Single(r => r.Id == id).Waiting!, w => w == new ReadinessWaitingRef(ReadinessEasingPolicy.Plan, id)); await RefusedChange(c, ReadinessEasingPolicy.Plan, vessel, id);
        }
        async Task Confirmed() { await second(); using var ok = await Confirm(); Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync(Ct)); }
        await without(due, () => Save(DoneDaysAgo(90)), null); await without(removed, () => Save(DoneDaysAgo(2)), null); await Refused(); await without(removed, () => Task.CompletedTask, Confirmed);
        // Due again: a longer interval, then a lower criticality, then other equipment, and a new plan beside it.
        await without(due, () => Save(DoneDaysAgo(90)), null); await without(removed, () => Save(DoneDaysAgo(90, interval: "300")), null); await without(removed, () => Save(DoneDaysAgo(90, "NonCritical")), null);
        if (elsewhere != default) await without(removed, () => Save(DoneDaysAgo(2, "NonCritical"), elsewhere), null);
        await without(removed, async () => { await author(); using var added = await Send(c, $"maintenance-plans?vessel={vessel}", new MaintenanceCommand(Guid.NewGuid(), null, first.AssetId, first.JobId, first.OwnerRoleId, DoneDaysAgo(2), DateTimeOffset.UtcNow.AddMinutes(-1))); Assert.True(added.IsSuccessStatusCode, await added.Content.ReadAsStringAsync(Ct)); }, null);
        // Edited back it is due by itself, and nobody confirms that; edited once more it waits again, for all the edits together.
        await without(due, () => Save(DoneDaysAgo(90)), null); await second(); await AssertCode(await Confirm(), HttpStatusCode.Conflict, "invalid_state"); await without(removed, () => Save(DoneDaysAgo(2)), null); await Refused(); await without(removed, () => Task.CompletedTask, Confirmed);
    }
    private static MaintenanceCommand FullPlan(MaintenancePlan plan, Guid owner, int daysAgo) => new(plan.Id, plan.Version, plan.AssetId, plan.JobId, owner, new(TriggerType: "Calendar", IntervalValue: "30", IntervalUnit: "day",
        LastDoneDate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-daysAgo), TimeZone: "UTC", Provenance: "FICTIONAL work record", Criticality: "DeclaredCritical"), DateTimeOffset.UtcNow.AddMinutes(-1));
    private sealed record FullCrew(Guid Assignment, Guid[] Credentials, Guid Ledger, ControlEvidenceDto Msmd, ControlEvidenceDto Control, EvaluationDto Baseline, RequirementPin Pin);

    // One person on board who meets every requirement of the position, a verified minimum manning document and a verified record of the hours of rest.
    private async Task<FullCrew> QualifiedCrew(HttpClient c, IServiceProvider services, Guid vessel, Guid author, Guid second, TugCalculationPolicy? calculation = null)
    {
        async Task As(Guid actor) { Be(services, actor); await Token(c); }
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var crew = $"vessels/{vessel}/crew";
        var (rule, _, baseline) = await AdmittedByCommands(c, services, qualification: q => CompliancePolicy(q) with { Control = q.Control! with { MaxAgeHours = 168 } }, tugCalculation: calculation, evaluationVessel: vessel);
        var settings = services.GetRequiredService<FederationSettings>(); CapacityRights(services); await Token(c);
        var pin = new RequirementPin(rule.Current.RequirementId!.Value, rule.Current.RequirementRevision!.Value, rule.Current.SourceId!.Value, rule.Current.SourceRevision!.Value, rule.Current.Id, rule.Current.Revision);
        var control = await CapacitySave(c, "controls", GraphCommand(content: new(Title: "FICTIONAL minimum manning control", OwnerId: settings.Memberships[0].ActorId, OwnerRole: ReviewRole, Frequency: "FICTIONAL frequency", EvidencePolicy: "FICTIONAL evidence policy",
            VerificationPolicy: "FICTIONAL independent review", Critical: true)) with { Requirements = [pin] }, vessel: vessel);
        Guid position; await using (var db = Db()) position = await db.CrewPositions.Where(p => p.VesselId == vessel).Select(p => p.Id).SingleAsync(Ct);
        var msmd = await OwningDocument(c, services, control, pin, baseline.Id, new(Msmd: new("FICTIONAL issued record", "FICTIONAL issuer", [new(position, 1, "FICTIONAL/msmd/role")])), vessel: vessel, validHours: 72);
        // The unfinished example drafts of the vessel: a person completes each one, and another person verifies it.
        (string Kind, Guid Id, uint Version)[] drafts; await using (var db = Db()) drafts = (await db.ControlEvidenceHeads.Where(x => x.VesselId == vessel && x.Id != msmd.Id && x.Id != control.Id && db.ControlEvidenceRevisions.Any(r => r.Kind == x.Kind && r.Id == x.Id && r.Revision == x.Revision && r.ReasonCode == "SYNTHETIC_INCOMPLETE_DRAFT"))
            .OrderBy(x => x.Kind).Select(x => new { x.Kind, x.Id, x.Version }).ToArrayAsync(Ct)).Select(x => (x.Kind, x.Id, x.Version)).ToArray();
        foreach (var draft in drafts)
        {
            CapacityRights(services); await Token(c); var now = DateTimeOffset.UtcNow; var owner = settings.Memberships[0].ActorId;
            if (draft.Kind == "Control") { await CapacitySave(c, $"controls/{draft.Id}", GraphCommand(draft.Version, new(Title: "FICTIONAL second control", OwnerId: owner, OwnerRole: ReviewRole, Frequency: "FICTIONAL frequency", EvidencePolicy: "FICTIONAL evidence policy", VerificationPolicy: "FICTIONAL independent review", Critical: true)) with { Requirements = [pin] }, true, vessel: vessel); continue; }
            var file = await TugCertificateFile(c, vessel); var current = (await c.GetFromJsonAsync<JsonElement>("/api/v1/" + GraphRoute($"controls/{control.Id}/versions", vessel), Ct)).GetProperty("items")[0].Deserialize<ControlEvidenceDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            var command = GraphCommand(draft.Version, new(Title: "FICTIONAL completed evidence", OwnerId: owner, OwnerRole: ReviewRole, Provenance: "Fictional software test only", ObservedAt: now.AddMinutes(-1), ValidFrom: now.AddMinutes(-1), ValidUntil: now.AddHours(72), FreshUntil: now.AddHours(72))) with
                { Requirements = [pin], Links = [new("Control", current.Id, current.Revision, current.Version)], File = new(file.Id, file.Revision!.Value, file.Checksum!) };
            using var saved = await Send(c, GraphRoute($"evidence/{draft.Id}", vessel), command, update: true); Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct)); var full = (await saved.Content.ReadFromJsonAsync<ControlEvidenceDto>(Ct))!;
            full = await CapacitySave(c, $"evidence/{draft.Id}/submit", command with { ExpectedVersion = full.Version, ReasonCode = "SUBMIT" }, vessel: vessel); await CapacityVerify(c, services, full, current, baseline.Id, vessel: vessel);
        }
        // The planned work of the vessel has a date that is not due.
        CapacityRights(services); Be(services, author, m => m with { Permissions = [.. m.Permissions, "directory.read", "maintenance.owner.eligible"] }); await Token(c); MaintenancePlan[] plans; await using (var db = Db()) plans = await db.MaintenancePlans.AsNoTracking().Where(x => x.VesselId == vessel).ToArrayAsync(Ct);
        foreach (var plan in plans) { using var planned = await Send(c, $"maintenance-plans?vessel={vessel}", FullPlan(plan, Guid.Parse(settings.Memberships[0].RoleReferences![0]), 2));
            Assert.True(planned.IsSuccessStatusCode, await planned.Content.ReadAsStringAsync(Ct)); }
        // The example plan said nothing that can be calculated: who completes it does not decide alone that nothing is due.
        foreach (var plan in plans) { await As(second); using var confirmed = await ConfirmChange(c, ReadinessEasingPolicy.Plan, vessel, plan.Id); Assert.True(confirmed.IsSuccessStatusCode, await confirmed.Content.ReadAsStringAsync(Ct)); }

        await As(author);
        CrewSaveCommand Person(DateOnly from, DateOnly to) => NewCrew() with { From = from, To = to, PositionId = position, PositionPolicyVersion = "synthetic-position-v1", DeclaredStatus = "FICTIONAL-onboard", AssignmentPolicyVersion = "FICTIONAL-full-assignment-v1", SourceObservedAt = DateTimeOffset.UtcNow.AddSeconds(-1) };
        // The seeded person has no dates: the crew office records that the assignment ended.
        CrewAssignment[] seeded; await using (var db = Db()) seeded = await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vessel).ToArrayAsync(Ct);
        foreach (var old in seeded) { using var ended = await Send(c, crew, Person(today.AddDays(-40), today.AddDays(-10)) with { Id = old.Id, PersonId = old.PersonId, BaseVersion = old.Version }); Assert.True(ended.IsSuccessStatusCode, await ended.Content.ReadAsStringAsync(Ct)); }
        var declaration = Person(today.AddDays(-9), today.AddDays(30)); using (var saved = await Send(c, crew, declaration)) Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
        // STCW-01: the documents are entered on the person the declaration created and are read by the assignment.
        Guid holder; await using (var db = Db()) holder = await db.CrewAssignments.AsNoTracking().Where(a => a.Id == declaration.Id).Select(a => a.PersonId).SingleAsync(Ct);

        foreach (var (type, reference) in new[] { (CrewRequirementTypes.Medical, "FICTIONAL-MEDICAL"), (CrewRequirementTypes.Competence, "FICTIONAL-TOWAGE"), (CrewRequirementTypes.Familiarization, "FICTIONAL-SHIP") })
            await Accepted(c, crew + "/competence-matrix", new CrewCompetenceRequirementCommand(Guid.NewGuid(), null, position, type, reference, true, null, null, null, null, null, "ACTIVE"));
        CrewCompetenceRequirement[] matrix; await using (var db = Db()) matrix = await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == vessel && r.PositionId == position && r.Status == "ACTIVE").ToArrayAsync(Ct);
        CrewAuthority Duty(string scope, string duty) => new(Guid.NewGuid(), vessel, scope, CrewSyntheticRole, duty, "FICTIONAL synthetic appointment", DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(3));
        CrewAuthority verifier = Duty("CredentialVerification", "Crewing"), assessor = Duty("CompetenceAssessment", "Assessor"); var credentials = new List<Guid>();
        Be(services, second, m => m with { CrewAuthorities = [verifier, assessor] });
        foreach (var r in matrix)
        {
            await As(author); var id = Guid.NewGuid();
            if (CrewRequirementTypes.CredentialBacked(r.RequirementType))
            {
                // STCW-01 (UAT 23.12): the document is the person's. One person declares it against a published catalog type and attaches the scanned copy;
                // another person, under the CredentialVerification appointment, verifies it, and the appointment is recorded with the decision (NP-02 rule).
                await As(author); var type = await HrJson(await HrSend(c, "hr/credential-types", CredentialTypeBody(null, r.Reference)));
                await As(second); await HrJson(await HrSend(c, $"hr/credential-types/{type.GetProperty("id").GetGuid()}/status",
                    new { expectedVersion = type.GetProperty("version").GetUInt32(), targetState = "Active", reason = "FICTIONAL content checked" }));
                await As(author); var row = await HrJson(await HrSend(c, $"hr/people/{holder}/credentials", CredentialBody(null, r.Reference, issue: today.AddYears(-1), expiry: today.AddYears(1))));
                id = row.GetProperty("id").GetGuid();
                await HrJson(await HrSend(c, $"hr/person-credentials/{id}/submit", new { expectedVersion = row.GetProperty("version").GetUInt32(), reason = (string?)null }));
                var stage = await HrJson(await HrSend(c, $"hr/person-credentials/{id}/files", new { mime = "image/png", length = Png.Length, checksum = Convert.ToHexString(SHA256.HashData(Png)) }));
                await HrJson(await HrPutFile(c, $"person-credentials/{id}/files/{stage.GetProperty("id").GetGuid()}/bytes", Png));
                await As(second); row = (await HrGet(c, $"hr/person-credentials/{id}")).GetProperty("credential");
                row = await HrJson(await HrSend(c, $"hr/person-credentials/{id}/verifications", new { expectedVersion = row.GetProperty("version").GetUInt32(), credentialRevision = row.GetProperty("revision").GetInt64(),
                    decision = "Verified", reasonCode = (string?)null, rationale = FullReason, evidenceFileId = row.GetProperty("evidenceFileId").GetGuid(), authorityId = verifier.Id }));
                Assert.Equal("Verified", row.GetProperty("state").GetString()); credentials.Add(id);
                await using (var db = Db()) Assert.Equal((verifier.Id, verifier.RoleId, verifier.VesselId), await db.PersonCredentialVerifications.AsNoTracking().Where(v => v.CredentialId == id)
                    .Select(v => new ValueTuple<Guid, Guid, Guid>(v.AuthorityId!.Value, v.AuthorityRoleId!.Value, v.AuthorityVesselId!.Value)).SingleAsync(Ct));
            }
            else
            {
                await Accepted(c, $"{crew}/{declaration.Id}/competence", new CrewCompetenceRecordCommand(id, null, r.Id, CrewCompetenceKinds.For(r.RequirementType), today.AddDays(-1), null, null));
                await As(second); await Accepted(c, $"{crew}/{declaration.Id}/competence/{id}/sign-off", new CrewCompetenceSignOffCommand(1, 0, assessor.Id, "CONFIRMED", FullReason));
            }
        }

        // A steady watch of six hours on and six hours off, until a moment ago: rest that is divided every day, judged by the method that the approved rule names.
        await As(author); var end = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60); var start = end.AddDays(-9);
        var hours = Enumerable.Range(0, 18).SelectMany(w => new DutySegment[] { new(start.AddHours(w * 12), start.AddHours(w * 12 + 6), CrewWorkRestPolicy.Work, "WATCH"), new(start.AddHours(w * 12 + 6), start.AddHours(w * 12 + 12), CrewWorkRestPolicy.Rest) }).ToArray();
        var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, declaration.Id, start, end, hours, "FICTIONAL-SHEET"); var kept = await Accepted(c, crew + "/work-rest/ledgers", ledger);
        kept = await Accepted(c, $"{crew}/work-rest/ledgers/{ledger.Id}/state", new CrewPlanningStateCommand(kept.Version, "SUBMIT", null)); await As(second);
        await Accepted(c, $"{crew}/work-rest/ledgers/{ledger.Id}/state", new CrewPlanningStateCommand(kept.Version, "VERIFY", null));
        return new(declaration.Id, [.. credentials], ledger.Id, msmd, control, baseline, pin);
    }

    // The rules the company approves itself; author and approver are two other people.
    private static CompanyRuleContent FullIntervals => CompanyRuleContent.Empty with { Title = "FICTIONAL intervals", Basis = "FICTIONAL basis", Items = [.. SafetyRecordPolicy.Scenarios.Select(s => new RuleItem(s.Replace('_', '-'), "FICTIONAL " + s, s, null, null, IntervalDays: 30))] };
    private static CompanyRuleContent FullCertificates => CompanyRuleContent.Empty with { Title = "FICTIONAL list", Basis = "FICTIONAL basis", Items = [new("FIC-SAFETY", "FICTIONAL assertion fixture", CompanyRulePolicy.AllVessels, null, null)] };
    private async Task EndRule(HttpClient c, IServiceProvider services, string kind)
    {
        CompanyRule row; await using (var db = Db()) row = await db.CompanyRules.AsNoTracking().SingleAsync(r => r.Kind == kind && r.State == "APPROVED", Ct);
        Be(services, Guid.NewGuid()); await Token(c); await RiskOk<CompanyRuleDto>(await Send(c, $"company-rules/{row.Id}/decision", new CompanyRuleDecisionCommand(row.Version, row.Hash, "WITHDRAW", OpenWhy)));
    }
    private async Task FullRules(HttpClient c, IServiceProvider services)
    {
        await OpenRule(c, services, CompanyRulePolicy.CrewRest); await OpenRule(c, services, CompanyRulePolicy.TugWeather);
        await OpenRule(c, services, CompanyRulePolicy.Drills, FullIntervals); await OpenRule(c, services, CompanyRulePolicy.Certificates, FullCertificates);
        async Task As(Guid actor) { Be(services, actor); await Token(c); }
        await As(Guid.NewGuid()); var draft = await RiskOk<TenantDefinitionDto>(await Send(c, "tenant-definitions", new TenantDefinitionCommand(Guid.NewGuid(), TenantDefinitionPolicy.SeverityPolicy, SafetyEventSeverityPolicy.Code, null, new("FICTIONAL policy", [], [],
            [new("LOW", SafetyEventSeverityPolicy.NotBlocking), new("MEDIUM", SafetyEventSeverityPolicy.Review), new("HIGH", SafetyEventSeverityPolicy.Blocking), new("CRITICAL", SafetyEventSeverityPolicy.Blocking)]))));
        await As(Guid.NewGuid()); await RiskOk<TenantDefinitionDto>(await Send(c, $"tenant-definitions/{draft.Id}/decision", new TenantDefinitionDecisionCommand(draft.Version, draft.Hash, "PUBLISH", ConfigWhy, null)));
    }
    // An approved muster list and a reviewed drill with tested equipment for every emergency.
    private async Task<Dictionary<string, (SafetyRecordDto List, SafetyRecordDto Drill)>> FullEmergency(HttpClient c, IServiceProvider services, Guid assignment, Guid author, Guid second, params string[] scenarios)
    {
        async Task As(Guid actor) { Be(services, actor); await Token(c); }
        var ship = SeedVessel.Id; var today = DateOnly.FromDateTime(DateTime.UtcNow); var held = DateTimeOffset.UtcNow.AddDays(-1); var found = new Dictionary<string, (SafetyRecordDto, SafetyRecordDto)>();
        foreach (var scenario in scenarios.Length > 0 ? scenarios : SafetyRecordPolicy.Scenarios)
        {
            await As(author); var person = (await Choices(c, RecordReferences.SafetyRecord, "crew_member")).Items.Single(i => i.Id == assignment).Token; var gear = (await Choices(c, RecordReferences.SafetyRecord, "equipment")).Items[0].Token;
            var list = await RecordCreate(c, ship, SafetyRecordPolicy.Muster, new(Muster: new(scenario, today, "FICTIONAL SMS 4", [new("A", "FICTIONAL aft deck", 20)], [new("D1", "FICTIONAL team", person, [], "A", true, null)], [new("DPA", "FICTIONAL channel 1")], [], "FICTIONAL channel 16", [], null)));
            list = await RecordStep(c, list, "SUBMIT"); await As(second); list = await RecordStep(c, list, "APPROVE", RecordReason); await As(author);
            var pin = (await Choices(c, RecordReferences.SafetyRecord, "muster_list")).Items.Single(i => i.Id == list.Id).Token;
            var drill = await RecordCreate(c, ship, SafetyRecordPolicy.Drill, new(Drill: new(scenario, held.AddHours(-2), held, "FICTIONAL SMS 4", pin, null, person, "FICTIONAL objective", [new(person, "FICTIONAL duty", "UNKNOWN", "NOT_OBSERVED", null)], [], null, null, null, null, [], null, null, [], null)));
            drill = await RecordStep(c, drill, "EXECUTE"); drill = await RecordSave(c, drill, new(Drill: drill.Content.Drill! with { People = [new(person, "FICTIONAL duty", "PRESENT", "SATISFACTORY", null)], Equipment = [new(gear, "PASS", null)], StartedAt = held.AddHours(-1), EndedAt = held, Outcome = "COMPLETED", Result = "MET", FindingsComplete = true, Learning = "FICTIONAL lesson" }));
            drill = await RecordStep(c, drill, "SUBMIT"); await As(second); found[scenario] = (list, await RecordStep(c, drill, "ACCEPT", RecordReason));
        }
        return found;
    }

    // Another person assesses the declaration as it is now.
    private async Task Judged(HttpClient c, Func<Task> other, DefectRecordDto defect, Guid vessel, string criticality = "Low")
    {
        await other(); var current = await c.GetFromJsonAsync<DefectLifecycleDto>("/api/v1/" + Lifecycle(defect.Id, "", vessel), Ct); var revision = current!.Revision;
        if (revision == 0) revision = (await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/start", vessel), new DefectLifecycleCommand(0, DefectRevision: defect.Revision)))).Revision;
        await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/assess", vessel), new DefectLifecycleCommand(revision, criticality, Text: "FICTIONAL looked at the place on board")));
    }

    // A dated vessel certificate with its scanned document, declared as available.
    private async Task<CertificateDto> FullCertificate(HttpClient c)
    {
        var stage = await StagePng(c); using var uploaded = await PutPng(c, stage.Id); Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode); var file = (await uploaded.Content.ReadFromJsonAsync<FileDto>(Ct))!;
        var content = new VesselCertificateContent(new(new(Issuer: "FICTIONAL declared issuer", IssueDate: new(2020, 1, 1), ExpiryDate: new(2090, 1, 1)), DocumentReference: file.Id), DocumentName: "FICTIONAL assertion fixture", Availability: "Available", Document: new(file.Id, file.Revision!.Value, file.Checksum!));
        using var saved = await Send(c, CertificatePath(), new CertificateSaveCommand(Guid.NewGuid(), 0, content, "INITIAL_AUTHORING")); Assert.Equal(HttpStatusCode.OK, saved.StatusCode); return (await saved.Content.ReadFromJsonAsync<CertificateDto>(Ct))!;
    }

    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task The_Master_gives_RELEASE_with_complete_facts_and_never_with_one_of_them_missing()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-full-release-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var scanner = new ScanPeer("stream: OK\0", repeat: true); await using var host = FullHost(root, scanner.Port); using var c = Client(host); await Token(c);
            var ship = DepartureShip.Id; Guid author = Guid.NewGuid(), second = Guid.NewGuid(), master = Guid.NewGuid(); var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var crew = await QualifiedCrew(c, host.Services, ship, author, second);
            await FullRules(c, host.Services); var drills = await FullEmergency(c, host.Services, crew.Assignment, author, second);
            Be(host.Services, author); await Token(c); var certificate = await FullCertificate(c); Be(host.Services, second, m => m with { Permissions = [.. m.Permissions, "directory.read", "directory.write", "certificate.read", "certificate.write"] }); var assertion = AssertionAppointment(host.Services, certificate.Id); await Token(c);
            using (var verified = await Send(c, AssertionPath(certificate.Id), new CertificateAssertionCommand(certificate.Version, certificate.Revision, 0, assertion.Id, "Verified", FullReason))) Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
            async Task As(Guid actor) { Be(host.Services, actor); await Token(c); }
            Be(host.Services, master, m => m with { DepartureAuthorities = [new(DepartureMasterGrant, ship, Guid.Parse(m.RoleReferences![0]), "Master", "FICTIONAL appointment", DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(1))] }); await Token(c);
            var settings = host.Services.GetRequiredService<FederationSettings>();
            async Task<DepartureReadinessView> View() => (await c.GetFromJsonAsync<DepartureReadinessView>($"/api/v1/departure-readiness?vessel={ship}&from={Day(today)}&to={Day(today)}", Ct))!;
            async Task<HttpResponseMessage> Release(DepartureReadinessView v) => await Send(c, $"departure-signoff?vessel={ship}", new DepartureSignoffCommand(today, today, v.AssessmentHash, v.Sequence, "RELEASE", FullReason, DepartureMasterGrant));
            static string Open(DepartureReadinessView v) => v.State + "\n" + string.Join("\n", v.Why.Select(w => $"{w.Category} {w.Result} {w.Reason} {w.SourceKind} {w.SourceId}"));
            async Task Ready() { await As(master); var v = await View(); Assert.True(v.State == DepartureReadinessEngine.Ready, Open(v)); Assert.Contains("RELEASE", v.AllowedDecisions); }
            // Complete facts: every category passes from its registered source, and the Master gives RELEASE.
            await Ready(); var view = await View(); Assert.All(view.Categories, x => Assert.Equal(DepartureReadinessEngine.Pass, x.Result));
            var given = await RiskOk<DepartureDecisionDto>(await Release(view)); Assert.Equal(("RELEASE", "Master", "CURRENT"), (given.Decision, given.Duty, given.Validity));
            // The same facts and the same right, but no appointment as Master.
            await As(author); Assert.Equal(HttpStatusCode.Forbidden, (await Release(await View())).StatusCode);

            string? keptRest = null;
            async Task Without(string reason, Func<Task> remove, Func<Task>? restore = null, string? crewReason = null)
            {
                async Task<string> People() => await c.GetStringAsync($"/api/v1/vessels/{ship}/crew/eligibility?from={Day(today)}&to={Day(today)}", Ct);
                if (crewReason != null) Assert.DoesNotContain(crewReason, await People());
                await remove(); await As(master); var v = await View(); Assert.True(v.Why.Any(w => w.Reason.StartsWith(reason, StringComparison.Ordinal)), reason + " expected:\n" + Open(v)); Assert.NotEqual(DepartureReadinessEngine.Ready, v.State); Assert.DoesNotContain("RELEASE", v.AllowedDecisions);
                if (crewReason != null) Assert.Contains(crewReason, await People());
                await AssertCode(await Release(v), (HttpStatusCode)422, "departure_release_not_permitted"); if (restore == null) return; await restore(); await Ready();
            }
            // An appointment that ends takes its verification with it.
            async Task Lapsed(string reason, Func<Membership, Membership> without, string? crewReason = null)
            {
                var kept = settings.Memberships; await Without(reason, () => { settings.Memberships = [.. settings.Memberships.Select(without)]; return Task.CompletedTask; }, () => { settings.Memberships = kept; return Task.CompletedTask; }, crewReason);
            }
            await Lapsed("CREW_MEMBER_", m => m with { CrewAuthorities = [.. m.CrewAuthorities.Where(a => a.Scope != "CredentialVerification")] }, "CREDENTIAL_VERIFICATION_NOT_CURRENT");
            await Lapsed("CREW_MEMBER_", m => m with { CrewAuthorities = [.. m.CrewAuthorities.Where(a => a.Scope != "CompetenceAssessment")] }, "HUMAN_SIGN_OFF_NOT_CURRENT");
            await Lapsed("SAFE_MANNING:MSMD_", m => m with { HumanAuthorities = [.. m.HumanAuthorities.Where(a => a.EvidenceId != crew.Msmd.Id)] });
            await Lapsed("CERTIFICATE_HUMAN_VERIFICATION_MISSING", m => m with { CertificateAssertionAuthorities = [] });
            // A certificate that this reader may not open is named as withheld: it may be expired or revoked.
            var full = settings.Memberships; Be(host.Services, master); settings.Memberships[0] = settings.Memberships[0] with { SystemAdministrator = false, Permissions = ["directory.read", "directory.write", .. SailingRights] }; await Token(c);
            Assert.Contains("CERTIFICATE_WITHHELD_FROM_READER", (await View()).Categories.Single(x => x.Category == "statutory").Reasons); settings.Memberships = full; await Ready();
            // Each company rule.
            await Without("CREW_MEMBER_", () => EndRule(c, host.Services, CompanyRulePolicy.CrewRest), () => OpenRule(c, host.Services, CompanyRulePolicy.CrewRest), "WORK_REST_");
            // A rest rule that was approved before the counting method existed: the rule is there, nobody is judged, and the reason says what is missing.
            async Task OldRule(bool whole, params string[] without)
            {
                await using var db = Db(); var current = await db.CompanyRules.Where(r => r.Kind == CompanyRulePolicy.CrewRest && r.State == "APPROVED").OrderByDescending(r => r.SavedAt).FirstAsync(Ct);
                var content = JsonSerializer.Deserialize<CompanyRuleContent>(current.ContentJson, JsonSerializerOptions.Web)!; keptRest ??= current.ContentJson;
                var json = whole ? keptRest : JsonSerializer.Serialize(content with { Items = [.. content.Items.Where(i => !without.Contains(i.Area))] }, JsonSerializerOptions.Web);
                await using var stored = await db.Database.BeginTransactionAsync(Ct);
                await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica", Ct); // approved rules are immutable; this stands for one stored before the method existed
                await db.Database.ExecuteSqlAsync($"UPDATE config.\"CompanyRules\" SET \"ContentJson\"={json} WHERE \"Id\"={current.Id}", Ct);
                await stored.CommitAsync(Ct);
            }
            await Without("CREW_MEMBER_", () => OldRule(false, CrewRestRulePolicy.CountMethod, CrewRestRulePolicy.CountReference), () => OldRule(true), "WORK_REST_COUNT_METHOD_NOT_SET");
            await Without("CREW_MEMBER_", () => OldRule(false, CrewRestRulePolicy.Shortest), () => OldRule(true), "WORK_REST_SHORTEST_PERIOD_NOT_SET");
            // The company lets its administrator approve the own rules: a rule of the hours of rest that one person approved judges nobody.
            async Task Own(bool self) { await using var db = Db(); await using var stored = await db.Database.BeginTransactionAsync(Ct); await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica", Ct); await db.Database.ExecuteSqlAsync($"UPDATE config.\"CompanyRules\" SET \"SelfApproved\"={self} WHERE \"Kind\"={CompanyRulePolicy.CrewRest} AND \"State\"='APPROVED'", Ct); await stored.CommitAsync(Ct); }
            await Without("CREW_MEMBER_", () => Own(true), () => Own(false), "WORK_REST_");
            // An evidence draft that its author does not finish blocks; the author takes it back and the facts are complete again.
            (Guid Id, uint Version, long Revision) draft = default;
            await Without("DATA_TRUST_", async () =>
            {
                await As(author); using var saved = await Send(c, GraphRoute("evidence", ship), GraphCommand(content: new(Title: "FICTIONAL draft by mistake"))); Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
                var row = (await saved.Content.ReadFromJsonAsync<ControlEvidenceDto>(Ct))!; draft = (row.Id, row.Version, row.Revision);
            }, async () => { await As(author); using var taken = await Send(c, GraphRoute($"evidence/{draft.Id}/withdraw", ship), new EvidenceWithdrawCommand(draft.Version, draft.Revision, FullReason)); Assert.True(taken.IsSuccessStatusCode, await taken.Content.ReadAsStringAsync(Ct)); });
            await Without("DRILL_INTERVAL_MISSING:FIRE", () => EndRule(c, host.Services, CompanyRulePolicy.Drills), () => OpenRule(c, host.Services, CompanyRulePolicy.Drills, FullIntervals));
            await Without(CertificateInventoryPolicy.Unestablished, () => EndRule(c, host.Services, CompanyRulePolicy.Certificates), () => OpenRule(c, host.Services, CompanyRulePolicy.Certificates, FullCertificates));
            // The record of work and rest is open again.
            async Task Ledger(Guid actor, string step, string? why = null)
            {
                await As(actor); uint version; await using (var db = Db()) version = await db.CrewDutyLedgers.Where(l => l.Id == crew.Ledger).Select(l => l.Version).SingleAsync(Ct);
                await Accepted(c, $"vessels/{ship}/crew/work-rest/ledgers/{crew.Ledger}/state", new CrewPlanningStateCommand(version, step, why));
            }
            await Without("CREW_MEMBER_", () => Ledger(author, "REOPEN", FullReason), async () => { await Ledger(author, "SUBMIT"); await Ledger(second, "VERIFY"); }, "WORK_REST_");
            // Work that is due.
            await EditedAway(c, ship, () => As(author), () => As(second), (reason, remove, restore) => Without(reason, remove, restore), "CRITICAL_OVERDUE_JOBS:MAINTENANCE_OVERDUE", "CRITICAL_OVERDUE_JOBS:" + ReadinessEasingPolicy.Why);
            // A critical defect that the same person calls low: another person assesses it first.
            DefectRecordDto? crack = null; async Task Crack(string criticality)
            {
                await As(author); using var saved = await DefectSend(c, DefectDraft(crack?.Id) with { ExpectedVersion = crack?.Version ?? 0, Fields = new() { ["criticality"] = new("Known", criticality) } }, update: crack != null, vessel: ship);
                Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct)); crack = (await saved.Content.ReadFromJsonAsync<DefectRecordDto>(Ct))!;
            }
            await Without("CONDITION_ALERTS:DEFECT_LIFECYCLE_NOT_STARTED", () => Crack("Critical"));
            await Without("CONDITION_ALERTS:CRITICALITY_LOWERED_UNCONFIRMED", () => Crack("Low"), () => Judged(c, () => As(second), crack!, ship));
            // A drill that goes back to review, and a muster list that is withdrawn.
            var (list, drill) = drills["FIRE"];
            await Without("DRILL_NEVER_HELD:FIRE", async () => { await As(second); drill = await RecordStep(c, drill, "REOPEN", RecordReason); }, async () => { await As(author); drill = await RecordStep(c, drill, "SUBMIT"); await As(second); drill = await RecordStep(c, drill, "ACCEPT", RecordReason); });
            // A critical finding of a held drill that nobody reviewed: its writer takes the drill back, and the finding is still a question until a later drill was reviewed.
            SafetyRecordDto bad = null!;
            await Without("DRILL_CRITICAL_FINDING_OPEN:FIRE", async () => { await As(author); bad = await RecordCreate(c, ship, SafetyRecordPolicy.Drill, new(Drill: drill.Content.Drill! with { StartedAt = null, EndedAt = null, Outcome = null, Result = null, FindingsComplete = null })); bad = await RecordStep(c, bad, "EXECUTE");
                bad = await RecordSave(c, bad, new(Drill: drill.Content.Drill! with { Findings = [new("FICTIONAL fire pump did not start", "CRITICAL", null, null)] })); });
            await Without("DRILL_FINDING_REMOVED_UNCONFIRMED:FIRE", async () => { await As(author); bad = await RecordSave(c, bad, new(Drill: drill.Content.Drill! with { Findings = [] })); });
            await Without("DRILL_FINDING_REMOVED_UNCONFIRMED:FIRE", async () => { await As(author); bad = await RecordStep(c, bad, "WITHDRAW", RecordReason); });
            await Without("MUSTER_LIST_NOT_APPROVED:FIRE", async () => { await As(second); list = await RecordStep(c, list, "WITHDRAW", RecordReason); }, async () => { await FullEmergency(c, host.Services, crew.Assignment, author, second, "FIRE"); });
            // The position asks for no medical certificate: the paper of the person is still there and the crew engine finds nothing, but nobody was asked about fitness.
            Guid? medical = null; async Task Medical(string state)
            {
                await As(author); CrewCompetenceRequirement row; await using (var db = Db()) row = await db.CrewCompetenceRequirements.AsNoTracking().SingleAsync(r => r.VesselId == ship && r.Reference == "FICTIONAL-MEDICAL" && (medical == null ? r.Status == "ACTIVE" : r.Id == medical), Ct); medical = row.Id;
                await Accepted(c, $"vessels/{ship}/crew/competence-matrix", new CrewCompetenceRequirementCommand(row.Id, row.Version, row.PositionId, row.RequirementType, row.Reference, true, null, null, null, null, null, state));
            }
            // Retired by one person it is still asked for; only the confirmation of a second person ends it, and then the gate says that nobody asks about fitness.
            await Medical("RETIRED"); await Ready(); await RefusedChange(c, ReadinessEasingPolicy.Requirement, ship, medical!.Value, () => As(author));
            await Without("MEDICAL_REQUIREMENT_NOT_CONFIGURED", async () => { await As(second); await ConfirmedChange(c, ReadinessEasingPolicy.Requirement, ship, medical!.Value); }, () => Medical("ACTIVE"));
            await Eased(c, ship, () => As(author), () => As(second), (reason, remove, restore) => Without(reason, remove, restore));
            // An open event that the approved severity policy counts as blocking.
            await Without("", async () =>
            {
                await As(author); var created = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)))));
                created = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/submit"), new SafetyEventSubmitCommand(created.Version, created.Hash)));
                await As(second); await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/triage"), new SafetyEventTriageCommand(created.Version, "TRIAGE", "HIGH", "NO", "FICTIONAL triage for this test")));
            });
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task The_assigned_Tug_Master_gives_GO_with_complete_facts_and_never_with_one_of_them_missing()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-full-go-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var scanner = new ScanPeer("stream: OK\0", repeat: true); await using var host = FullHost(root, scanner.Port); using var c = Client(host); await Token(c); var services = host.Services;
            var settings = services.GetRequiredService<FederationSettings>(); var tug = Tug.Id; Guid author = Guid.NewGuid(), second = Guid.NewGuid(), master = Guid.NewGuid(), chief = Guid.NewGuid(), deck = Guid.NewGuid(); var today = DateOnly.FromDateTime(DateTime.UtcNow);
            async Task As(Guid actor) { Be(services, actor); await Token(c); }
            TugOperationsAuthority Appointed(Guid id, string duty, Membership m) => new(id, tug, Guid.Parse(m.RoleReferences![0]), duty, "FICTIONAL appointment", DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(1));
            var crew = await QualifiedCrew(c, services, tug, author, second, FictionalCapacityPolicy);
            // A second admission of a rule starts with a new list of people; everybody who answers for an earlier record stays on it.
            async Task<T> Kept<T>(Func<Task<T>> work)
            {
                await As(Guid.NewGuid()); var before = settings.Memberships.ToArray(); var result = await work();
                settings.Memberships = [.. settings.Memberships, .. before.Where(m => settings.Memberships.All(n => n.ActorId != m.ActorId)).Select(m => m with { Subject = "fictional-retained-" + Guid.NewGuid().ToString("N") })]; return result;
            }

            // The independent assessment of the person against the criterion of the position, and the rule that asks for it.
            CrewAssignment assignment; CrewPosition position; await using (var db = Db()) { assignment = await db.CrewAssignments.AsNoTracking().SingleAsync(a => a.Id == crew.Assignment, Ct); position = await db.CrewPositions.AsNoTracking().SingleAsync(p => p.VesselId == tug, Ct); }
            CapacityRights(services); Be(services, settings.Memberships[0].ActorId, m => m with { Permissions = [.. m.Permissions, .. ComplianceInputContext.CrewPermissions] }); await Token(c); var assessed = await OwningDocument(c, services, crew.Control, crew.Pin, crew.Baseline.Id, new(CrewRoleAssessment: new(assignment.Id, assignment.Revision, assignment.Version, position.Id, position.Version, today, assignment.To, "FICTIONAL-CRITERION", "FICTIONAL independently qualified assessment record", true, null)), vessel: tug, validHours: 20);
            await Kept(() => AdmittedByCommands(c, services, qualification: q => CompliancePolicy(q) with { Eligibility = new(position.Id, "FICTIONAL/role/policy", [new("FICTIONAL-CRITERION", crew.Pin.RuleId, crew.Pin.RuleRevision, "FICTIONAL/criterion/source", false)]) }, evaluationVessel: tug));

            // The bollard pull test and the condition of the towing gear, each verified by another person.
            CapacityRights(services); await Token(c); var now = DateTimeOffset.UtcNow; uint profile; Asset[] assets; await using (var db = Db()) { profile = (await db.TugProfiles.AsNoTracking().SingleAsync(x => x.VesselId == tug, Ct)).Version; assets = await db.Assets.AsNoTracking().Where(x => x.VesselId == tug).ToArrayAsync(Ct); }
            async Task<ControlEvidenceDto> Capability(string title, TugCapabilityStatement statement) => await OwningDocument(c, services, crew.Control, crew.Pin, crew.Baseline.Id, new(TugCapability: statement), vessel: tug, validHours: 20);
            var asset = assets[0]; var condition = await Capability("condition", new("Condition", asset.Id, asset.Revision, profile, ConditionFactor: "0.987654", SourceLocator: "FICTIONAL/condition", AssetVersion: asset.Version));
            CapacityRights(services); await Token(c); var pull = await Capability("bollard pull", new("BollardPullTest", asset.Id, asset.Revision, profile, "70", "67.123456", now.AddDays(-1), now.AddYears(1), SourceLocator: "FICTIONAL/certificate", ConditionEvidenceId: condition.Id, ConditionEvidenceRevision: condition.Revision, ConditionEvidenceVersion: condition.Version, AssetVersion: asset.Version));
            await FullRules(c, services);

            // The request, the proposal, and the acceptance by the Tug Master of this tug.
            Be(services, master, m => m with { TugOperationsAuthorities = [Appointed(TugMasterGrant, "TugMaster", m)] }); Be(services, chief, m => m with { TugOperationsAuthorities = [Appointed(ChiefEngineerGrant, "ChiefEngineer", m)] });
            Be(services, author, m => m with { Permissions = [.. m.Permissions, "tug.owner.eligible"] }); await Token(c); var owner = Guid.Parse(settings.Memberships[0].RoleReferences![0]);
            DateTimeOffset start = DateTimeOffset.UtcNow.AddMinutes(15), end = start.AddMinutes(30); var wanted = CompleteDraft(start); using var written = await Send(c, TugUrl, wanted with { Inputs = wanted.Inputs with { RequiredBollardPull = "50", RequiredTugCount = 1, RequestOwner = owner } }); Assert.True(written.IsSuccessStatusCode, await written.Content.ReadAsStringAsync(Ct));
            var job = (await written.Content.ReadFromJsonAsync<TugRequestDto>(Ct))!; using (var sent = await Lifecycle(c, job.Id, "submit", new TugLifecycleCommand(job.Version))) { Assert.True(sent.IsSuccessStatusCode, await sent.Content.ReadAsStringAsync(Ct)); job = (await sent.Content.ReadFromJsonAsync<TugRequestDto>(Ct))!; }
            static string Time(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");
            var proposal = await RiskOk<TugAssignmentDto>(await Send(c, $"tug-assignments?vessel={tug}", new TugAssignmentProposeCommand(Guid.NewGuid(), job.Id, job.Version, tug, Time(start), Time(end), "Lead") { OwnerRole = owner }));

            // Equipment: what the tug does not have, and everything it has. One person declares it, the Chief Engineer verifies it.
            async Task<TowEquipmentDto> Declared(Guid id, uint? version, TowEquipmentInputs x) { await As(author); return await RiskOk<TowEquipmentDto>(await Send(c, version == null ? $"tug-tow-equipment?vessel={tug}" : $"tug-tow-equipment/{id}?vessel={tug}", new TowEquipmentSaveCommand(id, version, x), update: version != null)); }
            async Task Confirmed(TowEquipmentDto x) { await As(chief); await RiskOk<TowEquipmentVerificationDto>(await Send(c, $"tug-tow-equipment/{x.Id}/verifications?vessel={tug}", new TowEquipmentVerifyCommand(x.Version, x.Revision, TowEquipmentPolicy.Verified, ChiefEngineerGrant, FullReason))); }
            TowEquipmentItem[] gear; await using (var db = Db()) gear = await db.TowEquipmentItems.AsNoTracking().Where(x => x.VesselId == tug).ToArrayAsync(Ct); TowEquipmentDto hook = null!, machine = null!;
            foreach (var kind in TowEquipmentPolicy.Kinds) { var x = gear.SingleOrDefault(g => g.Kind == kind); var absent = await Declared(x?.Id ?? Guid.NewGuid(), x?.Version, new(kind, "FICTIONAL " + kind, null, null, null, TowEquipmentPolicy.NotFitted, null, null, null, null)); await Confirmed(absent); if (kind == TowEquipmentPolicy.TowHook) hook = absent; }
            foreach (var x in assets) { machine = await Declared(Guid.NewGuid(), null, new(TowEquipmentPolicy.OtherEquipment, "FICTIONAL equipment", null, today.AddDays(-10), today.AddDays(100), TowEquipmentPolicy.Serviceable, true, x.Id, null, null)); await Confirmed(machine); }
            async Task<DefectRecordDto> Rated(string criticality, DefectRecordDto? row = null)
            {
                await As(author); using var saved = await DefectSend(c, DefectDraft(row?.Id) with { ExpectedVersion = row?.Version ?? 0, Fields = new() { ["criticality"] = new("Known", criticality) } }, update: row != null, vessel: tug); Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
                return (await saved.Content.ReadFromJsonAsync<DefectRecordDto>(Ct))!;
            }
            var defect = await Rated("Low");

            // The towage plan says what the work needs from the tug; the Tug Master approves what another person wrote.
            await As(author); var planned = TowagePlan(Guid.NewGuid()); var plan = await RiskOk<TowagePlanDto>(await Send(c, TowagePath("towage-plans"), new TowagePlanCreateCommand(Guid.NewGuid(), job.Id, planned with { Tugs = [new(tug, "CENTRE_LEAD_FORWARD", "PUSHING_ONLY", true, null, null, null, null) { RequiredEquipment = [] }] })));
            plan = await RiskOk<TowagePlanDto>(await Send(c, TowagePath("towage-plans", $"/{plan.Id}/submit"), new TowageSubmitCommand(plan.Version, plan.Hash))); await As(master);
            plan = await RiskOk<TowagePlanDto>(await Send(c, TowagePath("towage-plans", $"/{plan.Id}/decisions"), new TowagePlanDecisionCommand(plan.Version, plan.Hash, "APPROVE", FullReason, TugMasterGrant)));
            // The assessed risk, and the briefing that the crew member acknowledges.
            await As(Guid.NewGuid()); var method = await PublishedRiskMethod(c, services, settings.Memberships[0].ActorId, Guid.NewGuid()); await As(author);
            var hazard = new RiskHazard(Guid.NewGuid(), "Push", "FICTIONAL contact", ["Damage"], new("L2", "S2", "FICTIONAL rationale"), [new(Guid.NewGuid(), "FICTIONAL speed limit", "EXISTING", "Tug Master", true, ["BAR-1"])], ["BAR-1"], new("L1", "S2", "FICTIONAL rationale"));
            var risk = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(vessel: tug), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-GO-" + Guid.NewGuid().ToString("N")[..6], new("FICTIONAL towage JSA", "FICTIONAL harbour towage", "TOWAGE", "FICTIONAL scope", method.Id, [hazard], true, [new(Guid.NewGuid(), "FICTIONAL limits exceeded")], [new(author, "PREPARER")]), [new("TugJob", job.Id)])));
            risk = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{risk.Id}/submit", tug), new RiskAssessmentSubmitCommand(risk.Version, risk.Hash))); await As(second); risk = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{risk.Id}/review", tug), new RiskAssessmentReviewCommand(risk.Version, risk.Hash, "APPROVE", FullReason)));
            await As(author); await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{risk.Id}/acknowledgements", tug), new RiskAssessmentAcknowledgeCommand(risk.Revision, risk.Hash, "ACK"))); await As(deck); await As(author);
            var briefing = await RiskOk<TowageBriefingDto>(await Send(c, TowagePath("towage-risk-briefings"), new TowageBriefingCreateCommand(Guid.NewGuid(), job.Id, TowageBriefing(risk.Id, deck)))); await As(master);
            briefing = await RiskOk<TowageBriefingDto>(await Send(c, TowagePath("towage-risk-briefings", $"/{briefing.Id}/issue"), new TowageBriefingIssueCommand(briefing.Version, briefing.Hash, TugMasterGrant))); await As(deck);
            briefing = await RiskOk<TowageBriefingDto>(await Send(c, TowagePath("towage-risk-briefings", $"/{briefing.Id}/acknowledgements"), new TowageBriefingAcknowledgeCommand(briefing.Revision, briefing.Hash, "ACK")));
            // The forecast for the whole job and what is seen now.
            async Task<TugWeatherDto> Weather(string kind, string source = "FICTIONAL source", decimal wind = 10)
            {
                await As(author); var at = DateTimeOffset.UtcNow; var seen = kind == TugWeatherPolicy.Observation;
                var row = await RiskOk<TugWeatherDto>(await Send(c, $"tug-weather?vesselId={tug}", new TugWeatherCreateCommand(Guid.NewGuid(), job.Id, new(kind, source, seen ? at : at.AddMinutes(-5), seen ? at.AddMinutes(-5) : at, seen ? at : at.AddHours(3), "FICTIONAL bay", wind, wind + 5, 0.5m, 5, 1, null))));
                await As(second); return await RiskOk<TugWeatherDto>(await Send(c, $"tug-weather/{row.Id}/review?vesselId={tug}", new TugWeatherReviewCommand(row.Version, "VERIFY", FullReason)));
            }
            // Who asks for the withdrawal and who wrote the record do not confirm it.
            async Task<TugWeatherDto> Asked(TugWeatherDto row) => await RiskOk<TugWeatherDto>(await Send(c, $"tug-weather/{row.Id}/withdraw?vesselId={tug}", new TugWeatherWithdrawCommand(row.Version, FullReason)));
            async Task<HttpResponseMessage> Settle(TugWeatherDto row, string decision = "CONFIRM") => await Send(c, $"tug-weather/{row.Id}/withdraw/decision?vesselId={tug}", new TugWeatherWithdrawDecisionCommand(row.Version, decision, FullReason));
            async Task Gone(TugWeatherDto row) { await As(author); row = await Asked(row); await As(second); await RiskOk<TugWeatherDto>(await Settle(row)); }
            var forecast = await Weather(TugWeatherPolicy.Forecast); var observed = await Weather(TugWeatherPolicy.Observation);

            async Task<TugReadinessView> View() => (await c.GetFromJsonAsync<TugReadinessView>($"/api/v1/tug-readiness?vessel={tug}&assignment={proposal.Id}", Ct))!;
            async Task<HttpResponseMessage> Go(TugReadinessView v) => await Send(c, $"tug-readiness/decisions?vessel={tug}", new TugReadinessDecisionCommand(proposal.Id, v.AssessmentHash, "GO", FullReason, TugMasterGrant));
            static string Open(TugReadinessView v) => v.State + "\n" + string.Join("\n", v.Checks.Where(x => x.Result != TugReadinessEngine.Pass).Select(x => $"{x.Category} {x.Result} {x.Reason} {x.SourceId}"));
            async Task Ready() { await As(master); var v = await View(); Assert.True(v.State == TugReadinessEngine.Ready, Open(v)); }
            async Task Without(string reason, Func<Task> remove, Func<Task>? restore = null)
            {
                await remove(); await As(master); var v = await View(); Assert.True(v.Checks.Any(x => x.Result != TugReadinessEngine.Pass && (x.Category + ":" + x.Reason).StartsWith(reason, StringComparison.Ordinal)), reason + " expected:\n" + Open(v)); Assert.NotEqual(TugReadinessEngine.Ready, v.State);
                await AssertCode(await Go(v), (HttpStatusCode)422, "tug_go_not_permitted"); if (restore == null) return; await restore(); await Ready();
            }
            // Until the Tug Master accepts the assignment there is no GO.
            await Without("assignment:MasterAcknowledgementPending", () => Task.CompletedTask, async () => { await As(master); await RiskOk<TugAssignmentDto>(await Send(c, $"tug-assignments/{proposal.Id}/respond?vessel={tug}", new TugAssignmentRespondCommand(proposal.Version, proposal.ScopeHash, "ACCEPT", TugMasterGrant))); });
            // Complete facts: the assigned Tug Master gives GO. Nobody else can, also not the Chief Engineer with the same facts and the same rights.
            var view = await View(); Assert.All(view.Checks, x => Assert.Equal(TugReadinessEngine.Pass, x.Result)); var given = await RiskOk<TugReadinessDecisionDto>(await Go(view)); Assert.Equal(("GO", view.AssessmentHash), (given.Decision, given.AssessmentHash));
            foreach (var other in new[] { chief, author }) { await As(other); await AssertCode(await Go(await View()), HttpStatusCode.Forbidden, "tug_authority_required"); }

            // An appointment that ends takes its verification with it.
            async Task Lapsed(string reason, Func<Membership, Membership> without)
            {
                var kept = settings.Memberships; await Without(reason, () => { settings.Memberships = [.. settings.Memberships.Select(without)]; return Task.CompletedTask; }, () => { settings.Memberships = kept; return Task.CompletedTask; });
            }
            Task Evidence(string reason, Guid id) => Lapsed(reason, m => m with { HumanAuthorities = [.. m.HumanAuthorities.Where(a => a.EvidenceId != id)] });
            await Lapsed("crew_competence:Credential", m => m with { CrewAuthorities = [.. m.CrewAuthorities.Where(a => a.Scope != "CredentialVerification")] });
            await Lapsed("crew_competence:", m => m with { CrewAuthorities = [.. m.CrewAuthorities.Where(a => a.Scope != "CompetenceAssessment")] });
            await Evidence("crew:", crew.Msmd.Id); await Evidence("crew:", assessed.Id); await Evidence("bollard_pull_margin:", pull.Id); await Evidence("bollard_pull_margin:", condition.Id);
            await Without("crew_competence:", () => EndRule(c, services, CompanyRulePolicy.CrewRest), () => OpenRule(c, services, CompanyRulePolicy.CrewRest));
            await Without("weather:WeatherLimitSettingMissing", () => EndRule(c, services, CompanyRulePolicy.TugWeather), () => OpenRule(c, services, CompanyRulePolicy.TugWeather));
            await Without("weather:WeatherObservationMissing", () => Gone(observed), async () => observed = await Weather(TugWeatherPolicy.Observation)); await Without("weather:WeatherWindowNotCovered", () => Gone(forecast), async () => forecast = await Weather(TugWeatherPolicy.Forecast));
            // A verified gale of a second source. Its author asks for the withdrawal, corrects it or writes it for another time: it goes on counting until another person has settled it.
            var gale = await Weather(TugWeatherPolicy.Observation, "FICTIONAL other tug", 60); await Without("weather:WeatherAboveLimit:Wind", () => Task.CompletedTask);
            await Without("weather:WeatherAboveLimit:Wind", async () => { await As(author); gale = await Asked(gale); Assert.Equal(("VERIFIED", false), (gale.State, gale.CanWrite)); await AssertCode(await Settle(gale), HttpStatusCode.Forbidden, "separation_of_duties"); });
            await As(author); gale = await RiskOk<TugWeatherDto>(await Settle(gale, "REFUSE"));
            await Without("weather:WeatherRecordAwaitingVerification", async () => { await As(author); var past = DateTimeOffset.UtcNow.AddDays(-3); gale = await RiskOk<TugWeatherDto>(await Send(c, $"tug-weather/{gale.Id}/corrections?vesselId={tug}", new TugWeatherCorrectCommand(gale.Version, gale.Inputs with { WindKnots = 10, GustKnots = 15, IssuedAt = past, ValidFrom = past.AddMinutes(-5), ValidTo = past }, FullReason))); },
                async () => { await As(second); gale = await RiskOk<TugWeatherDto>(await Send(c, $"tug-weather/{gale.Id}/review?vesselId={tug}", new TugWeatherReviewCommand(gale.Version, "VERIFY", FullReason))); });
            // Equipment that changed after the verification, a plan that is due, and an open critical defect.
            await Without("tow_equipment:TowHook:ChiefEngineerVerificationMissing", async () => hook = await Declared(hook.Id, hook.Version, hook.Inputs with { Notes = "FICTIONAL new note" }), () => Confirmed(hook));
            await Without("equipment:Equipment:EquipmentConditionQualificationRequired", async () => machine = await Declared(machine.Id, machine.Version, machine.Inputs with { Notes = "FICTIONAL new note" }), () => Confirmed(machine));
            await EditedAway(c, tug, () => As(author), () => As(second), Without, "pms:MaintenancePlan:CalendarBoundary", "pms:MaintenancePlan:" + ReadinessEasingPolicy.Reason);
            await Without("pms:DeclaredCriticalDefectOpen", async () => defect = await Rated("Critical", defect));
            await Without("pms:DefectCriticalityLoweredUnconfirmed", async () => defect = await Rated("Low", defect), () => Judged(c, () => As(second), defect, tug));
            // The Tug Master takes part in the withdrawal of bad weather: the facts are complete, and somebody else has to decide. The database refuses it too.
            gale = await Weather(TugWeatherPolicy.Observation, "FICTIONAL third tug", 60); await As(master); gale = await Asked(gale); await As(second); Assert.Equal("WITHDRAWN", (await RiskOk<TugWeatherDto>(await Settle(gale))).State);
            await Ready(); await AssertCode(await Go(await View()), HttpStatusCode.Forbidden, "weather_removed_by_decider");
            await using (var db = Db()) Assert.Contains("cannot give the GO", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"INSERT INTO tug.\"ReadinessDecisions\" SELECT (r).* FROM (SELECT jsonb_populate_record(d, jsonb_build_object('Id', gen_random_uuid())) AS r FROM tug.\"ReadinessDecisions\" d WHERE d.\"Id\"={given.Id}) s", Ct))).MessageText);
            // A position without a medical requirement, a briefing and a towage plan that are open again.
            await Without("crew_competence:", async () =>
            {
                await As(author); CrewCompetenceRequirement row; await using (var db = Db()) row = await db.CrewCompetenceRequirements.AsNoTracking().SingleAsync(r => r.VesselId == tug && r.Status == "ACTIVE" && r.Reference == "FICTIONAL-MEDICAL", Ct);
                await Accepted(c, $"vessels/{tug}/crew/competence-matrix", new CrewCompetenceRequirementCommand(row.Id, row.Version, position.Id, row.RequirementType, row.Reference, true, null, null, null, null, null, "RETIRED"));
                // The medical certificate is still asked for, and the person has one: nothing became easier. After the confirmation nobody asks.
                await Ready(); await RefusedChange(c, ReadinessEasingPolicy.Requirement, tug, row.Id, () => As(author)); await As(second); await ConfirmedChange(c, ReadinessEasingPolicy.Requirement, tug, row.Id);
            });
            await Without("briefing:", async () => { await As(author); await using var db = Db(); var version = await db.TowageBriefings.Where(b => b.Id == briefing.Id).Select(b => b.Version).SingleAsync(Ct); await RiskOk<TowageBriefingDto>(await Send(c, TowagePath("towage-risk-briefings", $"/{briefing.Id}/amend"), new TowageAmendCommand(version, FullReason))); });
            await Without("communication:TowagePlanNotApproved", async () => { await As(author); await RiskOk<TowagePlanDto>(await Send(c, TowagePath("towage-plans", $"/{plan.Id}/amend"), new TowageAmendCommand(plan.Version, FullReason))); });
        }
        finally { Directory.Delete(root, true); }
    }
}
