using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-11 B. One row is one version of a company template; an approved version is never edited, a newer version replaces it.
public sealed class AppraisalTemplate : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public int VersionNo { get; set; } = 1;
    public string State { get; set; } = CrewAppraisalPolicy.Draft;
    public long Revision { get; set; } = 1;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class AppraisalTemplateRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid TemplateId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = CrewAppraisalPolicy.Draft;
    public string Action { get; set; } = "CREATE";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// Personal data of one seafarer. Nothing reads this table to decide about eligibility, an assignment or pay. It is kept with the other personnel records;
// no period is built in, because the owners of the company have not confirmed one (52.01 paragraph:2582).
public sealed class CrewAppraisal : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    public Guid TemplateId { get; set; }
    public string Reason { get; set; } = "PERIODIC";
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    // The declared rank at the time, as the crew roster had it.
    public string? Rank { get; set; }
    public string State { get; set; } = CrewAppraisalPolicy.Draft;
    public long Revision { get; set; } = 1;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid AppraiserId { get; set; }
    // How the person acknowledged that the appraisal was shown. It never means agreement.
    public string? Acknowledgement { get; set; }
    public Guid? AcknowledgedBy { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public string? Comment { get; set; }
    // Paper only: who was present, and the day on the paper.
    public string? Witness { get; set; }
    // Named when the person has an own account: somebody who is neither the appraiser nor, later on, the reviewer.
    public Guid? WitnessPersonId { get; set; }
    public DateOnly? SignedOn { get; set; }
    public Guid? ReviewerId { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class CrewAppraisalRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid AppraisalId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = CrewAppraisalPolicy.Draft;
    public string Action { get; set; } = "CREATE";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Acknowledgement { get; set; }
    public string? Comment { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// A training need that a planner turned into a planned training item.
public sealed class CrewAppraisalTraining : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid AppraisalId { get; set; }
    public Guid NeedId { get; set; }
    public Guid ItemId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

internal static class CrewAppraisalStorage
{
    private static readonly string[] Fixed = ["TenantId", "VesselId", "Id", "PersonId", "TemplateId", "AppraiserId", "Code", "VersionNo", "PeriodFrom", "PeriodTo", "Rank", "CreatedBy", "CreatedAt"];
    // reassigned: the one step that gives a draft to another appraiser.
    private static bool Moved(EntityEntry e, string state, bool reassigned = false) => e.State == EntityState.Deleted || e.State == EntityState.Added && ((long)e.Property("Revision").CurrentValue! != 1 || state != CrewAppraisalPolicy.Draft) ||
        e.State == EntityState.Modified && (e.Properties.Any(p => p.IsModified && (Fixed.Contains(p.Metadata.Name) && !(reassigned && p.Metadata.Name == "AppraiserId") || e.Entity is CrewAppraisal && p.Metadata.Name == "Reason")) || (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1 ||
            // Only a draft that stays a draft changes its words.
            e.Property("ContentJson").IsModified && ((string)e.Property("State").OriginalValue! != CrewAppraisalPolicy.Draft || state != CrewAppraisalPolicy.Draft));

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is AppraisalTemplateRevision or CrewAppraisalRevision or CrewAppraisalTraining && e.State != EntityState.Added)) throw new InvalidOperationException("The history of an appraisal is immutable.");
        foreach (var e in changes)
        {
            if (e.Entity is AppraisalTemplate t && (Moved(e, t.State) || !changes.Any(c => c.State == EntityState.Added && c.Entity is AppraisalTemplateRevision r && r.TenantId == t.TenantId && r.TemplateId == t.Id && r.Revision == t.Revision && r.State == t.State && r.Hash == t.Hash)))
                throw new InvalidOperationException("A template of an appraisal changes only as a draft and with its revision.");
            if (e.Entity is CrewAppraisal a && (Moved(e, a.State, changes.Any(c => c.State == EntityState.Added && c.Entity is CrewAppraisalRevision { Action: "REASSIGN", State: CrewAppraisalPolicy.Draft } r && r.AppraisalId == a.Id && r.Revision == a.Revision)) || !changes.Any(c => c.State == EntityState.Added && c.Entity is CrewAppraisalRevision r && r.TenantId == a.TenantId && r.AppraisalId == a.Id && r.Revision == a.Revision && r.State == a.State && r.Hash == a.Hash)))
                throw new InvalidOperationException("An appraisal changes only as a draft and with its revision.");
        }
    }

    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => $"'{v}'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<AppraisalTemplate>(b => {
            b.ToTable("AppraisalTemplates", HrStorage.Schema, t => t.HasCheckConstraint("CK_AppraisalTemplate", "\"Revision\" > 0 AND \"VersionNo\" > 0 AND " + In("State", CrewAppraisalPolicy.TemplateStates) +
                " AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL OR \"ApprovedBy\" <> \"CreatedBy\")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.Code, x.VersionNo }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("\"State\" = 'APPROVED'").HasDatabaseName("IX_AppraisalTemplates_OneApproved");
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<AppraisalTemplateRevision>(b => {
            b.ToTable("AppraisalTemplateRevisions", HrStorage.Schema, t => t.HasCheckConstraint("CK_AppraisalTemplateRevision", "\"Revision\" > 0 AND " + In("State", CrewAppraisalPolicy.TemplateStates) + " AND " + In("Action", CrewAppraisalPolicy.TemplateActions) +
                " AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','APPROVE','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10)"));
            b.HasKey(x => new { x.TenantId, x.TemplateId, x.Revision });
            b.HasOne<AppraisalTemplate>().WithMany().HasForeignKey(x => new { x.TenantId, x.TemplateId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<CrewAppraisal>(b => {
            b.ToTable("CrewAppraisals", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_CrewAppraisal_State", "\"Revision\" > 0 AND " + In("State", CrewAppraisalPolicy.States) + " AND " + In("Reason", CrewAppraisalPolicy.Reasons) + " AND \"PeriodTo\" >= \"PeriodFrom\"");
                t.HasCheckConstraint("CK_CrewAppraisal_Acknowledgement", "(\"Acknowledgement\" IS NULL OR " + In("Acknowledgement", CrewAppraisalPolicy.Acknowledgements) + ") AND (\"State\" IN ('ACKNOWLEDGED','CLOSED')) = (\"Acknowledgement\" IS NOT NULL) AND " +
                    "(\"Acknowledgement\" IS NULL) = (\"AcknowledgedBy\" IS NULL) AND (\"Acknowledgement\" IS NULL) = (\"AcknowledgedAt\" IS NULL) AND (\"AcknowledgedBy\" IS NULL OR \"AcknowledgedBy\" <> \"AppraiserId\") AND " +
                    "(\"Acknowledgement\" IS NOT NULL AND \"Acknowledgement\" IN ('PAPER','REFUSED')) = (\"Witness\" IS NOT NULL AND \"SignedOn\" IS NOT NULL) AND (\"WitnessPersonId\" IS NULL OR \"Witness\" IS NOT NULL AND \"WitnessPersonId\" <> \"PersonId\")");
                t.HasCheckConstraint("CK_CrewAppraisal_Review", "(\"State\" = 'CLOSED') = (\"ReviewerId\" IS NOT NULL AND \"ClosedAt\" IS NOT NULL) AND (\"ReviewerId\" IS NULL OR \"ReviewerId\" <> \"AppraiserId\" AND \"ReviewerId\" <> \"AcknowledgedBy\")");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.HasIndex(x => new { x.TenantId, x.VesselId, x.SavedAt }); b.HasIndex(x => new { x.TenantId, x.PersonId }); b.HasIndex(x => new { x.TenantId, x.AppraiserId });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.WitnessPersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AppraisalTemplate>().WithMany().HasForeignKey(x => new { x.TenantId, x.TemplateId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Reason).HasMaxLength(24); b.Property(x => x.Rank).HasMaxLength(200); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64);
            b.Property(x => x.Acknowledgement).HasMaxLength(16); b.Property(x => x.Comment).HasMaxLength(4000); b.Property(x => x.Witness).HasMaxLength(200); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewAppraisalRevision>(b => {
            b.ToTable("CrewAppraisalRevisions", HrStorage.Schema, t => t.HasCheckConstraint("CK_CrewAppraisalRevision", "\"Revision\" > 0 AND " + In("State", CrewAppraisalPolicy.States) + " AND " + In("Action", CrewAppraisalPolicy.Actions) +
                " AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','WITHDRAW','REASSIGN','DISCARD') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10) AND (\"Action\" IN ('ACKNOWLEDGE','RECORD_PAPER','ADDENDUM')) = (\"Acknowledgement\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.AppraisalId, x.Revision });
            b.HasOne<CrewAppraisal>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.AppraisalId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_CrewAppraisalRevisions_Appraisal").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64);
            b.Property(x => x.Acknowledgement).HasMaxLength(16); b.Property(x => x.Comment).HasMaxLength(4000); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<CrewAppraisalTraining>(b => {
            b.ToTable("CrewAppraisalTrainings", HrStorage.Schema); b.HasKey(x => new { x.TenantId, x.AppraisalId, x.NeedId }); b.HasIndex(x => new { x.TenantId, x.ItemId }).IsUnique();
            b.HasOne<CrewAppraisal>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.AppraisalId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_CrewAppraisalTrainings_Appraisal").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrTrainingPlanItem>().WithMany().HasForeignKey(x => new { x.TenantId, x.ItemId }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
