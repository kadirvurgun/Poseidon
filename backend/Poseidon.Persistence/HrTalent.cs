using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// HR-PARTIAL-SCREENS-20261207: tenant position catalog, training plan and recorded human qualification review (HrTalentPolicy).
// No wage, payroll or monetary field. Free texts (reasons, evidence references) are withheld from audit summaries.

// Tenant-level position of the company catalog. Code is immutable; every saved edit appends an HrPositionDefinitionRevision.
public sealed class HrPositionDefinition : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Title { get; set; }
    public string? Department { get; set; }
    public string? RankLevel { get; set; }
    public string[] RequiredCertificates { get; set; } = [];
    public string[] RequiredCompetences { get; set; } = [];
    public string State { get; set; } = HrPositionCatalogPolicy.Active;
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Append-only snapshot of one saved version of a catalog position (who, when, why).
public sealed class HrPositionDefinitionRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid DefinitionId { get; set; }
    public long Revision { get; set; }
    public required string Title { get; set; }
    public string? Department { get; set; }
    public string? RankLevel { get; set; }
    public string[] RequiredCertificates { get; set; } = [];
    public string[] RequiredCompetences { get; set; } = [];
    public required string State { get; set; }
    public required string Change { get; set; }
    public string? Reason { get; set; }
    public required string ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

// A vessel-local crew position that refers to a catalog position. The crew position itself stays unchanged.
public sealed class HrPositionLink : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CrewPositionId { get; set; }
    public Guid VesselId { get; set; }
    public Guid? DefinitionId { get; set; }
    public required string LinkedBy { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// One planned training item of one person. Completion and verification are separate fields; fitness for duty is never stored.
public sealed class HrTrainingPlanItem : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    public Guid? VesselId { get; set; }
    public Guid? RequirementId { get; set; }
    public string? RequirementCode { get; set; }
    // MD-03: the tenant catalog training type (RESTRICT FK, TrainingTypeStorage); when set, RequirementCode is that type's code.
    public Guid? TrainingTypeId { get; set; }
    public required string Title { get; set; }
    public string Source { get; set; } = HrTrainingPlanPolicy.Manual;
    public DateOnly? DueDate { get; set; }
    public DateOnly? PlannedDate { get; set; }
    public string? Provider { get; set; }
    public string State { get; set; } = HrTrainingPlanPolicy.Planned;
    public DateOnly? CompletedOn { get; set; }
    public string? CompletedBy { get; set; }
    public string VerificationState { get; set; } = HrTrainingPlanPolicy.NotVerified;
    public string? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Append-only history of a training plan item.
public sealed class HrTrainingPlanEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ItemId { get; set; }
    public long Revision { get; set; }
    public required string Action { get; set; }
    public required string State { get; set; }
    public required string VerificationState { get; set; }
    public string? Reason { get; set; }
    public required string ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

// A recorded human qualification review. The state follows the last appended decision; the review itself holds no verdict text.
public sealed class HrQualificationReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    public Guid? VesselId { get; set; }
    public Guid? PositionDefinitionId { get; set; }
    public required string Subject { get; set; }
    public string State { get; set; } = HrQualificationReviewPolicy.Open;
    public required string OpenedBy { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Append-only decision of a named human reviewer. Never written by the system or an assistant.
public sealed class HrQualificationDecision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ReviewId { get; set; }
    public long Sequence { get; set; }
    public required string Decision { get; set; }
    public required string Reason { get; set; }
    public string[] EvidenceRefs { get; set; } = [];
    public required string ReviewerId { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

internal static class HrTalentStorage
{
    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(x => $"'{x}'"));
    private static readonly string[] DefinitionEditable = ["Title", "Department", "RankLevel", "RequiredCertificates", "RequiredCompetences", "State", "UpdatedBy", "UpdatedAt", "Revision", "Version"];
    private static readonly string[] ItemEditable = ["Title", "RequirementCode", "TrainingTypeId", "DueDate", "PlannedDate", "Provider", "State", "CompletedOn", "CompletedBy", "VerificationState", "VerifiedBy", "VerifiedAt", "Revision", "Version"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is HrPositionDefinitionRevision or HrTrainingPlanEvent or HrQualificationDecision && e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("HR history is append-only.");
        if (changes.Any(e => e.Entity is HrPositionDefinition or HrTrainingPlanItem or HrQualificationReview or HrPositionLink && e.State == EntityState.Deleted))
            throw new InvalidOperationException("HR records are retained; retire, cancel or unlink them.");
        if (changes.Any(e => e.Entity is HrPositionDefinition && e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && !DefinitionEditable.Contains(p.Metadata.Name))))
            throw new InvalidOperationException("The code and authorship of a catalog position are immutable.");
        // A closed item is history: only the verification of a completed item may still change. The one exception is the MD-03 link
        // backfill: an unlinked item may gain the catalog type its code names (TrainingTypeId null -> value, nothing else).
        if (changes.Any(e => e.Entity is HrTrainingPlanItem && e.State == EntityState.Modified && !LinkOnly(e) && (e.Properties.Any(p => p.IsModified && !ItemEditable.Contains(p.Metadata.Name)) ||
                (string)e.Property("State").OriginalValue! is HrTrainingPlanPolicy.Cancelled ||
                (string)e.Property("State").OriginalValue! is HrTrainingPlanPolicy.Completed && e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("VerificationState" or "VerifiedBy" or "VerifiedAt" or "Revision" or "Version")))))
            throw new InvalidOperationException("A closed training plan item is immutable.");
        if (changes.Any(e => e.Entity is HrQualificationReview && e.State == EntityState.Modified && (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Revision" or "Version")) ||
                (string)e.Property("State").OriginalValue! is HrQualificationReviewPolicy.Accepted or HrQualificationReviewPolicy.Rejected)))
            throw new InvalidOperationException("A closed qualification review is immutable.");
        if (changes.Any(e => e.Entity is HrPositionLink && e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && p.Metadata.Name is "CrewPositionId" or "VesselId")))
            throw new InvalidOperationException("A position link keeps its crew position.");
    }

    // QA MD-03 #3: only the administrative backfill context (DbMigrator, system actor) may add the link to a closed item.
    private static bool LinkOnly(EntityEntry e) => e.Context is PoseidonDbContext { IsAdministrativeImport: true } && e.Property("TrainingTypeId").IsModified && e.Property("TrainingTypeId").OriginalValue == null &&
        e.Property("TrainingTypeId").CurrentValue != null && e.Properties.All(p => !p.IsModified || p.Metadata.Name is "TrainingTypeId" or "Version");

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<HrPositionDefinition>(b => {
            b.ToTable("PositionDefinitions", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrPositionDefinition",
                $"\"State\" IN ({In(HrPositionCatalogPolicy.States)}) AND \"Revision\" > 0 AND cardinality(\"RequiredCertificates\") <= {HrPositionCatalogPolicy.MaxReferences} AND cardinality(\"RequiredCompetences\") <= {HrPositionCatalogPolicy.MaxReferences}"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.Property(x => x.Code).HasMaxLength(HrPositionCatalogPolicy.CodeMax); b.Property(x => x.Title).HasMaxLength(HrPositionCatalogPolicy.TitleMax);
            b.Property(x => x.Department).HasMaxLength(HrPositionCatalogPolicy.DepartmentMax); b.Property(x => x.RankLevel).HasMaxLength(HrPositionCatalogPolicy.RankMax);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.UpdatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrPositionDefinitionRevision>(b => {
            b.ToTable("PositionDefinitionRevisions", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrPositionDefinitionRevision",
                $"\"Revision\" > 0 AND \"State\" IN ({In(HrPositionCatalogPolicy.States)}) AND \"Change\" IN ('Create','Edit','Retire','Reactivate')"));
            b.HasKey(x => new { x.TenantId, x.DefinitionId, x.Revision });
            b.HasOne<HrPositionDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Title).HasMaxLength(HrPositionCatalogPolicy.TitleMax); b.Property(x => x.Department).HasMaxLength(HrPositionCatalogPolicy.DepartmentMax);
            b.Property(x => x.RankLevel).HasMaxLength(HrPositionCatalogPolicy.RankMax); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Change).HasMaxLength(16);
            b.Property(x => x.Reason).HasMaxLength(HrPositionCatalogPolicy.ReasonMax); b.Property(x => x.ActorId).HasMaxLength(200);
        });
        model.Entity<HrPositionLink>(b => {
            b.ToTable("PositionLinks", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrPositionLink", "\"Revision\" > 0"));
            b.HasKey(x => new { x.TenantId, x.CrewPositionId });
            b.HasOne<CrewPosition>().WithMany().HasForeignKey(x => new { x.TenantId, x.CrewPositionId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrPositionDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.DefinitionId });
            b.Property(x => x.LinkedBy).HasMaxLength(200); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrTrainingPlanItem>(b => {
            b.ToTable("TrainingPlanItems", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrTrainingPlanItem", $"\"State\" IN ({In(HrTrainingPlanPolicy.States)}) AND \"Source\" IN ({In(HrTrainingPlanPolicy.Sources)}) AND " +
                    $"\"VerificationState\" IN ({In(HrTrainingPlanPolicy.VerificationStates)}) AND \"Revision\" > 0");
                // Completed has its date and recorder; Verified only follows Completed and is never the recorder's own act.
                t.HasCheckConstraint("CK_HrTrainingPlanItem_Completion", "(\"State\" = 'Completed') = (\"CompletedOn\" IS NOT NULL AND \"CompletedBy\" IS NOT NULL) AND " +
                    "(\"VerificationState\" = 'Verified') = (\"VerifiedBy\" IS NOT NULL AND \"VerifiedAt\" IS NOT NULL) AND (\"VerificationState\" = 'NotVerified' OR (\"State\" = 'Completed' AND \"VerifiedBy\" <> \"CompletedBy\"))");
                t.HasCheckConstraint("CK_HrTrainingPlanItem_Scheduled", "\"State\" <> 'Scheduled' OR (\"PlannedDate\" IS NOT NULL AND \"Provider\" IS NOT NULL)");
                t.HasCheckConstraint("CK_HrTrainingPlanItem_Gap", "\"Source\" <> 'MatrixGap' OR \"RequirementId\" IS NOT NULL");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.PersonId });
            b.HasIndex(x => new { x.TenantId, x.VesselId });
            // One open plan item per person and matrix requirement: a gap is planned once.
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.RequirementId }).IsUnique().HasFilter("\"RequirementId\" IS NOT NULL AND \"State\" IN ('Planned','Scheduled')");
            b.Property(x => x.RequirementCode).HasMaxLength(HrTrainingPlanPolicy.RequirementMax); b.Property(x => x.Title).HasMaxLength(HrTrainingPlanPolicy.TitleMax);
            b.Property(x => x.Source).HasMaxLength(16); b.Property(x => x.Provider).HasMaxLength(HrTrainingPlanPolicy.ProviderMax); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.VerificationState).HasMaxLength(16); b.Property(x => x.CompletedBy).HasMaxLength(200); b.Property(x => x.VerifiedBy).HasMaxLength(200);
            b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrTrainingPlanEvent>(b => {
            b.ToTable("TrainingPlanEvents", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrTrainingPlanEvent",
                $"\"Revision\" > 0 AND \"Action\" IN ('Create','Edit','Schedule','Complete','Cancel','Verify') AND \"State\" IN ({In(HrTrainingPlanPolicy.States)}) AND \"VerificationState\" IN ({In(HrTrainingPlanPolicy.VerificationStates)})"));
            b.HasKey(x => new { x.TenantId, x.ItemId, x.Revision });
            b.HasOne<HrTrainingPlanItem>().WithMany().HasForeignKey(x => new { x.TenantId, x.ItemId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.VerificationState).HasMaxLength(16);
            b.Property(x => x.Reason).HasMaxLength(HrTrainingPlanPolicy.ReasonMax); b.Property(x => x.ActorId).HasMaxLength(200);
        });
        model.Entity<HrQualificationReview>(b => {
            b.ToTable("QualificationReviews", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrQualificationReview", $"\"State\" IN ({In(HrQualificationReviewPolicy.States)}) AND \"Revision\" > 0"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrPositionDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.PositionDefinitionId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.PersonId });
            b.HasIndex(x => new { x.TenantId, x.State });
            b.Property(x => x.Subject).HasMaxLength(HrQualificationReviewPolicy.SubjectMax); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.OpenedBy).HasMaxLength(200); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrQualificationDecision>(b => {
            b.ToTable("QualificationDecisions", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrQualificationDecision",
                $"\"Sequence\" > 0 AND \"Decision\" IN ({In(HrQualificationReviewPolicy.Decisions)}) AND cardinality(\"EvidenceRefs\") <= {HrQualificationReviewPolicy.EvidenceMax} AND " +
                "(\"Decision\" <> 'Accepted' OR cardinality(\"EvidenceRefs\") > 0)"));
            b.HasKey(x => new { x.TenantId, x.ReviewId, x.Sequence });
            b.HasOne<HrQualificationReview>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReviewId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(HrQualificationReviewPolicy.ReasonMax); b.Property(x => x.ReviewerId).HasMaxLength(200);
        });
    }
}
