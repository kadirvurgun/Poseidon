using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SHIP-RECORD-BOOKS storage (62.02 paragraph:240-306). The head holds the current version; every step adds one immutable revision, and a verified book entry one line of the book.
public sealed class ShipRecord : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public string Kind { get; set; } = "";
    // What lists are filtered by: the operation, the subject of a welfare record, the book of an acceptance or the part of a DMLC.
    public string? Category { get; set; }
    public string State { get; set; } = ShipRecordPolicy.Draft;
    public DateTimeOffset? OccurredAt { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // The last verified version stays in force and readable while a correction is prepared.
    public long? AcceptedRevision { get; set; }
    // Everybody who ever saved, submitted, recalled, corrected or asked to retract this record (sorted GUID JSON); none of them decides on it.
    public string AuthorsJson { get; set; } = "[]";
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class ShipRecordRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RecordId { get; set; }
    public Guid VesselId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = ShipRecordPolicy.Draft;
    public string Action { get; set; } = ShipRecordPolicy.Save;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public string? Cause { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// One line of a book. A correction and a retraction are lines of their own; the old line stays where it was.
public sealed class ShipRecordEntry : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public string Kind { get; set; } = "";
    public long Sequence { get; set; }
    public Guid RecordId { get; set; }
    public long Revision { get; set; }
    public string EntryKind { get; set; } = ShipRecordPolicy.Original;
    public long? CorrectsSequence { get; set; }
    public string? PreviousHash { get; set; }
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset PostedAt { get; set; }
    // The verified acceptance record of the book in force when the line was written; none: no acceptance was recorded then (62.02 paragraph:291).
    public Guid? AcceptanceId { get; set; }
    public long? AcceptanceRevision { get; set; }
}
// The signature of the responsible person under all lines since the last signature.
public sealed class ShipRecordPage : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public string Kind { get; set; } = "";
    public long FromSequence { get; set; }
    public long ToSequence { get; set; }
    public string LastHash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SignedAt { get; set; }
}

internal static class ShipRecordStorage
{
    private static string In(string column, string[] values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => "'" + v + "'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ShipRecord>(b => {
            b.ToTable("ShipRecords", "ship", t => t.HasCheckConstraint("CK_ShipRecord_Values", In("Kind", ShipRecordPolicy.Kinds) + " AND " + In("State", ShipRecordPolicy.States) + " AND \"Revision\">0 AND length(\"Hash\")=64" +
                " AND (\"AcceptedRevision\" IS NULL OR \"AcceptedRevision\">0 AND \"AcceptedRevision\"<=\"Revision\") AND (\"State\" NOT IN ('VERIFIED','RETRACTION_REQUESTED','RETRACTED') OR \"AcceptedRevision\" IS NOT NULL) AND (\"State\"<>'WITHDRAWN' OR \"AcceptedRevision\" IS NULL)" +
                " AND (\"State\" NOT IN ('SUBMITTED','VERIFIED') OR \"OccurredAt\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId, x.Kind });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Kind, x.SavedAt });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(24); b.Property(x => x.Category).HasMaxLength(40); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64);
            b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<ShipRecordRevision>(b => {
            b.ToTable("ShipRecordRevisions", "ship", t => t.HasCheckConstraint("CK_ShipRecordRevision_Values", In("State", ShipRecordPolicy.States) + " AND " + In("Action", ShipRecordPolicy.Actions) + " AND \"Revision\">0 AND length(\"Hash\")=64" +
                " AND (" + In("Action", ShipRecordPolicy.Actions.Where(a => !ShipRecordPolicy.NeedsReason(a)).ToArray()) + " OR \"Reason\" IS NOT NULL) AND (\"Action\"='RETRACT')=(\"Cause\" IS NOT NULL) AND (\"Cause\" IS NULL OR " + In("Cause", ShipRecordPolicy.Causes) + ")"));
            b.HasKey(x => new { x.TenantId, x.RecordId, x.Revision });
            b.HasOne<ShipRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.RecordId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Cause).HasMaxLength(24); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<ShipRecordEntry>(b => {
            b.ToTable("ShipRecordEntries", "ship", t => t.HasCheckConstraint("CK_ShipRecordEntry_Values", In("Kind", ShipRecordPolicy.Books) + " AND " + In("EntryKind", ShipRecordPolicy.EntryKinds) + " AND \"Sequence\">0 AND length(\"Hash\")=64 AND (\"Sequence\"=1)=(\"PreviousHash\" IS NULL)" +
                " AND (\"EntryKind\"='ORIGINAL')=(\"CorrectsSequence\" IS NULL) AND (\"CorrectsSequence\" IS NULL OR \"CorrectsSequence\"<\"Sequence\")"));
            b.HasKey(x => new { x.TenantId, x.VesselId, x.Kind, x.Sequence });
            b.HasIndex(x => new { x.TenantId, x.RecordId, x.Revision }).IsUnique();
            b.HasOne<ShipRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.RecordId, x.VesselId, x.Kind }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId, x.Kind }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ShipRecordRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.RecordId, x.Revision }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(24); b.Property(x => x.EntryKind).HasMaxLength(24); b.Property(x => x.PreviousHash).HasMaxLength(64); b.Property(x => x.Hash).HasMaxLength(64);
        });
        model.Entity<ShipRecordPage>(b => {
            b.ToTable("ShipRecordPages", "ship", t => t.HasCheckConstraint("CK_ShipRecordPage_Values", In("Kind", ShipRecordPolicy.Books) + " AND \"FromSequence\">0 AND \"ToSequence\">=\"FromSequence\" AND length(\"LastHash\")=64"));
            b.HasKey(x => new { x.TenantId, x.VesselId, x.Kind, x.FromSequence });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Kind, x.ToSequence }).IsUnique();
            b.HasOne<ShipRecordEntry>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.Kind, x.ToSequence }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(24); b.Property(x => x.LastHash).HasMaxLength(64);
        });
    }

    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is ShipRecordRevision or ShipRecordEntry or ShipRecordPage && e.State != EntityState.Added))
            throw new InvalidOperationException("Ship record revisions, book lines and signatures are append-only.");
        if (changes.Any(e => e.Entity is ShipRecord r && (e.State == EntityState.Deleted || e.State == EntityState.Modified && (e.Property("VesselId").IsModified || e.Property("Kind").IsModified || r.Revision != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Ship records stay with their vessel and book; add one revision instead of changing or deleting.");
    }
}
