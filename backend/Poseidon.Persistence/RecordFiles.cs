using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Poseidon.Persistence;

// UAT QA-055 (30.12.2026): a document attached to one business record (a vessel certificate or an invoice). The bytes go through the same
// quarantine spool, content validation, virus scan and object store as every other secure file; the row has its own table because the
// file is read and written exactly like its record (the record's read and write rights, its vessel or the office), never on a vessel file
// route. Exactly one owner is set; a shore invoice has no vessel. A file is immutable: a wrong one is withdrawn (by its row version) and
// another uploaded; a withdrawn file keeps its bytes until retention. A clean scan is not a checked statement about the document.
public sealed class RecordFile : ITenantEntity
{
    public const string Certificate = "CERTIFICATE", Invoice = "INVOICE";
    public static readonly string[] OwnerKinds = [Certificate, Invoice];
    // The stored file type column of every secure file table; the configured types (SecureFiles:AllowedTypes) are checked against it at startup.
    public const int MimeMaxLength = 32;
    public static readonly string[] States = ["Pending", "Receiving", "CleanTransport", "Abandoned", "Withdrawn"];
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid? VesselId { get; set; }
    public string OwnerKind { get; set; } = Certificate;
    public Guid? CertificateId { get; set; }
    public Guid? InvoiceId { get; set; }
    // The display name the uploader gave (DocumentBinaryPolicy.ValidName); a record document, not a personal file.
    public required string Name { get; set; }
    public required string Mime { get; set; }
    public long Length { get; set; }
    public required string Checksum { get; set; }
    public Guid UploadedBy { get; set; }
    // Idempotency of the declaration: one key of one account names one attempt with one fingerprint.
    public required string Key { get; set; }
    public required string Fingerprint { get; set; }
    public string State { get; set; } = "Pending";
    public DateTimeOffset CreatedAt { get; set; }
    public string? StorageReference { get; set; }
    public string? ProviderVersion { get; set; }
    public string? ProviderETag { get; set; }
    public string? RetentionReference { get; set; }
    public string? ScannerReference { get; set; }
    public DateTimeOffset? ScannedAt { get; set; }
    public uint Version { get; set; }
    public Guid OwnerId => (OwnerKind == Invoice ? InvoiceId : CertificateId) ?? Guid.Empty;
}

internal static class RecordFileStorage
{
    private static readonly string[] Outcome = ["State", "Version", "ProviderVersion", "ProviderETag", "RetentionReference", "ScannerReference", "ScannedAt"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is RecordFile && (e.State == EntityState.Deleted || e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!) switch
            {
                ("Pending", "Receiving") or ("Pending", "Abandoned") or ("Receiving", "Abandoned") or ("CleanTransport", "Withdrawn") => e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Version")),
                ("Receiving", "CleanTransport") => e.Properties.Any(p => p.IsModified && !Outcome.Contains(p.Metadata.Name)),
                _ => true
            })))
            throw new InvalidOperationException("Record files are immutable; withdraw a wrong one and upload another.");
    }

    internal static void Configure(ModelBuilder model) => model.Entity<RecordFile>(b => {
        b.ToTable("RecordFiles", "assurance", t => t.HasCheckConstraint("CK_RecordFile", $"\"State\" IN ({In(RecordFile.States)}) AND \"OwnerKind\" IN ({In(RecordFile.OwnerKinds)}) AND \"Length\" > 0 AND " +
            "(\"OwnerKind\" = 'CERTIFICATE') = (\"CertificateId\" IS NOT NULL) AND (\"OwnerKind\" = 'INVOICE') = (\"InvoiceId\" IS NOT NULL) AND (\"OwnerKind\" = 'INVOICE' OR \"VesselId\" IS NOT NULL) AND " +
            "(\"State\" IN ('CleanTransport','Withdrawn')) = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)"));
        b.HasKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.UploadedBy, x.Key }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.CertificateId, x.CreatedAt }); b.HasIndex(x => new { x.TenantId, x.InvoiceId, x.CreatedAt }); b.HasIndex(x => new { x.TenantId, x.State, x.CreatedAt });
        b.HasOne<VesselCertificate>().WithMany().HasForeignKey(x => new { x.TenantId, x.CertificateId }).HasPrincipalKey(x => new { x.TenantId, x.Id })
            .HasConstraintName("FK_RecordFiles_Certificate").OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasPrincipalKey(x => new { x.TenantId, x.Id })
            .HasConstraintName("FK_RecordFiles_Invoice").OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.OwnerId);
        b.Property(x => x.OwnerKind).HasMaxLength(16); b.Property(x => x.Name).HasMaxLength(120); b.Property(x => x.Mime).HasMaxLength(RecordFile.MimeMaxLength); b.Property(x => x.Checksum).HasMaxLength(64);
        b.Property(x => x.Key).HasMaxLength(80); b.Property(x => x.Fingerprint).HasMaxLength(64);
        b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.StorageReference).HasMaxLength(64); b.Property(x => x.ProviderVersion).HasMaxLength(1024); b.Property(x => x.ProviderETag).HasMaxLength(256);
        b.Property(x => x.RetentionReference).HasMaxLength(64); b.Property(x => x.ScannerReference).HasMaxLength(64); b.Property(x => x.Version).IsRowVersion();
    });
    private static string In(string[] values) => string.Join(',', values.Select(x => $"'{x}'"));
}
