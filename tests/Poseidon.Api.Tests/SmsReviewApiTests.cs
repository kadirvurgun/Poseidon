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

// NP-11, ISM Code 5.1.5. FICTIONAL content and synthetic people only.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] SmsAll = [SmsReviewPolicy.ReadPermission, SmsReviewPolicy.WritePermission, SmsReviewPolicy.DpaPermission, SmsReviewPolicy.VerifyPermission];
    private const string SmsWhy = "FICTIONAL reason of the synthetic person";
    private static string SmsPath(Guid vessel, string suffix = "") => $"sms-reviews{suffix}?vesselId={vessel}";
    // appointed: the vessel this person is Master of, as the operator appoints it.
    private async Task SmsActor(IServiceProvider services, HttpClient c, Guid actor, Guid? appointed, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0]; var now = DateTimeOffset.UtcNow;
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", TugOperationsAuthorities = [], Permissions = [.. m.Permissions.Except(SmsAll), .. permissions],
            DepartureAuthorities = appointed is { } vessel ? [new(Guid.NewGuid(), vessel, Guid.Parse(m.RoleReferences![0]), "Master", "FICTIONAL synthetic appointment; not operational", now.AddDays(-1), now.AddDays(30))] : [] };
        await Token(c);
    }
    private static SmsReviewContent SmsContent(params SmsReviewRecommendation[] recommendations) => new(new(2026, 1, 1), new(2026, 6, 30), [.. SmsReviewPolicy.Sections.Select(s => new SmsReviewSection(s, "EFFECTIVE", null, null))], [], recommendations, [], "FICTIONAL conclusion of the Master");
    private async Task<SmsReviewDto> SmsStep(HttpClient c, SmsReviewDto r, string action, string? reason = null) => await RiskOk<SmsReviewDto>(await SmsTry(c, r, action, reason));
    private Task<HttpResponseMessage> SmsTry(HttpClient c, SmsReviewDto r, string action, string? reason = null) => Send(c, SmsPath(r.VesselId, $"/{r.Id}/steps"), new SmsReviewStepCommand(action, r.Version, reason));
    private Task<HttpResponseMessage> SmsAnswer(HttpClient c, SmsReviewDto r, Guid recommendation, string action, Guid? owner = null, DateOnly? due = null, Guid? drill = null) =>
        Send(c, SmsPath(r.VesselId, $"/{r.Id}/recommendations/{recommendation}/steps"), new SmsReviewRecommendationCommand(action, r.Actions.Single(a => a.Id == recommendation).Version, SmsWhy, owner, due, null, drill == null ? null : "DRILL", drill));
    private async Task<SmsReviewDueRow> SmsDue(HttpClient c, Guid vessel) => Assert.Single((await c.GetFromJsonAsync<OperationFleetPage<SmsReviewDueRow>>("/api/v1/" + SmsPath(vessel, "/due"), Ct))!.Items);

    [Fact]
    [Trait("Requirement", "NP-11")]
    public async Task The_appointed_Master_reviews_the_DPA_answers_and_another_person_closes_the_recommendation()
    {
        await using var host = OfficerHost(); using var c = Client(host); var vessel = SeedVessel.Id; var master = Guid.NewGuid(); var dpa = Guid.NewGuid(); var owner = Guid.NewGuid(); var verifier = Guid.NewGuid(); var today = DateOnly.FromDateTime(DateTime.UtcNow);
        string[] write = [SmsReviewPolicy.ReadPermission, SmsReviewPolicy.WritePermission], office = [SmsReviewPolicy.ReadPermission, SmsReviewPolicy.DpaPermission];
        var recommendation = new SmsReviewRecommendation(Guid.NewGuid(), "ISM_8", "FICTIONAL send the list after a change", null, null); var second = recommendation with { Id = Guid.NewGuid(), Text = "FICTIONAL second proposal" };

        // Every permission without the appointment is not enough: shore staff never write for the Master.
        var create = new SmsReviewCreateCommand(Guid.NewGuid(), SmsReviewContent.Empty);
        await SmsActor(host.Services, c, dpa, null, SmsAll); await AssertCode(await Send(c, SmsPath(vessel), create), HttpStatusCode.Forbidden, "master_appointment_required");
        await SmsActor(host.Services, c, master, Guid.NewGuid(), SmsAll); await AssertCode(await Send(c, SmsPath(vessel), create), HttpStatusCode.Forbidden, "master_appointment_required");
        await SmsActor(host.Services, c, master, vessel, SmsReviewPolicy.ReadPermission); await AssertCode(await Send(c, SmsPath(vessel), create), HttpStatusCode.Forbidden, "permission_denied");

        await SmsActor(host.Services, c, master, vessel, write); var key = Guid.NewGuid().ToString(); var draft = await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel), create, key));
        Assert.Equal(draft.Version, (await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel), create, key))).Version); Assert.Equal("NO_INTERVAL", (await SmsDue(c, vessel)).DueState);
        await AssertCode(await SmsTry(c, draft, "SUBMIT"), (HttpStatusCode)422, "sms_review_incomplete");
        var strange = SmsContent(recommendation) with { Evidence = [new("DRILL", Guid.NewGuid(), null, null)] };
        await AssertCode(await Send(c, SmsPath(vessel, $"/{draft.Id}"), new SmsReviewSaveCommand(draft.Version, strange), update: true), (HttpStatusCode)422, "unresolved_reference");
        var saved = await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel, $"/{draft.Id}"), new SmsReviewSaveCommand(draft.Version, SmsContent(recommendation, second)), update: true));
        await AssertCode(await Send(c, SmsPath(vessel, $"/{draft.Id}"), new SmsReviewSaveCommand(draft.Version, SmsContent()), update: true), HttpStatusCode.Conflict, "version_conflict");
        var sent = await SmsStep(c, saved, "SUBMIT"); Assert.Equal((SmsReviewPolicy.Submitted, today, 2), (sent.State, sent.ReviewedOn!.Value, sent.Actions.Length)); Assert.False(sent.CanSave);
        await AssertCode(await Send(c, SmsPath(vessel, $"/{draft.Id}"), new SmsReviewSaveCommand(sent.Version, SmsContent()), update: true), HttpStatusCode.Conflict, "invalid_state");
        Assert.Equal("NO_INTERVAL", (await SmsDue(c, vessel)).DueState);

        // The Master with the rights of the office still cannot answer the own review; the office answers only after it took note.
        await SmsActor(host.Services, c, master, vessel, SmsAll); await AssertCode(await SmsTry(c, sent, "ACKNOWLEDGE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await SmsActor(host.Services, c, dpa, null, office); await AssertCode(await SmsAnswer(c, sent, recommendation.Id, "DECLINE"), HttpStatusCode.Conflict, "sms_review_not_acknowledged");
        await AssertCode(await SmsTry(c, sent, "REVISE", SmsWhy), HttpStatusCode.Forbidden, "permission_denied"); var noted = await SmsStep(c, sent, "ACKNOWLEDGE");
        await AssertCode(await SmsAnswer(c, noted, recommendation.Id, "ACCEPT", Guid.NewGuid(), today.AddDays(30)), (HttpStatusCode)422, "assignee_unavailable"); await AssertCode(await SmsAnswer(c, noted, recommendation.Id, "ACCEPT"), HttpStatusCode.BadRequest, "invalid_request");
        var settings = host.Services.GetRequiredService<FederationSettings>(); var first = settings.Memberships[0];
        settings.Memberships = [first, first with { ActorId = owner, Subject = "synthetic-" + owner.ToString("N"), Permissions = [.. first.Permissions.Except(SmsAll), SmsReviewPolicy.ReadPermission] }];
        var accepted = await RiskOk<SmsReviewDto>(await SmsAnswer(c, noted, recommendation.Id, "ACCEPT", owner, today.AddDays(30))); settings.Memberships = [first];
        var returned = await RiskOk<SmsReviewDto>(await SmsAnswer(c, accepted, second.Id, "RETURN")); Assert.Equal(SmsContent(recommendation, second).Conclusion, returned.Content.Conclusion);
        await AssertCode(await SmsAnswer(c, returned, recommendation.Id, "REPORT"), HttpStatusCode.Forbidden, "permission_denied");

        // A correction is a new edition. The accepted recommendation stays, the returned one is asked again, the sent edition can still be read.
        await SmsActor(host.Services, c, master, vessel, write); var edition = await SmsStep(c, returned, "REVISE", SmsWhy); Assert.Equal((2, SmsReviewPolicy.Draft, today), (edition.Edition, edition.State, edition.ReviewedOn!.Value));
        await AssertCode(await Send(c, SmsPath(vessel, $"/{draft.Id}"), new SmsReviewSaveCommand(edition.Version, SmsContent(second)), update: true), HttpStatusCode.Conflict, "sms_review_recommendation_decided");
        await AssertCode(await SmsTry(c, edition, "WITHDRAW", SmsWhy), HttpStatusCode.Conflict, "invalid_state");
        var changed = await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel, $"/{draft.Id}"), new SmsReviewSaveCommand(edition.Version, SmsContent(recommendation, second with { Text = "FICTIONAL clearer proposal" })), update: true)); var again = await SmsStep(c, changed, "SUBMIT");
        Assert.Equal((SmsReviewPolicy.Accepted, SmsReviewPolicy.Awaiting), (again.Actions.Single(a => a.Id == recommendation.Id).State, again.Actions.Single(a => a.Id == second.Id).State));
        Assert.Equal([2, 1], again.Editions.Select(e => e.Edition)); Assert.Equal("FICTIONAL second proposal", again.Editions[1].Content.Recommendations[1].Text);

        // The owner reports, and neither the owner nor a person without the right verifies.
        // QA minor 6: words alone prove nothing, and a record that the owner cannot open is no proof either.
        RecordActor(host.Services, owner, SafetyRecordPolicy.ReadPermission, SafetyRecordPolicy.WritePermission); await Token(c); var drill = await RecordCreate(c, vessel, SafetyRecordPolicy.Drill, new(Drill: new DrillContent("FIRE", null, null, null, null, null, null, null, [], [], null, null, null, null, [], null, null, [], null)));
        await SmsActor(host.Services, c, owner, null, SmsReviewPolicy.ReadPermission, SmsReviewPolicy.VerifyPermission); await AssertCode(await SmsAnswer(c, again, recommendation.Id, "REPORT"), (HttpStatusCode)422, "sms_review_evidence_required");
        await AssertCode(await SmsAnswer(c, again, recommendation.Id, "REPORT", drill: Guid.NewGuid()), (HttpStatusCode)422, "unresolved_reference"); var reported = await RiskOk<SmsReviewDto>(await SmsAnswer(c, again, recommendation.Id, "REPORT", drill: drill.Id)); Assert.Equal((drill.Id, "CURRENT"), (reported.Actions.Single(a => a.Id == recommendation.Id).History[0].Evidence!.Id, reported.Actions.Single(a => a.Id == recommendation.Id).History[0].Evidence!.State));
        await SmsActor(host.Services, c, dpa, null, SmsReviewPolicy.ReadPermission, SmsReviewPolicy.DpaPermission, SmsReviewPolicy.VerifyPermission); await AssertCode(await SmsAnswer(c, reported, recommendation.Id, "VERIFY"), HttpStatusCode.Forbidden, "separation_of_duties");
        await SmsActor(host.Services, c, owner, null, SmsReviewPolicy.ReadPermission, SmsReviewPolicy.VerifyPermission);
        await AssertCode(await SmsAnswer(c, reported, recommendation.Id, "VERIFY"), HttpStatusCode.Forbidden, "separation_of_duties");
        await SmsActor(host.Services, c, verifier, null, SmsReviewPolicy.ReadPermission); await AssertCode(await SmsAnswer(c, reported, recommendation.Id, "VERIFY"), HttpStatusCode.Forbidden, "permission_denied");
        await SmsActor(host.Services, c, verifier, null, SmsReviewPolicy.ReadPermission, SmsReviewPolicy.VerifyPermission); var closed = await RiskOk<SmsReviewDto>(await SmsAnswer(c, reported, recommendation.Id, "VERIFY")); Assert.Equal(SmsReviewPolicy.Closed, closed.Actions.Single(a => a.Id == recommendation.Id).State);

        // Only an approved interval of the company gives a due date.
        await OpenRule(c, host.Services, CompanyRulePolicy.SmsReview); var due = await SmsDue(c, vessel); Assert.Equal(("NOT_DUE", today, today.AddDays(365)), (due.DueState, due.LastReviewedOn!.Value, due.DueOn!.Value));

        // The closed recommendation is offered to the company's management review; somebody without the read right does not see it.
        GovernanceActor(host.Services, Guid.NewGuid(), [.. ReviewPermissions, SmsReviewPolicy.ReadPermission]); await Token(c);
        var options = await c.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/governance/review-options", Ct); Assert.Contains(recommendation.Id.ToString(), options.GetRawText()); Assert.DoesNotContain(second.Id.ToString(), options.GetRawText());
        GovernanceActor(host.Services, Guid.NewGuid(), ReviewPermissions); await Token(c); Assert.DoesNotContain(recommendation.Id.ToString(), (await c.GetStringAsync("/api/v1/governance/review-options", Ct)));

        // Neither the audit values nor the security log hold the words of the Master.
        await using var db = Db(); var audit = string.Join('\n', await db.AuditEvents.AsNoTracking().Where(e => e.VesselId == vessel).Select(e => e.ChangeSummary).ToArrayAsync(Ct)); Assert.DoesNotContain("FICTIONAL", audit);
    }

    // QA minor 4, 5 and 7: one review per period, the acknowledged edition keeps counting, and an unsent draft is read by the Master only.
    [Fact]
    [Trait("Requirement", "NP-11")]
    public async Task One_review_per_period_counts_until_a_newer_edition_is_acknowledged_and_an_unsent_draft_stays_with_the_Master()
    {
        await using var host = OfficerHost(); using var c = Client(host); var vessel = SeedVessel.Id; Guid master = Guid.NewGuid(), relief = Guid.NewGuid(), dpa = Guid.NewGuid(); string[] write = [SmsReviewPolicy.ReadPermission, SmsReviewPolicy.WritePermission], office = [SmsReviewPolicy.ReadPermission, SmsReviewPolicy.DpaPermission];
        async Task<SmsReviewDto> Read(SmsReviewDto r) => (await c.GetFromJsonAsync<SmsReviewDto>("/api/v1/" + SmsPath(vessel, $"/{r.Id}"), Ct))!; async Task<SmsReviewFleetRow> Row(Guid id) => (await c.GetFromJsonAsync<OperationFleetPage<SmsReviewFleetRow>>("/api/v1/sms-reviews", Ct))!.Items.Single(r => r.Id == id);
        await SmsActor(host.Services, c, master, vessel, write); var first = await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel), new SmsReviewCreateCommand(Guid.NewGuid(), SmsContent()))); var second = await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel), new SmsReviewCreateCommand(Guid.NewGuid(), SmsContent() with { Conclusion = "FICTIONAL unsent words" })));

        await SmsActor(host.Services, c, dpa, null, office); var shell = await Read(second); Assert.True(shell.ContentHidden); Assert.Equal((SmsReviewPolicy.Draft, null, null), (shell.State, shell.Content.Conclusion, shell.Hash)); Assert.Empty(shell.Missing); Assert.DoesNotContain("unsent", await c.GetStringAsync("/api/v1/" + SmsPath(vessel, $"/{second.Id}"), Ct));
        var row = await Row(second.Id); Assert.True(row.ContentHidden); Assert.Equal((null, null, null), (row.PeriodFrom, row.Deficiencies, row.Recommendations));
        // The Master who takes over the vessel goes on with the draft.
        await SmsActor(host.Services, c, relief, vessel, write); Assert.Equal("FICTIONAL unsent words", (await Read(second)).Content.Conclusion); Assert.False((await Row(second.Id)).ContentHidden);

        await SmsActor(host.Services, c, master, vessel, write); var sent = await SmsStep(c, first, "SUBMIT"); await AssertCode(await SmsTry(c, second, "SUBMIT"), HttpStatusCode.Conflict, "sms_review_period_exists"); Assert.Null((await SmsDue(c, vessel)).LastReviewedOn);
        // QA N3: a period that shares a day with a sent one is refused, whichever way it overlaps; the next period is free.
        async Task<SmsReviewDto> Period(DateOnly from, DateOnly to) => await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel), new SmsReviewCreateCommand(Guid.NewGuid(), SmsContent() with { PeriodFrom = from, PeriodTo = to })));
        foreach (var (from, to) in new (DateOnly, DateOnly)[] { (new(2026, 6, 30), new(2026, 9, 30)), (new(2025, 10, 1), new(2026, 1, 1)), (new(2026, 2, 1), new(2026, 3, 1)), (new(2025, 12, 1), new(2026, 7, 31)) }) await AssertCode(await SmsTry(c, await Period(from, to), "SUBMIT"), HttpStatusCode.Conflict, "sms_review_period_exists");
        await SmsStep(c, await Period(new(2026, 7, 1), new(2026, 9, 30)), "SUBMIT");
        await SmsActor(host.Services, c, dpa, null, office); var noted = await SmsStep(c, sent, "ACKNOWLEDGE"); var today = DateOnly.FromDateTime(DateTime.UtcNow); Assert.Equal(today, (await SmsDue(c, vessel)).LastReviewedOn);
        // A correction, its submission and its return take nothing away from the acknowledged edition.
        await SmsActor(host.Services, c, master, vessel, write); var draft = await SmsStep(c, noted, "REVISE", SmsWhy); var changed = await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel, $"/{draft.Id}"), new SmsReviewSaveCommand(draft.Version, SmsContent() with { Conclusion = "FICTIONAL unsent correction" }), update: true));
        await SmsActor(host.Services, c, dpa, null, office); var before = await Read(changed); Assert.Equal((true, "FICTIONAL conclusion of the Master", 1), (before.ContentHidden, before.Content.Conclusion, Assert.Single(before.Editions).Edition)); Assert.Equal(today, (await SmsDue(c, vessel)).LastReviewedOn);
        await SmsActor(host.Services, c, master, vessel, write); var resent = await SmsStep(c, changed, "SUBMIT"); await SmsActor(host.Services, c, dpa, null, office); var back = await SmsStep(c, resent, "RETURN", SmsWhy); Assert.Null(back.ReviewedOn); Assert.Equal(today, (await SmsDue(c, vessel)).LastReviewedOn);
        // The database keeps one review per period as well.
        await using var connection = new Npgsql.NpgsqlConnection(postgres.GetConnectionString()); await connection.OpenAsync(Ct); await using var command = new Npgsql.NpgsqlCommand("UPDATE hse.\"SmsReviews\" SET \"Edition\" = 2 WHERE \"Id\" = $1", connection); command.Parameters.Add(new() { Value = second.Id });
        Assert.Equal("23505", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => command.ExecuteNonQueryAsync(Ct))).SqlState);
    }

    [Fact]
    [Trait("Requirement", "NP-11")]
    public async Task The_database_itself_keeps_a_submitted_review_and_its_history()
    {
        await using var host = OfficerHost(); using var c = Client(host); var vessel = SeedVessel.Id; await SmsActor(host.Services, c, Guid.NewGuid(), vessel, SmsReviewPolicy.ReadPermission, SmsReviewPolicy.WritePermission);
        var draft = await RiskOk<SmsReviewDto>(await Send(c, SmsPath(vessel), new SmsReviewCreateCommand(Guid.NewGuid(), SmsContent()))); await SmsStep(c, draft, "SUBMIT");
        await using var connection = new Npgsql.NpgsqlConnection(postgres.GetConnectionString()); await connection.OpenAsync(Ct);
        foreach (var sql in new[] { "UPDATE hse.\"SmsReviews\" SET \"ContentJson\" = '{}' WHERE \"Id\" = $1", "UPDATE hse.\"SmsReviews\" SET \"State\" = 'ACKNOWLEDGED' WHERE \"Id\" = $1", "DELETE FROM hse.\"SmsReviews\" WHERE \"Id\" = $1", "UPDATE hse.\"SmsReviewRevisions\" SET \"Reason\" = 'changed later on' WHERE \"ReviewId\" = $1", "DELETE FROM hse.\"SmsReviewRevisions\" WHERE \"ReviewId\" = $1" })
        {
            await using var command = new Npgsql.NpgsqlCommand(sql, connection); command.Parameters.Add(new() { Value = draft.Id }); await Assert.ThrowsAsync<Npgsql.PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        }
    }

    [Fact]
    [Trait("Requirement", "NP-11")]
    public async Task A_reader_without_the_right_and_a_foreign_vessel_get_nothing()
    {
        await using var host = OfficerHost(); using var c = Client(host); await SmsActor(host.Services, c, Guid.NewGuid(), null);
        foreach (var path in new[] { "sms-reviews", "sms-reviews/due", SmsPath(SeedVessel.Id, "/options"), SmsPath(SeedVessel.Id, $"/{Guid.NewGuid()}") }) await AssertCode(await c.GetAsync("/api/v1/" + path, Ct), HttpStatusCode.Forbidden, "permission_denied");
        await SmsActor(host.Services, c, Guid.NewGuid(), null, SmsReviewPolicy.ReadPermission); var foreign = seed.Vessels.First(v => v.TenantId != seed.Tenants[0].Id).Id;
        foreach (var path in new[] { SmsPath(foreign), SmsPath(foreign, "/due"), SmsPath(foreign, "/options"), SmsPath(SeedVessel.Id, $"/{Guid.NewGuid()}") }) await AssertCode(await c.GetAsync("/api/v1/" + path, Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.GetAsync("/api/v1/sms-reviews?tenant=1", Ct), HttpStatusCode.BadRequest, "invalid_query");
    }
}
