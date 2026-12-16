using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecommendationCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Origin, Guid? SourceId, long? SourceRevision, string? Title, string? Text,
    [property: JsonRequired] string Domain, [property: JsonRequired] string Priority)
{ public override string ToString() => nameof(RecommendationCreateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecommendationPlanCommand([property: JsonRequired] uint ExpectedVersion, Guid? OwnerId, [property: JsonRequired] string Priority, DateOnly? DueDate, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(RecommendationPlanCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecommendationStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Step, string? Reason, string? Disposition, DateOnly? ResumeOn)
{ public override string ToString() => nameof(RecommendationStepCommand); }

// State CURRENT: the report still stands at the revision that was read. STALE: it changed, so its text is withheld.
public sealed record RecommendationSourceDto(string Kind, Guid Id, long Revision, string Reference, string State);
public sealed record RecommendationEventDto(long Revision, string State, string ReasonCode, string? Reason, string Disposition, string Priority, Guid? OwnerId, DateOnly? DueDate, DateOnly? ResumeOn, Guid ActorId, DateTimeOffset SavedAt);
public sealed record RecommendationRowDto(Guid Id, string Origin, string? Title, RecommendationSourceDto? Source, string Domain, string Priority, string State, string Disposition, Guid? OwnerId, DateOnly? DueDate, DateOnly? ResumeOn, bool Overdue, DateTimeOffset SavedAt,
    Guid VesselId, string VesselCode, string VesselName, bool CanPlan, bool CanCancel);
public sealed record RecommendationDto(Guid VesselId, RecommendationRowDto Row, string? Text, uint Version, long Revision, RecommendationEventDto[] History, ReviewPersonDto[] People, ReviewPersonDto[] Owners, string[] Steps, bool CanPlan, string SourceVersion);
public sealed record RecommendationReportDto(Guid Id, long Revision, string Reference, string? ServiceProvider, string Text);
// AiOrigin is always NOT_CONFIGURED: no approved model exists, so nothing in the list was generated.
// OP-06: VesselId is the ?vesselId= filter, null for the all-vessel inbox. Vessels names the reader's vessels with the create predicate
// per vessel; Coverage says when that list was cut. Reports (verified service reports offered for a new follow-up) belong to the create
// flow of one vessel and are empty without a filter.
public sealed record RecommendationInboxDto(string SchemaVersion, Guid? VesselId, DateTimeOffset AsOf, RecommendationRowDto[] Items, int Offset, int Limit, bool HasMore, bool CanWrite, bool ReportsReadable,
    RecommendationReportDto[] Reports, ReviewPersonDto[] People, string AiOrigin, OperationVesselDto[] Vessels, string[] Coverage);

// 13.05 recommendation-inbox. One list per ship. Rows from a service report exist only for readers of service reports.
public static class RecommendationEndpoints
{
    private const string Read = "RecommendationRead", Command = "RecommendationCommand", Contract = "recommendation-inbox.v1";
    private const int Page = 50;
    internal static bool CanRead(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(RecommendationPolicy.ReadPermission);
    internal static bool CanWrite(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(RecommendationPolicy.WritePermission);
    private static bool Writer(HttpContext h, TrustedActor a) => CanWrite(a) && CertificateRenewalEndpoints.Human(h, a);

    public static void MapRecommendations(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/recommendation-inbox", (HttpContext h, PoseidonDbContext db) => Inbox(h, db)).RequireAuthorization("DirectoryRead").WithName("RecommendationInbox").Produces<RecommendationInboxDto>();
        var g = app.MapGroup("/api/v1/recommendation-reviews").RequireAuthorization("DirectoryRead");
        g.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("RecommendationRead").Produces<RecommendationDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RecommendationCreateCommand>(h, db, "RecommendationCreate", Command, true, null, null, (a, _) => Writer(h, a), c => c.Id, Create, Fresh(h)))
            .WithName("RecommendationCreate").Accepts<RecommendationCreateCommand>("application/json").Produces<RecommendationDto>();
        g.MapPost("/{id:guid}/plan", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RecommendationPlanCommand>(h, db, "RecommendationPlan", Command, true, id, null, (a, _) => Writer(h, a), _ => id, c => Plan(c, h), Fresh(h)))
            .WithName("RecommendationPlan").Accepts<RecommendationPlanCommand>("application/json").Produces<RecommendationDto>();
        g.MapPost("/{id:guid}/step", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RecommendationStepCommand>(h, db, "RecommendationStep", Command, true, id, null, (a, _) => Writer(h, a), _ => id, Step, Fresh(h)))
            .WithName("RecommendationStep").Accepts<RecommendationStepCommand>("application/json").Produces<RecommendationDto>();
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, vessel, id, ct) => await Describe(h, db, a, vessel!.Value, id, ct);

    private static DateOnly Day(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);
    private static IQueryable<RecommendationReview> Visible(PoseidonDbContext db, TrustedActor a, Guid vessel) => Readable(a, db.RecommendationReviews.Where(r => r.VesselId == vessel));
    // OP-06: the rows of several vessels under the same per-row rule as one vessel.
    private static IQueryable<RecommendationReview> Visible(PoseidonDbContext db, TrustedActor a, Guid[] vessels) => Readable(a, db.RecommendationReviews.Where(r => vessels.Contains(r.VesselId)));
    private static IQueryable<RecommendationReview> Readable(TrustedActor a, IQueryable<RecommendationReview> rows) =>
        ServiceReportEndpoints.CanRead(a) ? rows : rows.Where(r => r.Origin != RecommendationPolicy.ServiceReport);
    private static ServiceReportContent Content(string json) => JsonSerializer.Deserialize<ServiceReportContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("service_report_content_unavailable");
    private static bool Current(ServiceReport? report, RecommendationReview r) => report is { State: ServiceReportPolicy.Verified } && report.Revision == r.SourceRevision;

    // A person who may act here: a human account with the write right that can read this ship and the source of this record.
    private static ReviewPersonDto[] Owners(HttpContext h, Guid tenant, Vessel vessel, bool report, Guid[] authors)
    {
        var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        return [.. ManagementReviewEndpoints.People(h, tenant).Where(p => !authors.Contains(p.Id)).Where(p =>
        {
            var m = settings.People(tenant).Single(x => x.ActorId == p.Id);
            var actor = new TrustedActor(m.ActorId, m.TenantId, ActorResolver.ConfiguredPermissions(m), m.TenantWideRead, m.TenantWideManage, m.VesselGrants ?? []) { RoleContext = ActorResolver.TrustedRoleContext(m.RoleReferences) };
            return CanWrite(actor) && actor.CanAccessKind(vessel.Kind) && (actor.TenantWideRead || actor.TenantWideManage || actor.VesselGrants.Any(g => g.VesselId == vessel.Id)) && (!report || ServiceReportEndpoints.CanRead(actor));
        })];
    }

    // ---- Commands ----------------------------------------------------------------------
    private static RecommendationEvent Entry(RecommendationReview r, string code, string? reason) => new() { TenantId = r.TenantId, VesselId = r.VesselId, ReviewId = r.Id, Revision = r.Revision, State = r.State, ReasonCode = code, Reason = reason,
        Disposition = r.Disposition, Priority = r.Priority, OwnerId = r.OwnerId, DueDate = r.DueDate, ResumeOn = r.ResumeOn, ActorId = r.ActorId, SavedAt = r.SavedAt };
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, RecommendationReview r, string code, string? reason)
    {
        r.Revision++; r.ActorId = c.Actor.Id; r.SavedAt = c.Now; await c.Db.SaveChangesAsync(c.Ct);
        c.Db.RecommendationEvents.Add(Entry(r, code, reason)); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static async Task<(RecommendationReview? Row, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, uint version)
    {
        var id = c.RouteId!.Value; var r = await Visible(c.Db, c.Actor, c.Vessel!.Value).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        return r == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : r.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (r, null);
    }
    private static async Task<bool> SourceCurrent(PoseidonDbContext db, RecommendationReview r, CancellationToken ct) =>
        r.SourceId == null || Current(await db.ServiceReports.AsNoTracking().SingleOrDefaultAsync(s => s.VesselId == r.VesselId && s.Id == r.SourceId, ct), r);

    private static async Task<RiskOutcome> Create(RiskContext<RecommendationCreateCommand> c)
    {
        var cmd = c.Command; var report = cmd.Origin == RecommendationPolicy.ServiceReport; var vessel = c.Vessel!.Value;
        if (!RecommendationPolicy.Origins.Contains(cmd.Origin) || !RecommendationPolicy.Domains.Contains(cmd.Domain) || !RecommendationPolicy.Priorities.Contains(cmd.Priority) ||
            (report ? cmd.SourceId is null || cmd.SourceRevision is not > 0 || cmd.Title != null || cmd.Text != null
                : cmd.SourceId != null || cmd.SourceRevision != null || !RecommendationPolicy.Text(cmd.Title, 1, 200) || !RecommendationPolicy.Text(cmd.Text, 10, 4000))) return RiskOutcome.Fail(400, "invalid_request");
        var authors = RiskCommands.WithAuthor("[]", c.Actor.Id);
        if (report)
        {
            var s = ServiceReportEndpoints.CanRead(c.Actor) ? await c.Db.ServiceReports.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == cmd.SourceId, c.Ct) : null;
            if (s == null || s.State != ServiceReportPolicy.Verified || s.Revision != cmd.SourceRevision || string.IsNullOrWhiteSpace(Content(s.ContentJson).Recommendations)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
            if (await c.Db.RecommendationReviews.AnyAsync(r => r.SourceId == cmd.SourceId && r.SourceRevision == cmd.SourceRevision, c.Ct)) return RiskOutcome.Fail(409, "recommendation_exists");
            Guid?[] writers = [.. (await ServiceReportEndpoints.Authors(c.Db, s, c.Ct)).Cast<Guid?>(), s.CreatedBy, s.SubmittedBy];
            foreach (var author in writers.OfType<Guid>()) authors = RiskCommands.WithAuthor(authors, author);
        }
        if (await c.Db.RecommendationReviews.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var row = new RecommendationReview { TenantId = c.Actor.TenantId, VesselId = vessel, Id = cmd.Id, Origin = cmd.Origin, SourceId = cmd.SourceId, SourceRevision = cmd.SourceRevision, Title = cmd.Title, Text = cmd.Text,
            Domain = cmd.Domain, Priority = cmd.Priority, AuthorsJson = authors, CreatedBy = c.Actor.Id, CreatedAt = c.Now, ActorId = c.Actor.Id, SavedAt = c.Now };
        c.Db.RecommendationReviews.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        c.Db.RecommendationEvents.Add(Entry(row, "CREATE", null)); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, 1);
    }
    private static async Task<RiskOutcome> Plan(RiskContext<RecommendationPlanCommand> c, HttpContext h)
    {
        var cmd = c.Command; var (found, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var r = found!; if (!RecommendationPolicy.Priorities.Contains(cmd.Priority) || !RecommendationPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        // A stored date that passed may stay; a new one lies on or after today.
        if (cmd.DueDate != r.DueDate && cmd.DueDate < Day(c.Now)) return RiskOutcome.Fail(422, "invalid_due_date");
        var changed = cmd.OwnerId != r.OwnerId; var move = RecommendationPolicy.Plan(r.State, changed); if (move.ToState == null) return RiskOutcome.Fail(409, move.Failure!);
        if (!await SourceCurrent(c.Db, r, c.Ct)) return RiskOutcome.Fail(409, "source_changed");
        if (changed && cmd.OwnerId is { } owner)
        {
            var authors = RiskCommands.AuthorIds(r.AuthorsJson); if (authors.Contains(owner)) return RiskOutcome.Fail(422, "separation_of_duties");
            var vessel = await c.Db.Vessels.AsNoTracking().SingleAsync(v => v.Id == r.VesselId, c.Ct);
            if (Owners(h, r.TenantId, vessel, r.Origin == RecommendationPolicy.ServiceReport, authors).All(p => p.Id != owner)) return RiskOutcome.Fail(422, "person_unavailable");
        }
        r.OwnerId = cmd.OwnerId; r.Priority = cmd.Priority; r.DueDate = cmd.DueDate; r.State = move.ToState; if (r.State != RecommendationPolicy.Deferred) r.ResumeOn = null;
        return await Save(c, r, "PLAN", cmd.Reason);
    }
    private static async Task<RiskOutcome> Step(RiskContext<RecommendationStepCommand> c)
    {
        var cmd = c.Command; var (found, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var r = found!; var move = RecommendationPolicy.Move(r.State, cmd.Step, cmd.Reason, cmd.Disposition, cmd.ResumeOn, Day(c.Now));
        if (move.ToState == null) return RiskOutcome.Fail(move.Failure switch { "invalid_request" => 400, "invalid_due_date" => 422, _ => 409 }, move.Failure!);
        if (RecommendationPolicy.OwnerStep(cmd.Step))
        {
            if (RiskCommands.AuthorIds(r.AuthorsJson).Contains(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
            if (r.OwnerId != c.Actor.Id) return RiskOutcome.Fail(403, "recommendation_owner_only");
        }
        if (RecommendationPolicy.NeedsSource(cmd.Step) && !await SourceCurrent(c.Db, r, c.Ct)) return RiskOutcome.Fail(409, "source_changed");
        r.State = move.ToState; r.ResumeOn = cmd.ResumeOn; r.Disposition = cmd.Disposition ?? RecommendationPolicy.None;
        return await Save(c, r, cmd.Step, cmd.Reason);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, Vessel? Vessel, IResult? Failure)> Gate(HttpContext h, PoseidonDbContext db, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, true, out var id, extra)) return (null, null, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var a = RiskCommands.Actor(h); if (!CanRead(a) || db.TenantId != a!.TenantId) return (null, null, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
        var vessel = await RiskCommands.Vessels(db, a, id).SingleOrDefaultAsync(h.RequestAborted);
        return vessel == null ? (null, null, await RiskCommands.Fail(h, Read, 404, "resource_not_found")) : (a, vessel, null);
    }
    private static RecommendationRowDto Row(RecommendationReview r, ServiceReport? report, DateOnly today, Vessel vessel, bool write)
    {
        var source = r.SourceId == null ? null : new RecommendationSourceDto("ServiceReport", r.SourceId.Value, r.SourceRevision!.Value, report?.ReportNo ?? r.SourceId.Value.ToString("D"), Current(report, r) ? "CURRENT" : "STALE");
        return new(r.Id, r.Origin, r.Title, source, r.Domain, r.Priority, r.State, r.Disposition, r.OwnerId, r.DueDate, r.ResumeOn, RecommendationPolicy.Overdue(r.State, r.DueDate, today), r.SavedAt,
            r.VesselId, vessel.Code, vessel.Name, write && (r.SourceId == null || Current(report, r)) && RecommendationPolicy.Plan(r.State, false).ToState != null,
            write && RecommendationPolicy.Move(r.State, "CANCEL", new string('x', 10), null, null, today).ToState != null);
    }
    // OP-06: vesselId is optional. Given, the read is the vessel-scoped inbox of before (400, 403, 404 in that order, one generic 404 for an
    // unknown and a foreign vessel). Absent, the follow-ups of every vessel in the reader's scope under the same per-row rule
    // (service-report rows only for readers of service reports); the reports offered for a new follow-up are then empty.
    private static async Task<IResult> Inbox(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!OperationVesselList.KnownKeys(h.Request.Query, "offset") || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); var ct = h.RequestAborted;
        if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var reach = await OperationVesselList.Reach(db, a, filter, ct);
        if (reach == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        var offset = 0;
        if (h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var now = RiskCommands.Now(h); var reports = ServiceReportEndpoints.CanRead(a); var write = Writer(h, a); var ids = reach.Ids;
        var rows = await Visible(db, a, ids).AsNoTracking().OrderBy(r => r.State == RecommendationPolicy.Closed || r.State == RecommendationPolicy.Cancelled).ThenBy(r => r.DueDate == null).ThenBy(r => r.DueDate)
            .ThenByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Skip(offset).Take(Page + 1).ToArrayAsync(ct);
        var linked = rows.Select(r => r.SourceId).OfType<Guid>().Distinct().ToArray();
        // A source counts only on the vessel of its follow-up.
        var sources = (await db.ServiceReports.AsNoTracking().Where(s => ids.Contains(s.VesselId) && linked.Contains(s.Id)).ToArrayAsync(ct)).ToDictionary(s => (s.VesselId, s.Id));
        // Verified reports of the filtered vessel whose recommendation nobody follows up yet; the newest 50 are offered. None without a vessel.
        var open = write && reports && reach.Filter is { } id ? await db.ServiceReports.AsNoTracking().Where(s => s.VesselId == id && s.State == ServiceReportPolicy.Verified &&
            !db.RecommendationReviews.Any(r => r.SourceId == s.Id && r.SourceRevision == s.Revision)).OrderByDescending(s => s.SavedAt).ThenBy(s => s.Id).Take(50).ToArrayAsync(ct) : [];
        var offered = open.Select(s => (Report: s, Content: Content(s.ContentJson))).Where(x => !string.IsNullOrWhiteSpace(x.Content.Recommendations))
            .Select(x => new RecommendationReportDto(x.Report.Id, x.Report.Revision, x.Report.ReportNo, x.Content.ServiceProvider, x.Content.Recommendations!)).ToArray();
        var named = rows.Select(r => r.OwnerId).OfType<Guid>().ToHashSet();
        // The create predicate does not depend on the vessel beyond its scope: a writer may open a follow-up on each vessel read here.
        var vessels = OperationVesselList.Describe(reach.Scoped, _ => write);
        await RiskCommands.Audit(h, Read, "Success", reach.Filter);
        return Results.Json(new RecommendationInboxDto(Contract, reach.Filter, now, [.. rows.Take(Page).Select(r => Row(r, r.SourceId is { } s ? sources.GetValueOrDefault((r.VesselId, s)) : null, Day(now), reach.Named(r.VesselId), write))],
            offset, Page, rows.Length > Page, reach.Filter != null ? write : vessels.Any(v => v.CanWrite), reports, offered,
            [.. ManagementReviewEndpoints.People(h, a.TenantId).Where(p => named.Contains(p.Id))], "NOT_CONFIGURED", vessels, reach.Coverage), RiskCommands.Json);
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, vessel, failure) = await Gate(h, db); if (failure != null) return failure;
        if (await Describe(h, db, a!, vessel!.Id, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static async Task<RecommendationDto?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vesselId, Guid id, CancellationToken ct)
    {
        var r = await Visible(db, a, vesselId).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (r == null) return null;
        var vessel = await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == vesselId, ct); var today = Day(RiskCommands.Now(h));
        var report = r.SourceId == null ? null : await db.ServiceReports.AsNoTracking().SingleOrDefaultAsync(s => s.VesselId == vesselId && s.Id == r.SourceId, ct); var current = r.SourceId == null || Current(report, r);
        var history = await db.RecommendationEvents.AsNoTracking().Where(e => e.ReviewId == id).OrderByDescending(e => e.Revision).Take(100)
            .Select(e => new RecommendationEventDto(e.Revision, e.State, e.ReasonCode, e.Reason, e.Disposition, e.Priority, e.OwnerId, e.DueDate, e.ResumeOn, e.ActorId, e.SavedAt)).ToArrayAsync(ct);
        var authors = RiskCommands.AuthorIds(r.AuthorsJson); var write = Writer(h, a); var plan = write && current && RecommendationPolicy.Plan(r.State, false).ToState != null; var why = new string('x', 10);
        // The same rules as the command, so a control is offered only when the step would be accepted.
        string[] steps = !write ? [] : [.. RecommendationPolicy.Steps.Where(s => (current || !RecommendationPolicy.NeedsSource(s)) && (!RecommendationPolicy.OwnerStep(s) || r.OwnerId == a.Id && !authors.Contains(a.Id)) &&
            RecommendationPolicy.Move(r.State, s, RecommendationPolicy.NeedsReason(s) ? why : null, s == "CLOSE" ? RecommendationPolicy.Dispositions[0] : null, s == "DEFER" ? today.AddDays(1) : null, today).ToState != null)];
        var named = history.SelectMany(e => new[] { e.ActorId, e.OwnerId ?? Guid.Empty }).ToHashSet();
        return new(vesselId, Row(r, report, today, vessel, write), r.SourceId == null ? r.Text : current ? Content(report!.ContentJson).Recommendations : null, r.Version, r.Revision, history,
            [.. ManagementReviewEndpoints.People(h, a.TenantId).Where(p => named.Contains(p.Id))], plan ? Owners(h, a.TenantId, vessel, r.Origin == RecommendationPolicy.ServiceReport, authors) : [], steps, plan, RecommendationPolicy.SourceVersion);
    }
}
