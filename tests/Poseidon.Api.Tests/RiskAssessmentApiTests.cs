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

// S7 WP-C: DEV-105 (18.01 row 106, T-RISK2-001) and DEV-106 (row 107, T-RISK2-002); 50.01 Rev3 §3-6.
// Real host, antiforgery and owned PostgreSQL; synthetic memberships and FICTIONAL content only.
// AUTHORED; execution DEFERRED (no Docker in this package).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] RiskPermissions = ["hse.risk.read", "hse.risk.write", "hse.risk.approve", "hse.risk.acknowledge", "hse.risk_template.read",
        "hse.risk_template.write", "hse.risk_template.publish", "hse.risk_template.suggest", "hse.risk_method.write", "hse.risk_method.publish"];
    private void RiskActor(IServiceProvider services, Guid actor, params string[] permissions) => RiskActorOfKind(services, actor, "Human", permissions);
    private void RiskActorOfKind(IServiceProvider services, Guid actor, string kind, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = kind, Permissions = [.. m.Permissions.Where(p => !p.StartsWith("hse.", StringComparison.Ordinal)), .. permissions] };
    }
    private string RiskPath(string suffix = "", Guid? vessel = null) => "hse/risk-assessments" + suffix + "?vesselId=" + (vessel ?? SeedVessel.Id);
    private async Task<T> RiskOk<T>(HttpResponseMessage response)
    {
        using (response) { Assert.Equal(HttpStatusCode.OK, response.StatusCode); return (await response.Content.ReadFromJsonAsync<T>(Ct))!; }
    }
    private static RiskMethodContent RiskMatrix() => new("FICTIONAL-RM", "FICTIONAL tenant-configured method", [new("L1", "Rare"), new("L2", "Likely")],
        [new("S1", "Minor"), new("S2", "Major")], [new("L1", "S1", "R-A", 0), new("L1", "S2", "R-B", 1), new("L2", "S1", "R-B", 1), new("L2", "S2", "R-C", 2)],
        ["FICTIONAL-SMS-1"], "FICTIONAL configuration for test only");

    private async Task<RiskMethodDto> PublishedRiskMethod(HttpClient c, IServiceProvider services, Guid author, Guid publisher)
    {
        RiskActor(services, author, RiskPermissions); await Token(c);
        var draft = await RiskOk<RiskMethodDto>(await Send(c, "hse/risk-methods", new RiskMethodCreateCommand(Guid.NewGuid(), RiskMatrix())));
        Assert.Equal("DRAFT", draft.Status); Assert.False(draft.CanPublish);
        await AssertCode(await Send(c, $"hse/risk-methods/{draft.Id}/publish", new RiskMethodPublishCommand(draft.Version, draft.Hash, "FICTIONAL self publication attempt")), HttpStatusCode.Forbidden, "separation_of_duties");
        RiskActor(services, publisher, RiskPermissions); await Token(c);
        return await RiskOk<RiskMethodDto>(await Send(c, $"hse/risk-methods/{draft.Id}/publish", new RiskMethodPublishCommand(draft.Version, draft.Hash, "FICTIONAL HSEQ publication record")));
    }

    // UAT2-DEFS-20261207 (PO E2E T02): the preparer opens and corrects the draft; the publisher cannot edit it; a published method is closed.
    [Fact]
    [Trait("Requirement", "UAT2-DEFS-T02")]
    public async Task Risk_method_draft_is_corrected_only_by_its_preparer_and_closes_on_publication()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), publisher = Guid.NewGuid();
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var draft = await RiskOk<RiskMethodDto>(await Send(c, "hse/risk-methods", new RiskMethodCreateCommand(Guid.NewGuid(), RiskMatrix() with { Code = "FICTIONAL-RM-EDIT" })));
        Assert.True(draft.CanEdit); Assert.False(draft.CanPublish);
        var corrected = RiskMatrix() with { Code = "FICTIONAL-RM-EDIT", Title = "FICTIONAL corrected title" };
        await AssertCode(await Send(c, $"hse/risk-methods/{draft.Id}", new RiskMethodUpdateCommand(draft.Version, (draft.Hash[0] == '0' ? "1" : "0") + draft.Hash[1..], corrected), update: true), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await Send(c, $"hse/risk-methods/{draft.Id}", new RiskMethodUpdateCommand(draft.Version, draft.Hash, corrected with { Code = "FICTIONAL-OTHER" }), update: true), HttpStatusCode.BadRequest, "invalid_request");
        var saved = await RiskOk<RiskMethodDto>(await Send(c, $"hse/risk-methods/{draft.Id}", new RiskMethodUpdateCommand(draft.Version, draft.Hash, corrected), update: true));
        Assert.Equal(("FICTIONAL corrected title", draft.Revision), (saved.Content.Title, saved.Revision)); Assert.NotEqual(draft.Hash, saved.Hash);
        RiskActor(host.Services, publisher, RiskPermissions); await Token(c);
        var seen = (await c.GetFromJsonAsync<RiskMethodListDto>("/api/v1/hse/risk-methods", Ct))!.Items.Single(m => m.Id == draft.Id);
        Assert.Equal((false, true), (seen.CanEdit, seen.CanPublish));
        await AssertCode(await Send(c, $"hse/risk-methods/{draft.Id}", new RiskMethodUpdateCommand(saved.Version, saved.Hash, corrected), update: true), HttpStatusCode.Forbidden, "permission_denied");
        var published = await RiskOk<RiskMethodDto>(await Send(c, $"hse/risk-methods/{draft.Id}/publish", new RiskMethodPublishCommand(saved.Version, saved.Hash, "FICTIONAL HSEQ publication record")));
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        await AssertCode(await Send(c, $"hse/risk-methods/{draft.Id}", new RiskMethodUpdateCommand(published.Version, published.Hash, corrected), update: true), HttpStatusCode.Conflict, "invalid_state");
    }

    [Fact]
    [Trait("Requirement", "DEV-105")]
    public async Task Risk_assessment_lifecycle_keeps_human_approval_separate_immutable_and_acknowledged_per_person()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid(); var approver = Guid.NewGuid(); var crew = Guid.NewGuid();
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var caps = (await c.GetFromJsonAsync<RiskCapabilitiesDto>("/api/v1/" + RiskPath("/capabilities"), Ct))!;
        Assert.False(caps.MethodConfigured); Assert.Empty(caps.PublishedMethods);

        // Draft without a configured method: storable, every rating METHOD_UNCONFIGURED, submission blocked.
        var hazard = new RiskHazard(Guid.NewGuid(), "Rig staging", "FICTIONAL fall from height", ["Injury"], new("L2", "S2", "FICTIONAL rationale"),
            [new(Guid.NewGuid(), "FICTIONAL harness", "EXISTING", "Bosun", true, ["BAR-1"])], ["BAR-1"], new("L1", "S2", "FICTIONAL rationale"));
        var content = new RiskAssessmentContent("FICTIONAL mast work", "FICTIONAL port maintenance", "MAINTENANCE", "FICTIONAL scope", null, [hazard], true,
            [new(Guid.NewGuid(), "FICTIONAL wind above limit")], [new(author, "PREPARER"), new(crew, "PARTICIPANT")]);
        var remove = RiskMember(host.Services, crew, "hse.risk.read", "hse.risk.acknowledge"); var key = Guid.NewGuid().ToString();
        var create = new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], content, []);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), create, key)); remove();
        Assert.Equal(("DRAFT", 1L), (draft.State, draft.Revision)); Assert.All(draft.Results, r => Assert.Equal("METHOD_UNCONFIGURED", r.Initial.State));
        Assert.Contains("risk_method_unconfigured", draft.Blockers); Assert.False(draft.CanSubmit);
        Assert.Equal(draft.Id, (await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), create, key))).Id);
        await AssertCode(await Send(c, RiskPath(), create with { AssessmentNo = "OTHER-NO" }, key), HttpStatusCode.Conflict, "idempotency_key_reused");
        await AssertCode(await Send(c, RiskPath($"/{draft.Id}/submit"), new RiskAssessmentSubmitCommand(draft.Version, draft.Hash)), HttpStatusCode.UnprocessableEntity, "risk_record_incomplete");

        var method = await PublishedRiskMethod(c, host.Services, author, approver);
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var rated = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}"), new RiskAssessmentUpdateCommand(draft.Version, content with { MethodId = method.Id }, []), update: true));
        Assert.Equal(("ASSESSED", "R-C"), (rated.Results[0].Initial.State, rated.Results[0].Initial.Result)); Assert.Empty(rated.Blockers);
        await AssertCode(await Send(c, RiskPath($"/{draft.Id}"), new RiskAssessmentUpdateCommand(draft.Version, content, []), update: true), HttpStatusCode.Conflict, "version_conflict");
        var submitted = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/submit"), new RiskAssessmentSubmitCommand(rated.Version, rated.Hash)));
        Assert.Equal("IN_REVIEW", submitted.State); Assert.False(submitted.CanReview);
        await AssertCode(await Send(c, RiskPath($"/{draft.Id}/review"), new RiskAssessmentReviewCommand(submitted.Version, submitted.Hash, "APPROVE", "FICTIONAL self approval attempt")),
            HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await Send(c, RiskPath($"/{draft.Id}"), new RiskAssessmentUpdateCommand(submitted.Version, content, []), update: true), HttpStatusCode.Conflict, "invalid_state");

        RiskActor(host.Services, approver, RiskPermissions); await Token(c);
        var approved = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/review"), new RiskAssessmentReviewCommand(submitted.Version, submitted.Hash, "APPROVE", "FICTIONAL human review record")));
        Assert.Equal(("APPROVED", approved.Revision), (approved.State, approved.ApprovedRevision!.Value)); Assert.Equal("PENDING", approved.AcknowledgementState);
        var decision = Assert.Single(approved.Decisions); Assert.Equal((approver, "APPROVE"), (decision.ActorId, decision.Decision));

        // Acknowledgement is per person on the approved revision; a non-participant cannot acknowledge for them.
        await AssertCode(await Send(c, RiskPath($"/{draft.Id}/acknowledgements"), new RiskAssessmentAcknowledgeCommand(approved.Revision, approved.Hash, "ACK")), HttpStatusCode.Forbidden, "acknowledgment_role_required");
        RiskActor(host.Services, crew, "hse.risk.read", "hse.risk.acknowledge"); await Token(c);
        var acked = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/acknowledgements"), new RiskAssessmentAcknowledgeCommand(approved.Revision, approved.Hash, "ACK")));
        Assert.Equal("PENDING", acked.AcknowledgementState);
        await AssertCode(await Send(c, RiskPath($"/{draft.Id}/acknowledgements"), new RiskAssessmentAcknowledgeCommand(approved.Revision, approved.Hash, "ACK")), HttpStatusCode.Conflict, "risk_acknowledgement_exists");
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var complete = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/acknowledgements"), new RiskAssessmentAcknowledgeCommand(approved.Revision, approved.Hash, "ACK")));
        Assert.Equal("COMPLETE", complete.AcknowledgementState);

        // Amendment opens a new draft revision; the approved snapshot stays readable and unchanged.
        var amended = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/amend"), new RiskAssessmentAmendCommand(complete.Version, "FICTIONAL changed weather limits")));
        Assert.Equal("DRAFT", amended.State); Assert.Equal(approved.Revision, amended.ApprovedRevision); Assert.Equal("NOT_APPLICABLE", amended.AcknowledgementState);
        var snapshot = (await c.GetFromJsonAsync<RiskAssessmentRevisionDto>("/api/v1/" + RiskPath($"/{draft.Id}/revisions/{approved.Revision}"), Ct))!;
        Assert.Equal(("APPROVED", approved.Hash), (snapshot.State, snapshot.Hash));

        await using var db = Db();
        Assert.Equal(1, await db.RiskAssessmentDecisions.CountAsync(d => d.AssessmentId == draft.Id, Ct));
        Assert.Equal(2, await db.RiskAssessmentAcknowledgements.CountAsync(a => a.AssessmentId == draft.Id, Ct));
        var audit = await db.AuditEvents.Where(e => e.ResourceId == draft.Id).ToArrayAsync(Ct);
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(audit));
        Assert.Contains(audit, e => e.EntityType == nameof(RiskAssessmentDecision) && e.ChangeSummary!.Contains("RiskAssessmentReview") && e.ActorId == approver.ToString());
        Assert.Contains(audit, e => e.EntityType == nameof(RiskAssessmentAcknowledgement) && e.ActorId == crew.ToString() && e.VesselId == SeedVessel.Id);
        var history = await db.RiskAssessmentRevisions.FirstAsync(r => r.AssessmentId == draft.Id && r.State == "APPROVED", Ct);
        history.ContentJson = "{}"; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
    }

    // A second account of the company beside the acting one. The returned action takes it away again: the acting fixture account may then become this person.
    private static Action RiskMember(IServiceProvider services, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0]; var subject = "synthetic-risk-" + actor.ToString("N");
        settings.Memberships = [.. settings.Memberships, m with { Subject = subject, ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Where(p => !p.StartsWith("hse.", StringComparison.Ordinal)), .. permissions] }];
        return () => settings.Memberships = [.. settings.Memberships.Where(x => x.Subject != subject)];
    }

    // FIELDS-SAFETY: people and records are chosen; a link is checked again when the assessment is submitted, and a draft with a broken link can be repaired.
    [Fact]
    [Trait("Requirement", "FIELDS-SAFETY")]
    public async Task People_and_links_of_a_risk_assessment_are_chosen_checked_and_refused_by_field()
    {
        using var host = ReadinessHost(true); using var c = Client(host); Guid author = Guid.NewGuid(), crew = Guid.NewGuid(), reader = Guid.NewGuid(); const string refused = "linked_resource_unavailable";
        var method = await PublishedRiskMethod(c, host.Services, Guid.NewGuid(), Guid.NewGuid()); FieldActor(host.Services, author); await Token(c);
        RiskMember(host.Services, crew, "hse.risk.read", "hse.risk.acknowledge"); RiskMember(host.Services, reader, "hse.risk.read"); var job = await SubmittedJob(c);
        var people = (await c.GetFromJsonAsync<SafetyPersonDto[]>("/api/v1/" + RiskPath("/people", Tug.Id), Ct))!;
        Assert.True(people.Single(p => p.Id == crew).CanOwn); Assert.False(people.Single(p => p.Id == reader).CanOwn);
        var choice = (await c.GetFromJsonAsync<RecordReferenceOptionsDto>($"/api/v1/record-references/options?vesselId={Tug.Id}&kind=Risk&field=tug_job", Ct))!.Items.Single(i => i.Id == job.Id); Assert.Equal("tug-job", choice.Source);

        var hazard = new RiskHazard(Guid.NewGuid(), "Connect towline", "FICTIONAL girting", ["Capsize"], new("L2", "S2", "FICTIONAL rationale"), [new(Guid.NewGuid(), "FICTIONAL tow angle limit", "EXISTING", "Tug Master", true, ["BAR-1"])], ["BAR-1"], new("L1", "S2", "FICTIONAL rationale"));
        var content = new RiskAssessmentContent("FICTIONAL towage JSA", "FICTIONAL harbour towage", "TOWAGE", "FICTIONAL scope", method.Id, [hazard], true, [new(Guid.NewGuid(), "FICTIONAL limits exceeded")], [new(author, "PREPARER"), new(crew, "PARTICIPANT")]);
        RiskAssessmentCreateCommand New(RiskAssessmentContent x, params RiskLinkRequest[] links) => new(Guid.NewGuid(), "FICTIONAL-LNK-" + Guid.NewGuid().ToString("N")[..6], x, links);
        async Task Names(HttpResponseMessage r, HttpStatusCode status, string code, string field) { using (r) { var body = (await r.Content.ReadFromJsonAsync<RiskFailure>(Ct))!; Assert.Equal((status, code), (r.StatusCode, body.Code)); Assert.Equal(field, Assert.Single(body.Missing)); } }
        foreach (var (kind, field) in new[] { ("TugJob", "tug_job"), ("Evidence", "evidence_ref") }) await Names(await Send(c, RiskPath(vessel: Tug.Id), New(content, new RiskLinkRequest(kind, Guid.NewGuid()))), HttpStatusCode.BadRequest, refused, field);
        foreach (var person in new[] { reader, Guid.NewGuid() }) await Names(await Send(c, RiskPath(vessel: Tug.Id), New(content with { Participants = [new(author, "PREPARER"), new(person, "PARTICIPANT")] })), HttpStatusCode.BadRequest, refused, "participants");
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(vessel: Tug.Id), New(content, new RiskLinkRequest("TugJob", job.Id)))); Assert.Empty(draft.Blockers);

        Assert.Equal(HttpStatusCode.OK, (await Lifecycle(c, job.Id, "cancel", new TugLifecycleCommand(job.Version, "FICTIONAL withdrawn by customer"))).StatusCode);
        Assert.Equal("link_tug_job", Assert.Single((await c.GetFromJsonAsync<RiskAssessmentDto>("/api/v1/" + RiskPath($"/{draft.Id}", Tug.Id), Ct))!.Blockers));
        await Names(await Send(c, RiskPath($"/{draft.Id}/submit", Tug.Id), new RiskAssessmentSubmitCommand(draft.Version, draft.Hash)), HttpStatusCode.UnprocessableEntity, "risk_record_incomplete", "link_tug_job");
        var repaired = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}", Tug.Id), new RiskAssessmentUpdateCommand(draft.Version, content, []), update: true));
        Assert.Equal("IN_REVIEW", (await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/submit", Tug.Id), new RiskAssessmentSubmitCommand(repaired.Version, repaired.Hash)))).State);
    }

    // B submits without an edit. Neither the edit nor the amendment, which clear the current cycle, makes A, B or C an independent reviewer.
    [Fact]
    [Trait("Requirement", "DEV-105")]
    public async Task Earlier_authors_and_submitters_of_a_risk_assessment_do_not_review_it_in_a_later_cycle()
    {
        await using var host = Host(); using var c = Client(host); Guid a = Guid.NewGuid(), b = Guid.NewGuid(), later = Guid.NewGuid(), reviewer = Guid.NewGuid(); const string why = "FICTIONAL recorded reason";
        async Task As(Guid actor) { RiskActor(host.Services, actor, RiskPermissions); await Token(c); }
        var method = await PublishedRiskMethod(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        var hazard = new RiskHazard(Guid.NewGuid(), "Rig staging", "FICTIONAL fall from height", ["Injury"], new("L2", "S2", "FICTIONAL rationale"),
            [new(Guid.NewGuid(), "FICTIONAL harness", "EXISTING", "Bosun", true, ["BAR-1"])], ["BAR-1"], new("L1", "S2", "FICTIONAL rationale"));
        var content = new RiskAssessmentContent("FICTIONAL mast work", "FICTIONAL port maintenance", "MAINTENANCE", "FICTIONAL scope", method.Id, [hazard], true,
            [new(Guid.NewGuid(), "FICTIONAL wind above limit")], [new(a, "PREPARER")]);
        async Task<RiskAssessmentDto> Submit(RiskAssessmentDto r) => await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{r.Id}/submit"), new RiskAssessmentSubmitCommand(r.Version, r.Hash)));
        Task<HttpResponseMessage> Review(RiskAssessmentDto r, string decision) => Send(c, RiskPath($"/{r.Id}/review"), new RiskAssessmentReviewCommand(r.Version, r.Hash, decision, why));
        async Task Excluded(RiskAssessmentDto r, params Guid[] people) {
            foreach (var person in people) {
                await As(person); Assert.False((await c.GetFromJsonAsync<RiskAssessmentDto>("/api/v1/" + RiskPath($"/{r.Id}"), Ct))!.CanReview);
                await AssertCode(await Review(r, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
            }
        }
        await As(a); var current = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], content, [])));
        await As(b); current = await Submit(current); await As(reviewer); current = await RiskOk<RiskAssessmentDto>(await Review(current, "RETURN"));
        await As(a); current = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{current.Id}"), new RiskAssessmentUpdateCommand(current.Version, content, []), update: true)); current = await Submit(current);
        await Excluded(current, a, b); await As(reviewer); current = await RiskOk<RiskAssessmentDto>(await Review(current, "APPROVE"));
        await As(later); current = await Submit(await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{current.Id}/amend"), new RiskAssessmentAmendCommand(current.Version, why))));
        await Excluded(current, a, b, later); await As(reviewer);
        Assert.True((await c.GetFromJsonAsync<RiskAssessmentDto>("/api/v1/" + RiskPath($"/{current.Id}"), Ct))!.CanReview); Assert.Equal("APPROVED", (await RiskOk<RiskAssessmentDto>(await Review(current, "APPROVE"))).State);
    }

    // AI, service and unspecified identities hold every risk permission here and still decide nothing: command, flags and work queue agree.
    [Fact]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    public async Task Risk_decisions_need_one_human_membership_in_commands_flags_and_the_work_queue()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), person = Guid.NewGuid(); const string why = "FICTIONAL recorded reason";
        var method = await PublishedRiskMethod(c, host.Services, author, person);
        var hazard = new RiskHazard(Guid.NewGuid(), "Rig staging", "FICTIONAL fall from height", ["Injury"], new("L2", "S2", "FICTIONAL rationale"),
            [new(Guid.NewGuid(), "FICTIONAL harness", "EXISTING", "Bosun", true, ["BAR-1"])], ["BAR-1"], new("L1", "S2", "FICTIONAL rationale"));
        var content = new RiskAssessmentContent("FICTIONAL mast work", "FICTIONAL port maintenance", "MAINTENANCE", "FICTIONAL scope", method.Id, [hazard], true,
            [new(Guid.NewGuid(), "FICTIONAL wind above limit")], [new(author, "PREPARER")]);
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var risk = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], content, [])));
        risk = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{risk.Id}/submit"), new RiskAssessmentSubmitCommand(risk.Version, risk.Hash)));
        var draft = await RiskOk<RiskMethodDto>(await Send(c, "hse/risk-methods", new RiskMethodCreateCommand(Guid.NewGuid(), RiskMatrix() with { Code = "FICTIONAL-RM-2" })));
        var (template, revision) = await SubmittedRiskTemplate(c);
        async Task Flags(bool offered) {
            Assert.Equal(offered, (await c.GetFromJsonAsync<RiskCapabilitiesDto>("/api/v1/" + RiskPath("/capabilities"), Ct))!.CanApprove);
            Assert.Equal(offered, (await c.GetFromJsonAsync<RiskAssessmentDto>("/api/v1/" + RiskPath($"/{risk.Id}"), Ct))!.CanReview);
            Assert.Equal(offered, (await c.GetFromJsonAsync<RiskTemplatePageDto>("/api/v1/hse/risk-templates", Ct))!.CanPublish);
            Assert.Equal(offered, (await c.GetFromJsonAsync<RiskTemplateDetailDto>("/api/v1/hse/risk-templates/" + template, Ct))!.Revisions.Single().CanPublish);
            var methods = (await c.GetFromJsonAsync<RiskMethodListDto>("/api/v1/hse/risk-methods", Ct))!;
            Assert.Equal((offered, offered), (methods.CanPublish, methods.Items.Single(m => m.Id == draft.Id).CanPublish));
            var row = (await c.GetFromJsonAsync<SafetyWorkView>(HsePath("safety-work"), Ct))!.Items.Single(i => i.Owner == "RISK_ASSESSMENT" && i.Id == risk.Id);
            Assert.Equal(("REVIEW_RISK", offered), (row.NextAction, row.Mine));
        }
        Func<Task<HttpResponseMessage>>[] Decide(string assessment, string publication) => [
            () => Send(c, RiskPath($"/{risk.Id}/review"), new RiskAssessmentReviewCommand(risk.Version, risk.Hash, assessment, why)),
            () => Send(c, $"hse/risk-templates/{template}/review", new RiskTemplateReviewCommand(1, revision.Version, revision.Hash, publication, why, publication == "PUBLISH" ? DateTimeOffset.UtcNow : null)),
            () => Send(c, $"hse/risk-methods/{draft.Id}/publish", new RiskMethodPublishCommand(draft.Version, draft.Hash, why))];
        foreach (var kind in new[] { "AI", "Service", "Unspecified" })
        {
            RiskActorOfKind(host.Services, Guid.NewGuid(), kind, RiskPermissions); await Token(c); await Flags(false);
            foreach (var (assessment, publication) in new[] { ("APPROVE", "PUBLISH"), ("RETURN", "RETURN") })
                foreach (var refused in Decide(assessment, publication)) await AssertCode(await refused(), HttpStatusCode.Forbidden, "permission_denied");
        }
        await using (var db = Db())
        {
            Assert.False(await db.RiskAssessmentDecisions.AnyAsync(d => d.AssessmentId == risk.Id, Ct)); Assert.False(await db.RiskTemplateDecisions.AnyAsync(d => d.TemplateId == template, Ct));
            Assert.Equal("DRAFT", (await db.RiskMethods.SingleAsync(m => m.Id == draft.Id, Ct)).Status);
        }
        RiskActor(host.Services, person, RiskPermissions); await Token(c); await Flags(true);
        foreach (var accepted in Decide("APPROVE", "PUBLISH")) using (var response = await accepted()) Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<(Guid Template, RiskTemplateRevisionDto Revision)> SubmittedRiskTemplate(HttpClient c)
    {
        var created = await RiskOk<RiskTemplateDetailDto>(await Send(c, "hse/risk-templates", new RiskTemplateCreateCommand(Guid.NewGuid(), "FICTIONAL-T-" + Guid.NewGuid().ToString("N")[..6], FictionalRiskTemplate())));
        var r = created.Revisions.Single();
        return (created.Id, (await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/submit", new RiskTemplateSubmitCommand(1, r.Version, r.Hash)))).Revisions.Single());
    }
    private static RiskTemplateContent FictionalRiskTemplate() => new("FICTIONAL bunkering", "BUNKERING", [], ["FICTIONAL-SOPEP"],
        [new(Guid.NewGuid(), "Connect hose", "FICTIONAL spill", ["Pollution"], [new(Guid.NewGuid(), "FICTIONAL drip trays", "EXISTING", "Chief Officer", true, [])], [])], ["FICTIONAL-SMS-5"], "FICTIONAL HSEQ owner", null);

    // A writes, B submits without an edit, the template is returned, A edits and submits again. Revision 2 is a copy that a fourth person revises.
    [Fact]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    public async Task Earlier_authors_and_submitters_of_a_risk_template_never_publish_it()
    {
        await using var host = Host(); using var c = Client(host); Guid a = Guid.NewGuid(), b = Guid.NewGuid(), later = Guid.NewGuid(), publisher = Guid.NewGuid(); const string why = "FICTIONAL recorded reason";
        async Task As(Guid actor) { RiskActor(host.Services, actor, RiskPermissions); await Token(c); }
        await As(a); var created = await RiskOk<RiskTemplateDetailDto>(await Send(c, "hse/risk-templates", new RiskTemplateCreateCommand(Guid.NewGuid(), "FICTIONAL-T-" + Guid.NewGuid().ToString("N")[..6], FictionalRiskTemplate())));
        var path = $"hse/risk-templates/{created.Id}"; var current = created.Revisions.Single();
        async Task<RiskTemplateDetailDto> Detail() => (await c.GetFromJsonAsync<RiskTemplateDetailDto>("/api/v1/" + path, Ct))!;
        async Task Submit() => current = (await RiskOk<RiskTemplateDetailDto>(await Send(c, path + "/submit", new RiskTemplateSubmitCommand(current.Revision, current.Version, current.Hash)))).Revisions[0];
        Task<HttpResponseMessage> Review(string decision) => Send(c, path + "/review", new RiskTemplateReviewCommand(current.Revision, current.Version, current.Hash, decision, why, decision == "PUBLISH" ? DateTimeOffset.UtcNow : null));
        async Task Excluded(params Guid[] people) {
            foreach (var person in people) { await As(person); Assert.False((await Detail()).Revisions[0].CanPublish); await AssertCode(await Review("PUBLISH"), HttpStatusCode.Forbidden, "separation_of_duties"); await AssertCode(await Review("RETURN"), HttpStatusCode.Forbidden, "separation_of_duties"); }
        }
        await As(b); await Submit(); await As(publisher); current = (await RiskOk<RiskTemplateDetailDto>(await Review("RETURN"))).Revisions[0];
        await As(a); current = (await RiskOk<RiskTemplateDetailDto>(await Send(c, path, new RiskTemplateUpdateCommand(1, current.Version, FictionalRiskTemplate()), update: true))).Revisions[0]; await Submit();
        await Excluded(a, b); await As(publisher); Assert.True((await Detail()).Revisions[0].CanPublish); var published = await RiskOk<RiskTemplateDetailDto>(await Review("PUBLISH"));
        await As(later); current = (await RiskOk<RiskTemplateDetailDto>(await Send(c, path + "/revise", new RiskTemplateReviseCommand(1, published.Version, why)))).Revisions[0]; Assert.Equal(2, current.Revision); await Submit();
        await Excluded(a, b, later); await As(publisher); Assert.Equal("PUBLISHED", (await RiskOk<RiskTemplateDetailDto>(await Review("PUBLISH"))).Revisions[0].Status);
    }

    [Fact]
    [Trait("Requirement", "DEV-106")]
    public async Task Risk_template_publication_is_a_separate_HSEQ_record_supersedes_by_revision_and_applies_only_as_a_copy()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid(); var hseq = Guid.NewGuid(); var crew = Guid.NewGuid();
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var template = new RiskTemplateContent("FICTIONAL bunkering", "BUNKERING", [], ["FICTIONAL-SOPEP"],
            [new(Guid.NewGuid(), "Connect hose", "FICTIONAL spill", ["Pollution"], [new(Guid.NewGuid(), "FICTIONAL drip trays", "EXISTING", "Chief Officer", true, [])], [])],
            ["FICTIONAL-SMS-5"], "FICTIONAL HSEQ owner", null);
        var created = await RiskOk<RiskTemplateDetailDto>(await Send(c, "hse/risk-templates", new RiskTemplateCreateCommand(Guid.NewGuid(), "FICTIONAL-T-" + Guid.NewGuid().ToString("N")[..6], template)));
        var r1 = created.Revisions.Single(); Assert.Equal(("DRAFT", "NOT_EFFECTIVE"), (r1.Status, r1.EffectiveState));
        var inReview = (await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/submit", new RiskTemplateSubmitCommand(1, r1.Version, r1.Hash)))).Revisions.Single();
        await AssertCode(await Send(c, $"hse/risk-templates/{created.Id}/review", new RiskTemplateReviewCommand(1, inReview.Version, inReview.Hash, "PUBLISH", "FICTIONAL self publication", DateTimeOffset.UtcNow)),
            HttpStatusCode.Forbidden, "separation_of_duties");
        RiskActor(host.Services, hseq, RiskPermissions); await Token(c);
        var published = await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/review",
            new RiskTemplateReviewCommand(1, inReview.Version, inReview.Hash, "PUBLISH", "FICTIONAL HSEQ publication record", DateTimeOffset.UtcNow)));
        Assert.Equal(("PUBLISHED", "CURRENT", hseq), (published.Revisions[0].Status, published.Revisions[0].EffectiveState, published.Revisions[0].PublishedBy!.Value));

        // Crew suggestion is counted; acceptance never edits or publishes the template.
        RiskActor(host.Services, crew, "hse.risk_template.read", "hse.risk_template.suggest", "hse.risk.read"); await Token(c);
        var suggested = await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/suggestions", new RiskTemplateSuggestCommand(Guid.NewGuid(), 1, "FICTIONAL add a spill kit check")));
        Assert.Equal(1, suggested.SuggestionCount);

        // Application is a copy into a new draft with no rating or approval.
        var applicable = (await c.GetFromJsonAsync<RiskApplicableTemplatesDto>("/api/v1/hse/risk-templates/applicable?vesselId=" + SeedVessel.Id + "&workType=BUNKERING", Ct))!;
        Assert.Contains(applicable.Items, i => i.TemplateId == created.Id && i.Qualification == "TEMPLATE_COPY_REQUIRES_REVIEW");
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var copy = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], null, [], created.Id, 1)));
        Assert.Equal(("DRAFT", 1L), (copy.State, copy.Template!.Revision)); Assert.Null(copy.ApprovedRevision); Assert.Empty(copy.Decisions);
        Assert.Null(copy.Content.Hazards[0].Initial.Likelihood); Assert.Contains("FICTIONAL-SOPEP", copy.Content.Hazards[0].BarrierRefs);

        // Revision 2 publication supersedes revision 1, which is retained.
        var revised = await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/revise", new RiskTemplateReviseCommand(1, published.Version, "FICTIONAL incorporate suggestion")));
        var r2 = revised.Revisions.Single(r => r.Revision == 2);
        var r2Review = (await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/submit", new RiskTemplateSubmitCommand(2, r2.Version, r2.Hash)))).Revisions.Single(r => r.Revision == 2);
        RiskActor(host.Services, hseq, RiskPermissions); await Token(c);
        var final = await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/review",
            new RiskTemplateReviewCommand(2, r2Review.Version, r2Review.Hash, "PUBLISH", "FICTIONAL HSEQ publication record", DateTimeOffset.UtcNow)));
        Assert.Equal(("SUPERSEDED", 2L), (final.Revisions.Single(r => r.Revision == 1).Status, final.Revisions.Single(r => r.Revision == 1).SupersededByRevision!.Value));
        Assert.Equal(2, final.Decisions.Count(d => d.Decision == "PUBLISH" && d.ActorId == hseq));
    }

    // S1 critical-write coverage (RiskTemplateUpdate, RiskTemplateSuggestionReview): a draft edit by the author and the
    // review of a crew suggestion by a different template writer; acceptance never edits or publishes the template.
    [Fact]
    [Trait("Requirement", "DEV-106")]
    public async Task Risk_template_draft_edit_and_suggestion_review_are_attributed_writes_that_never_publish()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid(); var hseq = Guid.NewGuid(); var crew = Guid.NewGuid();
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var template = new RiskTemplateContent("FICTIONAL mooring", "TOWAGE", [], ["FICTIONAL-MOOR"],
            [new(Guid.NewGuid(), "Single up lines", "FICTIONAL snap-back", ["Injury"], [new(Guid.NewGuid(), "FICTIONAL snap-back zone marking", "EXISTING", "Bosun", true, [])], [])],
            ["FICTIONAL-SMS-7"], "FICTIONAL HSEQ owner", null);
        var created = await RiskOk<RiskTemplateDetailDto>(await Send(c, "hse/risk-templates", new RiskTemplateCreateCommand(Guid.NewGuid(), "FICTIONAL-T-" + Guid.NewGuid().ToString("N")[..6], template)));
        var r1 = created.Revisions.Single();
        var edited = await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}",
            new RiskTemplateUpdateCommand(1, r1.Version, template with { Title = "FICTIONAL mooring and unmooring" }), update: true));
        var e1 = edited.Revisions.Single();
        Assert.Equal(("DRAFT", "FICTIONAL mooring and unmooring", author), (e1.Status, e1.Content.Title, e1.ActorId));
        Assert.NotEqual(r1.Hash, e1.Hash); Assert.NotEqual(r1.Version, e1.Version);
        await AssertCode(await Send(c, $"hse/risk-templates/{created.Id}", new RiskTemplateUpdateCommand(1, r1.Version, template), update: true), HttpStatusCode.Conflict, "version_conflict");
        var inReview = (await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/submit", new RiskTemplateSubmitCommand(1, e1.Version, e1.Hash)))).Revisions.Single();
        RiskActor(host.Services, hseq, RiskPermissions); await Token(c);
        await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/review",
            new RiskTemplateReviewCommand(1, inReview.Version, inReview.Hash, "PUBLISH", "FICTIONAL HSEQ publication record", DateTimeOffset.UtcNow)));
        RiskActor(host.Services, crew, "hse.risk_template.read", "hse.risk_template.suggest", "hse.risk.read"); await Token(c);
        var suggested = await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/suggestions", new RiskTemplateSuggestCommand(Guid.NewGuid(), 1, "FICTIONAL add a line inspection step")));
        var suggestion = Assert.Single(suggested.Suggestions); Assert.Equal("OPEN", suggestion.Status);
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var reviewed = await RiskOk<RiskTemplateDetailDto>(await Send(c, $"hse/risk-templates/{created.Id}/suggestions/{suggestion.Id}/review",
            new RiskTemplateSuggestionReviewCommand(suggestion.Version, "ACCEPT", "FICTIONAL accepted for the next revision")));
        var closed = Assert.Single(reviewed.Suggestions);
        Assert.Equal(("ACCEPTED", author), (closed.Status, closed.ReviewedBy!.Value)); Assert.False(closed.CanReview);
        var current = reviewed.Revisions.Single(); Assert.Equal(("PUBLISHED", 1L, hseq), (current.Status, reviewed.LatestRevision, current.PublishedBy!.Value));
        await AssertCode(await Send(c, $"hse/risk-templates/{created.Id}/suggestions/{suggestion.Id}/review",
            new RiskTemplateSuggestionReviewCommand(closed.Version, "REJECT", "FICTIONAL second review attempt")), HttpStatusCode.Conflict, "invalid_state");
        await using var db = Db();
        var audit = await db.AuditEvents.Where(e => e.ResourceId == created.Id || e.ResourceId == suggestion.Id).ToArrayAsync(Ct);
        Assert.Contains(audit, e => e.EntityType == nameof(RiskTemplateRevision) && e.Action == "Modified" && e.ChangeSummary!.Contains("RiskTemplateUpdate") && e.ActorId == author.ToString());
        Assert.Contains(audit, e => e.EntityType == nameof(RiskTemplateSuggestion) && e.Action == "Modified" && e.ChangeSummary!.Contains("RiskTemplateSuggestionReview") && e.ActorId == author.ToString());
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(audit));
    }

    [Fact]
    [Trait("Requirement", "DEV-105")]
    public async Task Risk_endpoints_enforce_permissions_tenant_vessel_scope_closed_queries_and_menu_projection()
    {
        await using var host = Host(); using var c = Client(host); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + RiskPath(), Ct)).StatusCode);
        var menu = await c.GetStringAsync("/api/v1/workspace", Ct); Assert.DoesNotContain("risk-assessment", menu);
        RiskActor(host.Services, actorId, RiskPermissions); await Token(c);
        menu = await c.GetStringAsync("/api/v1/workspace", Ct); Assert.Contains("/app/risk-assessment", menu); Assert.Contains("/app/risk-template-library", menu);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/" + RiskPath() + "&tenantId=" + SeedVessel.TenantId, Ct)).StatusCode);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/" + RiskPath(vessel: foreign.Id), Ct)).StatusCode);
        var empty = new RiskAssessmentContent(null, null, null, null, null, [], null, [], []);
        await AssertCode(await Send(c, RiskPath(vessel: foreign.Id), new RiskAssessmentCreateCommand(Guid.NewGuid(), "X-1", empty, [])), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "X-2", empty, [new("WorkOrder", Guid.NewGuid())])), HttpStatusCode.BadRequest, "linked_resource_unavailable");
        using (var unknown = new HttpRequestMessage(HttpMethod.Post, "/api/v1/" + RiskPath()) { Content = JsonContent.Create(new { id = Guid.NewGuid(), assessmentNo = "X-3", content = empty, links = Array.Empty<object>(), state = "APPROVED" }) })
        { unknown.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString()); await AssertCode(await c.SendAsync(unknown, Ct), HttpStatusCode.BadRequest, "invalid_request"); }
        await AssertCode(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "X-4", empty, []), key: ""), HttpStatusCode.BadRequest, "invalid_idempotency_key");
        await using var db = Db(); Assert.Empty(await db.RiskAssessments.Where(r => r.AssessmentNo.StartsWith("X-")).ToArrayAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "DEV-105")]
    public async Task Risk_fixture_is_idempotent_fictional_and_seeds_no_method_decision_publication_or_acknowledgement()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        {
            await using var tx = await db.Database.BeginTransactionAsync(Ct); await RiskFixtures.AddMissingAsync(db, seed.Vessels, Ct); await RiskFixtures.AddMissingAsync(db, seed.Vessels, Ct); await tx.CommitAsync(Ct);
            Assert.Equal(seed.Vessels.Length, await db.RiskAssessments.CountAsync(Ct));
            Assert.Equal(seed.Tenants.Length, await db.RiskTemplates.CountAsync(Ct));
            Assert.All(await db.RiskTemplateRevisions.ToArrayAsync(Ct), r => Assert.Equal(("DRAFT", (Guid?)null), (r.Status, r.PublishedBy)));
            Assert.All(await db.RiskAssessments.ToArrayAsync(Ct), r => Assert.Equal(("DRAFT", "SyntheticUnverified", (long?)null), (r.State, r.Provenance, r.ApprovedRevision)));
            Assert.Empty(await db.RiskMethods.ToArrayAsync(Ct)); Assert.Empty(await db.RiskAssessmentDecisions.ToArrayAsync(Ct));
            Assert.Empty(await db.RiskAssessmentAcknowledgements.ToArrayAsync(Ct)); Assert.Empty(await db.RiskTemplateDecisions.ToArrayAsync(Ct));
            Assert.Empty(await db.RiskCommandReceipts.ToArrayAsync(Ct));
        }
    }
}
