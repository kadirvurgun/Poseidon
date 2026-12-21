using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-07: one browser or phone of one person that may receive web push. Endpoint and keys are a capability of the push service: they travel only in
// ProtectedSubscription (Data Protection, bound to tenant and row) and never into a log or the audit trail. EndpointHash keeps one row per device.
// A row is never deleted: revoking ends it, and the protected part is erased.
public sealed class PushSubscription : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ActorId { get; set; }
    public string EndpointHash { get; set; } = "";
    public string? ProtectedSubscription { get; set; }
    public string? Label { get; set; }
    public string State { get; set; } = WebPushPolicy.Active;
    public long Revision { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSentAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public string? RevokeReason { get; set; }
    public uint Version { get; set; }
}

// Outbox row for one new inbox item of one person (InboxNotice). Due reminders use NoticeDelivery with the PUSH channel; this table covers the rest of
// the inbox. One row per notice: the unique key makes a restart or a second instance harmless. It holds no address and no text.
public sealed class PushDelivery : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid NoticeId { get; set; }
    public Guid RecipientId { get; set; }
    public string Kind { get; set; } = WebPushPolicy.InboxKind;
    public string State { get; set; } = NoticeDeliveryPolicy.Queued;
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastErrorCode { get; set; }
    public uint Version { get; set; }
}

internal static class WebPushStorage
{
    internal const int ProtectedMaxLength = 8192;
    private const string Empty = "'00000000-0000-0000-0000-000000000000'::uuid";
    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(v => $"'{v}'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<PushSubscription>(b =>
        {
            b.ToTable("PushSubscriptions", "engagement", t => t.HasCheckConstraint("CK_PushSubscription_Closed",
                $"\"Revision\">0 AND \"ActorId\"<>{Empty} AND \"State\" IN ({In(WebPushPolicy.States)}) AND length(\"EndpointHash\")=64 AND " +
                $"(\"RevokeReason\" IS NULL OR \"RevokeReason\" IN ({In(WebPushPolicy.RevokeReasons)})) AND " +
                // An active device holds its protected endpoint; a revoked one never does and says when, by whom and why.
                "((\"State\"='ACTIVE' AND \"ProtectedSubscription\" IS NOT NULL AND \"RevokedAt\" IS NULL AND \"RevokedBy\" IS NULL AND \"RevokeReason\" IS NULL) OR " +
                "(\"State\"='REVOKED' AND \"ProtectedSubscription\" IS NULL AND \"RevokedAt\" IS NOT NULL AND \"RevokedBy\" IS NOT NULL AND \"RevokeReason\" IS NOT NULL))"));
            b.HasKey(s => new { s.TenantId, s.Id }); b.Property(s => s.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
            // One active row per device and person; the same browser registered again finds its row.
            b.HasIndex(s => new { s.TenantId, s.ActorId, s.EndpointHash }).IsUnique().HasFilter("\"State\" = 'ACTIVE'").HasDatabaseName("UX_PushSubscription_Device");
            b.HasIndex(s => new { s.TenantId, s.ActorId, s.State }).HasDatabaseName("IX_PushSubscription_Person");
            b.Property(s => s.EndpointHash).HasMaxLength(64); b.Property(s => s.ProtectedSubscription).HasMaxLength(ProtectedMaxLength);
            b.Property(s => s.Label).HasMaxLength(WebPushPolicy.MaxLabel); b.Property(s => s.State).HasMaxLength(16);
            b.Property(s => s.RevokedBy).HasMaxLength(80); b.Property(s => s.RevokeReason).HasMaxLength(32);
        });
        model.Entity<PushDelivery>(b =>
        {
            b.ToTable("PushDeliveries", "engagement", t => t.HasCheckConstraint("CK_PushDelivery_Closed",
                $"\"RecipientId\"<>{Empty} AND \"Kind\" IN ({In(WebPushPolicy.Kinds)}) AND \"State\" IN ({In(NoticeDeliveryPolicy.States)}) AND \"Attempts\">=0 AND \"Attempts\"<={InvitationDeliveryPolicy.MaxAttempts} AND " +
                $"(\"LastErrorCode\" IS NULL OR \"LastErrorCode\" IN ({In(NoticeDeliveryPolicy.ErrorCodes)})) AND " +
                "((\"State\"='QUEUED' AND \"NextAttemptAt\" IS NOT NULL AND \"CompletedAt\" IS NULL) OR (\"State\"<>'QUEUED' AND \"CompletedAt\" IS NOT NULL))"));
            b.HasKey(d => new { d.TenantId, d.Id }); b.Property(d => d.Version).IsRowVersion();
            b.HasIndex(d => new { d.TenantId, d.NoticeId }).IsUnique().HasDatabaseName("UX_PushDelivery_Notice");
            b.HasIndex(d => d.NextAttemptAt).HasFilter("\"State\" = 'QUEUED'").HasDatabaseName("IX_PushDelivery_Due");
            b.HasOne<InboxNotice>().WithMany().HasForeignKey(d => new { d.TenantId, d.NoticeId }).HasConstraintName("FK_PushDelivery_Notice").OnDelete(DeleteBehavior.Restrict);
            b.Property(d => d.Kind).HasMaxLength(16); b.Property(d => d.State).HasMaxLength(16); b.Property(d => d.LastErrorCode).HasMaxLength(32);
        });
    }

    private static readonly string[] SubscriptionChanges = [nameof(PushSubscription.State), nameof(PushSubscription.ProtectedSubscription), nameof(PushSubscription.Revision),
        nameof(PushSubscription.RevokedAt), nameof(PushSubscription.RevokedBy), nameof(PushSubscription.RevokeReason), nameof(PushSubscription.LastSentAt), nameof(PushSubscription.Label)];
    private static readonly string[] DeliveryChanges = [nameof(PushDelivery.State), nameof(PushDelivery.Attempts), nameof(PushDelivery.NextAttemptAt), nameof(PushDelivery.CompletedAt), nameof(PushDelivery.LastErrorCode)];

    // Called before the audit projection; the CHECK constraints are the second line.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var e in changes)
        {
            if (e.Entity is not (PushSubscription or PushDelivery)) continue;
            if (e.State == EntityState.Deleted) throw new InvalidOperationException("Push devices and deliveries are kept.");
            switch (e.Entity)
            {
                case PushSubscription s:
                    var active = s.State == WebPushPolicy.Active;
                    if (!WebPushPolicy.States.Contains(s.State) || !WebPushPolicy.ValidLabel(s.Label) || s.EndpointHash.Length != 64 ||
                        (active ? s.ProtectedSubscription is not { Length: > 0 } || s.RevokedAt != null || s.RevokeReason != null
                                : s.ProtectedSubscription != null || s.RevokedAt == null || s.RevokedBy is not { Length: > 0 } || !WebPushPolicy.RevokeReasons.Contains(s.RevokeReason)))
                        throw new InvalidOperationException("An active push device holds its protected endpoint; a revoked one never does.");
                    if (e.State == EntityState.Modified && ((string)e.Property(nameof(PushSubscription.State)).OriginalValue! != WebPushPolicy.Active ||
                        e.Properties.Any(p => p.IsModified && !SubscriptionChanges.Contains(p.Metadata.Name)) || active && e.Property(nameof(PushSubscription.ProtectedSubscription)).IsModified))
                        throw new InvalidOperationException("Only an active push device changes, and only to be revoked or to note a sending.");
                    break;
                case PushDelivery d:
                    if (!NoticeDeliveryPolicy.States.Contains(d.State) || !WebPushPolicy.Kinds.Contains(d.Kind) || d.LastErrorCode != null && !NoticeDeliveryPolicy.ErrorCodes.Contains(d.LastErrorCode) ||
                        (d.State == NoticeDeliveryPolicy.Queued ? d.NextAttemptAt == null || d.CompletedAt != null : d.CompletedAt == null))
                        throw new InvalidOperationException("Push delivery shape is invalid.");
                    if (e.State == EntityState.Modified && ((string)e.Property(nameof(PushDelivery.State)).OriginalValue! != NoticeDeliveryPolicy.Queued ||
                        e.Properties.Any(p => p.IsModified && !DeliveryChanges.Contains(p.Metadata.Name)) || d.Attempts < (int)e.Property(nameof(PushDelivery.Attempts)).OriginalValue!))
                        throw new InvalidOperationException("Only a queued push delivery changes.");
                    break;
            }
        }
    }
}
