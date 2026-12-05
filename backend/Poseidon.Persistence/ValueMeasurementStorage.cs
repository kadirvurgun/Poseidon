using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// What a person measured once, with the raw numbers and the version of the company method. Another person confirms or rejects it; it is never edited.
// A confirmed value can only be replaced by another measurement that names it and says why, and that another person confirmed.
public sealed class ValueMeasurement : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Measure { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Phase { get; set; } = "";
    public DateOnly PeriodStart { get; set; }
    // The first day after the period.
    public DateOnly PeriodEnd { get; set; }
    public string RawJson { get; set; } = "{}";
    // Null: the raw numbers have no value, for example nothing was observed. It is never zero.
    public decimal? Value { get; set; }
    public int Sample { get; set; }
    public string Reference { get; set; } = "";
    public string? Note { get; set; }
    public Guid RuleId { get; set; }
    public long RuleRevision { get; set; }
    public string State { get; set; } = CustomerValuePolicy.Recorded;
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewReason { get; set; }
    public Guid? Replaces { get; set; }
    public string? ReplaceReason { get; set; }
    public uint Version { get; set; }
}

internal static class ValueMeasurementStorage
{
    private static string In(IEnumerable<string> values) => "(" + string.Join(',', values.Select(v => "'" + v + "'")) + ")";
    internal static void Configure(ModelBuilder model) => model.Entity<ValueMeasurement>(b =>
    {
        b.ToTable("ValueMeasurements", "governance", t => t.HasCheckConstraint("CK_ValueMeasurement_State", "\"Measure\" IN " + In(CustomerValuePolicy.Measures) + " AND \"Mode\" IN " + In(CustomerValuePolicy.Modes) + " AND \"Phase\" IN " + In(CustomerValuePolicy.Phases) +
            " AND \"State\" IN " + In(CustomerValuePolicy.States) + " AND \"PeriodEnd\">\"PeriodStart\" AND \"Sample\">=0 AND (\"Value\" IS NULL OR \"Value\">=0 AND \"Sample\">0) AND char_length(\"Reference\")>0 AND (\"State\"='RECORDED')=(\"ReviewedBy\" IS NULL) AND " +
            "(\"ReviewedBy\" IS NULL)=(\"ReviewedAt\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewReason\" IS NULL) AND (\"ReviewedBy\" IS NULL OR \"ReviewedBy\"<>\"ActorId\") AND (\"State\" NOT IN ('CONFIRMED','REPLACED') OR \"Value\" IS NOT NULL)" +
            " AND (\"Replaces\" IS NULL)=(\"ReplaceReason\" IS NULL) AND \"Replaces\" IS DISTINCT FROM \"Id\""));
        // One confirmed value for a measure, mode, phase and period, and one starting value for a measure and mode.
        b.HasIndex(r => new { r.TenantId, r.Measure, r.Mode, r.Phase, r.PeriodStart }).IsUnique().HasFilter("\"State\" = 'CONFIRMED'").HasDatabaseName("UX_ValueMeasurement_Confirmed");
        b.HasIndex(r => new { r.TenantId, r.Measure, r.Mode }).IsUnique().HasFilter("\"State\" = 'CONFIRMED' AND \"Phase\" = 'BASELINE'").HasDatabaseName("UX_ValueMeasurement_Baseline");
        b.HasOne<ValueMeasurement>().WithMany().HasForeignKey(r => new { r.TenantId, r.Replaces }).HasConstraintName("FK_ValueMeasurement_Replaces").OnDelete(DeleteBehavior.Restrict);
        b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion(); b.HasIndex(r => new { r.TenantId, r.Measure, r.Mode, r.Phase, r.State, r.PeriodStart });
        b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CompanyRule>().WithMany().HasForeignKey(r => new { r.TenantId, r.RuleId }).HasConstraintName("FK_ValueMeasurement_Rule").OnDelete(DeleteBehavior.Restrict);
        b.Property(r => r.Measure).HasMaxLength(32); b.Property(r => r.Mode).HasMaxLength(8); b.Property(r => r.Phase).HasMaxLength(16); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.RawJson).HasColumnType("text");
        b.Property(r => r.Value).HasPrecision(12, 1); b.Property(r => r.Reference).HasMaxLength(200); b.Property(r => r.Note).HasMaxLength(4000); b.Property(r => r.ReviewReason).HasMaxLength(1000); b.Property(r => r.ReplaceReason).HasMaxLength(1000);
    });

    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is ValueMeasurement && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            !(e.Property("State").OriginalValue is CustomerValuePolicy.Recorded && e.Property("State").CurrentValue is CustomerValuePolicy.Confirmed or CustomerValuePolicy.Rejected &&
                e.Properties.All(p => !p.IsModified || p.Metadata.Name is "State" or "ReviewedBy" or "ReviewedAt" or "ReviewReason") ||
              e.Property("State").OriginalValue is CustomerValuePolicy.Confirmed && e.Property("State").CurrentValue is CustomerValuePolicy.Replaced && e.Properties.All(p => !p.IsModified || p.Metadata.Name == "State")))))
            throw new InvalidOperationException("A measurement is immutable; it is confirmed or rejected once by another person, and a confirmed one can only be replaced.");
    }
}
