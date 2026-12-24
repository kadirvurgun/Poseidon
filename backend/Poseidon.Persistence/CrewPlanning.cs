using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SCREENS-CREW storage. Operator declarations and their review state only: no health data, no score, no approval by the system.

// 53.02 paragraph:24-49: one tenant competence definition (head) and its append-only revisions.
public sealed class CompetenceDefinition : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string State { get; set; } = CompetenceDefinitionPolicy.Draft;
    public long Revision { get; set; } = 1;
    public long? PublishedRevision { get; set; }
    public uint Version { get; set; }
}
public sealed class CompetenceDefinitionRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid DefinitionId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = CompetenceDefinitionPolicy.Draft;
    public string Action { get; set; } = "SAVE";
    public string Title { get; set; } = "";
    public string? Family { get; set; }
    public string? Statement { get; set; }
    public bool? Critical { get; set; }
    public string? VesselTypeScope { get; set; }
    public string? EvidenceType { get; set; }
    public string? SourceReference { get; set; }
    public string? RegulatoryReference { get; set; }
    public int? ValidityMonths { get; set; }
    public string? Scale { get; set; }
    public string? Knowledge { get; set; }
    public string? EvaluationCriteria { get; set; }
    public string? Reason { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// 58.04 paragraph:74-100: work/rest record of one person for one finite period. Uncovered time stays UNKNOWN.
public sealed class CrewDutyLedger : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid AssignmentId { get; set; }
    public Guid PersonId { get; set; }
    public DateTimeOffset CoverageStart { get; set; }
    public DateTimeOffset CoverageEnd { get; set; }
    public string State { get; set; } = CrewWorkRestPolicy.Draft;
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class CrewDutyLedgerRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid LedgerId { get; set; }
    public Guid VesselId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = CrewWorkRestPolicy.Draft;
    public string Action { get; set; } = "SAVE";
    public DateTimeOffset CoverageStart { get; set; }
    public DateTimeOffset CoverageEnd { get; set; }
    public string SegmentsJson { get; set; } = "[]";
    public string Origin { get; set; } = "MANUAL";
    public string? SourceReference { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// NP-04: a signature of one content revision of a monthly rest record. Append-only: a later revision is signed again.
public sealed class CrewRestSignature : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid LedgerId { get; set; }
    public long ContentRevision { get; set; }
    public string Role { get; set; } = CrewRestRecordPolicy.Seafarer;
    public Guid ActorId { get; set; }
    // The person the signing account is linked to (approved HR link) at the moment of signing.
    public Guid SignerPersonId { get; set; }
    // MASTER only (MLC A2.3.12): the appointment of the signer at the moment of signing, a current Master appointment for this vessel
    // (CrewAuthorityResolver, server-provisioned). A later end of the appointment leaves the signature as it was; the reference shows which appointment signed.
    public Guid? AuthorityId { get; set; }
    public Guid? AuthorityRoleId { get; set; }
    public string? AuthorityHash { get; set; }
    // REST-BACKEND-20261224: MASTER signature given by a person authorized by the master (CrewRestSigningAuthorization). The Authority* columns then name
    // the granting master's appointment; ActorId/SignerPersonId name the delegate. Null for a signature of the master themself or of the seafarer.
    public Guid? DelegationId { get; set; }
    public DateTimeOffset SignedAt { get; set; }
}

// REST-BACKEND-20261224 (MLC A2.3.12 "a person authorized by the master"): the currently appointed Master of the vessel authorizes a named person on
// board to sign monthly rest records on behalf of the master for a time window. Immutable except for one revocation; never deleted.
public sealed class CrewRestSigningAuthorization : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid DelegatePersonId { get; set; }
    // The delegate's crew assignment on this vessel when authorized, and its position code (shown as "on behalf of the master: <position>").
    public Guid DelegateAssignmentId { get; set; }
    public string? DelegatePositionCode { get; set; }
    public Guid GrantorActorId { get; set; }
    public Guid GrantorPersonId { get; set; }
    // The granting master's Master appointment (CrewAuthorityResolver, SafeManningDecision scope) at the moment of the grant.
    public Guid GrantorAuthorityId { get; set; }
    public Guid GrantorAuthorityRoleId { get; set; }
    public string GrantorAuthorityHash { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTimeOffset ValidFrom { get; set; }
    public DateTimeOffset ValidTo { get; set; }
    public DateTimeOffset GrantedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? RevokedBy { get; set; }
    public string? RevokeReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// NP-04: an exception under MLC A2.3.14 for one person and period; a second person decides it.
public sealed class CrewRestException : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid AssignmentId { get; set; }
    public Guid PersonId { get; set; }
    public DateTimeOffset PeriodStart { get; set; }
    public DateTimeOffset PeriodEnd { get; set; }
    public string Basis { get; set; } = "";
    public string Reason { get; set; } = "";
    public string State { get; set; } = CrewRestRecordPolicy.Requested;
    public Guid RequestedBy { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// 61.02 paragraph:198: one planned emergency duty (muster slot) with a primary and a substitute assignment.
public sealed class CrewEmergencyDuty : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public string Scenario { get; set; } = "";
    public string DutyCode { get; set; } = "";
    public string? Duty { get; set; }
    public string? AssemblyPoint { get; set; }
    public Guid? PrimaryAssignmentId { get; set; }
    public Guid? SubstituteAssignmentId { get; set; }
    public Guid? RequirementId { get; set; }
    public string? VacancyReason { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// 52.01 paragraph:1908-1980: a rotation alternative. Only its one application creates an assignment, and it never ends one.
public sealed class CrewRotationPlan : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid PersonId { get; set; }
    public Guid? CurrentAssignmentId { get; set; }
    public Guid? OutgoingAssignmentId { get; set; }
    public Guid? PositionId { get; set; }
    public string PlanningReason { get; set; } = "INITIAL_JOIN";
    public DateOnly? PlannedReliefOn { get; set; }
    public DateOnly? ProposedFrom { get; set; }
    public DateOnly? ProposedTo { get; set; }
    public int? TravelLeadDays { get; set; }
    public string? Notes { get; set; }
    public string State { get; set; } = CrewRotationPolicy.Draft;
    public string? StateReason { get; set; }
    // Last person who prepared the content; a reviewer must be someone else.
    public Guid PreparedBy { get; set; }
    public Guid ActorId { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public DateTimeOffset SavedAt { get; set; }
    // The approval in force: the revision it is written in and its end. Empty again after a correction.
    public long? ApprovedRevision { get; set; }
    public DateTimeOffset? ApprovalValidUntil { get; set; }
    // The assignment this plan was applied to, set once.
    public Guid? AssignmentId { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
    public CrewRotationPlanRevision Snapshot(string action) => new() {
        TenantId = TenantId, PlanId = Id, VesselId = VesselId, Revision = Revision, Action = action, State = State, CurrentAssignmentId = CurrentAssignmentId, OutgoingAssignmentId = OutgoingAssignmentId, PositionId = PositionId,
        PlanningReason = PlanningReason, PlannedReliefOn = PlannedReliefOn, ProposedFrom = ProposedFrom, ProposedTo = ProposedTo, TravelLeadDays = TravelLeadDays, Notes = Notes, Reason = StateReason,
        PreparedBy = PreparedBy, ActorId = ActorId, SavedAt = SavedAt
    };
}
// Every step of a plan, append-only. An approval carries the handover rule with its answers and the sources it was given for.
public sealed class CrewRotationPlanRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid PlanId { get; set; }
    public long Revision { get; set; }
    public Guid VesselId { get; set; }
    public string Action { get; set; } = CrewRotationPolicy.Save;
    public string State { get; set; } = CrewRotationPolicy.Draft;
    public Guid? CurrentAssignmentId { get; set; }
    public Guid? OutgoingAssignmentId { get; set; }
    public Guid? PositionId { get; set; }
    public string PlanningReason { get; set; } = "INITIAL_JOIN";
    public DateOnly? PlannedReliefOn { get; set; }
    public DateOnly? ProposedFrom { get; set; }
    public DateOnly? ProposedTo { get; set; }
    public int? TravelLeadDays { get; set; }
    public string? Notes { get; set; }
    public string? Reason { get; set; }
    public Guid PreparedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public Guid? RuleId { get; set; }
    public long? RuleRevision { get; set; }
    public string? AnswersJson { get; set; }
    public string? SourcesJson { get; set; }
    public Guid? AssignmentId { get; set; }
}

internal static class CrewPlanningStorage
{
    private static string In(string column, string[] values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => "'" + v + "'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CompetenceDefinition>(b => {
            b.ToTable("CompetenceDefinitions", "crew", t => t.HasCheckConstraint("CK_CompetenceDefinition_State", In("State", CompetenceDefinitionPolicy.States) +
                " AND \"Revision\">0 AND (\"State\"<>'PUBLISHED' OR \"PublishedRevision\"=\"Revision\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CompetenceDefinitionRevision>(b => {
            b.ToTable("CompetenceDefinitionRevisions", "crew", t => t.HasCheckConstraint("CK_CompetenceDefinitionRevision_Values", In("State", CompetenceDefinitionPolicy.States) +
                " AND \"Revision\">0 AND length(btrim(\"Title\"))>=3 AND " + In("Action", ["SAVE", .. CompetenceDefinitionPolicy.Actions]) + " AND (\"ValidityMonths\" IS NULL OR \"ValidityMonths\" BETWEEN 1 AND 240)" +
                " AND (\"EvidenceType\" IS NULL OR " + In("EvidenceType", CompetenceDefinitionPolicy.EvidenceTypes) + ")"));
            b.HasKey(x => new { x.TenantId, x.DefinitionId, x.Revision });
            b.HasOne<CompetenceDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.Title).HasMaxLength(200); b.Property(x => x.Family).HasMaxLength(100);
            b.Property(x => x.Statement).HasMaxLength(4000); b.Property(x => x.VesselTypeScope).HasMaxLength(100); b.Property(x => x.EvidenceType).HasMaxLength(32);
            b.Property(x => x.SourceReference).HasMaxLength(200); b.Property(x => x.RegulatoryReference).HasMaxLength(200); b.Property(x => x.Scale).HasMaxLength(100); b.Property(x => x.Knowledge).HasMaxLength(4000); b.Property(x => x.EvaluationCriteria).HasMaxLength(4000);
            b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.Provenance).HasMaxLength(32);
        });
        model.Entity<CrewDutyLedger>(b => {
            b.ToTable("DutyLedgers", "crew", t => t.HasCheckConstraint("CK_CrewDutyLedger_Values", In("State", CrewWorkRestPolicy.States) +
                " AND \"Revision\">0 AND \"CoverageEnd\">\"CoverageStart\" AND \"CoverageEnd\"<=\"CoverageStart\"+interval '744 hours'"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.CoverageStart });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.CoverageStart });
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssignmentId, x.VesselId, x.PersonId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewDutyLedgerRevision>(b => {
            b.ToTable("DutyLedgerRevisions", "crew", t => t.HasCheckConstraint("CK_CrewDutyLedgerRevision_Values", In("State", CrewWorkRestPolicy.States) +
                " AND \"Revision\">0 AND \"CoverageEnd\">\"CoverageStart\" AND \"Origin\" IN ('MANUAL') AND " + In("Action", ["SAVE", .. CrewWorkRestPolicy.Actions])));
            b.HasKey(x => new { x.TenantId, x.LedgerId, x.Revision });
            b.HasOne<CrewDutyLedger>().WithMany().HasForeignKey(x => new { x.TenantId, x.LedgerId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.SegmentsJson).HasColumnType("text"); b.Property(x => x.Origin).HasMaxLength(16);
            b.Property(x => x.SourceReference).HasMaxLength(200); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<CrewRestSignature>(b => {
            b.ToTable("RestSignatures", "crew", t => t.HasCheckConstraint("CK_CrewRestSignature_Values", In("Role", CrewRestRecordPolicy.SignatureRoles) + " AND \"ContentRevision\">0"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.LedgerId, x.ContentRevision, x.Role }).IsUnique();
            b.HasOne<CrewDutyLedger>().WithMany().HasForeignKey(x => new { x.TenantId, x.LedgerId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Role).HasMaxLength(16); b.Property(x => x.AuthorityHash).HasMaxLength(64);
            b.HasOne<CrewRestSigningAuthorization>().WithMany().HasForeignKey(x => new { x.TenantId, x.DelegationId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).HasConstraintName("FK_CrewRestSignature_Delegation").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CrewRestSigningAuthorization>(b => {
            b.ToTable("RestSigningAuthorizations", "crew", t => t.HasCheckConstraint("CK_CrewRestSigningAuthorization_Values",
                "\"Revision\">0 AND \"ValidTo\">\"ValidFrom\" AND \"ValidTo\"<=\"ValidFrom\"+interval '" + Poseidon.Domain.CrewRestAuthorizationPolicy.MaximumDays + " days'" +
                " AND \"DelegatePersonId\"<>\"GrantorPersonId\" AND \"GrantorAuthorityHash\" ~ '^[0-9A-Fa-f]{64}$' AND length(btrim(\"Reason\"))>=" + Poseidon.Domain.CrewRestAuthorizationPolicy.ReasonMin +
                " AND (\"RevokedAt\" IS NULL)=(\"RevokedBy\" IS NULL) AND (\"RevokedAt\" IS NULL)=(\"RevokeReason\" IS NULL) AND (\"RevokedBy\" IS NULL OR \"RevokedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.DelegatePersonId, x.ValidFrom });
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.DelegateAssignmentId, x.VesselId, x.DelegatePersonId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId, x.PersonId }).HasConstraintName("FK_CrewRestSigningAuthorization_Assignment").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.DelegatePositionCode).HasMaxLength(64); b.Property(x => x.GrantorAuthorityHash).HasMaxLength(64);
            b.Property(x => x.Reason).HasMaxLength(Poseidon.Domain.CrewRestAuthorizationPolicy.ReasonMax); b.Property(x => x.RevokeReason).HasMaxLength(Poseidon.Domain.CrewRestAuthorizationPolicy.ReasonMax);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewRestException>(b => {
            b.ToTable("RestExceptions", "crew", t => t.HasCheckConstraint("CK_CrewRestException_Values", In("State", CrewRestRecordPolicy.ExceptionStates) + " AND " + In("Basis", CrewRestRecordPolicy.ExceptionBases) +
                " AND \"Revision\">0 AND \"PeriodEnd\">\"PeriodStart\" AND \"PeriodEnd\"<=\"PeriodStart\"+interval '168 hours'" +
                " AND ((\"State\"='REQUESTED' AND \"DecidedBy\" IS NULL AND \"DecidedAt\" IS NULL) OR (\"State\"<>'REQUESTED' AND \"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND \"DecidedBy\"<>\"RequestedBy\"))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.PeriodStart });
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.PeriodStart });
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssignmentId, x.VesselId, x.PersonId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Basis).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.DecisionReason).HasMaxLength(1000);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewEmergencyDuty>(b => {
            b.ToTable("EmergencyDuties", "crew", t => t.HasCheckConstraint("CK_CrewEmergencyDuty_Values", In("Status", EmergencyRolePolicy.Statuses) +
                " AND \"Revision\">0 AND (\"PrimaryAssignmentId\" IS NULL OR \"PrimaryAssignmentId\" IS DISTINCT FROM \"SubstituteAssignmentId\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Scenario, x.DutyCode }).IsUnique();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewCompetenceRequirement>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequirementId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.PrimaryAssignmentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.SubstituteAssignmentId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Scenario).HasMaxLength(64); b.Property(x => x.DutyCode).HasMaxLength(64); b.Property(x => x.Duty).HasMaxLength(200);
            b.Property(x => x.AssemblyPoint).HasMaxLength(200); b.Property(x => x.VacancyReason).HasMaxLength(500); b.Property(x => x.Status).HasMaxLength(16);
            b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewRotationPlan>(b => {
            b.ToTable("RotationPlans", "crew", t => t.HasCheckConstraint("CK_CrewRotationPlan_Values", In("State", CrewRotationPolicy.States) + " AND " +
                In("PlanningReason", CrewRotationPolicy.Reasons) + " AND \"Revision\">0 AND (\"ProposedTo\" IS NULL OR \"ProposedFrom\" IS NULL OR \"ProposedTo\">\"ProposedFrom\")" +
                " AND (\"TravelLeadDays\" IS NULL OR \"TravelLeadDays\" BETWEEN 0 AND 365)" +
                " AND num_nonnulls(\"ApprovedRevision\",\"ApprovalValidUntil\")=CASE WHEN \"State\" IN ('APPROVED','APPLIED') THEN 2 ELSE 0 END AND (\"AssignmentId\" IS NOT NULL)=(\"State\"='APPLIED')"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.ProposedFrom });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewPosition>().WithMany().HasForeignKey(x => new { x.TenantId, x.PositionId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.CurrentAssignmentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.OutgoingAssignmentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssignmentId, x.VesselId, x.PersonId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId, x.PersonId })
                .HasConstraintName("FK_CrewRotationPlan_Applied").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.PlanningReason).HasMaxLength(16); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.StateReason).HasMaxLength(1000); b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewRotationPlanRevision>(b => {
            b.ToTable("RotationPlanRevisions", "crew", t => t.HasCheckConstraint("CK_CrewRotationPlanRevision_Values", In("State", CrewRotationPolicy.States) + " AND " + In("Action", CrewRotationPolicy.HistoryActions) + " AND " +
                In("PlanningReason", CrewRotationPolicy.Reasons) + " AND \"Revision\">0 AND num_nonnulls(\"RuleId\",\"RuleRevision\",\"AnswersJson\",\"SourcesJson\")=CASE WHEN \"Action\"='APPROVE' THEN 4 ELSE 0 END" +
                " AND (\"AssignmentId\" IS NOT NULL)=(\"Action\"='APPLY')"));
            b.HasKey(x => new { x.TenantId, x.PlanId, x.Revision });
            b.HasOne<CrewRotationPlan>().WithMany().HasForeignKey(x => new { x.TenantId, x.PlanId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.PlanningReason).HasMaxLength(16); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Action).HasMaxLength(16);
            b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.AnswersJson).HasColumnType("text"); b.Property(x => x.SourcesJson).HasColumnType("text");
        });
    }
}
