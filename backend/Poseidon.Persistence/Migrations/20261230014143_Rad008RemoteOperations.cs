using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rad008RemoteOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RemoteOperationProfiles",
                schema: "operations",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AutonomyClass = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RocName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    RocIdentifier = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    RocContact = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    OpenOn = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AlarmClasses = table.Column<string>(type: "character varying(1300)", maxLength: 1300, nullable: false),
                    ResponseMinutes = table.Column<int>(type: "integer", nullable: false),
                    DraftedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    DraftedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Provenance = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RemoteOperationProfiles", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_RemoteOperationProfiles_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_RemoteOperationProfile_Approval", "((\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL)) AND ((\"State\" IN ('ACTIVE','SUPERSEDED','RETIRED')) = (\"ApprovedBy\" IS NOT NULL)) AND (\"ApprovedBy\" IS NULL OR \"ApprovedBy\" <> \"DraftedBy\")");
                    table.CheckConstraint("CK_RemoteOperationProfile_Kind", "\"Kind\" IN ('CONFIGURATION','RETIREMENT') AND (\"Kind\" = 'RETIREMENT' OR \"State\" <> 'RETIRED') AND (\"Kind\" = 'CONFIGURATION' OR \"State\" NOT IN ('ACTIVE','SUPERSEDED'))");
                    table.CheckConstraint("CK_RemoteOperationProfile_Rule", "\"OpenOn\" IN ('','LINK_LOST','ALARM_RAISED','LINK_LOST,ALARM_RAISED') AND (\"AlarmClasses\" = '' OR \"OpenOn\" LIKE '%ALARM_RAISED%')");
                    table.CheckConstraint("CK_RemoteOperationProfile_State", "\"State\" IN ('DRAFT','ACTIVE','SUPERSEDED','DISCARDED','RETIRED') AND \"Revision\" > 0 AND \"Provenance\" = 'UserDeclaredUnverified' AND \"ResponseMinutes\" BETWEEN 1 AND 1440 AND length(btrim(\"AutonomyClass\")) > 0");
                    table.ForeignKey(
                        name: "FK_RemoteOperationProfile_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InterventionRequests",
                schema: "operations",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Trigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Summary = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    OpeningEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    OpeningType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    OpeningSource = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    OpeningSubject = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileRevision = table.Column<long>(type: "bigint", nullable: false),
                    OpenedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClaimedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ClaimedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActionTaken = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Recipient = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InterventionRequests", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_InterventionRequests_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_InterventionRequest_Decision", "((\"State\" = 'OPEN') = (\"ClaimedBy\" IS NULL)) AND ((\"ClaimedBy\" IS NULL) = (\"ClaimedAt\" IS NULL)) AND ((\"State\" IN ('RESOLVED','HANDED_OVER')) = (\"ClosedBy\" IS NOT NULL AND \"ClosedAt\" IS NOT NULL AND \"Reason\" IS NOT NULL)) AND (\"ClosedBy\" IS NULL OR \"ClosedBy\" = \"ClaimedBy\") AND ((\"State\" = 'RESOLVED') = (\"ActionTaken\" IS NOT NULL)) AND ((\"State\" = 'HANDED_OVER') = (\"Recipient\" IS NOT NULL))");
                    table.CheckConstraint("CK_InterventionRequest_Opening", "(\"Trigger\" <> 'RULE' OR \"OpeningEventId\" IS NOT NULL AND \"OpeningType\" IN ('LINK_LOST','ALARM_RAISED')) AND (\"Trigger\" <> 'PERSON' OR \"Summary\" IS NOT NULL) AND ((\"OpeningEventId\" IS NULL) = (\"OpeningType\" IS NULL))");
                    table.CheckConstraint("CK_InterventionRequest_State", "\"State\" IN ('OPEN','CLAIMED','RESOLVED','HANDED_OVER') AND \"Trigger\" IN ('RULE','PERSON') AND \"Revision\" > 0 AND \"ProfileRevision\" > 0 AND \"DueAt\" >= \"OpenedAt\"");
                    table.ForeignKey(
                        name: "FK_InterventionRequest_Profile",
                        columns: x => new { x.TenantId, x.VesselId, x.ProfileId },
                        principalSchema: "operations",
                        principalTable: "RemoteOperationProfiles",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InterventionRequest_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RemoteOperationEvents",
                schema: "operations",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ExternalId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    SubjectCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SourceTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    InterventionId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RemoteOperationEvents", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_RemoteOperationEvents_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_RemoteOperationEvent_Origin", "(\"Origin\" = 'INTEGRATION') = (\"Source\" IS NOT NULL AND \"ExternalId\" IS NOT NULL) AND (\"Origin\" = 'PERSON' OR \"Type\" <> 'OPERATOR_NOTE') AND (\"Origin\" = 'INTEGRATION' OR \"Type\" IN ('OPERATOR_NOTE','MODE_CHANGE','CONTROL_HANDOVER'))");
                    table.CheckConstraint("CK_RemoteOperationEvent_Subject", "(\"Type\" NOT IN ('MODE_CHANGE','CONTROL_HANDOVER','ALARM_RAISED') OR \"SubjectCode\" IS NOT NULL) AND (\"Type\" NOT IN ('LINK_LOST','LINK_RESTORED','OPERATOR_NOTE') OR \"SubjectCode\" IS NULL) AND (\"Type\" <> 'OPERATOR_NOTE' OR \"Note\" IS NOT NULL)");
                    table.CheckConstraint("CK_RemoteOperationEvent_Type", "\"Type\" IN ('MODE_CHANGE','CONTROL_HANDOVER','LINK_LOST','LINK_RESTORED','ALARM_RAISED','ALARM_CLEARED_BY_SOURCE','OPERATOR_NOTE') AND \"Origin\" IN ('INTEGRATION','PERSON')");
                    table.ForeignKey(
                        name: "FK_RemoteOperationEvent_Intervention",
                        columns: x => new { x.TenantId, x.VesselId, x.InterventionId },
                        principalSchema: "operations",
                        principalTable: "InterventionRequests",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RemoteOperationEvent_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InterventionRequests_TenantId_VesselId_OpeningEventId",
                schema: "operations",
                table: "InterventionRequests",
                columns: new[] { "TenantId", "VesselId", "OpeningEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_InterventionRequests_TenantId_VesselId_ProfileId",
                schema: "operations",
                table: "InterventionRequests",
                columns: new[] { "TenantId", "VesselId", "ProfileId" });

            migrationBuilder.CreateIndex(
                name: "IX_InterventionRequests_TenantId_VesselId_State_OpenedAt",
                schema: "operations",
                table: "InterventionRequests",
                columns: new[] { "TenantId", "VesselId", "State", "OpenedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RemoteOperationEvents_TenantId_VesselId_InterventionId",
                schema: "operations",
                table: "RemoteOperationEvents",
                columns: new[] { "TenantId", "VesselId", "InterventionId" });

            migrationBuilder.CreateIndex(
                name: "IX_RemoteOperationEvents_TenantId_VesselId_ReceivedAt",
                schema: "operations",
                table: "RemoteOperationEvents",
                columns: new[] { "TenantId", "VesselId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RemoteOperationEvents_TenantId_VesselId_Source_ExternalId",
                schema: "operations",
                table: "RemoteOperationEvents",
                columns: new[] { "TenantId", "VesselId", "Source", "ExternalId" },
                unique: true,
                filter: "\"ExternalId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteOperationProfiles_OneActive",
                schema: "operations",
                table: "RemoteOperationProfiles",
                columns: new[] { "TenantId", "VesselId" },
                unique: true,
                filter: "\"State\" = 'ACTIVE'");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteOperationProfiles_OneDraft",
                schema: "operations",
                table: "RemoteOperationProfiles",
                columns: new[] { "TenantId", "VesselId" },
                unique: true,
                filter: "\"State\" = 'DRAFT'");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteOperationProfiles_TenantId_VesselId_Revision",
                schema: "operations",
                table: "RemoteOperationProfiles",
                columns: new[] { "TenantId", "VesselId", "Revision" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_InterventionRequest_OpeningEvent",
                schema: "operations",
                table: "InterventionRequests",
                columns: new[] { "TenantId", "VesselId", "OpeningEventId" },
                principalSchema: "operations",
                principalTable: "RemoteOperationEvents",
                principalColumns: new[] { "TenantId", "VesselId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InterventionRequest_OpeningEvent",
                schema: "operations",
                table: "InterventionRequests");

            migrationBuilder.DropTable(
                name: "RemoteOperationEvents",
                schema: "operations");

            migrationBuilder.DropTable(
                name: "InterventionRequests",
                schema: "operations");

            migrationBuilder.DropTable(
                name: "RemoteOperationProfiles",
                schema: "operations");
        }
    }
}
