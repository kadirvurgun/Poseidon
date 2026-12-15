namespace Poseidon.Domain;

// RAD-001-AC6 / OFF-01. A lease renewal moves the CURRENT expiry forward, but it never
// retroactively authorizes the time between an expired window and the renewal. Each
// issued authorization (enrollment or renewal) is kept as its own immutable window and a
// replayed capture is judged against the window that was valid when it claims to have been
// captured. Client time is untrusted provenance: a claim outside every issued window is
// never auto-accepted, and a claim inside a window grants nothing by itself (the current
// online rights, policy, device key and lease are still required by the replay handler).
public sealed record OfflineLeaseWindow(DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt, IReadOnlyCollection<string>? Grants = null)
{
    public bool Covers(DateTimeOffset captured) => ExpiresAt > IssuedAt && captured >= IssuedAt && captured < ExpiresAt;
}

public enum OfflineLeaseJudgement
{
    // Claimed capture time lies inside an issued window and both authority copies allow it.
    Inside,
    // Malformed or impossible time claim (non-UTC, future, offset out of range).
    InvalidTime,
    // No issued window covers the claimed capture time (expired gap, before enrollment, no history).
    OutsideWindow,
    // The authority snapshot issued with the covering window, or the current authority, does not allow the operation.
    AuthorityWithdrawn,
}

public static class OfflineLeaseWindows
{
    // Upper bound on loaded window history per enrollment; renewals beyond this are
    // judged against the most recent windows only (older captures fail closed).
    public const int MaxWindows = 1024;

    public static bool ValidClaim(DateTimeOffset captured, int offsetMinutes, DateTimeOffset received) =>
        offsetMinutes is >= -840 and <= 840 && captured.Offset == TimeSpan.Zero && captured <= received;

    public static OfflineLeaseJudgement Judge(DateTimeOffset captured, int offsetMinutes, DateTimeOffset received,
        IReadOnlyCollection<OfflineLeaseWindow> windows, IReadOnlyCollection<string>? required = null,
        IReadOnlyCollection<string>? current = null)
    {
        ArgumentNullException.ThrowIfNull(windows);
        if (!ValidClaim(captured, offsetMinutes, received)) return OfflineLeaseJudgement.InvalidTime;
        var covering = windows.Where(w => w.Covers(captured)).ToArray();
        if (covering.Length == 0) return OfflineLeaseJudgement.OutsideWindow;
        if (required == null) return OfflineLeaseJudgement.Inside;
        // Both copies must allow: the snapshot issued for the window the capture fell in, AND current authority.
        if (current == null || !Allows(current, required) || !covering.Any(w => w.Grants != null && Allows(w.Grants, required)))
            return OfflineLeaseJudgement.AuthorityWithdrawn;
        return OfflineLeaseJudgement.Inside;
    }

    public static bool Allows(IReadOnlyCollection<string> grants, IReadOnlyCollection<string> required) =>
        required.Count > 0 && required.All(r => grants.Contains(r, StringComparer.Ordinal));

    // QA fix (OFF-01 legacy enrollments). An enrollment issued before window history existed has
    // NO window rows. Its single currently valid window is still knowable: it was issued at the
    // latest Enrolled/Renewed lifecycle event (each module sets ExpiresAt in that same request)
    // and ends at the enrollment's current ExpiresAt. Older pre-history windows are NOT
    // reconstructed (their expiry was overwritten), so captures in them stay refused (fail closed).
    // No known issuance time, or an empty range, derives nothing.
    public static OfflineLeaseWindow? Legacy(DateTimeOffset? lastIssued, DateTimeOffset expiresAt, IReadOnlyCollection<string>? grants = null) =>
        lastIssued is { } issued && expiresAt > issued ? new OfflineLeaseWindow(issued, expiresAt, grants) : null;

    // Deterministic identity of the one legacy-derived window per (module, enrollment): two
    // concurrent derivations collide on the primary key instead of recording two windows.
    public static Guid LegacyWindowId(string module, Guid enrollment)
    {
        ArgumentException.ThrowIfNullOrEmpty(module);
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"poseidon.offline.lease.legacy.v1|{module}|{enrollment:D}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}
