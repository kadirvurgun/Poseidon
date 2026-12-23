using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// PS-VDR-AN-01 G22 (phases 2 and 3, opened by the product owner 23.12.2026): one revision of the company's VDR automation setting. PROPOSED by
// one person, APPROVED or REJECTED by a different person, WITHDRAWN by the proposer; a newer approval SUPERSEDES the previous one. Only the
// APPROVED revision switches automatic intake or the AI summary on; no row means both are off. Content never changes; rows are never deleted.
public sealed class VdrSetting : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public long Revision { get; set; } = 1;
    public string State { get; set; } = OfflinePolicySettingsPolicy.Proposed;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ProposedBy { get; set; }
    public DateTimeOffset ProposedAt { get; set; }
    public string ProposalReason { get; set; } = "";
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public uint Version { get; set; }
}

// Phase 2: one automatic intake of an onboard export. The bytes are never stored: a clean, matching file becomes a package digest, a sealed
// derived copy and its samples; a quarantined one leaves only this row. The device and digest are taken once (QUARANTINED rows excepted, so a
// corrected upload of the same file can follow a failed scan). A human decision moves it out of AUTO_RECEIVED_UNREVIEWED.
public sealed class VdrIntake : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid DeviceId { get; set; }
    public string Sha256 { get; set; } = "";
    public string DeclaredSha256 { get; set; } = "";
    public long ByteCount { get; set; }
    public string State { get; set; } = VdrPolicy.IntakeUnreviewed;
    public string? ErrorCode { get; set; }
    public Guid? PackageId { get; set; }
    public Guid? CopyId { get; set; }
    public int SampleCount { get; set; }
    public int ExcludedCount { get; set; }
    public Guid SettingId { get; set; }
    public string LocalRef { get; set; } = "";
    public Guid ReceivedBy { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public uint Version { get; set; }
}

internal static class VdrAutomationStorage
{
    private const string Schema = "vdr";
    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(v => "'" + v + "'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<VdrSetting>(b =>
        {
            b.ToTable("Settings", Schema, t => t.HasCheckConstraint("CK_VdrSetting_State",
                $"\"Revision\">0 AND \"State\" IN ({In(OfflinePolicySettingsPolicy.States)}) AND " +
                "(\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL)=(\"DecisionReason\" IS NULL) AND " +
                "(\"State\"='PROPOSED')=(\"DecidedBy\" IS NULL) AND (\"State\"='SUPERSEDED')=(\"SupersededAt\" IS NOT NULL) AND " +
                // Maker-checker in the database too.
                "(\"State\" NOT IN ('APPROVED','SUPERSEDED','REJECTED') OR \"DecidedBy\"<>\"ProposedBy\") AND (\"State\"<>'WITHDRAWN' OR \"DecidedBy\"=\"ProposedBy\") AND " +
                "\"ProposedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(r => new { r.TenantId, r.Id }).HasName("PK_VdrSettings"); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).HasConstraintName("FK_VdrSetting_Tenant").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.Revision }).IsUnique().HasDatabaseName("UX_VdrSetting_Revision");
            b.HasIndex(r => new { r.TenantId, r.State }).IsUnique().HasFilter("\"State\" IN ('PROPOSED','APPROVED')").HasDatabaseName("UX_VdrSetting_OneOpen");
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64);
            b.Property(r => r.ProposalReason).HasMaxLength(1000); b.Property(r => r.DecisionReason).HasMaxLength(1000);
        });
        model.Entity<VdrIntake>(b =>
        {
            b.ToTable("Intakes", Schema, t => t.HasCheckConstraint("CK_VdrIntake_Shape",
                $"\"State\" IN ({In(VdrPolicy.IntakeStates)}) AND length(\"Sha256\")=64 AND length(\"DeclaredSha256\")=64 AND \"ByteCount\">0 AND \"ByteCount\"<={VdrPolicy.MaxIntakeBytes} AND " +
                "\"SampleCount\">=0 AND \"ExcludedCount\">=0 AND " +
                // A quarantined intake was never read: no package, no copy, an error code. Every other one has both and no error.
                "(\"State\"='QUARANTINED')=(\"PackageId\" IS NULL) AND (\"PackageId\" IS NULL)=(\"CopyId\" IS NULL) AND (\"State\"='QUARANTINED')=(\"ErrorCode\" IS NOT NULL) AND " +
                $"(\"ErrorCode\" IS NULL OR \"ErrorCode\" IN ({In(VdrPolicy.IntakeErrors)})) AND " +
                // A human decision exists exactly for the decided states, and never by the uploader.
                "(\"State\" IN ('HUMAN_REVIEWED','REJECTED'))=(\"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND " +
                "(\"DecidedBy\" IS NULL OR \"DecidedBy\"<>\"ReceivedBy\") AND (\"State\"<>'REJECTED' OR \"DecisionNote\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }).HasName("PK_VdrIntakes"); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.DeviceId, x.Sha256 }).IsUnique().HasFilter("\"State\" <> 'QUARANTINED'").HasDatabaseName("UX_VdrIntake_Digest");
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.State }).HasDatabaseName("IX_VdrIntake_State");
            b.HasIndex(x => new { x.TenantId, x.CopyId }).HasDatabaseName("IX_VdrIntake_Copy");
            b.Property(x => x.Sha256).HasMaxLength(64); b.Property(x => x.DeclaredSha256).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.ErrorCode).HasMaxLength(32);
            b.Property(x => x.LocalRef).HasMaxLength(VdrPolicy.MaxRef); b.Property(x => x.DecisionNote).HasMaxLength(VdrPolicy.MaxText);
            b.HasOne<SafetyEvent>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.CaseId })
                .HasConstraintName("FK_VdrIntake_Case").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<VdrDevice>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.DeviceId })
                .HasConstraintName("FK_VdrIntake_Device").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<VdrSetting>().WithMany().HasForeignKey(x => new { x.TenantId, x.SettingId }).HasConstraintName("FK_VdrIntake_Setting").OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static string[] SettingAllowed(string before, string after) => (before, after) switch
    {
        ("PROPOSED", "APPROVED") or ("PROPOSED", "REJECTED") or ("PROPOSED", "WITHDRAWN") => ["State", "DecidedBy", "DecidedAt", "DecisionReason"],
        ("APPROVED", "SUPERSEDED") => ["State", "SupersededAt"],
        _ => []
    };

    // Called before the audit projection; the CHECK constraints are the second line.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var e in changes)
        {
            if (e.Entity is VdrSetting && e.State != EntityState.Added)
            {
                var allowed = SettingAllowed((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!);
                if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name)))
                    throw new InvalidOperationException("VDR setting revisions are immutable; propose a new revision.");
            }
            if (e.Entity is VdrIntake && e.State != EntityState.Added)
            {
                var allowed = new[] { "State", "DecidedBy", "DecidedAt", "DecisionNote" };
                if (e.State == EntityState.Deleted || (string)e.Property("State").OriginalValue! != VdrPolicy.IntakeUnreviewed ||
                    (string)e.Property("State").CurrentValue! is not (VdrPolicy.IntakeReviewed or VdrPolicy.IntakeRejected) || e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name)))
                    throw new InvalidOperationException("An automatic intake is decided once and never changed or deleted.");
            }
        }
    }
}
