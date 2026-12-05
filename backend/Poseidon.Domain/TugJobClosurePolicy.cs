namespace Poseidon.Domain;

// Verification and Evidence: the state of the check by another person and the number of evidence entries. Left out of the stored request when unknown,
// so requests from before these fields read as they were written.
public sealed record TugClosureExecution(Guid Id, Guid TugId, long Revision, string State)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public string? Verification { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? Evidence { get; init; }
}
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
        // QA M2: a record that another person found wrong is not complete, and an ended operation needs at least one evidence entry (60.02 paragraph 95).
        if (f.Executions.Any(e => e.Verification == TowageExecutionPolicy.Rejected)) b.Add("execution_verification_rejected");
        if (f.Executions.Any(e => e.State is TowageExecutionPolicy.Completed or TowageExecutionPolicy.Aborted && e.Evidence is not > 0)) b.Add("execution_evidence_missing");
        if (outcome == Completed && f.Executions.All(e => e.State != TowageExecutionPolicy.Completed) || outcome == Aborted && f.Executions.All(e => e.State != TowageExecutionPolicy.Aborted)) b.Add("outcome_without_execution");
        return [.. b];
    }

    // The work a request reports on: the same operations in the same revision and state.
    public static bool SameWork(IEnumerable<TugClosureExecution> now, IEnumerable<TugClosureExecution> asked) => now.Select(x => (x.Id, x.Revision, x.State)).ToHashSet().SetEquals(asked.Select(x => (x.Id, x.Revision, x.State)));

    // Nobody who wrote, submitted or asked to close the job answers the request; taking the own request back is no decision.
    public static string? Decide(string? latestAction, string decision, string? reason, Guid actor, IReadOnlyCollection<Guid> authors) =>
        !Decisions.Contains(decision) || !RiskPolicy.Reason(reason) ? "invalid_request" : !Open(latestAction) ? "invalid_state" :
        decision != Withdraw && (actor == Guid.Empty || authors.Contains(actor)) ? "separation_of_duties" : null;
}
