using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-HR-SHIFT / 52.01 Rev6 (paragraph:459-529, 547-582, 599-782): shift templates, rosters and reported attendance of shore
// personnel as a section of the 13.05 people-workspace. Nothing here writes to crew work/rest records, crew duty, assignments,
// accounts or readiness. A working-time limit, a break rule or an overtime value applies only when the company approved its own setting.
public sealed record HrShiftCapabilitiesDto(bool TemplateRead, bool TemplateWrite, bool TemplateApprove, bool RosterRead, bool RosterWrite, bool RosterApprove,
    bool AttendanceRead, bool AttendanceCapture, bool AttendanceVerify, bool Self, bool AccountWrite, bool AccountApprove);
public sealed record HrShiftTemplateDto(Guid Id, Guid SeriesId, int RevisionNo, Guid LegalEntityId, string Code, string Name, string WorkCategory, string StartTime, string EndTime, int EndDayOffset,
    int RequiredCount, int? BreakMinutes, string State, DateTimeOffset? ApprovedAt, long Revision, uint Version, string[] AllowedActions, HrStateChangeDto[]? StateChanges = null);
public sealed record HrShiftRosterSummaryDto(Guid Id, Guid SeriesId, int RevisionNo, Guid LegalEntityId, Guid? DepartmentId, string? DepartmentCode, string? DepartmentName, string PeriodFrom, string PeriodTo,
    string ZoneId, string State, DateTimeOffset? SubmittedAt, DateTimeOffset? PublishedAt, string ClosingState, DateTimeOffset? ClosedAt, long Revision, uint Version);
public sealed record HrShiftVersionDto(Guid Id, int RevisionNo, string State, DateTimeOffset? PublishedAt);
// Conflicts carry only a closed kind: never a leave type, a reason, a source or another record.
public sealed record HrShiftPersonDto(Guid AssignmentId, Guid EmploymentId, Guid PersonId, HrPersonLabelDto? Person, string[] Conflicts, string? Acknowledgement);
// The company setting a plan was checked with, and what that check found. It is the company's own rule and not the law.
public sealed record HrAppliedRuleDto(Guid Id, string Code, string Name, int RevisionNo);
public sealed record HrWorkTimeViolationDto(Guid PersonId, HrPersonLabelDto? Person, string Kind, string Day, int Minutes, int Limit);
public sealed record HrShiftDto(Guid Id, Guid TemplateId, string TemplateCode, string TemplateName, string WorkCategory, string WorkDate, DateTimeOffset StartAt, DateTimeOffset EndAt,
    int RequiredCount, bool Started, HrShiftPersonDto[] People);
// Blocker is the reason why this version cannot be submitted or published now. HiddenConflicts lists the kinds this reader may not
// see: a person without a mark is then not proven to be free. NotConfigured lists the rules that do not exist; they are never a pass.
public sealed record HrShiftRosterDto(Guid Id, HrShiftRosterSummaryDto Roster, HrShiftDto[] Shifts, HrShiftVersionDto[] Versions, string? Blocker, string[] HiddenConflicts, HrAppliedRuleDto? WorkTimeRule, HrWorkTimeViolationDto[] Violations, string[] NotConfigured,
    string[] AllowedActions, HrStateChangeDto[]? StateChanges = null);
public sealed record HrShiftAttendanceDto(Guid Id, Guid AssignmentId, DateTimeOffset ActualFrom, DateTimeOffset? ActualTo, int? BreakMinutes, int? WorkedMinutes, Guid? PreviousId, string? Statement, string SourceKind, string SourceRef, string State, DateTimeOffset RecordedAt,
    DateTimeOffset? VerifiedAt, long Revision, uint Version, string[] AllowedActions, HrStateChangeDto[]? StateChanges = null);
// WorkRestVesselIds: where this person also has a crew record and the reader may open its work/rest screen. It is a link, not a copy.
public sealed record HrShiftAttendanceRowDto(Guid AssignmentId, Guid PersonId, HrPersonLabelDto? Person, string TemplateCode, string TemplateName, string WorkDate, DateTimeOffset PlannedFrom, DateTimeOffset PlannedTo,
    string EmployeeNo, bool CanRecord, HrShiftAttendanceDto? Attendance, HrShiftAttendanceDto? Correction, int AnnulledCount, Guid[] WorkRestVesselIds);
// Hours only. Null: something needed for the value is unknown; it is never counted as zero. Overtime covers the whole weeks that touch the plan.
public sealed record HrShiftTotalDto(Guid PersonId, HrPersonLabelDto? Person, string EmployeeNo, int? PlannedMinutes, int? WorkedMinutes, int? OvertimeMinutes, int WithoutVerified);
public sealed record HrShiftAttendanceSheetDto(HrShiftRosterSummaryDto Roster, HrShiftAttendanceRowDto[] Rows, HrShiftTotalDto[] Totals, HrAppliedRuleDto? WorkTimeRule, string? ClosingBlocker, bool CanImport, string[] NotConfigured, string[] AllowedActions);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftTemplateCreateCommand(Guid? LegalEntityId, string? Code, Guid? RevisionOfId, string? Name, string? WorkCategory, string? StartTime, string? EndTime, int? EndDayOffset, int? RequiredCount, int? BreakMinutes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftTemplateUpdateCommand(uint? ExpectedVersion, string? Name, string? WorkCategory, string? StartTime, string? EndTime, int? EndDayOffset, int? RequiredCount, int? BreakMinutes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftActionCommand(uint? ExpectedVersion, string? Action, string? ReasonCode);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftRosterCreateCommand(Guid? LegalEntityId, Guid? DepartmentId, string? PeriodFrom, string? PeriodTo);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftReviseCommand(uint? ExpectedVersion);
// paragraph:519 amend. AddShifts: TemplateId, WorkDates, optional RequiredCount and Fold. GenerateShifts: the same with a weekly pattern instead of the days. RemoveShifts: ShiftIds. Assign: EmploymentId, ShiftIds. Unassign: AssignmentIds.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftRosterAmendCommand(uint? ExpectedVersion, string? Action, Guid? TemplateId, string[]? WorkDates, int? RequiredCount, int? Fold, Guid? EmploymentId, Guid[]? ShiftIds, Guid[]? AssignmentIds,
    string? From = null, string? To = null, int[]? Weekdays = null, int? EveryWeeks = null, bool? SkipHolidays = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
// CorrectsId: the verified record that this one replaces after it is verified itself.
public sealed record HrShiftAttendanceCreateCommand(Guid? AssignmentId, DateTimeOffset? ActualFrom, DateTimeOffset? ActualTo, string? SourceKind, string? SourceRef, int? BreakMinutes = null, Guid? CorrectsId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftAttendanceUpdateCommand(uint? ExpectedVersion, DateTimeOffset? ActualFrom, DateTimeOffset? ActualTo, string? SourceKind, string? SourceRef, int? BreakMinutes = null);

public static partial class HrEndpoints
{
    // paragraph:487/494/588/598/795: a check exists only as far as the company's own setting states it. The shared person reservation has no owner yet.
    private static string[] ShiftRulesMissing(HrWorkTimeContent? rule) => [.. HrWorkTimePolicy.Missing(rule), "PersonReservation"];
    private const string OwnShifts = "hr.shift.self";

    internal static bool ShowsShifts(TrustedActor? a) => Allowed(a, OwnShifts) || Allowed(a, "hr.shift.roster.read") || Allowed(a, "hr.shift.template.read");
    private static HrShiftCapabilitiesDto ShiftCapabilities(HttpContext h, TrustedActor a) => new(Allowed(a, "hr.shift.template.read"), Writes(a, "hr.shift.template.write"), Decides(h, a, "hr.shift.template.approve"),
        Allowed(a, "hr.shift.roster.read"), Writes(a, "hr.shift.roster.write"), Decides(h, a, "hr.shift.roster.approve"),
        Allowed(a, "hr.shift.attendance.read"), Writes(a, "hr.shift.attendance.capture"), Decides(h, a, "hr.shift.attendance.verify"),
        Writes(a, OwnShifts), Writes(a, "hr.person.account.write"), Decides(h, a, "hr.person.account.approve"));

    private static void MapShifts(RouteGroupBuilder g)
    {
        g.MapGet("/shift-templates", (HttpContext h, string? legalEntityId, string? state) => ListShiftTemplates(h)).WithName("HrListShiftTemplates")
            .Produces<HrListDto<HrShiftTemplateDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/shift-rosters", (HttpContext h, string? legalEntityId, string? state) => ListShiftRosters(h)).WithName("HrListShiftRosters")
            .Produces<HrListDto<HrShiftRosterSummaryDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/shift-rosters/{id:guid}", (Guid id, HttpContext h) => GetShiftRoster(id, h)).WithName("HrGetShiftRoster")
            .Produces<HrShiftRosterDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/shift-rosters/{id:guid}/attendance", (Guid id, HttpContext h) => GetShiftAttendance(id, h)).WithName("HrGetShiftAttendance")
            .WithSummary("Planned assignments of one roster version next to the reported attendance; a missing record is not an absence")
            .Produces<HrShiftAttendanceSheetDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);

        Command<HrShiftTemplateCreateCommand, HrShiftTemplateDto>(g.MapPost("/shift-templates", (Delegate)((HttpContext h) =>
            Run<HrShiftTemplateCreateCommand>(h, "HrShiftTemplateCreate", "hr.shift.template.write", null, null, CreateShiftTemplate, ShiftTemplateRepresentation))), "HrCreateShiftTemplate");
        Command<HrShiftTemplateUpdateCommand, HrShiftTemplateDto>(g.MapPut("/shift-templates/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrShiftTemplateUpdateCommand>(h, "HrShiftTemplateUpdate", "hr.shift.template.write", id, null, UpdateShiftTemplate, ShiftTemplateRepresentation)), "HrUpdateShiftTemplate");
        Command<HrShiftActionCommand, HrShiftTemplateDto>(g.MapPost("/shift-templates/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrShiftActionCommand>(h, "HrShiftTemplateStatus", "hr.shift.template.write", id, null, ShiftTemplateStatus, ShiftTemplateRepresentation)), "HrChangeShiftTemplateStatus");
        Command<HrShiftActionCommand, HrShiftTemplateDto>(g.MapPost("/shift-templates/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrShiftActionCommand>(h, "HrShiftTemplateDecision", "hr.shift.template.approve", id, null, DecideShiftTemplate, ShiftTemplateRepresentation)), "HrDecideShiftTemplate");
        Command<HrShiftRosterCreateCommand, HrShiftRosterDto>(g.MapPost("/shift-rosters", (Delegate)((HttpContext h) =>
            Run<HrShiftRosterCreateCommand>(h, "HrShiftRosterCreate", "hr.shift.roster.write", null, null, CreateShiftRoster, ShiftRosterRepresentation))), "HrCreateShiftRoster");
        Command<HrShiftReviseCommand, HrShiftRosterDto>(g.MapPost("/shift-rosters/{id:guid}/revisions", (Guid id, HttpContext h) =>
            Run<HrShiftReviseCommand>(h, "HrShiftRosterRevise", "hr.shift.roster.write", id, null, ReviseShiftRoster, ShiftRosterRepresentation)), "HrReviseShiftRoster");
        Command<HrShiftRosterAmendCommand, HrShiftRosterDto>(g.MapPost("/shift-rosters/{id:guid}/amendments", (Guid id, HttpContext h) =>
            Run<HrShiftRosterAmendCommand>(h, "HrShiftRosterAmend", "hr.shift.roster.write", id, null, AmendShiftRoster, ShiftRosterRepresentation)), "HrAmendShiftRoster");
        Command<HrShiftActionCommand, HrShiftRosterDto>(g.MapPost("/shift-rosters/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrShiftActionCommand>(h, "HrShiftRosterStatus", "hr.shift.roster.write", id, null, ShiftRosterStatus, ShiftRosterRepresentation)), "HrChangeShiftRosterStatus");
        Command<HrShiftActionCommand, HrShiftRosterDto>(g.MapPost("/shift-rosters/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrShiftActionCommand>(h, "HrShiftRosterDecision", "hr.shift.roster.approve", id, null, DecideShiftRoster, ShiftRosterRepresentation)), "HrDecideShiftRoster");
        Command<HrShiftAttendanceCreateCommand, HrShiftAttendanceDto>(g.MapPost("/shift-attendance", (Delegate)((HttpContext h) =>
            Run<HrShiftAttendanceCreateCommand>(h, "HrShiftAttendanceCreate", "hr.shift.attendance.capture", null, null, CreateShiftAttendance, ShiftAttendanceRepresentation))), "HrCreateShiftAttendance");
        Command<HrShiftAttendanceUpdateCommand, HrShiftAttendanceDto>(g.MapPut("/shift-attendance/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrShiftAttendanceUpdateCommand>(h, "HrShiftAttendanceUpdate", "hr.shift.attendance.capture", id, null, UpdateShiftAttendance, ShiftAttendanceRepresentation)), "HrUpdateShiftAttendance");
        Command<HrShiftActionCommand, HrShiftAttendanceDto>(g.MapPost("/shift-attendance/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrShiftActionCommand>(h, "HrShiftAttendanceDecision", "hr.shift.attendance.verify", id, null, DecideShiftAttendance, ShiftAttendanceRepresentation)), "HrDecideShiftAttendance");
    }

    private static Outcome RefuseShift(string code) => Outcome.Fail(code switch
    {
        "separation_of_duties" => 403,
        "hr_shift_time_invalid" or "hr_shift_local_ambiguous" or "hr_shift_limit" or "hr_shift_unfilled" or "hr_shift_roster_empty" or "hr_shift_pattern_empty" or "hr_work_time_violation" or "hr_work_time_rule_missing" or "hr_period_outside_employment" or
            "hr_attendance_open" or "hr_attendance_outside_shift" or "hr_shift_period_running" or "hr_shift_attendance_open" or "hr_shift_case_open" or "hr_shift_attendance_missing" => 422,
        _ => 409
    }, code);
    private static string Day(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Wall(TimeOnly value) => value.ToString("HH:mm", CultureInfo.InvariantCulture);

    // ---------- Templates ----------
    private static void Fill(HrShiftTemplate row, string name, string category, string? start, string? end, int endDayOffset, int requiredCount, int? breakMinutes) =>
        (row.Name, row.WorkCategory, row.StartTime, row.EndTime, row.EndDayOffset, row.RequiredCount, row.BreakMinutes) =
            (name.Trim(), category, HrShiftPolicy.ParseTime(start)!.Value, HrShiftPolicy.ParseTime(end)!.Value, endDayOffset, requiredCount, breakMinutes);

    private static async Task<Outcome> CreateShiftTemplate(Ctx c, Guid? _, Guid? __, HrShiftTemplateCreateCommand cmd)
    {
        var errors = HrShiftPolicy.ValidateTemplate(cmd.Name, cmd.WorkCategory, cmd.StartTime, cmd.EndTime, cmd.EndDayOffset, cmd.RequiredCount, cmd.BreakMinutes);
        // A new version keeps the company and the code of its series; only a new template states them.
        if ((cmd.LegalEntityId is null) != (cmd.RevisionOfId is not null) || cmd.LegalEntityId == Guid.Empty) errors["legalEntityId"] = ["required_only_for_new_template"];
        if (cmd.RevisionOfId is null ? HrDepartmentPolicy.Validate(cmd.Code, true, "x", null).Count > 0 : cmd.Code != null) errors["code"] = ["code_required_only_for_new_template"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var row = new HrShiftTemplate { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), Code = "", Name = "", WorkCategory = "", CreatedBy = c.ActorId, CreatedAt = c.Now, Authors = [c.ActorId] };
        if (cmd.RevisionOfId is { } previous)
        {
            var source = await c.Db.HrShiftTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == previous, c.Ct);
            if (source == null) return Outcome.Fail(404, "resource_not_found");
            if (source.State != "Active") return Outcome.Fail(409, "invalid_transition");
            var series = await c.Db.HrShiftTemplates.AsNoTracking().Where(x => x.SeriesId == source.SeriesId).Select(x => new { x.RevisionNo, x.State }).ToArrayAsync(c.Ct);
            if (series.Any(x => x.State == "Draft")) return RefuseShift("hr_shift_revision_open");
            (row.SeriesId, row.RevisionNo, row.LegalEntityId, row.Code, row.Authors) =
                (source.SeriesId, series.Max(x => x.RevisionNo) + 1, source.LegalEntityId, source.Code, HrShiftPolicy.WithAuthor(source.Authors, c.ActorId));
        }
        else
        {
            var (entity, code) = (cmd.LegalEntityId!.Value, HrDepartmentPolicy.NormalizeCode(cmd.Code!));
            if (!await c.Db.Companies.AnyAsync(x => x.Id == entity, c.Ct)) return Outcome.Fail(404, "resource_not_found");
            if (await c.Db.HrShiftTemplates.AnyAsync(x => x.LegalEntityId == entity && x.Code == code && x.RevisionNo == 1 && x.State != "Cancelled", c.Ct)) return RefuseShift("hr_shift_template_code_duplicate");
            (row.SeriesId, row.LegalEntityId, row.Code) = (row.Id, entity, code);
        }
        Fill(row, cmd.Name!, cmd.WorkCategory!, cmd.StartTime, cmd.EndTime, cmd.EndDayOffset!.Value, cmd.RequiredCount!.Value, cmd.BreakMinutes);
        c.Db.HrShiftTemplates.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateShiftTemplate(Ctx c, Guid? id, Guid? _, HrShiftTemplateUpdateCommand cmd)
    {
        var row = await c.Db.HrShiftTemplates.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrShiftPolicy.ValidateTemplate(cmd.Name, cmd.WorkCategory, cmd.StartTime, cmd.EndTime, cmd.EndDayOffset, cmd.RequiredCount, cmd.BreakMinutes);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        Fill(row, cmd.Name!, cmd.WorkCategory!, cmd.StartTime, cmd.EndTime, cmd.EndDayOffset!.Value, cmd.RequiredCount!.Value, cmd.BreakMinutes);
        (row.Authors, row.Revision) = (HrShiftPolicy.WithAuthor(row.Authors, c.ActorId), checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveShiftTemplate(Ctx c, HrShiftTemplate row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "ShiftTemplate", row.Id, row.State, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> ShiftTemplateStatus(Ctx c, Guid? id, Guid? _, HrShiftActionCommand cmd)
    {
        var row = await c.Db.HrShiftTemplates.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Cancel"]) is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        return row.State == "Draft" ? MoveShiftTemplate(c, row, "Cancelled", cmd.ReasonCode) : Outcome.Fail(409, "invalid_transition");
    }
    private static async Task<Outcome> DecideShiftTemplate(Ctx c, Guid? id, Guid? _, HrShiftActionCommand cmd)
    {
        if (DecisionDenied(c, "hr.shift.template.approve") is { } denied) return denied;
        var row = await c.Db.HrShiftTemplates.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Retire"], "Approve") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != (cmd.Action == "Retire" ? "Active" : "Draft")) return Outcome.Fail(409, "invalid_transition");
        // Rosters keep their own instants, so a retired or replaced template never moves a planned shift (paragraph:493).
        if (cmd.Action == "Retire") return MoveShiftTemplate(c, row, "Retired", cmd.ReasonCode);
        if (!HrShiftPolicy.Independent(c.ActorId, row.Authors)) return RefuseShift("separation_of_duties");
        if (await CompanyStatus(c, row.LegalEntityId) != "Active") return Outcome.Fail(409, "hr_legal_entity_inactive");
        var current = await c.Db.HrShiftTemplates.SingleOrDefaultAsync(x => x.SeriesId == row.SeriesId && x.State == "Active", c.Ct);
        if (current == null && row.RevisionNo > 1) return RefuseShift("hr_shift_template_inactive"); // the series was retired meanwhile
        if (current != null)
        {
            MoveShiftTemplate(c, current, "Superseded", null);
            await c.Db.SaveChangesAsync(c.Ct); // the old version leaves before the new one enters the unique index
        }
        (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        return MoveShiftTemplate(c, row, "Active", null);
    }
    private static Task<string> CompanyStatus(Ctx c, Guid id) => c.Db.Companies.AsNoTracking().Where(x => x.Id == id).Select(x => x.LegalEntityStatus).SingleAsync(c.Ct);

    // ---------- Rosters ----------
    private static async Task<Outcome> CreateShiftRoster(Ctx c, Guid? _, Guid? __, HrShiftRosterCreateCommand cmd)
    {
        var (from, to) = (HrShiftPolicy.ParseDate(cmd.PeriodFrom), HrShiftPolicy.ParseDate(cmd.PeriodTo));
        var errors = HrShiftPolicy.ValidatePeriod(from, to);
        if (cmd.LegalEntityId is null || cmd.LegalEntityId == Guid.Empty) errors["legalEntityId"] = ["required"];
        if (cmd.DepartmentId == Guid.Empty) errors["departmentId"] = ["invalid"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var company = await c.Db.Companies.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.LegalEntityId, c.Ct);
        if (company == null) return Outcome.Fail(404, "resource_not_found");
        // The calendar days of a roster are days in the company's own recorded time zone; no zone is guessed.
        if (company.LegalEntityStatus != "Active" || company.HrTimeZone is not { } zone) return Outcome.Fail(409, "hr_legal_entity_inactive");
        if (cmd.DepartmentId is { } department)
        {
            var state = await c.Db.HrDepartments.AsNoTracking().Where(x => x.Id == department && x.LegalEntityId == company.Id).Select(x => x.State).SingleOrDefaultAsync(c.Ct);
            if (state == null) return Outcome.Fail(404, "resource_not_found");
            if (state != "Active") return RefuseShift("hr_shift_department_inactive");
        }
        var row = new HrShiftRoster { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), LegalEntityId = company.Id, DepartmentId = cmd.DepartmentId, PeriodFrom = from!.Value, PeriodTo = to!.Value,
            ZoneId = zone, CreatedBy = c.ActorId, CreatedAt = c.Now, Authors = [c.ActorId] };
        row.SeriesId = row.Id;
        if (await RosterOverlaps(c, row)) return RefuseShift("hr_shift_roster_overlap");
        c.Db.HrShiftRosters.Add(row);
        return Outcome.Ok(row.Id);
    }
    // One unit has one plan for a day; a change is a new version of that plan and not a second plan.
    private static Task<bool> RosterOverlaps(Ctx c, HrShiftRoster row) => c.Db.HrShiftRosters.AnyAsync(x => x.SeriesId != row.SeriesId && x.LegalEntityId == row.LegalEntityId && x.DepartmentId == row.DepartmentId &&
        (x.State == "Draft" || x.State == "InReview" || x.State == "Published") && x.PeriodFrom <= row.PeriodTo && x.PeriodTo >= row.PeriodFrom, c.Ct);

    private static async Task<Outcome> ReviseShiftRoster(Ctx c, Guid? id, Guid? _, HrShiftReviseCommand cmd)
    {
        var source = await c.Db.HrShiftRosters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (source == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.ExpectedVersion is null) return Outcome.Fail(400, "validation_failed", Errors(("expectedVersion", "required")));
        if (source.Version != cmd.ExpectedVersion) return Outcome.Fail(409, "version_conflict");
        if (source.State != "Published") return Outcome.Fail(409, "invalid_transition");
        if (source.ClosingState == "Closed") return RefuseShift("hr_shift_period_closed");
        var series = await c.Db.HrShiftRosters.AsNoTracking().Where(x => x.SeriesId == source.SeriesId).Select(x => new { x.RevisionNo, x.State }).ToArrayAsync(c.Ct);
        if (series.Any(x => x.State is "Draft" or "InReview")) return RefuseShift("hr_shift_revision_open");
        var row = new HrShiftRoster { TenantId = source.TenantId, Id = Guid.NewGuid(), SeriesId = source.SeriesId, RevisionNo = series.Max(x => x.RevisionNo) + 1, LegalEntityId = source.LegalEntityId,
            DepartmentId = source.DepartmentId, PeriodFrom = source.PeriodFrom, PeriodTo = source.PeriodTo, ZoneId = source.ZoneId, CreatedBy = c.ActorId, CreatedAt = c.Now,
            // The copied content still has its earlier authors; none of them becomes independent through the copy.
            Authors = HrShiftPolicy.WithAuthor(source.Authors, c.ActorId) };
        c.Db.HrShiftRosters.Add(row);
        var copies = new Dictionary<Guid, Guid>();
        foreach (var shift in await c.Db.HrShifts.AsNoTracking().Where(x => x.RosterId == source.Id).ToArrayAsync(c.Ct))
        {
            copies[shift.Id] = Guid.NewGuid();
            c.Db.HrShifts.Add(new() { TenantId = row.TenantId, Id = copies[shift.Id], RosterId = row.Id, LegalEntityId = row.LegalEntityId, TemplateId = shift.TemplateId,
                WorkDate = shift.WorkDate, StartAt = shift.StartAt, EndAt = shift.EndAt, RequiredCount = shift.RequiredCount });
        }
        foreach (var person in await c.Db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == source.Id && x.State != "Swapped").ToArrayAsync(c.Ct))
            c.Db.HrShiftAssignments.Add(new() { TenantId = row.TenantId, Id = Guid.NewGuid(), RosterId = row.Id, ShiftId = copies[person.ShiftId], OriginId = person.OriginId, EmploymentId = person.EmploymentId,
                PersonId = person.PersonId, LegalEntityId = row.LegalEntityId, StartAt = person.StartAt, EndAt = person.EndAt, Acknowledgement = person.Acknowledgement, AcknowledgedAt = person.AcknowledgedAt });
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> AmendShiftRoster(Ctx c, Guid? id, Guid? _, HrShiftRosterAmendCommand cmd)
    {
        var row = await c.Db.HrShiftRosters.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        static bool Batch<T>(T[]? values) => values is { Length: > 0 and <= HrShiftPolicy.MaxBatch } && values.Distinct().Count() == values.Length;
        var days = cmd.WorkDates?.Select(HrShiftPolicy.ParseDate).ToArray();
        var (generates, assigns) = (cmd.Action == "GenerateShifts", cmd.Action == "Assign"); var adds = generates || cmd.Action == "AddShifts";
        var (first, last) = (HrShiftPolicy.ParseDate(cmd.From), HrShiftPolicy.ParseDate(cmd.To));
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (cmd.Action is null || !HrShiftPolicy.AmendActions.Contains(cmd.Action, StringComparer.Ordinal)) errors["action"] = ["closed_action_required"];
        // Each action takes exactly its own members; a member of another action is refused instead of ignored.
        if (adds == (cmd.TemplateId is null)) errors["templateId"] = ["required_only_for_add"];
        if (cmd.Action == "AddShifts" ? !Batch(days) || days!.Any(x => x is null) : days != null) errors["workDates"] = ["dates_1_62_required_only_for_add"];
        else if (days != null && days.Any(x => x < row.PeriodFrom || x > row.PeriodTo)) errors["workDates"] = ["outside_roster_period"];
        if (cmd.RequiredCount is { } count && (!adds || count is < 1 or > HrShiftPolicy.MaxPeople)) errors["requiredCount"] = ["people_1_500_only_for_add"];
        if (cmd.Fold is { } fold && (!adds || fold is not (0 or 1))) errors["fold"] = ["zero_or_one_only_for_add"];
        if (generates ? first is null || first < row.PeriodFrom || first > row.PeriodTo : cmd.From != null) errors["from"] = ["date_in_period_only_for_pattern"];
        if (generates ? last is null || last < first || last > row.PeriodTo : cmd.To != null) errors["to"] = ["date_in_period_only_for_pattern"];
        if (generates ? !Batch(cmd.Weekdays) || cmd.Weekdays!.Any(x => x is < 1 or > 7) : cmd.Weekdays != null) errors["weekdays"] = ["weekdays_1_7_only_for_pattern"];
        if (generates ? cmd.EveryWeeks is null or < 1 or > 8 : cmd.EveryWeeks != null) errors["everyWeeks"] = ["weeks_1_8_only_for_pattern"];
        if (generates == (cmd.SkipHolidays is null)) errors["skipHolidays"] = ["required_only_for_pattern"];
        if (assigns == (cmd.EmploymentId is null)) errors["employmentId"] = ["required_only_for_assign"];
        if (assigns || cmd.Action == "RemoveShifts" ? !Batch(cmd.ShiftIds) : cmd.ShiftIds != null) errors["shiftIds"] = ["shifts_1_62_required"];
        if (cmd.Action == "Unassign" ? !Batch(cmd.AssignmentIds) : cmd.AssignmentIds != null) errors["assignmentIds"] = ["assignments_1_62_required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        var refused = cmd.Action switch
        {
            "AddShifts" => await AddShifts(c, row, cmd, days!.Select(x => x!.Value).ToArray()),
            "GenerateShifts" => await GenerateShifts(c, row, cmd, first!.Value, last!.Value),
            "RemoveShifts" => await RemoveShifts(c, row, cmd.ShiftIds!),
            "Assign" => await AssignShifts(c, row, cmd.EmploymentId!.Value, cmd.ShiftIds!),
            _ => await UnassignShifts(c, row, cmd.AssignmentIds!)
        };
        if (refused != null) return refused;
        (row.Authors, row.Revision) = (HrShiftPolicy.WithAuthor(row.Authors, c.ActorId), checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    // A weekly pattern only writes the days it produces; afterwards they are ordinary shifts of the draft.
    private static async Task<Outcome?> GenerateShifts(Ctx c, HrShiftRoster row, HrShiftRosterAmendCommand cmd, DateOnly from, DateOnly to)
    {
        var holidays = Array.Empty<DateOnly>();
        if (cmd.SkipHolidays == true)
        {
            // Without the company's own list there is nothing to skip, and the pattern is refused instead of guessed.
            var (rule, ambiguous) = await WorkTimeRule(c.Db, row.LegalEntityId, row.PeriodFrom, c.Ct);
            if (rule is not { Content.Holidays.Length: > 0 }) return RefuseShift(ambiguous ?? "hr_work_time_rule_missing");
            holidays = rule.Content.Holidays.Select(x => HrShiftPolicy.ParseDate(x)!.Value).ToArray();
        }
        var days = HrWorkTimePolicy.Days(from, to, cmd.Weekdays!, cmd.EveryWeeks!.Value, holidays);
        return days.Length == 0 ? RefuseShift("hr_shift_pattern_empty") : await AddShifts(c, row, cmd, days);
    }
    private static async Task<Outcome?> AddShifts(Ctx c, HrShiftRoster row, HrShiftRosterAmendCommand cmd, DateOnly[] days)
    {
        var template = await c.Db.HrShiftTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.TemplateId && x.LegalEntityId == row.LegalEntityId, c.Ct);
        if (template == null) return Outcome.Fail(404, "resource_not_found");
        if (template.State != "Active") return RefuseShift("hr_shift_template_inactive");
        var existing = await c.Db.HrShifts.AsNoTracking().Where(x => x.RosterId == row.Id).Select(x => new { x.TemplateId, x.WorkDate }).ToArrayAsync(c.Ct);
        if (existing.Length + days.Length > HrShiftPolicy.MaxShifts) return RefuseShift("hr_shift_limit");
        if (existing.Any(x => x.TemplateId == template.Id && days.Contains(x.WorkDate))) return RefuseShift("hr_shift_duplicate");
        foreach (var day in days)
        {
            var (window, rejected) = HrShiftPolicy.Window(day, template.StartTime, template.EndTime, template.EndDayOffset, row.ZoneId, cmd.Fold);
            if (rejected != null) return RefuseShift(rejected);
            if (window!.Value.From <= c.Now) return RefuseShift("hr_shift_started");
            c.Db.HrShifts.Add(new() { TenantId = row.TenantId, Id = Guid.NewGuid(), RosterId = row.Id, LegalEntityId = row.LegalEntityId, TemplateId = template.Id, WorkDate = day,
                StartAt = window.Value.From, EndAt = window.Value.To!.Value, RequiredCount = cmd.RequiredCount ?? template.RequiredCount });
        }
        return null;
    }
    private static async Task<Outcome?> RemoveShifts(Ctx c, HrShiftRoster row, Guid[] ids)
    {
        var shifts = await c.Db.HrShifts.Where(x => x.RosterId == row.Id && ids.Contains(x.Id)).ToArrayAsync(c.Ct);
        if (shifts.Length != ids.Length) return Outcome.Fail(404, "resource_not_found");
        if (shifts.Any(x => x.StartAt <= c.Now)) return RefuseShift("hr_shift_started");
        c.Db.HrShiftAssignments.RemoveRange(await c.Db.HrShiftAssignments.Where(x => x.RosterId == row.Id && ids.Contains(x.ShiftId)).ToArrayAsync(c.Ct));
        c.Db.HrShifts.RemoveRange(shifts);
        return null;
    }
    private static async Task<Outcome?> AssignShifts(Ctx c, HrShiftRoster row, Guid employmentId, Guid[] ids)
    {
        // Only people employed by the roster's own company; another employer's person does not exist for this roster.
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == employmentId && x.LegalEntityId == row.LegalEntityId, c.Ct);
        var shifts = await c.Db.HrShifts.AsNoTracking().Where(x => x.RosterId == row.Id && ids.Contains(x.Id)).ToArrayAsync(c.Ct);
        if (employment == null || shifts.Length != ids.Length) return Outcome.Fail(404, "resource_not_found");
        if (employment.State != "Active") return Outcome.Fail(409, "hr_employment_not_active");
        if (shifts.Any(x => x.StartAt <= c.Now)) return RefuseShift("hr_shift_started");
        var period = new HrPeriod(employment.StartAt, employment.EndAt);
        if (shifts.Any(x => !period.Covers(new HrPeriod(x.StartAt, x.EndAt)))) return RefuseShift("hr_period_outside_employment");
        if (await c.Db.HrShiftAssignments.CountAsync(x => x.RosterId == row.Id, c.Ct) + shifts.Length > HrShiftPolicy.MaxAssignments) return RefuseShift("hr_shift_limit");
        var own = await c.Db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == row.Id && x.PersonId == employment.PersonId).Select(x => new { x.ShiftId, x.StartAt, x.EndAt }).ToArrayAsync(c.Ct);
        if (own.Any(x => ids.Contains(x.ShiftId))) return RefuseShift("hr_shift_duplicate");
        if (HrShiftPolicy.SelfOverlap(own.Select(x => new HrPeriod(x.StartAt, x.EndAt)).Concat(shifts.Select(x => new HrPeriod(x.StartAt, x.EndAt))))) return RefuseShift("hr_shift_overlap");
        foreach (var shift in shifts)
        {
            var person = new HrShiftAssignment { TenantId = row.TenantId, Id = Guid.NewGuid(), RosterId = row.Id, ShiftId = shift.Id, EmploymentId = employment.Id, PersonId = employment.PersonId,
                LegalEntityId = row.LegalEntityId, StartAt = shift.StartAt, EndAt = shift.EndAt };
            person.OriginId = person.Id;
            c.Db.HrShiftAssignments.Add(person);
        }
        return null;
    }
    private static async Task<Outcome?> UnassignShifts(Ctx c, HrShiftRoster row, Guid[] ids)
    {
        var people = await c.Db.HrShiftAssignments.Where(x => x.RosterId == row.Id && ids.Contains(x.Id)).ToArrayAsync(c.Ct);
        if (people.Length != ids.Length) return Outcome.Fail(404, "resource_not_found");
        if (people.Any(x => x.StartAt <= c.Now)) return RefuseShift("hr_shift_started");
        c.Db.HrShiftAssignments.RemoveRange(people);
        return null;
    }

    private sealed record BusyTime(Guid PersonId, string Kind, HrPeriod Window, bool Blocks);
    // Everything recorded elsewhere that occupies these people. Only the kind leaves this class, and only to readers who may see it.
    private static async Task<BusyTime[]> Busy(PoseidonDbContext db, HrShiftRoster row, HrShiftAssignment[] people, CancellationToken ct)
    {
        if (people.Length == 0) return [];
        var ids = people.Select(x => x.PersonId).Distinct().ToArray();
        var (from, to) = (people.Min(x => x.StartAt), people.Max(x => x.EndAt));
        var shifts = await db.HrShiftAssignments.AsNoTracking().Where(x => ids.Contains(x.PersonId) && x.State == "Confirmed" && x.StartAt < to && x.EndAt > from &&
            db.HrShiftRosters.Any(r => r.Id == x.RosterId && r.SeriesId != row.SeriesId)).Select(x => new { x.PersonId, From = x.StartAt, To = x.EndAt }).ToArrayAsync(ct);
        var vessels = await db.HrAssignments.AsNoTracking().Where(x => ids.Contains(x.PersonId) && x.State == "Approved" && x.Kind == "Vessel" && x.PlannedFrom < to && x.PlannedTo > from)
            .Select(x => new { x.PersonId, From = x.PlannedFrom, To = x.PlannedTo }).ToArrayAsync(ct);
        var leave = await db.HrLeaveRequests.AsNoTracking().Where(x => ids.Contains(x.PersonId) && EffectiveLeave.Contains(x.State) && x.FromAt < to && x.ToAt > from)
            .Select(x => new { x.PersonId, From = x.FromAt, To = x.ToAt }).ToArrayAsync(ct);
        // An absence without a verified return has no known end, so it stays open. An unverified one is shown but does not decide.
        var absences = await db.HrAbsences.AsNoTracking().Where(x => ids.Contains(x.PersonId) && x.State != "Cancelled" && x.ActualFrom < to && (x.ActualTo == null || x.ActualTo > from))
            .Select(x => new { x.PersonId, x.State, x.ActualFrom, x.ActualTo }).ToArrayAsync(ct);
        return [.. shifts.Select(x => new BusyTime(x.PersonId, "OtherShift", new(x.From, x.To), true)), .. vessels.Select(x => new BusyTime(x.PersonId, "VesselPlan", new(x.From, x.To), true)),
            .. leave.Select(x => new BusyTime(x.PersonId, "PlannedLeave", new(x.From, x.To), true)),
            .. absences.Select(x => new BusyTime(x.PersonId, "Absence", new(x.ActualFrom, x.ActualTo), EffectiveAbsence.Contains(x.State)))];
    }

    private static async Task<string?> RosterRejection(PoseidonDbContext db, HrShiftRoster row, HrShift[] shifts, HrShiftAssignment[] people, BusyTime[] busy, DateTimeOffset now, CancellationToken ct)
    {
        var inForce = await db.HrShiftAssignments.AsNoTracking().Where(x => x.State == "Confirmed" && x.RosterId != row.Id && db.HrShiftRosters.Any(r => r.Id == x.RosterId && r.SeriesId == row.SeriesId))
            .Select(x => new { x.OriginId, x.StartAt, x.EndAt, Attended = db.HrShiftAttendances.Any(a => a.OriginId == x.OriginId && a.State != "Annulled") }).ToArrayAsync(ct);
        var ids = people.Select(x => x.EmploymentId).Distinct().ToArray();
        var employments = await db.Employments.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        return HrShiftPolicy.PlanRejection(shifts.Select(x => new HrShiftPolicy.Shift(x.Id, x.RequiredCount)).ToArray(), people.Select(x => {
                var (employment, window) = (employments[x.EmploymentId], new HrPeriod(x.StartAt, x.EndAt));
                // An employment that ended later does not remove a shift that already took place in it.
                return new HrShiftPolicy.Assignment(x.ShiftId, x.OriginId, x.PersonId, window, x.StartAt <= now || employment.State == "Active" && new HrPeriod(employment.StartAt, employment.EndAt).Covers(window));
            }).ToArray(), inForce.Select(x => new HrShiftPolicy.InForce(x.OriginId, new(x.StartAt, x.EndAt), x.Attended)).ToArray(), busy.Where(x => x.Blocks).ToLookup(x => x.PersonId, x => x.Window), now);
    }
    private static async Task<string?> RosterRejection(Ctx c, HrShiftRoster row, HrShiftAssignment[] people, (HrRulePolicy.Version<HrWorkTimeContent>? Rule, string? Rejection) setting) =>
        setting.Rejection ?? await RosterRejection(c.Db, row, await c.Db.HrShifts.AsNoTracking().Where(x => x.RosterId == row.Id).ToArrayAsync(c.Ct), people, await Busy(c.Db, row, people, c.Ct), c.Now, c.Ct) ??
        (setting.Rule is { } rule && HrWorkTimePolicy.Violations(rule.Content, await PlannedWork(c.Db, row, people, c.Now, c.Ct)).Length > 0 ? "hr_work_time_violation" : null);

    // The setting of the first day of the plan governs the whole plan, so that one plan never mixes two versions. Two settings are never chosen from.
    private static async Task<(HrRulePolicy.Version<HrWorkTimeContent>? Rule, string? Rejection)> WorkTimeRule(PoseidonDbContext db, Guid company, DateOnly day, CancellationToken ct) =>
        HrRulePolicy.Single(HrRulePolicy.InForce(await ApprovedRules<HrWorkTimeContent>(db, company, "WorkTime", ct), day), "hr_work_time_rule_ambiguous");
    private static Task<HrAppliedRuleDto?> AppliedRule(PoseidonDbContext db, Guid? id, CancellationToken ct) =>
        db.HrRuleSets.AsNoTracking().Where(x => x.Id == id).Select(x => (HrAppliedRuleDto?)new HrAppliedRuleDto(x.Id, x.Code, x.Name, x.RevisionNo)).SingleOrDefaultAsync(ct);

    // The assignments of this plan and the published shifts of the same people around it in other plans.
    private static async Task<HrWorkTimePolicy.Work[]> PlannedWork(PoseidonDbContext db, HrShiftRoster row, HrShiftAssignment[] people, DateTimeOffset now, CancellationToken ct)
    {
        if (people.Length == 0) return [];
        var ids = people.Select(x => x.PersonId).Distinct().ToArray(); var shiftIds = people.Select(x => x.ShiftId).Distinct().ToArray();
        var (from, to) = (people.Min(x => x.StartAt).AddDays(-8), people.Max(x => x.EndAt).AddDays(8));
        var own = await db.HrShifts.AsNoTracking().Where(x => shiftIds.Contains(x.Id)).Join(db.HrShiftTemplates.AsNoTracking(), s => s.TemplateId, t => t.Id, (s, t) => new { s.Id, s.WorkDate, t.BreakMinutes }).ToDictionaryAsync(x => x.Id, ct);
        var others = await db.HrShiftAssignments.AsNoTracking().Where(x => ids.Contains(x.PersonId) && x.State == "Confirmed" && x.StartAt < to && x.EndAt > from && db.HrShiftRosters.Any(r => r.Id == x.RosterId && r.SeriesId != row.SeriesId))
            .Join(db.HrShifts.AsNoTracking(), a => a.ShiftId, s => s.Id, (a, s) => new { a.PersonId, a.StartAt, a.EndAt, s.WorkDate, s.TemplateId })
            .Join(db.HrShiftTemplates.AsNoTracking(), a => a.TemplateId, t => t.Id, (a, t) => new { a.PersonId, a.StartAt, a.EndAt, a.WorkDate, t.BreakMinutes }).ToArrayAsync(ct);
        return [.. people.Select(x => new HrWorkTimePolicy.Work(x.PersonId, own[x.ShiftId].WorkDate, new(x.StartAt, x.EndAt), own[x.ShiftId].BreakMinutes, x.StartAt > now)),
            .. others.Select(x => new HrWorkTimePolicy.Work(x.PersonId, x.WorkDate, new(x.StartAt, x.EndAt), x.BreakMinutes, false))];
    }

    // ---------- Closing of the attendance of one published plan ----------
    private static async Task<string?> ClosingRejection(PoseidonDbContext db, HrShiftRoster row, DateTimeOffset now, CancellationToken ct)
    {
        var origins = await db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == row.Id && x.State == "Confirmed").Select(x => x.OriginId).ToArrayAsync(ct);
        var facts = (await db.HrShiftAttendances.AsNoTracking().Where(x => origins.Contains(x.OriginId)).Select(x => new { x.OriginId, x.State }).ToArrayAsync(ct)).ToLookup(x => x.OriginId, x => x.State);
        var cases = (await db.HrShiftCases.AsNoTracking().Join(db.HrShiftAssignments.AsNoTracking(), k => k.AssignmentId, a => a.Id, (k, a) => new { a.OriginId, k.Kind, k.State }).Where(x => origins.Contains(x.OriginId)).ToArrayAsync(ct)).ToLookup(x => x.OriginId);
        return HrShiftClosingPolicy.Rejection(HrShiftPolicy.DayStart(row.PeriodTo.AddDays(1), row.ZoneId), origins.Select(x => new HrShiftClosingPolicy.Line(x, facts[x].Contains("Verified"), facts[x].Any(s => s is "Recorded" or "Returned"),
            cases[x].Any(k => HrShiftCasePolicy.ExplainsNoAttendance(k.Kind, k.State)), cases[x].Any(k => HrShiftCasePolicy.OpenStates.Contains(k.State)))).ToArray(), now);
    }
    // Whoever recorded, imported or changed hours that count in this plan does not close it. The person who verified them may: the verification is
    // already the independent check, and with two accounts nobody else is left.
    private static async Task<bool> RecordedAttendance(PoseidonDbContext db, HrShiftRoster row, string actor, CancellationToken ct) =>
        (await db.HrShiftAttendances.AsNoTracking().Where(x => x.State != "Annulled" && db.HrShiftAssignments.Any(a => a.RosterId == row.Id && a.State == "Confirmed" && a.OriginId == x.OriginId)).Select(x => x.Authors).ToArrayAsync(ct))
            .Any(x => !HrAuthorship.Independent(x, actor));
    private static Task<bool> PeriodClosed(PoseidonDbContext db, Guid roster, CancellationToken ct) => db.HrShiftRosters.AnyAsync(x => x.ClosingState == "Closed" && db.HrShiftRosters.Any(r => r.Id == roster && r.SeriesId == x.SeriesId), ct);
    private static Outcome MoveClosing(Ctx c, HrShiftRoster row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "ShiftClosing", row.Id, row.ClosingState, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.ClosingState, row.Revision) = (target, checked(row.Revision + 1));
        if (target == "Open") (row.CloseRequestedBy, row.CloseRequestedAt, row.ClosedBy, row.ClosedAt) = (null, null, null, null);
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveShiftRoster(Ctx c, HrShiftRoster row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "ShiftRoster", row.Id, row.State, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> ShiftRosterStatus(Ctx c, Guid? id, Guid? _, HrShiftActionCommand cmd)
    {
        var row = await c.Db.HrShiftRosters.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Withdraw", "Cancel"], "Submit", "RequestClose") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (cmd.Action == "RequestClose")
        {
            if (row.State != "Published" || row.ClosingState != "Open") return Outcome.Fail(409, "invalid_transition");
            if (await c.Db.HrShiftRosters.AnyAsync(x => x.SeriesId == row.SeriesId && (x.State == "Draft" || x.State == "InReview"), c.Ct)) return RefuseShift("hr_shift_revision_open");
            if (await ClosingRejection(c.Db, row, c.Now, c.Ct) is { } blocked) return RefuseShift(blocked);
            (row.CloseRequestedBy, row.CloseRequestedAt) = (c.ActorId, c.Now);
            return MoveClosing(c, row, "Requested", null);
        }
        if (row.State != (cmd.Action == "Withdraw" ? "InReview" : "Draft")) return Outcome.Fail(409, "invalid_transition");
        if (cmd.Action != "Submit") return MoveShiftRoster(c, row, cmd.Action == "Withdraw" ? "Draft" : "Cancelled", cmd.ReasonCode);
        var people = await c.Db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == row.Id).ToArrayAsync(c.Ct);
        if (await RosterRejection(c, row, people, await WorkTimeRule(c.Db, row.LegalEntityId, row.PeriodFrom, c.Ct)) is { } refused) return RefuseShift(refused);
        (row.SubmittedBy, row.SubmittedAt, row.Authors) = (c.ActorId, c.Now, HrShiftPolicy.WithAuthor(row.Authors, c.ActorId));
        return MoveShiftRoster(c, row, "InReview", null);
    }

    // Publication is the independent approval (paragraph:523): every source is read again in the same SERIALIZABLE transaction, the
    // earlier version and the new one change together, and a refusal leaves the earlier version in force.
    private static async Task<Outcome> DecideShiftRoster(Ctx c, Guid? id, Guid? _, HrShiftActionCommand cmd)
    {
        if (DecisionDenied(c, "hr.shift.roster.approve") is { } denied) return denied;
        var row = await c.Db.HrShiftRosters.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Return", "RefuseClose", "Reopen"], "Publish", "Close") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (cmd.Action is "Close" or "RefuseClose" or "Reopen")
        {
            if (row.State != "Published" || row.ClosingState != (cmd.Action == "Reopen" ? "Closed" : "Requested")) return Outcome.Fail(409, "invalid_transition");
            if (row.CloseRequestedBy == c.ActorId) return RefuseShift("separation_of_duties");
            if (cmd.Action != "Close") return MoveClosing(c, row, "Open", cmd.ReasonCode);
            if (await ClosingRejection(c.Db, row, c.Now, c.Ct) is { } blocked) return RefuseShift(blocked);
            if (await RecordedAttendance(c.Db, row, c.ActorId, c.Ct)) return RefuseShift("separation_of_duties");
            (row.ClosedBy, row.ClosedAt) = (c.ActorId, c.Now);
            return MoveClosing(c, row, "Closed", null);
        }
        if (row.State != "InReview") return Outcome.Fail(409, "invalid_transition");
        if (!HrShiftPolicy.Independent(c.ActorId, row.Authors)) return RefuseShift("separation_of_duties");
        if (cmd.Action == "Return") return MoveShiftRoster(c, row, "Draft", cmd.ReasonCode);
        var people = await c.Db.HrShiftAssignments.Where(x => x.RosterId == row.Id).ToArrayAsync(c.Ct);
        var setting = await WorkTimeRule(c.Db, row.LegalEntityId, row.PeriodFrom, c.Ct); var rule = setting.Rule;
        if (await RosterRejection(c, row, people, setting) is { } refused) return RefuseShift(refused);
        if (await RosterOverlaps(c, row)) return RefuseShift("hr_shift_roster_overlap");
        if (await CompanyStatus(c, row.LegalEntityId) != "Active") return Outcome.Fail(409, "hr_legal_entity_inactive");
        if (row.DepartmentId is { } department && await c.Db.HrDepartments.AsNoTracking().Where(x => x.Id == department).Select(x => x.State).SingleAsync(c.Ct) != "Active") return RefuseShift("hr_shift_department_inactive");
        if (await c.Db.HrShiftRosters.SingleOrDefaultAsync(x => x.SeriesId == row.SeriesId && x.State == "Published", c.Ct) is { } previous)
        {
            foreach (var old in await c.Db.HrShiftAssignments.Where(x => x.RosterId == previous.Id && x.State == "Confirmed").ToArrayAsync(c.Ct)) old.State = "Superseded";
            if (previous.ClosingState == "Closed") return RefuseShift("hr_shift_period_closed");
            if (previous.ClosingState == "Requested") MoveClosing(c, previous, "Open", null);
            MoveShiftRoster(c, previous, "Superseded", null);
            await c.Db.SaveChangesAsync(c.Ct); // the old version leaves before the new one enters the overlap constraints
        }
        foreach (var person in people) person.State = "Confirmed";
        (row.PublishedBy, row.PublishedAt, row.WorkTimeRuleId) = (c.ActorId, c.Now, rule?.Id);
        return MoveShiftRoster(c, row, "Published", null);
    }

    // ---------- Actual attendance ----------
    private static async Task<Outcome> CreateShiftAttendance(Ctx c, Guid? _, Guid? __, HrShiftAttendanceCreateCommand cmd)
    {
        var errors = HrShiftAttendancePolicy.Validate(cmd.ActualFrom, cmd.ActualTo, cmd.SourceKind, cmd.SourceRef, c.Now, cmd.BreakMinutes);
        if (cmd.CorrectsId == Guid.Empty) errors["correctsId"] = ["invalid"];
        if (cmd.AssignmentId is null || cmd.AssignmentId == Guid.Empty) errors["assignmentId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var plan = await c.Db.HrShiftAssignments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.AssignmentId, c.Ct);
        if (plan == null) return Outcome.Fail(404, "resource_not_found");
        if (plan.State != "Confirmed") return RefuseShift("hr_shift_not_published");
        if (!HrShiftAttendancePolicy.Near(new(plan.StartAt, plan.EndAt), cmd.ActualFrom!.Value)) return RefuseShift("hr_attendance_outside_shift");
        if (await PeriodClosed(c.Db, plan.RosterId, c.Ct)) return RefuseShift("hr_shift_period_closed");
        var existing = await c.Db.HrShiftAttendances.AsNoTracking().Where(x => x.OriginId == plan.OriginId && (x.State == "Recorded" || x.State == "Returned" || x.State == "Verified")).ToArrayAsync(c.Ct);
        // A verified record is corrected only by naming it; the old one stays in force until the correction is verified by somebody else.
        var corrected = existing.SingleOrDefault(x => x.State == "Verified");
        if (existing.Length > (corrected == null ? 0 : 1) || corrected?.Id != cmd.CorrectsId) return RefuseShift("hr_attendance_exists");
        // The stated times are stored as they are. The plan never fills an actual value.
        var row = new HrShiftAttendance { TenantId = plan.TenantId, Id = Guid.NewGuid(), AssignmentId = plan.Id, OriginId = plan.OriginId, EmploymentId = plan.EmploymentId, PersonId = plan.PersonId,
            LegalEntityId = plan.LegalEntityId, ActualFrom = cmd.ActualFrom.Value.ToUniversalTime(), ActualTo = cmd.ActualTo?.ToUniversalTime(), SourceKind = cmd.SourceKind!, SourceRef = cmd.SourceRef!,
            BreakMinutes = cmd.BreakMinutes, PreviousId = corrected?.Id, Authors = HrShiftPolicy.WithAuthor(corrected?.Authors ?? [], c.ActorId), RecordedBy = c.ActorId, RecordedAt = c.Now };
        c.Db.HrShiftAttendances.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveShiftAttendance(Ctx c, HrShiftAttendance row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "ShiftAttendance", row.Id, row.State, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> UpdateShiftAttendance(Ctx c, Guid? id, Guid? _, HrShiftAttendanceUpdateCommand cmd)
    {
        var row = await c.Db.HrShiftAttendances.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrShiftAttendancePolicy.Validate(cmd.ActualFrom, cmd.ActualTo, cmd.SourceKind, cmd.SourceRef, c.Now, cmd.BreakMinutes);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State is not ("Recorded" or "Returned")) return Outcome.Fail(409, "invalid_transition");
        var plan = await c.Db.HrShiftAssignments.AsNoTracking().SingleAsync(x => x.Id == row.AssignmentId, c.Ct);
        if (!HrShiftAttendancePolicy.Near(new(plan.StartAt, plan.EndAt), cmd.ActualFrom!.Value)) return RefuseShift("hr_attendance_outside_shift");
        if (await PeriodClosed(c.Db, plan.RosterId, c.Ct)) return RefuseShift("hr_shift_period_closed");
        // Changed times need a new statement of the person.
        (row.BreakMinutes, row.Statement, row.StatementAt) = (cmd.BreakMinutes, null, null);
        (row.ActualFrom, row.ActualTo, row.SourceKind, row.SourceRef, row.Authors) =
            (cmd.ActualFrom.Value.ToUniversalTime(), cmd.ActualTo?.ToUniversalTime(), cmd.SourceKind!, cmd.SourceRef!, HrShiftPolicy.WithAuthor(row.Authors, c.ActorId));
        if (row.State == "Returned") return MoveShiftAttendance(c, row, "Recorded", null);
        row.Revision = checked(row.Revision + 1);
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> DecideShiftAttendance(Ctx c, Guid? id, Guid? _, HrShiftActionCommand cmd)
    {
        if (DecisionDenied(c, "hr.shift.attendance.verify") is { } denied) return denied;
        var row = await c.Db.HrShiftAttendances.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Return", "Annul"], "Verify") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (cmd.Action == "Annul" ? row.State is "Annulled" or "Superseded" : row.State != "Recorded") return Outcome.Fail(409, "invalid_transition");
        // Nobody verifies the own hours either.
        if (!HrShiftPolicy.Independent(c.ActorId, row.Authors) || await IsOwn(c, row.PersonId)) return RefuseShift("separation_of_duties");
        if (await PeriodClosed(c.Db, await c.Db.HrShiftAssignments.Where(x => x.Id == row.AssignmentId).Select(x => x.RosterId).SingleAsync(c.Ct), c.Ct)) return RefuseShift("hr_shift_period_closed");
        if (cmd.Action != "Verify") return MoveShiftAttendance(c, row, cmd.Action == "Annul" ? "Annulled" : "Returned", cmd.ReasonCode);
        if (row.Statement == "Disputed") return RefuseShift("hr_attendance_disputed");
        // A confirmed absence says that the person did not come. It is taken back first, then these hours can be verified.
        if (await c.Db.HrShiftCases.AnyAsync(x => x.State == "Confirmed" && (x.Kind == "NoShow" || x.Kind == "Unavailable") && c.Db.HrShiftAssignments.Any(a => a.Id == x.AssignmentId && a.OriginId == row.OriginId), c.Ct)) return RefuseShift("hr_shift_absence_confirmed");
        // Two verified facts of one person cannot contradict each other: neither another attendance nor a verified absence.
        var attended = await c.Db.HrShiftAttendances.AsNoTracking().Where(x => x.PersonId == row.PersonId && x.Id != row.Id && x.Id != row.PreviousId && x.State == "Verified").Select(x => new { From = x.ActualFrom, To = x.ActualTo }).ToArrayAsync(c.Ct);
        var absent = await c.Db.HrAbsences.AsNoTracking().Where(x => x.PersonId == row.PersonId && EffectiveAbsence.Contains(x.State)).Select(x => new { From = x.ActualFrom, To = x.ActualTo }).ToArrayAsync(c.Ct);
        if (HrShiftAttendancePolicy.VerificationRejection(new(row.ActualFrom, row.ActualTo), attended.Concat(absent).Select(x => new HrPeriod(x.From, x.To))) is { } rejected) return RefuseShift(rejected);
        if (row.PreviousId is { } previous && await c.Db.HrShiftAttendances.SingleAsync(x => x.Id == previous, c.Ct) is { State: "Verified" } old)
        {
            MoveShiftAttendance(c, old, "Superseded", null);
            await c.Db.SaveChangesAsync(c.Ct); // the old record leaves before the new one enters the overlap constraint
        }
        (row.VerifiedBy, row.VerifiedAt) = (c.ActorId, c.Now);
        return MoveShiftAttendance(c, row, "Verified", null);
    }

    // ---------- Representations ----------
    private static HrShiftTemplateDto ShiftTemplateDto(HttpContext h, TrustedActor a, HrShiftTemplate x)
    {
        var (write, approve) = (Writes(a, "hr.shift.template.write"), Decides(h, a, "hr.shift.template.approve"));
        return new(x.Id, x.SeriesId, x.RevisionNo, x.LegalEntityId, x.Code, x.Name, x.WorkCategory, Wall(x.StartTime), Wall(x.EndTime), x.EndDayOffset, x.RequiredCount, x.BreakMinutes, x.State, x.ApprovedAt, x.Revision, x.Version,
            Actions((write && x.State == "Draft", "Edit"), (write && x.State == "Draft", "Cancel"), (approve && x.State == "Draft" && HrShiftPolicy.Independent(a.Id.ToString(), x.Authors), "Approve"),
                (write && x.State == "Active", "Revise"), (approve && x.State == "Active", "Retire")));
    }
    private static async Task<object?> ShiftTemplateRepresentation(Ctx c, Guid id) =>
        await c.Db.HrShiftTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? ShiftTemplateDto(c.Http, c.Actor, row) : null;

    private static async Task<HrShiftRosterSummaryDto[]> RosterSummaries(PoseidonDbContext db, HrShiftRoster[] rows, CancellationToken ct)
    {
        var ids = rows.Where(x => x.DepartmentId != null).Select(x => x.DepartmentId!.Value).Distinct().ToArray();
        var departments = await db.HrDepartments.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        return rows.Select(x => {
            var department = x.DepartmentId is { } id ? departments[id] : null;
            return new HrShiftRosterSummaryDto(x.Id, x.SeriesId, x.RevisionNo, x.LegalEntityId, x.DepartmentId, department?.Code, department?.Name, Day(x.PeriodFrom), Day(x.PeriodTo), x.ZoneId, x.State,
                x.SubmittedAt, x.PublishedAt, x.ClosingState, x.ClosedAt, x.Revision, x.Version);
        }).ToArray();
    }

    private static async Task<HrShiftRosterDto?> RosterDetail(HttpContext h, TrustedActor a, Guid id)
    {
        var (db, ct, now) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, Clock(h));
        var row = await db.HrShiftRosters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row == null) return null;
        var shifts = await db.HrShifts.AsNoTracking().Where(x => x.RosterId == id).OrderBy(x => x.StartAt).ThenBy(x => x.Id).ToArrayAsync(ct);
        var people = await db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == id && x.State != "Swapped").OrderBy(x => x.StartAt).ThenBy(x => x.Id).ToArrayAsync(ct);
        var templateIds = shifts.Select(x => x.TemplateId).Distinct().ToArray();
        var templates = await db.HrShiftTemplates.AsNoTracking().Where(x => templateIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var versions = await db.HrShiftRosters.AsNoTracking().Where(x => x.SeriesId == row.SeriesId).OrderByDescending(x => x.RevisionNo)
            .Select(x => new HrShiftVersionDto(x.Id, x.RevisionNo, x.State, x.PublishedAt)).Take(LeavePage).ToArrayAsync(ct);
        var open = row.State is "Draft" or "InReview";
        // A closed version is history: it is not compared with today's records.
        var busy = open || row.State == "Published" ? await Busy(db, row, people, ct) : [];
        // Each kind stays behind the permission of the records it comes from.
        var calendar = Allowed(a, "hr.leave.calendar.read");
        (string Kind, bool Visible)[] kinds = [("VesselPlan", Allowed(a, "hr.assignment.read")), ("PlannedLeave", calendar || Allowed(a, "hr.leave.read")), ("Absence", calendar || Allowed(a, "hr.absence.read"))];
        var hidden = kinds.Where(x => !x.Visible).Select(x => x.Kind).ToArray();
        var marks = busy.Where(x => !hidden.Contains(x.Kind)).ToLookup(x => x.PersonId);
        var labels = await Labels(h, a, people.Select(x => x.PersonId));
        var assigned = people.ToLookup(x => x.ShiftId, x => new HrShiftPersonDto(x.Id, x.EmploymentId, x.PersonId, labels.GetValueOrDefault(x.PersonId),
            marks[x.PersonId].Where(b => b.Window.Overlaps(new HrPeriod(x.StartAt, x.EndAt))).Select(b => b.Kind).Distinct().Order(StringComparer.Ordinal).ToArray(), x.Acknowledgement));
        // An open version is checked with the setting that applies now; a published one shows the setting it was published with.
        var (rule, ambiguous) = open ? await WorkTimeRule(db, row.LegalEntityId, row.PeriodFrom, ct) : ((await ApprovedRules<HrWorkTimeContent>(db, row.LegalEntityId, "WorkTime", ct)).SingleOrDefault(x => x.Id == row.WorkTimeRuleId), null);
        var violations = open && rule != null ? HrWorkTimePolicy.Violations(rule.Content, await PlannedWork(db, row, people, now, ct)) : [];
        var (write, decides) = (Writes(a, "hr.shift.roster.write"), Decides(h, a, "hr.shift.roster.approve") && row.State == "InReview" && HrShiftPolicy.Independent(a.Id.ToString(), row.Authors));
        var draft = write && row.State == "Draft"; var revising = versions.Any(x => x.State is "Draft" or "InReview");
        return new(row.Id, (await RosterSummaries(db, [row], ct))[0],
            shifts.Select(x => new HrShiftDto(x.Id, x.TemplateId, templates[x.TemplateId].Code, templates[x.TemplateId].Name, templates[x.TemplateId].WorkCategory, Day(x.WorkDate), x.StartAt, x.EndAt,
                x.RequiredCount, x.StartAt <= now, assigned[x.Id].ToArray())).ToArray(),
            versions, open ? ambiguous ?? await RosterRejection(db, row, shifts, people, busy, now, ct) ?? (violations.Length > 0 ? "hr_work_time_violation" : null) : null, hidden, await AppliedRule(db, rule?.Id, ct),
            violations.Take(200).Select(x => new HrWorkTimeViolationDto(x.PersonId, labels.GetValueOrDefault(x.PersonId), x.Kind, Day(x.Day), x.Minutes, x.Limit)).ToArray(), ShiftRulesMissing(rule?.Content),
            Actions((draft, "Amend"), (draft, "Submit"), (draft, "Cancel"), (write && row.State == "InReview", "Withdraw"), (decides, "Publish"), (decides, "Return"),
                (write && row.State == "Published" && row.ClosingState != "Closed" && !revising, "Revise")));
    }
    private static async Task<object?> ShiftRosterRepresentation(Ctx c, Guid id) => await RosterDetail(c.Http, c.Actor, id);

    private static HrShiftAttendanceDto ShiftAttendanceDto(HttpContext h, TrustedActor a, HrShiftAttendance x)
    {
        var other = Decides(h, a, "hr.shift.attendance.verify") && HrShiftPolicy.Independent(a.Id.ToString(), x.Authors);
        return new(x.Id, x.AssignmentId, x.ActualFrom, x.ActualTo, x.BreakMinutes, Worked(x), x.PreviousId, x.Statement, x.SourceKind, x.SourceRef, x.State, x.RecordedAt, x.VerifiedAt, x.Revision, x.Version,
            Actions((Writes(a, "hr.shift.attendance.capture") && x.State is "Recorded" or "Returned", "Edit"), (other && x.State == "Recorded" && x.ActualTo != null && x.Statement != "Disputed", "Verify"),
                (other && x.State == "Recorded", "Return"), (other && x.State is not ("Annulled" or "Superseded"), "Annul")));
    }
    // Unknown as long as the end or the break is unknown.
    private static int? Worked(HrShiftAttendance x) => x.ActualTo is { } to && x.BreakMinutes is { } pause ? (int)(to - x.ActualFrom).TotalMinutes - pause : null;
    private static async Task<object?> ShiftAttendanceRepresentation(Ctx c, Guid id) =>
        await c.Db.HrShiftAttendances.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? ShiftAttendanceDto(c.Http, c.Actor, row) : null;

    // ---------- Reads ----------
    private static async Task<IResult> ListShiftTemplates(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.shift.template.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId"], HrShiftPolicy.TemplateStates, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrShiftTemplates.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderBy(x => x.LegalEntityId).ThenBy(x => x.Code).ThenByDescending(x => x.RevisionNo).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var shown = rows.Take(LeavePage).ToArray();
        var changes = (await StateChanges(db, ["ShiftTemplate"], shown.Select(x => x.Id).ToArray(), ct)).ToLookup(x => x.SubjectId);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrShiftTemplateDto>(shown.Select(x => ShiftTemplateDto(h, actor!, x) with { StateChanges = changes[x.Id].ToArray() }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> ListShiftRosters(HttpContext h)
    {
        var (_, denied) = await Reader(h, "hr.shift.roster.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId"], HrShiftPolicy.RosterStates, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrShiftRosters.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        // Without a state filter the list shows what is in work or in force; older versions open from the roster itself.
        query = state != null ? query.Where(x => x.State == state) : query.Where(x => x.State != "Superseded" && x.State != "Cancelled");
        var rows = await query.OrderByDescending(x => x.PeriodFrom).ThenBy(x => x.SeriesId).ThenByDescending(x => x.RevisionNo).Take(LeavePage + 1).ToArrayAsync(ct);
        var items = await RosterSummaries(db, rows.Take(LeavePage).ToArray(), ct);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrShiftRosterSummaryDto>(items, rows.Length > LeavePage));
    }

    private static async Task<IResult> GetShiftRoster(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.shift.roster.read", id); if (denied != null) return denied;
        return await Found(h, await RosterDetail(h, actor!, id) is { } detail
            ? detail with { StateChanges = await StateChanges(h.RequestServices.GetRequiredService<PoseidonDbContext>(), ["ShiftRoster"], [id], h.RequestAborted) } : null, id);
    }

    private static async Task<IResult> GetShiftAttendance(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.shift.attendance.read", id); if (denied != null) return denied;
        var (db, ct, a) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, actor!);
        var row = await db.HrShiftRosters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row == null) return await Found(h, null, id);
        var people = await db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == id && x.State != "Swapped").OrderBy(x => x.StartAt).ThenBy(x => x.Id).ToArrayAsync(ct);
        var shifts = await db.HrShifts.AsNoTracking().Where(x => x.RosterId == id).ToDictionaryAsync(x => x.Id, ct);
        var templateIds = shifts.Values.Select(x => x.TemplateId).Distinct().ToArray();
        var templates = await db.HrShiftTemplates.AsNoTracking().Where(x => templateIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var origins = people.Select(x => x.OriginId).ToArray();
        // An unchanged assignment keeps its attendance when a later roster version replaces the one it was recorded against.
        var records = (await db.HrShiftAttendances.AsNoTracking().Where(x => origins.Contains(x.OriginId)).ToArrayAsync(ct)).ToLookup(x => x.OriginId);
        var recordIds = records.SelectMany(x => x).Where(x => x.State != "Annulled").Select(x => x.Id).ToArray();
        // Bounded by the roster itself, so no history is cut off.
        var changes = (await db.HrStateChanges.AsNoTracking().Where(x => x.SubjectKind == "ShiftAttendance" && recordIds.Contains(x.SubjectId)).OrderBy(x => x.RecordedAt).ThenBy(x => x.Id).ToArrayAsync(ct))
            .ToLookup(x => x.SubjectId, x => new HrStateChangeDto(x.SubjectKind, x.SubjectId, x.FromState, x.ToState, x.Reason, x.ActorId, x.RecordedAt));
        var labels = await Labels(h, a, people.Select(x => x.PersonId));
        // Crew work/rest has its own records and its own permission; here it is only a link for a person who is also crew.
        var crew = new Dictionary<Guid, Guid[]>();
        if (CrewPlanningEndpoints.Has(a, "crew.work_rest.read"))
        {
            var personIds = people.Select(x => x.PersonId).Distinct().ToArray();
            var visible = await a.Scope(db.Vessels.AsNoTracking()).Select(x => x.Id).ToArrayAsync(ct);
            crew = (await db.CrewAssignments.AsNoTracking().Where(x => personIds.Contains(x.PersonId) && visible.Contains(x.VesselId)).Select(x => new { x.PersonId, x.VesselId }).Distinct().ToArrayAsync(ct))
                .GroupBy(x => x.PersonId).ToDictionary(x => x.Key, x => x.Select(y => y.VesselId).Order().ToArray());
        }
        var closed = await PeriodClosed(db, id, ct);
        var capture = Writes(a, "hr.shift.attendance.capture") && !closed;
        var employmentIds = people.Select(x => x.EmploymentId).Distinct().ToArray();
        var numbers = await db.Employments.AsNoTracking().Where(x => employmentIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.EmployeeNo, ct);
        // No step is offered in a closed period, and only a verified record without an open correction can be corrected.
        var self = await OwnPersons(db, a.Id, ct);
        HrShiftAttendanceDto Fact(HrShiftAttendance x, bool correctable) => ShiftAttendanceDto(h, a, x) is var dto && self.Contains(x.PersonId) ? dto with { AllowedActions = dto.AllowedActions.Where(v => v == "Edit" && !closed).ToArray(), StateChanges = changes[x.Id].ToArray() } : closed ? dto with { AllowedActions = [], StateChanges = changes[x.Id].ToArray() }
            : dto with { AllowedActions = [.. dto.AllowedActions, .. Actions((correctable && capture, "Correct"))], StateChanges = changes[x.Id].ToArray() };
        var rows = people.Select(x => {
            var (shift, verified, open) = (shifts[x.ShiftId], records[x.OriginId].SingleOrDefault(r => r.State == "Verified"), records[x.OriginId].SingleOrDefault(r => r.State is "Recorded" or "Returned"));
            var fact = verified ?? open;
            return new HrShiftAttendanceRowDto(x.Id, x.PersonId, labels.GetValueOrDefault(x.PersonId), templates[shift.TemplateId].Code, templates[shift.TemplateId].Name, Day(shift.WorkDate), x.StartAt, x.EndAt,
                numbers[x.EmploymentId], capture && x.State == "Confirmed" && fact == null, fact == null ? null : Fact(fact, verified != null && open == null && x.State == "Confirmed"), verified != null && open != null ? Fact(open, false) : null,
                records[x.OriginId].Count(r => r.State == "Annulled"), crew.GetValueOrDefault(x.PersonId) ?? []);
        }).ToArray();
        var rule = (await ApprovedRules<HrWorkTimeContent>(db, row.LegalEntityId, "WorkTime", ct)).SingleOrDefault(x => x.Id == row.WorkTimeRuleId);
        var totals = await ShiftTotals(db, row, people, templates, shifts, records.SelectMany(x => x).ToArray(), rule?.Content, ct);
        var (asks, decides) = (Writes(a, "hr.shift.roster.write"), Decides(h, a, "hr.shift.roster.approve") && row.CloseRequestedBy != a.Id.ToString());
        var closes = decides && row.ClosingState == "Requested" && !await RecordedAttendance(db, row, a.Id.ToString(), ct);
        var blocker = row.State == "Published" && row.ClosingState != "Closed" ? await ClosingRejection(db, row, Clock(h), ct) : null;
        return await Found(h, new HrShiftAttendanceSheetDto((await RosterSummaries(db, [row], ct))[0], rows,
            totals.Select(x => x with { Person = labels.GetValueOrDefault(x.PersonId) }).ToArray(), await AppliedRule(db, row.WorkTimeRuleId, ct), blocker, capture && row.State == "Published",
            rule == null ? HrWorkTimePolicy.Missing(null) : HrWorkTimePolicy.Missing(rule.Content).Where(x => x is "Overtime" or "BreakRules").ToArray(),
            Actions((asks && row.State == "Published" && row.ClosingState == "Open" && blocker == null, "RequestClose"), (closes && blocker == null, "Close"),
                (decides && row.ClosingState == "Requested", "RefuseClose"), (decides && row.ClosingState == "Closed", "Reopen"))), id);
    }

    // Planned and verified hours of each person. A shift that nobody verified and an unknown break or end make a sum unknown; only a confirmed absence counts as no
    // hours. The overtime of a week needs every shift of that week in the company, also from other plans.
    private static async Task<HrShiftTotalDto[]> ShiftTotals(PoseidonDbContext db, HrShiftRoster row, HrShiftAssignment[] people, Dictionary<Guid, HrShiftTemplate> templates, Dictionary<Guid, HrShift> shifts,
        HrShiftAttendance[] records, HrWorkTimeContent? rule, CancellationToken ct)
    {
        var ids = people.Select(x => x.PersonId).Distinct().ToArray();
        var (from, to) = (HrShiftPolicy.DayStart(HrWorkTimePolicy.WeekStart(row.PeriodFrom), row.ZoneId), HrShiftPolicy.DayStart(HrWorkTimePolicy.WeekStart(row.PeriodTo).AddDays(7), row.ZoneId));
        var weeks = (await db.HrShiftAttendances.AsNoTracking().Where(x => ids.Contains(x.PersonId) && x.LegalEntityId == row.LegalEntityId && x.State == "Verified" && x.ActualFrom >= from && x.ActualFrom < to).ToArrayAsync(ct)).ToLookup(x => x.PersonId);
        var planned = await db.HrShiftAssignments.AsNoTracking().Where(x => ids.Contains(x.PersonId) && x.LegalEntityId == row.LegalEntityId && x.State == "Confirmed" && x.StartAt >= from && x.StartAt < to).Select(x => new { x.PersonId, x.OriginId }).ToArrayAsync(ct);
        var origins = people.Select(x => x.OriginId).Concat(planned.Select(x => x.OriginId)).Distinct().ToArray();
        var settled = (await db.HrShiftAttendances.AsNoTracking().Where(x => origins.Contains(x.OriginId) && x.State == "Verified").Select(x => x.OriginId).ToArrayAsync(ct)).ToHashSet();
        var absent = (await db.HrShiftCases.AsNoTracking().Where(x => x.State == "Confirmed" && (x.Kind == "NoShow" || x.Kind == "Unavailable"))
            .Join(db.HrShiftAssignments.AsNoTracking(), k => k.AssignmentId, a => a.Id, (k, a) => a.OriginId).Where(x => origins.Contains(x)).ToArrayAsync(ct)).ToHashSet();
        settled.UnionWith(absent);
        var incomplete = planned.Where(x => !settled.Contains(x.OriginId)).Select(x => x.PersonId).ToHashSet();
        var verified = records.Where(x => x.State == "Verified").ToDictionary(x => x.OriginId);
        var numbers = await db.Employments.AsNoTracking().Where(x => x.LegalEntityId == row.LegalEntityId && ids.Contains(x.PersonId)).ToDictionaryAsync(x => x.Id, x => x.EmployeeNo, ct);
        return people.GroupBy(x => x.PersonId).Select(person => {
            var facts = person.Select(x => verified.TryGetValue(x.OriginId, out var fact) ? Worked(fact) : absent.Contains(x.OriginId) ? 0 : (int?)null).ToArray();
            var week = weeks[person.Key].Select(x => (Day: HrContractPolicy.Day(x.ActualFrom, row.ZoneId), Minutes: Worked(x))).ToArray();
            return new HrShiftTotalDto(person.Key, null, numbers[person.First().EmploymentId], HrWorkTimePolicy.Total(person.Select(x => (int)(x.EndAt - x.StartAt).TotalMinutes - templates[shifts[x.ShiftId].TemplateId].BreakMinutes)),
                HrWorkTimePolicy.Total(facts), incomplete.Contains(person.Key) || week.Any(x => x.Minutes is null) ? null : HrWorkTimePolicy.Overtime(rule, week.Select(x => (x.Day, x.Minutes!.Value))),
                person.Count(x => !settled.Contains(x.OriginId)));
        }).ToArray();
    }
}
