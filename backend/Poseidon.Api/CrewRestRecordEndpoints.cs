using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// NP-04: a MASTER signature names the appointment it was given under (AuthorityId) and whether that appointment is still valid now (AppointmentCurrent);
// an appointment that ended later does not undo the signature. Both are null for a seafarer signature.
// REST-BACKEND-20261224: a MASTER signature given on behalf of the master names the authorization (DelegationId), the delegate's position when authorized
// (OnBehalfPosition) and whether the authorization is still current; AuthorityId/AppointmentCurrent then describe the granting master's appointment.
public sealed record CrewRestSignatureDto(Guid Id, string Role, long ContentRevision, bool Current, string? SignerName, bool SignerIsYou, DateTimeOffset SignedAt,
    Guid? AuthorityId = null, bool? AppointmentCurrent = null, Guid? DelegationId = null, string? OnBehalfPosition = null, bool? AuthorizationCurrent = null);
// REST-BACKEND-20261224: an authorization of the master to sign rest records on behalf of the master. Reason only for the masters, the grantor and the delegate.
public sealed record CrewRestAuthorizationDto(Guid Id, Guid DelegateAssignmentId, string? DelegatePositionCode, string? DelegateName, DateTimeOffset ValidFrom, DateTimeOffset ValidTo,
    string State, bool GrantedByYou, bool ForYou, string? Reason, DateTimeOffset GrantedAt, DateTimeOffset? RevokedAt, bool CanRevoke, long Revision, uint Version);
public sealed record CrewRestAuthorizationList(Guid VesselId, CrewRestAuthorizationDto[] Items, bool CanAuthorize, int MaximumDays, string[] Qualifications);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewRestAuthorizationCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid DelegateAssignmentId, [property: JsonRequired] DateTimeOffset ValidFrom,
    [property: JsonRequired] DateTimeOffset ValidTo, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewRestAuthorizationRevokeCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
public sealed record CrewRestExceptionDto(Guid Id, Guid AssignmentId, DateTimeOffset PeriodStart, DateTimeOffset PeriodEnd, string Basis, string Reason, string State, bool RequestedByYou,
    DateTimeOffset RequestedAt, DateTimeOffset? DecidedAt, string? DecisionReason, long Revision, uint Version);
public sealed record CrewRestMonthView(Guid VesselId, string Month, CrewMemberLabel Member, DutyLedgerDto? Ledger, string[] Grid, CrewRestRecordPolicy.Day[] Days, long? ContentRevision,
    CrewRestSignatureDto[] Signatures, CrewRestExceptionDto[] Exceptions, string RuleState, string RuleReason, DateTimeOffset AssessedAt, bool CanWrite, bool CanVerify, bool CanSignAsSeafarer,
    bool CanSignAsMaster, bool Aligned, string[] Qualifications, bool SignAsDelegate = false, bool CanAuthorize = false);
public sealed record CrewRestViolationRow(CrewMemberLabel Member, DateOnly Day, string State, string Reason, bool Excepted, Guid? ExceptionId);
public sealed record CrewRestUnknownRow(CrewMemberLabel Member, int UnknownDays, string Reason);
public sealed record CrewRestViolationView(Guid VesselId, string Month, CrewRestViolationRow[] Rows, CrewRestUnknownRow[] Unknown, CrewRestExceptionDto[] Exceptions, string RuleState, string RuleReason,
    bool Truncated, DateTimeOffset AssessedAt, bool CanRequestException, bool CanDecideException, string[] ExceptionBases, string[] Qualifications);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewRestSignCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Role);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewRestExceptionCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] Guid AssignmentId, [property: JsonRequired] DateTimeOffset PeriodStart,
    [property: JsonRequired] DateTimeOffset PeriodEnd, [property: JsonRequired] string Basis, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewRestExceptionDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, string? Reason);

// NP-04 monthly rest-hour record (MLC 2006 Standard A2.3, STCW Code A-VIII/1): the month in half-hour cells, the checks of every day under the approved company rule, the signatures
// of the seafarer and of the master, exceptions under A2.3.14 decided by a second person, the vessel's list of breaches and audited CSV/PDF copies. The hours themselves are saved
// with CrewDutyLedgerSave (one ledger per person and month) and verified with CrewDutyLedgerState, as before. Missing time is UNKNOWN and is never rest.
public static class CrewRestRecordEndpoints
{
    private const string ReadAction = "CrewWorkRestRead", WriteAction = "CrewWorkRestCommand", ExportAction = "CrewRestRecordExport";
    private static readonly string Bom = ((char)0xFEFF).ToString();
    private static readonly string[] Notes = ["MISSING_TIME_IS_NOT_REST", "SIGNATURE_IS_AN_AUTHENTICATED_ACTION", "EDIT_AFTER_SIGNATURE_OPENS_A_NEW_REVISION", "EXCEPTION_NEVER_REMOVES_A_BREACH", "COMPENSATORY_REST_STILL_OWED"];

    public static void MapCrewRestRecords(this IEndpointRouteBuilder app)
    {
        var crew = app.MapGroup("/api/v1/vessels/{vessel:guid}/crew/work-rest").RequireAuthorization("DirectoryRead");
        // Query values are declared for OpenAPI only; the handlers parse the raw query exactly.
        crew.MapGet("/months", (Guid vessel, HttpContext h, PoseidonDbContext db, [FromQuery] string? assignmentId, [FromQuery] string? month) => MonthView(vessel, h, db))
            .WithName("CrewRestMonth").Produces<CrewRestMonthView>();
        crew.MapGet("/violations", (Guid vessel, HttpContext h, PoseidonDbContext db, [FromQuery] string? month) => Violations(vessel, h, db, false))
            .WithName("CrewRestViolations").Produces<CrewRestViolationView>();
        crew.MapGet("/violations/export", (Guid vessel, HttpContext h, PoseidonDbContext db, [FromQuery] string? month) => Violations(vessel, h, db, true))
            .WithName("CrewRestViolationExport").Produces(200, contentType: "text/csv")
            .WithSummary("CSV copy of the vessel's breach list for one month, evaluated with the reader's rights. Every copy is audited.");
        crew.MapGet("/ledgers/{id:guid}/export", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db, [FromQuery] string? format) => Export(vessel, id, h, db))
            .WithName("CrewRestRecordExport").Produces(200, contentType: "text/csv").Produces(200, contentType: "application/pdf")
            .WithSummary("CSV or PDF copy of one monthly rest-hour record with its day checks and signatures. Every copy is audited.");
        crew.MapPost("/ledgers/{id:guid}/signatures", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Sign(vessel, id, h, db))
            .WithName("CrewRestSignature").Accepts<CrewRestSignCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapPost("/exceptions", (Guid vessel, HttpContext h, PoseidonDbContext db) => SaveException(vessel, h, db))
            .WithName("CrewRestExceptionSave").Accepts<CrewRestExceptionCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapPost("/exceptions/{id:guid}/decision", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Decide(vessel, id, h, db))
            .WithName("CrewRestExceptionDecide").Accepts<CrewRestExceptionDecisionCommand>("application/json").Produces<CrewCommandOutcome>();
        // REST-BACKEND-20261224: the master authorizes a person on board to sign on behalf of the master (MLC A2.3.12), and revokes it.
        crew.MapGet("/authorizations", (Guid vessel, HttpContext h, PoseidonDbContext db) => Authorizations(vessel, h, db))
            .WithName("CrewRestAuthorizations").Produces<CrewRestAuthorizationList>()
            .WithSummary("Authorizations of the vessel's master to sign monthly rest records on behalf of the master (newest 100).");
        crew.MapPost("/authorizations", (Guid vessel, HttpContext h, PoseidonDbContext db) => Authorize(vessel, h, db))
            .WithName("CrewRestAuthorizationGrant").Accepts<CrewRestAuthorizationCommand>("application/json").Produces<CrewCommandOutcome>()
            .WithSummary("The currently appointed Master of the vessel (server-provisioned appointment) authorizes a person on board, for a reason and a window of at most 184 days, to sign monthly rest records on behalf of the master. Never the master themself.");
        crew.MapPost("/authorizations/{id:guid}/revoke", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => Revoke(vessel, id, h, db))
            .WithName("CrewRestAuthorizationRevoke").Accepts<CrewRestAuthorizationRevokeCommand>("application/json").Produces<CrewCommandOutcome>()
            .WithSummary("The granting master, or a person with a current Master appointment for the vessel, revokes an authorization. Signatures given under it stay valid.");
    }

    private static bool Reads(TrustedActor? a) => CrewPlanningEndpoints.Has(a, "crew.work_rest.read");
    private static bool Writes(TrustedActor? a, Guid vessel) => CrewPlanningEndpoints.Writes(a, "crew.work_rest.read", "crew.work_rest.write", vessel);
    private static bool Verifies(TrustedActor? a) => CrewPlanningEndpoints.Reviews(a, "crew.work_rest.read", "crew.work_rest.verify");
    // A signature needs the read right of the record and an attributable write identity; the handler also asks for exactly one human membership.
    private static bool Signs(TrustedActor? a) => Reads(a) && a!.HasWriteAttribution;

    private static DutySegment[] Segments(string json) => JsonSerializer.Deserialize<DutySegment[]>(json, Json) ?? [];
    private static DutyLedgerDto Dto(CrewDutyLedger l) => new(l.Id, l.AssignmentId, l.CoverageStart, l.CoverageEnd, l.State, l.Revision, l.Version);
    private static CrewRestExceptionDto Dto(CrewRestException e, Guid actor) => new(e.Id, e.AssignmentId, e.PeriodStart, e.PeriodEnd, e.Basis, e.Reason, e.State, e.RequestedBy == actor, e.RequestedAt,
        e.DecidedAt, e.DecisionReason, e.Revision, e.Version);

    // Persons of the acting account through active, approved HR links.
    private static async Task<Guid[]> OwnPersons(PoseidonDbContext db, Guid actor, CancellationToken ct) =>
        await db.HrPersonAccounts.AsNoTracking().Where(l => l.AccountId == actor && l.State == "Active" && l.ApprovedBy != null).Select(l => l.PersonId).Distinct().ToArrayAsync(ct);

    private static DateTimeOffset Second(HttpContext h) => DateTimeOffset.FromUnixTimeSeconds(Now(h).ToUnixTimeSeconds());

    private static bool Query(HttpContext h, string[] allowed) => h.Request.Query.All(q => q.Value.Count == 1 && allowed.Contains(q.Key));

    private static async Task<(DateOnly Month, IResult? Failure)> MonthQuery(HttpContext h, string action, DateOnly today)
    {
        var text = h.Request.Query["month"].ToString();
        if (!CrewRestRecordPolicy.TryMonth(text, out var month) || CrewRestRecordPolicy.MonthStart(month) > new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero))
            return (default, await Fail(h, action, 400, "invalid_query"));
        return (month, null);
    }

    private sealed record Loaded(CrewDutyLedger? Ledger, DutySegment[] Segments, (long Revision, string Action, Guid ActorId)[] History);
    private static async Task<Loaded> Load(PoseidonDbContext db, Guid vessel, Guid assignment, DateOnly month, CancellationToken ct)
    {
        var start = CrewRestRecordPolicy.MonthStart(month);
        var ledger = await db.CrewDutyLedgers.AsNoTracking().Where(l => l.VesselId == vessel && l.AssignmentId == assignment && l.CoverageStart == start && l.State != CrewWorkRestPolicy.Withdrawn)
            .OrderByDescending(l => l.CoverageEnd).FirstOrDefaultAsync(ct);
        if (ledger == null) return new(null, [], []);
        var history = await db.CrewDutyLedgerRevisions.AsNoTracking().Where(r => r.LedgerId == ledger.Id).Select(r => new { r.Revision, r.Action, r.ActorId, r.SegmentsJson }).ToArrayAsync(ct);
        var current = history.SingleOrDefault(r => r.Revision == ledger.Revision);
        return new(ledger, current == null ? [] : Segments(current.SegmentsJson), [.. history.Select(r => (r.Revision, r.Action, r.ActorId))]);
    }

    private static async Task<CrewRestSignatureDto[]> Signatures(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid ledger, long? content, CancellationToken ct)
    {
        var rows = await db.CrewRestSignatures.AsNoTracking().Where(s => s.LedgerId == ledger).OrderByDescending(s => s.ContentRevision).ThenBy(s => s.Role).Take(50).ToArrayAsync(ct);
        var names = await AccountNames(h, db, actor, rows.Select(s => s.ActorId), ct);
        var settings = h.RequestServices.GetRequiredService<FederationSettings>(); var now = Now(h);
        var delegationIds = rows.Where(s => s.DelegationId != null).Select(s => s.DelegationId!.Value).Distinct().ToArray();
        var delegations = delegationIds.Length == 0 ? [] : await db.CrewRestSigningAuthorizations.AsNoTracking().Where(a => delegationIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        CrewRestSignatureDto Dto(CrewRestSignature s)
        {
            var delegation = s.DelegationId is { } d ? delegations.GetValueOrDefault(d) : null;
            // The appointment named by a signature on behalf of the master is the granting master's own.
            var holder = delegation?.GrantorActorId ?? s.ActorId;
            return new(s.Id, s.Role, s.ContentRevision, s.ContentRevision == content, names.GetValueOrDefault(s.ActorId), s.ActorId == actor.Id, s.SignedAt,
                s.AuthorityId, s.AuthorityId is { } authority && s.AuthorityRoleId is { } role ? CrewAuthorityResolver.StillValidDuty(settings, s.TenantId, holder, authority, role, MasterDuty, s.VesselId, now) : null,
                s.DelegationId, delegation?.DelegatePositionCode, delegation == null ? null : CrewRestAuthorizationPolicy.Current(delegation.ValidFrom, delegation.ValidTo, delegation.RevokedAt, now));
        }
        return [.. rows.Select(Dto)];
    }

    // Days of one record: the windows of the first days reach the verified hours of the week before (on every vessel the reader can see); an unverified record is never "within the rule".
    private static async Task<CrewRestRecordPolicy.Day[]> Judge(PoseidonDbContext db, TrustedActor actor, Guid person, DateOnly month, Loaded loaded, CrewRestRule? rule, string why, DateTimeOffset now, CancellationToken ct)
    {
        var start = CrewRestRecordPolicy.MonthStart(month); var own = loaded.Ledger?.Id ?? Guid.Empty;
        var visible = actor.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
        var verified = (await CrewWorkRestEndpoints.Verified(db, db.CrewDutyLedgers.AsNoTracking().Where(l => visible.Contains(l.VesselId) && l.Id != own), [person], start, start, ct)).GetValueOrDefault(person) ?? [];
        var days = CrewRestRecordPolicy.Month(month, [.. CrewRestRecordPolicy.Before(month, verified), .. loaded.Segments], rule, why, now);
        return CrewRestRecordPolicy.Provisional(days, loaded.Ledger?.State == CrewWorkRestPolicy.Verified);
    }

    private static async Task<IResult> MonthView(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CrewPlanningEndpoints.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        var now = Second(h); var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (!Query(h, ["assignmentId", "month"]) || !Guid.TryParseExact(h.Request.Query["assignmentId"].ToString(), "D", out var assignmentId)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (month, failure) = await MonthQuery(h, ReadAction, today); if (failure != null) return failure;
        var window = new CrewEligibilityWindow(new DateOnly(month.Year, month.Month, 1), new DateOnly(month.Year, month.Month, CrewRestRecordPolicy.Days(month)));
        var crew = await CrewPlanningEndpoints.Members(h, db, actor!, vessel, window, ct);
        if (crew.Members.FirstOrDefault(m => m.AssignmentId == assignmentId) is not { } member) return await Fail(h, ReadAction, 404, "resource_not_found");
        var loaded = await Load(db, vessel, assignmentId, month, ct);
        var (rule, why) = await LedgerCrewWorkRestSource.Rule(db, ct);
        var days = await Judge(db, actor!, member.PersonId, month, loaded, rule, why, now, ct);
        var content = CrewRestRecordPolicy.ContentRevision(loaded.History.Select(x => (x.Revision, x.Action)));
        var signatures = loaded.Ledger == null ? [] : await Signatures(h, db, actor!, loaded.Ledger.Id, content, ct);
        var from = CrewRestRecordPolicy.MonthStart(month); var to = CrewRestRecordPolicy.MonthEnd(month);
        var exceptions = await db.CrewRestExceptions.AsNoTracking().Where(e => e.VesselId == vessel && e.AssignmentId == assignmentId && e.PeriodStart < to && e.PeriodEnd > from)
            .OrderBy(e => e.PeriodStart).Take(100).ToArrayAsync(ct);
        var mine = await OwnPersons(db, actor!.Id, ct); var human = CertificateRenewalEndpoints.Human(h, actor);
        var state = loaded.Ledger?.State;
        bool Open(string role) => state != null && content != null && CrewRestRecordPolicy.SignRefusal(role, state) == null && !signatures.Any(s => s.Current && s.Role == role);
        var seafarer = Signs(actor) && human && mine.Length == 1 && mine[0] == member.PersonId && Open(CrewRestRecordPolicy.Seafarer);
        // NP-04: the master signs only with a current Master appointment for this vessel (server-provisioned, CrewAuthorityResolver).
        // REST-BACKEND-20261224: or as a person authorized by the current master of this vessel (a current, unrevoked authorization whose master still holds the appointment).
        var appointed = MasterAppointments(h, actor, vessel).Length > 0;
        var onBehalf = !appointed && mine.Length == 1 && await CurrentAuthorization(h, db, vessel, mine[0], ct) is { } authorization && authorization.GrantorPersonId != member.PersonId;
        var master = Verifies(actor) && human && mine.Length == 1 && mine[0] != member.PersonId && Open(CrewRestRecordPolicy.Master) && (appointed || onBehalf);
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CrewRestMonthView(vessel, month.ToString("yyyy-MM", CultureInfo.InvariantCulture), member, loaded.Ledger == null ? null : Dto(loaded.Ledger),
            CrewRestRecordPolicy.Grid(month, loaded.Segments), days, content, signatures, [.. exceptions.Select(e => Dto(e, actor.Id))], rule == null ? "REVIEW" : "APPROVED",
            rule == null ? why : CrewRestRulePolicy.Compliant, now, Writes(actor, vessel), Verifies(actor) && human, seafarer, master,
            loaded.Ledger == null || CrewRestRecordPolicy.MonthRecord(loaded.Ledger.CoverageStart, loaded.Ledger.CoverageEnd, loaded.Segments), Notes,
            master && !appointed, Verifies(actor) && human && mine.Length == 1 && appointed));
    }

    private static async Task<IResult> Violations(Guid vessel, HttpContext h, PoseidonDbContext db, bool export)
    {
        var ct = h.RequestAborted; var actor = Actor(h); var action = export ? ExportAction : ReadAction;
        if (await CrewPlanningEndpoints.Denied(h, db, action, vessel, Reads(actor)) is { } denied) return denied;
        var now = Second(h); var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (!Query(h, ["month"])) return await Fail(h, action, 400, "invalid_query");
        var (month, failure) = await MonthQuery(h, action, today); if (failure != null) return failure;
        var window = new CrewEligibilityWindow(new DateOnly(month.Year, month.Month, 1), new DateOnly(month.Year, month.Month, CrewRestRecordPolicy.Days(month)));
        var from = CrewRestRecordPolicy.MonthStart(month); var to = CrewRestRecordPolicy.MonthEnd(month) < now ? CrewRestRecordPolicy.MonthEnd(month) : now;
        var crew = await CrewPlanningEndpoints.Members(h, db, actor!, vessel, window, ct);
        var people = crew.Members.Select(m => m.PersonId).Distinct().ToArray();
        // Only verified records count, merged over every vessel the reader can see, as in the readiness source.
        var visible = actor!.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
        var segments = await CrewWorkRestEndpoints.Verified(db, db.CrewDutyLedgers.AsNoTracking().Where(l => visible.Contains(l.VesselId)), people, from, to, ct);
        var (rule, why) = await LedgerCrewWorkRestSource.Rule(db, ct);
        var exceptions = await db.CrewRestExceptions.AsNoTracking().Where(e => e.VesselId == vessel && e.PeriodStart < to && e.PeriodEnd > from).OrderBy(e => e.PeriodStart).Take(501).ToArrayAsync(ct);
        var cut = exceptions.Length > 500; if (cut) exceptions = exceptions[..500];
        var rows = new List<CrewRestViolationRow>(); var unknown = new List<CrewRestUnknownRow>();
        foreach (var m in crew.Members)
        {
            var own = segments.GetValueOrDefault(m.PersonId) ?? [];
            var days = CrewRestRecordPolicy.Month(month, own, rule, why, now);
            var approved = exceptions.Where(e => e.PersonId == m.PersonId && e.State == CrewRestRecordPolicy.Approved).ToArray();
            foreach (var d in days.Where(d => d.State == CrewWorkRestStates.NonCompliant))
            {
                var cover = approved.FirstOrDefault(e => CrewRestRecordPolicy.Covered(d.Date, [(e.PeriodStart, e.PeriodEnd)]));
                rows.Add(new(m, d.Date, cover != null ? CrewRestRecordPolicy.Excepted : CrewRestRecordPolicy.Breach, d.Reason, cover != null, cover?.Id));
            }
            var open = days.Where(d => d.State == CrewWorkRestStates.Unknown).ToArray();
            if (open.Length > 0) unknown.Add(new(m, open.Length, open.GroupBy(d => d.Reason).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key));
        }
        var human = CertificateRenewalEndpoints.Human(h, actor);
        var view = new CrewRestViolationView(vessel, month.ToString("yyyy-MM", CultureInfo.InvariantCulture), [.. rows.OrderBy(r => r.Day).ThenBy(r => r.Member.AssignmentId)], [.. unknown],
            [.. exceptions.Select(e => Dto(e, actor.Id))], rule == null ? "REVIEW" : "APPROVED", rule == null ? why : CrewRestRulePolicy.Compliant, crew.Truncated || cut, now, Writes(actor, vessel),
            Verifies(actor) && human, CrewRestRecordPolicy.ExceptionBases, Notes);
        await Audit(h, action, "Success", vessel);
        if (!export) return Results.Ok(view);
        static string Name(CrewMemberLabel m) => m.DisplayName ?? "ACCESS_REQUIRED";
        var csv = StandardReports.Csv(["day", "person", "position", "state", "reason", "exception"],
            view.Rows.Select(r => (IReadOnlyList<string?>)[StandardReports.Date(r.Day), Name(r.Member), r.Member.PositionCode, r.State, r.Reason, r.ExceptionId?.ToString()])
            .Concat(view.Unknown.Select(u => (IReadOnlyList<string?>)["", Name(u.Member), u.Member.PositionCode, CrewWorkRestStates.Unknown, u.Reason + " x" + u.UnknownDays.ToString(CultureInfo.InvariantCulture), null])));
        return Results.File(Encoding.UTF8.GetBytes(Bom + csv), "text/csv; charset=utf-8", $"rest-breaches-{view.Month}.csv");
    }

    private static string Hours(long seconds) => (seconds / 3600m).ToString("0.0", CultureInfo.InvariantCulture);

    private static async Task<IResult> Export(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CrewPlanningEndpoints.Denied(h, db, ExportAction, vessel, Reads(actor)) is { } denied) return denied;
        var format = h.Request.Query["format"].ToString();
        if (!Query(h, ["format"]) || format is not ("csv" or "pdf")) return await Fail(h, ExportAction, 400, "invalid_query");
        var ledger = await db.CrewDutyLedgers.AsNoTracking().SingleOrDefaultAsync(l => l.VesselId == vessel && l.Id == id, ct);
        if (ledger == null || ledger.CoverageStart.Day != 1 || ledger.CoverageStart.TimeOfDay != TimeSpan.Zero) return await Fail(h, ExportAction, 404, "resource_not_found");
        var month = DateOnly.FromDateTime(ledger.CoverageStart.UtcDateTime); var now = Second(h);
        var loaded = await Load(db, vessel, ledger.AssignmentId, month, ct);
        if (loaded.Ledger?.Id != id) return await Fail(h, ExportAction, 404, "resource_not_found");
        var window = new CrewEligibilityWindow(month, new DateOnly(month.Year, month.Month, CrewRestRecordPolicy.Days(month)));
        var member = (await CrewPlanningEndpoints.Members(h, db, actor!, vessel, window, ct)).Members.FirstOrDefault(m => m.AssignmentId == ledger.AssignmentId);
        var (rule, why) = await LedgerCrewWorkRestSource.Rule(db, ct);
        var days = await Judge(db, actor!, ledger.PersonId, month, loaded, rule, why, now, ct); var grid = CrewRestRecordPolicy.Grid(month, loaded.Segments);
        var content = CrewRestRecordPolicy.ContentRevision(loaded.History.Select(x => (x.Revision, x.Action)));
        var signatures = await Signatures(h, db, actor!, id, content, ct);
        var vesselName = await db.Vessels.AsNoTracking().Where(v => v.Id == vessel).Select(v => v.Name).SingleOrDefaultAsync(ct);
        var name = member?.DisplayName ?? "ACCESS_REQUIRED"; var monthText = month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        await Audit(h, ExportAction, "Success", id);
        if (format == "csv")
        {
            var rows = days.Select((d, i) => (IReadOnlyList<string?>)[StandardReports.Date(d.Date), grid[i], Hours(d.WorkSeconds), Hours(d.RestSeconds), Hours(d.UnknownSeconds),
                d.RestPeriods.ToString(CultureInfo.InvariantCulture), Hours(d.LongestRestSeconds), d.State, d.Reason]).ToList();
            rows.AddRange(signatures.Select(s => (IReadOnlyList<string?>)["SIGNATURE", s.Role, s.Current ? "CURRENT" : "EARLIER_REVISION", s.ContentRevision.ToString(CultureInfo.InvariantCulture),
                s.SignerName ?? "ACCESS_REQUIRED", s.SignedAt.ToString("O", CultureInfo.InvariantCulture), Appointment(s), "", ""]));
            var header = $"vessel={vesselName};person={name};month={monthText};state={ledger.State};revision={ledger.Revision};rule={(rule == null ? why : "APPROVED")}";
            var csv = StandardReports.Csv(["day", "cells_00_to_24_half_hours", "work_hours", "rest_hours", "unknown_hours", "rest_periods", "longest_rest_hours", "state", "reason"], rows);
            return Results.File(Encoding.UTF8.GetBytes(Bom + StandardReports.CsvCell(header) + "\r\n" + csv), "text/csv; charset=utf-8", $"rest-hours-{monthText}.csv");
        }
        var lines = new List<SimplePdf.Line>(); double y = 560;
        void Add(double x, double size, bool mono, string text) => lines.Add(new(x, y, size, mono, text));
        Add(30, 13, false, "Record of hours of rest (MLC 2006 Standard A2.3, STCW Code A-VIII/1)"); y -= 16;
        Add(30, 9, false, $"Vessel: {vesselName}   Seafarer: {name}   Position: {member?.PositionCode ?? "-"}   Month: {monthText} (UTC)   Record state: {ledger.State}, revision {ledger.Revision}"); y -= 12;
        Add(30, 9, false, rule == null ? $"No approved company rest rule: every day is UNKNOWN ({why})." : $"Company rule approved (revision {rule.Revision}): rest {Hours(rule.DaySeconds)} h in 24 h, {Hours(rule.WeekSeconds)} h in 7 days, at most {rule.Parts} periods, one of {Hours(rule.LongestPartSeconds)} h, at most {Hours(rule.GapSeconds)} h between rest periods."); y -= 12;
        Add(30, 8, false, "Cells: W work, R rest, U not recorded (never counted as rest), M mixed. Each character is half an hour from 00:00 UTC, two characters per hour."); y -= 14;
        Add(30, 8, false, "Day"); Add(80, 8, true, "00 01 02 03 04 05 06 07 08 09 10 11 12 13 14 15 16 17 18 19 20 21 22 23"); Add(420, 8, false, "Work"); Add(455, 8, false, "Rest"); Add(490, 8, false, "Unkn."); Add(525, 8, false, "Result"); y -= 11;
        for (var i = 0; i < days.Length; i++)
        {
            var d = days[i]; var cells = string.Join(' ', Enumerable.Range(0, 24).Select(hh => grid[i].Substring(hh * 2, 2)));
            Add(30, 8, false, StandardReports.Date(d.Date)); Add(80, 7.5, true, cells); Add(420, 8, false, Hours(d.WorkSeconds)); Add(455, 8, false, Hours(d.RestSeconds)); Add(490, 8, false, Hours(d.UnknownSeconds));
            Add(525, 7, false, d.State == CrewWorkRestStates.Compliant ? "WITHIN RULE" : d.State + " " + d.Reason); y -= 11;
        }
        y -= 6; Add(30, 9, false, "Signatures (an authenticated user action recorded in the audit log; a later edit opens a new revision that is signed again)"); y -= 12;
        foreach (var role in CrewRestRecordPolicy.SignatureRoles)
        {
            var s = signatures.FirstOrDefault(x => x.Current && x.Role == role);
            Add(30, 9, false, role == CrewRestRecordPolicy.Seafarer ? "Seafarer:" : "Master (Master appointment, or a person authorized by the master):");
            Add(230, 9, false, s == null ? "NOT SIGNED for the current revision" : $"{s.SignerName ?? "ACCESS_REQUIRED"} at {s.SignedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC, content revision {s.ContentRevision}" + (s.Role == CrewRestRecordPolicy.Master ? ", " + Appointment(s) : "")); y -= 12;
        }
        Add(30, 7, false, $"Produced {now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC by POSEIDON. The seafarer is entitled to a copy of this record (MLC A2.3.12).");
        return Results.File(SimplePdf.Document([lines]), "application/pdf", $"rest-hours-{monthText}.pdf");
    }

    internal const string MasterDuty = "Master", MasterAppointmentRequired = "master_appointment_required";
    // Export text of the appointment a master signature names; a master signature from before NP-04 follow-up names none (never shown as compliant).
    private static string Appointment(CrewRestSignatureDto s) => s.Role != CrewRestRecordPolicy.Master ? "" : s.AuthorityId is { } id
        ? $"appointment {id.ToString("D")[..8]}{(s.AppointmentCurrent == false ? " (no longer current)" : "")}{OnBehalf(s)}" : "APPOINTMENT_NOT_RECORDED";
    // REST-BACKEND-20261224: a signature on behalf of the master names the delegate's position only (no further person data) and whether the authorization
    // still holds; the signature itself stays valid after the authorization or the appointment ends.
    private static string OnBehalf(CrewRestSignatureDto s) => s.DelegationId == null ? "" :
        $", on behalf of the master: {s.OnBehalfPosition ?? "position not recorded"}{(s.AuthorizationCurrent == false ? " (authorization no longer current; signature remains valid)" : "")}";
    // REST-BACKEND-20261224: the authorization a person may sign under now: in its window, not revoked, granted for this vessel, and its master still holds
    // the same Master appointment (a master who left the post can no longer be represented). The newest grant wins.
    private static async Task<CrewRestSigningAuthorization?> CurrentAuthorization(HttpContext h, PoseidonDbContext db, Guid vessel, Guid person, CancellationToken ct)
    {
        var now = Now(h); var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        // QA REST-BACKEND: and only while the delegate's assignment on this vessel still covers today (one-day tolerance, assignment dates carry no time zone).
        var today = DateOnly.FromDateTime(now.UtcDateTime); DateOnly early = today.AddDays(1), late = today.AddDays(-1);
        var rows = await db.CrewRestSigningAuthorizations.AsNoTracking().Where(a => a.VesselId == vessel && a.DelegatePersonId == person && a.RevokedAt == null && a.ValidFrom <= now && a.ValidTo > now &&
                db.CrewAssignments.Any(s => s.VesselId == vessel && s.Id == a.DelegateAssignmentId && s.PersonId == person && (s.From == null || s.From <= early) && (s.To == null || s.To >= late)))
            .OrderByDescending(a => a.GrantedAt).Take(20).ToArrayAsync(ct);
        return rows.FirstOrDefault(a => a.GrantorPersonId != person &&
            CrewAuthorityResolver.StillValidDuty(settings, a.TenantId, a.GrantorActorId, a.GrantorAuthorityId, a.GrantorAuthorityRoleId, MasterDuty, vessel, now));
    }

    private static async Task<IResult> Authorizations(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CrewPlanningEndpoints.Denied(h, db, ReadAction, vessel, Reads(actor)) is { } denied) return denied;
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        var now = Now(h); var mine = await OwnPersons(db, actor!.Id, ct);
        var appointed = MasterAppointments(h, actor, vessel).Length > 0; var human = CertificateRenewalEndpoints.Human(h, actor);
        var rows = await db.CrewRestSigningAuthorizations.AsNoTracking().Where(a => a.VesselId == vessel).OrderByDescending(a => a.GrantedAt).ThenBy(a => a.Id).Take(100).ToArrayAsync(ct);
        var names = await CrewPlanningEndpoints.Names(h, db, actor, rows.Select(a => a.DelegatePersonId), ct);
        var items = rows.Select(a => {
            var involved = appointed || a.GrantorActorId == actor.Id || mine.Contains(a.DelegatePersonId);
            var state = CrewRestAuthorizationPolicy.StateAt(a.ValidFrom, a.ValidTo, a.RevokedAt, now);
            return new CrewRestAuthorizationDto(a.Id, a.DelegateAssignmentId, a.DelegatePositionCode, names.GetValueOrDefault(a.DelegatePersonId)?.DisplayName, a.ValidFrom, a.ValidTo, state,
                a.GrantorActorId == actor.Id, mine.Contains(a.DelegatePersonId), involved ? a.Reason : null, a.GrantedAt, a.RevokedAt,
                a.RevokedAt == null && state != CrewRestAuthorizationPolicy.Expired && human && Verifies(actor) && appointed && !mine.Contains(a.DelegatePersonId), a.Revision, a.Version);
        }).ToArray();
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CrewRestAuthorizationList(vessel, items, appointed && human && Verifies(actor) && mine.Length == 1, CrewRestAuthorizationPolicy.MaximumDays,
            ["AUTHORIZED_BY_THE_MASTER_MLC_A2_3_12", "NOT_AN_APPOINTMENT", "SIGNATURES_STAY_VALID_AFTER_REVOCATION"]));
    }

    private static Task<IResult> Authorize(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CrewRestAuthorizationCommand>(h, db, WriteAction, "CrewRestAuthorizationGrant", vessel, Verifies, new { },
            c => c.Id != Guid.Empty && c.DelegateAssignmentId != Guid.Empty && Text(c.Reason, CrewRestAuthorizationPolicy.ReasonMax, true),
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                if (!CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, WriteAction, 403, "human_actor_required"));
                // Only the currently appointed Master of this vessel authorizes; the appointment is recorded with the grant.
                var appointment = MasterAppointments(h, actor, vessel).FirstOrDefault();
                if (appointment == null) return new(await Fail(h, WriteAction, 403, MasterAppointmentRequired));
                var mine = await OwnPersons(db, actor.Id, ct);
                if (mine.Length != 1) return new(await Fail(h, WriteAction, 409, PersonAccounts.LinkRequired));
                var assignment = await db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == command.DelegateAssignmentId, ct);
                if (assignment == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                // The delegate is on board for the whole window start (same one-day tolerance as the duty ledger) and is never the master themself.
                var today = DateOnly.FromDateTime(now.UtcDateTime);
                // QA REST-BACKEND: the whole window lies within the delegate's time on board (same one-day tolerance); a later sign-off ends it in CurrentAuthorization.
                if (assignment.From is { } first && first > today.AddDays(1) || assignment.To is { } last && (last < today.AddDays(-1) || DateOnly.FromDateTime(command.ValidTo.UtcDateTime) > last.AddDays(1)))
                    return new(await Fail(h, WriteAction, 400, "period_outside_assignment"));
                if (CrewRestAuthorizationPolicy.GrantRefusal(mine[0], assignment.PersonId, command.ValidFrom, command.ValidTo, command.Reason, now) is { } refusal)
                    return new(await Fail(h, WriteAction, refusal == CrewRestAuthorizationPolicy.SelfAuthorization ? 403 : 400, refusal));
                if (await db.CrewRestSigningAuthorizations.AnyAsync(a => a.Id == command.Id, ct)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                var position = assignment.PositionId is { } pid ? await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel && p.Id == pid).Select(p => p.Code).SingleOrDefaultAsync(ct) : null;
                var row = new CrewRestSigningAuthorization { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, DelegatePersonId = assignment.PersonId, DelegateAssignmentId = assignment.Id,
                    DelegatePositionCode = position, GrantorActorId = actor.Id, GrantorPersonId = mine[0], GrantorAuthorityId = appointment.Id, GrantorAuthorityRoleId = appointment.RoleId,
                    GrantorAuthorityHash = CrewAuthorityResolver.Hash(appointment, actor), Reason = command.Reason.Trim(), ValidFrom = command.ValidFrom, ValidTo = command.ValidTo, GrantedAt = now };
                db.CrewRestSigningAuthorizations.Add(row);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });

    private static Task<IResult> Revoke(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CrewRestAuthorizationRevokeCommand>(h, db, WriteAction, "CrewRestAuthorizationRevoke", vessel, Verifies, new { id },
            c => CrewRestAuthorizationPolicy.ValidRevokeReason(c.Reason),
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                if (!CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, WriteAction, 403, "human_actor_required"));
                // The grantor while still appointed, or any person with a current Master appointment for the vessel (a new master ends the previous grants).
                if (MasterAppointments(h, actor, vessel).Length == 0) return new(await Fail(h, WriteAction, 403, MasterAppointmentRequired));
                var row = await db.CrewRestSigningAuthorizations.SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == id, ct);
                if (row == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (row.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (row.RevokedAt != null || row.ValidTo <= now) return new(await Fail(h, WriteAction, 409, CrewRestAuthorizationPolicy.AlreadyRevoked));
                if ((await OwnPersons(db, actor.Id, ct)).Contains(row.DelegatePersonId)) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                row.RevokedAt = now; row.RevokedBy = actor.Id; row.RevokeReason = command.Reason.Trim(); row.Revision = checked(row.Revision + 1);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });

    private static CrewAuthority[] MasterAppointments(HttpContext h, TrustedActor? actor, Guid vessel) =>
        CrewAuthorityResolver.ResolveDuty(h.RequestServices.GetRequiredService<FederationSettings>(), actor, vessel, MasterDuty, Now(h));

    private static Task<IResult> Sign(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CrewRestSignCommand>(h, db, WriteAction, "CrewRestSignature", vessel, Signs, new { id },
            c => CrewRestRecordPolicy.SignatureRoles.Contains(c.Role, StringComparer.Ordinal),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (!CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, WriteAction, 403, "human_actor_required"));
                if (command.Role == CrewRestRecordPolicy.Master && !Verifies(actor)) return new(await Fail(h, WriteAction, 403, "permission_denied"));
                // NP-04 (MLC A2.3.12): only a person with a current Master appointment for this vessel endorses the record as master. The appointment it was
                // given under is recorded with the signature (and its audit row), so it stays visible after the appointment ends.
                var ledger = await db.CrewDutyLedgers.SingleOrDefaultAsync(l => l.VesselId == vessel && l.Id == id, ct);
                if (ledger == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (ledger.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CrewRestRecordPolicy.SignRefusal(command.Role, ledger.State) is { } refusal) return new(await Fail(h, WriteAction, 409, refusal));
                var mine = await OwnPersons(db, actor.Id, ct);
                // The seafarer signs only the own record; the master never signs the own record. Both need an approved, active link to exactly one person.
                if (mine.Length != 1) return new(await Fail(h, WriteAction, 409, PersonAccounts.LinkRequired));
                if (command.Role == CrewRestRecordPolicy.Seafarer ? mine[0] != ledger.PersonId : mine[0] == ledger.PersonId) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                var appointment = command.Role == CrewRestRecordPolicy.Master ? MasterAppointments(h, actor, vessel).FirstOrDefault() : null;
                // REST-BACKEND-20261224 (MLC A2.3.12 "or a person authorized by the master"): without an own appointment, only a current authorization of a
                // master who still holds the Master appointment it was granted under. The signature then names the delegate and the granting appointment.
                var delegation = command.Role == CrewRestRecordPolicy.Master && appointment == null ? await CurrentAuthorization(h, db, vessel, mine[0], ct) : null;
                if (command.Role == CrewRestRecordPolicy.Master && appointment == null && delegation == null) return new(await Fail(h, WriteAction, 403, MasterAppointmentRequired));
                // QA REST-BACKEND: the master never endorses the own record, also not through a person the master authorized.
                if (delegation != null && delegation.GrantorPersonId == ledger.PersonId) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                var history = await db.CrewDutyLedgerRevisions.AsNoTracking().Where(r => r.LedgerId == id).Select(r => new { r.Revision, r.Action }).ToArrayAsync(ct);
                if (CrewRestRecordPolicy.ContentRevision(history.Select(r => (r.Revision, r.Action))) is not { } content) return new(await Fail(h, WriteAction, 400, "required_fields_missing"));
                if (await db.CrewRestSignatures.AnyAsync(s => s.LedgerId == id && s.ContentRevision == content && s.Role == command.Role, ct)) return new(await Fail(h, WriteAction, 409, "already_signed"));
                var signature = new CrewRestSignature { TenantId = actor.TenantId, Id = Guid.NewGuid(), VesselId = vessel, LedgerId = id, ContentRevision = content, Role = command.Role,
                    ActorId = actor.Id, SignerPersonId = mine[0], SignedAt = Now(h),
                    AuthorityId = appointment?.Id ?? delegation?.GrantorAuthorityId, AuthorityRoleId = appointment?.RoleId ?? delegation?.GrantorAuthorityRoleId,
                    AuthorityHash = appointment != null ? CrewAuthorityResolver.Hash(appointment, actor) : delegation?.GrantorAuthorityHash, DelegationId = delegation?.Id };
                db.CrewRestSignatures.Add(signature);
                await db.SaveChangesAsync(ct);
                return new(null, signature.Id, content, 0);
            });

    private static Task<IResult> SaveException(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CrewRestExceptionCommand>(h, db, WriteAction, "CrewRestExceptionSave", vessel, a => Writes(a, vessel), new { },
            c => c.Id != Guid.Empty && c.ExpectedVersion == null && c.AssignmentId != Guid.Empty && CrewRestRecordPolicy.ExceptionValid(c.PeriodStart, c.PeriodEnd, c.Basis, c.Reason, Now(h)) && Text(c.Reason, 1000, true),
            async (actor, command) => {
                var ct = h.RequestAborted;
                var owner = await db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == command.AssignmentId, ct);
                if (owner == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                // Same one-day tolerance as the duty ledger: assignment dates are calendar dates without a recorded time zone.
                if (owner.From is { } first && DateOnly.FromDateTime(command.PeriodStart.UtcDateTime) < first.AddDays(-1) ||
                    owner.To is { } last && DateOnly.FromDateTime(command.PeriodEnd.UtcDateTime) > last.AddDays(1)) return new(await Fail(h, WriteAction, 400, "period_outside_assignment"));
                if (await db.CrewRestExceptions.AnyAsync(e => e.Id == command.Id, ct)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                var row = new CrewRestException { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, AssignmentId = owner.Id, PersonId = owner.PersonId,
                    PeriodStart = command.PeriodStart, PeriodEnd = command.PeriodEnd, Basis = command.Basis, Reason = command.Reason.Trim(), RequestedBy = actor.Id, RequestedAt = Now(h) };
                db.CrewRestExceptions.Add(row);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });

    private static Task<IResult> Decide(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CrewRestExceptionDecisionCommand>(h, db, WriteAction, "CrewRestExceptionDecide", vessel, Verifies, new { id },
            c => CrewRestRecordPolicy.Decisions.Contains(c.Decision, StringComparer.Ordinal) && Text(c.Reason, 1000, c.Decision == CrewRestRecordPolicy.Reject),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (!CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, WriteAction, 403, "human_actor_required"));
                var row = await db.CrewRestExceptions.SingleOrDefaultAsync(e => e.VesselId == vessel && e.Id == id, ct);
                if (row == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (row.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CrewRestRecordPolicy.NextException(row.State, command.Decision) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                // Second person: never the requester (any account of the same person) and never the seafarer the exception is about.
                if (await PersonAccounts.Distinct(db, actor.Id, [row.RequestedBy], ct) is { } distinct)
                    return new(await Fail(h, WriteAction, PersonAccounts.Status(distinct), distinct == PersonAccounts.SamePerson ? "separation_of_duties" : distinct));
                if ((await OwnPersons(db, actor.Id, ct)).Contains(row.PersonId)) return new(await Fail(h, WriteAction, 403, "separation_of_duties"));
                row.State = next; row.DecidedBy = actor.Id; row.DecidedAt = Now(h); row.DecisionReason = command.Reason?.Trim(); row.Revision = checked(row.Revision + 1);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });
}
