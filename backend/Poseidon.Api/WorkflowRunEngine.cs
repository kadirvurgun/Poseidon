using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Operator configuration. 0 switches the periodic check off; the screen then offers the same check as a command.
public sealed class WorkflowRuntimeSettings { public int AdvanceSeconds { get; set; } = 60; }

// People who can get a task: a current human account of exactly one membership with the permission, inside the vessel of the record.
// The permission is checked again when the person acts, so an old assignment gives no right.
internal static class WorkflowPeople
{
    internal static Membership? Find(FederationSettings settings, Guid tenant, Guid person)
    {
        var rows = settings.Memberships.Where(m => m.TenantId == tenant && m.ActorId == person).Take(2).ToArray();
        return rows.Length == 1 && rows[0].ActorKind == "Human" && ActorResolver.TrustedRoleContext(rows[0].RoleReferences) != null ? rows[0] : null;
    }
    internal static bool Holds(FederationSettings settings, Guid tenant, Guid person, WorkflowStep? step, Guid? vessel = null)
    {
        if (Find(settings, tenant, person) is not { } m) return false;
        var held = ActorResolver.TrustedPermissions(m.Permissions);
        return held.Contains("directory.read") && held.Contains(WorkflowPolicy.ReadPermission) && (step == null ? held.Contains(WorkflowPolicy.TaskPermission) : step.Permission == null || held.Contains(step.Permission)) &&
            (vessel == null || m.TenantWideRead || m.TenantWideManage || (m.VesselGrants ?? []).Any(g => g.VesselId == vessel));
    }
}

// The pinned texts of one run together with the live state of its record.
internal sealed record WorkflowRunState(WorkflowInstance Instance, WorkflowSubject Subject, WorkflowContent Content, WorkflowCalendarContent Calendar, WorkflowApproversContent Approvers, WorkflowSource? Source,
    List<WorkflowTask> Tasks, Guid[] Authors, WorkflowPosition Position)
{
    internal WorkflowNode Node(string id) => Content.Nodes.Single(n => n.Id == id);
    internal WorkflowStep? Step(WorkflowNode n) => n.Step == null ? null : Subject.Steps.SingleOrDefault(s => s.Code == n.Step);
    // Nobody decides on an own record. An additional decision is one per person and run; the module's rule about earlier deciders is kept as well.
    internal bool Eligible(FederationSettings settings, WorkflowNode node, Guid person)
    {
        var step = Step(node); if (node.Step != null && step == null || Authors.Contains(person) || !WorkflowPeople.Holds(settings, Instance.TenantId, person, step, Instance.VesselId)) return false;
        if (step == null) return !Voted(person) && Source?.Results.Any(r => r.PersonId == person) != true;
        return !Voted(person) && (!step.Excluded.Contains(WorkflowCatalog.EarlierDecider) || Source?.Results.Any(r => r.PersonId == person) != true);
    }
    // One additional decision per person and run: the own vote, a vote given as deputy, and a slot whose decision a deputy gave for this person.
    internal bool Voted(Guid person) => Tasks.Any(t => t is { Step: null, State: WorkflowRuntime.Done } && (t.DecidedBy == person || t.DecidedAsDeputy && t.AssigneeId == person));
    // 54.03 paragraph 311: the deputy acts in the principal's slot, needs an own current membership with the task right in the vessel, and is
    // refused on a record that the deputy or the principal wrote. null: the person may decide this task now as the assignee's deputy.
    internal string? DeputyRefusal(FederationSettings settings, WorkflowTask task, Guid person, DateTimeOffset now)
    {
        if (task.Step != null) return "workflow_module_decision";
        if (WorkflowSettingPolicy.DeputyFailure(Approvers, task.AssigneeId, person, [.. Authors, .. Source?.Authors ?? []], Voted(person), now) is { } failure) return failure;
        return Eligible(settings, Node(task.NodeId), person) ? null : "separation_of_duties";
    }
    // The people who wrote or sent the record, at the start of the run and now. They do not steer who decides about it either.
    internal bool Wrote(Guid person) => Authors.Contains(person) || Source?.Authors.Contains(person) == true;
    // Approvals that are given, and open tasks of people who can still decide. Below the needed number a person is missing.
    internal bool PersonMissing(FederationSettings settings, WorkflowNode node) => Tasks.Count(t => t.NodeId == node.Id && t is { State: WorkflowRuntime.Done, Outcome: WorkflowCatalog.Approve }) +
        Tasks.Count(t => t.NodeId == node.Id && t.State == WorkflowRuntime.Open && Eligible(settings, node, t.AssigneeId)) < WorkflowRuntime.Needed(node);
    // Everybody whom the approved texts of this run name for any step, for an additional decision or for the escalation.
    internal bool Mapped(Guid person) => Approvers.EscalationId == person || Approvers.Steps.Any(x => x.People.Contains(person)) || Content.Nodes.Any(n => n.Named.Contains(person));
    internal int? Minutes(WorkflowNode n) => n.Step == null ? Approvers.AdditionalMinutes : Approvers.Steps.SingleOrDefault(s => s.Step == n.Step)?.DurationMinutes;
}

// 54.03 §7-9: moves a run to where its record and its votes are. It writes only workflow rows. Two callers, the same rules: a person's command and
// the periodic check. Nobody is approved by time, and the number of needed people never becomes smaller.
internal static class WorkflowRunEngine
{
    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("workflow_run_content_unavailable");
    internal static async Task<WorkflowRunState> Load(PoseidonDbContext db, WorkflowInstance i, CancellationToken ct)
    {
        var content = Read<WorkflowContent>(await db.WorkflowDefinitionRevisions.Where(r => r.DefinitionId == i.DefinitionId && r.Revision == i.DefinitionRevision).Select(r => r.ContentJson).SingleAsync(ct));
        var calendar = Read<WorkflowCalendarContent>(await db.WorkflowSettingRevisions.Where(r => r.SettingId == i.CalendarId && r.Revision == i.CalendarRevision).Select(r => r.ContentJson).SingleAsync(ct));
        var approvers = Read<WorkflowApproversContent>(await db.WorkflowSettingRevisions.Where(r => r.SettingId == i.ApproversId && r.Revision == i.ApproversRevision).Select(r => r.ContentJson).SingleAsync(ct));
        var subject = WorkflowCatalog.Definable(i.SubjectType) ?? throw new InvalidDataException("workflow_subject_unavailable");
        var source = await WorkflowSources.Load(db, i.SubjectType, i.SubjectId, i.Cycle, ct); var tasks = await db.WorkflowTasks.Where(t => t.InstanceId == i.Id).OrderBy(t => t.OpenedAt).ThenBy(t => t.Id).ToListAsync(ct);
        var authors = RiskCommands.AuthorIds(i.AuthorsJson);
        return new(i, subject, content, calendar, approvers, source, tasks, authors, Place(i, subject, content, source, tasks, authors));
    }
    private static WorkflowPosition Place(WorkflowInstance i, WorkflowSubject subject, WorkflowContent content, WorkflowSource? source, IEnumerable<WorkflowTask> tasks, Guid[] authors) =>
        WorkflowRuntime.Position(content, subject, Read<Dictionary<string, string?>>(i.FactsJson), source?.Waiting == true, authors,
            [.. tasks.Where(t => t is { Step: null, State: WorkflowRuntime.Done }).Select(t => new WorkflowVote(t.NodeId, t.DecidedBy!.Value, t.Outcome!))], source?.Results ?? []);

    internal static WorkflowTask? NewTask(WorkflowRunState s, WorkflowNode node, Guid person, DateTimeOffset now)
    {
        if (s.Minutes(node) is not { } minutes || WorkflowSettingPolicy.Due(s.Calendar, now, minutes) is not { } due) return null;
        var remind = s.Approvers.ReminderMinutes is { } before ? before < minutes ? WorkflowSettingPolicy.Due(s.Calendar, now, minutes - before) : now : (DateTimeOffset?)null;
        var escalate = s.Approvers is { EscalationMinutes: { } late, EscalationId: not null } ? WorkflowSettingPolicy.Due(s.Calendar, now, minutes + late) : null;
        return new() { TenantId = s.Instance.TenantId, Id = Guid.NewGuid(), InstanceId = s.Instance.Id, NodeId = node.Id, Step = node.Step, AssigneeId = person, OpenedAt = now, DueAt = due, RemindAt = remind, EscalateAt = escalate, EscalationId = escalate == null ? null : s.Approvers.EscalationId };
    }

    // Returns the events of a change that a command already made (a vote, a new person) together with what follows from it. false: nothing changed.
    internal static async Task<bool> Advance(PoseidonDbContext db, FederationSettings settings, WorkflowInstance i, Guid? actor, DateTimeOffset now, List<WorkflowInstanceEvent> events, CancellationToken ct)
    {
        if (i.EndedAt != null) return false;
        var loaded = await Load(db, i, ct); var tracked = db.ChangeTracker.Entries<WorkflowTask>().Select(e => e.Entity).Where(t => t.InstanceId == i.Id).ToArray();
        // A task that the command has just added is not in the database yet.
        foreach (var t in tracked) if (!loaded.Tasks.Contains(t)) loaded.Tasks.Add(t);
        var s = loaded with { Position = Place(i, loaded.Subject, loaded.Content, loaded.Source, loaded.Tasks, loaded.Authors) }; var p = s.Position;
        void Event(string kind, string? node = null, string? code = null, Guid? person = null) => events.Add(new() { Kind = kind, NodeId = node, Code = code, PersonId = person });

        var recorded = await db.WorkflowInstanceEvents.Where(e => e.InstanceId == i.Id && e.Kind == "MODULE_DECISION").Select(e => e.NodeId).ToArrayAsync(ct);
        foreach (var t in p.Trace.Where(t => t.Kind == WorkflowPolicy.Approval && t.Result != WorkflowPolicy.Waiting && !recorded.Contains(t.NodeId)))
        {
            var node = s.Node(t.NodeId); if (node.Step == null || s.Source?.Results.LastOrDefault(r => r.Step == node.Step) is not { } result) continue;
            Event("MODULE_DECISION", node.Id, result.Outcome, result.PersonId);
            if (s.Tasks.FirstOrDefault(x => x.NodeId == node.Id && x.State == WorkflowRuntime.Open && x.AssigneeId == result.PersonId) is { } own) (own.State, own.Outcome, own.DecidedBy, own.DecidedAt) = (WorkflowRuntime.Done, result.Outcome, result.PersonId, result.At);
        }
        foreach (var t in s.Tasks.Where(t => t.State == WorkflowRuntime.Open && !p.Active.Contains(t.NodeId))) t.State = WorkflowRuntime.Closed;

        string state = p.Outcome == WorkflowPolicy.Waiting ? WorkflowRuntime.Running : p.Outcome; var code = p.Code;
        foreach (var node in p.Active.Select(s.Node))
        {
            var people = node.Step == null ? node.Named : s.Approvers.Steps.SingleOrDefault(x => x.Step == node.Step)?.People ?? [];
            foreach (var person in people.Where(x => s.Eligible(settings, node, x) && !s.Tasks.Any(t => t.NodeId == node.Id && t.AssigneeId == x)))
            {
                if (NewTask(s, node, person, now) is not { } task) { (state, code) = (WorkflowRuntime.Blocked, WorkflowRuntime.DueUnresolved); break; }
                s.Tasks.Add(task); db.WorkflowTasks.Add(task); Event("TASK_ASSIGNED", node.Id, null, person);
            }
            if (code == null && s.PersonMissing(settings, node)) (state, code) = (WorkflowRuntime.Blocked, WorkflowRuntime.ApproverUnavailable);
        }
        var trace = JsonSerializer.Serialize(p.Trace, RiskCommands.Json);
        if (state != i.State || code != i.BlockCode) Event(state switch { WorkflowRuntime.Blocked => "BLOCKED", WorkflowRuntime.Running => "UNBLOCKED", _ => "FINISHED" }, null, state == WorkflowRuntime.Blocked ? code : state);
        if (events.Count == 0 && trace == i.TraceJson && !db.ChangeTracker.Entries<WorkflowTask>().Any(e => e.State is EntityState.Added or EntityState.Modified)) return false;
        i.TraceJson = trace; i.State = state; i.BlockCode = state == WorkflowRuntime.Blocked ? code : null; if (!WorkflowRuntime.OpenStates.Contains(state)) i.EndedAt = now;
        await Save(db, i, actor, now, events, ct);
        return true;
    }
    // One revision per change; its events carry the same number.
    internal static async Task Save(PoseidonDbContext db, WorkflowInstance i, Guid? actor, DateTimeOffset now, IEnumerable<WorkflowInstanceEvent> events, CancellationToken ct)
    {
        i.Revision++; i.SavedAt = now; var n = 0;
        foreach (var e in events) { e.TenantId = i.TenantId; e.InstanceId = i.Id; e.Revision = i.Revision; e.Ordinal = n++; e.ActorId ??= actor; e.At = now; db.WorkflowInstanceEvents.Add(e); }
        await db.SaveChangesAsync(ct);
    }
}

// The periodic check. Identity: the system actor "system:workflow-runtime". It reads the modules' recorded decisions and moves the runs; it gives no
// vote and decides nothing. The only cross-tenant read is the list of tenants with open runs, read with a context that never writes.
public sealed class WorkflowRunWorker(IConfiguration configuration, IHostEnvironment environment, WorkflowRuntimeSettings options, FederationSettings settings, TimeProvider time, ILogger<WorkflowRunWorker> logger) : BackgroundService
{
    public const string ActorId = "system:workflow-runtime";
    private const int TenantsPerRun = 64;
    private Guid cursor = Guid.Empty;
    private PoseidonDbContext? Open(Guid tenant)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        return string.IsNullOrWhiteSpace(connection) ? null : new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant,
            new ActorContext(ActorId, "System", Guid.NewGuid().ToString("N"), Source: "WorkflowRuntime"), timeProvider: time);
    }
    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        Guid[] due; var moved = 0;
        await using (var scan = Open(Guid.Empty))
        {
            if (scan == null) return 0;
            due = await scan.WorkflowInstances.IgnoreQueryFilters().AsNoTracking().Where(i => i.EndedAt == null).Select(i => i.TenantId).Distinct().OrderBy(t => t).ToArrayAsync(ct);
        }
        var tenants = due.Where(t => t.CompareTo(cursor) > 0).Concat(due.Where(t => t.CompareTo(cursor) <= 0)).Take(TenantsPerRun).ToArray(); if (tenants.Length > 0) cursor = tenants[^1];
        foreach (var tenant in tenants)
        {
            try
            {
                await using var db = Open(tenant); if (db == null) return moved;
                foreach (var id in await db.WorkflowInstances.AsNoTracking().Where(i => i.EndedAt == null).OrderBy(i => i.SavedAt).ThenBy(i => i.Id).Select(i => i.Id).ToArrayAsync(ct))
                {
                    try { db.ChangeTracker.Clear(); if (await db.WorkflowInstances.SingleOrDefaultAsync(i => i.Id == id, ct) is { } run && await WorkflowRunEngine.Advance(db, settings, run, null, time.GetUtcNow(), [], ct)) moved++; }
                    // A command on the same run wins; the next check sees its result. One unreadable run does not stop the others.
                    catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested)) { logger.LogWarning("Workflow run {RunId} could not be checked ({ExceptionType}).", id, e.GetType().Name); }
                }
            }
            catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested)) { logger.LogWarning("Workflow runs of one tenant could not be checked ({ExceptionType}).", e.GetType().Name); }
        }
        return moved;
    }
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.AdvanceSeconds is < 5 or > 3600) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(options.AdvanceSeconds), time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("The workflow check is unavailable ({ExceptionType}).", e.GetType().Name); }
        }
    }
}
