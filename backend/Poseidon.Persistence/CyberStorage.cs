using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SCREENS-CYBER storage (63.06 CYP-004..011). Heads hold the closed values that lists and checks need; every step adds one immutable
// revision with the whole content. No column can hold an address, a credential, a serial number or a service status.

// Exactly one owner: a vessel or a company of the tenant.
public sealed class CyberAsset : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid? VesselId { get; set; }
    public Guid? CompanyId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ItOt { get; set; }
    public string Criticality { get; set; } = CyberAssetPolicy.Unknown;
    // The same physical equipment in the technical register. Only a vessel asset can have one.
    public Guid? EquipmentId { get; set; }
    // RAD-005: copies of the current content for the fleet inventory filters (null: not declared, UNKNOWN).
    public string? DeviceClass { get; set; }
    public string? ConnectionState { get; set; }
    public DateOnly? LastVerifiedOn { get; set; }
    public string State { get; set; } = CyberAssetPolicy.Declared;
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class CyberControl : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string State { get; set; } = CyberControlPolicy.Draft;
    // The approved version stays readable while a new one is prepared or returned.
    public long? ReviewedRevision { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class CyberIncident : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public string CaseNo { get; set; } = "";
    public string State { get; set; } = CyberIncidentPolicy.Reported;
    // A NAMED safety event of the same vessel. Set once, shown only to readers of safety events.
    public Guid? SafetyEventId { get; set; }
    public string Severity { get; set; } = CyberIncidentPolicy.Unassessed;
    // The version of the company severity scale the level was chosen with.
    public Guid? SeverityRuleId { get; set; }
    public long? SeverityRuleRevision { get; set; }
    public string SafetyImpact { get; set; } = CyberControlPolicy.Unknown;
    public string PrivacyImpact { get; set; } = CyberIncidentPolicy.Unknown;
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class CyberContainment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid IncidentId { get; set; }
    public Guid? AssetId { get; set; }
    public string TargetKind { get; set; } = CyberContainmentPolicy.Targets[0];
    public string Effect { get; set; } = CyberContainmentPolicy.Effects[0];
    public string Rationale { get; set; } = "";
    // Whether the person on board has to authorise it, fixed with the proposal. A later change of the system can only add the need.
    public bool NeedsOt { get; set; } = true;
    public string State { get; set; } = CyberContainmentPolicy.Submitted;
    public Guid ProposedBy { get; set; }
    public DateTimeOffset ProposedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    // The case revision of the proposal. A later correction of the case leaves the proposal without its facts.
    public long? CaseRevision { get; set; }
    // The response method the decision was made with, its answers, and how long the authorisation is valid.
    public Guid? RuleId { get; set; }
    public long? RuleRevision { get; set; }
    public string? AnswersJson { get; set; }
    public DateTimeOffset? ValidUntil { get; set; }
    // The responsible person on board, for every system that is not clearly IT.
    public Guid? OtAuthorizedBy { get; set; }
    public DateTimeOffset? OtAuthorizedAt { get; set; }
    public string? OtReason { get; set; }
    public Guid? OtRuleId { get; set; }
    public long? OtRuleRevision { get; set; }
    public string? OtAnswersJson { get; set; }
    // What a person did and saw. POSEIDON sends nothing and observes nothing.
    public Guid? PerformedBy { get; set; }
    public DateTimeOffset? PerformedAt { get; set; }
    public DateTimeOffset? PerformedRecordedAt { get; set; }
    public string EffectState { get; set; } = CyberContainmentPolicy.NotObserved;
    public string? EffectNote { get; set; }
    // The independent check of the effect, or the cancellation of an authorisation nobody used.
    public Guid? EndedBy { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class CyberRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public string Kind { get; set; } = CyberAssetPolicy.Kind;
    public Guid RecordId { get; set; }
    public long Revision { get; set; }
    public Guid? VesselId { get; set; }
    public string State { get; set; } = "";
    public string Action { get; set; } = "";
    public string ContentJson { get; set; } = "{}";
    public string EvidenceJson { get; set; } = "[]";
    public string? Reason { get; set; }
    // Only steps of a case: the company rule of the step, its answers, and the assessment after the step.
    public Guid? RuleId { get; set; }
    public long? RuleRevision { get; set; }
    public string? AnswersJson { get; set; }
    public string? DetailJson { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// CYP-006: a declared restore test. It is checked once by another person; a wrong one is sent back and recorded again.
public sealed class CyberRestoreTest : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid AssetId { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string State { get; set; } = CyberRestorePolicy.Recorded;
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public string? VerifyReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class CyberStorage
{
    internal static readonly string[] Kinds = [CyberAssetPolicy.Kind, CyberControlPolicy.Kind, CyberIncidentPolicy.Kind];
    internal static readonly string[] RevisionStates = [.. CyberAssetPolicy.States.Concat(CyberControlPolicy.States).Concat(CyberIncidentPolicy.States).Distinct()];
    internal static readonly string[] RevisionActions = [CyberControlPolicy.Save, .. CyberAssetPolicy.Actions.Concat(CyberControlPolicy.Actions).Concat(CyberControlPolicy.Decisions).Distinct(),
        .. CyberIncidentPolicy.Prepares.Concat(CyberIncidentPolicy.Decisions).Except([CyberIncidentPolicy.Save, CyberIncidentPolicy.Return])];
    // Steps of a case that always name the company rule they followed.
    private static readonly string[] Ruled = [CyberIncidentPolicy.NoContainment, CyberIncidentPolicy.Restoration, CyberIncidentPolicy.AcceptRestoration, CyberIncidentPolicy.Close, CyberIncidentPolicy.Confirm];
    private static string In(string column, string[] values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => "'" + v + "'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CyberAsset>(b => {
            b.ToTable("CyberAssets", "cyber", t => t.HasCheckConstraint("CK_CyberAsset_Values", In("State", CyberAssetPolicy.States) + " AND " + In("Criticality", CyberAssetPolicy.Criticalities) +
                " AND (\"ItOt\" IS NULL OR " + In("ItOt", CyberAssetPolicy.Classes) + ") AND \"Revision\">0 AND num_nonnulls(\"VesselId\",\"CompanyId\")=1 AND (\"EquipmentId\" IS NULL OR \"VesselId\" IS NOT NULL)" +
                " AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$' AND length(btrim(\"Name\"))>0" +
                " AND (\"DeviceClass\" IS NULL OR " + In("DeviceClass", CyberAssetPolicy.DeviceClasses) + ") AND (\"ConnectionState\" IS NULL OR " + In("ConnectionState", CyberAssetPolicy.ConnectionStates) + ")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Code }).IsUnique().HasFilter("\"VesselId\" IS NOT NULL");
            b.HasIndex(x => new { x.TenantId, x.CompanyId, x.Code }).IsUnique().HasFilter("\"CompanyId\" IS NOT NULL");
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Asset>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.EquipmentId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(160); b.Property(x => x.ItOt).HasMaxLength(16); b.Property(x => x.Criticality).HasMaxLength(16);
            b.Property(x => x.DeviceClass).HasMaxLength(32); b.Property(x => x.ConnectionState).HasMaxLength(16);
            b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CyberControl>(b => {
            b.ToTable("CyberControls", "cyber", t => t.HasCheckConstraint("CK_CyberControl_Values", In("State", CyberControlPolicy.States) + " AND \"Revision\">0 AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$'" +
                " AND char_length(\"Title\")>=3 AND (\"State\"<>'APPROVED' OR \"ReviewedRevision\" IS NOT DISTINCT FROM \"Revision\") AND (\"ReviewedRevision\" IS NULL OR \"ReviewedRevision\"<=\"Revision\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Code }).IsUnique();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Title).HasMaxLength(160); b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CyberIncident>(b => {
            // A correction withdraws the triage; a level always names the version of the severity scale (CYP-010).
            b.ToTable("CyberIncidents", "cyber", t => t.HasCheckConstraint("CK_CyberIncident_Values", In("State", CyberIncidentPolicy.States) + " AND " + In("Severity", CyberIncidentPolicy.Severities) + " AND (\"Severity\"='UNASSESSED')=(\"SeverityRuleId\" IS NULL) AND (\"SeverityRuleId\" IS NULL)=(\"SeverityRuleRevision\" IS NULL) AND " + In("SafetyImpact", CyberControlPolicy.Impacts) +
                " AND " + In("PrivacyImpact", CyberIncidentPolicy.PrivacyImpacts) + " AND \"Revision\">0 AND length(btrim(\"CaseNo\"))>0 AND (\"State\"<>'REPORTED' OR \"SafetyImpact\"='UNKNOWN' AND \"PrivacyImpact\"='UNKNOWN' AND \"Severity\"='UNASSESSED') AND (\"State\" NOT IN ('CLOSURE_REVIEW','CLOSED') OR \"Severity\"<>'UNASSESSED' AND \"SafetyImpact\"<>'UNKNOWN' AND \"PrivacyImpact\" IN ('CONFIRMED','NONE_IDENTIFIED'))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.CaseNo }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.SavedAt });
            // One case per safety event: no copy is opened (CYP-010).
            b.HasIndex(x => new { x.TenantId, x.SafetyEventId }).IsUnique().HasFilter("\"SafetyEventId\" IS NOT NULL");
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<SafetyEvent>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.SafetyEventId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.SeverityRuleId }).HasConstraintName("FK_CyberIncident_SeverityRule").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.CaseNo).HasMaxLength(32); b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.Severity).HasMaxLength(16); b.Property(x => x.SafetyImpact).HasMaxLength(16);
            b.Property(x => x.PrivacyImpact).HasMaxLength(16); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CyberContainment>(b => {
            b.ToTable("CyberContainments", "cyber", t => t.HasCheckConstraint("CK_CyberContainment_Values", In("State", CyberContainmentPolicy.States) + " AND " + In("TargetKind", CyberContainmentPolicy.Targets) + " AND " +
                In("Effect", CyberContainmentPolicy.Effects) + " AND \"Revision\">0 AND char_length(\"Rationale\")>=10 AND num_nonnulls(\"DecidedBy\",\"DecidedAt\",\"DecisionReason\")=CASE WHEN \"State\"='SUBMITTED' THEN 0 ELSE 3 END" +
                " AND \"DecidedBy\" IS DISTINCT FROM \"ProposedBy\" AND (\"DecisionReason\" IS NULL OR char_length(\"DecisionReason\")>=10)" +
                // An authorisation names its method and its end; a measure on a system that is not IT also names the person on board.
                " AND num_nonnulls(\"RuleId\",\"RuleRevision\",\"AnswersJson\",\"ValidUntil\")=CASE WHEN \"State\" IN ('SUBMITTED','RETURNED','REJECTED') THEN 0 ELSE 4 END" +
                " AND num_nonnulls(\"OtAuthorizedBy\",\"OtAuthorizedAt\",\"OtReason\",\"OtRuleId\",\"OtRuleRevision\",\"OtAnswersJson\") IN (0,6) AND (\"RuleId\" IS NULL OR NOT \"NeedsOt\" OR \"OtAuthorizedBy\" IS NOT NULL) AND (\"NeedsOt\" OR \"TargetKind\"<>'MANUAL_OT_TASK' AND \"Effect\" NOT IN ('ISOLATE_MANUALLY','RESTORE_MANUALLY') AND \"AssetId\" IS NOT NULL)" +
                " AND (\"OtAuthorizedBy\" IS NULL OR \"OtAuthorizedBy\"<>\"ProposedBy\" AND (\"RuleId\" IS NULL OR \"OtAuthorizedBy\" IS DISTINCT FROM \"DecidedBy\") AND char_length(\"OtReason\")>=10)" +
                " AND num_nonnulls(\"PerformedBy\",\"PerformedAt\",\"PerformedRecordedAt\",\"EffectNote\")=CASE WHEN \"State\" IN ('CARRIED_OUT','VERIFIED','NOT_EFFECTIVE') THEN 4 ELSE 0 END AND " + In("EffectState", CyberContainmentPolicy.Observations) +
                " AND (\"PerformedBy\" IS NOT NULL OR \"EffectState\"='NOT_OBSERVED') AND (\"PerformedAt\" IS NULL OR \"PerformedAt\">\"DecidedAt\"-interval '1 minute' AND \"PerformedAt\"<=\"ValidUntil\")" +
                " AND num_nonnulls(\"EndedBy\",\"EndedAt\",\"EndReason\")=CASE WHEN \"State\" IN ('VERIFIED','NOT_EFFECTIVE','CANCELLED') THEN 3 ELSE 0 END" +
                " AND (\"State\" NOT IN ('VERIFIED','NOT_EFFECTIVE') OR \"EndedBy\"<>\"PerformedBy\" AND \"EndedBy\"<>\"ProposedBy\") AND (\"State\"<>'VERIFIED' OR \"EffectState\"='OBSERVED')"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.IncidentId, x.ProposedAt });
            b.HasOne<CyberIncident>().WithMany().HasForeignKey(x => new { x.TenantId, x.IncidentId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CyberAsset>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssetId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleId }).HasConstraintName("FK_CyberContainment_Rule").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.OtRuleId }).HasConstraintName("FK_CyberContainment_OtRule").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.AnswersJson).HasColumnType("text"); b.Property(x => x.OtAnswersJson).HasColumnType("text"); b.Property(x => x.OtReason).HasMaxLength(2000); b.Property(x => x.EffectState).HasMaxLength(16);
            b.Property(x => x.EffectNote).HasMaxLength(2000); b.Property(x => x.EndReason).HasMaxLength(2000);
            b.Property(x => x.TargetKind).HasMaxLength(32); b.Property(x => x.Effect).HasMaxLength(32); b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.Rationale).HasMaxLength(2000);
            b.Property(x => x.DecisionReason).HasMaxLength(2000); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CyberRestoreTest>(b => {
            b.ToTable("CyberRestoreTests", "cyber", t => t.HasCheckConstraint("CK_CyberRestoreTest_Values", In("State", CyberRestorePolicy.States) + " AND \"Revision\">0 AND \"RecordedAt\">=\"CompletedAt\"" +
                " AND num_nonnulls(\"VerifiedBy\",\"VerifiedAt\",\"VerifyReason\")=CASE WHEN \"State\"='RECORDED' THEN 0 ELSE 3 END AND \"VerifiedBy\" IS DISTINCT FROM \"ActorId\" AND (\"VerifyReason\" IS NULL OR char_length(\"VerifyReason\")>=10)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.AssetId, x.CompletedAt });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CyberAsset>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssetId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.VerifyReason).HasMaxLength(2000); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CyberRevision>(b => {
            b.ToTable("CyberRevisions", "cyber", t => t.HasCheckConstraint("CK_CyberRevision_Values", In("Kind", Kinds) + " AND " + In("State", RevisionStates) + " AND " + In("Action", RevisionActions) +
                " AND \"Revision\">0 AND (\"VesselId\" IS NOT NULL OR \"Kind\"='ASSET') AND (\"Action\" IN ('SAVE','SUBMIT','PROPOSE_CONTAINMENT') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\")>=10)" +
                " AND (\"Action\"='APPROVE')=(\"State\"='APPROVED') AND (\"Kind\"='INCIDENT' OR num_nonnulls(\"RuleId\",\"RuleRevision\",\"AnswersJson\",\"DetailJson\")=0)" +
                " AND (\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL) AND (\"RuleId\" IS NOT NULL OR NOT (" + In("Action", Ruled) + ")) AND (\"Kind\"<>'INCIDENT' OR (\"Action\"='CLOSE')=(\"State\"='CLOSED'))"));
            b.HasKey(x => new { x.TenantId, x.Kind, x.RecordId, x.Revision });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.Action).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(2000);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleId }).HasConstraintName("FK_CyberRevision_Rule").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.EvidenceJson).HasColumnType("text"); b.Property(x => x.AnswersJson).HasColumnType("text"); b.Property(x => x.DetailJson).HasColumnType("text");
        });
    }
}
