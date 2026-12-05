using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// FIELDS-SAFETY. 61.02 §6-13 and §25, 61.03 §9 and §37: muster lists, drills, shore support, DPA acknowledgements and the safety context of a departure.
// Mutable head (xmin) with append-only revisions; every revision keeps its own content, action, person and reason. Never seeded.
public sealed class SafetyRecord : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = SafetyRecordPolicy.Muster;
    // The scenario of a muster list or a drill, so that the database can keep one approved list per scenario.
    public string? Scenario { get; set; }
    public string State { get; set; } = "DRAFT";
    public long Revision { get; set; } = 1;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // Number of an approved muster list, per vessel and scenario.
    public int? VersionNo { get; set; }
    // The day a reviewed, completed drill ended: the only source of "last drill".
    public DateOnly? DrilledOn { get; set; }
    // The account of the shore office that a support request was given to.
    public Guid? AssigneeId { get; set; }
    // The departure decision a DPA acknowledgement belongs to.
    public Guid? DecisionId { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class SafetyRecordRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid RecordId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "DRAFT";
    public string Action { get; set; } = "CREATE";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

internal static class SafetyRecordStorage
{
    private static readonly string[] Fixed = ["TenantId", "VesselId", "Id", "Kind", "DecisionId", "CreatedBy", "CreatedAt"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is SafetyRecordRevision && e.State != EntityState.Added)) throw new InvalidOperationException("The history of a safety record is immutable.");
        foreach (var e in changes.Where(e => e.Entity is SafetyRecord))
        {
            var row = (SafetyRecord)e.Entity;
            if (e.State == EntityState.Deleted || e.State == EntityState.Modified && (e.Properties.Any(p => p.IsModified && Fixed.Contains(p.Metadata.Name)) || row.Revision != (long)e.Property("Revision").OriginalValue! + 1) ||
                e.State == EntityState.Added && (row.Revision != 1 || row.State != SafetyRecordPolicy.Start(row.Kind)))
                throw new InvalidOperationException("A safety record keeps its identity and grows by one revision.");
            // A content that somebody reviewed stays as it is: it is opened again by a step first.
            if (e.State == EntityState.Modified && e.Property("ContentJson").IsModified && !SafetyRecordPolicy.Editable(row.Kind, row.State)) throw new InvalidOperationException("The content of this safety record is closed.");
            if (!changes.Any(c => c.State == EntityState.Added && c.Entity is SafetyRecordRevision r && r.RecordId == row.Id && r.TenantId == row.TenantId && r.Revision == row.Revision && r.State == row.State && r.Hash == row.Hash))
                throw new InvalidOperationException("Every change of a safety record needs its revision.");
        }
    }

    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => $"'{v}'"))})";
    // Exactly the states that the steps of a kind can reach.
    private static string States => string.Join(" OR ", SafetyRecordPolicy.Kinds.Select(k => $"\"Kind\" = '{k}' AND " +
        In("State", SafetyRecordPolicy.Steps.Where(s => s.Kind == k).SelectMany(s => new[] { s.From, s.To }).Append(SafetyRecordPolicy.Start(k)).Concat(k == SafetyRecordPolicy.Muster ? ["SUPERSEDED"] : []).Distinct())));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SafetyRecord>(b => {
            b.ToTable("SafetyRecords", "hse", t => {
                t.HasCheckConstraint("CK_SafetyRecord_State", "\"Revision\" > 0 AND (" + States + ")");
                t.HasCheckConstraint("CK_SafetyRecord_Values", "(\"Scenario\" IS NULL OR " + In("Scenario", SafetyRecordPolicy.Scenarios) + " AND \"Kind\" IN ('MUSTER','DRILL')) AND (\"Kind\" = 'DPA_ACK') = (\"DecisionId\" IS NOT NULL) AND " +
                    "(\"VersionNo\" IS NULL OR \"VersionNo\" > 0 AND \"Kind\" = 'MUSTER' AND \"Scenario\" IS NOT NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"VersionNo\" IS NOT NULL) AND " +
                    "(\"State\" NOT IN ('ASSIGNED','IN_PROGRESS','COMPLETION_REPORTED','COMPLETED') OR \"AssigneeId\" IS NOT NULL) AND (\"AssigneeId\" IS NULL OR \"Kind\" = 'SUPPORT') AND " +
                    "(\"DrilledOn\" IS NULL OR \"Kind\" = 'DRILL' AND \"State\" = 'REVIEWED' AND \"Scenario\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Kind, x.SavedAt });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Scenario }).IsUnique().HasFilter("\"State\" = 'APPROVED'").HasDatabaseName("UX_SafetyRecords_ApprovedList");
            b.HasIndex(x => new { x.TenantId, x.DecisionId }).IsUnique().HasFilter("\"DecisionId\" IS NOT NULL").HasDatabaseName("UX_SafetyRecords_Decision");
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<DepartureDecision>().WithMany().HasForeignKey(x => new { x.TenantId, x.DecisionId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).HasConstraintName("FK_SafetyRecords_Decision").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(24); b.Property(x => x.Scenario).HasMaxLength(24); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text");
            b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<SafetyRecordRevision>(b => {
            b.ToTable("SafetyRecordRevisions", "hse", t => t.HasCheckConstraint("CK_SafetyRecordRevision", "\"Revision\" > 0 AND " + In("State", SafetyRecordPolicy.States) + " AND " + In("Action", SafetyRecordPolicy.Actions) +
                " AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Reason\" IS NULL OR char_length(\"Reason\") >= 10) AND (" + In("Action", ["CREATE", "SAVE", "SUBMIT", "RECALL", "SUPERSEDE", "EXECUTE", "ASSIGN", "START"]) + " OR \"Reason\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.RecordId, x.Revision });
            b.HasOne<SafetyRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RecordId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_SafetyRecordRevisions_Record").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000);
        });
    }
}
