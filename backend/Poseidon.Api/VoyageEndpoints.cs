using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// 13.05 screen 129 voyage-live, 60.01 paragraph:248-302. A manually entered voyage record. Planned and actual times are separate;
// no AIS or sensor source exists, so the live position is not configured and never derived from the plan or from a log.
public static partial class VoyageEndpoints
{
    private const string ReadAction = "VoyageRead", WriteAction = "VoyageCommand";

    public static void MapVoyages(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/voyages", (HttpContext h, PoseidonDbContext db) => Fleet(h, db)).RequireAuthorization("DirectoryRead").WithName("VoyageFleetList").Produces<OperationFleetPage<VoyageFleetRow>>();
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
        g.MapPost("/{id:guid}/port-calls", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => SavePortCall(vessel, id, h, db))
            .WithName("VoyagePortCallSave").Accepts<VoyagePortCallCommand>("application/json").Produces<CrewCommandOutcome>().Produces(422);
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
            new(r.Code, r.FromPort, r.ToPort, r.PlannedDepartureAt, r.PlannedArrivalAt, r.Notes), r.ActualDepartureAt, r.ActualArrivalAt)).ToArray(), history.Length > VoyageAccess.Limit, Writes(actor, vessel), [.. closures], close,
            await PortCalls(db, id, ct), CompanyRuleEndpoints.Ref(await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Ports, ct))));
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

    private static async Task<VoyagePortCallDto[]> PortCalls(PoseidonDbContext db, Guid voyage, CancellationToken ct)
    {
        var rows = await db.VoyagePortCalls.AsNoTracking().Where(p => p.VoyageId == voyage).OrderBy(p => p.Withdrawn).ThenBy(p => p.Sequence).ThenBy(p => p.Id).Take(VoyageAccess.PortCallLimit * 2).ToArrayAsync(ct);
        var listIds = rows.Select(r => r.PortListId).Distinct().ToArray(); var current = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Ports, ct);
        var names = (await db.CompanyRules.AsNoTracking().Where(r => listIds.Contains(r.Id)).ToArrayAsync(ct)).ToDictionary(r => r.Id, r => CompanyRuleEndpoints.Content(r).Items.ToDictionary(i => i.Key, i => i.Text!));
        var open = current == null ? [] : CompanyRuleEndpoints.Content(current).Items.ToDictionary(i => i.Key, i => i.Text!);
        return [.. rows.Select(p => new VoyagePortCallDto(p.Id, p.Revision, p.Version, new(p.Sequence, p.PortCode, p.Terminal, p.PlannedArrivalAt, p.PlannedDepartureAt, p.Notes), names[p.PortListId][p.PortCode],
            open.GetValueOrDefault(p.PortCode) == names[p.PortListId][p.PortCode], p.Withdrawn, p.SavedAt))];
    }

    private static bool Valid(VoyagePortCallContent c) => c.Sequence is >= 1 and <= 1000 && ManagementReviewPolicy.Key(c.PortCode) && Text(c.Terminal, 200, c.Terminal != null) && Text(c.Notes, 2000, c.Notes != null) &&
        VoyageAccess.Utc(c.PlannedArrivalAt, c.PlannedDepartureAt) && VoyagePolicy.PlanTimes(c.PlannedArrivalAt, c.PlannedDepartureAt);

    // A port call is planned data of the voyage: it is no port approval, no berth and no arrival.
    private static Task<IResult> SavePortCall(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<VoyagePortCallCommand>(h, db, WriteAction, "VoyagePortCallSave", vessel, a => Writes(a, vessel), new { id },
            c => c.Id != Guid.Empty && c.Content != null && Valid(c.Content) && VoyageAccess.Reason(c.Reason, c.Withdraw) && (!c.Withdraw || c.ExpectedVersion != null),
            async (actor, command) => {
                var ct = h.RequestAborted; var c = command.Content;
                var voyage = await db.Voyages.AsNoTracking().SingleOrDefaultAsync(v => v.VesselId == vessel && v.Id == id, ct);
                if (voyage == null || !await VoyageAccess.Ship(db, actor, vessel, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                var call = await db.VoyagePortCalls.SingleOrDefaultAsync(p => p.Id == command.Id, ct);
                if (call == null ? command.ExpectedVersion != null : call.VoyageId != id || call.VesselId != vessel || call.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (voyage.State is VoyagePolicy.Cancelled or VoyagePolicy.Closed || call?.Withdrawn == true) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                // A saved port stays valid for its own call; a new or changed port needs the approved list.
                if (call == null || !command.Withdraw && call.PortCode != c.PortCode) {
                    if (await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Ports, ct) is not { } list) return new(await Fail(h, WriteAction, 422, "rule_not_approved"));
                    if (CompanyRuleEndpoints.Content(list).Items.All(i => i.Key != c.PortCode)) return new(await Fail(h, WriteAction, 422, "port_not_in_list"));
                    if (call == null) {
                        if (await db.VoyagePortCalls.CountAsync(p => p.VoyageId == id, ct) >= VoyageAccess.PortCallLimit) return new(await Fail(h, WriteAction, 409, "record_limit_reached"));
                        call = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, VoyageId = id, Revision = 0 }; db.VoyagePortCalls.Add(call);
                    }
                    call.PortListId = list.Id;
                }
                if (!command.Withdraw && await db.VoyagePortCalls.AnyAsync(p => p.VoyageId == id && !p.Withdrawn && p.Sequence == c.Sequence && p.Id != command.Id, ct)) return new(await Fail(h, WriteAction, 409, "sequence_already_used"));
                call.Revision = checked(call.Revision + 1); call.SavedAt = Now(h); call.Withdrawn = command.Withdraw;
                // A withdrawal changes nothing else.
                if (!command.Withdraw) { call.Sequence = c.Sequence; call.PortCode = c.PortCode; call.Terminal = c.Terminal; call.PlannedArrivalAt = c.PlannedArrivalAt; call.PlannedDepartureAt = c.PlannedDepartureAt; call.Notes = c.Notes; }
                db.VoyagePortCallRevisions.Add(new() { TenantId = call.TenantId, PortCallId = call.Id, VesselId = vessel, VoyageId = id, Revision = call.Revision, Sequence = call.Sequence, PortListId = call.PortListId, PortCode = call.PortCode,
                    Terminal = call.Terminal, PlannedArrivalAt = call.PlannedArrivalAt, PlannedDepartureAt = call.PlannedDepartureAt, Notes = call.Notes, Withdrawn = call.Withdrawn, Reason = command.Reason, ActorId = actor.Id, SavedAt = call.SavedAt });
                await db.SaveChangesAsync(ct);
                return new(null, call.Id, call.Revision, call.Version);
            });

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

    // UAT QA-023: the fields of a refused voyage, named for the form (the same rules as Valid).
    internal static string[] RefusedFields(VoyageContent? c)
    {
        if (c == null) return [];
        var bad = new List<string>();
        if (c.Code == null || !Code(c.Code, 64)) bad.Add("code");
        if (!Text(c.FromPort, 200, c.FromPort != null)) bad.Add("fromPort");
        if (!Text(c.ToPort, 200, c.ToPort != null)) bad.Add("toPort");
        if (!Text(c.Notes, 2000, c.Notes != null)) bad.Add("notes");
        if (!VoyageAccess.Utc(c.PlannedDepartureAt, c.PlannedArrivalAt) || !VoyagePolicy.PlanTimes(c.PlannedDepartureAt, c.PlannedArrivalAt)) bad.Add("plannedArrivalAt");
        return [.. bad];
    }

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
            }, refusedFields: c => RefusedFields(c.Content));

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
