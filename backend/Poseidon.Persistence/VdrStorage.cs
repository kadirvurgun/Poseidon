using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// PS-VDR-AN-01 Phase 1 (VDR integration and manoeuvre review). Schema "vdr". Every row is tenant- and vessel-bound. Statements, tests, packages,
// samples, timeline entries and decided reviews are append-only; heads change only through the transitions VdrStorage.Guard allows.
// No row holds raw recording content, audio, a witness name or an incident narrative: a package is a digest, a size and an onboard reference.

// E01: the VDR profile of one vessel (one per vessel). Revision counts saved versions; every save also writes a VdrDeviceRevision.
public sealed class VdrDevice : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public long Revision { get; set; } = 1;
    public string DeviceStatus { get; set; } = VdrPolicy.Unknown;
    public string? StatusReason { get; set; }
    public DateOnly? StatusSourceDate { get; set; }
    public Guid? EquipmentId { get; set; }
    public string? Manufacturer { get; set; }
    public string? Model { get; set; }
    public string? SerialNo { get; set; }
    public DateOnly? InstalledOn { get; set; }
    public string? FileProfile { get; set; }
    public string? ProfileVersion { get; set; }
    public string ChannelsJson { get; set; } = "[]";
    public string? MaintenancePlanRef { get; set; }
    public string Applicability { get; set; } = VdrPolicy.ReviewRequired;
    public string? ApplicabilityBasis { get; set; }
    public string? ExemptionRef { get; set; }
    public Guid? ApplicabilityBy { get; set; }
    public DateTimeOffset? ApplicabilityAt { get; set; }
    public Guid SavedBy { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}
public sealed class VdrDeviceRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid DeviceId { get; set; }
    public long Revision { get; set; }
    public string ReasonCode { get; set; } = "SAVE";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// One open annual test task per device (T10). Recording a test closes it.
public sealed class VdrTestTask : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid DeviceId { get; set; }
    public string Period { get; set; } = "";
    public DateOnly? DueOn { get; set; }
    public string State { get; set; } = "OPEN";
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? ClosedByTestId { get; set; }
    public uint Version { get; set; }
}
// A declared annual performance test (SOLAS V/18.8). A report on file never means the test passed; a failed test asks for technical review.
public sealed class VdrAnnualTest : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid DeviceId { get; set; }
    public DateOnly TestedOn { get; set; }
    public string Result { get; set; } = VdrPolicy.TestUnknown;
    public string? Organisation { get; set; }
    public string? CertificateNo { get; set; }
    public string? EvidenceRef { get; set; }
    public string? ValidityBasis { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// E02: the preservation task of one case (safety event / near miss) and one source device. SourceKey is the device id or Guid.Empty.
public sealed class VdrPreservationTask : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid? DeviceId { get; set; }
    public Guid SourceKey { get; set; }
    public string State { get; set; } = VdrPolicy.Assessment;
    public Guid? AssigneeId { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public string? PolicyRef { get; set; }
    public int AttemptNo { get; set; } = 1;
    public Guid? PreviousTaskId { get; set; }
    public string OpenReason { get; set; } = "";
    public Guid OpenedBy { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    // The REPORT statement awaiting independent verification, if any.
    public Guid? PendingReportId { get; set; }
    public Guid? PendingReporterId { get; set; }
    public bool ExceptionReviewed { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class VdrTaskStatement : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public long Seq { get; set; }
    public string Kind { get; set; } = "";
    public string FromState { get; set; } = "";
    public string ToState { get; set; } = "";
    // The time the act took place as the person wrote it (with its offset) and its UTC instant.
    public string? OccurredAtSource { get; set; }
    public DateTimeOffset? OccurredAtUtc { get; set; }
    public string? Method { get; set; }
    public string? EvidenceRef { get; set; }
    public string? Reason { get; set; }
    public string? AlternativeSource { get; set; }
    public Guid? CorrectsId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// E03: one recording package as the board received it from the manufacturer tool. The raw package never leaves the vessel (LocalRef).
public sealed class VdrSourcePackage : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid DeviceId { get; set; }
    public string Sha256 { get; set; } = "";
    public string? SourceSha256 { get; set; }
    public string HashBasis { get; set; } = VdrPolicy.FirstReceipt;
    public long ByteCount { get; set; }
    public string ContentClass { get; set; } = VdrPolicy.UnknownContent;
    public string Format { get; set; } = "";
    public string? SourceVersion { get; set; }
    public string? RangeFrom { get; set; }
    public string? RangeTo { get; set; }
    public string ScanResult { get; set; } = "NOT_SCANNED";
    public string State { get; set; } = VdrPolicy.Queued;
    public string? ErrorCode { get; set; }
    public string LocalRef { get; set; } = "";
    public Guid ReceivedBy { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public uint Version { get; set; }
}
// A case may cite several packages and tug jobs; a package may serve several authorised cases. The sample rows are never copied per case.
public sealed class VdrCaseLink : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string Kind { get; set; } = "PACKAGE";
    public Guid TargetId { get; set; }
    public string Reason { get; set; } = "";
    public Guid LinkedBy { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
}
// A derived working copy with one approved mapping revision and the allowed (never audio) channels. Sealed copies are immutable.
public sealed class VdrDerivedCopy : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid PackageId { get; set; }
    public string MappingRevision { get; set; } = "";
    public string ChannelsJson { get; set; } = "[]";
    public string ConsentRef { get; set; } = "";
    public string State { get; set; } = "OPEN";
    public int ChunkCount { get; set; }
    public int SampleCount { get; set; }
    public int UnmappedCount { get; set; }
    public string? ContentHash { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SealedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class VdrCopyChunk : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid CopyId { get; set; }
    public int ChunkNo { get; set; }
    public string Hash { get; set; } = "";
    public int Count { get; set; }
    public int Unmapped { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
public sealed class VdrTimelineSample : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid CopyId { get; set; }
    public string Channel { get; set; } = "";
    public long Seq { get; set; }
    public string SourceTime { get; set; } = "";
    public int? OffsetMinutes { get; set; }
    public DateTimeOffset? Utc { get; set; }
    public decimal? ValueNumber { get; set; }
    public string? ValueText { get; set; }
    public string? Unit { get; set; }
    public string Quality { get; set; } = VdrPolicy.Measured;
}
// E04: what another source says about the case (tug log, master statement, job summary). A job summary never has a time.
public sealed class VdrTimelineEntry : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public string Source { get; set; } = VdrPolicy.OtherSource;
    public Guid? TugJobId { get; set; }
    public string? SourceTime { get; set; }
    public int? OffsetMinutes { get; set; }
    public DateTimeOffset? Utc { get; set; }
    public string TimeQuality { get; set; } = VdrPolicy.TimeUnknown;
    public string Observation { get; set; } = "";
    public decimal? ValueNumber { get; set; }
    public string? Unit { get; set; }
    public string? EvidenceRef { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// E05: one review version of a case. The content is fixed once submitted; a decision belongs to that version, a later source opens a new version.
public sealed class VdrReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public long Revision { get; set; } = 1;
    public Guid? PreviousId { get; set; }
    public string State { get; set; } = VdrPolicy.ReviewDraft;
    public string SourcesJson { get; set; } = "[]";
    public string TimeRuleJson { get; set; } = "[]";
    public string GapsJson { get; set; } = "[]";
    public string Observations { get; set; } = "";
    public string? Limitations { get; set; }
    public string Hash { get; set; } = "";
    public Guid AuthorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public Guid? ReviewerId { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public uint Version { get; set; }
}

internal static class VdrStorage
{
    private const string Schema = "vdr", Empty = "'00000000-0000-0000-0000-000000000000'::uuid";
    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(v => $"'{v}'"));

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<VdrDevice>(b =>
        {
            b.ToTable("Devices", Schema, t => t.HasCheckConstraint("CK_VdrDevice_Shape",
                $"\"Revision\">0 AND \"DeviceStatus\" IN ({In(VdrPolicy.DeviceStatuses)}) AND \"Applicability\" IN ({In(VdrPolicy.Applicability)}) AND " +
                "\"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApplicabilityBy\" IS NULL)=(\"ApplicabilityAt\" IS NULL) AND " +
                // An exemption carries its document; REVIEW_REQUIRED is the only state without a reasoned basis. A synthetic row never claims a decision.
                "(\"Applicability\"<>'DOCUMENTED_EXEMPTION' OR \"ExemptionRef\" IS NOT NULL) AND (\"Applicability\"='REVIEW_REQUIRED' OR \"ApplicabilityBasis\" IS NOT NULL AND \"ApplicabilityBy\" IS NOT NULL) AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"Applicability\"='REVIEW_REQUIRED')"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId }).IsUnique().HasDatabaseName("UX_VdrDevice_Vessel");
            b.Property(x => x.Version).IsRowVersion();
            b.Property(x => x.DeviceStatus).HasMaxLength(16); b.Property(x => x.StatusReason).HasMaxLength(VdrPolicy.MaxText); b.Property(x => x.Manufacturer).HasMaxLength(VdrPolicy.MaxName);
            b.Property(x => x.Model).HasMaxLength(VdrPolicy.MaxName); b.Property(x => x.SerialNo).HasMaxLength(100); b.Property(x => x.FileProfile).HasMaxLength(VdrPolicy.MaxName);
            b.Property(x => x.ProfileVersion).HasMaxLength(100); b.Property(x => x.ChannelsJson).HasColumnType("text"); b.Property(x => x.MaintenancePlanRef).HasMaxLength(VdrPolicy.MaxRef);
            b.Property(x => x.Applicability).HasMaxLength(24); b.Property(x => x.ApplicabilityBasis).HasMaxLength(VdrPolicy.MaxText); b.Property(x => x.ExemptionRef).HasMaxLength(VdrPolicy.MaxRef);
            b.Property(x => x.Provenance).HasMaxLength(32);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_VdrDevice_Vessel").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VdrDeviceRevision>(b =>
        {
            b.ToTable("DeviceRevisions", Schema, t => t.HasCheckConstraint("CK_VdrDeviceRevision_Shape", "\"Revision\">0 AND \"ReasonCode\" IN ('SAVE','APPLICABILITY')"));
            b.HasKey(x => new { x.TenantId, x.DeviceId, x.Revision });
            b.Property(x => x.ReasonCode).HasMaxLength(16); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64);
            b.HasOne<VdrDevice>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.DeviceId })
                .HasConstraintName("FK_VdrDeviceRevision_Device").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VdrTestTask>(b =>
        {
            b.ToTable("TestTasks", Schema, t => t.HasCheckConstraint("CK_VdrTestTask_Shape", "\"State\" IN ('OPEN','DONE','CANCELLED') AND (\"State\"='DONE')=(\"ClosedByTestId\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.DeviceId }).IsUnique().HasFilter("\"State\" = 'OPEN'").HasDatabaseName("UX_VdrTestTask_Open");
            b.Property(x => x.Period).HasMaxLength(32); b.Property(x => x.State).HasMaxLength(16);
            Device(b, "FK_VdrTestTask_Device");
        });
        model.Entity<VdrAnnualTest>(b =>
        {
            b.ToTable("AnnualTests", Schema, t => t.HasCheckConstraint("CK_VdrAnnualTest_Shape",
                $"\"Result\" IN ({In(VdrPolicy.TestResults)}) AND ((\"CertificateNo\" IS NULL)=(\"EvidenceRef\" IS NULL) AND (\"EvidenceRef\" IS NULL)=(\"ValidityBasis\" IS NULL))"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.DeviceId, x.TestedOn }).HasDatabaseName("IX_VdrAnnualTest_Device");
            b.Property(x => x.Result).HasMaxLength(16); b.Property(x => x.Organisation).HasMaxLength(VdrPolicy.MaxName); b.Property(x => x.CertificateNo).HasMaxLength(100);
            b.Property(x => x.EvidenceRef).HasMaxLength(VdrPolicy.MaxRef); b.Property(x => x.ValidityBasis).HasMaxLength(VdrPolicy.MaxText);
            Device(b, "FK_VdrAnnualTest_Device");
        });
        model.Entity<VdrPreservationTask>(b =>
        {
            b.ToTable("PreservationTasks", Schema, t => t.HasCheckConstraint("CK_VdrPreservationTask_Shape",
                $"\"Revision\">0 AND \"AttemptNo\">0 AND \"State\" IN ({In(VdrPolicy.TaskStates)}) AND \"CaseId\"<>{Empty} AND " +
                "(\"DeviceId\" IS NULL AND \"SourceKey\"=" + Empty + " OR \"DeviceId\"=\"SourceKey\") AND " +
                "(\"State\"='CONFIRMATION_REPORTED')=(\"PendingReportId\" IS NOT NULL) AND (\"PendingReportId\" IS NULL)=(\"PendingReporterId\" IS NULL) AND " +
                "(\"AttemptNo\"=1)=(\"PreviousTaskId\" IS NULL) AND (NOT \"ExceptionReviewed\" OR \"State\"='NOT_PRESERVED')"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            // One open task per case and source (G03).
            b.HasIndex(x => new { x.TenantId, x.CaseId, x.SourceKey }).IsUnique().HasFilter("\"State\" IN ('ASSESSMENT','AWAITING_CONFIRMATION','CONFIRMATION_REPORTED')").HasDatabaseName("UX_VdrPreservationTask_Open");
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.State }).HasDatabaseName("IX_VdrPreservationTask_State");
            b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.PolicyRef).HasMaxLength(VdrPolicy.MaxRef); b.Property(x => x.OpenReason).HasMaxLength(VdrPolicy.MaxText);
            b.HasOne<SafetyEvent>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.CaseId })
                .HasConstraintName("FK_VdrPreservationTask_Case").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VdrTaskStatement>(b =>
        {
            b.ToTable("TaskStatements", Schema, t => t.HasCheckConstraint("CK_VdrTaskStatement_Shape",
                $"\"Seq\">0 AND \"Kind\" IN ({In(VdrPolicy.StatementKinds)}) AND \"FromState\" IN ({In(VdrPolicy.TaskStates)}) AND \"ToState\" IN ({In(VdrPolicy.TaskStates)}) AND " +
                $"(\"Method\" IS NULL OR \"Method\" IN ({In(VdrPolicy.Methods)})) AND \"ActorId\"<>{Empty} AND " +
                // A report names who, when (with its zone) and how, and points at evidence (G03 table, "Teyit bildirildi").
                "(\"Kind\"<>'REPORT' OR \"OccurredAtSource\" IS NOT NULL AND \"OccurredAtUtc\" IS NOT NULL AND \"Method\" IS NOT NULL AND \"EvidenceRef\" IS NOT NULL) AND " +
                "(\"Kind\" NOT IN ('RETURN','NOT_PRESERVED','NOT_APPLICABLE','EXCEPTION_REVIEW') OR length(\"Reason\")>=10) AND " +
                "(\"Kind\"<>'NOT_PRESERVED' OR \"AlternativeSource\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.TaskId, x.Seq }).IsUnique().HasDatabaseName("UX_VdrTaskStatement_Seq");
            b.Property(x => x.Kind).HasMaxLength(24); b.Property(x => x.FromState).HasMaxLength(32); b.Property(x => x.ToState).HasMaxLength(32);
            b.Property(x => x.OccurredAtSource).HasMaxLength(40); b.Property(x => x.Method).HasMaxLength(40); b.Property(x => x.EvidenceRef).HasMaxLength(VdrPolicy.MaxRef);
            b.Property(x => x.Reason).HasMaxLength(VdrPolicy.MaxText); b.Property(x => x.AlternativeSource).HasMaxLength(VdrPolicy.MaxText);
            b.HasOne<VdrPreservationTask>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.TaskId })
                .HasConstraintName("FK_VdrTaskStatement_Task").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VdrSourcePackage>(b =>
        {
            b.ToTable("SourcePackages", Schema, t => t.HasCheckConstraint("CK_VdrSourcePackage_Shape",
                $"\"ByteCount\">0 AND \"ByteCount\"<={VdrPolicy.MaxPackageBytes} AND length(\"Sha256\")=64 AND (\"SourceSha256\" IS NULL OR length(\"SourceSha256\")=64) AND " +
                $"\"ContentClass\" IN ({In(VdrPolicy.ContentClasses)}) AND \"State\" IN ({In(VdrPolicy.PackageStates)}) AND \"HashBasis\" IN ({In(VdrPolicy.HashBases)}) AND " +
                $"\"ScanResult\" IN ({In(VdrPolicy.ScanResults)}) AND (\"HashBasis\"='HASH_MISMATCH')<=(\"State\"='QUARANTINED') AND (\"HashBasis\"='FIRST_RECEIPT')=(\"SourceSha256\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            // Uniqueness: company, source device and package digest (G06).
            b.HasIndex(x => new { x.TenantId, x.DeviceId, x.Sha256 }).IsUnique().HasDatabaseName("UX_VdrSourcePackage_Digest");
            b.Property(x => x.Sha256).HasMaxLength(64); b.Property(x => x.SourceSha256).HasMaxLength(64); b.Property(x => x.HashBasis).HasMaxLength(16);
            b.Property(x => x.ContentClass).HasMaxLength(16); b.Property(x => x.Format).HasMaxLength(64); b.Property(x => x.SourceVersion).HasMaxLength(100);
            b.Property(x => x.RangeFrom).HasMaxLength(40); b.Property(x => x.RangeTo).HasMaxLength(40); b.Property(x => x.ScanResult).HasMaxLength(16);
            b.Property(x => x.State).HasMaxLength(20); b.Property(x => x.ErrorCode).HasMaxLength(32); b.Property(x => x.LocalRef).HasMaxLength(VdrPolicy.MaxRef);
            Device(b, "FK_VdrSourcePackage_Device");
        });
        model.Entity<VdrCaseLink>(b =>
        {
            b.ToTable("CaseLinks", Schema, t => t.HasCheckConstraint("CK_VdrCaseLink_Shape", $"\"Kind\" IN ('PACKAGE','TUG_JOB') AND length(\"Reason\")>=10 AND \"TargetId\"<>{Empty}"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.CaseId, x.Kind, x.TargetId }).IsUnique().HasDatabaseName("UX_VdrCaseLink_Target");
            b.HasIndex(x => new { x.TenantId, x.TargetId }).HasDatabaseName("IX_VdrCaseLink_TargetId");
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(VdrPolicy.MaxText);
            b.HasOne<SafetyEvent>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.CaseId })
                .HasConstraintName("FK_VdrCaseLink_Case").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VdrDerivedCopy>(b =>
        {
            b.ToTable("DerivedCopies", Schema, t => t.HasCheckConstraint("CK_VdrDerivedCopy_Shape",
                "\"State\" IN ('OPEN','SEALED') AND \"ChunkCount\">=0 AND \"SampleCount\">=0 AND \"UnmappedCount\">=0 AND length(\"ConsentRef\")>0 AND " +
                "(\"State\"='SEALED')=(\"SealedAt\" IS NOT NULL) AND (\"State\"='SEALED')=(\"ContentHash\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            // Another approved mapping is another derived version; the first copy stays as it was (T16).
            b.HasIndex(x => new { x.TenantId, x.PackageId, x.MappingRevision }).IsUnique().HasDatabaseName("UX_VdrDerivedCopy_Mapping");
            b.Property(x => x.MappingRevision).HasMaxLength(100); b.Property(x => x.ChannelsJson).HasColumnType("text"); b.Property(x => x.ConsentRef).HasMaxLength(VdrPolicy.MaxRef);
            b.Property(x => x.State).HasMaxLength(8); b.Property(x => x.ContentHash).HasMaxLength(64);
            b.HasOne<VdrSourcePackage>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.PackageId })
                .HasConstraintName("FK_VdrDerivedCopy_Package").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VdrCopyChunk>(b =>
        {
            b.ToTable("CopyChunks", Schema, t => t.HasCheckConstraint("CK_VdrCopyChunk_Shape", $"\"ChunkNo\">0 AND \"ChunkNo\"<={VdrPolicy.MaxChunks} AND \"Count\">=0 AND \"Unmapped\">=0 AND length(\"Hash\")=64"));
            b.HasKey(x => new { x.TenantId, x.CopyId, x.ChunkNo }); b.Property(x => x.Hash).HasMaxLength(64);
            Copy(b, "FK_VdrCopyChunk_Copy");
        });
        model.Entity<VdrTimelineSample>(b =>
        {
            b.ToTable("TimelineSamples", Schema, t => t.HasCheckConstraint("CK_VdrTimelineSample_Shape",
                $"\"Seq\">0 AND \"Channel\" IN ({In(VdrPolicy.Channels.Except(VdrPolicy.ReferenceOnlyChannels))}) AND \"Quality\" IN ({In(VdrPolicy.Qualities)}) AND " +
                // A missing or undefined value is empty, never zero; a UTC instant exists only with a known offset.
                "(\"Quality\" NOT IN ('MISSING','UNDEFINED') OR \"ValueNumber\" IS NULL AND \"ValueText\" IS NULL) AND (\"Utc\" IS NULL)=(\"OffsetMinutes\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.CopyId, x.Channel, x.Seq });
            b.HasIndex(x => new { x.TenantId, x.CopyId, x.Utc }).HasDatabaseName("IX_VdrTimelineSample_Utc");
            b.Property(x => x.Channel).HasMaxLength(32); b.Property(x => x.SourceTime).HasMaxLength(40); b.Property(x => x.ValueNumber).HasPrecision(18, 6);
            b.Property(x => x.ValueText).HasMaxLength(200); b.Property(x => x.Unit).HasMaxLength(16); b.Property(x => x.Quality).HasMaxLength(16);
            Copy(b, "FK_VdrTimelineSample_Copy");
        });
        model.Entity<VdrTimelineEntry>(b =>
        {
            b.ToTable("TimelineEntries", Schema, t => t.HasCheckConstraint("CK_VdrTimelineEntry_Shape",
                $"\"Source\" IN ({In(VdrPolicy.EntrySources)}) AND \"TimeQuality\" IN ({In(VdrPolicy.TimeQualities)}) AND length(\"Observation\")>0 AND " +
                "(\"TimeQuality\"='UNKNOWN')=(\"SourceTime\" IS NULL) AND (\"Utc\" IS NULL)=(\"OffsetMinutes\" IS NULL) AND (\"Source\"<>'JOB_SUMMARY' OR \"SourceTime\" IS NULL) AND " +
                "(\"Source\" NOT IN ('TUG_LOG','JOB_SUMMARY') OR \"TugJobId\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.CaseId, x.Utc }).HasDatabaseName("IX_VdrTimelineEntry_Case");
            b.Property(x => x.Source).HasMaxLength(24); b.Property(x => x.SourceTime).HasMaxLength(40); b.Property(x => x.TimeQuality).HasMaxLength(16);
            b.Property(x => x.Observation).HasMaxLength(1000); b.Property(x => x.ValueNumber).HasPrecision(18, 6); b.Property(x => x.Unit).HasMaxLength(16); b.Property(x => x.EvidenceRef).HasMaxLength(VdrPolicy.MaxRef);
            b.HasOne<SafetyEvent>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.CaseId })
                .HasConstraintName("FK_VdrTimelineEntry_Case").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VdrReview>(b =>
        {
            b.ToTable("Reviews", Schema, t => t.HasCheckConstraint("CK_VdrReview_Shape",
                $"\"Revision\">0 AND \"State\" IN ({In(VdrPolicy.ReviewStates)}) AND length(\"Observations\")>0 AND length(\"Hash\")=64 AND " +
                "(\"State\"='DRAFT')=(\"SubmittedAt\" IS NULL) AND (\"State\" IN ('VERIFIED','RETURNED'))=(\"ReviewerId\" IS NOT NULL) AND (\"ReviewerId\" IS NULL)=(\"DecidedAt\" IS NULL) AND " +
                "(\"ReviewerId\" IS NULL)=(\"DecisionReason\" IS NULL) AND (\"ReviewerId\" IS NULL OR \"ReviewerId\"<>\"AuthorId\") AND (\"Revision\"=1)=(\"PreviousId\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.CaseId, x.Revision }).IsUnique().HasDatabaseName("UX_VdrReview_Revision");
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.SourcesJson).HasColumnType("text"); b.Property(x => x.TimeRuleJson).HasColumnType("text"); b.Property(x => x.GapsJson).HasColumnType("text");
            b.Property(x => x.Observations).HasMaxLength(20000); b.Property(x => x.Limitations).HasMaxLength(VdrPolicy.MaxText); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.DecisionReason).HasMaxLength(VdrPolicy.MaxText);
            b.HasOne<SafetyEvent>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey(x => new { x.TenantId, x.VesselId, x.CaseId })
                .HasConstraintName("FK_VdrReview_Case").OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void Device<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> b, string name) where T : class
    {
        b.HasOne<VdrDevice>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey("TenantId", "VesselId", "DeviceId").HasConstraintName(name).OnDelete(DeleteBehavior.Restrict);
    }
    private static void Copy<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> b, string name) where T : class
    {
        b.HasOne<VdrDerivedCopy>().WithMany().HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasForeignKey("TenantId", "VesselId", "CopyId").HasConstraintName(name).OnDelete(DeleteBehavior.Restrict);
    }

    private static readonly string[] DeviceChanges = ["Revision", "DeviceStatus", "StatusReason", "StatusSourceDate", "EquipmentId", "Manufacturer", "Model", "SerialNo", "InstalledOn",
        "FileProfile", "ProfileVersion", "ChannelsJson", "MaintenancePlanRef", "SavedBy", "SavedAt", "Provenance", "Applicability", "ApplicabilityBasis", "ExemptionRef", "ApplicabilityBy", "ApplicabilityAt"];
    private static readonly string[] TaskChanges = ["State", "PendingReportId", "PendingReporterId", "ExceptionReviewed", "Revision", "DeviceId", "SourceKey"];

    // Called before the audit projection; the CHECK constraints are the second line.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var e in changes)
        {
            switch (e.Entity)
            {
                case VdrDevice or VdrTestTask or VdrPreservationTask or VdrSourcePackage or VdrDerivedCopy or VdrReview when e.State == EntityState.Deleted:
                case VdrDeviceRevision or VdrAnnualTest or VdrTaskStatement or VdrCaseLink or VdrCopyChunk or VdrTimelineSample or VdrTimelineEntry when e.State != EntityState.Added:
                    throw new InvalidOperationException("VDR statements, tests, links, samples and entries are append-only; heads are never deleted.");
                case VdrDevice when e.State == EntityState.Modified:
                    if (Others(e, DeviceChanges) || (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1)
                        throw new InvalidOperationException("A VDR profile change is a new revision.");
                    break;
                case VdrTestTask when e.State == EntityState.Modified:
                    if ((string)e.Property("State").OriginalValue! != "OPEN" || Others(e, ["State", "ClosedByTestId"])) throw new InvalidOperationException("Only an open test task closes.");
                    break;
                case VdrPreservationTask t when e.State == EntityState.Modified:
                    var before = (string)e.Property("State").OriginalValue!;
                    if (Others(e, TaskChanges) || (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1 ||
                        !VdrPolicy.IsOpen(before) && !(before == VdrPolicy.NotPreserved && t.State == VdrPolicy.NotPreserved) ||
                        e.Property("DeviceId").IsModified && e.Property("DeviceId").OriginalValue != null)
                        throw new InvalidOperationException("A finished preservation task is kept as it ended; a later finding opens a new attempt.");
                    break;
                case VdrSourcePackage when e.State == EntityState.Modified:
                    // Only a package still being checked changes, and only its check outcome.
                    // Only a package still being checked gets its check outcome, and an UNKNOWN content class its class, once.
                    var checking = (string)e.Property("State").OriginalValue! is VdrPolicy.Queued or VdrPolicy.Verifying;
                    var classifying = e.Property("ContentClass").IsModified && (string)e.Property("ContentClass").OriginalValue! == VdrPolicy.UnknownContent;
                    if (Others(e, ["State", "ScanResult", "ErrorCode", "ContentClass"]) || e.Property("ContentClass").IsModified && !classifying ||
                        (e.Property("State").IsModified || e.Property("ScanResult").IsModified || e.Property("ErrorCode").IsModified) && !checking)
                        throw new InvalidOperationException("A received package is immutable.");
                    break;
                case VdrDerivedCopy when e.State == EntityState.Modified:
                    if ((string)e.Property("State").OriginalValue! != "OPEN" || Others(e, ["State", "ChunkCount", "SampleCount", "UnmappedCount", "ContentHash", "SealedAt"]))
                        throw new InvalidOperationException("A sealed derived copy is immutable.");
                    break;
                case VdrReview when e.State == EntityState.Modified:
                    var was = (string)e.Property("State").OriginalValue!;
                    var allowed = was == VdrPolicy.ReviewDraft ? new[] { "SourcesJson", "TimeRuleJson", "GapsJson", "Observations", "Limitations", "Hash", "State", "SubmittedAt" }
                        : was == VdrPolicy.ReviewSubmitted ? ["State", "ReviewerId", "DecidedAt", "DecisionReason"] : [];
                    if (allowed.Length == 0 || Others(e, allowed)) throw new InvalidOperationException("A submitted review keeps its content; a decided review is immutable.");
                    break;
            }
        }
        static bool Others(EntityEntry e, string[] allowed) => e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name));
    }
}

internal sealed partial record AuditMetadata
{
    // PS-VDR-AN-01 G18: closed codes, counts and references only. Reasons, observations, evidence references, onboard locations, digests,
    // device serial numbers and sample values are withheld; no witness or reporter identity exists in these rows.
    private static readonly string[] CopyStates = ["OPEN", "SEALED"];
    private static AuditMetadata? VdrProjection(EntityEntry entry)
    {
        string? BeforeState(string property, params string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        // Rows without a revision column carry their lifecycle step (1-based position in the closed state list) as before/after
        // evidence, the same pattern as WorkflowTask; insert-only rows are step 1.
        long Step(string? state, string[] states) => Array.IndexOf(states, state) + 1 is var i and > 0 ? i : 1;
        long? BeforeStep(string property, string[] states) => entry.State == EntityState.Added ? null : Step((string?)entry.Property(property).OriginalValue, states);
        return entry.Entity switch
        {
            VdrDevice d => new(d.VesselId, d.Id, "VdrDevice", Before("Revision"), d.Revision, Fields(
                Field("DeviceStatus", BeforeState("DeviceStatus", VdrPolicy.DeviceStatuses), Closed(d.DeviceStatus, VdrPolicy.DeviceStatuses)),
                Field("Applicability", BeforeState("Applicability", VdrPolicy.Applicability), Closed(d.Applicability, VdrPolicy.Applicability)),
                Field("Profile", null, null, "ValuesWithheld"))),
            VdrDeviceRevision r => new(r.VesselId, r.DeviceId, "VdrDeviceRevision", null, r.Revision, Fields(
                Field("ReasonCode", null, Closed(r.ReasonCode, "SAVE", "APPLICABILITY")), Field("ContentJson", null, null, "RevisionReference"))),
            VdrTestTask t => new(t.VesselId, t.Id, "VdrTestTask", BeforeStep("State", VdrPolicy.TestTaskStates), Step(t.State, VdrPolicy.TestTaskStates), Fields(Field("State", BeforeState("State", VdrPolicy.TestTaskStates), Closed(t.State, VdrPolicy.TestTaskStates)))),
            VdrAnnualTest t => new(t.VesselId, t.Id, "VdrAnnualTest", null, 1, Fields(
                Field("Result", null, Closed(t.Result, VdrPolicy.TestResults)), Field("Certificate", null, Closed(VdrPolicy.CertificateState(t.CertificateNo, t.EvidenceRef), VdrPolicy.CertificateMissing, VdrPolicy.CertificateDeclared)))),
            VdrPreservationTask t => new(t.VesselId, t.Id, "VdrPreservationTask", Before("Revision"), t.Revision, Fields(
                Field("State", BeforeState("State", VdrPolicy.TaskStates), Closed(t.State, VdrPolicy.TaskStates)), Field("AttemptNo", null, Number(t.AttemptNo)), Field("Case", null, "OwnerReference"))),
            VdrTaskStatement s => new(s.VesselId, s.TaskId, "VdrTaskStatement", null, s.Seq, Fields(
                Field("Kind", null, Closed(s.Kind, VdrPolicy.StatementKinds)), Field("ToState", null, Closed(s.ToState, VdrPolicy.TaskStates)),
                Field("Reason", null, null, "ValuesWithheld"), Field("EvidenceRef", null, null, "ValuesWithheld"))),
            VdrSourcePackage p => new(p.VesselId, p.Id, "VdrSourcePackage", BeforeStep("State", VdrPolicy.PackageStates), Step(p.State, VdrPolicy.PackageStates), Fields(
                Field("State", BeforeState("State", VdrPolicy.PackageStates), Closed(p.State, VdrPolicy.PackageStates)), Field("ContentClass", null, Closed(p.ContentClass, VdrPolicy.ContentClasses)),
                Field("HashBasis", null, Closed(p.HashBasis, VdrPolicy.HashBases)), Field("Digest", null, null, "ValuesWithheld"), Field("LocalRef", null, null, "ValuesWithheld"))),
            VdrCaseLink l => new(l.VesselId, l.CaseId, "VdrCaseLink", null, 1, Fields(Field("Kind", null, Closed(l.Kind, "PACKAGE", "TUG_JOB")), Field("Reason", null, null, "ValuesWithheld"))),
            VdrDerivedCopy c => new(c.VesselId, c.Id, "VdrDerivedCopy", BeforeStep("State", CopyStates), Step(c.State, CopyStates), Fields(
                Field("State", BeforeState("State", "OPEN", "SEALED"), Closed(c.State, "OPEN", "SEALED")), Field("SampleCount", null, Number(c.SampleCount)), Field("ConsentRef", null, null, "ValuesWithheld"))),
            VdrCopyChunk k => new(k.VesselId, k.CopyId, "VdrCopyChunk", null, k.ChunkNo, Fields(Field("Count", null, Number(k.Count)))),
            VdrTimelineSample s => new(s.VesselId, s.CopyId, "VdrTimelineSample", null, s.Seq, Fields(Field("Quality", null, Closed(s.Quality, VdrPolicy.Qualities)), Field("Value", null, null, "ValuesWithheld"))),
            VdrTimelineEntry x => new(x.VesselId, x.CaseId, "VdrTimelineEntry", null, 1, Fields(
                Field("Source", null, Closed(x.Source, VdrPolicy.EntrySources)), Field("TimeQuality", null, Closed(x.TimeQuality, VdrPolicy.TimeQualities)), Field("Observation", null, null, "ValuesWithheld"))),
            VdrReview r => new(r.VesselId, r.Id, "VdrReview", Before("Revision"), r.Revision, Fields(
                Field("State", BeforeState("State", VdrPolicy.ReviewStates), Closed(r.State, VdrPolicy.ReviewStates)), Field("Content", null, null, "RevisionReference"))),
            // G22 phases 2-3 setting: tenant configuration; the switches are closed values, the consent reference and reasons are withheld.
            VdrSetting s => new(null, s.Id, "VdrSetting", entry.State == EntityState.Added ? null : s.Revision, s.Revision, Fields(
                Field("Revision", null, Number(s.Revision)),
                Field("State", BeforeState("State", OfflinePolicySettingsPolicy.States), Closed(s.State, OfflinePolicySettingsPolicy.States)),
                Field("ContentJson", null, null, "RevisionReference"), Field("Reason", null, null, "ValuesWithheld"))),
            // Phase 2 intake: lifecycle step as before/after evidence; digests, onboard location and the decision note are withheld.
            VdrIntake i => new(i.VesselId, i.Id, "VdrIntake", BeforeStep("State", VdrPolicy.IntakeStates), Step(i.State, VdrPolicy.IntakeStates), Fields(
                Field("State", BeforeState("State", VdrPolicy.IntakeStates), Closed(i.State, VdrPolicy.IntakeStates)),
                Field("ErrorCode", null, i.ErrorCode == null ? null : Closed(i.ErrorCode, VdrPolicy.IntakeErrors)), Field("SampleCount", null, Number(i.SampleCount)),
                Field("ExcludedCount", null, Number(i.ExcludedCount)), Field("Digest", null, null, "ValuesWithheld"), Field("LocalRef", null, null, "ValuesWithheld"))),
            _ => null
        };
    }
}
