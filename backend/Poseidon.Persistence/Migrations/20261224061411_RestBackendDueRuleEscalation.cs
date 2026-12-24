using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    // REST-BACKEND-20261224: company escalation rules for due reminders (Level RULE, EscalationRuleId). Down refuses while such reminders exist:
    // they are kept records of who was told, and the old shape cannot hold them.
    /// <inheritdoc />
    public partial class RestBackendDueRuleEscalation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DueNoticeEmission_Shape",
                schema: "engagement",
                table: "DueNoticeEmissions");

            migrationBuilder.AddColumn<Guid>(
                name: "EscalationRuleId",
                schema: "engagement",
                table: "DueNoticeEmissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DueNoticeEmission_Shape",
                schema: "engagement",
                table: "DueNoticeEmissions",
                sql: "\"Source\" IN ('VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC') AND \"Level\" IN ('PRIMARY','ESCALATION','RULE') AND (\"Level\"='RULE')=(\"EscalationRuleId\" IS NOT NULL) AND \"State\" IN ('RAISED','NO_RECIPIENT') AND (\"Detail\" IS NULL OR \"Detail\" IN ('ENDORSEMENT','INTERVAL_NOT_SET','UNREADABLE','FIRE','COLLISION','GROUNDING','FLOODING','POLLUTION','MOB','BLACKOUT','STEERING_FAILURE','ABANDON_SHIP','MEDICAL','SECURITY')) AND (\"State\"='RAISED')=(\"RecipientCount\">0) AND \"Route\" LIKE '/app/%' AND (\"Step\"='REVIEW')=(\"DueDate\" IS NULL) AND \"RecordId\"<>'00000000-0000-0000-0000-000000000000'::uuid");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM engagement.\"DueNoticeEmissions\" WHERE \"Level\"='RULE') THEN " +
                "RAISE EXCEPTION 'Company-rule escalations of due reminders exist; they are kept records and block this rollback.'; END IF; END $$;");
            migrationBuilder.DropCheckConstraint(
                name: "CK_DueNoticeEmission_Shape",
                schema: "engagement",
                table: "DueNoticeEmissions");

            migrationBuilder.DropColumn(
                name: "EscalationRuleId",
                schema: "engagement",
                table: "DueNoticeEmissions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DueNoticeEmission_Shape",
                schema: "engagement",
                table: "DueNoticeEmissions",
                sql: "\"Source\" IN ('VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC') AND \"Level\" IN ('PRIMARY','ESCALATION') AND \"State\" IN ('RAISED','NO_RECIPIENT') AND (\"Detail\" IS NULL OR \"Detail\" IN ('ENDORSEMENT','INTERVAL_NOT_SET','UNREADABLE','FIRE','COLLISION','GROUNDING','FLOODING','POLLUTION','MOB','BLACKOUT','STEERING_FAILURE','ABANDON_SHIP','MEDICAL','SECURITY')) AND (\"State\"='RAISED')=(\"RecipientCount\">0) AND \"Route\" LIKE '/app/%' AND (\"Step\"='REVIEW')=(\"DueDate\" IS NULL) AND \"RecordId\"<>'00000000-0000-0000-0000-000000000000'::uuid");
        }
    }
}
