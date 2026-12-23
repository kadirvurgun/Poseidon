using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 57.01: one recognition program (the published criteria) or one nomination under it. Mutable head with append-only history and decisions.
// No column holds points, money, a score or a link to a safety report.
public sealed class RecognitionRecord : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = "PROGRAM";
    // Program only.
    public string? Code { get; set; }
    // Nomination only.
    public Guid? ProgramId { get; set; }
    public Guid? NomineeId { get; set; }
    public long Revision { get; set; } = 1;
    public string State { get; set; } = "DRAFT";
    public string ContentJson { get; set; } = "{}";
    // Everyone who wrote or submitted the text (sorted GUID JSON). The list only grows.
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class RecognitionEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RecordId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "DRAFT";
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// The decision of one person on one submitted revision.
public sealed class RecognitionDecision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RecordId { get; set; }
    public long Revision { get; set; }
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";
    // One answer per criterion of the published program, in its order. Empty for a program or a return.
    public string AssessmentJson { get; set; } = "[]";
    public string AuthorsJson { get; set; } = "[]";
    public Guid? NomineeId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

public static class RecognitionStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    private const string Independent = "NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text)) AND (\"NomineeId\" IS NULL OR \"NomineeId\"<>\"ActorId\")";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<RecognitionRecord>(b =>
        {
            b.ToTable("Records", "recognition", t =>
            {
                t.HasCheckConstraint("CK_RecognitionRecord_State", "\"Revision\">0 AND ((\"Kind\"='PROGRAM' AND \"Code\" IS NOT NULL AND \"ProgramId\" IS NULL AND \"NomineeId\" IS NULL AND \"State\" IN (" + In(RecognitionPolicy.ProgramStates) + ")) OR " +
                    "(\"Kind\"='NOMINATION' AND \"Code\" IS NULL AND \"ProgramId\" IS NOT NULL AND \"NomineeId\" IS NOT NULL AND \"NomineeId\"<>\"CreatedBy\" AND \"State\" IN (" + In(RecognitionPolicy.NominationStates) + ")))");
                t.HasCheckConstraint("CK_RecognitionRecord_Independent", "\"State\" NOT IN ('PUBLISHED','APPROVED','REJECTED') OR " + Independent);
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<RecognitionRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.ProgramId }).HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id }).HasConstraintName("FK_RecognitionRecord_Program").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.CompanyId, x.Code }).IsUnique().HasFilter("\"Code\" IS NOT NULL");
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.Code).HasMaxLength(50); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<RecognitionEvent>(b =>
        {
            b.ToTable("RecordEvents", "recognition", t => t.HasCheckConstraint("CK_RecognitionEvent_State", "\"Revision\">0 AND \"State\" IN (" + In(RecognitionPolicy.States) + ") AND \"ReasonCode\" IN (" + In(RecognitionPolicy.ReasonCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.RecordId, x.Revision });
            b.HasOne<RecognitionRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.RecordId }).HasConstraintName("FK_RecognitionEvent_Record").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ContentJson).HasColumnType("text");
        });
        model.Entity<RecognitionDecision>(b =>
        {
            b.ToTable("Decisions", "recognition", t => t.HasCheckConstraint("CK_RecognitionDecision_Independent", "\"Decision\" IN (" + In(RecognitionPolicy.Decisions) + ") AND length(\"Reason\")>=10 AND " + Independent));
            b.HasKey(x => new { x.TenantId, x.RecordId, x.Revision });
            b.HasOne<RecognitionEvent>().WithMany().HasForeignKey(x => new { x.TenantId, x.RecordId, x.Revision }).HasConstraintName("FK_RecognitionDecision_Event").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.AssessmentJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
    }

    // Called by PoseidonDbContext before audit projection. A text changes only while its draft is open, and no author is ever dropped.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is RecognitionEvent or RecognitionDecision && e.State != EntityState.Added)) throw new InvalidOperationException("Recognition history and decisions are immutable.");
        foreach (var e in changes.Where(e => e.Entity is RecognitionRecord && e.State is EntityState.Deleted or EntityState.Modified))
        {
            T Was<T>(string name) => (T)e.Property(name).OriginalValue!; T Is<T>(string name) => (T)e.Property(name).CurrentValue!;
            static string[] Ids(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];
            if (e.State == EntityState.Deleted || Is<long>("Revision") != Was<long>("Revision") + 1 || e.Properties.Any(p => p.Metadata.Name is "TenantId" or "CompanyId" or "Id" or "Kind" or "Code" or "ProgramId" or "NomineeId" or "CreatedBy" && !Equals(p.OriginalValue, p.CurrentValue)))
                throw new InvalidOperationException("The identity of a recognition record is immutable; append one revision.");
            if (Ids(Was<string>("AuthorsJson")).Except(Ids(Is<string>("AuthorsJson"))).Any()) throw new InvalidOperationException("An author of a recognition record cannot be removed.");
            if (Was<string>("ContentJson") != Is<string>("ContentJson") && Was<string>("State") is not ("DRAFT" or "RETURNED")) throw new InvalidOperationException("The text of a recognition record changes only while its draft is open.");
        }
    }
}
