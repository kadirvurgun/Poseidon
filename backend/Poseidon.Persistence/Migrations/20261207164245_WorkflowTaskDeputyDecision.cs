using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkflowTaskDeputyDecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks");

            migrationBuilder.AddColumn<bool>(
                name: "DecidedAsDeputy",
                schema: "workflow",
                table: "Tasks",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks",
                sql: "\"State\" IN ('OPEN','DONE','REASSIGNED','CLOSED') AND (\"State\"='DONE')=(\"Outcome\" IS NOT NULL) AND (\"Outcome\" IS NULL)=(\"DecidedBy\" IS NULL) AND (\"Outcome\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('APPROVE','REJECT','RETURN')) AND (\"Step\" IS NOT NULL OR \"DecidedBy\" IS NULL OR \"DecidedBy\"=\"AssigneeId\" AND NOT \"DecidedAsDeputy\" OR \"DecidedBy\"<>\"AssigneeId\" AND \"DecidedAsDeputy\") AND (NOT \"DecidedAsDeputy\" OR \"Step\" IS NULL AND \"DecidedBy\" IS NOT NULL) AND (\"EscalateAt\" IS NULL)=(\"EscalationId\" IS NULL) AND \"DueAt\">\"OpenedAt\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "DecidedAsDeputy",
                schema: "workflow",
                table: "Tasks");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks",
                sql: "\"State\" IN ('OPEN','DONE','REASSIGNED','CLOSED') AND (\"State\"='DONE')=(\"Outcome\" IS NOT NULL) AND (\"Outcome\" IS NULL)=(\"DecidedBy\" IS NULL) AND (\"Outcome\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('APPROVE','REJECT','RETURN')) AND (\"Step\" IS NOT NULL OR \"DecidedBy\" IS NULL OR \"DecidedBy\"=\"AssigneeId\") AND (\"EscalateAt\" IS NULL)=(\"EscalationId\" IS NULL) AND \"DueAt\">\"OpenedAt\"");
        }
    }
}
