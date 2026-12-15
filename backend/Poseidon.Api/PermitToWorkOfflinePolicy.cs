using System.Text.Json;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record PermitToWorkOfflineScope(Guid TenantId, Guid ActorId, Guid VesselId);
public sealed record PermitToWorkOfflineField(string Key, string ClassificationReference, string Purpose, string PrivacyClass);

// OFF-05 (RAD-001-AC2) server operator configuration only; a reference is configuration, not a legal approval.
// No approved classification/retention decision for offline permit-to-work drafts exists in the sources, so every
// captured part must carry the most restrictive existing class (RestrictedOperationalDraft) and a missing/incomplete
// policy never permits local persistence (UNAVAILABLE_POLICY). Only PermitToWorkOfflineRules.Operations are offline;
// every workflow step (submit, sign, approve, activate, extend, suspend, hand back, close, cancel), isolation
// apply/verify/remove and SIMOPS decisions stay online human commands. Who verifies an offline-captured gas reading
// or isolation record after reconnect is an open marine SME decision (rad-001-002-gap §7.6): until then such a
// record is stored as "captured offline, not verified" and never counts as gate evidence.
// Gate PTW-OFFLINE-CLASSIFICATION remains open until an authorized privacy/retention decision exists.
public sealed class PermitToWorkOfflinePolicy : IOfflineTenantOverlay, IOfflineTenantQuota
{
    // OFF-09: digest of the approved tenant setting that restricted this policy (null = operator policy only); part of the fingerprint.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? TenantSetting { get; set; }
    int IOfflineTenantQuota.TenantQuota { get => MaxRecords; set => MaxRecords = value; }

    public const string RequiredPrivacyClass = "RestrictedOperationalDraft";
    public static readonly string[] Parts = ["application", "hazards", "team", "gasMeasurement", "isolationPoint"];
    public string Version { get; set; } = "";
    public string SourceVersion { get; set; } = "";
    public string StoragePolicyReference { get; set; } = "";
    public string KeyPolicyReference { get; set; } = "";
    public string RetentionPolicyReference { get; set; } = "";
    public int RetentionSeconds { get; set; }
    public int LeaseSeconds { get; set; }
    public DateTimeOffset NotBefore { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int MaxEnrollments { get; set; }
    public int MaxRecords { get; set; }
    public int MaxEncryptedBytes { get; set; }
    public int MaxDeviceRecords { get; set; }
    public int MaxDeviceEncryptedBytes { get; set; }
    public PermitToWorkOfflineField[] Fields { get; set; } = [];
    public PermitToWorkOfflineScope[] Scopes { get; set; } = [];
    private static bool Text(string? value, int maximum = 256) => value is { Length: > 0 } && value.Length <= maximum && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
    internal bool Configured => Text(Version, 80) && SourceVersion == PermitToWorkPolicy.SourceVersion &&
        new[] { StoragePolicyReference, KeyPolicyReference, RetentionPolicyReference }.All(v => Text(v)) &&
        LeaseSeconds is >= 60 and <= 86400 && RetentionSeconds >= LeaseSeconds && RetentionSeconds <= 2592000 &&
        NotBefore.Offset == TimeSpan.Zero && ExpiresAt.Offset == TimeSpan.Zero && ExpiresAt > NotBefore &&
        MaxEnrollments is >= 1 and <= 32 && MaxRecords is >= 2 and <= 128 && MaxEncryptedBytes is >= 131072 and <= 4194304 &&
        MaxDeviceRecords >= MaxRecords && MaxDeviceRecords <= 512 && MaxDeviceEncryptedBytes >= MaxEncryptedBytes && MaxDeviceEncryptedBytes <= 16777216 &&
        Fields is { Length: 5 } && Fields.All(f => f != null && Parts.Contains(f.Key) && Text(f.ClassificationReference) && Text(f.Purpose) && f.PrivacyClass == RequiredPrivacyClass) &&
        Fields.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count() == Fields.Length &&
        Scopes is { Length: > 0 and <= 256 } && Scopes.All(s => s != null && s.TenantId != Guid.Empty && s.ActorId != Guid.Empty && s.VesselId != Guid.Empty) && Scopes.Distinct().Count() == Scopes.Length;
    internal string Fingerprint() => RegisterStorage.Hash(JsonSerializer.Serialize(Snapshot()));
    internal bool Allows(Guid tenant, Guid actor, Guid vessel, DateTimeOffset now) => Configured && now >= NotBefore && now < ExpiresAt && Scopes.Contains(new(tenant, actor, vessel));
    internal PermitToWorkOfflinePolicy Snapshot() => new() { TenantSetting = TenantSetting, Version = Version, SourceVersion = SourceVersion, StoragePolicyReference = StoragePolicyReference,
        KeyPolicyReference = KeyPolicyReference, RetentionPolicyReference = RetentionPolicyReference, RetentionSeconds = RetentionSeconds, LeaseSeconds = LeaseSeconds,
        NotBefore = NotBefore, ExpiresAt = ExpiresAt, MaxEnrollments = MaxEnrollments, MaxRecords = MaxRecords, MaxEncryptedBytes = MaxEncryptedBytes,
        MaxDeviceRecords = MaxDeviceRecords, MaxDeviceEncryptedBytes = MaxDeviceEncryptedBytes,
        Fields = Fields.Select(f => f with { }).OrderBy(f => f.Key, StringComparer.Ordinal).ToArray(),
        Scopes = Scopes.OrderBy(s => s.TenantId).ThenBy(s => s.ActorId).ThenBy(s => s.VesselId).ToArray() };
}
public sealed class PermitToWorkOfflineSettings
{
    public PermitToWorkOfflinePolicy? Policy { get; set; }
    internal PermitToWorkOfflinePolicy? For(Guid tenant, Guid actor, Guid vessel, DateTimeOffset now) => Policy?.Allows(tenant, actor, vessel, now) == true ? Policy.Snapshot() : null;
}
