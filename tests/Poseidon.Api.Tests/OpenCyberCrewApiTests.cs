using System.Net;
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

// OPEN-CYBER-CREW on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string StepReason = "FICTIONAL reason of the step";
    private sealed class CyberStepClock : TimeProvider { public TimeSpan Ahead { get; set; } public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Ahead; }
    private static RuleAnswer[] StepAnswers(CompanyRuleDto rule, string answer, params string[] areas) => [.. rule.Content.Items.Where(i => areas.Length == 0 || areas.Contains(i.Area)).Select(i => new RuleAnswer(i.Key, answer, null))];
    private static string[] EvidenceRights => [.. GraphPermissions.Where(p => !p.StartsWith("directory.", StringComparison.Ordinal))];

    [Fact]
    [Trait("Requirement", "OPEN-CYBER-CREW")]
    public async Task A_cyber_case_runs_to_the_end_only_with_the_approved_rules_and_another_person_for_each_decision()
    {
        var clock = new CyberStepClock(); await using var host = Host().WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); })); using var client = Client(host);
        Guid author = actorId, lead = Guid.NewGuid(), master = Guid.NewGuid(); async Task As(Guid person, params string[] more) { CyberActor(host.Services, person, [.. CyberAll, .. more]); await Token(client); }
        await As(author); var system = await CyberSystem(client); var path = VesselPath(SeedVessel.Id) + "/cyber-incidents"; var command = new CyberIncidentCommand(Guid.NewGuid(), null, null, null, Case1(system)); var saved = await Accepted(client, path, command); var item = $"{path}/{command.Id}";
        CyberIncidentDecisionCommand triage(Guid? rule, string severity = "HIGH") => new(saved.Version, "TRIAGE", severity, "POTENTIAL", "UNKNOWN", StepReason, rule);
        CyberIncidentDecisionCommand decide(string action) => new(saved.Version, action, null, null, null, StepReason);
        await As(lead); Assert.Contains("severity_policy_missing", await Refused(client, item + "/decision", triage(null), HttpStatusCode.Conflict));
        var scale = await OpenRule(client, host.Services, CompanyRulePolicy.CyberSeverity); Assert.Equal(scale.Id, (await Read<CyberIncidentList>(client, path)).SeverityScale!.Id);
        Assert.Contains("rule_changed", await Refused(client, item + "/decision", triage(Guid.NewGuid()), HttpStatusCode.Conflict)); saved = await Accepted(client, item + "/decision", triage(scale.Id));
        Assert.Equal(("HIGH", (Guid?)scale.Id), ((await Read<CyberIncidentView>(client, item)).Incident.Severity, (await Read<CyberIncidentView>(client, item)).Incident.SeverityRule?.Id));

        // An OT system: the measure, the authorisation on board, the approval and the check of the effect are separate records.
        await As(author); var proposal = new CyberContainmentCommand(Guid.NewGuid(), saved.Version, system, "MANUAL_OT_TASK", "ISOLATE_MANUALLY", "FICTIONAL containment rationale"); var step = await Accepted(client, item + "/containment", proposal); var measure = $"{item}/containment/{proposal.Id}";
        var method = await OpenRule(client, host.Services, CompanyRulePolicy.CyberResponse); var closing = await OpenRule(client, host.Services, CompanyRulePolicy.CyberClosure, CompanyRuleFixtures.Example(CompanyRulePolicy.CyberClosure) with { ValidityMinutes = 5 });
        CyberOtAuthorizationCommand onBoard(string answer = "YES") => new(step.Version, method.Id, StepAnswers(method, answer, CompanyRulePolicy.OtAuthorisation), StepReason);
        CyberContainmentReviewCommand review(string action, bool rule = true) => new(step.Version, action, StepReason, rule ? method.Id : null, rule ? StepAnswers(method, "YES", CompanyRulePolicy.Containment) : null);
        Assert.Contains("separation_of_duties", await Refused(client, measure + "/ot-authorization", onBoard(), HttpStatusCode.Forbidden));
        await As(lead); Assert.Contains("operational_authorization_missing", await Refused(client, measure + "/review", review("AUTHORIZE"), HttpStatusCode.Conflict));
        CyberActor(host.Services, master, [.. CyberAll.Except(["cyber.ot.authorize"])]); await Token(client); Assert.Contains("permission_denied", await Refused(client, measure + "/ot-authorization", onBoard(), HttpStatusCode.Forbidden));
        await As(master); Assert.Contains("cyber_questions_open", await Refused(client, measure + "/ot-authorization", onBoard("UNKNOWN"), HttpStatusCode.UnprocessableEntity)); step = await Accepted(client, measure + "/ot-authorization", onBoard());
        Assert.Contains("separation_of_duties", await Refused(client, measure + "/review", review("AUTHORIZE"), HttpStatusCode.Forbidden));
        await As(lead); step = await Accepted(client, measure + "/review", review("AUTHORIZE"));
        await As(author); CyberContainmentEffectCommand effect(DateTimeOffset at) => new(step.Version, at, "OBSERVED", "FICTIONAL the system is off");
        Assert.Contains("containment_authorization_not_valid", await Refused(client, measure + "/effect", effect(clock.GetUtcNow().AddHours(-2)), HttpStatusCode.Conflict)); step = await Accepted(client, measure + "/effect", effect(clock.GetUtcNow()));
        Assert.Contains("separation_of_duties", await Refused(client, measure + "/review", review("CONFIRM_EFFECT", false), HttpStatusCode.Forbidden));
        CyberIncidentStepCommand prepare(string action, string answer = "YES", string? privacy = null) => new(saved.Version, action, closing.Id, StepAnswers(closing, answer, CyberIncidentPolicy.Areas(action)), privacy, StepReason);
        async Task Reload() => saved = saved with { Version = (await Read<CyberIncidentView>(client, item)).Incident.Version };
        await Reload(); Assert.Contains("containment_open", await Refused(client, item + "/step", prepare("RECORD_RESTORATION"), HttpStatusCode.Conflict)); await As(lead); await Accepted(client, measure + "/review", review("CONFIRM_EFFECT", false));
        var shown = Assert.Single((await Read<CyberIncidentView>(client, item)).Containments); Assert.Equal(("VERIFIED", "NOT_SENT", "OBSERVED", (Guid?)method.Id, (Guid?)method.Id), (shown.State, shown.Delivery, shown.EffectState, shown.Rule?.Id, shown.OtRule?.Id));

        await As(author); Assert.Contains("cyber_questions_open", await Refused(client, item + "/step", prepare("RECORD_RESTORATION", "UNKNOWN"), HttpStatusCode.UnprocessableEntity)); saved = await Accepted(client, item + "/step", prepare("RECORD_RESTORATION"));
        Assert.Contains("separation_of_duties", await Refused(client, item + "/decision", decide("ACCEPT_RESTORATION"), HttpStatusCode.Forbidden));
        await As(lead); saved = await Accepted(client, item + "/decision", decide("ACCEPT_RESTORATION") with { RuleId = closing.Id });
        await As(author); Assert.Contains("monitoring_period_open", await Refused(client, item + "/step", prepare("REQUEST_CLOSURE", privacy: "NONE_IDENTIFIED"), HttpStatusCode.Conflict)); clock.Ahead = TimeSpan.FromMinutes(6);
        // The personal data question needs a decision: "unknown" does not close a case.
        Assert.Contains("validation_failed", await Refused(client, item + "/step", prepare("REQUEST_CLOSURE", privacy: "UNKNOWN"), HttpStatusCode.BadRequest)); saved = await Accepted(client, item + "/step", prepare("REQUEST_CLOSURE", privacy: CyberIncidentPolicy.PrivacyDecisions[0]));
        await using (var early = Db()) await Assert.ThrowsAsync<Npgsql.PostgresException>(() => early.Database.ExecuteSqlAsync($"""UPDATE cyber."CyberIncidents" SET "State"='CLOSED' WHERE "Id"={command.Id}""", Ct));
        // After a return the same person still cannot confirm, and the record goes on.
        await As(lead); saved = await Accepted(client, item + "/decision", decide("RETURN")); await As(author); saved = await Accepted(client, item + "/step", prepare("REQUEST_CLOSURE", privacy: CyberIncidentPolicy.PrivacyDecisions[0]));
        Assert.Contains("separation_of_duties", await Refused(client, item + "/decision", decide("CLOSE") with { RuleId = closing.Id }, HttpStatusCode.Forbidden)); await As(lead); saved = await Accepted(client, item + "/decision", decide("CLOSE") with { RuleId = closing.Id });
        Assert.Contains("invalid_transition", await Refused(client, path, command with { ExpectedVersion = saved.Version, Reason = "FICTIONAL late correction" }, HttpStatusCode.Conflict));
        saved = await Accepted(client, item + "/decision", decide("REOPEN") with { Cause = "NEW_EVIDENCE" }); var view = await Read<CyberIncidentView>(client, item); Assert.Equal("TRIAGED", view.Incident.State); Assert.True(Assert.Single(view.Containments).CaseCorrected);
        await using var db = Db(); await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE cyber."CyberContainments" SET "OtReason"='FICTIONAL rewritten text' WHERE "Id"={proposal.Id}""", Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == command.Id || e.ResourceId == proposal.Id).ToArrayAsync(Ct)));
    }

    [Fact]
    [Trait("Requirement", "OPEN-CYBER-CREW")]
    public async Task No_containment_needs_evidence_and_every_changed_rule_leaves_a_way_out()
    {
        await using var host = Host(); using var client = Client(host); Guid author = actorId, lead = Guid.NewGuid(); async Task As(Guid person) { CyberActor(host.Services, person, [.. CyberAll, .. EvidenceRights]); await Token(client); }
        await As(author); var path = VesselPath(SeedVessel.Id) + "/cyber-incidents"; var command = new CyberIncidentCommand(Guid.NewGuid(), null, null, null, Case1()); var saved = await Accepted(client, path, command); var item = $"{path}/{command.Id}"; var evidence = await GraphSave(client, "evidence", GraphCommand());
        var scale = await OpenRule(client, host.Services, CompanyRulePolicy.CyberSeverity); var method = await OpenRule(client, host.Services, CompanyRulePolicy.CyberResponse); var closing = await OpenRule(client, host.Services, CompanyRulePolicy.CyberClosure);
        async Task<CrewCommandOutcome> Triaged() => await Accepted(client, item + "/decision", new CyberIncidentDecisionCommand(saved.Version, "TRIAGE", "LOW", "POTENTIAL", "POSSIBLE", StepReason, scale.Id));
        CyberIncidentDecisionCommand none(CompanyRuleDto rule, string answer = "YES") => new(saved.Version, "NO_CONTAINMENT", null, null, null, StepReason, rule.Id, StepAnswers(rule, answer, CompanyRulePolicy.NoContainment));
        await As(lead); saved = await Triaged(); Assert.Contains("required_evidence_missing", await Refused(client, item + "/decision", none(method), HttpStatusCode.Conflict));
        await As(author); saved = await Accepted(client, path, command with { ExpectedVersion = saved.Version, Reason = "FICTIONAL evidence added", Content = Case1() with { EvidenceIds = [evidence.Id] } });
        await As(lead); saved = await Triaged(); Assert.Contains("cyber_questions_open", await Refused(client, item + "/decision", none(method, "NO"), HttpStatusCode.UnprocessableEntity)); saved = await Accepted(client, item + "/decision", none(method));
        // A new method makes the old answer worthless; the case is answered again and goes on.
        CyberIncidentStepCommand restored() => new(saved.Version, "RECORD_RESTORATION", closing.Id, StepAnswers(closing, "YES", CompanyRulePolicy.RestorationAreas), null, StepReason);
        var newer = await OpenRule(client, host.Services, CompanyRulePolicy.CyberResponse, method.Content with { Title = "FICTIONAL second method" }); await As(author); Assert.Contains("containment_missing", await Refused(client, item + "/step", restored(), HttpStatusCode.Conflict));
        await As(lead); saved = await Triaged(); saved = await Accepted(client, item + "/decision", none(newer)); await As(author); saved = await Accepted(client, item + "/step", restored());
        // A new closing rule stops the acceptance; the return does not depend on it.
        await OpenRule(client, host.Services, CompanyRulePolicy.CyberClosure, closing.Content with { Title = "FICTIONAL second closing rule" }); await As(lead);
        Assert.Contains("rule_changed", await Refused(client, item + "/decision", new CyberIncidentDecisionCommand(saved.Version, "ACCEPT_RESTORATION", null, null, null, StepReason, closing.Id), HttpStatusCode.Conflict));
        await Accepted(client, item + "/decision", new CyberIncidentDecisionCommand(saved.Version, "RETURN", null, null, null, StepReason));
    }

    [Fact]
    [Trait("Requirement", "OPEN-CYBER-CREW")]
    public async Task A_restore_test_counts_only_after_another_person_and_never_replaces_the_missing_controls()
    {
        await using var host = Host(); using var client = Client(host); Guid author = actorId, checker = Guid.NewGuid(); CyberActor(host.Services, author, CyberAll); await Token(client); var system = await CyberSystem(client); var path = VesselPath(SeedVessel.Id) + "/cyber-restore-tests"; var end = DateTimeOffset.UtcNow.AddDays(-1);
        CyberRestoreContent content(int minutes) => new("FICTIONAL restore on board", end.AddMinutes(-900), end.AddMinutes(-minutes), end.AddMinutes(-minutes), end, end.AddMinutes(-minutes - 30), null, "PASS", "COMPLETE"); var command = new CyberRestoreCommand(Guid.NewGuid(), system, content(120));
        Assert.Contains("validation_failed", await Refused(client, path, command with { Content = content(120) with { CompletedAt = DateTimeOffset.UtcNow.AddDays(1) } }, HttpStatusCode.BadRequest)); Assert.Contains("linked_resource_unavailable", await Refused(client, path, command with { AssetId = Guid.NewGuid() }, HttpStatusCode.BadRequest));
        var saved = await Accepted(client, path, command); async Task<CyberRestoreDto> Shown(Guid id) => (await Read<CyberRestoreList>(client, path)).Items.Single(t => t.Id == id); Assert.Equal("UNKNOWN", (await Shown(command.Id)).Outcome);
        Assert.Equal("UNKNOWN", Assert.Single((await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_readiness").Rows).State); Assert.Equal(CommandDashboards.NotConfigured, (await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_requirements").State);
        var list = await OpenRule(client, host.Services, CompanyRulePolicy.CyberControls); CyberStateCommand check(string action = "VERIFY") => new(saved.Version, action, StepReason);
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/{command.Id}/review", check(), HttpStatusCode.Forbidden)); Assert.Equal("UNKNOWN", (await Shown(command.Id)).Outcome);
        CyberActor(host.Services, checker, CyberAll); await Token(client); await Accepted(client, $"{path}/{command.Id}/review", check()); Assert.Equal(("VERIFIED", "PASS"), ((await Shown(command.Id)).State, (await Shown(command.Id)).Outcome));
        // A good restore test is one point. The controls are still missing, so the ship stays unknown and the list shows no covered entry.
        var screen = await Command(client, "cyber-readiness", SeedVessel.Id); var row = Assert.Single(screen.Sections.Single(s => s.Key == "cyber_readiness").Rows); Assert.Equal("UNKNOWN", row.State); Assert.Contains("REQUIRED_CONTROL_MISSING", row.Reasons); Assert.DoesNotContain("RESTORE_TEST_MISSING", row.Reasons);
        var coverage = screen.Sections.Single(s => s.Key == "cyber_requirements").Coverage!; Assert.Equal((0, 2, list.Id), (coverage.Covered, coverage.Required, coverage.Rule.Id));
        // A newer test that missed the target fails the ship at once, also before it is checked; a returned one does not count.
        var slow = command with { Id = Guid.NewGuid(), Content = content(600) with { CompletedAt = end.AddMinutes(1) } }; saved = await Accepted(client, path, slow); Assert.Equal("FAIL", (await Shown(slow.Id)).Outcome);
        Assert.Equal("FAIL", Assert.Single((await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_readiness").Rows).State); CyberActor(host.Services, author, CyberAll); await Token(client); await Accepted(client, $"{path}/{slow.Id}/review", check("RETURN"));
        Assert.Equal("UNKNOWN", Assert.Single((await Command(client, "cyber-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "cyber_readiness").Rows).State);
        await using var db = Db(); foreach (var sql in new[] { """UPDATE cyber."CyberRestoreTests" SET "ContentJson"='{}'""", """DELETE FROM cyber."CyberRestoreTests" """, """TRUNCATE cyber."CyberRestoreTests" CASCADE""" }) await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, Ct));
    }

    [Fact]
    [Trait("Requirement", "OPEN-CYBER-CREW")]
    public async Task Coverage_is_shown_only_for_an_approved_list_and_an_unverified_record_covers_nothing()
    {
        await using var host = Host(); using var client = Client(host); ReportingActor(host.Services, ["certificate.read", "certificate.write", .. EvidenceRights]); await Token(client);
        async Task<CommandSectionDto> Section(string screen, string key) => (await Command(client, screen, SeedVessel.Id)).Sections.Single(s => s.Key == key);
        foreach (var (screen, key) in new[] { ("cert-document-register", "required_certificates"), ("evidence-quality", "evidence_set") }) {
            var empty = await Section(screen, key); Assert.Equal((CommandDashboards.NotConfigured, RequirementCoverage.ListNotApproved, (int?)null, (CommandCoverageDto?)null), (empty.State, empty.Reason, empty.Total, empty.Coverage));
        }
        var today = DateOnly.FromDateTime(DateTime.UtcNow); await DatedCertificate(client, "FICTIONAL safety certificate", today.AddYears(-1), today.AddYears(1));
        var list = await OpenRule(client, host.Services, CompanyRulePolicy.Certificates, CompanyRuleFixtures.Example(CompanyRulePolicy.Certificates) with { Items = [new("FIC-SAFETY", "FICTIONAL safety certificate", "ALL_VESSELS", null, null), new("FIC-OTHER", "FICTIONAL other certificate", "ALL_VESSELS", null, null)] });
        var section = await Section("cert-document-register", "required_certificates"); Assert.Equal((0, 2, list.Id), (section.Coverage!.Covered, section.Coverage.Required, section.Coverage.Rule.Id)); Assert.Equal("NOT_RECORDED", section.Rows.Single(r => r.Reference == "FIC-OTHER").State); Assert.NotEqual("NOT_RECORDED", section.Rows.Single(r => r.Reference == "FIC-SAFETY").State);
        var control = await GraphSave(client, "controls", GraphCommand(content: new(Title: "FICTIONAL drill control"))); await GraphSave(client, "evidence", GraphCommand(content: new(Title: "FICTIONAL drill record")) with { Links = [new("Control", control.Id, control.Revision, control.Version)] });
        await OpenRule(client, host.Services, CompanyRulePolicy.Evidence); section = await Section("evidence-quality", "evidence_set"); Assert.Equal((0, 2), (section.Coverage!.Covered, section.Coverage.Required)); Assert.NotEqual("NOT_RECORDED", section.Rows.Single(r => r.Reference == "FIC-DRILL").State); Assert.Contains("CONTROL_NOT_RECORDED", section.Rows.Single(r => r.Reference == "FIC-INSPECTION").Reasons);
    }

    [Fact]
    [Trait("Requirement", "OPEN-CYBER-CREW")]
    public async Task A_rotation_is_approved_and_applied_once_and_creates_one_new_assignment()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); Guid author = actorId, editor = Guid.NewGuid(), approver = Guid.NewGuid(), person = Guid.NewGuid(), current = Guid.NewGuid(); async Task As(Guid who) { CrewPlanningActor(host.Services, who, [.. CrewPlanningAll, CrewRotationPolicy.ApplyPermission]); await Token(client); }
        await using (var arrange = Db()) {
            // A finished duty on another vessel: nothing about this person is known on the proposed vessel.
            arrange.Persons.Add(new() { TenantId = SeedVessel.TenantId, Id = person, Provenance = "SyntheticUnverified" }); await arrange.SaveChangesAsync(Ct);
            var duty = new CrewAssignment { TenantId = SeedVessel.TenantId, Id = current, VesselId = Tug.Id, PersonId = person, From = new(2026, 1, 1), To = new(2026, 6, 1), Provenance = "SyntheticUnverified" }; arrange.CrewAssignments.Add(duty); arrange.CrewAssignmentRevisions.Add(duty.Snapshot(DateTimeOffset.UtcNow)); await arrange.SaveChangesAsync(Ct);
        }
        await As(author); var path = CrewBase + "/rotation-plans"; var plan = new RotationPlanCommand(Guid.NewGuid(), null, person, current, null, SeedVessel.Id, "TRANSFER", new(2027, 1, 10), new(2027, 1, 10), new(2027, 5, 10), null, null); var item = $"{path}/{plan.Id}"; var saved = await Accepted(client, path, plan);
        await As(editor); saved = await Accepted(client, path, plan with { ExpectedVersion = saved.Version, ProposedTo = new(2027, 5, 20) }); saved = await Accepted(client, item + "/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        RotationApprovalCommand approval(CompanyRuleDto? rule, string answer = "YES", params string[] accepted) => new(saved.Version, rule?.Id ?? Guid.NewGuid(), rule == null ? [] : StepAnswers(rule, answer), accepted, StepReason); string[] both = [CompanyRulePolicy.Suitability, CompanyRulePolicy.Travel];
        await As(approver); Assert.Contains("handover_rule_missing", await Refused(client, item + "/approval", approval(null), HttpStatusCode.Conflict));
        var strict = await OpenRule(client, host.Services, CompanyRulePolicy.CrewHandover, CompanyRuleFixtures.Example(CompanyRulePolicy.CrewHandover) with { AcceptableAreas = [] }); Assert.Contains("rotation_source_unknown", await Refused(client, item + "/approval", approval(strict, "YES", both), HttpStatusCode.Conflict));
        var rule = await OpenRule(client, host.Services, CompanyRulePolicy.CrewHandover);
        foreach (var who in new[] { author, editor }) { await As(who); Assert.Contains("separation_of_duties", await Refused(client, item + "/approval", approval(rule, "YES", both), HttpStatusCode.Forbidden)); Assert.Equal("separation_of_duties", (await Read<RotationPlanDetail>(client, item)).Steps.Single(s => s.Action == "APPROVE").Refusal); }
        await As(approver); Assert.All((await Read<RotationPlanDetail>(client, item)).Sources, s => Assert.Equal("UNKNOWN", s.State)); Assert.Contains("evidence_changed", await Refused(client, item + "/approval", approval(rule, "YES", CompanyRulePolicy.Travel), HttpStatusCode.Conflict));
        Assert.Contains("handover_questions_open", await Refused(client, item + "/approval", approval(rule, "UNKNOWN", both), HttpStatusCode.Conflict)); saved = await Accepted(client, item + "/approval", approval(rule, "YES", both));
        // A newer rule makes the approval unusable; the plan is taken back, submitted and approved again.
        rule = await OpenRule(client, host.Services, CompanyRulePolicy.CrewHandover, rule.Content with { Title = "FICTIONAL second handover rule" }); await As(approver); Assert.Contains("rule_changed", await Refused(client, item + "/application", new RotationApplyCommand(saved.Version), HttpStatusCode.Conflict));
        await As(editor); saved = await Accepted(client, item + "/state", new CrewPlanningStateCommand(saved.Version, "REVISE", StepReason)); saved = await Accepted(client, item + "/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null)); await As(approver); saved = await Accepted(client, item + "/approval", approval(rule, "YES", both));
        CrewPlanningActor(host.Services, approver, CrewPlanningAll); await Token(client); Assert.Contains("permission_denied", await Refused(client, item + "/application", new RotationApplyCommand(saved.Version), HttpStatusCode.Forbidden));
        await As(approver); saved = await Accepted(client, item + "/application", new RotationApplyCommand(saved.Version)); Assert.Contains("invalid_transition", await Refused(client, item + "/application", new RotationApplyCommand(saved.Version), HttpStatusCode.Conflict));
        var detail = await Read<RotationPlanDetail>(client, item); Assert.Equal("APPLIED", detail.Plan.State); Assert.Equal(["APPLY", "APPROVE", "SUBMIT", "REVISE", "APPROVE", "SUBMIT", "SAVE", "SAVE"], detail.History.Select(r => r.Action));
        await using var db = Db(); var all = await db.CrewAssignments.Where(a => a.PersonId == person).ToArrayAsync(Ct); Assert.Equal(2, all.Length); var added = all.Single(a => a.Id == detail.AssignmentId);
        Assert.Equal((SeedVessel.Id, (Guid?)SeedVessel.Id, (DateOnly?)new DateOnly(2027, 1, 10), (DateOnly?)new DateOnly(2027, 5, 20)), (added.VesselId, added.PositionId, added.From, added.To)); Assert.Equal((DateOnly?)new DateOnly(2026, 6, 1), all.Single(a => a.Id == current).To);
        foreach (var sql in new[] { """UPDATE crew."RotationPlans" SET "State"='DRAFT'""", """UPDATE crew."RotationPlanRevisions" SET "Reason"='FICTIONAL rewritten'""", """DELETE FROM crew."RotationPlanRevisions" """, """TRUNCATE crew."RotationPlanRevisions" CASCADE""" }) await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == plan.Id).ToArrayAsync(Ct)));
    }
}
