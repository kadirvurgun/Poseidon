using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-06 (RAD-001-AC3): closed offline risk assessment policy (no approved classification exists, so only the most
// restrictive class with all five parts and the current risk source version permit local persistence).
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-001-AC3")]
public sealed class RiskAssessmentOfflinePolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private static RiskAssessmentOfflinePolicy Policy(Guid tenant, Guid actor, Guid vessel) => new() {
        Version = "fictional-v1", SourceVersion = RiskPolicy.SourceVersion, StoragePolicyReference = "FICTIONAL storage",
        KeyPolicyReference = "FICTIONAL key", RetentionPolicyReference = "FICTIONAL retention", RetentionSeconds = 7200, LeaseSeconds = 600,
        NotBefore = Now.AddDays(-1), ExpiresAt = Now.AddDays(1), MaxEnrollments = 2, MaxRecords = 8, MaxEncryptedBytes = 262144, MaxDeviceRecords = 16, MaxDeviceEncryptedBytes = 1048576,
        Fields = RiskAssessmentOfflinePolicy.Parts.Select(p => new RiskAssessmentOfflineField(p, "FICTIONAL", "FICTIONAL", "RestrictedOperationalDraft")).ToArray(),
        Scopes = [new(tenant, actor, vessel)] };

    [Fact]
    public void Only_a_complete_most_restrictive_scoped_policy_allows_offline_risk_drafts()
    {
        Guid tenant = Guid.NewGuid(), actor = Guid.NewGuid(), vessel = Guid.NewGuid();
        var policy = Policy(tenant, actor, vessel);
        Assert.True(policy.Allows(tenant, actor, vessel, Now));
        Assert.False(policy.Allows(tenant, Guid.NewGuid(), vessel, Now));
        Assert.False(policy.Allows(tenant, actor, Guid.NewGuid(), Now));
        Assert.False(policy.Allows(tenant, actor, vessel, Now.AddDays(2)));
        Assert.Null(new RiskAssessmentOfflineSettings().For(tenant, actor, vessel, Now));
        var fields = policy.Fields;
        policy.Fields = [.. fields.Take(4)]; Assert.False(policy.Configured);
        policy.Fields = [.. fields.Take(4), fields[4] with { PrivacyClass = "NonPersonalOperationalDraft" }]; Assert.False(policy.Configured);
        policy.Fields = fields; policy.SourceVersion = PermitToWorkPolicy.SourceVersion; Assert.False(policy.Configured);
        policy.SourceVersion = RiskPolicy.SourceVersion; Assert.True(policy.Configured);
    }

    [Fact]
    public void Fingerprint_is_stable_under_field_order()
    {
        Guid tenant = Guid.NewGuid(), actor = Guid.NewGuid(), vessel = Guid.NewGuid();
        var a = Policy(tenant, actor, vessel); var b = Policy(tenant, actor, vessel); b.Fields = b.Fields.Reverse().ToArray();
        Assert.Equal(a.Fingerprint(), b.Fingerprint());
        b.MaxRecords = 9; Assert.NotEqual(a.Fingerprint(), b.Fingerprint());
    }

    [Fact]
    public void Offline_grants_are_the_closed_risk_write_allowlist_without_approval()
    {
        Assert.Equal(["hse.risk.read", "hse.risk.write", "read", "vessel.edit", "write.attribution"], RiskAssessmentOfflineEndpoints.RequiredGrants.Order(StringComparer.Ordinal));
        Assert.Empty(RiskAssessmentOfflineEndpoints.Grants(null, Guid.NewGuid()));
        Assert.DoesNotContain("hse.risk.approve", RiskAssessmentOfflineEndpoints.RequiredGrants);
        Assert.DoesNotContain("hse.risk.acknowledge", RiskAssessmentOfflineEndpoints.RequiredGrants);
    }
}
