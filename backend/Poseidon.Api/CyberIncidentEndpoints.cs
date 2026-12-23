using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// 13.05 screen cyber-incident, 63.06 CYP-010..012. A case coordinates people; it changes no system. The safety event keeps its own
// narrative, actions and closure, and a confidential safety report can neither be linked nor seen from here.
public static partial class CyberIncidentEndpoints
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
            .WithName("CyberContainmentReview").Accepts<CyberContainmentReviewCommand>("application/json").Produces<CrewCommandOutcome>().Produces(422);
        g.MapPost("/{id:guid}/containment/{proposal:guid}/ot-authorization", (Guid vessel, Guid id, Guid proposal, HttpContext h, PoseidonDbContext db) => AuthorizeOt(vessel, id, proposal, h, db))
            .WithName("CyberOtAuthorize").Accepts<CyberOtAuthorizationCommand>("application/json").Produces<CrewCommandOutcome>().Produces(422);
        g.MapPost("/{id:guid}/containment/{proposal:guid}/effect", (Guid vessel, Guid id, Guid proposal, HttpContext h, PoseidonDbContext db) => Effect(vessel, id, proposal, h, db))
            .WithName("CyberContainmentEffect").Accepts<CyberContainmentEffectCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/step", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Step(vessel, id, h, db))
            .WithName("CyberIncidentStep").Accepts<CyberIncidentStepCommand>("application/json").Produces<CrewCommandOutcome>().Produces(422);
    }

    private static bool Writes(TrustedActor? a, Guid vessel) => CyberAccess.ReadsIncidents(a) && a!.HasWriteAttribution && a.Permissions.Contains(CyberIncidentPolicy.WritePermission) && a.CanEditVessel(vessel);
    // A decision, a submission and a proposal are steps of one person: exactly one Human membership. An AI or Service account with the same permissions may only write drafts.
    private static bool Decides(HttpContext h, TrustedActor? a) => CyberAccess.ReadsIncidents(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(CyberIncidentPolicy.DecidePermission);
    private static bool Prepares(HttpContext h, TrustedActor? a, Guid vessel) => Writes(a, vessel) && CertificateRenewalEndpoints.Human(h, a!);
    // The responsible person on board: a right of its own, and editing rights for this vessel.
    private static bool AuthorizesOt(HttpContext h, TrustedActor? a, Guid vessel) => CyberAccess.ReadsIncidents(a) && a!.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a) && a.Permissions.Contains(CyberContainmentPolicy.OtPermission) && a.CanEditVessel(vessel);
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
    private static async Task<Dictionary<Guid, CompanyRuleRefDto?>> Rules(PoseidonDbContext db, IEnumerable<Guid?> used, CancellationToken ct)
    {
        var ids = used.OfType<Guid>().Distinct().ToArray();
        return ids.Length == 0 ? [] : (await db.CompanyRules.AsNoTracking().Where(r => ids.Contains(r.Id)).ToArrayAsync(ct)).ToDictionary(r => r.Id, CompanyRuleEndpoints.Ref);
    }
    private static CompanyRuleRefDto? Used(Dictionary<Guid, CompanyRuleRefDto?> rules, Guid? id) => id is { } x ? rules.GetValueOrDefault(x) : null;

    // Everything a step of the case depends on. The screen and the command read it the same way, the command inside its transaction.
    private sealed record CaseState(CyberRevision Current, CyberIncidentPolicy.Facts Facts, CompanyRule? Scale, CompanyRule? Method, CompanyRule? Closure, bool Prepared, CyberEvidencePin[] Pins, bool EvidenceHidden, bool EvidenceChanged, HashSet<Guid> AlwaysIt);
    private static async Task<CaseState> Sources(PoseidonDbContext db, TrustedActor a, Guid vessel, CyberIncident x, CancellationToken ct)
    {
        var steps = await CyberAccess.Revisions(db, CyberIncidentPolicy.Kind, x.Id).OrderBy(r => r.Revision).Select(r => new CyberIncidentPolicy.Step(r.Revision, r.Action, r.RuleId, r.SavedAt)).ToArrayAsync(ct);
        var proposals = await db.CyberContainments.AsNoTracking().Where(p => p.IncidentId == x.Id).Select(p => new CyberIncidentPolicy.Proposal(p.State, p.CaseRevision, p.AssetId, p.Effect)).ToArrayAsync(ct);
        var current = await CyberAccess.Revisions(db, CyberIncidentPolicy.Kind, x.Id).SingleAsync(r => r.Revision == x.Revision, ct); var pins = CyberAccess.Pins(current);
        // Whether linked evidence is still the same does not depend on the reader; whether this person may judge it does.
        var ids = pins.Select(p => p.Id).ToArray(); var held = await CyberAccess.Held(db, vessel, ids, ct); var visible = await CyberAccess.Visible(db, a, vessel, ids, ct);
        // The systems of the case and of its measures. A case without a system says nothing about the kind of system, so it counts like one that is not IT.
        var assets = CyberAccess.Content<CyberIncidentContent>(current).AssetIds.Concat(proposals.Where(p => p.State == CyberContainmentPolicy.Verified).Select(p => p.AssetId).OfType<Guid>()).Distinct().ToArray();
        var it = await CyberAccess.AlwaysIt(db, vessel, [.. assets.Concat(proposals.Select(p => p.AssetId).OfType<Guid>()).Distinct()], steps[0].At, ct);
        return new(current, new(x.State, x.Severity, x.SeverityRuleId, x.SafetyImpact, steps, proposals, assets.Length == 0 ? [new(null, true)] : [.. assets.Select(id => new CyberIncidentPolicy.Subject(id, !it.Contains(id)))]), await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberSeverity, ct), await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberResponse, ct),
            await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberClosure, ct), (await CyberAccess.Prepared(db, CyberIncidentPolicy.Kind, [x.Id], a.Id, ct)).Count > 0,
            pins, pins.Any(p => !visible.ContainsKey(p.Id)), pins.Any(p => !held.TryGetValue(p.Id, out var revision) || revision != p.Revision), it);
    }
    private static CompanyRule? Rule(CaseState s, string action) => CyberIncidentPolicy.RuleKind(action) switch { CompanyRulePolicy.CyberResponse => s.Method, CompanyRulePolicy.CyberClosure => s.Closure, _ => null };
    private static string? Refusal(HttpContext h, TrustedActor a, CaseState s, string action)
    {
        if (CyberIncidentPolicy.Decisions.Contains(action) && s.Prepared) return "separation_of_duties";
        if (CyberIncidentPolicy.Refusal(action, s.Facts, new(s.Scale?.Id, s.Method?.Id, s.Closure?.Id, s.Closure == null ? null : CompanyRuleEndpoints.Content(s.Closure).ValidityMinutes), Now(h)) is { } refusal) return refusal;
        if (CyberIncidentPolicy.Approval(action) is { } approval && !CyberAccess.Mandated(h, a, Rule(s, action), approval)) return "cyber_mandate_required";
        // The record of the restoration links its evidence itself, so it is checked there.
        return CyberIncidentPolicy.RuleKind(action) == null || action == CyberIncidentPolicy.Restoration ? null : EvidenceRefusal(s, CyberIncidentPolicy.Decisions.Contains(action));
    }
    // A case is judged with evidence that is unchanged and that the deciding person can open.
    private static string? EvidenceRefusal(CaseState s, bool decides) => s.Pins.Length == 0 ? "required_evidence_missing" : s.EvidenceChanged ? "evidence_changed" : decides && s.EvidenceHidden ? "linked_resource_unavailable" : null;
    private static CyberStepDto[] Offered(HttpContext h, TrustedActor a, Guid vessel, CaseState s) => [.. (Prepares(h, a, vessel) ? CyberIncidentPolicy.Steps : []).Concat(Decides(h, a) ? CyberIncidentPolicy.Decisions : [])
        .Where(x => CyberIncidentPolicy.Next(s.Facts.State, x) != null).Select(x => new CyberStepDto(x, Refusal(h, a, s, x)))];

    private static CyberContainmentPolicy.Facts Facts(CyberContainment p, HashSet<Guid> it, long since) => new(p.State, p.EffectState, p.NeedsOt || CyberContainmentPolicy.NeedsOt(p.TargetKind, p.Effect, p.AssetId is { } asset && it.Contains(asset)), p.CaseRevision, since, p.ProposedBy, p.OtAuthorizedBy, p.OtRuleId, p.PerformedBy);
    private static string? Approval(string action) => action switch { CyberContainmentPolicy.Authorize => CompanyRulePolicy.ApproveContainment, CyberContainmentPolicy.AuthorizeOt => CompanyRulePolicy.AuthoriseOt, _ => null };
    private static string? Refusal(HttpContext h, TrustedActor a, CyberContainmentPolicy.Facts p, CompanyRule? method, string action, bool prepared) => CyberContainmentPolicy.Refusal(action, p, method?.Id, a.Id, prepared) ??
        (Approval(action) is { } approval && !CyberAccess.Mandated(h, a, method, approval) ? "cyber_mandate_required" : null);
    private static CyberStepDto[] Offered(HttpContext h, TrustedActor a, Guid vessel, CyberContainmentPolicy.Facts p, CompanyRule? method, bool prepared)
    {
        var actions = new List<string>();
        if (AuthorizesOt(h, a, vessel) && p is { NeedsOt: true, OtBy: null }) actions.Add(CyberContainmentPolicy.AuthorizeOt);
        if (Prepares(h, a, vessel)) actions.Add(CyberContainmentPolicy.CarryOut);
        if (Decides(h, a)) actions.AddRange(CyberContainmentPolicy.Decisions);
        return [.. actions.Where(x => CyberContainmentPolicy.Next(p.State, x) != null).Select(x => new CyberStepDto(x, Refusal(h, a, p, method, x, prepared)))];
    }

    private static CyberIncidentDto Dto(CyberIncident x, CyberRevision r, DataTrustItemDto[]? readable, Dictionary<Guid, CyberSafetyEventLink>? links, bool prepared, Dictionary<Guid, CompanyRuleRefDto?> rules)
    {
        var pins = CyberAccess.Pins(r); var evidence = CyberAccess.Evidence(pins, readable);
        return new(x.Id, x.CaseNo, x.State, x.Severity, x.SafetyImpact, x.PrivacyImpact, x.Revision, x.Version, Shown(CyberAccess.Content<CyberIncidentContent>(r), evidence), prepared, Link(x, links), evidence, readable == null || pins.Length > evidence.Length, x.SavedAt, Used(rules, x.SeverityRuleId));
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
        var rules = await Rules(db, shown.Select(x => x.SeverityRuleId), ct);
        async Task<CompanyRuleRefDto?> Approved(string kind) => CompanyRuleEndpoints.Ref(await CompanyRuleEndpoints.Current(db, kind, ct));
        var scale = await Approved(CompanyRulePolicy.CyberSeverity); var method = await Approved(CompanyRulePolicy.CyberResponse); var closure = await Approved(CompanyRulePolicy.CyberClosure);
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CyberIncidentList(vessel, shown.Select(x => Dto(x, current[x.Id], readable, links, prepared.Contains(x.Id), rules)).ToArray(), rows.Length > shown.Length, assets, readable == null ? "WITHHELD" : "AVAILABLE",
            CyberAccess.Options(readable), links == null ? "WITHHELD" : "AVAILABLE", events, Writes(actor, vessel), Decides(h, actor), scale, method, closure));
    }

    private static async Task<IResult> Detail(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, CyberAccess.ReadsIncidents(actor)) is { } denied) return denied;
        var head = await db.CyberIncidents.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (head == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var history = await CyberAccess.Revisions(db, CyberIncidentPolicy.Kind, id).Where(r => r.Revision <= head.Revision).OrderByDescending(r => r.Revision).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var proposals = await db.CyberContainments.AsNoTracking().Where(x => x.IncidentId == id).OrderByDescending(x => x.ProposedAt).ThenBy(x => x.Id).Take(CyberAccess.Limit).ToArrayAsync(ct);
        var readable = await CyberAccess.Evidence(h, db, actor!, vessel); var links = await Links(db, actor!, vessel, [head], ct); var prepared = await CyberAccess.Prepared(db, CyberIncidentPolicy.Kind, [id], actor!.Id, ct);
        var state = await Sources(db, actor, vessel, head, ct); var now = Now(h);
        var rules = await Rules(db, [head.SeverityRuleId, .. history.Select(r => r.RuleId), .. proposals.Select(p => p.RuleId), .. proposals.Select(p => p.OtRuleId)], ct);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new CyberIncidentView(Dto(head, history[0], readable, links, prepared.Contains(id), rules),
            proposals.Select(x => { var facts = Facts(x, state.AlwaysIt, state.Facts.Since);
                return new CyberContainmentDto(x.Id, x.AssetId, x.TargetKind, x.Effect, x.Rationale, x.State, CyberContainmentPolicy.NotSent, x.EffectState, facts.NeedsOt, x.ProposedBy == actor.Id, x.ProposedAt, x.DecisionReason, x.DecidedAt, x.Version,
                    Offered(h, actor, vessel, facts, state.Method, state.Prepared), !(x.CaseRevision >= state.Facts.Since), Used(rules, x.RuleId), CyberAccess.Answers(x.AnswersJson), x.ValidUntil, x.State == CyberContainmentPolicy.Authorized && x.ValidUntil < now,
                    x.OtAuthorizedAt, x.OtReason, Used(rules, x.OtRuleId), CyberAccess.Answers(x.OtAnswersJson), x.PerformedAt, x.EffectNote, x.EndedAt, x.EndReason); }).ToArray(),
            history.Take(CyberAccess.Limit).Select(r => new CyberIncidentRevisionDto(r.Revision, r.State, r.Action, r.Reason, r.ActorId, r.ActorId == actor.Id, r.SavedAt,
                Shown(CyberAccess.Content<CyberIncidentContent>(r), CyberAccess.Evidence(CyberAccess.Pins(r), readable)), Used(rules, r.RuleId), CyberAccess.Answers(r.AnswersJson),
                r.DetailJson == null ? null : JsonSerializer.Deserialize<CyberCaseDetail>(r.DetailJson, Json))).ToArray(),
            history.Length > CyberAccess.Limit, Writes(actor, vessel), Decides(h, actor), Offered(h, actor, vessel, state)));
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
                // A closed case keeps its closure; new facts need a reopening first.
                if (head?.State == CyberIncidentPolicy.Closed) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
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
                head.State = CyberIncidentPolicy.Reported; head.SafetyImpact = CyberControlPolicy.Unknown; head.PrivacyImpact = CyberIncidentPolicy.Unknown;
                head.Severity = CyberIncidentPolicy.Unassessed; head.SeverityRuleId = null; head.SeverityRuleRevision = null; head.SafetyEventId ??= command.SafetyEventId; head.SavedAt = now;
                db.CyberRevisions.Add(CyberAccess.Revision(CyberIncidentPolicy.Kind, head.Id, vessel, head.Revision, head.State, action, c, pins, command.Reason, actor, now));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });

    // One new revision of the case with the rule and the answers of the step. The content itself does not change.
    private static void Advance(PoseidonDbContext db, TrustedActor a, CyberIncident head, CaseState s, string action, string? reason, CompanyRule? rule, RuleAnswer[]? answers, string? cause, DateTimeOffset now)
    {
        head.Revision = checked(head.Revision + 1); head.State = CyberIncidentPolicy.Next(head.State, action)!; head.SavedAt = now;
        var row = CyberAccess.Revision(CyberIncidentPolicy.Kind, head.Id, head.VesselId, head.Revision, head.State, action, CyberAccess.Content<CyberIncidentContent>(s.Current) with { EvidenceIds = [.. s.Pins.Select(p => p.Id)] }, s.Pins, reason, a, now);
        row.RuleId = rule?.Id; row.RuleRevision = rule?.Revision; row.AnswersJson = answers == null ? null : CyberAccess.Answers(answers);
        row.DetailJson = JsonSerializer.Serialize(new CyberCaseDetail(head.Severity, head.SafetyImpact, head.PrivacyImpact, cause), Json);
        db.CyberRevisions.Add(row);
    }

    private static Task<IResult> Decide(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CyberIncidentDecisionCommand>(h, db, WriteAction, "CyberIncidentDecision", vessel, a => Decides(h, a), new { id },
            c => CyberIncidentPolicy.Decisions.Contains(c.Action) && CyberAccess.Reason(c.Reason, true) && c.RuleId != Guid.Empty && (c.Action == CyberIncidentPolicy.Triage
                ? CyberIncidentPolicy.Severities.Contains(c.Severity) && CyberControlPolicy.Impacts.Contains(c.SafetyImpact) && CyberIncidentPolicy.PrivacyImpacts.Contains(c.PrivacyImpact)
                : c.Severity == null && c.SafetyImpact == null && c.PrivacyImpact == null) &&
                (c.Action == CyberIncidentPolicy.NoContainment || c.Answers == null) && (c.Action == CyberIncidentPolicy.Reopen ? CyberIncidentPolicy.Causes.Contains(c.Cause) : c.Cause == null),
            async (actor, command) => {
                var ct = h.RequestAborted; var triage = command.Action == CyberIncidentPolicy.Triage;
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberIncidents.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                var state = await Sources(db, actor, vessel, head, ct);
                if (Refusal(h, actor, state, command.Action) is { } refusal) return new(await Fail(h, WriteAction, CyberAccess.Status(refusal), refusal));
                var rule = !triage ? Rule(state, command.Action) : command.Severity == CyberIncidentPolicy.Unassessed ? null : state.Scale;
                // A level without an approved scale would be an invented one.
                if (triage && command.Severity != CyberIncidentPolicy.Unassessed && rule == null) return new(await Fail(h, WriteAction, 409, "severity_policy_missing"));
                if (triage && command.SafetyImpact == CyberControlPolicy.NoneIdentified && EvidenceRefusal(state, true) is { } unproven) return new(await Fail(h, WriteAction, 409, unproven));
                if (rule?.Id != command.RuleId) return new(await Fail(h, WriteAction, 409, "rule_changed"));
                if (command.Action == CyberIncidentPolicy.NoContainment && CyberAccess.AnswersRefusal(CyberAccess.Items(rule!, CyberIncidentPolicy.Areas(command.Action)), command.Answers) is { } open) return new(await Fail(h, WriteAction, CyberAccess.Status(open), open));
                if (triage) { head.Severity = command.Severity!; head.SeverityRuleId = rule?.Id; head.SeverityRuleRevision = rule?.Revision; head.SafetyImpact = command.SafetyImpact!; head.PrivacyImpact = command.PrivacyImpact!; }
                Advance(db, actor, head, state, command.Action, command.Reason, rule, command.Answers, command.Cause, Now(h));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            }, maxBytes: 65536);

    private static Task<IResult> Step(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CyberIncidentStepCommand>(h, db, WriteAction, "CyberIncidentStep", vessel, a => Prepares(h, a, vessel), new { id },
            c => CyberIncidentPolicy.Steps.Contains(c.Action) && c.RuleId != Guid.Empty && c.Answers != null && CyberAccess.Reason(c.Reason, true) &&
                (c.Action == CyberIncidentPolicy.Close ? CyberIncidentPolicy.PrivacyDecisions.Contains(c.PrivacyImpact) : c.PrivacyImpact == null) &&
                (c.Action == CyberIncidentPolicy.Restoration ? CyberAccess.Ids(c.EvidenceIds) : c.EvidenceIds == null),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberIncidents.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                var state = await Sources(db, actor, vessel, head, ct);
                if (Refusal(h, actor, state, command.Action) is { } refusal) return new(await Fail(h, WriteAction, CyberAccess.Status(refusal), refusal));
                if (state.Closure!.Id != command.RuleId) return new(await Fail(h, WriteAction, 409, "rule_changed"));
                if (CyberAccess.AnswersRefusal(CyberAccess.Items(state.Closure, CyberIncidentPolicy.Areas(command.Action)), command.Answers) is { } open) return new(await Fail(h, WriteAction, CyberAccess.Status(open), open));
                if (command.EvidenceIds != null) {
                    // CYP-012: a restoration names its evidence. Adding it here keeps the measures; a correction of the case would start again.
                    if (await CyberAccess.Link(db, actor, vessel, command.EvidenceIds, state.Pins, ct) is not { } pins) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                    var held = await CyberAccess.Held(db, vessel, [.. pins.Select(p => p.Id)], ct);
                    state = state with { Pins = pins, EvidenceChanged = pins.Any(p => held.GetValueOrDefault(p.Id) != p.Revision) };
                    if (EvidenceRefusal(state, false) is { } unproven) return new(await Fail(h, WriteAction, 409, unproven));
                }
                // The person who asks for the closure does not take back what was confirmed; a new assessment can.
                if (command.PrivacyImpact != null && head.PrivacyImpact == CyberIncidentPolicy.PrivacyConfirmed && command.PrivacyImpact != head.PrivacyImpact) return new(await Fail(h, WriteAction, 409, "privacy_impact_confirmed"));
                if (command.PrivacyImpact != null) head.PrivacyImpact = command.PrivacyImpact;
                Advance(db, actor, head, state, command.Action, command.Reason, state.Closure, command.Answers, null, Now(h));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            }, maxBytes: 65536);

    private static Task<IResult> Propose(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CyberContainmentCommand>(h, db, WriteAction, "CyberContainmentPropose", vessel, a => Prepares(h, a, vessel), new { id },
            c => c.Id != Guid.Empty && c.AssetId != Guid.Empty && CyberContainmentPolicy.Targets.Contains(c.TargetKind) && CyberContainmentPolicy.Effects.Contains(c.Effect) && CyberAccess.Reason(c.Rationale, true),
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                if (CyberTextPolicy.Refusal(command.Rationale) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberIncidents.SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion || await db.CyberContainments.AnyAsync(x => x.Id == command.Id, ct)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CyberIncidentPolicy.Next(head.State, CyberIncidentPolicy.Propose) == null) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                var state = await Sources(db, actor, vessel, head, ct);
                // A system of the case stays available for its measures, also when it was retired meanwhile.
                if (!await CyberAccess.Linkable(db, vessel, command.AssetId is { } asset ? [asset] : [], CyberAccess.Content<CyberIncidentContent>(state.Current).AssetIds, ct)) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
                var it = command.AssetId is { } target && (await CyberAccess.AlwaysIt(db, vessel, [target], state.Facts.Steps[0].At, ct)).Contains(target);
                var proposal = new CyberContainment { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, IncidentId = id, AssetId = command.AssetId, TargetKind = command.TargetKind, Effect = command.Effect,
                    Rationale = command.Rationale, NeedsOt = CyberContainmentPolicy.NeedsOt(command.TargetKind, command.Effect, it), ProposedBy = actor.Id, ProposedAt = now, CaseRevision = checked(head.Revision + 1) };
                db.CyberContainments.Add(proposal);
                Advance(db, actor, head, state, CyberIncidentPolicy.Propose, null, null, null, null, now);
                await db.SaveChangesAsync(ct);
                return new(null, proposal.Id, proposal.Revision, proposal.Version);
            });

    // The proposal with everything its steps depend on, read in the transaction of the step.
    private sealed record ProposalState(CyberContainment Row, CyberContainmentPolicy.Facts Facts, CompanyRule? Method, bool Prepared);
    private static async Task<(ProposalState? State, IResult? Error)> Proposal(Guid vessel, Guid id, Guid proposal, uint version, HttpContext h, PoseidonDbContext db, TrustedActor a)
    {
        var ct = h.RequestAborted; var row = await db.CyberContainments.SingleOrDefaultAsync(x => x.VesselId == vessel && x.IncidentId == id && x.Id == proposal, ct);
        if (row == null) return (null, await Fail(h, WriteAction, 404, "resource_not_found"));
        if (row.Version != version) return (null, await Fail(h, WriteAction, 409, "version_conflict"));
        var state = await Sources(db, a, vessel, await db.CyberIncidents.AsNoTracking().SingleAsync(x => x.Id == id, ct), ct);
        return (new(row, Facts(row, state.AlwaysIt, state.Facts.Since), state.Method, state.Prepared), null);
    }
    // The method of today with all its questions of one part answered.
    private static string? MethodRefusal(CompanyRule method, Guid? rule, string area, RuleAnswer[]? answers) => method.Id != rule ? "rule_changed" : CyberAccess.AnswersRefusal(CyberAccess.Items(method, area), answers);

    private static Task<IResult> Review(Guid vessel, Guid id, Guid proposal, HttpContext h, PoseidonDbContext db) =>
        Command<CyberContainmentReviewCommand>(h, db, WriteAction, "CyberContainmentReview", vessel, a => Decides(h, a), new { id, proposal },
            c => CyberContainmentPolicy.Decisions.Contains(c.Action) && CyberAccess.Reason(c.Reason, true) && c.RuleId != Guid.Empty && (c.RuleId == null) == (c.Answers == null) && (c.Action == CyberContainmentPolicy.Authorize || c.RuleId == null),
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var (state, error) = await Proposal(vessel, id, proposal, command.ExpectedVersion, h, db, actor); if (state == null) return new(error!);
                if (Refusal(h, actor, state.Facts, state.Method, command.Action, state.Prepared) is { } refusal) return new(await Fail(h, WriteAction, CyberAccess.Status(refusal), refusal));
                var row = state.Row;
                if (command.Action == CyberContainmentPolicy.Authorize) {
                    var method = state.Method!;
                    if (MethodRefusal(method, command.RuleId, CompanyRulePolicy.Containment, command.Answers) is { } open) return new(await Fail(h, WriteAction, CyberAccess.Status(open), open));
                    row.RuleId = method.Id; row.RuleRevision = method.Revision; row.AnswersJson = CyberAccess.Answers(command.Answers!); row.ValidUntil = now.AddMinutes(CompanyRuleEndpoints.Content(method).ValidityMinutes!.Value);
                }
                if (row.State == CyberContainmentPolicy.Submitted) { row.DecidedBy = actor.Id; row.DecidedAt = now; row.DecisionReason = command.Reason; }
                else { row.EndedBy = actor.Id; row.EndedAt = now; row.EndReason = command.Reason; }
                row.State = CyberContainmentPolicy.Next(row.State, command.Action)!; row.Revision = checked(row.Revision + 1);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            }, maxBytes: 65536);

    // Recorded by the responsible person on board before a system that is not clearly IT is touched.
    private static Task<IResult> AuthorizeOt(Guid vessel, Guid id, Guid proposal, HttpContext h, PoseidonDbContext db) =>
        Command<CyberOtAuthorizationCommand>(h, db, WriteAction, "CyberOtAuthorize", vessel, a => AuthorizesOt(h, a, vessel), new { id, proposal }, c => c.RuleId != Guid.Empty && c.Answers != null && CyberAccess.Reason(c.Reason, true),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var (state, error) = await Proposal(vessel, id, proposal, command.ExpectedVersion, h, db, actor); if (state == null) return new(error!);
                if (Refusal(h, actor, state.Facts, state.Method, CyberContainmentPolicy.AuthorizeOt, state.Prepared) is { } refusal) return new(await Fail(h, WriteAction, CyberAccess.Status(refusal), refusal));
                var row = state.Row; var method = state.Method!;
                if (MethodRefusal(method, command.RuleId, CompanyRulePolicy.OtAuthorisation, command.Answers) is { } open) return new(await Fail(h, WriteAction, CyberAccess.Status(open), open));
                row.OtAuthorizedBy = actor.Id; row.OtAuthorizedAt = Now(h); row.OtReason = command.Reason; row.OtRuleId = method.Id; row.OtRuleRevision = method.Revision; row.OtAnswersJson = CyberAccess.Answers(command.Answers);
                row.Revision = checked(row.Revision + 1);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            }, maxBytes: 65536);

    // A person carried the measure out by hand and says what was seen. The time has to lie inside the authorisation.
    private static Task<IResult> Effect(Guid vessel, Guid id, Guid proposal, HttpContext h, PoseidonDbContext db) =>
        Command<CyberContainmentEffectCommand>(h, db, WriteAction, "CyberContainmentEffect", vessel, a => Prepares(h, a, vessel), new { id, proposal },
            c => VoyageAccess.Utc(c.PerformedAt) && CyberContainmentPolicy.Observations.Contains(c.EffectState) && CyberAccess.Reason(c.Note, true),
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                if (CyberTextPolicy.Refusal(command.Note) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var (state, error) = await Proposal(vessel, id, proposal, command.ExpectedVersion, h, db, actor); if (state == null) return new(error!);
                if (Refusal(h, actor, state.Facts, state.Method, CyberContainmentPolicy.CarryOut, state.Prepared) is { } refusal) return new(await Fail(h, WriteAction, CyberAccess.Status(refusal), refusal));
                var row = state.Row; var used = await CompanyRuleEndpoints.Pinned(db, row.RuleId, ct);
                if (!CyberContainmentPolicy.InTime(command.PerformedAt, row.DecidedAt!.Value, row.ValidUntil!.Value, used!.EndedAt, now)) return new(await Fail(h, WriteAction, 409, "containment_authorization_not_valid"));
                row.State = CyberContainmentPolicy.CarriedOut; row.PerformedBy = actor.Id; row.PerformedAt = command.PerformedAt; row.PerformedRecordedAt = now; row.EffectState = command.EffectState; row.EffectNote = command.Note;
                row.Revision = checked(row.Revision + 1);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });
}
