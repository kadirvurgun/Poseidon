using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

public sealed class HrPlacementPolicyTests
{
    private static readonly DateOnly Day = new(2027, 3, 1);
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), Unit = Guid.NewGuid();
    private static HrPlacementPolicy.Row Row(Guid employment, Guid? manager = null, string role = "Member", int from = 0, int? to = null) =>
        new(Guid.NewGuid(), employment, Unit, role, manager, Day.AddDays(from), to is { } last ? Day.AddDays(last) : null);

    [Fact]
    public void Managers_never_report_to_the_same_person_again()
    {
        HrPlacementPolicy.Row[] rows = [Row(B, A), Row(C, B)];
        Assert.True(HrPlacementPolicy.Circular(rows, A, C, Day)); Assert.True(HrPlacementPolicy.Circular(rows, A, B, Day)); Assert.True(HrPlacementPolicy.Circular(rows, A, A, Day));
        Assert.False(HrPlacementPolicy.Circular(rows, C, A, Day)); Assert.False(HrPlacementPolicy.Circular(rows, A, C, Day.AddDays(-1))); // not yet in force
        Assert.False(HrPlacementPolicy.Circular([Row(B, C), Row(C, B)], A, B, Day)); // a damaged circle of others still ends the walk
    }

    [Fact]
    public void A_department_has_one_head_until_that_place_or_employment_ends()
    {
        HrPlacementPolicy.Row[] rows = [Row(A, role: "Head")]; var none = new Dictionary<Guid, DateOnly>();
        Assert.True(HrPlacementPolicy.HeadTaken(rows, none, Unit, B, Day)); Assert.False(HrPlacementPolicy.HeadTaken(rows, none, Unit, A, Day)); Assert.False(HrPlacementPolicy.HeadTaken(rows, none, Guid.NewGuid(), B, Day));
        Assert.False(HrPlacementPolicy.HeadTaken(rows, new Dictionary<Guid, DateOnly> { [A] = Day }, Unit, B, Day.AddDays(1)));
        Assert.True(HrPlacementPolicy.HeadTaken(rows, new Dictionary<Guid, DateOnly> { [A] = Day }, Unit, B, Day));
        Assert.False(HrPlacementPolicy.HeadTaken([Row(A, role: "Head", to: 4)], none, Unit, B, Day.AddDays(5)));
    }

    [Fact]
    public void A_place_is_current_only_while_place_and_employment_run()
    {
        Assert.Null(HrPlacementPolicy.Phase("InReview", Day, null, null, Day));
        Assert.Equal("Upcoming", HrPlacementPolicy.Phase("Approved", Day, null, null, Day.AddDays(-1))); Assert.Equal("Current", HrPlacementPolicy.Phase("Approved", Day, Day, null, Day));
        Assert.Equal("Past", HrPlacementPolicy.Phase("Approved", Day, Day, null, Day.AddDays(1))); Assert.Equal("Past", HrPlacementPolicy.Phase("Approved", Day, null, Day, Day.AddDays(1)));
        Assert.Equal("Replaced", HrPlacementPolicy.Phase("Approved", Day, Day.AddDays(-1), null, Day));
        Assert.Equal("hr_placement_start_earlier", HrPlacementPolicy.StartRejection(Day, Day.AddDays(-1))); Assert.Null(HrPlacementPolicy.StartRejection(Day, Day)); Assert.Null(HrPlacementPolicy.StartRejection(null, Day));
    }

    [Fact]
    public void Only_optional_steps_can_be_left_out_and_a_reopened_step_loses_its_confirmation()
    {
        var content = new HrChecklistContent("Exit", [new("FICTIONAL handover", "Handover", true), new("FICTIONAL locker", "Equipment", false)]);
        Assert.Empty(HrChecklistPolicy.Validate(content));
        Assert.Contains("items", HrChecklistPolicy.Validate(content with { Items = [] }).Keys); Assert.Contains("process", HrChecklistPolicy.Validate(content with { Process = "Pay" }).Keys);
        Assert.Contains("items", HrChecklistPolicy.Validate(content with { Items = [new("x", "Salary", true)] }).Keys);
        var steps = HrChecklistPolicy.Start(content); Assert.False(HrChecklistPolicy.Settled(steps));
        Assert.Equal("hr_checklist_step_required", HrChecklistPolicy.Move(steps[0], "NotApplicable", null, "a", default).Rejection);
        Assert.Equal("invalid_transition", HrChecklistPolicy.Move(steps[0], "Reopen", null, "a", default).Rejection);
        var done = HrChecklistPolicy.Move(steps[0], "Complete", "HND-1", "a", DateTimeOffset.UnixEpoch).Step!;
        Assert.Equal(("Done", "HND-1", "a"), (done.State, done.Reference, done.By)); Assert.True(HrChecklistPolicy.Settled([done, steps[1]]));
        Assert.Equal(steps[0], HrChecklistPolicy.Move(done, "Reopen", null, "b", default).Step);
    }
}
