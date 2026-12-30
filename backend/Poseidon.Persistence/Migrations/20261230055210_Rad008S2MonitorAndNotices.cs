using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rad008S2MonitorAndNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationEscalationRule_Codes",
                schema: "engagement",
                table: "NotificationEscalationRules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InboxNotice_Shape",
                schema: "engagement",
                table: "InboxNotices");

            migrationBuilder.AddColumn<int>(
                name: "OpenDelayMinutes",
                schema: "operations",
                table: "RemoteOperationProfiles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "RemoteInterventionNotices",
                schema: "operations",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    InterventionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EscalationRuleId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    RecipientCount = table.Column<int>(type: "integer", nullable: false),
                    RaisedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RemoteInterventionNotices", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RemoteInterventionNotice_Shape", "\"Kind\" IN ('OVERDUE','ESCALATION') AND \"State\" IN ('RAISED','NO_RECIPIENT') AND \"RecipientCount\" >= 0 AND ((\"State\" = 'RAISED') = (\"RecipientCount\" > 0)) AND \"UpdatedAt\" >= \"RaisedAt\" AND ((\"Kind\" = 'ESCALATION') = (\"EscalationRuleId\" IS NOT NULL AND \"TargetKind\" IN ('ROLE','PERSON'))) AND (\"Kind\" = 'ESCALATION' OR \"TargetKind\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_RemoteInterventionNotice_Intervention",
                        columns: x => new { x.TenantId, x.VesselId, x.InterventionId },
                        principalSchema: "operations",
                        principalTable: "InterventionRequests",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_RemoteOperationProfile_Delay",
                schema: "operations",
                table: "RemoteOperationProfiles",
                sql: "\"OpenDelayMinutes\" BETWEEN 0 AND 1440 AND (\"OpenDelayMinutes\" = 0 OR \"OpenOn\" LIKE '%LINK_LOST%')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationEscalationRule_Codes",
                schema: "engagement",
                table: "NotificationEscalationRules",
                sql: "\"SourceKind\" IN ('MAINTENANCE_DUE','MAINTENANCE_REVIEW_REQUIRED','VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC','REMOTE_INTERVENTION','ANY') AND \"MinSeverity\" IN ('INFO','WARNING','CRITICAL') AND \"TargetKind\" IN ('ROLE','PERSON') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InboxNotice_Shape",
                schema: "engagement",
                table: "InboxNotices",
                sql: "\"Topic\" IN ('RECORD_RETURNED','RECORD_APPROVED','RECORD_REJECTED','TASK_ASSIGNED','DUE_SOON','DUE_OVERDUE','DUE_REVIEW','DUE_ESCALATED','INTERVENTION_OVERDUE','INTERVENTION_ESCALATED') AND \"RecordKind\" IN ('TENANT_DEFINITION','WORKFLOW_DEFINITION','WORKFLOW_SETTING','RISK_METHOD','RISK_TEMPLATE','RISK_ASSESSMENT','REWARD_DEFINITION','REWARD_REVIEW','REWARD_APPEAL','WORK_PERMIT','SAFETY_EVENT','SAFETY_INVESTIGATION','MOC','INTEGRATION_DEFINITION','HR_LEAVE_REQUEST','HR_CONTRACT','HR_PLACEMENT','HR_EXIT_PLAN','HR_TRANSFER','HR_SHIFT_ROSTER','WORKFLOW_TASK','VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','REMOTE_INTERVENTION') AND \"Route\" LIKE '/app/%' AND \"RecipientId\" <> '00000000-0000-0000-0000-000000000000' AND (\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\")");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteInterventionNotices_TenantId_InterventionId_Kind",
                schema: "operations",
                table: "RemoteInterventionNotices",
                columns: new[] { "TenantId", "InterventionId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RemoteInterventionNotices_TenantId_VesselId_InterventionId",
                schema: "operations",
                table: "RemoteInterventionNotices",
                columns: new[] { "TenantId", "VesselId", "InterventionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RemoteInterventionNotices",
                schema: "operations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RemoteOperationProfile_Delay",
                schema: "operations",
                table: "RemoteOperationProfiles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationEscalationRule_Codes",
                schema: "engagement",
                table: "NotificationEscalationRules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InboxNotice_Shape",
                schema: "engagement",
                table: "InboxNotices");

            migrationBuilder.DropColumn(
                name: "OpenDelayMinutes",
                schema: "operations",
                table: "RemoteOperationProfiles");

            // A rollback keeps rows written with the newer codes (intervention notices in the inbox, REMOTE_INTERVENTION rules): the older check
            // is added NOT VALID, so Down never fails on them and a later Up validates the full list again.
            migrationBuilder.Sql("ALTER TABLE \"engagement\".\"NotificationEscalationRules\" ADD CONSTRAINT \"CK_NotificationEscalationRule_Codes\" CHECK (" + "\"SourceKind\" IN ('MAINTENANCE_DUE','MAINTENANCE_REVIEW_REQUIRED','VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC','ANY') AND \"MinSeverity\" IN ('INFO','WARNING','CRITICAL') AND \"TargetKind\" IN ('ROLE','PERSON') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified')" + ") NOT VALID;");

            // A rollback keeps rows written with the newer codes (intervention notices in the inbox, REMOTE_INTERVENTION rules): the older check
            // is added NOT VALID, so Down never fails on them and a later Up validates the full list again.
            migrationBuilder.Sql("ALTER TABLE \"engagement\".\"InboxNotices\" ADD CONSTRAINT \"CK_InboxNotice_Shape\" CHECK (" + "\"Topic\" IN ('RECORD_RETURNED','RECORD_APPROVED','RECORD_REJECTED','TASK_ASSIGNED','DUE_SOON','DUE_OVERDUE','DUE_REVIEW','DUE_ESCALATED') AND \"RecordKind\" IN ('TENANT_DEFINITION','WORKFLOW_DEFINITION','WORKFLOW_SETTING','RISK_METHOD','RISK_TEMPLATE','RISK_ASSESSMENT','REWARD_DEFINITION','REWARD_REVIEW','REWARD_APPEAL','WORK_PERMIT','SAFETY_EVENT','SAFETY_INVESTIGATION','MOC','INTEGRATION_DEFINITION','HR_LEAVE_REQUEST','HR_CONTRACT','HR_PLACEMENT','HR_EXIT_PLAN','HR_TRANSFER','HR_SHIFT_ROSTER','WORKFLOW_TASK','VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM') AND \"Route\" LIKE '/app/%' AND \"RecipientId\" <> '00000000-0000-0000-0000-000000000000' AND (\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\")" + ") NOT VALID;");
        }
    }
}
