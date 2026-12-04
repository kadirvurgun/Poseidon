using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// 13.05 screen cyber-incident, 63.06 CYP-010..012. A case coordinates people; it changes no system. The safety event keeps its own
// narrative, actions and closure, and a confidential safety report can neither be linked nor seen from here.
public static class CyberIncidentEndpoints
{
    private const string ReadAction = "CyberIncidentRead", WriteAction = "CyberIncidentCommand";

    public static void MapCyberIncidents(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/vessels/{vessel:guid}/cyber-incidents").RequireAuthorization("DirectoryRead");
        g.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => List(vessel, h, db)).WithName("CyberIncidentList").Produces<CyberIncidentList>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Save(vessel, h, db)).WithName("CyberIncidentSave").Accepts<CyberIncidentCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapGet("/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Detail(vessel, id, h, db)).WithName("CyberIncidentDetail").Produces<CyberIncidentView>();
        g.MapPost("/{id:guid}/decision", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Decide(vessel, id, h, db))
            .WithName("CyberIncidentDecision").Accepts<CyberIncidentDecisionCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/containment", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Propose(vessel, id, h, db))
            .WithName("CyberContainmentPropose").Accepts<CyberContainmentCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/containment/{proposal:guid}/review", (Guid vessel, Guid id, Guid proposal, HttpContext h, PoseidonDbContext db) => Review(vessel, id, proposal, h, db))
            .WithName("CyberContainmentReview").Accepts<CyberStateCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    private static bool Writes(TrustedActor? a, Guid vessel) => CyberAccess.ReadsIncidents(a) && a!.HasWriteAttribution && a.Permissions.Contains(CyberIncidentPolicy.WritePermission) && a.CanEditVessel(vessel);
    // A decision, a submission and a proposal are steps of one person: exactly one Human membership. An AI or Service account with the same permissions may only write drafts.
    private static bool Decides(HttpContext h, TrustedActor? a) => CyberAccess.ReadsIncidents(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(CyberIncidentPolicy.DecidePermission);
    private static string CaseNo(Guid id, DateTimeOffset now) => "CYB-" + now.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-" + id.ToString("N")[..8].ToUpperInvariant();

    // Safety events that may be named here: NAMED, submitted and of this vessel. The same rule filters every later read.
    private static IQueryable<SafetyEvent> Events(PoseidonDbContext db, Guid vessel) => SafetyWorkEndpoints.SharedEvents(db).Where(e => e.VesselId == vessel);
    private static async Task<Dictionary<Guid, CyberSafetyEventLink>?> Links(PoseidonDbContext db, TrustedActor a, Guid vessel, CyberIncident[] heads, CancellationToken ct)
    {
        if (!SafetyEventAccess.Reader(a)) return null;
        var ids = heads.Select(x => x.SafetyEventId).OfType<Guid>().ToArray();
        return (await Events(db, vessel).Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.EventNo, e.State }).ToArrayAsync(ct)).ToDictionary(e => e.Id, e => new CyberSafetyEventLink("LINKED", e.Id, e.EventNo, e.State));
    }
    private static CyberSafetyEventLink Link(CyberIncident x, Dictionary<Guid, CyberSafetyEventLink>? links) => links == null ? new("WITHHELD", null, null, null) :
        x.SafetyEventId == null ? new("NOT_LINKED", null, null, null) : links.GetValueOrDefault(x.SafetyEventId.Value) ?? new("WITHHELD", null, null, null);

    private static CyberIncidentContent Shown(CyberIncidentContent c, CyberEvidenceDto[] evidence) => c with { EvidenceIds = evidence.Select(e => e.Id).ToArray() };
    private static CyberIncidentDto Dto(CyberIncident x, CyberRevision r, DataTrustItemDto[]? readable, Dictionary<Guid, CyberSafetyEventLink>? links, bool prepared)
    {
        var pins = CyberAccess.Pins(r); var evidence = CyberAccess.Evidence(pins, readable);
        return new(x.Id, x.CaseNo, x.State, x.Severity, x.SafetyImpact, x.PrivacyImpact, x.Revision, x.Version, Shown(CyberAccess.Content<CyberIncidentContent>(r), evidence), prepared, Link(x, links), evidence, readable == null || pins.Length > evidence.Length, x.SavedAt);
    }

    private static async Task<IResult> List(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, CyberAccess.ReadsIncidents(actor)) is { } denied) return denied;
        var rows = await db.CyberIncidents.AsNoTracking().Where(x => x.VesselId == vessel).OrderByDescending(x => x.SavedAt).ThenBy(x => x.Id).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var shown = rows.Take(CyberAccess.Limit).ToArray(); var current = await CyberAccess.Current(db, CyberIncidentPolicy.Kind, shown.ToDictionary(x => x.Id, x => x.Revision), ct);
        var prepared = await CyberAccess.Prepared(db, CyberIncidentPolicy.Kind, shown.Select(x => x.Id).ToArray(), actor!.Id, ct);
        var assets = await CyberAccess.Assets(db, vessel, ct); var readable = await CyberAccess.Evidence(h, db, actor, vessel); var links = await Links(db, actor, vessel, shown, ct);
        var events = links == null ? [] : await Events(db, vessel).Where(e => e.Category == "CYBER" && !db.CyberIncidents.Any(x => x.SafetyEventId == e.Id)).OrderByDescending(e => e.SubmittedAt).ThenBy(e => e.Id).Take(100)
            .Select(e => new CyberOption(e.Id, e.EventNo)).ToArrayAsync(ct);
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CyberIncidentList(vessel, shown.Select(x => Dto(x, current[x.Id], readable, links, prepared.Contains(x.Id))).ToArray(), rows.Length > shown.Length, assets, readable == null ? "WITHHELD" : "AVAILABLE",
            CyberAccess.Options(readable), links == null ? "WITHHELD" : "AVAILABLE", events, Writes(actor, vessel), Decides(h, actor), CyberIncidentPolicy.ClosureMissing));
    }

    private static async Task<IResult> Detail(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, CyberAccess.ReadsIncidents(actor)) is { } denied) return denied;
        var head = await db.CyberIncidents.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (head == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var history = await CyberAccess.Revisions(db, CyberIncidentPolicy.Kind, id).Where(r => r.Revision <= head.Revision).OrderByDescending(r => r.Revision).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var proposals = await db.CyberContainments.AsNoTracking().Where(x => x.IncidentId == id).OrderByDescending(x => x.ProposedAt).ThenBy(x => x.Id).Take(CyberAccess.Limit).ToArrayAsync(ct);
        var classes = (await CyberAccess.Assets(db, vessel, ct)).ToDictionary(a => a.Id, a => a.ItOt);
        var readable = await CyberAccess.Evidence(h, db, actor!, vessel); var links = await Links(db, actor!, vessel, [head], ct); var prepared = await CyberAccess.Prepared(db, CyberIncidentPolicy.Kind, [id], actor!.Id, ct);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new CyberIncidentView(Dto(head, history[0], readable, links, prepared.Contains(id)),
            proposals.Select(x => new CyberContainmentDto(x.Id, x.AssetId, x.TargetKind, x.Effect, x.Rationale, x.State, CyberContainmentPolicy.NotSent, CyberContainmentPolicy.NotObserved,
                CyberContainmentPolicy.AuthorizationRefusal(x.TargetKind, x.AssetId is { } asset ? classes.GetValueOrDefault(asset) : null), x.ProposedBy == actor.Id, x.ProposedAt, x.DecisionReason, x.DecidedAt, x.Version)).ToArray(),
            history.Take(CyberAccess.Limit).Select(r => new CyberIncidentRevisionDto(r.Revision, r.State, r.Action, r.Reason, r.ActorId, r.ActorId == actor.Id, r.SavedAt,
                Shown(CyberAccess.Content<CyberIncidentContent>(r), CyberAccess.Evidence(CyberAccess.Pins(r), readable)))).ToArray(),
            history.Length > CyberAccess.Limit, Writes(actor, vessel), Decides(h, actor), CyberIncidentPolicy.ClosureMissing));
    }

    private static bool Valid(CyberIncidentContent? c, DateTimeOffset now) => c != null && CyberAccess.Line(c.Summary, 500, true, 10) && Text(c.InitialObservation, 4000, true) && c.InitialObservation?.Trim().Length >= 10 &&
        CyberIncidentPolicy.Precisions.Contains(c.TimePrecision) && Text(c.UncertaintyReason, 1000, false) && CyberIncidentPolicy.Time(c.TimePrecision, c.ObservedAt, c.UncertaintyReason) && VoyageAccess.Utc(c.ObservedAt) &&
        (c.ObservedAt == null || c.ObservedAt <= now) && (c.ThreatCategory == null || CyberControlPolicy.Threats.Contains(c.ThreatCategory)) && Text(c.Notes, 2000, false) && CyberAccess.Ids(c.AssetIds) && CyberAccess.Ids(c.EvidenceIds);

    // A report needs no system, no evidence and no exact time, so an observation is never held back by a missing source.
    private static Task<IResult> Save(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CyberIncidentCommand>(h, db, WriteAction, "CyberIncidentSave", vessel, a => Writes(a, vessel), new { },
            c => c.Id != Guid.Empty && c.SafetyEventId != Guid.Empty && Valid(c.Content, Now(h)) && CyberAccess.Reason(c.Reason, c.ExpectedVersion != null),
            async (actor, command) => {
                var ct = h.RequestAborted; var c = command.Content; var now = Now(h);
                if (CyberTextPolicy.Refusal(c.Summary, c.InitialObservation, c.UncertaintyReason, c.Notes, command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberIncidents.SingleOrDefaultAsync(x => x.Id == command.Id, ct);
                if (head == null && command.ExpectedVersion != null || head != null && (head.VesselId != vessel || head.Version != command.ExpectedVersion)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                var before = head == null ? null : await CyberAccess.Revisions(db, CyberIncidentPolicy.Kind, head.Id).SingleAsync(r => r.Revision == head.Revision, ct);
                if (command.SafetyEventId is { } source) {
                    // A confidential, hidden or missing event answers the same way.
                    if (!SafetyEventAccess.Reader(actor) || !await Events(db, vessel).AnyAsync(e => e.Id == source && e.Category == "CYBER", ct)) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                    if (head?.SafetyEventId is { } linked && linked != source) return new(await Fail(h, WriteAction, 409, "safety_event_link_immutable"));
                    if (await db.CyberIncidents.AnyAsync(x => x.Id != command.Id && x.SafetyEventId == source, ct)) return new(await Fail(h, WriteAction, 409, "cyber_case_exists"));
                }
                if (!await CyberAccess.Linkable(db, vessel, c.AssetIds, before == null ? [] : CyberAccess.Content<CyberIncidentContent>(before).AssetIds, ct) ||
                    await CyberAccess.Link(db, actor, vessel, c.EvidenceIds, before == null ? [] : CyberAccess.Pins(before), ct) is not { } pins) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                var action = head == null ? CyberIncidentPolicy.Save : CyberIncidentPolicy.Correct;
                if (head == null) { head = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, CaseNo = CaseNo(command.Id, now) }; db.CyberIncidents.Add(head); }
                else head.Revision = checked(head.Revision + 1);
                // A correction withdraws the triage: the old assessment belongs to the old facts (CYP-010).
                head.State = CyberIncidentPolicy.Reported; head.SafetyImpact = CyberControlPolicy.Unknown; head.PrivacyImpact = CyberIncidentPolicy.Unknown; head.SafetyEventId ??= command.SafetyEventId; head.SavedAt = now;
                db.CyberRevisions.Add(CyberAccess.Revision(CyberIncidentPolicy.Kind, head.Id, vessel, head.Revision, head.State, action, c, pins, command.Reason, actor, now));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });

    private static Task<IResult> Decide(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CyberIncidentDecisionCommand>(h, db, WriteAction, "CyberIncidentDecision", vessel, a => Decides(h, a), new { id },
            c => CyberIncidentPolicy.Decisions.Contains(c.Action) && CyberAccess.Reason(c.Reason, true) && (c.Action == CyberIncidentPolicy.Triage
                ? CyberIncidentPolicy.Severities.Contains(c.Severity) && CyberControlPolicy.Impacts.Contains(c.SafetyImpact) && CyberIncidentPolicy.PrivacyImpacts.Contains(c.PrivacyImpact)
                : c.Severity == null && c.SafetyImpact == null && c.PrivacyImpact == null),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberIncidents.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if ((await CyberAccess.Prepared(db, CyberIncidentPolicy.Kind, [id], actor.Id, ct)).Count > 0) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                // Steps whose sources do not exist are refused here with the missing source, not hidden in the screen.
                if (CyberIncidentPolicy.Refusal(command.Action) is { } missing) return new(await Fail(h, WriteAction, 409, missing));
                if (!CyberIncidentPolicy.SeverityAvailable(command.Severity!)) return new(await Fail(h, WriteAction, 409, "severity_policy_missing"));
                var current = await CyberAccess.Revisions(db, CyberIncidentPolicy.Kind, id).SingleAsync(r => r.Revision == head.Revision, ct); var pins = CyberAccess.Pins(current);
                if (command.SafetyImpact == CyberControlPolicy.NoneIdentified && pins.Length == 0) return new(await Fail(h, WriteAction, 409, "required_evidence_missing"));
                head.Revision = checked(head.Revision + 1); head.State = CyberIncidentPolicy.Triaged; head.Severity = command.Severity!; head.SafetyImpact = command.SafetyImpact!; head.PrivacyImpact = command.PrivacyImpact!; head.SavedAt = Now(h);
                db.CyberRevisions.Add(CyberAccess.Revision(CyberIncidentPolicy.Kind, id, vessel, head.Revision, head.State, command.Action, CyberAccess.Content<CyberIncidentContent>(current), pins, command.Reason, actor, head.SavedAt));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });

    private static Task<IResult> Propose(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CyberContainmentCommand>(h, db, WriteAction, "CyberContainmentPropose", vessel, a => Writes(a, vessel) && CertificateRenewalEndpoints.Human(h, a!), new { id },
            c => c.Id != Guid.Empty && c.AssetId != Guid.Empty && CyberContainmentPolicy.Targets.Contains(c.TargetKind) && CyberContainmentPolicy.Effects.Contains(c.Effect) && CyberAccess.Reason(c.Rationale, true),
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                if (CyberTextPolicy.Refusal(command.Rationale) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberIncidents.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion || await db.CyberContainments.AnyAsync(x => x.Id == command.Id, ct)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (head.State == CyberIncidentPolicy.Reported) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (!await CyberAccess.Linkable(db, vessel, command.AssetId is { } asset ? [asset] : [], [], ct)) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                var current = await CyberAccess.Revisions(db, CyberIncidentPolicy.Kind, id).SingleAsync(r => r.Revision == head.Revision, ct);
                var proposal = new CyberContainment { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, IncidentId = id, AssetId = command.AssetId, TargetKind = command.TargetKind, Effect = command.Effect,
                    Rationale = command.Rationale, ProposedBy = actor.Id, ProposedAt = now };
                db.CyberContainments.Add(proposal);
                head.Revision = checked(head.Revision + 1); head.State = CyberIncidentPolicy.Coordination; head.SavedAt = now;
                db.CyberRevisions.Add(CyberAccess.Revision(CyberIncidentPolicy.Kind, id, vessel, head.Revision, head.State, CyberIncidentPolicy.Propose, CyberAccess.Content<CyberIncidentContent>(current), CyberAccess.Pins(current), null, actor, now));
                await db.SaveChangesAsync(ct);
                return new(null, proposal.Id, proposal.Revision, proposal.Version);
            });

    private static Task<IResult> Review(Guid vessel, Guid id, Guid proposal, HttpContext h, PoseidonDbContext db) =>
        Command<CyberStateCommand>(h, db, WriteAction, "CyberContainmentReview", vessel, a => Decides(h, a), new { id, proposal }, c => CyberContainmentPolicy.Decisions.Contains(c.Action) && CyberAccess.Reason(c.Reason, true),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var row = await db.CyberContainments.SingleOrDefaultAsync(x => x.VesselId == vessel && x.IncidentId == id && x.Id == proposal, ct);
                if (row == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (row.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (row.State != CyberContainmentPolicy.Submitted) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (row.ProposedBy == actor.Id) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                if (CyberContainmentPolicy.Next(row.State, command.Action) is not { } next) {
                    var itOt = row.AssetId == null ? null : await db.CyberAssets.Where(a => a.Id == row.AssetId).Select(a => a.ItOt).SingleAsync(ct);
                    return new(await Fail(h, WriteAction, 409, CyberContainmentPolicy.AuthorizationRefusal(row.TargetKind, itOt)));
                }
                row.State = next; row.DecidedBy = actor.Id; row.DecidedAt = Now(h); row.DecisionReason = command.Reason; row.Revision = checked(row.Revision + 1);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });
}
