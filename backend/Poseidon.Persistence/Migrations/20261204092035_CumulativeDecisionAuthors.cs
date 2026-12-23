using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CumulativeDecisionAuthors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrLeaveRequest_State",
                schema: "hr",
                table: "LeaveRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrDepartment_State",
                schema: "hr",
                table: "Departments");

            migrationBuilder.AddColumn<string[]>(
                name: "Authors",
                schema: "hr",
                table: "LeaveRequests",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<string[]>(
                name: "Authors",
                schema: "hr",
                table: "Departments",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            // Existing drafts were edited by the two recorded accounts at least. Editors whose name was already overwritten are not in these
            // two columns and cannot be added here; they are excluded again as soon as they save the draft once more.
            foreach (var table in new[] { "Departments", "LeaveRequests" })
                migrationBuilder.Sql($"""
                    UPDATE hr."{table}" SET "Authors" = CASE WHEN "PreparedBy" = "CreatedBy" THEN ARRAY["CreatedBy"]::text[] ELSE ARRAY["CreatedBy","PreparedBy"]::text[] END;
                    """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrLeaveRequest_Authors",
                schema: "hr",
                table: "LeaveRequests",
                sql: "array_position(\"Authors\", NULL) IS NULL AND \"CreatedBy\" = ANY (\"Authors\") AND \"PreparedBy\" = ANY (\"Authors\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrLeaveRequest_State",
                schema: "hr",
                table: "LeaveRequests",
                sql: "\"State\" IN ('Draft','Submitted','Approved','CancelRequested','Rejected','Cancelled') AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL)) AND (\"State\" NOT IN ('Approved','CancelRequested','Rejected') OR \"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR (\"DecidedBy\" <> ALL (\"Authors\") AND \"SubmittedBy\" IS NOT NULL AND \"DecidedBy\" <> \"SubmittedBy\")) AND (\"State\" <> 'CancelRequested' OR \"CancelRequestedBy\" IS NOT NULL) AND (\"CancelDecidedBy\" IS NULL OR (\"State\" = 'Cancelled' AND \"CancelRequestedBy\" IS NOT NULL AND \"CancelDecidedBy\" <> \"CancelRequestedBy\")) AND (\"State\" <> 'Cancelled' OR \"DecidedBy\" IS NULL OR \"CancelDecidedBy\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrDepartment_Authors",
                schema: "hr",
                table: "Departments",
                sql: "array_position(\"Authors\", NULL) IS NULL AND \"CreatedBy\" = ANY (\"Authors\") AND \"PreparedBy\" = ANY (\"Authors\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrDepartment_State",
                schema: "hr",
                table: "Departments",
                sql: "\"State\" IN ('Draft','Active','Retired','Cancelled') AND (\"ParentId\" IS NULL OR \"ParentId\" <> \"Id\") AND (\"State\" NOT IN ('Active','Retired') OR (\"EffectiveFrom\" IS NOT NULL AND \"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\" <> ALL (\"Authors\"))) AND ((\"State\" = 'Retired') = (\"EffectiveTo\" IS NOT NULL))");

            // Every account that ever saved, offered or corrected a handover is refused, also before an earlier acceptance.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION ship.guard_watch_handover_signature() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('ACCEPT','RETURN') AND EXISTS (
                    SELECT 1 FROM ship."WatchHandoverRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."HandoverId"=NEW."HandoverId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','OFFER','CORRECT'))
                  THEN RAISE EXCEPTION 'Relieving officer prepared this handover' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION ship.guard_watch_handover_signature() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('ACCEPT','RETURN') AND EXISTS (
                    SELECT 1 FROM ship."WatchHandoverRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."HandoverId"=NEW."HandoverId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','OFFER','CORRECT')
                      AND r."Revision" > COALESCE((SELECT max(a."Revision") FROM ship."WatchHandoverRevisions" a
                        WHERE a."TenantId"=NEW."TenantId" AND a."HandoverId"=NEW."HandoverId" AND a."Action"='ACCEPT'), 0))
                  THEN RAISE EXCEPTION 'Relieving officer prepared this handover' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrLeaveRequest_Authors",
                schema: "hr",
                table: "LeaveRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrLeaveRequest_State",
                schema: "hr",
                table: "LeaveRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrDepartment_Authors",
                schema: "hr",
                table: "Departments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrDepartment_State",
                schema: "hr",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "Authors",
                schema: "hr",
                table: "LeaveRequests");

            migrationBuilder.DropColumn(
                name: "Authors",
                schema: "hr",
                table: "Departments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrLeaveRequest_State",
                schema: "hr",
                table: "LeaveRequests",
                sql: "\"State\" IN ('Draft','Submitted','Approved','CancelRequested','Rejected','Cancelled') AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL)) AND (\"State\" NOT IN ('Approved','CancelRequested','Rejected') OR \"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR (\"DecidedBy\" <> \"CreatedBy\" AND \"DecidedBy\" <> \"PreparedBy\" AND \"SubmittedBy\" IS NOT NULL AND \"DecidedBy\" <> \"SubmittedBy\")) AND (\"State\" <> 'CancelRequested' OR \"CancelRequestedBy\" IS NOT NULL) AND (\"CancelDecidedBy\" IS NULL OR (\"State\" = 'Cancelled' AND \"CancelRequestedBy\" IS NOT NULL AND \"CancelDecidedBy\" <> \"CancelRequestedBy\")) AND (\"State\" <> 'Cancelled' OR \"DecidedBy\" IS NULL OR \"CancelDecidedBy\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrDepartment_State",
                schema: "hr",
                table: "Departments",
                sql: "\"State\" IN ('Draft','Active','Retired','Cancelled') AND (\"ParentId\" IS NULL OR \"ParentId\" <> \"Id\") AND (\"State\" NOT IN ('Active','Retired') OR (\"EffectiveFrom\" IS NOT NULL AND \"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\" AND \"ApprovedBy\" <> \"PreparedBy\")) AND ((\"State\" = 'Retired') = (\"EffectiveTo\" IS NOT NULL))");
        }
    }
}
