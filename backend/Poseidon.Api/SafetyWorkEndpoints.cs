using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Owner: SAFETY_EVENT | SAFETY_ACTION | RISK_ASSESSMENT | CHANGE | DEFECT. Id opens the owning record on VesselId (an action opens its event).
// VesselId is the vessel of this read, except for a change that is led by another vessel and also affects this one.
// Mine = the next step is open to the current person under the owning module's own rules. No person identity is returned.
public sealed record SafetyWorkRow(string Owner, Guid Key, Guid Id, Guid VesselId, string? Reference, string? Title, string State, string? Severity, DateOnly? DueDate, bool Overdue,
    string NextAction, bool Mine, DateTimeOffset RecordedAt, string[]? OwnerRoles = null, string[]? VerifierRoles = null, string? Requirement = null, bool? HasEvidence = null)
{
    // The roles of the responsible person and of the verifier, never the person. HasEvidence null: this record keeps no files of its own.
    public string[] OwnerRoles { get; init; } = OwnerRoles ?? [];
    public string[] VerifierRoles { get; init; } = VerifierRoles ?? [];
}
public sealed record SafetyWorkSource(string Owner, string State, string? Reason);
public sealed record SafetyMasterDecision(Guid Id, string Decision, string AssessedState, DateOnly WindowFrom, DateOnly WindowTo, DateTimeOffset RecordedAt);
public sealed record SafetyWorkView(Guid VesselId, string VesselCode, string VesselName, DateTimeOffset AsOf, SafetyWorkSource[] Sources, SafetyWorkRow[] Items,
    string MasterDuty, SafetyMasterDecision[] MasterDecisions, string[] NotRecorded);

// 13.05 "Emniyet, Risk ve Acil Durum": one read behind safety-inbox, safety-workspace, safety-command, dpa-bridge and
// masters-command (61.03 Rev3 §36-38). The five screens differ only by which rows of this read they show.
// Read-only: decisions are taken on the owning screens. Nothing is scored, merged into a readiness value or counted as zero.
public static partial class SafetyWorkEndpoints
{
    private const string Read = "SafetyWorkRead", Available = "AVAILABLE", Unknown = "UNKNOWN", AccessRequired = "ACCESS_REQUIRED";
    // Rows read per source for one vessel, and for all vessels of the reader together. Above it the source is UNKNOWN, never a part of the truth.
    private const int Limit = 500, FleetLimit = 2000;
    private static int Bound(Guid[] vessels) => vessels.Length == 1 ? Limit : FleetLimit;
    // 61.03 command screen fields that no safety record holds. Position, operational impact, shore support and the DPA acknowledgement come from the emergency records.
    private static readonly string[] NotRecorded = ["VESSEL_IMO", "VOYAGE"];

    internal static bool CanRead(TrustedActor? a) => SafetyEventAccess.Any(a) || RiskAssessmentEndpoints.CanRead(a) || MocEndpoints.CanRead(a) || DefectEndpoints.CanRead(a);

    public static void MapSafetyWork(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse").RequireAuthorization("DirectoryRead");
        g.MapGet("/safety-work", (HttpContext h, PoseidonDbContext db) => Work(h, db)).WithName("SafetyWorkRead").Produces<SafetyWorkView>();
        g.MapGet("/safety-work/fleet", Fleet).WithName("SafetyWorkFleetRead").Produces<SafetyWorkFleetView>();
    }

    // Protected reports never reach a shared list, queue or count (61.03: confidential sources stay in their own screen).
    // Every read of this screen group starts here, so a confidential report changes no response, not even its size.
    // The rule has no exception for the reporter, an action owner or a holder of the identity permission.
    internal static IQueryable<SafetyEvent> SharedEvents(PoseidonDbContext db) =>
        db.SafetyEvents.AsNoTracking().Where(e => e.ReportingMode == SafetyEventPolicy.Named && e.State != SafetyEventPolicy.Draft && e.State != SafetyEventPolicy.Withdrawn);

    private static async Task<IResult> Work(HttpContext h, PoseidonDbContext db)
    {
        var (found, vessel, failure) = await TechnicalRecordCommands.ReadGate(h, db, Read, CanRead); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var now = TechnicalRecordCommands.Now(h); var today = DateOnly.FromDateTime(now.UtcDateTime);
        var head = await TechnicalRecordCommands.Vessels(db, a, vessel).Select(v => new { v.Code, v.Name }).SingleAsync(ct);
        var (rows, read) = await Collect(h, db, a, [vessel], today, ct); var sources = read.ToList();
        var departures = DepartureAuthorities.CanRead(a);
        sources.Add(new("DEPARTURE_DECISION", departures ? Available : AccessRequired, null));
        var decisions = departures ? await db.DepartureDecisions.AsNoTracking().Where(d => d.VesselId == vessel).OrderByDescending(d => d.Sequence).Take(20)
            .Select(d => new SafetyMasterDecision(d.Id, d.Decision, d.AssessedState, d.WindowFrom, d.WindowTo, d.RecordedAt)).ToArrayAsync(ct) : [];
        // A title typed in a profile is not a Master appointment: only the current exact appointment confirms the duty.
        var duty = DepartureAuthorities.Resolve(h.RequestServices.GetRequiredService<FederationSettings>(), a, vessel, now).Length > 0 ? "CONFIRMED" : "UNCONFIRMED";
        await TechnicalRecordCommands.Audit(h, Read, "Success", vessel);
        return Results.Json(new SafetyWorkView(vessel, head.Code, head.Name, now, [.. sources], Ordered(rows), duty, decisions, NotRecorded), TechnicalRecordCommands.Json);
    }

    // Deterministic order: overdue first, then the earliest due date, then the oldest record. No severity weighting.
    private static SafetyWorkRow[] Ordered(IEnumerable<SafetyWorkRow> rows) =>
        [.. rows.OrderByDescending(r => r.Overdue).ThenBy(r => r.DueDate ?? DateOnly.MaxValue).ThenBy(r => r.RecordedAt).ThenBy(r => r.Key)];

    // The open work of the given vessels, all of them in the reader's scope. Every source keeps the read right of its own module.
    private static async Task<(List<SafetyWorkRow> Rows, SafetyWorkSource[] Sources)> Collect(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid[] vessels, DateOnly today, CancellationToken ct)
    {
        var human = CertificateRenewalEndpoints.Human(h, a);
        var rows = new List<SafetyWorkRow>(); var sources = new List<SafetyWorkSource>();
        async Task Add(string owner, bool permitted, Func<Task<SafetyWorkRow[]?>> load, string? scope = null)
        {
            if (!permitted) { sources.Add(new(owner, AccessRequired, null)); return; }
            SafetyWorkRow[]? result;
            try { result = await load(); } catch (Exception ex) when (ex is InvalidDataException or JsonException) { result = null; }
            sources.Add(result == null ? new(owner, Unknown, "PROJECTION_UNAVAILABLE") : new(owner, Available, scope));
            if (result != null) rows.AddRange(result);
        }
        await Add("SAFETY_EVENT", SafetyEventAccess.Any(a), () => Events(db, a, vessels, human, ct), SafetyEventAccess.Reader(a) ? null : "OWN_RECORDS_ONLY");
        await Add("SAFETY_ACTION", SafetyEventAccess.Reader(a), () => Actions(h, db, a, vessels, human, today, ct));
        await Add("RISK_ASSESSMENT", RiskAssessmentEndpoints.CanRead(a), () => Risks(db, a, vessels, RiskAssessmentEndpoints.CanApprove(h, a), ct));
        await Add("CHANGE", MocEndpoints.CanRead(a), () => Changes(db, a, vessels, human, MocEndpoints.Impact(h), ct));
        await Add("DEFECT", DefectEndpoints.CanRead(a), () => Defects(db, vessels, ct));
        return (rows, [.. sources]);
    }

    // Events with at least one scanned file.
    private static async Task<HashSet<Guid>> Files(PoseidonDbContext db, Guid[] vessels, Guid[] events, CancellationToken ct) =>
        [.. await db.SafetyEventFiles.AsNoTracking().Where(f => vessels.Contains(f.VesselId) && events.Contains(f.EventId) && f.State == "CleanTransport").Select(f => f.EventId).Distinct().ToArrayAsync(ct)];

    private static async Task<SafetyWorkRow[]?> Events(PoseidonDbContext db, TrustedActor a, Guid[] vessels, bool human, CancellationToken ct)
    {
        var reader = SafetyEventAccess.Reader(a);
        var events = await db.SafetyEvents.AsNoTracking().Where(e => vessels.Contains(e.VesselId) && e.ReportingMode == SafetyEventPolicy.Named && e.State != SafetyEventPolicy.Closed &&
                e.State != SafetyEventPolicy.Withdrawn && (e.ReportedBy == a.Id || reader && e.State != SafetyEventPolicy.Draft))
            .OrderBy(e => e.SavedAt).ThenBy(e => e.Id).Take(Bound(vessels) + 1).ToArrayAsync(ct);
        if (events.Length > Bound(vessels)) return null;
        var ids = events.Select(e => e.Id).ToArray();
        var investigations = reader ? (await db.SafetyInvestigations.AsNoTracking().Where(v => vessels.Contains(v.VesselId) && ids.Contains(v.EventId)).ToArrayAsync(ct)).ToDictionary(v => v.EventId) : [];
        var files = await Files(db, vessels, ids, ct);
        return events.Select(e =>
        {
            var own = e.ReportedBy == a.Id; var v = investigations.GetValueOrDefault(e.Id);
            var (next, mine) = e.State switch
            {
                SafetyEventPolicy.Draft or SafetyEventPolicy.Returned => ("COMPLETE_REPORT", own && SafetyEventAccess.Reporter(a)),
                SafetyEventPolicy.Submitted => ("TRIAGE", SafetyEventAccess.Triager(a) && human && !own),
                SafetyEventPolicy.Triaged when e.InvestigationRequired == "NO" => ("CLOSE_EVENT", SafetyEventAccess.Reviewer(a) && human && !own),
                SafetyEventPolicy.Triaged when e.InvestigationRequired == "UNKNOWN" => ("TRIAGE", SafetyEventAccess.Triager(a) && human && !own),
                SafetyEventPolicy.ActionTracking => ("TRACK_ACTIONS", false),
                _ when v?.State == "SUBMITTED" => ("REVIEW_INVESTIGATION", SafetyEventAccess.Reviewer(a) && human &&
                    SafetyEventPolicy.ReviewInvestigation(v.State, "APPROVE", a.Id, SafetyEventCommands.Ids(v.AuthorsJson), v.SubmittedBy, own).Ok),
                _ => ("INVESTIGATE", SafetyEventAccess.Investigator(a) && human && !own)
            };
            return new SafetyWorkRow("SAFETY_EVENT", e.Id, e.Id, e.VesselId, e.EventNo, SafetyEventReader.Fields(e.ContentJson).Summary, e.State, reader ? e.Severity : null, null, false, next, mine, e.SavedAt,
                Requirement: v?.State == "APPROVED" ? SafetyEventReader.Investigation(v.ContentJson).RequirementReference : null, HasEvidence: reader ? files.Contains(e.Id) : null);
        }).ToArray();
    }

    private static async Task<SafetyWorkRow[]?> Actions(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid[] vessels, bool human, DateOnly today, CancellationToken ct)
    {
        var tracked = SharedEvents(db).Where(e => vessels.Contains(e.VesselId) && e.State == SafetyEventPolicy.ActionTracking);
        var actions = await db.SafetyActions.AsNoTracking().Where(x => vessels.Contains(x.VesselId) && tracked.Any(e => e.Id == x.EventId)).OrderBy(x => x.DueDate).ThenBy(x => x.Id).Take(Bound(vessels) + 1).ToArrayAsync(ct);
        if (actions.Length > Bound(vessels)) return null;
        var numbers = await tracked.Select(e => new { e.Id, e.EventNo }).ToDictionaryAsync(e => e.Id, e => e.EventNo, ct);
        var events = actions.Select(x => x.EventId).Distinct().ToArray(); var files = await Files(db, vessels, events, ct);
        var requirements = (await db.SafetyInvestigations.AsNoTracking().Where(v => vessels.Contains(v.VesselId) && v.State == "APPROVED" && events.Contains(v.EventId)).Select(v => new { v.EventId, v.ContentJson }).ToArrayAsync(ct))
            .ToDictionary(v => v.EventId, v => SafetyEventReader.Investigation(v.ContentJson).RequirementReference);
        var followed = actions.Where(x => x.FollowUpOf != null).Select(x => x.FollowUpOf!.Value).ToHashSet(); var permissions = a.Permissions.ToHashSet(StringComparer.Ordinal);
        return actions.Where(x => x.Effectiveness != "EFFECTIVE" && !(x.Effectiveness == "NOT_EFFECTIVE" && followed.Contains(x.Id))).Select(x =>
        {
            var view = SafetyEventReader.View(x);
            var (next, mine) = x.State switch
            {
                "OPEN" => ("COMPLETE_ACTION", SafetyEventPolicy.Step(view, "COMPLETE", null, a.Id, permissions).Ok),
                "COMPLETED" => ("VERIFY_ACTION", human && SafetyEventPolicy.Step(view, "VERIFY", "VERIFIED", a.Id, permissions).Ok),
                _ when x.Effectiveness == "NOT_EFFECTIVE" => ("ADD_FOLLOW_UP", human && SafetyEventAccess.ActionWriter(a)),
                _ => ("REVIEW_EFFECTIVENESS", human && SafetyEventPolicy.Step(view, "EFFECTIVENESS", "EFFECTIVE", a.Id, permissions).Ok)
            };
            return new SafetyWorkRow("SAFETY_ACTION", x.Id, x.EventId, x.VesselId, numbers.GetValueOrDefault(x.EventId), x.Title, x.State, null, x.DueDate, x.State == "OPEN" && x.DueDate < today, next, mine, x.CreatedAt,
                WorkOrderExecutionEndpoints.Roles(h, a.TenantId, x.OwnerId), x.VerifiedBy is { } verifier ? WorkOrderExecutionEndpoints.Roles(h, a.TenantId, verifier) : [], requirements.GetValueOrDefault(x.EventId), files.Contains(x.EventId));
        }).ToArray();
    }

    private static async Task<SafetyWorkRow[]?> Risks(PoseidonDbContext db, TrustedActor a, Guid[] vessels, bool approve, CancellationToken ct)
    {
        var risks = await db.RiskAssessments.AsNoTracking().Where(r => vessels.Contains(r.VesselId)).OrderBy(r => r.SavedAt).ThenBy(r => r.Id).Take(Bound(vessels) + 1).ToArrayAsync(ct);
        if (risks.Length > Bound(vessels)) return null;
        var ids = risks.Where(r => r.State == RiskPolicy.Approved).Select(r => r.Id).ToArray();
        var acks = (await db.RiskAssessmentAcknowledgements.AsNoTracking().Where(k => vessels.Contains(k.VesselId) && ids.Contains(k.AssessmentId))
            .Select(k => new { k.AssessmentId, k.Revision, k.ActorId, k.Choice }).ToArrayAsync(ct)).ToLookup(k => (k.AssessmentId, k.Revision));
        var everAuthors = await RiskAssessmentEndpoints.Authors(db, risks.Where(r => r.State == RiskPolicy.InReview).Select(r => r.Id).ToArray(), ct);
        var rows = new List<SafetyWorkRow>();
        foreach (var r in risks)
        {
            var content = JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("risk_content_unavailable");
            var authors = RiskCommands.AuthorIds(r.AuthorsJson); string next, state = r.State; bool mine;
            if (r.State == RiskPolicy.Approved)
            {
                var current = acks[(r.Id, r.ApprovedRevision ?? 0)].Select(k => (k.ActorId, k.Choice)).ToArray();
                var acknowledged = RiskPolicy.AcknowledgementState(r.State, content, current);
                if (acknowledged == "COMPLETE" || content.Participants.Length == 0) continue;
                next = acknowledged == "DISPUTED" ? "RESOLVE_DISPUTE" : "ACKNOWLEDGE_RISK";
                mine = acknowledged == "DISPUTED" ? RiskAssessmentEndpoints.CanWrite(a, r.VesselId) && authors.Contains(a.Id)
                    : RiskAssessmentEndpoints.CanAcknowledge(a) && content.Participants.Any(p => p.ActorId == a.Id) && current.All(k => k.ActorId != a.Id);
            }
            else if (r.State == RiskPolicy.InReview) { next = "REVIEW_RISK"; mine = approve && !authors.Contains(a.Id) && !everAuthors[r.Id].Contains(a.Id) && r.SubmittedBy != a.Id; }
            else { next = "PREPARE_RISK"; mine = RiskAssessmentEndpoints.CanWrite(a, r.VesselId) && (authors.Contains(a.Id) || r.CreatedBy == a.Id); }
            rows.Add(new("RISK_ASSESSMENT", r.Id, r.Id, r.VesselId, r.AssessmentNo, content.Title, state, null, null, false, next, mine, r.SavedAt));
        }
        return [.. rows];
    }

    private static async Task<SafetyWorkRow[]?> Changes(PoseidonDbContext db, TrustedActor a, Guid[] vessels, bool human, IMocImpactSource source, CancellationToken ct)
    {
        // The same rule as the change list: every change that affects one of these vessels and whose lead vessel the reader may open.
        var scope = a.Scope(db.Vessels.AsNoTracking()); string[] open = [.. MocPolicy.States.Except([MocPolicy.Rejected, MocPolicy.Cancelled, MocPolicy.Closed, MocPolicy.RolledBack])];
        var changes = await db.MocRecords.AsNoTracking().Where(r => db.MocVessels.Any(v => v.MocId == r.Id && vessels.Contains(v.VesselId)) && scope.Any(v => v.Id == r.VesselId) &&
                open.Contains(r.State))
            .OrderBy(r => r.SavedAt).ThenBy(r => r.Id).Take(Bound(vessels) + 1).ToArrayAsync(ct);
        if (changes.Length > Bound(vessels)) return null;
        var ids = changes.Select(r => r.Id).ToArray();
        // Nobody can act on a change whose affected vessels they do not all see, so it is never their own step.
        var partial = (await db.MocVessels.AsNoTracking().Where(v => ids.Contains(v.MocId) && !scope.Any(s => s.Id == v.VesselId)).Select(v => v.MocId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var decisions = (await db.MocDecisions.AsNoTracking().Where(d => ids.Contains(d.MocId) && d.ReviewType != "APPROVAL").ToArrayAsync(ct))
            .ToLookup(d => (d.MocId, d.SubmittedRevision), d => new MocReview(d.ReviewType, d.Decision, d.ActorId, d.ContentHash));
        var contents = changes.ToDictionary(r => r.Id, r => MocEndpoints.Content(r.ContentJson)); var links = contents.Values.Select(x => x.RiskAssessmentId).OfType<Guid>().ToArray();
        var approved = (await db.RiskAssessments.AsNoTracking().Where(x => links.Contains(x.Id) && x.State == RiskPolicy.Approved).Select(x => new { x.VesselId, x.Id }).ToArrayAsync(ct)).Select(x => (x.VesselId, x.Id)).ToHashSet();
        var method = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.MocImpact, ct) != null;
        var implementers = (await db.MocSteps.AsNoTracking().Where(s => ids.Contains(s.MocId) && MocPolicy.ImplementActions.Contains(s.Action)).Select(s => new { s.MocId, s.ActorId }).Distinct().ToArrayAsync(ct)).ToLookup(s => s.MocId, s => s.ActorId);
        var rows = new List<SafetyWorkRow>();
        foreach (var r in changes)
        {
            var authors = RiskCommands.AuthorIds(r.AuthorsJson); var content = contents[r.Id]; var impact = await source.StateAsync(db, r, ct);
            MocReview[] reviews = [.. decisions[(r.Id, r.SubmittedRevision ?? 0)]]; var independent = human && !authors.Contains(a.Id) && r.SubmittedBy != a.Id && reviews.All(x => x.ActorId != a.Id);
            var next = MocPolicy.NextStep(r.State, MocPolicy.SubmitMissing(content, content.RiskAssessmentId is { } risk && approved.Contains((r.VesselId, risk)), impact), MocPolicy.PendingReviews(reviews).Length > 0, impact, method);
            var uninvolved = human && !authors.Contains(a.Id) && r.SubmittedBy != a.Id && !implementers[r.Id].Contains(a.Id);
            var mine = !partial.Contains(r.Id) && next switch
            {
                "PREPARE_CHANGE" => MocEndpoints.CanWrite(a, r.VesselId) && (authors.Contains(a.Id) || r.CreatedBy == a.Id),
                "REVIEW_CHANGE" => independent && MocEndpoints.CanReview(a),
                "APPROVE_CHANGE" => independent && MocEndpoints.CanApprove(a),
                "IMPLEMENT_CHANGE" => human && MocEndpoints.CanImplement(a, r.VesselId),
                "VERIFY_CHANGE" => uninvolved && MocEndpoints.CanVerify(a),
                "CLOSE_CHANGE" or "DECIDE_ROLLBACK" => uninvolved && MocEndpoints.CanApprove(a),
                _ => false
            };
            rows.Add(new("CHANGE", r.Id, r.Id, r.VesselId, r.MocNo, content.Title, r.State, null, null, false, next, mine, r.SavedAt));
        }
        return [.. rows];
    }

    // A defect has no assigned person in this product, so it is never placed in a personal inbox.
    private static async Task<SafetyWorkRow[]?> Defects(PoseidonDbContext db, Guid[] vessels, CancellationToken ct)
    {
        // Released as TechnicalScreenEndpoints.Released says it for one vessel: the closing decision covers the current declaration revision.
        var released = db.Defects.AsNoTracking().Where(d => vessels.Contains(d.VesselId) && db.DefectLifecycles.Any(l => l.VesselId == d.VesselId && l.DefectId == d.Id && l.Stage == DefectLifecyclePolicy.Closed) &&
            db.DefectLifecycleRecords.Any(r => r.VesselId == d.VesselId && r.DefectId == d.Id && r.Kind == "CLOSE" && r.DefectRevision == d.Revision)).Select(d => d.Id);
        var defects = await db.Defects.AsNoTracking().Kept(db).Where(d => vessels.Contains(d.VesselId) && !released.Contains(d.Id)).OrderBy(d => d.SavedAt).ThenBy(d => d.Id).Take(Bound(vessels) + 1)
            .Select(d => new { d.Id, d.VesselId, d.FieldsJson, d.SavedAt }).ToArrayAsync(ct);
        if (defects.Length > Bound(vessels)) return null;
        var ids = defects.Select(d => d.Id).ToArray();
        var stages = (await db.DefectLifecycles.AsNoTracking().Where(l => vessels.Contains(l.VesselId) && ids.Contains(l.DefectId)).Select(l => new { l.DefectId, l.Stage, l.AssessedCriticality }).ToArrayAsync(ct))
            .ToDictionary(l => l.DefectId);
        return defects.Select(d =>
        {
            var f = DefectPolicy.ReadFields(d.FieldsJson); string? Value(string key) => f.TryGetValue(key, out var x) && x.State == "Known" ? x.Value : null;
            var stage = stages.GetValueOrDefault(d.Id);
            return new SafetyWorkRow("DEFECT", d.Id, d.Id, d.VesselId, Value("defect_no"), Value("failure_consequence"), stage?.Stage ?? DefectLifecyclePolicy.Detect, stage?.AssessedCriticality, null, false,
                "CONTINUE_DEFECT", false, d.SavedAt);
        }).ToArray();
    }
}
