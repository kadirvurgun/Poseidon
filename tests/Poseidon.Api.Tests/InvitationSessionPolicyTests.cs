using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// USER-ADMIN-02 QA N4/N6 unit coverage: the bounded attempt limiter and the pseudonymous identity reference. No host, IdP or database.
[Trait("Requirement", "USER-ADMIN-02")]
public sealed class InvitationSessionPolicyTests
{
    private const string Issuer = "https://idp.example.invalid/realms/poseidon";
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 9, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // IDENTITY-LOCAL-01 WP-B: the invitation-session tests (OIDC login returning to the accept page) were removed with the
    // invitation session itself; acceptance now sets a password anonymously (POST /api/v1/auth/invitation/accept).

    private static InvitationAttemptLimiter Limiter(TimeProvider clock, int capacity = LocalRateLimitCounters.DefaultCapacity) =>
        new(new SharedRateLimiter(RateLimitPartitionKeys.Ephemeral(), null, new LocalRateLimitCounters(clock, capacity), clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SharedRateLimiter>.Instance));

    private static RateLimitOutcome Try(InvitationAttemptLimiter limiter, string subject) =>
        limiter.AcquireAsync(Issuer, subject, TestContext.Current.CancellationToken).GetAwaiter().GetResult().Outcome;

    [Fact]
    public void The_limiter_counts_per_identity_and_audits_only_the_first_refusal_of_a_window()
    {
        var clock = new Clock(Now);
        var limiter = Limiter(clock);
        for (var i = 0; i < InvitationAttemptLimiter.AttemptsPerWindow; i++) Assert.Equal(RateLimitOutcome.Allowed, Try(limiter, "a"));
        Assert.Equal(RateLimitOutcome.Limited, Try(limiter, "a"));
        Assert.Equal(RateLimitOutcome.LimitedRepeat, Try(limiter, "a"));
        Assert.Equal(RateLimitOutcome.Allowed, Try(limiter, "b"));
        clock.Now = clock.Now.AddMinutes(15);
        Assert.Equal(RateLimitOutcome.Allowed, Try(limiter, "a"));
    }

    [Fact]
    public void A_full_limiter_evicts_only_past_windows_and_never_resets_current_counters()
    {
        var clock = new Clock(Now);
        var counters = new LocalRateLimitCounters(clock, capacity: 3);
        var limiter = new InvitationAttemptLimiter(new SharedRateLimiter(RateLimitPartitionKeys.Ephemeral(), null, counters, clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SharedRateLimiter>.Instance));
        for (var i = 0; i <= InvitationAttemptLimiter.AttemptsPerWindow; i++) Try(limiter, "flooder");
        Assert.Equal(RateLimitOutcome.Allowed, Try(limiter, "b"));
        Assert.Equal(RateLimitOutcome.Allowed, Try(limiter, "c"));
        // Full with current-window identities: a new identity is refused (fail closed) and the flooder stays limited.
        Assert.Equal(RateLimitOutcome.LimitedRepeat, Try(limiter, "d"));
        Assert.Equal(RateLimitOutcome.LimitedRepeat, Try(limiter, "flooder"));
        Assert.Equal(3, counters.Tracked);
        // Next window: stale entries are evicted for a new identity; nothing exceeds the capacity.
        clock.Now = clock.Now.AddMinutes(15);
        Assert.Equal(RateLimitOutcome.Allowed, Try(limiter, "d"));
        Assert.True(counters.Tracked <= 3);
    }

    [Fact]
    public void The_identity_reference_is_keyed_stable_and_never_contains_the_subject()
    {
        var keyed = new InvitationIdentityReference("synthetic-only-secret");
        var reference = keyed.For(Issuer, "subject-4711");
        Assert.Matches("^idref:v1:[0-9a-f]{32}$", reference);
        Assert.Equal(reference, new InvitationIdentityReference("synthetic-only-secret").For(Issuer, "subject-4711"));
        Assert.NotEqual(reference, new InvitationIdentityReference("another-secret").For(Issuer, "subject-4711"));
        Assert.NotEqual(reference, keyed.For(Issuer, "subject-4712"));
        Assert.DoesNotContain("4711", reference);
        Assert.Matches("^idref:p1:[0-9a-f]{32}$", new InvitationIdentityReference(null).For(Issuer, "subject-4711"));
    }
}
