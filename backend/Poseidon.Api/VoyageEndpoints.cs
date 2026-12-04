using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// 13.05 screen 129 voyage-live, 60.01 paragraph:248-302. A manually entered voyage record. Planned and actual times are separate;
// no AIS or sensor source exists, so the live position is not configured and never derived from the plan or from a log.
public static class VoyageEndpoints
{
    private const string ReadAction = "VoyageRead", WriteAction = "VoyageCommand";

    public static void MapVoyages(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/vessels/{vessel:guid}/voyages").RequireAuthorization("DirectoryRead");
        g.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Overview(vessel, h, db)).WithName("VoyageOverview").Produces<VoyageList>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Save(vessel, h, db))
            .WithName("VoyageSave").Accepts<VoyageCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapGet("/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Detail(vessel, id, h, db)).WithName("VoyageDetail").Produces<VoyageView>();
        g.MapPost("/{id:guid}/state", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => State(vessel, id, h, db))
            .WithName("VoyageState").Accepts<VoyageStateCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/actuals", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Actual(vessel, id, h, db))
            .WithName("VoyageActualRecord").Accepts<VoyageActualCommand>("application/json").Produces<CrewCommandOutcome>();
        g.MapPost("/{id:guid}/closure", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Close(vessel, id, h, db))
            .WithName("VoyageClose").Accepts<VoyageCloseCommand>("application/json").Produces<CrewCommandOutcome>().Produces(422);
    }

    internal static bool Reads(TrustedActor? a) => VoyageAccess.Has(a, VoyagePolicy.ReadPermission);
    private static bool Writes(TrustedActor? a, Guid vessel) => VoyageAccess.Writes(a, VoyagePolicy.ReadPermission, VoyagePolicy.WritePermission, vessel);
    // Closing is an attributed human decision of a person who wrote no revision of the voyage.
    private static bool Closes(HttpContext h, TrustedActor? a, Guid vessel) => VoyageAccess.Writes(a, VoyagePolicy.ReadPermission, VoyagePolicy.ClosePermission, vessel) && CertificateRenewalEndpoints.Human(h, a!);
    private static bool Changed(Voyage v) => v.ClosedRevision is { } closed && v.Revision > closed;
    internal static string Phase(Voyage v) => VoyagePolicy.Phase(v.State, v.ActualDepartureAt, v.ActualArrivalAt, Changed(v));
    internal static VoyageDto Dto(Voyage v) => new(v.Id, v.State, Phase(v), v.Revision, v.Version, new(v.Code, v.FromPort, v.ToPort, v.PlannedDepartureAt, v.PlannedArrivalAt, v.Notes),
        v.ActualDepartureAt, v.ActualArrivalAt, VoyagePolicy.Missing(v.FromPort, v.ToPort, v.PlannedDepartureAt, v.PlannedArrivalAt), v.SavedAt, v.ClosedRevision);

    private static async Task<IResult> Overview(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await VoyageAccess.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var rows = await db.Voyages.AsNoTracking().Where(v => v.VesselId == vessel).OrderByDescending(v => v.SavedAt).ThenBy(v => v.Id).Take(VoyageAccess.Limit + 1).ToArrayAsync(ct);
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new VoyageList(vessel, rows.Take(VoyageAccess.Limit).Select(Dto).ToArray(), rows.Length > VoyageAccess.Limit, Writes(actor, vessel), "NOT_CONFIGURED",
            CompanyRuleEndpoints.Ref(await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.VoyageClosure, ct))));
    }

    private static async Task<IResult> Detail(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await VoyageAccess.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var head = await db.Voyages.AsNoTracking().SingleOrDefaultAsync(v => v.VesselId == vessel && v.Id == id, ct);
        if (head == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var history = await db.VoyageRevisions.AsNoTracking().Where(r => r.VoyageId == id && r.Revision <= head.Revision).OrderByDescending(r => r.Revision).Take(VoyageAccess.Limit + 1).ToArrayAsync(ct);
        var closures = new List<VoyageClosureDto>();
        foreach (var c in await db.VoyageClosures.AsNoTracking().Where(c => c.VoyageId == id).OrderByDescending(c => c.Revision).Take(VoyageAccess.Limit).ToArrayAsync(ct))
            closures.Add(new(c.Revision, CompanyRuleEndpoints.Ref(await CompanyRuleEndpoints.Pinned(db, c.RuleId, ct))!, JsonSerializer.Deserialize<RuleAnswer[]>(c.AnswersJson, RiskCommands.Json) ?? [], c.ActorId, c.ActorId == actor!.Id, c.RecordedAt));
        var close = Closes(h, actor, vessel) && (head.State == VoyagePolicy.Planned || Changed(head)) && !(await Writers(db, id, ct)).Contains(actor!.Id);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new VoyageView(Dto(head), history.Take(VoyageAccess.Limit).Select(r => new VoyageRevisionDto(r.Revision, r.State, r.Action, r.Reason, r.ActorId, r.ActorId == actor!.Id, r.SavedAt,
            new(r.Code, r.FromPort, r.ToPort, r.PlannedDepartureAt, r.PlannedArrivalAt, r.Notes), r.ActualDepartureAt, r.ActualArrivalAt)).ToArray(), history.Length > VoyageAccess.Limit, Writes(actor, vessel), [.. closures], close));
    }

    private static async Task<HashSet<Guid>> Writers(PoseidonDbContext db, Guid id, CancellationToken ct) =>
        [.. await db.VoyageRevisions.AsNoTracking().Where(r => r.VoyageId == id && r.Action != VoyagePolicy.Close).Select(r => r.ActorId).Distinct().ToArrayAsync(ct)];

    private static Task<IResult> Close(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<VoyageCloseCommand>(h, db, WriteAction, "VoyageClose", vessel, a => Closes(h, a, vessel), new { id }, c => c.RuleId != Guid.Empty && c.Answers != null && VoyageAccess.Reason(c.Reason, true),
            async (actor, command) => {
                var ct = h.RequestAborted; var (head, error) = await Load(h, db, actor, vessel, id, command.ExpectedVersion);
                if (head == null) return new(error);
                if (await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.VoyageClosure, ct) is not { } rule) return new(await Fail(h, WriteAction, 422, "rule_not_approved"));
                if (rule.Id != command.RuleId) return new(await Fail(h, WriteAction, 409, "rule_changed"));
                var refusal = VoyagePolicy.CloseRefusal(head.State, Changed(head), head.ActualDepartureAt, head.ActualArrivalAt, CompanyRuleEndpoints.Content(rule), command.Answers, actor.Id, await Writers(db, id, ct));
                if (refusal != null) return new(await Fail(h, WriteAction, refusal switch { "validation_failed" => 400, "separation_of_duties" => 403, "invalid_transition" => 409, _ => 422 }, refusal));
                head.Revision = checked(head.Revision + 1); head.State = VoyagePolicy.Closed; head.ClosedRevision = head.Revision;
                db.VoyageClosures.Add(new() { TenantId = head.TenantId, VoyageId = id, VesselId = vessel, Revision = head.Revision, RuleId = rule.Id, RuleRevision = rule.Revision,
                    AnswersJson = JsonSerializer.Serialize(command.Answers, RiskCommands.Json), ActorId = actor.Id, RecordedAt = Now(h) });
                return await Commit(h, db, head, VoyagePolicy.Close, command.Reason, actor.Id);
            }, maxBytes: VoyageAccess.AnswerBytes);

    private static VoyageRevision Snapshot(Voyage v, string action, string? reason, Guid actor) => new() {
        TenantId = v.TenantId, VoyageId = v.Id, VesselId = v.VesselId, Revision = v.Revision, State = v.State, Action = action, Code = v.Code, FromPort = v.FromPort, ToPort = v.ToPort,
        PlannedDepartureAt = v.PlannedDepartureAt, PlannedArrivalAt = v.PlannedArrivalAt, ActualDepartureAt = v.ActualDepartureAt, ActualArrivalAt = v.ActualArrivalAt, Notes = v.Notes, Reason = reason,
        ActorId = actor, SavedAt = v.SavedAt };
    private static async Task<Applied> Commit(HttpContext h, PoseidonDbContext db, Voyage v, string action, string? reason, Guid actor)
    {
        v.SavedAt = Now(h);
        db.VoyageRevisions.Add(Snapshot(v, action, reason, actor));
        await db.SaveChangesAsync(h.RequestAborted);
        return new(null, v.Id, v.Revision, v.Version);
    }

    private static bool Valid(VoyageContent c) => c.Code != null && Code(c.Code, 64) && Text(c.FromPort, 200, c.FromPort != null) && Text(c.ToPort, 200, c.ToPort != null) && Text(c.Notes, 2000, c.Notes != null) &&
        VoyageAccess.Utc(c.PlannedDepartureAt, c.PlannedArrivalAt) && VoyagePolicy.PlanTimes(c.PlannedDepartureAt, c.PlannedArrivalAt);

    private static Task<IResult> Save(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<VoyageCommand>(h, db, WriteAction, "VoyageSave", vessel, a => Writes(a, vessel), new { }, c => c.Id != Guid.Empty && c.Content != null && Valid(c.Content),
            async (actor, command) => {
                var ct = h.RequestAborted; var c = command.Content;
                if (!await VoyageAccess.Ship(db, actor, vessel, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                var head = await db.Voyages.SingleOrDefaultAsync(v => v.Id == command.Id, ct);
                if (head == null && command.ExpectedVersion != null || head != null && (head.VesselId != vessel || head.Version != command.ExpectedVersion))
                    return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (head != null && head.State != VoyagePolicy.Draft) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (await db.Voyages.AnyAsync(v => v.VesselId == vessel && v.Code == c.Code && v.Id != command.Id, ct)) return new(await Fail(h, WriteAction, 409, "code_already_used"));
                if (head == null) {
                    head = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel };
                    db.Voyages.Add(head);
                } else head.Revision = checked(head.Revision + 1);
                head.Code = c.Code; head.FromPort = c.FromPort; head.ToPort = c.ToPort; head.PlannedDepartureAt = c.PlannedDepartureAt; head.PlannedArrivalAt = c.PlannedArrivalAt; head.Notes = c.Notes;
                return await Commit(h, db, head, VoyagePolicy.Save, null, actor.Id);
            });

    private static async Task<(Voyage? Voyage, IResult? Error)> Load(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, uint version)
    {
        var head = await db.Voyages.SingleOrDefaultAsync(v => v.VesselId == vessel && v.Id == id, h.RequestAborted);
        if (head == null || !await VoyageAccess.Ship(db, actor, vessel, h.RequestAborted)) return (null, await Fail(h, WriteAction, 404, "resource_not_found"));
        return head.Version == version ? (head, null) : (null, await Fail(h, WriteAction, 409, "version_conflict"));
    }

    private static Task<IResult> State(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<VoyageStateCommand>(h, db, WriteAction, "VoyageState", vessel, a => Writes(a, vessel), new { id },
            c => VoyagePolicy.Actions.Contains(c.Action) && VoyageAccess.Reason(c.Reason, VoyagePolicy.NeedsReason(c.Action)),
            async (actor, command) => {
                var (head, error) = await Load(h, db, actor, vessel, id, command.ExpectedVersion);
                if (head == null) return new(error);
                if (VoyagePolicy.Next(head.State, command.Action) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                if (command.Action == VoyagePolicy.Plan && VoyagePolicy.Missing(head.FromPort, head.ToPort, head.PlannedDepartureAt, head.PlannedArrivalAt).Length > 0)
                    return new(await Fail(h, WriteAction, 400, "required_fields_missing"));
                // A voyage that really started is not cancelled (paragraph:298-299).
                if (command.Action == VoyagePolicy.Cancel && (head.ActualDepartureAt ?? head.ActualArrivalAt) != null) return new(await Fail(h, WriteAction, 409, "voyage_already_started"));
                head.Revision = checked(head.Revision + 1); head.State = next;
                return await Commit(h, db, head, command.Action, command.Reason, actor.Id);
            });

    // What really happened is accepted in every plan state; it never proves that the departure or arrival was authorized.
    private static Task<IResult> Actual(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<VoyageActualCommand>(h, db, WriteAction, "VoyageActualRecord", vessel, a => Writes(a, vessel), new { id },
            c => VoyagePolicy.Events.Contains(c.Event) && VoyageAccess.Utc(c.OccurredAt) && VoyageAccess.Reason(c.Reason, c.OccurredAt == null),
            async (actor, command) => {
                var (head, error) = await Load(h, db, actor, vessel, id, command.ExpectedVersion);
                if (head == null) return new(error);
                var departs = command.Event == VoyagePolicy.Departure; var earlier = departs ? head.ActualDepartureAt : head.ActualArrivalAt;
                if (earlier == command.OccurredAt) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                // Changing a recorded time or recording one on a cancelled or closed voyage needs a reason.
                if ((earlier != null || head.State is VoyagePolicy.Cancelled or VoyagePolicy.Closed) && command.Reason == null) return new(await Fail(h, WriteAction, 400, "reason_required"));
                if (!VoyagePolicy.ActualTimes(departs ? command.OccurredAt : head.ActualDepartureAt, departs ? head.ActualArrivalAt : command.OccurredAt, Now(h)))
                    return new(await Fail(h, WriteAction, 400, "occurrence_time_invalid"));
                if (departs) head.ActualDepartureAt = command.OccurredAt; else head.ActualArrivalAt = command.OccurredAt;
                head.Revision = checked(head.Revision + 1);
                return await Commit(h, db, head, command.Event, command.Reason, actor.Id);
            });
}
