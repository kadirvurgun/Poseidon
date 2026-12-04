using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-HR-CONTRACT / 52.01 Rev6 HR06 + HR07 (paragraph:316-319, 971-976, 1279-1328, 1360-1375). Leaving and transfer change employments
// only. Leave, assignments, actual facts, contracts, accounts and vessel readiness are listed for people and never closed here.
// Items the reader may not open are only counted.
public sealed record HrDependantDto(string Kind, Guid RecordId, string State, DateTimeOffset? From, DateTimeOffset? To, bool Blocks);
public sealed record HrImpactDto(HrDependantDto[] Items, int Hidden, bool Blocked, bool ChangedSinceSubmission);
// Impact and AllowedActions are filled by the detail read and by command results; a list row carries neither.
public sealed record HrExitPlanDto(Guid Id, Guid EmploymentId, Guid PersonId, Guid LegalEntityId, DateTimeOffset EndAt, string ReasonCode, string? HandoverRef, string State,
    DateTimeOffset? SubmittedAt, DateTimeOffset? ApprovedAt, DateTimeOffset? AppliedAt, long Revision, uint Version, string[] AllowedActions, HrImpactDto? Impact = null,
    HrPersonLabelDto? Person = null, HrStateChangeDto[]? StateChanges = null);
public sealed record HrTransferDto(Guid Id, Guid PersonId, Guid SourceEmploymentId, Guid SourceLegalEntityId, Guid TargetEmploymentId, Guid TargetLegalEntityId, DateTimeOffset BoundaryAt,
    string ReasonCode, string? ChecklistRef, string State, DateTimeOffset? SubmittedAt, DateTimeOffset? SourceApprovedAt, DateTimeOffset? TargetApprovedAt, DateTimeOffset? AppliedAt, long Revision,
    uint Version, string[] AllowedActions, HrImpactDto? Impact = null, HrPersonLabelDto? Person = null, HrStateChangeDto[]? StateChanges = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrExitPlanCreateCommand(Guid? EmploymentId, DateTimeOffset? EndAt, string? ReasonCode, string? HandoverRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrExitPlanUpdateCommand(uint? ExpectedVersion, DateTimeOffset? EndAt, string? ReasonCode, string? HandoverRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrTransferCreateCommand(Guid? SourceEmploymentId, Guid? TargetEmploymentId, string? ReasonCode, string? ChecklistRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrTransferUpdateCommand(uint? ExpectedVersion, string? ReasonCode, string? ChecklistRef);

public static partial class HrEndpoints
{
    private static readonly string[] OpenExit = ["Draft", "InReview", "Approved"];

    private static void MapMovements(RouteGroupBuilder g)
    {
        g.MapGet("/exit-plans", (HttpContext h, string? legalEntityId, string? employmentId, string? state) => ListExitPlans(h)).WithName("HrListExitPlans")
            .Produces<HrListDto<HrExitPlanDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/exit-plans/{id:guid}", (Guid id, HttpContext h) => GetExitPlan(id, h)).WithName("HrGetExitPlan")
            .WithSummary("Exit plan with the records that still depend on the employment").Produces<HrExitPlanDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/transfers", (HttpContext h, string? legalEntityId, string? employmentId, string? state) => ListTransfers(h)).WithName("HrListTransfers")
            .Produces<HrListDto<HrTransferDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/transfers/{id:guid}", (Guid id, HttpContext h) => GetTransfer(id, h)).WithName("HrGetTransfer")
            .Produces<HrTransferDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);

        Command<HrExitPlanCreateCommand, HrExitPlanDto>(g.MapPost("/exit-plans", (Delegate)((HttpContext h) =>
            Run<HrExitPlanCreateCommand>(h, "HrExitPlanCreate", "hr.employment.write", null, null, CreateExitPlan, ExitPlanRepresentation))), "HrCreateExitPlan");
        Command<HrExitPlanUpdateCommand, HrExitPlanDto>(g.MapPut("/exit-plans/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrExitPlanUpdateCommand>(h, "HrExitPlanUpdate", "hr.employment.write", id, null, UpdateExitPlan, ExitPlanRepresentation)), "HrUpdateExitPlan");
        Command<HrDecisionCommand, HrExitPlanDto>(g.MapPost("/exit-plans/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrExitPlanStatus", "hr.employment.write", id, null, ExitPlanStatus, ExitPlanRepresentation)), "HrChangeExitPlanStatus");
        Command<HrDecisionCommand, HrExitPlanDto>(g.MapPost("/exit-plans/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrExitPlanDecision", "hr.employment.approve", id, null, DecideExitPlan, ExitPlanRepresentation)), "HrDecideExitPlan");
        Command<HrTransferCreateCommand, HrTransferDto>(g.MapPost("/transfers", (Delegate)((HttpContext h) =>
            Run<HrTransferCreateCommand>(h, "HrTransferCreate", "hr.transfer.write", null, null, CreateTransfer, TransferRepresentation))), "HrCreateTransfer");
        Command<HrTransferUpdateCommand, HrTransferDto>(g.MapPut("/transfers/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrTransferUpdateCommand>(h, "HrTransferUpdate", "hr.transfer.write", id, null, UpdateTransfer, TransferRepresentation)), "HrUpdateTransfer");
        Command<HrDecisionCommand, HrTransferDto>(g.MapPost("/transfers/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrTransferStatus", "hr.transfer.write", id, null, TransferStatus, TransferRepresentation)), "HrChangeTransferStatus");
        Command<HrDecisionCommand, HrTransferDto>(g.MapPost("/transfers/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrTransferDecision", "hr.transfer.approve", id, null, DecideTransfer, TransferRepresentation)), "HrDecideTransfer");
    }

    // ---------- What still depends on an employment after its end ----------
    private static async Task<HrMovementPolicy.Dependant[]> Dependants(PoseidonDbContext db, Guid employment, DateTimeOffset end, CancellationToken ct)
    {
        var items = new List<HrMovementPolicy.Dependant>();
        foreach (var x in await db.HrLeaveRequests.AsNoTracking().Where(x => x.EmploymentId == employment &&
            (x.State == "Draft" || x.State == "Submitted" || x.State == "CancelRequested" || x.State == "Approved" && x.ToAt > end)).ToArrayAsync(ct))
            items.Add(new("LeaveRequest", x.Id, x.State, x.FromAt, x.ToAt, false));
        foreach (var x in await db.HrAbsences.AsNoTracking().Where(x => x.EmploymentId == employment &&
            (x.State == "Recorded" || x.State == "ReturnRecorded" || x.State == "Verified" && (x.ActualTo == null || x.ActualTo > end))).ToArrayAsync(ct))
            items.Add(new("Absence", x.Id, x.State, x.ActualFrom, x.ActualTo, false));
        var assignments = await db.HrAssignments.AsNoTracking().Where(x => x.EmploymentId == employment && x.State != "Cancelled").ToArrayAsync(ct);
        foreach (var x in assignments.Where(x => x.PlannedTo > end)) items.Add(new("Assignment", x.Id, x.State, x.PlannedFrom, x.PlannedTo, x.State == "Approved"));
        // A missing check-out is shown as a fact; ending the employment never invents one.
        var ids = assignments.Select(x => x.Id).ToArray();
        foreach (var facts in (await db.HrActualEvents.AsNoTracking().Where(x => ids.Contains(x.AssignmentId)).ToArrayAsync(ct)).GroupBy(x => x.AssignmentId))
            if (HrActualTimeline.Derive(facts.Select(x => new HrActualTimeline.Fact(x.Id, x.Kind, x.OccurredAt, x.Quality, x.Disposition))) is { Status: "InProgress" } open)
                items.Add(new("OpenCheckIn", facts.Key, open.Status, open.Sessions[^1].ActualFrom, null, false));
        foreach (var x in await db.HrContracts.AsNoTracking().Where(x => x.EmploymentId == employment && x.State != "Cancelled" && x.State != "Terminated").ToArrayAsync(ct))
            if (x.State is "Draft" or "InReview" or "EndRequested" ||
                new HrContractPolicy.Days(x.ValidFrom, x.EffectiveLastDay) is { IsEmpty: false } days && !(days.Last <= HrContractPolicy.Day(end.AddTicks(-1), x.ZoneId)))
                items.Add(new("Contract", x.Id, x.State, null, null, false));
        // Published shifts beyond the end stay in the plan until a person revises it; until then they also block shifts at another company. One line per plan.
        foreach (var plan in (await db.HrShiftAssignments.AsNoTracking().Where(x => x.EmploymentId == employment && x.State == "Confirmed" && x.EndAt > end).ToArrayAsync(ct)).GroupBy(x => x.RosterId))
            items.Add(new("ShiftRoster", plan.Key, "Published", plan.Min(x => x.StartAt), plan.Max(x => x.EndAt), false));
        foreach (var sheet in (await db.HrShiftAttendances.AsNoTracking().Where(x => x.EmploymentId == employment && (x.State == "Recorded" || x.State == "Returned"))
            .Join(db.HrShiftAssignments, x => x.AssignmentId, p => p.Id, (x, p) => new { p.RosterId, x.ActualFrom, x.ActualTo }).ToArrayAsync(ct)).GroupBy(x => x.RosterId))
            items.Add(new("ShiftAttendance", sheet.Key, "Recorded", sheet.Min(x => x.ActualFrom), sheet.Any(x => x.ActualTo == null) ? null : sheet.Max(x => x.ActualTo), false));
        // What others still expect from this person. A place ends with the employment itself; a head and a manager have to be named again by a person.
        var zone = await db.Employments.Where(x => x.Id == employment).Join(db.Companies, x => x.LegalEntityId, k => k.Id, (x, k) => k.HrTimeZone).SingleAsync(ct) ?? "UTC";
        var (company, last) = (await db.Employments.Where(x => x.Id == employment).Select(x => x.LegalEntityId).SingleAsync(ct), HrContractPolicy.Day(end.AddTicks(-1), zone));
        var places = (await ApprovedPlacements(db, company, ct)).Where(x => x.To is not { } to || to > last && to >= x.From).ToArray();
        foreach (var x in places.Where(x => x.EmploymentId == employment && x.Role == "Head" && !places.Any(o => o.Role == "Head" && o.DepartmentId == x.DepartmentId && o.EmploymentId != employment)))
            items.Add(new("DepartmentHead", x.Id, "Open", null, null, false));
        foreach (var x in places.Where(x => x.ManagerEmploymentId == employment)) items.Add(new("ReportingPerson", x.EmploymentId, "Open", null, null, false));
        foreach (var x in await db.HrPersonAccounts.AsNoTracking().Where(x => x.EmploymentId == employment && (x.State == "Proposed" || x.State == "Active")).ToArrayAsync(ct))
            items.Add(new("AccountLink", x.Id, x.State, null, null, false));
        return [.. items.OrderBy(x => x.Kind, StringComparer.Ordinal).ThenBy(x => x.From).ThenBy(x => x.Id)];
    }

    // These are listed but not part of what the approver decided on: verifying a sheet, naming a new head or ending an account link settles the plan and does not change it.
    private static readonly string[] FollowUps = ["ShiftAttendance", "DepartmentHead", "ReportingPerson", "AccountLink"];
    private static string ImpactHash(DateTimeOffset end, HrMovementPolicy.Dependant[] items, params Employment[] employments) =>
        Hash(HrMovementPolicy.Canonical(end, employments.Select(x => $"{x.Id:D}|{x.Revision}|{x.State}"), items.Where(x => !FollowUps.Contains(x.Kind, StringComparer.Ordinal))));

    private static async Task<HrImpactDto> Impact(PoseidonDbContext db, TrustedActor a, HrMovementPolicy.Dependant[] items, bool changed, CancellationToken ct)
    {
        var assignmentIds = items.Where(x => x.Kind is "Assignment" or "OpenCheckIn").Select(x => x.Id).Distinct().ToArray();
        var vessels = a.Scope(db.Vessels.AsNoTracking()).Select(v => (Guid?)v.Id);
        Guid[] assignments = !Allowed(a, "hr.assignment.read") ? [] :
            await db.HrAssignments.AsNoTracking().Where(x => assignmentIds.Contains(x.Id) && (x.VesselId == null || vessels.Contains(x.VesselId))).Select(x => x.Id).ToArrayAsync(ct);
        var shown = items.Where(x => x.Kind switch
        {
            "LeaveRequest" => Allowed(a, "hr.leave.read"), "Absence" => Allowed(a, "hr.absence.read"), "Contract" => Allowed(a, "hr.contract.read"),
            "ShiftRoster" => Allowed(a, "hr.shift.roster.read"), "ShiftAttendance" => Allowed(a, "hr.shift.attendance.read"),
            "DepartmentHead" or "ReportingPerson" or "AccountLink" => Allowed(a, "hr.employment.read"), _ => assignments.Contains(x.Id)
        }).ToArray();
        return new(shown.Select(x => new HrDependantDto(x.Kind, x.Id, x.State, x.From, x.To, x.Blocks)).ToArray(), items.Length - shown.Length, items.Any(x => x.Blocks), changed);
    }

    private static Task<bool> TransferReserved(Ctx c, Guid employment) =>
        c.Db.HrTransfers.AnyAsync(x => (x.SourceEmploymentId == employment || x.TargetEmploymentId == employment) && HrMovementPolicy.ReservedTransferStates.Contains(x.State), c.Ct);

    private static void EndEmployment(Ctx c, Employment row, DateTimeOffset end, string reason)
    {
        StateChange(c, row.LegalEntityId, "Employment", row.Id, row.State, "Ended", reason);
        (row.EndAt, row.State, row.Revision) = (end, "Ended", checked(row.Revision + 1));
    }

    // ---------- Exit plans ----------
    private static Dictionary<string, string[]> ValidateExit(DateTimeOffset? endAt, string? reasonCode, string? handoverRef)
    {
        var errors = HrMovementPolicy.Validate(reasonCode, handoverRef, "handoverRef", false);
        if (endAt is not { } at || !HrLeavePolicy.WholeMinute(at)) errors["endAt"] = ["whole_minute_instant_required"];
        return errors;
    }

    private static async Task<Outcome> CreateExitPlan(Ctx c, Guid? _, Guid? __, HrExitPlanCreateCommand cmd)
    {
        var errors = ValidateExit(cmd.EndAt, cmd.ReasonCode, cmd.HandoverRef);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        if (employment == null) return Outcome.Fail(404, "resource_not_found");
        if (HrMovementPolicy.ExitRejection(employment.State, new(employment.StartAt, employment.EndAt), cmd.EndAt!.Value, await TransferReserved(c, employment.Id)) is { } rejected) return Reject(rejected);
        var earlier = await c.Db.HrExitPlans.AsNoTracking().Where(x => x.EmploymentId == employment.Id).ToArrayAsync(c.Ct);
        if (earlier.Any(x => OpenExit.Contains(x.State))) return Outcome.Fail(409, "hr_exit_plan_open");
        // A plan after an approved and withdrawn one is its next version: its authors stay excluded from the approval.
        var authors = earlier.Where(x => x.ApprovedBy != null).SelectMany(x => x.Authors);
        var row = new HrExitPlan { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId,
            EndAt = cmd.EndAt.Value.ToUniversalTime(), ReasonCode = cmd.ReasonCode!, HandoverRef = cmd.HandoverRef, Authors = HrIndependence.With(authors, c.ActorId), CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrExitPlans.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateExitPlan(Ctx c, Guid? id, Guid? _, HrExitPlanUpdateCommand cmd)
    {
        var row = await c.Db.HrExitPlans.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = ValidateExit(cmd.EndAt, cmd.ReasonCode, cmd.HandoverRef);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        var employment = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct);
        if (HrMovementPolicy.ExitRejection(employment.State, new(employment.StartAt, employment.EndAt), cmd.EndAt!.Value, await TransferReserved(c, employment.Id)) is { } rejected) return Reject(rejected);
        (row.EndAt, row.ReasonCode, row.HandoverRef, row.Authors, row.Revision) =
            (cmd.EndAt.Value.ToUniversalTime(), cmd.ReasonCode!, cmd.HandoverRef, HrIndependence.With(row.Authors, c.ActorId), checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveExit(Ctx c, HrExitPlan row, string target, string? reason)
    {
        StateChange(c, row.LegalEntityId, "ExitPlan", row.Id, row.State, target, reason ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> ExitPlanStatus(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrExitPlans.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Withdraw"], "Submit", "Apply") is { } invalid) return invalid;
        // Carrying out an approved end or move is the act of a person too.
        if (cmd.Action == "Apply" && !CertificateRenewalEndpoints.Human(c.Http, c.Actor)) return Outcome.Fail(403, "human_actor_required");
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        // Withdrawing never replaces the independent cancellation of an approved plan.
        if (!(cmd.Action switch { "Submit" => row.State == "Draft", "Withdraw" => row.State is "Draft" or "InReview", _ => row.State == "Approved" })) return Outcome.Fail(409, "invalid_transition");
        if (cmd.Action == "Withdraw") return MoveExit(c, row, "Cancelled", cmd.ReasonCode);
        var employment = await c.Db.Employments.SingleAsync(x => x.Id == row.EmploymentId, c.Ct);
        if (HrMovementPolicy.ExitRejection(employment.State, new(employment.StartAt, employment.EndAt), row.EndAt, await TransferReserved(c, employment.Id)) is { } rejected) return Reject(rejected);
        var items = await Dependants(c.Db, employment.Id, row.EndAt, c.Ct);
        var hash = ImpactHash(row.EndAt, items, employment);
        if (cmd.Action == "Submit")
        {
            (row.ImpactHash, row.SubmittedBy, row.SubmittedAt, row.Authors) = (hash, c.ActorId, c.Now, HrIndependence.With(row.Authors, c.ActorId));
            return MoveExit(c, row, "InReview", null);
        }
        if (HrMovementPolicy.ApplyRejection(row.ImpactHash!, hash, items.Any(x => x.Blocks), row.EndAt, c.Now) is { } blocked) return Reject(blocked);
        if (await ChecklistRejection(c.Db, "Exit", row.Id, row.LegalEntityId, c.Now, c.Ct) is { } unsettled) return Reject(unsettled);
        EndEmployment(c, employment, row.EndAt, row.ReasonCode);
        (row.AppliedBy, row.AppliedAt) = (c.ActorId, c.Now);
        return MoveExit(c, row, "Applied", null);
    }

    private static async Task<Outcome> DecideExitPlan(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrExitPlans.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Return", "Cancel"], "Approve") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!(cmd.Action == "Cancel" ? row.State is "InReview" or "Approved" : row.State == "InReview")) return Outcome.Fail(409, "invalid_transition");
        if (!HrIndependence.May(c.ActorId, row.Authors)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "Return") return MoveExit(c, row, "Draft", cmd.ReasonCode);
        var employment = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct);
        var items = await Dependants(c.Db, employment.Id, row.EndAt, c.Ct);
        var changed = row.ImpactHash != ImpactHash(row.EndAt, items, employment);
        if (cmd.Action == "Cancel")
        {
            if (row.State == "Approved" && HrMovementPolicy.ExitCancellationRejection(row.EndAt, c.Now, changed) is { } late) return Reject(late);
            return MoveExit(c, row, "Cancelled", cmd.ReasonCode);
        }
        if (HrMovementPolicy.ExitRejection(employment.State, new(employment.StartAt, employment.EndAt), row.EndAt, await TransferReserved(c, employment.Id)) is { } rejected) return Reject(rejected);
        if (changed) return Reject("hr_impact_changed");
        if (items.Any(x => x.Blocks)) return Reject("hr_active_assignment_at_exit");
        (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        return MoveExit(c, row, "Approved", null);
    }

    // ---------- Transfers to another company ----------
    private static async Task<Outcome> CreateTransfer(Ctx c, Guid? _, Guid? __, HrTransferCreateCommand cmd)
    {
        var errors = HrMovementPolicy.Validate(cmd.ReasonCode, cmd.ChecklistRef, "checklistRef", false);
        if (cmd.SourceEmploymentId is null || cmd.SourceEmploymentId == Guid.Empty) errors["sourceEmploymentId"] = ["required"];
        if (cmd.TargetEmploymentId is null || cmd.TargetEmploymentId == Guid.Empty) errors["targetEmploymentId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var source = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.SourceEmploymentId, c.Ct);
        var target = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.TargetEmploymentId, c.Ct);
        if (source == null || target == null) return Outcome.Fail(404, "resource_not_found");
        if (RejectTransfer(source, target) is { } rejected) return Reject(rejected);
        // A transfer after an approved and cancelled one is its next version.
        var earlier = await c.Db.HrTransfers.AsNoTracking().Where(x => x.SourceEmploymentId == source.Id && x.SourceApprovedBy != null && x.TargetApprovedBy != null).ToArrayAsync(c.Ct);
        var row = new HrTransfer { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), PersonId = source.PersonId, SourceEmploymentId = source.Id, SourceLegalEntityId = source.LegalEntityId,
            TargetEmploymentId = target.Id, TargetLegalEntityId = target.LegalEntityId, BoundaryAt = target.StartAt, ReasonCode = cmd.ReasonCode!, ChecklistRef = cmd.ChecklistRef,
            Authors = HrIndependence.With(earlier.SelectMany(x => x.Authors), c.ActorId), CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrTransfers.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static string? RejectTransfer(Employment source, Employment target) => HrMovementPolicy.TransferRejection(source.State, new(source.StartAt, source.EndAt), source.PersonId, source.LegalEntityId,
        target.State, new(target.StartAt, target.EndAt), target.PersonId, target.LegalEntityId);

    private static async Task<Outcome> UpdateTransfer(Ctx c, Guid? id, Guid? _, HrTransferUpdateCommand cmd)
    {
        var row = await c.Db.HrTransfers.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = HrMovementPolicy.Validate(cmd.ReasonCode, cmd.ChecklistRef, "checklistRef", false);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        (row.ReasonCode, row.ChecklistRef, row.Authors, row.Revision) = (cmd.ReasonCode!, cmd.ChecklistRef, HrIndependence.With(row.Authors, c.ActorId), checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveTransfer(Ctx c, HrTransfer row, string target, string? reason)
    {
        StateChange(c, row.SourceLegalEntityId, "Transfer", row.Id, row.State, target, reason ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> TransferStatus(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrTransfers.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Withdraw"], "Submit", "Apply") is { } invalid) return invalid;
        // Carrying out an approved end or move is the act of a person too.
        if (cmd.Action == "Apply" && !CertificateRenewalEndpoints.Human(c.Http, c.Actor)) return Outcome.Fail(403, "human_actor_required");
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!(cmd.Action switch { "Submit" => row.State == "Draft", "Withdraw" => row.State is "Draft" or "InReview" or "PartlyApproved", _ => row.State == "Approved" })) return Outcome.Fail(409, "invalid_transition");
        if (cmd.Action == "Withdraw") return MoveTransfer(c, row, "Cancelled", cmd.ReasonCode);
        var source = await c.Db.Employments.SingleAsync(x => x.Id == row.SourceEmploymentId, c.Ct);
        var target = await c.Db.Employments.SingleAsync(x => x.Id == row.TargetEmploymentId, c.Ct);
        if (RejectTransfer(source, target) is { } rejected) return Reject(rejected);
        var items = await Dependants(c.Db, source.Id, row.BoundaryAt, c.Ct);
        var hash = ImpactHash(row.BoundaryAt, items, source, target);
        if (cmd.Action == "Submit")
        {
            if (row.ChecklistRef == null) return Reject("hr_transfer_checklist_missing");
            if (await TransferReserved(c, source.Id) || await TransferReserved(c, target.Id)) return Reject("hr_transfer_reserved");
            if (await c.Db.HrExitPlans.AnyAsync(x => x.EmploymentId == source.Id && OpenExit.Contains(x.State), c.Ct)) return Reject("hr_exit_plan_open");
            (row.ImpactHash, row.SubmittedBy, row.SubmittedAt, row.Authors) = (hash, c.ActorId, c.Now, HrIndependence.With(row.Authors, c.ActorId));
            return MoveTransfer(c, row, "InReview", null);
        }
        if (HrMovementPolicy.ApplyRejection(row.ImpactHash!, hash, items.Any(x => x.Blocks), row.BoundaryAt, c.Now) is { } blocked) return Reject(blocked);
        if (await ChecklistRejection(c.Db, "Transfer", row.Id, row.TargetLegalEntityId, c.Now, c.Ct) is { } unsettled) return Reject(unsettled);
        if (await ActivationRejection(c, target, row.TargetApprovedBy!) is { } refused) return Reject(refused);
        // One transaction: no moment with two active employments and none without one. Leave balance and vessel duty stay where they are.
        EndEmployment(c, source, row.BoundaryAt, "Transfer");
        StateChange(c, target.LegalEntityId, "Employment", target.Id, target.State, "Active", "Transfer");
        (target.ActivatedBy, target.ActivatedAt, target.State, target.Revision) = (row.TargetApprovedBy, c.Now, "Active", checked(target.Revision + 1));
        (row.AppliedBy, row.AppliedAt) = (c.ActorId, c.Now);
        return MoveTransfer(c, row, "Applied", null);
    }

    private static async Task<Outcome> DecideTransfer(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrTransfers.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Return", "Cancel"], "ApproveSource", "ApproveTarget") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        var open = row.State is "InReview" or "PartlyApproved";
        if (!(cmd.Action switch { "Cancel" => open || row.State == "Approved", "ApproveSource" => open && row.SourceApprovedBy == null, "ApproveTarget" => open && row.TargetApprovedBy == null, _ => open }))
            return Outcome.Fail(409, "invalid_transition");
        if (!HrIndependence.May(c.ActorId, row.Authors)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "Cancel") return MoveTransfer(c, row, "Cancelled", cmd.ReasonCode);
        if (cmd.Action == "Return")
        {
            // Returning releases both employments and makes a signature already given void.
            (row.SourceApprovedBy, row.SourceApprovedAt, row.TargetApprovedBy, row.TargetApprovedAt) = (null, null, null, null);
            return MoveTransfer(c, row, "Draft", cmd.ReasonCode);
        }
        // One person signs one side only.
        if (c.ActorId == row.SourceApprovedBy || c.ActorId == row.TargetApprovedBy) return Outcome.Fail(403, "separation_of_duties");
        var source = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.SourceEmploymentId, c.Ct);
        var target = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.TargetEmploymentId, c.Ct);
        if (RejectTransfer(source, target) is { } rejected) return Reject(rejected);
        var items = await Dependants(c.Db, source.Id, row.BoundaryAt, c.Ct);
        if (row.ImpactHash != ImpactHash(row.BoundaryAt, items, source, target)) return Reject("hr_impact_changed");
        if (items.Any(x => x.Blocks)) return Reject("hr_active_assignment_at_exit");
        if (cmd.Action == "ApproveTarget")
        {
            if (await ActivationRejection(c, target, c.ActorId) is { } refused) return Reject(refused);
            (row.TargetApprovedBy, row.TargetApprovedAt) = (c.ActorId, c.Now);
        }
        else (row.SourceApprovedBy, row.SourceApprovedAt) = (c.ActorId, c.Now);
        var side = cmd.Action == "ApproveSource" ? "SourceSide" : "TargetSide";
        return MoveTransfer(c, row, row.SourceApprovedBy != null && row.TargetApprovedBy != null ? "Approved" : "PartlyApproved", side);
    }

    // ---------- Representations ----------
    private static HrExitPlanDto ExitPlanDto(HrExitPlan x) => new(x.Id, x.EmploymentId, x.PersonId, x.LegalEntityId, x.EndAt, x.ReasonCode, x.HandoverRef, x.State, x.SubmittedAt, x.ApprovedAt, x.AppliedAt,
        x.Revision, x.Version, []);

    private static async Task<HrExitPlanDto?> ExitPlan(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.HrExitPlans.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } x) return null;
        var employment = await db.Employments.AsNoTracking().SingleAsync(e => e.Id == x.EmploymentId, ct);
        var items = await Dependants(db, x.EmploymentId, x.EndAt, ct);
        var changed = x.State is "InReview" or "Approved" && x.ImpactHash != ImpactHash(x.EndAt, items, employment);
        var ready = !changed && !items.Any(i => i.Blocks);
        var (write, decide) = (Writes(a, "hr.employment.write"), Decides(h, a, "hr.employment.approve") && HrIndependence.May(a.Id.ToString(), x.Authors));
        var (draft, review) = (x.State == "Draft", x.State == "InReview");
        return ExitPlanDto(x) with { Impact = await Impact(db, a, items, changed, ct), AllowedActions = Actions((write && draft, "Edit"), (write && draft, "Submit"), (write && (draft || review), "Withdraw"),
            (decide && review && ready, "Approve"), (decide && review, "Return"),
            (decide && (review || x.State == "Approved" && HrMovementPolicy.ExitCancellationRejection(x.EndAt, now, changed) == null), "Cancel"),
            (write && CertificateRenewalEndpoints.Human(h, a) && x.State == "Approved" && ready && x.EndAt <= now && await ChecklistRejection(db, "Exit", x.Id, x.LegalEntityId, now, ct) == null, "Apply")) };
    }
    private static async Task<object?> ExitPlanRepresentation(Ctx c, Guid id) => await ExitPlan(c.Http, c.Db, c.Actor, id, c.Now, c.Ct);

    private static HrTransferDto TransferDto(HrTransfer x) => new(x.Id, x.PersonId, x.SourceEmploymentId, x.SourceLegalEntityId, x.TargetEmploymentId, x.TargetLegalEntityId, x.BoundaryAt, x.ReasonCode,
        x.ChecklistRef, x.State, x.SubmittedAt, x.SourceApprovedAt, x.TargetApprovedAt, x.AppliedAt, x.Revision, x.Version, []);

    private static async Task<HrTransferDto?> Transfer(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.HrTransfers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } x) return null;
        var source = await db.Employments.AsNoTracking().SingleAsync(e => e.Id == x.SourceEmploymentId, ct);
        var target = await db.Employments.AsNoTracking().SingleAsync(e => e.Id == x.TargetEmploymentId, ct);
        var items = await Dependants(db, x.SourceEmploymentId, x.BoundaryAt, ct);
        var (draft, open) = (x.State == "Draft", x.State is "InReview" or "PartlyApproved");
        var changed = (open || x.State == "Approved") && x.ImpactHash != ImpactHash(x.BoundaryAt, items, source, target);
        var ready = !changed && !items.Any(i => i.Blocks);
        var (me, write) = (a.Id.ToString(), Writes(a, "hr.transfer.write"));
        var decide = Decides(h, a, "hr.transfer.approve") && HrIndependence.May(me, x.Authors);
        var signs = decide && open && ready && me != x.SourceApprovedBy && me != x.TargetApprovedBy;
        return TransferDto(x) with { Impact = await Impact(db, a, items, changed, ct), AllowedActions = Actions((write && draft, "Edit"), (write && draft && x.ChecklistRef != null, "Submit"),
            (write && (open || draft), "Withdraw"), (signs && x.SourceApprovedBy == null, "ApproveSource"), (signs && x.TargetApprovedBy == null && me != target.CreatedBy, "ApproveTarget"),
            (decide && open, "Return"), (decide && (open || x.State == "Approved"), "Cancel"), (write && CertificateRenewalEndpoints.Human(h, a) && x.State == "Approved" && ready && x.BoundaryAt <= now && await ChecklistRejection(db, "Transfer", x.Id, x.TargetLegalEntityId, now, ct) == null, "Apply")) };
    }
    private static async Task<object?> TransferRepresentation(Ctx c, Guid id) => await Transfer(c.Http, c.Db, c.Actor, id, c.Now, c.Ct);

    // ---------- Reads ----------
    private static async Task<IResult> ListExitPlans(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.employment.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId", "employmentId"], HrMovementPolicy.ExitStates, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrExitPlans.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        if (f.TryGetValue("employmentId", out var employment)) query = query.Where(x => x.EmploymentId == employment);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var people = await Labels(h, actor!, rows.Select(x => x.PersonId));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrExitPlanDto>(rows.Take(LeavePage).Select(x => ExitPlanDto(x) with { Person = people.GetValueOrDefault(x.PersonId) }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> GetExitPlan(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.employment.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        return await Found(h, await ExitPlan(h, db, actor!, id, Clock(h), ct) is { } row
            ? row with { StateChanges = await StateChanges(db, ["ExitPlan"], [id], ct), Person = (await Labels(h, actor!, [row.PersonId])).GetValueOrDefault(row.PersonId) } : null, id);
    }

    private static async Task<IResult> ListTransfers(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.transfer.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId", "employmentId"], HrMovementPolicy.TransferStates, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrTransfers.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.SourceLegalEntityId == entity || x.TargetLegalEntityId == entity);
        if (f.TryGetValue("employmentId", out var employment)) query = query.Where(x => x.SourceEmploymentId == employment || x.TargetEmploymentId == employment);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var people = await Labels(h, actor!, rows.Select(x => x.PersonId));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrTransferDto>(rows.Take(LeavePage).Select(x => TransferDto(x) with { Person = people.GetValueOrDefault(x.PersonId) }).ToArray(), rows.Length > LeavePage));
    }

    private static async Task<IResult> GetTransfer(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.transfer.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        return await Found(h, await Transfer(h, db, actor!, id, Clock(h), ct) is { } row
            ? row with { StateChanges = await StateChanges(db, ["Transfer"], [id], ct), Person = (await Labels(h, actor!, [row.PersonId])).GetValueOrDefault(row.PersonId) } : null, id);
    }
}
