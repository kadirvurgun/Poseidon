using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record RiskTemplatePin(Guid TemplateId, long Revision, string Hash);
public sealed record RiskMethodSummaryDto(Guid Id, string Code, long Revision, string Status, string Title);
// ResidualBasis (RiskPolicy.ResidualBases): what the computed residual rests on; ResidualReviewRequired unless every control is stated PASS with evidence.
public sealed record RiskHazardResultDto(Guid HazardId, RiskResult Initial, RiskResult Residual, string ResidualBasis, bool ResidualReviewRequired);
public sealed record RiskDecisionDto(Guid Id, long Revision, long ResultRevision, string Decision, Guid ActorId, string Reason, DateTimeOffset DecidedAt);
public sealed record RiskAcknowledgementDto(Guid ActorId, long Revision, string Choice, string? Reason, DateTimeOffset RecordedAt);
public sealed record RiskRevisionSummaryDto(long Revision, string State, string ReasonCode, string Hash, Guid ActorId, DateTimeOffset SavedAt);
public sealed record RiskAssessmentDto(Guid Id, Guid VesselId, string AssessmentNo, long Revision, uint Version, string State, RiskAssessmentContent Content,
    RiskLinkDto[] Links, RiskTemplatePin? Template, RiskMethodSummaryDto? Method, RiskHazardResultDto[] Results, string[] Blockers, string Hash,
    long? ApprovedRevision, string AcknowledgementState, RiskAcknowledgementDto[] Acknowledgements, RiskDecisionDto[] Decisions,
    RiskRevisionSummaryDto[] Revisions, bool CanEdit, bool CanSubmit, bool CanReview, bool CanAmend, bool CanAcknowledge,
    string Provenance, DateTimeOffset SavedAt, string SourceVersion);
public sealed record RiskAssessmentRevisionDto(Guid AssessmentId, Guid VesselId, long Revision, string State, string ReasonCode, RiskAssessmentContent Content,
    RiskLinkPin[] Links, RiskTemplatePin? Template, Guid? MethodId, string Hash, Guid ActorId, DateTimeOffset SavedAt, string Provenance);
public sealed record RiskAssessmentListItemDto(Guid Id, string AssessmentNo, string? Title, string State, long Revision, bool? StopWorkRequired,
    long? ApprovedRevision, DateTimeOffset SavedAt, string Provenance, Guid VesselId, string VesselCode, string VesselName, bool CanEdit);
// OP-01: without vesselId the page holds the assessments of every vessel in the reader's scope. CanWrite is the create right for the
// filtered vessel, or for at least one vessel of Vessels when there is no filter. Coverage names a vessel scope that was cut.
public sealed record RiskAssessmentPageDto(RiskAssessmentListItemDto[] Items, int Offset, int Limit, bool HasMore, bool CanWrite,
    OperationVesselDto[] Vessels, string[] Coverage);
// OfflineDraft (OFF-06): CONFIGURED_UNVERIFIED when this reader may prepare offline drafts on the vessel (never a pilot-approved offline mode), else UNAVAILABLE_POLICY.
public sealed record RiskCapabilitiesDto(Guid VesselId, bool CanRead, bool CanWrite, bool CanApprove, bool CanAcknowledge, bool MethodConfigured,
    RiskMethodSummaryDto[] PublishedMethods, string[] LinkKinds, string[] WorkTypes, string SourceVersion, string OfflineDraft);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskAssessmentCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string AssessmentNo,
    RiskAssessmentContent? Content, [property: JsonRequired] RiskLinkRequest[] Links, Guid? TemplateId = null, long? TemplateRevision = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskAssessmentUpdateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] RiskAssessmentContent Content,
    [property: JsonRequired] RiskLinkRequest[] Links);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskAssessmentSubmitCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskAssessmentReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash,
    [property: JsonRequired] string Decision, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskAssessmentAmendCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskAssessmentAcknowledgeCommand([property: JsonRequired] long Revision, [property: JsonRequired] string ContentHash,
    [property: JsonRequired] string Choice, string? Reason = null);

// DEV-105 / T-RISK2-001 (18.01 row 106; 50.01 Rev3 §5-6). The assessment workflow
// (draft -> review requested -> approved/returned) is a human record: the approver is never
// an author or a submitter of the content, in any cycle, and an approval is not a permit, an expert risk
// acceptance or an HSE gate PASS. Approved revisions are immutable; an amendment opens a
// new draft revision that must be reviewed again.
public static class RiskAssessmentEndpoints
{
    private const string Read = "RiskAssessmentRead", Command = "RiskAssessmentCommand";
    internal static bool CanRead(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains("hse.risk.read");
    internal static bool CanWrite(TrustedActor? a, Guid vessel) => CanRead(a) && a!.HasWriteAttribution && a.CanEditVessel(vessel) && a.Permissions.Contains("hse.risk.write");
    internal static bool CanApprove(HttpContext h, TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains("hse.risk.approve") && HumanMembership.Is(h, a);
    internal static bool CanAcknowledge(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains("hse.risk.acknowledge");
    // SEC-HARDENING 25.12.2026 (G3-F1): an approval or periodic review decision is a write on the vessel record. A read-only vessel grant never approves,
    // the same boundary as CanWrite. An acknowledgement is a personal attestation by a listed participant: it needs a human membership, not a vessel edit grant.
    internal static bool CanApproveOn(HttpContext h, TrustedActor? a, Guid vessel) => CanApprove(h, a) && a!.CanEditVessel(vessel);
    internal static bool CanAcknowledgeAs(HttpContext h, TrustedActor? a) => CanAcknowledge(a) && HumanMembership.Is(h, a!);

    public static void MapRiskAssessments(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse/risk-assessments").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("RiskAssessmentList").Produces<RiskAssessmentPageDto>();
        g.MapGet("/capabilities", (HttpContext h, PoseidonDbContext db) => Capabilities(h, db)).WithName("RiskAssessmentCapabilities").Produces<RiskCapabilitiesDto>();
        g.MapGet("/people", (HttpContext h, PoseidonDbContext db) => People(h, db)).WithName("RiskAssessmentPeople").Produces<SafetyPersonDto[]>();
        g.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("RiskAssessmentRead").Produces<RiskAssessmentDto>();
        g.MapGet("/{id:guid}/revisions/{revision:long}", (Guid id, long revision, HttpContext h, PoseidonDbContext db) => RevisionRead(id, revision, h, db))
            .WithName("RiskAssessmentRevisionRead").Produces<RiskAssessmentRevisionDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskAssessmentCreateCommand>(h, db, "RiskAssessmentCreate", Command, true, null, null,
                (a, v) => CanWrite(a, v!.Value), c => c.Id, c => Create(h, c), Fresh(h)))
            .WithName("RiskAssessmentCreate").Accepts<RiskAssessmentCreateCommand>("application/json").Produces<RiskAssessmentDto>().Produces<RiskFailure>(422);
        g.MapPut("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskAssessmentUpdateCommand>(h, db, "RiskAssessmentUpdate", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value), _ => id, c => Update(h, c), Fresh(h)))
            .WithName("RiskAssessmentUpdate").Accepts<RiskAssessmentUpdateCommand>("application/json").Produces<RiskAssessmentDto>();
        g.MapPost("/{id:guid}/submit", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskAssessmentSubmitCommand>(h, db, "RiskAssessmentSubmit", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value), _ => id, Submit, Fresh(h)))
            .WithName("RiskAssessmentSubmit").Accepts<RiskAssessmentSubmitCommand>("application/json").Produces<RiskAssessmentDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/review", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskAssessmentReviewCommand>(h, db, "RiskAssessmentReview", Command, true, id, null,
                (a, v) => CanApproveOn(h, a, v!.Value), _ => id, Review, Fresh(h)))
            .WithName("RiskAssessmentReview").Accepts<RiskAssessmentReviewCommand>("application/json").Produces<RiskAssessmentDto>();
        g.MapPost("/{id:guid}/amend", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskAssessmentAmendCommand>(h, db, "RiskAssessmentAmend", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value), _ => id, Amend, Fresh(h)))
            .WithName("RiskAssessmentAmend").Accepts<RiskAssessmentAmendCommand>("application/json").Produces<RiskAssessmentDto>();
        g.MapPost("/{id:guid}/acknowledgements", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskAssessmentAcknowledgeCommand>(h, db, "RiskAssessmentAcknowledge", Command, true, id, null,
                (a, _) => CanAcknowledgeAs(h, a), _ => id, Acknowledge, Fresh(h)))
            .WithName("RiskAssessmentAcknowledge").Accepts<RiskAssessmentAcknowledgeCommand>("application/json").Produces<RiskAssessmentDto>();
    }

    internal static RiskAssessmentContent Content(string json) => JsonSerializer.Deserialize<RiskAssessmentContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("risk_content_unavailable");
    internal static RiskLinkPin[] Links(string json) => JsonSerializer.Deserialize<RiskLinkPin[]>(json, RiskCommands.Json) ?? [];
    // UAT-RISK-02: a control's evidence reference must be one of the assessment's own pinned Evidence links (the shared evidence register).
    private static Guid[] EvidenceIds(RiskLinkPin[] links) => [.. links.Where(l => l.Kind == "Evidence").Select(l => l.Id)];
    // Evidence is no job: it does not replace the linked work or the scope.
    private static int Jobs(RiskLinkPin[] links) => links.Count(l => l.Kind != "Evidence");
    private static RiskTemplatePin? Template(string? json) => json == null ? null : JsonSerializer.Deserialize<RiskTemplatePin>(json, RiskCommands.Json);
    private static string Hash(Guid vessel, RiskAssessment r) => RegisterStorage.Hash(JsonSerializer.Serialize(new { vessel, r.Id, r.AssessmentNo, r.Revision, r.State,
        content = r.ContentJson, links = r.LinksJson, template = r.TemplateJson, r.MethodId, RiskPolicy.SourceVersion }, RiskCommands.Json));

    internal static async Task<RiskMethodContent?> PublishedMethod(PoseidonDbContext db, Guid? id, CancellationToken ct)
    {
        if (id == null) return null;
        var json = await db.RiskMethods.AsNoTracking().Where(m => m.Id == id && m.Status == RiskPolicy.Published).Select(m => m.ContentJson).SingleOrDefaultAsync(ct);
        return json == null ? null : JsonSerializer.Deserialize<RiskMethodContent>(json, RiskCommands.Json);
    }
    private static void Append(PoseidonDbContext db, RiskAssessment row, string reason, DateTimeOffset now) =>
        db.RiskAssessmentRevisions.Add(new() { TenantId = row.TenantId, VesselId = row.VesselId, AssessmentId = row.Id, Revision = row.Revision, State = row.State,
            ReasonCode = reason, ContentJson = row.ContentJson, LinksJson = row.LinksJson, TemplateJson = row.TemplateJson, MethodId = row.MethodId,
            Hash = row.Hash, ActorId = row.ActorId, SavedAt = now, Provenance = row.Provenance });
    private static void Stamp(RiskAssessment row, Guid vessel, Guid actor, DateTimeOffset now) { row.ActorId = actor; row.SavedAt = now; row.Hash = Hash(vessel, row); }

    private static async Task<bool> MethodVisible(PoseidonDbContext db, Guid? method, CancellationToken ct) => method == null || await db.RiskMethods.AnyAsync(m => m.Id == method, ct);

    // A person who is added has to be able to open the ship and to acknowledge; the writer is always known. A person of an older version stays, also after leaving the company.
    private static async Task<bool> Reachable(HttpContext h, TrustedActor actor, PoseidonDbContext db, Guid vessel, RiskAssessmentContent content, RiskAssessmentContent? before, CancellationToken ct)
    {
        var added = content.Participants.Select(p => p.ActorId).Except((before?.Participants ?? []).Select(p => p.ActorId)).Where(id => id != actor.Id).ToArray(); if (added.Length == 0) return true;
        var ship = await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == vessel, ct); var people = SafetyEventFileEndpoints.Accounts(h, actor.TenantId, ship, CanAcknowledge);
        return added.All(id => people.Any(p => p.Id == id && p.CanOwn));
    }

    // Also the effect of an offline draft create replay (RiskAssessmentOfflineEndpoints): same validation, links and lookups.
    internal static async Task<RiskOutcome> Create(HttpContext h, RiskContext<RiskAssessmentCreateCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value; var db = c.Db;
        if (cmd.Id == Guid.Empty || !RiskPolicy.TextShort(cmd.AssessmentNo) || cmd.AssessmentNo.Length > 50 ||
            cmd.TemplateId == null != (cmd.TemplateRevision == null) || cmd.TemplateId != null && cmd.Content != null || cmd.TemplateId == null && cmd.Content == null)
            return RiskOutcome.Fail(400, "invalid_request");
        if (await db.RiskAssessments.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await db.RiskAssessments.AnyAsync(r => r.AssessmentNo == cmd.AssessmentNo, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        RiskAssessmentContent content; RiskTemplatePin? pin = null;
        if (cmd.TemplateId is { } templateId)
        {
            var revisions = await db.RiskTemplateRevisions.AsNoTracking().Where(r => r.TemplateId == templateId && r.Status == RiskPolicy.Published && r.EffectiveFrom != null)
                .Select(r => new { r.Revision, r.EffectiveFrom, r.ContentJson, r.Hash, r.Status }).ToArrayAsync(c.Ct);
            var chosen = revisions.SingleOrDefault(r => r.Revision == cmd.TemplateRevision);
            if (chosen == null || RiskPolicy.EffectiveState(chosen.Status, chosen.EffectiveFrom, chosen.Revision,
                    revisions.Select(r => (r.Revision, r.EffectiveFrom!.Value)), c.Now) != "CURRENT") return RiskOutcome.Fail(409, "template_not_effective");
            var template = JsonSerializer.Deserialize<RiskTemplateContent>(chosen.ContentJson, RiskCommands.Json)!;
            var tug = await db.Vessels.AsNoTracking().AnyAsync(v => v.Id == vessel && v.Kind == VesselKind.Tug, c.Ct);
            if (!RiskPolicy.AppliesTo(template, tug)) return RiskOutcome.Fail(409, "template_not_effective");
            content = RiskPolicy.FromTemplate(template, Guid.NewGuid); pin = new(templateId, chosen.Revision, chosen.Hash);
        }
        else content = cmd.Content!;
        if (!RiskPolicy.ValidDraft(content)) return RiskOutcome.Fail(400, "invalid_request");
        if (!await MethodVisible(db, content.MethodId, c.Ct)) return RiskOutcome.Fail(400, "linked_resource_unavailable");
        var (links, refused) = await RiskLinkReader.Pin(db, c.Actor, vessel, cmd.Links, [], c.Ct);
        if (links == null) return RiskOutcome.Fail(400, "linked_resource_unavailable", refused);
        if (!RiskPolicy.EvidenceLinked(content, EvidenceIds(links))) return RiskOutcome.Fail(400, "linked_resource_unavailable", ["evidence_ref"]);
        if (!await Reachable(h, c.Actor, db, vessel, content, null, c.Ct)) return RiskOutcome.Fail(400, "linked_resource_unavailable", ["participants"]);
        var row = new RiskAssessment { TenantId = c.Actor.TenantId, VesselId = vessel, Id = cmd.Id, AssessmentNo = cmd.AssessmentNo, Revision = 1, State = RiskPolicy.Draft,
            ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json), LinksJson = JsonSerializer.Serialize(links, RiskCommands.Json),
            TemplateJson = pin == null ? null : JsonSerializer.Serialize(pin, RiskCommands.Json), MethodId = content.MethodId,
            AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), CreatedBy = c.Actor.Id };
        Stamp(row, vessel, c.Actor.Id, c.Now); db.RiskAssessments.Add(row); await db.SaveChangesAsync(c.Ct);
        Append(db, row, pin == null ? "CREATE" : "TEMPLATE_COPY", c.Now); await db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // Everybody who ever wrote or submitted the content, from the immutable revision history. AuthorsJson and SubmittedBy describe only the current cycle.
    internal static async Task<ILookup<Guid, Guid>> Authors(PoseidonDbContext db, Guid[] ids, CancellationToken ct) =>
        (await db.RiskAssessmentRevisions.AsNoTracking().Where(r => ids.Contains(r.AssessmentId)).Select(r => new { r.AssessmentId, r.ActorId, r.ReasonCode }).Distinct().ToArrayAsync(ct))
            .GroupBy(r => r.AssessmentId).SelectMany(g => RiskPolicy.Authors(g.Select(r => (r.ActorId, r.ReasonCode))).Select(actor => (g.Key, Actor: actor))).ToLookup(x => x.Key, x => x.Actor);

    private static Task<RiskAssessment?> Tracked(PoseidonDbContext db, Guid vessel, Guid id, CancellationToken ct) =>
        db.RiskAssessments.SingleOrDefaultAsync(r => r.Id == id && r.VesselId == vessel, ct);

    // Also the effect of a committed offline draft edit replay (expected version = the replay's base version).
    internal static async Task<RiskOutcome> Update(HttpContext h, RiskContext<RiskAssessmentUpdateCommand> c)
    {
        var vessel = c.Vessel!.Value; var row = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State is not (RiskPolicy.Draft or RiskPolicy.Returned)) return RiskOutcome.Fail(409, "invalid_state");
        if (!RiskPolicy.ValidDraft(c.Command.Content)) return RiskOutcome.Fail(400, "invalid_request");
        if (!await MethodVisible(c.Db, c.Command.Content.MethodId, c.Ct)) return RiskOutcome.Fail(400, "linked_resource_unavailable");
        var (links, refused) = await RiskLinkReader.Pin(c.Db, c.Actor, vessel, c.Command.Links, Links(row.LinksJson), c.Ct);
        if (links == null) return RiskOutcome.Fail(400, "linked_resource_unavailable", refused);
        if (!RiskPolicy.EvidenceLinked(c.Command.Content, EvidenceIds(links))) return RiskOutcome.Fail(400, "linked_resource_unavailable", ["evidence_ref"]);
        if (!await Reachable(h, c.Actor, c.Db, vessel, c.Command.Content, Content(row.ContentJson), c.Ct)) return RiskOutcome.Fail(400, "linked_resource_unavailable", ["participants"]);
        row.Revision++; row.State = RiskPolicy.Draft; row.ContentJson = JsonSerializer.Serialize(c.Command.Content, RiskCommands.Json);
        row.LinksJson = JsonSerializer.Serialize(links, RiskCommands.Json); row.MethodId = c.Command.Content.MethodId;
        row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id); row.SubmittedBy = null;
        Stamp(row, vessel, c.Actor.Id, c.Now); await c.Db.SaveChangesAsync(c.Ct); Append(c.Db, row, "EDIT", c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Submit(RiskContext<RiskAssessmentSubmitCommand> c)
    {
        var vessel = c.Vessel!.Value; var row = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion || row.Hash != c.Command.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        var content = Content(row.ContentJson); var method = await PublishedMethod(c.Db, row.MethodId, c.Ct);
        var links = Links(row.LinksJson); var t = RiskPolicy.Submit(row.State, [.. RiskPolicy.SubmitBlockers(content, method, Jobs(links)), .. await RiskLinkReader.Blockers(c.Db, null, vessel, links, c.Ct)]);
        if (t.ToState == null) return t.Failure == "risk_record_incomplete" ? RiskOutcome.Fail(422, t.Failure, t.Blockers) : RiskOutcome.Fail(409, t.Failure!);
        row.Revision++; row.State = t.ToState; row.SubmittedBy = c.Actor.Id;
        Stamp(row, vessel, c.Actor.Id, c.Now); await c.Db.SaveChangesAsync(c.Ct); Append(c.Db, row, "SUBMIT", c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Review(RiskContext<RiskAssessmentReviewCommand> c)
    {
        var vessel = c.Vessel!.Value; var row = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion || row.Hash != c.Command.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        Guid[] involved = [.. RiskCommands.AuthorIds(row.AuthorsJson), .. (await Authors(c.Db, [row.Id], c.Ct))[row.Id], .. row.SubmittedBy is { } submitter ? new[] { submitter } : []];
        var t = RiskPolicy.Review(row.State, c.Command.Decision, c.Actor.Id, await PersonAccounts.Own(c.Db, c.Actor.Id, involved, c.Ct), row.SubmittedBy, c.Command.Reason);
        if (t.ToState == null) return RiskOutcome.Fail(t.Failure == "separation_of_duties" ? 403 : t.Failure == "invalid_reason" ? 400 : 409, t.Failure!);
        // NP-02 QA5: an approval compares persons both ways; the reviewer, every author and the submitter must be linked to persons (PersonAccounts.Distinct).
        if (t.ToState == RiskPolicy.Approved && await PersonAccounts.Distinct(c.Db, c.Actor.Id, [.. involved.Select(x => (Guid?)x)], c.Ct) is { } distinct)
            return RiskOutcome.Fail(PersonAccounts.Status(distinct), distinct == PersonAccounts.SamePerson ? "separation_of_duties" : distinct);
        // Approval re-checks completeness against the current published method (it may have been retired meanwhile) and the linked records. Returning stays possible.
        if (t.ToState == RiskPolicy.Approved)
        {
            var links = Links(row.LinksJson); string[] blockers = [.. RiskPolicy.SubmitBlockers(Content(row.ContentJson), await PublishedMethod(c.Db, row.MethodId, c.Ct), Jobs(links)), .. await RiskLinkReader.Blockers(c.Db, null, vessel, links, c.Ct)];
            if (blockers.Length > 0) return RiskOutcome.Fail(422, "risk_record_incomplete", blockers);
        }
        var reviewed = row.Revision; row.Revision++; row.State = t.ToState; if (t.ToState == RiskPolicy.Approved) row.ApprovedRevision = row.Revision;
        Stamp(row, vessel, c.Actor.Id, c.Now); await c.Db.SaveChangesAsync(c.Ct);
        Append(c.Db, row, c.Command.Decision == "APPROVE" ? "APPROVE" : "RETURN", c.Now);
        c.Db.RiskAssessmentDecisions.Add(new() { TenantId = row.TenantId, VesselId = vessel, Id = Guid.NewGuid(), AssessmentId = row.Id, Revision = reviewed, ResultRevision = row.Revision,
            Decision = c.Command.Decision, ContentHash = c.Command.ContentHash, ActorId = c.Actor.Id, Reason = c.Command.Reason, DecidedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Amend(RiskContext<RiskAssessmentAmendCommand> c)
    {
        var vessel = c.Vessel!.Value; var row = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var t = RiskPolicy.Amend(row.State, c.Command.Reason);
        if (t.ToState == null) return RiskOutcome.Fail(t.Failure == "invalid_reason" ? 400 : 409, t.Failure!);
        row.Revision++; row.State = t.ToState; row.SubmittedBy = null; row.AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id);
        Stamp(row, vessel, c.Actor.Id, c.Now); await c.Db.SaveChangesAsync(c.Ct); Append(c.Db, row, "AMEND", c.Now); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Acknowledge(RiskContext<RiskAssessmentAcknowledgeCommand> c)
    {
        var vessel = c.Vessel!.Value; var row = await c.Db.RiskAssessments.AsNoTracking().SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == vessel, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Revision != c.Command.Revision || row.Hash != c.Command.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        var failure = RiskPolicy.AcknowledgementFailure(row.State, row.ApprovedRevision, c.Command.Revision, Content(row.ContentJson), c.Actor.Id, c.Command.Choice, c.Command.Reason);
        if (failure != null) return RiskOutcome.Fail(failure == "acknowledgment_role_required" ? 403 : failure == "invalid_reason" ? 400 : 409, failure);
        if (await c.Db.RiskAssessmentAcknowledgements.AnyAsync(a => a.AssessmentId == row.Id && a.Revision == c.Command.Revision && a.ActorId == c.Actor.Id, c.Ct))
            return RiskOutcome.Fail(409, "risk_acknowledgement_exists");
        c.Db.RiskAssessmentAcknowledgements.Add(new() { TenantId = row.TenantId, VesselId = vessel, Id = Guid.NewGuid(), AssessmentId = row.Id, Revision = c.Command.Revision,
            ActorId = c.Actor.Id, Choice = c.Command.Choice, ContentHash = c.Command.ContentHash, Reason = c.Command.Reason, RecordedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, c.Command.Revision);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, Guid Vessel, IResult? Failure)> ReadGate(HttpContext h, PoseidonDbContext db, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, true, out var vessel, extra)) return (null, Guid.Empty, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var actor = RiskCommands.Actor(h);
        if (!CanRead(actor) || db.TenantId != actor!.TenantId) return (null, vessel, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
        if (!await RiskCommands.Vessels(db, actor, vessel).AnyAsync(h.RequestAborted)) return (null, vessel, await RiskCommands.Fail(h, Read, 404, "resource_not_found"));
        return (actor, vessel, null);
    }

    // OP-01: vesselId is optional here. Given, the read is the vessel-scoped one of before (400, 403, 404 in that order);
    // absent, the rows of every vessel in a.Scope(db.Vessels) are read, newest first. Query keys stay closed.
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var offset = 0;
        if (!OperationVesselList.KnownKeys(h.Request.Query, "offset") || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter) ||
            h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000))
            return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var actor = RiskCommands.Actor(h); var ct = h.RequestAborted;
        if (!CanRead(actor) || db.TenantId != actor!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        // An unknown and a foreign vessel read the same 404, so no existence leaks.
        var wanted = filter is { } f ? await RiskCommands.Vessels(db, actor, f).SingleOrDefaultAsync(ct) : null;
        if (filter != null && wanted == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        var (scoped, limited) = await OperationVesselList.Scoped(db, actor, ct);
        var names = scoped.ToDictionary(v => v.Id); if (wanted != null) names[wanted.Id] = wanted;
        var ids = wanted != null ? [wanted.Id] : names.Keys.ToArray();
        var rows = await db.RiskAssessments.AsNoTracking().Where(r => ids.Contains(r.VesselId)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Skip(offset).Take(26).ToArrayAsync(ct);
        var items = rows.Take(25).Select(r => { var content = Content(r.ContentJson); var v = names[r.VesselId]; return new RiskAssessmentListItemDto(r.Id, r.AssessmentNo, content.Title, r.State, r.Revision,
            content.StopWorkRequired, r.ApprovedRevision, r.SavedAt, r.Provenance, v.Id, v.Code, v.Name,
            r.State is RiskPolicy.Draft or RiskPolicy.Returned && CanWrite(actor, v.Id)); }).ToArray();
        var vessels = OperationVesselList.Describe(scoped, v => CanWrite(actor, v));
        var canWrite = wanted != null ? CanWrite(actor, wanted.Id) : vessels.Any(v => v.CanWrite);
        await RiskCommands.Audit(h, Read, "Success", filter);
        return Results.Json(new RiskAssessmentPageDto(items, offset, 25, rows.Length > 25, canWrite, vessels,
            limited && wanted == null ? [OperationVesselList.VesselLimitExceeded] : []), RiskCommands.Json);
    }

    private static async Task<IResult> Capabilities(HttpContext h, PoseidonDbContext db)
    {
        var (actor, vessel, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var methods = await db.RiskMethods.AsNoTracking().Where(m => m.Status == RiskPolicy.Published).OrderBy(m => m.Code).ThenByDescending(m => m.Revision)
            .Select(m => new { m.Id, m.Code, m.Revision, m.Status, m.ContentJson }).ToArrayAsync(h.RequestAborted);
        var summaries = methods.Select(m => new RiskMethodSummaryDto(m.Id, m.Code, m.Revision, m.Status, JsonSerializer.Deserialize<RiskMethodContent>(m.ContentJson, RiskCommands.Json)!.Title)).ToArray();
        await RiskCommands.Audit(h, Read, "Success", vessel);
        return Results.Json(new RiskCapabilitiesDto(vessel, true, CanWrite(actor, vessel), CanApproveOn(h, actor, vessel), CanAcknowledgeAs(h, actor), summaries.Length > 0, summaries,
            RiskPolicy.LinkKinds, RiskPolicy.WorkTypes, RiskPolicy.SourceVersion, RiskAssessmentOfflineEndpoints.Capability(h, actor!, vessel)), RiskCommands.Json);
    }

    // The accounts that can take part, by role only. CanOwn = the account may open this vessel and acknowledge an assessment.
    private static async Task<IResult> People(HttpContext h, PoseidonDbContext db)
    {
        var (actor, vessel, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var ship = await RiskCommands.Vessels(db, actor!, vessel).SingleAsync(h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success", vessel);
        return Results.Json(SafetyEventFileEndpoints.Accounts(h, actor!.TenantId, ship, CanAcknowledge), RiskCommands.Json);
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (actor, vessel, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var dto = await Describe(db, actor!, vessel, id, CanApproveOn(h, actor, vessel), h.RequestAborted);
        if (dto == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<IResult> RevisionRead(Guid id, long revision, HttpContext h, PoseidonDbContext db)
    {
        var (_, vessel, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var r = await db.RiskAssessmentRevisions.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.AssessmentId == id && x.Revision == revision, h.RequestAborted);
        if (r == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(new RiskAssessmentRevisionDto(r.AssessmentId, r.VesselId, r.Revision, r.State, r.ReasonCode, Content(r.ContentJson), Links(r.LinksJson),
            Template(r.TemplateJson), r.MethodId, r.Hash, r.ActorId, r.SavedAt, r.Provenance), RiskCommands.Json);
    }

    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, actor, vessel, id, ct) =>
        await Describe(db, actor, vessel!.Value, id, CanApproveOn(h, actor, vessel!.Value), ct);

    internal static async Task<RiskAssessmentDto?> Describe(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, bool approve, CancellationToken ct)
    {
        var r = await db.RiskAssessments.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (r == null) return null;
        var content = Content(r.ContentJson);
        var methodRow = r.MethodId == null ? null : await db.RiskMethods.AsNoTracking().Where(m => m.Id == r.MethodId)
            .Select(m => new { m.Id, m.Code, m.Revision, m.Status, m.ContentJson }).SingleOrDefaultAsync(ct);
        var methodContent = methodRow == null ? null : JsonSerializer.Deserialize<RiskMethodContent>(methodRow.ContentJson, RiskCommands.Json);
        var published = methodRow?.Status == RiskPolicy.Published ? methodContent : null;
        var results = content.Hazards.Select(x => { var residual = RiskPolicy.Residual(published, x); return new RiskHazardResultDto(x.Id, RiskPolicy.Rate(published, x.Initial), residual.Result, residual.Basis, residual.ReviewRequired); }).ToArray();
        var pins = Links(r.LinksJson);
        var decisions = await db.RiskAssessmentDecisions.AsNoTracking().Where(d => d.AssessmentId == id).OrderBy(d => d.Revision)
            .Select(d => new RiskDecisionDto(d.Id, d.Revision, d.ResultRevision, d.Decision, d.ActorId, d.Reason, d.DecidedAt)).ToArrayAsync(ct);
        var acks = await db.RiskAssessmentAcknowledgements.AsNoTracking().Where(a => a.AssessmentId == id).OrderBy(a => a.Revision).ThenBy(a => a.RecordedAt)
            .Select(a => new RiskAcknowledgementDto(a.ActorId, a.Revision, a.Choice, a.Reason, a.RecordedAt)).ToArrayAsync(ct);
        var revisions = await db.RiskAssessmentRevisions.AsNoTracking().Where(x => x.AssessmentId == id).OrderByDescending(x => x.Revision).Take(50)
            .Select(x => new RiskRevisionSummaryDto(x.Revision, x.State, x.ReasonCode, x.Hash, x.ActorId, x.SavedAt)).ToArrayAsync(ct);
        var current = acks.Where(a => a.Revision == r.ApprovedRevision && r.State == RiskPolicy.Approved).Select(a => (a.ActorId, a.Choice));
        string[] blockers = [.. RiskPolicy.SubmitBlockers(content, published, Jobs(pins)), .. r.State == RiskPolicy.Approved ? [] : await RiskLinkReader.Blockers(db, actor, vessel, pins, ct)];
        Guid[] authors = [.. RiskCommands.AuthorIds(r.AuthorsJson), .. (await Authors(db, [id], ct))[id]];
        var editable = r.State is RiskPolicy.Draft or RiskPolicy.Returned && CanWrite(actor, vessel);
        return new(r.Id, r.VesselId, r.AssessmentNo, r.Revision, r.Version, r.State, content, await RiskLinkReader.Describe(db, actor, vessel, pins, ct), Template(r.TemplateJson),
            methodRow == null ? null : new(methodRow.Id, methodRow.Code, methodRow.Revision, methodRow.Status, methodContent!.Title), results, blockers, r.Hash, r.ApprovedRevision,
            RiskPolicy.AcknowledgementState(r.State, content, current), acks, decisions, revisions,
            editable, editable && blockers.Length == 0,
            r.State == RiskPolicy.InReview && approve && !authors.Contains(actor.Id) && r.SubmittedBy != actor.Id,
            r.State == RiskPolicy.Approved && CanWrite(actor, vessel),
            r.State == RiskPolicy.Approved && CanAcknowledge(actor) && content.Participants.Any(p => p.ActorId == actor.Id) &&
                !acks.Any(a => a.ActorId == actor.Id && a.Revision == r.ApprovedRevision),
            r.Provenance, r.SavedAt, RiskPolicy.SourceVersion);
    }
}
