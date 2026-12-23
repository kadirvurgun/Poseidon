using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowStartCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid CompanyId, [property: JsonRequired] string SubjectType, [property: JsonRequired] Guid SubjectId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowAdvanceCommand([property: JsonRequired] uint ExpectedVersion);
// ExpectedVersion is always the version of the run, so a decision on an older picture of the run is refused.
// AsDeputy: the person decides in the assignee's slot under an approved deputy rule of the pinned approver mapping (54.03 paragraph 311).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowVoteCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Vote, [property: JsonRequired] string Reason, bool AsDeputy = false)
{ public override string ToString() => nameof(WorkflowVoteCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowReassignCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid PersonId, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(WorkflowReassignCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowAssignCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string NodeId, [property: JsonRequired] Guid PersonId, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(WorkflowAssignCommand); }

public sealed record WorkflowCandidateDto(Guid Id, string? Reference, DateTimeOffset? At);
public sealed record WorkflowStartOptionDto(string SubjectType, ReviewCompanyDto Company, int VersionNo, string[] Missing, WorkflowCandidateDto[] Records, bool More);
public sealed record WorkflowRunRowDto(Guid Id, ReviewCompanyDto Company, string SubjectType, string? Reference, int VersionNo, string State, string? BlockCode, int OpenTasks, int OverdueTasks, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);
public sealed record WorkflowRunPageDto(WorkflowRunRowDto[] Items, int Offset, int Limit, bool HasMore, bool CanStart);
// Phase is calculated from the stored times at every read: ON_TIME, REMINDER, OVERDUE or ESCALATED; null when the task is no longer open.
// DecidedAsDeputy: DecidedBy gave the decision in the assignee's slot. AsDeputy: the reader may give Votes only as the assignee's deputy.
public sealed record WorkflowTaskDto(Guid Id, string NodeId, string? Label, string? Step, Guid AssigneeId, string State, string? Phase, DateTimeOffset OpenedAt, DateTimeOffset DueAt, DateTimeOffset? EscalateAt, Guid? EscalationId, string? Outcome, string? Reason,
    Guid? DecidedBy, DateTimeOffset? DecidedAt, bool DecidedAsDeputy, string[] Votes, bool AsDeputy, bool CanReassign);
public sealed record WorkflowRunEventDto(long Revision, int Ordinal, string Kind, string? NodeId, string? Code, string? Reason, Guid? PersonId, Guid? ActorId, DateTimeOffset At);
// People: who may take a task over. Additional: who may get a further task, only while a person is missing.
public sealed record WorkflowAssignableDto(string NodeId, Guid[] People, Guid[] Additional);
public sealed record WorkflowRunDto(Guid Id, ReviewCompanyDto Company, string SubjectType, Guid SubjectId, string? Reference, string? Href, string SourceState, Guid DefinitionId, string DefinitionCode, int VersionNo, int CalendarVersionNo, int ApproversVersionNo, string? TimeZone,
    string State, string? BlockCode, long Revision, uint Version, WorkflowContent Content, WorkflowTrace[] Trace, WorkflowTaskDto[] Tasks, WorkflowRunEventDto[] Events, WorkflowAssignableDto[] Assignable, ReviewPersonDto[] People,
    Guid StartedBy, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, DateTimeOffset AsOf, bool CanAdvance, bool CanAssign, bool CanCancel);
// Role: ASSIGNEE, ESCALATION or DEPUTY (an approved, current deputy of the assignee). A person without the module's reading right sees that a task exists, but no number and no link of the record.
public sealed record WorkflowMyTaskDto(Guid Id, Guid InstanceId, string SubjectType, string? Reference, string? Href, string? Label, string? Step, string Role, string Phase, DateTimeOffset OpenedAt, DateTimeOffset DueAt, Guid AssigneeId, bool Readable);
public sealed record WorkflowMyTasksDto(DateTimeOffset AsOf, WorkflowMyTaskDto[] Items, int Total);

// 54.03 §7-8 and §12: runs of a published definition. A run assigns people, keeps times and collects the additional decisions of the definition.
// The decision on the record itself is always given with the module's own command on the module's own screen; a run reads that decision.
public static partial class WorkflowEndpoints
{
    private const string RunRead = "WorkflowRunRead", RunCommand = "WorkflowRunCommand";
    private const int CandidateRows = 50, TaskRows = 100;
    private static bool Holds(TrustedActor? a, string permission) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(permission);
    private static bool Starter(HttpContext h, TrustedActor a) => Holds(a, WorkflowPolicy.StartPermission) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Operator(HttpContext h, TrustedActor a) => Holds(a, WorkflowPolicy.OperatePermission) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Voter(HttpContext h, TrustedActor a) => Holds(a, WorkflowPolicy.TaskPermission) && CertificateRenewalEndpoints.Human(h, a);

    private static void MapRuns(RouteGroupBuilder g)
    {
        g.MapGet("/start-options", (HttpContext h, PoseidonDbContext db) => StartOptions(h, db)).WithName("WorkflowStartOptions").Produces<WorkflowStartOptionDto[]>();
        g.MapGet("/instances", (HttpContext h, PoseidonDbContext db) => RunList(h, db)).WithName("WorkflowInstanceList").Produces<WorkflowRunPageDto>();
        g.MapGet("/instances/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RunDetail(id, h, db)).WithName("WorkflowInstanceRead").Produces<WorkflowRunDto>();
        g.MapGet("/tasks", (HttpContext h, PoseidonDbContext db) => MyTasks(h, db)).WithName("WorkflowTaskList").Produces<WorkflowMyTasksDto>();
        g.MapPost("/instances", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowStartCommand>(h, db, "WorkflowInstanceStart", RunCommand, false, null, null,
                (a, _) => Starter(h, a), c => c.Id, c => Start(c, h), FreshRun(h)))
            .WithName("WorkflowInstanceStart").Accepts<WorkflowStartCommand>("application/json").Produces<WorkflowRunDto>().Produces<RiskFailure>(422);
        g.MapPost("/instances/{id:guid}/advance", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowAdvanceCommand>(h, db, "WorkflowInstanceAdvance", RunCommand, false, id, null,
                (a, _) => Starter(h, a) || Operator(h, a) || Voter(h, a), _ => id, c => AdvanceRun(c, h), FreshRun(h)))
            .WithName("WorkflowInstanceAdvance").Accepts<WorkflowAdvanceCommand>("application/json").Produces<WorkflowRunDto>();
        g.MapPost("/instances/{id:guid}/cancel", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "WorkflowInstanceCancel", RunCommand, false, id, null,
                (a, _) => Operator(h, a), _ => id, CancelRun, FreshRun(h)))
            .WithName("WorkflowInstanceCancel").Accepts<DefinitionReasonCommand>("application/json").Produces<WorkflowRunDto>();
        g.MapPost("/instances/{id:guid}/assign", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowAssignCommand>(h, db, "WorkflowInstanceAssign", RunCommand, false, id, null,
                (a, _) => Operator(h, a), _ => id, c => Assign(c, h), FreshRun(h)))
            .WithName("WorkflowInstanceAssign").Accepts<WorkflowAssignCommand>("application/json").Produces<WorkflowRunDto>();
        g.MapPost("/instances/{id:guid}/tasks/{taskId:guid}/vote", (Guid id, Guid taskId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowVoteCommand>(h, db, "WorkflowTaskVote", RunCommand, false, id, taskId,
                (a, _) => Voter(h, a), _ => id, c => Vote(c, h), FreshRun(h)))
            .WithName("WorkflowTaskVote").Accepts<WorkflowVoteCommand>("application/json").Produces<WorkflowRunDto>();
        g.MapPost("/instances/{id:guid}/tasks/{taskId:guid}/reassign", (Guid id, Guid taskId, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<WorkflowReassignCommand>(h, db, "WorkflowTaskReassign", RunCommand, false, id, taskId,
                (a, _) => Operator(h, a) || Voter(h, a), _ => id, c => Reassign(c, h), FreshRun(h)))
            .WithName("WorkflowTaskReassign").Accepts<WorkflowReassignCommand>("application/json").Produces<WorkflowRunDto>();
    }

    internal static bool CanReadTasks(TrustedActor a) => CanRead(a);
    private static string[] ReadableTypes(TrustedActor a) => [.. WorkflowCatalog.Subjects.Where(s => s.Definable && CanReadSubject(a, s)).Select(s => s.Code)];
    // A run is as visible as its record: the module's reading right, the vessel and the active company of the session.
    internal static IQueryable<WorkflowInstance> VisibleRuns(PoseidonDbContext db, TrustedActor a)
    {
        var types = ReadableTypes(a); var scope = a.Scope(db.Vessels); var wide = a.TenantWideRead || a.TenantWideManage;
        var rows = db.WorkflowInstances.Where(i => types.Contains(i.SubjectType) && (i.VesselId == null ? wide : scope.Any(v => v.Id == i.VesselId)));
        return a.ActiveCompanyId is { } company ? rows.Where(i => i.CompanyId == company) : rows;
    }
    private static FederationSettings Accounts(HttpContext h) => h.RequestServices.GetRequiredService<FederationSettings>();

    // ---- Commands ----------------------------------------------------------------------
    private static async Task<RiskOutcome> Start(RiskContext<WorkflowStartCommand> c, HttpContext h)
    {
        var (db, a, cmd, ct) = (c.Db, c.Actor, c.Command, c.Ct);
        if (cmd.Id == Guid.Empty || cmd.SubjectId == Guid.Empty || WorkflowCatalog.Definable(cmd.SubjectType) is not { } subject) return RiskOutcome.Fail(400, "invalid_request");
        if (!CanReadSubject(a, subject) || await WorkflowSources.Load(db, subject.Code, cmd.SubjectId, null, ct) is not { } source) return RiskOutcome.Fail(404, "resource_not_found");
        var company = source.CompanyId;
        if (source.VesselId is { } vessel)
        {
            if (await a.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == vessel).Select(v => (Guid?)v.CompanyId).SingleOrDefaultAsync(ct) is not { } owner) return RiskOutcome.Fail(404, "resource_not_found");
            company = owner;
        }
        else if (!a.TenantWideRead && !a.TenantWideManage) return RiskOutcome.Fail(404, "resource_not_found");
        // The company of the record decides. Only a record of the whole organisation leaves the choice to the person.
        if ((company ?? cmd.CompanyId) != cmd.CompanyId || !await Companies(db, a).AnyAsync(x => x.Id == cmd.CompanyId, ct)) return RiskOutcome.Fail(422, "company_unavailable");
        if (!source.Waiting) return RiskOutcome.Fail(409, "workflow_source_not_waiting");
        if (await db.WorkflowInstances.AnyAsync(i => i.Id == cmd.Id, ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await db.WorkflowInstances.AnyAsync(i => i.SubjectType == subject.Code && i.SubjectId == source.Id && i.EndedAt == null, ct)) return RiskOutcome.Fail(409, "workflow_running");
        // A finished run is the answer for this submission. A refusal cannot be repeated until somebody agrees; a changed record is submitted again.
        if (await db.WorkflowInstances.AnyAsync(i => i.SubjectType == subject.Code && i.SubjectId == source.Id && i.Cycle == source.Cycle && i.State != WorkflowRuntime.Cancelled, ct)) return RiskOutcome.Fail(409, "workflow_already_finished");
        // A vote is the word of a person about this submission. Cancelling the run does not remove it, so the same submission gets no second run.
        if (await db.WorkflowInstances.AnyAsync(i => i.SubjectType == subject.Code && i.SubjectId == source.Id && i.Cycle == source.Cycle && i.State == WorkflowRuntime.Cancelled &&
            db.WorkflowTasks.Any(t => t.InstanceId == i.Id && t.Step == null && t.State == WorkflowRuntime.Done), ct)) return RiskOutcome.Fail(409, "workflow_cancelled_after_vote");
        if (await db.WorkflowPublications.AsNoTracking().SingleOrDefaultAsync(p => p.CompanyId == cmd.CompanyId && p.SubjectType == subject.Code && p.EndedAt == null, ct) is not { } publication) return RiskOutcome.Fail(409, "workflow_not_published");
        var calendar = await Approved(db, cmd.CompanyId, WorkflowSettingPolicy.Calendar, "", ct); var approvers = await Approved(db, cmd.CompanyId, WorkflowSettingPolicy.Approvers, subject.Code, ct);
        if (WorkflowPolicy.PublishBlockers(true, calendar != null, approvers != null) is { Length: > 0 } missing) return RiskOutcome.Fail(422, Incomplete, missing);
        // The module's steps may have changed since the approval. A text that no longer fits starts nothing.
        var text = Content(await db.WorkflowDefinitionRevisions.Where(r => r.DefinitionId == publication.DefinitionId && r.Revision == publication.DefinitionRevision).Select(r => r.ContentJson).SingleAsync(ct));
        if (WorkflowPolicy.Issues(text, subject) is { Length: > 0 } issues) return RiskOutcome.Fail(422, Incomplete, issues);
        var run = new WorkflowInstance { TenantId = a.TenantId, CompanyId = cmd.CompanyId, Id = cmd.Id, PublicationId = publication.Id, DefinitionId = publication.DefinitionId, DefinitionRevision = publication.DefinitionRevision, VersionNo = publication.VersionNo,
            CalendarId = calendar!.Id, CalendarRevision = calendar.ApprovedRevision!.Value, ApproversId = approvers!.Id, ApproversRevision = approvers.ApprovedRevision!.Value, SubjectType = subject.Code, SubjectId = source.Id, VesselId = source.VesselId, Reference = source.Reference,
            Cycle = source.Cycle, FactsJson = JsonSerializer.Serialize(source.Facts, RiskCommands.Json), AuthorsJson = JsonSerializer.Serialize(source.Authors.Distinct().Order(), RiskCommands.Json), StartedBy = a.Id, StartedAt = c.Now, SavedAt = c.Now };
        db.WorkflowInstances.Add(run); await db.SaveChangesAsync(ct);
        await WorkflowRunEngine.Advance(db, Accounts(h), run, a.Id, c.Now, [new() { Kind = "STARTED" }], ct);
        return RiskOutcome.Ok(run.Id, run.Revision);
    }
    private static async Task<(WorkflowInstance? Row, RiskOutcome? Failure)> TrackedRun<T>(RiskContext<T> c, uint version)
    {
        var id = c.RouteId!.Value; var i = await VisibleRuns(c.Db, c.Actor).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        return i == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : i.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : i.EndedAt != null ? (null, RiskOutcome.Fail(409, "invalid_state")) : (i, null);
    }
    private static async Task<RiskOutcome> AdvanceRun(RiskContext<WorkflowAdvanceCommand> c, HttpContext h)
    {
        var (i, failure) = await TrackedRun(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        await WorkflowRunEngine.Advance(c.Db, Accounts(h), i!, c.Actor.Id, c.Now, [], c.Ct);
        return RiskOutcome.Ok(i!.Id, i.Revision);
    }
    private static async Task<RiskOutcome> CancelRun(RiskContext<DefinitionReasonCommand> c)
    {
        var (i, failure) = await TrackedRun(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (!RiskPolicy.Reason(c.Command.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(c.Command.Reason)) return Refused("secret_material_not_allowed");
        var current = await WorkflowSources.Load(c.Db, i!.SubjectType, i.SubjectId, i.Cycle, c.Ct);
        if (RiskCommands.AuthorIds(i.AuthorsJson).Contains(c.Actor.Id) || current?.Authors.Contains(c.Actor.Id) == true) return RiskOutcome.Fail(403, "separation_of_duties");
        // Only the coordination stops. The record stays as its module has it.
        foreach (var t in await c.Db.WorkflowTasks.Where(t => t.InstanceId == i.Id && t.State == WorkflowRuntime.Open).ToArrayAsync(c.Ct)) t.State = WorkflowRuntime.Closed;
        i.State = WorkflowRuntime.Cancelled; i.BlockCode = null; i.EndedAt = c.Now;
        await WorkflowRunEngine.Save(c.Db, i, c.Actor.Id, c.Now, [new() { Kind = "CANCELLED", Reason = c.Command.Reason }], c.Ct);
        return RiskOutcome.Ok(i.Id, i.Revision);
    }
    private static async Task<RiskOutcome> Vote(RiskContext<WorkflowVoteCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (!WorkflowRuntime.Votes.Contains(cmd.Vote, StringComparer.Ordinal) || !RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(cmd.Reason)) return Refused("secret_material_not_allowed");
        var (i, failure) = await TrackedRun(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var s = await WorkflowRunEngine.Load(c.Db, i!, c.Ct); var task = s.Tasks.SingleOrDefault(t => t.Id == c.SubId); if (task == null) return RiskOutcome.Fail(404, "resource_not_found");
        // A step of the module is decided on the module's screen with the module's own command; the workflow has no way to give that decision.
        if (task.Step != null) return RiskOutcome.Fail(409, "workflow_module_decision");
        // The assignee decides for themselves; only an approved, current deputy of the assignee decides in that slot, and says so.
        if (cmd.AsDeputy == (task.AssigneeId == c.Actor.Id)) return RiskOutcome.Fail(403, "permission_denied");
        if (s.Authors.Contains(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        if (task.State != WorkflowRuntime.Open || !s.Position.Active.Contains(task.NodeId)) return RiskOutcome.Fail(409, s.Source?.Waiting == true ? "workflow_task_closed" : "source_changed");
        if (cmd.AsDeputy && s.DeputyRefusal(Accounts(h), task, c.Actor.Id, c.Now) is { } refused) return RiskOutcome.Fail(refused == "deputy_not_effective" ? 403 : refused == "workflow_module_decision" ? 409 : 403, refused);
        if (!s.Eligible(Accounts(h), s.Node(task.NodeId), c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        if (!s.Content.Edges.Any(e => e.From == task.NodeId && e.Outcome == cmd.Vote)) return RiskOutcome.Fail(400, "invalid_request");
        (task.State, task.Outcome, task.Reason, task.DecidedBy, task.DecidedAt, task.DecidedAsDeputy) = (WorkflowRuntime.Done, cmd.Vote, cmd.Reason, c.Actor.Id, c.Now, cmd.AsDeputy);
        // The event is about the owner of the slot; its actor is the person who decided (principal and actual actor both stay in the history).
        await WorkflowRunEngine.Advance(c.Db, Accounts(h), i!, c.Actor.Id, c.Now, [new() { Kind = "VOTED", NodeId = task.NodeId, Code = cmd.Vote, Reason = cmd.Reason, PersonId = task.AssigneeId }], c.Ct);
        return RiskOutcome.Ok(i!.Id, i.Revision);
    }
    // The person changes; the node, the opening and all times stay. Both the assigned person and an operator may hand a task over.
    private static async Task<RiskOutcome> Reassign(RiskContext<WorkflowReassignCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (cmd.PersonId == Guid.Empty || !RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(cmd.Reason)) return Refused("secret_material_not_allowed");
        var (i, failure) = await TrackedRun(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var s = await WorkflowRunEngine.Load(c.Db, i!, c.Ct); var task = s.Tasks.SingleOrDefault(t => t.Id == c.SubId); if (task == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (task.AssigneeId != c.Actor.Id && !Operator(h, c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        if (s.Wrote(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        if (task.State != WorkflowRuntime.Open || !s.Position.Active.Contains(task.NodeId)) return RiskOutcome.Fail(409, "workflow_task_closed");
        if (Refusal(s, h, s.Node(task.NodeId), cmd.PersonId) is { } refused) return refused;
        task.State = WorkflowRuntime.Reassigned;
        c.Db.WorkflowTasks.Add(new() { TenantId = task.TenantId, Id = Guid.NewGuid(), InstanceId = task.InstanceId, NodeId = task.NodeId, Step = task.Step, AssigneeId = cmd.PersonId, ReplacesId = task.Id, OpenedAt = task.OpenedAt, DueAt = task.DueAt, RemindAt = task.RemindAt,
            EscalateAt = task.EscalateAt, EscalationId = task.EscalationId });
        await WorkflowRunEngine.Advance(c.Db, Accounts(h), i!, c.Actor.Id, c.Now, [new() { Kind = "TASK_REASSIGNED", NodeId = task.NodeId, Reason = cmd.Reason, PersonId = cmd.PersonId }], c.Ct);
        return RiskOutcome.Ok(i!.Id, i.Revision);
    }
    private static RiskOutcome? Refusal(WorkflowRunState s, HttpContext h, WorkflowNode node, Guid person) =>
        s.Tasks.Any(t => t.NodeId == node.Id && t.AssigneeId == person && t.State != WorkflowRuntime.Reassigned) ? RiskOutcome.Fail(409, "workflow_already_assigned") :
        s.Authors.Contains(person) ? RiskOutcome.Fail(403, "separation_of_duties") : s.Eligible(Accounts(h), node, person) ? null : RiskOutcome.Fail(422, "person_unavailable");
    private static async Task<RiskOutcome> Assign(RiskContext<WorkflowAssignCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (cmd.PersonId == Guid.Empty || !RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(cmd.Reason)) return Refused("secret_material_not_allowed");
        var (i, failure) = await TrackedRun(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var s = await WorkflowRunEngine.Load(c.Db, i!, c.Ct); if (!s.Position.Active.Contains(cmd.NodeId)) return RiskOutcome.Fail(409, "workflow_task_closed");
        if (s.Wrote(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        var node = s.Node(cmd.NodeId); if (!s.PersonMissing(Accounts(h), node)) return RiskOutcome.Fail(409, "workflow_person_not_missing");
        // The company decided who may decide; an operator only chooses among these people.
        if (Refusal(s, h, node, cmd.PersonId) is { } refused) return refused; if (!s.Mapped(cmd.PersonId)) return RiskOutcome.Fail(422, "person_unavailable");
        if (WorkflowRunEngine.NewTask(s, node, cmd.PersonId, c.Now) is not { } task) return RiskOutcome.Fail(422, "workflow_due_unresolved");
        // A further person for a step that is already open gets the times of that step, not a new period.
        if (s.Tasks.FirstOrDefault(t => t.NodeId == node.Id) is { } first) (task.OpenedAt, task.DueAt, task.RemindAt, task.EscalateAt, task.EscalationId) = (first.OpenedAt, first.DueAt, first.RemindAt, first.EscalateAt, first.EscalationId);
        c.Db.WorkflowTasks.Add(task);
        await WorkflowRunEngine.Advance(c.Db, Accounts(h), i!, c.Actor.Id, c.Now, [new() { Kind = "TASK_ASSIGNED", NodeId = node.Id, Reason = cmd.Reason, PersonId = cmd.PersonId }], c.Ct);
        return RiskOutcome.Ok(i!.Id, i.Revision);
    }

    // ---- Reads -------------------------------------------------------------------------
    internal static string Phase(WorkflowTask t, DateTimeOffset now) => t.EscalateAt <= now ? "ESCALATED" : t.DueAt <= now ? "OVERDUE" : t.RemindAt <= now ? "REMINDER" : "ON_TIME";
    // Open tasks of the reader, and tasks of others whose escalation time has come and names the reader.
    internal static IQueryable<WorkflowTask> OwnTasks(PoseidonDbContext db, Guid person, DateTimeOffset now) =>
        db.WorkflowTasks.Where(t => t.State == WorkflowRuntime.Open && (t.AssigneeId == person || t.EscalationId == person && t.EscalateAt <= now));

    private static async Task<IResult> MyTasks(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, CanRead); if (failure != null) return failure;
        var a = found!; var now = RiskCommands.Now(h); var ct = h.RequestAborted; var own = OwnTasks(db, a.Id, now).AsNoTracking();
        var mine = await own.OrderBy(t => t.DueAt).ThenBy(t => t.Id).Take(TaskRows).ToArrayAsync(ct); var covered = await DeputyTasks(db, a.Id, now, ct);
        var rows = mine.Concat(covered.Where(t => mine.All(m => m.Id != t.Id))).OrderBy(t => t.DueAt).ThenBy(t => t.Id).Take(TaskRows).ToArray(); var ids = rows.Select(t => t.InstanceId).Distinct().ToArray();
        var runs = await db.WorkflowInstances.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct); var readable = await VisibleRuns(db, a).Where(i => ids.Contains(i.Id)).Select(i => i.Id).ToArrayAsync(ct);
        var texts = new Dictionary<(Guid, long), WorkflowContent>(); var hrefs = new Dictionary<Guid, string?>();
        foreach (var i in runs.Values)
        {
            if (!texts.ContainsKey((i.DefinitionId, i.DefinitionRevision)))
                texts[(i.DefinitionId, i.DefinitionRevision)] = Content(await db.WorkflowDefinitionRevisions.AsNoTracking().Where(r => r.DefinitionId == i.DefinitionId && r.Revision == i.DefinitionRevision).Select(r => r.ContentJson).SingleAsync(ct));
            if (readable.Contains(i.Id)) hrefs[i.Id] = (await WorkflowSources.Load(db, i.SubjectType, i.SubjectId, i.Cycle, ct))?.Href;
        }
        var items = rows.Select(t =>
        {
            var i = runs[t.InstanceId]; var open = readable.Contains(i.Id); var label = texts[(i.DefinitionId, i.DefinitionRevision)].Nodes.Single(n => n.Id == t.NodeId).Label;
            return new WorkflowMyTaskDto(t.Id, i.Id, i.SubjectType, open ? i.Reference : null, open ? hrefs[i.Id] : null, open ? label : null, t.Step, t.AssigneeId == a.Id ? "ASSIGNEE" : covered.Contains(t) && !(t.EscalationId == a.Id && t.EscalateAt <= now) ? "DEPUTY" : "ESCALATION", Phase(t, now), t.OpenedAt, t.DueAt, t.AssigneeId, open);
        }).ToArray();
        var total = await own.CountAsync(ct) + covered.Count(t => mine.All(m => m.Id != t.Id)); await RiskCommands.Audit(h, RunRead, "Success");
        return Results.Json(new WorkflowMyTasksDto(now, items, total), RiskCommands.Json);
    }
    // Open additional decisions of people whose approved, current deputy the reader is, under the approver mapping each run pinned (54.03 paragraph 311).
    // Listing gives no right: the vote is checked again against the rule, the record's authors and the reader's own membership.
    private static async Task<WorkflowTask[]> DeputyTasks(PoseidonDbContext db, Guid person, DateTimeOffset now, CancellationToken ct)
    {
        var pins = await db.WorkflowInstances.AsNoTracking().Where(i => i.EndedAt == null).Select(i => new { i.ApproversId, i.ApproversRevision }).Distinct().Take(200).ToArrayAsync(ct);
        var covered = new List<(Guid Setting, long Revision, Guid Principal)>();
        foreach (var pin in pins)
        {
            var json = await db.WorkflowSettingRevisions.AsNoTracking().Where(r => r.SettingId == pin.ApproversId && r.Revision == pin.ApproversRevision).Select(r => r.ContentJson).SingleAsync(ct);
            if (JsonSerializer.Deserialize<WorkflowApproversContent>(json, RiskCommands.Json) is not { Deputies: { Length: > 0 } rules } content) continue;
            covered.AddRange(rules.Where(d => d.DeputyId == person && WorkflowSettingPolicy.ActiveDeputy(content, d.PrincipalId, person, now)).Select(d => (pin.ApproversId, pin.ApproversRevision, d.PrincipalId)).Distinct());
        }
        if (covered.Count == 0) return [];
        var principals = covered.Select(x => x.Principal).Distinct().ToArray();
        var rows = await db.WorkflowTasks.AsNoTracking().Where(t => t.State == WorkflowRuntime.Open && t.Step == null && principals.Contains(t.AssigneeId) && t.AssigneeId != person)
            .Join(db.WorkflowInstances.AsNoTracking().Where(i => i.EndedAt == null), t => t.InstanceId, i => i.Id, (t, i) => new { t, i.ApproversId, i.ApproversRevision }).OrderBy(x => x.t.DueAt).Take(TaskRows).ToArrayAsync(ct);
        return [.. rows.Where(x => covered.Contains((x.ApproversId, x.ApproversRevision, x.t.AssigneeId))).Select(x => x.t)];
    }
    private static async Task<IResult> StartOptions(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, a => Holds(a, WorkflowPolicy.StartPermission)); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var companies = (await CompanyRows(db, a, ct)).ToDictionary(c => c.Id); var types = ReadableTypes(a); var owners = await a.Scope(db.Vessels.AsNoTracking()).ToDictionaryAsync(v => v.Id, v => v.CompanyId, ct);
        var open = (await db.WorkflowPublications.AsNoTracking().Where(p => p.EndedAt == null && types.Contains(p.SubjectType)).ToArrayAsync(ct)).Where(p => companies.ContainsKey(p.CompanyId)).OrderBy(p => p.SubjectType, StringComparer.Ordinal).ThenBy(p => p.CompanyId).ToArray();
        var options = new List<WorkflowStartOptionDto>();
        foreach (var type in open.GroupBy(p => p.SubjectType))
        {
            var code = type.Key; var started = db.WorkflowInstances.Where(i => i.SubjectType == code && i.EndedAt == null).Select(i => i.SubjectId);
            var rows = await WorkflowSources.Candidates(db, a, code).Where(r => !started.Contains(r.Id)).OrderBy(r => r.At).ThenBy(r => r.Id).Take(CandidateRows + 1).ToArrayAsync(ct); var records = new List<(WorkflowCandidate Row, Guid? Company)>();
            foreach (var r in rows.Take(CandidateRows))
            {
                // A vessel record has its company in the vessel. The others are read once more, which also drops a defect without an open closing step.
                if (r.VesselId is { } vessel && code != "DEFECT_CLOSURE") { records.Add((r, owners.GetValueOrDefault(vessel))); continue; }
                if (await WorkflowSources.Load(db, code, r.Id, null, ct) is { Waiting: true } source) records.Add((r, r.VesselId is { } v ? owners.GetValueOrDefault(v) : source.CompanyId));
            }
            foreach (var p in type)
            {
                var missing = WorkflowPolicy.PublishBlockers(true, await Approved(db, p.CompanyId, WorkflowSettingPolicy.Calendar, "", ct) != null, await Approved(db, p.CompanyId, WorkflowSettingPolicy.Approvers, code, ct) != null);
                options.Add(new(code, companies[p.CompanyId], p.VersionNo, missing, [.. records.Where(r => r.Company == null || r.Company == p.CompanyId).Select(r => new WorkflowCandidateDto(r.Row.Id, r.Row.Reference, r.Row.At))], rows.Length > CandidateRows));
            }
        }
        await RiskCommands.Audit(h, RunRead, "Success");
        return Results.Json(options, RiskCommands.Json);
    }
    private static async Task<IResult> RunList(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, CanRead, ["offset", "state"]); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var now = RiskCommands.Now(h); var offset = 0; var state = h.Request.Query["state"].ToString();
        if (h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000) || state is not ("" or "OPEN" or "ENDED")) return await RiskCommands.Fail(h, RunRead, 400, "invalid_query");
        var visible = VisibleRuns(db, a); if (state != "") visible = state == "OPEN" ? visible.Where(i => i.EndedAt == null) : visible.Where(i => i.EndedAt != null);
        var rows = await visible.AsNoTracking().OrderByDescending(i => i.StartedAt).ThenBy(i => i.Id).Skip(offset).Take(Page + 1).ToArrayAsync(ct); var ids = rows.Take(Page).Select(i => i.Id).ToArray(); var owners = rows.Select(i => i.CompanyId).Distinct().ToArray();
        var companies = await db.Companies.AsNoTracking().Where(c => owners.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => new ReviewCompanyDto(c.Id, c.Code, c.Name), ct);
        var tasks = (await db.WorkflowTasks.AsNoTracking().Where(t => ids.Contains(t.InstanceId) && t.State == WorkflowRuntime.Open).Select(t => new { t.InstanceId, t.DueAt }).ToArrayAsync(ct)).ToLookup(t => t.InstanceId);
        var items = rows.Take(Page).Select(i => new WorkflowRunRowDto(i.Id, companies[i.CompanyId], i.SubjectType, i.Reference, i.VersionNo, i.State, i.BlockCode, tasks[i.Id].Count(), tasks[i.Id].Count(t => t.DueAt <= now), i.StartedAt, i.EndedAt)).ToArray();
        await RiskCommands.Audit(h, RunRead, "Success");
        return Results.Json(new WorkflowRunPageDto(items, offset, Page, rows.Length > Page, Starter(h, a)), RiskCommands.Json);
    }
    private static async Task<IResult> RunDetail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, CanRead); if (failure != null) return failure;
        if (await DescribeRun(h, db, a!, id, h.RequestAborted) is not { } dto) return await RiskCommands.Fail(h, RunRead, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, RunRead, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshRun(HttpContext h) => async (db, actor, _, id, ct) => await DescribeRun(h, db, actor, id, ct);
    private static async Task<WorkflowRunDto?> DescribeRun(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        if (await VisibleRuns(db, a).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } i) return null;
        var s = await WorkflowRunEngine.Load(db, i, ct); var now = RiskCommands.Now(h); var open = i.EndedAt == null; var operates = open && Operator(h, a) && !s.Wrote(a.Id); var votes = open && Voter(h, a); var accounts = Accounts(h);
        var company = await db.Companies.AsNoTracking().Where(c => c.Id == i.CompanyId).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).SingleAsync(ct); var code = await db.WorkflowDefinitions.Where(d => d.Id == i.DefinitionId).Select(d => d.Code).SingleAsync(ct);
        Task<int> Pinned(Guid setting, long revision) => db.WorkflowSettingRevisions.Where(r => r.SettingId == setting && r.Revision == revision).Select(r => r.VersionNo).SingleAsync(ct);
        var events = await db.WorkflowInstanceEvents.AsNoTracking().Where(e => e.InstanceId == id).OrderByDescending(e => e.Revision).ThenByDescending(e => e.Ordinal).Take(200)
            .Select(e => new WorkflowRunEventDto(e.Revision, e.Ordinal, e.Kind, e.NodeId, e.Code, e.Reason, e.PersonId, e.ActorId, e.At)).ToArrayAsync(ct);
        var people = ManagementReviewEndpoints.People(h, a.TenantId); var mine = s.Tasks.Any(t => t.State == WorkflowRuntime.Open && t.AssigneeId == a.Id);
        var assignable = operates || votes && mine ? s.Position.Active.Select(n =>
        {
            Guid[] able = [.. people.Select(p => p.Id).Where(p => Refusal(s, h, s.Node(n), p) == null)];
            return new WorkflowAssignableDto(n, able, operates && s.PersonMissing(accounts, s.Node(n)) ? [.. able.Where(s.Mapped)] : []);
        }).ToArray() : [];
        var tasks = s.Tasks.Select(t =>
        {
            var live = open && t.State == WorkflowRuntime.Open; var active = live && s.Position.Active.Contains(t.NodeId); var node = s.Node(t.NodeId); var decides = active && votes && t.Step == null && t.AssigneeId == a.Id && s.Eligible(accounts, node, a.Id);
            var deputy = !decides && active && votes && t.Step == null && t.AssigneeId != a.Id && !s.Authors.Contains(a.Id) && s.DeputyRefusal(accounts, t, a.Id, now) == null;
            return new WorkflowTaskDto(t.Id, t.NodeId, node.Label, t.Step, t.AssigneeId, t.State, live ? Phase(t, now) : null, t.OpenedAt, t.DueAt, t.EscalateAt, t.EscalationId, t.Outcome, t.Reason, t.DecidedBy, t.DecidedAt, t.DecidedAsDeputy,
                decides || deputy ? [.. WorkflowRuntime.Votes.Where(v => s.Content.Edges.Any(e => e.From == t.NodeId && e.Outcome == v))] : [], deputy, active && (operates || votes && t.AssigneeId == a.Id));
        }).ToArray();
        var named = tasks.SelectMany(t => new[] { t.AssigneeId, t.DecidedBy ?? Guid.Empty, t.EscalationId ?? Guid.Empty }).Concat(events.SelectMany(e => new[] { e.ActorId ?? Guid.Empty, e.PersonId ?? Guid.Empty })).Concat(assignable.SelectMany(x => x.People)).Append(i.StartedBy).ToHashSet();
        // While a run is open the live position is shown; the stored one is the last word of a finished run.
        var trace = JsonSerializer.Deserialize<WorkflowTrace[]>(i.TraceJson, RiskCommands.Json) ?? []; var moved = open && (s.Position.Outcome != WorkflowPolicy.Waiting || !s.Position.Trace.SequenceEqual(trace));
        return new(i.Id, company, i.SubjectType, i.SubjectId, i.Reference, s.Source?.Href, s.Source == null ? "UNAVAILABLE" : s.Source.Waiting ? "WAITING" : "MOVED_ON", i.DefinitionId, code, i.VersionNo, await Pinned(i.CalendarId, i.CalendarRevision),
            await Pinned(i.ApproversId, i.ApproversRevision), s.Calendar.TimeZone, i.State, i.BlockCode, i.Revision, i.Version, s.Content, open ? s.Position.Trace : trace, tasks, events, assignable, [.. people.Where(p => named.Contains(p.Id))],
            i.StartedBy, i.StartedAt, i.EndedAt, now, open && (moved || i.State == WorkflowRuntime.Blocked) && (Starter(h, a) || operates || votes), assignable.Any(x => x.Additional.Length > 0), operates);
    }
}
