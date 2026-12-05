using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-CYBER on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] CyberAll = ["cyber.asset.read", "cyber.asset.write", "cyber.control.read", "cyber.control.write", "cyber.control.approve", "cyber.incident.read", "cyber.incident.write",
        "cyber.incident.decide", "cyber.ot.authorize", "cyber.readiness.read"];
    private void CyberActor(IServiceProvider services, Guid actor, params string[] permissions) {
        var settings = services.GetRequiredService<FederationSettings>(); settings.Issuer ??= settings.Memberships[0].Issuer; var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except(CyberAll).Except(["equipment.read", SafetyEventPolicy.ReadPermission]).Except(GraphPermissions.Where(p => !p.StartsWith("directory.", StringComparison.Ordinal))), .. permissions] };
    }
    private static CyberAssetContent System1(string code = "FICTIONAL-NAV", string? itOt = null) => new(code, "FICTIONAL navigation system", "FICTIONAL function", itOt, "HIGH", "FICTIONAL bridge zone", "FICTIONAL officer", null, null);
    private static CyberControlContent Control1(Guid[] assets, string code = "FICTIONAL-C1") => new(code, "FICTIONAL update control", "FICTIONAL scope", "FICTIONAL officer", null, "UNKNOWN", "MALWARE", "FICTIONAL threat statement",
        "UNKNOWN", "UNKNOWN", "POTENTIAL", "FICTIONAL consequence", "MONITOR", "NOT_IMPLEMENTED", "FICTIONAL observation", DateTimeOffset.UtcNow.AddDays(-1), null, assets, []);
    private static CyberIncidentContent Case1(params Guid[] assets) => new("FICTIONAL unusual screen message", "FICTIONAL first observation of the watch", "UNKNOWN", null, "FICTIONAL time was not noted", null, null, assets, []);
    private async Task<Guid> CyberSystem(HttpClient client, string code = "FICTIONAL-NAV", string? itOt = "OT") {
        var command = new CyberAssetCommand(Guid.NewGuid(), null, System1(code, itOt)); await Accepted(client, VesselPath(SeedVessel.Id) + "/cyber-assets", command); return command.Id;
    }

    [Fact]
    public async Task Cyber_inventory_links_equipment_keeps_history_and_refuses_secrets_and_network_addresses()
    {
        await using var host = Host(); using var client = Client(host); CyberActor(host.Services, actorId, [.. CyberAll, "equipment.read"]); await Token(client);
        var equipment = Guid.NewGuid(); await using (var db = Db()) { db.Assets.Add(new() { TenantId = db.TenantId, Id = equipment, VesselId = SeedVessel.Id, Level = "Equipment", Code = "FICTIONAL-EQ" }); await db.SaveChangesAsync(Ct); }
        var path = VesselPath(SeedVessel.Id) + "/cyber-assets"; var command = new CyberAssetCommand(Guid.NewGuid(), null, System1() with { EquipmentId = equipment });
        Assert.Contains("linked_resource_unavailable", await Refused(client, path, command with { Content = command.Content with { EquipmentId = Guid.NewGuid() } }, HttpStatusCode.BadRequest));
        foreach (var (note, code) in new[] { ("password: hunter2", "secret_material_not_allowed"), ("reachable at 10.20.30.40/24", "network_detail_not_allowed"), ("see exploit-db.com entry", "exploit_detail_not_allowed") }) {
            var answer = await Refused(client, path, command with { Content = command.Content with { Notes = note } }, HttpStatusCode.UnprocessableEntity); Assert.Contains(code, answer); Assert.DoesNotContain(note, answer);
        }
        var saved = await Accepted(client, path, command);
        Assert.Contains("duplicate_code", await Refused(client, path, command with { Id = Guid.NewGuid() }, HttpStatusCode.Conflict));
        Assert.Contains("version_conflict", await Refused(client, path, command, HttpStatusCode.Conflict));
        var item = (await Read<CyberAssetList>(client, path)).Items.Single(a => a.Id == command.Id); Assert.Equal(("LINKED", "FICTIONAL-EQ", (string?)null), (item.EquipmentState, item.EquipmentLabel, item.Content.ItOt));
        // An author without the equipment right neither sees, adds nor removes the link.
        CyberActor(host.Services, actorId, CyberAll); await Token(client);
        item = (await Read<CyberAssetList>(client, path)).Items.Single(a => a.Id == command.Id); Assert.Equal(("WITHHELD", (Guid?)null), (item.EquipmentState, item.Content.EquipmentId));
        saved = await Accepted(client, path, command with { ExpectedVersion = saved.Version, Content = System1(itOt: "OT") });
        await using (var db = Db()) Assert.Equal(equipment, (await db.CyberAssets.SingleAsync(a => a.Id == command.Id, Ct)).EquipmentId);
        saved = await Accepted(client, $"{path}/{command.Id}/state", new CyberStateCommand(saved.Version, "RETIRE", "FICTIONAL replaced by a new system"));
        Assert.Contains("invalid_transition", await Refused(client, path, command with { ExpectedVersion = saved.Version, Content = System1() }, HttpStatusCode.Conflict));
        Assert.Contains("linked_resource_unavailable", await Refused(client, VesselPath(SeedVessel.Id) + "/cyber-controls", new CyberControlCommand(Guid.NewGuid(), null, Control1([command.Id])), HttpStatusCode.BadRequest));
        Assert.Equal(["RETIRE", "SAVE", "SAVE"], (await Read<CyberAssetHistory>(client, $"{path}/{command.Id}")).History.Select(r => r.Action));
        await using var audit = Db(); var events = JsonSerializer.Serialize(await audit.AuditEvents.Where(e => e.ResourceId == command.Id).ToArrayAsync(Ct)); Assert.DoesNotContain("FICTIONAL", events); Assert.DoesNotContain("hunter2", events);
    }

    [Fact]
    public async Task Company_systems_need_tenant_wide_rights_and_never_appear_in_a_vessel_list()
    {
        await using var host = Host(); using var client = Client(host); CyberActor(host.Services, actorId, CyberAll); await Token(client);
        const string path = "cyber-company-assets"; var company = (await Read<CyberCompanyAssetList>(client, path)).Companies[0].Id;
        var command = new CyberCompanyAssetCommand(Guid.NewGuid(), company, null, System1("FICTIONAL-MAIL", "IT"));
        Assert.Contains("resource_not_found", await Refused(client, path, command with { CompanyId = Guid.NewGuid() }, HttpStatusCode.NotFound));
        var saved = await Accepted(client, path, command); saved = await Accepted(client, path, command with { ExpectedVersion = saved.Version, Content = command.Content with { Criticality = "LOW" } });
        await Accepted(client, $"{path}/{command.Id}/state", new CyberStateCommand(saved.Version, "RETIRE", "FICTIONAL no longer in use"));
        Assert.Equal(("RETIRED", (Guid?)company), (await Read<CyberCompanyAssetList>(client, path)).Items.Where(a => a.Id == command.Id).Select(a => (a.State, a.CompanyId)).Single());
        Assert.DoesNotContain((await Read<CyberAssetList>(client, VesselPath(SeedVessel.Id) + "/cyber-assets")).Items, a => a.Id == command.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{VesselPath(SeedVessel.Id)}/cyber-assets/{command.Id}", Ct)).StatusCode);
        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { TenantWideManage = false, TenantWideRead = false, VesselGrants = [new(SeedVessel.Id, true)] }; await Token(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        Assert.Contains("permission_denied", await Refused(client, path, command with { Id = Guid.NewGuid() }, HttpStatusCode.Forbidden));
        await CyberSystem(client);
    }

    [Fact]
    public async Task Control_review_is_refused_to_every_author_of_any_version_and_approval_is_not_a_pass()
    {
        await using var host = Host(); using var client = Client(host); var first = actorId; var second = Guid.NewGuid(); var reviewer = Guid.NewGuid();
        CyberActor(host.Services, first, CyberAll); await Token(client); var system = await CyberSystem(client);
        var path = VesselPath(SeedVessel.Id) + "/cyber-controls"; var draft = new CyberControlCommand(Guid.NewGuid(), null, Control1([system]) with { Observation = null }); var saved = await Accepted(client, path, draft);
        var item = $"{path}/{draft.Id}"; CyberStateCommand act(string action, string? reason = null) => new(saved.Version, action, reason);
        Assert.Contains("required_fields_missing", await Refused(client, item + "/state", act("SUBMIT"), HttpStatusCode.BadRequest));
        Assert.Equal(["observation"], (await Read<CyberControlView>(client, item)).Control.MissingFields);
        // A second person edits last and submits; the first author still may not review.
        CyberActor(host.Services, second, CyberAll); await Token(client); saved = await Accepted(client, path, draft with { ExpectedVersion = saved.Version, Content = Control1([system]) }); saved = await Accepted(client, item + "/state", act("SUBMIT"));
        Assert.Contains("invalid_transition", await Refused(client, path, draft with { ExpectedVersion = saved.Version, Content = Control1([system]) }, HttpStatusCode.Conflict));
        foreach (var author in new[] { first, second }) {
            CyberActor(host.Services, author, CyberAll); await Token(client); Assert.True((await Read<CyberControlView>(client, item)).Control.PreparedByYou);
            foreach (var action in CyberControlPolicy.Decisions) Assert.Contains("separation_of_duties", await Refused(client, item + "/review", act(action, "FICTIONAL review reason"), HttpStatusCode.Forbidden));
        }
        CyberActor(host.Services, reviewer, "cyber.asset.read", "cyber.control.read", "cyber.control.approve", "cyber.readiness.read"); await Token(client);
        Assert.Contains("validation_failed", await Refused(client, item + "/review", act("APPROVE"), HttpStatusCode.BadRequest));
        saved = await Accepted(client, item + "/review", act("APPROVE", "FICTIONAL content is complete"));
        var view = await Read<CyberControlView>(client, item); Assert.Equal(("APPROVED", view.Control.Revision), (view.Control.State, view.Control.ReviewedRevision)); Assert.False(view.CanWrite);
        Assert.Null((await Read<CyberControlList>(client, path)).Required);
        // A reviewed control that is not implemented fails the vessel; the missing list stays named and there is no score.
        var row = Assert.Single((await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_readiness").Rows);
        Assert.Equal("FAIL", row.State); Assert.Contains("CONTROL_NOT_IMPLEMENTED", row.Reasons); Assert.Contains("INCIDENTS_WITHHELD", row.Reasons); Assert.All(CyberReadinessPolicy.ListMissing, code => Assert.Contains(code, row.Reasons));
        Assert.Contains((await Command(client, "cyber-readiness-dashboard")).Sections.Single(s => s.Key == "cyber_readiness").Rows, r => r.VesselId == SeedVessel.Id && r.State == "FAIL");
        Assert.DoesNotContain((await Command(client, "cyber-readiness-dashboard")).Sections.SelectMany(s => s.Rows), r => r.State is "PASS" or "READY");
        // The old authors stay excluded after a new version was started.
        CyberActor(host.Services, second, CyberAll); await Token(client); saved = await Accepted(client, item + "/state", act("REVISE", "FICTIONAL new facts on board")); saved = await Accepted(client, item + "/state", act("SUBMIT"));
        CyberActor(host.Services, first, CyberAll); await Token(client); Assert.Contains("separation_of_duties", await Refused(client, item + "/review", act("APPROVE", "FICTIONAL review reason"), HttpStatusCode.Forbidden));
        await using var db = Db();
        async Task Rejected(FormattableString sql) => await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(sql, Ct));
        // Raw SQL on purpose: these statements bypass the application rules.
        await Rejected($"""UPDATE cyber."CyberRevisions" SET "Reason"='FICTIONAL rewritten' WHERE "RecordId"={draft.Id}""");
        await Rejected($"""
            INSERT INTO cyber."CyberRevisions" ("TenantId","Kind","RecordId","Revision","VesselId","State","Action","ContentJson","EvidenceJson","Reason","ActorId","SavedAt")
            SELECT "TenantId","Kind","RecordId",99,"VesselId",'APPROVED','APPROVE',"ContentJson","EvidenceJson",'FICTIONAL forged approval',{first},"SavedAt" FROM cyber."CyberRevisions" WHERE "RecordId"={draft.Id} AND "Revision"=1
            """);
    }

    [Fact]
    public async Task Control_evidence_is_pinned_and_a_later_evidence_revision_stops_the_approval()
    {
        await using var host = Host(); using var client = Client(host); string[] graph = [.. GraphPermissions.Where(p => !p.StartsWith("directory.", StringComparison.Ordinal))];
        CyberActor(host.Services, actorId, [.. CyberAll, .. graph]); await Token(client); var system = await CyberSystem(client);
        var evidence = await GraphSave(client, "evidence", GraphCommand()); var path = VesselPath(SeedVessel.Id) + "/cyber-controls";
        var command = new CyberControlCommand(Guid.NewGuid(), null, Control1([system]) with { ImplementationState = "IMPLEMENTED" }); var saved = await Accepted(client, path, command); var item = $"{path}/{command.Id}";
        Assert.Contains("required_fields_missing", await Refused(client, item + "/state", new CyberStateCommand(saved.Version, "SUBMIT", null), HttpStatusCode.BadRequest));
        Assert.Contains("linked_resource_unavailable", await Refused(client, path, command with { ExpectedVersion = saved.Version, Content = command.Content with { EvidenceIds = [Guid.NewGuid()] } }, HttpStatusCode.BadRequest));
        saved = await Accepted(client, path, command with { ExpectedVersion = saved.Version, Content = command.Content with { EvidenceIds = [evidence.Id] } });
        Assert.Equal((evidence.Id, 1L, true), (await Read<CyberControlView>(client, item)).Control.Evidence.Select(e => (e.Id, e.Revision, e.Current)).Single());
        // An editor without the evidence right sees a number only, and saving does not drop the link.
        CyberActor(host.Services, Guid.NewGuid(), CyberAll); await Token(client); var hidden = (await Read<CyberControlView>(client, item)).Control; Assert.Empty(hidden.Evidence); Assert.True(hidden.EvidenceWithheld);
        saved = await Accepted(client, path, command with { ExpectedVersion = saved.Version }); saved = await Accepted(client, item + "/state", new CyberStateCommand(saved.Version, "SUBMIT", null));
        CyberActor(host.Services, Guid.NewGuid(), CyberAll); await Token(client);
        Assert.Contains("linked_resource_unavailable", await Refused(client, item + "/review", new CyberStateCommand(saved.Version, "APPROVE", "FICTIONAL review reason"), HttpStatusCode.Conflict));
        CyberActor(host.Services, actorId, [.. CyberAll, .. graph]); await Token(client); await GraphSave(client, $"evidence/{evidence.Id}", GraphCommand(evidence.Version, evidence.Content), update: true);
        CyberActor(host.Services, Guid.NewGuid(), [.. CyberAll, .. graph]); await Token(client);
        Assert.Contains("evidence_changed", await Refused(client, item + "/review", new CyberStateCommand(saved.Version, "APPROVE", "FICTIONAL review reason"), HttpStatusCode.Conflict));
        await Accepted(client, item + "/review", new CyberStateCommand(saved.Version, "RETURN", "FICTIONAL evidence has a newer version"));
    }

    [Fact]
    public async Task Cyber_case_links_one_named_event_is_triaged_by_another_person_and_needs_the_rules_for_every_step()
    {
        await using var host = Host(); using var client = Client(host); string[] safety = [SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission];
        CyberActor(host.Services, actorId, [.. CyberAll, .. safety]); await Token(client); var fields = NearMiss(DateTimeOffset.UtcNow.AddHours(-3)) with { Category = "CYBER" };
        async Task<SafetyEventDto> Reported(string mode, string? contact) {
            var draft = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), mode, fields, contact)));
            return await RiskOk<SafetyEventDto>(await Send(client, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));
        }
        var path = VesselPath(SeedVessel.Id) + "/cyber-incidents"; var hidden = await Reported(SafetyEventPolicy.Confidential, "IN_APP_FOLLOW_UP");
        // The confidential report changes no list, no count and no option, and naming it answers like a missing event.
        Assert.Empty((await Read<CyberIncidentList>(client, path)).SafetyEvents);
        var events = (await Command(client, "cyber-incident", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_events"); Assert.True(events.Total is null or 0); Assert.DoesNotContain(events.Rows, r => r.SourceId == hidden.Id);
        var command = new CyberIncidentCommand(Guid.NewGuid(), null, hidden.Id, null, Case1());
        foreach (var id in new[] { hidden.Id, Guid.NewGuid() }) Assert.Contains("linked_resource_unavailable", await Refused(client, path, command with { SafetyEventId = id }, HttpStatusCode.BadRequest));
        var named = await Reported(SafetyEventPolicy.Named, null); Assert.Equal(named.Id, Assert.Single((await Read<CyberIncidentList>(client, path)).SafetyEvents).Id);
        Assert.Equal((int?)1, (await Command(client, "cyber-incident", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_events").Total);
        var saved = await Accepted(client, path, command with { SafetyEventId = named.Id }); var item = $"{path}/{command.Id}";
        Assert.Contains("cyber_case_exists", await Refused(client, path, new CyberIncidentCommand(Guid.NewGuid(), null, named.Id, null, Case1()), HttpStatusCode.Conflict));
        CyberIncidentDecisionCommand triage(string severity = "UNASSESSED", string impact = "ACTUAL") => new(saved.Version, "TRIAGE", severity, impact, "UNKNOWN", "FICTIONAL triage reason");
        Assert.Contains("separation_of_duties", await Refused(client, item + "/decision", triage(), HttpStatusCode.Forbidden));
        var system = await CyberSystem(client); var proposal = new CyberContainmentCommand(Guid.NewGuid(), saved.Version, system, "MANUAL_OT_TASK", "ISOLATE_MANUALLY", "FICTIONAL containment rationale");
        Assert.Contains("invalid_transition", await Refused(client, item + "/containment", proposal, HttpStatusCode.Conflict));

        var lead = Guid.NewGuid(); CyberActor(host.Services, lead, CyberAll); await Token(client);
        // Without the safety event right the link is withheld, also when there is one.
        Assert.Equal(("WITHHELD", (Guid?)null), ((await Read<CyberIncidentView>(client, item)).Incident.SafetyEvent.State, (await Read<CyberIncidentView>(client, item)).Incident.SafetyEvent.Id));
        Assert.Contains("severity_policy_missing", await Refused(client, item + "/decision", triage("HIGH"), HttpStatusCode.Conflict));
        Assert.Contains("required_evidence_missing", await Refused(client, item + "/decision", triage(impact: "NONE_IDENTIFIED"), HttpStatusCode.Conflict));
        saved = await Accepted(client, item + "/decision", triage());
        foreach (var (action, code) in new[] { ("CLOSE", "closure_sources_missing"), ("NO_CONTAINMENT", "containment_runbook_missing") })
            Assert.Contains(code, await Refused(client, item + "/decision", new CyberIncidentDecisionCommand(saved.Version, action, null, null, null, "FICTIONAL decision reason"), HttpStatusCode.Conflict));
        foreach (var action in CyberIncidentPolicy.Steps) Assert.Contains("closure_sources_missing", await Refused(client, item + "/step", new CyberIncidentStepCommand(saved.Version, action, Guid.NewGuid(), [], action == "REQUEST_CLOSURE" ? CyberIncidentPolicy.PrivacyDecisions[0] : null, "FICTIONAL step reason", action == "RECORD_RESTORATION" ? [] : null), HttpStatusCode.Conflict));
        Assert.Contains("INCIDENT_SAFETY_IMPACT_ACTUAL", Assert.Single((await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_readiness").Rows).Reasons);

        CyberActor(host.Services, actorId, [.. CyberAll, .. safety]); await Token(client); var proposed = await Accepted(client, item + "/containment", proposal with { ExpectedVersion = saved.Version });
        var review = $"{item}/containment/{proposal.Id}/review"; CyberStateCommand decide(string action) => new(proposed.Version, action, "FICTIONAL review reason");
        Assert.Contains("separation_of_duties", await Refused(client, review, decide("REJECT"), HttpStatusCode.Forbidden));
        CyberActor(host.Services, lead, CyberAll); await Token(client);
        Assert.Contains("operational_authorization_missing", await Refused(client, review, decide("AUTHORIZE"), HttpStatusCode.Conflict)); await Accepted(client, review, decide("RETURN"));
        var view = await Read<CyberIncidentView>(client, item); var row = Assert.Single(view.Containments);
        Assert.Equal(("CONTAINMENT_COORDINATION", "RETURNED", "NOT_SENT", "NOT_OBSERVED"), (view.Incident.State, row.State, row.Delivery, row.EffectState)); Assert.Null((await Read<CyberIncidentList>(client, path)).ClosureRule);

        // A correction withdraws the triage, keeps the old text in the history and never drops the event link.
        CyberActor(host.Services, actorId, CyberAll); await Token(client);
        await Accepted(client, path, command with { ExpectedVersion = view.Incident.Version, SafetyEventId = null, Reason = "FICTIONAL corrected observation" });
        CyberActor(host.Services, actorId, [.. CyberAll, .. safety]); await Token(client); view = await Read<CyberIncidentView>(client, item);
        Assert.Equal(("REPORTED", "UNKNOWN", named.Id), (view.Incident.State, view.Incident.SafetyImpact, view.Incident.SafetyEvent.Id)); Assert.Equal(["CORRECT", "PROPOSE_CONTAINMENT", "TRIAGE", "SAVE"], view.History.Select(r => r.Action));
        await using var db = Db(); Assert.Equal(SafetyEventPolicy.Submitted, (await db.SafetyEvents.SingleAsync(e => e.Id == named.Id, Ct)).State);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE cyber."CyberContainments" SET "Rationale"='FICTIONAL rewritten text' WHERE "Id"={proposal.Id}""", Ct));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE cyber."CyberIncidents" SET "State"='CLOSED' WHERE "Id"={command.Id}""", Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == command.Id || e.ResourceId == proposal.Id).ToArrayAsync(Ct)));
    }

    // Independent QA of wave 3: a permission with write attribution is not a person.
    [Theory]
    [InlineData("AI")]
    [InlineData("Service")]
    public async Task Cyber_reviews_decisions_and_submissions_need_exactly_one_human_membership(string kind)
    {
        await using var host = Host(); using var client = Client(host); CyberActor(host.Services, actorId, CyberAll); await Token(client); var system = await CyberSystem(client); var root = VesselPath(SeedVessel.Id);
        var control = new CyberControlCommand(Guid.NewGuid(), null, Control1([system])); var draft = new CyberControlCommand(Guid.NewGuid(), null, Control1([system], "FICTIONAL-C2"));
        var saved = await Accepted(client, root + "/cyber-controls", control); saved = await Accepted(client, $"{root}/cyber-controls/{control.Id}/state", new CyberStateCommand(saved.Version, "SUBMIT", null)); var open = await Accepted(client, root + "/cyber-controls", draft);
        var incident = new CyberIncidentCommand(Guid.NewGuid(), null, null, null, Case1()); var reported = await Accepted(client, root + "/cyber-incidents", incident);
        var triage = new CyberIncidentDecisionCommand(reported.Version, "TRIAGE", "UNASSESSED", "UNKNOWN", "UNKNOWN", "FICTIONAL triage reason"); var review = new CyberStateCommand(saved.Version, "APPROVE", "FICTIONAL review reason");
        var settings = host.Services.GetRequiredService<FederationSettings>(); var reviewer = Guid.NewGuid(); CyberActor(host.Services, reviewer, CyberAll); var human = settings.Memberships[0];
        async Task Closed() {
            Assert.Contains("permission_denied", await Refused(client, $"{root}/cyber-controls/{control.Id}/review", review, HttpStatusCode.Forbidden));
            Assert.Contains("permission_denied", await Refused(client, $"{root}/cyber-controls/{draft.Id}/state", new CyberStateCommand(open.Version, "SUBMIT", null), HttpStatusCode.Forbidden));
            Assert.Contains("permission_denied", await Refused(client, $"{root}/cyber-incidents/{incident.Id}/decision", triage, HttpStatusCode.Forbidden));
            Assert.Contains("permission_denied", await Refused(client, $"{root}/cyber-incidents/{incident.Id}/containment", new CyberContainmentCommand(Guid.NewGuid(), reported.Version, system, "MANUAL_OT_TASK", "ISOLATE_MANUALLY", "FICTIONAL rationale"), HttpStatusCode.Forbidden));
            Assert.False((await Read<CyberControlList>(client, root + "/cyber-controls")).CanReview); Assert.False((await Read<CyberIncidentList>(client, root + "/cyber-incidents")).CanDecide);
        }
        settings.Memberships[0] = human with { ActorKind = kind }; await Token(client); await Closed();
        settings.Memberships[0] = human; await Token(client); await Accepted(client, $"{root}/cyber-controls/{control.Id}/review", review);
        var triaged = await Accepted(client, $"{root}/cyber-incidents/{incident.Id}/decision", triage);
        CyberActor(host.Services, actorId, CyberAll); await Token(client); var proposal = new CyberContainmentCommand(Guid.NewGuid(), triaged.Version, system, "MANUAL_OT_TASK", "ISOLATE_MANUALLY", "FICTIONAL rationale");
        var proposed = await Accepted(client, $"{root}/cyber-incidents/{incident.Id}/containment", proposal); var path = $"{root}/cyber-incidents/{incident.Id}/containment/{proposal.Id}/review";
        settings.Memberships[0] = human with { ActorKind = kind }; await Token(client); Assert.Contains("permission_denied", await Refused(client, path, new CyberStateCommand(proposed.Version, "REJECT", "FICTIONAL review reason"), HttpStatusCode.Forbidden));
        settings.Memberships[0] = human; await Token(client); await Accepted(client, path, new CyberStateCommand(proposed.Version, "REJECT", "FICTIONAL review reason"));
    }

    // Independent QA of wave 3: the result is computed for the reader of the page, and a confidential report changes nothing in it.
    [Fact]
    public async Task Readiness_is_computed_with_the_rights_of_each_reader_and_ignores_confidential_reports()
    {
        await using var host = Host(); using var client = Client(host); string[] graph = [.. GraphPermissions.Where(p => !p.StartsWith("directory.", StringComparison.Ordinal))]; string[] safety = [SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission];
        CyberActor(host.Services, actorId, [.. CyberAll, .. graph, .. safety]); await Token(client); var system = await CyberSystem(client); var evidence = await GraphSave(client, "evidence", GraphCommand()); var root = VesselPath(SeedVessel.Id) + "/cyber-controls";
        var control = new CyberControlCommand(Guid.NewGuid(), null, Control1([system]) with { EvidenceIds = [evidence.Id] }); var saved = await Accepted(client, root, control); saved = await Accepted(client, $"{root}/{control.Id}/state", new CyberStateCommand(saved.Version, "SUBMIT", null));
        CyberActor(host.Services, Guid.NewGuid(), [.. CyberAll, .. graph]); await Token(client); await Accepted(client, $"{root}/{control.Id}/review", new CyberStateCommand(saved.Version, "APPROVE", "FICTIONAL review reason"));
        async Task<string> Result(params string[] permissions) {
            CyberActor(host.Services, actorId, permissions); await Token(client);
            var row = Assert.Single((await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_readiness").Rows); return row.State + ":" + string.Join(",", row.Reasons);
        }
        var full = await Result([.. CyberAll, .. graph, .. safety]); Assert.StartsWith("FAIL:CONTROL_NOT_IMPLEMENTED", full, StringComparison.Ordinal); Assert.Contains("EVIDENCE_NOT_VERIFIED", full);
        var noEvidence = await Result(CyberAll); Assert.Contains("EVIDENCE_WITHHELD", noEvidence); Assert.DoesNotContain("EVIDENCE_NOT_VERIFIED", noEvidence);
        var noSource = await Result("cyber.readiness.read"); Assert.Equal("UNKNOWN:" + string.Join(",", ["ASSETS_WITHHELD", "CONTROLS_WITHHELD", "INCIDENTS_WITHHELD", .. CyberReadinessPolicy.ListMissing, "RESTORE_TESTS_WITHHELD"]), noSource);
        CyberActor(host.Services, actorId, [.. CyberAll, .. graph, .. safety]); await Token(client);
        var report = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Confidential, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)) with { Category = "CYBER" }, "IN_APP_FOLLOW_UP")));
        await RiskOk<SafetyEventDto>(await Send(client, SafetyPath($"/{report.Id}/submit"), new SafetyEventSubmitCommand(report.Version, report.Hash)));
        Assert.Equal(full, await Result([.. CyberAll, .. graph, .. safety])); Assert.Equal(noSource, await Result("cyber.readiness.read"));
    }

    [Fact]
    public async Task Cyber_records_are_denied_without_permission_or_vessel_and_an_empty_vessel_is_unknown()
    {
        await using var host = Host(); using var client = Client(host); CyberActor(host.Services, actorId); await Token(client); var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        string[] lists = ["/cyber-assets", "/cyber-controls", "/cyber-incidents"];
        foreach (var list in lists) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + VesselPath(SeedVessel.Id) + list, Ct)).StatusCode);
        foreach (var screen in new[] { "cyber-control", "cyber-readiness" }) await AssertCode(await client.GetAsync($"{CommandPath}{screen}?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        CyberActor(host.Services, actorId, CyberAll.Where(p => p.EndsWith(".read", StringComparison.Ordinal)).ToArray()); await Token(client);
        foreach (var list in lists) {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/" + VesselPath(SeedVessel.Id) + list, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/" + VesselPath(foreign) + list, Ct)).StatusCode);
        }
        await Refused(client, VesselPath(SeedVessel.Id) + "/cyber-assets", new CyberAssetCommand(Guid.NewGuid(), null, System1()), HttpStatusCode.Forbidden);
        await Refused(client, VesselPath(SeedVessel.Id) + "/cyber-incidents", new CyberIncidentCommand(Guid.NewGuid(), null, null, null, Case1()), HttpStatusCode.Forbidden);
        var row = Assert.Single((await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_readiness").Rows); Assert.Equal("UNKNOWN", row.State); Assert.Contains("NO_ASSETS_RECORDED", row.Reasons);
    }

    [Fact]
    public async Task Cyber_fixture_is_add_missing_and_seeds_only_drafts()
    {
        for (var run = 0; run < 2; run++) {
            await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, new("system:cyber-fixture", "System", "cyber-fixture-" + run), administrativeImport: true);
            await using var tx = await db.Database.BeginTransactionAsync(Ct); await CyberRecordFixtures.AddMissingAsync(db, [SeedVessel, Tug], Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db();
        var assets = await check.CyberAssets.ToArrayAsync(Ct); Assert.Equal(2, assets.Count(a => a.VesselId != null)); Assert.All(assets, a => Assert.Null(a.ItOt));
        var controls = await check.CyberControls.ToArrayAsync(Ct); Assert.Equal(2, controls.Length); Assert.All(controls, c => Assert.Equal("DRAFT", c.State)); Assert.Empty(await check.CyberIncidents.ToArrayAsync(Ct));
    }
}
