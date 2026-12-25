using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportDefinitionCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] string Name, [property: JsonRequired] string SourceReportId,
    [property: JsonRequired] ReportDesign Design, [property: JsonRequired] string[] SharedRoles)
{ public override string ToString() => nameof(ReportDefinitionCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportArchiveCommand([property: JsonRequired] uint ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportScheduleCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid DefinitionId, uint? ExpectedVersion, [property: JsonRequired] string Cadence,
    [property: JsonRequired] int MinuteOfDay, int? Weekday, int? MonthDay, [property: JsonRequired] bool Active, bool? EmailDelivery = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportRunCommand([property: JsonRequired] Guid Id);
// NP-10: starts a schedule the server paused (the owner, or a holder of config.approve for another person's schedule).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportScheduleResumeCommand([property: JsonRequired] uint ExpectedVersion);

public sealed record ReportSourceDto(string Id, string[] Columns, string? PeriodField);
// NP-10: PausedReason/PausedAt when the server paused the schedule (owner_unavailable, owner_permission_lost, owner_email_unverified, repeated_failures);
// ConsecutiveFailures and RetryAt show a schedule that keeps failing and when it is tried again.
public sealed record ReportScheduleDto(Guid Id, string Cadence, int MinuteOfDay, int? Weekday, int? MonthDay, bool Active, DateTimeOffset NextRunAt, DateTimeOffset? LastRunAt, long Revision, uint Version,
    bool EmailDelivery, string? PausedReason, DateTimeOffset? PausedAt, int ConsecutiveFailures, DateTimeOffset? RetryAt);
// A paused schedule of the company, shown to a holder of config.approve who may start it again. The report name and the owner's display name only.
public sealed record PausedScheduleDto(Guid ScheduleId, Guid DefinitionId, string DefinitionName, string? OwnerName, bool Mine, string PausedReason, DateTimeOffset PausedAt,
    int ConsecutiveFailures, long Revision, uint Version);
public sealed record ReportDefinitionDto(Guid Id, string Name, string SourceReportId, ReportDesign Design, string[] SharedRoles, bool Mine, string State, long Revision, uint Version,
    DateTimeOffset SavedAt, bool SourceAvailable, ReportScheduleDto? Schedule);
// Delivery: EMAIL when this server can send e-mail, IN_APP_ONLY otherwise. EmailAddressVerified: the reader has a verified sign-in e-mail (the only
// address a scheduled report can be sent to); the address itself is never returned.
public sealed record ReportCenterDto(ReportSourceDto[] Sources, ReportDefinitionDto[] Definitions, DashboardVesselDto[] Vessels, string[] Roles, bool CanShare, bool CanExport,
    int DueRuns, string Delivery, bool EmailAddressVerified, bool CanResumeOthers, PausedScheduleDto[] PausedSchedules);
public sealed record ReportDesignRowDto(string?[] Cells, string[] Withheld);
public sealed record ReportDesignResultDto(Guid DefinitionId, DateTimeOffset AsOf, DateOnly? From, DateOnly? To, string[] Columns, bool Grouped, ReportDesignRowDto[] Rows, int Total,
    int Offset, int Limit, bool HasMore, StandardReportCoverageDto Coverage, string Basis);
// DeliveryState null: no e-mail was asked for this run; otherwise PENDING, SENT, FAILED (DeliveryFailureCode) or NOT_CONFIGURED.
public sealed record ReportRunDto(Guid Id, Guid DefinitionId, string? DefinitionName, string Trigger, DateTimeOffset? DueAt, DateTimeOffset ProducedAt, string State, string? FailureCode, int RowCount,
    string? DeliveryState, string? DeliveryFailureCode);
public sealed record ReportInboxDto(ReportRunDto[] Items, int DueRuns, string Delivery);
public sealed record ReportRunDetailDto(ReportRunDto Run, ReportDesignResultDto? Result);

// v6 report-builder / saved-reports / scheduled-reports (Raporlar design: "Rapor yalnız kişinin görme yetkisi olan kayıtları içerir; paylaşılan
// raporda da her alıcı kendi yetkisi kadarını görür"). Data sources are the active standard reports the reader may read; every evaluation goes
// through StandardReportEndpoints.Evaluate with the reader's own scope. NP-10: a schedule fills the owner's in-app "ready reports" box on the server's
// own schedule (ReportScheduleWorker, the owner's CURRENT rights; no stored rights) or when the owner asks for the due runs, and optionally e-mails
// the owner's own verified address (report name, time, row count and a link; no rows).
public static class ReportDesignEndpoints
{
    private const string Read = "ReportDefinitionRead", Command = "ReportDefinitionCommand", Export = "ReportDefinitionExport";
    internal static bool EmailConfigured(IServiceProvider services) => services.GetServices<INoticeChannel>().SingleOrDefault(c => c.Code == DueNoticePolicy.Email) is { Configured: true };
    private static string Delivery(HttpContext h) => EmailConfigured(h.RequestServices) ? ReportDesignPolicy.DeliveryEmail : ReportDesignPolicy.DeliveryInAppOnly;
    // The reader's verified sign-in e-mail of an active account (the same rule as the reminder e-mail): the only address a report goes to.
    internal static async Task<string?> OwnerAddress(PoseidonDbContext db, Guid owner, CancellationToken ct) =>
        await db.LocalCredentials.AsNoTracking().Where(c => c.AccountId == owner && c.Status == "Active" && c.EmailVerifiedAt != null).Select(c => c.Email).SingleOrDefaultAsync(ct) is { } email &&
        InvitationDeliveryPolicy.ValidEmail(email) ? email : null;
    private static readonly JsonSerializerOptions Json = RiskCommands.Json;
    private sealed record Stored(string[] Columns, bool Grouped, ReportDesignRowDto[] Rows, StandardReportCoverageDto Coverage, DateTimeOffset AsOf, DateOnly? From, DateOnly? To);

    internal static bool CanUse(TrustedActor? a) => a?.CanRead == true;
    private static bool CanWrite(TrustedActor? a) => CanUse(a) && a!.HasWriteAttribution;
    private static bool CanShare(TrustedActor? a) => CanWrite(a) && ParameterEndpoints.Can(a, ReportDesignPolicy.SharePermission);
    // NP-10: a person may start another person's paused schedule with config.approve; never a service account.
    private static bool CanResumeOthers(HttpContext h, TrustedActor? a) => CanWrite(a) && ParameterEndpoints.Can(a, ReportDesignPolicy.ResumePermission) && HumanMembership.Is(h, a!);
    internal static string[] RoleCodes(TrustedActor a)
    {
        var ids = (a.RoleContext ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Guid.TryParse(x, out var id) ? id : Guid.Empty).ToHashSet();
        return [.. MembershipRoleBundles.All.Where(b => ids.Contains(b.RoleId)).Select(b => b.Code)];
    }
    private static string[] Shared(ReportDefinition d) => JsonSerializer.Deserialize<string[]>(d.SharedRolesJson, Json) ?? [];
    private static ReportDesign Design(ReportDefinition d) => JsonSerializer.Deserialize<ReportDesign>(d.DesignJson, Json) ?? throw new InvalidDataException("report_design_unavailable");
    internal static bool Visible(TrustedActor a, ReportDefinition d) => d.OwnerId == a.Id || d.State == ReportDesignPolicy.Active && Shared(d).Intersect(RoleCodes(a)).Any();

    public static void MapReportDesigns(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/reporting/definitions").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => Center(h, db)).WithName("ReportDefinitionList").Produces<ReportCenterDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ReportDefinitionCommand>(h, db, "ReportDefinitionSave", Command, false, null, null, (a, _) => CanWrite(a), c => c.Id, Save, FreshDefinition))
            .WithName("ReportDefinitionSave").Accepts<ReportDefinitionCommand>("application/json").Produces<ReportDefinitionDto>();
        g.MapPost("/{id:guid}/archive", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ReportArchiveCommand>(h, db, "ReportDefinitionArchive", Command, false, id, null,
                (a, _) => CanWrite(a), _ => id, Archive, FreshDefinition))
            .WithName("ReportDefinitionArchive").Accepts<ReportArchiveCommand>("application/json").Produces<ReportDefinitionDto>();
        g.MapPost("/schedules", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ReportScheduleCommand>(h, db, "ReportScheduleSave", Command, false, null, null, (a, _) => CanWrite(a),
                c => c.DefinitionId, Schedule, FreshDefinition))
            .WithName("ReportScheduleSave").Accepts<ReportScheduleCommand>("application/json").Produces<ReportDefinitionDto>();
        g.MapPost("/schedules/{id:guid}/resume", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ReportScheduleResumeCommand>(h, db, "ReportScheduleResume", Command, false, id, null,
                (a, _) => CanWrite(a), _ => id, c => Resume(c, h), (db2, a, _, sid, ct) => FreshSchedule(h, db2, a, sid, ct)))
            .WithName("ReportScheduleResume").Accepts<ReportScheduleResumeCommand>("application/json").Produces<ReportScheduleDto>()
            .WithSummary("Starts a schedule the server paused (invalid owner or repeated failures). The owner, or a person with config.approve for another person's schedule. The next occurrence is after now.");
        // Query values are declared for OpenAPI only; the handlers parse the raw query exactly.
        g.MapGet("/{id:guid}/result", (Guid id, HttpContext h, PoseidonDbContext db, [FromQuery] string? offset) => Result(id, h, db))
            .WithName("ReportDefinitionResult").Produces<ReportDesignResultDto>().Produces(422);
        g.MapGet("/{id:guid}/export", (Guid id, HttpContext h, PoseidonDbContext db, [FromQuery] string? format) => ExportFile(id, h, db))
            .WithName("ReportDefinitionExport").Produces(200, contentType: "text/csv").Produces(200, contentType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet").Produces(422)
            .WithSummary("CSV or XLSX copy of the saved report evaluated with the reader's rights. Requires reporting.run.export.");
        g.MapPost("/{id:guid}/runs", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ReportRunCommand>(h, db, "ReportRunCreate", Command, false, id, null, (a, _) => CanWrite(a),
                c => c.Id, c => Produce(c, h), FreshRun))
            .WithName("ReportRunCreate").Accepts<ReportRunCommand>("application/json").Produces<ReportRunDetailDto>();
        var inbox = app.MapGroup("/api/v1/reporting/inbox").RequireAuthorization("DirectoryRead");
        inbox.MapGet("", (HttpContext h, PoseidonDbContext db) => Inbox(h, db)).WithName("ReportInboxRead").Produces<ReportInboxDto>();
        inbox.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RunDetail(id, h, db)).WithName("ReportRunRead").Produces<ReportRunDetailDto>();
        inbox.MapPost("/due", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ReportRunCommand>(h, db, "ReportDueRunsProduce", Command, false, null, null, (a, _) => CanWrite(a),
                c => c.Id, c => ProduceDue(c, h), async (db2, a, _, _, ct) => await InboxDto(db2, a, RiskCommands.Now(h), Delivery(h), ct)))
            .WithName("ReportDueRunsProduce").Accepts<ReportRunCommand>("application/json").Produces<ReportInboxDto>()
            .WithSummary("Produces the owner's due scheduled runs (at most 5 per request) with the owner's current rights; the server also produces them on its own schedule. A run of an e-mailed schedule records its delivery state.");
    }

    // ---- Commands --------------------------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> Save(RiskContext<ReportDefinitionCommand> c)
    {
        var cmd = c.Command; var source = StandardReports.Find(cmd.SourceReportId);
        if (cmd.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        if (ReportDesignPolicy.Errors(cmd.Name, cmd.Design, source, cmd.SharedRoles, MembershipRoleBundles.Codes) is { Count: > 0 } errors) return RiskOutcome.Invalid(errors);
        // A source the author cannot read is refused like a missing one: the author would not see what the report shows.
        if (!StandardReportEndpoints.Readable(source!, c.Actor)) return RiskOutcome.Invalid(new() { ["sourceReportId"] = ["report_source_unavailable"] }, 422, "report_source_unavailable");
        if (cmd.Design.VesselId is { } vessel && !await RiskCommands.Vessels(c.Db, c.Actor, vessel).AnyAsync(c.Ct)) return RiskOutcome.Invalid(new() { ["design.vesselId"] = ["unknown_code"] });
        var row = await c.Db.ReportDefinitions.SingleOrDefaultAsync(d => d.Id == cmd.Id, c.Ct);
        if (row == null ? cmd.ExpectedVersion != null : row.OwnerId != c.Actor.Id ? true : row.Version != cmd.ExpectedVersion)
            return row != null && row.OwnerId != c.Actor.Id ? RiskOutcome.Fail(404, "resource_not_found") : RiskOutcome.Fail(409, "version_conflict");
        if (row?.State == ReportDesignPolicy.Archived) return RiskOutcome.Fail(409, "invalid_state");
        var shared = cmd.SharedRoles.Order(StringComparer.Ordinal).ToArray();
        // Sharing changes other people's lists: tenant configuration right. Keeping an existing share unchanged needs no extra right.
        if (!shared.SequenceEqual(row == null ? [] : Shared(row)) && !CanShare(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        if (row == null)
        {
            if (await c.Db.ReportDefinitions.CountAsync(d => d.OwnerId == c.Actor.Id && d.State == ReportDesignPolicy.Active, c.Ct) >= ReportDesignPolicy.MaxDefinitionsPerOwner)
                return RiskOutcome.Fail(422, "definition_limit_reached");
            row = new() { TenantId = c.Actor.TenantId, Id = cmd.Id, OwnerId = c.Actor.Id, Revision = 1 };
            c.Db.ReportDefinitions.Add(row);
        }
        else row.Revision++;
        row.Name = cmd.Name.Trim(); row.SourceReportId = source!.Id; row.DesignJson = JsonSerializer.Serialize(cmd.Design, Json); row.SharedRolesJson = JsonSerializer.Serialize(shared, Json);
        row.SavedAt = c.Now;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Archive(RiskContext<ReportArchiveCommand> c)
    {
        var row = await c.Db.ReportDefinitions.SingleOrDefaultAsync(d => d.Id == c.RouteId && d.OwnerId == c.Actor.Id, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State != ReportDesignPolicy.Active) return RiskOutcome.Fail(409, "invalid_state");
        row.State = ReportDesignPolicy.Archived; row.Revision++; row.SavedAt = c.Now;
        // An archived report is no longer produced on schedule.
        foreach (var s in await c.Db.ReportSchedules.Where(s => s.DefinitionId == row.Id && s.Active).ToArrayAsync(c.Ct)) { s.Active = false; s.Revision++; s.SavedAt = c.Now; }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Schedule(RiskContext<ReportScheduleCommand> c)
    {
        var cmd = c.Command;
        if (cmd.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        if (ReportDesignPolicy.ScheduleErrors(cmd.Cadence, cmd.MinuteOfDay, cmd.Weekday, cmd.MonthDay) is { Count: > 0 } errors) return RiskOutcome.Invalid(errors);
        var definition = await c.Db.ReportDefinitions.AsNoTracking().SingleOrDefaultAsync(d => d.Id == cmd.DefinitionId && d.OwnerId == c.Actor.Id, c.Ct);
        if (definition == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (definition.State != ReportDesignPolicy.Active) return RiskOutcome.Fail(409, "invalid_state");
        var row = await c.Db.ReportSchedules.SingleOrDefaultAsync(s => s.Id == cmd.Id, c.Ct);
        if (row == null ? cmd.ExpectedVersion != null : row.OwnerId != c.Actor.Id || row.DefinitionId != cmd.DefinitionId || row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row == null)
        {
            // One schedule per saved report keeps the ready-reports box readable.
            if (await c.Db.ReportSchedules.AnyAsync(s => s.DefinitionId == cmd.DefinitionId, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            if (await c.Db.ReportSchedules.CountAsync(s => s.OwnerId == c.Actor.Id && s.Active, c.Ct) >= ReportDesignPolicy.MaxSchedulesPerOwner) return RiskOutcome.Fail(422, "schedule_limit_reached");
            row = new() { TenantId = c.Actor.TenantId, Id = cmd.Id, DefinitionId = cmd.DefinitionId, OwnerId = c.Actor.Id, Revision = 1 };
            c.Db.ReportSchedules.Add(row);
        }
        else row.Revision++;
        row.Cadence = cmd.Cadence; row.MinuteOfDay = cmd.MinuteOfDay; row.Weekday = cmd.Weekday; row.MonthDay = cmd.MonthDay; row.Active = cmd.Active; row.SavedAt = c.Now;
        // NP-10: the owner switching a paused schedule on again starts it afresh (the pause and the failure count end; audited with the schedule).
        if (cmd.Active) Unpause(row);
        // NP-10: an older client that does not send the switch keeps the stored choice.
        row.EmailDelivery = cmd.EmailDelivery ?? row.EmailDelivery;
        row.NextRunAt = ReportDesignPolicy.Next(cmd.Cadence, cmd.MinuteOfDay, cmd.Weekday, cmd.MonthDay, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(definition.Id, definition.Revision);
    }

    internal static void Pause(ReportSchedule s, string reason, DateTimeOffset now) { s.Active = false; s.PausedReason = reason; s.PausedAt = now; s.RetryAt = null; }
    private static void Unpause(ReportSchedule s) { s.PausedReason = null; s.PausedAt = null; s.ConsecutiveFailures = 0; s.RetryAt = null; }
    // The company's REPORT_SCHEDULE_RULE (approved, MinimumPresent) or the product default 5. A rule that cannot be read does not loosen the limit.
    internal static async Task<int> FailuresBeforePause(PoseidonDbContext db, CancellationToken ct)
    {
        int? value = null;
        if (await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.ReportSchedule, ct) is { } rule)
            try { value = CompanyRuleEndpoints.Content(rule).MinimumPresent; } catch (Exception e) when (e is JsonException or InvalidDataException) { value = null; }
        return ReportDesignPolicy.FailuresBeforePause(value);
    }

    private static async Task<RiskOutcome> Resume(RiskContext<ReportScheduleResumeCommand> c, HttpContext h)
    {
        var row = await c.Db.ReportSchedules.SingleOrDefaultAsync(s => s.Id == c.RouteId, c.Ct);
        // Another person's schedule is not even named to someone who may not start it.
        if (row == null || row.OwnerId != c.Actor.Id && !CanResumeOthers(h, c.Actor)) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.PausedReason == null || row.Active) return RiskOutcome.Fail(409, "invalid_state");
        if (!await c.Db.ReportDefinitions.AnyAsync(d => d.Id == row.DefinitionId && d.State == ReportDesignPolicy.Active, c.Ct)) return RiskOutcome.Fail(409, "invalid_state");
        Unpause(row); row.Active = true; row.Revision++; row.SavedAt = c.Now;
        // Missed occurrences are not back-filled: the next one is after now.
        row.NextRunAt = ReportDesignPolicy.Next(row.Cadence, row.MinuteOfDay, row.Weekday, row.MonthDay, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<object?> FreshSchedule(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct) =>
        await db.ReportSchedules.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct) is { } s && (s.OwnerId == a.Id || CanResumeOthers(h, a)) ? ScheduleDto(s) : null;
    private static async Task<PausedScheduleDto[]> Paused(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var others = CanResumeOthers(h, a);
        var rows = await db.ReportSchedules.AsNoTracking().Where(s => s.PausedReason != null && (others || s.OwnerId == a.Id))
            .Join(db.ReportDefinitions.AsNoTracking(), s => s.DefinitionId, d => d.Id, (s, d) => new { s, d.Name, d.State })
            .Where(x => x.State == ReportDesignPolicy.Active).OrderByDescending(x => x.s.PausedAt).ThenBy(x => x.s.Id).Take(100).ToArrayAsync(ct);
        var names = await CrewComplianceEndpoints.AccountNames(h, db, a, rows.Select(x => x.s.OwnerId).Distinct(), ct);
        return [.. rows.Select(x => new PausedScheduleDto(x.s.Id, x.s.DefinitionId, x.Name, names.GetValueOrDefault(x.s.OwnerId), x.s.OwnerId == a.Id, x.s.PausedReason!, x.s.PausedAt!.Value,
            x.s.ConsecutiveFailures, x.s.Revision, x.s.Version))];
    }

    // One evaluation of a visible definition into the requester's box. A refusal is stored too: the box says why nothing was produced.
    private static async Task<ReportRun> Evaluate(HttpContext h, PoseidonDbContext db, TrustedActor a, ReportDefinition d, Guid runId, Guid? schedule, DateTimeOffset? due, DateTimeOffset now, CancellationToken ct)
    {
        var run = new ReportRun { TenantId = a.TenantId, Id = runId, DefinitionId = d.Id, ScheduleId = schedule, DueAt = due, RequestedBy = a.Id, ProducedAt = now,
            Trigger = schedule == null ? ReportDesignPolicy.Manual : ReportDesignPolicy.Scheduled };
        var (stored, code) = await Compute(h, db, a, d, ct);
        if (stored != null && stored.Rows.Length > ReportDesignPolicy.MaxStoredRows) (stored, code) = (null, "report_row_limit_exceeded");
        if (stored == null) { run.State = ReportDesignPolicy.Refused; run.FailureCode = code; }
        else { run.ResultJson = JsonSerializer.Serialize(stored, Json); run.RowCount = stored.Rows.Length; }
        db.ReportRuns.Add(run);
        return run;
    }
    // Keeps the newest runs of one person; older stored copies (and their delivery rows) are removed through the audited path.
    internal static async Task Retain(PoseidonDbContext db, Guid owner, CancellationToken ct)
    {
        var old = await db.ReportRuns.Where(r => r.RequestedBy == owner).OrderByDescending(r => r.ProducedAt).ThenByDescending(r => r.Id).Skip(ReportDesignPolicy.KeptRunsPerOwner).ToArrayAsync(ct);
        if (old.Length == 0) return;
        var ids = old.Select(r => r.Id).ToArray();
        db.ReportRunDeliveries.RemoveRange(await db.ReportRunDeliveries.Where(d => ids.Contains(d.RunId)).ToArrayAsync(ct));
        db.ReportRuns.RemoveRange(old);
        await db.SaveChangesAsync(ct);
    }

    private static async Task<RiskOutcome> Produce(RiskContext<ReportRunCommand> c, HttpContext h)
    {
        if (c.Command.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        var d = await c.Db.ReportDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == c.RouteId, c.Ct);
        if (d == null || !Visible(c.Actor, d)) return RiskOutcome.Fail(404, "resource_not_found");
        if (await c.Db.ReportRuns.AnyAsync(r => r.Id == c.Command.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        await Evaluate(h, c.Db, c.Actor, d, c.Command.Id, null, null, c.Now, c.Ct);
        await c.Db.SaveChangesAsync(c.Ct);
        await Retain(c.Db, c.Actor.Id, c.Ct);
        return RiskOutcome.Ok(c.Command.Id, 1);
    }

    private static async Task<RiskOutcome> ProduceDue(RiskContext<ReportRunCommand> c, HttpContext h)
    {
        if (c.Command.Id == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        var due = await c.Db.ReportSchedules.Where(s => s.OwnerId == c.Actor.Id && s.Active && s.NextRunAt <= c.Now).OrderBy(s => s.NextRunAt).ThenBy(s => s.Id)
            .Take(ReportDesignPolicy.MaxDueRunsPerRequest).ToArrayAsync(c.Ct);
        var email = EmailConfigured(h.RequestServices);
        foreach (var s in due) await ProduceOccurrence(h, c.Db, c.Actor, s, c.Now, email, c.Ct);
        await c.Db.SaveChangesAsync(c.Ct);
        await Retain(c.Db, c.Actor.Id, c.Ct);
        return RiskOutcome.Ok(c.Command.Id, Math.Max(1, due.Length));
    }

    // NP-10: one due occurrence of a schedule, shared by the owner's request and the server's schedule (ReportScheduleWorker). The owner is the
    // person as the server knows them NOW (null: no current account): no stored rights. Missed occurrences are not back-filled: one run for the
    // due occurrence, then the next one after now. A second producer of the same occurrence finds its run (or hits the unique index) and adds none.
    // NP-10 (55.01 paragraph:1178): an owner who is no longer valid pauses the schedule with the reason (no current account, the source right is gone,
    // or e-mail is asked while the server sends e-mail and the owner has no verified address). A refused run for any other reason counts as a failure;
    // N failures in a row (company rule, default 5) pause it too. A ready run ends the count. Every change goes through the audited SaveChanges path.
    internal static async Task<ReportRun?> ProduceOccurrence(HttpContext h, PoseidonDbContext db, TrustedActor? owner, ReportSchedule s, DateTimeOffset now, bool email, CancellationToken ct)
    {
        ReportRun? run = null; string? pause = null;
        if (!await db.ReportRuns.AnyAsync(r => r.ScheduleId == s.Id && r.DueAt == s.NextRunAt, ct))
        {
            var d = await db.ReportDefinitions.AsNoTracking().SingleAsync(x => x.Id == s.DefinitionId, ct);
            if (owner == null || owner.Id != s.OwnerId)
            {
                db.ReportRuns.Add(run = new() { TenantId = s.TenantId, Id = Guid.NewGuid(), DefinitionId = d.Id, ScheduleId = s.Id, DueAt = s.NextRunAt, RequestedBy = s.OwnerId, ProducedAt = now,
                    Trigger = ReportDesignPolicy.Scheduled, State = ReportDesignPolicy.Refused, FailureCode = ReportDesignPolicy.OwnerUnavailable });
                pause = ReportDesignPolicy.PausedOwnerUnavailable;
            }
            else
            {
                run = await Evaluate(h, db, owner, d, Guid.NewGuid(), s.Id, s.NextRunAt, now, ct);
                if (run.State == ReportDesignPolicy.Refused && StandardReports.Find(d.SourceReportId) is { DatasetState: StandardReports.Active } source && !StandardReportEndpoints.Readable(source, owner))
                    pause = ReportDesignPolicy.PausedOwnerPermission;
                else if (s.EmailDelivery && email && await OwnerAddress(db, s.OwnerId, ct) == null) pause = ReportDesignPolicy.PausedOwnerEmail;
            }
            if (pause == null)
            {
                if (run.State == ReportDesignPolicy.Ready) s.ConsecutiveFailures = 0;
                else
                {
                    var (failures, _, stop) = ReportDesignPolicy.AfterFailure(s.ConsecutiveFailures, await FailuresBeforePause(db, ct), now);
                    s.ConsecutiveFailures = failures; if (stop) pause = ReportDesignPolicy.PausedRepeatedFailures;
                }
            }
            s.RetryAt = null;
            // QA NP-10: a run refused because the owner has no current account sends nothing, not even the report name.
            if (s.EmailDelivery && run.FailureCode != ReportDesignPolicy.OwnerUnavailable)
                db.ReportRunDeliveries.Add(new() { TenantId = s.TenantId, Id = Guid.NewGuid(), RunId = run.Id, OwnerId = s.OwnerId, CreatedAt = now,
                    State = email ? ReportDesignPolicy.DeliveryPending : ReportDesignPolicy.DeliveryNotConfigured, NextAttemptAt = email ? now : null, CompletedAt = email ? null : now });
        }
        s.LastRunAt = now; s.NextRunAt = ReportDesignPolicy.Next(s.Cadence, s.MinuteOfDay, s.Weekday, s.MonthDay, now); s.Revision++; s.SavedAt = now;
        if (pause != null) Pause(s, pause, now);
        return run;
    }

    // ---- Evaluation ------------------------------------------------------------------------------------------------------
    private static async Task<(Stored? Result, string? Code)> Compute(HttpContext h, PoseidonDbContext db, TrustedActor a, ReportDefinition d, CancellationToken ct)
    {
        if (d.State != ReportDesignPolicy.Active) return (null, "invalid_state");
        var report = StandardReports.Find(d.SourceReportId);
        if (report == null || report.DatasetState != StandardReports.Active || !StandardReportEndpoints.Readable(report, a)) return (null, "report_source_unavailable");
        var design = Design(d);
        DateOnly? from = null, to = null;
        if (design.PeriodDays is { } days && report.PeriodField != null)
        {
            from = DateOnly.FromDateTime(RiskCommands.Now(h).UtcDateTime); to = from.Value.AddDays(days);
        }
        var evaluation = await StandardReportEndpoints.Evaluate(h, db, a, report, design.VesselId, from, to, ct);
        if (evaluation.Result is not { } loaded) return (null, evaluation.Code);
        var index = design.Columns.Select(c => Array.IndexOf(report.Columns, c)).ToArray();
        var rows = loaded.Rows.Select(r => new ReportDesignRowDto([.. index.Select(i => r.Cells[i])], [.. r.Withheld.Where(design.Columns.Contains)])).ToArray();
        if (design.GroupBy is not { } groupBy) return (new(design.Columns, false, rows, loaded.Coverage, evaluation.AsOf, from, to), null);
        var g = Array.IndexOf(design.Columns, groupBy);
        // Withheld and UNKNOWN are separate groups; neither is merged into a value.
        var grouped = rows.GroupBy(r => (Withheld: r.Withheld.Contains(groupBy), Value: r.Withheld.Contains(groupBy) ? null : r.Cells[g]))
            .OrderBy(x => x.Key.Withheld).ThenBy(x => x.Key.Value == null).ThenBy(x => x.Key.Value, StringComparer.Ordinal)
            .Select(x => new ReportDesignRowDto([x.Key.Value, x.Count().ToString(CultureInfo.InvariantCulture)], x.Key.Withheld ? [groupBy] : [])).ToArray();
        return (new([groupBy, "count"], true, grouped, loaded.Coverage, evaluation.AsOf, from, to), null);
    }
    private static ReportDesignResultDto Page(Guid id, Stored s, int offset) =>
        new(id, s.AsOf, s.From, s.To, s.Columns, s.Grouped, [.. s.Rows.Skip(offset).Take(StandardReports.PageSize)], s.Rows.Length, offset, StandardReports.PageSize,
            offset + StandardReports.PageSize < s.Rows.Length, s.Coverage, StandardReportEndpoints.Basis);

    // ---- Reads -----------------------------------------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, IResult? Failure)> Gate(HttpContext h, PoseidonDbContext db, string action, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _, extra)) return (null, await RiskCommands.Fail(h, action, 400, "invalid_query"));
        var a = RiskCommands.Actor(h);
        if (!CanUse(a) || db.TenantId != a!.TenantId) return (null, await RiskCommands.Fail(h, action, 403, "permission_denied"));
        return (a, null);
    }
    private static ReportScheduleDto ScheduleDto(ReportSchedule s) => new(s.Id, s.Cadence, s.MinuteOfDay, s.Weekday, s.MonthDay, s.Active, s.NextRunAt, s.LastRunAt, s.Revision, s.Version, s.EmailDelivery,
        s.PausedReason, s.PausedAt, s.ConsecutiveFailures, s.RetryAt);
    private static ReportDefinitionDto Dto(TrustedActor a, ReportDefinition d, ReportSchedule? s) => new(d.Id, d.Name, d.SourceReportId, Design(d),
        d.OwnerId == a.Id ? Shared(d) : [], d.OwnerId == a.Id, d.State, d.Revision, d.Version, d.SavedAt,
        StandardReports.Find(d.SourceReportId) is { DatasetState: StandardReports.Active } r && StandardReportEndpoints.Readable(r, a), d.OwnerId == a.Id && s != null ? ScheduleDto(s) : null);
    private static async Task<object?> FreshDefinition(PoseidonDbContext db, TrustedActor a, Guid? _, Guid id, CancellationToken ct)
    {
        var d = await db.ReportDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (d == null || !Visible(a, d)) return null;
        return Dto(a, d, await db.ReportSchedules.AsNoTracking().SingleOrDefaultAsync(s => s.DefinitionId == id, ct));
    }
    private static async Task<int> DueCount(PoseidonDbContext db, TrustedActor a, DateTimeOffset now, CancellationToken ct) =>
        await db.ReportSchedules.AsNoTracking().CountAsync(s => s.OwnerId == a.Id && s.Active && s.NextRunAt <= now, ct);

    private static async Task<IResult> Center(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Gate(h, db, Read); if (failure != null) return failure;
        var ct = h.RequestAborted; var roles = RoleCodes(a!);
        var sources = StandardReports.All.Where(r => r.DatasetState == StandardReports.Active && StandardReportEndpoints.Readable(r, a!))
            .Select(r => new ReportSourceDto(r.Id, r.Columns, r.PeriodField)).ToArray();
        var candidates = await db.ReportDefinitions.AsNoTracking().Where(d => d.OwnerId == a!.Id || d.State == ReportDesignPolicy.Active && d.SharedRolesJson != "[]")
            .OrderBy(d => d.State).ThenBy(d => d.Name).Take(500).ToArrayAsync(ct);
        var visible = candidates.Where(d => Visible(a!, d)).ToArray(); var ids = visible.Select(d => d.Id).ToArray();
        var schedules = await db.ReportSchedules.AsNoTracking().Where(s => ids.Contains(s.DefinitionId)).ToDictionaryAsync(s => s.DefinitionId, ct);
        var vessels = (await MetricEndpoints.Vessels(a!.Scope(db.Vessels.AsNoTracking()), ct)).Take(MetricRegistry.MaxSourceVessels)
            .Select(v => new DashboardVesselDto(v.Id, v.Code, v.Name, v.Kind.ToString())).ToArray();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new ReportCenterDto(sources, [.. visible.Select(d => Dto(a, d, schedules.GetValueOrDefault(d.Id)))], vessels, MembershipRoleBundles.Codes,
            CanShare(a), StandardReportEndpoints.CanExport(a), await DueCount(db, a, RiskCommands.Now(h), ct), Delivery(h), await OwnerAddress(db, a.Id, ct) != null,
            CanResumeOthers(h, a), await Paused(h, db, a, ct)), Json);
    }

    private static async Task<IResult> Result(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Gate(h, db, Read, ["offset"]); if (failure != null) return failure;
        var offset = 0;
        if (h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > StandardReports.MaxRows))
            return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var d = await db.ReportDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, h.RequestAborted);
        if (d == null || !Visible(a!, d)) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        var (stored, code) = await Compute(h, db, a!, d, h.RequestAborted);
        if (stored == null) return await RiskCommands.Fail(h, Read, code switch { "resource_not_found" => 404, "report_row_limit_exceeded" => 422, "invalid_state" => 409, _ => 403 }, code!, id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(Page(id, stored, offset), Json);
    }

    private static async Task<IResult> ExportFile(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Gate(h, db, Export, ["format", "lang"]); if (failure != null) return failure;
        var format = h.Request.Query["format"].ToString(); var lang = h.Request.Query["lang"].ToString();
        if (format is not ("csv" or "xlsx") || lang.Length > 0 && (lang.Length > 10 || !lang.All(c => char.IsAsciiLetter(c) || c == '-')))
            return await RiskCommands.Fail(h, Export, 400, "invalid_query");
        if (!StandardReportEndpoints.CanExport(a)) return await RiskCommands.Fail(h, Export, 403, "permission_denied", id);
        var d = await db.ReportDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, h.RequestAborted);
        if (d == null || !Visible(a!, d)) return await RiskCommands.Fail(h, Export, 404, "resource_not_found", id);
        var (stored, code) = await Compute(h, db, a!, d, h.RequestAborted);
        if (stored == null) return await RiskCommands.Fail(h, Export, code switch { "resource_not_found" => 404, "report_row_limit_exceeded" => 422, "invalid_state" => 409, _ => 403 }, code!, id);
        var rows = stored.Rows.Select(r => (IReadOnlyList<string?>)r.Cells.Select((cell, i) => r.Withheld.Contains(stored.Columns[i]) ? StandardReportEndpoints.Withheld : cell).ToArray()).ToArray();
        await RiskCommands.Audit(h, Export, "Success", id);
        return format == "csv"
            ? Results.File(Encoding.UTF8.GetBytes("﻿" + StandardReports.Csv(stored.Columns, rows)), "text/csv; charset=utf-8", "poseidon-report.csv")
            : Results.File(ImportWorkbook.Workbook(Headers(h, stored.Columns, lang), rows.Select(r => (IReadOnlyList<string?>)r.Select(ImportWorkbook.SafeCell).ToArray())),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "poseidon-report.xlsx");
    }

    // UAT4-XLSX-HEADERS-20261207: localized header row (TR/EN) from ?lang= or Accept-Language; the CSV keeps its keys (the client relabels it).
    internal static string[] Headers(HttpContext h, IEnumerable<string> columns, string? lang)
    {
        var language = ReportColumnLabels.Language(lang, h.Request.GetTypedHeaders().AcceptLanguage.Select(x => (x.Value.Value ?? "", x.Quality ?? 1d)));
        return [.. columns.Select(c => ImportWorkbook.SafeCell(ReportColumnLabels.Label(c, language))!)];
    }

    private static ReportRunDto RunDto(ReportRun r, string? name, ReportRunDelivery? d) =>
        new(r.Id, r.DefinitionId, name, r.Trigger, r.DueAt, r.ProducedAt, r.State, r.FailureCode, r.RowCount, d?.State, d?.FailureCode);
    private static async Task<ReportInboxDto> InboxDto(PoseidonDbContext db, TrustedActor a, DateTimeOffset now, string delivery, CancellationToken ct)
    {
        var runs = await db.ReportRuns.AsNoTracking().Where(r => r.RequestedBy == a.Id).OrderByDescending(r => r.ProducedAt).ThenByDescending(r => r.Id).Take(ReportDesignPolicy.KeptRunsPerOwner)
            .Select(r => new { r.Id, r.DefinitionId, r.ScheduleId, r.Trigger, r.DueAt, r.ProducedAt, r.State, r.FailureCode, r.RowCount }).ToArrayAsync(ct);
        var ids = runs.Select(r => r.DefinitionId).Distinct().ToArray(); var runIds = runs.Select(r => r.Id).ToArray();
        // A definition that is no longer visible keeps its stored run, but not its name.
        var names = (await db.ReportDefinitions.AsNoTracking().Where(d => ids.Contains(d.Id)).ToArrayAsync(ct)).Where(d => Visible(a, d)).ToDictionary(d => d.Id, d => d.Name);
        var deliveries = await db.ReportRunDeliveries.AsNoTracking().Where(d => runIds.Contains(d.RunId)).ToDictionaryAsync(d => d.RunId, ct);
        return new([.. runs.Select(r => new ReportRunDto(r.Id, r.DefinitionId, names.GetValueOrDefault(r.DefinitionId), r.Trigger, r.DueAt, r.ProducedAt, r.State, r.FailureCode, r.RowCount,
            deliveries.GetValueOrDefault(r.Id)?.State, deliveries.GetValueOrDefault(r.Id)?.FailureCode))], await DueCount(db, a, now, ct), delivery);
    }
    private static async Task<IResult> Inbox(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Gate(h, db, Read); if (failure != null) return failure;
        var dto = await InboxDto(db, a!, RiskCommands.Now(h), Delivery(h), h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(dto, Json);
    }
    private static async Task<object?> FreshRun(PoseidonDbContext db, TrustedActor a, Guid? _, Guid id, CancellationToken ct)
    {
        var r = await db.ReportRuns.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.RequestedBy == a.Id, ct);
        if (r == null) return null;
        var d = await db.ReportDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == r.DefinitionId, ct);
        // HARDEN-03-F1: a stored copy is shown only while the reader may still read its source; a right withdrawn after the run hides its rows.
        var stored = r.State == ReportDesignPolicy.Ready && ShowsStored(a, d) ? JsonSerializer.Deserialize<Stored>(r.ResultJson, Json) : null;
        var delivery = await db.ReportRunDeliveries.AsNoTracking().SingleOrDefaultAsync(x => x.RunId == r.Id, ct);
        return new ReportRunDetailDto(RunDto(r, d != null && Visible(a, d) ? d.Name : null, delivery), stored == null ? null : new ReportDesignResultDto(r.DefinitionId, stored.AsOf, stored.From, stored.To, stored.Columns, stored.Grouped, stored.Rows, stored.Rows.Length, 0, stored.Rows.Length,
            false, stored.Coverage, StandardReportEndpoints.Basis));
    }
    // HARDEN-03-F1: the rows of a stored run, produced under the rights of that moment, leave only to a reader who can still see the definition
    // and still reads its active source report (the module's own reading gate included). Otherwise the run is listed without its rows.
    internal static bool ShowsStored(TrustedActor a, ReportDefinition? d) => d != null && Visible(a, d) &&
        StandardReports.Find(d.SourceReportId) is { DatasetState: StandardReports.Active } source && StandardReportEndpoints.Readable(source, a);
    private static async Task<IResult> RunDetail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Gate(h, db, Read); if (failure != null) return failure;
        if (await FreshRun(db, a!, null, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, Json);
    }
}
