using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// State: AVAILABLE | ACCESS_REQUIRED (the caller may not read the linked module) | LIST_NOT_APPROVED (CompanyList names the list to enter).
public sealed record RecordReferenceOptionsDto(Guid VesselId, string Kind, string Field, string State, string? CompanyList, DailyReferenceOptionDto[] Items, bool HasMore);
// State: CURRENT | CHANGED (the linked record has a newer version) | REVIEW_REQUIRED (withdrawn, cancelled, retired or not valid for this record any more) | UNAVAILABLE (not found or not visible to this reader; no name).
public sealed record RecordReferenceLabelDto(string Field, string Token, string State, string? Label);
public sealed record RecordReferenceLabelsDto(Guid VesselId, string Kind, RecordReferenceLabelDto[] Items);

// What a person can choose in a reference field and by which name a stored link is shown. Both are read with the rights of the caller:
// the options need the write right of the record, the names need its read right, and every linked module needs its own read right.
public static class RecordReferenceEndpoints
{
    private const string Action = "RecordReferenceRead"; private const int Page = 50, MaxPins = 40;

    public static void MapRecordReferences(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/record-references").RequireAuthorization("DirectoryRead");
        g.MapGet("/options", (HttpContext h, PoseidonDbContext db) => Options(h, db)).WithName("RecordReferenceOptions").Produces<RecordReferenceOptionsDto>();
        g.MapGet("/labels", (HttpContext h, PoseidonDbContext db) => Labels(h, db)).WithName("RecordReferenceLabels").Produces<RecordReferenceLabelsDto>();
    }

    private static bool CanRead(TrustedActor? a, string kind) => kind switch
    {
        "Fuel" or "Port" => ShipOperationsEndpoints.CanRead(a, kind), "Downtime" => OperationalDowntimeEndpoints.CanRead(a),
        "WorkOrder" => WorkOrderEndpoints.CanRead(a), "Job" => MaintenanceJobEndpoints.CanRead(a), "Asset" => a?.CanRead == true && a.Permissions.Contains("equipment.read"), "Spare" => CriticalSpareEndpoints.CanRead(a),
        RecordReferences.SafetyRecord => SafetyRecordEndpoints.Reads(a), RecordReferences.Risk => RiskAssessmentEndpoints.CanRead(a),
        _ when ShipRecordPolicy.Kinds.Contains(kind) => ShipRecordEndpoints.Reads(a, kind),
        _ => DailyOperationsEndpoints.CanRead(a, kind)
    };
    private static bool CanWrite(TrustedActor? a, string kind, Guid vessel) => kind switch
    {
        "Fuel" or "Port" => ShipOperationsEndpoints.CanWrite(a, kind, vessel), "Downtime" => OperationalDowntimeEndpoints.CanWrite(a, vessel),
        "WorkOrder" => WorkOrderEndpoints.CanWrite(a, vessel), "Job" => a != null && TechnicalEndpoints.Write(a, vessel, "maintenance"), "Asset" => a != null && TechnicalEndpoints.Write(a, vessel, "equipment"), "Spare" => CriticalSpareEndpoints.CanWrite(a, vessel),
        RecordReferences.SafetyRecord => SafetyRecordEndpoints.Writes(a, vessel), RecordReferences.Risk => RiskAssessmentEndpoints.CanWrite(a, vessel),
        _ when ShipRecordPolicy.Kinds.Contains(kind) => ShipRecordEndpoints.Writes(a, kind, vessel),
        _ => DailyOperationsEndpoints.CanWrite(a, kind, vessel)
    };
    private static bool Query(HttpContext h, string[] extra, out Guid vessel, out string kind)
    {
        vessel = Guid.Empty; kind = h.Request.Query["kind"].ToString();
        return h.Request.Query.All(q => q.Value.Count == 1 && (q.Key is "vesselId" or "kind" || extra.Contains(q.Key))) && RecordReferences.Kinds.Contains(kind) &&
            Guid.TryParseExact(h.Request.Query["vesselId"], "D", out vessel) && vessel != Guid.Empty;
    }
    private static Task<bool> Scope(PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct) => a.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel, ct);

    private static async Task<IResult> Options(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var q = h.Request.Query;
        if (!Query(h, ["field", "search", "date", "voyage", "port"], out var vessel, out var kind) || !RecordReferences.Fields(kind).Contains(q["field"].ToString())) return await RiskCommands.Fail(h, Action, 400, "invalid_query");
        var field = q["field"].ToString(); var search = q["search"].ToString(); if (search.Length > 100 || search.Any(char.IsControl)) return await RiskCommands.Fail(h, Action, 400, "invalid_query");
        // The values of the same record that the choice depends on: the log date of a crew assignment, the voyage and the port of a port call.
        var fields = new Dictionary<string, DailyValue>();
        foreach (var (name, key) in new[] { ("date", "log_date"), ("voyage", "voyage_id"), ("port", "port") }) if (q[name].ToString() is { Length: > 0 } value) fields[key] = new("Known", value);
        if (fields.Any(f => f.Key == "log_date" ? !DailyOfficerAssignment.TryLogDate(fields, out _) : !DailyReferencePin.TryParse(f.Value.Value, out _))) return await RiskCommands.Fail(h, Action, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!CanWrite(a, kind, vessel)) return await RiskCommands.Fail(h, Action, 403, "permission_denied");
        if (db.TenantId != a!.TenantId || !await Scope(db, a, vessel, ct)) return await RiskCommands.Fail(h, Action, 404, "resource_not_found");
        var reader = DailyOperationsEndpoints.References(h).For(kind, field);
        var state = reader?.Available(a) != true ? "ACCESS_REQUIRED" : reader.CompanyList is { } list && await CompanyRuleEndpoints.Current(db, list, ct) == null ? "LIST_NOT_APPROVED" : "AVAILABLE";
        var items = state == "AVAILABLE" ? await reader!.Options(new(db, a, vessel, kind, RiskCommands.Now(h), fields.ContainsKey("log_date") || !reader.DependsOn.Contains("log_date") ? fields : null, search.Trim() is { Length: > 0 } s ? s : null), field, Page + 1, ct) : [];
        await RiskCommands.Audit(h, Action, "Success", vessel);
        if (!CanWrite(RiskCommands.Actor(h), kind, vessel)) return await RiskCommands.Fail(h, Action, 403, "permission_denied");
        return Results.Ok(new RecordReferenceOptionsDto(vessel, kind, field, state, reader?.CompanyList, [.. items.Take(Page)], items.Length > Page));
    }

    // pins = field~source:id@revision, separated by commas: the links that the caller already read in the records of this vessel.
    private static async Task<IResult> Labels(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!Query(h, ["pins"], out var vessel, out var kind)) return await RiskCommands.Fail(h, Action, 400, "invalid_query");
        var known = RecordReferences.Fields(kind); var pins = h.Request.Query["pins"].ToString().Split(',').Distinct().Select(p => p.Split('~')).ToArray();
        if (pins.Length > MaxPins || pins.Any(p => p.Length != 2 || !known.Contains(p[0]) || !DailyReferencePin.TryParse(p[1], out _))) return await RiskCommands.Fail(h, Action, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!CanRead(a, kind)) return await RiskCommands.Fail(h, Action, 403, "permission_denied");
        if (db.TenantId != a!.TenantId || !await Scope(db, a, vessel, ct)) return await RiskCommands.Fail(h, Action, 404, "resource_not_found");
        var registry = DailyOperationsEndpoints.References(h); var context = new DailyReferenceContext(db, a, vessel, kind, RiskCommands.Now(h)); var items = new List<RecordReferenceLabelDto>();
        foreach (var p in pins)
        {
            DailyReferencePin.TryParse(p[1], out var pin); var reader = registry.For(kind, p[0]);
            var label = reader?.Source == pin.Source && reader.Available(a) ? await reader.Label(context, pin, ct) : null;
            // The name is read without the log date of the record, so a crew assignment is not judged for that day here.
            var state = label == null ? "UNAVAILABLE" : await reader!.Resolve(context, pin, ct) switch {
                { State: "NotFound" } => "UNAVAILABLE", { State: "Superseded" } => "CHANGED",
                { Qualification: "LOG_DATE_REQUIRED_FOR_ASSIGNMENT_CHECK" or "ASSIGNMENT_POLICY_NOT_CONFIGURED" } => "CURRENT",
                // A person who has left the ship is still the person of an older record: that is a fact about today, not a fault of the link.
                { Qualification: "ASSIGNMENT_NOT_EFFECTIVE_ON_LOG_DATE" } => "NOT_ASSIGNED_NOW", { State: "ReviewRequired" } => "REVIEW_REQUIRED", _ => "CURRENT" };
            items.Add(new(p[0], p[1], state, state == "UNAVAILABLE" ? null : ReferenceText.Name(label, pin.Revision)));
        }
        await RiskCommands.Audit(h, Action, "Success", vessel);
        if (!CanRead(RiskCommands.Actor(h), kind)) return await RiskCommands.Fail(h, Action, 403, "permission_denied");
        return Results.Ok(new RecordReferenceLabelsDto(vessel, kind, [.. items]));
    }
}
