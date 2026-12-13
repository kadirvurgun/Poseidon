using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OFF-07 (RAD-001-AC5): an offline "completed locally" statement is only ever a completion REQUEST pending review.
// D-STATE-01 is open, so no completion state is invented; the device's own earlier evidence never makes its completion
// conflict, while any other server change does (no silent last-write-wins).
[Trait("Requirement", "RAD-001-AC5")]
public sealed class WorkOrderCompletionRequestRulesTests
{
    private static readonly Guid Actor = Guid.Parse("00000000-0000-4000-8000-0000000000a5");
    private static WorkOrderExecutionContent Content(string[]? required, WorkOrderEvidence evidence, string state = "IN_PROGRESS") =>
        WorkOrderExecutionPolicy.Released(Actor, DateTimeOffset.UnixEpoch, new string('A', 64), required) with { State = state, Evidence = evidence };

    [Fact]
    public void Only_pending_review_exists_and_no_result_or_state_names_a_completion()
    {
        Assert.Equal(["PENDING_REVIEW"], WorkOrderCompletionRequestRules.States);
        Assert.DoesNotContain(WorkOrderCompletionRequestRules.Results, r => r.Contains("Verified", StringComparison.OrdinalIgnoreCase) || r == "Completed");
        Assert.DoesNotContain(WorkOrderCompletionRequestRules.Evaluations, e => e.Contains("VERIFIED", StringComparison.Ordinal) || e.Contains("READY", StringComparison.Ordinal) ||
            e.Contains("COMPLETE", StringComparison.Ordinal));
        Assert.Equal(["work-order.execution-evidence.v1", "work-order.completion-request.v1"], WorkOrderCompletionRequestRules.Operations);
    }

    [Fact]
    public void A_request_is_recorded_only_while_in_progress_at_the_version_the_device_saw()
    {
        Assert.Equal("CompletionRequested", WorkOrderCompletionRequestRules.Result(false, null, "IN_PROGRESS", 12, 12));
        Assert.Equal("MaterialConflict", WorkOrderCompletionRequestRules.Result(false, null, "IN_PROGRESS", 13, 12));
        foreach (var state in new[] { "RELEASED", "EVIDENCE_SUBMITTED", "VERIFIED", "CLOSED" })
            Assert.Equal("MaterialConflict", WorkOrderCompletionRequestRules.Result(false, null, state, 12, 12));
        Assert.Equal("MaterialConflict", WorkOrderCompletionRequestRules.Result(false, null, "IN_PROGRESS", 12, null));
        Assert.Equal("ServerRetained", WorkOrderCompletionRequestRules.Result(true, "keepServer", "CLOSED", 15, 15));
        Assert.Equal("CompletionRequested", WorkOrderCompletionRequestRules.Result(true, "useCaptured", "IN_PROGRESS", 15, 15));
        Assert.Equal("MaterialConflict", WorkOrderCompletionRequestRules.Result(true, "useCaptured", "VERIFIED", 15, 15));
    }

    [Fact]
    public void The_device_own_recorded_evidence_is_the_base_of_its_completion_and_an_open_conflict_is_not()
    {
        const string evidence = WorkOrderCompletionRequestRules.EvidenceOperation;
        Assert.Equal(12u, WorkOrderCompletionRequestRules.ChainBase(12, null));
        Assert.Equal(13u, WorkOrderCompletionRequestRules.ChainBase(12, new(evidence, "Committed", 13)));
        Assert.Null(WorkOrderCompletionRequestRules.ChainBase(12, new(evidence, "MaterialConflict", 14)));
        Assert.Equal(15u, WorkOrderCompletionRequestRules.ChainBase(12, new(evidence, "MaterialConflict", 14, "Committed", 15)));
        // OFF-07 QA #2: keepServer discarded the local evidence the completion relied on -> the completion conflicts.
        Assert.Null(WorkOrderCompletionRequestRules.ChainBase(12, new(evidence, "MaterialConflict", 14, "ServerRetained", 14)));
        Assert.Equal("MaterialConflict", WorkOrderCompletionRequestRules.Result(false, null, "IN_PROGRESS", 14,
            WorkOrderCompletionRequestRules.ChainBase(12, new(evidence, "MaterialConflict", 14, "ServerRetained", 14))));
        // The device's own explicit keepServer resolution capture, named directly, is a base the human saw.
        Assert.Equal(14u, WorkOrderCompletionRequestRules.ChainBase(12, new(evidence, "ServerRetained", 14)));
        Assert.Null(WorkOrderCompletionRequestRules.ChainBase(12, new(evidence, "MaterialConflict", 14, "MaterialConflict", 16)));
        // A completion can never be the predecessor of a completion.
        Assert.Null(WorkOrderCompletionRequestRules.ChainBase(12, new(WorkOrderCompletionRequestRules.CompletionOperation, "CompletionRequested", 12)));
    }

    [Fact]
    public void Server_evaluation_follows_the_current_online_submit_rules_and_never_reports_ready()
    {
        var reading = new WorkOrderEvidence([new("FICTIONAL-VIB", "4.2", "mm/s")], [], []);
        Assert.Equal("REQUIRED_EVIDENCE_MISSING", WorkOrderCompletionRequestRules.Evaluate(Content(["READING", "WORK_DONE"], reading)));
        Assert.Equal("NO_EVIDENCE_RECORDED", WorkOrderCompletionRequestRules.Evaluate(Content(null, WorkOrderEvidence.Empty)));
        Assert.Equal("REQUIRED_EVIDENCE_POLICY_UNCONFIGURED", WorkOrderCompletionRequestRules.Evaluate(Content(null, reading)));
        Assert.Equal("EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW", WorkOrderCompletionRequestRules.Evaluate(Content(["READING"], reading)));
        // Agrees with the online SUBMIT gate: missing/no evidence is refused there too.
        Assert.Equal("required_evidence_missing", WorkOrderExecutionPolicy.Apply(Content(["READING", "WORK_DONE"], reading), "SUBMIT", Actor, DateTimeOffset.UnixEpoch,
            expectedEvidenceHash: WorkOrderExecutionPolicy.EvidenceHash(reading)).Error?.Code);
    }

    [Fact]
    public void Choices_and_reasons_are_closed()
    {
        Assert.Equal(["keepServer", "useCaptured"], WorkOrderCompletionRequestRules.Choices("IN_PROGRESS"));
        foreach (var state in new[] { "EVIDENCE_SUBMITTED", "VERIFIED", "CLOSED", "RELEASED" })
            Assert.Equal(["keepServer"], WorkOrderCompletionRequestRules.Choices(state));
        Assert.True(WorkOrderCompletionRequestRules.ValidChoice("keepServer", "CURRENT_SERVER_RETAINED"));
        Assert.True(WorkOrderCompletionRequestRules.ValidChoice("useCaptured", "INPUT_CORRECTED"));
        Assert.False(WorkOrderCompletionRequestRules.ValidChoice("useCaptured", "CURRENT_SERVER_RETAINED"));
        Assert.False(WorkOrderCompletionRequestRules.ValidChoice("complete", "INPUT_CORRECTED"));
        Assert.True(WorkOrderCompletionRequestRules.StateUnchanged("IN_PROGRESS", "IN_PROGRESS"));
        Assert.False(WorkOrderCompletionRequestRules.StateUnchanged("IN_PROGRESS", "EVIDENCE_SUBMITTED"));
    }
}
