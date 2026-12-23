using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// OPEN-HR / 52.01 Rev6 (paragraph:316). A dated place inside the own company. The employment keeps its identity; an approved row is never edited and
// only receives its last day when the next one is approved.
public sealed class HrPlacement : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid DepartmentId { get; set; }
    public required string PositionTitle { get; set; }
    public required string DepartmentRole { get; set; }
    public Guid? ManagerEmploymentId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public string? SourceRef { get; set; }
    public string State { get; set; } = "Draft";
    public string[] Authors { get; set; } = [];
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// The company's checklist for one leaving plan, company transfer or change of place, with the setting version it was copied from.
public sealed class HrChecklist : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public required string Process { get; set; }
    public Guid SubjectId { get; set; }
    public Guid RuleSetId { get; set; }
    public required string Steps { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class HrPlacementStorage
{
    private static readonly string[] Lifecycle = ["State", "Revision", "Version", "Authors", "SubmittedBy", "SubmittedAt", "ApprovedBy", "ApprovedAt"],
        Content = ["DepartmentId", "PositionTitle", "DepartmentRole", "ManagerEmploymentId", "EffectiveFrom", "SourceRef"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        static bool Only(EntityEntry e, params string[] allowed) => e.Properties.All(p => !p.IsModified || allowed.Contains(p.Metadata.Name));
        if (changes.Any(e => e.Entity is HrPlacement && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
                !(HrAuthorship.Kept((string[])e.Property("Authors").OriginalValue!, (string[])e.Property("Authors").CurrentValue!) && (string)e.Property("State").OriginalValue! switch {
                    "Draft" => Only(e, [.. Lifecycle, .. Content]), "InReview" => Only(e, Lifecycle), "Approved" => Only(e, "EffectiveTo", "Revision", "Version"), _ => false }))))
            throw new InvalidOperationException("Approved placements are retained and immutable; approve a following one.");
        if (changes.Any(e => e.Entity is HrChecklist && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !Only(e, "Steps", "Revision", "Version"))))
            throw new InvalidOperationException("A started checklist keeps its subject and its setting version.");
    }

    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(x => $"'{x}'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<HrPlacement>(b => {
            b.ToTable("Placements", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrPlacement", $"\"State\" IN ({In(HrPlacementPolicy.States)}) AND \"DepartmentRole\" IN ({In(HrPlacementPolicy.Roles)}) AND length(btrim(\"PositionTitle\")) > 0 AND " +
                    "(\"ManagerEmploymentId\" IS NULL OR \"ManagerEmploymentId\" <> \"EmploymentId\") AND (\"EffectiveTo\" IS NULL OR \"State\" = 'Approved')");
                t.HasCheckConstraint("CK_HrPlacement_Approval", "cardinality(\"Authors\") > 0 AND (\"SubmittedBy\" IS NULL) = (\"SubmittedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND " +
                    "(\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\"))) AND (\"State\" = 'Approved') = (\"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('InReview','Approved') OR \"SubmittedBy\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.ManagerEmploymentId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrDepartment>().WithMany().HasForeignKey(x => new { x.TenantId, x.DepartmentId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.EmploymentId }, "IX_HrPlacement_Open").IsUnique().HasFilter("\"State\" IN ('Draft','InReview')");
            b.HasIndex(x => new { x.TenantId, x.EmploymentId }, "IX_HrPlacement_Last").IsUnique().HasFilter("\"State\" = 'Approved' AND \"EffectiveTo\" IS NULL");
            b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.State });
            b.Property(x => x.PositionTitle).HasMaxLength(120); b.Property(x => x.DepartmentRole).HasMaxLength(16); b.Property(x => x.SourceRef).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16);
            foreach (var actor in new[] { "CreatedBy", "SubmittedBy", "ApprovedBy" }) b.Property(actor).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrChecklist>(b => {
            b.ToTable("Checklists", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrChecklist", $"\"Process\" IN ({In(HrChecklistPolicy.Processes)})"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrRuleSet>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleSetId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.Process, x.SubjectId }).IsUnique();
            b.Property(x => x.Process).HasMaxLength(16); b.Property(x => x.CreatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
