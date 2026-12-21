using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SCREENS-HR-CONTRACT / 52.01 Rev6 HR06-HR08. No wage, bank, identity document or health content is stored. None of these
// records changes crew duty, assignments, leave, accounts or vessel readiness.

// A company's own contract type. NoticeDays is a follow-up hint only; null means the company did not configure one.
public sealed class HrContractType : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid LegalEntityId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    // UXF-08: optional English wording of the name, fixed at creation like the name; null = not recorded.
    public string? NameEn { get; set; }
    public int? NoticeDays { get; set; }
    public string State { get; set; } = "Draft";
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// One version of a contract. A renewal or a correction is a new row that points to the version it replaces; the approved content
// of the older version never changes. Authors carries everybody who created or edited any version up to this one.
public sealed class HrContract : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public Guid ContractTypeId { get; set; }
    public Guid? PreviousContractId { get; set; }
    public required string Kind { get; set; }
    public required string Code { get; set; }
    public required string Rank { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? LastDay { get; set; }
    // paragraph:49: the company time zone at the time of writing; a later change of the company does not reinterpret the days.
    public required string ZoneId { get; set; }
    public string? SourceKind { get; set; }
    public string? SourceRef { get; set; }
    // The uploaded document of this version. A renewal or a correction starts without one.
    public Guid? DocumentFileId { get; set; }
    public string EvidenceState { get; set; } = "NotProvided";
    public string? EvidenceDecidedBy { get; set; }
    public DateTimeOffset? EvidenceDecidedAt { get; set; }
    public string State { get; set; } = "Draft";
    public required string[] Authors { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? ActivatedBy { get; set; }
    public DateTimeOffset? ActivatedAt { get; set; }
    // The last day that really counts: shortened by an approved end or by the version that replaced this one.
    public DateOnly? EffectiveLastDay { get; set; }
    public DateOnly? EndLastDay { get; set; }
    public string? EndSourceRef { get; set; }
    public string? EndReasonCode { get; set; }
    public string? EndRequestedBy { get; set; }
    public string? EndDecidedBy { get; set; }
    public DateTimeOffset? EndDecidedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Plan to end one employment. ImpactHash is the list of dependent records the plan was sent with; approval and application require the same list.
public sealed class HrExitPlan : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid EmploymentId { get; set; }
    public Guid PersonId { get; set; }
    public Guid LegalEntityId { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public required string ReasonCode { get; set; }
    public string? HandoverRef { get; set; }
    public string State { get; set; } = "Draft";
    public string? ImpactHash { get; set; }
    public required string[] Authors { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? AppliedBy { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// Transfer to another company: the old employment ends and the new one starts at one instant, after two different people approved one side each.
public sealed class HrTransfer : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    public Guid SourceEmploymentId { get; set; }
    public Guid SourceLegalEntityId { get; set; }
    public Guid TargetEmploymentId { get; set; }
    public Guid TargetLegalEntityId { get; set; }
    public DateTimeOffset BoundaryAt { get; set; }
    public required string ReasonCode { get; set; }
    public string? ChecklistRef { get; set; }
    public string State { get; set; } = "Draft";
    public string? ImpactHash { get; set; }
    public required string[] Authors { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? SourceApprovedBy { get; set; }
    public DateTimeOffset? SourceApprovedAt { get; set; }
    public string? TargetApprovedBy { get; set; }
    public DateTimeOffset? TargetApprovedAt { get; set; }
    public string? AppliedBy { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class HrContractStorage
{
    private static readonly string[] TypeFixed = ["LegalEntityId", "Code", "Name", "NameEn", "NoticeDays", "CreatedBy", "CreatedAt"];
    private static readonly string[] ContractFixed = ["EmploymentId", "PersonId", "LegalEntityId", "PreviousContractId", "Kind", "CreatedBy", "CreatedAt"];
    private static readonly string[] ContractContent = ["ContractTypeId", "Code", "Rank", "ValidFrom", "LastDay", "ZoneId", "SourceKind", "SourceRef", "DocumentFileId", "Authors"];
    private static readonly string[] ExitFixed = ["EmploymentId", "PersonId", "LegalEntityId", "CreatedBy", "CreatedAt"], ExitContent = ["EndAt", "ReasonCode", "HandoverRef", "Authors"];
    private static readonly string[] TransferFixed = ["PersonId", "SourceEmploymentId", "SourceLegalEntityId", "TargetEmploymentId", "TargetLegalEntityId", "BoundaryAt", "CreatedBy", "CreatedAt"];
    private static readonly string[] TransferContent = ["ReasonCode", "ChecklistRef", "Authors"];
    private static readonly string[] Closed = ["Retired", "Cancelled", "Terminated", "Superseded", "Applied"];

    // Content changes only in a draft, ownership never, and a closed record not at all.
    internal static bool Violates(EntityEntry e)
    {
        var (owned, content) = e.Entity switch
        {
            HrContractType => (TypeFixed, Array.Empty<string>()), HrContract => (ContractFixed, ContractContent),
            HrExitPlan => (ExitFixed, ExitContent), HrTransfer => (TransferFixed, TransferContent), _ => ([], [])
        };
        if (owned.Length == 0) return false;
        var before = (string?)e.Property("State").OriginalValue;
        return Closed.Contains(before) || owned.Any(n => e.Property(n).IsModified) || before != "Draft" && content.Any(n => e.Property(n).IsModified);
    }

    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(x => $"'{x}'"));
    // An approver is never among the authors of any version.
    private static string Outside(string actor) => $"(\"{actor}\" IS NULL OR NOT (\"{actor}\" = ANY (\"Authors\")))";
    private static string Together(string actor, string at) => $"(\"{actor}\" IS NULL) = (\"{at}\" IS NULL)";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<HrContractType>(b => {
            b.ToTable("ContractTypes", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrContractType",
                $"\"State\" IN ({In(HrContractPolicy.TypeStates)}) AND (\"NoticeDays\" IS NULL OR \"NoticeDays\" BETWEEN 1 AND 365) AND (\"State\" NOT IN ('Active','Retired') OR (\"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\"))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.LegalEntityId });
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.Code }).IsUnique().HasFilter("\"State\" <> 'Cancelled'");
            b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.NameEn).HasMaxLength(200); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.ApprovedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrContract>(b => {
            b.ToTable("Contracts", HrStorage.Schema, t => {
                t.HasCheckConstraint("CK_HrContract_Content", $"\"Kind\" IN ({In(HrContractPolicy.Kinds)}) AND (\"Kind\" = 'Initial') = (\"PreviousContractId\" IS NULL) AND \"Rank\" IN ({In(HrContractPolicy.Ranks)}) AND " +
                    "(\"LastDay\" IS NULL OR \"LastDay\" >= \"ValidFrom\") AND (\"SourceKind\" IS NULL) = (\"SourceRef\" IS NULL) AND \"CreatedBy\" = ANY (\"Authors\")");
                t.HasCheckConstraint("CK_HrContract_Evidence", $"\"EvidenceState\" IN ({In(HrContractPolicy.EvidenceStates)}) AND (\"EvidenceState\" = 'NotProvided') = (\"SourceRef\" IS NULL) AND " +
                    $"(\"EvidenceState\" IN ('Verified','Rejected')) = (\"EvidenceDecidedBy\" IS NOT NULL) AND {Together("EvidenceDecidedBy", "EvidenceDecidedAt")} AND {Outside("EvidenceDecidedBy")}");
                t.HasCheckConstraint("CK_HrContract_State", $"\"State\" IN ({In(HrContractPolicy.States)}) AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL)) AND " +
                    $"(\"State\" IN ({In(HrContractPolicy.ApprovedStates)})) = (\"ActivatedBy\" IS NOT NULL) AND {Together("ActivatedBy", "ActivatedAt")} AND {Outside("ActivatedBy")} AND (\"ActivatedBy\" IS NULL OR \"EvidenceState\" = 'Verified') AND " +
                    "(\"State\" NOT IN ('EndRequested','Terminated') OR (\"EndRequestedBy\" IS NOT NULL AND \"EndLastDay\" IS NOT NULL AND \"EndSourceRef\" IS NOT NULL AND \"EndReasonCode\" IS NOT NULL)) AND " +
                    $"(\"State\" = 'Terminated') = (\"EndDecidedBy\" IS NOT NULL) AND {Together("EndDecidedBy", "EndDecidedAt")} AND (\"EndDecidedBy\" IS NULL OR \"EndDecidedBy\" <> \"EndRequestedBy\")");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.EmploymentId });
            Employment(b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId }));
            b.HasOne<HrContractType>().WithMany().HasForeignKey(x => new { x.TenantId, x.ContractTypeId, x.LegalEntityId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrContract>().WithMany().HasForeignKey(x => new { x.TenantId, x.PreviousContractId, x.EmploymentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.EmploymentId }).OnDelete(DeleteBehavior.Restrict);
            // One open or approved replacement per version, so the history is a single line.
            b.HasIndex(x => new { x.TenantId, x.PreviousContractId }).IsUnique().HasFilter("\"PreviousContractId\" IS NOT NULL AND \"State\" <> 'Cancelled'");
            b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.Code });
            b.HasIndex(x => new { x.TenantId, x.State, x.ValidFrom });
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.Rank).HasMaxLength(16); b.Property(x => x.ZoneId).HasMaxLength(64);
            b.Property(x => x.SourceKind).HasMaxLength(32); b.Property(x => x.SourceRef).HasMaxLength(64); b.Property(x => x.EvidenceState).HasMaxLength(24); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.EndSourceRef).HasMaxLength(64); b.Property(x => x.EndReasonCode).HasMaxLength(32);
            foreach (var actor in new[] { "EvidenceDecidedBy", "CreatedBy", "SubmittedBy", "ActivatedBy", "EndRequestedBy", "EndDecidedBy" }) b.Property(actor).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrExitPlan>(b => {
            b.ToTable("ExitPlans", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrExitPlan", $"\"State\" IN ({In(HrMovementPolicy.ExitStates)}) AND \"CreatedBy\" = ANY (\"Authors\") AND " +
                "(\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL AND \"ImpactHash\" IS NOT NULL)) AND (\"State\" NOT IN ('Approved','Applied') OR \"ApprovedBy\" IS NOT NULL) AND " +
                $"(\"State\" NOT IN ('Draft','InReview') OR \"ApprovedBy\" IS NULL) AND {Together("ApprovedBy", "ApprovedAt")} AND {Outside("ApprovedBy")} AND (\"State\" = 'Applied') = (\"AppliedBy\" IS NOT NULL) AND {Together("AppliedBy", "AppliedAt")}"));
            b.HasKey(x => new { x.TenantId, x.Id });
            Employment(b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId }));
            b.HasIndex(x => new { x.TenantId, x.EmploymentId }).IsUnique().HasFilter("\"State\" IN ('Draft','InReview','Approved')");
            b.HasIndex(x => new { x.TenantId, x.State, x.EndAt });
            b.Property(x => x.ReasonCode).HasMaxLength(32); b.Property(x => x.HandoverRef).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ImpactHash).HasMaxLength(64);
            foreach (var actor in new[] { "CreatedBy", "SubmittedBy", "ApprovedBy", "AppliedBy" }) b.Property(actor).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<HrTransfer>(b => {
            b.ToTable("Transfers", HrStorage.Schema, t => t.HasCheckConstraint("CK_HrTransfer", $"\"State\" IN ({In(HrMovementPolicy.TransferStates)}) AND \"CreatedBy\" = ANY (\"Authors\") AND \"SourceLegalEntityId\" <> \"TargetLegalEntityId\" AND " +
                "(\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL AND \"ImpactHash\" IS NOT NULL AND \"ChecklistRef\" IS NOT NULL)) AND " +
                "(\"State\" NOT IN ('Approved','Applied') OR (\"SourceApprovedBy\" IS NOT NULL AND \"TargetApprovedBy\" IS NOT NULL)) AND (\"State\" NOT IN ('Draft','InReview') OR (\"SourceApprovedBy\" IS NULL AND \"TargetApprovedBy\" IS NULL)) AND " +
                $"{Together("SourceApprovedBy", "SourceApprovedAt")} AND {Together("TargetApprovedBy", "TargetApprovedAt")} AND {Outside("SourceApprovedBy")} AND {Outside("TargetApprovedBy")} AND " +
                $"(\"SourceApprovedBy\" IS NULL OR \"TargetApprovedBy\" IS NULL OR \"SourceApprovedBy\" <> \"TargetApprovedBy\") AND (\"State\" = 'Applied') = (\"AppliedBy\" IS NOT NULL) AND {Together("AppliedBy", "AppliedAt")}"));
            b.HasKey(x => new { x.TenantId, x.Id });
            // Both employments belong to the same person and to the stated company by key.
            Employment(b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.SourceEmploymentId, x.PersonId, x.SourceLegalEntityId }));
            Employment(b.HasOne<Employment>().WithMany().HasForeignKey(x => new { x.TenantId, x.TargetEmploymentId, x.PersonId, x.TargetLegalEntityId }));
            var reserved = $"\"State\" IN ({In(HrMovementPolicy.ReservedTransferStates)})";
            b.HasIndex(x => new { x.TenantId, x.SourceEmploymentId }).IsUnique().HasFilter(reserved);
            b.HasIndex(x => new { x.TenantId, x.TargetEmploymentId }).IsUnique().HasFilter(reserved);
            b.HasIndex(x => new { x.TenantId, x.State, x.BoundaryAt });
            b.Property(x => x.ReasonCode).HasMaxLength(32); b.Property(x => x.ChecklistRef).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ImpactHash).HasMaxLength(64);
            foreach (var actor in new[] { "CreatedBy", "SubmittedBy", "SourceApprovedBy", "TargetApprovedBy", "AppliedBy" }) b.Property(actor).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
        });
    }

    private static void Employment<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.ReferenceCollectionBuilder<Employment, T> relation) where T : class =>
        relation.HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
}
