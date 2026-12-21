using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SafetyRecordCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Kind, [property: JsonRequired] SafetyRecordContent Content, Guid? DecisionId)
{ public override string ToString() => nameof(SafetyRecordCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SafetyRecordSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] SafetyRecordContent Content)
{ public override string ToString() => nameof(SafetyRecordSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SafetyRecordStepCommand([property: JsonRequired] string Action, [property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, string? Reason, Guid? Assignee)
{ public override string ToString() => nameof(SafetyRecordStepCommand); }

public sealed record SafetyRecordHistoryDto(long Revision, string Action, string State, Guid ActorId, string? Reason, DateTimeOffset SavedAt);
// Steps = what this person may do now. Missing = what the next step still needs. History is filled when one record is opened.
public sealed record SafetyRecordDto(Guid Id, Guid VesselId, string Kind, string? Scenario, string State, long Revision, uint Version, string Hash, SafetyRecordContent Content, int? VersionNo, DateOnly? DrilledOn, Guid? AssigneeId,
    Guid? DecisionId, Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset SavedAt, string[] Missing, string[] Steps, bool CanSave, SafetyRecordHistoryDto[]? History);
public sealed record SafetyScenarioDto(string Scenario, string Status, Guid? MusterId, int? MusterVersion, DateOnly? LastDrill, string? LastResult, int? IntervalDays, string DueState, DateOnly? DrillDue);
public sealed record SafetyDecisionDto(Guid Id, string Decision, DateTimeOffset RecordedAt, DateOnly WindowFrom, DateOnly WindowTo, bool CanAcknowledge, Guid? AcknowledgedBy, DateTimeOffset? AcknowledgedAt);
// IntervalRule = the version of the approved company rule; null: the company has set no drill intervals, so no due date exists.
public sealed record SafetyRecordPageDto(Guid VesselId, string Area, SafetyRecordDto[] Items, int Offset, bool HasMore, SafetyScenarioDto[] Scenarios, long? IntervalRule, SafetyDecisionDto? Decision, SafetyPersonDto[] People,
    string[] CanCreate, DateTimeOffset AsOf);

// FIELDS-SAFETY. Muster lists, drills, shore support and DPA acknowledgements of the emergency screen, and the safety context of a departure.
// Nothing here changes a readiness result, issues a permit or releases a ship.
public static class SafetyRecordEndpoints
{
    private const string ReadAction = "SafetyRecordRead", Command = "SafetyRecordCommand", Emergency = "emergency", DepartureArea = "departure"; private const int Page = 50, WindowScan = 2000;

    public static void MapSafetyRecords(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/safety-records").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("SafetyRecordList").Produces<SafetyRecordPageDto>();
        g.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("SafetyRecordDetail").Produces<SafetyRecordDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => Write<SafetyRecordCreateCommand>(h, db, "SafetyRecordCreate", null, c => c.Id, Create)).WithName("SafetyRecordCreate")
            .Accepts<SafetyRecordCreateCommand>("application/json").Produces<SafetyRecordDto>().Produces<RiskFailure>(422);
        g.MapPut("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Write<SafetyRecordSaveCommand>(h, db, "SafetyRecordSave", id, _ => id, Save)).WithName("SafetyRecordSave")
            .Accepts<SafetyRecordSaveCommand>("application/json").Produces<SafetyRecordDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => Write<SafetyRecordStepCommand>(h, db, "SafetyRecordStep", id, _ => id, Step)).WithName("SafetyRecordStep")
            .Accepts<SafetyRecordStepCommand>("application/json").Produces<SafetyRecordDto>().Produces<RiskFailure>(422);
    }

    private static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    internal static bool Reads(TrustedActor? a, string kind) => kind == SafetyRecordPolicy.Departure ? DepartureAuthorities.CanRead(a) : Has(a, SafetyRecordPolicy.ReadPermission);
    internal static bool Reads(TrustedActor? a) => Reads(a, SafetyRecordPolicy.Departure) || Reads(a, SafetyRecordPolicy.Muster);
    private static bool Writes(TrustedActor? a, Guid vessel, string kind) => Reads(a, kind) && a!.HasWriteAttribution && (kind == SafetyRecordPolicy.Acknowledgement ? Has(a, SafetyRecordPolicy.AcknowledgePermission) && DepartureAuthorities.CanRead(a) :
        a.CanEditVessel(vessel) && Has(a, kind == SafetyRecordPolicy.Departure ? SafetyRecordPolicy.DepartureWritePermission : SafetyRecordPolicy.WritePermission));
    // Who may choose a link of these records: the writers of one of the two screens.
    internal static bool Writes(TrustedActor? a, Guid vessel) => Writes(a, vessel, SafetyRecordPolicy.Muster) || Writes(a, vessel, SafetyRecordPolicy.Departure);
    private static bool Holds(HttpContext h, TrustedActor? a, Guid vessel, SafetyRecordStep step) => Reads(a, step.Kind) && a!.HasWriteAttribution && step.Right switch
    {
        // Accepting the work of the shore office is a decision of a person on the ship's side.
        SafetyRecordPolicy.Writer => Writes(a, vessel, step.Kind) && (!SafetyRecordPolicy.DecisionActions.Contains(step.Action) || HumanMembership.Is(h, a)),
        SafetyRecordPolicy.Reviewer => Has(a, step.Kind == SafetyRecordPolicy.Departure ? SafetyRecordPolicy.DepartureVerifyPermission : SafetyRecordPolicy.ApprovePermission) && HumanMembership.Is(h, a),
        _ => Has(a, SafetyRecordPolicy.SupportPermission) && HumanMembership.Is(h, a)
    };
    internal static SafetyRecordContent Content(SafetyRecord r) => JsonSerializer.Deserialize<SafetyRecordContent>(r.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("safety_record_unavailable");
    internal static DrillContent? Drill(string json) => (JsonSerializer.Deserialize<SafetyRecordContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("safety_record_unavailable")).Drill;
    private static string Hash(SafetyRecord r) => RegisterStorage.Hash(JsonSerializer.Serialize(new { r.Id, r.Kind, content = r.ContentJson }, RiskCommands.Json));

    private sealed class Access { public Func<TrustedActor?, bool> Needed = Reads; }
    private sealed record Context<T>(RiskContext<T> C, HttpContext Http, Access Access, Guid Vessel);
    // The exact right depends on the record. It is set while the command runs, and the transport checks it again before it commits.
    private static Task<IResult> Write<T>(HttpContext h, PoseidonDbContext db, string operation, Guid? id, Func<T, Guid?> resource, Func<Context<T>, Task<RiskOutcome>> apply) where T : class
    {
        var access = new Access();
        return RiskCommands.Run<T>(h, db, operation, Command, true, id, null, (a, _) => access.Needed(a), resource, c => apply(new(c, h, access, c.Vessel!.Value)),
            async (d, a, vessel, rid, ct) => await d.SafetyRecords.AsNoTracking().SingleOrDefaultAsync(r => r.Id == rid && r.VesselId == vessel, ct) is { } row && Reads(a, row.Kind) ? (await Dtos(h, d, a, [row], true, ct))[0] : null);
    }

    // The day on which the people of a record have to be on board: the day of the drill, otherwise today. Never a day that has not come yet.
    private static DailyReferenceContext Links(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, SafetyRecordContent content, DateTimeOffset now)
    {
        var today = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>().ReferenceDate(now) ?? DateOnly.FromDateTime(now.UtcDateTime);
        var day = content.Drill is { } d && (d.StartedAt ?? d.PlannedFrom) is { } at && DateOnly.FromDateTime(at.UtcDateTime) is var held && held < today ? held : today;
        return new(db, a, vessel, RecordReferences.SafetyRecord, now, new Dictionary<string, DailyValue> { ["log_date"] = new("Known", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) });
    }
    private static async Task<string?> RefusedLink(HttpContext h, DailyReferenceContext context, SafetyRecordContent content, SafetyRecordContent? before, CancellationToken ct)
    {
        var registry = DailyOperationsEndpoints.References(h); var kept = before == null ? [] : SafetyRecordPolicy.Links(before).ToHashSet();
        foreach (var link in SafetyRecordPolicy.Links(content).Where(l => !kept.Contains(l)))
            if ((await registry.Describe(context, link.Field, new("Known", link.Pin), ct)).State != "Current") return link.Field;
        return null;
    }
    private static RiskOutcome Link(string field) => RiskOutcome.Fail(422, "unresolved_reference", [field]);

    private static async Task<RiskOutcome> Create(Context<SafetyRecordCreateCommand> x)
    {
        var c = x.C; var cmd = c.Command;
        if (cmd.Id == Guid.Empty || !SafetyRecordPolicy.Kinds.Contains(cmd.Kind) || !SafetyRecordPolicy.Valid(cmd.Kind, cmd.Content) || (cmd.Kind == SafetyRecordPolicy.Acknowledgement) != (cmd.DecisionId != null)) return RiskOutcome.Fail(400, "invalid_request");
        x.Access.Needed = a => Writes(a, x.Vessel, cmd.Kind) && (cmd.Kind != SafetyRecordPolicy.Acknowledgement || HumanMembership.Is(x.Http, a!));
        if (!x.Access.Needed(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        if (await c.Db.SafetyRecords.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (SafetyRecordPolicy.Missing(cmd.Kind, "CREATE", cmd.Content, c.Now) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "safety_record_incomplete", missing);
        if (cmd.DecisionId is { } decision)
        {
            // Only the latest decision of the Master can be acknowledged, once, and never by the person who made it.
            var latest = await c.Db.DepartureDecisions.AsNoTracking().Where(d => d.VesselId == x.Vessel).OrderByDescending(d => d.Sequence).Select(d => new { d.Id, d.ActorId }).FirstOrDefaultAsync(c.Ct);
            if (latest?.Id != decision) return RiskOutcome.Fail(409, "decision_not_current");
            if (await PersonAccounts.Same(c.Db, c.Actor.Id, [latest.ActorId], c.Ct)) return RiskOutcome.Fail(403, "separation_of_duties");
            if (await c.Db.SafetyRecords.AnyAsync(r => r.DecisionId == decision, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        }
        if (await RefusedLink(x.Http, Links(x.Http, c.Db, c.Actor, x.Vessel, cmd.Content, c.Now), cmd.Content, null, c.Ct) is { } field) return Link(field);
        var row = new SafetyRecord { TenantId = c.Actor.TenantId, VesselId = x.Vessel, Id = cmd.Id, Kind = cmd.Kind, State = SafetyRecordPolicy.Start(cmd.Kind), DecisionId = cmd.DecisionId, CreatedBy = c.Actor.Id, CreatedAt = c.Now, SavedAt = c.Now };
        Fill(row, cmd.Content); c.Db.SafetyRecords.Add(row); Record(c.Db, row, "CREATE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static void Fill(SafetyRecord row, SafetyRecordContent content)
    {
        row.ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json); row.Scenario = content.Muster?.Scenario ?? content.Drill?.Scenario; row.Hash = Hash(row);
    }
    private static void Record(PoseidonDbContext db, SafetyRecord row, string action, Guid actor, string? reason, DateTimeOffset now) => db.SafetyRecordRevisions.Add(new()
    { TenantId = row.TenantId, VesselId = row.VesselId, RecordId = row.Id, Revision = row.Revision, State = row.State, Action = action, ContentJson = row.ContentJson, Hash = row.Hash, ActorId = actor, Reason = reason, SavedAt = now });

    private static async Task<RiskOutcome> Save(Context<SafetyRecordSaveCommand> x)
    {
        var c = x.C; var row = await c.Db.SafetyRecords.SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == x.Vessel, c.Ct);
        if (row == null || !Reads(c.Actor, row.Kind)) return RiskOutcome.Fail(404, "resource_not_found");
        var kind = row.Kind; x.Access.Needed = a => Writes(a, x.Vessel, kind); if (!x.Access.Needed(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        if (!SafetyRecordPolicy.Valid(row.Kind, c.Command.Content)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!SafetyRecordPolicy.Editable(row.Kind, row.State)) return RiskOutcome.Fail(409, "invalid_state");
        if (await RefusedLink(x.Http, Links(x.Http, c.Db, c.Actor, x.Vessel, c.Command.Content, c.Now), c.Command.Content, Content(row), c.Ct) is { } field) return Link(field);
        Fill(row, c.Command.Content); row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, "SAVE", c.Actor.Id, null, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // Everybody who wrote this record. A new muster list usually repeats the earlier one of its scenario, so the people of all its versions count.
    private static async Task<ILookup<Guid, Guid>> Authors(PoseidonDbContext db, SafetyRecord[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vessels = rows.Select(r => r.VesselId).Distinct().ToArray(); var scenarios = rows.Where(r => r.Kind == SafetyRecordPolicy.Muster && r.Scenario != null).Select(r => r.Scenario).Distinct().ToArray();
        var actions = SafetyRecordPolicy.AuthorActions;
        var found = await (from v in db.SafetyRecordRevisions.AsNoTracking() join r in db.SafetyRecords on v.RecordId equals r.Id
                           where actions.Contains(v.Action) && (ids.Contains(r.Id) || r.Kind == SafetyRecordPolicy.Muster && vessels.Contains(r.VesselId) && scenarios.Contains(r.Scenario))
                           select new { r.Id, r.VesselId, r.Kind, r.Scenario, v.ActorId }).Distinct().ToArrayAsync(ct);
        return rows.SelectMany(row => found.Where(f => f.Id == row.Id || row.Kind == SafetyRecordPolicy.Muster && f.Kind == row.Kind && f.VesselId == row.VesselId && row.Scenario != null && f.Scenario == row.Scenario)
            .Select(f => (row.Id, f.ActorId))).Distinct().ToLookup(f => f.Id, f => f.ActorId);
    }
    private static Task<Guid?> Reporter(PoseidonDbContext db, Guid record, CancellationToken ct) =>
        db.SafetyRecordRevisions.AsNoTracking().Where(v => v.RecordId == record && v.Action == "REPORT").OrderByDescending(v => v.Revision).Select(v => (Guid?)v.ActorId).FirstOrDefaultAsync(ct);
    private static Task<Guid?> Person(PoseidonDbContext db, Guid vessel, string? pin, CancellationToken ct) => !DailyReferencePin.TryParse(pin, out var p) ? Task.FromResult<Guid?>(null) :
        db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vessel && a.Id == p.Id).Select(a => (Guid?)a.PersonId).SingleOrDefaultAsync(ct);
    // The leader of a drill does not review it (61.02 §8). An account is known as the leader through its approved person link.
    private static async Task<bool> Leads(PoseidonDbContext db, SafetyRecord row, SafetyRecordContent content, Guid account, CancellationToken ct) => row.Kind == SafetyRecordPolicy.Drill && await Person(db, row.VesselId, content.Drill?.Leader, ct) is { } leader &&
        await db.HrPersonAccounts.AsNoTracking().AnyAsync(l => l.AccountId == account && l.PersonId == leader && l.ApprovedBy != null, ct);

    private static async Task<RiskOutcome> Step(Context<SafetyRecordStepCommand> x)
    {
        var c = x.C; var cmd = c.Command; var row = await c.Db.SafetyRecords.SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == x.Vessel, c.Ct);
        if (row == null || !Reads(c.Actor, row.Kind)) return RiskOutcome.Fail(404, "resource_not_found");
        if (cmd.Reason != null && !RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_reason");
        if (!SafetyRecordPolicy.Actions.Contains(cmd.Action) || (cmd.Action == "ASSIGN") != (cmd.Assignee != null)) return RiskOutcome.Fail(400, "invalid_request");
        if (row.Version != cmd.ExpectedVersion || row.Hash != cmd.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        if (SafetyRecordPolicy.Step(row.Kind, row.State, cmd.Action) is not { } step) return RiskOutcome.Fail(409, "invalid_state");
        x.Access.Needed = a => Holds(x.Http, a, x.Vessel, step); if (!x.Access.Needed(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        var content = Content(row); var refusal = SafetyRecordPolicy.Take(step, cmd.Reason, c.Actor.Id, await PersonAccounts.Own(c.Db, c.Actor.Id, (await Authors(c.Db, [row], c.Ct))[row.Id], c.Ct), await Reporter(c.Db, row.Id, c.Ct), row.AssigneeId);
        if (refusal == null && step.Right == SafetyRecordPolicy.Reviewer && await Leads(c.Db, row, content, c.Actor.Id, c.Ct)) refusal = "separation_of_duties";
        if (refusal != null) return RiskOutcome.Fail(refusal == "invalid_state" ? 409 : refusal == "invalid_reason" ? 400 : 403, refusal);
        // NP-01 QA5: a muster list or drill that RELEASE reads counts only approved or reviewed by another person, compared both ways (PersonAccounts.Distinct).
        if (row.Kind != SafetyRecordPolicy.Support && step.Right == SafetyRecordPolicy.Reviewer && cmd.Action is "APPROVE" or "ACCEPT" &&
            await PersonAccounts.Distinct(c.Db, c.Actor.Id, [.. (await Authors(c.Db, [row], c.Ct))[row.Id].Select(x => (Guid?)x)], c.Ct) is { } distinct)
            return RiskOutcome.Fail(PersonAccounts.Status(distinct), distinct == PersonAccounts.SamePerson ? "separation_of_duties" : distinct);
        if (row.Kind != SafetyRecordPolicy.Support && cmd.Action is "SUBMIT" or "APPROVE" or "EXECUTE" or "ACCEPT")
        {
            var missing = SafetyRecordPolicy.Missing(row.Kind, cmd.Action, content, c.Now).ToList();
            if (content.Muster is { } m && !missing.Contains("duty_conflict"))
            {
                // Two assignments can belong to one person: nobody has two critical duties in the same scenario (61.02 §7).
                var people = new List<Guid>(); foreach (var duty in m.Duties.Where(d => d.Critical == true && d.Person != null)) if (await Person(c.Db, row.VesselId, duty.Person, c.Ct) is { } person) people.Add(person);
                if (people.Distinct().Count() != people.Count) missing.Add("duty_conflict");
            }
            if (missing.Count > 0) return RiskOutcome.Fail(422, "safety_record_incomplete", [.. missing]);
            // Withdrawn, cancelled or missing targets stop the step; every other way out of this state stays open.
            if (await DailyOperationsEndpoints.References(x.Http).BrokenLink(Links(x.Http, c.Db, c.Actor, x.Vessel, content, c.Now), SafetyRecordPolicy.Links(content), c.Ct) is { } field) return Link(field);
            // A drill is held on the list of its own emergency (QA FIELDS-SAFETY M5).
            if (content.Drill is { MusterList: { } list } held && DailyReferencePin.TryParse(list, out var used) &&
                await c.Db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == row.VesselId && r.Id == used.Id && r.Kind == SafetyRecordPolicy.Muster).Select(r => r.Scenario).SingleOrDefaultAsync(c.Ct) != held.Scenario)
                return RiskOutcome.Fail(422, "scenario_mismatch", ["muster_list"]);
        }
        if (cmd.Assignee is { } assignee)
        {
            var vessel = await RiskCommands.Vessels(c.Db, c.Actor, x.Vessel).SingleAsync(c.Ct);
            if (!People(x.Http, c.Actor.TenantId, vessel).Any(p => p.Id == assignee && p.CanOwn)) return RiskOutcome.Fail(422, "assignee_unavailable", ["assignee"]);
            row.AssigneeId = assignee;
        }
        if (row.Kind == SafetyRecordPolicy.Muster && cmd.Action == "APPROVE")
        {
            var lists = c.Db.SafetyRecords.Where(r => r.VesselId == row.VesselId && r.Kind == row.Kind && r.Scenario == row.Scenario && r.Id != row.Id);
            var number = (await lists.MaxAsync(r => r.VersionNo, c.Ct) ?? 0) + 1;
            // The earlier list ends first, so that a scenario never has two approved lists.
            if (await lists.SingleOrDefaultAsync(r => r.State == "APPROVED", c.Ct) is { } before)
            {
                before.State = "SUPERSEDED"; before.Revision++; before.SavedAt = c.Now; Record(c.Db, before, "SUPERSEDE", c.Actor.Id, null, c.Now); await c.Db.SaveChangesAsync(c.Ct);
            }
            row.VersionNo = number;
        }
        if (row.Kind == SafetyRecordPolicy.Drill) row.DrilledOn = cmd.Action == "ACCEPT" && SafetyRecordPolicy.Counts(content.Drill) ? DateOnly.FromDateTime(content.Drill!.EndedAt!.Value.UtcDateTime) : null;
        row.State = step.To; row.Revision++; row.SavedAt = c.Now; Record(c.Db, row, cmd.Action, c.Actor.Id, cmd.Reason, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // Accounts of the company by role; CanOwn = may work on a shore support request of this vessel.
    private static SafetyPersonDto[] People(HttpContext h, Guid tenant, Vessel vessel) => SafetyEventFileEndpoints.Accounts(h, tenant, vessel, a => Has(a, SafetyRecordPolicy.SupportPermission) && Reads(a, SafetyRecordPolicy.Support));

    private static async Task<SafetyRecordDto[]> Dtos(HttpContext h, PoseidonDbContext db, TrustedActor a, SafetyRecord[] rows, bool history, CancellationToken ct)
    {
        var authors = await Authors(db, rows, ct); var now = RiskCommands.Now(h); var reason = new string('x', 10); var result = new List<SafetyRecordDto>();
        foreach (var r in rows)
        {
            var content = Content(r); var reporter = r.Kind == SafetyRecordPolicy.Support ? await Reporter(db, r.Id, ct) : null; var leads = r.State is "IN_REVIEW" or "REVIEWED" && await Leads(db, r, content, a.Id, ct);
            var steps = SafetyRecordPolicy.Steps.Where(s => s.Kind == r.Kind && s.From == r.State && Holds(h, a, r.VesselId, s) && SafetyRecordPolicy.Take(s, reason, a.Id, [.. authors[r.Id]], reporter, r.AssigneeId) == null &&
                !(leads && s.Right == SafetyRecordPolicy.Reviewer)).Select(s => s.Action).ToArray();
            var next = r.State switch { "DRAFT" or "EXECUTED" => "SUBMIT", "PLANNED" => "EXECUTE", "IN_REVIEW" => r.Kind == SafetyRecordPolicy.Drill ? "ACCEPT" : "APPROVE", _ => null };
            result.Add(new(r.Id, r.VesselId, r.Kind, r.Scenario, r.State, r.Revision, r.Version, r.Hash, content, r.VersionNo, r.DrilledOn, r.AssigneeId, r.DecisionId, r.CreatedBy, r.CreatedAt, r.SavedAt,
                next == null ? [] : SafetyRecordPolicy.Missing(r.Kind, next, content, now), steps, SafetyRecordPolicy.Editable(r.Kind, r.State) && Writes(a, r.VesselId, r.Kind),
                !history ? null : await db.SafetyRecordRevisions.AsNoTracking().Where(v => v.RecordId == r.Id).OrderByDescending(v => v.Revision).Take(200).Select(v => new SafetyRecordHistoryDto(v.Revision, v.Action, v.State, v.ActorId, v.Reason, v.SavedAt)).ToArrayAsync(ct)));
        }
        return [.. result];
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query", id);
        var a = RiskCommands.Actor(h); if (!Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied", id);
        var row = await RiskCommands.Vessels(db, a, vessel).AnyAsync(ct) ? await db.SafetyRecords.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.VesselId == vessel, ct) : null;
        if (row == null || !Reads(a, row.Kind)) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        var dto = (await Dtos(h, db, a, [row], true, ct))[0];
        await RiskCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var offset = 0;
        if (!RiskCommands.Query(h, true, out var vessel, ["area", "offset", "from", "to"]) || h.Request.Query["area"].ToString() is not (Emergency or DepartureArea) || h.Request.Query.ContainsKey("offset") &&
            (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        var area = h.Request.Query["area"].ToString();
        // The departure screen shows the information of its own window, and the drafts that have no window yet (QA FIELDS-SAFETY L7).
        static bool Day(HttpContext h, string key, out DateOnly day) => DateOnly.TryParseExact(h.Request.Query[key].ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
        (DateOnly From, DateOnly To)? window = null;
        if (h.Request.Query.ContainsKey("from") || h.Request.Query.ContainsKey("to"))
        {
            if (area != DepartureArea || !Day(h, "from", out var first) || !Day(h, "to", out var last) || last < first) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
            window = (first, last);
        } var kinds = area == Emergency ? SafetyRecordPolicy.EmergencyKinds : [SafetyRecordPolicy.Departure];
        var a = RiskCommands.Actor(h); if (!Reads(a, kinds[0]) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        var ship = await RiskCommands.Vessels(db, a, vessel).SingleOrDefaultAsync(ct); if (ship == null) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found");
        var now = RiskCommands.Now(h); string[] done = ["SUPERSEDED", "WITHDRAWN", "REVIEWED", "CANCELLED", "COMPLETED", "ACKNOWLEDGED"];
        // Open work first, then the newest records.
        var ordered = db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == vessel && kinds.Contains(r.Kind)).OrderBy(r => done.Contains(r.State) ? 1 : 0).ThenByDescending(r => r.SavedAt).ThenBy(r => r.Id);
        var rows = window is not { } w ? await ordered.Skip(offset).Take(Page + 1).ToArrayAsync(ct) :
            [.. (await ordered.Take(WindowScan).ToArrayAsync(ct)).Where(r => Content(r).Departure is not { WindowFrom: { } from, WindowTo: { } to } || from <= w.To && to >= w.From).Skip(offset).Take(Page + 1)];
        var rule = area == Emergency ? await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Drills, ct) : null;
        var dto = new SafetyRecordPageDto(vessel, area, await Dtos(h, db, a, [.. rows.Take(Page)], false, ct), offset, rows.Length > Page, area == Emergency ? await Scenarios(db, vessel, rule, DateOnly.FromDateTime(now.UtcDateTime), ct) : [], rule?.Revision,
            area == Emergency ? await Decision(h, db, a, vessel, ct) : null, People(h, a.TenantId, ship), [.. kinds.Where(k => Writes(a, vessel, k) && (k != SafetyRecordPolicy.Acknowledgement || HumanMembership.Is(h, a)))], now);
        await RiskCommands.Audit(h, ReadAction, "Success", vessel);
        return Results.Json(dto, RiskCommands.Json);
    }

    // 61.02 §10 and §25: one line per scenario, read from the approved list, the reviewed drills and the interval of the company.
    private static async Task<SafetyScenarioDto[]> Scenarios(PoseidonDbContext db, Guid vessel, CompanyRule? rule, DateOnly today, CancellationToken ct)
    {
        var lists = await db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == SafetyRecordPolicy.Muster && (r.State == "APPROVED" || r.State == "IN_REVIEW")).Select(r => new { r.Id, r.Scenario, r.State, r.VersionNo }).ToArrayAsync(ct);
        var intervals = rule == null ? [] : CompanyRuleEndpoints.Content(rule).Items.Where(i => i.Area != null).ToDictionary(i => i.Area!, i => i.IntervalDays); var result = new List<SafetyScenarioDto>();
        foreach (var scenario in SafetyRecordPolicy.Scenarios)
        {
            var approved = lists.SingleOrDefault(l => l.Scenario == scenario && l.State == "APPROVED");
            var last = await db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == SafetyRecordPolicy.Drill && r.Scenario == scenario && r.DrilledOn != null).OrderByDescending(r => r.DrilledOn).ThenByDescending(r => r.SavedAt).FirstOrDefaultAsync(ct);
            var drill = last == null ? null : Content(last).Drill; var due = SafetyRecordPolicy.Due(last?.DrilledOn, intervals.GetValueOrDefault(scenario), today);
            // The last drill counts for the approved list only when it was held on it; a critical finding stays open until its safety event is closed.
            var onList = drill == null || approved != null && DailyReferencePin.TryParse(drill.MusterList, out var used) && used.Id == approved.Id; var critical = false;
            // NP-01 safety QA7: a closure that waits for a second person is no closure (ReadinessEasing.ClosedEvents).
            var findings = drill?.Findings.Where(f => f.Criticality == "CRITICAL").Select(f => DailyReferencePin.TryParse(f.SafetyEvent, out var ev) ? ev.Id : (Guid?)null).ToArray() ?? [];
            if (findings.Length > 0) { var closed = await ReadinessEasing.ClosedEvents(db, vessel, [.. findings.OfType<Guid>()], ct); critical = findings.Any(f => f is not { } id || !closed.Contains(id)); }
            result.Add(new(scenario, SafetyRecordPolicy.Status(approved != null, lists.Any(l => l.Scenario == scenario && l.State == "IN_REVIEW"), due.State,
                drill != null && (drill.Result != "MET" || drill.Equipment.Any(e => e.Result != "PASS") || critical), onList),
                approved?.Id, approved?.VersionNo, last?.DrilledOn, drill?.Result, intervals.GetValueOrDefault(scenario), due.State, due.Date));
        }
        return [.. result];
    }

    // The latest decision of the Master and whether the DPA has seen it. An acknowledgement approves nothing and changes no decision.
    internal static async Task<SafetyDecisionDto?> Decision(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct)
    {
        if (!DepartureAuthorities.CanRead(a) || !Reads(a, SafetyRecordPolicy.Acknowledgement)) return null;
        var d = await db.DepartureDecisions.AsNoTracking().Where(d => d.VesselId == vessel).OrderByDescending(d => d.Sequence).FirstOrDefaultAsync(ct); if (d == null) return null;
        var seen = await db.SafetyRecords.AsNoTracking().Where(r => r.DecisionId == d.Id).Select(r => new { r.CreatedBy, r.CreatedAt }).SingleOrDefaultAsync(ct);
        return new(d.Id, d.Decision, d.RecordedAt, d.WindowFrom, d.WindowTo, seen == null && d.ActorId != a.Id && Writes(a, vessel, SafetyRecordPolicy.Acknowledgement) && HumanMembership.Is(h, a), seen?.CreatedBy, seen?.CreatedAt);
    }
}
