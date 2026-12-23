using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UX-OPS-REMOVE: which draft or open record may be cancelled. A signed, submitted, reviewed, verified or closed record stays, and a
// cancellation never takes a restriction, an unknown criticality or recorded work away.
[Trait("Requirement", "UX-OPS-REMOVE")]
public sealed class RecordCancellationPolicyTests
{
    private static Dictionary<string, WorkOrderFact> Order(params (string Key, string State, string? Value)[] facts) => facts.ToDictionary(f => f.Key, f => new WorkOrderFact(f.State, f.Value));
    private static Dictionary<string, DefectFact> Defect(string state, string? criticality, params (string Key, string State, string? Value)[] facts) =>
        facts.Append(("criticality", state, criticality)).ToDictionary(f => f.Item1, f => new DefectFact(f.Item2, f.Item3));

    [Fact]
    public void Every_module_has_one_address_and_every_refusal_is_a_closed_code()
    {
        Assert.Equal(RecordCancellationPolicy.Modules.Order(), RecordCancellationPolicy.Routes.Values.Order());
        Assert.Equal(RecordCancellationPolicy.Refusals.Length, RecordCancellationPolicy.Refusals.Distinct().Count());
        Assert.All(RecordCancellationPolicy.WorkFields, key => Assert.Contains(WorkOrderPolicy.Schema(), f => f.Key == key));
    }

    [Fact]
    public void A_work_order_is_cancelled_only_before_release_and_before_any_recorded_work()
    {
        var plan = Order(("work_order_no", "Known", "FICTIONAL-1"), ("priority", "Known", "High"));
        Assert.Null(RecordCancellationPolicy.WorkOrderRefusal(false, false, [plan]));
        Assert.Equal(RecordCancellationPolicy.Released, RecordCancellationPolicy.WorkOrderRefusal(true, false, [plan]));
        Assert.Equal(RecordCancellationPolicy.Linked, RecordCancellationPolicy.WorkOrderRefusal(false, true, [plan]));
        foreach (var key in RecordCancellationPolicy.WorkFields)
            Assert.Equal(RecordCancellationPolicy.WorkRecorded, RecordCancellationPolicy.WorkOrderRefusal(false, false, [Order((key, "Known", "FICTIONAL")), plan]));
    }

    [Fact]
    public void A_defect_that_holds_or_ever_held_the_vessel_is_not_cancelled()
    {
        string? refusal(params Dictionary<string, DefectFact>[] revisions) => RecordCancellationPolicy.DefectRefusal(false, false, revisions[^1], revisions);
        Assert.Null(refusal(Defect("Known", "Low"))); Assert.Null(refusal(Defect("Known", "Medium")));
        foreach (var bad in new[] { Defect("Known", "Critical"), Defect("Known", "High"), Defect("Unknown", null), Defect("Missing", null), Defect("Known", "FICTIONAL") })
            Assert.Equal(RecordCancellationPolicy.Holds, refusal(bad));
        // Writing the criticality down, or emptying the restriction, does not open the way.
        Assert.Equal(RecordCancellationPolicy.Holds, refusal(Defect("Known", "Critical"), Defect("Known", "Low")));
        foreach (var key in new[] { "restriction", "safeguard", "temporary_measure", "temporary_measure_expires_at", "action" })
        {
            Assert.Equal(RecordCancellationPolicy.Holds, refusal(Defect("Known", "Low", (key, "Known", "FICTIONAL")), Defect("Known", "Low")));
            Assert.Equal(RecordCancellationPolicy.Holds, refusal(Defect("Known", "Low", (key, "Unknown", null))));
        }
        var low = Defect("Known", "Low");
        // A started approval run is a submission of the log; a recorded review stays the stronger reason.
        Assert.Null(RecordCancellationPolicy.DailyRefusal(false)); Assert.Equal(RecordCancellationPolicy.InReview, RecordCancellationPolicy.DailyRefusal(false, true)); Assert.Equal(RecordCancellationPolicy.Reviewed, RecordCancellationPolicy.DailyRefusal(true, true));
        Assert.Equal(RecordCancellationPolicy.Started, RecordCancellationPolicy.DefectRefusal(true, false, low, [low]));
        Assert.Equal(RecordCancellationPolicy.Linked, RecordCancellationPolicy.DefectRefusal(false, true, low, [low]));
    }

    [Theory]
    [InlineData("DRAFT", null, false, null)]
    [InlineData("OFFERED", null, false, RecordCancellationPolicy.Signed)]
    [InlineData("OFFERED", null, true, RecordCancellationPolicy.Signed)]
    [InlineData("ACCEPTED", 2L, false, RecordCancellationPolicy.Signed)]
    [InlineData("DRAFT", 2L, false, RecordCancellationPolicy.Signed)] // a correction of an accepted handover: the signatures stay
    [InlineData("RETURNED", null, true, RecordCancellationPolicy.Reviewed)] // the decision of the relieving officer stays, like a returned daily log
    [InlineData("RETURNED", null, false, RecordCancellationPolicy.Reviewed)]
    [InlineData("DRAFT", null, true, RecordCancellationPolicy.Reviewed)] // saved again after the return
    public void A_handover_is_cancelled_only_while_nobody_signed_or_returned_it(string state, long? accepted, bool returned, string? refusal) =>
        Assert.Equal(refusal, RecordCancellationPolicy.HandoverRefusal(state, accepted, returned));

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("DRAFT", null, true)]
    [InlineData("FINAL", 1L, false)]
    [InlineData("DRAFT", 1L, false)]
    public void A_port_activity_with_a_final_statement_of_facts_stays(string? state, long? final, bool open) =>
        Assert.Equal(open ? null : RecordCancellationPolicy.Final, RecordCancellationPolicy.PortRefusal(state, final));

    [Fact]
    public void A_reviewed_log_and_a_downtime_in_review_stay()
    {
        Assert.Null(RecordCancellationPolicy.DailyRefusal(false)); Assert.Equal(RecordCancellationPolicy.Reviewed, RecordCancellationPolicy.DailyRefusal(true));
        Assert.Null(RecordCancellationPolicy.DowntimeRefusal(null, false, false)); Assert.Null(RecordCancellationPolicy.DowntimeRefusal("OPEN", false, false));
        foreach (var state in new[] { "IN_REVIEW", "VERIFIED", "CLOSED" }) Assert.Equal(RecordCancellationPolicy.InReview, RecordCancellationPolicy.DowntimeRefusal(state, false, false));
        Assert.Equal(RecordCancellationPolicy.Reviewed, RecordCancellationPolicy.DowntimeRefusal("OPEN", true, false));
        Assert.Equal(RecordCancellationPolicy.Evidence, RecordCancellationPolicy.DowntimeRefusal("OPEN", false, true));
    }
}
