using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// Coordinator decision 16.12.2026: one person does not edit due maintenance away.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-01")]
public sealed class MaintenanceDueRemovalPolicyTests
{
    private static readonly Guid Asset = Guid.NewGuid();
    private static readonly MaintenanceDue Due = new("Due", "CalendarBoundary"), NotDue = new("NotDue", "CalendarBoundary"), Review = new("ReviewRequired", "MissingCalendarInputs");
    private static MaintenancePlanStep S(long revision, MaintenanceDue due, bool critical = false, bool settled = false) => new(revision, due, critical, settled, Asset);

    [Fact]
    public void An_earlier_due_state_counts_until_it_is_settled()
    {
        Assert.Null(MaintenanceDueRemovalPolicy.Held([], NotDue, false)); Assert.Null(MaintenanceDueRemovalPolicy.Held([S(1, NotDue), S(2, Review)], NotDue, false));
        Assert.Equal(1, MaintenanceDueRemovalPolicy.Held([S(1, Due)], NotDue, false)!.Revision); Assert.Equal(1, MaintenanceDueRemovalPolicy.Held([S(1, Due), S(2, Review), S(3, NotDue)], Review, false)!.Revision);
        Assert.Null(MaintenanceDueRemovalPolicy.Held([S(1, Due, settled: true), S(2, NotDue)], NotDue, false));
        // The plan is due again by itself; a critical job that is called less critical still counts as critical, and outweighs a later one.
        Assert.Null(MaintenanceDueRemovalPolicy.Held([S(1, Due), S(2, NotDue)], Due, false)); Assert.Null(MaintenanceDueRemovalPolicy.Held([S(1, Due, true)], Due, true));
        Assert.Equal(1, MaintenanceDueRemovalPolicy.Held([S(1, Due, true), S(2, Due)], Due, false)!.Revision); Assert.Equal(2, MaintenanceDueRemovalPolicy.Held([S(1, Due), S(2, Due)], NotDue, false)!.Revision);
        Assert.Equal(1, MaintenanceDueRemovalPolicy.From([S(1, Due), S(2, Due)])); Assert.Equal(2, MaintenanceDueRemovalPolicy.From([S(1, Due, settled: true), S(2, Due)]));
    }

    [Fact]
    public void Only_a_person_who_wrote_none_of_the_edits_confirms_with_a_reason()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(); const string why = "FICTIONAL looked at it";
        Assert.Null(MaintenanceDueRemovalPolicy.Confirm(S(1, Due), why, b, [a])); Assert.Equal("invalid_state", MaintenanceDueRemovalPolicy.Confirm(null, why, b, [a])); Assert.Equal("invalid_reason", MaintenanceDueRemovalPolicy.Confirm(S(1, Due), " short ", b, [a]));
        foreach (var who in new[] { a, c, Guid.Empty }) Assert.Equal("separation_of_duties", MaintenanceDueRemovalPolicy.Confirm(S(1, Due), why, who, [a, c]));
        // Nobody knows who wrote one of them.
        Assert.Equal("separation_of_duties", MaintenanceDueRemovalPolicy.Confirm(S(1, Due), why, b, [a, null]));
    }
}
