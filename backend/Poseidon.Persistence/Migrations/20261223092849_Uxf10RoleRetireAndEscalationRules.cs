using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Uxf10RoleRetireAndEscalationRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantRoles_Closed",
                schema: "identity",
                table: "TenantRoles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts");

            migrationBuilder.AddColumn<string>(
                name: "RetireReason",
                schema: "identity",
                table: "TenantRoles",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RetiredAt",
                schema: "identity",
                table: "TenantRoles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetiredBy",
                schema: "identity",
                table: "TenantRoles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "NotificationEscalationRules",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MinSeverity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    WaitMinutes = table.Column<int>(type: "integer", nullable: false),
                    TargetKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TargetRoleId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetMembershipId = table.Column<Guid>(type: "uuid", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationEscalationRules", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_NotificationEscalationRule_Codes", "\"SourceKind\" IN ('MAINTENANCE_DUE','MAINTENANCE_REVIEW_REQUIRED','VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC','ANY') AND \"MinSeverity\" IN ('INFO','WARNING','CRITICAL') AND \"TargetKind\" IN ('ROLE','PERSON') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified')");
                    table.CheckConstraint("CK_NotificationEscalationRule_Synthetic", "\"Provenance\" <> 'SyntheticUnverified' OR NOT \"Active\"");
                    table.CheckConstraint("CK_NotificationEscalationRule_Target", "(\"TargetKind\" = 'ROLE' AND \"TargetRoleId\" IS NOT NULL AND \"TargetMembershipId\" IS NULL) OR (\"TargetKind\" = 'PERSON' AND \"TargetMembershipId\" IS NOT NULL AND \"TargetRoleId\" IS NULL)");
                    table.CheckConstraint("CK_NotificationEscalationRule_Text", "length(btrim(\"Name\")) BETWEEN 2 AND 120 AND \"WaitMinutes\" BETWEEN 5 AND 43200 AND \"Revision\" >= 1 AND length(\"CreatedBy\") > 0");
                    table.ForeignKey(
                        name: "FK_NotificationEscalationRules_Membership",
                        columns: x => new { x.TenantId, x.TargetMembershipId },
                        principalSchema: "identity",
                        principalTable: "Memberships",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantRoles_Closed",
                schema: "identity",
                table: "TenantRoles",
                sql: "\"Code\" ~ '^[A-Z][A-Z0-9_]{2,63}$' AND length(\"Name\") BETWEEN 1 AND 120 AND length(\"CreatedBy\") > 0 AND (\"PublishedRevision\" IS NULL OR \"PublishedRevision\" >= 1) AND \"Provenance\" IN ('Operator','SyntheticUnverified') AND (\"Provenance\" = 'Operator' OR \"PublishedRevision\" IS NULL) AND ((\"RetiredAt\" IS NULL AND \"RetiredBy\" IS NULL AND \"RetireReason\" IS NULL) OR (\"RetiredAt\" IS NOT NULL AND length(\"RetiredBy\") > 0 AND length(\"RetireReason\") BETWEEN 1 AND 1000 AND \"Provenance\" = 'Operator'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts",
                sql: "\"Action\" IN ('MembershipImport','MembershipSuspend','MembershipResume','MembershipRevoke','MembershipSecuritySuspend','DelegationCreate','DelegationRevoke','MembershipCreate','MembershipGrantUpdate','MembershipInvitationReissue','MembershipInvitationAccept','InvitationLifetimeUpdate','TenantRoleCreate','TenantRoleDraftSave','TenantRoleRevise','TenantRolePublish','TenantRoleDiscard','TenantRoleAssign','TenantRoleUnassign','TenantRoleRetire')");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationEscalationRules_Active",
                schema: "engagement",
                table: "NotificationEscalationRules",
                columns: new[] { "TenantId", "Active", "SourceKind" });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationEscalationRules_Name",
                schema: "engagement",
                table: "NotificationEscalationRules",
                columns: new[] { "TenantId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationEscalationRules_TenantId_TargetMembershipId",
                schema: "engagement",
                table: "NotificationEscalationRules",
                columns: new[] { "TenantId", "TargetMembershipId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NotificationEscalationRules",
                schema: "engagement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantRoles_Closed",
                schema: "identity",
                table: "TenantRoles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts");

            migrationBuilder.DropColumn(
                name: "RetireReason",
                schema: "identity",
                table: "TenantRoles");

            migrationBuilder.DropColumn(
                name: "RetiredAt",
                schema: "identity",
                table: "TenantRoles");

            migrationBuilder.DropColumn(
                name: "RetiredBy",
                schema: "identity",
                table: "TenantRoles");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantRoles_Closed",
                schema: "identity",
                table: "TenantRoles",
                sql: "\"Code\" ~ '^[A-Z][A-Z0-9_]{2,63}$' AND length(\"Name\") BETWEEN 1 AND 120 AND length(\"CreatedBy\") > 0 AND (\"PublishedRevision\" IS NULL OR \"PublishedRevision\" >= 1) AND \"Provenance\" IN ('Operator','SyntheticUnverified') AND (\"Provenance\" = 'Operator' OR \"PublishedRevision\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts",
                sql: "\"Action\" IN ('MembershipImport','MembershipSuspend','MembershipResume','MembershipRevoke','MembershipSecuritySuspend','DelegationCreate','DelegationRevoke','MembershipCreate','MembershipGrantUpdate','MembershipInvitationReissue','MembershipInvitationAccept','InvitationLifetimeUpdate','TenantRoleCreate','TenantRoleDraftSave','TenantRoleRevise','TenantRolePublish','TenantRoleDiscard','TenantRoleAssign','TenantRoleUnassign')");
        }
    }
}
