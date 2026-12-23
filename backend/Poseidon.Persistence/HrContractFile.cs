using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Poseidon.Persistence;

// OPEN-HR. One upload attempt of the document of one contract version. It uses the same quarantine spool, validation, virus scan and object
// store as every other secure file, but has an own table: a contract belongs to a company, not to a vessel, and must never appear on a vessel
// file route. Only State CleanTransport has readable bytes; a clean transport is not a checked document.
public sealed class HrContractFile : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ContractId { get; set; }
    public Guid ActorId { get; set; }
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

internal static class HrContractFileStorage
{
    private static readonly string[] Outcome = ["State", "Version", "ProviderVersion", "ProviderETag", "RetentionReference", "ScannerReference", "ScannedAt"];
    private static readonly string[] States = ["Pending", "Receiving", "CleanTransport", "Abandoned"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is HrContractFile && (e.State == EntityState.Deleted || e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!) switch
            {
                ("Pending", "Receiving") or ("Pending", "Abandoned") or ("Receiving", "Abandoned") => e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Version")),
                ("Receiving", "CleanTransport") => e.Properties.Any(p => p.IsModified && !Outcome.Contains(p.Metadata.Name)),
                _ => true
            })))
            throw new InvalidOperationException("Contract files are immutable; upload a new one to a draft.");
    }

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<HrContractFile>(b => {
            b.ToTable("ContractFiles", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrContractFile", $"\"State\" IN ({string.Join(',', States.Select(x => $"'{x}'"))}) AND \"Length\" > 0 AND " +
                "(\"State\" = 'CleanTransport') = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ContractId });
            b.HasOne<HrContract>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContractId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.State, x.CreatedAt });
            b.Property(x => x.Mime).HasMaxLength(32); b.Property(x => x.Checksum).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.StorageReference).HasMaxLength(64);
            b.Property(x => x.ProviderVersion).HasMaxLength(1024); b.Property(x => x.ProviderETag).HasMaxLength(256); b.Property(x => x.RetentionReference).HasMaxLength(64); b.Property(x => x.ScannerReference).HasMaxLength(64);
            b.Property(x => x.Version).IsRowVersion();
        });
        // The document of a version is always a file that was uploaded for exactly this version.
        model.Entity<HrContract>().HasOne<HrContractFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.DocumentFileId, x.Id })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ContractId }).OnDelete(DeleteBehavior.Restrict);
    }
}
