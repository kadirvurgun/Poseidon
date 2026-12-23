using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 63.05 §6-8; OPEN-KNOWLEDGE. Synthetic numbers only.
[Trait("Requirement", "OPEN-KNOWLEDGE")]
public sealed class CustomerValuePolicyTests
{
    [Fact]
    public void Nothing_observed_has_no_value_and_never_zero_or_one_hundred()
    {
        Assert.Equal((null, 0), CustomerValuePolicy.Compute("TASK_SUCCESS", new(0, 0, null))); Assert.Equal((null, 0), CustomerValuePolicy.Compute("DUPLICATE_ENTRY", new(0, 0, null)));
        Assert.Equal((0m, 8), CustomerValuePolicy.Compute("TASK_SUCCESS", new(0, 8, null))); Assert.Equal((66.7m, 3), CustomerValuePolicy.Compute("ADOPTION", new(2, 3, null))); Assert.Equal((4m, 10), CustomerValuePolicy.Compute("DUPLICATE_ENTRY", new(4, 10, null)));
        Assert.Equal((25m, 4), CustomerValuePolicy.Compute("EVIDENCE_SEARCH_TIME", new(null, null, [50, 10, 30, 20])));
    }

    [Fact]
    public void Raw_numbers_must_fit_their_measure()
    {
        Assert.False(CustomerValuePolicy.Valid("TASK_SUCCESS", new(5, 4, null))); Assert.False(CustomerValuePolicy.Valid("TASK_SUCCESS", new(null, null, [1]))); Assert.True(CustomerValuePolicy.Valid("DUPLICATE_ENTRY", new(12, 4, null)));
        Assert.False(CustomerValuePolicy.Valid("EVIDENCE_SEARCH_TIME", new(null, null, []))); Assert.False(CustomerValuePolicy.Valid("EVIDENCE_SEARCH_TIME", new(null, null, [-1]))); Assert.False(CustomerValuePolicy.Valid("EVIDENCE_SEARCH_TIME", new(1, 2, [1])));
    }

    [Fact]
    public void Only_two_sides_measured_in_the_same_way_are_compared()
    {
        Guid rule = Guid.NewGuid(), old = Guid.NewGuid(); CustomerValuePolicy.Measurement m(decimal? value, int sample = 10, Guid? method = null) => new(Guid.NewGuid(), method ?? rule, value, sample);
        (string, decimal?) compare(CustomerValuePolicy.Measurement? a, CustomerValuePolicy.Measurement? b, string measure = "TASK_SUCCESS") => CustomerValuePolicy.Compare(measure, a, b, rule, 5);
        Assert.Equal(("COMPARABLE", (decimal?)-20m), compare(m(90), m(70))); Assert.Equal(("NOT_MEASURED", null), compare(null, m(70))); Assert.Equal(("NOT_MEASURED", null), compare(m(null, 0), m(70))); Assert.Equal(("TOO_FEW", null), compare(m(90, 4), m(70)));
        Assert.Equal(("NOT_COMPARABLE", null), compare(m(90, 10, old), m(70))); Assert.Equal(("NOT_COMPARABLE", null), compare(m(4, 10), m(4, 20), "DUPLICATE_ENTRY")); Assert.Equal(("COMPARABLE", (decimal?)-1m), compare(m(4), m(3), "DUPLICATE_ENTRY"));
    }

    [Theory]
    [InlineData("2026-11-01", 1, true)]
    [InlineData("2026-12-01", 1, false)] // not over yet
    [InlineData("2026-11-02", 1, false)]
    [InlineData("2026-08-01", 3, false)] // not a quarter
    [InlineData("2026-07-01", 3, true)]
    public void A_period_is_a_finished_calendar_period_of_the_method(string start, int months, bool valid) => Assert.Equal(valid, CustomerValuePolicy.ValidPeriod(DateOnly.Parse(start, null), months, new(2026, 12, 4)));
}
