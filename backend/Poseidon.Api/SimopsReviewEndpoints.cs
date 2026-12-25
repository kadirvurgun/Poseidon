using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SimopsReviewCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid PermitId, [property: JsonRequired] SimopsReviewContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SimopsReviewUpdateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] SimopsReviewContent Content);
// Submission binds the content the submitter saw (ContentHash); the server then freezes the overlap set it reads itself.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SimopsReviewSubmitCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Reason);
// Paragraph 177: {decision APPROVE|RETURN|REJECT, contentHash, reason}; the hash covers the content and the frozen membership hash.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SimopsReviewDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Reason);
// REVISE and WITHDRAW take a reason only.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SimopsReviewReasonCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);

public sealed record SimopsParticipantDto(Guid PermitId, string PermitNo, string? WorkType, string State, DateTimeOffset PlannedFrom, DateTimeOffset PlannedTo, string? Location, string[] Matches);
public sealed record SimopsReviewEventDto(long Revision, string Action, string State, string? Reason, bool ActorIsYou, DateTimeOffset RecordedAt);
// The review record as one reader sees it. Participants: the frozen membership once submitted (MembershipFrozen), the live overlap set before.
// Use: CURRENT only for an APPROVED review whose frozen set equals the live set (REVIEW_REQUIRED otherwise). Actions: the commands this reader may send now.
// Independence: for a reader holding a decision right, OK or the reason the reader may not decide (decider_is_author | decider_in_work); null otherwise.
public sealed record SimopsReviewDto(Guid Id, Guid PermitId, long Revision, uint Version, string State, string Use, SimopsReviewContent Content, string ContentHash,
    bool MembershipFrozen, SimopsParticipantDto[] Participants, string? MembershipHash, bool SubmittedByYou, DateTimeOffset? SubmittedAt, string? Decision, string? DecisionReason,
    bool DecidedByYou, string[] DeciderRoles, DateTimeOffset? DecidedAt, string[] Missing, string[] Actions, string? Independence, SimopsReviewEventDto[] Events,
    string Provenance, DateTimeOffset SavedAt, string SourceVersion);

// SIMOPS review record (50.01 Rev3 paragraphs 175-177, 831-838, N29 paragraph 463, SIM-01 paragraph 639). Each command has its own right; the
// decision belongs to an independent coordinator (hse.simops.review.<decision>), never to the people who wrote the review or work under a permit of
// the set. Every command returns the subject permit with its gate, since the review exists to open or keep closed that permit's SIMOPS row.
public static class SimopsReviewEndpoints
{
    private const string Command = "PermitCommand";
    private const int MaxHistory = 20, MaxEvents = 100;

    private static bool Has(TrustedActor? a, string permission) => PermitToWorkEndpoints.CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(permission);
    // Preparing a review is vessel work; deciding it is not bound to the vessel edit right (like the permit approval).
    private static bool Prepare(TrustedActor? a, Guid vessel, string permission) => Has(a, permission) && a!.CanEditVessel(vessel);
    private static bool Decides(TrustedActor? a, string? decision) => decision == null ? SimopsReviewPolicy.DecisionPermissions.Any(p => Has(a, p)) : Has(a, SimopsReviewPolicy.PermissionFor(decision));

    public static void MapSimopsReviews(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse/simops-reviews").RequireAuthorization("DirectoryRead");
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SimopsReviewCreateCommand>(h, db, "SimopsReviewCreate", Command, true, null, null,
                (a, v) => Prepare(a, v!.Value, SimopsReviewPolicy.CreatePermission) && CertificateRenewalEndpoints.Human(h, a), c => c.Id, Create, Fresh(h)))
            .WithName("SimopsReviewCreate").Accepts<SimopsReviewCreateCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        g.MapPut("/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SimopsReviewUpdateCommand>(h, db, "SimopsReviewUpdate", Command, true, id, null,
                (a, v) => Prepare(a, v!.Value, SimopsReviewPolicy.UpdatePermission) && CertificateRenewalEndpoints.Human(h, a), _ => id, Update, Fresh(h)))
            .WithName("SimopsReviewUpdate").Accepts<SimopsReviewUpdateCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/submit", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SimopsReviewSubmitCommand>(h, db, "SimopsReviewSubmit", Command, true, id, null,
                (a, v) => Prepare(a, v!.Value, SimopsReviewPolicy.SubmitPermission) && CertificateRenewalEndpoints.Human(h, a), _ => id, Submit, Fresh(h)))
            .WithName("SimopsReviewSubmit").Accepts<SimopsReviewSubmitCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        // The right of the exact decision is checked again once the body is known, and again before the commit.
        g.MapPost("/{id:guid}/review", (Guid id, HttpContext h, PoseidonDbContext db) =>
        {
            string? decision = null;
            return RiskCommands.Run<SimopsReviewDecisionCommand>(h, db, "SimopsReviewDecide", Command, true, id, null,
                (a, v) => Decides(a, decision) && a!.CanEditVessel(v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => { decision = SimopsReviewPolicy.Decisions.Contains(c.Command.Decision) ? c.Command.Decision : null; return Decide(c); }, Fresh(h));
        }).WithName("SimopsReviewDecide").Accepts<SimopsReviewDecisionCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/revise", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SimopsReviewReasonCommand>(h, db, "SimopsReviewRevise", Command, true, id, null,
                (a, v) => Prepare(a, v!.Value, SimopsReviewPolicy.RevisePermission) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => Reasoned(c, SimopsReviewPolicy.Revise), Fresh(h)))
            .WithName("SimopsReviewRevise").Accepts<SimopsReviewReasonCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/withdraw", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SimopsReviewReasonCommand>(h, db, "SimopsReviewWithdraw", Command, true, id, null,
                (a, v) => Prepare(a, v!.Value, SimopsReviewPolicy.WithdrawPermission) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => Reasoned(c, SimopsReviewPolicy.Withdraw), Fresh(h)))
            .WithName("SimopsReviewWithdraw").Accepts<SimopsReviewReasonCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
    }

    private static SimopsReviewContent Content(string json) => JsonSerializer.Deserialize<SimopsReviewContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("simops_content_unavailable");
    private static SimopsParticipant[] Members(string? json) => json == null ? [] : JsonSerializer.Deserialize<SimopsParticipant[]>(json, RiskCommands.Json) ?? [];
    private static string Hash(SimopsReview r) => RegisterStorage.Hash(JsonSerializer.Serialize(new { r.VesselId, r.Id, r.PermitId, content = r.ContentJson, r.MembershipHash, SimopsReviewPolicy.SourceVersion }, RiskCommands.Json));
    private static RiskOutcome Failed(string code, string[]? missing = null) => RiskOutcome.Fail(code switch
    {
        "invalid_request" => 400, "separation_of_duties" or "permission_denied" => 403, "resource_not_found" => 404,
        "required_fields_missing" or "simops_scope_unknown" or "simops_no_overlap" or "linked_resource_unavailable" => 422,
        _ => 409
    }, code, missing is { Length: > 0 } ? missing : null);

    // The review's permit (its vessel), read on the server with its current overlap set.
    private static async Task<(WorkPermit Permit, PermitContent Content, PermitSimops Simops)?> Subject(PoseidonDbContext db, Guid vessel, Guid permit, DateTimeOffset now, CancellationToken ct)
    {
        var r = await db.WorkPermits.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == permit, ct);
        if (r == null) return null;
        var e = (await PermitToWorkEndpoints.Evaluate(db, [r], now, null, ct))[r.Id];
        return (r, e.Content, e.Simops);
    }
    private static bool PermitOpen(string state) => !PermitToWorkPolicy.Ended(state) && state != PermitToWorkPolicy.HandbackPending;

    // One appended event per command: the head moves first, then its immutable event.
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, SimopsReview r, string state, string action, string? reason)
    {
        r.Revision++; r.State = state; r.ActorId = c.Actor.Id; r.SavedAt = c.Now; r.ContentHash = Hash(r);
        await c.Db.SaveChangesAsync(c.Ct);
        Append(c.Db, r, action, reason);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static void Append(PoseidonDbContext db, SimopsReview r, string action, string? reason) => db.SimopsReviewEvents.Add(new() { TenantId = r.TenantId, VesselId = r.VesselId, ReviewId = r.Id,
        Revision = r.Revision, Action = action, State = r.State, Reason = reason, ContentJson = r.ContentJson, ContentHash = r.ContentHash, MembershipJson = r.MembershipJson,
        MembershipHash = r.MembershipHash, ActorId = r.ActorId, RecordedAt = r.SavedAt });

    // Measures name other permits of the same vessel only.
    private static async Task<bool> MeasuresKnown(PoseidonDbContext db, Guid vessel, Guid subject, SimopsReviewContent content, CancellationToken ct)
    {
        var ids = content.Measures.Select(m => m.PermitId).ToArray();
        return ids.Length == 0 || !ids.Contains(subject) && await db.WorkPermits.AsNoTracking().CountAsync(x => x.VesselId == vessel && ids.Contains(x.Id), ct) == ids.Length;
    }
    private static Task<SimopsReview?> Tracked(PoseidonDbContext db, Guid vessel, Guid id, CancellationToken ct) => db.SimopsReviews.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);

    private static async Task<RiskOutcome> Create(RiskContext<SimopsReviewCreateCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (cmd.Id == Guid.Empty || cmd.PermitId == Guid.Empty || !SimopsReviewPolicy.ValidDraft(cmd.Content)) return Failed("invalid_request");
        var permit = await c.Db.WorkPermits.AsNoTracking().Where(x => x.VesselId == vessel && x.Id == cmd.PermitId).Select(x => new { x.State }).SingleOrDefaultAsync(c.Ct);
        if (permit == null) return Failed("resource_not_found");
        if (!PermitOpen(permit.State)) return Failed("invalid_state");
        if (!await MeasuresKnown(c.Db, vessel, cmd.PermitId, cmd.Content, c.Ct)) return Failed("linked_resource_unavailable", ["simops_measures"]);
        if (await c.Db.SimopsReviews.AnyAsync(x => x.Id == cmd.Id, c.Ct)) return Failed("version_conflict");
        if (await c.Db.SimopsReviews.AnyAsync(x => x.PermitId == cmd.PermitId && x.State != SimopsReviewPolicy.Withdrawn, c.Ct)) return Failed("simops_review_exists");
        var row = new SimopsReview { TenantId = c.Actor.TenantId, VesselId = vessel, Id = cmd.Id, PermitId = cmd.PermitId, ContentJson = JsonSerializer.Serialize(cmd.Content, RiskCommands.Json),
            AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), ActorId = c.Actor.Id, SavedAt = c.Now };
        row.ContentHash = Hash(row); c.Db.SimopsReviews.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        Append(c.Db, row, SimopsReviewPolicy.Create, null); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Update(RiskContext<SimopsReviewUpdateCommand> c)
    {
        var vessel = c.Vessel!.Value;
        if (!SimopsReviewPolicy.ValidDraft(c.Command.Content)) return Failed("invalid_request");
        var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return Failed("resource_not_found");
        if (r.Version != c.Command.ExpectedVersion) return Failed("version_conflict");
        var t = SimopsReviewPolicy.Next(r.State, SimopsReviewPolicy.Edit); if (t.ToState == null) return Failed(t.Failure!);
        if (!await MeasuresKnown(c.Db, vessel, r.PermitId, c.Command.Content, c.Ct)) return Failed("linked_resource_unavailable", ["simops_measures"]);
        r.ContentJson = JsonSerializer.Serialize(c.Command.Content, RiskCommands.Json); r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id);
        r.Provenance = "UserDeclaredUnverified";
        return await Save(c, r, t.ToState, SimopsReviewPolicy.Edit, null);
    }

    // Submission freezes the membership the server reads now (paragraph 176) and opens the review for an independent coordinator.
    private static async Task<RiskOutcome> Submit(RiskContext<SimopsReviewSubmitCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (!RiskPolicy.Reason(cmd.Reason) || cmd.ContentHash is not { Length: 64 }) return Failed("invalid_request");
        var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return Failed("resource_not_found");
        if (r.Version != cmd.ExpectedVersion || r.ContentHash != cmd.ContentHash) return Failed("version_conflict");
        var t = SimopsReviewPolicy.Next(r.State, SimopsReviewPolicy.Submit); if (t.ToState == null) return Failed(t.Failure!);
        if (await Subject(c.Db, vessel, r.PermitId, c.Now, c.Ct) is not { } subject) return Failed("resource_not_found");
        if (PermitToWorkPolicy.SimopsReviewFailure(subject.Permit.State, subject.Content, subject.Simops, subject.Simops.Hash) is { } failure) return Failed(failure);
        var content = Content(r.ContentJson);
        if (SimopsReviewPolicy.SubmitMissing(content, subject.Simops.Conflicts.Select(x => x.PermitId)) is { Length: > 0 } missing) return Failed("required_fields_missing", missing);
        r.MembershipJson = JsonSerializer.Serialize(subject.Simops.Conflicts.Select(x => new SimopsParticipant(x.PermitId, x.PermitNo, x.WorkType, x.State, x.PlannedFrom, x.PlannedTo, x.Location, x.Matches)).ToArray(), RiskCommands.Json);
        r.MembershipHash = subject.Simops.Hash; r.SubmittedBy = c.Actor.Id; r.SubmittedAt = c.Now; r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id);
        // A returned review is decided again from the start: the earlier RETURN stays in the events only.
        r.Decision = null; r.DecidedBy = null; r.DecidedAt = null; r.DecisionReason = null;
        return await Save(c, r, t.ToState, SimopsReviewPolicy.Submit, cmd.Reason);
    }

    // The people of the reviewed work: who wrote, submitted or works under the subject permit or any permit of the frozen set.
    private static async Task<HashSet<Guid>> WorkPeople(PoseidonDbContext db, Guid vessel, IEnumerable<Guid> permits, CancellationToken ct)
    {
        var ids = permits.Distinct().ToArray();
        var rows = await db.WorkPermits.AsNoTracking().Where(x => x.VesselId == vessel && ids.Contains(x.Id)).Select(x => new { x.AuthorsJson, x.ContentJson }).ToArrayAsync(ct);
        return [.. rows.SelectMany(x => RiskCommands.AuthorIds(x.AuthorsJson).Concat(PermitToWorkEndpoints.Content(x.ContentJson).Team.Select(t => t.ActorId)))];
    }

    // Paragraph 177: an independent coordinator approves, returns or rejects the exact submitted content and membership. An approval needs the live
    // overlap set to still equal the frozen one; otherwise the review is returned and submitted again (SIM-01).
    private static async Task<RiskOutcome> Decide(RiskContext<SimopsReviewDecisionCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (!SimopsReviewPolicy.Decisions.Contains(cmd.Decision) || !RiskPolicy.Reason(cmd.Reason) || cmd.ContentHash is not { Length: 64 }) return Failed("invalid_request");
        if (!Decides(c.Actor, cmd.Decision) || !c.Actor.CanEditVessel(vessel)) return Failed("permission_denied");
        var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return Failed("resource_not_found");
        if (r.Version != cmd.ExpectedVersion || r.ContentHash != cmd.ContentHash) return Failed("version_conflict");
        var t = SimopsReviewPolicy.Next(r.State, cmd.Decision); if (t.ToState == null) return Failed(t.Failure!);
        var people = await WorkPeople(c.Db, vessel, [r.PermitId, .. Members(r.MembershipJson).Select(m => m.PermitId)], c.Ct);
        if (SimopsReviewPolicy.IndependenceCheck(c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson), people).State != "OK") return Failed("separation_of_duties");
        if (cmd.Decision == SimopsReviewPolicy.Approve)
        {
            if (await Subject(c.Db, vessel, r.PermitId, c.Now, c.Ct) is not { } subject) return Failed("resource_not_found");
            if (PermitToWorkPolicy.SimopsReviewFailure(subject.Permit.State, subject.Content, subject.Simops, r.MembershipHash!) is { } failure) return Failed(failure);
        }
        r.Decision = cmd.Decision; r.DecidedBy = c.Actor.Id; r.DecidedAt = c.Now; r.DecisionReason = cmd.Reason;
        return await Save(c, r, t.ToState, cmd.Decision, cmd.Reason);
    }

    // REVISE: a new DRAFT revision without the old decision or membership (paragraph 177 "eski onayı kopyalamaz"). WITHDRAW: final.
    private static async Task<RiskOutcome> Reasoned(RiskContext<SimopsReviewReasonCommand> c, string action)
    {
        var cmd = c.Command;
        if (!RiskPolicy.Reason(cmd.Reason)) return Failed("invalid_request");
        var r = await Tracked(c.Db, c.Vessel!.Value, c.RouteId!.Value, c.Ct);
        if (r == null) return Failed("resource_not_found");
        if (r.Version != cmd.ExpectedVersion) return Failed("version_conflict");
        var t = SimopsReviewPolicy.Next(r.State, action); if (t.ToState == null) return Failed(t.Failure!);
        if (action == SimopsReviewPolicy.Revise)
        {
            r.Decision = null; r.DecidedBy = null; r.DecidedAt = null; r.DecisionReason = null; r.MembershipJson = null; r.MembershipHash = null; r.SubmittedBy = null; r.SubmittedAt = null;
            r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id);
        }
        return await Save(c, r, t.ToState, action, cmd.Reason);
    }

    // The outcome of every command is the subject permit, read again under the reader's current rights.
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, actor, vessel, id, ct) =>
        await db.SimopsReviews.AsNoTracking().Where(x => x.VesselId == vessel!.Value && x.Id == id).Select(x => (Guid?)x.PermitId).SingleOrDefaultAsync(ct) is { } permit
            ? await PermitToWorkEndpoints.Describe(h, db, actor, vessel!.Value, permit, ct) : null;

    // ---- Read model (part of the permit detail) ------------------------------------------------------------------
    internal static async Task<PermitSimopsDto> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, WorkPermit permit, PermitContent content, PermitSimops s, CancellationToken ct)
    {
        var human = CertificateRenewalEndpoints.Human(h, a); var vessel = permit.VesselId;
        var reviews = await db.SimopsReviews.AsNoTracking().Where(x => x.VesselId == vessel && x.PermitId == permit.Id).OrderByDescending(x => x.SavedAt).ThenBy(x => x.Id).Take(MaxHistory).ToArrayAsync(ct);
        var ids = reviews.Select(x => x.Id).ToArray();
        var events = (await db.SimopsReviewEvents.AsNoTracking().Where(x => x.VesselId == vessel && ids.Contains(x.ReviewId)).OrderByDescending(x => x.Revision).Take(MaxEvents * 2).ToArrayAsync(ct))
            .ToLookup(x => x.ReviewId);
        var reviewed = s.Conflicts.Length > 0 && s.ReviewedHash != null && s.ReviewedHash == s.Hash;
        var stale = s.Conflicts.Length > 0 && s.ReviewedHash != null && !reviewed;
        var live = s.Conflicts.Select(x => new SimopsParticipantDto(x.PermitId, x.PermitNo, x.WorkType, x.State, x.PlannedFrom, x.PlannedTo, x.Location, x.Matches)).ToArray();
        var people = SafetyEventFileEndpoints.Accounts(h, a.TenantId, await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == vessel, ct), PermitToWorkEndpoints.CanRead);
        var decider = human && Decides(a, null) && a.CanEditVessel(vessel);
        HashSet<Guid>? work = null;
        SimopsReviewDto Dto(SimopsReview r)
        {
            var c = Content(r.ContentJson); var frozen = r.MembershipHash != null;
            var participants = frozen ? [.. Members(r.MembershipJson).Select(m => new SimopsParticipantDto(m.PermitId, m.PermitNo, m.WorkType, m.State, m.PlannedFrom, m.PlannedTo, m.Location, m.Matches))] : live;
            var independence = decider && r.State == SimopsReviewPolicy.InReview && work != null ? SimopsReviewPolicy.IndependenceCheck(a.Id, RiskCommands.AuthorIds(r.AuthorsJson), work) : null;
            var missing = SimopsReviewPolicy.Editable(r.State) ? SimopsReviewPolicy.SubmitMissing(c, s.Conflicts.Select(x => x.PermitId)) : [];
            var scope = PermitToWorkPolicy.SimopsReviewFailure(permit.State, content, s, s.Hash);
            string[] actions = !human ? [] : [.. SimopsReviewPolicy.Actions.Where(x => x switch
            {
                SimopsReviewPolicy.Edit => SimopsReviewPolicy.Editable(r.State) && Prepare(a, vessel, SimopsReviewPolicy.UpdatePermission),
                SimopsReviewPolicy.Submit => SimopsReviewPolicy.Editable(r.State) && Prepare(a, vessel, SimopsReviewPolicy.SubmitPermission) && missing.Length == 0 && scope == null,
                SimopsReviewPolicy.Approve => r.State == SimopsReviewPolicy.InReview && Has(a, SimopsReviewPolicy.ApprovePermission) && independence?.State == "OK" &&
                    PermitToWorkPolicy.SimopsReviewFailure(permit.State, content, s, r.MembershipHash!) == null,
                SimopsReviewPolicy.Return or SimopsReviewPolicy.Reject => r.State == SimopsReviewPolicy.InReview && Has(a, SimopsReviewPolicy.PermissionFor(x)) && independence?.State == "OK",
                SimopsReviewPolicy.Revise => SimopsReviewPolicy.Next(r.State, x).ToState != null && Prepare(a, vessel, SimopsReviewPolicy.RevisePermission),
                SimopsReviewPolicy.Withdraw => SimopsReviewPolicy.Live(r.State) && Prepare(a, vessel, SimopsReviewPolicy.WithdrawPermission),
                _ => false
            })];
            return new(r.Id, r.PermitId, r.Revision, r.Version, r.State, SimopsReviewPolicy.Use(r.State, r.MembershipHash, s.Hash), c, r.ContentHash, frozen, participants, r.MembershipHash,
                r.SubmittedBy == a.Id, r.SubmittedAt, r.Decision, r.DecisionReason, r.DecidedBy == a.Id && r.DecidedBy != null,
                r.DecidedBy is { } by ? people.FirstOrDefault(p => p.Id == by)?.Roles ?? [] : [], r.DecidedAt, missing, actions,
                independence == null ? null : independence.State == "OK" ? "OK" : independence.Reasons[0],
                [.. events[r.Id].Take(MaxEvents).Select(x => new SimopsReviewEventDto(x.Revision, x.Action, x.State, x.Reason, x.ActorId == a.Id, x.RecordedAt))], r.Provenance, r.SavedAt, SimopsReviewPolicy.SourceVersion);
        }
        var current = reviews.FirstOrDefault(x => SimopsReviewPolicy.Live(x.State));
        if (current is { State: SimopsReviewPolicy.InReview } && decider)
            work = await WorkPeople(db, vessel, [permit.Id, .. Members(current.MembershipJson).Select(m => m.PermitId)], ct);
        var canCreate = current == null && human && Prepare(a, vessel, SimopsReviewPolicy.CreatePermission) && PermitOpen(permit.State);
        return new([.. s.Conflicts.Select(x => new PermitSimopsConflictDto(x.PermitId, x.PermitNo, x.WorkType, x.State, x.PlannedFrom, x.PlannedTo, x.Location, x.Matches))], s.Hash,
            reviewed, stale, current == null ? null : Dto(current), [.. reviews.Where(x => x != current).Select(Dto)], canCreate);
    }
}
