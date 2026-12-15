using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// 13.05 screen 131 arrival-readiness, 60.01 paragraph:238-245 and 279-281. The server reads the owning sources for one voyage revision
// and stores the open points together with the answers to the company checklist. The Master's arrival record is separate and names that
// assessment. HOLD and DENY are always possible; RELEASE needs the approved checklist, no failure, and a safeguard for every open point the
// company allows to accept. Departure decisions and their appointments are never read here.
public static partial class ArrivalAssessmentEndpoints
{
    private const string ReadAction = "ArrivalAssessmentRead", WriteAction = "ArrivalAssessmentCommand";
    private const int Voyages = 10, PerVoyage = 10;

    public static void MapArrivalAssessments(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/arrival-assessments", (HttpContext h, PoseidonDbContext db) => Fleet(h, db)).RequireAuthorization("DirectoryRead").WithName("ArrivalAssessmentFleetList").Produces<OperationFleetPage<ArrivalFleetRow>>();
        var g = app.MapGroup("/api/v1/vessels/{vessel:guid}").RequireAuthorization("DirectoryRead");
        g.MapGet("/arrival-assessments", (Guid vessel, HttpContext h, PoseidonDbContext db) => Overview(vessel, h, db)).WithName("ArrivalAssessmentOverview").Produces<ArrivalReadinessView>();
        g.MapPost("/voyages/{id:guid}/arrival-assessments", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Record(vessel, id, h, db))
            .WithName("ArrivalAssessmentRecord").Accepts<ArrivalAssessmentCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/arrival-assessments/{id:guid}/decisions", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Decide(vessel, id, h, db))
            .WithName("ArrivalDecisionRecord").Accepts<ArrivalDecisionCommand>("application/json").Produces<CrewCommandOutcome>().Produces(422);
    }

    // The assessment belongs to a voyage, so both records have to be readable.
    internal static bool Reads(TrustedActor? a) => VoyageAccess.Has(a, ArrivalAssessmentPolicy.ReadPermission) && VoyageEndpoints.Reads(a);
    // The stored items were read with the rights of the person who recorded them. Every reader needs the right to each source behind a
    // component to see its items; the vessel itself is already in the reader's scope.
    internal static HashSet<string> Readable(TrustedActor a)
    {
        var readable = new HashSet<string>(StringComparer.Ordinal);
        if (CrewEligibilityEvaluator.CanEvaluate(a)) readable.Add("crew");
        if (PmsCommandCenterEndpoints.CanRead(a) && WorkOrderEndpoints.CanRead(a) && DefectEndpoints.CanRead(a) && CriticalSpareEndpoints.CanRead(a)) readable.Add("technical");
        if (CertificateReader.Read(a) && DataTrustSignalSource.CanRead(a)) readable.Add("statutory");
        if (SafetyEventAccess.Reader(a)) readable.Add("safety");
        return readable;
    }
    private static bool Assesses(TrustedActor? a, Guid vessel) => Reads(a) && VoyageAccess.Writes(a, ArrivalAssessmentPolicy.ReadPermission, ArrivalAssessmentPolicy.AssessPermission, vessel);
    private static bool Decides(TrustedActor? a, Guid vessel) => Reads(a) && VoyageAccess.Writes(a, ArrivalAssessmentPolicy.ReadPermission, ArrivalAssessmentPolicy.DecidePermission, vessel);

    private static async Task<IResult> Overview(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        // UX-OPS-GRID: ?voyageId= opens one voyage of the list, also one that is older than the latest ten.
        if (await VoyageAccess.Denied(h, db, ReadAction, vessel, Reads(actor), "voyageId") is { } denied) return denied;
        if (!OperationVesselList.OptionalVessel(h.Request.Query, out var only, "voyageId")) return await Fail(h, ReadAction, 400, "invalid_query");
        // Voyages that can still arrive first, then the latest others, so a running voyage is never pushed off the list.
        var voyages = await db.Voyages.AsNoTracking().Where(v => v.VesselId == vessel && v.State != VoyagePolicy.Cancelled && (only == null || v.Id == only))
            .OrderByDescending(v => v.State == VoyagePolicy.Planned && v.ActualArrivalAt == null).ThenByDescending(v => v.SavedAt).ThenBy(v => v.Id).Take(Voyages + 1).ToArrayAsync(ct);
        if (only != null && voyages.Length == 0) return await Fail(h, ReadAction, 404, "resource_not_found");
        var rows = new List<ArrivalVoyageRow>(); var readable = Readable(actor!); var now = Now(h); var checklist = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Arrival, ct);
        var rules = (await db.CompanyRules.AsNoTracking().Where(r => r.Kind == CompanyRulePolicy.Arrival && r.ApprovedAt != null).ToArrayAsync(ct)).ToDictionary(r => r.Id);
        var grants = Decides(actor, vessel) ? ShipOpsLifecycleAuthority.Resolve(h, actor, vessel, ArrivalAssessmentPolicy.Scope) : [];
        foreach (var v in voyages.Take(Voyages))
        {
            var assessments = await db.ArrivalAssessments.AsNoTracking().Where(a => a.VoyageId == v.Id).OrderByDescending(a => a.Sequence).Take(PerVoyage).ToArrayAsync(ct);
            var decisions = await db.ArrivalDecisions.AsNoTracking().Where(d => d.VoyageId == v.Id).OrderByDescending(d => d.Sequence).Take(PerVoyage).ToArrayAsync(ct);
            var current = assessments.FirstOrDefault() is { } latest && latest.VoyageRevision == v.Revision ? latest.Id : (Guid?)null;
            var valid = assessments.ToDictionary(a => a.Id, a => a.ValidUntil); string? refusal = "arrival_release_closed"; string[] conditions = [];
            if (current != null && assessments[0] is { RuleId: { } rule } open)
            {
                var items = Items(open); conditions = ArrivalAssessmentPolicy.Conditions(items);
                // The safeguards are written with the decision, so this view answers everything else first.
                refusal = grants.Length == 0 ? "arrival_authority_required" : checklist?.Id != rule ? "rule_changed" : !Covers(items, readable) ? "arrival_sources_unreadable" : ArrivalAssessmentPolicy.ReleaseRefusal(open.State, open.Mode, open.ValidUntil,
                    CompanyRuleEndpoints.Content(checklist), items, conditions.ToDictionary(c => c, _ => ""), actor!.Id, await Assessors(db, v.Id, ct), now);
                if (grants.Length == 0) conditions = [];
                else conditions = [.. conditions.Where(c => readable.Contains(c) || !ArrivalAssessmentPolicy.SourceComponents.Contains(c))];
            }
            rows.Add(new(VoyageEndpoints.Dto(v), ArrivalAssessmentPolicy.Refusal(v.State, VoyageEndpoints.Phase(v)),
                assessments.Select(a => new ArrivalAssessmentDto(a.Id, a.VoyageId, a.VoyageRevision, a.Sequence, a.Mode, a.State,
                    ArrivalAssessmentPolicy.Visible(Items(a), readable),
                    a.Id == current, a.ActorId, a.ActorId == actor!.Id, a.RecordedAt, a.RuleId is { } used ? CompanyRuleEndpoints.Ref(rules[used]) : null,
                    a.AnswersJson == null ? [] : JsonSerializer.Deserialize<RuleAnswer[]>(a.AnswersJson, RiskCommands.Json) ?? [], a.ValidUntil)).ToArray(),
                decisions.Select((d, i) => new ArrivalDecisionDto(d.Id, d.VoyageId, d.AssessmentId, d.Sequence, d.Decision, d.Reason, d.Duty, i == 0 && d.AssessmentId == current && (d.Decision != ArrivalAssessmentPolicy.Release || valid.GetValueOrDefault(d.AssessmentId) > now),
                    d.ActorId, d.ActorId == actor!.Id, d.RecordedAt, d.ConditionsJson == null ? [] : JsonSerializer.Deserialize<ArrivalCondition[]>(d.ConditionsJson, RiskCommands.Json) ?? [], d.Decision == ArrivalAssessmentPolicy.Release ? valid.GetValueOrDefault(d.AssessmentId) : null)).ToArray(),
                decisions.FirstOrDefault()?.Sequence ?? 0, refusal, conditions));
        }
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new ArrivalReadinessView(vessel, rows.ToArray(), voyages.Length > Voyages, Assesses(actor, vessel), grants.Length > 0, ShipOpsLifecycleAuthority.Dto(grants),
            CompanyRuleEndpoints.Ref(checklist)));
    }
    private static ArrivalItem[] Items(ArrivalAssessment a) => JsonSerializer.Deserialize<ArrivalItem[]>(a.ItemsJson, JsonSerializerOptions.Web) ?? [];
    private static async Task<HashSet<Guid>> Assessors(PoseidonDbContext db, Guid voyage, CancellationToken ct) => [.. await db.ArrivalAssessments.AsNoTracking().Where(a => a.VoyageId == voyage).Select(a => a.ActorId).Distinct().ToArrayAsync(ct)];
    // Nobody accepts a point they are not allowed to read.
    private static bool Covers(ArrivalItem[] items, HashSet<string> readable) => items.All(i => readable.Contains(i.Component) || !ArrivalAssessmentPolicy.SourceComponents.Contains(i.Component));

    // The same owning readers as the departure gate, read again for this voyage up to its planned arrival. Without the caller's read
    // right a source is UNKNOWN. The result is stored for other readers, so confidential safety reports are not read at all. The departure assessment, its decisions and its Master appointment are not used.
    private static async Task<DepartureCheck[]> Sources(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, DateOnly from, DateOnly to, DateTimeOffset now, CancellationToken ct) => [
        .. await DepartureReadinessAssessor.Crew(h, db, a, vessel, from, to, ct), .. await DepartureReadinessAssessor.Technical(h, db, a, vessel, now, ct),
        .. await DepartureReadinessAssessor.Statutory(h, db, a, vessel, to, ct), .. await DepartureReadinessAssessor.Safety(h, db, a, vessel, now, ct, confidential: false),
        .. await DepartureReadinessAssessor.DataTrust(h, db, a, vessel, now, ct)];

    private static Task<IResult> Record(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        // Read before the write transaction: the sources use transactions of their own. The result belongs to one voyage revision.
        Voyage? read = null; DepartureCheck[]? checks = null;
        return Command<ArrivalAssessmentCommand>(h, db, WriteAction, "ArrivalAssessmentRecord", vessel, a => Assesses(a, vessel), new { id }, c => (c.RuleId == null) == (c.Answers == null) && c.RuleId != Guid.Empty,
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                var voyage = await db.Voyages.AsNoTracking().SingleOrDefaultAsync(v => v.VesselId == vessel && v.Id == id, ct);
                if (voyage == null || !await VoyageAccess.Ship(db, actor, vessel, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (voyage.Version != command.ExpectedVersion || read != null && read.Revision != voyage.Revision) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                var phase = VoyageEndpoints.Phase(voyage);
                if (ArrivalAssessmentPolicy.Refusal(voyage.State, phase) is { } refusal) return new(await Fail(h, WriteAction, 409, refusal));
                if (checks == null) return new(await Fail(h, WriteAction, 400, "evaluation_window_invalid"));
                var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Arrival, ct);
                if (rule?.Id != command.RuleId) return new(await Fail(h, WriteAction, 409, "rule_changed"));
                var checklist = rule == null ? null : CompanyRuleEndpoints.Content(rule);
                if (checklist != null && !CompanyRulePolicy.ValidAnswers(checklist.Items, command.Answers, CompanyRulePolicy.CheckAnswers)) return new(await Fail(h, WriteAction, 400, "validation_failed"));
                var outcome = ArrivalAssessmentPolicy.Evaluate(checks, voyage.Id, voyage.Revision, ArrivalAssessmentPolicy.Mode(phase), checklist, command.Answers);
                var sequence = await db.ArrivalAssessments.Where(a => a.VoyageId == id).MaxAsync(a => (long?)a.Sequence, ct) ?? 0;
                var assessment = new ArrivalAssessment { TenantId = actor.TenantId, Id = Guid.NewGuid(), VesselId = vessel, VoyageId = id, VoyageRevision = voyage.Revision, Sequence = checked(sequence + 1),
                    Mode = ArrivalAssessmentPolicy.Mode(phase), State = outcome.State, ItemsJson = JsonSerializer.Serialize(outcome.Items, JsonSerializerOptions.Web), Hash = outcome.Hash, ActorId = actor.Id, RecordedAt = now,
                    RuleId = rule?.Id, RuleRevision = rule?.Revision, AnswersJson = rule == null ? null : JsonSerializer.Serialize(command.Answers, RiskCommands.Json), ValidUntil = checklist == null ? null : now.AddMinutes(checklist.ValidityMinutes!.Value) };
                db.ArrivalAssessments.Add(assessment);
                await db.SaveChangesAsync(ct);
                return new(null, assessment.Id, assessment.Sequence);
            },
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h); var today = DateOnly.FromDateTime(now.UtcDateTime);
                read = await db.Voyages.AsNoTracking().SingleOrDefaultAsync(v => v.VesselId == vessel && v.Id == id, ct);
                if (read == null || read.Version != command.ExpectedVersion || ArrivalAssessmentPolicy.Refusal(read.State, VoyageEndpoints.Phase(read)) != null) return;
                // An overdue planned arrival is assessed for today; the plan itself stays as recorded.
                var to = DateOnly.FromDateTime(read.PlannedArrivalAt!.Value.UtcDateTime); if (to < today) to = today;
                if (!DepartureReadinessEngine.ValidWindow(today, to, today)) return;
                checks = await Sources(h, db, actor, vessel, today, to, now, ct);
            }, VoyageAccess.AnswerBytes);
    }

    private static Task<IResult> Decide(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        // The sources are read again right before a release. A failure or an open point that the assessment does not contain needs a new assessment. Null: not read.
        DepartureCheck[]? again = null;
        return Command<ArrivalDecisionCommand>(h, db, WriteAction, "ArrivalDecisionRecord", vessel, a => Decides(a, vessel), new { id },
            c => c.AuthorityId != Guid.Empty && c.ExpectedSequence >= 0 && ArrivalAssessmentPolicy.Decisions.Contains(c.Decision) && ArrivalAssessmentPolicy.ValidReason(c.Reason) &&
                (c.Decision == ArrivalAssessmentPolicy.Release ? c.Conditions is { Length: <= 10 } list && list.All(x => x != null && CompanyRulePolicy.ArrivalComponents.Contains(x.Component) && ArrivalAssessmentPolicy.ValidReason(x.Safeguard)) &&
                    list.Select(x => x.Component).Distinct().Count() == list.Length : c.Conditions is null or { Length: 0 }),
            async (actor, command) => {
                var ct = h.RequestAborted;
                // The permission is necessary, never sufficient: the operator appoints one person as Master for the arrival of this ship.
                var grant = ShipOpsLifecycleAuthority.Resolve(h, actor, vessel, ArrivalAssessmentPolicy.Scope).SingleOrDefault(g => g.Id == command.AuthorityId);
                if (grant == null) return new(await Fail(h, WriteAction, 403, "arrival_authority_required"));
                var assessment = await db.ArrivalAssessments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == id, ct);
                if (assessment == null || !await VoyageAccess.Ship(db, actor, vessel, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                var revision = await db.Voyages.AsNoTracking().Where(v => v.Id == assessment.VoyageId).Select(v => v.Revision).SingleAsync(ct);
                if (revision != assessment.VoyageRevision || await db.ArrivalAssessments.AnyAsync(a => a.VoyageId == assessment.VoyageId && a.Sequence > assessment.Sequence, ct))
                    return new(await Fail(h, WriteAction, 409, "assessment_stale"));
                string? conditions = null;
                if (command.Decision == ArrivalAssessmentPolicy.Release)
                {
                    if (!CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, WriteAction, 403, "permission_denied"));
                    var rule = assessment.RuleId == null ? null : await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Arrival, ct); var items = Items(assessment);
                    if (assessment.RuleId != null && rule?.Id != assessment.RuleId) return new(await Fail(h, WriteAction, 409, "rule_changed"));
                    if (!Covers(items, Readable(actor))) return new(await Fail(h, WriteAction, 403, "arrival_sources_unreadable"));
                    var refusal = ArrivalAssessmentPolicy.ReleaseRefusal(assessment.State, assessment.Mode, assessment.ValidUntil, rule == null ? null : CompanyRuleEndpoints.Content(rule), items,
                        command.Conditions!.ToDictionary(c => c.Component, c => c.Safeguard), actor.Id, await Assessors(db, assessment.VoyageId, ct), Now(h));
                    if (refusal != null) return new(await Fail(h, WriteAction, refusal switch { "separation_of_duties" => 403, "assessment_stale" => 409, _ => 422 }, refusal));
                    // The policy above has refused an assessment without a checklist, so the rule and its answers exist here.
                    if (ArrivalAssessmentPolicy.Outdated(items, again, assessment.VoyageId, assessment.VoyageRevision, assessment.Mode, CompanyRuleEndpoints.Content(rule!),
                        JsonSerializer.Deserialize<RuleAnswer[]>(assessment.AnswersJson!, RiskCommands.Json))) return new(await Fail(h, WriteAction, 409, "assessment_stale"));
                    conditions = JsonSerializer.Serialize(command.Conditions, RiskCommands.Json);
                }
                var sequence = await db.ArrivalDecisions.Where(d => d.VoyageId == assessment.VoyageId).MaxAsync(d => (long?)d.Sequence, ct) ?? 0;
                if (sequence != command.ExpectedSequence) return new(await Fail(h, WriteAction, 409, "decision_sequence_conflict"));
                var decision = new ArrivalDecision { TenantId = actor.TenantId, Id = Guid.NewGuid(), VesselId = vessel, VoyageId = assessment.VoyageId, AssessmentId = id, Sequence = checked(sequence + 1),
                    Decision = command.Decision, AssessmentHash = assessment.Hash, ConditionsJson = conditions, Reason = command.Reason, ActorId = actor.Id, AuthorityId = grant.Id, RoleId = grant.RoleId, Duty = grant.Duty,
                    AuthorityHash = ShipOpsLifecycleAuthority.Hash(grant, actor), RecordedAt = Now(h) };
                db.ArrivalDecisions.Add(decision);
                await db.SaveChangesAsync(ct);
                return new(null, decision.Id, decision.Sequence);
            },
            async (actor, command) => {
                if (command.Decision != ArrivalAssessmentPolicy.Release) return;
                var ct = h.RequestAborted; var now = Now(h); var today = DateOnly.FromDateTime(now.UtcDateTime);
                var voyage = await db.ArrivalAssessments.AsNoTracking().Where(a => a.VesselId == vessel && a.Id == id).Join(db.Voyages.AsNoTracking(), a => a.VoyageId, v => v.Id, (a, v) => v).SingleOrDefaultAsync(ct);
                if (voyage?.PlannedArrivalAt is not { } planned) return;
                var to = DateOnly.FromDateTime(planned.UtcDateTime); if (to < today) to = today;
                if (DepartureReadinessEngine.ValidWindow(today, to, today)) again = await Sources(h, db, actor, vessel, today, to, now, ct);
            }, VoyageAccess.AnswerBytes);
    }
}
