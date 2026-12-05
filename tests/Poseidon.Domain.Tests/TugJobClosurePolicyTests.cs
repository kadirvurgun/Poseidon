using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// Closing a tug job (60.02 paragraph 95-102) and the optional fields of the tug and crew records. FICTIONAL content only.
[Trait("Requirement", "FIELDS-TUG-CREW")]
public sealed class TugJobClosurePolicyTests
{
    private static readonly Guid Tug = Guid.NewGuid(), Author = Guid.NewGuid(), Other = Guid.NewGuid();
    private const string Why = "FICTIONAL recorded reason";
    private static TugClosureExecution Work(string state, Guid? tug = null, string verification = "PENDING", int evidence = 1) => new(Guid.NewGuid(), tug ?? Tug, 1, state) { Verification = verification, Evidence = evidence };
    private static TugClosureFacts Facts(params TugClosureExecution[] work) => new(TugJobLifecycle.Submitted, [Tug], work);

    [Fact]
    public void Only_ended_work_of_every_accepted_tug_can_be_closed()
    {
        Assert.Empty(TugJobClosurePolicy.Blockers(Facts(Work("COMPLETED")), TugJobClosurePolicy.Completed));
        Assert.Equal(["execution_missing", "assigned_tug_without_execution"], TugJobClosurePolicy.Blockers(Facts(), null));
        Assert.Equal(["execution_not_finished"], TugJobClosurePolicy.Blockers(Facts(Work("SUSPENDED")), null));
        Assert.Equal(["assigned_tug_without_execution"], TugJobClosurePolicy.Blockers(Facts(Work("COMPLETED", Guid.NewGuid())), TugJobClosurePolicy.Completed));
        // The stated outcome follows the records; nobody reports a completed job without completed work.
        Assert.Equal(["outcome_without_execution"], TugJobClosurePolicy.Blockers(Facts(Work("ABORTED")), TugJobClosurePolicy.Completed));
        Assert.Contains("job_not_submitted", TugJobClosurePolicy.Blockers(Facts(Work("COMPLETED")) with { JobStatus = TugJobLifecycle.Closed }, null));
        Assert.True(TugJobLifecycle.Final(TugJobLifecycle.Closed)); Assert.False(TugJobLifecycle.Final(TugJobLifecycle.Submitted));
    }

    [Fact]
    public void A_rejected_record_or_an_ended_operation_without_evidence_is_not_closed_and_a_changed_operation_is_noticed()
    {
        Assert.Equal(["execution_verification_rejected"], TugJobClosurePolicy.Blockers(Facts(Work("COMPLETED", verification: "REJECTED")), TugJobClosurePolicy.Completed));
        Assert.Equal(["execution_evidence_missing"], TugJobClosurePolicy.Blockers(Facts(Work("ABORTED", evidence: 0)), TugJobClosurePolicy.Aborted));
        // Unknown evidence is never "enough".
        Assert.Equal(["execution_evidence_missing"], TugJobClosurePolicy.Blockers(Facts(Work("COMPLETED") with { Evidence = null }), TugJobClosurePolicy.Completed));
        var work = Work("COMPLETED");
        Assert.True(TugJobClosurePolicy.SameWork([work with { Evidence = 2, Verification = "VERIFIED" }], [work]));
        Assert.False(TugJobClosurePolicy.SameWork([work with { Revision = 2 }], [work]));
        Assert.False(TugJobClosurePolicy.SameWork([work, Work("COMPLETED")], [work]));
        // A stored request from before these fields still reads.
        var old = JsonSerializer.Deserialize<TugClosureExecution[]>($$"""[{"id":"{{work.Id}}","tugId":"{{Tug}}","revision":1,"state":"COMPLETED"}]""", JsonSerializerOptions.Web)!;
        Assert.True(TugJobClosurePolicy.SameWork([work], old));
        Assert.DoesNotContain("evidence", JsonSerializer.Serialize(old, JsonSerializerOptions.Web), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CLOSE")]
    [InlineData("RETURN")]
    public void A_person_who_took_part_never_answers_the_request(string decision)
    {
        Assert.Null(TugJobClosurePolicy.Decide("REQUEST", decision, Why, Other, [Author]));
        Assert.Equal("separation_of_duties", TugJobClosurePolicy.Decide("REQUEST", decision, Why, Author, [Author]));
        Assert.Equal("separation_of_duties", TugJobClosurePolicy.Decide("REQUEST", decision, Why, Guid.Empty, [Author]));
        Assert.Equal("invalid_state", TugJobClosurePolicy.Decide("RETURN", decision, Why, Other, [Author]));
        Assert.Equal("invalid_request", TugJobClosurePolicy.Decide("REQUEST", decision, " ", Other, [Author]));
    }

    [Fact]
    public void Taking_the_own_request_back_is_no_decision_and_an_unknown_answer_is_refused()
    {
        Assert.Null(TugJobClosurePolicy.Decide("REQUEST", "WITHDRAW", Why, Author, [Author]));
        Assert.Equal("invalid_request", TugJobClosurePolicy.Decide("REQUEST", "REOPEN", Why, Other, [Author]));
        Assert.False(TugJobClosurePolicy.Open(null)); Assert.False(TugJobClosurePolicy.Open("WITHDRAW"));
    }

    [Fact]
    public void A_stated_distance_or_time_needs_its_source_and_missing_is_never_zero()
    {
        Assert.True(TugAssignmentWorkflow.ValidTransit(null, null, null)); Assert.True(TugAssignmentWorkflow.ValidTransit(12.5m, 60, "FICTIONAL dispatcher"));
        Assert.False(TugAssignmentWorkflow.ValidTransit(12.5m, null, null)); Assert.False(TugAssignmentWorkflow.ValidTransit(null, null, "FICTIONAL dispatcher"));
        Assert.False(TugAssignmentWorkflow.ValidTransit(1.234m, null, "FICTIONAL dispatcher")); Assert.False(TugAssignmentWorkflow.ValidTransit(null, -1, "FICTIONAL dispatcher"));
    }

    [Fact]
    public void Empty_new_fields_leave_the_stored_text_of_older_records_unchanged()
    {
        var briefing = new TowageBriefingContent("FICTIONAL SW 4", null, null, [], [], [], null, [], null, null, []);
        foreach (var field in new[] { "wind", "seaState", "traffic", "communicationCheck", "notes" }) Assert.DoesNotContain(field, JsonSerializer.Serialize(briefing, JsonSerializerOptions.Web), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"wind\"", JsonSerializer.Serialize(briefing with { Wind = "FICTIONAL 20 kn" }, JsonSerializerOptions.Web));
        Assert.Equal("""{"documentReference":"FICTIONAL","issuerReference":null,"roles":null}""", JsonSerializer.Serialize(new MsmdReference("FICTIONAL"), JsonSerializerOptions.Web));
        Assert.Equal("FICTIONAL 4 on 8 off", JsonSerializer.Deserialize<MsmdReference>("""{"documentReference":null,"issuerReference":null,"roles":null,"watchPattern":"FICTIONAL 4 on 8 off"}""", JsonSerializerOptions.Web)!.WatchPattern);
    }
}
