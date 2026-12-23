using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-08 public read API key (Poseidon.Domain.PublicApiPolicy). Written only by an integration administrator through the audited SaveChanges path
// (issue, revoke). SecretHash is the SHA-256 hex of the secret part; the key itself is never stored. A key is never deleted: a revoked or expired
// key stays as the record of who could read what and until when.
public sealed class PublicApiKey : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    // Optional: the key reads only this company's records.
    public Guid? CompanyId { get; set; }
    public required string Name { get; set; }
    public string SecretHash { get; set; } = "";
    public string Hint { get; set; } = "";
    // Sorted JSON array of PublicApiPolicy.Scopes.
    public string ScopesJson { get; set; } = "[]";
    public DateTimeOffset ExpiresAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? RevokedBy { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public static class PublicApiStorage
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<PublicApiKey>(b =>
        {
            b.ToTable("ApiKeys", "integration", t =>
            {
                t.HasCheckConstraint("CK_PublicApiKey_Values", "\"Revision\" >= 1 AND \"SecretHash\" ~ '^[0-9a-f]{64}$' AND length(\"Hint\") = " + PublicApiPolicy.HintLength +
                    " AND \"ExpiresAt\" > \"CreatedAt\" AND length(btrim(\"Name\")) BETWEEN " + PublicApiPolicy.NameMin + " AND " + PublicApiPolicy.NameMax + " AND \"ScopesJson\" <> '[]'");
                t.HasCheckConstraint("CK_PublicApiKey_Revoked", "(\"RevokedBy\" IS NULL) = (\"RevokedAt\" IS NULL) AND (\"RevokedAt\" IS NULL) = (\"RevokeReason\" IS NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            // The lookup of a presented key: one indexed equality on the hash, never a scan with comparisons.
            b.HasIndex(x => x.SecretHash).IsUnique().HasDatabaseName("IX_PublicApiKeys_SecretHash");
            b.HasIndex(x => new { x.TenantId, x.CreatedAt }).HasDatabaseName("IX_PublicApiKeys_Created");
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id })
                .HasConstraintName("FK_PublicApiKeys_Company").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Name).HasMaxLength(PublicApiPolicy.NameMax); b.Property(x => x.SecretHash).HasMaxLength(64); b.Property(x => x.Hint).HasMaxLength(PublicApiPolicy.HintLength);
            b.Property(x => x.ScopesJson).HasMaxLength(400); b.Property(x => x.RevokeReason).HasMaxLength(1000);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
