using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SCREENS-HR-SHIFT / 52.01 Rev6 (paragraph:459-529, 547-582). HR owns the shift plan and the reported attendance. Nothing here is
// a crew work/rest record, and no row changes crew duty, assignments, accounts or vessel readiness. No pay or break value exists.

// One version of a company's shift template in local clock time. An approved version is never edited; a change is a new version.
public sealed class HrShiftTemplate : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public int RevisionNo { get; set; } = 1;
    public Guid LegalEntityId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string WorkCategory { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int EndDayOffset { get; set; }
    public int RequiredCount { get; set; }
    // Planned break in minutes. Null: nobody stated one.
    public int? BreakMinutes { get; set; }
    public string State { get; set; } = "Draft";
    // Everyone who created or changed this version or an earlier one; none of them may approve it.
    public string[] Authors { get; set; } = [];
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// One version of the shift plan of a company unit for a period of local calendar days. A published version is never edited.
public sealed class HrShiftRoster : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public int RevisionNo { get; set; } = 1;
    public Guid LegalEntityId { get; set; }
    // Null: the company without a department.
    public Guid? DepartmentId { get; set; }
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public required string ZoneId { get; set; }
    public string State { get; set; } = "Draft";
    public string[] Authors { get; set; } = [];
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? PublishedBy { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    // The company's working-time setting this version was checked with. Null: there was none, so nothing was checked.
    public Guid? WorkTimeRuleId { get; set; }
    // Closing of the attendance of a published version: asked by one person, done by another one.
    public string ClosingState { get; set; } = "Open";
    public string? CloseRequestedBy { get; set; }
    public DateTimeOffset? CloseRequestedAt { get; set; }
    public string? ClosedBy { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// One planned shift of one roster version with its exact instants. Immutable: a changed time is a removed and a new shift.
public sealed class HrShift : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RosterId { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid TemplateId { get; set; }
    public DateOnly WorkDate { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public int RequiredCount { get; set; }
    public uint Version { get; set; }
}

public sealed class HrShiftAssignment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RosterId { get; set; }
    public Guid ShiftId { get; set; }
    // The first version of this assignment; an unchanged copy in a later roster version keeps it, and so does its attendance.
    public Guid OriginId { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    // Confirmed exists only in the published version; only a Proposed row of a draft can be taken out.
    public string State { get; set; } = "Proposed";
    // The own answer of the person through the linked account. Silence is not an acceptance.
    public string? Acknowledgement { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public uint Version { get; set; }
}

// Reported attendance of one published assignment. An open end means that the end is not known; the plan never fills it.
public sealed class HrShiftAttendance : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid AssignmentId { get; set; }
    public Guid OriginId { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public DateTimeOffset ActualFrom { get; set; }
    public DateTimeOffset? ActualTo { get; set; }
    // Reported break in minutes. Null: unknown, and then the worked time is unknown too.
    public int? BreakMinutes { get; set; }
    // The verified record this one corrects; it stays valid until this one is verified.
    public Guid? PreviousId { get; set; }
    public required string SourceKind { get; set; }
    public required string SourceRef { get; set; }
    public string State { get; set; } = "Recorded";
    public string[] Authors { get; set; } = [];
    public required string RecordedBy { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    // The person's own statement through the linked account. A disputed record is not verified.
    public string? Statement { get; set; }
    public DateTimeOffset? StatementAt { get; set; }
    public string? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class HrShiftStorage
{
    private static readonly string[] TemplateContent = ["Name", "WorkCategory", "StartTime", "EndTime", "EndDayOffset", "RequiredCount", "BreakMinutes"];
    private static readonly string[] AttendanceContent = ["ActualFrom", "ActualTo", "BreakMinutes", "SourceKind", "SourceRef", "Statement", "StatementAt"];
    private static readonly string[] Closing = ["ClosingState", "CloseRequestedBy", "CloseRequestedAt", "ClosedBy", "ClosedAt"], Acknowledgement = ["Acknowledgement", "AcknowledgedAt"];
    private static readonly string[] Lifecycle = ["State", "Revision", "Version"];
    private static readonly string[] Decisions = ["ApprovedBy", "ApprovedAt", "SubmittedBy", "SubmittedAt", "PublishedBy", "PublishedAt", "VerifiedBy", "VerifiedAt"];

    // Content and authors change only while a version is open, ownership never, a closed version not at all. Only an unpublished line can be deleted.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        static string Before(EntityEntry e) => (string)e.Property("State").OriginalValue!;
        static bool Only(EntityEntry e, params string[][] allowed) => e.Properties.All(p => !p.IsModified || allowed.Any(x => x.Contains(p.Metadata.Name)));
        if (changes.Any(e => e.State == EntityState.Deleted && (e.Entity is HrShiftTemplate or HrShiftRoster or HrShiftAttendance || e.Entity is HrShiftAssignment && Before(e) != "Proposed")))
            throw new InvalidOperationException("Shift templates, rosters, published assignments and attendance are retained.");
        if (changes.Any(e => e.State == EntityState.Modified && !(e.Entity switch {
            HrShift => false,
            HrShiftAssignment => Before(e) is "Proposed" or "Confirmed" && Only(e, Lifecycle, Acknowledgement),
            HrShiftTemplate => Before(e) switch { "Draft" => Only(e, Lifecycle, Decisions, ["Authors"], TemplateContent), "Active" => Only(e, Lifecycle), _ => false },
            HrShiftRoster => Before(e) switch { "Draft" => Only(e, Lifecycle, Decisions, ["Authors"]), "InReview" => Only(e, Lifecycle, Decisions, ["WorkTimeRuleId"]), "Published" => Only(e, Lifecycle, Closing), _ => false },
            HrShiftAttendance => Before(e) switch { "Recorded" or "Returned" => Only(e, Lifecycle, Decisions, ["Authors"], AttendanceContent), "Verified" => Only(e, Lifecycle), _ => false },
            _ => true })))
            throw new InvalidOperationException("Approved shift plans and verified attendance are immutable; append a new version.");
    }

    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(x => $"'{x}'"));
    // The independent person is set together with the time and is never an author of any version.
    private static string Decision(string actor, string at, params string[] requiredIn) =>
        $"(\"{actor}\" IS NULL) = (\"{at}\" IS NULL) AND (\"{actor}\" IS NULL OR NOT (\"{actor}\" = ANY (\"Authors\"))) AND (\"State\" NOT IN ({In(requiredIn)}) OR \"{actor}\" IS NOT NULL) AND cardinality(\"Authors\") > 0";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<HrShiftTemplate>(b => {
            b.ToTable("ShiftTemplates", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrShiftTemplate", $"\"State\" IN ({In(HrShiftPolicy.TemplateStates)}) AND \"WorkCategory\" IN ({In(HrShiftPolicy.WorkCategories)}) AND \"RevisionNo\" > 0 AND " +
                    "\"EndDayOffset\" BETWEEN 0 AND 7 AND (\"EndDayOffset\" > 0 OR \"EndTime\" > \"StartTime\") AND \"RequiredCount\" BETWEEN 1 AND 500 AND (\"BreakMinutes\" IS NULL OR \"BreakMinutes\" BETWEEN 0 AND 1440)");
                t.HasCheckConstraint("CK_HrShiftTemplate_Approval", Decision("ApprovedBy", "ApprovedAt", "Active", "Superseded", "Retired"));
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.LegalEntityId });
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.Code }).IsUnique().HasFilter("\"RevisionNo\" = 1 AND \"State\" <> 'Cancelled'");
            b.HasIndex(x => new { x.TenantId, x.SeriesId, x.RevisionNo }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.SeriesId, x.State }).IsUnique().HasFilter("\"State\" IN ('Draft','Active')");
            b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.WorkCategory).HasMaxLength(16);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.ApprovedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrShiftRoster>(b => {
            b.ToTable("ShiftRosters", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrShiftRoster", $"\"State\" IN ({In(HrShiftPolicy.RosterStates)}) AND \"RevisionNo\" > 0 AND \"PeriodTo\" >= \"PeriodFrom\" AND \"PeriodTo\" - \"PeriodFrom\" < {HrShiftPolicy.MaxDays} AND " +
                    "(\"SubmittedBy\" IS NULL) = (\"SubmittedAt\" IS NULL) AND (\"State\" NOT IN ('InReview','Published','Superseded') OR \"SubmittedBy\" IS NOT NULL)");
                t.HasCheckConstraint("CK_HrShiftRoster_Closing", $"\"ClosingState\" IN ({In(HrShiftClosingPolicy.States)}) AND (\"ClosingState\" = 'Open' OR \"State\" = 'Published') AND (\"ClosingState\" = 'Open') = (\"CloseRequestedBy\" IS NULL) AND " +
                    "(\"CloseRequestedBy\" IS NULL) = (\"CloseRequestedAt\" IS NULL) AND (\"ClosingState\" = 'Closed') = (\"ClosedBy\" IS NOT NULL) AND (\"ClosedBy\" IS NULL) = (\"ClosedAt\" IS NULL) AND (\"ClosedBy\" IS NULL OR \"ClosedBy\" <> \"CloseRequestedBy\")");
                t.HasCheckConstraint("CK_HrShiftRoster_Publication", Decision("PublishedBy", "PublishedAt", "Published", "Superseded"));
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.LegalEntityId });
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            // The department belongs to the roster's company by key, not only by application check.
            b.HasOne<HrDepartment>().WithMany().HasForeignKey(x => new { x.TenantId, x.DepartmentId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrRuleSet>().WithMany().HasForeignKey(x => new { x.TenantId, x.WorkTimeRuleId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.SeriesId, x.RevisionNo }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.SeriesId }, "IX_HrShiftRoster_Published").IsUnique().HasFilter("\"State\" = 'Published'");
            b.HasIndex(x => new { x.TenantId, x.SeriesId }, "IX_HrShiftRoster_Open").IsUnique().HasFilter("\"State\" IN ('Draft','InReview')");
            b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.PeriodFrom });
            b.Property(x => x.ZoneId).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.ClosingState).HasMaxLength(16).HasDefaultValue("Open");
            foreach (var actor in new[] { "CreatedBy", "SubmittedBy", "PublishedBy", "CloseRequestedBy", "ClosedBy" }) b.Property(actor).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrShift>(b => {
            b.ToTable("Shifts", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrShift", "\"EndAt\" > \"StartAt\" AND \"RequiredCount\" BETWEEN 1 AND 500"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.RosterId });
            b.HasOne<HrShiftRoster>().WithMany().HasForeignKey(x => new { x.TenantId, x.RosterId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrShiftTemplate>().WithMany().HasForeignKey(x => new { x.TenantId, x.TemplateId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.RosterId, x.TemplateId, x.WorkDate }).IsUnique();
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrShiftAssignment>(b => {
            b.ToTable("ShiftAssignments", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrShiftAssignment", $"\"EndAt\" > \"StartAt\" AND \"State\" IN ({In(HrShiftPolicy.AssignmentStates)}) AND (\"Acknowledgement\" IS NULL) = (\"AcknowledgedAt\" IS NULL) AND (\"Acknowledgement\" IS NULL OR \"Acknowledgement\" IN ({In(HrShiftCasePolicy.Choices)}))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.EmploymentId });
            // A published shift always has people, so this key also keeps the shift itself from being removed.
            b.HasOne<HrShift>().WithMany().HasForeignKey(x => new { x.TenantId, x.ShiftId, x.RosterId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.RosterId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrShiftRoster>().WithMany().HasForeignKey(x => new { x.TenantId, x.RosterId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.ShiftId, x.PersonId }).IsUnique().HasFilter("\"State\" <> 'Swapped'");
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.StartAt });
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Acknowledgement).HasMaxLength(16);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrShiftAttendance>(b => {
            b.ToTable("ShiftAttendances", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrShiftAttendance", $"\"State\" IN ({In(HrShiftAttendancePolicy.States)}) AND (\"ActualTo\" IS NULL OR \"ActualTo\" > \"ActualFrom\") AND (\"State\" NOT IN ('Verified','Superseded') OR \"ActualTo\" IS NOT NULL) AND (\"BreakMinutes\" IS NULL OR \"BreakMinutes\" BETWEEN 0 AND 1440) AND " +
                    $"(\"Statement\" IS NULL) = (\"StatementAt\" IS NULL) AND (\"Statement\" IS NULL OR \"Statement\" IN ({In(HrShiftCasePolicy.Statements)})) AND (\"State\" <> 'Verified' OR \"Statement\" IS DISTINCT FROM 'Disputed')");
                t.HasCheckConstraint("CK_HrShiftAttendance_Verification", Decision("VerifiedBy", "VerifiedAt", "Verified", "Superseded"));
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<HrShiftAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssignmentId, x.EmploymentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.EmploymentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            // A correction waits next to the verified record and never replaces it before it is verified itself.
            b.HasIndex(x => new { x.TenantId, x.OriginId }, "IX_HrShiftAttendance_Verified").IsUnique().HasFilter("\"State\" = 'Verified'");
            b.HasIndex(x => new { x.TenantId, x.OriginId }, "IX_HrShiftAttendance_Open").IsUnique().HasFilter("\"State\" IN ('Recorded','Returned')");
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.OriginId });
            b.HasOne<HrShiftAttendance>().WithMany().HasForeignKey(x => new { x.TenantId, x.PreviousId, x.OriginId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.OriginId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.SourceKind).HasMaxLength(32); b.Property(x => x.SourceRef).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Statement).HasMaxLength(16);
            b.Property(x => x.RecordedBy).HasMaxLength(200); b.Property(x => x.VerifiedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
