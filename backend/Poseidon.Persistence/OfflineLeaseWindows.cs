using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// RAD-001-AC6 / OFF-01. Append-only history of every issued offline lease window
// (enrollment or renewal) for all offline modules. A renewal never rewrites an older
// window, so a replayed capture's claimed time is judged against the window valid then.
// What replay enforces per window:
// - Every module: the claimed capture time must fall inside some recorded window.
// - Crew only: the window's Grants snapshot AND the current grants must both allow the write.
// The other modules (Daily, WorkOrder, SafetyEvent, CertRenewal, Tug, PermitToWork, RiskAssessment) bind authority
// only at ENROLLMENT level: their replay requires the enrollment's stored authority/policy
// digest to equal the current one (EnrollmentCurrent/Fresh/Matches). The per-window
// AuthorityDigest column is recorded provenance and is NOT read at replay for those modules;
// Tug records its PolicyDigest there (it has no separate authority digest).
// Stores no keys, credentials, plaintext commands or personal values: only identifiers,
// times, the issued digest and the allowlisted grant codes. No retention path exists yet
// (append-only; see docs/phases/PRODUCT-UX-10.md "QA düzeltmeleri").
public sealed class OfflineLeaseWindowRecord : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Module { get; set; } = "";
    public Guid EnrollmentId { get; set; }
    public Guid ActorId { get; set; }
    public Guid VesselId { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public string AuthorityDigest { get; set; } = "";
    // Space-separated allowlisted grant codes of the issued authority snapshot; null when the
    // module binds authority only by digest (its replay requires digest equality instead).
    public string? Grants { get; set; }
    // True only for the single window derived lazily for an enrollment issued before window
    // history existed ([latest Enrolled/Renewed event, ExpiresAt at derivation time)); false
    // for windows recorded when the lease was actually issued.
    public bool LegacyDerived { get; set; }
}

public static class OfflineLeaseWindowStorage
{
    public static readonly string[] Modules = ["Crew", "Daily", "WorkOrder", "SafetyEvent", "CertRenewal", "Tug", "PermitToWork", "RiskAssessment"];

    public static void Configure(ModelBuilder model)
    {
        model.Entity<OfflineLeaseWindowRecord>(b => {
            b.ToTable("LeaseWindows", "offline", t => {
                t.HasCheckConstraint("CK_OfflineLeaseWindow_Range", "\"ExpiresAt\" > \"IssuedAt\"");
                t.HasCheckConstraint("CK_OfflineLeaseWindow_Module",
                    "\"Module\" IN ('Crew','Daily','WorkOrder','SafetyEvent','CertRenewal','Tug','PermitToWork','RiskAssessment')");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.Property(x => x.Module).HasMaxLength(16);
            b.Property(x => x.AuthorityDigest).HasMaxLength(64);
            b.Property(x => x.Grants).HasMaxLength(256);
            b.HasIndex(x => new { x.TenantId, x.Module, x.EnrollmentId, x.ActorId, x.IssuedAt });
        });
    }
}
