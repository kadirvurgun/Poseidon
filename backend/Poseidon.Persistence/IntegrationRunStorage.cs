using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 63.02 §3 and §9: one approved connector version in use for one vessel, with the approved mapping version it uses. Both revisions stay pinned;
// a newer version needs a new activation by a person.
public sealed class IntegrationActivation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public Guid ConnectorId { get; set; }
    public long ConnectorRevision { get; set; }
    public int ConnectorVersionNo { get; set; }
    // Inbound only.
    public Guid? MappingId { get; set; }
    public long? MappingRevision { get; set; }
    public int? MappingVersionNo { get; set; }
    public Guid VesselId { get; set; }
    // Import template of an inbound connector, or the exported domain of an outbound one.
    public string Category { get; set; } = "";
    public string State { get; set; } = IntegrationRuntime.Active;
    public int? IntervalSeconds { get; set; }
    public DateTimeOffset? NextRunAt { get; set; }
    public Guid ActivatedBy { get; set; }
    public DateTimeOffset ActivatedAt { get; set; }
    public string Reason { get; set; } = "";
    // Last pause, resumption or end.
    public Guid? ChangedBy { get; set; }
    public string? ChangeReason { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
// One exchange. StagedJson is the mapped table (people data sealed) until a person decided; the raw answer is never stored.
public sealed class IntegrationRun : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public Guid ActivationId { get; set; }
    public Guid VesselId { get; set; }
    public string Trigger { get; set; } = "MANUAL";
    public bool DryRun { get; set; }
    public string State { get; set; } = IntegrationRuntime.Queued;
    public string? ErrorCode { get; set; }
    public int? HttpStatus { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public string? SourceHash { get; set; }
    public int TotalRows { get; set; }
    public int MappedRows { get; set; }
    public string ResultsJson { get; set; } = "[]";
    public string? StagedJson { get; set; }
    public Guid? ImportBatchId { get; set; }
    // The same number for every attempt and replay of one export, so the receiver can recognise it.
    public Guid RemoteKey { get; set; }
    public Guid? ReplayOfId { get; set; }
    // Null: the schedule.
    public Guid? StartedBy { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public long Revision { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class IntegrationRunEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RunId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "";
    public string? Code { get; set; }
    public string? Reason { get; set; }
    // Null: the runtime itself.
    public Guid? ActorId { get; set; }
    public DateTimeOffset At { get; set; }
}

public static class IntegrationRunStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<IntegrationActivation>(b =>
        {
            b.ToTable("Activations", "integration", t => t.HasCheckConstraint("CK_IntegrationActivation_State",
                "\"State\" IN (" + In(IntegrationRuntime.ActivationStates) + ") AND \"Category\" IN (" + In(IntegrationPolicy.TargetSchemas) + ") AND \"ConnectorRevision\">0 AND length(\"Reason\")>=10 AND (\"State\"='ENDED')=(\"EndedAt\" IS NOT NULL) AND " +
                "(\"MappingId\" IS NULL)=(\"MappingRevision\" IS NULL) AND (\"MappingId\" IS NULL)=(\"MappingVersionNo\" IS NULL) AND (\"NextRunAt\" IS NULL OR \"IntervalSeconds\" IS NOT NULL) AND (\"IntervalSeconds\" IS NULL OR \"IntervalSeconds\" BETWEEN 60 AND 86400)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.ConnectorId, x.VesselId, x.Category }).IsUnique().HasFilter("\"State\" <> 'ENDED'");
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasPrincipalKey(v => new { v.TenantId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<IntegrationDefinitionRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.ConnectorId, x.ConnectorRevision }).HasConstraintName("FK_IntegrationActivation_Connector").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<IntegrationDefinitionRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.MappingId, x.MappingRevision }).HasConstraintName("FK_IntegrationActivation_Mapping").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Category).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ChangeReason).HasMaxLength(1000);
        });
        model.Entity<IntegrationRun>(b =>
        {
            b.ToTable("Runs", "integration", t => t.HasCheckConstraint("CK_IntegrationRun_State",
                "\"Revision\">0 AND \"State\" IN (" + In(IntegrationRuntime.RunStates) + ") AND \"Trigger\" IN (" + In(IntegrationRuntime.Triggers) + ") AND (\"ErrorCode\" IS NULL OR \"ErrorCode\" IN (" + In(IntegrationRuntime.ErrorCodes) + ")) AND " +
                "(\"State\" IN (" + In(IntegrationRuntime.OpenStates) + "))=(\"EndedAt\" IS NULL) AND \"Attempts\" BETWEEN 0 AND " + IntegrationRuntime.MaxAttempts + " AND \"TotalRows\">=\"MappedRows\" AND \"MappedRows\">=0 AND (\"State\"='ACCEPTED')=(\"ImportBatchId\" IS NOT NULL) AND " +
                "(\"State\"='RUNNING')=(\"LeaseUntil\" IS NOT NULL) AND (\"State\" NOT IN ('STAGED','PREPARED') OR \"StagedJson\" IS NOT NULL) AND (\"State\" NOT IN ('ACCEPTED','REJECTED','CANCELLED','CLOSED','CHECKED','UNCHANGED') OR \"StagedJson\" IS NULL) AND " +
                "(\"ReviewedBy\" IS NULL)=(\"ReviewedAt\" IS NULL) AND (\"State\" NOT IN ('ACCEPTED','REJECTED','RELEASED','DELIVERED') OR \"ReviewedBy\" IS NOT NULL) AND (\"ReviewedBy\" IS NULL OR \"StartedBy\" IS NULL OR \"ReviewedBy\"<>\"StartedBy\")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.ActivationId }).IsUnique().HasFilter("\"EndedAt\" IS NULL").HasDatabaseName("IX_IntegrationRun_OneOpen"); b.HasIndex(x => new { x.TenantId, x.ActivationId, x.CreatedAt });
            b.HasIndex(x => new { x.TenantId, x.ReplayOfId }).IsUnique();
            b.HasOne<IntegrationActivation>().WithMany().HasForeignKey(x => new { x.TenantId, x.ActivationId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<IntegrationRun>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReplayOfId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ImportBatch>().WithMany().HasForeignKey(x => new { x.TenantId, x.ImportBatchId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Trigger).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ErrorCode).HasMaxLength(40); b.Property(x => x.SourceHash).HasMaxLength(64); b.Property(x => x.ResultsJson).HasColumnType("text"); b.Property(x => x.StagedJson).HasColumnType("text");
        });
        model.Entity<IntegrationRunEvent>(b =>
        {
            b.ToTable("RunEvents", "integration", t => t.HasCheckConstraint("CK_IntegrationRunEvent_State", "\"Revision\">0 AND \"State\" IN (" + In(IntegrationRuntime.RunStates) + ")"));
            b.HasKey(x => new { x.TenantId, x.RunId, x.Revision });
            b.HasOne<IntegrationRun>().WithMany().HasForeignKey(x => new { x.TenantId, x.RunId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Reason).HasMaxLength(1000);
        });
    }

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        static bool Changed(EntityEntry e, params string[] allowed) => e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue));
        static T Was<T>(EntityEntry e, string name) => (T)e.Property(name).OriginalValue!;
        static T Is<T>(EntityEntry e, string name) => (T)e.Property(name).CurrentValue!;
        if (changes.Any(e => e.Entity is IntegrationRunEvent && e.State != EntityState.Added)) throw new InvalidOperationException("Integration run events are immutable.");
        foreach (var e in changes.Where(e => e.Entity is IntegrationActivation && e.State is EntityState.Deleted or EntityState.Modified))
            if (e.State == EntityState.Deleted || Was<string>(e, "State") == IntegrationRuntime.Ended || Changed(e, "State", "NextRunAt", "ChangedBy", "ChangeReason", "EndedAt", "SavedAt", "Version")) throw new InvalidOperationException("An integration activation keeps its pinned versions and ends once.");
        foreach (var e in changes.Where(e => e.Entity is IntegrationRun && e.State is EntityState.Deleted or EntityState.Modified))
        {
            if (e.State == EntityState.Deleted || Was<DateTimeOffset?>(e, "EndedAt") != null || Is<long>(e, "Revision") != Was<long>(e, "Revision") + 1 ||
                Changed(e, "State", "ErrorCode", "HttpStatus", "Attempts", "LastAttemptAt", "NextAttemptAt", "LeaseUntil", "SourceHash", "TotalRows", "MappedRows", "ResultsJson", "StagedJson", "ImportBatchId", "ReviewedBy", "ReviewedAt", "Revision", "EndedAt", "SavedAt", "Version"))
                throw new InvalidOperationException("An integration run keeps its origin and does not change after its end.");
            // What a person looks at cannot be exchanged; it can only be removed.
            if (Was<string?>(e, "StagedJson") is { } staged && Is<string?>(e, "StagedJson") is { } now && staged != now) throw new InvalidOperationException("The staged result of an integration run cannot be replaced.");
        }
    }
}
