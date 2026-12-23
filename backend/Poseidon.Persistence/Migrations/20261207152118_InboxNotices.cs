using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InboxNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InboxNotices",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Topic = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    RecordKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Route = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    DedupeKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InboxNotices", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_InboxNotice_Shape", "\"Topic\" IN ('RECORD_RETURNED','RECORD_APPROVED','RECORD_REJECTED','TASK_ASSIGNED') AND \"RecordKind\" IN ('TENANT_DEFINITION','WORKFLOW_DEFINITION','WORKFLOW_SETTING','RISK_METHOD','RISK_TEMPLATE','RISK_ASSESSMENT','REWARD_DEFINITION','REWARD_REVIEW','REWARD_APPEAL','WORK_PERMIT','SAFETY_EVENT','SAFETY_INVESTIGATION','MOC','INTEGRATION_DEFINITION','HR_LEAVE_REQUEST','HR_CONTRACT','HR_PLACEMENT','HR_EXIT_PLAN','HR_TRANSFER','HR_SHIFT_ROSTER','WORKFLOW_TASK') AND \"Route\" LIKE '/app/%' AND \"RecipientId\" <> '00000000-0000-0000-0000-000000000000' AND (\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\")");
                });

            migrationBuilder.CreateIndex(
                name: "IX_InboxNotice_Recipient",
                schema: "engagement",
                table: "InboxNotices",
                columns: new[] { "TenantId", "RecipientId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_InboxNotice_Dedupe",
                schema: "engagement",
                table: "InboxNotices",
                columns: new[] { "TenantId", "DedupeKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InboxNotices",
                schema: "engagement");
        }
    }
}
