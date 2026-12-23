using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VdrPhase1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "vdr");

            migrationBuilder.CreateTable(
                name: "CaseLinks",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    LinkedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CaseLinks", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrCaseLink_Shape", "\"Kind\" IN ('PACKAGE','TUG_JOB') AND length(\"Reason\")>=10 AND \"TargetId\"<>'00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_VdrCaseLink_Case",
                        columns: x => new { x.TenantId, x.VesselId, x.CaseId },
                        principalSchema: "hse",
                        principalTable: "SafetyEvents",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Devices",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    DeviceStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StatusReason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    StatusSourceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EquipmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Manufacturer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SerialNo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    InstalledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    FileProfile = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ProfileVersion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ChannelsJson = table.Column<string>(type: "text", nullable: false),
                    MaintenancePlanRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Applicability = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ApplicabilityBasis = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ExemptionRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ApplicabilityBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApplicabilityAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SavedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Devices_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_VdrDevice_Shape", "\"Revision\">0 AND \"DeviceStatus\" IN ('VDR','S_VDR','NONE','UNKNOWN') AND \"Applicability\" IN ('REQUIRED','OUT_OF_SCOPE','DOCUMENTED_EXEMPTION','REVIEW_REQUIRED') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApplicabilityBy\" IS NULL)=(\"ApplicabilityAt\" IS NULL) AND (\"Applicability\"<>'DOCUMENTED_EXEMPTION' OR \"ExemptionRef\" IS NOT NULL) AND (\"Applicability\"='REVIEW_REQUIRED' OR \"ApplicabilityBasis\" IS NOT NULL AND \"ApplicabilityBy\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"Applicability\"='REVIEW_REQUIRED')");
                    table.ForeignKey(
                        name: "FK_VdrDevice_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PreservationTasks",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceKey = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AssigneeId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PolicyRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AttemptNo = table.Column<int>(type: "integer", nullable: false),
                    PreviousTaskId = table.Column<Guid>(type: "uuid", nullable: true),
                    OpenReason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    OpenedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PendingReportId = table.Column<Guid>(type: "uuid", nullable: true),
                    PendingReporterId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExceptionReviewed = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PreservationTasks", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PreservationTasks_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_VdrPreservationTask_Shape", "\"Revision\">0 AND \"AttemptNo\">0 AND \"State\" IN ('ASSESSMENT','AWAITING_CONFIRMATION','CONFIRMATION_REPORTED','CONFIRMATION_VERIFIED','NOT_PRESERVED','NOT_APPLICABLE') AND \"CaseId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND (\"DeviceId\" IS NULL AND \"SourceKey\"='00000000-0000-0000-0000-000000000000'::uuid OR \"DeviceId\"=\"SourceKey\") AND (\"State\"='CONFIRMATION_REPORTED')=(\"PendingReportId\" IS NOT NULL) AND (\"PendingReportId\" IS NULL)=(\"PendingReporterId\" IS NULL) AND (\"AttemptNo\"=1)=(\"PreviousTaskId\" IS NULL) AND (NOT \"ExceptionReviewed\" OR \"State\"='NOT_PRESERVED')");
                    table.ForeignKey(
                        name: "FK_VdrPreservationTask_Case",
                        columns: x => new { x.TenantId, x.VesselId, x.CaseId },
                        principalSchema: "hse",
                        principalTable: "SafetyEvents",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reviews",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    PreviousId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourcesJson = table.Column<string>(type: "text", nullable: false),
                    TimeRuleJson = table.Column<string>(type: "text", nullable: false),
                    GapsJson = table.Column<string>(type: "text", nullable: false),
                    Observations = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    Limitations = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reviews1", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrReview_Shape", "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','VERIFIED','RETURNED') AND length(\"Observations\")>0 AND length(\"Hash\")=64 AND (\"State\"='DRAFT')=(\"SubmittedAt\" IS NULL) AND (\"State\" IN ('VERIFIED','RETURNED'))=(\"ReviewerId\" IS NOT NULL) AND (\"ReviewerId\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"ReviewerId\" IS NULL)=(\"DecisionReason\" IS NULL) AND (\"ReviewerId\" IS NULL OR \"ReviewerId\"<>\"AuthorId\") AND (\"Revision\"=1)=(\"PreviousId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_VdrReview_Case",
                        columns: x => new { x.TenantId, x.VesselId, x.CaseId },
                        principalSchema: "hse",
                        principalTable: "SafetyEvents",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TimelineEntries",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    TugJobId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceTime = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    OffsetMinutes = table.Column<int>(type: "integer", nullable: true),
                    Utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TimeQuality = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Observation = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ValueNumber = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    EvidenceRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimelineEntries", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrTimelineEntry_Shape", "\"Source\" IN ('TUG_LOG','MASTER_STATEMENT','JOB_SUMMARY','WITNESS_STATEMENT','OTHER') AND \"TimeQuality\" IN ('EXACT','APPROXIMATE','UNKNOWN') AND length(\"Observation\")>0 AND (\"TimeQuality\"='UNKNOWN')=(\"SourceTime\" IS NULL) AND (\"Utc\" IS NULL)=(\"OffsetMinutes\" IS NULL) AND (\"Source\"<>'JOB_SUMMARY' OR \"SourceTime\" IS NULL) AND (\"Source\" NOT IN ('TUG_LOG','JOB_SUMMARY') OR \"TugJobId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_VdrTimelineEntry_Case",
                        columns: x => new { x.TenantId, x.VesselId, x.CaseId },
                        principalSchema: "hse",
                        principalTable: "SafetyEvents",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AnnualTests",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    TestedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Organisation = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CertificateNo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EvidenceRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ValidityBasis = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnnualTests", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrAnnualTest_Shape", "\"Result\" IN ('PASSED','FAILED','UNKNOWN') AND ((\"CertificateNo\" IS NULL)=(\"EvidenceRef\" IS NULL) AND (\"EvidenceRef\" IS NULL)=(\"ValidityBasis\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_VdrAnnualTest_Device",
                        columns: x => new { x.TenantId, x.VesselId, x.DeviceId },
                        principalSchema: "vdr",
                        principalTable: "Devices",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeviceRevisions",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceRevisions", x => new { x.TenantId, x.DeviceId, x.Revision });
                    table.CheckConstraint("CK_VdrDeviceRevision_Shape", "\"Revision\">0 AND \"ReasonCode\" IN ('SAVE','APPLICABILITY')");
                    table.ForeignKey(
                        name: "FK_VdrDeviceRevision_Device",
                        columns: x => new { x.TenantId, x.VesselId, x.DeviceId },
                        principalSchema: "vdr",
                        principalTable: "Devices",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SourcePackages",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    HashBasis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ByteCount = table.Column<long>(type: "bigint", nullable: false),
                    ContentClass = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Format = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceVersion = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RangeFrom = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    RangeTo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ScanResult = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    LocalRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ReceivedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourcePackages", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_SourcePackages_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_VdrSourcePackage_Shape", "\"ByteCount\">0 AND \"ByteCount\"<=68719476736 AND length(\"Sha256\")=64 AND (\"SourceSha256\" IS NULL OR length(\"SourceSha256\")=64) AND \"ContentClass\" IN ('AUDIO','NO_AUDIO','UNKNOWN') AND \"State\" IN ('QUEUED','VERIFYING','QUARANTINED','READY_FOR_REVIEW','REFERENCE_ONLY') AND \"HashBasis\" IN ('SOURCE_MATCHED','FIRST_RECEIPT','HASH_MISMATCH') AND \"ScanResult\" IN ('CLEAN','INFECTED','NOT_SCANNED','SCAN_FAILED') AND (\"HashBasis\"='HASH_MISMATCH')<=(\"State\"='QUARANTINED') AND (\"HashBasis\"='FIRST_RECEIPT')=(\"SourceSha256\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_VdrSourcePackage_Device",
                        columns: x => new { x.TenantId, x.VesselId, x.DeviceId },
                        principalSchema: "vdr",
                        principalTable: "Devices",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TestTasks",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedByTestId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestTasks", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrTestTask_Shape", "\"State\" IN ('OPEN','DONE','CANCELLED') AND (\"State\"='DONE')=(\"ClosedByTestId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_VdrTestTask_Device",
                        columns: x => new { x.TenantId, x.VesselId, x.DeviceId },
                        principalSchema: "vdr",
                        principalTable: "Devices",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaskStatements",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    TaskId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    FromState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ToState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OccurredAtSource = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Method = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    EvidenceRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Reason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    AlternativeSource = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CorrectsId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskStatements", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrTaskStatement_Shape", "\"Seq\">0 AND \"Kind\" IN ('CONFIRM_NEED','REPORT','VERIFY','RETURN','NOT_PRESERVED','NOT_APPLICABLE','EXCEPTION_REVIEW') AND \"FromState\" IN ('ASSESSMENT','AWAITING_CONFIRMATION','CONFIRMATION_REPORTED','CONFIRMATION_VERIFIED','NOT_PRESERVED','NOT_APPLICABLE') AND \"ToState\" IN ('ASSESSMENT','AWAITING_CONFIRMATION','CONFIRMATION_REPORTED','CONFIRMATION_VERIFIED','NOT_PRESERVED','NOT_APPLICABLE') AND (\"Method\" IS NULL OR \"Method\" IN ('MANUFACTURER_SAVE_FUNCTION','REMOVABLE_MEDIA_COPY','LONG_TERM_MEDIUM_RETAINED','POWER_KEPT_PER_PROCEDURE','OTHER')) AND \"ActorId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND (\"Kind\"<>'REPORT' OR \"OccurredAtSource\" IS NOT NULL AND \"OccurredAtUtc\" IS NOT NULL AND \"Method\" IS NOT NULL AND \"EvidenceRef\" IS NOT NULL) AND (\"Kind\" NOT IN ('RETURN','NOT_PRESERVED','NOT_APPLICABLE','EXCEPTION_REVIEW') OR length(\"Reason\")>=10) AND (\"Kind\"<>'NOT_PRESERVED' OR \"AlternativeSource\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_VdrTaskStatement_Task",
                        columns: x => new { x.TenantId, x.VesselId, x.TaskId },
                        principalSchema: "vdr",
                        principalTable: "PreservationTasks",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DerivedCopies",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PackageId = table.Column<Guid>(type: "uuid", nullable: false),
                    MappingRevision = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ChannelsJson = table.Column<string>(type: "text", nullable: false),
                    ConsentRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    State = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    ChunkCount = table.Column<int>(type: "integer", nullable: false),
                    SampleCount = table.Column<int>(type: "integer", nullable: false),
                    UnmappedCount = table.Column<int>(type: "integer", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SealedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DerivedCopies", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_DerivedCopies_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_VdrDerivedCopy_Shape", "\"State\" IN ('OPEN','SEALED') AND \"ChunkCount\">=0 AND \"SampleCount\">=0 AND \"UnmappedCount\">=0 AND length(\"ConsentRef\")>0 AND (\"State\"='SEALED')=(\"SealedAt\" IS NOT NULL) AND (\"State\"='SEALED')=(\"ContentHash\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_VdrDerivedCopy_Package",
                        columns: x => new { x.TenantId, x.VesselId, x.PackageId },
                        principalSchema: "vdr",
                        principalTable: "SourcePackages",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CopyChunks",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CopyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChunkNo = table.Column<int>(type: "integer", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false),
                    Unmapped = table.Column<int>(type: "integer", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CopyChunks", x => new { x.TenantId, x.CopyId, x.ChunkNo });
                    table.CheckConstraint("CK_VdrCopyChunk_Shape", "\"ChunkNo\">0 AND \"ChunkNo\"<=1000 AND \"Count\">=0 AND \"Unmapped\">=0 AND length(\"Hash\")=64");
                    table.ForeignKey(
                        name: "FK_VdrCopyChunk_Copy",
                        columns: x => new { x.TenantId, x.VesselId, x.CopyId },
                        principalSchema: "vdr",
                        principalTable: "DerivedCopies",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TimelineSamples",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CopyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Seq = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceTime = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OffsetMinutes = table.Column<int>(type: "integer", nullable: true),
                    Utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ValueNumber = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    ValueText = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Quality = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TimelineSamples", x => new { x.TenantId, x.CopyId, x.Channel, x.Seq });
                    table.CheckConstraint("CK_VdrTimelineSample_Shape", "\"Seq\">0 AND \"Channel\" IN ('POSITION_LAT','POSITION_LON','SOG','STW','HEADING','COG','RATE_OF_TURN','RUDDER_ORDER','RUDDER_FEEDBACK','RUDDER_ORDER_PORT','RUDDER_FEEDBACK_PORT','RUDDER_ORDER_STBD','RUDDER_FEEDBACK_STBD','ENGINE_ORDER','ENGINE_FEEDBACK','ENGINE_ORDER_PORT','ENGINE_FEEDBACK_PORT','ENGINE_ORDER_STBD','ENGINE_FEEDBACK_STBD','THRUSTER_BOW','THRUSTER_STERN','AZIMUTH_ORDER','AZIMUTH_FEEDBACK','AIS_TARGET','ALARM','WIND_SPEED','WIND_DIRECTION','DEPTH','TOWLINE_EVENT','WINCH_LOAD') AND \"Quality\" IN ('MEASURED','MISSING','INVALID','UNDEFINED') AND (\"Quality\" NOT IN ('MISSING','UNDEFINED') OR \"ValueNumber\" IS NULL AND \"ValueText\" IS NULL) AND (\"Utc\" IS NULL)=(\"OffsetMinutes\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_VdrTimelineSample_Copy",
                        columns: x => new { x.TenantId, x.VesselId, x.CopyId },
                        principalSchema: "vdr",
                        principalTable: "DerivedCopies",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnnualTests_TenantId_VesselId_DeviceId",
                schema: "vdr",
                table: "AnnualTests",
                columns: new[] { "TenantId", "VesselId", "DeviceId" });

            migrationBuilder.CreateIndex(
                name: "IX_VdrAnnualTest_Device",
                schema: "vdr",
                table: "AnnualTests",
                columns: new[] { "TenantId", "DeviceId", "TestedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_CaseLinks_TenantId_VesselId_CaseId",
                schema: "vdr",
                table: "CaseLinks",
                columns: new[] { "TenantId", "VesselId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_VdrCaseLink_TargetId",
                schema: "vdr",
                table: "CaseLinks",
                columns: new[] { "TenantId", "TargetId" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrCaseLink_Target",
                schema: "vdr",
                table: "CaseLinks",
                columns: new[] { "TenantId", "CaseId", "Kind", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CopyChunks_TenantId_VesselId_CopyId",
                schema: "vdr",
                table: "CopyChunks",
                columns: new[] { "TenantId", "VesselId", "CopyId" });

            migrationBuilder.CreateIndex(
                name: "IX_DerivedCopies_TenantId_VesselId_PackageId",
                schema: "vdr",
                table: "DerivedCopies",
                columns: new[] { "TenantId", "VesselId", "PackageId" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrDerivedCopy_Mapping",
                schema: "vdr",
                table: "DerivedCopies",
                columns: new[] { "TenantId", "PackageId", "MappingRevision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeviceRevisions_TenantId_VesselId_DeviceId",
                schema: "vdr",
                table: "DeviceRevisions",
                columns: new[] { "TenantId", "VesselId", "DeviceId" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrDevice_Vessel",
                schema: "vdr",
                table: "Devices",
                columns: new[] { "TenantId", "VesselId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PreservationTasks_TenantId_VesselId_CaseId",
                schema: "vdr",
                table: "PreservationTasks",
                columns: new[] { "TenantId", "VesselId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_VdrPreservationTask_State",
                schema: "vdr",
                table: "PreservationTasks",
                columns: new[] { "TenantId", "VesselId", "State" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrPreservationTask_Open",
                schema: "vdr",
                table: "PreservationTasks",
                columns: new[] { "TenantId", "CaseId", "SourceKey" },
                unique: true,
                filter: "\"State\" IN ('ASSESSMENT','AWAITING_CONFIRMATION','CONFIRMATION_REPORTED')");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_TenantId_VesselId_CaseId",
                schema: "vdr",
                table: "Reviews",
                columns: new[] { "TenantId", "VesselId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrReview_Revision",
                schema: "vdr",
                table: "Reviews",
                columns: new[] { "TenantId", "CaseId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SourcePackages_TenantId_VesselId_DeviceId",
                schema: "vdr",
                table: "SourcePackages",
                columns: new[] { "TenantId", "VesselId", "DeviceId" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrSourcePackage_Digest",
                schema: "vdr",
                table: "SourcePackages",
                columns: new[] { "TenantId", "DeviceId", "Sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskStatements_TenantId_VesselId_TaskId",
                schema: "vdr",
                table: "TaskStatements",
                columns: new[] { "TenantId", "VesselId", "TaskId" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrTaskStatement_Seq",
                schema: "vdr",
                table: "TaskStatements",
                columns: new[] { "TenantId", "TaskId", "Seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TestTasks_TenantId_VesselId_DeviceId",
                schema: "vdr",
                table: "TestTasks",
                columns: new[] { "TenantId", "VesselId", "DeviceId" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrTestTask_Open",
                schema: "vdr",
                table: "TestTasks",
                columns: new[] { "TenantId", "DeviceId" },
                unique: true,
                filter: "\"State\" = 'OPEN'");

            migrationBuilder.CreateIndex(
                name: "IX_TimelineEntries_TenantId_VesselId_CaseId",
                schema: "vdr",
                table: "TimelineEntries",
                columns: new[] { "TenantId", "VesselId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_VdrTimelineEntry_Case",
                schema: "vdr",
                table: "TimelineEntries",
                columns: new[] { "TenantId", "CaseId", "Utc" });

            migrationBuilder.CreateIndex(
                name: "IX_TimelineSamples_TenantId_VesselId_CopyId",
                schema: "vdr",
                table: "TimelineSamples",
                columns: new[] { "TenantId", "VesselId", "CopyId" });

            migrationBuilder.CreateIndex(
                name: "IX_VdrTimelineSample_Utc",
                schema: "vdr",
                table: "TimelineSamples",
                columns: new[] { "TenantId", "CopyId", "Utc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnnualTests",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "CaseLinks",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "CopyChunks",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "DeviceRevisions",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "Reviews",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "TaskStatements",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "TestTasks",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "TimelineEntries",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "TimelineSamples",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "PreservationTasks",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "DerivedCopies",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "SourcePackages",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "Devices",
                schema: "vdr");
        }
    }
}
