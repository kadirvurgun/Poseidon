using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugWeatherCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid JobId, [property: JsonRequired] TugWeatherInputs Inputs) { public override string ToString() => nameof(TugWeatherCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugWeatherCorrectCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] TugWeatherInputs Inputs, [property: JsonRequired] string Reason) { public override string ToString() => nameof(TugWeatherCorrectCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugWeatherWithdrawCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason) { public override string ToString() => nameof(TugWeatherWithdrawCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugWeatherWithdrawDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason) { public override string ToString() => nameof(TugWeatherWithdrawDecisionCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugWeatherReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason) { public override string ToString() => nameof(TugWeatherReviewCommand); }

// A withdrawal that somebody asked for and nobody has decided yet; the record counts as before. CanConfirm: a person who neither asked nor wrote the record.
public sealed record TugWeatherWithdrawalDto(Guid ActorId, string Reason, DateTimeOffset RequestedAt, bool CanConfirm, bool CanRefuse);
public sealed record TugWeatherHistoryDto(long Revision, string Action, string State, Guid? ActorId, string? Reason, DateTimeOffset SavedAt, TugWeatherInputs Inputs);
// CreatedBy and ActorId: null only for the FICTIONAL example, which no person wrote (U-19).
// BoundArea and CurrentRequest: the operation area the record was written for, and whether the request still has the same revision and area. Otherwise it does not count.
// Fresh: null without an approved limit setting, because only the company says how old a record may be.
public sealed record TugWeatherDto(Guid Id, Guid VesselId, string VesselName, Guid JobId, string? JobType, string? OperationArea, string State, long Revision, uint Version, TugWeatherInputs Inputs,
    Guid? CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset SavedAt, bool? Fresh, bool CanWrite, bool CanReview, string? BoundArea, bool CurrentRequest, TugWeatherHistoryDto[]? History, TugWeatherWithdrawalDto? Withdrawal = null);
public sealed record TugWeatherJobDto(Guid Id, Guid VesselId, string VesselName, string? JobType, string? OperationArea, DateTimeOffset? RequestedStart, DateTimeOffset? RequestedEnd, bool CanWrite);
// Filled for one chosen request: the same check that the preparation page shows, over the planned window of each proposal.
public sealed record TugWeatherAssessmentDto(Guid AssignmentId, Guid TugId, DateTimeOffset From, DateTimeOffset To, string Result, string[] Reasons);
public sealed record TugWeatherPageDto(TugWeatherDto[] Items, int Offset, int Limit, int Total, TugWeatherJobDto[] Jobs, bool JobsTruncated, long? LimitRule, int? MaximumAgeMinutes, int? ObservationAgeMinutes, int? StartWithinMinutes, TugWeatherAssessmentDto[] Assessments, DateTimeOffset AsOf);

// NP-02. Weather observations and forecasts that a person writes down for a towage request. Nothing here fetches weather, gives a GO or changes a limit.
public static class TugWeatherEndpoints
{
    private const string ReadAction = "TugWeatherRead", Command = "TugWeatherCommand";
    private const int JobMax = 500;
    private static readonly string[] Sorts = ["validFrom", "-validFrom", "issuedAt", "-issuedAt", "source", "-source", "location", "-location"];

    public static void MapTugWeather(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tug-weather").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("TugWeatherList").Produces<TugWeatherPageDto>();
        g.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("TugWeatherDetail").Produces<TugWeatherDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => Write<TugWeatherCreateCommand>(h, db, "TugWeatherCreate", null, c => c.Id, Create)).WithName("TugWeatherCreate")
            .Accepts<TugWeatherCreateCommand>("application/json").Produces<TugWeatherDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/corrections", (Guid id, HttpContext h, PoseidonDbContext db) => Write<TugWeatherCorrectCommand>(h, db, "TugWeatherCorrect", id, _ => id, Correct)).WithName("TugWeatherCorrect")
            .Accepts<TugWeatherCorrectCommand>("application/json").Produces<TugWeatherDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/review", (Guid id, HttpContext h, PoseidonDbContext db) => Write<TugWeatherReviewCommand>(h, db, "TugWeatherReview", id, _ => id, c => Review(c, h))).WithName("TugWeatherReview")
            .Accepts<TugWeatherReviewCommand>("application/json").Produces<TugWeatherDto>();
        g.MapPost("/{id:guid}/withdraw", (Guid id, HttpContext h, PoseidonDbContext db) => Write<TugWeatherWithdrawCommand>(h, db, "TugWeatherWithdraw", id, _ => id, Withdraw)).WithName("TugWeatherWithdraw")
            .Accepts<TugWeatherWithdrawCommand>("application/json").Produces<TugWeatherDto>();
        g.MapPost("/{id:guid}/withdraw/decision", (Guid id, HttpContext h, PoseidonDbContext db) => Write<TugWeatherWithdrawDecisionCommand>(h, db, "TugWeatherWithdrawDecide", id, _ => id, c => DecideWithdrawal(c, h))).WithName("TugWeatherWithdrawDecide")
            .Accepts<TugWeatherWithdrawDecisionCommand>("application/json").Produces<TugWeatherDto>();
    }

    private static Task<IResult> Write<T>(HttpContext h, PoseidonDbContext db, string operation, Guid? id, Func<T, Guid?> resource, Func<RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
        RiskCommands.Run(h, db, operation, Command, true, id, null, (a, v) => TugReadinessHttp.Write(a, v!.Value), resource, apply, async (d, a, vessel, rid, ct) =>
            await d.TugWeatherRecords.AsNoTracking().SingleOrDefaultAsync(r => r.Id == rid && r.VesselId == vessel, ct) is { } row ? (await Dtos(h, d, a, [row], true, ct))[0] : null);

    private static async Task<RiskOutcome> Create(RiskContext<TugWeatherCreateCommand> c)
    {
        var cmd = c.Command;
        if (cmd.Id == Guid.Empty || cmd.JobId == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        if (TugWeatherPolicy.Invalid(cmd.Inputs, c.Now) is { Length: > 0 } invalid) return RiskOutcome.Fail(422, "weather_record_invalid", invalid);
        var job = await c.Db.TugJobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == cmd.JobId && j.VesselId == c.Vessel, c.Ct); if (job == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (await c.Db.TugWeatherRecords.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var row = new TugWeatherRecord { TenantId = c.Actor.TenantId, VesselId = c.Vessel!.Value, Id = cmd.Id, JobId = cmd.JobId, JobRevision = job.Revision, OperationArea = job.OperationArea, CreatedBy = c.Actor.Id, CreatedAt = c.Now, SavedAt = c.Now };
        row.Apply(cmd.Inputs); c.Db.TugWeatherRecords.Add(row); c.Db.TugWeatherRevisions.Add(row.Snapshot("CREATE", c.Actor.Id, null));
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<RiskOutcome> Change<T>(RiskContext<T> c, uint expected, string reason, string action, Func<TugWeatherRecord, TugWeatherRevision[], Task<string?>>? before = null)
    {
        if (!RiskPolicy.Reason(reason)) return RiskOutcome.Fail(400, "invalid_reason");
        var row = await c.Db.TugWeatherRecords.SingleOrDefaultAsync(r => r.Id == c.RouteId && r.VesselId == c.Vessel, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != expected) return RiskOutcome.Fail(409, "version_conflict");
        var history = await c.Db.TugWeatherRevisions.AsNoTracking().Where(r => r.RecordId == row.Id).OrderBy(r => r.Revision).ToArrayAsync(c.Ct);
        // A withdrawal that somebody asked for is decided first.
        if (row.State == TugWeatherPolicy.Withdrawn || (history[^1].Action == TugWeatherPolicy.RequestWithdrawal) != (action is "WITHDRAW" or TugWeatherPolicy.RefuseWithdrawal)) return RiskOutcome.Fail(409, "invalid_state");
        var removes = await RemovesAdverse(c.Db, row, history, action, c.Ct);
        if (before != null && await before(row, history) is { } failure) return RiskOutcome.Fail(failure switch { "invalid_request" => 400, "separation_of_duties" => 403, _ => 409 }, failure);
        row.State = TugWeatherPolicy.After(action, row.State); row.Revision++; row.SavedAt = c.Now; c.Db.TugWeatherRevisions.Add(row.Snapshot(action, c.Actor.Id, reason, removes));
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    // Whether the step takes away, or helps to take away, a statement about weather beyond the approved limits. Without a limit or a value nobody can say that it does not.
    private static async Task<bool> RemovesAdverse(PoseidonDbContext db, TugWeatherRecord row, TugWeatherRevision[] history, string action, CancellationToken ct)
    {
        var standing = RecordedTugWeatherSource.Standing(history); var verified = standing.Where(s => s.Action == "VERIFY").ToArray();
        // A withdrawal takes everything that stands. A correction takes the verified statement away, and so does the person who verifies the corrected one.
        var taken = action switch { TugWeatherPolicy.RequestWithdrawal or "WITHDRAW" => standing, "CORRECT" => verified, "VERIFY" when standing.Length > 1 => verified, _ => [] };
        if (taken.Length == 0) return false;
        var type = await db.TugJobs.AsNoTracking().Where(j => j.Id == row.JobId && j.VesselId == row.VesselId).Select(j => j.JobType).SingleOrDefaultAsync(ct); var limits = type == null ? null : (await TugWeatherReader.Rule(db, ct))?.Limits.GetValueOrDefault(type);
        return taken.Any(s => TugWeatherPolicy.Adverse(s.Inputs(), limits));
    }
    private static async Task<RiskOutcome> Correct(RiskContext<TugWeatherCorrectCommand> c) => TugWeatherPolicy.Invalid(c.Command.Inputs, c.Now) is { Length: > 0 } invalid ? RiskOutcome.Fail(422, "weather_record_invalid", invalid) :
        await Change(c, c.Command.ExpectedVersion, c.Command.Reason, "CORRECT", async (r, _) =>
        {
            // A corrected record is written for the request as it is now, and waits for another person again.
            var job = await c.Db.TugJobs.AsNoTracking().SingleAsync(j => j.Id == r.JobId && j.VesselId == r.VesselId, c.Ct); r.Apply(c.Command.Inputs); r.JobRevision = job.Revision; r.OperationArea = job.OperationArea; return null;
        });
    // 60.02 paragraph 180: an independent person compares the record with the source it names. The reason says how it was checked, or what is wrong.
    private static async Task<RiskOutcome> Review(RiskContext<TugWeatherReviewCommand> c, HttpContext h) => !CertificateRenewalEndpoints.Human(h, c.Actor) ? RiskOutcome.Fail(403, "human_actor_required") :
        c.Command.Decision is not ("VERIFY" or "RETURN") ? RiskOutcome.Fail(400, "invalid_request") : await Change(c, c.Command.ExpectedVersion, c.Command.Reason, c.Command.Decision, async (r, history) =>
            TugWeatherPolicy.Review(r.State, c.Command.Decision, c.Actor.Id, await PersonAccounts.Own(c.Db, c.Actor.Id, Writers(history), c.Ct)) ??
            (c.Command.Decision == "VERIFY" ? await Distinct(c.Db, c.Actor.Id, Writers(history), c.Ct) : null));
    // One person only asks for it, also for a record that nobody verified: until another person has decided, everything counts as before.
    private static Task<RiskOutcome> Withdraw(RiskContext<TugWeatherWithdrawCommand> c) => Change(c, c.Command.ExpectedVersion, c.Command.Reason, TugWeatherPolicy.RequestWithdrawal);
    private static async Task<RiskOutcome> DecideWithdrawal(RiskContext<TugWeatherWithdrawDecisionCommand> c, HttpContext h) => !CertificateRenewalEndpoints.Human(h, c.Actor) ? RiskOutcome.Fail(403, "human_actor_required") :
        c.Command.Decision is not ("CONFIRM" or "REFUSE") ? RiskOutcome.Fail(400, "invalid_request") : await Change(c, c.Command.ExpectedVersion, c.Command.Reason, c.Command.Decision == "CONFIRM" ? "WITHDRAW" : TugWeatherPolicy.RefuseWithdrawal,
            async (_, history) => TugWeatherPolicy.Withdrawal(history[^1].Action, history[^1].ActorId, c.Command.Decision, c.Actor.Id, await PersonAccounts.Own(c.Db, c.Actor.Id, [history[^1].ActorId, .. Writers(history)], c.Ct)) ??
                (c.Command.Decision == "CONFIRM" ? await Distinct(c.Db, c.Actor.Id, [history[^1].ActorId, .. Writers(history)], c.Ct) : null));
    // NP-02 QA5: the verifier or confirmer and every writer and requester must be resolved to persons (PersonAccounts.Distinct); the database trigger says the same.
    private static async Task<string?> Distinct(PoseidonDbContext db, Guid actor, Guid[] involved, CancellationToken ct) =>
        await PersonAccounts.Distinct(db, actor, [.. involved.Select(i => (Guid?)i)], ct) is { } refusal ? (refusal == PersonAccounts.SamePerson ? "separation_of_duties" : refusal) : null;
    private static Guid[] Writers(TugWeatherRevision[] history) => [.. history.Where(r => TugWeatherPolicy.Authored(r.Action)).Select(r => r.ActorId).Distinct()];
    private static async Task<Dictionary<Guid, Guid[]>> Authors(PoseidonDbContext db, Guid[] ids, CancellationToken ct) => (await db.TugWeatherRevisions.AsNoTracking().Where(r => ids.Contains(r.RecordId) && (r.Action == "CREATE" || r.Action == "CORRECT"))
        .Select(r => new { r.RecordId, r.ActorId }).Distinct().ToArrayAsync(ct)).GroupBy(r => r.RecordId).ToDictionary(g => g.Key, g => g.Select(r => r.ActorId).ToArray());

    private static Guid[] Mine(Guid[] writers, Guid[] self, Guid actor) => [.. writers.Select(w => self.Contains(w) ? actor : w)];
    private static Guid? Writer(Guid id) => id == Guid.Empty ? null : id;
    private static async Task<TugWeatherDto[]> Dtos(HttpContext h, PoseidonDbContext db, TrustedActor a, TugWeatherRecord[] rows, bool history, CancellationToken ct)
    {
        if (rows.Length == 0) return [];
        var ids = rows.Select(r => r.Id).ToArray(); var jobIds = rows.Select(r => r.JobId).Distinct().ToArray(); var vessels = rows.Select(r => r.VesselId).Distinct().ToArray();
        var rule = await TugWeatherReader.Rule(db, ct); var now = RiskCommands.Now(h);
        var jobs = await db.TugJobs.AsNoTracking().Where(j => jobIds.Contains(j.Id)).Select(j => new { j.Id, j.JobType, j.OperationArea, j.Revision }).ToDictionaryAsync(j => j.Id, ct); var authors = await Authors(db, ids, ct); var self = await PersonAccounts.All(db, a.Id, ct); var human = CertificateRenewalEndpoints.Human(h, a);
        var names = await TugReadinessHttp.Tugs(db, a).AsNoTracking().Where(v => vessels.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
        var past = history ? await db.TugWeatherRevisions.AsNoTracking().Where(r => ids.Contains(r.RecordId)).OrderByDescending(r => r.Revision).Take(200).ToArrayAsync(ct) : [];
        var asked = await (from r in db.TugWeatherRecords.AsNoTracking() join v in db.TugWeatherRevisions.AsNoTracking() on new { RecordId = r.Id, r.Revision } equals new { v.RecordId, v.Revision }
            where ids.Contains(r.Id) && v.Action == TugWeatherPolicy.RequestWithdrawal select v).ToDictionaryAsync(v => v.RecordId, ct);
        return [.. rows.Select(r => {
            var pending = asked.GetValueOrDefault(r.Id);
            var job = jobs.GetValueOrDefault(r.JobId); var live = r.State != TugWeatherPolicy.Withdrawn; var may = live && TugReadinessHttp.Write(a, r.VesselId); var write = may && pending == null;
            return new TugWeatherDto(r.Id, r.VesselId, names.GetValueOrDefault(r.VesselId, ""), r.JobId, job?.JobType, job?.OperationArea, r.State, r.Revision, r.Version, r.Inputs(), Writer(r.CreatedBy), r.CreatedAt, r.SavedAt,
                rule == null || !live ? null : r.Kind == TugWeatherPolicy.Observation ? now - r.ValidTo <= TimeSpan.FromMinutes(rule.ObservationAgeMinutes) : now - r.IssuedAt <= TimeSpan.FromMinutes(rule.MaximumAgeMinutes), write,
                write && human && TugWeatherPolicy.Review(r.State, "VERIFY", a.Id, Mine(authors.GetValueOrDefault(r.Id) ?? [], self, a.Id)) == null, r.OperationArea, job != null && job.Revision == r.JobRevision && job.OperationArea == r.OperationArea,
                history ? [.. past.Where(p => p.RecordId == r.Id).Select(p => new TugWeatherHistoryDto(p.Revision, p.Action, p.State, Writer(p.ActorId), p.Reason, p.SavedAt, p.Inputs()))] : null,
                pending == null ? null : new(pending.ActorId, pending.Reason!, pending.SavedAt, may && human && TugWeatherPolicy.Withdrawal(pending.Action, pending.ActorId, "CONFIRM", a.Id, Mine([pending.ActorId, .. authors.GetValueOrDefault(r.Id) ?? []], self, a.Id)) == null, may && human));
        })];
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query", id);
        var a = RiskCommands.Actor(h); if (a?.CanReadTug != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied", id);
        var row = await TugReadinessHttp.Tugs(db, a).AnyAsync(v => v.Id == vessel, ct) ? await db.TugWeatherRecords.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.VesselId == vessel, ct) : null;
        if (row == null) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        var dto = (await Dtos(h, db, a, [row], true, ct))[0];
        await RiskCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }

    // Every tug the person may see; vessel, job, kind, state and q narrow the list.
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var query = h.Request.Query;
        int offset = 0, limit = 50; Guid vessel = Guid.Empty, job = Guid.Empty;
        bool Number(string key, int max, ref int value) => !query.ContainsKey(key) || int.TryParse(query[key], NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= max;
        bool Id(string key, ref Guid value) => !query.ContainsKey(key) || Guid.TryParseExact(query[key], "D", out value) && value != Guid.Empty;
        bool One(string key, string[] allowed) => !query.ContainsKey(key) || allowed.Contains(query[key].ToString(), StringComparer.Ordinal);
        if (query.Any(q => q.Value.Count != 1 || q.Key is not ("vessel" or "job" or "kind" or "state" or "q" or "sort" or "offset" or "limit")) ||
            !Number("offset", 100000, ref offset) || !Number("limit", 200, ref limit) || limit < 1 || !Id("vessel", ref vessel) || !Id("job", ref job) ||
            !One("kind", TugWeatherPolicy.Kinds) || !One("state", TugWeatherPolicy.States) || !One("sort", Sorts) || query["q"].ToString().Length > 200)
            return await RiskCommands.Fail(h, ReadAction, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (a?.CanReadTug != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, ReadAction, 403, "permission_denied");
        var tugs = TugReadinessHttp.Tugs(db, a).AsNoTracking(); if (vessel != Guid.Empty) tugs = tugs.Where(v => v.Id == vessel);
        if (vessel != Guid.Empty && !await tugs.AnyAsync(ct)) return await RiskCommands.Fail(h, ReadAction, 404, "resource_not_found", vessel);
        var rows = db.TugWeatherRecords.AsNoTracking().Where(r => tugs.Any(v => v.Id == r.VesselId));
        if (job != Guid.Empty) rows = rows.Where(r => r.JobId == job);
        if (query["kind"].ToString() is { Length: > 0 } kind) rows = rows.Where(r => r.Kind == kind);
        if (query["state"].ToString() is { Length: > 0 } state) rows = rows.Where(r => r.State == state);
        if (query["q"].ToString().Trim().ToLowerInvariant() is { Length: > 0 } text) rows = rows.Where(r => r.Source.ToLower().Contains(text) || r.Location.ToLower().Contains(text));
        var total = await rows.CountAsync(ct);
        var ordered = query["sort"].ToString() switch
        {
            "validFrom" => rows.OrderBy(r => r.ValidFrom), "issuedAt" => rows.OrderBy(r => r.IssuedAt), "-issuedAt" => rows.OrderByDescending(r => r.IssuedAt), "source" => rows.OrderBy(r => r.Source),
            "-source" => rows.OrderByDescending(r => r.Source), "location" => rows.OrderBy(r => r.Location), "-location" => rows.OrderByDescending(r => r.Location), _ => rows.OrderByDescending(r => r.ValidFrom)
        };
        var page = await Dtos(h, db, a, await ordered.ThenBy(r => r.Id).Skip(offset).Take(limit).ToArrayAsync(ct), false, ct);
        var jobs = await db.TugJobs.AsNoTracking().Where(j => tugs.Any(v => v.Id == j.VesselId) && (job == Guid.Empty || j.Id == job)).OrderByDescending(j => j.RequestedStart != null).ThenByDescending(j => j.RequestedStart).ThenBy(j => j.Id).Take(JobMax + 1).ToArrayAsync(ct);
        var names = await tugs.ToDictionaryAsync(v => v.Id, v => v.Name, ct); var now = RiskCommands.Now(h); var rule = await TugWeatherReader.Rule(db, ct); var assessments = new List<TugWeatherAssessmentDto>();
        if (job != Guid.Empty && jobs.SingleOrDefault() is { } chosen)
            foreach (var p in await db.TugAssignmentProposals.AsNoTracking().Where(p => p.JobId == job && p.State == TugAssignmentWorkflow.Proposed && tugs.Any(v => v.Id == p.VesselId)).OrderBy(p => p.PlannedStart).ThenBy(p => p.Id).Take(50).ToArrayAsync(ct))
            {
                var checks = await TugWeatherReader.Checks(h, db, a, chosen, p.TugId, p.PlannedStart, p.PlannedEnd, now, ct);
                var result = checks.Any(c => c.Result == TugReadinessEngine.Fail) ? TugReadinessEngine.Fail : checks.Any(c => c.Result != TugReadinessEngine.Pass) ? TugReadinessEngine.Unknown : TugReadinessEngine.Pass;
                assessments.Add(new(p.Id, p.TugId, p.PlannedStart, p.PlannedEnd, result, [.. checks.Select(c => c.Reason).Distinct()]));
            }
        await RiskCommands.Audit(h, ReadAction, "Success", vessel == Guid.Empty ? null : vessel);
        return Results.Json(new TugWeatherPageDto(page, offset, limit, total,
            [.. jobs.Take(JobMax).Select(j => new TugWeatherJobDto(j.Id, j.VesselId, names.GetValueOrDefault(j.VesselId, ""), j.JobType, j.OperationArea, j.RequestedStart, j.RequestedEnd, TugReadinessHttp.Write(a, j.VesselId)))],
            jobs.Length > JobMax, rule?.Revision, rule?.MaximumAgeMinutes, rule?.ObservationAgeMinutes, rule?.StartWithinMinutes, [.. assessments], now), RiskCommands.Json);
    }
}
