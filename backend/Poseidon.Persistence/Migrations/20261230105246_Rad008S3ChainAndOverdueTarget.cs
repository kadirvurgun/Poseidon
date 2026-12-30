using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rad008S3ChainAndOverdueTarget : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RemoteInterventionNotices_TenantId_InterventionId_Kind",
                schema: "operations",
                table: "RemoteInterventionNotices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RemoteInterventionNotice_Shape",
                schema: "operations",
                table: "RemoteInterventionNotices");

            migrationBuilder.AddColumn<Guid>(
                name: "OverdueTargetRoleId",
                schema: "operations",
                table: "RemoteOperationProfiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_RemoteOperationProfile_OverdueTarget",
                schema: "operations",
                table: "RemoteOperationProfiles",
                sql: "\"OverdueTargetRoleId\" IS NULL OR \"OverdueTargetRoleId\" <> '00000000-0000-0000-0000-000000000000'");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteInterventionNotices_OneOverdue",
                schema: "operations",
                table: "RemoteInterventionNotices",
                columns: new[] { "TenantId", "InterventionId" },
                unique: true,
                filter: "\"Kind\" = 'OVERDUE'");

            migrationBuilder.CreateIndex(
                name: "IX_RemoteInterventionNotices_OneStep",
                schema: "operations",
                table: "RemoteInterventionNotices",
                columns: new[] { "TenantId", "InterventionId", "EscalationRuleId" },
                unique: true,
                filter: "\"Kind\" = 'ESCALATION'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RemoteInterventionNotice_Shape",
                schema: "operations",
                table: "RemoteInterventionNotices",
                sql: "\"Kind\" IN ('OVERDUE','ESCALATION') AND \"State\" IN ('RAISED','NO_RECIPIENT') AND \"RecipientCount\" >= 0 AND ((\"State\" = 'RAISED') = (\"RecipientCount\" > 0)) AND \"UpdatedAt\" >= \"RaisedAt\" AND ((\"Kind\" = 'ESCALATION') = (\"EscalationRuleId\" IS NOT NULL)) AND (\"Kind\" <> 'ESCALATION' OR \"TargetKind\" IN ('ROLE','PERSON')) AND (\"Kind\" = 'ESCALATION' OR \"TargetKind\" IS NULL OR \"TargetKind\" = 'ROLE')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RemoteOperationProfile_OverdueTarget",
                schema: "operations",
                table: "RemoteOperationProfiles");

            migrationBuilder.DropIndex(
                name: "IX_RemoteInterventionNotices_OneOverdue",
                schema: "operations",
                table: "RemoteInterventionNotices");

            migrationBuilder.DropIndex(
                name: "IX_RemoteInterventionNotices_OneStep",
                schema: "operations",
                table: "RemoteInterventionNotices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RemoteInterventionNotice_Shape",
                schema: "operations",
                table: "RemoteInterventionNotices");

            migrationBuilder.DropColumn(
                name: "OverdueTargetRoleId",
                schema: "operations",
                table: "RemoteOperationProfiles");

            // RAD-008-S3 rollback: rows of the chain (several ESCALATION steps of one intervention) and overdue notices naming a role are kept. The older
            // single-row key comes back as a plain index and the older shape check NOT VALID, so Down never fails on them; a later Up checks again.
            // QA S3 #2: the S2 monitor reads one row per intervention and kind. Before S2 code runs on a rolled-back database, stop the monitor
            // (RemoteOperations:Monitor:Enabled=false) until Up is applied again; notices are history and are never deleted by a migration.
            migrationBuilder.CreateIndex(
                name: "IX_RemoteInterventionNotices_TenantId_InterventionId_Kind",
                schema: "operations",
                table: "RemoteInterventionNotices",
                columns: new[] { "TenantId", "InterventionId", "Kind" });

            migrationBuilder.Sql("ALTER TABLE \"operations\".\"RemoteInterventionNotices\" ADD CONSTRAINT \"CK_RemoteInterventionNotice_Shape\" CHECK (" +
                "\"Kind\" IN ('OVERDUE','ESCALATION') AND \"State\" IN ('RAISED','NO_RECIPIENT') AND \"RecipientCount\" >= 0 AND ((\"State\" = 'RAISED') = (\"RecipientCount\" > 0)) AND \"UpdatedAt\" >= \"RaisedAt\" AND ((\"Kind\" = 'ESCALATION') = (\"EscalationRuleId\" IS NOT NULL AND \"TargetKind\" IN ('ROLE','PERSON'))) AND (\"Kind\" = 'ESCALATION' OR \"TargetKind\" IS NULL)" +
                ") NOT VALID;");
        }
    }
}
