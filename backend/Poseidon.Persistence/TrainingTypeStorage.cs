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
    // UXF-02: optional English wording of the name; null = not recorded.
    public string? NameEn { get; set; }
    public required string Category { get; set; }
    public int? ValidityMonths { get; set; }
    public string? Notes { get; set; }
    // UXF-08: optional English wording of the notes; null = not recorded.
    public string? NotesEn { get; set; }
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

    internal static void Configure(ModelBuilder model)
    {
        ConfigureCatalog(model);
        // MD-03 remainder: the matrix requirement and the HR plan item reference the type by a tenant-composite RESTRICT foreign key
        // (the MD-02 vessel classification pattern): a type of another tenant cannot be referenced and a used type cannot be deleted,
        // only deactivated. A matrix requirement carries a type only when it is a TRAINING or FAMILIARIZATION requirement.
        model.Entity<CrewCompetenceRequirement>(b =>
        {
            b.ToTable(t => t.HasCheckConstraint("CK_CrewCompetenceRequirement_TrainingType",
                "\"TrainingTypeId\" IS NULL OR \"RequirementType\" IN ('TRAINING', 'FAMILIARIZATION')"));
            b.HasOne<TrainingType>().WithMany().HasForeignKey(x => new { x.TenantId, x.TrainingTypeId })
                .HasConstraintName("FK_CompetenceRequirements_TrainingType").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.TrainingTypeId }).HasDatabaseName("IX_CompetenceRequirements_TrainingType");
        });
        model.Entity<HrTrainingPlanItem>(b =>
        {
            b.HasOne<TrainingType>().WithMany().HasForeignKey(x => new { x.TenantId, x.TrainingTypeId })
                .HasConstraintName("FK_TrainingPlanItems_TrainingType").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.TrainingTypeId }).HasDatabaseName("IX_TrainingPlanItems_TrainingType");
        });
    }

    private static void ConfigureCatalog(ModelBuilder model) => model.Entity<TrainingType>(b =>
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
        b.Property(x => x.NameEn).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.NotesEn).HasMaxLength(1000);
        b.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("Active");
        b.Property(x => x.StatusReason).HasMaxLength(500);
        b.Property(x => x.Version).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_TrainingTypes_Tenant").OnDelete(DeleteBehavior.Restrict);
    });
}
