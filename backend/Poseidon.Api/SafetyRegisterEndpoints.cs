using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Type: PERMIT | RISK_ASSESSMENT | INCIDENT | NEAR_MISS | OBSERVATION | OTHER_EVENT | CAPA | MOC | IDEA.
// Id opens the record on its own screen; for a CAPA action, EventId is the safety event that owns it. VesselId is null only for an idea about the company.
// DueDate is filled where the owning record keeps one (permit planned end, action due date); otherwise it is null, never invented.
public sealed record SafetyRegisterRow(string Type, Guid Id, Guid? EventId, Guid? VesselId, string? VesselCode, string? VesselName, string? Reference, string? Title, string State,
    string? Category, DateOnly? DueDate, bool Overdue, DateTimeOffset RecordedAt);
// State: AVAILABLE (rows of this type are complete for the filter), ACCESS_REQUIRED (the caller may not read this type: no row and no count is returned),
// UNKNOWN (the module read failed: the type is not known to be empty). Truncated: only the newest rows of the type are listed.
public sealed record SafetyRegisterSource(string Type, string State, bool Truncated, string? Reason);
public sealed record SafetyRegisterVessel(Guid Id, string Code, string Name);
public sealed record SafetyRegisterView(Guid? VesselId, DateOnly? From, DateOnly? To, DateTimeOffset AsOf, SafetyRegisterSource[] Sources, SafetyRegisterRow[] Items,
    SafetyRegisterVessel[] Vessels, int Limit);

// UAT5 design 004 "Emniyet kayıtları": one read-only list across the safety record types of the caller's vessel scope (or one vessel).
// Every type keeps the read rule of its own module: the module permission, the vessel scope and the module's visibility rules
// (a reader never sees another person's draft; a confidential report never reaches a shared list; an idea draft stays with its writer).
// A type the caller cannot read is reported as ACCESS_REQUIRED and contributes nothing, not even a count. Nothing is scored or merged.
public static class SafetyRegisterEndpoints
{
    private const string Read = "SafetyRegisterRead", Available = "AVAILABLE", Unknown = "UNKNOWN", AccessRequired = "ACCESS_REQUIRED";
    internal const int Limit = 200;
    internal static readonly string[] Types = ["PERMIT", "RISK_ASSESSMENT", "INCIDENT", "NEAR_MISS", "OBSERVATION", "OTHER_EVENT", "CAPA", "MOC", "IDEA"];

    internal static bool CanRead(TrustedActor? a) => PermitToWorkEndpoints.CanRead(a) || RiskAssessmentEndpoints.CanRead(a) || SafetyEventAccess.Any(a) ||
        MocEndpoints.CanRead(a) || IdeaEndpoints.CanRead(a);

    public static void MapSafetyRegister(this IEndpointRouteBuilder app) =>
        app.MapGroup("/api/v1/hse").RequireAuthorization("DirectoryRead")
            .MapGet("/safety-register", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("SafetyRegisterRead").Produces<SafetyRegisterView>();

    private sealed record Window(DateTimeOffset? From, DateTimeOffset? To)
    {
        public bool Inside(DateTimeOffset at) => (From == null || at >= From) && (To == null || at < To);
    }

    private static bool Day(HttpContext h, string key, out DateOnly? day)
    {
        day = null; if (!h.Request.Query.TryGetValue(key, out var raw)) return true;
        if (!DateOnly.TryParseExact(raw.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
        day = parsed; return true;
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        var a = RiskCommands.Actor(h);
        if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        Guid? vessel = null;
        if (h.Request.Query.Any(q => q.Value.Count != 1 || q.Key is not ("vesselId" or "from" or "to")) || !Day(h, "from", out var from) || !Day(h, "to", out var to) || from > to)
            return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        if (h.Request.Query.ContainsKey("vesselId"))
        {
            if (!Guid.TryParseExact(h.Request.Query["vesselId"], "D", out var wanted) || wanted == Guid.Empty) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
            // A vessel outside the reader's scope reads like an unknown one.
            if (!await RiskCommands.Vessels(db, a, wanted).AnyAsync(ct)) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", wanted);
            vessel = wanted;
        }
        var window = new Window(from?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), to?.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var now = RiskCommands.Now(h); var today = DateOnly.FromDateTime(now.UtcDateTime);
        var scope = await a.Scope(db.Vessels.AsNoTracking()).OrderBy(v => v.Code).ThenBy(v => v.Id).Select(v => new SafetyRegisterVessel(v.Id, v.Code, v.Name)).ToArrayAsync(ct);
        var names = scope.ToDictionary(v => v.Id);
        var ids = vessel is { } only ? [only] : scope.Select(v => v.Id).ToArray();
        var rows = new List<SafetyRegisterRow>(); var sources = new List<SafetyRegisterSource>();
        SafetyRegisterRow Row(string type, Guid id, Guid? eventId, Guid? on, string? reference, string? title, string state, string? category, DateOnly? due, bool overdue, DateTimeOffset at)
        {
            var v = on is { } x ? names.GetValueOrDefault(x) : null;
            return new(type, id, eventId, on, v?.Code, v?.Name, reference, title, state, category, due, overdue, at);
        }
        async Task Add(string[] types, bool permitted, Func<Task<(SafetyRegisterRow[] Rows, bool Truncated)>> load)
        {
            if (!permitted) { sources.AddRange(types.Select(t => new SafetyRegisterSource(t, AccessRequired, false, null))); return; }
            try
            {
                var (found, truncated) = await load(); rows.AddRange(found);
                sources.AddRange(types.Select(t => new SafetyRegisterSource(t, Available, truncated, null)));
            }
            // A record whose stored content cannot be read makes its whole type unknown; it is never shown as an empty list.
            catch (Exception ex) when (ex is InvalidDataException or JsonException or NotSupportedException)
            {
                rows.RemoveAll(r => types.Contains(r.Type));
                sources.AddRange(types.Select(t => new SafetyRegisterSource(t, Unknown, false, "PROJECTION_UNAVAILABLE")));
            }
        }

        await Add(["PERMIT"], PermitToWorkEndpoints.CanRead(a), async () =>
        {
            var found = await db.WorkPermits.AsNoTracking().Where(r => ids.Contains(r.VesselId) && (window.From == null || r.SavedAt >= window.From) && (window.To == null || r.SavedAt < window.To))
                .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).Select(r => new { r.Id, r.VesselId, r.PermitNo, r.State, r.ContentJson, r.SavedAt }).ToArrayAsync(ct);
            return ([.. found.Take(Limit).Select(r =>
            {
                var c = JsonSerializer.Deserialize<PermitContent>(r.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("permit_content_unavailable");
                var due = c.PlannedTo is { } end ? DateOnly.FromDateTime(end.UtcDateTime) : (DateOnly?)null;
                return Row("PERMIT", r.Id, null, r.VesselId, r.PermitNo, c.Title, r.State, c.WorkType, due, false, r.SavedAt);
            })], found.Length > Limit);
        });
        await Add(["RISK_ASSESSMENT"], RiskAssessmentEndpoints.CanRead(a), async () =>
        {
            var found = await db.RiskAssessments.AsNoTracking().Where(r => ids.Contains(r.VesselId) && (window.From == null || r.SavedAt >= window.From) && (window.To == null || r.SavedAt < window.To))
                .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).Select(r => new { r.Id, r.VesselId, r.AssessmentNo, r.State, r.ContentJson, r.SavedAt }).ToArrayAsync(ct);
            return ([.. found.Take(Limit).Select(r =>
            {
                var c = JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("risk_content_unavailable");
                return Row("RISK_ASSESSMENT", r.Id, null, r.VesselId, r.AssessmentNo, c.Title, r.State, null, null, false, r.SavedAt);
            })], found.Length > Limit);
        });
        string[] eventTypes = ["INCIDENT", "NEAR_MISS", "OBSERVATION", "OTHER_EVENT"];
        await Add(eventTypes, SafetyEventAccess.Any(a), async () =>
        {
            // The rule of the event list and of the shared safety lists: own reports (drafts included) and, for a reader, every named report that was sent.
            // A confidential report never reaches this list, not even for its reporter.
            var reader = SafetyEventAccess.Reader(a); var me = a.Id;
            var found = await db.SafetyEvents.AsNoTracking().Where(e => ids.Contains(e.VesselId) && e.ReportingMode == SafetyEventPolicy.Named && e.State != SafetyEventPolicy.Withdrawn &&
                    (e.ReportedBy == me || reader && e.State != SafetyEventPolicy.Draft) && (window.From == null || e.SavedAt >= window.From) && (window.To == null || e.SavedAt < window.To))
                .OrderByDescending(e => e.SavedAt).ThenBy(e => e.Id).Take(Limit + 1).Select(e => new { e.Id, e.VesselId, e.EventNo, e.State, e.Category, e.ContentJson, e.SavedAt }).ToArrayAsync(ct);
            return ([.. found.Take(Limit).Select(e => Row(EventType(e.Category), e.Id, null, e.VesselId, e.EventNo, SafetyEventReader.Fields(e.ContentJson).Summary, e.State, e.Category, null, false, e.SavedAt))],
                found.Length > Limit);
        });
        await Add(["CAPA"], SafetyEventAccess.Reader(a), async () =>
        {
            var shared = SafetyWorkEndpoints.SharedEvents(db).Where(e => ids.Contains(e.VesselId));
            var found = await (from x in db.SafetyActions.AsNoTracking().Where(x => ids.Contains(x.VesselId) && (window.From == null || x.CreatedAt >= window.From) && (window.To == null || x.CreatedAt < window.To))
                               join e in shared on new { x.TenantId, x.EventId } equals new { e.TenantId, EventId = e.Id }
                               orderby x.CreatedAt descending, x.Id
                               select new { x.Id, x.EventId, x.VesselId, e.EventNo, x.Title, x.State, x.Kind, x.DueDate, x.CreatedAt }).Take(Limit + 1).ToArrayAsync(ct);
            return ([.. found.Take(Limit).Select(x => Row("CAPA", x.Id, x.EventId, x.VesselId, x.EventNo, x.Title, x.State, x.Kind, x.DueDate, x.State == "OPEN" && x.DueDate < today, x.CreatedAt))],
                found.Length > Limit);
        });
        await Add(["MOC"], MocEndpoints.CanRead(a), async () =>
        {
            // The rule of the change list: the lead vessel is in the reader's scope; a vessel filter keeps the changes that affect that vessel.
            var lead = scope.Select(v => v.Id).ToArray();
            var query = db.MocRecords.AsNoTracking().Where(r => lead.Contains(r.VesselId));
            if (vessel is { } on) query = query.Where(r => db.MocVessels.Any(v => v.MocId == r.Id && v.VesselId == on));
            var found = await query.Where(r => (window.From == null || r.SavedAt >= window.From) && (window.To == null || r.SavedAt < window.To))
                .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).Select(r => new { r.Id, r.VesselId, r.MocNo, r.State, r.ContentJson, r.SavedAt }).ToArrayAsync(ct);
            return ([.. found.Take(Limit).Select(r => { var c = MocEndpoints.Content(r.ContentJson); return Row("MOC", r.Id, null, r.VesselId, r.MocNo, c.Title, r.State, c.Type, null, false, r.SavedAt); })],
                found.Length > Limit);
        });
        await Add(["IDEA"], IdeaEndpoints.CanRead(a), async () =>
        {
            // The rule of the idea list. An idea about a vessel outside the scope, or one about the company while one vessel is chosen, is not listed.
            var query = IdeaEndpoints.Visible(db, a).AsNoTracking().Where(r => r.VesselId == null ? vessel == null : ids.Contains(r.VesselId.Value));
            var found = await query.Where(r => (window.From == null || r.SavedAt >= window.From) && (window.To == null || r.SavedAt < window.To))
                .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).Select(r => new { r.Id, r.VesselId, r.Code, r.State, r.ContentJson, r.SavedAt }).ToArrayAsync(ct);
            return ([.. found.Take(Limit).Select(r =>
            {
                var c = JsonSerializer.Deserialize<IdeaContent>(r.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("idea_content_unavailable");
                return Row("IDEA", r.Id, null, r.VesselId, r.Code, c.Title, r.State, c.Area, null, false, r.SavedAt);
            })], found.Length > Limit);
        });

        await RiskCommands.Audit(h, Read, "Success", vessel);
        var ordered = rows.OrderByDescending(r => r.RecordedAt).ThenBy(r => r.Type, StringComparer.Ordinal).ThenBy(r => r.Id).ToArray();
        return Results.Json(new SafetyRegisterView(vessel, from, to, now, [.. sources.OrderBy(s => Array.IndexOf(Types, s.Type))], ordered, scope, Limit), RiskCommands.Json);
    }

    internal static string EventType(string? category) => category switch
    {
        "INCIDENT" or "ACCIDENT" => "INCIDENT",
        "NEAR_MISS" => "NEAR_MISS",
        "OBSERVATION" or "UNSAFE_ACT" or "UNSAFE_CONDITION" => "OBSERVATION",
        _ => "OTHER_EVENT"
    };
}
