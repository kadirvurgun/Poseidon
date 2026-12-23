using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

/// <summary>OFF-09: an operator offline policy a tenant setting may restrict. TenantSetting is bound into the policy fingerprint
/// (omitted from JSON while null, so policies without a tenant setting keep their fingerprint unchanged).</summary>
internal interface IOfflineTenantOverlay
{
    int LeaseSeconds { get; set; }
    string? TenantSetting { get; set; }
}
/// <summary>An operator offline policy with a record quota the tenant may lower.</summary>
internal interface IOfflineTenantQuota
{
    int TenantQuota { get; set; }
}
/// <summary>An operator offline policy with the work-order completion-request opt-in the tenant may switch off (never on).</summary>
internal interface IOfflineTenantCompletion
{
    bool AllowCompletionRequest { get; set; }
}

// OFF-09 effective policy = the most restrictive of the operator configuration (appsettings, upper bound) and the APPROVED tenant setting.
// No approved setting: the operator policy unchanged. A disabled module, a setting that cannot be read or a request without a resolvable
// tenant database context: no policy (fail closed, the existing offline_policy_denied / UNAVAILABLE_POLICY paths).
// The rule cache is keyed by the current database transaction (QA fix, PRODUCT-UX-17): a rule read before a SERIALIZABLE replay/enroll
// transaction is never reused for the in-transaction re-check; inside the transaction the setting is read again, so a concurrent approval
// either is seen or makes the transaction fail with a serialization conflict (offline_retry).
internal sealed class OfflineTenantPolicySource(IServiceProvider services)
{
    private (Guid Tenant, Guid? Transaction, OfflineModuleRule[] Rules)? loaded;

    internal OfflineModuleRule Rule(Guid tenant, string module)
    {
        var transaction = Transaction();
        if (loaded is not { } cached || cached.Tenant != tenant || cached.Transaction != transaction) loaded = cached = (tenant, transaction, Load(tenant, transaction != null));
        return cached.Rules.SingleOrDefault(r => r.Module == module) ?? OfflineModuleRule.Closed(module);
    }

    private Guid? Transaction()
    {
        try { return services.GetService<PoseidonDbContext>()?.Database.CurrentTransaction?.TransactionId; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException) { return null; }
    }

    // Inside a (SERIALIZABLE) transaction a database failure is NOT a closed policy: PostgreSQL SSI may abort this read with
    // 40001/40P01 when a concurrent transaction commits, and the transaction is then dead anyway. Swallowing it as Closed() turned a
    // racing duplicate replay into 403 offline_policy_denied/permission_denied; it propagates to the caller's PostgresFailure
    // classification (409/503 offline_retry) instead. Outside a transaction an unreadable setting still fails closed.
    private OfflineModuleRule[] Load(Guid tenant, bool inTransaction)
    {
        try
        {
            var db = services.GetRequiredService<PoseidonDbContext>();
            if (tenant == Guid.Empty || db.TenantId != tenant) return Closed();
            // Tenant query filter plus the explicit tenant: only this tenant's APPROVED revision restricts its modules.
            var rows = db.OfflinePolicySettings.AsNoTracking().Where(r => r.TenantId == tenant && r.State == OfflinePolicySettingsPolicy.Approved)
                .Select(r => new { r.Id, r.Revision, r.ContentJson }).Take(2).ToArray();
            if (rows.Length == 0) return [.. OfflinePolicySettingsPolicy.ModuleKeys.Select(OfflineModuleRule.OperatorOnly)];
            if (rows.Length > 1) return Closed();
            var content = Read(rows[0].ContentJson);
            return [.. OfflinePolicySettingsPolicy.ModuleKeys.Select(k => OfflinePolicySettingsPolicy.Rule(k, rows[0].Id, rows[0].Revision, content, content == null))];
        }
        catch (Exception ex) when (!(inTransaction && PostgresFailure.IsDatabase(ex)) &&
            (ex is UnauthorizedAccessException or InvalidOperationException || PostgresFailure.IsDatabase(ex))) { return Closed(); }
    }
    private static OfflineModuleRule[] Closed() => [.. OfflinePolicySettingsPolicy.ModuleKeys.Select(OfflineModuleRule.Closed)];
    internal static OfflinePolicySettingContent? Read(string json)
    {
        try { return JsonSerializer.Deserialize<OfflinePolicySettingContent>(json, RiskCommands.Json); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { return null; }
    }
}

internal static class OfflineTenantPolicy
{
    private static OfflineModuleRule Rule(HttpContext h, Guid tenant, string module) =>
        h.RequestServices.GetRequiredService<OfflineTenantPolicySource>().Rule(tenant, module);

    /// <summary>Restricts a FRESH policy object (a Snapshot() or a clone) in place; null when the tenant closed the module.</summary>
    internal static T? Apply<T>(HttpContext h, Guid tenant, string module, T? policy) where T : class, IOfflineTenantOverlay =>
        policy == null ? null : Restrict(policy, Rule(h, tenant, module));

    /// <summary>The pure merge: operator-only rule = the same object; closed = null; enabled = lease/quota (and the work-order completion
    /// opt-in) restricted and the digest of the resulting EFFECTIVE values bound, so only a real effective change renews enrollments.</summary>
    internal static T? Restrict<T>(T policy, OfflineModuleRule rule) where T : class, IOfflineTenantOverlay
    {
        if (!rule.HasTenantSetting) return policy;
        if (!rule.Enabled || rule.ClassificationReference == null) return null;
        policy.LeaseSeconds = OfflinePolicySettingsPolicy.Restrict(policy.LeaseSeconds, rule.LeaseSeconds);
        int? quota = null; bool? completion = null;
        if (policy is IOfflineTenantQuota q) quota = q.TenantQuota = OfflinePolicySettingsPolicy.Restrict(q.TenantQuota, rule.Quota);
        if (policy is IOfflineTenantCompletion c)
            completion = c.AllowCompletionRequest = OfflinePolicySettingsPolicy.RestrictCompletion(c.AllowCompletionRequest, rule.AllowCompletionRequest);
        policy.TenantSetting = OfflinePolicySettingsPolicy.Digest(rule.Module, policy.LeaseSeconds, quota, rule.ClassificationReference, completion);
        return policy;
    }

    /// <summary>Same as <see cref="Apply{T}"/> for a shared (singleton) operator policy: the shared object is never mutated.</summary>
    internal static T? ApplyShared<T>(HttpContext h, Guid tenant, string module, T? policy) where T : class, IOfflineTenantOverlay
    {
        if (policy == null) return null;
        var rule = Rule(h, tenant, module);
        if (!rule.HasTenantSetting) return policy;
        return rule.Enabled ? Restrict(Clone(policy), rule) : null;
    }

    /// <summary>Read snapshots without enrollment (certificate lookup, document shelf): null when closed, otherwise the NotAfter bound.</summary>
    internal static DateTimeOffset? SnapshotNotAfter(HttpContext h, Guid tenant, string module, DateTimeOffset snapshotAt, DateTimeOffset operatorNotAfter)
    {
        var rule = Rule(h, tenant, module);
        if (!rule.HasTenantSetting) return operatorNotAfter;
        if (!rule.Enabled) return null;
        return rule.LeaseSeconds is { } lease ? new[] { operatorNotAfter, snapshotAt.AddSeconds(lease) }.Min() : operatorNotAfter;
    }

    internal static T Clone<T>(T value) where T : class => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;
}
