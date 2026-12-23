using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Poseidon.Persistence;

// FIELDS-SAFETY. One evidence file of one safety event. It uses the same quarantine spool, validation, virus scan and object store as every other
// secure file, but has an own table: the file is restricted exactly like its event and never appears on a vessel file route.
// The file keeps no original name, and the file row of a confidential report keeps no uploader, so no screen or list names its reporter. The idempotency
// receipt, the EF audit and the security audit of the upload do hold the account and the file id, as they do for the confidential report itself
// (QA FIELDS-SAFETY M1); they are not shown on any screen and are read only through the audit log and the database.
public sealed class SafetyEventFile : ITenantEntity
{
    public const string Report = "REPORT", Investigation = "INVESTIGATION", Action = "ACTION";
    public static readonly string[] Purposes = [Report, Investigation, Action];
    public static readonly string[] States = ["Pending", "Receiving", "CleanTransport", "Abandoned", "Withdrawn"];
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid EventId { get; set; }
    public Guid Id { get; set; }
    public string Purpose { get; set; } = Report;
    public Guid? ActionId { get; set; }
    // Null for the report files of a confidential report.
    public Guid? UploadedBy { get; set; }
    public string? Caption { get; set; }
    public required string Mime { get; set; }
    public long Length { get; set; }
    public required string Checksum { get; set; }
    public string State { get; set; } = "Pending";
    public DateTimeOffset CreatedAt { get; set; }
    public string? StorageReference { get; set; }
    public string? ProviderVersion { get; set; }
    public string? ProviderETag { get; set; }
    public string? RetentionReference { get; set; }
    public string? ScannerReference { get; set; }
    public DateTimeOffset? ScannedAt { get; set; }
    public uint Version { get; set; }
}

internal static class SafetyEventFileStorage
{
    private static readonly string[] Outcome = ["State", "Version", "ProviderVersion", "ProviderETag", "RetentionReference", "ScannerReference", "ScannedAt"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is SafetyEventFile && (e.State == EntityState.Deleted || e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!) switch
            {
                ("Pending", "Receiving") or ("Pending", "Abandoned") or ("Receiving", "Abandoned") or ("CleanTransport", "Withdrawn") => e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Version")),
                ("Receiving", "CleanTransport") => e.Properties.Any(p => p.IsModified && !Outcome.Contains(p.Metadata.Name)),
                _ => true
            })))
            throw new InvalidOperationException("Safety event files are immutable; withdraw a wrong one and upload another.");
    }

    internal static void Configure(ModelBuilder model) => model.Entity<SafetyEventFile>(b => {
        b.ToTable("SafetyEventFiles", "hse", t => t.HasCheckConstraint("CK_SafetyEventFile", $"\"State\" IN ({In(SafetyEventFile.States)}) AND \"Purpose\" IN ({In(SafetyEventFile.Purposes)}) AND \"Length\" > 0 AND " +
            "(\"Purpose\" = 'ACTION') = (\"ActionId\" IS NOT NULL) AND (\"Purpose\" = 'REPORT' OR \"UploadedBy\" IS NOT NULL) AND " +
            "(\"State\" IN ('CleanTransport','Withdrawn')) = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)"));
        b.HasKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.EventId, x.CreatedAt }); b.HasIndex(x => new { x.TenantId, x.State, x.CreatedAt });
        b.HasOne<SafetyEvent>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.EventId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id })
            .HasConstraintName("FK_SafetyEventFiles_Event").OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SafetyAction>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActionId }).HasPrincipalKey(x => new { x.TenantId, x.Id })
            .HasConstraintName("FK_SafetyEventFiles_Action").OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Purpose).HasMaxLength(16); b.Property(x => x.Caption).HasMaxLength(200); b.Property(x => x.Mime).HasMaxLength(32); b.Property(x => x.Checksum).HasMaxLength(64);
        b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.StorageReference).HasMaxLength(64); b.Property(x => x.ProviderVersion).HasMaxLength(1024); b.Property(x => x.ProviderETag).HasMaxLength(256);
        b.Property(x => x.RetentionReference).HasMaxLength(64); b.Property(x => x.ScannerReference).HasMaxLength(64); b.Property(x => x.Version).IsRowVersion();
    });
    private static string In(string[] values) => string.Join(',', values.Select(x => $"'{x}'"));
}
