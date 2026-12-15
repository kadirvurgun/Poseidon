using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-05 (RAD-001-AC2): closed offline permit-to-work policy (no approved classification exists, so only the most
// restrictive class with all five parts and the current PTW source version permit local persistence).
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-001-AC2")]
public sealed class PermitToWorkOfflinePolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private static PermitToWorkOfflinePolicy Policy(Guid tenant, Guid actor, Guid vessel) => new() {
        Version = "fictional-v1", SourceVersion = PermitToWorkPolicy.SourceVersion, StoragePolicyReference = "FICTIONAL storage",
        KeyPolicyReference = "FICTIONAL key", RetentionPolicyReference = "FICTIONAL retention", RetentionSeconds = 7200, LeaseSeconds = 600,
        NotBefore = Now.AddDays(-1), ExpiresAt = Now.AddDays(1), MaxEnrollments = 2, MaxRecords = 8, MaxEncryptedBytes = 262144, MaxDeviceRecords = 16, MaxDeviceEncryptedBytes = 1048576,
        Fields = PermitToWorkOfflinePolicy.Parts.Select(p => new PermitToWorkOfflineField(p, "FICTIONAL", "FICTIONAL", "RestrictedOperationalDraft")).ToArray(),
        Scopes = [new(tenant, actor, vessel)] };

    [Fact]
    public void Only_a_complete_most_restrictive_scoped_policy_allows_offline_permit_drafts()
    {
        Guid tenant = Guid.NewGuid(), actor = Guid.NewGuid(), vessel = Guid.NewGuid();
        var policy = Policy(tenant, actor, vessel);
        Assert.True(policy.Allows(tenant, actor, vessel, Now));
        Assert.False(policy.Allows(tenant, actor, Guid.NewGuid(), Now));
        Assert.False(policy.Allows(Guid.NewGuid(), actor, vessel, Now));
        Assert.False(policy.Allows(tenant, actor, vessel, Now.AddDays(2)));
        Assert.Null(new PermitToWorkOfflineSettings().For(tenant, actor, vessel, Now));
        var fields = policy.Fields;
        policy.Fields = [.. fields.Take(4)]; Assert.False(policy.Configured);
        policy.Fields = [.. fields.Take(4), fields[4] with { PrivacyClass = "NonPersonalOperationalDraft" }]; Assert.False(policy.Configured);
        policy.Fields = fields; policy.SourceVersion = "other"; Assert.False(policy.Configured);
        policy.SourceVersion = PermitToWorkPolicy.SourceVersion; policy.KeyPolicyReference = " "; Assert.False(policy.Configured);
        policy.KeyPolicyReference = "FICTIONAL key"; policy.RetentionSeconds = 60; Assert.False(policy.Configured);
        policy.RetentionSeconds = 7200; Assert.True(policy.Configured);
    }

    [Fact]
    public void Fingerprint_is_stable_under_field_and_scope_order()
    {
        Guid tenant = Guid.NewGuid(), actor = Guid.NewGuid(), vessel = Guid.NewGuid();
        var a = Policy(tenant, actor, vessel); var b = Policy(tenant, actor, vessel); b.Fields = b.Fields.Reverse().ToArray();
        Assert.Equal(a.Fingerprint(), b.Fingerprint());
        b.LeaseSeconds = 601; Assert.NotEqual(a.Fingerprint(), b.Fingerprint());
    }

    [Fact]
    public void Offline_grants_are_the_closed_ptw_write_allowlist()
    {
        Assert.Equal(["hse.ptw.read", "hse.ptw.write", "read", "vessel.edit", "write.attribution"], PermitToWorkOfflineEndpoints.RequiredGrants.Order(StringComparer.Ordinal));
        Assert.Empty(PermitToWorkOfflineEndpoints.Grants(null, Guid.NewGuid()));
        Assert.DoesNotContain(PermitToWorkPolicy.ApprovePermission, PermitToWorkOfflineEndpoints.RequiredGrants);
    }
}
