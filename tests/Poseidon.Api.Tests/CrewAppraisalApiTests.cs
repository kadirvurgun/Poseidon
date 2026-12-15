using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-11 B. FICTIONAL content and synthetic people only.
public sealed partial class DirectoryWorkspaceTests
{
    private const string AppraisalWhy = "FICTIONAL reason of the synthetic person", AppraisalSecret = "FICTIONAL-SECRET-REMARK";
    private static string AppraisalPath(Guid vessel, string suffix = "") => $"crew-appraisals{suffix}?vesselId={vessel}";
    private async Task AppraisalActor(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except([.. CrewAppraisalPolicy.Permissions, "training.plan"]), .. permissions] }; await Token(c);
    }
    private static AppraisalTemplateContent AppraisalQuestions(string overall = "AVERAGE") => new("FICTIONAL template", "FICTIONAL basis", [new(1, "FICTIONAL low"), new(2, "FICTIONAL mid"), new(3, "FICTIONAL high")], [new("WORK", "FICTIONAL work")],
        [new("Q1", "WORK", "FICTIONAL first", true), new("Q2", "WORK", "FICTIONAL second", true), new("Q3", "WORK", "FICTIONAL third", false)], true, [], overall);
    private Task<HttpResponseMessage> TemplateTry(HttpClient c, AppraisalTemplateDto t, string action, string? reason = null) => Send(c, $"appraisal-templates/{t.Id}/steps", new AppraisalTemplateStepCommand(action, t.Version, reason));
    private Task<HttpResponseMessage> AppraisalTry(HttpClient c, CrewAppraisalDto a, string action, string? reason = null, string? comment = null, string? outcome = null, string? witness = null, DateOnly? signed = null) =>
        Send(c, AppraisalPath(a.VesselId, $"/{a.Id}/steps"), new CrewAppraisalStepCommand(action, a.Version, reason, comment, outcome, witness, signed));
    private async Task<CrewAppraisalRow[]> AppraisalRows(HttpClient c) => (await c.GetFromJsonAsync<OperationFleetPage<CrewAppraisalRow>>("/api/v1/crew-appraisals", Ct))!.Items;
    private async Task<CrewAppraisalDto> AppraisalRead(HttpClient c, CrewAppraisalDto a) => (await c.GetFromJsonAsync<CrewAppraisalDto>("/api/v1/" + AppraisalPath(a.VesselId, $"/{a.Id}"), Ct))!;
    private async Task<Guid> AppraisalPerson(string pin) { Assert.True(DailyReferencePin.TryParse(pin, out var p)); await using var db = Db(); return await db.CrewAssignments.AsNoTracking().Where(a => a.Id == p.Id).Select(a => a.PersonId).SingleAsync(Ct); }
    private async Task<AppraisalTemplateDto> ApprovedTemplate(WebApplicationFactory<Program> host, HttpClient c, string code, AppraisalTemplateContent content)
    {
        await AppraisalActor(host.Services, c, Guid.NewGuid(), CrewAppraisalPolicy.TemplateWritePermission); var draft = await RiskOk<AppraisalTemplateDto>(await Send(c, "appraisal-templates", new AppraisalTemplateCreateCommand(Guid.NewGuid(), code, content)));
        var sent = await RiskOk<AppraisalTemplateDto>(await TemplateTry(c, draft, "SUBMIT")); await AppraisalActor(host.Services, c, Guid.NewGuid(), CrewAppraisalPolicy.TemplateApprovePermission); return await RiskOk<AppraisalTemplateDto>(await TemplateTry(c, sent, "APPROVE", AppraisalWhy));
    }

    [Fact]
    [Trait("Requirement", "NP-11")]
    public async Task A_template_is_approved_by_another_person_and_a_new_version_replaces_it()
    {
        await using var host = OfficerHost(); using var c = Client(host); var author = Guid.NewGuid(); string[] both = [CrewAppraisalPolicy.TemplateWritePermission, CrewAppraisalPolicy.TemplateApprovePermission];
        await AppraisalActor(host.Services, c, author, both); var id = Guid.NewGuid(); var code = "FIC-" + id.ToString("N")[..6]; var key = Guid.NewGuid().ToString(); var create = new AppraisalTemplateCreateCommand(id, code, AppraisalQuestions() with { Basis = null });
        var draft = await RiskOk<AppraisalTemplateDto>(await Send(c, "appraisal-templates", create, key)); Assert.Equal(draft.Version, (await RiskOk<AppraisalTemplateDto>(await Send(c, "appraisal-templates", create, key))).Version); Assert.Equal(["basis"], draft.Missing);
        await AssertCode(await TemplateTry(c, draft, "SUBMIT"), (HttpStatusCode)422, "appraisal_template_incomplete");
        var saved = await RiskOk<AppraisalTemplateDto>(await Send(c, $"appraisal-templates/{id}", new AppraisalTemplateSaveCommand(draft.Version, AppraisalQuestions()), update: true)); var sent = await RiskOk<AppraisalTemplateDto>(await TemplateTry(c, saved, "SUBMIT"));
        Assert.DoesNotContain("APPROVE", sent.Steps); await AssertCode(await TemplateTry(c, sent, "APPROVE", AppraisalWhy), HttpStatusCode.Forbidden, "separation_of_duties");
        await AppraisalActor(host.Services, c, Guid.NewGuid(), CrewAppraisalPolicy.TemplateWritePermission); await AssertCode(await TemplateTry(c, sent, "APPROVE", AppraisalWhy), HttpStatusCode.Forbidden, "permission_denied");
        var approver = Guid.NewGuid(); await AppraisalActor(host.Services, c, approver, both); var approved = await RiskOk<AppraisalTemplateDto>(await TemplateTry(c, sent, "APPROVE", AppraisalWhy)); Assert.Equal((CrewAppraisalPolicy.Approved, approver), (approved.State, approved.ApprovedBy!.Value));
        await AssertCode(await Send(c, $"appraisal-templates/{id}", new AppraisalTemplateSaveCommand(approved.Version, AppraisalQuestions()), update: true), HttpStatusCode.Conflict, "invalid_state");

        // A change is a new version with its own approval; the old one stays readable and out of use.
        var second = await ApprovedTemplate(host, c, code, AppraisalQuestions("NONE")); Assert.Equal((2, CrewAppraisalPolicy.Approved), (second.VersionNo, second.State));
        var old = (await c.GetFromJsonAsync<AppraisalTemplateDto>($"/api/v1/appraisal-templates/{id}", Ct))!; Assert.Equal((CrewAppraisalPolicy.Superseded, "AVERAGE"), (old.State, old.Content.Overall));
        await AppraisalActor(host.Services, c, Guid.NewGuid()); await AssertCode(await c.GetAsync("/api/v1/appraisal-templates", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AppraisalActor(host.Services, c, Guid.NewGuid(), CrewAppraisalPolicy.WitnessPermission); await AssertCode(await c.GetAsync("/api/v1/appraisal-templates", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "NP-11")]
    public async Task An_appraisal_is_seen_by_the_person_acknowledged_and_closed_by_somebody_else()
    {
        await using var host = OfficerHost(); using var c = Client(host); var vessel = SeedVessel.Id; var today = DateOnly.FromDateTime(DateTime.UtcNow); DateOnly from = today.AddDays(-60), to = today.AddDays(-1);
        Guid person = Guid.NewGuid(), appraiser = Guid.NewGuid(), reviewer = Guid.NewGuid(), recorder = Guid.NewGuid(), unlinked = Guid.NewGuid(); var pins = new List<string>();
        foreach (var account in new[] { person, appraiser, reviewer, recorder }) { var (pin, _) = await RecordCrew(host.Services, c, from, today.AddDays(90)); await RecordLink(pin, account); pins.Add(pin); }
        var subject = await AppraisalPerson(pins[0]); var template = await ApprovedTemplate(host, c, "FIC-" + Guid.NewGuid().ToString("N")[..6], AppraisalQuestions());
        var create = new CrewAppraisalCreateCommand(Guid.NewGuid(), subject, template.Id, "END_OF_CONTRACT", from, to);

        // Nobody without a confirmed person, nobody for the own person, nobody who did not serve on the vessel in that period.
        await AppraisalActor(host.Services, c, unlinked, CrewAppraisalPolicy.WritePermission); await AssertCode(await Send(c, AppraisalPath(vessel), create), HttpStatusCode.Forbidden, "person_link_required");
        await AppraisalActor(host.Services, c, person, CrewAppraisalPolicy.WritePermission); await AssertCode(await Send(c, AppraisalPath(vessel), create), HttpStatusCode.Forbidden, "separation_of_duties");
        await AppraisalActor(host.Services, c, appraiser); await AssertCode(await Send(c, AppraisalPath(vessel), create), HttpStatusCode.Forbidden, "permission_denied");
        await AppraisalActor(host.Services, c, appraiser, CrewAppraisalPolicy.WritePermission); await AssertCode(await Send(c, AppraisalPath(vessel), create with { PeriodFrom = from.AddYears(-3), PeriodTo = to.AddYears(-3) }), (HttpStatusCode)422, "appraisal_person_not_on_vessel");
        var options = (await c.GetFromJsonAsync<CrewAppraisalOptionsDto>("/api/v1/" + AppraisalPath(vessel, "/options"), Ct))!; Assert.Contains(options.People, p => p.Person.Id == subject); Assert.Contains(options.Templates, t => t.Id == template.Id); Assert.DoesNotContain(options.People, p => pins[1].Contains(p.Person.Id.ToString(), StringComparison.Ordinal));
        var draft = await RiskOk<CrewAppraisalDto>(await Send(c, AppraisalPath(vessel), create)); Assert.Equal(("WITHHELD", (decimal?)null), (draft.Overall!.State, draft.Overall.Value)); await AssertCode(await Send(c, AppraisalPath(vessel), create with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "appraisal_exists");
        await AssertCode(await AppraisalTry(c, draft, "SHARE"), (HttpStatusCode)422, "appraisal_incomplete"); var need = new AppraisalTrainingNeed(Guid.NewGuid(), "FICTIONAL crane course");
        Task<HttpResponseMessage> Save(CrewAppraisalDto a, params AppraisalAnswer[] answers) => Send(c, AppraisalPath(vessel, $"/{a.Id}"), new CrewAppraisalSaveCommand(a.Version, new(answers, [need], AppraisalSecret)), update: true);
        await AssertCode(await Save(draft, new AppraisalAnswer("Q1", 0, null, null)), HttpStatusCode.BadRequest, "invalid_request");
        var saved = await RiskOk<CrewAppraisalDto>(await Save(draft, new("Q1", 3, AppraisalSecret, null), new("Q2", null, null, "FICTIONAL not observed"))); Assert.Equal("WITHHELD", saved.Overall!.State);

        // A draft is the work of the appraiser: the person does not find it, HR sees only that it exists.
        await AppraisalActor(host.Services, c, person); Assert.Empty(await AppraisalRows(c)); await AssertCode(await c.GetAsync("/api/v1/" + AppraisalPath(vessel, $"/{draft.Id}"), Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.DoesNotContain("crew-appraisals", await c.GetStringAsync("/api/v1/workspace", Ct)); var office = Guid.NewGuid(); await AppraisalActor(host.Services, c, office, CrewAppraisalPolicy.ReadPermission); var shell = await AppraisalRead(c, saved); Assert.Null(shell.Content); Assert.Null(shell.Overall);
        await AppraisalActor(host.Services, c, appraiser, CrewAppraisalPolicy.WritePermission); var shared = await RiskOk<CrewAppraisalDto>(await AppraisalTry(c, saved, "SHARE")); await AssertCode(await Save(shared, new AppraisalAnswer("Q1", 1, null, null)), HttpStatusCode.Conflict, "invalid_state");

        // The own person needs no permission. Others, the witness and the reviewer before the acknowledgement read no rating.
        await AppraisalActor(host.Services, c, Guid.NewGuid()); Assert.Empty(await AppraisalRows(c)); await AppraisalActor(host.Services, c, reviewer, CrewAppraisalPolicy.ReviewPermission); Assert.Empty(await AppraisalRows(c));
        await AppraisalActor(host.Services, c, recorder, CrewAppraisalPolicy.WitnessPermission); var seen = await AppraisalRead(c, shared); Assert.Null(seen.Content); Assert.DoesNotContain(AppraisalSecret, System.Text.Json.JsonSerializer.Serialize(seen));
        await AppraisalActor(host.Services, c, person); Assert.Contains("crew-appraisals", await c.GetStringAsync("/api/v1/workspace", Ct)); Assert.DoesNotContain(AppraisalSecret, await c.GetStringAsync("/api/v1/crew-appraisals", Ct)); Assert.True(Assert.Single(await AppraisalRows(c)).Own);
        var own = await AppraisalRead(c, shared); Assert.Equal(AppraisalSecret, own.Content!.Summary); await AssertCode(await AppraisalTry(c, own, "CLOSE"), HttpStatusCode.Conflict, "invalid_state");
        await AssertCode(await AppraisalTry(c, own, "RECORD_PAPER", outcome: CrewAppraisalPolicy.Paper, witness: "FICTIONAL witness", signed: today), HttpStatusCode.Forbidden, "permission_denied");
        var noted = await RiskOk<CrewAppraisalDto>(await AppraisalTry(c, own, "ACKNOWLEDGE", comment: AppraisalSecret)); Assert.Equal((CrewAppraisalPolicy.Self, false), (noted.Acknowledgement!.Kind, noted.Acknowledgement.ByAnother));

        // The appraiser does not review, the person does not review, and a return starts a new acknowledgement.
        await AppraisalActor(host.Services, c, appraiser, CrewAppraisalPolicy.WritePermission, CrewAppraisalPolicy.ReviewPermission); await AssertCode(await AppraisalTry(c, noted, "CLOSE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await AppraisalActor(host.Services, c, person, CrewAppraisalPolicy.ReviewPermission); await AssertCode(await AppraisalTry(c, noted, "CLOSE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await AppraisalActor(host.Services, c, reviewer, CrewAppraisalPolicy.ReviewPermission); var returned = await RiskOk<CrewAppraisalDto>(await AppraisalTry(c, noted, "RETURN", AppraisalWhy)); Assert.Null(returned.Acknowledgement);
        await AppraisalActor(host.Services, c, appraiser, CrewAppraisalPolicy.WritePermission); var fixedOne = await RiskOk<CrewAppraisalDto>(await Save(returned, new("Q1", 3, null, null), new("Q2", 2, null, null))); Assert.Equal(("SHOWN", 2.5m), (fixedOne.Overall!.State, fixedOne.Overall.Value!.Value));
        var again = await RiskOk<CrewAppraisalDto>(await AppraisalTry(c, fixedOne, "SHARE"));

        // Without an own account the person signs on paper. Somebody else records it, and it is never shown as an act of the person.
        await AppraisalActor(host.Services, c, recorder, CrewAppraisalPolicy.WitnessPermission); await AssertCode(await AppraisalTry(c, again, "RECORD_PAPER", outcome: "SELF", witness: "FICTIONAL witness", signed: today), HttpStatusCode.BadRequest, "invalid_request");
        var paper = await RiskOk<CrewAppraisalDto>(await AppraisalTry(c, again, "RECORD_PAPER", outcome: CrewAppraisalPolicy.Paper, witness: "FICTIONAL witness", signed: today)); Assert.Equal((CrewAppraisalPolicy.Paper, true, recorder), (paper.Acknowledgement!.Kind, paper.Acknowledgement.ByAnother, paper.Acknowledgement.RecordedBy));
        await AppraisalActor(host.Services, c, recorder, CrewAppraisalPolicy.WitnessPermission, CrewAppraisalPolicy.ReviewPermission); await AssertCode(await AppraisalTry(c, paper, "CLOSE"), HttpStatusCode.Forbidden, "separation_of_duties");
        string crew; await using (var db = Db()) crew = string.Join('|', await db.CrewAssignments.AsNoTracking().Where(a => a.PersonId == subject).Select(a => a.Revision + a.Status).ToArrayAsync(Ct));
        await AppraisalActor(host.Services, c, reviewer, CrewAppraisalPolicy.ReviewPermission); var closed = await RiskOk<CrewAppraisalDto>(await AppraisalTry(c, paper, "CLOSE")); Assert.Equal((CrewAppraisalPolicy.Closed, reviewer), (closed.State, closed.ReviewerId!.Value)); Assert.Empty(closed.Steps);

        // A planner turns the need into a planned item, once. Nothing else about the person changed.
        var plan = AppraisalPath(vessel, $"/{closed.Id}/training-needs/{need.Id}/plan"); await AssertCode(await Send(c, plan, new CrewAppraisalTrainingCommand(closed.Version, null)), HttpStatusCode.Forbidden, "permission_denied");
        await AppraisalActor(host.Services, c, office, CrewAppraisalPolicy.ReadPermission, "training.plan"); var planned = await RiskOk<CrewAppraisalDto>(await Send(c, plan, new CrewAppraisalTrainingCommand(closed.Version, null))); await AssertCode(await Send(c, plan, new CrewAppraisalTrainingCommand(closed.Version, null)), HttpStatusCode.Conflict, "appraisal_training_planned");
        await using var read = Db(); var item = await read.HrTrainingPlanItems.AsNoTracking().SingleAsync(i => i.Id == Assert.Single(planned.Plans).ItemId, Ct); Assert.Equal((subject, HrTrainingPlanPolicy.Planned, (DateOnly?)null), (item.PersonId, item.State, item.DueDate));
        Assert.Equal(crew, string.Join('|', await read.CrewAssignments.AsNoTracking().Where(a => a.PersonId == subject).Select(a => a.Revision + a.Status).ToArrayAsync(Ct)));
        // Neither the audit values nor the search know a remark, a comment or a witness.
        var audit = string.Join('\n', await read.AuditEvents.AsNoTracking().Where(e => e.ResourceId == closed.Id).Select(e => e.ChangeSummary).ToArrayAsync(Ct)); Assert.NotEmpty(audit); Assert.DoesNotContain("FICTIONAL", audit); Assert.DoesNotContain(subject.ToString(), audit);
        await AppraisalActor(host.Services, c, office, CrewAppraisalPolicy.ReadPermission, "workspace.search"); var found = await c.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/workspace/search?q=SECRET", Ct); Assert.Equal(0, found.GetProperty("items").GetArrayLength());

        // The database itself keeps a closed appraisal and its history.
        await using var connection = new Npgsql.NpgsqlConnection(postgres.GetConnectionString()); await connection.OpenAsync(Ct);
        foreach (var sql in new[] { "UPDATE hr.\"CrewAppraisals\" SET \"ContentJson\" = '{}' WHERE \"Id\" = $1", "UPDATE hr.\"CrewAppraisals\" SET \"State\" = 'SHARED' WHERE \"Id\" = $1", "UPDATE hr.\"CrewAppraisals\" SET \"ReviewerId\" = \"AppraiserId\" WHERE \"Id\" = $1", "DELETE FROM hr.\"CrewAppraisals\" WHERE \"Id\" = $1",
            "UPDATE hr.\"CrewAppraisalRevisions\" SET \"Comment\" = 'changed later on' WHERE \"AppraisalId\" = $1", "DELETE FROM hr.\"CrewAppraisalTrainings\" WHERE \"AppraisalId\" = $1" })
        { await using var command = new Npgsql.NpgsqlCommand(sql, connection); command.Parameters.Add(new() { Value = closed.Id }); await Assert.ThrowsAsync<Npgsql.PostgresException>(() => command.ExecuteNonQueryAsync(Ct)); }
        var foreign = seed.Vessels.First(v => v.TenantId != seed.Tenants[0].Id).Id; await AssertCode(await c.GetAsync("/api/v1/" + AppraisalPath(foreign, $"/{closed.Id}"), Ct), HttpStatusCode.NotFound, "resource_not_found");
    }
}
