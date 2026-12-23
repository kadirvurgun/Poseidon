using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfflinePolicySettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PolicySettings",
                schema: "offline",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProposedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProposalReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SupersededAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PolicySettings", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_OfflinePolicySetting_State", "\"Revision\">0 AND \"State\" IN ('PROPOSED','APPROVED','SUPERSEDED','REJECTED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL)=(\"DecisionReason\" IS NULL) AND (\"State\"='PROPOSED')=(\"DecidedBy\" IS NULL) AND (\"State\"='SUPERSEDED')=(\"SupersededAt\" IS NOT NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED','REJECTED') OR \"DecidedBy\"<>\"ProposedBy\") AND (\"State\"<>'WITHDRAWN' OR \"DecidedBy\"=\"ProposedBy\") AND \"ProposedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_PolicySettings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OfflinePolicySetting_OneOpen",
                schema: "offline",
                table: "PolicySettings",
                columns: new[] { "TenantId", "State" },
                unique: true,
                filter: "\"State\" IN ('PROPOSED','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "IX_PolicySettings_TenantId_Revision",
                schema: "offline",
                table: "PolicySettings",
                columns: new[] { "TenantId", "Revision" },
                unique: true);

            // OFF-09: setting revisions are decision history; they are never deleted or truncated (transitions go through the audited SaveChanges guard).
            migrationBuilder.Sql("""
                CREATE TRIGGER "OfflinePolicySettings_NoDelete" BEFORE DELETE OR TRUNCATE ON offline."PolicySettings" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "OfflinePolicySettings_NoDelete" ON offline."PolicySettings";
                """);

            migrationBuilder.DropTable(
                name: "PolicySettings",
                schema: "offline");
        }
    }
}
