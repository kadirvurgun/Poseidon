using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// UXF-05 "Entegrasyon profili" (Poseidon.Domain.IntegrationProfilePolicy). A tenant record of one company, written only by an integration
// administrator through the audited SaveChanges path. SecretId/SecretVersion name an entry of the operator's secret store (Integration:Secrets);
// no column holds a secret value. The last connection test is kept on the profile (closed codes, status and duration only, never a body).
public sealed class IntegrationProfile : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required string Name { get; set; }
    public required string ConnectorType { get; set; }
    public required string Direction { get; set; }
    public string? EndpointUrl { get; set; }
    public string AuthType { get; set; } = IntegrationProfilePolicy.NoAuth;
    public string? SecretId { get; set; }
    public string? SecretVersion { get; set; }
    // Sorted JSON array of IntegrationProfilePolicy.Events codes.
    public string EventsJson { get; set; } = "[]";
    public string? Schedule { get; set; }
    // Optional link to a 63.02 catalog connector of the same company (for example an ERP connector); no approval follows from it.
    public Guid? CatalogConnectorId { get; set; }
    // NP-08: the ERP mapping template (Poseidon.Domain.ErpMappingTemplates) an ERP profile follows; null for other types or an incomplete draft.
    public string? ErpSystem { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = IntegrationProfilePolicy.Draft;
    public DateTimeOffset? StatusChangedAt { get; set; }
    public long Revision { get; set; } = 1;
    public DateTimeOffset? LastTestAt { get; set; }
    public string? LastTestOutcome { get; set; }
    public int? LastTestStatusCode { get; set; }
    public int? LastTestDurationMs { get; set; }
    public string? LastTestErrorCode { get; set; }
    public long? LastTestRevision { get; set; }
    // Events that ended after this moment are still to be delivered; set when the profile is switched on.
    public DateTimeOffset? DeliveryCursor { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}

// One delivery of one event to one profile: at least once, with the same Id on every attempt (the receiver's idempotency key).
public sealed class IntegrationProfileDelivery : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ProfileId { get; set; }
    public required string EventType { get; set; }
    public Guid SourceId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public string State { get; set; } = IntegrationProfilePolicy.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public int? StatusCode { get; set; }
    public int? DurationMs { get; set; }
    public string? ErrorCode { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public static class IntegrationProfileStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<IntegrationProfile>(b =>
        {
            b.ToTable("Profiles", "integration", t =>
            {
                t.HasCheckConstraint("CK_IntegrationProfile_Codes", "\"Status\" IN (" + In(IntegrationProfilePolicy.Statuses) + ") AND \"ConnectorType\" IN (" + In(IntegrationProfilePolicy.ConnectorTypes) +
                    ") AND \"Direction\" IN (" + In(IntegrationProfilePolicy.Directions) + ") AND \"AuthType\" IN (" + In(IntegrationProfilePolicy.AuthTypes) + ") AND (\"Schedule\" IS NULL OR \"Schedule\" IN (" +
                    In(IntegrationProfilePolicy.Schedules) + ")) AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified')");
                t.HasCheckConstraint("CK_IntegrationProfile_Secret", "(\"SecretId\" IS NULL) = (\"SecretVersion\" IS NULL) AND (\"AuthType\" <> 'NONE' OR \"SecretId\" IS NULL)");
                t.HasCheckConstraint("CK_IntegrationProfile_Test", "(\"LastTestOutcome\" IS NULL OR \"LastTestOutcome\" IN ('OK','FAILED')) AND (\"LastTestOutcome\" IS NULL) = (\"LastTestAt\" IS NULL)");
                t.HasCheckConstraint("CK_IntegrationProfile_Text", "length(btrim(\"Name\")) BETWEEN 2 AND 120 AND \"Revision\" >= 1");
                // A synthetic example is never switched on.
                t.HasCheckConstraint("CK_IntegrationProfile_Synthetic", "\"Provenance\" <> 'SyntheticUnverified' OR \"Status\" <> 'ENABLED'");
                t.HasCheckConstraint("CK_IntegrationProfile_Erp", "\"ErpSystem\" IS NULL OR (\"ConnectorType\" = 'ERP' AND \"ErpSystem\" IN (" + In(ErpMappingTemplates.Codes) + "))");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.CompanyId, x.Name }).IsUnique().HasDatabaseName("IX_IntegrationProfiles_Name");
            b.HasIndex(x => new { x.TenantId, x.Status }).HasDatabaseName("IX_IntegrationProfiles_Status");
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id })
                .HasConstraintName("FK_IntegrationProfiles_Company").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Name).HasMaxLength(120); b.Property(x => x.ConnectorType).HasMaxLength(24); b.Property(x => x.Direction).HasMaxLength(16);
            b.Property(x => x.EndpointUrl).HasMaxLength(2048); b.Property(x => x.AuthType).HasMaxLength(24); b.Property(x => x.SecretId).HasMaxLength(200);
            b.Property(x => x.SecretVersion).HasMaxLength(16); b.Property(x => x.EventsJson).HasColumnType("text"); b.Property(x => x.Schedule).HasMaxLength(16);
            b.Property(x => x.Notes).HasMaxLength(1000); b.Property(x => x.Status).HasMaxLength(16); b.Property(x => x.LastTestOutcome).HasMaxLength(16);
            b.Property(x => x.LastTestErrorCode).HasMaxLength(32); b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.ErpSystem).HasMaxLength(24);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<IntegrationProfileDelivery>(b =>
        {
            b.ToTable("ProfileDeliveries", "integration", t =>
            {
                t.HasCheckConstraint("CK_IntegrationProfileDelivery_State", "\"State\" IN (" + In(IntegrationProfilePolicy.DeliveryStates) + ") AND \"Attempts\" >= 0 AND (\"State\" <> 'PENDING' OR \"NextAttemptAt\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            // One delivery per event and profile, whatever the worker does twice.
            b.HasIndex(x => new { x.TenantId, x.ProfileId, x.EventType, x.SourceId }).IsUnique().HasDatabaseName("IX_IntegrationProfileDeliveries_Event");
            b.HasIndex(x => new { x.TenantId, x.State, x.NextAttemptAt }).HasDatabaseName("IX_IntegrationProfileDeliveries_Due");
            b.HasOne<IntegrationProfile>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProfileId })
                .HasConstraintName("FK_IntegrationProfileDeliveries_Profile").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.EventType).HasMaxLength(40); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ErrorCode).HasMaxLength(32);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
