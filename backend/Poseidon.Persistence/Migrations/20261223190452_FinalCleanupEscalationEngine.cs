using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinalCleanupEscalationEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EscalationIssue",
                schema: "engagement",
                table: "Notifications",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EscalationMembershipId",
                schema: "engagement",
                table: "Notifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EscalationRuleId",
                schema: "engagement",
                table: "Notifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notification_EscalationMembership",
                schema: "engagement",
                table: "Notifications",
                columns: new[] { "TenantId", "VesselId", "EscalationMembershipId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notification_Escalation",
                schema: "engagement",
                table: "Notifications",
                sql: "(\"EscalationIssue\" IS NULL OR \"EscalationIssue\" = 'TargetUnavailable') AND (\"EscalationMembershipId\" IS NULL OR (\"EscalationRoleId\" IS NULL AND \"EscalationRuleId\" IS NOT NULL)) AND (\"EscalationIssue\" IS NULL OR \"EscalationRuleId\" IS NOT NULL)");

            // FINAL-CLEANUP-20261223: the database guard admits the tenant-rule escalation transitions (see PoseidonDbContext.NotificationEscalationChangeAllowed).
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION engagement.guard_notification() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'Notification history cannot be removed'; END IF;
                  IF (to_jsonb(OLD) - ARRAY['State','Revision','EscalationRoleId','EscalationRuleId','EscalationMembershipId','EscalationIssue'])
                       IS DISTINCT FROM (to_jsonb(NEW) - ARRAY['State','Revision','EscalationRoleId','EscalationRuleId','EscalationMembershipId','EscalationIssue'])
                    OR NEW."Revision" <> OLD."Revision" + 1 THEN
                    RAISE EXCEPTION 'Immutable notification source/routing or invalid transition';
                  END IF;
                  -- A tenant escalation rule sets the target of an Open notice without any route exactly once, when it escalates it.
                  IF (OLD."EscalationRoleId" IS DISTINCT FROM NEW."EscalationRoleId" OR OLD."EscalationMembershipId" IS DISTINCT FROM NEW."EscalationMembershipId")
                    AND NOT (OLD."State" = 'Open' AND NEW."State" = 'Escalated' AND NEW."EscalationRuleId" IS NOT NULL AND OLD."EscalationRoleId" IS NULL
                      AND OLD."EscalationMembershipId" IS NULL AND OLD."EscalateAt" IS NULL) THEN
                    RAISE EXCEPTION 'Immutable notification source/routing or invalid transition';
                  END IF;
                  IF (OLD."EscalationRuleId" IS DISTINCT FROM NEW."EscalationRuleId" OR OLD."EscalationIssue" IS DISTINCT FROM NEW."EscalationIssue") AND OLD."State" <> 'Open' THEN
                    RAISE EXCEPTION 'Immutable notification source/routing or invalid transition';
                  END IF;
                  IF NOT ((OLD."State" = 'Open' AND NEW."State" IN ('Acknowledged','Escalated','SourceChanged'))
                      OR (OLD."State" = 'Open' AND NEW."State" = 'Open' AND (OLD."EscalationRuleId" IS DISTINCT FROM NEW."EscalationRuleId"
                        OR OLD."EscalationIssue" IS DISTINCT FROM NEW."EscalationIssue"))
                      OR (OLD."State" = 'Escalated' AND NEW."State" IN ('Acknowledged','SourceChanged'))
                      OR (OLD."State" = 'Acknowledged' AND NEW."State" = 'SourceChanged')) THEN
                    RAISE EXCEPTION 'Immutable notification source/routing or invalid transition';
                  END IF;
                  RETURN NEW;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION engagement.guard_notification() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'Notification history cannot be removed'; END IF;
                  IF (to_jsonb(OLD) - ARRAY['State','Revision']) IS DISTINCT FROM (to_jsonb(NEW) - ARRAY['State','Revision'])
                    OR NEW."Revision" <> OLD."Revision" + 1
                    OR NOT ((OLD."State" = 'Open' AND NEW."State" IN ('Acknowledged','Escalated','SourceChanged'))
                      OR (OLD."State" = 'Escalated' AND NEW."State" IN ('Acknowledged','SourceChanged'))
                      OR (OLD."State" = 'Acknowledged' AND NEW."State" = 'SourceChanged')) THEN
                    RAISE EXCEPTION 'Immutable notification source/routing or invalid transition';
                  END IF;
                  RETURN NEW;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_Notification_EscalationMembership",
                schema: "engagement",
                table: "Notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notification_Escalation",
                schema: "engagement",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "EscalationIssue",
                schema: "engagement",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "EscalationMembershipId",
                schema: "engagement",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "EscalationRuleId",
                schema: "engagement",
                table: "Notifications");
        }
    }
}
