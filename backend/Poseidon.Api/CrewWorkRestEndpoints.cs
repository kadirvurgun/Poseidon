using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// SCREENS-CREW watchkeeping and fatigue-intelligence (58.04): work/rest records, independent verification and rolling-window totals.
// Missing time is UNKNOWN. No fatigue score, medical result or compliance verdict is produced.
public static class CrewWorkRestEndpoints
{
    private const string ReadAction = "CrewWorkRestRead", WriteAction = "CrewWorkRestCommand";

    public static void MapCrewWorkRest(this IEndpointRouteBuilder app)
    {
        var crew = app.MapGroup("/api/v1/vessels/{vessel:guid}/crew/work-rest").RequireAuthorization("DirectoryRead");
        crew.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Overview(vessel, h, db)).WithName("CrewWorkRest").Produces<WorkRestView>();
        crew.MapPost("/ledgers", (Guid vessel, HttpContext h, PoseidonDbContext db) => Save(vessel, h, db))
            .WithName("CrewDutyLedgerSave").Accepts<DutyLedgerCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapGet("/ledgers/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Detail(vessel, id, h, db)).WithName("CrewDutyLedgerDetail").Produces<DutyLedgerView>();
        crew.MapPost("/ledgers/{id:guid}/state", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => State(vessel, id, h, db))
            .WithName("CrewDutyLedgerState").Accepts<CrewPlanningStateCommand>("application/json").Produces<CrewCommandOutcome>();
    }

    private static bool Reads(TrustedActor? a) => CrewPlanningEndpoints.Has(a, "crew.work_rest.read");
    private static bool Writes(TrustedActor? a, Guid vessel) => CrewPlanningEndpoints.Writes(a, "crew.work_rest.read", "crew.work_rest.write", vessel);
    private static bool Verifies(TrustedActor? a) => CrewPlanningEndpoints.Reviews(a, "crew.work_rest.read", "crew.work_rest.verify");

    private static DutySegment[] Segments(string json) => JsonSerializer.Deserialize<DutySegment[]>(json, Json) ?? [];
    private static DutyLedgerDto Dto(CrewDutyLedger l) => new(l.Id, l.AssignmentId, l.CoverageStart, l.CoverageEnd, l.State, l.Revision, l.Version);

    // Verified current revisions that touch the period or the longest window before it.
    internal static async Task<Dictionary<Guid, DutySegment[]>> Verified(PoseidonDbContext db, IQueryable<CrewDutyLedger> ledgers, Guid[] people, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var earliest = from.AddSeconds(-CrewWorkRestPolicy.StatedMinimums.Max(r => r.WindowSeconds));
        var rows = await (from l in ledgers
                          join r in db.CrewDutyLedgerRevisions.AsNoTracking() on new { l.TenantId, LedgerId = l.Id, l.Revision } equals new { r.TenantId, r.LedgerId, r.Revision }
                          where people.Contains(l.PersonId) && l.State == CrewWorkRestPolicy.Verified && l.CoverageStart < to && l.CoverageEnd > earliest
                          select new { l.PersonId, r.SegmentsJson }).ToArrayAsync(ct);
        return rows.GroupBy(r => r.PersonId).ToDictionary(g => g.Key, g => g.SelectMany(r => Segments(r.SegmentsJson)).ToArray());
    }

    private static async Task<IResult> Overview(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CrewPlanningEndpoints.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var now = DateTimeOffset.FromUnixTimeSeconds(Now(h).ToUnixTimeSeconds()); var today = DateOnly.FromDateTime(now.UtcDateTime);
        // UTC days. Without a query the seven last completed days are shown, so an unfinished day is not the default result.
        var window = new CrewEligibilityWindow(today.AddDays(-7), today.AddDays(-1));
        if (h.Request.Query.Count != 0 && (!Window(h, [], out window, out _) || window.To < window.From || window.To.DayNumber - window.From.DayNumber > 30 || window.From > today || window.To > today))
            return await Fail(h, ReadAction, 400, "evaluation_window_invalid");
        var from = new DateTimeOffset(window.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); var to = new DateTimeOffset(window.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        if (to > now) to = now;
        var crew = await CrewPlanningEndpoints.Members(h, db, actor!, vessel, window, ct);
        var people = crew.Assignments.Select(a => a.PersonId).Distinct().ToArray();
        // One person's records are merged over vessels. Records on a vessel this reader cannot see stay out, so that time remains unknown here.
        var visible = actor!.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
        var segments = await Verified(db, db.CrewDutyLedgers.AsNoTracking().Where(l => visible.Contains(l.VesselId)), people, from, to, ct);
        var ledgers = await db.CrewDutyLedgers.AsNoTracking().Where(l => l.VesselId == vessel && l.CoverageStart < to && l.CoverageEnd > from).OrderBy(l => l.CoverageStart).ThenBy(l => l.Id).Take(501).ToArrayAsync(ct);
        // Without an approved company rule only the stated minimums are shown, and no verdict.
        var (rule, why) = await LedgerCrewWorkRestSource.Rule(db, ct);
        var rows = crew.Members.Select(m => {
            // The hours that are shown are counted as the rule counts them: a rest shorter than its shortest period is work.
            var own = segments.GetValueOrDefault(m.PersonId) ?? []; var result = CrewWorkRestPolicy.Evaluate(rule == null ? own : CrewRestRulePolicy.Counted(own, rule), from, to);
            return new WorkRestRow(m, result, result.State == CrewWorkRestPolicy.NoRecord ? "NO_RECORD" : result.UnknownSeconds == 0 && result.Measurements.All(x => x.CompleteCoverage) ? "COMPLETE" : "INCOMPLETE", rule != null ? CrewRestRulePolicy.Evaluate(own, rule, from, to) : why is CrewRestRulePolicy.NoMethod or CrewRestRulePolicy.NoShortest ? new(CrewWorkRestStates.Unknown, why) : null);
        }).ToArray();
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new WorkRestView(vessel, from, to, now, rows, ledgers.Take(500).Select(Dto).ToArray(), crew.Truncated || ledgers.Length > 500, CrewWorkRestPolicy.StatedMinimums, rule == null ? "REVIEW" : "APPROVED",
            CrewWorkRestPolicy.WorkCategories, Writes(actor, vessel), Verifies(actor) && CertificateRenewalEndpoints.Human(h, actor!),
            ["MISSING_TIME_IS_NOT_REST", "ONLY_VERIFIED_RECORDS_COUNT", rule == null ? "RULE_PACK_NOT_APPROVED" : "COMPANY_REST_RULE_APPROVED", "PERSON_ATTESTATION_NOT_RECORDED", "NO_FATIGUE_SCORE_AND_NO_MEDICAL_RESULT"]));
    }

    private static async Task<IResult> Detail(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CrewPlanningEndpoints.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        var ledger = await db.CrewDutyLedgers.AsNoTracking().SingleOrDefaultAsync(l => l.VesselId == vessel && l.Id == id, ct);
        if (ledger == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var history = await db.CrewDutyLedgerRevisions.AsNoTracking().Where(r => r.LedgerId == id).OrderByDescending(r => r.Revision).Take(50).ToArrayAsync(ct);
        if (history.FirstOrDefault(r => r.Revision == ledger.Revision) is not { } current) return await Fail(h, ReadAction, 404, "resource_not_found");
        var segments = Segments(current.SegmentsJson);
        var recorded = segments.Where(s => s.Classification != CrewWorkRestPolicy.Unknown).Sum(s => (long)(s.EndUtc - s.StartUtc).TotalSeconds);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new DutyLedgerView(Dto(ledger), segments, (long)(ledger.CoverageEnd - ledger.CoverageStart).TotalSeconds - recorded,
            history.Select(r => new DutyLedgerRevisionDto(r.Revision, r.State, r.Action, r.Reason, r.Origin, r.SourceReference, r.ActorId == actor!.Id, r.SavedAt)).ToArray(),
            await Prepared(db, id, actor!.Id, ct) || await OwnHours(db, ledger, actor.Id, ct), Writes(actor, vessel), Verifies(actor) && CertificateRenewalEndpoints.Human(h, actor)));
    }

    // The append-only history names every author, also for records that were verified before this rule.
    private static async Task<bool> Prepared(PoseidonDbContext db, Guid ledger, Guid actor, CancellationToken ct) =>
        await PersonAccounts.All(db, actor, ct) is var self && !CrewWorkRestPolicy.Independent((await db.CrewDutyLedgerRevisions.AsNoTracking().Where(r => r.LedgerId == ledger && self.Contains(r.ActorId)).Select(r => r.Action).Distinct().ToArrayAsync(ct))
            .Select(action => (actor, action)), actor);

    // SEC-HARDEN-20261225 (06b): the hours of one's own person (approved HR link, ended ones too) are never verified or returned by that person, also when a
    // colleague recorded them: a work/rest record is checked by somebody else than the seafarer it is about.
    private static Task<bool> OwnHours(PoseidonDbContext db, CrewDutyLedger ledger, Guid actor, CancellationToken ct) =>
        db.HrPersonAccounts.AsNoTracking().AnyAsync(l => l.AccountId == actor && l.ApprovedBy != null && l.PersonId == ledger.PersonId, ct);

    private static CrewDutyLedgerRevision Snapshot(CrewDutyLedger l, string action, string segments, string? source, string? reason, Guid actor, DateTimeOffset now) => new() {
        TenantId = l.TenantId, LedgerId = l.Id, VesselId = l.VesselId, Revision = l.Revision, State = l.State, Action = action, CoverageStart = l.CoverageStart, CoverageEnd = l.CoverageEnd,
        SegmentsJson = segments, SourceReference = source, Reason = reason, ActorId = actor, SavedAt = now };

    private static Task<IResult> Save(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<DutyLedgerCommand>(h, db, WriteAction, "CrewDutyLedgerSave", vessel, a => Writes(a, vessel), new { },
            c => c.Id != Guid.Empty && c.AssignmentId != Guid.Empty && c.Segments != null && CrewWorkRestPolicy.Valid(c.CoverageStart, c.CoverageEnd, c.Segments, Now(h)) && Code(c.SourceReference, 200),
            async (actor, command) => {
                var ct = h.RequestAborted;
                var owner = await db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == command.AssignmentId, ct);
                if (owner == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                // One day of tolerance: assignment dates are calendar dates without a recorded time zone.
                if (owner.From is { } start && DateOnly.FromDateTime(command.CoverageStart.UtcDateTime) < start.AddDays(-1) ||
                    owner.To is { } end && DateOnly.FromDateTime(command.CoverageEnd.UtcDateTime) > end.AddDays(1)) return new(await Fail(h, WriteAction, 400, "period_outside_assignment"));
                var ledger = await db.CrewDutyLedgers.SingleOrDefaultAsync(l => l.Id == command.Id, ct);
                if (ledger == null && command.ExpectedVersion != null || ledger != null && (ledger.VesselId != vessel || ledger.Version != command.ExpectedVersion))
                    return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (ledger != null && ledger.AssignmentId != command.AssignmentId) return new(await Fail(h, WriteAction, 400, "invalid_request"));
                if (ledger != null && ledger.State is not (CrewWorkRestPolicy.Draft or CrewWorkRestPolicy.Returned)) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                // One person cannot have two current records for the same time, on any vessel.
                if (await db.CrewDutyLedgers.AnyAsync(l => l.PersonId == owner.PersonId && l.Id != command.Id && l.State != CrewWorkRestPolicy.Withdrawn &&
                    l.CoverageStart < command.CoverageEnd && l.CoverageEnd > command.CoverageStart, ct)) return new(await Fail(h, WriteAction, 409, "duty_period_overlap"));
                if (ledger == null) {
                    ledger = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, AssignmentId = owner.Id, PersonId = owner.PersonId };
                    db.CrewDutyLedgers.Add(ledger);
                } else ledger.Revision = checked(ledger.Revision + 1);
                ledger.State = CrewWorkRestPolicy.Draft; ledger.CoverageStart = command.CoverageStart; ledger.CoverageEnd = command.CoverageEnd;
                db.CrewDutyLedgerRevisions.Add(Snapshot(ledger, "SAVE", JsonSerializer.Serialize(command.Segments, Json), command.SourceReference, null, actor.Id, Now(h)));
                await db.SaveChangesAsync(ct);
                return new(null, ledger.Id, ledger.Revision, ledger.Version);
            }, maxBytes: 262144);

    private static Task<IResult> State(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CrewPlanningStateCommand>(h, db, WriteAction, "CrewDutyLedgerState", vessel, a => Writes(a, vessel) || Verifies(a), new { id },
            c => CrewWorkRestPolicy.Actions.Contains(c.Action) && CompetencePoolEndpoints.ReasonGiven(c.Action, c.Reason),
            async (actor, command) => {
                var ct = h.RequestAborted; var review = CrewWorkRestPolicy.Reviewer(command.Action);
                if (!(review ? Verifies(actor) : Writes(actor, vessel))) return new(await Fail(h, WriteAction, 403, "permission_denied"));
                if (review && !CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, WriteAction, 403, "human_actor_required"));
                var ledger = await db.CrewDutyLedgers.SingleOrDefaultAsync(l => l.VesselId == vessel && l.Id == id, ct);
                if (ledger == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (ledger.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CrewWorkRestPolicy.Next(ledger.State, command.Action) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (review && (await Prepared(db, id, actor.Id, ct) || await OwnHours(db, ledger, actor.Id, ct))) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                // NP-01 QA5: a verification compares persons both ways; the verifier and every author of the hours linked to persons (PersonAccounts.Distinct).
                if (command.Action == "VERIFY" && await PersonAccounts.Distinct(db, actor.Id, (await db.CrewDutyLedgerRevisions.AsNoTracking().Where(r => r.LedgerId == id).Select(r => new { r.ActorId, r.Action }).Distinct().ToArrayAsync(ct))
                        .Where(r => CrewWorkRestPolicy.Authored(r.Action)).Select(r => (Guid?)r.ActorId), ct) is { } distinct)
                    return new(await Fail(h, WriteAction, PersonAccounts.Status(distinct), distinct == PersonAccounts.SamePerson ? "separation_of_duties" : distinct));
                var current = await db.CrewDutyLedgerRevisions.AsNoTracking().SingleAsync(r => r.LedgerId == id && r.Revision == ledger.Revision, ct);
                if (command.Action == "SUBMIT" && Segments(current.SegmentsJson).Length == 0) return new(await Fail(h, WriteAction, 400, "required_fields_missing"));
                ledger.Revision = checked(ledger.Revision + 1); ledger.State = next;
                db.CrewDutyLedgerRevisions.Add(Snapshot(ledger, command.Action, current.SegmentsJson, current.SourceReference, command.Reason, actor.Id, Now(h)));
                await db.SaveChangesAsync(ct);
                return new(null, ledger.Id, ledger.Revision, ledger.Version);
            });
}

// 58.04 work/rest source of the crew evaluation. The company's approved rest rule (CREW_REST_RULE, never looser than MLC A2.3 and STCW A-VIII/1) judges the verified records of the
// person on every vessel. No approved rule, a missing hour or a record that ends too long ago stays UNKNOWN; a known breach is NON_COMPLIANT.
public sealed class LedgerCrewWorkRestSource(PoseidonDbContext db, TimeProvider time) : ICrewWorkRestSource
{
    // An approved rule from before the counting method or the shortest period existed, or one without them, judges nobody; the reason says so.
    internal static async Task<(CrewRestRule? Rule, string Reason)> Rule(PoseidonDbContext db, CancellationToken ct)
    {
        if (await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CrewRest, ct) is not { } current) return (null, CrewRestRulePolicy.NoRule);
        var items = CompanyRuleEndpoints.Content(current).Items.Select(i => (i.Area, i.Text)).ToArray();
        return (CrewRestRulePolicy.Rule(current.Id, current.Revision, items), !CrewRestRulePolicy.HasMethod(items) ? CrewRestRulePolicy.NoMethod : !CrewRestRulePolicy.HasShortest(items) ? CrewRestRulePolicy.NoShortest : CrewRestRulePolicy.NoRule);
    }

    public async Task<CrewWorkRestFact> ReadAsync(Guid vesselId, Guid assignmentId, CrewEligibilityWindow window, CancellationToken ct)
    {
        var person = await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vesselId && a.Id == assignmentId).Select(a => a.PersonId).SingleOrDefaultAsync(ct);
        // A past window ends with its last day; a current or future window is judged on the record available now.
        var to = DateTimeOffset.FromUnixTimeSeconds(time.GetUtcNow().ToUnixTimeSeconds());
        var end = new DateTimeOffset(window.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); if (end < to) to = end;
        var from = new DateTimeOffset(window.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); if (from > to) from = to;
        // One more day back: a record may end before the window begins, and its own seven days are judged then.
        var segments = (await CrewWorkRestEndpoints.Verified(db, db.CrewDutyLedgers.AsNoTracking(), [person], from.AddDays(-1), to, ct)).GetValueOrDefault(person) ?? [];
        var (rule, why) = await Rule(db, ct); if (rule != null) return CrewRestRulePolicy.Evaluate(segments, rule, from, to);
        if (why is CrewRestRulePolicy.NoMethod or CrewRestRulePolicy.NoShortest) return new(CrewWorkRestStates.Unknown, why);
        return new(CrewWorkRestStates.Unknown, CrewWorkRestPolicy.Evaluate(segments, from, to).State switch {
            CrewWorkRestPolicy.Below => "WORK_REST_BELOW_STATED_MINIMUM",
            CrewWorkRestPolicy.Incomplete => "WORK_REST_RECORD_INCOMPLETE",
            CrewWorkRestPolicy.Met => "WORK_REST_RULE_NOT_APPROVED",
            _ => "WORK_REST_SOURCE_UNAVAILABLE"
        });
    }
}
