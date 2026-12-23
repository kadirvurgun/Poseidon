using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OPEN-HR / 52.01 Rev6 (paragraph:206-211, 313-318). A dated place inside the own company, the company's own checklist for a move or an end, and the
// contracts that need a person soon. A place or a checklist gives no account, role or permission and changes no crew duty.
// Department is null for a reader without the organization right.
public sealed record HrPlacementDto(Guid Id, Guid EmploymentId, Guid PersonId, Guid LegalEntityId, string EmployeeNo, Guid DepartmentId, string? DepartmentName, string PositionTitle, string DepartmentRole,
    Guid? ManagerEmploymentId, string? ManagerEmployeeNo, HrPersonLabelDto? Manager, bool ManagerLeft, string EffectiveFrom, string? EffectiveTo, string? Phase, string? SourceRef, string State,
    DateTimeOffset? SubmittedAt, DateTimeOffset? ApprovedAt, long Revision, uint Version, string[] AllowedActions, HrPersonLabelDto? Person = null, HrStateChangeDto[]? StateChanges = null);
public sealed record HrChecklistRuleDto(Guid Id, string Code, string Name, int RevisionNo);
public sealed record HrChecklistStepDto(int Number, string Title, string Category, bool Required, string State, string? Reference, DateTimeOffset? At, string[] AllowedActions);
public sealed record HrChecklistDto(Guid Id, string Process, Guid SubjectId, HrChecklistRuleDto Rule, HrChecklistStepDto[] Steps, bool Settled, DateTimeOffset CreatedAt, long Revision, uint Version);
// Rule is the setting in force today; null means that the company entered none, so nothing is asked and nothing counts as settled.
public sealed record HrChecklistViewDto(HrChecklistRuleDto? Rule, HrChecklistDto? Checklist, string[] AllowedActions);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrPlacementCreateCommand(Guid? EmploymentId, Guid? DepartmentId, string? PositionTitle, string? DepartmentRole, Guid? ManagerEmploymentId, string? EffectiveFrom, string? SourceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrPlacementUpdateCommand(uint? ExpectedVersion, Guid? DepartmentId, string? PositionTitle, string? DepartmentRole, Guid? ManagerEmploymentId, string? EffectiveFrom, string? SourceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrChecklistStartCommand(string? Process, Guid? SubjectId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrChecklistStepCommand(uint? ExpectedVersion, int? Number, string? Action, string? Reference);

public static partial class HrEndpoints
{
    private static void MapPlacements(RouteGroupBuilder g)
    {
        g.MapGet("/placements", (HttpContext h, string? legalEntityId, string? employmentId, string? state) => ListPlacements(h)).WithName("HrListPlacements")
            .WithSummary("Departments, positions and managers of people with their periods").Produces<HrListDto<HrPlacementDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/contract-attention", (HttpContext h, string? legalEntityId) => ListContractAttention(h)).WithName("HrListContractAttention")
            .WithSummary("Approved contracts that end soon, have ended or have no notice days").Produces<HrListDto<HrContractDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        g.MapGet("/checklists", (HttpContext h, string? process, string? subjectId) => GetChecklist(h)).WithName("HrGetChecklist")
            .WithSummary("Company checklist of one leaving plan, transfer or place").Produces<HrChecklistViewDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);

        Command<HrPlacementCreateCommand, HrPlacementDto>(g.MapPost("/placements", (Delegate)((HttpContext h) =>
            Run<HrPlacementCreateCommand>(h, "HrPlacementCreate", "hr.employment.write", null, null, CreatePlacement, PlacementRepresentation))), "HrCreatePlacement");
        Command<HrPlacementUpdateCommand, HrPlacementDto>(g.MapPut("/placements/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrPlacementUpdateCommand>(h, "HrPlacementUpdate", "hr.employment.write", id, null, UpdatePlacement, PlacementRepresentation)), "HrUpdatePlacement");
        Command<HrDecisionCommand, HrPlacementDto>(g.MapPost("/placements/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrPlacementStatus", "hr.employment.write", id, null, PlacementStatus, PlacementRepresentation)), "HrChangePlacementStatus");
        Command<HrDecisionCommand, HrPlacementDto>(g.MapPost("/placements/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrDecisionCommand>(h, "HrPlacementDecision", "hr.employment.approve", id, null, DecidePlacement, PlacementRepresentation)), "HrDecidePlacement");
        Command<HrChecklistStartCommand, HrChecklistDto>(g.MapPost("/checklists", (Delegate)((HttpContext h) =>
            Run<HrChecklistStartCommand>(h, "HrChecklistStart", "hr.employment.write", null, null, StartChecklist, ChecklistRepresentation))), "HrStartChecklist");
        Command<HrChecklistStepCommand, HrChecklistDto>(g.MapPost("/checklists/{id:guid}/steps", (Guid id, HttpContext h) =>
            Run<HrChecklistStepCommand>(h, "HrChecklistStep", "hr.employment.write", id, null, MoveChecklistStep, ChecklistRepresentation)), "HrRecordChecklistStep");
    }

    // ---------- Place inside the company ----------
    private static async Task<HrPlacementPolicy.Row[]> ApprovedPlacements(PoseidonDbContext db, Guid company, CancellationToken ct) =>
        (await db.HrPlacements.AsNoTracking().Where(x => x.LegalEntityId == company && x.State == "Approved").ToArrayAsync(ct))
            .Select(x => new HrPlacementPolicy.Row(x.Id, x.EmploymentId, x.DepartmentId, x.DepartmentRole, x.ManagerEmploymentId, x.EffectiveFrom, x.EffectiveTo)).ToArray();
    private static async Task<string> CompanyZone(PoseidonDbContext db, Guid company, CancellationToken ct) =>
        await db.Companies.AsNoTracking().Where(x => x.Id == company).Select(x => x.HrTimeZone).SingleAsync(ct) ?? "UTC";
    private static DateOnly? LastDay(DateTimeOffset? end, string zone) => end is { } at ? HrContractPolicy.Day(at.AddTicks(-1), zone) : null;
    // The end of an employment, or the end that another person already approved in a leaving plan.
    private static async Task<Dictionary<Guid, DateOnly>> LastDays(PoseidonDbContext db, Guid[] employments, string zone, CancellationToken ct)
    {
        var planned = await db.HrExitPlans.AsNoTracking().Where(x => employments.Contains(x.EmploymentId) && x.State == "Approved").ToDictionaryAsync(x => x.EmploymentId, x => x.EndAt, ct);
        return (await db.Employments.AsNoTracking().Where(x => employments.Contains(x.Id)).Select(x => new { x.Id, x.EndAt }).ToArrayAsync(ct))
            .Select(x => (x.Id, End: planned.TryGetValue(x.Id, out var end) ? end : x.EndAt)).Where(x => x.End != null).ToDictionary(x => x.Id, x => LastDay(x.End, zone)!.Value);
    }

    // The same checks for saving, sending and approving, so that a later change of a department or a manager is noticed.
    private static async Task<string?> PlacementRejection(Ctx c, Employment employment, HrPlacement row)
    {
        var zone = await CompanyZone(c.Db, employment.LegalEntityId, c.Ct);
        if (employment.State is not ("Draft" or "Active")) return "hr_employment_not_active";
        if (row.EffectiveFrom < HrContractPolicy.Day(employment.StartAt, zone) || LastDay(employment.EndAt, zone) < row.EffectiveFrom) return "hr_period_outside_employment";
        if (!await c.Db.HrDepartments.AnyAsync(x => x.Id == row.DepartmentId && x.LegalEntityId == employment.LegalEntityId && x.State == "Active", c.Ct)) return "hr_department_not_active";
        var approved = await ApprovedPlacements(c.Db, employment.LegalEntityId, c.Ct);
        if (HrPlacementPolicy.StartRejection(approved.Where(x => x.EmploymentId == employment.Id && x.To == null).Select(x => (DateOnly?)x.From).SingleOrDefault(), row.EffectiveFrom) is { } early) return early;
        if (row.ManagerEmploymentId is { } manager)
        {
            if (manager == employment.Id) return "hr_placement_manager_circular";
            var other = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == manager && x.LegalEntityId == employment.LegalEntityId, c.Ct);
            if (other is not { State: "Active" } || LastDay(other.EndAt, zone) < row.EffectiveFrom) return "hr_placement_manager_unavailable";
            if (HrPlacementPolicy.Circular(approved, employment.Id, manager, row.EffectiveFrom)) return "hr_placement_manager_circular";
        }
        return row.DepartmentRole == "Head" && HrPlacementPolicy.HeadTaken(approved, await LastDays(c.Db, approved.Where(x => x.Role == "Head").Select(x => x.EmploymentId).Distinct().ToArray(), zone, c.Ct),
            row.DepartmentId, employment.Id, row.EffectiveFrom) ? "hr_department_head_exists" : null;
    }

    private static async Task<Outcome> CreatePlacement(Ctx c, Guid? _, Guid? __, HrPlacementCreateCommand cmd)
    {
        var from = HrShiftPolicy.ParseDate(cmd.EffectiveFrom);
        var errors = HrPlacementPolicy.Validate(cmd.DepartmentId, cmd.PositionTitle, cmd.DepartmentRole, cmd.ManagerEmploymentId, from, cmd.SourceRef);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        if (employment == null) return Outcome.Fail(404, "resource_not_found");
        if (await c.Db.HrPlacements.AnyAsync(x => x.EmploymentId == employment.Id && (x.State == "Draft" || x.State == "InReview"), c.Ct)) return Outcome.Fail(409, "hr_placement_open");
        var row = new HrPlacement { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId, DepartmentId = cmd.DepartmentId!.Value,
            PositionTitle = cmd.PositionTitle!.Trim(), DepartmentRole = cmd.DepartmentRole!, ManagerEmploymentId = cmd.ManagerEmploymentId, EffectiveFrom = from!.Value, SourceRef = cmd.SourceRef,
            Authors = [c.ActorId], CreatedBy = c.ActorId, CreatedAt = c.Now };
        if (await PlacementRejection(c, employment, row) is { } rejected) return Reject(rejected);
        c.Db.HrPlacements.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdatePlacement(Ctx c, Guid? id, Guid? _, HrPlacementUpdateCommand cmd)
    {
        var row = await c.Db.HrPlacements.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var from = HrShiftPolicy.ParseDate(cmd.EffectiveFrom);
        var errors = HrPlacementPolicy.Validate(cmd.DepartmentId, cmd.PositionTitle, cmd.DepartmentRole, cmd.ManagerEmploymentId, from, cmd.SourceRef);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        (row.DepartmentId, row.PositionTitle, row.DepartmentRole, row.ManagerEmploymentId, row.EffectiveFrom, row.SourceRef, row.Authors, row.Revision) =
            (cmd.DepartmentId!.Value, cmd.PositionTitle!.Trim(), cmd.DepartmentRole!, cmd.ManagerEmploymentId, from!.Value, cmd.SourceRef, HrAuthorship.Add(row.Authors, c.ActorId), checked(row.Revision + 1));
        return await PlacementRejection(c, await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct), row) is { } rejected ? Reject(rejected) : Outcome.Ok(row.Id);
    }

    private static Outcome MovePlacement(Ctx c, HrPlacement row, string target, string? reason)
    {
        StateChange(c, row.LegalEntityId, "Placement", row.Id, row.State, target, reason ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> PlacementStatus(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrPlacements.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Withdraw"], "Submit") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (!(row.State == "Draft" || cmd.Action == "Withdraw" && row.State == "InReview")) return Outcome.Fail(409, "invalid_transition");
        if (cmd.Action == "Withdraw") return MovePlacement(c, row, "Cancelled", cmd.ReasonCode);
        if (await PlacementRejection(c, await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct), row) is { } rejected) return Reject(rejected);
        (row.SubmittedBy, row.SubmittedAt, row.Authors) = (c.ActorId, c.Now, HrAuthorship.Add(row.Authors, c.ActorId));
        return MovePlacement(c, row, "InReview", null);
    }
    private static async Task<Outcome> DecidePlacement(Ctx c, Guid? id, Guid? _, HrDecisionCommand cmd)
    {
        var row = await c.Db.HrPlacements.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidDecision(cmd, ["Return", "Cancel"], "Approve") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "InReview") return Outcome.Fail(409, "invalid_transition");
        // Nobody who wrote or sent any version decides, and nobody decides about the own place.
        if (!HrAuthorship.Independent(row.Authors, c.ActorId) || await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        if (cmd.Action == "Return") return MovePlacement(c, row, "Draft", cmd.ReasonCode);
        if (cmd.Action == "Cancel") return MovePlacement(c, row, "Cancelled", cmd.ReasonCode);
        var employment = await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct);
        if (employment.State != "Active") return Reject("hr_employment_not_active");
        if (await PlacementRejection(c, employment, row) is { } rejected) return Reject(rejected);
        if (await c.Db.HrPlacements.SingleOrDefaultAsync(x => x.EmploymentId == row.EmploymentId && x.State == "Approved" && x.EffectiveTo == null, c.Ct) is { } previous)
        {
            (previous.EffectiveTo, previous.Revision) = (row.EffectiveFrom.AddDays(-1), checked(previous.Revision + 1));
            await c.Db.SaveChangesAsync(c.Ct); // the earlier place is closed before the new one enters the unique index
        }
        (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        return MovePlacement(c, row, "Approved", null);
    }

    private static async Task<HrPlacementDto[]> Placements(HttpContext h, PoseidonDbContext db, TrustedActor a, HrPlacement[] rows, DateTimeOffset now, CancellationToken ct)
    {
        var (companies, jobs, departments) = (rows.Select(x => x.LegalEntityId).Distinct().ToArray(), rows.SelectMany(x => new[] { x.EmploymentId, x.ManagerEmploymentId ?? x.EmploymentId }).Distinct().ToArray(), rows.Select(x => x.DepartmentId).Distinct().ToArray());
        var zones = await db.Companies.AsNoTracking().Where(x => companies.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.HrTimeZone ?? "UTC", ct);
        var employments = await db.Employments.AsNoTracking().Where(x => jobs.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var names = Allowed(a, "hr.organization.read") ? await db.HrDepartments.AsNoTracking().Where(x => departments.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Name, ct) : [];
        var labels = await Labels(h, a, employments.Values.Select(x => x.PersonId));
        var (write, decide) = (Writes(a, "hr.employment.write"), Decides(h, a, "hr.employment.approve"));
        var self = decide ? await OwnPersons(db, a.Id, ct) : [];
        return rows.Select(x => {
            var (job, zone) = (employments[x.EmploymentId], zones[x.LegalEntityId]);
            var (today, manager) = (HrContractPolicy.Day(now, zone), x.ManagerEmploymentId is { } m ? employments[m] : null);
            var (draft, review, decides) = (x.State == "Draft", x.State == "InReview", decide && !self.Contains(x.PersonId) && HrAuthorship.Independent(x.Authors, a.Id.ToString()));
            return new HrPlacementDto(x.Id, x.EmploymentId, x.PersonId, x.LegalEntityId, job.EmployeeNo, x.DepartmentId, names.GetValueOrDefault(x.DepartmentId), x.PositionTitle, x.DepartmentRole, x.ManagerEmploymentId,
                manager?.EmployeeNo, manager == null ? null : labels.GetValueOrDefault(manager.PersonId), manager != null && manager.State != "Active", Day(x.EffectiveFrom), x.EffectiveTo is { } to ? Day(to) : null,
                HrPlacementPolicy.Phase(x.State, x.EffectiveFrom, x.EffectiveTo, LastDay(job.EndAt, zone), today), x.SourceRef, x.State, x.SubmittedAt, x.ApprovedAt, x.Revision, x.Version,
                Actions((write && draft, "Edit"), (write && draft, "Submit"), (write && (draft || review), "Withdraw"), (decides && review && job.State == "Active", "Approve"), (decides && review, "Return"), (decides && review, "Cancel")),
                labels.GetValueOrDefault(x.PersonId));
        }).ToArray();
    }
    private static async Task<object?> PlacementRepresentation(Ctx c, Guid id) =>
        await c.Db.HrPlacements.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? (await Placements(c.Http, c.Db, c.Actor, [row], c.Now, c.Ct))[0] : null;
    private static async Task<IResult> ListPlacements(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.employment.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId", "employmentId"], HrPlacementPolicy.States, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrPlacements.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        if (f.TryGetValue("employmentId", out var employment)) query = query.Where(x => x.EmploymentId == employment);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var items = await Placements(h, db, actor!, rows.Take(LeavePage).ToArray(), Clock(h), ct);
        var changes = (await StateChanges(db, ["Placement"], items.Select(x => x.Id).ToArray(), ct)).ToLookup(x => x.SubjectId);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrPlacementDto>(items.Select(x => x with { StateChanges = changes[x.Id].ToArray() }).ToArray(), rows.Length > LeavePage));
    }

    // ---------- Company checklist ----------
    private sealed record ChecklistSubject(Guid LegalEntityId, Guid EmploymentId, Guid PersonId, bool Open);
    // A transfer follows the checklist of the receiving company, as its approval does.
    private static async Task<ChecklistSubject?> Subject(PoseidonDbContext db, string process, Guid id, CancellationToken ct) => process switch
    {
        "Exit" => await db.HrExitPlans.AsNoTracking().Where(x => x.Id == id).Select(x => new ChecklistSubject(x.LegalEntityId, x.EmploymentId, x.PersonId, x.State != "Applied" && x.State != "Cancelled")).SingleOrDefaultAsync(ct),
        "Transfer" => await db.HrTransfers.AsNoTracking().Where(x => x.Id == id).Select(x => new ChecklistSubject(x.TargetLegalEntityId, x.TargetEmploymentId, x.PersonId, x.State != "Applied" && x.State != "Cancelled")).SingleOrDefaultAsync(ct),
        // A new place needs follow-up after its approval, so its list stays open.
        "Placement" => await db.HrPlacements.AsNoTracking().Where(x => x.Id == id).Select(x => new ChecklistSubject(x.LegalEntityId, x.EmploymentId, x.PersonId, x.State != "Cancelled")).SingleOrDefaultAsync(ct),
        _ => null
    };
    private static bool MayFollow(TrustedActor a, string process) => Writes(a, "hr.employment.write") && (process != "Transfer" || Writes(a, "hr.transfer.write"));
    private static async Task<(HrRulePolicy.Version<HrChecklistContent>? Rule, string? Rejection)> ChecklistRule(PoseidonDbContext db, Guid company, string process, DateTimeOffset now, CancellationToken ct)
    {
        var day = HrContractPolicy.Day(now, await CompanyZone(db, company, ct));
        return HrRulePolicy.Single(HrRulePolicy.InForce(await ApprovedRules<HrChecklistContent>(db, company, "TransitionChecklist", ct), day).Where(x => x.Content.Process == process), "hr_checklist_rule_ambiguous");
    }
    // Why an end or a transfer cannot be carried out yet. Without a company setting nothing is asked.
    private static async Task<string?> ChecklistRejection(PoseidonDbContext db, string process, Guid subject, Guid company, DateTimeOffset now, CancellationToken ct)
    {
        var steps = await db.HrChecklists.AsNoTracking().Where(x => x.Process == process && x.SubjectId == subject).Select(x => x.Steps).SingleOrDefaultAsync(ct);
        if (steps != null) return HrChecklistPolicy.Settled(HrRulePolicy.Read<HrChecklistStep[]>(steps)) ? null : "hr_checklist_open";
        var (rule, ambiguous) = await ChecklistRule(db, company, process, now, ct);
        return ambiguous ?? (rule == null ? null : "hr_checklist_not_started");
    }

    private static async Task<Outcome> StartChecklist(Ctx c, Guid? _, Guid? __, HrChecklistStartCommand cmd)
    {
        if (!HrChecklistPolicy.Processes.Contains(cmd.Process, StringComparer.Ordinal) || cmd.SubjectId is null || cmd.SubjectId == Guid.Empty) return Outcome.Fail(400, "validation_failed", Errors(("process", "process_and_subject_required")));
        if (!MayFollow(c.Actor, cmd.Process!)) return Outcome.Fail(403, "permission_denied");
        if (await Subject(c.Db, cmd.Process!, cmd.SubjectId.Value, c.Ct) is not { } subject) return Outcome.Fail(404, "resource_not_found");
        if (!subject.Open) return Outcome.Fail(409, "invalid_transition");
        if (await c.Db.HrChecklists.AnyAsync(x => x.Process == cmd.Process && x.SubjectId == cmd.SubjectId, c.Ct)) return Outcome.Fail(409, "hr_checklist_exists");
        var (rule, ambiguous) = await ChecklistRule(c.Db, subject.LegalEntityId, cmd.Process!, c.Now, c.Ct);
        if (rule == null) return Outcome.Fail(409, ambiguous ?? "hr_checklist_not_configured");
        var row = new HrChecklist { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), LegalEntityId = subject.LegalEntityId, EmploymentId = subject.EmploymentId, PersonId = subject.PersonId, Process = cmd.Process!, SubjectId = cmd.SubjectId.Value,
            RuleSetId = rule.Id, Steps = HrRulePolicy.Write(HrChecklistPolicy.Start(rule.Content)), CreatedBy = c.ActorId, CreatedAt = c.Now };
        c.Db.HrChecklists.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> MoveChecklistStep(Ctx c, Guid? id, Guid? _, HrChecklistStepCommand cmd)
    {
        var row = await c.Db.HrChecklists.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (!MayFollow(c.Actor, row.Process)) return Outcome.Fail(403, "permission_denied");
        var steps = HrRulePolicy.Read<HrChecklistStep[]>(row.Steps);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (cmd.Number is not { } number || number < 1 || number > steps.Length) errors["number"] = ["step_required"];
        if (cmd.Action is not ("Complete" or "NotApplicable" or "Reopen")) errors["action"] = ["closed_action_required"];
        if (cmd.Reference != null && (cmd.Action != "Complete" || !HrLeavePolicy.ValidReference(cmd.Reference))) errors["reference"] = ["reference_code_required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        // A step says that a person settled something. The person who leaves or moves does not confirm the own list.
        if (!CertificateRenewalEndpoints.Human(c.Http, c.Actor)) return Outcome.Fail(403, "human_actor_required");
        if (await IsOwn(c, row.PersonId)) return Outcome.Fail(403, "separation_of_duties");
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (await Subject(c.Db, row.Process, row.SubjectId, c.Ct) is not { Open: true }) return Outcome.Fail(409, "invalid_transition");
        var (step, rejected) = HrChecklistPolicy.Move(steps[cmd.Number!.Value - 1], cmd.Action!, cmd.Reference, c.ActorId, c.Now);
        if (step == null) return Outcome.Fail(409, rejected!);
        steps[cmd.Number.Value - 1] = step;
        (row.Steps, row.Revision) = (HrRulePolicy.Write(steps), checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static async Task<HrChecklistDto> Checklist(HttpContext h, PoseidonDbContext db, TrustedActor a, HrChecklist row, CancellationToken ct)
    {
        var rule = await db.HrRuleSets.AsNoTracking().SingleAsync(x => x.Id == row.RuleSetId, ct);
        var moves = MayFollow(a, row.Process) && CertificateRenewalEndpoints.Human(h, a) && await Subject(db, row.Process, row.SubjectId, ct) is { Open: true } && !(await OwnPersons(db, a.Id, ct)).Contains(row.PersonId);
        var steps = HrRulePolicy.Read<HrChecklistStep[]>(row.Steps);
        return new(row.Id, row.Process, row.SubjectId, new(rule.Id, rule.Code, rule.Name, rule.RevisionNo), steps.Select((x, i) => new HrChecklistStepDto(i + 1, x.Title, x.Category, x.Required, x.State, x.Reference, x.At,
            Actions((moves && x.State == "Open", "Complete"), (moves && x.State == "Open" && !x.Required, "NotApplicable"), (moves && x.State != "Open", "Reopen")))).ToArray(), HrChecklistPolicy.Settled(steps), row.CreatedAt, row.Revision, row.Version);
    }
    private static async Task<object?> ChecklistRepresentation(Ctx c, Guid id) =>
        await c.Db.HrChecklists.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? await Checklist(c.Http, c.Db, c.Actor, row, c.Ct) : null;

    private static async Task<IResult> GetChecklist(HttpContext h)
    {
        var process = h.Request.Query["process"].ToString();
        // The right to read the subject is the right to read its list.
        var (actor, denied) = await Reader(h, process == "Transfer" ? "hr.transfer.read" : "hr.employment.read"); if (denied != null) return denied;
        if (h.Request.Query.Count != 2 || h.Request.Query["process"].Count != 1 || h.Request.Query["subjectId"].Count != 1 || !HrChecklistPolicy.Processes.Contains(process, StringComparer.Ordinal) ||
            !Guid.TryParseExact(h.Request.Query["subjectId"], "D", out var id) || id == Guid.Empty) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct, a) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, actor!);
        if (await Subject(db, process, id, ct) is not { } subject) return await Found(h, null, id);
        var row = await db.HrChecklists.AsNoTracking().SingleOrDefaultAsync(x => x.Process == process && x.SubjectId == id, ct);
        var rule = row != null ? null : (await ChecklistRule(db, subject.LegalEntityId, process, Clock(h), ct)).Rule;
        var named = rule == null ? null : await db.HrRuleSets.AsNoTracking().Where(x => x.Id == rule.Id).Select(x => new HrChecklistRuleDto(x.Id, x.Code, x.Name, x.RevisionNo)).SingleAsync(ct);
        var list = row == null ? null : await Checklist(h, db, a, row, ct);
        return await Found(h, new HrChecklistViewDto(list?.Rule ?? named, list, Actions((row == null && named != null && subject.Open && MayFollow(a, process), "Start"))), id);
    }

    // ---------- Contracts that need a person ----------
    // Only the company's own notice days decide when a contract appears here. A contract with an approved follow-up is settled.
    private static async Task<IResult> ListContractAttention(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.contract.read"); if (denied != null) return denied;
        if (!Filters(h, ["legalEntityId"], out var f)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct, now) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted, Clock(h));
        var horizon = DateOnly.FromDateTime(now.UtcDateTime).AddDays(366); // the longest notice that can be entered
        var query = db.HrContracts.AsNoTracking().Where(x => (x.State == "Active" || x.State == "EndRequested") && x.EffectiveLastDay != null && x.EffectiveLastDay <= horizon &&
            db.Employments.Any(e => e.Id == x.EmploymentId && e.State == "Active") && !db.HrContracts.Any(n => n.PreviousContractId == x.Id && n.State == "Active"));
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        var rows = await query.OrderBy(x => x.EffectiveLastDay).ThenBy(x => x.Id).Take(1001).ToArrayAsync(ct);
        var due = (await Contracts(h, db, actor!, rows.Take(1000).ToArray(), now, ct)).Where(x => x.Attention != null).ToArray();
        var people = await Labels(h, actor!, due.Take(LeavePage).Select(x => x.PersonId));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrContractDto>(due.Take(LeavePage).Select(x => x with { Person = people.GetValueOrDefault(x.PersonId) }).ToArray(), rows.Length > 1000 || due.Length > LeavePage));
    }
}
