namespace Poseidon.Domain;

// OFF-07 (RAD-001-AC5, docs/analysis/rad-001-002-gap-20261213.md "OFF-07", §5 Non-goals, §6, §7.5).
// "Maintenance record completed locally, sent on reconnect": a device may mark the work it executes as completed while
// offline. The replay records that statement as a COMPLETION REQUEST, an immutable attributed record that is pending
// review. D-STATE-01 (the work order completion state dictionary) is an open human decision, so this package never
// invents a completion state: a request never moves the execution to EVIDENCE_SUBMITTED, VERIFIED or CLOSED, never
// produces a Verified/Effective statement and is never shown as "completed". The only online path that changes the
// execution state stays the existing attributed SUBMIT -> VERIFY -> CLOSE transitions (WorkOrderExecutionPolicy.Apply).
public static class WorkOrderCompletionRequestRules
{
    public const string EvidenceOperation = "work-order.execution-evidence.v1";
    public const string CompletionOperation = "work-order.completion-request.v1";
    public static readonly string[] Operations = [EvidenceOperation, CompletionOperation];

    // The only state a request has until D-STATE-01 is decided.
    public const string PendingReview = "PENDING_REVIEW";
    public static readonly string[] States = [PendingReview];
    public const string Provenance = "OfflineCapturedUnverified";

    public const string Committed = "Committed", CompletionRequested = "CompletionRequested", MaterialConflict = "MaterialConflict", ServerRetained = "ServerRetained";
    public static readonly string[] Results = [Committed, CompletionRequested, MaterialConflict, ServerRetained];
    public const string KeepServer = "keepServer", UseCaptured = "useCaptured";
    public const string KeepServerReason = "CURRENT_SERVER_RETAINED", UseCapturedReason = "INPUT_CORRECTED";
    public const string InProgress = "IN_PROGRESS";

    // The server's re-evaluation of the request against the CURRENT online submit rules (WorkOrderExecutionPolicy.Apply
    // "SUBMIT"), recorded for the reviewer. None of these codes means complete, ready or verified.
    public const string NoEvidenceRecorded = "NO_EVIDENCE_RECORDED", RequiredEvidenceMissing = "REQUIRED_EVIDENCE_MISSING",
        RequiredEvidenceUnconfigured = "REQUIRED_EVIDENCE_POLICY_UNCONFIGURED", EvidencePendingHumanReview = "EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW";
    public static readonly string[] Evaluations = [NoEvidenceRecorded, RequiredEvidenceMissing, RequiredEvidenceUnconfigured, EvidencePendingHumanReview];

    public static string Evaluate(WorkOrderExecutionContent content)
    {
        var gate = WorkOrderExecutionPolicy.Gate(content);
        if (gate.State == "MISSING") return RequiredEvidenceMissing;
        if (WorkOrderExecutionPolicy.PresentKinds(content.Evidence).Length == 0) return NoEvidenceRecorded;
        return gate.State == "REVIEW_REQUIRED" ? RequiredEvidenceUnconfigured : EvidencePendingHumanReview;
    }

    // What the server knows about the evidence capture the device named as the last one before it marked completion
    // (its own earlier capture on the same enrollment), and about that capture's explicit conflict resolution, if any.
    public sealed record Predecessor(string Operation, string Result, uint ServerVersion, string? ResolutionResult = null, uint? ResolutionServerVersion = null);

    // The server version the device's completion statement was made against. Without a predecessor this is the
    // enrollment base. After the device's own committed capture (or its own explicit resolution capture, whose human saw
    // the server record when choosing) it is the version that capture left behind, so the device's own evidence never
    // makes its completion conflict. A predecessor that is still an unresolved conflict, or that names a completion,
    // yields null: the completion is then a material conflict too.
    // OFF-07 QA #2: a conflicted predecessor later resolved by keepServer (ServerRetained) discarded the very local evidence
    // the completion statement relied on; the completion is then a material conflict as well (never a silent request).
    public static uint? ChainBase(uint enrollmentBase, Predecessor? predecessor)
    {
        if (predecessor == null) return enrollmentBase;
        if (predecessor.Operation != EvidenceOperation) return null;
        if (predecessor.Result is Committed or ServerRetained) return predecessor.ServerVersion;
        if (predecessor.Result == MaterialConflict && predecessor.ResolutionResult == Committed) return predecessor.ResolutionServerVersion;
        return null;
    }

    // A completion request is recorded only while the execution is still IN_PROGRESS at exactly the version the device
    // saw; anything else (already submitted, verified, closed, returned, or other evidence written meanwhile) is a
    // material conflict for an explicit human choice. Keeping the server value records nothing.
    public static string Result(bool resolution, string? choice, string executionState, uint serverVersion, uint? baseVersion) =>
        resolution && choice == KeepServer ? ServerRetained
        : executionState == InProgress && baseVersion is { } b && b == serverVersion ? CompletionRequested
        : MaterialConflict;

    public static bool ValidChoice(string? choice, string? reason) =>
        choice == KeepServer && reason == KeepServerReason || choice == UseCaptured && reason == UseCapturedReason;

    // Choices offered for a completion conflict: a request against the current record can only be made while the
    // execution is still IN_PROGRESS; otherwise the server value is kept (nothing is requested).
    public static string[] Choices(string executionState) => executionState == InProgress ? [KeepServer, UseCaptured] : [KeepServer];

    // Invariant checked after every replay: a completion request leaves the execution state exactly as it was.
    public static bool StateUnchanged(string before, string after) => before == after;
}
