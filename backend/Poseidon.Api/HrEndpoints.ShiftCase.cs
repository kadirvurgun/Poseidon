using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OPEN-HR / 52.01 Rev6 (paragraph:525-546, 568, 607, 619): own shifts with an answer, swap requests, reported absences, attendance from a
// file and the link between a person and an account. An own route never takes a person from the request: the linked person is the actor.
public sealed record HrMyShiftDto(Guid AssignmentId, Guid RosterId, string Company, string ZoneId, string TemplateName, string WorkDate, DateTimeOffset StartAt, DateTimeOffset EndAt, int? BreakMinutes,
    string? Acknowledgement, HrShiftAttendanceDto? Attendance, uint Version, string[] AllowedActions);
// A colleague's shift of the same plan that can be asked for. The employee number is known among colleagues; the name follows the reader's own rights.
public sealed record HrSwapOptionDto(Guid AssignmentId, Guid RosterId, string EmployeeNo, HrPersonLabelDto? Person, string TemplateName, string WorkDate, DateTimeOffset StartAt, DateTimeOffset EndAt);
public sealed record HrShiftCaseSideDto(Guid AssignmentId, string EmployeeNo, HrPersonLabelDto? Person, string TemplateName, string WorkDate, DateTimeOffset StartAt, DateTimeOffset EndAt);
// ReasonCode is null for the colleague who is asked: the reason belongs to the person and the planner.
public sealed record HrShiftCaseDto(Guid Id, Guid RosterId, string Kind, HrShiftCaseSideDto Source, HrShiftCaseSideDto? Counter, string? ReasonCode, string State, string ZoneId, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt,
    long Revision, uint Version, string[] AllowedActions);
public sealed record HrMyShiftsDto(bool Linked, HrMyShiftDto[] Shifts, HrShiftCaseDto[] Cases, HrSwapOptionDto[] SwapOptions);
public sealed record HrShiftChoiceDto(Guid Id, string? Acknowledgement, DateTimeOffset? AcknowledgedAt, uint Version);
public sealed record HrAccountOptionDto(Guid Id, string[] Roles);
public sealed record HrPersonAccountDto(Guid Id, Guid EmploymentId, Guid PersonId, Guid AccountId, string[] Roles, string State, DateTimeOffset CreatedAt, DateTimeOffset? ApprovedAt, DateTimeOffset? EndedAt, long Revision, uint Version, string[] AllowedActions);
public sealed record HrPersonAccountListDto(HrPersonAccountDto[] Items, HrAccountOptionDto[] Accounts, bool CanLink);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftChoiceCommand(uint? ExpectedVersion, string? Choice);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftCaseCreateCommand(string? Kind, Guid? AssignmentId, Guid? CounterAssignmentId, string? ReasonCode);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrShiftCaseActionCommand(uint? ExpectedVersion, string? Action);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrAttendanceImportCommand(string? SourceRef, string? Csv);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrAccountLinkCreateCommand(Guid? EmploymentId, Guid? AccountId);

public static partial class HrEndpoints
{
    private static void MapShiftCases(RouteGroupBuilder g)
    {
        g.MapGet("/my-shifts", (Delegate)((HttpContext h) => GetMyShifts(h))).WithName("HrGetMyShifts").WithSummary("Published shifts of the person linked to this account")
            .Produces<HrMyShiftsDto>().Produces(401).ProducesProblem(403).Produces(503);
        Command<HrShiftChoiceCommand, HrShiftChoiceDto>(g.MapPost("/my-shifts/{id:guid}/acknowledgement", (Guid id, HttpContext h) =>
            Run<HrShiftChoiceCommand>(h, "HrShiftAssignmentAcknowledge", OwnShifts, id, null, AcknowledgeShift, ChoiceRepresentation)), "HrAcknowledgeMyShift");
        Command<HrShiftChoiceCommand, HrShiftAttendanceDto>(g.MapPost("/my-shifts/attendance/{id:guid}/statement", (Guid id, HttpContext h) =>
            Run<HrShiftChoiceCommand>(h, "HrShiftAttendanceStatement", OwnShifts, id, null, StateAttendance, ShiftAttendanceRepresentation)), "HrStateMyAttendance");
        Command<HrShiftCaseCreateCommand, HrShiftCaseDto>(g.MapPost("/my-shifts/cases", (Delegate)((HttpContext h) =>
            Run<HrShiftCaseCreateCommand>(h, "HrShiftCaseRequest", OwnShifts, null, null, RequestShiftCase, ShiftCaseRepresentation))), "HrRequestMyShiftCase");
        Command<HrShiftCaseActionCommand, HrShiftCaseDto>(g.MapPost("/my-shifts/cases/{id:guid}/response", (Guid id, HttpContext h) =>
            Run<HrShiftCaseActionCommand>(h, "HrShiftCaseResponse", OwnShifts, id, null, RespondShiftCase, ShiftCaseRepresentation)), "HrRespondMyShiftCase");

        g.MapGet("/shift-rosters/{id:guid}/cases", (Guid id, HttpContext h) => ListShiftCases(id, h)).WithName("HrListShiftCases")
            .WithSummary("Swap requests and reported absences of one plan").Produces<HrListDto<HrShiftCaseDto>>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Command<HrShiftCaseCreateCommand, HrShiftCaseDto>(g.MapPost("/shift-cases", (Delegate)((HttpContext h) =>
            Run<HrShiftCaseCreateCommand>(h, "HrShiftCaseReport", "hr.shift.attendance.capture", null, null, ReportShiftCase, ShiftCaseRepresentation))), "HrReportShiftCase");
        Command<HrShiftCaseActionCommand, HrShiftCaseDto>(g.MapPost("/shift-cases/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrShiftCaseActionCommand>(h, "HrShiftCaseDecision", "hr.shift.roster.approve", id, null, DecideShiftCase, ShiftCaseRepresentation)), "HrDecideShiftCase");
        Command<HrAttendanceImportCommand, HrShiftRosterDto>(g.MapPost("/shift-rosters/{id:guid}/attendance-import", (Guid id, HttpContext h) =>
            Run<HrAttendanceImportCommand>(h, "HrShiftRosterImport", "hr.shift.attendance.capture", id, null, ImportAttendance, ShiftRosterRepresentation, maxBytes: 131072)), "HrImportShiftAttendance");

        g.MapGet("/person-accounts", (HttpContext h, string? employmentId) => ListPersonAccounts(h)).WithName("HrListPersonAccounts")
            .WithSummary("The accounts linked to one person").Produces<HrPersonAccountListDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Command<HrAccountLinkCreateCommand, HrPersonAccountDto>(g.MapPost("/person-accounts", (Delegate)((HttpContext h) =>
            Run<HrAccountLinkCreateCommand>(h, "HrAccountLinkCreate", "hr.person.account.write", null, null, CreateAccountLink, AccountLinkRepresentation))), "HrCreatePersonAccount");
        Command<HrShiftActionCommand, HrPersonAccountDto>(g.MapPost("/person-accounts/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrShiftActionCommand>(h, "HrAccountLinkStatus", "hr.person.account.write", id, null, AccountLinkStatus, AccountLinkRepresentation)), "HrChangePersonAccountStatus");
        Command<HrShiftActionCommand, HrPersonAccountDto>(g.MapPost("/person-accounts/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrShiftActionCommand>(h, "HrAccountLinkDecision", "hr.person.account.approve", id, null, DecideAccountLink, AccountLinkRepresentation)), "HrDecidePersonAccount");
    }

    // The one person an account was confirmed for. Null: no own shifts exist for this account.
    private static Task<Guid?> LinkedPerson(PoseidonDbContext db, Guid account, CancellationToken ct) =>
        db.HrPersonAccounts.AsNoTracking().Where(x => x.AccountId == account && x.State == "Active").Select(x => (Guid?)x.PersonId).SingleOrDefaultAsync(ct);

    // Everybody this account was ever confirmed for. A link that ended takes the own shifts away, but the own person stays the own person for every decision.
    private static Task<Guid[]> OwnPersons(PoseidonDbContext db, Guid account, CancellationToken ct) =>
        db.HrPersonAccounts.AsNoTracking().Where(x => x.AccountId == account && x.ApprovedBy != null).Select(x => x.PersonId).Distinct().ToArrayAsync(ct);
    private static async Task<bool> IsOwn(Ctx c, Guid person) => (await OwnPersons(c.Db, c.Actor.Id, c.Ct)).Contains(person);

    // ---------- Own answers ----------
    private static async Task<Outcome> AcknowledgeShift(Ctx c, Guid? id, Guid? _, HrShiftChoiceCommand cmd)
    {
        var person = await LinkedPerson(c.Db, c.Actor.Id, c.Ct);
        var row = person == null ? null : await c.Db.HrShiftAssignments.SingleOrDefaultAsync(x => x.Id == id && x.PersonId == person && x.State == "Confirmed", c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (!HrShiftCasePolicy.Choices.Contains(cmd.Choice, StringComparer.Ordinal)) errors["choice"] = ["closed_choice_required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.StartAt <= c.Now) return RefuseShift("hr_shift_started");
        // A refusal is an answer for the planner; the person stays assigned until the plan is changed.
        (row.Acknowledgement, row.AcknowledgedAt) = (cmd.Choice, c.Now);
        return Outcome.Ok(row.Id);
    }
    private static async Task<object?> ChoiceRepresentation(Ctx c, Guid id) =>
        await c.Db.HrShiftAssignments.AsNoTracking().Where(x => x.Id == id).Select(x => new HrShiftChoiceDto(x.Id, x.Acknowledgement, x.AcknowledgedAt, x.Version)).SingleOrDefaultAsync(c.Ct);

    private static async Task<Outcome> StateAttendance(Ctx c, Guid? id, Guid? _, HrShiftChoiceCommand cmd)
    {
        var person = await LinkedPerson(c.Db, c.Actor.Id, c.Ct);
        var row = person == null ? null : await c.Db.HrShiftAttendances.SingleOrDefaultAsync(x => x.Id == id && x.PersonId == person, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (!HrShiftCasePolicy.Statements.Contains(cmd.Choice, StringComparer.Ordinal)) errors["choice"] = ["closed_choice_required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Recorded") return Outcome.Fail(409, "invalid_transition");
        if (await PeriodClosed(c.Db, await c.Db.HrShiftAssignments.Where(x => x.Id == row.AssignmentId).Select(x => x.RosterId).SingleAsync(c.Ct), c.Ct)) return RefuseShift("hr_shift_period_closed");
        (row.Statement, row.StatementAt, row.Revision) = (cmd.Choice, c.Now, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    // ---------- Swaps and absences ----------
    private static Dictionary<string, string[]> CaseErrors(HrShiftCaseCreateCommand cmd, string[] kinds)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!kinds.Contains(cmd.Kind, StringComparer.Ordinal)) errors["kind"] = ["closed_kind_required"];
        if (cmd.AssignmentId is null || cmd.AssignmentId == Guid.Empty) errors["assignmentId"] = ["required"];
        if ((cmd.Kind == HrShiftCasePolicy.Swap) == (cmd.CounterAssignmentId is null) || cmd.CounterAssignmentId == Guid.Empty) errors["counterAssignmentId"] = ["required_only_for_swap"];
        if (!HrShiftCasePolicy.ReasonCodes.Contains(cmd.ReasonCode, StringComparer.Ordinal)) errors["reasonCode"] = ["closed_reason_code"];
        return errors;
    }
    // Who is linked to this account is read from the server's own record; the request cannot name a person.
    private static async Task<Outcome> RequestShiftCase(Ctx c, Guid? _, Guid? __, HrShiftCaseCreateCommand cmd) =>
        await LinkedPerson(c.Db, c.Actor.Id, c.Ct) is { } person ? await CreateShiftCase(c, cmd, [HrShiftCasePolicy.Swap, "Unavailable", "Late"], person) : Outcome.Fail(409, "hr_account_not_linked");
    private static Task<Outcome> ReportShiftCase(Ctx c, Guid? _, Guid? __, HrShiftCaseCreateCommand cmd) => CreateShiftCase(c, cmd, HrShiftCasePolicy.Absences, null);

    private static async Task<Outcome> CreateShiftCase(Ctx c, HrShiftCaseCreateCommand cmd, string[] kinds, Guid? self)
    {
        var errors = CaseErrors(cmd, kinds);
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var source = await c.Db.HrShiftAssignments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.AssignmentId && (self == null || x.PersonId == self), c.Ct);
        if (source == null) return Outcome.Fail(404, "resource_not_found");
        if (source.State != "Confirmed") return RefuseShift("hr_shift_not_published");
        if (await PeriodClosed(c.Db, source.RosterId, c.Ct)) return RefuseShift("hr_shift_period_closed");
        HrShiftAssignment? counter = null;
        if (cmd.Kind == HrShiftCasePolicy.Swap)
        {
            // Both shifts are in the same published plan, and the other person is somebody else.
            counter = await c.Db.HrShiftAssignments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.CounterAssignmentId && x.RosterId == source.RosterId && x.State == "Confirmed" && x.PersonId != source.PersonId, c.Ct);
            if (counter == null) return Outcome.Fail(404, "resource_not_found");
            if (source.StartAt <= c.Now || counter.StartAt <= c.Now) return RefuseShift("hr_shift_started");
        }
        else if (HrShiftCasePolicy.ReportRejection(cmd.Kind!, new(source.StartAt, source.EndAt), c.Now) is { } rejected) return RefuseShift(rejected);
        if (await c.Db.HrShiftCases.AnyAsync(x => x.AssignmentId == source.Id && x.Kind == cmd.Kind && HrShiftCasePolicy.OpenStates.Contains(x.State), c.Ct)) return RefuseShift("hr_shift_case_exists");
        var row = new HrShiftCase { TenantId = source.TenantId, Id = Guid.NewGuid(), RosterId = source.RosterId, LegalEntityId = source.LegalEntityId, Kind = cmd.Kind!, AssignmentId = source.Id, EmploymentId = source.EmploymentId,
            PersonId = source.PersonId, CounterAssignmentId = counter?.Id, CounterEmploymentId = counter?.EmploymentId, CounterPersonId = counter?.PersonId, ReasonCode = cmd.ReasonCode!,
            State = counter == null ? "Reported" : "Requested", Authors = [c.ActorId], CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrShiftCases.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveShiftCase(Ctx c, HrShiftCase row, string target)
    {
        StateChange(c, row.LegalEntityId, "ShiftCase", row.Id, row.State, target, HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> RespondShiftCase(Ctx c, Guid? id, Guid? _, HrShiftCaseActionCommand cmd)
    {
        var person = await LinkedPerson(c.Db, c.Actor.Id, c.Ct);
        var row = person == null ? null : await c.Db.HrShiftCases.SingleOrDefaultAsync(x => x.Id == id && (x.PersonId == person || x.CounterPersonId == person), c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, null, [], "Accept", "Decline", "Cancel") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!OwnCaseActions(row, person!.Value, c.ActorId).Contains(cmd.Action!)) return Outcome.Fail(409, "invalid_transition");
        if (cmd.Action == "Accept") row.Authors = HrAuthorship.Add(row.Authors, c.ActorId);
        return MoveShiftCase(c, row, cmd.Action switch { "Accept" => "Accepted", "Decline" => "Declined", _ => "Cancelled" });
    }
    private static string[] OwnCaseActions(HrShiftCase x, Guid person, string actor) => Actions((x.CounterPersonId == person && x.State == "Requested", "Accept"), (x.CounterPersonId == person && (x.State is "Requested" or "Accepted"), "Decline"),
        (x.PersonId == person && x.CreatedBy == actor && HrShiftCasePolicy.OpenStates.Contains(x.State), "Cancel"));

    // A confirmed absence can be taken back by a second person, so that the attendance of the same shift can be verified instead.
    private static string[] CaseDecisions(HrShiftCase x) => x.State switch { "Accepted" => ["Apply", "Reject"], "Requested" => ["Reject"], "Reported" => ["Confirm", "Return"], "Confirmed" => ["Return"], _ => [] };
    // Nobody decides who asked, agreed or reported, and nobody decides about the own shift.
    private static bool MayDecide(HrShiftCase x, string actor, Guid[] own) => HrAuthorship.Independent(x.Authors, actor) && !own.Contains(x.PersonId) && (x.CounterPersonId is not { } counter || !own.Contains(counter));

    private static async Task<Outcome> DecideShiftCase(Ctx c, Guid? id, Guid? _, HrShiftCaseActionCommand cmd)
    {
        if (DecisionDenied(c, "hr.shift.roster.approve") is { } denied) return denied;
        var row = await c.Db.HrShiftCases.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, null, [], "Apply", "Reject", "Confirm", "Return") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!CaseDecisions(row).Contains(cmd.Action!)) return Outcome.Fail(409, "invalid_transition");
        if (!MayDecide(row, c.ActorId, await OwnPersons(c.Db, c.Actor.Id, c.Ct))) return RefuseShift("separation_of_duties");
        if (row.State == "Confirmed" && await PeriodClosed(c.Db, row.RosterId, c.Ct)) return RefuseShift("hr_shift_period_closed");
        if (cmd.Action is "Apply" or "Confirm")
        {
            if (await PeriodClosed(c.Db, row.RosterId, c.Ct)) return RefuseShift("hr_shift_period_closed");
            if ((cmd.Action == "Apply" ? await ApplySwap(c, row) : await AbsenceContradicted(c, row)) is { } refused) return refused;
        }
        (row.DecidedBy, row.DecidedAt) = (c.ActorId, c.Now);
        return MoveShiftCase(c, row, cmd.Action switch { "Apply" => "Applied", "Reject" => "Rejected", "Confirm" => "Confirmed", _ => "Returned" });
    }
    // A person with a recorded attendance did come; one of the two records is corrected first.
    private static async Task<Outcome?> AbsenceContradicted(Ctx c, HrShiftCase row)
    {
        var origin = await c.Db.HrShiftAssignments.Where(x => x.Id == row.AssignmentId).Select(x => x.OriginId).SingleAsync(c.Ct);
        return row.Kind is "NoShow" or "Unavailable" && await c.Db.HrShiftAttendances.AnyAsync(x => x.OriginId == origin && x.State != "Annulled" && x.State != "Superseded", c.Ct) ? RefuseShift("hr_attendance_exists") : null;
    }

    // The same rules as a publication, for the two people only. The old assignments stay as history and two new ones take their place together.
    private static async Task<Outcome?> ApplySwap(Ctx c, HrShiftCase row)
    {
        var roster = await c.Db.HrShiftRosters.SingleAsync(x => x.Id == row.RosterId, c.Ct);
        Guid[] ids = [row.AssignmentId, row.CounterAssignmentId!.Value];
        var pair = await c.Db.HrShiftAssignments.Where(x => ids.Contains(x.Id)).ToArrayAsync(c.Ct);
        if (roster.State != "Published" || pair.Length != 2 || pair.Any(x => x.State != "Confirmed")) return RefuseShift("hr_shift_case_stale");
        if (pair.Any(x => x.StartAt <= c.Now)) return RefuseShift("hr_shift_started");
        // An open draft still has the old people and would undo the swap when it is published.
        if (await c.Db.HrShiftRosters.AnyAsync(x => x.SeriesId == roster.SeriesId && (x.State == "Draft" || x.State == "InReview"), c.Ct)) return RefuseShift("hr_shift_revision_open");
        var (a, b) = (pair.Single(x => x.Id == row.AssignmentId), pair.Single(x => x.Id == row.CounterAssignmentId));
        HrShiftAssignment Takes(HrShiftAssignment shift, HrShiftAssignment person)
        {
            var id = Guid.NewGuid();
            return new() { TenantId = shift.TenantId, Id = id, OriginId = id, RosterId = shift.RosterId, ShiftId = shift.ShiftId, LegalEntityId = shift.LegalEntityId, StartAt = shift.StartAt, EndAt = shift.EndAt,
                EmploymentId = person.EmploymentId, PersonId = person.PersonId, State = "Confirmed", Acknowledgement = "Accepted", AcknowledgedAt = c.Now };
        }
        HrShiftAssignment[] next = [Takes(a, b), Takes(b, a)];
        var rest = await c.Db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == roster.Id && x.State == "Confirmed" && !ids.Contains(x.Id) && (x.PersonId == a.PersonId || x.PersonId == b.PersonId) && x.EndAt > c.Now).ToArrayAsync(c.Ct);
        if (rest.Any(x => x.ShiftId == a.ShiftId && x.PersonId == b.PersonId || x.ShiftId == b.ShiftId && x.PersonId == a.PersonId)) return RefuseShift("hr_shift_duplicate");
        HrShiftAssignment[] after = [.. rest, .. next];
        var employments = await c.Db.Employments.AsNoTracking().Where(x => x.Id == a.EmploymentId || x.Id == b.EmploymentId).ToDictionaryAsync(x => x.Id, c.Ct);
        var refused = HrShiftPolicy.PlanRejection([.. after.Select(x => x.ShiftId).Distinct().Select(x => new HrShiftPolicy.Shift(x, 0))], [.. after.Select(x => {
                var (window, job) = (new HrPeriod(x.StartAt, x.EndAt), employments[x.EmploymentId]);
                return new HrShiftPolicy.Assignment(x.ShiftId, x.OriginId, x.PersonId, window, x.StartAt <= c.Now || job.State == "Active" && new HrPeriod(job.StartAt, job.EndAt).Covers(window));
            })], [.. rest.Select(x => new HrShiftPolicy.InForce(x.OriginId, new(x.StartAt, x.EndAt), false))], (await Busy(c.Db, roster, after, c.Ct)).Where(x => x.Blocks).ToLookup(x => x.PersonId, x => x.Window), c.Now);
        if (refused != null) return RefuseShift(refused);
        // The plan keeps the setting it was published with; the swap is checked with the same one.
        var rule = (await ApprovedRules<HrWorkTimeContent>(c.Db, roster.LegalEntityId, "WorkTime", c.Ct)).SingleOrDefault(x => x.Id == roster.WorkTimeRuleId);
        if (rule != null && HrWorkTimePolicy.Violations(rule.Content, await PlannedWork(c.Db, roster, after, c.Now, c.Ct)).Length > 0) return RefuseShift("hr_work_time_violation");
        foreach (var old in pair) old.State = "Swapped";
        roster.Revision = checked(roster.Revision + 1);
        await c.Db.SaveChangesAsync(c.Ct); // the old assignments leave before the new ones enter the overlap constraint
        c.Db.HrShiftAssignments.AddRange(next);
        return null;
    }

    private static async Task<HrShiftCaseDto[]> ShiftCases(HttpContext h, TrustedActor a, HrShiftCase[] rows, Guid? self, CancellationToken ct)
    {
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var (assignments, rosters) = (rows.SelectMany(x => new[] { x.AssignmentId, x.CounterAssignmentId ?? x.AssignmentId }).Distinct().ToArray(), rows.Select(x => x.RosterId).Distinct().ToArray());
        var zones = await db.HrShiftRosters.AsNoTracking().Where(x => rosters.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.ZoneId, ct);
        var facts = await db.HrShiftAssignments.AsNoTracking().Where(x => assignments.Contains(x.Id)).Join(db.HrShifts.AsNoTracking(), x => x.ShiftId, s => s.Id, (x, s) => new { x.Id, x.PersonId, x.EmploymentId, s.WorkDate, s.TemplateId, x.StartAt, x.EndAt })
            .Join(db.HrShiftTemplates.AsNoTracking(), x => x.TemplateId, t => t.Id, (x, t) => new { x.Id, x.PersonId, x.EmploymentId, x.WorkDate, x.StartAt, x.EndAt, t.Name })
            .Join(db.Employments.AsNoTracking(), x => x.EmploymentId, e => e.Id, (x, e) => new { x.Id, x.PersonId, x.WorkDate, x.StartAt, x.EndAt, x.Name, e.EmployeeNo }).ToDictionaryAsync(x => x.Id, ct);
        var labels = await Labels(h, a, facts.Values.Select(x => x.PersonId));
        HrShiftCaseSideDto Side(Guid id) { var x = facts[id]; return new(id, x.EmployeeNo, labels.GetValueOrDefault(x.PersonId), x.Name, Day(x.WorkDate), x.StartAt, x.EndAt); }
        var decides = self == null && Decides(h, a, "hr.shift.roster.approve"); var own = decides ? await OwnPersons(db, a.Id, ct) : [];
        return rows.Select(x => new HrShiftCaseDto(x.Id, x.RosterId, x.Kind, Side(x.AssignmentId), x.CounterAssignmentId is { } counter ? Side(counter) : null, self == null || x.PersonId == self ? x.ReasonCode : null, x.State,
            zones[x.RosterId], x.CreatedAt, x.DecidedAt, x.Revision, x.Version, self is { } person ? OwnCaseActions(x, person, a.Id.ToString()) : decides && MayDecide(x, a.Id.ToString(), own) ? CaseDecisions(x) : [])).ToArray();
    }
    // After an own command the answer is the own view; a planner's command answers with the planner's view.
    private static async Task<object?> ShiftCaseRepresentation(Ctx c, Guid id)
    {
        if (await c.Db.HrShiftCases.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is not { } row) return null;
        var self = c.Http.Request.Path.StartsWithSegments("/api/v1/hr/my-shifts") ? await LinkedPerson(c.Db, c.Actor.Id, c.Ct) ?? Guid.Empty : (Guid?)null;
        return (await ShiftCases(c.Http, c.Actor, [row], self, c.Ct))[0];
    }
    private static async Task<IResult> ListShiftCases(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.shift.roster.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var series = await db.HrShiftRosters.AsNoTracking().Where(x => x.Id == id).Select(x => (Guid?)x.SeriesId).SingleOrDefaultAsync(ct);
        if (series == null) return await Found(h, null, id);
        var rows = await db.HrShiftCases.AsNoTracking().Where(x => db.HrShiftRosters.Any(r => r.Id == x.RosterId && r.SeriesId == series)).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        return await Found(h, new HrListDto<HrShiftCaseDto>(await ShiftCases(h, actor!, rows.Take(LeavePage).ToArray(), null, ct), rows.Length > LeavePage), id);
    }

    private static async Task<IResult> GetMyShifts(HttpContext h)
    {
        var (actor, denied) = await Reader(h, OwnShifts); if (denied != null) return denied;
        var (db, ct, a, now) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, actor!, Clock(h));
        var person = await LinkedPerson(db, a.Id, ct);
        if (person is not { } self) return await Found(h, new HrMyShiftsDto(false, [], [], []), Guid.Empty);
        var since = now.AddDays(-45);
        var rows = await db.HrShiftAssignments.AsNoTracking().Where(x => x.PersonId == self && x.State == "Confirmed" && x.EndAt > since).OrderBy(x => x.StartAt).ThenBy(x => x.Id).Take(300)
            .Join(db.HrShifts.AsNoTracking(), x => x.ShiftId, s => s.Id, (x, s) => new { Row = x, s.WorkDate, s.TemplateId }).Join(db.HrShiftTemplates.AsNoTracking(), x => x.TemplateId, t => t.Id, (x, t) => new { x.Row, x.WorkDate, t.Name, t.BreakMinutes }).ToArrayAsync(ct);
        var (rosterIds, origins) = (rows.Select(x => x.Row.RosterId).Distinct().ToArray(), rows.Select(x => x.Row.OriginId).ToArray());
        var rosters = await db.HrShiftRosters.AsNoTracking().Where(x => rosterIds.Contains(x.Id)).Join(db.Companies.AsNoTracking(), r => r.LegalEntityId, k => k.Id, (r, k) => new { r.Id, r.ZoneId, r.ClosingState, k.Name }).ToDictionaryAsync(x => x.Id, ct);
        var facts = (await db.HrShiftAttendances.AsNoTracking().Where(x => origins.Contains(x.OriginId) && x.State != "Annulled" && x.State != "Superseded").ToArrayAsync(ct)).ToLookup(x => x.OriginId);
        var cases = await db.HrShiftCases.AsNoTracking().Where(x => x.PersonId == self || x.CounterPersonId == self).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(100).ToArrayAsync(ct);
        var write = a.HasWriteAttribution;
        var shifts = rows.OrderBy(x => x.Row.StartAt).Select(x => {
            var (row, roster, fact) = (x.Row, rosters[x.Row.RosterId], facts[x.Row.OriginId].OrderBy(f => f.State == "Verified").FirstOrDefault());
            bool Open(string kind) => cases.Any(k => k.AssignmentId == row.Id && k.Kind == kind && HrShiftCasePolicy.OpenStates.Contains(k.State));
            var editable = write && roster.ClosingState != "Closed";
            return new HrMyShiftDto(row.Id, row.RosterId, roster.Name, roster.ZoneId, x.Name, Day(x.WorkDate), row.StartAt, row.EndAt, x.BreakMinutes, row.Acknowledgement,
                fact == null ? null : ShiftAttendanceDto(h, a, fact) with { AllowedActions = Actions((editable && fact.State == "Recorded", "State")) }, row.Version,
                Actions((editable && row.StartAt > now, "Acknowledge"), (editable && row.StartAt > now && !Open(HrShiftCasePolicy.Swap), HrShiftCasePolicy.Swap),
                    (editable && row.EndAt > now && !Open("Unavailable"), "Unavailable"), (editable && row.StartAt <= now && !Open("Late"), "Late")));
        }).ToArray();
        var future = rows.Where(x => x.Row.StartAt > now).Select(x => x.Row.RosterId).Distinct().ToArray();
        var others = await db.HrShiftAssignments.AsNoTracking().Where(x => future.Contains(x.RosterId) && x.State == "Confirmed" && x.PersonId != self && x.StartAt > now).OrderBy(x => x.StartAt).ThenBy(x => x.Id).Take(500)
            .Join(db.HrShifts.AsNoTracking(), x => x.ShiftId, s => s.Id, (x, s) => new { Row = x, s.WorkDate, s.TemplateId }).Join(db.HrShiftTemplates.AsNoTracking(), x => x.TemplateId, t => t.Id, (x, t) => new { x.Row, x.WorkDate, t.Name })
            .Join(db.Employments.AsNoTracking(), x => x.Row.EmploymentId, e => e.Id, (x, e) => new { x.Row, x.WorkDate, x.Name, e.EmployeeNo }).ToArrayAsync(ct);
        var labels = await Labels(h, a, others.Select(x => x.Row.PersonId));
        return await Found(h, new HrMyShiftsDto(true, shifts, await ShiftCases(h, a, cases, self, ct), others.OrderBy(x => x.Row.StartAt).ThenBy(x => x.EmployeeNo, StringComparer.Ordinal)
            .Select(x => new HrSwapOptionDto(x.Row.Id, x.Row.RosterId, x.EmployeeNo, labels.GetValueOrDefault(x.Row.PersonId), x.Name, Day(x.WorkDate), x.Row.StartAt, x.Row.EndAt)).ToArray()), self);
    }

    // ---------- Attendance from a file ----------
    // Every line is checked against the published plan. One wrong line refuses the whole file, so a file is never half stored. The stored rows wait for
    // another person exactly like typed ones; the file itself is not kept.
    private static async Task<Outcome> ImportAttendance(Ctx c, Guid? id, Guid? _, HrAttendanceImportCommand cmd)
    {
        var roster = await c.Db.HrShiftRosters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (roster == null) return Outcome.Fail(404, "resource_not_found");
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!HrLeavePolicy.ValidReference(cmd.SourceRef)) errors["sourceRef"] = ["reference_code_required"];
        if (string.IsNullOrWhiteSpace(cmd.Csv)) errors["csv"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (roster.State != "Published") return RefuseShift("hr_shift_not_published");
        if (await PeriodClosed(c.Db, roster.Id, c.Ct)) return RefuseShift("hr_shift_period_closed");
        var (lines, parsed) = HrAttendanceImportPolicy.Parse(cmd.Csv, roster.ZoneId); var found = parsed.ToList();
        var plans = await c.Db.HrShiftAssignments.AsNoTracking().Where(x => x.RosterId == roster.Id && x.State == "Confirmed")
            .Join(c.Db.Employments.AsNoTracking(), x => x.EmploymentId, e => e.Id, (x, e) => new { Row = x, e.EmployeeNo }).Join(c.Db.HrShifts.AsNoTracking(), x => x.Row.ShiftId, s => s.Id, (x, s) => new { x.Row, x.EmployeeNo, s.WorkDate, s.TemplateId })
            .Join(c.Db.HrShiftTemplates.AsNoTracking(), x => x.TemplateId, t => t.Id, (x, t) => new { x.Row, x.EmployeeNo, x.WorkDate, t.Code }).ToArrayAsync(c.Ct);
        var byKey = plans.ToLookup(x => (x.EmployeeNo, x.WorkDate, x.Code), x => x.Row);
        var origins = plans.Select(x => x.Row.OriginId).ToArray();
        var known = (await c.Db.HrShiftAttendances.Where(x => origins.Contains(x.OriginId) && x.State != "Annulled").Select(x => x.OriginId).ToArrayAsync(c.Ct)).ToHashSet();
        foreach (var line in lines)
        {
            var plan = byKey[(line.EmployeeNo, line.WorkDate, line.ShiftCode)].ToArray();
            var refused = plan.Length != 1 ? "assignment_unknown" : HrShiftAttendancePolicy.Validate(line.From, line.To, "Import", cmd.SourceRef, c.Now, line.BreakMinutes).Count > 0 ? "value_invalid" :
                !HrShiftAttendancePolicy.Near(new(plan[0].StartAt, plan[0].EndAt), line.From) ? "outside_shift" : !known.Add(plan[0].OriginId) ? "record_exists" : null;
            if (refused != null) { found.Add($"{line.Number}:{refused}"); continue; }
            c.Db.HrShiftAttendances.Add(new() { TenantId = roster.TenantId, Id = Guid.NewGuid(), AssignmentId = plan[0].Id, OriginId = plan[0].OriginId, EmploymentId = plan[0].EmploymentId, PersonId = plan[0].PersonId,
                LegalEntityId = plan[0].LegalEntityId, ActualFrom = line.From, ActualTo = line.To, BreakMinutes = line.BreakMinutes, SourceKind = "Import", SourceRef = cmd.SourceRef!, Authors = [c.ActorId], RecordedBy = c.ActorId, RecordedAt = c.Now });
        }
        return found.Count > 0 ? Outcome.Fail(400, "hr_attendance_import_invalid", new(StringComparer.Ordinal) { ["lines"] = found.OrderBy(x => int.Parse(x[..x.IndexOf(':')], System.Globalization.CultureInfo.InvariantCulture)).Take(50).ToArray() }) : Outcome.Ok(roster.Id);
    }

    // ---------- Person and account ----------
    private static HrAccountOptionDto[] HumanAccounts(HttpContext h, Guid tenant) => ManagementReviewEndpoints.People(h, tenant).Select(x => new HrAccountOptionDto(x.Id, [.. x.Roles])).ToArray();
    private static async Task<Outcome> CreateAccountLink(Ctx c, Guid? _, Guid? __, HrAccountLinkCreateCommand cmd)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (cmd.AccountId is null || cmd.AccountId == Guid.Empty) errors["accountId"] = ["human_account_required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        // NP-02 safety QA8, finding 2: a link to an ended employment is a historical link (Historical); otherwise the employment is active and the account a human account in use.
        var historical = employment?.State == HistoricalEmployment;
        if (!(historical ? await FormerHumanAccount(c.Http, c.Db, c.Actor.TenantId, cmd.AccountId!.Value, c.Ct) : HumanAccounts(c.Http, c.Actor.TenantId).Any(x => x.Id == cmd.AccountId)))
            return Outcome.Fail(400, "validation_failed", new(StringComparer.Ordinal) { ["accountId"] = ["human_account_required"] });
        if (employment == null) return Outcome.Fail(404, "resource_not_found");
        if (employment.State != "Active" && !historical) return Outcome.Fail(409, "hr_employment_not_active");
        if (await c.Db.HrPersonAccounts.AnyAsync(x => (x.PersonId == employment.PersonId || x.AccountId == cmd.AccountId) && (x.State == "Proposed" || x.State == "Active"), c.Ct)) return Outcome.Fail(409, "hr_account_link_exists");
        var row = new HrPersonAccount { TenantId = employment.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId, AccountId = cmd.AccountId!.Value,
            Authors = [c.ActorId], CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrPersonAccounts.Add(row);
        return Outcome.Ok(row.Id);
    }
    private static Outcome MoveAccountLink(Ctx c, HrPersonAccount row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "AccountLink", row.Id, row.State, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> AccountLinkStatus(Ctx c, Guid? id, Guid? _, HrShiftActionCommand cmd)
    {
        var row = await c.Db.HrPersonAccounts.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Cancel", "End"]) is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != (cmd.Action == "Cancel" ? "Proposed" : "Active")) return Outcome.Fail(409, "invalid_transition");
        // The link is what keeps the account away from decisions about its own person, so the account never ends it itself.
        if (cmd.Action == "End" && row.AccountId == c.Actor.Id) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "End") (row.EndedBy, row.EndedAt) = (c.ActorId, c.Now);
        return MoveAccountLink(c, row, cmd.Action == "Cancel" ? "Cancelled" : "Ended", cmd.ReasonCode);
    }
    private static bool MayConfirm(HrPersonAccount x, Guid actor) => HrAuthorship.Independent(x.Authors, actor.ToString()) && x.AccountId != actor;
    // NP-01/02 safety QA6: a link is what tells two accounts of one human apart in every second-person step, so its approval compares persons, never only accounts.
    // The approver needs an active link of its own (person_link_required_to_decide); it is never the person being linked, nor a person the linked account was ever linked to,
    // and every proposing account must be resolved to a person other than the approver's (writer_person_link_required / separation_of_duties; PersonAccounts.Distinct).
    // Bootstrap: with no linked HR approver in a tenant nobody approves through this API; the first approver link is an operator step outside the API (NP-02.md), never one person alone.
    private static async Task<string?> ApprovalRefusal(PoseidonDbContext db, HrPersonAccount x, Guid actor, CancellationToken ct)
    {
        if (!MayConfirm(x, actor)) return PersonAccounts.SamePerson;
        var proposers = x.Authors.Select(a => Guid.TryParse(a, out var id) ? (Guid?)id : null).ToArray();
        if (proposers.Length == 0 || proposers.Contains(null)) return await PersonAccounts.Linked(db, actor, ct) ? PersonAccounts.WriterLinkRequired : PersonAccounts.LinkRequired;
        var refusal = await PersonAccounts.Distinct(db, actor, proposers, ct);
        if (refusal is not (null or PersonAccounts.WriterLinkRequired)) return refusal;
        if ((await PersonAccounts.Persons(db, actor, ct)).Contains(x.PersonId) || await PersonAccounts.Same(db, actor, [x.AccountId], ct)) return PersonAccounts.SamePerson;
        return refusal;
    }
    private static async Task<Outcome> DecideAccountLink(Ctx c, Guid? id, Guid? _, HrShiftActionCommand cmd)
    {
        var row = await c.Db.HrPersonAccounts.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Refuse"], "Approve") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Proposed") return Outcome.Fail(409, "invalid_transition");
        // Neither the person who stated the link nor the account itself confirms it.
        if (!MayConfirm(row, c.Actor.Id)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "Refuse") return MoveAccountLink(c, row, "Cancelled", cmd.ReasonCode);
        if (await ApprovalRefusal(c.Db, row, c.Actor.Id, c.Ct) is { } refusal) return Outcome.Fail(PersonAccounts.Status(refusal), refusal == PersonAccounts.SamePerson ? "separation_of_duties" : refusal);
        if (await c.Db.Employments.AsNoTracking().AnyAsync(e => e.Id == row.EmploymentId && e.State == HistoricalEmployment, c.Ct))
        {
            // NP-02 safety QA8, finding 2: the employment has ended, so the approved link is born Ended: it tells who the account was, never grants a right.
            if (!await FormerHumanAccount(c.Http, c.Db, c.Actor.TenantId, row.AccountId, c.Ct)) return Outcome.Fail(409, "hr_account_unavailable");
            (row.ApprovedBy, row.ApprovedAt, row.EndedBy, row.EndedAt) = (c.ActorId, c.Now, c.ActorId, c.Now);
            return MoveAccountLink(c, row, "Ended", null);
        }
        if (!HumanAccounts(c.Http, c.Actor.TenantId).Any(x => x.Id == row.AccountId)) return Outcome.Fail(409, "hr_account_unavailable");
        (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        return MoveAccountLink(c, row, "Active", null);
    }
    // NP-02 safety QA8, finding 2: historical links. A reporter, uploader or writer whose account was never linked and who has since left (the employment ended) is UNKNOWN
    // to every second-person step and would hold an investigation approval or closure forever. HR proposes a link of that account to the ended employment of the person
    // (one HR person) and another linked person approves it (ApprovalRefusal: an active link of the approver, the proposer resolved to another person, never the person
    // linked nor any person of the linked account). The approved link is Ended from birth: PersonAccounts resolves the account to the person for identification
    // (ended links count), while every right that needs an active link (Linked, own shifts, appraisal access) stays closed. There is no single-person route.
    internal const string HistoricalEmployment = "Ended";
    // A human account of the tenant that may no longer be in use: a human account in use, an account of type Human in the account register, or an operator
    // membership of the tenant declared Human. Who the holder was is the HR proposer's statement, checked by the second person.
    private static async Task<bool> FormerHumanAccount(HttpContext h, PoseidonDbContext db, Guid tenant, Guid account, CancellationToken ct) =>
        account != Guid.Empty && (HumanAccounts(h, tenant).Any(x => x.Id == account) ||
            h.RequestServices.GetRequiredService<FederationSettings>().Memberships.Any(m => m.TenantId == tenant && m.ActorId == account && m.ActorKind == "Human") ||
            await db.UserAccounts.AsNoTracking().AnyAsync(u => u.Id == account && u.AccountType == "Human", ct));
    private static async Task<HrPersonAccountDto> AccountLinkDto(HttpContext h, PoseidonDbContext db, TrustedActor a, HrPersonAccount x, HrAccountOptionDto[] accounts, CancellationToken ct)
    {
        var (write, decides) = (Writes(a, "hr.person.account.write"), Decides(h, a, "hr.person.account.approve") && MayConfirm(x, a.Id));
        var approves = decides && x.State == "Proposed" && await ApprovalRefusal(db, x, a.Id, ct) == null;
        return new(x.Id, x.EmploymentId, x.PersonId, x.AccountId, accounts.SingleOrDefault(o => o.Id == x.AccountId)?.Roles ?? [], x.State, x.CreatedAt, x.ApprovedAt, x.EndedAt, x.Revision, x.Version,
            Actions((approves, "Approve"), (decides && x.State == "Proposed", "Refuse"), (write && x.State == "Proposed", "Cancel"), (write && x.State == "Active" && x.AccountId != a.Id, "End")));
    }
    private static async Task<object?> AccountLinkRepresentation(Ctx c, Guid id) =>
        await c.Db.HrPersonAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? await AccountLinkDto(c.Http, c.Db, c.Actor, row, HumanAccounts(c.Http, c.Actor.TenantId), c.Ct) : null;
    private static async Task<IResult> ListPersonAccounts(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.employment.read"); if (denied != null) return denied;
        if (!Filters(h, ["employmentId"], out var f) || !f.TryGetValue("employmentId", out var employmentId)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct, a) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, actor!);
        var employment = await db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == employmentId, ct);
        if (employment == null) return await Found(h, null, employmentId);
        var rows = await db.HrPersonAccounts.AsNoTracking().Where(x => x.PersonId == employment.PersonId).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(50).ToArrayAsync(ct);
        var accounts = HumanAccounts(h, a.TenantId);
        var link = Writes(a, "hr.person.account.write") && employment.State == "Active" && !rows.Any(x => x.State is "Proposed" or "Active");
        var items = new List<HrPersonAccountDto>(); foreach (var x in rows) items.Add(await AccountLinkDto(h, db, a, x, accounts, ct));
        return await Found(h, new HrPersonAccountListDto([.. items], link ? accounts : [], link), employmentId);
    }
}
