using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-HR-LEAVE / 52.01 Rev6 HR09 (paragraph:345-401, 980-982, 1454-1545): a section of the 13.05 people-workspace.
// Planned leave and actual absence are separate. Nothing here writes to crew duty, assignments, accounts or readiness.
public sealed record HrLeaveCapabilitiesDto(bool Read, bool Write, bool Approve, bool CancelApprove, bool TypeWrite, bool BalanceWrite, bool BalanceApprove,
    bool CalendarRead, bool AbsenceRead, bool AbsenceCapture, bool AbsenceVerify);
// AllowedActions follow the caller's permission, the state, the clock and the separation of duties; the command checks them again.
public sealed record HrLeaveTypeDto(Guid Id, Guid LegalEntityId, string Code, string Name, string BalanceMode, string State, DateTimeOffset? ApprovedAt, long Revision, uint Version,
    string[] AllowedActions, HrStateChangeDto[]? StateChanges = null, string? NameEn = null);
public sealed record HrLeaveRequestDto(Guid Id, Guid EmploymentId, Guid PersonId, Guid LegalEntityId, Guid LeaveTypeId, string LeaveTypeCode, string LeaveTypeName, string BalanceMode,
    DateTimeOffset FromAt, DateTimeOffset ToAt, string ZoneId, int? DeclaredMinutes, bool PersonInformed, string State, string? Phase, DateTimeOffset? SubmittedAt, DateTimeOffset? DecidedAt,
    long Revision, uint Version, string[] AllowedActions, HrPersonLabelDto? Person = null, HrStateChangeDto[]? StateChanges = null);
public sealed record HrLeaveBalanceEntryDto(Guid Id, Guid EmploymentId, Guid LeaveTypeId, string Kind, int Minutes, DateTimeOffset AsOf, string SourceKind, string SourceRef, string State,
    string ProposedBy, DateTimeOffset ProposedAt, string? DecidedBy, DateTimeOffset? DecidedAt, uint Version, string[] AllowedActions, HrLeaveAccrualDto? Accrual = null);
// What a calculated entry is made of; it keeps the setting version of that day.
public sealed record HrLeaveAccrualDto(Guid RuleSetId, string RuleCode, string RuleName, int RuleRevisionNo, string PeriodFrom, string PeriodTo, int CreditedMinutes, int LapsedMinutes);
// The company setting that governs today, or the closed code of why there is none. Blocked says why nothing can be calculated now.
public sealed record HrLeaveEntitlementDto(Guid? RuleSetId, string? RuleCode, string? RuleName, int? RuleRevisionNo, string? Missing, string? AccruedThrough, bool CanCalculate, string? Blocked);
// Every total is null while neither an approved opening nor an approved calculation exists: an unconfigured balance is neither zero nor unlimited.
public sealed record HrLeaveBalanceDto(Guid LeaveTypeId, string LeaveTypeCode, string LeaveTypeName, string LeaveTypeState, bool Configured, DateTimeOffset? AsOf, long? CreditedMinutes,
    long? ReservedMinutes, long? UsedMinutes, long? AvailableMinutes, HrLeaveBalanceEntryDto[] Entries,
    HrLeaveEntitlementDto Entitlement);
public sealed record HrAbsenceDto(Guid Id, Guid EmploymentId, Guid PersonId, Guid LegalEntityId, Guid? LeaveRequestId, DateTimeOffset ActualFrom, DateTimeOffset? ActualTo, string ZoneId,
    string ReasonCategory, string SourceKind, string SourceRef, string State, DateTimeOffset? ReturnAt, DateTimeOffset RecordedAt, DateTimeOffset? VerifiedAt, long Revision, uint Version,
    string[] AllowedActions, HrPersonLabelDto? Person = null, HrStateChangeDto[]? StateChanges = null);
// Who is away: never the leave type, the reason category or the source. RecordId is null unless the reader may open the record.
public sealed record HrAwayItemDto(string Kind, Guid PersonId, HrPersonLabelDto? Person, Guid LegalEntityId, DateTimeOffset From, DateTimeOffset? To, string ZoneId, string State, Guid? RecordId);
public sealed record HrAwayDto(DateTimeOffset From, DateTimeOffset To, HrAwayItemDto[] Items, bool Truncated);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrLeaveTypeCreateCommand(Guid? LegalEntityId, string? Code, string? Name, string? BalanceMode, string? NameEn = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrLeaveRequestCreateCommand(Guid? EmploymentId, Guid? LeaveTypeId, DateTimeOffset? FromAt, DateTimeOffset? ToAt, string? ZoneId, int? DeclaredMinutes, bool? PersonInformed);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrLeaveRequestUpdateCommand(uint? ExpectedVersion, DateTimeOffset? FromAt, DateTimeOffset? ToAt, string? ZoneId, int? DeclaredMinutes, bool? PersonInformed);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrLeaveActionCommand(uint? ExpectedVersion, string? Action, string? ReasonCode);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrLeaveBalanceCreateCommand(Guid? EmploymentId, Guid? LeaveTypeId, string? Kind, int? Minutes, DateTimeOffset? AsOf, string? SourceKind, string? SourceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrAbsenceCreateCommand(Guid? EmploymentId, Guid? LeaveRequestId, DateTimeOffset? ActualFrom, DateTimeOffset? ActualTo, string? ZoneId, string? ReasonCategory,
    string? SourceKind, string? SourceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrAbsenceStatusCommand(uint? ExpectedVersion, string? Action, string? ReasonCode, DateTimeOffset? ReturnAt);

public static partial class HrEndpoints
{
    private const int LeavePage = 200, AwayPage = 500, AwayMaxDays = 62;
    // Approved leave stays effective while its cancellation waits for the second person.
    private static readonly string[] EffectiveLeave = ["Approved", "CancelRequested"], HeldLeave = ["Submitted", "Approved", "CancelRequested"], EffectiveAbsence = ["Verified", "ReturnRecorded"];

    internal static bool ShowsLeave(TrustedActor? a) => Allowed(a, "hr.leave.read") || Allowed(a, "hr.leave.calendar.read") || Allowed(a, "hr.absence.read");
    private static bool Writes(TrustedActor a, string permission) => a.HasWriteAttribution && Allowed(a, permission);
    private static HrLeaveCapabilitiesDto LeaveCapabilities(HttpContext h, TrustedActor a) => new(Allowed(a, "hr.leave.read"), Writes(a, "hr.leave.write"), Decides(h, a, "hr.leave.approve"),
        Decides(h, a, "hr.leave.cancel.approve"), Writes(a, "hr.leave.type.write"), Writes(a, "hr.leave.balance.write"), Decides(h, a, "hr.leave.balance.approve"),
        Allowed(a, "hr.leave.calendar.read"), Allowed(a, "hr.absence.read"), Writes(a, "hr.absence.capture"), Decides(h, a, "hr.absence.verify"));

    private static void MapLeave(RouteGroupBuilder g)
    {
        g.MapGet("/leave-types", (HttpContext h, string? legalEntityId) => ListLeaveTypes(h)).WithName("HrListLeaveTypes")
            .Produces<HrListDto<HrLeaveTypeDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/leave-requests", (HttpContext h, string? legalEntityId, string? employmentId, string? state) => ListLeaveRequests(h)).WithName("HrListLeaveRequests")
            .Produces<HrListDto<HrLeaveRequestDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/leave-requests/{id:guid}", (Guid id, HttpContext h) => GetLeaveRequest(id, h)).WithName("HrGetLeaveRequest")
            .Produces<HrLeaveRequestDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/leave-balances", (HttpContext h, string? employmentId) => ListLeaveBalances(h)).WithName("HrListLeaveBalances")
            .Produces<HrListDto<HrLeaveBalanceDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/absences", (HttpContext h, string? legalEntityId, string? employmentId, string? leaveRequestId, string? state) => ListAbsences(h)).WithName("HrListAbsences")
            .Produces<HrListDto<HrAbsenceDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/absences/{id:guid}", (Guid id, HttpContext h) => GetAbsence(id, h)).WithName("HrGetAbsence")
            .Produces<HrAbsenceDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/away", (HttpContext h, string? from, string? to, string? legalEntityId) => ListAway(h)).WithName("HrListAway")
            .WithSummary("Approved leave plans and recorded absences in a period, without leave type or reason")
            .Produces<HrAwayDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);

        Command<HrLeaveTypeCreateCommand, HrLeaveTypeDto>(g.MapPost("/leave-types", (Delegate)((HttpContext h) =>
            Run<HrLeaveTypeCreateCommand>(h, "HrLeaveTypeCreate", "hr.leave.type.write", null, null, CreateLeaveType, LeaveTypeRepresentation))), "HrCreateLeaveType");
        Command<HrStatusCommand, HrLeaveTypeDto>(g.MapPost("/leave-types/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrStatusCommand>(h, "HrLeaveTypeStatus", "hr.leave.type.write", id, null, LeaveTypeStatus, LeaveTypeRepresentation)), "HrChangeLeaveTypeStatus");
        Command<HrLeaveRequestCreateCommand, HrLeaveRequestDto>(g.MapPost("/leave-requests", (Delegate)((HttpContext h) =>
            Run<HrLeaveRequestCreateCommand>(h, "HrLeaveRequestCreate", "hr.leave.write", null, null, CreateLeaveRequest, LeaveRequestRepresentation))), "HrCreateLeaveRequest");
        Command<HrLeaveRequestUpdateCommand, HrLeaveRequestDto>(g.MapPut("/leave-requests/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrLeaveRequestUpdateCommand>(h, "HrLeaveRequestUpdate", "hr.leave.write", id, null, UpdateLeaveRequest, LeaveRequestRepresentation)), "HrUpdateLeaveRequest");
        Command<HrLeaveActionCommand, HrLeaveRequestDto>(g.MapPost("/leave-requests/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrLeaveActionCommand>(h, "HrLeaveRequestStatus", "hr.leave.write", id, null, LeaveRequestStatus, LeaveRequestRepresentation)), "HrChangeLeaveRequestStatus");
        Command<HrLeaveActionCommand, HrLeaveRequestDto>(g.MapPost("/leave-requests/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrLeaveActionCommand>(h, "HrLeaveRequestDecision", "hr.leave.approve", id, null, DecideLeaveRequest, LeaveRequestRepresentation)), "HrDecideLeaveRequest");
        Command<HrLeaveActionCommand, HrLeaveRequestDto>(g.MapPost("/leave-requests/{id:guid}/cancellation", (Guid id, HttpContext h) =>
            Run<HrLeaveActionCommand>(h, "HrLeaveRequestCancellation", "hr.leave.cancel.approve", id, null, DecideLeaveCancellation, LeaveRequestRepresentation)), "HrDecideLeaveCancellation");
        Command<HrLeaveBalanceCreateCommand, HrLeaveBalanceEntryDto>(g.MapPost("/leave-balance-entries", (Delegate)((HttpContext h) =>
            Run<HrLeaveBalanceCreateCommand>(h, "HrLeaveBalanceCreate", "hr.leave.balance.write", null, null, CreateLeaveBalanceEntry, LeaveBalanceRepresentation))), "HrCreateLeaveBalanceEntry");
        Command<HrLeaveActionCommand, HrLeaveBalanceEntryDto>(g.MapPost("/leave-balance-entries/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrLeaveActionCommand>(h, "HrLeaveBalanceDecision", "hr.leave.balance.approve", id, null, DecideLeaveBalanceEntry, LeaveBalanceRepresentation)), "HrDecideLeaveBalanceEntry");
        Command<HrAbsenceCreateCommand, HrAbsenceDto>(g.MapPost("/absences", (Delegate)((HttpContext h) =>
            Run<HrAbsenceCreateCommand>(h, "HrAbsenceCreate", "hr.absence.capture", null, null, CreateAbsence, AbsenceRepresentation))), "HrCreateAbsence");
        Command<HrAbsenceStatusCommand, HrAbsenceDto>(g.MapPost("/absences/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrAbsenceStatusCommand>(h, "HrAbsenceStatus", "hr.absence.capture", id, null, AbsenceStatus, AbsenceRepresentation)), "HrChangeAbsenceStatus");
        Command<HrLeaveActionCommand, HrAbsenceDto>(g.MapPost("/absences/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrLeaveActionCommand>(h, "HrAbsenceDecision", "hr.absence.verify", id, null, DecideAbsence, AbsenceRepresentation)), "HrDecideAbsence");
    }

    private static Outcome Reject(string code) => Outcome.Fail(code switch
    {
        "separation_of_duties" => 403,
        "hr_period_outside_employment" or "hr_placement_start_earlier" or "hr_placement_manager_circular" or "hr_checklist_open" or "hr_checklist_not_started" or "hr_leave_minutes_required" or "hr_leave_before_opening" or "hr_leave_balance_insufficient" or
            "hr_contract_evidence_missing" or "hr_contract_evidence_not_verified" or "hr_contract_renewal_start" or "hr_contract_end_outside_period" or
            "hr_transfer_checklist_missing" or "hr_transfer_other_person" or "hr_transfer_same_company" => 422,
        _ => 409
    }, code);

    // A closed action of this route with its closed reason code, or a validation failure. Actions that need no reason refuse one.
    private static Outcome? InvalidAction(uint? expectedVersion, string? action, string? reasonCode, string[] withReason, params string[] withoutReason) =>
        InvalidAction(HrLeavePolicy.ReasonCodes, expectedVersion, action, reasonCode, withReason, withoutReason);
    private static Outcome? InvalidAction(string[] reasonCodes, uint? expectedVersion, string? action, string? reasonCode, string[] withReason, string[] withoutReason)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (expectedVersion is null) errors["expectedVersion"] = ["required"];
        if (action is null || !withReason.Contains(action, StringComparer.Ordinal) && !withoutReason.Contains(action, StringComparer.Ordinal)) errors["action"] = ["closed_action_required"];
        else if (withReason.Contains(action, StringComparer.Ordinal) ? reasonCode is null || !reasonCodes.Contains(reasonCode, StringComparer.Ordinal) : reasonCode != null) errors["reasonCode"] = ["closed_reason_code"];
        return errors.Count > 0 ? Outcome.Fail(400, "validation_failed", errors) : null;
    }

    // ---------- Leave types ----------
    private static async Task<Outcome> CreateLeaveType(Ctx c, Guid? _, Guid? __, HrLeaveTypeCreateCommand cmd)
    {
        var errors = HrLeavePolicy.ValidateType(cmd.Code, cmd.Name, cmd.BalanceMode);
        BilingualText.Validate(errors, "nameEn", cmd.NameEn, 200);
        if (cmd.LegalEntityId is null || cmd.LegalEntityId == Guid.Empty) errors["legalEntityId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var entity = cmd.LegalEntityId!.Value;
        if (!await c.Db.Companies.AnyAsync(x => x.Id == entity, c.Ct)) return Outcome.Fail(404, "resource_not_found");
        var code = HrDepartmentPolicy.NormalizeCode(cmd.Code!);
        if (await c.Db.HrLeaveTypes.AnyAsync(x => x.LegalEntityId == entity && x.Code == code && x.State != "Cancelled", c.Ct)) return Outcome.Fail(409, "hr_leave_type_code_duplicate");
        var row = new HrLeaveType { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), LegalEntityId = entity, Code = code, Name = cmd.Name!.Trim(), NameEn = BilingualText.Normalize(cmd.NameEn), BalanceMode = cmd.BalanceMode!,
            CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrLeaveTypes.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> LeaveTypeStatus(Ctx c, Guid? id, Guid? _, HrStatusCommand cmd)
    {
        var row = await c.Db.HrLeaveTypes.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (cmd.ExpectedVersion is null || cmd.TargetState is null || !HrLeavePolicy.TypeStates.Contains(cmd.TargetState) || cmd.EndAt != null || !HrSourcePolicy.ValidReason(cmd.Reason, true))
            return Outcome.Fail(400, "validation_failed", Errors(("targetState", "closed_state_expected_version_and_reason_required")));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!HrLeavePolicy.CanTransitionType(row.State, cmd.TargetState)) return Outcome.Fail(409, "invalid_transition");
        if (cmd.TargetState is "Active" or "Retired" && DecisionDenied(c, "hr.leave.type.approve") is { } denied) return denied;
        if (cmd.TargetState == "Active")
        {
            var entity = await c.Db.Companies.AsNoTracking().SingleAsync(x => x.Id == row.LegalEntityId, c.Ct);
            if (HrLeavePolicy.TypeActivationRejection(entity.LegalEntityStatus, row.CreatedBy, c.ActorId) is { } rejected) return Reject(rejected);
            (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        }
        StateChange(c, row.LegalEntityId, "LeaveType", row.Id, row.State, cmd.TargetState, cmd.Reason!);
        (row.State, row.Revision) = (cmd.TargetState, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    // ---------- Leave requests ----------
    private static async Task<Outcome> CreateLeaveRequest(Ctx c, Guid? _, Guid? __, HrLeaveRequestCreateCommand cmd)
    {
        var errors = HrLeavePolicy.ValidatePlan(cmd.FromAt, cmd.ToAt, cmd.ZoneId, cmd.DeclaredMinutes, cmd.PersonInformed);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (cmd.LeaveTypeId is null || cmd.LeaveTypeId == Guid.Empty) errors["leaveTypeId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        // A leave type of another company does not exist for this employment.
        var type = employment == null ? null : await c.Db.HrLeaveTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.LeaveTypeId && x.LegalEntityId == employment.LegalEntityId, c.Ct);
        if (employment == null || type == null) return Outcome.Fail(404, "resource_not_found");
        if (employment.State != "Active") return Outcome.Fail(409, "hr_employment_not_active");
        if (type.State != "Active") return Outcome.Fail(409, "hr_leave_type_inactive");
        var row = new HrLeaveRequest { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId,
            LeaveTypeId = type.Id, FromAt = cmd.FromAt!.Value.ToUniversalTime(), ToAt = cmd.ToAt!.Value.ToUniversalTime(), ZoneId = cmd.ZoneId!, DeclaredMinutes = cmd.DeclaredMinutes,
            PersonInformed = cmd.PersonInformed!.Value, CreatedBy = c.ActorId, PreparedBy = c.ActorId, Authors = [c.ActorId], CreatedAt = c.Now };
        c.Db.HrLeaveRequests.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateLeaveRequest(Ctx c, Guid? id, Guid? _, HrLeaveRequestUpdateCommand cmd)
    {
        var row = await c.Db.HrLeaveRequests.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrLeavePolicy.ValidatePlan(cmd.FromAt, cmd.ToAt, cmd.ZoneId, cmd.DeclaredMinutes, cmd.PersonInformed);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        (row.FromAt, row.ToAt, row.ZoneId, row.DeclaredMinutes, row.PersonInformed, row.PreparedBy, row.Authors) =
            (cmd.FromAt!.Value.ToUniversalTime(), cmd.ToAt!.Value.ToUniversalTime(), cmd.ZoneId!, cmd.DeclaredMinutes, cmd.PersonInformed!.Value, c.ActorId, HrAuthorship.Add(row.Authors, c.ActorId));
        row.Revision = checked(row.Revision + 1);
        return Outcome.Ok(row.Id);
    }

    private static async Task<HrLeavePolicy.Balance> LeaveBalance(PoseidonDbContext db, Guid employment, Guid type, Guid? exceptRequest, CancellationToken ct)
    {
        var entries = await db.HrLeaveBalanceEntries.AsNoTracking().Where(x => x.EmploymentId == employment && x.LeaveTypeId == type && x.State == "Approved")
            .Select(x => new { x.Kind, x.Minutes, x.AsOf }).ToArrayAsync(ct);
        var held = await db.HrLeaveRequests.AsNoTracking().Where(x => x.EmploymentId == employment && x.LeaveTypeId == type && (exceptRequest == null || x.Id != exceptRequest) && HeldLeave.Contains(x.State))
            .Select(x => new { x.State, x.DeclaredMinutes }).ToArrayAsync(ct);
        return new(entries.SingleOrDefault(x => x.Kind == "Opening")?.AsOf ?? entries.Where(x => x.Kind == "Accrual").Select(x => (DateTimeOffset?)x.AsOf).Min(), entries.Sum(x => (long)x.Minutes),
            held.Where(x => x.State == "Submitted").Sum(x => (long)(x.DeclaredMinutes ?? 0)), held.Where(x => x.State != "Submitted").Sum(x => (long)(x.DeclaredMinutes ?? 0)));
    }

    // Submission and approval run the same fresh check inside the SERIALIZABLE transaction.
    private static async Task<string?> PlanRejection(Ctx c, HrLeaveRequest row)
    {
        var employment = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct);
        var type = await c.Db.HrLeaveTypes.AsNoTracking().SingleAsync(x => x.Id == row.LeaveTypeId, c.Ct);
        var others = await c.Db.HrLeaveRequests.AsNoTracking().Where(x => x.EmploymentId == row.EmploymentId && x.Id != row.Id && HeldLeave.Contains(x.State))
            .Select(x => new { x.FromAt, x.ToAt }).ToArrayAsync(c.Ct);
        return HrLeavePolicy.PlanRejection(employment.State, new HrPeriod(employment.StartAt, employment.EndAt), new HrPeriod(row.FromAt, row.ToAt), type.State, type.BalanceMode,
            row.DeclaredMinutes, await LeaveBalance(c.Db, row.EmploymentId, row.LeaveTypeId, row.Id, c.Ct), others.Select(x => new HrPeriod(x.FromAt, x.ToAt)));
    }

    private static Outcome MoveLeave(Ctx c, HrLeaveRequest row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "LeaveRequest", row.Id, row.State, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> LeaveRequestStatus(Ctx c, Guid? id, Guid? _, HrLeaveActionCommand cmd)
    {
        var row = await c.Db.HrLeaveRequests.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Withdraw", "RequestCancel"], "Submit") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        // A withdrawal never replaces the independent cancellation of an approved leave.
        if (!(cmd.Action switch { "Submit" => row.State == "Draft", "Withdraw" => row.State is "Draft" or "Submitted", _ => row.State == "Approved" })) return Outcome.Fail(409, "invalid_transition");
        if (cmd.Action == "Withdraw") return MoveLeave(c, row, "Cancelled", cmd.ReasonCode);
        if (cmd.Action == "Submit")
        {
            if (await PlanRejection(c, row) is { } refused) return Reject(refused);
            (row.SubmittedBy, row.SubmittedAt) = (c.ActorId, c.Now);
            return MoveLeave(c, row, "Submitted", null);
        }
        if (HrLeavePolicy.CancellationRejection(row.FromAt, c.Now) is { } started) return Reject(started);
        row.CancelRequestedBy = c.ActorId;
        return MoveLeave(c, row, "CancelRequested", cmd.ReasonCode);
    }

    private static async Task<Outcome> DecideLeaveRequest(Ctx c, Guid? id, Guid? _, HrLeaveActionCommand cmd)
    {
        var row = await c.Db.HrLeaveRequests.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Reject"], "Approve") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Submitted") return Outcome.Fail(409, "invalid_transition");
        if (!HrAuthorship.Independent(row.Authors, c.ActorId, row.SubmittedBy) || await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "Approve" && await PlanRejection(c, row) is { } refused) return Reject(refused);
        (row.DecidedBy, row.DecidedAt) = (c.ActorId, c.Now);
        return MoveLeave(c, row, cmd.Action == "Approve" ? "Approved" : "Rejected", cmd.ReasonCode);
    }

    private static async Task<Outcome> DecideLeaveCancellation(Ctx c, Guid? id, Guid? _, HrLeaveActionCommand cmd)
    {
        var row = await c.Db.HrLeaveRequests.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["RefuseCancel"], "ApproveCancel") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "CancelRequested") return Outcome.Fail(409, "invalid_transition");
        if (!HrLeavePolicy.Independent(c.ActorId, row.CancelRequestedBy) || await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "RefuseCancel")
        {
            row.CancelRequestedBy = null;
            return MoveLeave(c, row, "Approved", cmd.ReasonCode);
        }
        if (HrLeavePolicy.CancellationRejection(row.FromAt, c.Now) is { } started) return Reject(started);
        row.CancelDecidedBy = c.ActorId;
        return MoveLeave(c, row, "Cancelled", null);
    }

    // ---------- Balance entries ----------
    private static async Task<Outcome> CreateLeaveBalanceEntry(Ctx c, Guid? _, Guid? __, HrLeaveBalanceCreateCommand cmd)
    {
        var errors = HrLeaveBalancePolicy.Validate(cmd.Kind, cmd.Minutes, cmd.AsOf, cmd.SourceKind, cmd.SourceRef, c.Now);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (cmd.LeaveTypeId is null || cmd.LeaveTypeId == Guid.Empty) errors["leaveTypeId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        var type = employment == null ? null : await c.Db.HrLeaveTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.LeaveTypeId && x.LegalEntityId == employment.LegalEntityId, c.Ct);
        if (employment == null || type == null) return Outcome.Fail(404, "resource_not_found");
        if (employment.State != "Active") return Outcome.Fail(409, "hr_employment_not_active");
        if (type.State != "Active") return Outcome.Fail(409, "hr_leave_type_inactive");
        if (type.BalanceMode != "CompanyLedger") return Outcome.Fail(409, "hr_leave_mode_without_balance");
        var row = new HrLeaveBalanceEntry { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId,
            LeaveTypeId = type.Id, Kind = cmd.Kind!, Minutes = cmd.Minutes!.Value, AsOf = cmd.AsOf!.Value.ToUniversalTime(), SourceKind = cmd.SourceKind!, SourceRef = cmd.SourceRef!,
            ProposedBy = c.ActorId, ProposedAt = c.Now };
        c.Db.HrLeaveBalanceEntries.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> DecideLeaveBalanceEntry(Ctx c, Guid? id, Guid? _, HrLeaveActionCommand cmd)
    {
        var row = await c.Db.HrLeaveBalanceEntries.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Reject"], "Approve") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Proposed") return Outcome.Fail(409, "invalid_transition");
        if (!HrLeavePolicy.Independent(c.ActorId, row.ProposedBy) || await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        var target = cmd.Action == "Approve" ? "Approved" : "Rejected";
        if (target == "Approved")
        {
            var opening = await c.Db.HrLeaveBalanceEntries.AnyAsync(x => x.EmploymentId == row.EmploymentId && x.LeaveTypeId == row.LeaveTypeId && x.Kind == "Opening" && x.State == "Approved", c.Ct);
            var accrual = await c.Db.HrLeaveBalanceEntries.AnyAsync(x => x.EmploymentId == row.EmploymentId && x.LeaveTypeId == row.LeaveTypeId && x.Kind == "Accrual" && x.State == "Approved", c.Ct);
            if (HrLeaveBalancePolicy.ApprovalRejection(row.Kind, opening, accrual) is { } rejected) return Reject(rejected);
            if (row.Kind == "Accrual" && await AccrualChanged(c, row) is { } changed) return Reject(changed);
        }
        StateChange(c, row.LegalEntityId, "LeaveBalanceEntry", row.Id, row.State, target, cmd.ReasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.DecidedBy, row.DecidedAt, row.Revision) = (target, c.ActorId, c.Now, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    // ---------- Actual absence ----------
    private static async Task<Outcome> CreateAbsence(Ctx c, Guid? _, Guid? __, HrAbsenceCreateCommand cmd)
    {
        var errors = HrAbsencePolicy.Validate(cmd.LeaveRequestId, cmd.ActualFrom, cmd.ActualTo, cmd.ZoneId, cmd.ReasonCategory, cmd.SourceKind, cmd.SourceRef, c.Now);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        if (employment == null) return Outcome.Fail(404, "resource_not_found");
        if (employment.State is not ("Active" or "Ended")) return Outcome.Fail(409, "hr_employment_not_active");
        if (!new HrPeriod(employment.StartAt, employment.EndAt).Contains(cmd.ActualFrom!.Value)) return Outcome.Fail(422, "hr_period_outside_employment");
        if (cmd.LeaveRequestId is { } leave)
        {
            var state = await c.Db.HrLeaveRequests.AsNoTracking().Where(x => x.Id == leave && x.EmploymentId == employment.Id).Select(x => x.State).SingleOrDefaultAsync(c.Ct);
            if (state == null) return Outcome.Fail(404, "resource_not_found");
            if (!EffectiveLeave.Contains(state)) return Outcome.Fail(409, "hr_leave_not_approved");
        }
        // The stated times are used as they are. The leave plan never fills an actual value.
        var row = new HrAbsence { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId,
            LeaveRequestId = cmd.LeaveRequestId, ActualFrom = cmd.ActualFrom.Value.ToUniversalTime(), ActualTo = cmd.ActualTo?.ToUniversalTime(), ZoneId = cmd.ZoneId!,
            ReasonCategory = cmd.ReasonCategory!, SourceKind = cmd.SourceKind!, SourceRef = cmd.SourceRef!, RecordedBy = c.ActorId, RecordedAt = c.Now };
        c.Db.HrAbsences.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveAbsence(Ctx c, HrAbsence row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "Absence", row.Id, row.State, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> AbsenceStatus(Ctx c, Guid? id, Guid? _, HrAbsenceStatusCommand cmd)
    {
        var row = await c.Db.HrAbsences.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Cancel"], "RecordReturn") is { } invalid) return invalid;
        if ((cmd.Action == "RecordReturn") != (cmd.ReturnAt != null) || cmd.ReturnAt is { } at && (!HrLeavePolicy.WholeMinute(at) || at <= row.ActualFrom || at > c.Now))
            return Outcome.Fail(400, "validation_failed", Errors(("returnAt", "past_whole_minute_after_start")));
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (cmd.Action == "Cancel") return row.State == "Recorded" ? MoveAbsence(c, row, "Cancelled", cmd.ReasonCode) : Outcome.Fail(409, "invalid_transition");
        if (row.State != "Verified" || row.ActualTo != null) return Outcome.Fail(409, "invalid_transition");
        (row.ReturnAt, row.ReturnRecordedBy) = (cmd.ReturnAt!.Value.ToUniversalTime(), c.ActorId);
        return MoveAbsence(c, row, "ReturnRecorded", null);
    }

    private static async Task<Outcome> DecideAbsence(Ctx c, Guid? id, Guid? _, HrLeaveActionCommand cmd)
    {
        var row = await c.Db.HrAbsences.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Annul", "RefuseReturn"], "Verify", "VerifyReturn") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!(cmd.Action switch { "Verify" => row.State == "Recorded", "Annul" => row.State is "Recorded" or "Verified", _ => row.State == "ReturnRecorded" })) return Outcome.Fail(409, "invalid_transition");
        if (!HrLeavePolicy.Independent(c.ActorId, cmd.Action is "Verify" or "Annul" ? row.RecordedBy : row.ReturnRecordedBy) || await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        switch (cmd.Action)
        {
            case "Annul":
                return MoveAbsence(c, row, "Cancelled", cmd.ReasonCode);
            case "RefuseReturn": // the open absence stays effective
                (row.ReturnAt, row.ReturnRecordedBy) = (null, null);
                return MoveAbsence(c, row, "Verified", cmd.ReasonCode);
            case "VerifyReturn":
                (row.ActualTo, row.ReturnVerifiedBy) = (row.ReturnAt, c.ActorId);
                return MoveAbsence(c, row, "Verified", null);
        }
        var verified = await c.Db.HrAbsences.AsNoTracking().Where(x => x.PersonId == row.PersonId && x.Id != row.Id && EffectiveAbsence.Contains(x.State))
            .Select(x => new { x.ActualFrom, x.ActualTo }).ToArrayAsync(c.Ct);
        // Attendance verification refuses a verified absence; the other order must not create the same contradiction.
        var attended = await c.Db.HrShiftAttendances.AsNoTracking().Where(x => x.PersonId == row.PersonId && x.State == "Verified").Select(x => new { x.ActualFrom, x.ActualTo }).ToArrayAsync(c.Ct);
        if (HrAbsencePolicy.VerificationRejection(new HrPeriod(row.ActualFrom, row.ActualTo), verified.Concat(attended).Select(x => new HrPeriod(x.ActualFrom, x.ActualTo))) is { } rejected) return Reject(rejected);
        (row.VerifiedBy, row.VerifiedAt) = (c.ActorId, c.Now);
        return MoveAbsence(c, row, "Verified", null);
    }

    // ---------- Representations ----------
    private static string[] Actions(params (bool Allowed, string Action)[] actions) => actions.Where(x => x.Allowed).Select(x => x.Action).ToArray();

    private static HrLeaveTypeDto LeaveTypeDto(HttpContext h, TrustedActor a, HrLeaveType x)
    {
        var write = Writes(a, "hr.leave.type.write");
        var approve = write && Decides(h, a, "hr.leave.type.approve");
        return new(x.Id, x.LegalEntityId, x.Code, x.Name, x.BalanceMode, x.State, x.ApprovedAt, x.Revision, x.Version,
            Actions((approve && x.State == "Draft" && a.Id.ToString() != x.CreatedBy, "Active"), (write && x.State == "Draft", "Cancelled"), (approve && x.State == "Active", "Retired")), NameEn: x.NameEn);
    }
    private static async Task<object?> LeaveTypeRepresentation(Ctx c, Guid id) =>
        await c.Db.HrLeaveTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? LeaveTypeDto(c.Http, c.Actor, row) : null;

    private static async Task<HrLeaveRequestDto[]> LeaveRequests(HttpContext h, PoseidonDbContext db, TrustedActor a, HrLeaveRequest[] rows, DateTimeOffset now, CancellationToken ct)
    {
        var ids = rows.Select(x => x.LeaveTypeId).Distinct().ToArray();
        var types = await db.HrLeaveTypes.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var (me, write, approve, cancel) = (a.Id.ToString(), Writes(a, "hr.leave.write"), Decides(h, a, "hr.leave.approve"), Decides(h, a, "hr.leave.cancel.approve"));
        var own = approve || cancel ? await OwnPersons(db, a.Id, ct) : [];
        return rows.Select(x =>
        {
            var type = types[x.LeaveTypeId];
            var draft = write && x.State == "Draft";
            var decides = approve && x.State == "Submitted" && HrAuthorship.Independent(x.Authors, me, x.SubmittedBy) && !own.Contains(x.PersonId);
            var cancels = cancel && x.State == "CancelRequested" && HrLeavePolicy.Independent(me, x.CancelRequestedBy) && !own.Contains(x.PersonId);
            return new HrLeaveRequestDto(x.Id, x.EmploymentId, x.PersonId, x.LegalEntityId, x.LeaveTypeId, type.Code, type.Name, type.BalanceMode, x.FromAt, x.ToAt, x.ZoneId, x.DeclaredMinutes,
                x.PersonInformed, x.State, HrLeavePolicy.Phase(x.State, new HrPeriod(x.FromAt, x.ToAt), now), x.SubmittedAt, x.DecidedAt, x.Revision, x.Version,
                Actions((draft, "Edit"), (draft, "Submit"), (draft || write && x.State == "Submitted", "Withdraw"), (decides, "Approve"), (decides, "Reject"),
                    (write && x.State == "Approved" && now < x.FromAt, "RequestCancel"), (cancels && now < x.FromAt, "ApproveCancel"), (cancels, "RefuseCancel")));
        }).ToArray();
    }
    private static async Task<object?> LeaveRequestRepresentation(Ctx c, Guid id) =>
        await c.Db.HrLeaveRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? (await LeaveRequests(c.Http, c.Db, c.Actor, [row], c.Now, c.Ct))[0] : null;

    private static HrLeaveBalanceEntryDto LeaveBalanceEntryDto(HttpContext h, TrustedActor a, HrLeaveBalanceEntry x, HrRuleSet? rule, Guid[] own)
    {
        var decides = Decides(h, a, "hr.leave.balance.approve") && x.State == "Proposed" && a.Id.ToString() != x.ProposedBy && !own.Contains(x.PersonId);
        return new(x.Id, x.EmploymentId, x.LeaveTypeId, x.Kind, x.Minutes, x.AsOf, x.SourceKind, x.SourceRef, x.State, x.ProposedBy, x.ProposedAt, x.DecidedBy, x.DecidedAt, x.Version,
            Actions((decides, "Approve"), (decides, "Reject")), rule == null ? null : new(rule.Id, rule.Code, rule.Name, rule.RevisionNo, Day(x.PeriodFrom!.Value), Day(x.PeriodTo!.Value), x.CreditedMinutes!.Value, x.LapsedMinutes!.Value));
    }
    private static async Task<object?> LeaveBalanceRepresentation(Ctx c, Guid id) => await c.Db.HrLeaveBalanceEntries.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row
        ? LeaveBalanceEntryDto(c.Http, c.Actor, row, row.RuleSetId is { } rule ? await c.Db.HrRuleSets.AsNoTracking().SingleAsync(x => x.Id == rule, c.Ct) : null, await OwnPersons(c.Db, c.Actor.Id, c.Ct)) : null;

    private static HrAbsenceDto AbsenceDto(HttpContext h, TrustedActor a, HrAbsence x, Guid[] own)
    {
        var (me, capture) = (a.Id.ToString(), Writes(a, "hr.absence.capture"));
        var verify = Decides(h, a, "hr.absence.verify") && !own.Contains(x.PersonId);
        var other = verify && me != x.RecordedBy;
        var returns = verify && x.State == "ReturnRecorded" && HrLeavePolicy.Independent(me, x.ReturnRecordedBy);
        return new(x.Id, x.EmploymentId, x.PersonId, x.LegalEntityId, x.LeaveRequestId, x.ActualFrom, x.ActualTo, x.ZoneId, x.ReasonCategory, x.SourceKind, x.SourceRef, x.State, x.ReturnAt,
            x.RecordedAt, x.VerifiedAt, x.Revision, x.Version,
            Actions((capture && x.State == "Recorded", "Cancel"), (capture && x.State == "Verified" && x.ActualTo == null, "RecordReturn"), (other && x.State == "Recorded", "Verify"),
                (other && x.State is "Recorded" or "Verified", "Annul"), (returns, "VerifyReturn"), (returns, "RefuseReturn")));
    }
    private static async Task<object?> AbsenceRepresentation(Ctx c, Guid id) =>
        await c.Db.HrAbsences.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? AbsenceDto(c.Http, c.Actor, row, await OwnPersons(c.Db, c.Actor.Id, c.Ct)) : null;

    // ---------- Reads ----------
    private static bool LeaveFilters(HttpContext h, string[] ids, string[] states, out Dictionary<string, Guid> values, out string? state)
    {
        (values, state) = (new(StringComparer.Ordinal), null);
        foreach (var (key, value) in h.Request.Query)
        {
            if (value.Count != 1) return false;
            if (key == "state" && states.Contains(value[0], StringComparer.Ordinal)) state = value[0];
            else if (ids.Contains(key, StringComparer.Ordinal) && Guid.TryParseExact(value[0], "D", out var id) && id != Guid.Empty) values[key] = id;
            else return false;
        }
        return true;
    }
    private static DateTimeOffset Clock(HttpContext h) => h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();

    private static async Task<IResult> ListLeaveTypes(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.leave.read"); if (denied != null) return denied;
        if (!Filters(h, ["legalEntityId"], out var f)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrLeaveTypes.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        var rows = await query.OrderBy(x => x.LegalEntityId).ThenBy(x => x.Code).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var shown = rows.Take(LeavePage).ToArray();
        var changes = (await StateChanges(db, ["LeaveType"], shown.Select(x => x.Id).ToArray(), ct)).ToLookup(x => x.SubjectId);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrLeaveTypeDto>(shown.Select(x => LeaveTypeDto(h, actor!, x) with { StateChanges = changes[x.Id].ToArray() }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> ListLeaveRequests(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.leave.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId", "employmentId"], HrLeavePolicy.RequestStates, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrLeaveRequests.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        if (f.TryGetValue("employmentId", out var employment)) query = query.Where(x => x.EmploymentId == employment);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderByDescending(x => x.FromAt).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var items = await LeaveRequests(h, db, actor!, rows.Take(LeavePage).ToArray(), Clock(h), ct);
        var people = await Labels(h, actor!, items.Select(x => x.PersonId));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrLeaveRequestDto>(items.Select(x => x with { Person = people.GetValueOrDefault(x.PersonId) }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> GetLeaveRequest(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.leave.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        return await Found(h, await db.HrLeaveRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } row
            ? (await LeaveRequests(h, db, actor!, [row], Clock(h), ct))[0] with { StateChanges = await StateChanges(db, ["LeaveRequest"], [row.Id], ct),
                Person = (await Labels(h, actor!, [row.PersonId])).GetValueOrDefault(row.PersonId) } : null, id);
    }

    private static async Task<IResult> ListLeaveBalances(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.leave.read"); if (denied != null) return denied;
        if (!Filters(h, ["employmentId"], out var f) || !f.TryGetValue("employmentId", out var id)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var employment = await db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (employment == null) return await Fail(h, ReadAction, 404, "resource_not_found", id);
        var types = await db.HrLeaveTypes.AsNoTracking().Where(x => x.LegalEntityId == employment.LegalEntityId && x.BalanceMode == "CompanyLedger" && (x.State == "Active" || x.State == "Retired"))
            .OrderBy(x => x.Code).ThenBy(x => x.Id).Take(101).ToArrayAsync(ct);
        var entries = (await db.HrLeaveBalanceEntries.AsNoTracking().Where(x => x.EmploymentId == id).OrderBy(x => x.ProposedAt).ThenBy(x => x.Id).ToArrayAsync(ct)).ToLookup(x => x.LeaveTypeId);
        var ruleIds = entries.SelectMany(x => x).Where(x => x.RuleSetId != null).Select(x => x.RuleSetId!.Value).Distinct().ToArray();
        var rules = await db.HrRuleSets.AsNoTracking().Where(x => ruleIds.Contains(x.Id) || x.LegalEntityId == employment.LegalEntityId && x.Kind == "LeaveEntitlement").ToDictionaryAsync(x => x.Id, ct);
        var own = await OwnPersons(db, actor!.Id, ct); var items = new List<HrLeaveBalanceDto>();
        foreach (var type in types.Take(100))
        {
            var balance = await LeaveBalance(db, id, type.Id, null, ct);
            var input = await AccrualData(db, employment, type.Id, ct);
            var today = HrContractPolicy.Day(Clock(h), input.Zone);
            var (governing, missing) = input.Select(today);
            var (next, blocked) = NextAccrual(input, today);
            var rule = governing == null ? null : rules[governing.Id];
            var through = input.Entries.Where(x => x.Kind == "Accrual" && x.State == "Approved").Select(x => x.PeriodTo).Max();
            long? Known(long value) => balance.Configured ? value : null;
            items.Add(new(type.Id, type.Code, type.Name, type.State, balance.Configured, balance.AsOf, Known(balance.Credited), Known(balance.Reserved), Known(balance.Used), Known(balance.Available),
                entries[type.Id].Select(x => LeaveBalanceEntryDto(h, actor!, x, x.RuleSetId is { } id ? rules[id] : null, own)).ToArray(),
                new(rule?.Id, rule?.Code, rule?.Name, rule?.RevisionNo, missing, through is { } last ? Day(last) : null,
                    Writes(actor!, "hr.leave.balance.write") && type.State == "Active" && employment.State is "Active" or "Ended" && next != null, blocked)));
        }
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success", resourceId: id);
        return Results.Ok(new HrListDto<HrLeaveBalanceDto>(items.ToArray(), types.Length > 100));
    }

    private static async Task<IResult> ListAbsences(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.absence.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId", "employmentId", "leaveRequestId"], HrAbsencePolicy.States, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrAbsences.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        if (f.TryGetValue("employmentId", out var employment)) query = query.Where(x => x.EmploymentId == employment);
        if (f.TryGetValue("leaveRequestId", out var leave)) query = query.Where(x => x.LeaveRequestId == leave);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderByDescending(x => x.ActualFrom).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var people = await Labels(h, actor!, rows.Select(x => x.PersonId)); var own = await OwnPersons(db, actor!.Id, ct);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrAbsenceDto>(rows.Take(LeavePage).Select(x => AbsenceDto(h, actor!, x, own) with { Person = people.GetValueOrDefault(x.PersonId) }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> GetAbsence(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.absence.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        return await Found(h, await db.HrAbsences.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } row
            ? AbsenceDto(h, actor!, row, await OwnPersons(db, actor!.Id, ct)) with { StateChanges = await StateChanges(db, ["Absence"], [row.Id], ct),
                Person = (await Labels(h, actor!, [row.PersonId])).GetValueOrDefault(row.PersonId) } : null, id);
    }

    // paragraph:436/984: one list of plans and facts for a period. An empty answer means nothing is recorded, not that everyone is present.
    private static async Task<IResult> ListAway(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.leave.calendar.read"); if (denied != null) return denied;
        string[] keys = ["from", "to", "legalEntityId"];
        DateTimeOffset? Instant(string key) => DateTimeOffset.TryParse(h.Request.Query[key], CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : null;
        if (h.Request.Query.Any(x => !keys.Contains(x.Key, StringComparer.Ordinal) || x.Value.Count != 1) || Instant("from") is not { } from || Instant("to") is not { } to ||
            to <= from || to - from > TimeSpan.FromDays(AwayMaxDays)) return await Fail(h, ReadAction, 400, "invalid_query");
        Guid? company = null;
        if (h.Request.Query.TryGetValue("legalEntityId", out var text))
        {
            if (!Guid.TryParseExact(text, "D", out var id) || id == Guid.Empty) return await Fail(h, ReadAction, 400, "invalid_query");
            company = id;
        }
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        // A plan that would start after the employment ended is no longer an expected leave.
        var plans = await db.HrLeaveRequests.AsNoTracking().Where(x => EffectiveLeave.Contains(x.State) && x.FromAt < to && x.ToAt > from && (company == null || x.LegalEntityId == company) &&
            db.Employments.Any(e => e.Id == x.EmploymentId && (e.EndAt == null || e.EndAt > x.FromAt))).OrderBy(x => x.FromAt).ThenBy(x => x.Id).Take(AwayPage + 1).ToArrayAsync(ct);
        var facts = await db.HrAbsences.AsNoTracking().Where(x => x.State != "Cancelled" && x.ActualFrom < to && (x.ActualTo == null || x.ActualTo > from) && (company == null || x.LegalEntityId == company))
            .OrderBy(x => x.ActualFrom).ThenBy(x => x.Id).Take(AwayPage + 1).ToArrayAsync(ct);
        var people = await Labels(h, actor!, plans.Select(x => x.PersonId).Concat(facts.Select(x => x.PersonId)));
        var (openLeave, openAbsence) = (Allowed(actor, "hr.leave.read"), Allowed(actor, "hr.absence.read"));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrAwayDto(from, to,
            [.. plans.Take(AwayPage).Select(x => new HrAwayItemDto("PlannedLeave", x.PersonId, people.GetValueOrDefault(x.PersonId), x.LegalEntityId, x.FromAt, x.ToAt, x.ZoneId, x.State, openLeave ? x.Id : null)),
                .. facts.Take(AwayPage).Select(x => new HrAwayItemDto("ActualAbsence", x.PersonId, people.GetValueOrDefault(x.PersonId), x.LegalEntityId, x.ActualFrom, x.ActualTo, x.ZoneId, x.State, openAbsence ? x.Id : null))],
            plans.Length > AwayPage || facts.Length > AwayPage));
    }
}
