using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Id of a new job is chosen by the client. ExpectedVersion is null for a new job and the read revision of the job for a change.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenanceJobSaveCommand([property: JsonRequired] Guid Id, long? ExpectedVersion, string? Code, string? Title, [property: JsonRequired] MaintenanceJobDetails Details);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenanceJobDecisionCommand([property: JsonRequired] long ExpectedVersion, [property: JsonRequired] string Action, [property: JsonRequired] string Reason);
// InForce is the published revision that applies now. It stays in force while a newer draft is written, until another person publishes that draft or retires the job.
public sealed record MaintenanceJobInForce(long Revision, MaintenanceJobDetails Details, DateTimeOffset SavedAt);
public sealed record MaintenanceJobCard(Guid Id, string Code, string Title, long Revision, string State, MaintenanceJobDetails Details, string[] Missing, string Provenance, DateTimeOffset? SavedAt, bool CanDecide, MaintenanceJobInForce? InForce,
    Guid VesselId, string VesselCode, string VesselName);
// OP-02: VesselId is the filter: null when the pool of every vessel in scope is read. Vessels names the reader's vessels with the create predicate
// of a job per vessel; Coverage says when they were cut. CanWrite is then "on some vessel"; whether a job may be written is decided per vessel.
public sealed record MaintenanceJobPool(Guid? VesselId, MaintenanceJobCard[] Items, bool CanWrite, bool HasMore, bool CanReadHistory, OperationVesselDto[] Vessels, string[] Coverage);
// State: DRAFT | PUBLISHED (in force) | SUPERSEDED (was in force) | RETIRED. By: the roles of the person, never an account id.
public sealed record MaintenanceJobHistoryEntry(long Revision, string Action, string State, MaintenanceJobDetails Details, string? Reason, string[] By, DateTimeOffset SavedAt);
public sealed record MaintenanceJobHistory(Guid VesselId, Guid JobId, MaintenanceJobHistoryEntry[] Items, bool HasMore);

// 13.05 job-pool with the job template of 59.04. The name of a job stays as it was declared; its content has append-only revisions.
// A person who did not write the content publishes it. A published job is a template: it releases no work and gives no permit.
public static class MaintenanceJobEndpoints
{
    private const string HistoryPermission = "maintenance.history.read", ReadAction = "MaintenanceJobRead", CommandAction = "MaintenanceJobCommand"; private const int Limit = 2000, HistoryLimit = 200;
    internal static bool CanRead(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains("maintenance.read") && a.Permissions.Contains("equipment.read");
    private static bool CanWrite(TrustedActor a, Guid vessel) => TechnicalEndpoints.Write(a, vessel, "maintenance");
    private static bool CanDecide(TrustedActor a, Guid vessel) => CanRead(a) && a.HasWriteAttribution && a.CanEditVessel(vessel) && a.Permissions.Contains(MaintenanceJobDetails.ApprovePermission);

    public static void MapMaintenanceJobs(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/pms/jobs").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("MaintenanceJobPool").Produces<MaintenanceJobPool>();
        g.MapGet("/{id:guid}/history", (Guid id, HttpContext h, PoseidonDbContext db) => History(id, h, db)).WithName("MaintenanceJobHistory").Produces<MaintenanceJobHistory>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => TechnicalRecordCommands.Run<MaintenanceJobSaveCommand>(h, db, "MaintenanceJobContentSave", CommandAction, null, null, CanWrite, c => c.Id, c => Save(h, c), Read(h)))
            .WithName("MaintenanceJobContentSave").Accepts<MaintenanceJobSaveCommand>("application/json").Produces<MaintenanceJobCard>().Produces<TechnicalRecordFailure>(422);
        g.MapPost("/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => TechnicalRecordCommands.Run<MaintenanceJobDecisionCommand>(h, db, "MaintenanceJobDecision", CommandAction, id, null, CanDecide, _ => id, c => Decide(h, c), Read(h), humanOnly: true))
            .WithName("MaintenanceJobDecision").Accepts<MaintenanceJobDecisionCommand>("application/json").Produces<MaintenanceJobCard>().Produces<TechnicalRecordFailure>(422);
    }

    private static MaintenanceJobDetails Details(string json) => JsonSerializer.Deserialize<MaintenanceJobDetails>(json, TechnicalRecordCommands.Json) ?? throw new InvalidDataException("maintenance_job_unavailable");
    // Revision 1 is the declared name without content; each later revision is a row.
    internal static async Task<MaintenanceJobCard[]> Cards(PoseidonDbContext db, Guid vessel, Guid? id, CancellationToken ct, int? limit = null, int skip = 0)
    {
        var query = db.MaintenanceJobs.AsNoTracking().Where(j => j.VesselId == vessel && (id == null || j.Id == id)).OrderBy(j => j.Code).ThenBy(j => j.Id);
        var jobs = await (limit is { } top ? query.Skip(skip).Take(top) : query).ToArrayAsync(ct); var ids = jobs.Select(j => j.Id).ToArray();
        if (jobs.Length == 0) return [];
        var named = await db.Vessels.AsNoTracking().Where(v => v.Id == vessel).Select(v => new { v.Code, v.Name }).SingleAsync(ct);
        var heads = (await db.MaintenanceJobRevisions.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.JobId) &&
            !db.MaintenanceJobRevisions.Any(n => n.VesselId == r.VesselId && n.JobId == r.JobId && n.Revision > r.Revision)).ToArrayAsync(ct)).ToDictionary(r => r.JobId);
        // The last decision of a job: a publication without a later publication or retirement is in force.
        var published = (await db.MaintenanceJobRevisions.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.JobId) && r.State == MaintenanceJobDetails.Published &&
            !db.MaintenanceJobRevisions.Any(n => n.VesselId == r.VesselId && n.JobId == r.JobId && n.Revision > r.Revision && n.State != MaintenanceJobDetails.Draft)).ToArrayAsync(ct)).ToDictionary(r => r.JobId);
        return [.. jobs.Select(j => {
            var head = heads.GetValueOrDefault(j.Id); var details = head == null ? new() : Details(head.ContentJson); var state = head?.State ?? MaintenanceJobDetails.Draft;
            return new MaintenanceJobCard(j.Id, j.Code, j.Title, head?.Revision ?? 1, state, details, MaintenanceJobDetails.Missing(details), j.Provenance, head?.SavedAt, false,
                published.GetValueOrDefault(j.Id) is { } p ? new(p.Revision, Details(p.ContentJson), p.SavedAt) : null, vessel, named.Code, named.Name);
        })];
    }
    // The declared name of a job keeps no author. The audit of its creation does, and whoever declared a job is an author of it.
    private static IQueryable<AuditEvent> Declared(PoseidonDbContext db, Guid vessel, Guid[] jobs) => db.AuditEvents.AsNoTracking().Where(x => x.VesselId == vessel && x.EntityType == nameof(MaintenanceJob) && x.ActorType == "User" && x.ResourceId != null && jobs.Contains(x.ResourceId.Value));
    private static async Task<Guid[]> AuthoredBy(PoseidonDbContext db, Guid vessel, Guid actor, Guid[] jobs, CancellationToken ct)
    {
        var name = actor.ToString();
        return [.. await db.MaintenanceJobRevisions.AsNoTracking().Where(r => r.VesselId == vessel && jobs.Contains(r.JobId) && r.Action == "SAVE" && r.ActorId == actor).Select(r => r.JobId).Distinct().ToArrayAsync(ct),
            .. await Declared(db, vessel, jobs).Where(x => x.ActorId == name).Select(x => x.ResourceId!.Value).ToArrayAsync(ct)];
    }
    private static async Task<MaintenanceJobCard[]> Decidable(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, MaintenanceJobCard[] cards, CancellationToken ct)
    {
        if (cards.Length == 0 || !CanDecide(a, vessel) || !CertificateRenewalEndpoints.Human(h, a)) return cards;
        var own = await AuthoredBy(db, vessel, a.Id, [.. cards.Select(j => j.Id)], ct); return [.. cards.Select(j => j with { CanDecide = j.State != MaintenanceJobDetails.Retired && !own.Contains(j.Id) })];
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid, Guid, DateTimeOffset, CancellationToken, Task<object?>> Read(HttpContext h) => async (db, a, vessel, id, _, ct) =>
        (await Decidable(h, db, a, vessel, await Cards(db, vessel, id, ct), ct)).SingleOrDefault();

    // OP-02: vesselId is optional. Given, the pool of that vessel as before (400, 403, 404 in that order). Absent, the pools of every vessel
    // in the reader's scope one after another, in vessel-code order and by job code within a vessel, under the same bound of Limit cards.
    // Every card is read and decided exactly as in the pool of its own vessel.
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (actor, reach, failure) = await TechnicalRecordCommands.ListGate(h, db, ReadAction, CanRead); if (failure != null) return failure; var ct = h.RequestAborted; var a = actor!;
        var items = new List<MaintenanceJobCard>(); var more = false;
        foreach (var vessel in reach!.Ids)
        {
            var room = Limit - items.Count; var cards = await Cards(db, vessel, null, ct, room + 1);
            if (cards.Length > room) { more = true; cards = cards[..room]; }
            items.AddRange(await Decidable(h, db, a, vessel, cards, ct));
            if (more) break;
        }
        var vessels = OperationVesselList.Describe(reach.Scoped, v => CanWrite(a, v));
        await TechnicalRecordCommands.Audit(h, ReadAction, "Success", reach.Filter);
        return Results.Json(new MaintenanceJobPool(reach.Filter, [.. items], reach.Filter is { } f ? CanWrite(a, f) : vessels.Any(v => v.CanWrite), more,
            a.Permissions.Contains(HistoryPermission), vessels, reach.Coverage), TechnicalRecordCommands.Json);
    }

    private static async Task<IResult> History(Guid id, HttpContext h, PoseidonDbContext db)
    {
        // The same right as the history of a maintenance plan.
        var (_, vessel, failure) = await TechnicalRecordCommands.ReadGate(h, db, ReadAction, a => CanRead(a) && a!.Permissions.Contains(HistoryPermission)); if (failure != null) return failure; var ct = h.RequestAborted;
        if (!await db.MaintenanceJobs.AnyAsync(j => j.VesselId == vessel && j.Id == id, ct)) return await TechnicalRecordCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        var all = db.MaintenanceJobRevisions.AsNoTracking().Where(r => r.VesselId == vessel && r.JobId == id);
        var rows = await all.OrderByDescending(r => r.Revision).Take(HistoryLimit + 1).ToArrayAsync(ct);
        var decided = rows.Where(r => r.State != MaintenanceJobDetails.Draft).Select(r => (long?)r.Revision).Max();
        var items = rows.Take(HistoryLimit).Select(r => new MaintenanceJobHistoryEntry(r.Revision, r.Action, r.State == MaintenanceJobDetails.Published && r.Revision != decided ? MaintenanceJobDetails.Superseded : r.State,
            Details(r.ContentJson), r.Reason, WorkOrderExecutionEndpoints.Roles(h, db.TenantId, r.ActorId), r.SavedAt)).ToArray();
        await TechnicalRecordCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(new MaintenanceJobHistory(vessel, id, items, rows.Length > HistoryLimit), TechnicalRecordCommands.Json);
    }

    private static MaintenanceJobRevision Next(TechnicalContext<MaintenanceJobDecisionCommand> c, MaintenanceJobRevision head, string state) => new() { TenantId = head.TenantId, VesselId = head.VesselId, JobId = head.JobId, Revision = head.Revision + 1,
        Action = c.Command.Action, State = state, ContentJson = head.ContentJson, AuthorId = head.AuthorId, ActorId = c.Actor.Id, Reason = c.Command.Reason, SavedAt = c.Now };

    private static async Task<TechnicalOutcome> Save(HttpContext h, TechnicalContext<MaintenanceJobSaveCommand> c)
    {
        var cmd = c.Command; var (db, ct) = (c.Db, c.Ct);
        if (!MaintenanceJobDetails.Valid(cmd.Details)) return TechnicalOutcome.Fail(400, "validation_failed");
        var job = await db.MaintenanceJobs.AsNoTracking().SingleOrDefaultAsync(j => j.VesselId == c.Vessel && j.Id == cmd.Id, ct); long revision = 1; MaintenanceJobDetails before = new();
        if (job == null)
        {
            if (cmd.ExpectedVersion != null) return TechnicalOutcome.Fail(404, "resource_not_found");
            if (string.IsNullOrWhiteSpace(cmd.Code) || cmd.Code.Length > 64 || string.IsNullOrWhiteSpace(cmd.Title) || cmd.Title.Length > 200 || (cmd.Code + cmd.Title).Any(char.IsControl)) return TechnicalOutcome.Fail(400, "validation_failed");
            if (await db.MaintenanceJobs.AnyAsync(j => j.VesselId == c.Vessel && j.Code == cmd.Code, ct)) return TechnicalOutcome.Fail(409, "code_already_used");
            db.MaintenanceJobs.Add(new() { TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = cmd.Id, Code = cmd.Code, Title = cmd.Title });
        }
        else
        {
            // The declared name stays; a renamed job is a new job.
            if (cmd.Code != null || cmd.Title != null) return TechnicalOutcome.Fail(400, "validation_failed");
            var head = await db.MaintenanceJobRevisions.AsNoTracking().Where(r => r.VesselId == c.Vessel && r.JobId == cmd.Id).OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
            revision = head?.Revision ?? 1; if (cmd.ExpectedVersion != revision) return TechnicalOutcome.Fail(409, "version_conflict");
            if (head?.State == MaintenanceJobDetails.Retired) return TechnicalOutcome.Fail(409, "invalid_state");
            if (head != null) before = Details(head.ContentJson);
        }
        // A new link is checked with the rights of this person; a link saved before stays what it was.
        var references = DailyOperationsEndpoints.References(h); var known = before.Links().ToHashSet(); var context = new DailyReferenceContext(db, c.Actor, c.Vessel, "Job", c.Now);
        foreach (var link in cmd.Details.Links().Where(l => !known.Contains(l)))
            if ((await references.Describe(context, link.Field, new("Known", link.Pin), ct)).State != "Current") return TechnicalOutcome.Fail(400, "linked_resource_unavailable", field: link.Field);
        db.MaintenanceJobRevisions.Add(new() { TenantId = c.Actor.TenantId, VesselId = c.Vessel, JobId = cmd.Id, Revision = revision + 1, Action = "SAVE", State = MaintenanceJobDetails.Draft,
            ContentJson = JsonSerializer.Serialize(cmd.Details, TechnicalRecordCommands.Json), AuthorId = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now });
        await db.SaveChangesAsync(ct);
        return TechnicalOutcome.Ok(cmd.Id, revision + 1);
    }

    private static async Task<TechnicalOutcome> Decide(HttpContext h, TechnicalContext<MaintenanceJobDecisionCommand> c)
    {
        var cmd = c.Command;
        if (cmd.Action is not ("PUBLISH" or "RETIRE") || string.IsNullOrWhiteSpace(cmd.Reason) || cmd.Reason.Length > 1000 || cmd.Reason.Any(x => char.IsControl(x) && x is not ('\r' or '\n' or '\t'))) return TechnicalOutcome.Fail(400, "validation_failed");
        var head = await c.Db.MaintenanceJobRevisions.AsNoTracking().Where(r => r.VesselId == c.Vessel && r.JobId == c.RouteId).OrderByDescending(r => r.Revision).FirstOrDefaultAsync(c.Ct);
        if (head == null)
        {
            if (!await c.Db.MaintenanceJobs.AnyAsync(j => j.VesselId == c.Vessel && j.Id == c.RouteId, c.Ct)) return TechnicalOutcome.Fail(404, "resource_not_found");
            // A job that was only declared has no content: it cannot be published, but it can be retired. An import has no person as its author.
            var declarer = await Declared(c.Db, c.Vessel, [c.RouteId!.Value]).OrderBy(x => x.OccurredAt).Select(x => x.ActorId).FirstOrDefaultAsync(c.Ct);
            head = new() { TenantId = c.Actor.TenantId, VesselId = c.Vessel, JobId = c.RouteId!.Value, Revision = 1, AuthorId = Guid.TryParse(declarer, out var author) ? author : Guid.Empty };
        }
        if (head.Revision != cmd.ExpectedVersion) return TechnicalOutcome.Fail(409, "version_conflict");
        if (head.State == MaintenanceJobDetails.Retired || cmd.Action == "PUBLISH" && head.State != MaintenanceJobDetails.Draft) return TechnicalOutcome.Fail(409, "invalid_state");
        if ((await AuthoredBy(c.Db, c.Vessel, c.Actor.Id, [head.JobId], c.Ct)).Length > 0) return TechnicalOutcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "PUBLISH" && MaintenanceJobDetails.Missing(Details(head.ContentJson)) is { Length: > 0 } missing) return TechnicalOutcome.Fail(422, "required_fields_missing", missing);
        // Equipment, spares, ranks and documents may have been retired since the draft was saved. A newer revision of them is accepted.
        if (cmd.Action == "PUBLISH" && await DailyOperationsEndpoints.References(h).BrokenLink(new(c.Db, c.Actor, c.Vessel, "Job", c.Now), Details(head.ContentJson).Links(), c.Ct) is { } broken) return TechnicalOutcome.Fail(422, "linked_resource_unavailable", field: broken);
        var next = Next(c, head, cmd.Action == "PUBLISH" ? MaintenanceJobDetails.Published : MaintenanceJobDetails.Retired); c.Db.MaintenanceJobRevisions.Add(next); await c.Db.SaveChangesAsync(c.Ct);
        return TechnicalOutcome.Ok(head.JobId, next.Revision);
    }
}
