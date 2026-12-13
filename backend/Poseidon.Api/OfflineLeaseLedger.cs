using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// RAD-001-AC6 / OFF-01. Shared lease-window history for every offline module.
// Issue() is called in the same audited SaveChanges as the enrollment/renewal that issued
// the lease; Judge() is the only replay-time capture-time check. A capture whose claimed
// time lies outside every issued window is refused with offline_capture_outside_lease
// (data retained on the device for an explicit online decision), never auto-accepted.
//
// Legacy enrollments (issued before 20261213030811_OfflineLeaseWindows) have no window rows.
// Their one currently valid window is derived from the latest Enrolled/Renewed lifecycle event
// (every module records that event in the same request that sets ExpiresAt) up to the
// enrollment's current ExpiresAt:
// - PreserveLegacyWindow() records it through the normal audited Issue path (LegacyDerived=true,
//   deterministic Id) BEFORE a renewal overwrites ExpiresAt, so captures made under the
//   pre-renewal lease stay judgeable after renew.
// - Judge() uses the same derivation in memory while no row exists (read-only; replay never
//   inserts history). It is deterministic until the next renewal, which persists it first.
// No raw SQL / backfill migration: the derivation needs per-module lifecycle data and must go
// through the audited SaveChanges path (AGENTS.md).
internal static class OfflineLeaseLedger
{
    public const string Crew = "Crew", Daily = "Daily", WorkOrder = "WorkOrder", SafetyEvent = "SafetyEvent",
        CertificateRenewal = "CertRenewal", Tug = "Tug", PermitToWork = "PermitToWork", RiskAssessment = "RiskAssessment";
    public const string OutsideWindowCode = "offline_capture_outside_lease";
    public const string AuthorityWithdrawnCode = "offline_authority_withdrawn";
    private static readonly string[] IssuanceActions = ["Enrolled", "Renewed"];

    public static void Issue(PoseidonDbContext db, string module, Guid tenant, Guid enrollment, Guid actor, Guid vessel,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt, string authorityDigest, IReadOnlyCollection<string>? grants = null) =>
        Add(db, module, tenant, Guid.NewGuid(), enrollment, actor, vessel, issuedAt, expiresAt, authorityDigest, grants, legacy: false);

    private static void Add(PoseidonDbContext db, string module, Guid tenant, Guid id, Guid enrollment, Guid actor, Guid vessel,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt, string authorityDigest, IReadOnlyCollection<string>? grants, bool legacy)
    {
        if (!OfflineLeaseWindowStorage.Modules.Contains(module, StringComparer.Ordinal)) throw new ArgumentOutOfRangeException(nameof(module));
        // An empty (already elapsed) window grants nothing; nothing to record.
        if (expiresAt <= issuedAt) return;
        db.OfflineLeaseWindows.Add(new() {
            TenantId = tenant, Id = id, Module = module, EnrollmentId = enrollment, ActorId = actor, VesselId = vessel,
            IssuedAt = issuedAt, ExpiresAt = expiresAt, AuthorityDigest = authorityDigest,
            Grants = grants == null ? null : string.Join(' ', grants.Order(StringComparer.Ordinal)), LegacyDerived = legacy });
    }

    // Latest issuance (Enrolled/Renewed) time recorded for the enrollment in its module's own lifecycle table.
    private static Task<DateTimeOffset?> LastIssued(PoseidonDbContext db, string module, Guid enrollment, Guid actor, CancellationToken ct)
    {
        IQueryable<DateTimeOffset> times = module switch {
            Crew => db.OfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            Daily => db.DailyOfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            WorkOrder => db.WorkOrderOfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            SafetyEvent => db.SafetyEventOfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            CertificateRenewal => db.CertificateRenewalOfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            Tug => db.TugOfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            PermitToWork => db.PermitToWorkOfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            RiskAssessment => db.RiskAssessmentOfflineLifecycles.Where(x => x.EnrollmentId == enrollment && x.ActorId == actor && IssuanceActions.Contains(x.Action)).Select(x => x.RecordedAt),
            _ => throw new ArgumentOutOfRangeException(nameof(module)),
        };
        return times.OrderByDescending(x => x).Select(x => (DateTimeOffset?)x).FirstOrDefaultAsync(ct);
    }

    private static Task<bool> HasHistory(PoseidonDbContext db, string module, Guid enrollment, Guid actor, CancellationToken ct) =>
        db.OfflineLeaseWindows.AnyAsync(w => w.Module == module && w.EnrollmentId == enrollment && w.ActorId == actor, ct);

    // Call BEFORE a renewal overwrites ExpiresAt, in the same audited SaveChanges as the renewal.
    // Adds nothing when the enrollment already has history or its issuance time is unknown.
    // legacyGrants: the grant snapshot the issuance gate is known to have required (crew), else null.
    public static async Task PreserveLegacyWindow(PoseidonDbContext db, string module, Guid tenant, Guid enrollment, Guid actor, Guid vessel,
        DateTimeOffset currentExpiresAt, string authorityDigest, CancellationToken ct, IReadOnlyCollection<string>? legacyGrants = null)
    {
        if (await HasHistory(db, module, enrollment, actor, ct)) return;
        if (OfflineLeaseWindows.Legacy(await LastIssued(db, module, enrollment, actor, ct), currentExpiresAt, legacyGrants) is not { } w) return;
        Add(db, module, tenant, OfflineLeaseWindows.LegacyWindowId(module, enrollment), enrollment, actor, vessel,
            w.IssuedAt, w.ExpiresAt, authorityDigest, legacyGrants, legacy: true);
    }

    public static async Task<OfflineLeaseJudgement> Judge(PoseidonDbContext db, string module, Guid enrollment, Guid actor,
        DateTimeOffset expiresAt, DateTimeOffset captured, int offsetMinutes, DateTimeOffset received, CancellationToken ct,
        IReadOnlyCollection<string>? required = null, IReadOnlyCollection<string>? current = null, IReadOnlyCollection<string>? legacyGrants = null)
    {
        if (!OfflineLeaseWindows.ValidClaim(captured, offsetMinutes, received)) return OfflineLeaseJudgement.InvalidTime;
        var rows = await db.OfflineLeaseWindows.AsNoTracking()
            .Where(w => w.Module == module && w.EnrollmentId == enrollment && w.ActorId == actor)
            .OrderByDescending(w => w.IssuedAt).Take(OfflineLeaseWindows.MaxWindows)
            .Select(w => new { w.IssuedAt, w.ExpiresAt, w.Grants }).ToArrayAsync(ct);
        var windows = rows.Select(w => new OfflineLeaseWindow(w.IssuedAt, w.ExpiresAt,
            w.Grants?.Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToList();
        // Legacy enrollment with no history yet: judge against its derivable current window (in memory only).
        if (windows.Count == 0 && OfflineLeaseWindows.Legacy(await LastIssued(db, module, enrollment, actor, ct), expiresAt, legacyGrants) is { } legacy)
            windows.Add(legacy);
        return OfflineLeaseWindows.Judge(captured, offsetMinutes, received, windows, required, current);
    }
}
