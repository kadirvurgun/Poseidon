using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DueNotices : Migration
    {
        // In the order in which the foreign keys allow the rows to come back.
        private static readonly string[] Kept = ["DueNoticeRules", "DueNoticeEmissions", "NoticeDeliveries", "NoticeChannelPreferences", "InboxNotices"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_InboxNotice_Shape",
                schema: "engagement",
                table: "InboxNotices");

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                schema: "engagement",
                table: "InboxNotices",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Mandatory",
                schema: "engagement",
                table: "InboxNotices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "DueNoticeRules",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleKey = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovalReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EndedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DueNoticeRules", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_DueNoticeRule_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_DueNoticeRules_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NoticeChannelPreferences",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    MutedInApp = table.Column<string[]>(type: "text[]", nullable: false),
                    MutedEmail = table.Column<string[]>(type: "text[]", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeChannelPreferences", x => new { x.TenantId, x.ActorId });
                    table.CheckConstraint("CK_NoticeChannelPreference_Closed", "\"Revision\">0 AND \"ActorId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND \"MutedInApp\" <@ ARRAY['VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC']::text[] AND \"MutedEmail\" <@ ARRAY['VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC']::text[]");
                    table.ForeignKey(
                        name: "FK_NoticeChannelPreferences_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DueNoticeEmissions",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleKey = table.Column<Guid>(type: "uuid", nullable: false),
                    Source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Detail = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Step = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Level = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Role = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OccurrenceKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RecipientCount = table.Column<int>(type: "integer", nullable: false),
                    Mandatory = table.Column<bool>(type: "boolean", nullable: false),
                    Route = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    RaisedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DueNoticeEmissions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_DueNoticeEmission_Shape", "\"Source\" IN ('VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC') AND \"Level\" IN ('PRIMARY','ESCALATION') AND \"State\" IN ('RAISED','NO_RECIPIENT') AND (\"Detail\" IS NULL OR \"Detail\" IN ('ENDORSEMENT','INTERVAL_NOT_SET','UNREADABLE','FIRE','COLLISION','GROUNDING','FLOODING','POLLUTION','MOB','BLACKOUT','STEERING_FAILURE','ABANDON_SHIP','MEDICAL','SECURITY')) AND (\"State\"='RAISED')=(\"RecipientCount\">0) AND \"Route\" LIKE '/app/%' AND (\"Step\"='REVIEW')=(\"DueDate\" IS NULL) AND \"RecordId\"<>'00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_DueNoticeEmission_Rule",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "engagement",
                        principalTable: "DueNoticeRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DueNoticeEmission_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NoticeDeliveries",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DeliveryKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastErrorCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ProtectedPayload = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NoticeDeliveries", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_NoticeDelivery_Closed", "\"Channel\" IN ('IN_APP','EMAIL') AND \"State\" IN ('QUEUED','SENT','FAILED','NOT_CONFIGURED','CANCELLED') AND \"Attempts\">=0 AND \"Attempts\"<=5 AND \"RecipientId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND (\"LastErrorCode\" IS NULL OR \"LastErrorCode\" IN ('smtp_transient','smtp_rejected','smtp_retries_exhausted','not_configured','payload_unavailable','muted_by_person','address_unavailable','recipient_no_access','source_changed','rule_ended','already_told')) AND ((\"State\"='QUEUED' AND \"ProtectedPayload\" IS NOT NULL AND \"NextAttemptAt\" IS NOT NULL AND \"CompletedAt\" IS NULL) OR (\"State\"<>'QUEUED' AND \"ProtectedPayload\" IS NULL AND \"CompletedAt\" IS NOT NULL AND \"LeaseUntil\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_NoticeDelivery_Emission",
                        columns: x => new { x.TenantId, x.EmissionId },
                        principalSchema: "engagement",
                        principalTable: "DueNoticeEmissions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_InboxNotice_Shape",
                schema: "engagement",
                table: "InboxNotices",
                sql: "\"Topic\" IN ('RECORD_RETURNED','RECORD_APPROVED','RECORD_REJECTED','TASK_ASSIGNED','DUE_SOON','DUE_OVERDUE','DUE_REVIEW','DUE_ESCALATED') AND \"RecordKind\" IN ('TENANT_DEFINITION','WORKFLOW_DEFINITION','WORKFLOW_SETTING','RISK_METHOD','RISK_TEMPLATE','RISK_ASSESSMENT','REWARD_DEFINITION','REWARD_REVIEW','REWARD_APPEAL','WORK_PERMIT','SAFETY_EVENT','SAFETY_INVESTIGATION','MOC','INTEGRATION_DEFINITION','HR_LEAVE_REQUEST','HR_CONTRACT','HR_PLACEMENT','HR_EXIT_PLAN','HR_TRANSFER','HR_SHIFT_ROSTER','WORKFLOW_TASK','VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM') AND \"Route\" LIKE '/app/%' AND \"RecipientId\" <> '00000000-0000-0000-0000-000000000000' AND (\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\")");

            migrationBuilder.CreateIndex(
                name: "IX_DueNoticeEmission_Raised",
                schema: "engagement",
                table: "DueNoticeEmissions",
                columns: new[] { "TenantId", "RaisedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DueNoticeEmission_Record",
                schema: "engagement",
                table: "DueNoticeEmissions",
                columns: new[] { "TenantId", "RecordId" });

            migrationBuilder.CreateIndex(
                name: "IX_DueNoticeEmissions_TenantId_RuleId",
                schema: "engagement",
                table: "DueNoticeEmissions",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_DueNoticeEmissions_TenantId_VesselId",
                schema: "engagement",
                table: "DueNoticeEmissions",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "UX_DueNoticeEmission_Occurrence",
                schema: "engagement",
                table: "DueNoticeEmissions",
                columns: new[] { "TenantId", "OccurrenceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_DueNoticeRule_Open",
                schema: "engagement",
                table: "DueNoticeRules",
                columns: new[] { "TenantId", "RuleKey", "State" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "UX_DueNoticeRule_Revision",
                schema: "engagement",
                table: "DueNoticeRules",
                columns: new[] { "TenantId", "RuleKey", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NoticeDelivery_Created",
                schema: "engagement",
                table: "NoticeDeliveries",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_NoticeDelivery_Due",
                schema: "engagement",
                table: "NoticeDeliveries",
                column: "NextAttemptAt",
                filter: "\"State\" = 'QUEUED'");

            migrationBuilder.CreateIndex(
                name: "IX_NoticeDelivery_Key",
                schema: "engagement",
                table: "NoticeDeliveries",
                columns: new[] { "TenantId", "DeliveryKey" });

            migrationBuilder.CreateIndex(
                name: "UX_NoticeDelivery_Person",
                schema: "engagement",
                table: "NoticeDeliveries",
                columns: new[] { "TenantId", "EmissionId", "RecipientId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_NoticeDelivery_Told",
                schema: "engagement",
                table: "NoticeDeliveries",
                columns: new[] { "TenantId", "DeliveryKey" },
                unique: true,
                filter: "\"State\" = 'SENT' OR \"LeaseUntil\" IS NOT NULL");

            // What an earlier rollback put aside comes back: first the rules and reminders, then their deliveries and the notices of the inboxes.
            foreach (var table in Kept)
                migrationBuilder.Sql($"DO $$ BEGIN IF to_regclass('engagement.\"Kept_{table}\"') IS NOT NULL THEN " +
                    $"INSERT INTO engagement.\"{table}\" SELECT * FROM engagement.\"Kept_{table}\"; DROP TABLE engagement.\"Kept_{table}\"; END IF; END $$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The version before cannot show or mark a reminder of a due date, so these notices leave the inboxes. Nothing is lost: they, the rules, the
            // reminders and their deliveries are put aside in tables named Kept_... and come back with the next way up.
            foreach (var table in Kept)
            {
                var rows = table == "InboxNotices" ? " WHERE \"Topic\" IN ('DUE_SOON','DUE_OVERDUE','DUE_REVIEW','DUE_ESCALATED')" : "";
                migrationBuilder.Sql($"DO $$ BEGIN IF EXISTS (SELECT 1 FROM engagement.\"{table}\"{rows}) THEN " +
                    $"CREATE TABLE engagement.\"Kept_{table}\" AS SELECT * FROM engagement.\"{table}\"{rows}; END IF; END $$;");
            }
            migrationBuilder.Sql("DELETE FROM engagement.\"InboxNotices\" WHERE \"Topic\" IN ('DUE_SOON','DUE_OVERDUE','DUE_REVIEW','DUE_ESCALATED');");

            migrationBuilder.DropTable(
                name: "NoticeChannelPreferences",
                schema: "engagement");

            migrationBuilder.DropTable(
                name: "NoticeDeliveries",
                schema: "engagement");

            migrationBuilder.DropTable(
                name: "DueNoticeEmissions",
                schema: "engagement");

            migrationBuilder.DropTable(
                name: "DueNoticeRules",
                schema: "engagement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InboxNotice_Shape",
                schema: "engagement",
                table: "InboxNotices");

            migrationBuilder.DropColumn(
                name: "DueDate",
                schema: "engagement",
                table: "InboxNotices");

            migrationBuilder.DropColumn(
                name: "Mandatory",
                schema: "engagement",
                table: "InboxNotices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InboxNotice_Shape",
                schema: "engagement",
                table: "InboxNotices",
                sql: "\"Topic\" IN ('RECORD_RETURNED','RECORD_APPROVED','RECORD_REJECTED','TASK_ASSIGNED') AND \"RecordKind\" IN ('TENANT_DEFINITION','WORKFLOW_DEFINITION','WORKFLOW_SETTING','RISK_METHOD','RISK_TEMPLATE','RISK_ASSESSMENT','REWARD_DEFINITION','REWARD_REVIEW','REWARD_APPEAL','WORK_PERMIT','SAFETY_EVENT','SAFETY_INVESTIGATION','MOC','INTEGRATION_DEFINITION','HR_LEAVE_REQUEST','HR_CONTRACT','HR_PLACEMENT','HR_EXIT_PLAN','HR_TRANSFER','HR_SHIFT_ROSTER','WORKFLOW_TASK') AND \"Route\" LIKE '/app/%' AND \"RecipientId\" <> '00000000-0000-0000-0000-000000000000' AND (\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\")");
        }
    }
}
