using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string MocNo, [property: JsonRequired] MocContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocUpdateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] MocContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocSubmitCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string ReviewType,
    [property: JsonRequired] string Decision, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocApproveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocReasonCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
// The effects of the change, or of going back while a rollback request is open, answered with one exact version of the company method.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocImpactCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] Guid RuleId, [property: JsonRequired] RuleAnswer[] Answers);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Action, [property: JsonRequired] MocStepDetail Detail, [property: JsonRequired] string Reason);

public sealed record MocRiskDto(Guid Id, string AssessmentNo, string? Title, string State, long? PinnedRevision, long? ApprovedRevision, string Currency);
public sealed record MocDecisionDto(Guid Id, long SubmittedRevision, string ReviewType, string Decision, string Reason, Guid ActorId, DateTimeOffset DecidedAt, bool Current);
public sealed record MocRevisionDto(long Revision, string State, string ReasonCode, string? Reason, DateTimeOffset SavedAt);
public sealed record MocVesselDto(Guid Id, string Code, string Name);
// Rule: the version the answers were given with, also when a newer one is approved now.
public sealed record MocImpactDto(Guid Id, string Purpose, CompanyRuleRefDto Rule, RuleAnswer[] Answers, string State, Guid ActorId, DateTimeOffset RecordedAt);
public sealed record MocStepDto(long Revision, string Action, MocStepDetail Detail, string Reason, Guid ActorId, DateTimeOffset RecordedAt);
public sealed record MocDto(Guid Id, Guid VesselId, string MocNo, long Revision, uint Version, string State, MocContent Content, string Hash, MocVesselDto[] Vessels, string ScopeState,
    MocRiskDto? Risk, string[] Missing, string[] PendingReviews, string ImpactState, string CurrentUse, MocDecisionDto[] Decisions, MocRevisionDto[] Revisions,
    string[] ReviewTypes, bool CanEdit, bool CanSubmit, bool CanReview, bool CanApprove, bool CanCancel, bool CanRevise, string Provenance, DateTimeOffset SavedAt, string SourceVersion,
    CompanyRuleRefDto? Method, MocImpactDto? Impact, MocImpactDto? RollbackImpact, bool CanAssessImpact, MocStepDto[] Steps, string[] StepActions);
public sealed record MocListItemDto(Guid Id, Guid VesselId, string MocNo, string? Title, string? Type, string State, bool? Temporary, DateTimeOffset? ExpiryAt, string CurrentUse, DateTimeOffset SavedAt,
    string VesselCode, string VesselName, bool CanEdit, bool CanCancel);
// OP-01: Fleet names the reader's vessels with the create predicate per vessel (the all-vessel list's filter and New dialog); Coverage says when it was cut.
public sealed record MocPageDto(MocListItemDto[] Items, int Offset, int Limit, bool HasMore, bool CanWrite, string[] Types, MocRiskDto[] ApprovedRisks, MocVesselDto[] Vessels,
    OperationVesselDto[] Fleet, string[] Coverage);

// 50.01 Rev3 §14 (180): whether the effects of one exact change record are known.
public interface IMocImpactSource { Task<MocImpact> StateAsync(PoseidonDbContext db, MocRecord record, CancellationToken ct); }
// A person records the effects with the method the company approved. The assessment belongs to the stored content; it counts for a submission
// only while its method version is the approved one, and for the review that follows also after a newer version replaced it. A withdrawn method closes both.
public sealed class RecordedMocImpactSource : IMocImpactSource
{
    public async Task<MocImpact> StateAsync(PoseidonDbContext db, MocRecord record, CancellationToken ct) => record.ImpactId is { } id &&
        await db.MocImpactAssessments.AsNoTracking().Where(i => i.Id == id && i.MocId == record.Id && i.State == "COMPLETE").Join(db.CompanyRules.AsNoTracking(), i => i.RuleId, r => r.Id, (i, r) => r.State).SingleOrDefaultAsync(ct) is { } rule &&
        (rule == CompanyRulePolicy.Approved || rule == CompanyRulePolicy.Superseded && record.State == MocPolicy.InReview) ? MocImpact.Complete : MocImpact.Unknown;
}

// 13.05 management-of-change; 50.01 Rev3 §14-15. Three independent reviews and then an approval by a further person; the preparer and the
// submitter can give none of them. The later steps are human records of what was done and checked: the product applies nothing and an approval is no permit.
public static class MocEndpoints
{
    private const string Read = "MocRead", Command = "MocCommand";
    private const int Page = 25;
    internal static bool CanRead(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(MocPolicy.ReadPermission);
    internal static bool CanWrite(TrustedActor? a, Guid vessel) => CanRead(a) && a!.CanEditVessel(vessel) && a.Permissions.Contains(MocPolicy.WritePermission);
    internal static bool CanReview(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(MocPolicy.ReviewPermission);
    internal static bool CanApprove(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(MocPolicy.ApprovePermission);

    internal static bool CanImplement(TrustedActor? a, Guid vessel) => CanRead(a) && a!.CanEditVessel(vessel) && a.Permissions.Contains(MocPolicy.ImplementPermission);
    internal static bool CanVerify(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(MocPolicy.VerifyPermission);
    // SEC-HARDENING 25.12.2026 (05-safety-authz): reviews, approval, verification and closure of a change are vessel edit actions; a grant that only reads the owning vessel never decides.
    internal static bool CanStep(TrustedActor? a, Guid vessel, string? action) => MocPolicy.ImplementActions.Contains(action) ? CanImplement(a, vessel) :
        (MocPolicy.VerifyActions.Contains(action) ? CanVerify(a) : CanApprove(a)) && a!.CanEditVessel(vessel);

    public static void MapManagementOfChange(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse/mocs").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("MocList").Produces<MocPageDto>();
        g.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("MocRead").Produces<MocDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocCreateCommand>(h, db, "MocCreate", Command, true, null, null, (a, v) => CanWrite(a, v!.Value), c => c.Id, Create, Fresh(h)))
            .WithName("MocCreate").Accepts<MocCreateCommand>("application/json").Produces<MocDto>();
        g.MapPut("/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocUpdateCommand>(h, db, "MocUpdate", Command, true, id, null, (a, v) => CanWrite(a, v!.Value), _ => id, Update, Fresh(h)))
            .WithName("MocUpdate").Accepts<MocUpdateCommand>("application/json").Produces<MocDto>();
        // Submission, reviews and the approval are attributed human decisions: an automation or AI principal is refused.
        g.MapPost("/{id:guid}/submit", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocSubmitCommand>(h, db, "MocSubmit", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => Submit(c, Impact(h)), Fresh(h)))
            .WithName("MocSubmit").Accepts<MocSubmitCommand>("application/json").Produces<MocDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/reviews", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocReviewCommand>(h, db, "MocReview", Command, true, id, null,
                (a, v) => CanReview(a) && a!.CanEditVessel(v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, Review, Fresh(h)))
            .WithName("MocReview").Accepts<MocReviewCommand>("application/json").Produces<MocDto>();
        g.MapPost("/{id:guid}/approve", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocApproveCommand>(h, db, "MocApprove", Command, true, id, null,
                (a, v) => CanApprove(a) && a!.CanEditVessel(v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => Approve(c, Impact(h)), Fresh(h)))
            .WithName("MocApprove").Accepts<MocApproveCommand>("application/json").Produces<MocDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/cancel", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocReasonCommand>(h, db, "MocCancel", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, Cancel, Fresh(h)))
            .WithName("MocCancel").Accepts<MocReasonCommand>("application/json").Produces<MocDto>();
        g.MapPost("/{id:guid}/revise", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocReasonCommand>(h, db, "MocRevise", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, Revise, Fresh(h)))
            .WithName("MocRevise").Accepts<MocReasonCommand>("application/json").Produces<MocDto>();
        g.MapPost("/{id:guid}/impact", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocImpactCommand>(h, db, "MocImpactRecord", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, RecordImpact, Fresh(h)))
            .WithName("MocImpactRecord").Accepts<MocImpactCommand>("application/json").Produces<MocDto>().Produces<RiskFailure>(422);
        // The right for the exact step is checked again when the body is known.
        g.MapPost("/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MocStepCommand>(h, db, "MocStepRecord", Command, true, id, null,
                (a, v) => (CanImplement(a, v!.Value) || (CanVerify(a) || CanApprove(a)) && a!.CanEditVessel(v!.Value)) && CertificateRenewalEndpoints.Human(h, a), _ => id, RecordStep, Fresh(h)))
            .WithName("MocStepRecord").Accepts<MocStepCommand>("application/json").Produces<MocDto>().Produces<RiskFailure>(422);
    }

    internal static IMocImpactSource Impact(HttpContext h) => h.RequestServices.GetRequiredService<IMocImpactSource>();
    internal static MocContent Content(string json) => JsonSerializer.Deserialize<MocContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("moc_content_unavailable");
    // The hash binds reviews and the approval to the exact plan and risk revision, not to the workflow step.
    private static string Hash(MocRecord r) => RegisterStorage.Hash(JsonSerializer.Serialize(new { r.VesselId, r.Id, r.MocNo, content = r.ContentJson, r.RiskRevision, r.ImpactId, MocPolicy.SourceVersion }, RiskCommands.Json));
    private static RiskOutcome Failed(MocTransition t) => RiskOutcome.Fail(t.Failure switch { "invalid_request" => 400, "separation_of_duties" => 403, "moc_incomplete" or "moc_reviews_incomplete" => 422, _ => 409 },
        t.Failure!, t.Missing.Length == 0 ? null : t.Missing);
    private static Task<MocRecord?> Tracked(PoseidonDbContext db, Guid vessel, Guid id, CancellationToken ct) => db.MocRecords.SingleOrDefaultAsync(r => r.VesselId == vessel && r.Id == id, ct);

    // Every affected vessel must be in the caller's own scope. A hidden vessel gives one code without its identity or number.
    private static async Task<bool> FullScope(PoseidonDbContext db, TrustedActor a, Guid[] vessels, CancellationToken ct) =>
        await a.Scope(db.Vessels.AsNoTracking()).CountAsync(v => vessels.Contains(v.Id), ct) == vessels.Length;
    internal static Task<MocReview[]> Reviews(PoseidonDbContext db, MocRecord r, CancellationToken ct) =>
        db.MocDecisions.AsNoTracking().Where(d => d.MocId == r.Id && d.SubmittedRevision == r.SubmittedRevision && d.ReviewType != "APPROVAL")
            .Select(d => new MocReview(d.ReviewType, d.Decision, d.ActorId, d.ContentHash)).ToArrayAsync(ct);
    private static Task<long?> ApprovedRisk(PoseidonDbContext db, Guid vessel, Guid? id, CancellationToken ct) => id == null ? Task.FromResult<long?>(null) :
        db.RiskAssessments.AsNoTracking().Where(x => x.VesselId == vessel && x.Id == id && x.State == RiskPolicy.Approved).Select(x => x.ApprovedRevision).SingleOrDefaultAsync(ct);

    // One appended revision per command: the head moves first, then its immutable snapshot.
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, MocRecord r, string state, string reasonCode, string? reason, object? record = null)
    {
        r.Revision++; r.State = state; r.ActorId = c.Actor.Id; r.SavedAt = c.Now; r.Hash = Hash(r);
        if (reasonCode == "SUBMIT") r.SubmittedRevision = r.Revision;
        if (state == MocPolicy.Approved) r.ApprovedRevision = r.Revision;
        await c.Db.SaveChangesAsync(c.Ct);
        Append(c.Db, r, reasonCode, reason); if (record != null) c.Db.Add(record);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static void Append(PoseidonDbContext db, MocRecord r, string reasonCode, string? reason) => db.MocRevisions.Add(new() { TenantId = r.TenantId, VesselId = r.VesselId, MocId = r.Id,
        Revision = r.Revision, State = r.State, ReasonCode = reasonCode, Reason = reason, ContentJson = r.ContentJson, Hash = r.Hash, ActorId = r.ActorId, SavedAt = r.SavedAt, Provenance = r.Provenance });

    private static async Task<RiskOutcome> Create(RiskContext<MocCreateCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (cmd.Id == Guid.Empty || !RiskPolicy.TextShort(cmd.MocNo) || cmd.MocNo.Length > 50 || !MocPolicy.ValidDraft(cmd.Content, vessel)) return RiskOutcome.Fail(400, "invalid_request");
        if (!await FullScope(c.Db, c.Actor, cmd.Content.VesselIds, c.Ct)) return RiskOutcome.Fail(422, "scope_incomplete");
        if (!await RiskVisible(c.Db, c.Actor, vessel, cmd.Content.RiskAssessmentId, null, c.Ct)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        if (await c.Db.MocRecords.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.MocRecords.AnyAsync(r => r.MocNo == cmd.MocNo, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        var row = new MocRecord { TenantId = c.Actor.TenantId, VesselId = vessel, Id = cmd.Id, MocNo = cmd.MocNo, ContentJson = JsonSerializer.Serialize(cmd.Content, RiskCommands.Json),
            AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now };
        row.Hash = Hash(row); c.Db.MocRecords.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        Append(c.Db, row, "CREATE", null);
        c.Db.MocVessels.AddRange(cmd.Content.VesselIds.Select(v => new MocVessel { TenantId = row.TenantId, MocId = row.Id, VesselId = v, LeadVesselId = vessel }));
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    // A link that is already stored stays; a new one must be readable by the editor on the lead vessel.
    private static async Task<bool> RiskVisible(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid? id, Guid? stored, CancellationToken ct) => id == null || id == stored ||
        RiskAssessmentEndpoints.CanRead(a) && await db.RiskAssessments.AsNoTracking().AnyAsync(x => x.VesselId == vessel && x.Id == id, ct);

    // A submitter stands behind the content like an author. The name stays in the excluded set when an edit, a revision or another
    // submission replaces the current submitter, so nobody reviews in a later cycle what they submitted before.
    internal static void Submitted(MocRecord r, Guid actor, long? risk) { r.SubmittedBy = actor; r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, actor); r.RiskRevision = risk; }
    internal static void Reopened(MocRecord r) { r.SubmittedBy = null; r.SubmittedRevision = null; r.RiskRevision = null; r.ImpactId = null; }

    private static async Task<RiskOutcome> Update(RiskContext<MocUpdateCommand> c)
    {
        var vessel = c.Vessel!.Value; var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!MocPolicy.Editable(r.State)) return RiskOutcome.Fail(409, "invalid_state");
        if (!MocPolicy.ValidDraft(c.Command.Content, vessel)) return RiskOutcome.Fail(400, "invalid_request");
        // An editor who cannot see every vessel of the stored record cannot drop the hidden ones either.
        var links = await c.Db.MocVessels.Where(v => v.MocId == r.Id).ToArrayAsync(c.Ct); var wanted = c.Command.Content.VesselIds;
        if (!await FullScope(c.Db, c.Actor, [.. links.Select(l => l.VesselId).Union(wanted)], c.Ct)) return RiskOutcome.Fail(422, "scope_incomplete");
        if (!await RiskVisible(c.Db, c.Actor, vessel, c.Command.Content.RiskAssessmentId, Content(r.ContentJson).RiskAssessmentId, c.Ct)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        c.Db.MocVessels.RemoveRange(links.Where(l => !wanted.Contains(l.VesselId)));
        c.Db.MocVessels.AddRange(wanted.Except(links.Select(l => l.VesselId)).Select(v => new MocVessel { TenantId = r.TenantId, MocId = r.Id, VesselId = v, LeadVesselId = vessel }));
        r.ContentJson = JsonSerializer.Serialize(c.Command.Content, RiskCommands.Json); r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id);
        // A person has now declared this content; a synthetic draft is no longer synthetic once it is edited.
        r.Provenance = "UserDeclaredUnverified"; Reopened(r);
        return await Save(c, r, MocPolicy.Draft, "EDIT", null);
    }

    private static async Task<RiskOutcome> Submit(RiskContext<MocSubmitCommand> c, IMocImpactSource impact)
    {
        var vessel = c.Vessel!.Value; var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != c.Command.ExpectedVersion || r.Hash != c.Command.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        if (!RiskPolicy.Reason(c.Command.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        var content = Content(r.ContentJson); var risk = await ApprovedRisk(c.Db, vessel, content.RiskAssessmentId, c.Ct);
        // Added required fields of the tenant (dynamic-fields, POL-DEFAULT-01) stop the submission like the fields of the plan itself.
        var t = MocPolicy.Submit(r.State, [.. MocPolicy.SubmitMissing(content, risk != null, await impact.StateAsync(c.Db, r, c.Ct)), .. await DynamicFieldGate.Missing(c.Db, TenantDefinitionPolicy.Moc, r.Id, c.Now, c.Ct)]); if (t.ToState == null) return Failed(t);
        if (!await FullScope(c.Db, c.Actor, content.VesselIds, c.Ct)) return RiskOutcome.Fail(422, "scope_incomplete");
        Submitted(r, c.Actor.Id, risk);
        return await Save(c, r, t.ToState, "SUBMIT", c.Command.Reason);
    }

    // Shared by a review and the approval: exact content, whole scope and the risk revision that was submitted.
    private static async Task<(MocRecord? Row, RiskOutcome? Failure)> Reviewable<T>(RiskContext<T> c, uint version, string hash)
    {
        var vessel = c.Vessel!.Value; var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return (null, RiskOutcome.Fail(404, "resource_not_found"));
        if (r.Version != version || r.Hash != hash) return (null, RiskOutcome.Fail(409, "version_conflict"));
        return await FullScope(c.Db, c.Actor, Content(r.ContentJson).VesselIds, c.Ct) ? (r, null) : (null, RiskOutcome.Fail(422, "scope_incomplete"));
    }
    private static MocDecision Decision<T>(RiskContext<T> c, MocRecord r, string type, string decision, string hash, string reason) => new() { TenantId = r.TenantId, VesselId = r.VesselId, Id = Guid.NewGuid(),
        MocId = r.Id, SubmittedRevision = r.SubmittedRevision!.Value, ReviewType = type, Decision = decision, ContentHash = hash, Reason = reason, ActorId = c.Actor.Id, DecidedAt = c.Now };

    private static async Task<RiskOutcome> Review(RiskContext<MocReviewCommand> c)
    {
        var cmd = c.Command; var (r, failure) = await Reviewable(c, cmd.ExpectedVersion, cmd.ContentHash); if (failure != null) return failure;
        var t = MocPolicy.Review(r!.State, cmd.ReviewType, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.SubmittedBy, await Reviews(c.Db, r, c.Ct));
        return t.ToState == null ? Failed(t) : await Save(c, r, t.ToState, cmd.Decision switch { "RETURN" => "RETURN", "REJECT" => "REJECT", _ => "REVIEW" }, cmd.Reason,
            Decision(c, r, cmd.ReviewType, cmd.Decision, cmd.ContentHash, cmd.Reason));
    }

    private static async Task<RiskOutcome> Approve(RiskContext<MocApproveCommand> c, IMocImpactSource impact)
    {
        var cmd = c.Command; var (r, failure) = await Reviewable(c, cmd.ExpectedVersion, cmd.ContentHash); if (failure != null) return failure;
        var t = MocPolicy.Approve(r!.State, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.SubmittedBy, await Reviews(c.Db, r, c.Ct), await impact.StateAsync(c.Db, r, c.Ct));
        if (t.ToState == null) return Failed(t);
        // The reviewers judged one exact risk revision. A newer or amended assessment needs a new submission.
        if (r.RiskRevision == null || await ApprovedRisk(c.Db, r.VesselId, Content(r.ContentJson).RiskAssessmentId, c.Ct) != r.RiskRevision) return RiskOutcome.Fail(409, "risk_assessment_changed");
        return await Save(c, r, t.ToState, "APPROVE", cmd.Reason, Decision(c, r, "APPROVAL", "APPROVE", cmd.ContentHash, cmd.Reason));
    }

    private static async Task<RiskOutcome> Cancel(RiskContext<MocReasonCommand> c) => await Change(c, MocPolicy.Cancel, "CANCEL");
    private static async Task<RiskOutcome> Revise(RiskContext<MocReasonCommand> c) => await Change(c, MocPolicy.Revise, "REVISE");
    private static async Task<RiskOutcome> Change(RiskContext<MocReasonCommand> c, Func<string, string?, MocTransition> policy, string code)
    {
        var r = await Tracked(c.Db, c.Vessel!.Value, c.RouteId!.Value, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var t = policy(r.State, c.Command.Reason); if (t.ToState == null) return Failed(t);
        if (!await FullScope(c.Db, c.Actor, Content(r.ContentJson).VesselIds, c.Ct)) return RiskOutcome.Fail(422, "scope_incomplete");
        // The content is carried over, so its earlier authors stay preparers and cannot review their own text in the next cycle.
        if (code == "REVISE") { r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id); Reopened(r); r.ApprovedRevision = null; }
        return await Save(c, r, t.ToState, code, c.Command.Reason);
    }

    // Who answers the questions prepares the change like an author and reviews, verifies or decides nothing of it.
    private static async Task<RiskOutcome> RecordImpact(RiskContext<MocImpactCommand> c)
    {
        var cmd = c.Command; var (r, failure) = await Reviewable(c, cmd.ExpectedVersion, cmd.ContentHash); if (failure != null) return failure;
        var rollback = r!.State == MocPolicy.RollbackPending; if (!rollback && !MocPolicy.Editable(r.State)) return RiskOutcome.Fail(409, "invalid_state");
        if (await CompanyRuleEndpoints.Current(c.Db, CompanyRulePolicy.MocImpact, c.Ct) is not { } rule) return RiskOutcome.Fail(422, "rule_not_approved");
        if (rule.Id != cmd.RuleId) return RiskOutcome.Fail(409, "rule_changed");
        var items = CompanyRuleEndpoints.Content(rule).Items; if (!CompanyRulePolicy.ValidAnswers(items, cmd.Answers, CompanyRulePolicy.ImpactAnswers)) return RiskOutcome.Fail(400, "invalid_request");
        var impact = new MocImpactAssessment { TenantId = r.TenantId, VesselId = r.VesselId, Id = Guid.NewGuid(), MocId = r.Id, Purpose = rollback ? "ROLLBACK" : "CHANGE", RuleId = rule.Id, RuleRevision = rule.Revision,
            AnswersJson = JsonSerializer.Serialize(cmd.Answers, RiskCommands.Json), State = CompanyRulePolicy.Open(items, cmd.Answers).Length == 0 ? "COMPLETE" : "INCOMPLETE", ActorId = c.Actor.Id, RecordedAt = c.Now };
        c.Db.MocImpactAssessments.Add(impact); r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id);
        if (rollback) r.RollbackImpactId = impact.Id; else { r.ImpactId = impact.Id; r.Provenance = "UserDeclaredUnverified"; }
        return await Save(c, r, r.State, "IMPACT", null);
    }

    private static async Task<MocStepRecord[]> Steps(PoseidonDbContext db, Guid id, CancellationToken ct) =>
        [.. (await db.MocSteps.AsNoTracking().Where(s => s.MocId == id).OrderBy(s => s.Revision).ToArrayAsync(ct)).Select(s => new MocStepRecord(s.Revision, s.Action, Detail(s.DetailJson), s.ActorId))];
    private static MocStepDetail Detail(string json) => JsonSerializer.Deserialize<MocStepDetail>(json, RiskCommands.Json) ?? throw new InvalidDataException("moc_step_unavailable");
    private static async Task<MocImpact> RollbackImpact(PoseidonDbContext db, MocRecord r, CancellationToken ct) => r.RollbackImpactId is { } id && await db.MocImpactAssessments.AsNoTracking()
        .AnyAsync(i => i.Id == id && i.MocId == r.Id && i.State == "COMPLETE" && db.CompanyRules.Any(x => x.Id == i.RuleId && x.State == CompanyRulePolicy.Approved), ct) ? MocImpact.Complete : MocImpact.Unknown;

    private static async Task<RiskOutcome> RecordStep(RiskContext<MocStepCommand> c)
    {
        var cmd = c.Command; if (!CanStep(c.Actor, c.Vessel!.Value, cmd.Action)) return RiskOutcome.Fail(403, "permission_denied");
        var (r, failure) = await Reviewable(c, cmd.ExpectedVersion, cmd.ContentHash); if (failure != null) return failure;
        var content = Content(r!.ContentJson); var steps = await Steps(c.Db, r.Id, c.Ct); var riskCurrent = r.RiskRevision != null && await ApprovedRisk(c.Db, r.VesselId, content.RiskAssessmentId, c.Ct) == r.RiskRevision;
        var t = MocPolicy.Step(r.State, r.RollbackFrom, content, cmd.Action, cmd.Detail, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.SubmittedBy, steps, riskCurrent, await RollbackImpact(c.Db, r, c.Ct), c.Now);
        if (t.ToState == null) return Failed(t);
        if (cmd.Action == "ROLLBACK_REQUEST") { r.RollbackFrom = r.State; r.RollbackImpactId = null; }
        // After a rejected request the use stays under review; a request that was only withdrawn leaves no mark.
        if (cmd.Action == "ROLLBACK_WITHDRAW" && steps.All(s => s.Action != "ROLLBACK_REJECT")) r.RollbackFrom = null;
        return await Save(c, r, t.ToState, cmd.Action, cmd.Reason, new MocStep { TenantId = r.TenantId, VesselId = r.VesselId, MocId = r.Id, Revision = r.Revision + 1, Action = cmd.Action,
            DetailJson = JsonSerializer.Serialize(cmd.Detail, RiskCommands.Json), ActorId = c.Actor.Id, RecordedAt = c.Now });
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

    // OP-01: vesselId is optional. Given, the read is the vessel-scoped one of before (400, 403, 404 in that order): changes affecting that
    // vessel whose lead vessel is readable. Absent, the changes led by every vessel in the reader's scope, newest first; approved risks
    // (offered as links in the editor of one lead vessel) are then empty.
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var offset = 0;
        if (!OperationVesselList.KnownKeys(h.Request.Query, "offset") || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter) ||
            h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000))
            return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        // An unknown and a foreign vessel read the same 404, so no existence leaks.
        if (filter is { } f && !await RiskCommands.Vessels(db, a, f).AnyAsync(ct)) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        // A change is listed for every vessel it affects; its lead vessel, where it opens, must be readable too.
        var scope = a.Scope(db.Vessels.AsNoTracking());
        var query = db.MocRecords.AsNoTracking().Where(r => scope.Any(v => v.Id == r.VesselId));
        if (filter is { } vessel) query = query.Where(r => db.MocVessels.Any(v => v.MocId == r.Id && v.VesselId == vessel));
        var rows = await query.OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Skip(offset).Take(Page + 1).ToArrayAsync(ct);
        // Approved assessments of the lead vessel are offered as links only to a person who may read them.
        var risks = filter is { } lead && RiskAssessmentEndpoints.CanRead(a) ? await db.RiskAssessments.AsNoTracking().Where(x => x.VesselId == lead && x.State == RiskPolicy.Approved).OrderBy(x => x.AssessmentNo).Take(200)
            .Select(x => new { x.Id, x.AssessmentNo, x.ContentJson, x.State, x.ApprovedRevision }).ToArrayAsync(ct) : [];
        var leads = rows.Select(r => r.VesselId).Distinct().ToArray(); var linked = rows.Select(r => Content(r.ContentJson).RiskAssessmentId).OfType<Guid>().ToArray();
        var current = (await db.RiskAssessments.AsNoTracking().Where(x => leads.Contains(x.VesselId) && linked.Contains(x.Id) && x.State == RiskPolicy.Approved).Select(x => new { x.Id, x.ApprovedRevision }).ToArrayAsync(ct)).ToDictionary(x => x.Id, x => x.ApprovedRevision);
        // Nobody changes a change whose affected vessels they do not all see; the record page says the same (SCOPE_INCOMPLETE).
        var listed = rows.Select(r => r.Id).ToArray(); var human = CertificateRenewalEndpoints.Human(h, a);
        var partial = (await db.MocVessels.AsNoTracking().Where(v => listed.Contains(v.MocId) && !scope.Any(s => s.Id == v.VesselId)).Select(v => v.MocId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var names = (await scope.Where(v => leads.Contains(v.Id)).Select(v => new { v.Id, v.Code, v.Name }).ToArrayAsync(ct)).ToDictionary(v => v.Id);
        var items = rows.Take(Page).Select(r => { var c = Content(r.ContentJson); var n = names[r.VesselId]; var write = CanWrite(a, r.VesselId) && !partial.Contains(r.Id); return new MocListItemDto(r.Id, r.VesselId, r.MocNo, c.Title, c.Type, r.State, c.Temporary, c.ExpiryAt,
            MocPolicy.CurrentUse(r.State, c, c.RiskAssessmentId is { } id && current.GetValueOrDefault(id) == r.RiskRevision && r.RiskRevision != null, now, r.RollbackFrom != null), r.SavedAt, n.Code, n.Name,
            write && MocPolicy.Editable(r.State), write && human && MocPolicy.Cancel(r.State, new string('x', 10)).ToState != null); }).ToArray();
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).OrderBy(v => v.Code).Take(MocPolicy.MaxVessels).Select(v => new MocVesselDto(v.Id, v.Code, v.Name)).ToArrayAsync(ct);
        var (scoped, limited) = await OperationVesselList.Scoped(db, a, ct);
        var fleet = OperationVesselList.Describe(scoped, v => CanWrite(a, v));
        await RiskCommands.Audit(h, Read, "Success", filter);
        return Results.Json(new MocPageDto(items, offset, Page, rows.Length > Page, filter is { } w ? CanWrite(a, w) : fleet.Any(v => v.CanWrite), MocPolicy.Types,
            risks.Select(x => new MocRiskDto(x.Id, x.AssessmentNo, RiskTitle(x.ContentJson), x.State, null, x.ApprovedRevision, "CURRENT")).ToArray(), vessels, fleet,
            limited && filter == null ? [OperationVesselList.VesselLimitExceeded] : []), RiskCommands.Json);
    }
    private static string? RiskTitle(string json) => JsonSerializer.Deserialize<RiskAssessmentContent>(json, RiskCommands.Json)?.Title;

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (actor, vessel, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var dto = await Describe(h, db, actor!, vessel, id, h.RequestAborted);
        if (dto == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) =>
        async (db, actor, vessel, id, ct) => await Describe(h, db, actor, vessel!.Value, id, ct);

    private static async Task<MocDto?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, Guid id, CancellationToken ct)
    {
        var r = await db.MocRecords.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct); if (r == null) return null;
        var stored = Content(r.ContentJson); var now = RiskCommands.Now(h); var human = CertificateRenewalEndpoints.Human(h, a);
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).Where(v => stored.VesselIds.Contains(v.Id)).OrderBy(v => v.Code).Select(v => new MocVesselDto(v.Id, v.Code, v.Name)).ToArrayAsync(ct);
        var complete = vessels.Length == stored.VesselIds.Length;
        // Vessels outside the reader's scope are not returned, not even as identifiers or a number.
        var content = stored with { VesselIds = [.. vessels.Select(v => v.Id)] };
        var approvedRisk = await ApprovedRisk(db, vessel, stored.RiskAssessmentId, ct); var riskCurrent = r.RiskRevision != null && approvedRisk == r.RiskRevision;
        MocRiskDto? risk = null;
        if (stored.RiskAssessmentId is { } riskId)
        {
            var row = RiskAssessmentEndpoints.CanRead(a) ? await db.RiskAssessments.AsNoTracking().Where(x => x.VesselId == vessel && x.Id == riskId)
                .Select(x => new { x.AssessmentNo, x.ContentJson, x.State, x.ApprovedRevision }).SingleOrDefaultAsync(ct) : null;
            if (row != null) risk = new(riskId, row.AssessmentNo, RiskTitle(row.ContentJson), row.State, r.RiskRevision, row.ApprovedRevision, r.RiskRevision == null ? "NOT_PINNED" : riskCurrent ? "CURRENT" : "STALE");
        }
        var decisions = await db.MocDecisions.AsNoTracking().Where(d => d.MocId == id && d.VesselId == vessel).OrderBy(d => d.DecidedAt).ThenBy(d => d.Id)
            .Select(d => new MocDecisionDto(d.Id, d.SubmittedRevision, d.ReviewType, d.Decision, d.Reason, d.ActorId, d.DecidedAt, d.SubmittedRevision == r.SubmittedRevision)).ToArrayAsync(ct);
        var revisions = await db.MocRevisions.AsNoTracking().Where(x => x.MocId == id && x.VesselId == vessel).OrderByDescending(x => x.Revision).Take(50)
            .Select(x => new MocRevisionDto(x.Revision, x.State, x.ReasonCode, x.Reason, x.SavedAt)).ToArrayAsync(ct);
        var reviews = decisions.Where(d => d.Current && d.ReviewType != "APPROVAL").Select(d => new MocReview(d.ReviewType, d.Decision, d.ActorId, r.Hash)).ToArray();
        var authors = RiskCommands.AuthorIds(r.AuthorsJson); var impact = await Impact(h).StateAsync(db, r, ct); var missing = (string[])[.. MocPolicy.SubmitMissing(stored, approvedRisk != null, impact), .. await DynamicFieldGate.Missing(db, TenantDefinitionPolicy.Moc, r.Id, now, ct)]; var write = CanWrite(a, vessel) && complete; var reason = new string('x', 10);
        string[] types = !CanReview(a) || !a.CanEditVessel(vessel) || !human || !complete ? [] : [.. MocPolicy.ReviewTypes.Where(t => MocPolicy.Review(r.State, t, "APPROVE", reason, a.Id, authors, r.SubmittedBy, reviews).ToState != null)];
        var method = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.MocImpact, ct); var steps = await Steps(db, id, ct); var rollbackImpact = await RollbackImpact(db, r, ct);
        var reasons = (await db.MocRevisions.AsNoTracking().Where(x => x.MocId == id && db.MocSteps.Any(s => s.MocId == id && s.Revision == x.Revision)).Select(x => new { x.Revision, x.Reason, x.SavedAt }).ToArrayAsync(ct)).ToDictionary(x => x.Revision);
        // A step is offered when the right, the state and the independence are given; its own fields are checked when it is recorded.
        string[] actions = !human || !complete ? [] : [.. MocPolicy.Actions.Where(x => CanStep(a, vessel, x) && MocPolicy.Step(r.State, r.RollbackFrom, stored, x, MocStepDetail.Empty, reason, a.Id, authors, r.SubmittedBy, steps, riskCurrent, rollbackImpact, now)
            is { ToState: not null } or { Failure: "moc_incomplete", Missing: not (["criteria_not_met", ..] or ["rollback_impact"] or ["new_rollback_record"]) })];
        return new(r.Id, r.VesselId, r.MocNo, r.Revision, r.Version, r.State, content, r.Hash, vessels, complete ? "COMPLETE" : "SCOPE_INCOMPLETE", risk,
            MocPolicy.Editable(r.State) ? missing : r.State == MocPolicy.InReview && impact != MocImpact.Complete ? [MocPolicy.ImpactMissing] : [], r.State == MocPolicy.InReview ? MocPolicy.PendingReviews(reviews) : [],
            impact == MocImpact.Complete ? "COMPLETE" : "UNKNOWN", MocPolicy.CurrentUse(r.State, stored, riskCurrent, now, r.RollbackFrom != null), decisions, revisions, types,
            MocPolicy.Editable(r.State) && write, MocPolicy.Editable(r.State) && write && human && missing.Length == 0, types.Length > 0,
            CanApprove(a) && a.CanEditVessel(vessel) && human && complete && riskCurrent && MocPolicy.Approve(r.State, reason, a.Id, authors, r.SubmittedBy, reviews, impact).ToState != null,
            write && human && MocPolicy.Cancel(r.State, reason).ToState != null, write && human && MocPolicy.Revise(r.State, reason).ToState != null, r.Provenance, r.SavedAt, MocPolicy.SourceVersion,
            CompanyRuleEndpoints.Ref(method), await ImpactDto(db, r.ImpactId, ct), await ImpactDto(db, r.RollbackImpactId, ct), write && human && method != null && (MocPolicy.Editable(r.State) || r.State == MocPolicy.RollbackPending),
            [.. steps.Select(s => new MocStepDto(s.Revision, s.Action, s.Detail, reasons[s.Revision].Reason!, s.ActorId, reasons[s.Revision].SavedAt))], actions);
    }
    private static async Task<MocImpactDto?> ImpactDto(PoseidonDbContext db, Guid? id, CancellationToken ct)
    {
        if (id == null || await db.MocImpactAssessments.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct) is not { } i) return null;
        return new(i.Id, i.Purpose, CompanyRuleEndpoints.Ref(await CompanyRuleEndpoints.Pinned(db, i.RuleId, ct))!, JsonSerializer.Deserialize<RuleAnswer[]>(i.AnswersJson, RiskCommands.Json) ?? [], i.State, i.ActorId, i.RecordedAt);
    }
}
