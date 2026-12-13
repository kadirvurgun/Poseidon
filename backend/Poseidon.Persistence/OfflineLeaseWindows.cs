using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// RAD-001-AC6 / OFF-01. Append-only history of every issued offline lease window
// (enrollment or renewal) for all offline modules. A renewal never rewrites an older
// window, so a replayed capture can be judged against the window valid at its claimed
// capture time. Stores no keys, credentials, plaintext commands or personal values:
// only identifiers, times, the issued authority digest and the allowlisted grant codes.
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
}

public static class OfflineLeaseWindowStorage
{
    public static readonly string[] Modules = ["Crew", "Daily", "WorkOrder", "SafetyEvent", "CertRenewal", "Tug"];

    public static void Configure(ModelBuilder model)
    {
        model.Entity<OfflineLeaseWindowRecord>(b => {
            b.ToTable("LeaseWindows", "offline", t => {
                t.HasCheckConstraint("CK_OfflineLeaseWindow_Range", "\"ExpiresAt\" > \"IssuedAt\"");
                t.HasCheckConstraint("CK_OfflineLeaseWindow_Module",
                    "\"Module\" IN ('Crew','Daily','WorkOrder','SafetyEvent','CertRenewal','Tug')");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.Property(x => x.Module).HasMaxLength(16);
            b.Property(x => x.AuthorityDigest).HasMaxLength(64);
            b.Property(x => x.Grants).HasMaxLength(256);
            b.HasIndex(x => new { x.TenantId, x.Module, x.EnrollmentId, x.ActorId, x.IssuedAt });
        });
    }
}
