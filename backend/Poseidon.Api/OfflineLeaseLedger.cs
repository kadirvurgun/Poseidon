using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// RAD-001-AC6 / OFF-01. Shared lease-window history for every offline module.
// Issue() is called in the same audited SaveChanges as the enrollment/renewal that issued
// the lease; Judge() is the only replay-time capture-time check. A capture whose claimed
// time lies outside every issued window is refused with offline_capture_outside_lease
// (data retained on the device for an explicit online decision), never auto-accepted.
internal static class OfflineLeaseLedger
{
    public const string Crew = "Crew", Daily = "Daily", WorkOrder = "WorkOrder", SafetyEvent = "SafetyEvent",
        CertificateRenewal = "CertRenewal", Tug = "Tug";
    public const string OutsideWindowCode = "offline_capture_outside_lease";
    public const string AuthorityWithdrawnCode = "offline_authority_withdrawn";

    public static void Issue(PoseidonDbContext db, string module, Guid tenant, Guid enrollment, Guid actor, Guid vessel,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt, string authorityDigest, IReadOnlyCollection<string>? grants = null)
    {
        if (!OfflineLeaseWindowStorage.Modules.Contains(module, StringComparer.Ordinal)) throw new ArgumentOutOfRangeException(nameof(module));
        // An empty (already elapsed) window grants nothing; nothing to record.
        if (expiresAt <= issuedAt) return;
        db.OfflineLeaseWindows.Add(new() {
            TenantId = tenant, Id = Guid.NewGuid(), Module = module, EnrollmentId = enrollment, ActorId = actor, VesselId = vessel,
            IssuedAt = issuedAt, ExpiresAt = expiresAt, AuthorityDigest = authorityDigest,
            Grants = grants == null ? null : string.Join(' ', grants.Order(StringComparer.Ordinal)) });
    }

    public static async Task<OfflineLeaseJudgement> Judge(PoseidonDbContext db, string module, Guid enrollment, Guid actor,
        DateTimeOffset captured, int offsetMinutes, DateTimeOffset received, CancellationToken ct,
        IReadOnlyCollection<string>? required = null, IReadOnlyCollection<string>? current = null)
    {
        if (!OfflineLeaseWindows.ValidClaim(captured, offsetMinutes, received)) return OfflineLeaseJudgement.InvalidTime;
        var rows = await db.OfflineLeaseWindows.AsNoTracking()
            .Where(w => w.Module == module && w.EnrollmentId == enrollment && w.ActorId == actor)
            .OrderByDescending(w => w.IssuedAt).Take(OfflineLeaseWindows.MaxWindows)
            .Select(w => new { w.IssuedAt, w.ExpiresAt, w.Grants }).ToArrayAsync(ct);
        var windows = rows.Select(w => new OfflineLeaseWindow(w.IssuedAt, w.ExpiresAt,
            w.Grants?.Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToArray();
        return OfflineLeaseWindows.Judge(captured, offsetMinutes, received, windows, required, current);
    }
}
