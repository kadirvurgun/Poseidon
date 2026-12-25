using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-03: one revision of a company reminder rule. RuleKey is the rule, Id is this revision. The text changes only while it is a draft;
// an approved revision stays as it was used, because the raised reminders name it.
public sealed class DueNoticeRule : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RuleKey { get; set; }
    public long Revision { get; set; } = 1;
    public string State { get; set; } = CompanyRulePolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // Everybody who saved a version of this rule (sorted GUID JSON); none of them approves it.
    public string AuthorsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? ApprovalReason { get; set; }
    public Guid? EndedBy { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
    public uint Version { get; set; }
}

// One point in time a record reached under one rule: written once (OccurrenceKey), whatever instance or restart evaluates it. It names the
// record by kind and id only; no title, number or person is stored.
public sealed class DueNoticeEmission : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RuleId { get; set; }
    public Guid RuleKey { get; set; }
    public string Source { get; set; } = "";
    public Guid RecordId { get; set; }
    public string? Detail { get; set; }
    public Guid? VesselId { get; set; }
    public DateOnly? DueDate { get; set; }
    public string Step { get; set; } = "";
    public string Level { get; set; } = DueNoticePolicy.Primary;
    // The role this reminder is for. The escalation clock belongs to the first role, so another first role has its own.
    public string Role { get; set; } = "";
    public string OccurrenceKey { get; set; } = "";
    // NO_RECIPIENT: nobody with the role may read the record. Raised once such a person exists.
    public string State { get; set; } = DueNoticePolicy.Raised;
    public int RecipientCount { get; set; }
    public bool Mandatory { get; set; }
    public string Route { get; set; } = "";
    public DateTimeOffset RaisedAt { get; set; }
    // REST-BACKEND-20261224: Level RULE only - the company notification escalation rule that fired (RAISED) or whose target is unavailable
    // (NO_RECIPIENT). No FK: a rule may be deleted, and the reminder keeps its id as history.
    public Guid? EscalationRuleId { get; set; }
    public uint Version { get; set; }
}

// Outbox row of one reminder for one person through one channel, written in the same audited transaction as the emission. An address travels
// only in ProtectedPayload (Data Protection, bound to tenant and row) and is erased when the row ends.
public sealed class NoticeDelivery : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmissionId { get; set; }
    public Guid RecipientId { get; set; }
    public string Channel { get; set; } = DueNoticePolicy.InApp;
    // The in-app notice of an IN_APP row has the same key.
    public string DeliveryKey { get; set; } = "";
    public string State { get; set; } = NoticeDeliveryPolicy.Queued;
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LastErrorCode { get; set; }
    public string? ProtectedPayload { get; set; }
    public uint Version { get; set; }
}

// What a person switched off, per channel and source. No row: nothing is switched off.
public sealed class NoticeChannelPreference : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public string[] MutedInApp { get; set; } = [];
    public string[] MutedEmail { get; set; } = [];
    // NP-07: reminder sources and INBOX (WebPushPolicy.MuteCodes) the person switched off for web push.
    public string[] MutedPush { get; set; } = [];
    public long Revision { get; set; } = 1;
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}

internal static class DueNoticeStorage
{
    internal const int PayloadMaxLength = 4096;
    private const string Empty = "'00000000-0000-0000-0000-000000000000'::uuid";
    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(v => $"'{v}'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<DueNoticeRule>(b =>
        {
            b.ToTable("DueNoticeRules", "engagement", t => t.HasCheckConstraint("CK_DueNoticeRule_State",
                "\"Revision\">0 AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND " +
                "(\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND " +
                $"(\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>{Empty})"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.RuleKey, r.Revision }).IsUnique().HasDatabaseName("UX_DueNoticeRule_Revision");
            // One open draft and one approved revision per rule.
            b.HasIndex(r => new { r.TenantId, r.RuleKey, r.State }).IsUnique().HasFilter("\"State\" IN ('DRAFT','APPROVED')").HasDatabaseName("UX_DueNoticeRule_Open");
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64); b.Property(r => r.AuthorsJson).HasColumnType("text");
            b.Property(r => r.Provenance).HasMaxLength(32); b.Property(r => r.ApprovalReason).HasMaxLength(1000); b.Property(r => r.EndReason).HasMaxLength(1000);
        });
        model.Entity<DueNoticeEmission>(b =>
        {
            b.ToTable("DueNoticeEmissions", "engagement", t => t.HasCheckConstraint("CK_DueNoticeEmission_Shape",
                $"\"Source\" IN ({In(DueNoticePolicy.Sources)}) AND \"Level\" IN ({In(DueNoticePolicy.AllLevels)}) AND (\"Level\"='{DueNoticePolicy.RuleEscalation}')=(\"EscalationRuleId\" IS NOT NULL) AND \"State\" IN ({In(DueNoticePolicy.EmissionStates)}) AND " +
                $"(\"Detail\" IS NULL OR \"Detail\" IN ({In(DueNoticePolicy.Details)})) AND (\"State\"='RAISED')=(\"RecipientCount\">0) AND \"Route\" LIKE '/app/%' AND " +
                $"(\"Step\"='REVIEW')=(\"DueDate\" IS NULL) AND \"RecordId\"<>{Empty}"));
            b.HasKey(e => new { e.TenantId, e.Id }); b.Property(e => e.Version).IsRowVersion();
            b.HasIndex(e => new { e.TenantId, e.OccurrenceKey }).IsUnique().HasDatabaseName("UX_DueNoticeEmission_Occurrence");
            b.HasIndex(e => new { e.TenantId, e.RecordId }).HasDatabaseName("IX_DueNoticeEmission_Record"); b.Property(e => e.Role).HasMaxLength(40);
            b.HasIndex(e => new { e.TenantId, e.RaisedAt }).HasDatabaseName("IX_DueNoticeEmission_Raised");
            b.HasOne<DueNoticeRule>().WithMany().HasForeignKey(e => new { e.TenantId, e.RuleId }).HasConstraintName("FK_DueNoticeEmission_Rule").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(e => new { e.TenantId, e.VesselId }).HasConstraintName("FK_DueNoticeEmission_Vessel").OnDelete(DeleteBehavior.Restrict);
            b.Property(e => e.Source).HasMaxLength(32); b.Property(e => e.Detail).HasMaxLength(32); b.Property(e => e.Step).HasMaxLength(16); b.Property(e => e.Level).HasMaxLength(16);
            b.Property(e => e.OccurrenceKey).HasMaxLength(DueNoticePolicy.MaxKey); b.Property(e => e.State).HasMaxLength(16); b.Property(e => e.Route).HasMaxLength(WorkflowNoticePolicy.MaxRoute);
        });
        model.Entity<NoticeDelivery>(b =>
        {
            b.ToTable("NoticeDeliveries", "engagement", t => t.HasCheckConstraint("CK_NoticeDelivery_Closed",
                $"\"Channel\" IN ({In(DueNoticePolicy.Channels)}) AND \"State\" IN ({In(NoticeDeliveryPolicy.States)}) AND \"Attempts\">=0 AND \"Attempts\"<={InvitationDeliveryPolicy.MaxAttempts} AND \"RecipientId\"<>{Empty} AND " +
                $"(\"LastErrorCode\" IS NULL OR \"LastErrorCode\" IN ({In(NoticeDeliveryPolicy.ErrorCodes)})) AND " +
                // A queued row carries its payload and a due time; a finished row never keeps the payload.
                "((\"State\"='QUEUED' AND \"ProtectedPayload\" IS NOT NULL AND \"NextAttemptAt\" IS NOT NULL AND \"CompletedAt\" IS NULL) OR " +
                "(\"State\"<>'QUEUED' AND \"ProtectedPayload\" IS NULL AND \"CompletedAt\" IS NOT NULL AND \"LeaseUntil\" IS NULL))"));
            b.HasKey(d => new { d.TenantId, d.Id }); b.Property(d => d.Version).IsRowVersion();
            // Several rules may tell a person the same thing, each with its own row. Only one of them can be sent, or be on its way, so that a row that
            // reached nobody never stands for one that did.
            b.HasIndex(d => new { d.TenantId, d.DeliveryKey }).HasDatabaseName("IX_NoticeDelivery_Key");
            b.HasIndex(d => new { d.TenantId, d.DeliveryKey }, "UX_NoticeDelivery_Told").IsUnique().HasFilter("\"State\" = 'SENT' OR \"LeaseUntil\" IS NOT NULL").HasDatabaseName("UX_NoticeDelivery_Told");
            b.HasIndex(d => new { d.TenantId, d.EmissionId, d.RecipientId, d.Channel }).IsUnique().HasDatabaseName("UX_NoticeDelivery_Person");
            b.HasIndex(d => new { d.TenantId, d.CreatedAt }).HasDatabaseName("IX_NoticeDelivery_Created");
            b.HasIndex(d => d.NextAttemptAt).HasFilter("\"State\" = 'QUEUED'").HasDatabaseName("IX_NoticeDelivery_Due");
            b.HasOne<DueNoticeEmission>().WithMany().HasForeignKey(d => new { d.TenantId, d.EmissionId }).HasConstraintName("FK_NoticeDelivery_Emission").OnDelete(DeleteBehavior.Restrict);
            b.Property(d => d.Channel).HasMaxLength(16); b.Property(d => d.DeliveryKey).HasMaxLength(DueNoticePolicy.MaxKey); b.Property(d => d.State).HasMaxLength(16);
            b.Property(d => d.LastErrorCode).HasMaxLength(32); b.Property(d => d.ProtectedPayload).HasMaxLength(PayloadMaxLength);
        });
        model.Entity<NoticeChannelPreference>(b =>
        {
            b.ToTable("NoticeChannelPreferences", "engagement", t => t.HasCheckConstraint("CK_NoticeChannelPreference_Closed",
                $"\"Revision\">0 AND \"ActorId\"<>{Empty} AND \"MutedInApp\" <@ ARRAY[{In(DueNoticePolicy.Sources)}]::text[] AND \"MutedEmail\" <@ ARRAY[{In(DueNoticePolicy.Sources)}]::text[] AND \"MutedPush\" <@ ARRAY[{In(WebPushPolicy.MuteCodes)}]::text[]"));
            b.HasKey(p => new { p.TenantId, p.ActorId }); b.Property(p => p.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(p => p.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static string[] RuleChanges(string before, string after) => (before, after) switch
    {
        ("DRAFT", "DRAFT") => ["ContentJson", "Hash", "AuthorsJson", "ActorId", "SavedAt", "Provenance"],
        ("DRAFT", "APPROVED") => ["State", "ApprovedBy", "ApprovedAt", "ApprovalReason"],
        ("DRAFT", "WITHDRAWN") or ("APPROVED", "SUPERSEDED" or "WITHDRAWN") => ["State", "EndedBy", "EndedAt", "EndReason"],
        _ => []
    };
    private static readonly string[] DeliveryChanges = [nameof(NoticeDelivery.State), nameof(NoticeDelivery.Attempts), nameof(NoticeDelivery.NextAttemptAt), nameof(NoticeDelivery.LeaseUntil),
        nameof(NoticeDelivery.CompletedAt), nameof(NoticeDelivery.LastErrorCode), nameof(NoticeDelivery.ProtectedPayload)];

    // Called before the audit projection; the CHECK constraints are the second line.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var e in changes)
        {
            if (e.Entity is not (DueNoticeRule or DueNoticeEmission or NoticeDelivery or NoticeChannelPreference)) continue;
            if (e.State == EntityState.Deleted) throw new InvalidOperationException("Reminder rules, reminders and deliveries are kept.");
            switch (e.Entity)
            {
                case DueNoticeRule when e.State == EntityState.Modified:
                    if (Others(e, RuleChanges((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!)))
                        throw new InvalidOperationException("Approved reminder rules are immutable; add a new revision.");
                    break;
                case DueNoticeEmission x:
                    var rule = x.Level == DueNoticePolicy.RuleEscalation;
                    if (!DueNoticePolicy.IsStep(x.Step) || !DueNoticePolicy.AllLevels.Contains(x.Level) || rule != (x.EscalationRuleId is { } r && r != Guid.Empty) ||
                        !(rule ? NotificationEscalationRulePolicy.TargetKinds : DueNoticePolicy.Roles).Contains(x.Role, StringComparer.Ordinal) ||
                        !WorkflowNoticePolicy.SafeRoute(x.Route) || (x.State == DueNoticePolicy.Raised) != (x.RecipientCount > 0)) throw new InvalidOperationException("Reminder shape is invalid.");
                    if (e.State == EntityState.Modified && e.Property(nameof(DueNoticeEmission.Level)).IsModified) throw new InvalidOperationException("A raised reminder is immutable.");
                    // The only change: somebody who may read the record exists now, and is told the point the record has reached by then. A company-rule
                    // escalation whose target is unavailable may also name the next due rule while it still reaches nobody (REST-BACKEND-20261224).
                    if (e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue! != DueNoticePolicy.NoRecipient ||
                        (rule ? Others(e, ["State", "RecipientCount", "Step", nameof(DueNoticeEmission.EscalationRuleId), nameof(DueNoticeEmission.Role)])
                              : x.State != DueNoticePolicy.Raised || Others(e, ["State", "RecipientCount", "Step"]))))
                        throw new InvalidOperationException("A raised reminder is immutable.");
                    break;
                case NoticeDelivery d:
                    var queued = d.State == NoticeDeliveryPolicy.Queued;
                    if (!NoticeDeliveryPolicy.States.Contains(d.State) || d.LastErrorCode != null && !NoticeDeliveryPolicy.ErrorCodes.Contains(d.LastErrorCode) ||
                        (queued ? d.ProtectedPayload is not { Length: > 0 } || d.NextAttemptAt == null || d.CompletedAt != null : d.ProtectedPayload != null || d.CompletedAt == null || d.LeaseUntil != null))
                        throw new InvalidOperationException("A queued delivery holds its protected payload; a finished delivery never does.");
                    if (e.State == EntityState.Added && d.Attempts != 0) throw new InvalidOperationException("A delivery starts without attempts.");
                    if (e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue! != NoticeDeliveryPolicy.Queued || Others(e, DeliveryChanges) ||
                        d.Attempts < (int)e.Property(nameof(NoticeDelivery.Attempts)).OriginalValue! || queued && e.Property(nameof(NoticeDelivery.ProtectedPayload)).IsModified))
                        throw new InvalidOperationException("Only a queued delivery changes; its reminder, person and payload are immutable.");
                    break;
                case NoticeChannelPreference p:
                    if (!DueNoticePolicy.ValidMutes(p.MutedInApp) || !DueNoticePolicy.ValidMutes(p.MutedEmail) || !WebPushPolicy.ValidMutes(p.MutedPush)) throw new InvalidOperationException("Notice preference shape is invalid.");
                    break;
            }
        }
        static bool Others(EntityEntry e, string[] allowed) => e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name));
    }
}
