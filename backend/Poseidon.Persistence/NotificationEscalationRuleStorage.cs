using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// UXF-10 notification escalation rule (Poseidon.Domain.NotificationEscalationRulePolicy). A tenant definition written only by a notification
// administrator through the audited SaveChanges path. TargetRoleId names a fixed system role bundle or a tenant role (no FK: system bundles are
// not rows); TargetMembershipId names a membership of the tenant. FINAL-CLEANUP-20261223: NotificationEngine reads the in-force rows of the maintenance
// notice families (NotificationEscalationRulePolicy.EngineSourceKinds: maintenance families by NotificationEngine, due-notice families by DueNoticeEvaluator).
public sealed class NotificationEscalationRule : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string SourceKind { get; set; }
    public required string MinSeverity { get; set; }
    public int WaitMinutes { get; set; }
    public required string TargetKind { get; set; }
    public Guid? TargetRoleId { get; set; }
    public Guid? TargetMembershipId { get; set; }
    public bool Active { get; set; }
    public string? Notes { get; set; }
    public long Revision { get; set; } = 1;
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    // A synthetic example is never in force; a person's edit makes it their own declaration.
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}

public static class NotificationEscalationRuleStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    internal static readonly string[] Provenances = ["UserDeclaredUnverified", "SyntheticUnverified"];

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<NotificationEscalationRule>(b =>
        {
            b.ToTable("NotificationEscalationRules", "engagement", t =>
            {
                t.HasCheckConstraint("CK_NotificationEscalationRule_Codes", "\"SourceKind\" IN (" + In(NotificationEscalationRulePolicy.SourceKinds) + ") AND \"MinSeverity\" IN (" +
                    In(NotificationEscalationRulePolicy.Severities) + ") AND \"TargetKind\" IN (" + In(NotificationEscalationRulePolicy.TargetKinds) + ") AND \"Provenance\" IN (" + In(Provenances) + ")");
                t.HasCheckConstraint("CK_NotificationEscalationRule_Target",
                    "(\"TargetKind\" = 'ROLE' AND \"TargetRoleId\" IS NOT NULL AND \"TargetMembershipId\" IS NULL) OR (\"TargetKind\" = 'PERSON' AND \"TargetMembershipId\" IS NOT NULL AND \"TargetRoleId\" IS NULL)");
                t.HasCheckConstraint("CK_NotificationEscalationRule_Text", "length(btrim(\"Name\")) BETWEEN " + NotificationEscalationRulePolicy.NameMin + " AND " + NotificationEscalationRulePolicy.NameMax +
                    " AND \"WaitMinutes\" BETWEEN " + NotificationEscalationRulePolicy.MinimumWaitMinutes + " AND " + NotificationEscalationRulePolicy.MaximumWaitMinutes +
                    " AND \"Revision\" >= 1 AND length(\"CreatedBy\") > 0");
                t.HasCheckConstraint("CK_NotificationEscalationRule_Synthetic", "\"Provenance\" <> 'SyntheticUnverified' OR NOT \"Active\"");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasDatabaseName("IX_NotificationEscalationRules_Name");
            b.HasIndex(x => new { x.TenantId, x.Active, x.SourceKind }).HasDatabaseName("IX_NotificationEscalationRules_Active");
            b.HasOne<AccountMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.TargetMembershipId })
                .HasConstraintName("FK_NotificationEscalationRules_Membership").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Name).HasMaxLength(NotificationEscalationRulePolicy.NameMax);
            b.Property(x => x.SourceKind).HasMaxLength(32); b.Property(x => x.MinSeverity).HasMaxLength(16); b.Property(x => x.TargetKind).HasMaxLength(16);
            b.Property(x => x.Notes).HasMaxLength(NotificationEscalationRulePolicy.NotesMax);
            b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.UpdatedBy).HasMaxLength(200); b.Property(x => x.Provenance).HasMaxLength(32);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
