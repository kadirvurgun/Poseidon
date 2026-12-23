namespace Poseidon.Domain;

public sealed record WorkflowVote(string NodeId, Guid PersonId, string Outcome);
// A decision the owning module recorded through its own command. The workflow reads it and never writes it.
public sealed record WorkflowStepResult(string Step, string Outcome, Guid PersonId, DateTimeOffset At);
// Outcome: WAITING, BLOCKED, APPROVED, REJECTED or RETURNED. Active: the approval nodes that wait for a person now.
public sealed record WorkflowPosition(string Outcome, string? Code, WorkflowTrace[] Trace, string[] Active);

// 54.03 §7-8: where one run stands. The position is always recalculated from the pinned text, the pinned facts, the votes and the module's own
// recorded decisions, so a run can never be ahead of the module. Nobody is approved by time, by absence or by the system.
public static class WorkflowRuntime
{
    public const string Running = "RUNNING", Blocked = WorkflowPolicy.Blocked, Cancelled = "CANCELLED";
    public const string SourceChanged = "SOURCE_CHANGED", DecidedEarly = "DECIDED_EARLY", ApproverUnavailable = "APPROVER_UNAVAILABLE", DueUnresolved = "DUE_UNRESOLVED";
    public static readonly string[] States = [Running, Blocked, WorkflowPolicy.Approved, WorkflowPolicy.Rejected, WorkflowPolicy.Returned, Cancelled], OpenStates = [Running, Blocked];
    public static readonly string[] BlockCodes = [SourceChanged, DecidedEarly, ApproverUnavailable, DueUnresolved, "CONDITION_UNRESOLVED", "SEPARATION_OF_DUTIES"];
    public const string Open = "OPEN", Done = "DONE", Reassigned = "REASSIGNED", Closed = "CLOSED";
    public static readonly string[] TaskStates = [Open, Done, Reassigned, Closed], Votes = [WorkflowCatalog.Approve, WorkflowCatalog.Reject, WorkflowCatalog.Return];
    public static readonly string[] EventKinds = ["STARTED", "TASK_ASSIGNED", "VOTED", "MODULE_DECISION", "TASK_REASSIGNED", "BLOCKED", "UNBLOCKED", "FINISHED", "CANCELLED"];

    // sourceCurrent: the record still waits for a decision on exactly the submission the run was started for.
    public static WorkflowPosition Position(WorkflowContent c, WorkflowSubject subject, IReadOnlyDictionary<string, string?> facts, bool sourceCurrent, IReadOnlyCollection<Guid> authors, IReadOnlyCollection<WorkflowVote> votes, IReadOnlyCollection<WorkflowStepResult> results)
    {
        // Number 0 is the author side: an author can give no additional decision. The owning module keeps its own rule about who takes several of
        // its steps; a person who gave an additional decision is not counted a second time as the module's decider.
        var people = new Dictionary<Guid, int>(); foreach (var v in votes) people.TryAdd(v.PersonId, authors.Contains(v.PersonId) ? 0 : people.Count + 1);
        var given = votes.Select(v => new WorkflowSampleVote(v.NodeId, people[v.PersonId], v.Outcome)).ToList(); var next = people.Count + 1; var counted = new List<WorkflowStepResult>();
        foreach (var group in results.Where(r => subject.Steps.Any(s => s.Code == r.Step && s.Outcomes.Contains(r.Outcome))).GroupBy(r => r.Step))
        {
            var last = group.OrderBy(r => r.At).Last(); counted.Add(last); var number = people.TryGetValue(last.PersonId, out var known) ? known : next++;
            given.AddRange(c.Nodes.Where(n => n.Step == last.Step).Select(n => new WorkflowSampleVote(n.Id, number, last.Outcome)));
        }
        var sample = new WorkflowSample([.. subject.Fields.Select(f => new WorkflowSampleValue(f.Key, facts.GetValueOrDefault(f.Key) is null ? "NULL" : "VALUE", facts.GetValueOrDefault(f.Key)))],
            [.. c.Nodes.Where(n => n.Kind == WorkflowPolicy.Validate).Select(n => new WorkflowSampleCheck(n.Id, true))], [.. given]);
        var run = WorkflowPolicy.Simulate(c, sample); var nodes = c.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        if (run.Outcome != WorkflowPolicy.Waiting) return new(run.Outcome, run.Code, run.Trace, []);
        if (!sourceCurrent)
        {
            // The module went on without waiting for a step of the workflow. The record keeps the module's decision; the run says what was skipped.
            var passed = run.Trace.Where(t => t.Result != WorkflowPolicy.Waiting).Select(t => t.NodeId).ToHashSet(StringComparer.Ordinal);
            var early = counted.Any(r => !c.Nodes.Any(n => n.Step == r.Step && passed.Contains(n.Id)));
            return new(WorkflowPolicy.Blocked, early ? DecidedEarly : SourceChanged, run.Trace, []);
        }
        return new(WorkflowPolicy.Waiting, null, run.Trace, [.. run.Trace.Where(t => t.Result == WorkflowPolicy.Waiting && nodes[t.NodeId].Kind == WorkflowPolicy.Approval).Select(t => t.NodeId)]);
    }
    // How many more people an open node needs. A module step needs one person who can take the module's decision.
    public static int Needed(WorkflowNode n) => n.Step != null ? 1 : n.VoteMode == WorkflowPolicy.Quorum ? n.Quorum ?? 1 : n.People ?? 1;
}
