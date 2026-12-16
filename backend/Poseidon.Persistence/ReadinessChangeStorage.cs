using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// One person changed a record that the readiness checks read, in a way that may ask less of them. BeforeJson is what the record said before. ActorId null: the writer is not known.
public sealed class ReadinessChange : ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Kind { get; set; } = "";
    public Guid RecordId { get; set; }
    public long Sequence { get; set; }
    public Guid VesselId { get; set; }
    public string BeforeJson { get; set; } = "{}";
    public Guid? ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
// A second person confirmed every change of the record up to this one.
public sealed class ReadinessConfirmation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Kind { get; set; } = "";
    public Guid RecordId { get; set; }
    public long Sequence { get; set; }
    public Guid VesselId { get; set; }
    public Guid ActorId { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; }
}

internal static class ReadinessChangeStorage
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ReadinessChange>(b =>
        {
            b.ToTable("ReadinessChanges", "core", t => t.HasCheckConstraint("CK_ReadinessChange", $"\"Sequence\" > 0 AND \"Kind\" IN ({string.Join(',', ReadinessEasingPolicy.Kinds.Select(k => $"'{k}'"))}) AND \"ActorId\" IS DISTINCT FROM '00000000-0000-0000-0000-000000000000'"));
            b.HasKey(x => new { x.TenantId, x.Kind, x.RecordId, x.Sequence }); b.Property(x => x.Kind).HasMaxLength(32); b.Property(x => x.BeforeJson).HasColumnType("jsonb");
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Kind });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ReadinessConfirmation>(b =>
        {
            b.ToTable("ReadinessConfirmations", "core", t => t.HasCheckConstraint("CK_ReadinessConfirmation", "btrim(\"Reason\") <> '' AND \"ActorId\" <> '00000000-0000-0000-0000-000000000000'"));
            b.HasKey(x => new { x.TenantId, x.Kind, x.RecordId, x.Sequence }); b.Property(x => x.Kind).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(2000);
            b.HasOne<ReadinessChange>().WithMany().HasForeignKey(x => new { x.TenantId, x.Kind, x.RecordId, x.Sequence }).OnDelete(DeleteBehavior.Restrict);
        });
    }
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is ReadinessChange or ReadinessConfirmation && e.State != EntityState.Added)) throw new InvalidOperationException("Readiness changes and their confirmations are immutable.");
    }
}
