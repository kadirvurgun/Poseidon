using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// OFF-09 (docs/analysis/rad-001-002-gap-20261213.md OFF-09, §1 "Politikalar varsayılan olarak kapalı"): the offline policies become a
// tenant (customer) setting. The operator configuration (appsettings sections DailyOffline, WorkOrderOffline, ...) stays the UPPER BOUND:
//   * a tenant setting can only switch a module off, shorten the lease or lower the quota; it never enables a module the operator left
//     unconfigured and never raises the hard lease cap (86400 s) or an operator quota;
//   * the effective value is the most restrictive of the operator value and the APPROVED tenant row;
//   * with no approved tenant setting the module keeps the operator behavior unchanged (assumption recorded in PRODUCT-UX-17);
//   * a proposal, a rejected/withdrawn proposal or an unreadable setting enables nothing (fail closed).
// A change is a proposal of one person approved by a different person (maker-checker). Each module's policy fingerprint binds a digest
// of THAT module's effective values only (enabled, effective lease/quota, classification reference, effective work-order completion
// flag): an approval re-enrolls exactly the modules whose effective values changed; unchanged modules and ineffective (looser than the
// operator) values keep their enrollments (QA fix, PRODUCT-UX-17). The classification reference is an informational customer reference
// recorded with the setting; it does not select or change any field classification of the operator policy.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfflineModuleSetting([property: JsonRequired] string Module, [property: JsonRequired] bool Enabled, int? LeaseSeconds, int? Quota,
    string? ClassificationReference, bool? AllowCompletionRequest = null)
{ public override string ToString() => nameof(OfflineModuleSetting); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfflinePolicySettingContent([property: JsonRequired] OfflineModuleSetting[] Modules)
{ public override string ToString() => nameof(OfflinePolicySettingContent); }

/// <summary>One catalog module: the stable key and the quota bounds (null when the module has no record quota).</summary>
public sealed record OfflinePolicyModule(string Key, int MaxLeaseSeconds, int? MinQuota, int? MaxQuota);

/// <summary>The tenant rule of one module: no approved setting (operator behavior), disabled, or enabled with optional limits.
/// AllowCompletionRequest (work order only): false restricts the operator opt-in, null/true leaves it (never loosens).</summary>
public sealed record OfflineModuleRule(string Module, bool HasTenantSetting, bool Enabled, int? LeaseSeconds, int? Quota, string? ClassificationReference,
    bool? AllowCompletionRequest = null)
{
    public static OfflineModuleRule OperatorOnly(string module) => new(module, false, true, null, null, null);
    public static OfflineModuleRule Closed(string module) => new(module, true, false, null, null, null);
}

public static class OfflinePolicySettingsPolicy
{
    public const string Proposed = "PROPOSED", Approved = "APPROVED", Superseded = "SUPERSEDED", Rejected = "REJECTED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Proposed, Approved, Superseded, Rejected, Withdrawn];
    public const string Approve = "APPROVE", Reject = "REJECT", Withdraw = "WITHDRAW";
    public static readonly string[] Decisions = [Approve, Reject, Withdraw];
    // Customer-configurable rights (Settings module of the tenant role matrix); never bundled into an existing role.
    public const string ReadPermission = "sync.policy.read", DraftPermission = "sync.policy.draft", ApprovePermission = "sync.policy.approve";
    // The hard lease cap already enforced by every operator policy (LeaseSeconds is >= 60 and <= 86400). Not raised here.
    public const int MinLeaseSeconds = 60, HardMaxLeaseSeconds = 86400, MaxReference = 256;

    public const string CrewWatch = "crew-watch", TugPlan = "tug-plan", DailyLogs = "daily-logs", WorkOrder = "work-order", CertificateRenewal = "certificate-renewal",
        SafetyEvent = "safety-event", TugOperations = "tug-operations", CertificateSnapshot = "certificate-snapshot", DocumentShelf = "document-shelf",
        PermitToWork = "permit-to-work", RiskAssessment = "risk-assessment";

    // Quota = records per enrollment (MaxRecords) where the operator policy has one; tug operations = active snapshots per job.
    // The bounds are the operator policy bounds, so the most restrictive merge always stays a valid operator value.
    public static readonly OfflinePolicyModule[] Modules =
    [
        new(CrewWatch, HardMaxLeaseSeconds, 2, 128),
        new(TugPlan, HardMaxLeaseSeconds, null, null),
        new(DailyLogs, HardMaxLeaseSeconds, 2, 128),
        new(WorkOrder, HardMaxLeaseSeconds, 2, 128),
        new(CertificateRenewal, HardMaxLeaseSeconds, 2, 128),
        new(SafetyEvent, HardMaxLeaseSeconds, 2, 128),
        new(TugOperations, HardMaxLeaseSeconds, 1, 16),
        new(CertificateSnapshot, HardMaxLeaseSeconds, null, null),
        new(DocumentShelf, HardMaxLeaseSeconds, null, null),
        new(PermitToWork, HardMaxLeaseSeconds, 2, 128),
        new(RiskAssessment, HardMaxLeaseSeconds, 2, 128),
    ];
    public static readonly string[] ModuleKeys = [.. Modules.Select(m => m.Key)];
    public static OfflinePolicyModule? Module(string? key) => Modules.FirstOrDefault(m => m.Key == key);

    private static bool Text(string? value, int max) => value is { Length: > 0 } && value.Length <= max && value.Trim().Length > 0 && !value.Any(char.IsControl);

    // Field-path errors (`errors: {path:[code]}`); empty when the proposal may be stored. A proposal must name every catalog module once,
    // so an approved setting never leaves a module silently undecided.
    public static Dictionary<string, string[]> Errors(OfflinePolicySettingContent? content)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string path, string code) { if (!errors.TryGetValue(path, out var list)) errors[path] = list = []; if (!list.Contains(code)) list.Add(code); }
        if (content?.Modules == null) { Add("$", "invalid_body"); return Done(); }
        for (var i = 0; i < content.Modules.Length; i++)
        {
            var row = content.Modules[i];
            if (row == null) { Add($"modules[{i}]", "invalid_body"); continue; }
            if (Module(row.Module) is not { } module) { Add($"modules[{i}].module", "unknown_code"); continue; }
            if (row.LeaseSeconds is { } lease && (lease < MinLeaseSeconds || lease > module.MaxLeaseSeconds)) Add($"modules[{i}].leaseSeconds", "out_of_range");
            if (row.Quota is { } quota)
            {
                if (module.MinQuota == null) Add($"modules[{i}].quota", "not_allowed");
                else if (quota < module.MinQuota || quota > module.MaxQuota) Add($"modules[{i}].quota", "out_of_range");
            }
            if (row.AllowCompletionRequest != null && row.Module != WorkOrder) Add($"modules[{i}].allowCompletionRequest", "not_allowed");
            if (row.ClassificationReference != null && !Text(row.ClassificationReference, MaxReference)) Add($"modules[{i}].classificationReference", "invalid_text");
            // An enabled module must name the customer's field classification reference (it is never inferred).
            if (row.Enabled && row.ClassificationReference == null) Add($"modules[{i}].classificationReference", "required");
        }
        var keys = content.Modules.Where(r => r != null).Select(r => r.Module).ToArray();
        if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Length) Add("modules", "duplicate_code");
        if (ModuleKeys.Any(k => !keys.Contains(k, StringComparer.Ordinal))) Add("modules", "incomplete");
        return Done();
        Dictionary<string, string[]> Done() => errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal);
    }

    /// <summary>Canonical content: catalog order, so the hash does not depend on the order the client sent.</summary>
    public static OfflinePolicySettingContent Canonical(OfflinePolicySettingContent content) =>
        new([.. ModuleKeys.Select(k => content.Modules.Single(m => m.Module == k))]);

    /// <summary>Hash of one revision (identity + content); the second person approves exactly this hash.</summary>
    public static string Hash(Guid id, long revision, OfflinePolicySettingContent content) =>
        Sha256(JsonSerializer.Serialize(new { id, revision, content = Canonical(content) }));

    /// <summary>The digest bound into a module's policy fingerprint, computed from that module's EFFECTIVE values only (after the merge
    /// with the operator policy): revision identity, other modules and looser-than-operator tenant values never change it.</summary>
    public static string Digest(string module, int effectiveLeaseSeconds, int? effectiveQuota, string classificationReference, bool? effectiveCompletionRequest) =>
        Sha256(JsonSerializer.Serialize(new { module, enabled = true, lease = effectiveLeaseSeconds, quota = effectiveQuota, classificationReference,
            completion = effectiveCompletionRequest }));

    private static string Sha256(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    /// <summary>The rule of one module. <paramref name="approved"/> is the content of the APPROVED revision or null when none exists.
    /// A setting that cannot be read (invalid content) closes every module (fail closed).</summary>
    public static OfflineModuleRule Rule(string module, Guid? id, long revision, OfflinePolicySettingContent? approved, bool unreadable = false)
    {
        if (unreadable) return OfflineModuleRule.Closed(module);
        if (approved == null || id == null) return OfflineModuleRule.OperatorOnly(module);
        if (Errors(approved).Count > 0) return OfflineModuleRule.Closed(module);
        var row = approved.Modules.SingleOrDefault(m => m.Module == module);
        if (row == null || !row.Enabled || row.ClassificationReference == null) return OfflineModuleRule.Closed(module);
        return new(module, true, true, row.LeaseSeconds, row.Quota, row.ClassificationReference, row.AllowCompletionRequest);
    }

    /// <summary>Most restrictive of an operator value and the tenant value (null tenant value = operator value).</summary>
    public static int Restrict(int operatorValue, int? tenantValue) => tenantValue is { } t ? Math.Min(operatorValue, t) : operatorValue;

    /// <summary>Work-order completion requests: the operator opt-in AND the tenant flag (null = not restricted). Never loosens.</summary>
    public static bool RestrictCompletion(bool operatorAllows, bool? tenantAllows) => operatorAllows && tenantAllows != false;

    /// <summary>The effective lease of a module: zero when either side is closed.</summary>
    public static int EffectiveLease(bool operatorAvailable, int operatorLease, OfflineModuleRule rule) =>
        !operatorAvailable || !rule.Enabled ? 0 : Restrict(Math.Min(operatorLease, HardMaxLeaseSeconds), rule.LeaseSeconds);

    /// <summary>Maker-checker decision on a revision. Returns a failure code or null.
    /// APPROVE/REJECT: a different person than the proposer; WITHDRAW: only the proposer.</summary>
    public static string? Decide(string state, string decision, string? reason, Guid actor, Guid proposer, bool canApprove, bool canDraft) =>
        !Decisions.Contains(decision) || !RiskPolicy.Reason(reason) ? "invalid_request"
        : state != Proposed ? "invalid_state"
        : decision == Withdraw ? (actor == proposer && canDraft ? null : "permission_denied")
        : !canApprove ? "permission_denied"
        : actor == Guid.Empty || actor == proposer ? "separation_of_duties" : null;

    /// <summary>The state that a decision leads to.</summary>
    public static string After(string decision) => decision switch { Approve => Approved, Reject => Rejected, _ => Withdrawn };
}
