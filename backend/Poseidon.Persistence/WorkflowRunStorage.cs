using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 54.03 §9: a working calendar or the approver mapping of one record type. Same life cycle as a definition: mutable head (xmin, one revision
// per command), append-only revisions and one independent decision per submission. A run pins one approved revision.
public sealed class WorkflowSetting : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = WorkflowSettingPolicy.Calendar;
    // Empty for the calendar.
    public string SubjectType { get; set; } = "";
    public int VersionNo { get; set; } = 1;
    public long Revision { get; set; } = 1;
    public string State { get; set; } = "DRAFT";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public string AuthorsJson { get; set; } = "[]";
    public Guid? SubmittedBy { get; set; }
    public long? ApprovedRevision { get; set; }
    public int? ApprovedVersionNo { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}
public sealed class WorkflowSettingRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid SettingId { get; set; }
    public long Revision { get; set; }
    public int VersionNo { get; set; }
    public string State { get; set; } = "DRAFT";
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
public sealed class WorkflowSettingDecision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid SettingId { get; set; }
    public long Revision { get; set; }
    public string Decision { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public string Reason { get; set; } = "";
    public string AuthorsJson { get; set; } = "[]";
    public Guid SubmittedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}
// The approved version that new runs of one record type use. One open publication per company and type; ending it stops new runs only.
public sealed class WorkflowPublication : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public string SubjectType { get; set; } = "";
    public Guid DefinitionId { get; set; }
    public long DefinitionRevision { get; set; }
    public int VersionNo { get; set; }
    public Guid PublishedBy { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public string Reason { get; set; } = "";
    public Guid? EndedBy { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public uint Version { get; set; }
}
// 54.03 §7: one run for one submission of one real record. Every version it depends on is pinned at the start and never changes.
public sealed class WorkflowInstance : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public Guid PublicationId { get; set; }
    public Guid DefinitionId { get; set; }
    public long DefinitionRevision { get; set; }
    public int VersionNo { get; set; }
    public Guid CalendarId { get; set; }
    public long CalendarRevision { get; set; }
    public Guid ApproversId { get; set; }
    public long ApproversRevision { get; set; }
    public string SubjectType { get; set; } = "";
    public Guid SubjectId { get; set; }
    public Guid? VesselId { get; set; }
    // The record's own number, if its module shows one. People records have none or only a contract code.
    public string? Reference { get; set; }
    // The submission of the record this run belongs to, in the words of its module.
    public string Cycle { get; set; } = "";
    public string FactsJson { get; set; } = "{}";
    public string AuthorsJson { get; set; } = "[]";
    // Where the run stood after the last command or check.
    public string TraceJson { get; set; } = "[]";
    public string State { get; set; } = WorkflowRuntime.Running;
    public string? BlockCode { get; set; }
    public long Revision { get; set; } = 1;
    public Guid StartedBy { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class WorkflowTask : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid InstanceId { get; set; }
    public string NodeId { get; set; } = "";
    // The module's own step, or null for an additional decision of the workflow.
    public string? Step { get; set; }
    public Guid AssigneeId { get; set; }
    // The task this one took over. The times stay the same.
    public Guid? ReplacesId { get; set; }
    public string State { get; set; } = WorkflowRuntime.Open;
    public DateTimeOffset OpenedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? RemindAt { get; set; }
    public DateTimeOffset? EscalateAt { get; set; }
    public Guid? EscalationId { get; set; }
    public string? Outcome { get; set; }
    public string? Reason { get; set; }
    // The person who decided. For a module step this is the person the module recorded.
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    // UAT-WF-02 (54.03 paragraph 311): true when DecidedBy is the approved deputy of AssigneeId, who stays the owner of the task.
    public bool DecidedAsDeputy { get; set; }
    public uint Version { get; set; }
}
public sealed class WorkflowInstanceEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid InstanceId { get; set; }
    public long Revision { get; set; }
    public int Ordinal { get; set; }
    public string Kind { get; set; } = "";
    public string? NodeId { get; set; }
    public string? Code { get; set; }
    public string? Reason { get; set; }
    // The person the event is about. Null: none.
    public Guid? PersonId { get; set; }
    // Null: the periodic check of the server.
    public Guid? ActorId { get; set; }
    public DateTimeOffset At { get; set; }
}

public static class WorkflowRunStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    private const string NotAuthor = "NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<WorkflowSetting>(b =>
        {
            b.ToTable("Settings", "workflow", t => t.HasCheckConstraint("CK_WorkflowSetting_State",
                "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(IntegrationPolicy.States) + ") AND (\"Kind\"='CALENDAR' AND \"SubjectType\"='' OR \"Kind\"='APPROVERS' AND \"SubjectType\" IN (" + In(WorkflowCatalog.DefinableCodes) + ")) AND " +
                "\"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedRevision\" IS NULL)=(\"ApprovedVersionNo\" IS NULL) AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL) AND " +
                "(\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"ApprovedVersionNo\"=\"VersionNo\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND " + NotAuthor + ") AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.CompanyId, x.Kind, x.SubjectType }).IsUnique().HasFilter("\"State\" <> 'RETIRED'");
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.SubjectType).HasMaxLength(40); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ContentJson).HasColumnType("text");
            b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.Provenance).HasMaxLength(32);
        });
        model.Entity<WorkflowSettingRevision>(b =>
        {
            b.ToTable("SettingRevisions", "workflow", t => t.HasCheckConstraint("CK_WorkflowSettingRevision_State",
                "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(IntegrationPolicy.States) + ") AND \"ReasonCode\" IN (" + In(IntegrationPolicy.ReasonCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.SettingId, x.Revision });
            b.HasOne<WorkflowSetting>().WithMany().HasForeignKey(x => new { x.TenantId, x.SettingId }).HasConstraintName("FK_WorkflowSettingRevision_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64);
        });
        model.Entity<WorkflowSettingDecision>(b =>
        {
            b.ToTable("SettingDecisions", "workflow", t => t.HasCheckConstraint("CK_WorkflowSettingDecision_Independent",
                "\"Decision\" IN (" + In(IntegrationPolicy.Decisions) + ") AND length(\"Reason\")>=10 AND \"ActorId\"<>\"SubmittedBy\" AND " + NotAuthor));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.SettingId, x.Revision }).IsUnique();
            b.HasOne<WorkflowSettingRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.SettingId, x.Revision }).HasConstraintName("FK_WorkflowSettingDecision_Submission").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.ContentHash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<WorkflowPublication>(b =>
        {
            b.ToTable("Publications", "workflow", t => t.HasCheckConstraint("CK_WorkflowPublication_State",
                "\"DefinitionRevision\">0 AND \"VersionNo\">0 AND length(\"Reason\")>=10 AND (\"EndedAt\" IS NULL)=(\"EndedBy\" IS NULL) AND \"SubjectType\" IN (" + In(WorkflowCatalog.DefinableCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.CompanyId, x.SubjectType }).IsUnique().HasFilter("\"EndedAt\" IS NULL");
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WorkflowDefinitionRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId, x.DefinitionRevision }).HasConstraintName("FK_WorkflowPublication_Definition").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.SubjectType).HasMaxLength(40); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<WorkflowInstance>(b =>
        {
            b.ToTable("Instances", "workflow", t => t.HasCheckConstraint("CK_WorkflowInstance_State",
                "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(WorkflowRuntime.States) + ") AND (\"State\"='BLOCKED')=(\"BlockCode\" IS NOT NULL) AND (\"BlockCode\" IS NULL OR \"BlockCode\" IN (" + In(WorkflowRuntime.BlockCodes) + ")) AND " +
                "(\"State\" IN ('RUNNING','BLOCKED'))=(\"EndedAt\" IS NULL) AND \"SubjectType\" IN (" + In(WorkflowCatalog.DefinableCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.SubjectType, x.SubjectId }).IsUnique().HasFilter("\"EndedAt\" IS NULL"); b.HasIndex(x => new { x.TenantId, x.State, x.SavedAt });
            b.HasOne<WorkflowPublication>().WithMany().HasForeignKey(x => new { x.TenantId, x.PublicationId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WorkflowDefinitionRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId, x.DefinitionRevision }).HasConstraintName("FK_WorkflowInstance_Definition").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WorkflowSettingRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.CalendarId, x.CalendarRevision }).HasConstraintName("FK_WorkflowInstance_Calendar").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WorkflowSettingRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.ApproversId, x.ApproversRevision }).HasConstraintName("FK_WorkflowInstance_Approvers").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasPrincipalKey(v => new { v.TenantId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.SubjectType).HasMaxLength(40); b.Property(x => x.Cycle).HasMaxLength(64); b.Property(x => x.Reference).HasMaxLength(200); b.Property(x => x.FactsJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.TraceJson).HasColumnType("text");
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.BlockCode).HasMaxLength(32);
        });
        model.Entity<WorkflowTask>(b =>
        {
            // An additional decision is given by the person it was assigned to, or by that person's approved deputy (flagged). A module step is decided in its module.
            b.ToTable("Tasks", "workflow", t => t.HasCheckConstraint("CK_WorkflowTask_State",
                "\"State\" IN (" + In(WorkflowRuntime.TaskStates) + ") AND (\"State\"='DONE')=(\"Outcome\" IS NOT NULL) AND (\"Outcome\" IS NULL)=(\"DecidedBy\" IS NULL) AND (\"Outcome\" IS NULL)=(\"DecidedAt\" IS NULL) AND " +
                "(\"Outcome\" IS NULL OR \"Outcome\" IN (" + In(WorkflowRuntime.Votes) + ")) AND (\"Step\" IS NOT NULL OR \"DecidedBy\" IS NULL OR \"DecidedBy\"=\"AssigneeId\" AND NOT \"DecidedAsDeputy\" OR \"DecidedBy\"<>\"AssigneeId\" AND \"DecidedAsDeputy\") AND (NOT \"DecidedAsDeputy\" OR \"Step\" IS NULL AND \"DecidedBy\" IS NOT NULL) AND (\"EscalateAt\" IS NULL)=(\"EscalationId\" IS NULL) AND \"DueAt\">\"OpenedAt\""));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<WorkflowInstance>().WithMany().HasForeignKey(x => new { x.TenantId, x.InstanceId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.InstanceId, x.NodeId, x.AssigneeId }).IsUnique().HasFilter("\"State\" = 'OPEN'");
            b.HasIndex(x => new { x.TenantId, x.InstanceId, x.DecidedBy }).IsUnique().HasFilter("\"State\" = 'DONE' AND \"Step\" IS NULL").HasDatabaseName("IX_WorkflowTask_OneVote"); b.HasIndex(x => new { x.TenantId, x.AssigneeId, x.State });
            b.Property(x => x.NodeId).HasMaxLength(40); b.Property(x => x.Step).HasMaxLength(40); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Outcome).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<WorkflowInstanceEvent>(b =>
        {
            b.ToTable("InstanceEvents", "workflow", t => t.HasCheckConstraint("CK_WorkflowInstanceEvent_Kind", "\"Revision\">0 AND \"Ordinal\">=0 AND \"Kind\" IN (" + In(WorkflowRuntime.EventKinds) + ")"));
            b.HasKey(x => new { x.TenantId, x.InstanceId, x.Revision, x.Ordinal });
            b.HasOne<WorkflowInstance>().WithMany().HasForeignKey(x => new { x.TenantId, x.InstanceId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(24); b.Property(x => x.NodeId).HasMaxLength(40); b.Property(x => x.Code).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(1000);
        });
    }

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        static bool Changed(EntityEntry e, params string[] allowed) => e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue));
        static T Was<T>(EntityEntry e, string name) => (T)e.Property(name).OriginalValue!;
        static T Is<T>(EntityEntry e, string name) => (T)e.Property(name).CurrentValue!;
        static string[] Ids(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];
        if (changes.Any(e => e.Entity is WorkflowSettingRevision or WorkflowSettingDecision or WorkflowInstanceEvent && e.State != EntityState.Added)) throw new InvalidOperationException("Workflow setting revisions, decisions and run events are immutable.");
        foreach (var e in changes.Where(e => e.Entity is WorkflowSetting && e.State is EntityState.Deleted or EntityState.Modified))
        {
            if (e.State == EntityState.Deleted || Is<long>(e, "Revision") != Was<long>(e, "Revision") + 1 || Changed(e, "VersionNo", "Revision", "State", "ContentJson", "Hash", "AuthorsJson", "SubmittedBy", "ApprovedRevision", "ApprovedVersionNo", "ActorId", "SavedAt", "Provenance", "Version"))
                throw new InvalidOperationException("Workflow setting identity is immutable; append one revision.");
            if (Ids(Was<string>(e, "AuthorsJson")).Except(Ids(Is<string>(e, "AuthorsJson"))).Any()) throw new InvalidOperationException("An author of a workflow setting cannot be removed.");
            if (Was<string>(e, "ContentJson") != Is<string>(e, "ContentJson") && Was<string>(e, "State") is not ("DRAFT" or "RETURNED")) throw new InvalidOperationException("The content of a workflow setting changes only while its draft is open.");
        }
        foreach (var e in changes.Where(e => e.Entity is WorkflowPublication && e.State is EntityState.Deleted or EntityState.Modified))
            if (e.State == EntityState.Deleted || Was<DateTimeOffset?>(e, "EndedAt") != null || Changed(e, "EndedBy", "EndedAt", "Version")) throw new InvalidOperationException("A workflow publication can only be ended once.");
        foreach (var e in changes.Where(e => e.Entity is WorkflowInstance && e.State is EntityState.Deleted or EntityState.Modified))
            if (e.State == EntityState.Deleted || Was<DateTimeOffset?>(e, "EndedAt") != null || Is<long>(e, "Revision") != Was<long>(e, "Revision") + 1 || Changed(e, "TraceJson", "State", "BlockCode", "Revision", "EndedAt", "SavedAt", "Version"))
                throw new InvalidOperationException("A workflow run keeps its pinned versions and does not change after its end.");
        foreach (var e in changes.Where(e => e.Entity is WorkflowTask && e.State is EntityState.Deleted or EntityState.Modified))
            if (e.State == EntityState.Deleted || Was<string>(e, "State") != WorkflowRuntime.Open || Changed(e, "State", "Outcome", "Reason", "DecidedBy", "DecidedAt", "DecidedAsDeputy", "Version")) throw new InvalidOperationException("A workflow task keeps its person and times and is decided once.");
    }
}
