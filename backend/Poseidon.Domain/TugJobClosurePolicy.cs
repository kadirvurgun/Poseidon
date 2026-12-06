namespace Poseidon.Domain;

// Verification and Evidence: the state of the check by another person and the number of evidence entries. Left out of the stored request when unknown,
// so requests from before these fields read as they were written.
public sealed record TugClosureExecution(Guid Id, Guid TugId, long Revision, string State)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Verification { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? Evidence { get; init; }
    // In a stored request: the deviation the operation had (REJECTED | NO_EVIDENCE) and how the person who asked answered it.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Deviation { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Answer { get; init; }
}
// How the person who asks to close answers a deviation of one operation.
public sealed record TugClosureDeviationAnswer(Guid ExecutionId, string Text);
public sealed record TugClosureFacts(string JobStatus, Guid[] AcceptedTugs, TugClosureExecution[] Executions);

// 60.02 paragraph 95-100: request-closure {outcome, closure_note} after every execution has ended, then an independent person verifies the record
// and closes it or sends it back. What must be checked before closing is a company rule (TUG_JOB_CLOSURE_RULE), not a list of this product.
// The closing says that the record is complete; it is no statement that the operation was safe.
public static class TugJobClosurePolicy
{
    public const string SourceVersion = "60.02:p72,p95-102,p835-837";
    public const string Request = "REQUEST", Close = "CLOSE", Return = "RETURN", Withdraw = "WITHDRAW";
    public static readonly string[] Actions = [Request, Close, Return, Withdraw], Decisions = [Close, Return, Withdraw];
    public const string Completed = "COMPLETED", Aborted = "ABORTED";
    public static readonly string[] Outcomes = [Completed, Aborted];
    public const string ClosePermission = "tug.job.closure.verify";
    public const int NoteMin = 10, NoteMax = 2000;

    public static bool Note(string? text) => text != null && text.Length <= NoteMax && text.Trim().Length >= NoteMin && !text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));
    // Open: a request that nobody answered yet. The job itself stays Submitted until somebody closes it.
    public static bool Open(string? latestAction) => latestAction == Request;

    // Everything that still stands in the way. An accepted tug that never started has to be withdrawn from the job or finish its work first.
    public static string[] Blockers(TugClosureFacts f, string? outcome)
    {
        var b = new List<string>();
        if (f.JobStatus != TugJobLifecycle.Submitted) b.Add("job_not_submitted");
        if (f.Executions.Length == 0) b.Add("execution_missing");
        if (f.Executions.Any(e => e.State is not (TowageExecutionPolicy.Completed or TowageExecutionPolicy.Aborted))) b.Add("execution_not_finished");
        if (f.AcceptedTugs.Any(t => f.Executions.All(e => e.TugId != t))) b.Add("assigned_tug_without_execution");
        // An ended operation needs an evidence entry (60.02 paragraph 95) while one can still be added: until its check is recorded.
        if (f.Executions.Any(e => e.State is TowageExecutionPolicy.Completed or TowageExecutionPolicy.Aborted && e.Verification is null or TowageExecutionPolicy.Pending && e.Evidence is not > 0)) b.Add("execution_evidence_missing");
        if (outcome == Completed && f.Executions.All(e => e.State != TowageExecutionPolicy.Completed) || outcome == Aborted && f.Executions.All(e => e.State != TowageExecutionPolicy.Aborted)) b.Add("outcome_without_execution");
        return [.. b];
    }

    public const string Rejected = "REJECTED", NoEvidence = "NO_EVIDENCE";
    // What can no longer be corrected and must be answered in the request: a check that another person rejected (final), and an operation that was checked
    // without any evidence entry (no evidence can be added any more). Neither blocks closing; both are stated, pinned and shown to the person who decides.
    public static (Guid Execution, string Kind)[] Deviations(TugClosureFacts f) => [.. f.Executions.Where(e => e.State is TowageExecutionPolicy.Completed or TowageExecutionPolicy.Aborted)
        .Select(e => (e.Id, Kind: e.Verification == TowageExecutionPolicy.Rejected ? Rejected : e.Verification == TowageExecutionPolicy.Verified && e.Evidence is not > 0 ? NoEvidence : null))
        .Where(x => x.Kind != null).Select(x => (x.Id, x.Kind!)).OrderBy(x => x.Id)];
    // Every deviation has exactly one answer of 10 to 2000 characters, and nothing else is answered.
    public static bool Answered((Guid Execution, string Kind)[] deviations, IReadOnlyCollection<TugClosureDeviationAnswer>? answers) =>
        (answers ?? []).Select(a => a.ExecutionId).Order().SequenceEqual(deviations.Select(d => d.Execution)) && (answers ?? []).All(a => Note(a.Text));

    // The work a request reports on: the same operations in the same state. A later check by another person is fine, unless it rejected the record; every
    // deviation found now must have been answered in the request. A new entry in the ledger alone (a note, the check itself) changes nothing.
    public static bool SameWork(IEnumerable<TugClosureExecution> now, IEnumerable<TugClosureExecution> asked)
    {
        var before = asked.ToDictionary(x => x.Id); var current = now.ToArray();
        return current.Length == before.Count && current.All(x => before.TryGetValue(x.Id, out var a) && a.State == x.State &&
            (x.Verification != TowageExecutionPolicy.Rejected || a.Verification == TowageExecutionPolicy.Rejected));
    }
    public static bool Covered(TugClosureFacts now, IEnumerable<TugClosureExecution> asked)
    {
        var answered = asked.Where(x => x.Answer != null).Select(x => (x.Id, x.Deviation)).ToHashSet();
        return Deviations(now).All(d => answered.Contains((d.Execution, d.Kind)));
    }

    // Nobody who wrote, submitted or asked to close the job answers the request; taking the own request back is no decision.
    public static string? Decide(string? latestAction, string decision, string? reason, Guid actor, IReadOnlyCollection<Guid> authors) =>
        !Decisions.Contains(decision) || !RiskPolicy.Reason(reason) ? "invalid_request" : !Open(latestAction) ? "invalid_state" :
        decision != Withdraw && (actor == Guid.Empty || authors.Contains(actor)) ? "separation_of_duties" : null;
}
