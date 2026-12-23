using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-09 without PostgreSQL: the merge of an operator policy with the approved tenant rule, fingerprint compatibility, fail-closed
// reading and the architecture rule that every offline vertical reads its policy through OfflineTenantPolicy.
[Trait("Requirement", "OFF-09")]
public sealed class OfflineTenantPolicyTests
{
    private static OfflineModuleRule Enabled(string module, int? lease = null, int? quota = null, bool? completion = null, long revision = 1,
        Func<string, OfflineModuleSetting>? others = null) =>
        OfflinePolicySettingsPolicy.Rule(module, Guid.NewGuid(), revision, new([.. OfflinePolicySettingsPolicy.ModuleKeys.Select(k => k == module
            ? new OfflineModuleSetting(k, true, lease, quota, "KURGUSAL-SINIF", k == "work-order" ? completion : null)
            : others?.Invoke(k) ?? new OfflineModuleSetting(k, true, null, null, "KURGUSAL-SINIF"))]));
    private static WorkOrderOfflinePolicy WorkOrder(bool completion = false) =>
        new WorkOrderOfflinePolicy { Version = "synthetic", LeaseSeconds = 3600, MaxRecords = 32, AllowCompletionRequest = completion }.Snapshot();

    [Fact]
    public void Operator_only_rule_returns_the_same_policy_and_keeps_the_fingerprint()
    {
        var policy = new WorkOrderOfflinePolicy { Version = "synthetic", LeaseSeconds = 3600, MaxRecords = 32 }.Snapshot();
        var before = policy.Fingerprint();
        Assert.Same(policy, OfflineTenantPolicy.Restrict(policy, OfflineModuleRule.OperatorOnly("work-order")));
        Assert.Equal(before, policy.Fingerprint());
        // Without a tenant setting the JSON (and so every existing fingerprint) does not carry the new member.
        Assert.DoesNotContain("TenantSetting", JsonSerializer.Serialize(policy));
        Assert.DoesNotContain("TenantSetting", JsonSerializer.Serialize(new OfflineApplicationPolicy()));
        Assert.DoesNotContain("TenantSetting", JsonSerializer.Serialize(new TugPlanningPolicy()));
    }

    [Fact]
    public void Enabled_rule_lowers_lease_and_quota_never_raises_them_and_changes_the_fingerprint()
    {
        var policy = new SafetyEventOfflinePolicy { Version = "synthetic", LeaseSeconds = 3600, MaxRecords = 32 }.Snapshot(); var before = policy.Fingerprint();
        var merged = OfflineTenantPolicy.Restrict(policy, Enabled("safety-event", lease: 600, quota: 8))!;
        Assert.Equal((600, 8), (merged.LeaseSeconds, merged.MaxRecords)); Assert.NotNull(merged.TenantSetting);
        Assert.NotEqual(before, merged.Fingerprint());
        Assert.Equal(merged.TenantSetting, merged.Snapshot().TenantSetting);
        var wider = OfflineTenantPolicy.Restrict(new SafetyEventOfflinePolicy { LeaseSeconds = 3600, MaxRecords = 32 }.Snapshot(), Enabled("safety-event", 86400, 128))!;
        Assert.Equal((3600, 32), (wider.LeaseSeconds, wider.MaxRecords));
        var tug = OfflineTenantPolicy.Restrict(new TugOperationsOfflinePolicy { LeaseSeconds = 3600, MaxActiveSnapshots = 4 }, Enabled("tug-operations", 900, 2))!;
        Assert.Equal((900, 2), (tug.LeaseSeconds, tug.MaxActiveSnapshots));
        var tugBefore = new TugOperationsOfflinePolicy { LeaseSeconds = 900, MaxActiveSnapshots = 2 }.Fingerprint();
        Assert.NotEqual(tugBefore, tug.Fingerprint());
    }

    [Fact]
    public void Closed_rule_yields_no_policy_and_a_shared_operator_policy_is_never_mutated()
    {
        Assert.Null(OfflineTenantPolicy.Restrict(new DailyOfflinePolicy { LeaseSeconds = 3600 }, OfflineModuleRule.Closed("daily-logs")));
        var shared = new OfflineApplicationPolicy { Version = "synthetic", LeaseSeconds = 3600, MaxRecords = 32 };
        var fingerprint = shared.Fingerprint();
        var copy = OfflineTenantPolicy.Restrict(OfflineTenantPolicy.Clone(shared), Enabled("crew-watch", 1200, 4))!;
        Assert.NotSame(shared, copy); Assert.Equal((1200, 4), (copy.LeaseSeconds, copy.MaxRecords));
        Assert.Equal((3600, 32, (string?)null), (shared.LeaseSeconds, shared.MaxRecords, shared.TenantSetting)); Assert.Equal(fingerprint, shared.Fingerprint());
        var planning = new TugPlanningPolicy { Version = "synthetic", Offline = new() { Version = "synthetic", LeaseSeconds = 3600 } };
        var planningCopy = OfflineTenantPolicy.Clone(planning); planningCopy.Offline = OfflineTenantPolicy.Restrict(planningCopy.Offline, Enabled("tug-plan", 600))!;
        Assert.Equal(3600, planning.Offline.LeaseSeconds); Assert.Equal(600, planningCopy.Offline.LeaseSeconds);
        Assert.NotEqual(planning.Offline.Digest(planning), planningCopy.Offline.Digest(planningCopy));
    }

    [Fact]
    public void Fingerprint_changes_only_when_the_module_effective_values_change()
    {
        // QA fix: another module's change and a new revision of an unchanged table keep this module's enrollments.
        var first = OfflineTenantPolicy.Restrict(WorkOrder(), Enabled("work-order", lease: 1800, revision: 1))!.Fingerprint();
        var otherModuleChanged = OfflineTenantPolicy.Restrict(WorkOrder(), Enabled("work-order", lease: 1800, revision: 2,
            others: k => new OfflineModuleSetting(k, false, null, null, null)))!.Fingerprint();
        Assert.Equal(first, otherModuleChanged);
        // Ineffective (looser than the operator) values do not force re-enrollment either.
        var loose = OfflineTenantPolicy.Restrict(WorkOrder(), Enabled("work-order", lease: 86400, quota: 128))!.Fingerprint();
        var lessLoose = OfflineTenantPolicy.Restrict(WorkOrder(), Enabled("work-order", lease: 7200, quota: 64))!.Fingerprint();
        var unset = OfflineTenantPolicy.Restrict(WorkOrder(), Enabled("work-order"))!.Fingerprint();
        Assert.Equal(loose, lessLoose); Assert.Equal(loose, unset);
        // An effective change does.
        Assert.NotEqual(unset, first);
        Assert.NotEqual(unset, OfflineTenantPolicy.Restrict(WorkOrder(), Enabled("work-order", quota: 16))!.Fingerprint());
        // No approved setting: identical to the operator fingerprint (no digest bound).
        Assert.Equal(WorkOrder().Fingerprint(), OfflineTenantPolicy.Restrict(WorkOrder(), OfflineModuleRule.OperatorOnly("work-order"))!.Fingerprint());
    }

    [Fact]
    public void Tenant_setting_restricts_but_never_loosens_work_order_completion_requests()
    {
        var restricted = OfflineTenantPolicy.Restrict(WorkOrder(completion: true), Enabled("work-order", completion: false))!;
        Assert.False(restricted.AllowCompletionRequest);
        var kept = OfflineTenantPolicy.Restrict(WorkOrder(completion: true), Enabled("work-order", completion: true))!;
        Assert.True(kept.AllowCompletionRequest);
        Assert.NotEqual(restricted.Fingerprint(), kept.Fingerprint());
        Assert.Equal(kept.Fingerprint(), OfflineTenantPolicy.Restrict(WorkOrder(completion: true), Enabled("work-order"))!.Fingerprint());
        Assert.False(OfflineTenantPolicy.Restrict(WorkOrder(completion: false), Enabled("work-order", completion: true))!.AllowCompletionRequest);
    }

    [Fact]
    public void Tug_planning_offline_label_uses_the_effective_tenant_restricted_policy()
    {
        // QA fix: the plan options label must not advertise offline support the tenant setting has closed.
        var text = Source("TugPlanningEndpoints.cs");
        foreach (var line in text.Split('\n').Where(l => l.Contains(".Offline.", StringComparison.Ordinal)))
            Assert.Contains("OfflinePlanning(h).Offline.", line);
        Assert.Contains("OfflinePlanning(h).Offline.Configured", text);
    }

    [Fact]
    public void A_request_without_a_tenant_database_context_closes_every_module()
    {
        var services = new ServiceCollection().AddScoped<PoseidonDbContext>(_ => throw new UnauthorizedAccessException()).BuildServiceProvider();
        using var scope = services.CreateScope();
        var source = new OfflineTenantPolicySource(scope.ServiceProvider);
        Assert.All(OfflinePolicySettingsPolicy.ModuleKeys, k => Assert.False(source.Rule(Guid.NewGuid(), k).Enabled));
        var h = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(source).BuildServiceProvider() };
        Assert.Null(OfflineTenantPolicy.Apply(h, Guid.NewGuid(), "work-order", new WorkOrderOfflinePolicy { LeaseSeconds = 3600 }));
        Assert.Null(OfflineTenantPolicy.SnapshotNotAfter(h, Guid.NewGuid(), "document-shelf", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)));
    }

    private static string Source(string file)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Directory.Packages.props"))) root = root.Parent;
        Assert.NotNull(root);
        return File.ReadAllText(Path.Combine(root!.FullName, "backend", "Poseidon.Api", file));
    }

    [Theory]
    [InlineData("OfflineApplicationEndpoints.cs", "OfflinePolicySettingsPolicy.CrewWatch")]
    [InlineData("TugOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.TugPlan")]
    [InlineData("DailyOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.DailyLogs")]
    [InlineData("WorkOrderOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.WorkOrder")]
    [InlineData("CertificateRenewalOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.CertificateRenewal")]
    [InlineData("SafetyEventOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.SafetyEvent")]
    [InlineData("TugOperationsOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.TugOperations")]
    [InlineData("CrewCertificateOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.CertificateSnapshot")]
    [InlineData("ControlledDocumentOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.DocumentShelf")]
    [InlineData("PermitToWorkOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.PermitToWork")]
    [InlineData("RiskAssessmentOfflineEndpoints.cs", "OfflinePolicySettingsPolicy.RiskAssessment")]
    public void Every_offline_vertical_reads_its_policy_through_the_tenant_overlay(string file, string module)
    {
        var text = Source(file);
        Assert.Contains("OfflineTenantPolicy.", text); Assert.Contains(module, text);
        // The operator settings object is only read inside the overlay call (never a second, unrestricted read).
        foreach (var line in text.Split('\n').Where(l => l.Contains("OfflineSettings>()", StringComparison.Ordinal) || l.Contains("<OfflineApplicationPolicy>()", StringComparison.Ordinal)))
            Assert.Contains("OfflineTenantPolicy.", line);
    }
}
