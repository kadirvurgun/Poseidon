using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// OPEN-HR / 52.01 Rev6 (paragraph:530-546). One swap request or one reported absence about a published assignment. No health detail,
// no penalty and no score. An applied swap writes new assignments; this row only keeps who asked, who agreed and who decided.
public sealed class HrShiftCase : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RosterId { get; set; }
    public Guid LegalEntityId { get; set; }
    public required string Kind { get; set; }
    public Guid AssignmentId { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid? CounterAssignmentId { get; set; }
    public Guid? CounterEmploymentId { get; set; }
    public Guid? CounterPersonId { get; set; }
    public required string ReasonCode { get; set; }
    public required string State { get; set; }
    // The reporter, the person who asked and the person who agreed. None of them decides.
    public string[] Authors { get; set; } = [];
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// OPEN-HR / 52.01 paragraph:619. The account with which a person sees the own shifts. One person states it, another person confirms it, and
// the account itself never confirms. A link gives no role and no permission.
public sealed class HrPersonAccount : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid AccountId { get; set; }
    public string State { get; set; } = "Proposed";
    public string[] Authors { get; set; } = [];
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? EndedBy { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class HrShiftCaseStorage
{
    private static readonly string[] CaseOutcome = ["State", "Revision", "Version", "Authors", "DecidedBy", "DecidedAt"], LinkOutcome = ["State", "Revision", "Version", "ApprovedBy", "ApprovedAt", "EndedBy", "EndedAt"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        static string Before(EntityEntry e) => (string)e.Property("State").OriginalValue!;
        static bool Only(EntityEntry e, string[] allowed) => e.Properties.All(p => !p.IsModified || allowed.Contains(p.Metadata.Name));
        if (changes.Any(e => e.Entity is HrShiftCase or HrPersonAccount && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !(e.Entity is HrShiftCase
                ? (HrShiftCasePolicy.OpenStates.Contains(Before(e)) || Before(e) == "Confirmed" && (string)e.Property("State").CurrentValue! == "Returned") && Only(e, CaseOutcome) && HrAuthorship.Kept((string[])e.Property("Authors").OriginalValue!, (string[])e.Property("Authors").CurrentValue!)
                : Before(e) is "Proposed" or "Active" && Only(e, LinkOutcome)))))
            throw new InvalidOperationException("Decided shift cases and ended account links are retained and immutable.");
    }

    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(x => $"'{x}'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<HrShiftCase>(b => {
            b.ToTable("ShiftCases", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrShiftCase", $"\"Kind\" IN ({In(HrShiftCasePolicy.Kinds)}) AND \"State\" IN ({In(HrShiftCasePolicy.States)}) AND \"ReasonCode\" IN ({In(HrShiftCasePolicy.ReasonCodes)}) AND " +
                    "(\"Kind\" = 'Swap') = (\"CounterAssignmentId\" IS NOT NULL) AND (\"CounterAssignmentId\" IS NULL) = (\"CounterPersonId\" IS NULL) AND (\"CounterAssignmentId\" IS NULL) = (\"CounterEmploymentId\" IS NULL) AND " +
                    "(\"CounterPersonId\" IS NULL OR \"CounterPersonId\" <> \"PersonId\") AND (\"State\" NOT IN ('Requested','Accepted','Applied','Declined','Rejected') OR \"Kind\" = 'Swap') AND (\"State\" NOT IN ('Reported','Confirmed','Returned') OR \"Kind\" <> 'Swap')");
                t.HasCheckConstraint("CK_HrShiftCase_Decision", "cardinality(\"Authors\") > 0 AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR NOT (\"DecidedBy\" = ANY (\"Authors\"))) AND " +
                    "(\"State\" IN ('Applied','Rejected','Confirmed','Returned')) = (\"DecidedBy\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<HrShiftRoster>().WithMany().HasForeignKey(x => new { x.TenantId, x.RosterId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrShiftAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssignmentId, x.EmploymentId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.EmploymentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrShiftAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.CounterAssignmentId, x.CounterEmploymentId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.EmploymentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.RosterId, x.CreatedAt });
            b.HasIndex(x => new { x.TenantId, x.AssignmentId, x.Kind }).IsUnique().HasFilter($"\"State\" IN ({In(HrShiftCasePolicy.OpenStates)})");
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(16);
            b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.DecidedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrPersonAccount>(b => {
            b.ToTable("PersonAccounts", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrPersonAccount", $"\"State\" IN ({In(HrAccountLinkPolicy.States)}) AND cardinality(\"Authors\") > 0 AND " +
                "(\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" IN ('Active','Ended')) = (\"ApprovedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\")) AND \"ApprovedBy\" <> \"AccountId\"::text) AND " +
                "(\"EndedBy\" IS NULL) = (\"EndedAt\" IS NULL) AND (\"State\" = 'Ended') = (\"EndedBy\" IS NOT NULL) AND (\"EndedBy\" IS NULL OR \"EndedBy\" <> \"AccountId\"::text)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.PersonId }).IsUnique().HasFilter("\"State\" IN ('Proposed','Active')");
            b.HasIndex(x => new { x.TenantId, x.AccountId }).IsUnique().HasFilter("\"State\" IN ('Proposed','Active')");
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.ApprovedBy).HasMaxLength(200); b.Property(x => x.EndedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
    }
}
