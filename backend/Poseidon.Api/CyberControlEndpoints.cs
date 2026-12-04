using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// 13.05 screen cyber-control, 63.06 CYP-005 and CYP-008. One account prepares the assessment, another person decides the review.
// APPROVED means reviewed. There is no publish step: its sources (CYP-006, CYP-009, CYP-024) do not exist in the product.
public static class CyberControlEndpoints
{
    private const string ReadAction = "CyberControlRead", WriteAction = "CyberControlCommand";
    private static readonly string[] PublicationMissing = ["REQUIRED_CONTROLS_NOT_DEFINED", "RECOVERY_OBJECTIVE_MISSING", "RESTORE_TEST_MISSING"];

    public static void MapCyberControls(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/vessels/{vessel:guid}/cyber-controls").RequireAuthorization("DirectoryRead");
        g.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => List(vessel, h, db)).WithName("CyberControlList").Produces<CyberControlList>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Save(vessel, h, db)).WithName("CyberControlSave").Accepts<CyberControlCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapGet("/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Detail(vessel, id, h, db)).WithName("CyberControlDetail").Produces<CyberControlView>();
        g.MapPost("/{id:guid}/state", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Step(vessel, id, h, db, "CyberControlState", a => Writes(a, vessel) && CertificateRenewalEndpoints.Human(h, a!), CyberControlPolicy.Actions))
            .WithName("CyberControlState").Accepts<CyberStateCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/review", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Step(vessel, id, h, db, "CyberControlReview", a => Reviews(h, a), CyberControlPolicy.Decisions))
            .WithName("CyberControlReview").Accepts<CyberStateCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    private static bool Writes(TrustedActor? a, Guid vessel) => CyberAccess.ReadsControls(a) && a!.HasWriteAttribution && a.Permissions.Contains(CyberControlPolicy.WritePermission) && a.CanEditVessel(vessel);
    // A decision, a submission and a proposal are steps of one person: exactly one Human membership. An AI or Service account with the same permissions may only write drafts.
    private static bool Reviews(HttpContext h, TrustedActor? a) => CyberAccess.ReadsControls(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(CyberControlPolicy.ApprovePermission);

    private static string[] Missing(CyberControlContent c, CyberEvidencePin[] pins, CyberAssetOption[] assets) =>
        CyberControlPolicy.Missing(c with { EvidenceIds = pins.Select(p => p.Id).ToArray() }, c.AssetIds.Select(id => assets.FirstOrDefault(a => a.Id == id)?.ItOt).ToArray());
    private static CyberControlContent Shown(CyberControlContent c, CyberEvidenceDto[] evidence) => c with { EvidenceIds = evidence.Select(e => e.Id).ToArray() };
    private static CyberControlDto Dto(CyberControl x, CyberRevision r, CyberAssetOption[] assets, DataTrustItemDto[]? readable, bool prepared)
    {
        var content = CyberAccess.Content<CyberControlContent>(r); var pins = CyberAccess.Pins(r); var evidence = CyberAccess.Evidence(pins, readable);
        return new(x.Id, x.State, x.Revision, x.ReviewedRevision, x.Version, Shown(content, evidence), Missing(content, pins, assets), prepared, evidence, readable == null || pins.Length > evidence.Length, x.SavedAt);
    }

    private static async Task<IResult> List(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, CyberAccess.ReadsControls(actor)) is { } denied) return denied;
        var rows = await db.CyberControls.AsNoTracking().Where(x => x.VesselId == vessel).OrderBy(x => x.Code).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var shown = rows.Take(CyberAccess.Limit).ToArray(); var current = await CyberAccess.Current(db, CyberControlPolicy.Kind, shown.ToDictionary(x => x.Id, x => x.Revision), ct);
        var prepared = await CyberAccess.Prepared(db, CyberControlPolicy.Kind, shown.Select(x => x.Id).ToArray(), actor!.Id, ct);
        var assets = await CyberAccess.Assets(db, vessel, ct); var readable = await CyberAccess.Evidence(h, db, actor, vessel);
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CyberControlList(vessel, shown.Select(x => Dto(x, current[x.Id], assets, readable, prepared.Contains(x.Id))).ToArray(), rows.Length > shown.Length, assets,
            readable == null ? "WITHHELD" : "AVAILABLE", CyberAccess.Options(readable), Writes(actor, vessel), Reviews(h, actor), PublicationMissing));
    }

    private static async Task<IResult> Detail(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, CyberAccess.ReadsControls(actor)) is { } denied) return denied;
        var head = await db.CyberControls.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (head == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var history = await CyberAccess.Revisions(db, CyberControlPolicy.Kind, id).Where(r => r.Revision <= head.Revision).OrderByDescending(r => r.Revision).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var assets = await CyberAccess.Assets(db, vessel, ct); var readable = await CyberAccess.Evidence(h, db, actor!, vessel); var prepared = await CyberAccess.Prepared(db, CyberControlPolicy.Kind, [id], actor!.Id, ct);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new CyberControlView(Dto(head, history[0], assets, readable, prepared.Contains(id)), history.Take(CyberAccess.Limit).Select(r => new CyberControlRevisionDto(r.Revision, r.State, r.Action, r.Reason,
            r.ActorId, r.ActorId == actor.Id, r.SavedAt, Shown(CyberAccess.Content<CyberControlContent>(r), CyberAccess.Evidence(CyberAccess.Pins(r), readable)))).ToArray(), history.Length > CyberAccess.Limit, Writes(actor, vessel), Reviews(h, actor)));
    }

    private static bool Valid(CyberControlContent? c, DateTimeOffset now) => c != null && CyberAccess.Key(c.Code) && CyberAccess.Line(c.Title, 160, true, 3) && Text(c.Scope, 1000, false) &&
        CyberAccess.Line(c.ResponsibleRole, 160, false) && CyberAccess.Line(c.ProcedureRef, 160, false) && Text(c.ThreatStatement, 2000, false) && Text(c.Consequence, 2000, false) && Text(c.Observation, 2000, false) &&
        Text(c.Notes, 2000, false) && (c.ThreatCategory == null || CyberControlPolicy.Threats.Contains(c.ThreatCategory)) && CyberControlPolicy.BackupChoices.Contains(c.BackupRequired) &&
        CyberControlPolicy.Likelihoods.Contains(c.Likelihood) && CyberControlPolicy.Exposures.Contains(c.Exposure) && CyberControlPolicy.Impacts.Contains(c.SafetyImpact) &&
        CyberControlPolicy.Restrictions.Contains(c.ProposedRestriction) && CyberControlPolicy.ImplementationStates.Contains(c.ImplementationState) &&
        VoyageAccess.Utc(c.ObservedAt) && (c.ObservedAt == null || c.ObservedAt <= now) && CyberAccess.Ids(c.AssetIds) && CyberAccess.Ids(c.EvidenceIds);

    private static Task<IResult> Save(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CyberControlCommand>(h, db, WriteAction, "CyberControlSave", vessel, a => Writes(a, vessel), new { }, c => c.Id != Guid.Empty && Valid(c.Content, Now(h)),
            async (actor, command) => {
                var ct = h.RequestAborted; var c = command.Content;
                if (CyberTextPolicy.Refusal(c.Title, c.Scope, c.ResponsibleRole, c.ProcedureRef, c.ThreatStatement, c.Consequence, c.Observation, c.Notes) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberControls.SingleOrDefaultAsync(x => x.Id == command.Id, ct);
                if (head == null && command.ExpectedVersion != null || head != null && (head.VesselId != vessel || head.Version != command.ExpectedVersion)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (head != null && !CyberControlPolicy.Editable(head.State)) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (await db.CyberControls.AnyAsync(x => x.Id != command.Id && x.VesselId == vessel && x.Code == c.Code, ct)) return new(await Fail(h, WriteAction, 409, "duplicate_code"));
                var before = head == null ? null : await CyberAccess.Revisions(db, CyberControlPolicy.Kind, head.Id).SingleAsync(r => r.Revision == head.Revision, ct);
                if (!await CyberAccess.Linkable(db, vessel, c.AssetIds, before == null ? [] : CyberAccess.Content<CyberControlContent>(before).AssetIds, ct) ||
                    await CyberAccess.Link(db, actor, vessel, c.EvidenceIds, before == null ? [] : CyberAccess.Pins(before), ct) is not { } pins) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                if (head == null) { head = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel }; db.CyberControls.Add(head); }
                else head.Revision = checked(head.Revision + 1);
                head.State = CyberControlPolicy.Draft; head.Code = c.Code; head.Title = c.Title; head.SavedAt = Now(h);
                db.CyberRevisions.Add(CyberAccess.Revision(CyberControlPolicy.Kind, head.Id, vessel, head.Revision, head.State, CyberControlPolicy.Save, c, pins, null, actor, head.SavedAt));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });

    private static Task<IResult> Step(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db, string receipt, Func<TrustedActor?, bool> permitted, string[] actions) =>
        Command<CyberStateCommand>(h, db, WriteAction, receipt, vessel, permitted, new { id }, c => actions.Contains(c.Action) && CyberAccess.Reason(c.Reason, CyberControlPolicy.NeedsReason(c.Action)),
            async (actor, command) => {
                var ct = h.RequestAborted; var decision = CyberControlPolicy.Decision(command.Action);
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberControls.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CyberControlPolicy.Next(head.State, command.Action) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (decision && (await CyberAccess.Prepared(db, CyberControlPolicy.Kind, [id], actor.Id, ct)).Count > 0) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                var current = await CyberAccess.Revisions(db, CyberControlPolicy.Kind, id).SingleAsync(r => r.Revision == head.Revision, ct);
                var content = CyberAccess.Content<CyberControlContent>(current); var pins = CyberAccess.Pins(current);
                if (command.Action is CyberControlPolicy.Submit or CyberControlPolicy.Approve && Missing(content, pins, await CyberAccess.Assets(db, vessel, ct)).Length > 0) return new(await Fail(h, WriteAction, 400, "required_fields_missing"));
                if (command.Action == CyberControlPolicy.Approve && pins.Length > 0) {
                    // The reviewer approves what they can open, at the revision that was submitted.
                    var visible = await CyberAccess.Visible(db, actor, vessel, pins.Select(p => p.Id).ToArray(), ct);
                    if (pins.Any(p => !visible.ContainsKey(p.Id))) return new(await Fail(h, WriteAction, 409, "linked_resource_unavailable"));
                    if (pins.Any(p => visible[p.Id] != p.Revision)) return new(await Fail(h, WriteAction, 409, "evidence_changed"));
                }
                head.Revision = checked(head.Revision + 1); head.State = next; head.SavedAt = Now(h);
                if (next == CyberControlPolicy.Approved) head.ReviewedRevision = head.Revision;
                db.CyberRevisions.Add(CyberAccess.Revision(CyberControlPolicy.Kind, id, vessel, head.Revision, next, command.Action, content, pins, command.Reason, actor, head.SavedAt));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });
}
