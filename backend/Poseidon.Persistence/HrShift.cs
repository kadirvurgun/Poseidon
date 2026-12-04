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
    public required string SourceKind { get; set; }
    public required string SourceRef { get; set; }
    public string State { get; set; } = "Recorded";
    public string[] Authors { get; set; } = [];
    public required string RecordedBy { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class HrShiftStorage
{
    private static readonly string[] TemplateContent = ["Name", "WorkCategory", "StartTime", "EndTime", "EndDayOffset", "RequiredCount"];
    private static readonly string[] AttendanceContent = ["ActualFrom", "ActualTo", "SourceKind", "SourceRef"];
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
            HrShiftAssignment => Before(e) != "Superseded" && Only(e, Lifecycle),
            HrShiftTemplate => Before(e) switch { "Draft" => Only(e, Lifecycle, Decisions, ["Authors"], TemplateContent), "Active" => Only(e, Lifecycle), _ => false },
            HrShiftRoster => Before(e) switch { "Draft" => Only(e, Lifecycle, Decisions, ["Authors"]), "InReview" => Only(e, Lifecycle, Decisions), "Published" => Only(e, Lifecycle), _ => false },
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
                    "\"EndDayOffset\" BETWEEN 0 AND 7 AND (\"EndDayOffset\" > 0 OR \"EndTime\" > \"StartTime\") AND \"RequiredCount\" BETWEEN 1 AND 500");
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
                t.HasCheckConstraint("CK_HrShiftRoster_Publication", Decision("PublishedBy", "PublishedAt", "Published", "Superseded"));
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.LegalEntityId });
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            // The department belongs to the roster's company by key, not only by application check.
            b.HasOne<HrDepartment>().WithMany().HasForeignKey(x => new { x.TenantId, x.DepartmentId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.SeriesId, x.RevisionNo }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.SeriesId }, "IX_HrShiftRoster_Published").IsUnique().HasFilter("\"State\" = 'Published'");
            b.HasIndex(x => new { x.TenantId, x.SeriesId }, "IX_HrShiftRoster_Open").IsUnique().HasFilter("\"State\" IN ('Draft','InReview')");
            b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.PeriodFrom });
            b.Property(x => x.ZoneId).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16);
            foreach (var actor in new[] { "CreatedBy", "SubmittedBy", "PublishedBy" }) b.Property(actor).HasMaxLength(200);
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
            b.ToTable("ShiftAssignments", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrShiftAssignment", $"\"EndAt\" > \"StartAt\" AND \"State\" IN ({In(HrShiftPolicy.AssignmentStates)})"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.EmploymentId });
            // A published shift always has people, so this key also keeps the shift itself from being removed.
            b.HasOne<HrShift>().WithMany().HasForeignKey(x => new { x.TenantId, x.ShiftId, x.RosterId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.RosterId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrShiftRoster>().WithMany().HasForeignKey(x => new { x.TenantId, x.RosterId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.ShiftId, x.PersonId }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.StartAt });
            b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrShiftAttendance>(b => {
            b.ToTable("ShiftAttendances", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrShiftAttendance", $"\"State\" IN ({In(HrShiftAttendancePolicy.States)}) AND (\"ActualTo\" IS NULL OR \"ActualTo\" > \"ActualFrom\") AND (\"State\" <> 'Verified' OR \"ActualTo\" IS NOT NULL)");
                t.HasCheckConstraint("CK_HrShiftAttendance_Verification", Decision("VerifiedBy", "VerifiedAt", "Verified"));
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<HrShiftAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssignmentId, x.EmploymentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.EmploymentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.OriginId }).IsUnique().HasFilter("\"State\" <> 'Annulled'");
            b.Property(x => x.SourceKind).HasMaxLength(32); b.Property(x => x.SourceRef).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.RecordedBy).HasMaxLength(200); b.Property(x => x.VerifiedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
