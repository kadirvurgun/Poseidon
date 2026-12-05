using System.Security.Claims;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// U-03 (PO UAT 05.12.2026, B-02/B-18): the web session is a sliding 30 minute idle window with a 10 hour absolute cap,
// independent of the ID token's 5 minute lifetime. No host, IdP or database.
[Trait("Requirement", "UAT-20261205-U03")]
public sealed class SessionLifetimePolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 11, 14, 0, TimeSpan.Zero);
    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "oidc"));

    [Fact]
    public void Idle_window_and_cap_are_the_documented_values()
    {
        Assert.Equal(TimeSpan.FromMinutes(30), FoundationIdentity.SessionIdleTimeout);
        Assert.Equal(TimeSpan.FromHours(10), FoundationIdentity.SessionAbsoluteLifetime);
    }

    [Fact]
    public void Session_inside_the_cap_stays_valid_after_the_id_token_expired()
    {
        var principal = Principal(new Claim("sub", "s"), FoundationIdentity.SessionStarted(Now));
        Assert.False(FoundationIdentity.SessionPastAbsoluteLifetime(principal, Now.AddMinutes(6)));
        Assert.False(FoundationIdentity.SessionPastAbsoluteLifetime(principal, Now.AddHours(9).AddMinutes(59)));
    }

    [Fact]
    public void Session_at_or_past_the_cap_is_rejected()
    {
        var principal = Principal(FoundationIdentity.SessionStarted(Now));
        Assert.True(FoundationIdentity.SessionPastAbsoluteLifetime(principal, Now.AddHours(10)));
        Assert.True(FoundationIdentity.SessionPastAbsoluteLifetime(principal, Now.AddDays(2)));
    }

    [Fact]
    public void Missing_duplicate_malformed_or_future_start_is_rejected()
    {
        Assert.True(FoundationIdentity.SessionPastAbsoluteLifetime(Principal(new Claim("sub", "s")), Now));
        Assert.True(FoundationIdentity.SessionPastAbsoluteLifetime(Principal(FoundationIdentity.SessionStarted(Now), FoundationIdentity.SessionStarted(Now)), Now));
        Assert.True(FoundationIdentity.SessionPastAbsoluteLifetime(Principal(new Claim(FoundationIdentity.SessionStartedClaim, "-5")), Now));
        Assert.True(FoundationIdentity.SessionPastAbsoluteLifetime(Principal(new Claim(FoundationIdentity.SessionStartedClaim, "x")), Now));
        Assert.True(FoundationIdentity.SessionPastAbsoluteLifetime(Principal(FoundationIdentity.SessionStarted(Now.AddHours(1))), Now));
    }

    [Fact]
    public void Invitation_session_keeps_its_own_cap()
    {
        var invitation = Principal(new Claim(ActorResolver.SessionSourceClaim, ActorResolver.InvitationSource));
        Assert.False(FoundationIdentity.SessionPastAbsoluteLifetime(invitation, Now));
    }
}
