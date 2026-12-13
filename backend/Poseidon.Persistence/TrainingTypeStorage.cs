using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// MD-03 tenant training type catalog (Poseidon.Domain.TrainingTypePolicy). Tenant scoped master data, not vessel scoped: code
// unique per tenant (stored upper-case), deactivated (status, when, why) rather than deleted once anything references it.
// Existing records refer to a training by a code text, not by a foreign key: a crew competence matrix requirement of type
// TRAINING or FAMILIARIZATION by its Reference, and an HR training plan item by its RequirementCode. Those code matches are the
// reference check (TrainingTypeEndpoints.Referenced); a referenced type can be neither deleted nor have its code changed.
// ValidityMonths is optional: null is "not recorded" and is never defaulted.
public sealed class TrainingType : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Category { get; set; }
    public int? ValidityMonths { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset? StatusChangedAt { get; set; }
    public string? StatusReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public static class TrainingTypeStorage
{
    public static readonly string[] Statuses = ["Active", "Inactive"];
    public static readonly string[] Categories = ["Stcw", "Company", "Familiarization", "Other"];

    internal static void Configure(ModelBuilder model) => model.Entity<TrainingType>(b =>
    {
        b.ToTable("TrainingTypes", t =>
        {
            t.HasCheckConstraint("CK_TrainingTypes_Status", "\"Status\" IN ('Active', 'Inactive')");
            t.HasCheckConstraint("CK_TrainingTypes_Category", "\"Category\" IN ('Stcw', 'Company', 'Familiarization', 'Other')");
            t.HasCheckConstraint("CK_TrainingTypes_Inactive", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
            t.HasCheckConstraint("CK_TrainingTypes_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 200");
            t.HasCheckConstraint("CK_TrainingTypes_Validity", "\"ValidityMonths\" IS NULL OR \"ValidityMonths\" BETWEEN 1 AND 240");
            t.HasCheckConstraint("CK_TrainingTypes_Revision", "\"Revision\" >= 1");
        });
        b.HasKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_TrainingTypes_Code");
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Category).HasMaxLength(24);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("Active");
        b.Property(x => x.StatusReason).HasMaxLength(500);
        b.Property(x => x.Version).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_TrainingTypes_Tenant").OnDelete(DeleteBehavior.Restrict);
    });
}
