using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// REST-BACKEND-20261224 (MLC 2006 Standard A2.3.12): the master's authorization of a person to sign rest records on behalf of the master.
[Trait("Requirement", "REST-BACKEND-20261224")]
public sealed class CrewRestAuthorizationPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Master = Guid.NewGuid(), Mate = Guid.NewGuid();

    [Fact]
    public void A_complete_grant_to_another_person_inside_the_window_is_accepted() =>
        Assert.Null(CrewRestAuthorizationPolicy.GrantRefusal(Master, Mate, Now, Now.AddDays(30), "FICTIONAL master ashore", Now));

    [Fact]
    public void The_master_never_authorizes_themself() =>
        Assert.Equal(CrewRestAuthorizationPolicy.SelfAuthorization, CrewRestAuthorizationPolicy.GrantRefusal(Master, Master, Now, Now.AddDays(1), "FICTIONAL reason", Now));

    [Theory]
    [InlineData(0, 0)]        // empty window
    [InlineData(-1, -0.5)]    // ended before it was granted
    [InlineData(-1, 10)]      // starts a day in the past
    [InlineData(0, 185)]      // longer than the maximum
    [InlineData(5, 2)]        // ends before it starts
    public void A_window_that_is_empty_past_backdated_or_too_long_is_refused(double fromDays, double toDays) =>
        Assert.Equal(CrewRestAuthorizationPolicy.WindowInvalid, CrewRestAuthorizationPolicy.GrantRefusal(Master, Mate, Now.AddDays(fromDays), Now.AddDays(toDays), "FICTIONAL reason", Now));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("FICTIONAL\0reason")]
    public void A_missing_short_or_control_character_reason_is_refused(string? reason) =>
        Assert.Equal(CrewRestAuthorizationPolicy.WindowInvalid, CrewRestAuthorizationPolicy.GrantRefusal(Master, Mate, Now, Now.AddDays(1), reason, Now));

    [Fact]
    public void Unknown_persons_are_refused() =>
        Assert.Equal(CrewRestAuthorizationPolicy.WindowInvalid, CrewRestAuthorizationPolicy.GrantRefusal(Guid.Empty, Mate, Now, Now.AddDays(1), "FICTIONAL reason", Now));

    [Fact]
    public void A_small_clock_lag_of_the_device_is_tolerated_but_not_more() {
        Assert.Null(CrewRestAuthorizationPolicy.GrantRefusal(Master, Mate, Now.AddMinutes(-5), Now.AddDays(1), "FICTIONAL reason", Now));
        Assert.NotNull(CrewRestAuthorizationPolicy.GrantRefusal(Master, Mate, Now.AddMinutes(-11), Now.AddDays(1), "FICTIONAL reason", Now));
    }

    [Fact]
    public void An_authorization_is_current_only_inside_its_window_and_before_its_revocation()
    {
        DateTimeOffset from = Now, to = Now.AddDays(10);
        Assert.False(CrewRestAuthorizationPolicy.Current(from, to, null, from.AddTicks(-1)));
        Assert.True(CrewRestAuthorizationPolicy.Current(from, to, null, from));
        Assert.False(CrewRestAuthorizationPolicy.Current(from, to, null, to));
        Assert.True(CrewRestAuthorizationPolicy.Current(from, to, Now.AddDays(5), Now.AddDays(4)));
        Assert.False(CrewRestAuthorizationPolicy.Current(from, to, Now.AddDays(5), Now.AddDays(5)));
        Assert.Equal(CrewRestAuthorizationPolicy.Scheduled, CrewRestAuthorizationPolicy.StateAt(from, to, null, from.AddMinutes(-1)));
        Assert.Equal(CrewRestAuthorizationPolicy.Active, CrewRestAuthorizationPolicy.StateAt(from, to, null, from));
        Assert.Equal(CrewRestAuthorizationPolicy.Expired, CrewRestAuthorizationPolicy.StateAt(from, to, null, to));
        Assert.Equal(CrewRestAuthorizationPolicy.Revoked, CrewRestAuthorizationPolicy.StateAt(from, to, Now.AddDays(1), Now.AddDays(2)));
    }

    [Theory]
    [InlineData("FICTIONAL master back", true)]
    [InlineData("no", false)]
    [InlineData(null, false)]
    public void A_revocation_needs_a_reason(string? reason, bool valid) => Assert.Equal(valid, CrewRestAuthorizationPolicy.ValidRevokeReason(reason));
}
