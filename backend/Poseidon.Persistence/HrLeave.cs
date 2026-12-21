using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SCREENS-HR-LEAVE / 52.01 Rev6 HR09. Planned leave and actual absence are separate records; neither changes crew duty,
// assignments, accounts or vessel readiness. No diagnosis, medical text, document content or monetary value is stored.

// A company's own leave type. It carries no entitlement amount. Immutable except its state.
public sealed class HrLeaveType : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid LegalEntityId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    // UXF-08: optional English wording of the name, fixed at creation like the name; null = not recorded.
    public string? NameEn { get; set; }
    public required string BalanceMode { get; set; }
    public string State { get; set; } = "Draft";
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Planned leave. DeclaredMinutes is working time stated by a person because no approved work calendar exists.
public sealed class HrLeaveRequest : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public DateTimeOffset FromAt { get; set; }
    public DateTimeOffset ToAt { get; set; }
    public required string ZoneId { get; set; }
    public int? DeclaredMinutes { get; set; }
    // paragraph:389: whether the person knows about a request HR opened for them.
    public bool PersonInformed { get; set; }
    public string State { get; set; } = "Draft";
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    // Last person who saved the draft. Authors keeps everybody who ever did; none of them decides.
    public required string PreparedBy { get; set; }
    public required string[] Authors { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? CancelRequestedBy { get; set; }
    public string? CancelDecidedBy { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Attributed opening or adjustment of one employment's balance for one leave type; it counts only when a second person approves it.
public sealed class HrLeaveBalanceEntry : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid LeaveTypeId { get; set; }
    public required string Kind { get; set; }
    public int Minutes { get; set; }
    public DateTimeOffset AsOf { get; set; }
    public required string SourceKind { get; set; }
    public required string SourceRef { get; set; }
    // Only for Kind "Accrual": the pinned setting version, the covered days and the two parts of Minutes.
    public Guid? RuleSetId { get; set; }
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }
    public int? CreditedMinutes { get; set; }
    public int? LapsedMinutes { get; set; }
    public string State { get; set; } = "Proposed";
    public required string ProposedBy { get; set; }
    public DateTimeOffset ProposedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Actual absence fact. An open end means the return is not known yet; a return counts only after a second person verifies it.
public sealed class HrAbsence : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid? LeaveRequestId { get; set; }
    public DateTimeOffset ActualFrom { get; set; }
    public DateTimeOffset? ActualTo { get; set; }
    public required string ZoneId { get; set; }
    public required string ReasonCategory { get; set; }
    public required string SourceKind { get; set; }
    public required string SourceRef { get; set; }
    public string State { get; set; } = "Recorded";
    public required string RecordedBy { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset? ReturnAt { get; set; }
    public string? ReturnRecordedBy { get; set; }
    public string? ReturnVerifiedBy { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class HrLeaveStorage
{
    // Values fixed at creation. A draft request may still change its period; everything else is a new record.
    internal static readonly string[] TypeFixed = ["LegalEntityId", "Code", "Name", "NameEn", "BalanceMode", "CreatedBy", "CreatedAt"];
    internal static readonly string[] RequestFixed = ["EmploymentId", "PersonId", "LegalEntityId", "LeaveTypeId", "CreatedBy", "CreatedAt"];
    internal static readonly string[] RequestPlan = ["FromAt", "ToAt", "ZoneId", "DeclaredMinutes", "PersonInformed", "PreparedBy", "Authors"];
    internal static readonly string[] BalanceFixed = ["EmploymentId", "PersonId", "LegalEntityId", "LeaveTypeId", "Kind", "Minutes", "AsOf", "SourceKind", "SourceRef", "ProposedBy", "ProposedAt",
        "RuleSetId", "PeriodFrom", "PeriodTo", "CreditedMinutes", "LapsedMinutes"];
    internal static readonly string[] AbsenceFixed = ["EmploymentId", "PersonId", "LegalEntityId", "LeaveRequestId", "ActualFrom", "ZoneId", "ReasonCategory", "SourceKind", "SourceRef", "RecordedBy", "RecordedAt"];

    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(x => $"'{x}'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<HrLeaveType>(b => {
            b.ToTable("LeaveTypes", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrLeaveType",
                $"\"State\" IN ({In(HrLeavePolicy.TypeStates)}) AND \"BalanceMode\" IN ({In(HrLeavePolicy.BalanceModes)}) AND (\"State\" NOT IN ('Active','Retired') OR (\"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\"))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.LegalEntityId });
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.Code }).IsUnique().HasFilter("\"State\" <> 'Cancelled'");
            b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.NameEn).HasMaxLength(200); b.Property(x => x.BalanceMode).HasMaxLength(16);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.ApprovedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrLeaveRequest>(b => {
            b.ToTable("LeaveRequests", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrLeaveRequest_Period", "\"ToAt\" > \"FromAt\" AND (\"DeclaredMinutes\" IS NULL OR \"DeclaredMinutes\" > 0)");
                t.HasCheckConstraint("CK_HrLeaveRequest_Authors", HrStorage.Authored);
                t.HasCheckConstraint("CK_HrLeaveRequest_State", $"\"State\" IN ({In(HrLeavePolicy.RequestStates)}) AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL)) AND " +
                    "(\"State\" NOT IN ('Approved','CancelRequested','Rejected') OR \"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND " +
                    "(\"DecidedBy\" IS NULL OR (\"DecidedBy\" <> ALL (\"Authors\") AND \"SubmittedBy\" IS NOT NULL AND \"DecidedBy\" <> \"SubmittedBy\")) AND " +
                    "(\"State\" <> 'CancelRequested' OR \"CancelRequestedBy\" IS NOT NULL) AND (\"CancelDecidedBy\" IS NULL OR (\"State\" = 'Cancelled' AND \"CancelRequestedBy\" IS NOT NULL AND \"CancelDecidedBy\" <> \"CancelRequestedBy\")) AND " +
                    "(\"State\" <> 'Cancelled' OR \"DecidedBy\" IS NULL OR \"CancelDecidedBy\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.EmploymentId });
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            // The leave type belongs to the employing company by key, not only by application check.
            b.HasOne<HrLeaveType>().WithMany().HasForeignKey(x => new { x.TenantId, x.LeaveTypeId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.EmploymentId, x.FromAt });
            b.HasIndex(x => new { x.TenantId, x.State, x.FromAt });
            b.Property(x => x.ZoneId).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16);
            foreach (var actor in new[] { "CreatedBy", "PreparedBy", "SubmittedBy", "DecidedBy", "CancelRequestedBy", "CancelDecidedBy" }) b.Property(actor).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrLeaveBalanceEntry>(b => {
            b.ToTable("LeaveBalanceEntries", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrLeaveBalanceEntry",
                $"\"Kind\" IN ({In(HrLeaveBalancePolicy.Kinds)}) AND ((\"Kind\" = 'Opening' AND \"Minutes\" >= 0) OR (\"Kind\" = 'Adjustment' AND \"Minutes\" <> 0) OR \"Kind\" = 'Accrual') AND num_nonnulls(\"RuleSetId\", \"PeriodFrom\", \"PeriodTo\", \"CreditedMinutes\", \"LapsedMinutes\") = CASE WHEN \"Kind\" = 'Accrual' THEN 5 ELSE 0 END AND " +
                "(\"Kind\" <> 'Accrual' OR (\"PeriodTo\" >= \"PeriodFrom\" AND \"CreditedMinutes\" >= 0 AND \"LapsedMinutes\" >= 0 AND \"Minutes\" = \"CreditedMinutes\" - \"LapsedMinutes\")) AND " +
                $"\"State\" IN ({In(HrLeaveBalancePolicy.States)}) AND " +
                "((\"State\" = 'Proposed') = (\"DecidedBy\" IS NULL)) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\" <> \"ProposedBy\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrLeaveType>().WithMany().HasForeignKey(x => new { x.TenantId, x.LeaveTypeId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.EmploymentId, x.LeaveTypeId }).IsUnique().HasFilter("\"Kind\" = 'Opening' AND \"State\" = 'Approved'");
            // One open or approved calculation per first day; a rejected one can be calculated again.
            b.HasIndex(x => new { x.TenantId, x.EmploymentId, x.LeaveTypeId, x.PeriodFrom }).IsUnique().HasFilter("\"Kind\" = 'Accrual' AND \"State\" <> 'Rejected'");
            b.HasOne<HrRuleSet>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleSetId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.SourceKind).HasMaxLength(32); b.Property(x => x.SourceRef).HasMaxLength(64);
            b.Property(x => x.ProposedBy).HasMaxLength(200); b.Property(x => x.DecidedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrAbsence>(b => {
            b.ToTable("Absences", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrAbsence_Period", "(\"ActualTo\" IS NULL OR \"ActualTo\" > \"ActualFrom\") AND (\"ReturnAt\" IS NULL OR \"ReturnAt\" > \"ActualFrom\")");
                t.HasCheckConstraint("CK_HrAbsence_State", $"\"State\" IN ({In(HrAbsencePolicy.States)}) AND \"ReasonCategory\" IN ({In(HrAbsencePolicy.Categories)}) AND ((\"ReasonCategory\" = 'ApprovedLeave') = (\"LeaveRequestId\" IS NOT NULL)) AND " +
                    "(\"State\" NOT IN ('Verified','ReturnRecorded') OR \"VerifiedBy\" IS NOT NULL) AND (\"VerifiedBy\" IS NULL) = (\"VerifiedAt\" IS NULL) AND (\"VerifiedBy\" IS NULL OR \"VerifiedBy\" <> \"RecordedBy\") AND " +
                    "(\"State\" <> 'ReturnRecorded' OR (\"ReturnAt\" IS NOT NULL AND \"ReturnRecordedBy\" IS NOT NULL AND \"ActualTo\" IS NULL)) AND (\"ReturnVerifiedBy\" IS NULL OR (\"ReturnRecordedBy\" IS NOT NULL AND \"ReturnVerifiedBy\" <> \"ReturnRecordedBy\" AND \"ActualTo\" = \"ReturnAt\"))");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrLeaveRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.LeaveRequestId, x.EmploymentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.EmploymentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.EmploymentId, x.ActualFrom });
            b.HasIndex(x => new { x.TenantId, x.State, x.ActualFrom });
            b.Property(x => x.ZoneId).HasMaxLength(64); b.Property(x => x.ReasonCategory).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.SourceKind).HasMaxLength(32); b.Property(x => x.SourceRef).HasMaxLength(64);
            foreach (var actor in new[] { "RecordedBy", "VerifiedBy", "ReturnRecordedBy", "ReturnVerifiedBy" }) b.Property(actor).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
