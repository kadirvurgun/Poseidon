using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-05. A versioned company set of emission factors: a mutable head with append-only revisions. Number grows per tenant and kind; at most one set of a kind is APPROVED.
public sealed class EmissionFactorSet : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = "";
    public int Number { get; set; } = 1;
    public string State { get; set; } = EmissionFactorPolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // Everybody who ever wrote the draft (sorted GUID JSON); none of them approves it.
    public string AuthorsJson { get; set; } = "[]";
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class EmissionFactorSetRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid SetId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = EmissionFactorPolicy.Draft;
    public string Action { get; set; } = "CREATE";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// One fuel report of a vessel: a voyage leg or a port stay.
public sealed class EmissionReport : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string State { get; set; } = EmissionReportPolicy.Draft;
    public DateTimeOffset? StartAt { get; set; }
    public DateTimeOffset? EndAt { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public string AuthorsJson { get; set; } = "[]";
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class EmissionReportRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid ReportId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = EmissionReportPolicy.Draft;
    public string Action { get; set; } = "CREATE";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

public static class EmissionRecords
{
    // The hash every writer of an emission record uses: its identity and the stored content.
    public static string Hash(Guid id, string json) => RegisterStorage.Hash(System.Text.Json.JsonSerializer.Serialize(new { Id = id, content = json }, System.Text.Json.JsonSerializerOptions.Web));
}

internal static class EmissionStorage
{
    public static readonly string[] SetActions = ["CREATE", "SAVE", EmissionFactorPolicy.Approve, EmissionFactorPolicy.Withdraw, "SUPERSEDE"];
    private static readonly string[] Fixed = ["TenantId", "VesselId", "Id", "Kind", "Number", "CreatedBy", "CreatedAt"];
    private static bool Moved(EntityEntry e) => e.State == EntityState.Deleted || e.State == EntityState.Modified && (e.Properties.Any(p => p.IsModified && Fixed.Contains(p.Metadata.Name)) ||
        (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1) || e.State == EntityState.Added && (long)e.Property("Revision").CurrentValue! != 1;

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is EmissionFactorSetRevision or EmissionReportRevision && e.State != EntityState.Added)) throw new InvalidOperationException("The history of emission records is immutable.");
        foreach (var e in changes.Where(e => e.Entity is EmissionFactorSet))
        {
            var row = (EmissionFactorSet)e.Entity;
            if (Moved(e) || e.State == EntityState.Added && row.State != EmissionFactorPolicy.Draft) throw new InvalidOperationException("An emission factor set keeps its identity and grows by one revision.");
            // An approved set is never edited: a new version replaces it.
            if (e.State == EntityState.Modified && e.Property("ContentJson").IsModified && (string)e.Property("State").OriginalValue! != EmissionFactorPolicy.Draft) throw new InvalidOperationException("Only a draft emission factor set is edited.");
            if (!changes.Any(c => c.State == EntityState.Added && c.Entity is EmissionFactorSetRevision r && r.TenantId == row.TenantId && r.SetId == row.Id && r.Revision == row.Revision && r.State == row.State && r.Hash == row.Hash))
                throw new InvalidOperationException("Every change of an emission factor set needs its revision.");
        }
        foreach (var e in changes.Where(e => e.Entity is EmissionReport))
        {
            var row = (EmissionReport)e.Entity;
            if (Moved(e) || e.State == EntityState.Added && row.State != EmissionReportPolicy.Draft) throw new InvalidOperationException("A fuel report keeps its identity and grows by one revision.");
            if (e.State == EntityState.Modified && e.Property("ContentJson").IsModified && !EmissionReportPolicy.Editable((string)e.Property("State").OriginalValue!)) throw new InvalidOperationException("A submitted fuel report is closed.");
            if (!changes.Any(c => c.State == EntityState.Added && c.Entity is EmissionReportRevision r && r.TenantId == row.TenantId && r.ReportId == row.Id && r.Revision == row.Revision && r.State == row.State && r.Hash == row.Hash))
                throw new InvalidOperationException("Every change of a fuel report needs its revision.");
        }
    }

    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => $"'{v}'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<EmissionFactorSet>(b => {
            b.ToTable("EmissionFactorSets", "env", t => t.HasCheckConstraint("CK_EmissionFactorSet_State", "\"Revision\" > 0 AND \"Number\" > 0 AND " + In("Kind", EmissionFactorPolicy.Kinds) + " AND " + In("State", EmissionFactorPolicy.States) +
                " AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" <> 'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL OR \"ApprovedBy\" <> \"CreatedBy\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Kind, x.Number }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.Kind }).IsUnique().HasFilter("\"State\" = 'APPROVED'").HasDatabaseName("IX_EmissionFactorSets_OneApproved");
            b.Property(x => x.Kind).HasMaxLength(24); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64);
            b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<EmissionFactorSetRevision>(b => {
            b.ToTable("EmissionFactorSetRevisions", "env", t => t.HasCheckConstraint("CK_EmissionFactorSetRevision", "\"Revision\" > 0 AND " + In("State", EmissionFactorPolicy.States) + " AND " + In("Action", SetActions) +
                " AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('APPROVE','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10)"));
            b.HasKey(x => new { x.TenantId, x.SetId, x.Revision });
            b.HasOne<EmissionFactorSet>().WithMany().HasForeignKey(x => new { x.TenantId, x.SetId }).HasConstraintName("FK_EmissionFactorSetRevisions_Set").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<EmissionReport>(b => {
            b.ToTable("EmissionReports", "env", t => t.HasCheckConstraint("CK_EmissionReport_State", "\"Revision\" > 0 AND " + In("State", EmissionReportPolicy.States) +
                " AND (\"StartAt\" IS NULL OR \"EndAt\" IS NULL OR \"EndAt\" > \"StartAt\") AND (\"State\" NOT IN ('SUBMITTED','VERIFIED') OR \"StartAt\" IS NOT NULL AND \"EndAt\" IS NOT NULL)" +
                " AND (\"State\" = 'VERIFIED') = (\"VerifiedBy\" IS NOT NULL AND \"VerifiedAt\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.StartAt }); b.HasIndex(x => new { x.TenantId, x.VesselId, x.SavedAt });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<EmissionReportRevision>(b => {
            b.ToTable("EmissionReportRevisions", "env", t => t.HasCheckConstraint("CK_EmissionReportRevision", "\"Revision\" > 0 AND " + In("State", EmissionReportPolicy.States) + " AND " + In("Action", EmissionReportPolicy.Actions) +
                " AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','REOPEN','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10)"));
            b.HasKey(x => new { x.TenantId, x.ReportId, x.Revision });
            b.HasOne<EmissionReport>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.ReportId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_EmissionReportRevisions_Report").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000);
        });
    }
}
