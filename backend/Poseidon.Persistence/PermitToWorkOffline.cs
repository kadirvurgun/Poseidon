using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// OFF-05 (RAD-001-AC2) permit-to-work offline namespace: separate from crew/tug/daily/work-order/safety/renewal
// grants. One enrollment binds one actor + vessel + device key; only the closed PermitToWorkOfflineRules operations
// (draft create/edit, gas measurement, PLANNED isolation point) can be replayed through it. No plaintext command,
// key material or credential is stored; the conflict context (base/captured/server) is protected with server
// data protection and never copied into audit rows.
public sealed class PermitToWorkOfflineEnrollment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ActorId { get; set; }
    public Guid VesselId { get; set; }
    public Guid DeviceId { get; set; }
    public Guid KeyId { get; set; }
    public string Challenge { get; set; } = "";
    public string? PublicKey { get; set; }
    public string PolicyVersion { get; set; } = "";
    public string PolicyDigest { get; set; } = "";
    public string AuthorityDigest { get; set; } = "";
    public string SourceVersion { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset RetainUntil { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class PermitToWorkOfflineLifecycle : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EnrollmentId { get; set; }
    public Guid ActorId { get; set; }
    public Guid VesselId { get; set; }
    public string Action { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; }
}
// One immutable receipt per (actor, command key). BaseVersion 0 = a create (no server base existed).
public sealed class PermitToWorkOfflineOutcome : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public Guid CommandId { get; set; }
    public Guid EnrollmentId { get; set; }
    public Guid VesselId { get; set; }
    public Guid PermitId { get; set; }
    public string Operation { get; set; } = "";
    public Guid? ParentCommandId { get; set; }
    public string Digest { get; set; } = "";
    public string Result { get; set; } = "";
    public uint BaseVersion { get; set; }
    public uint ServerVersion { get; set; }
    public long Revision { get; set; }
    public string OutcomeJson { get; set; } = "";
    public string ProtectedContext { get; set; } = "";
    public DateTimeOffset CapturedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

public static class PermitToWorkOfflineStorage
{
    public static readonly string[] LifecycleActions = ["Enrolled", "Renewed", "KeyEnrolled", "Revoked", "KeyLost", "CleanupAllowed"];
    private static string In(IEnumerable<string> values) => "(" + string.Join(',', values.Select(v => "'" + v + "'")) + ")";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<PermitToWorkOfflineEnrollment>(b => {
            b.ToTable("PermitToWorkEnrollments", "offline", t => t.HasCheckConstraint("CK_PermitToWorkOfflineEnrollment_State",
                "\"ExpiresAt\" > \"CreatedAt\" AND \"RetainUntil\" >= \"ExpiresAt\""));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ActorId, x.VesselId }).HasName("AK_PermitToWorkOfflineEnrollment_Scope");
            b.HasIndex(x => new { x.TenantId, x.ActorId, x.VesselId, x.CreatedAt }).HasDatabaseName("IX_PermitToWorkOfflineEnrollment_Owner");
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_PermitToWorkOffline_Vessel").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Challenge).HasMaxLength(64); b.Property(x => x.PublicKey).HasMaxLength(256); b.Property(x => x.PolicyVersion).HasMaxLength(80);
            b.Property(x => x.PolicyDigest).HasMaxLength(64); b.Property(x => x.AuthorityDigest).HasMaxLength(64); b.Property(x => x.SourceVersion).HasMaxLength(192);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<PermitToWorkOfflineLifecycle>(b => {
            b.ToTable("PermitToWorkLifecycle", "offline", t => t.HasCheckConstraint("CK_PermitToWorkOfflineLifecycle_Action", "\"Action\" IN " + In(LifecycleActions)));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Action).HasMaxLength(24);
            b.HasIndex(x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId }).HasDatabaseName("IX_PermitToWorkOfflineLifecycle_Scope");
            b.HasOne<PermitToWorkOfflineEnrollment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ActorId, x.VesselId }).HasConstraintName("FK_PermitToWorkOfflineLifecycle_Enrollment").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PermitToWorkOfflineOutcome>(b => {
            b.ToTable("PermitToWorkOutcomes", "offline", t => t.HasCheckConstraint("CK_PermitToWorkOfflineOutcome_State",
                "\"ServerVersion\" > 0 AND \"Revision\" > 0 AND \"Result\" IN " + In(PermitToWorkOfflineRules.Results) + " AND \"Operation\" IN " + In(PermitToWorkOfflineRules.Operations) +
                " AND (\"Result\" <> 'ServerRetained' OR \"ParentCommandId\" IS NOT NULL) AND (\"BaseVersion\" > 0 OR \"Operation\" = '" + PermitToWorkOfflineRules.Create + "')" +
                " AND (\"Operation\" <> '" + PermitToWorkOfflineRules.Create + "' OR \"Result\" = 'Committed' AND \"BaseVersion\" = 0 AND \"ParentCommandId\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.ActorId, x.CommandId });
            b.HasAlternateKey(x => new { x.TenantId, x.ActorId, x.CommandId, x.EnrollmentId }).HasName("AK_PermitToWorkOfflineOutcome_ParentScope");
            b.HasIndex(x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId, x.PermitId }).HasDatabaseName("IX_PermitToWorkOfflineOutcome_Scope");
            b.HasIndex(x => new { x.TenantId, x.ActorId, x.VesselId, x.Result, x.ReceivedAt }).HasDatabaseName("IX_PermitToWorkOfflineOutcome_Conflicts");
            b.HasIndex(x => new { x.TenantId, x.ActorId, x.ParentCommandId, x.EnrollmentId }).HasDatabaseName("IX_PermitToWorkOfflineOutcome_ParentScope");
            // At most one resolution per conflict.
            b.HasIndex(x => new { x.TenantId, x.ActorId, x.ParentCommandId }).HasDatabaseName("UX_PermitToWorkOfflineOutcome_Resolution").IsUnique().HasFilter("\"ParentCommandId\" IS NOT NULL");
            b.HasOne<PermitToWorkOfflineEnrollment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ActorId, x.VesselId }).HasConstraintName("FK_PermitToWorkOfflineOutcome_Enrollment").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PermitToWorkOfflineOutcome>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActorId, x.ParentCommandId, x.EnrollmentId })
                .HasPrincipalKey(x => new { x.TenantId, x.ActorId, x.CommandId, x.EnrollmentId }).HasConstraintName("FK_PermitToWorkOfflineOutcome_Parent").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WorkPermit>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.PermitId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_PermitToWorkOfflineOutcome_Permit").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Operation).HasMaxLength(48); b.Property(x => x.Digest).HasMaxLength(64); b.Property(x => x.Result).HasMaxLength(24);
            b.Property(x => x.OutcomeJson).HasColumnType("text"); b.Property(x => x.ProtectedContext).HasColumnType("text");
        });
    }
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is PermitToWorkOfflineLifecycle or PermitToWorkOfflineOutcome && e.State != EntityState.Added))
            throw new InvalidOperationException("Permit-to-work offline lineage is immutable.");
        if (changes.Any(e => e.Entity is PermitToWorkOfflineEnrollment && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("ExpiresAt" or "RevokedAt" or "PublicKey")) || e.Property("RevokedAt").OriginalValue != null ||
             (DateTimeOffset)e.Property("ExpiresAt").CurrentValue! < (DateTimeOffset)e.Property("ExpiresAt").OriginalValue! ||
             e.Property("PublicKey").OriginalValue != null && !Equals(e.Property("PublicKey").OriginalValue, e.Property("PublicKey").CurrentValue)))))
            throw new InvalidOperationException("Permit-to-work offline ownership and key identity are immutable.");
    }
}
