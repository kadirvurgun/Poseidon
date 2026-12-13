using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OFF-09: offline policies as a tenant setting. Most-restrictive merge with the operator configuration, fail-closed reading,
// a new fingerprint digest on every approval, complete module tables and maker-checker decisions.
public sealed class OfflinePolicySettingsPolicyTests
{
    private static OfflineModuleSetting Row(string module, bool enabled = true, int? lease = null, int? quota = null, string? reference = "KURGUSAL-SINIF-01") =>
        new(module, enabled, lease, quota, enabled ? reference : null);
    private static OfflinePolicySettingContent All(Func<string, OfflineModuleSetting>? row = null) =>
        new([.. OfflinePolicySettingsPolicy.ModuleKeys.Select(k => row?.Invoke(k) ?? Row(k))]);

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void Catalog_covers_the_existing_offline_modules_and_never_raises_the_hard_lease_cap()
    {
        Assert.Equal(["crew-watch", "tug-plan", "daily-logs", "work-order", "certificate-renewal", "safety-event", "tug-operations", "certificate-snapshot",
            "document-shelf", "permit-to-work", "risk-assessment"], OfflinePolicySettingsPolicy.ModuleKeys);
        Assert.All(OfflinePolicySettingsPolicy.Modules, m => Assert.True(m.MaxLeaseSeconds <= 86400));
        Assert.Equal(86400, OfflinePolicySettingsPolicy.HardMaxLeaseSeconds);
        Assert.Equal(["sync.policy.read", "sync.policy.draft", "sync.policy.approve"],
            [OfflinePolicySettingsPolicy.ReadPermission, OfflinePolicySettingsPolicy.DraftPermission, OfflinePolicySettingsPolicy.ApprovePermission]);
    }

    [Theory]
    [Trait("Requirement", "OFF-09")]
    [InlineData(3600, null, 3600)]
    [InlineData(3600, 600, 600)]
    [InlineData(600, 3600, 600)]
    [InlineData(86400, 86400, 86400)]
    public void Effective_value_is_the_most_restrictive_of_operator_and_tenant(int operatorValue, int? tenantValue, int expected) =>
        Assert.Equal(expected, OfflinePolicySettingsPolicy.Restrict(operatorValue, tenantValue));

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void A_tenant_rule_never_opens_a_module_the_operator_left_closed()
    {
        var id = Guid.NewGuid();
        var rule = OfflinePolicySettingsPolicy.Rule("work-order", id, 1, All(k => Row(k, lease: 86400)));
        Assert.True(rule.Enabled);
        Assert.Equal(0, OfflinePolicySettingsPolicy.EffectiveLease(false, 3600, rule));
        Assert.Equal(3600, OfflinePolicySettingsPolicy.EffectiveLease(true, 3600, rule));
        Assert.Equal(1800, OfflinePolicySettingsPolicy.EffectiveLease(true, 3600, rule with { LeaseSeconds = 1800 }));
        // An operator value above the hard cap is still capped (defense in depth).
        Assert.Equal(86400, OfflinePolicySettingsPolicy.EffectiveLease(true, 172800, OfflineModuleRule.OperatorOnly("work-order")));
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void No_approved_setting_keeps_operator_behavior_and_unreadable_or_disabled_closes()
    {
        var none = OfflinePolicySettingsPolicy.Rule("daily-logs", null, 0, null);
        Assert.False(none.HasTenantSetting); Assert.True(none.Enabled); Assert.Null(none.ClassificationReference);
        var unreadable = OfflinePolicySettingsPolicy.Rule("daily-logs", Guid.NewGuid(), 1, null, unreadable: true);
        Assert.True(unreadable.HasTenantSetting); Assert.False(unreadable.Enabled);
        var disabled = OfflinePolicySettingsPolicy.Rule("daily-logs", Guid.NewGuid(), 1, All(k => k == "daily-logs" ? Row(k, enabled: false) : Row(k)));
        Assert.False(disabled.Enabled); Assert.Null(disabled.ClassificationReference);
        // A content that does not validate (incomplete table, empty enabled reference) enables nothing.
        var incomplete = new OfflinePolicySettingContent([Row("daily-logs")]);
        Assert.False(OfflinePolicySettingsPolicy.Rule("daily-logs", Guid.NewGuid(), 1, incomplete).Enabled);
        var empty = new OfflinePolicySettingContent([]);
        Assert.False(OfflinePolicySettingsPolicy.Rule("daily-logs", Guid.NewGuid(), 1, empty).Enabled);
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void Digest_depends_only_on_the_module_effective_values_never_on_the_revision_or_other_modules()
    {
        // QA fix: an approval re-enrolls only the modules whose effective values changed.
        var first = OfflinePolicySettingsPolicy.Rule("crew-watch", Guid.NewGuid(), 1, All());
        var second = OfflinePolicySettingsPolicy.Rule("crew-watch", Guid.NewGuid(), 2, All(k => k == "daily-logs" ? Row(k, lease: 600, quota: 4) : Row(k)));
        Assert.Equal(first, second);
        string Digest(int lease, int? quota = 32, string reference = "KURGUSAL-SINIF-01", bool? completion = null) =>
            OfflinePolicySettingsPolicy.Digest("crew-watch", lease, quota, reference, completion);
        Assert.Equal(Digest(3600), Digest(3600));
        Assert.Matches("^[0-9a-f]{64}$", Digest(3600));
        Assert.NotEqual(Digest(3600), Digest(1800));
        Assert.NotEqual(Digest(3600), Digest(3600, quota: 16));
        Assert.NotEqual(Digest(3600), Digest(3600, reference: "KURGUSAL-SINIF-02"));
        Assert.NotEqual(Digest(3600, completion: true), Digest(3600, completion: false));
        Assert.NotEqual(Digest(3600), OfflinePolicySettingsPolicy.Digest("daily-logs", 3600, 32, "KURGUSAL-SINIF-01", null));
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void Work_order_completion_request_can_only_be_restricted_by_the_tenant()
    {
        Assert.False(OfflinePolicySettingsPolicy.RestrictCompletion(false, true));
        Assert.False(OfflinePolicySettingsPolicy.RestrictCompletion(false, null));
        Assert.False(OfflinePolicySettingsPolicy.RestrictCompletion(true, false));
        Assert.True(OfflinePolicySettingsPolicy.RestrictCompletion(true, null));
        Assert.True(OfflinePolicySettingsPolicy.RestrictCompletion(true, true));
        var rule = OfflinePolicySettingsPolicy.Rule("work-order", Guid.NewGuid(), 1, All(k => k == "work-order" ? Row(k) with { AllowCompletionRequest = false } : Row(k)));
        Assert.Equal(false, rule.AllowCompletionRequest);
        Assert.Empty(OfflinePolicySettingsPolicy.Errors(All(k => k == "work-order" ? Row(k) with { AllowCompletionRequest = false } : Row(k))));
        Assert.Equal(["not_allowed"], OfflinePolicySettingsPolicy.Errors(All(k => k == "crew-watch" ? Row(k) with { AllowCompletionRequest = true } : Row(k)))["modules[0].allowCompletionRequest"]);
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void Proposal_validation_requires_a_complete_table_bounded_values_and_a_reference_for_enabled_modules()
    {
        Assert.Empty(OfflinePolicySettingsPolicy.Errors(All()));
        Assert.Empty(OfflinePolicySettingsPolicy.Errors(All(k => Row(k, enabled: false))));
        Assert.Contains("$", OfflinePolicySettingsPolicy.Errors(null).Keys);
        Assert.Equal(["incomplete"], OfflinePolicySettingsPolicy.Errors(new([Row("crew-watch")]))["modules"]);
        var duplicate = new OfflinePolicySettingContent([.. All().Modules, Row("crew-watch")]);
        Assert.Contains("duplicate_code", OfflinePolicySettingsPolicy.Errors(duplicate)["modules"]);
        Assert.Equal(["unknown_code"], OfflinePolicySettingsPolicy.Errors(new([.. All().Modules, Row("ship-to-shore")]))["modules[11].module"]);
        Assert.Equal(["out_of_range"], OfflinePolicySettingsPolicy.Errors(All(k => Row(k, lease: k == "work-order" ? 86401 : null)))["modules[3].leaseSeconds"]);
        Assert.Equal(["out_of_range"], OfflinePolicySettingsPolicy.Errors(All(k => Row(k, lease: k == "work-order" ? 59 : null)))["modules[3].leaseSeconds"]);
        Assert.Equal(["out_of_range"], OfflinePolicySettingsPolicy.Errors(All(k => Row(k, quota: k == "work-order" ? 129 : null)))["modules[3].quota"]);
        Assert.Equal(["out_of_range"], OfflinePolicySettingsPolicy.Errors(All(k => Row(k, quota: k == "tug-operations" ? 17 : null)))["modules[6].quota"]);
        Assert.Equal(["not_allowed"], OfflinePolicySettingsPolicy.Errors(All(k => Row(k, quota: k == "tug-plan" ? 4 : null)))["modules[1].quota"]);
        Assert.Equal(["required"], OfflinePolicySettingsPolicy.Errors(All(k => Row(k, reference: k == "crew-watch" ? null : "KURGUSAL")))["modules[0].classificationReference"]);
        Assert.Equal(["invalid_text"], OfflinePolicySettingsPolicy.Errors(All(k => Row(k, reference: k == "crew-watch" ? "a\u0001b" : "KURGUSAL")))["modules[0].classificationReference"]);
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void Hash_is_canonical_and_binds_identity_revision_and_content()
    {
        var id = Guid.NewGuid(); var content = All();
        var reversed = new OfflinePolicySettingContent([.. content.Modules.Reverse()]);
        Assert.Equal(OfflinePolicySettingsPolicy.Hash(id, 1, content), OfflinePolicySettingsPolicy.Hash(id, 1, reversed));
        Assert.NotEqual(OfflinePolicySettingsPolicy.Hash(id, 1, content), OfflinePolicySettingsPolicy.Hash(id, 2, content));
        Assert.NotEqual(OfflinePolicySettingsPolicy.Hash(id, 1, content), OfflinePolicySettingsPolicy.Hash(Guid.NewGuid(), 1, content));
        Assert.Matches("^[0-9a-f]{64}$", OfflinePolicySettingsPolicy.Hash(id, 1, content));
    }

    [Fact]
    [Trait("Requirement", "OFF-09")]
    public void Approval_is_made_by_a_different_person_and_withdrawal_only_by_the_proposer()
    {
        var proposer = Guid.NewGuid(); var other = Guid.NewGuid(); const string reason = "KURGUSAL gerekçe metni";
        Assert.Null(OfflinePolicySettingsPolicy.Decide("PROPOSED", "APPROVE", reason, other, proposer, true, false));
        Assert.Equal("separation_of_duties", OfflinePolicySettingsPolicy.Decide("PROPOSED", "APPROVE", reason, proposer, proposer, true, true));
        Assert.Equal("separation_of_duties", OfflinePolicySettingsPolicy.Decide("PROPOSED", "REJECT", reason, proposer, proposer, true, true));
        Assert.Equal("separation_of_duties", OfflinePolicySettingsPolicy.Decide("PROPOSED", "APPROVE", reason, Guid.Empty, proposer, true, true));
        Assert.Equal("permission_denied", OfflinePolicySettingsPolicy.Decide("PROPOSED", "APPROVE", reason, other, proposer, false, true));
        Assert.Null(OfflinePolicySettingsPolicy.Decide("PROPOSED", "WITHDRAW", reason, proposer, proposer, false, true));
        Assert.Equal("permission_denied", OfflinePolicySettingsPolicy.Decide("PROPOSED", "WITHDRAW", reason, other, proposer, true, true));
        // Per decision rights: withdrawing needs the draft right, approving/rejecting the approve right (the other right does not substitute).
        Assert.Equal("permission_denied", OfflinePolicySettingsPolicy.Decide("PROPOSED", "WITHDRAW", reason, proposer, proposer, true, false));
        Assert.Equal("permission_denied", OfflinePolicySettingsPolicy.Decide("PROPOSED", "REJECT", reason, other, proposer, false, true));
        Assert.Null(OfflinePolicySettingsPolicy.Decide("PROPOSED", "REJECT", reason, other, proposer, true, false));
        Assert.Equal("invalid_state", OfflinePolicySettingsPolicy.Decide("APPROVED", "APPROVE", reason, other, proposer, true, false));
        Assert.Equal("invalid_state", OfflinePolicySettingsPolicy.Decide("REJECTED", "APPROVE", reason, other, proposer, true, false));
        Assert.Equal("invalid_request", OfflinePolicySettingsPolicy.Decide("PROPOSED", "APPROVE", "short", other, proposer, true, false));
        Assert.Equal("invalid_request", OfflinePolicySettingsPolicy.Decide("PROPOSED", "PUBLISH", reason, other, proposer, true, false));
        Assert.Equal("APPROVED", OfflinePolicySettingsPolicy.After("APPROVE"));
        Assert.Equal("REJECTED", OfflinePolicySettingsPolicy.After("REJECT"));
        Assert.Equal("WITHDRAWN", OfflinePolicySettingsPolicy.After("WITHDRAW"));
    }
}
