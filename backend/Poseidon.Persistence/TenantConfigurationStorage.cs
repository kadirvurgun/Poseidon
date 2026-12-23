using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// One revision of a tenant code list (LOOKUP_LIST) or of the added fields of one record type (FIELD_SET). Same lifecycle as a company
// rule: the content changes only while DRAFT; a published revision is kept as it was used and ends when a newer one takes effect.
public sealed class TenantDefinition : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = "";
    public string Code { get; set; } = "";
    public long Revision { get; set; } = 1;
    public string State { get; set; } = TenantDefinitionPolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public string AuthorsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? ApprovalReason { get; set; }
    // SYSADMIN-02: true when the tenant's system administrator approved its own work (SystemAdministratorSelfApproval); set only with the approval.
    public bool SelfApproved { get; set; }
    public DateTimeOffset? EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveTo { get; set; }
    public Guid? EndedBy { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
    public uint Version { get; set; }
}

// The added-field values of one host record (one row per record). Values are text keyed by field key.
public sealed class DynamicFieldValueSet : ITenantEntity
{
    public Guid TenantId { get; set; }
    public string RecordType { get; set; } = "";
    public Guid RecordId { get; set; }
    public Guid VesselId { get; set; }
    public string ValuesJson { get; set; } = "{}";
    public long FieldSetRevision { get; set; }
    public long Revision { get; set; } = 1;
    public Guid SavedBy { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}

// Which field (and which list code) a record uses: the index behind "a used code or field is never removed, only made inactive".
public sealed class DynamicFieldUse : ITenantEntity
{
    public Guid TenantId { get; set; }
    public string RecordType { get; set; } = "";
    public Guid RecordId { get; set; }
    public string FieldKey { get; set; } = "";
    public Guid VesselId { get; set; }
    public string? ListCode { get; set; }
    public string? ItemCode { get; set; }
}

public sealed class ReportDefinition : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string SourceReportId { get; set; } = "";
    public string DesignJson { get; set; } = "{}";
    public string SharedRolesJson { get; set; } = "[]";
    public Guid OwnerId { get; set; }
    public string State { get; set; } = ReportDesignPolicy.Active;
    public long Revision { get; set; } = 1;
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class ReportSchedule : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid DefinitionId { get; set; }
    public Guid OwnerId { get; set; }
    public string Cadence { get; set; } = ReportDesignPolicy.Weekly;
    public int MinuteOfDay { get; set; }
    public int? Weekday { get; set; }
    public int? MonthDay { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset NextRunAt { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }
    // NP-10: an e-mail to the owner's own verified address after each scheduled run (no other address can be named).
    public bool EmailDelivery { get; set; }
    // NP-10 (55.01 paragraph:1178): why the server paused the schedule (ReportDesignPolicy.PauseReasons) and when; a paused schedule is not active.
    public string? PausedReason { get; set; }
    public DateTimeOffset? PausedAt { get; set; }
    // Failed occurrences in a row (an error, or a refused run that was not the owner's) and the earliest next attempt after an error.
    public int ConsecutiveFailures { get; set; }
    public DateTimeOffset? RetryAt { get; set; }
    public long Revision { get; set; } = 1;
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}

// A stored copy of one evaluation for the person who requested it (manual) or owns the schedule. Only that person reads it.
public sealed class ReportRun : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid DefinitionId { get; set; }
    public Guid? ScheduleId { get; set; }
    public Guid RequestedBy { get; set; }
    public string Trigger { get; set; } = ReportDesignPolicy.Manual;
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset ProducedAt { get; set; }
    public string State { get; set; } = ReportDesignPolicy.Ready;
    public string? FailureCode { get; set; }
    public string ResultJson { get; set; } = "{}";
    public int RowCount { get; set; }
}

// NP-10: the e-mail delivery of one scheduled run to its owner. The address is never stored: it is read from the owner's verified sign-in e-mail
// when the message is sent. Attempts and the closed outcome are the delivery state the ready-reports box shows.
public sealed class ReportRunDelivery : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public Guid OwnerId { get; set; }
    public string State { get; set; } = ReportDesignPolicy.DeliveryPending;
    public string? FailureCode { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class TenantBranding : ITenantEntity
{
    public Guid TenantId { get; set; }
    public string DisplayName { get; set; } = "";
    public string ShortName { get; set; } = "";
    public string Palette { get; set; } = "harbor";
    public string Mode { get; set; } = "system";
    public long Revision { get; set; } = 1;
    public Guid SavedBy { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    // UXF-04: an optional PNG/JPEG logo checked by TenantLogoPolicy (type read from the bytes, size limits); all four are set or none.
    public byte[]? Logo { get; set; }
    public string? LogoType { get; set; }
    public int? LogoWidth { get; set; }
    public int? LogoHeight { get; set; }
    public uint Version { get; set; }
}

internal static class TenantConfigurationStorage
{
    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(v => "'" + v + "'"));
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<TenantDefinition>(b =>
        {
            b.ToTable("TenantDefinitions", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_TenantDefinition_State",
                $"\"Revision\">0 AND \"Kind\" IN ({In(TenantDefinitionPolicy.Kinds)}) AND \"State\" IN ({In(TenantDefinitionPolicy.States)}) AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"EffectiveFrom\" IS NULL) AND " +
                "(\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND " +
                "(\"State\" NOT IN ('PUBLISHED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND " +
                "(\"EffectiveTo\" IS NULL OR \"EffectiveTo\">=\"EffectiveFrom\") AND " +
                "(\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND " +
                "(NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.Kind, r.Code, r.Revision }).IsUnique();
            // One open draft and one published revision per list or record type.
            b.HasIndex(r => new { r.TenantId, r.Kind, r.Code, r.State }).IsUnique().HasFilter("\"State\" IN ('DRAFT','PUBLISHED')");
            b.Property(r => r.Kind).HasMaxLength(16); b.Property(r => r.Code).HasMaxLength(40); b.Property(r => r.State).HasMaxLength(16);
            b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64); b.Property(r => r.AuthorsJson).HasColumnType("text");
            b.Property(r => r.Provenance).HasMaxLength(32); b.Property(r => r.ApprovalReason).HasMaxLength(1000); b.Property(r => r.EndReason).HasMaxLength(1000);
        });
        model.Entity<DynamicFieldValueSet>(b =>
        {
            b.ToTable("DynamicFieldValues", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_DynamicFieldValues_Revision",
                $"\"Revision\">0 AND \"FieldSetRevision\">0 AND \"RecordType\" IN ({In(TenantDefinitionPolicy.RecordTypes)})"));
            b.HasKey(r => new { r.TenantId, r.RecordType, r.RecordId }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.RecordType).HasMaxLength(40); b.Property(r => r.ValuesJson).HasColumnType("text");
        });
        model.Entity<DynamicFieldUse>(b =>
        {
            b.ToTable("DynamicFieldUses", ParameterStorage.Schema);
            b.HasKey(r => new { r.TenantId, r.RecordType, r.RecordId, r.FieldKey });
            b.HasIndex(r => new { r.TenantId, r.ListCode, r.ItemCode });
            b.HasIndex(r => new { r.TenantId, r.RecordType, r.FieldKey });
            b.HasOne<DynamicFieldValueSet>().WithMany().HasForeignKey(r => new { r.TenantId, r.RecordType, r.RecordId }).OnDelete(DeleteBehavior.Cascade);
            b.Property(r => r.RecordType).HasMaxLength(40); b.Property(r => r.FieldKey).HasMaxLength(40); b.Property(r => r.ListCode).HasMaxLength(40); b.Property(r => r.ItemCode).HasMaxLength(40);
        });
        model.Entity<ReportDefinition>(b =>
        {
            b.ToTable("ReportDefinitions", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_ReportDefinition_State",
                $"\"Revision\">0 AND \"State\" IN ({In(ReportDesignPolicy.States)}) AND char_length(\"Name\") BETWEEN 1 AND {ReportDesignPolicy.MaxNameLength}"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.OwnerId, r.State });
            b.Property(r => r.Name).HasMaxLength(ReportDesignPolicy.MaxNameLength); b.Property(r => r.SourceReportId).HasMaxLength(16);
            b.Property(r => r.DesignJson).HasColumnType("text"); b.Property(r => r.SharedRolesJson).HasColumnType("text"); b.Property(r => r.State).HasMaxLength(16);
        });
        model.Entity<ReportSchedule>(b =>
        {
            b.ToTable("ReportSchedules", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_ReportSchedule_Shape",
                $"\"Revision\">0 AND \"Cadence\" IN ({In(ReportDesignPolicy.Cadences)}) AND \"MinuteOfDay\" BETWEEN 0 AND 1439 AND " +
                "(\"Cadence\"='WEEKLY')=(\"Weekday\" IS NOT NULL) AND (\"Weekday\" IS NULL OR \"Weekday\" BETWEEN 1 AND 7) AND " +
                "(\"Cadence\"='MONTHLY')=(\"MonthDay\" IS NOT NULL) AND (\"MonthDay\" IS NULL OR \"MonthDay\" BETWEEN 1 AND 28) AND " +
                $"\"ConsecutiveFailures\">=0 AND (\"PausedReason\" IS NULL)=(\"PausedAt\" IS NULL) AND (\"PausedReason\" IS NULL OR (NOT \"Active\" AND \"PausedReason\" IN ({In(ReportDesignPolicy.PauseReasons)})))"));
            b.Property(r => r.PausedReason).HasMaxLength(32);
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<ReportDefinition>().WithMany().HasForeignKey(r => new { r.TenantId, r.DefinitionId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.OwnerId, r.Active, r.NextRunAt });
            b.Property(r => r.Cadence).HasMaxLength(16);
        });
        model.Entity<ReportRun>(b =>
        {
            b.ToTable("ReportRuns", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_ReportRun_State",
                $"\"Trigger\" IN ({In(ReportDesignPolicy.Triggers)}) AND \"State\" IN ({In(ReportDesignPolicy.RunStates)}) AND (\"State\"='REFUSED')=(\"FailureCode\" IS NOT NULL) AND " +
                "(\"Trigger\"='SCHEDULED')=(\"ScheduleId\" IS NOT NULL) AND (\"Trigger\"='SCHEDULED')=(\"DueAt\" IS NOT NULL) AND \"RowCount\">=0"));
            b.HasKey(r => new { r.TenantId, r.Id });
            b.HasOne<ReportDefinition>().WithMany().HasForeignKey(r => new { r.TenantId, r.DefinitionId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.RequestedBy, r.ProducedAt });
            // A schedule occurrence produces at most one run.
            b.HasIndex(r => new { r.TenantId, r.ScheduleId, r.DueAt }).IsUnique().HasFilter("\"ScheduleId\" IS NOT NULL");
            b.Property(r => r.Trigger).HasMaxLength(16); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.FailureCode).HasMaxLength(64); b.Property(r => r.ResultJson).HasColumnType("text");
        });
        model.Entity<ReportRunDelivery>(b =>
        {
            b.ToTable("ReportRunDeliveries", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_ReportRunDelivery_State",
                $"\"Revision\">0 AND \"State\" IN ({In(ReportDesignPolicy.DeliveryStates)}) AND \"Attempts\" BETWEEN 0 AND {ReportDesignPolicy.MaxDeliveryAttempts} AND " +
                "(\"State\"='PENDING')=(\"CompletedAt\" IS NULL) AND (\"State\"='PENDING')=(\"NextAttemptAt\" IS NOT NULL) AND (\"State\"<>'FAILED' OR \"FailureCode\" IS NOT NULL)"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<ReportRun>().WithMany().HasForeignKey(r => new { r.TenantId, r.RunId }).OnDelete(DeleteBehavior.Restrict);
            // One delivery per run.
            b.HasIndex(r => new { r.TenantId, r.RunId }).IsUnique();
            b.HasIndex(r => new { r.TenantId, r.State, r.NextAttemptAt });
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.FailureCode).HasMaxLength(64);
        });
        model.Entity<TenantBranding>(b =>
        {
            b.ToTable("TenantBrandings", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_TenantBranding_Values",
                $"\"Revision\">0 AND \"Palette\" IN ({In(TenantBrandingPolicy.Palettes)}) AND \"Mode\" IN ({In(TenantBrandingPolicy.Modes)}) AND char_length(\"ShortName\") BETWEEN 1 AND 4 AND char_length(\"DisplayName\") BETWEEN 1 AND 80"));
            b.HasKey(r => r.TenantId); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.DisplayName).HasMaxLength(80); b.Property(r => r.ShortName).HasMaxLength(4); b.Property(r => r.Palette).HasMaxLength(16); b.Property(r => r.Mode).HasMaxLength(16);
            b.Property(r => r.LogoType).HasMaxLength(16);
            b.ToTable(t => t.HasCheckConstraint("CK_TenantBranding_Logo",
                $"(\"Logo\" IS NULL)=(\"LogoType\" IS NULL) AND (\"Logo\" IS NULL)=(\"LogoWidth\" IS NULL) AND (\"Logo\" IS NULL)=(\"LogoHeight\" IS NULL) AND " +
                $"(\"Logo\" IS NULL OR octet_length(\"Logo\") BETWEEN 1 AND {TenantLogoPolicy.MaxBytes} AND \"LogoType\" IN ({In(TenantLogoPolicy.Types)}) AND " +
                $"\"LogoWidth\" BETWEEN {TenantLogoPolicy.MinPixels} AND {TenantLogoPolicy.MaxWidth} AND \"LogoHeight\" BETWEEN {TenantLogoPolicy.MinPixels} AND {TenantLogoPolicy.MaxHeight})"));
        });
    }

    private static string[] Allowed(string before, string after) => (before, after) switch
    {
        ("DRAFT", "DRAFT") => ["ContentJson", "Hash", "AuthorsJson", "ActorId", "SavedAt", "Provenance"],
        ("DRAFT", "PUBLISHED") => ["State", "ApprovedBy", "ApprovedAt", "ApprovalReason", "EffectiveFrom", "SelfApproved"],
        ("DRAFT", "WITHDRAWN") => ["State", "EndedBy", "EndedAt", "EndReason"],
        ("PUBLISHED", "SUPERSEDED") => ["State", "EndedBy", "EndedAt", "EndReason", "EffectiveTo"],
        _ => []
    };
    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var e in changes.Where(e => e.Entity is TenantDefinition && e.State != EntityState.Added))
        {
            var allowed = Allowed((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!);
            if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name)))
                throw new InvalidOperationException("Published tenant definitions are immutable; add a new revision.");
        }
        foreach (var e in changes.Where(e => e.Entity is DynamicFieldValueSet or ReportDefinition or ReportSchedule && e.State == EntityState.Deleted))
            throw new InvalidOperationException("Values, report definitions and schedules are never deleted; archive or deactivate them.");
        foreach (var e in changes.Where(e => e.Entity is ReportRun && e.State == EntityState.Modified))
            throw new InvalidOperationException("A produced report run is immutable.");
        foreach (var e in changes.Where(e => e.Entity is DynamicFieldValueSet or ReportDefinition or ReportSchedule or TenantBranding or ReportRunDelivery && e.State == EntityState.Modified))
            if ((long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1)
                throw new InvalidOperationException("Every change appends exactly one revision.");
    }
}
