using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] SmsReviewContent Content) { public override string ToString() => nameof(SmsReviewCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] SmsReviewContent Content) { public override string ToString() => nameof(SmsReviewSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewStepCommand([property: JsonRequired] string Action, [property: JsonRequired] uint ExpectedVersion, string? Reason) { public override string ToString() => nameof(SmsReviewStepCommand); }
// Owner and due date with ACCEPT and REASSIGN; with REPORT the proof: a document, a record, or both.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewRecommendationCommand([property: JsonRequired] string Action, [property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason, Guid? OwnerId, DateOnly? DueOn, Guid? DocumentId, string? EvidenceKind = null, Guid? EvidenceId = null)
{ public override string ToString() => nameof(SmsReviewRecommendationCommand); }

// ContentHidden: an unsent draft of the Master; its period and its counts stay with the Master.
public sealed record SmsReviewFleetRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string State, uint Version, int Edition, DateOnly? PeriodFrom, DateOnly? PeriodTo, DateOnly? ReviewedOn,
    int? Deficiencies, int? Recommendations, int AwaitingAnswer, int OpenActions, int OverdueActions, bool CanEdit, bool CanWithdraw, DateTimeOffset SavedAt, bool ContentHidden);
// DueState NO_INTERVAL: the company approved no interval. It never means that the review is in time.
public sealed record SmsReviewDueRow(Guid Id, Guid VesselId, string VesselCode, string VesselName, string DueState, DateOnly? LastReviewedOn, DateOnly? DueOn, int? IntervalDays, long? RuleRevision);
// State UNAVAILABLE: this reader may not open the record, or it is gone. CHANGED: the record was changed after it was linked.
public sealed record SmsReviewEvidenceDto(string Kind, Guid Id, string? Label, string State, long? Revision, string? Href);
public sealed record SmsReviewDocumentDto(Guid Id, string? Label, string? Title, string? Href);
public sealed record SmsReviewActionStepDto(long Revision, string Action, string State, Guid ActorId, Guid? OwnerId, DateOnly? DueOn, string? Reason, Guid? DocumentId, SmsReviewEvidenceDto? Evidence, DateTimeOffset SavedAt);
public sealed record SmsReviewActionDto(Guid Id, string State, uint Version, Guid? OwnerId, DateOnly? DueOn, bool Overdue, string[] Steps, SmsReviewActionStepDto[] History);
public sealed record SmsReviewEditionDto(int Edition, Guid SubmittedBy, DateTimeOffset SubmittedAt, string Hash, SmsReviewContent Content);
public sealed record SmsReviewHistoryDto(long Revision, int Edition, string Action, string State, Guid ActorId, string? Reason, DateTimeOffset SavedAt);
// ContentHidden: the reader sees that a draft exists. Content and Hash are then those of the last edition that was sent, or empty.
public sealed record SmsReviewDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string State, uint Version, int Edition, string? Hash, SmsReviewContent Content, DateOnly? ReviewedOn, Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset SavedAt,
    string[] Missing, string[] Steps, bool CanSave, SmsReviewEvidenceDto[] Evidence, SmsReviewDocumentDto[] Documents, SmsReviewActionDto[] Actions, SmsReviewEditionDto[] Editions, SmsReviewHistoryDto[] History, bool ContentHidden);
public sealed record SmsReviewOptionsDto(SmsReviewEvidenceDto[] Evidence, SmsReviewDocumentDto[] Documents, bool Truncated, SafetyPersonDto[] People);

// NP-11, ISM Code 5.1.5. Only the person appointed as Master of the vessel writes and sends a review; the office answers it and never changes its text.
public static class SmsReviewEndpoints
{
    private const string ReadAction = "SmsReviewRead", Command = "SmsReviewCommand"; private const int Offered = 50;

    public static void MapSmsReviews(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/sms-reviews").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => Fleet(h, db)).WithName("SmsReviewList").Produces<OperationFleetPage<SmsReviewFleetRow>>();
        g.MapGet("/due", (HttpContext h, PoseidonDbContext db) => Due(h, db)).WithName("SmsReviewDue").Produces<OperationFleetPage<SmsReviewDueRow>>();
        g.MapGet("/options", (HttpContext h, PoseidonDbContext db) => Options(h, db)).WithName("SmsReviewOptions").Produces<SmsReviewOptionsDto>();
        g.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("SmsReviewDetail").Produces<SmsReviewDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => Write<SmsReviewCreateCommand>(h, db, "SmsReviewCreate", null, null, c => c.Id, Create)).WithName("SmsReviewCreate")
            .Accepts<SmsReviewCreateCommand>("application/json").Produces<SmsReviewDto>().Produces<RiskFailure>(422);
        g.MapPut("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Write<SmsReviewSaveCommand>(h, db, "SmsReviewSave", id, null, _ => id, Save)).WithName("SmsReviewSave")
            .Accepts<SmsReviewSaveCommand>("application/json").Produces<SmsReviewDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => Write<SmsReviewStepCommand>(h, db, "SmsReviewStep", id, null, _ => id, Step)).WithName("SmsReviewStep")
            .Accepts<SmsReviewStepCommand>("application/json").Produces<SmsReviewDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/recommendations/{recommendationId:guid}/steps", (Guid id, Guid recommendationId, HttpContext h, PoseidonDbContext db) =>
            Write<SmsReviewRecommendationCommand>(h, db, "SmsReviewRecommendationStep", id, recommendationId, _ => id, Answer)).WithName("SmsReviewRecommendationStep")
            .Accepts<SmsReviewRecommendationCommand>("application/json").Produces<SmsReviewDto>().Produces<RiskFailure>(422);
    }

    private static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    internal static bool Reads(TrustedActor? a) => Has(a, SmsReviewPolicy.ReadPermission);
    // A current appointment as Master of exactly this vessel (ship or tug); no permission, administrator right or crew list replaces it.
    private static bool IsMaster(HttpContext h, TrustedActor a, Guid vessel) =>
        DepartureAuthorities.Appointed(h.RequestServices.GetRequiredService<FederationSettings>(), a, vessel, RiskCommands.Now(h)).Length > 0 || TugOperationsAuthorities.Resolve(h, a, vessel, TugOperationsAuthorities.MasterDuties).Length > 0;
    private static bool Holds(HttpContext h, TrustedActor? a, Guid vessel, string right) => Reads(a) && a!.HasWriteAttribution && right switch
    {
        SmsReviewPolicy.Master => Has(a, SmsReviewPolicy.WritePermission) && IsMaster(h, a, vessel),
        SmsReviewPolicy.Dpa => Has(a, SmsReviewPolicy.DpaPermission) && HumanMembership.Is(h, a),
        SmsReviewPolicy.Verifier => Has(a, SmsReviewPolicy.VerifyPermission) && HumanMembership.Is(h, a),
        // The owner is the account the recommendation was given to; the step compares it.
        SmsReviewPolicy.Owner => HumanMembership.Is(h, a),
        _ => false
    };
    internal static SmsReviewContent Content(string json) => JsonSerializer.Deserialize<SmsReviewContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("sms_review_unavailable");
    private static DateOnly Today(HttpContext h) => DateOnly.FromDateTime(RiskCommands.Now(h).UtcDateTime);

    private sealed class Access { public Func<TrustedActor?, bool> Needed = Reads; }
    private sealed record Context<T>(RiskContext<T> C, HttpContext Http, Access Access, Guid Vessel);
    // The exact right depends on the step. It is set while the command runs, and the transport checks it again before it commits.
    private static Task<IResult> Write<T>(HttpContext h, PoseidonDbContext db, string operation, Guid? id, Guid? sub, Func<T, Guid?> resource, Func<Context<T>, Task<RiskOutcome>> apply) where T : class
    {
        var access = new Access();
        return RiskCommands.Run<T>(h, db, operation, Command, true, id, sub, (a, _) => access.Needed(a), resource, c => apply(new(c, h, access, c.Vessel!.Value)),
            // Read access again for the answer: the right of the step may have ended with it.
            async (d, a, vessel, rid, ct) => await Read(h, d, a, vessel!.Value, rid, ct));
    }

    private static void Record(PoseidonDbContext db, SmsReview row, string action, Guid actor, string? reason, DateTimeOffset now) => db.SmsReviewRevisions.Add(new()
    { TenantId = row.TenantId, VesselId = row.VesselId, ReviewId = row.Id, Revision = row.Revision, Edition = row.Edition, State = row.State, Action = action, ContentJson = row.ContentJson, Hash = row.Hash, ActorId = actor, Reason = reason, SavedAt = now });
    private static void Record(PoseidonDbContext db, SmsReviewAction row, string action, Guid actor, string? reason, Guid? document, DateTimeOffset now, SmsReviewEvidenceDto? proof = null) => db.SmsReviewActionSteps.Add(new()
    { TenantId = row.TenantId, VesselId = row.VesselId, ActionId = row.Id, Revision = row.Revision, Action = action, State = row.State, ActorId = actor, OwnerId = row.OwnerId, DueOn = row.DueOn, Reason = reason, DocumentId = document, EvidenceKind = proof?.Kind, EvidenceId = proof?.Id, EvidenceRevision = proof?.Revision, SavedAt = now });
    private static string Hash(SmsReview row) => RegisterStorage.Hash(JsonSerializer.Serialize(new { row.Id, row.Edition, content = row.ContentJson }, RiskCommands.Json));
    private static void Fill(SmsReview row, SmsReviewContent content)
    {
        row.ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json); row.PeriodFrom = content.PeriodFrom; row.PeriodTo = content.PeriodTo; row.Hash = Hash(row);
    }

    // New links must be open to the Master now and get the present revision. A link that was already there keeps its first revision, also when the reader lost access.
    private static async Task<(SmsReviewContent? Content, string? Refused)> Pin(PoseidonDbContext db, TrustedActor a, Guid vessel, SmsReviewContent content, SmsReviewContent before, CancellationToken ct)
    {
        var fresh = content.Evidence.Where(e => before.Evidence.All(b => (b.Kind, b.Id) != (e.Kind, e.Id))).ToArray(); var found = await Evidence(db, a, vessel, fresh, ct);
        if (found.Length != fresh.Length) return (null, "evidence");
        var documents = content.Recommendations.Select(r => r.DocumentId).OfType<Guid>().Distinct().Where(d => before.Recommendations.All(b => b.DocumentId != d)).ToArray();
        if ((await Documents(db, a, vessel, documents, ct)).Length != documents.Length) return (null, "document");
        return (content with { Evidence = [.. content.Evidence.Select(e => e with { Revision = before.Evidence.SingleOrDefault(b => (b.Kind, b.Id) == (e.Kind, e.Id))?.Revision ?? found.Single(f => (f.Kind, f.Id) == (e.Kind, e.Id)).Revision })] }, null);
    }

    private static async Task<RiskOutcome> Create(Context<SmsReviewCreateCommand> x)
    {
        var c = x.C; var cmd = c.Command;
        x.Access.Needed = a => Holds(x.Http, a, x.Vessel, SmsReviewPolicy.Master);
        if (!x.Access.Needed(c.Actor)) return Refused(c.Actor);
        if (cmd.Id == Guid.Empty || !SmsReviewPolicy.Valid(cmd.Content)) return RiskOutcome.Fail(400, "invalid_request");
        if (await c.Db.SmsReviews.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var (content, refused) = await Pin(c.Db, c.Actor, x.Vessel, cmd.Content, SmsReviewContent.Empty, c.Ct); if (content == null) return RiskOutcome.Fail(422, "unresolved_reference", [refused!]);
        var row = new SmsReview { TenantId = c.Actor.TenantId, VesselId = x.Vessel, Id = cmd.Id, CreatedBy = c.Actor.Id, CreatedAt = c.Now, SavedAt = c.Now };
        Fill(row, content); c.Db.SmsReviews.Add(row); Record(c.Db, row, "CREATE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    // Somebody with the permission but without the appointment learns why.
    private static RiskOutcome Refused(TrustedActor a) => RiskOutcome.Fail(403, Has(a, SmsReviewPolicy.WritePermission) ? "master_appointment_required" : "permission_denied");

    private static async Task<RiskOutcome> Save(Context<SmsReviewSaveCommand> x)
    {
        var c = x.C; var row = await c.Db.SmsReviews.SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == x.Vessel, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        x.Access.Needed = a => Holds(x.Http, a, x.Vessel, SmsReviewPolicy.Master); if (!x.Access.Needed(c.Actor)) return Refused(c.Actor);
        if (!SmsReviewPolicy.Valid(c.Command.Content)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State != SmsReviewPolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        var before = Content(row.ContentJson); var closed = SmsReviewPolicy.Decided; var decided = await c.Db.SmsReviewActions.AsNoTracking().Where(a => a.ReviewId == row.Id && closed.Contains(a.State)).Select(a => a.Id).ToArrayAsync(c.Ct);
        if (!SmsReviewPolicy.Keeps(before, c.Command.Content, decided)) return RiskOutcome.Fail(409, "sms_review_recommendation_decided");
        // The id of a recommendation belongs to one review for ever.
        var ids = c.Command.Content.Recommendations.Select(r => r.Id).ToArray(); if (await c.Db.SmsReviewActions.AnyAsync(a => ids.Contains(a.Id) && a.ReviewId != row.Id, c.Ct)) return RiskOutcome.Fail(400, "invalid_request");
        var (content, refused) = await Pin(c.Db, c.Actor, x.Vessel, c.Command.Content, before, c.Ct); if (content == null) return RiskOutcome.Fail(422, "unresolved_reference", [refused!]);
        // A correction stays the only review of its period.
        if (row.Edition > 1 && await Sent(c.Db, row, content, c.Ct)) return RiskOutcome.Fail(409, "sms_review_period_exists");
        Fill(row, content); row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, "SAVE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // Another review of the same vessel that was sent ashore at least once and shares a day with this period.
    private static Task<bool> Sent(PoseidonDbContext db, SmsReview row, SmsReviewContent content, CancellationToken ct) => db.SmsReviews.AsNoTracking().AnyAsync(r => r.VesselId == row.VesselId && r.Id != row.Id && r.PeriodFrom <= content.PeriodTo && r.PeriodTo >= content.PeriodFrom &&
        (r.Edition > 1 || r.State != SmsReviewPolicy.Draft && r.State != SmsReviewPolicy.Withdrawn), ct);
    // Who accepted a recommendation or gave it to its owner.
    private static Task<Guid[]> Deciders(PoseidonDbContext db, Guid action, CancellationToken ct) => db.SmsReviewActionSteps.AsNoTracking().Where(s => s.ActionId == action && (s.Action == "ACCEPT" || s.Action == "REASSIGN")).Select(s => s.ActorId).Distinct().ToArrayAsync(ct);

    private static Task<Guid[]> Authors(PoseidonDbContext db, Guid review, CancellationToken ct)
    {
        var writing = SmsReviewPolicy.AuthorActions;
        return db.SmsReviewRevisions.AsNoTracking().Where(r => r.ReviewId == review && writing.Contains(r.Action)).Select(r => r.ActorId).Distinct().ToArrayAsync(ct);
    }
    private static RiskOutcome People(string refusal) => RiskOutcome.Fail(refusal == "invalid_reason" ? 400 : 403, refusal);

    private static async Task<RiskOutcome> Step(Context<SmsReviewStepCommand> x)
    {
        var c = x.C; var cmd = c.Command; var row = await c.Db.SmsReviews.SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == x.Vessel, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (cmd.Reason != null && !RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_reason");
        if (!SmsReviewPolicy.Actions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (SmsReviewPolicy.Step(row.State, cmd.Action) is not { } step) return RiskOutcome.Fail(409, "invalid_state");
        x.Access.Needed = a => Holds(x.Http, a, x.Vessel, step.Right); if (!x.Access.Needed(c.Actor)) return step.Right == SmsReviewPolicy.Master ? Refused(c.Actor) : RiskOutcome.Fail(403, "permission_denied");
        if (SmsReviewPolicy.Take(step, cmd.Reason, c.Actor.Id, await Authors(c.Db, row.Id, c.Ct)) is { } refusal) return People(refusal);
        // A correction that replaces a submitted edition is finished, not withdrawn: the earlier edition and its answers would lose their review.
        if (cmd.Action == "WITHDRAW" && row.Edition > 1) return RiskOutcome.Fail(409, "invalid_state");
        var content = Content(row.ContentJson); var today = DateOnly.FromDateTime(c.Now.UtcDateTime);
        if (cmd.Action == "SUBMIT")
        {
            if (SmsReviewPolicy.Missing(content, today) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "sms_review_incomplete", missing);
            if (await Sent(c.Db, row, content, c.Ct)) return RiskOutcome.Fail(409, "sms_review_period_exists");
            var actions = await c.Db.SmsReviewActions.Where(a => a.ReviewId == row.Id).ToArrayAsync(c.Ct); var wanted = content.Recommendations.Select(r => r.Id).ToArray();
            if (await c.Db.SmsReviewActions.AnyAsync(a => wanted.Contains(a.Id) && a.ReviewId != row.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            foreach (var id in wanted.Where(id => actions.All(a => a.Id != id)))
            {
                var added = new SmsReviewAction { TenantId = row.TenantId, VesselId = row.VesselId, ReviewId = row.Id, Id = id, SavedAt = c.Now }; c.Db.SmsReviewActions.Add(added); Record(c.Db, added, "OPEN", c.Actor.Id, null, null, c.Now);
            }
            // A returned or unanswered recommendation is asked again with its new text; one that the Master took out is withdrawn.
            foreach (var kept in actions.Where(a => !SmsReviewPolicy.Decided.Contains(a.State)))
            {
                var there = wanted.Contains(kept.Id); if (!there && kept.State == SmsReviewPolicy.Withdrawn) continue;
                kept.State = there ? SmsReviewPolicy.Awaiting : SmsReviewPolicy.Withdrawn; kept.Revision++; kept.SavedAt = c.Now; Record(c.Db, kept, there ? "REOPEN" : "WITHDRAW", c.Actor.Id, null, null, c.Now);
            }
            row.ReviewedOn = today;
        }
        // The day of the edition before the reader. Which edition counts for the interval is decided by the acknowledgements (Due).
        if (cmd.Action is "RETURN" or "WITHDRAW" || cmd.Action == "REVISE" && row.State != SmsReviewPolicy.Acknowledged) row.ReviewedOn = null;
        if (cmd.Action == "REVISE") { row.Edition++; row.Hash = Hash(row); }
        row.State = step.To; row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, cmd.Action, c.Actor.Id, cmd.Reason, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Answer(Context<SmsReviewRecommendationCommand> x)
    {
        var c = x.C; var cmd = c.Command; var review = await c.Db.SmsReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == x.Vessel, c.Ct);
        var row = review == null ? null : await c.Db.SmsReviewActions.SingleOrDefaultAsync(a => a.Id == c.SubId && a.ReviewId == review.Id, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (!RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_reason");
        if (!SmsReviewPolicy.ActionSteps.Contains(cmd.Action) || SmsReviewPolicy.Assigns(cmd.Action) != (cmd.OwnerId != null) || (cmd.OwnerId != null) != (cmd.DueOn != null) || (cmd.DocumentId != null || cmd.EvidenceId != null || cmd.EvidenceKind != null) && cmd.Action != "REPORT" ||
            (cmd.EvidenceId != null) != (cmd.EvidenceKind != null) || cmd.EvidenceKind != null && !SmsReviewPolicy.EvidenceKinds.Contains(cmd.EvidenceKind)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (SmsReviewPolicy.RecommendationStep(row.State, cmd.Action) is not { } step) return RiskOutcome.Fail(409, "invalid_state");
        x.Access.Needed = a => Holds(x.Http, a, x.Vessel, step.Right); if (!x.Access.Needed(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        if (SmsReviewPolicy.Take(step, cmd.Reason, c.Actor.Id, await Authors(c.Db, review!.Id, c.Ct), row.OwnerId, row.ReportedBy, await Deciders(c.Db, row.Id, c.Ct)) is { } refusal) return People(refusal);
        // Work is reported with a linked proof, so nothing is closed on words alone.
        if (cmd is { Action: "REPORT", DocumentId: null, EvidenceId: null }) return RiskOutcome.Fail(422, "sms_review_evidence_required");
        // The first answer belongs to the review that lies before the office. Work that was accepted goes on while the Master corrects other parts.
        if (row.State == SmsReviewPolicy.Awaiting && review.State != SmsReviewPolicy.Acknowledged) return RiskOutcome.Fail(409, "sms_review_not_acknowledged");
        if (cmd.OwnerId is { } owner)
        {
            if (cmd.DueOn < DateOnly.FromDateTime(c.Now.UtcDateTime)) return RiskOutcome.Fail(400, "invalid_request");
            var vessel = await RiskCommands.Vessels(c.Db, c.Actor, x.Vessel).SingleAsync(c.Ct); if (!Owners(x.Http, c.Actor.TenantId, vessel).Any(p => p.Id == owner && p.CanOwn)) return RiskOutcome.Fail(422, "assignee_unavailable", ["owner"]);
            row.OwnerId = owner; row.DueOn = cmd.DueOn;
        }
        if (cmd.DocumentId is { } document && (await Documents(c.Db, c.Actor, x.Vessel, [document], c.Ct)).Length == 0) return RiskOutcome.Fail(422, "unresolved_reference", ["document"]);
        var proof = cmd.EvidenceId is { } record ? (await Evidence(c.Db, c.Actor, x.Vessel, [new(cmd.EvidenceKind!, record, null, null)], c.Ct)).SingleOrDefault() : null; if (cmd.EvidenceId != null && proof?.Revision == null) return RiskOutcome.Fail(422, "unresolved_reference", ["evidence"]);
        if (cmd.Action == "REPORT") row.ReportedBy = c.Actor.Id; else if (cmd.Action == "REJECT") row.ReportedBy = null; else if (cmd.Action == "VERIFY") row.VerifiedBy = c.Actor.Id;
        row.State = step.To; row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, cmd.Action, c.Actor.Id, cmd.Reason, cmd.DocumentId, c.Now, proof);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(review.Id, review.Revision);
    }

    // CanOwn: the account can open this review, so it can report about the recommendation.
    private static SafetyPersonDto[] Owners(HttpContext h, Guid tenant, Vessel vessel) => SafetyEventFileEndpoints.Accounts(h, tenant, vessel, a => Reads(a) && a.HasWriteAttribution);

    // The records of this vessel that the reader may open now, each under the rule of its own module. wanted null: the newest ones, to choose from.
    private static async Task<SmsReviewEvidenceDto[]> Evidence(PoseidonDbContext db, TrustedActor a, Guid vessel, IReadOnlyCollection<SmsReviewEvidence>? wanted, CancellationToken ct, int take = SmsReviewPolicy.MaxEvidence)
    {
        var result = new List<SmsReviewEvidenceDto>(); Guid[] Ids(string kind) => wanted?.Where(w => w.Kind == kind).Select(w => w.Id).ToArray() ?? []; var all = wanted == null; bool Asks(Guid[] ids) => all || ids.Length > 0;
        var drills = Ids("DRILL");
        if (Asks(drills) && Has(a, SafetyRecordPolicy.ReadPermission)) result.AddRange((await db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == SafetyRecordPolicy.Drill && (all ? r.State == "REVIEWED" || r.State == "EXECUTED" : drills.Contains(r.Id)))
            .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(take).Select(r => new { r.Id, r.Scenario, r.DrilledOn, r.State, r.Revision }).ToArrayAsync(ct))
            .Select(r => new SmsReviewEvidenceDto("DRILL", r.Id, ReferenceText.Join(r.Scenario, r.DrilledOn?.ToString("yyyy-MM-dd")), r.State, r.Revision, $"/app/emergency-readiness/{vessel}")));
        foreach (var kind in new[] { "INSPECTION", "FINDING", "CHANGE" }) if (Ids(kind) is var ids && Asks(ids))
            result.AddRange((await ManagementReviewInputs.Rows(db, a, kind, all ? null : ids, all ? take : ids.Length, ct, vessel)).Select(i => new SmsReviewEvidenceDto(kind, i.Id, ReferenceText.Join(i.Label, i.Title), i.State, i.Revision, i.Href)));
        var events = Ids("SAFETY_EVENT");
        if (Asks(events) && SafetyEventAccess.Reader(a)) result.AddRange((await db.SafetyEvents.AsNoTracking().Where(e => e.VesselId == vessel && e.State != SafetyEventPolicy.Draft && e.State != SafetyEventPolicy.Withdrawn && (all || events.Contains(e.Id)))
            .OrderByDescending(e => e.SavedAt).ThenBy(e => e.Id).Take(take).Select(e => new { e.Id, e.EventNo, e.State, e.Revision }).ToArrayAsync(ct)).Select(e => new SmsReviewEvidenceDto("SAFETY_EVENT", e.Id, e.EventNo, e.State, e.Revision, $"/app/safety-events?vessel={vessel}&event={e.Id}")));
        // A ledger is named by its period only: whose it is stays in the module of the rest hours.
        var ledgers = Ids("WORK_REST");
        if (Asks(ledgers) && CrewPlanningEndpoints.Has(a, "crew.work_rest.read")) result.AddRange((await db.CrewDutyLedgers.AsNoTracking().Where(l => l.VesselId == vessel && (all || ledgers.Contains(l.Id)))
            .OrderByDescending(l => l.CoverageEnd).ThenBy(l => l.Id).Take(take).Select(l => new { l.Id, l.CoverageStart, l.CoverageEnd, l.State, l.Revision }).ToArrayAsync(ct))
            .Select(l => new SmsReviewEvidenceDto("WORK_REST", l.Id, $"{l.CoverageStart.UtcDateTime:yyyy-MM-dd} - {l.CoverageEnd.UtcDateTime:yyyy-MM-dd}", l.State, l.Revision, null)));
        return [.. result];
    }
    private static async Task<SmsReviewDocumentDto[]> Documents(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid[]? ids, CancellationToken ct, int take = Offered) => ids is { Length: 0 } ? [] :
        [.. (await ManagementReviewInputs.Rows(db, a, "DOCUMENT", ids, ids?.Length ?? take, ct, vessel)).Select(d => new SmsReviewDocumentDto(d.Id, d.Label, d.Title, d.Href))];

    private static async Task<SmsReviewDto?> Read(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vesselId, Guid id, CancellationToken ct)
    {
        if (!Reads(a) || await RiskCommands.Vessels(db, a, vesselId).SingleOrDefaultAsync(ct) is not { } vessel || await db.SmsReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.VesselId == vesselId, ct) is not { } row) return null;
        var editions = (await db.SmsReviewRevisions.AsNoTracking().Where(r => r.ReviewId == id && r.Action == "SUBMIT").OrderByDescending(r => r.Revision).Take(50).ToArrayAsync(ct)).Select(r => new SmsReviewEditionDto(r.Edition, r.ActorId, r.SavedAt, r.Hash, Content(r.ContentJson))).ToArray();
        // What the Master has not sent is read by the appointed Master of the vessel only, who may have taken the draft over from the one before.
        var hidden = Unsent(row) && !Holds(h, a, vesselId, SmsReviewPolicy.Master); var content = hidden ? editions.FirstOrDefault()?.Content ?? SmsReviewContent.Empty : Content(row.ContentJson); var authors = await Authors(db, id, ct); var reason = new string('x', 10); var today = Today(h);
        var rights = new[] { SmsReviewPolicy.Master, SmsReviewPolicy.Dpa, SmsReviewPolicy.Owner, SmsReviewPolicy.Verifier }.Where(r => Holds(h, a, vesselId, r)).ToArray();
        var found = await Evidence(db, a, vesselId, content.Evidence, ct);
        var evidence = content.Evidence.Select(e => found.SingleOrDefault(f => (f.Kind, f.Id) == (e.Kind, e.Id)) is { } f ? f with { State = f.Revision == e.Revision ? "CURRENT" : "CHANGED", Revision = e.Revision } : new SmsReviewEvidenceDto(e.Kind, e.Id, null, "UNAVAILABLE", e.Revision, null)).ToArray();
        var actions = await db.SmsReviewActions.AsNoTracking().Where(x => x.ReviewId == id).ToArrayAsync(ct); var actionIds = actions.Select(x => x.Id).ToArray();
        var steps = (await db.SmsReviewActionSteps.AsNoTracking().Where(s => actionIds.Contains(s.ActionId)).OrderByDescending(s => s.Revision).Take(1000).ToArrayAsync(ct)).ToLookup(s => s.ActionId);
        var documentIds = content.Recommendations.Select(r => r.DocumentId).Concat(steps.SelectMany(s => s).Select(s => s.DocumentId)).OfType<Guid>().Distinct().ToArray(); var documents = await Documents(db, a, vesselId, documentIds, ct);
        var history = await db.SmsReviewRevisions.AsNoTracking().Where(r => r.ReviewId == id).OrderByDescending(r => r.Revision).Take(300).Select(r => new SmsReviewHistoryDto(r.Revision, r.Edition, r.Action, r.State, r.ActorId, r.Reason, r.SavedAt)).ToArrayAsync(ct);
        var deciders = steps.ToDictionary(s => s.Key, s => s.Where(x => x.Action is "ACCEPT" or "REASSIGN").Select(x => x.ActorId).ToArray());
        var reports = steps.SelectMany(s => s).Where(s => s.EvidenceId != null).ToArray(); var proofs = await Evidence(db, a, vesselId, [.. reports.Select(s => (Kind: s.EvidenceKind!, Id: s.EvidenceId!.Value)).Distinct().Select(e => new SmsReviewEvidence(e.Kind, e.Id, null, null))], ct);
        SmsReviewEvidenceDto? Proof(SmsReviewActionStep s) => s.EvidenceId is not { } e ? null : proofs.FirstOrDefault(p => (p.Kind, p.Id) == (s.EvidenceKind, e)) is { } p ? p with { State = p.Revision == s.EvidenceRevision ? "CURRENT" : "CHANGED", Revision = s.EvidenceRevision } : new(s.EvidenceKind!, e, null, "UNAVAILABLE", s.EvidenceRevision, null);
        return new(row.Id, row.VesselId, vessel.Code, vessel.Name, row.State, row.Version, row.Edition, hidden ? editions.FirstOrDefault()?.Hash : row.Hash, content, row.ReviewedOn, row.CreatedBy, row.CreatedAt, row.SavedAt, row.State == SmsReviewPolicy.Draft && !hidden ? SmsReviewPolicy.Missing(content, today) : [],
            [.. SmsReviewPolicy.Steps.Where(s => s.From == row.State && rights.Contains(s.Right) && (s.Action != "WITHDRAW" || row.Edition == 1) && SmsReviewPolicy.Take(s, reason, a.Id, authors) == null).Select(s => s.Action)],
            row.State == SmsReviewPolicy.Draft && rights.Contains(SmsReviewPolicy.Master), evidence, [.. documentIds.Select(d => documents.SingleOrDefault(x => x.Id == d) ?? new(d, null, null, null))],
            [.. actions.Select(x => new SmsReviewActionDto(x.Id, x.State, x.Version, x.OwnerId, x.DueOn, Late(x, today), [.. SmsReviewPolicy.RecommendationSteps.Where(s => s.From == x.State && rights.Contains(s.Right) && (x.State != SmsReviewPolicy.Awaiting || row.State == SmsReviewPolicy.Acknowledged) &&
                SmsReviewPolicy.Take(s, reason, a.Id, authors, x.OwnerId, x.ReportedBy, deciders.GetValueOrDefault(x.Id) ?? []) == null).Select(s => s.Action)], [.. steps[x.Id].Select(s => new SmsReviewActionStepDto(s.Revision, s.Action, s.State, s.ActorId, s.OwnerId, s.DueOn, s.Reason, s.DocumentId, Proof(s), s.SavedAt))]))], editions, history, hidden);
    }
    private static bool Unsent(SmsReview r) => r.State is SmsReviewPolicy.Draft or SmsReviewPolicy.Withdrawn;
    private static bool Late(SmsReviewAction x, DateOnly today) => x.State is SmsReviewPolicy.Accepted or SmsReviewPolicy.Reported && x.DueOn < today;

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h);
        if (!Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied", id);
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query", id);
        if (await Read(h, db, a, vessel, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<IResult> Options(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var a = RiskCommands.Actor(h); var ct = h.RequestAborted;
        if (!Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        if (!RiskCommands.Query(h, true, out var id)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        if (await RiskCommands.Vessels(db, a, id).SingleOrDefaultAsync(ct) is not { } vessel) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found");
        var evidence = await Evidence(db, a, id, null, ct, Offered + 1); var documents = await Documents(db, a, id, null, ct, Offered + 1); var kinds = evidence.GroupBy(e => e.Kind).ToArray();
        // The list of the accounts is for the person who gives a recommendation to somebody.
        var dto = new SmsReviewOptionsDto([.. kinds.SelectMany(k => k.Take(Offered))], [.. documents.Take(Offered)], documents.Length > Offered || kinds.Any(k => k.Count() > Offered), Holds(h, a, id, SmsReviewPolicy.Dpa) ? Owners(h, a.TenantId, vessel) : []);
        await RiskCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal; var ct = h.RequestAborted; var ids = g.Reach.Ids; var today = Today(h);
        var rows = await db.SmsReviews.AsNoTracking().Where(r => ids.Contains(r.VesselId)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(OperationFleet.Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(OperationFleet.Page).ToArray(); var reviews = shown.Select(r => r.Id).ToArray(); var actions = (await db.SmsReviewActions.AsNoTracking().Where(x => reviews.Contains(x.ReviewId)).ToArrayAsync(ct)).ToLookup(x => x.ReviewId);
        var masters = g.Reach.Scoped.Select(v => v.Id).Where(v => Holds(h, g.Actor, v, SmsReviewPolicy.Master)).ToHashSet();
        var items = shown.Select(r => {
            var vessel = g.Reach.Named(r.VesselId); var content = Content(r.ContentJson); var draft = r.State == SmsReviewPolicy.Draft && masters.Contains(r.VesselId); var hidden = Unsent(r) && !masters.Contains(r.VesselId);
            return new SmsReviewFleetRow(r.Id, vessel.Id, vessel.Code, vessel.Name, r.State, r.Version, r.Edition, hidden ? null : r.PeriodFrom, hidden ? null : r.PeriodTo, r.ReviewedOn, hidden ? null : content.Sections.Count(s => s.Result == "DEFICIENT"), hidden ? null : content.Recommendations.Length,
                actions[r.Id].Count(x => x.State == SmsReviewPolicy.Awaiting), actions[r.Id].Count(x => x.State is SmsReviewPolicy.Accepted or SmsReviewPolicy.Reported), actions[r.Id].Count(x => Late(x, today)), draft, draft && r.Edition == 1, r.SavedAt, hidden);
        }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, Reads, items, rows.Length > OperationFleet.Page, masters.Contains);
    }

    private static async Task<IResult> Due(HttpContext h, PoseidonDbContext db)
    {
        var g = await OperationFleet.Open(h, db, ReadAction, Reads, shipsOnly: false); if (g.Refusal != null) return g.Refusal; var ct = h.RequestAborted; var ids = g.Reach.Ids; var today = Today(h);
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.SmsReview, ct); var days = rule == null ? null : CompanyRuleEndpoints.Content(rule).Items.Single().IntervalDays;
        // An edition counts from its submission once the office acknowledged it, and it keeps counting until a newer one is acknowledged: a correction, a new submission or a return takes nothing away.
        var last = await db.SmsReviewRevisions.AsNoTracking().Where(r => ids.Contains(r.VesselId) && r.Action == "SUBMIT" && db.SmsReviewRevisions.Any(k => k.ReviewId == r.ReviewId && k.Edition == r.Edition && k.Action == "ACKNOWLEDGE"))
            .GroupBy(r => r.VesselId).Select(r => new { Vessel = r.Key, On = r.Max(x => x.SavedAt) }).ToDictionaryAsync(r => r.Vessel, r => (DateOnly?)DateOnly.FromDateTime(r.On.UtcDateTime), ct);
        var items = g.Reach.Read.Select(v => { var on = last.GetValueOrDefault(v.Id); var due = SmsReviewPolicy.Due(on, days, today); return new SmsReviewDueRow(v.Id, v.Id, v.Code, v.Name, due.State, on, due.Date, days, rule?.Revision); }).ToArray();
        return await OperationFleet.Answer(h, db, ReadAction, g, Reads, items, false, _ => false);
    }
}
