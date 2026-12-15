using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EquipmentLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_Draft",
                schema: "technical",
                table: "Assets");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StatusChangedAt",
                schema: "technical",
                table: "Assets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                schema: "technical",
                table: "Assets",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_Inactive",
                schema: "technical",
                table: "Assets",
                sql: "\"Status\" <> 'Inactive' OR \"StatusReason\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_Status",
                schema: "technical",
                table: "Assets",
                sql: "\"Status\" IN ('Draft','Active','Inactive')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_StatusChange",
                schema: "technical",
                table: "Assets",
                sql: "\"Status\" = 'Draft' OR \"StatusChangedAt\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Active and inactive equipment are records of the company; the earlier draft-only CHECK cannot hold them. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM technical."Assets" WHERE "Status" <> 'Draft')
                THEN RAISE EXCEPTION 'equipment_lifecycle_rollback_refused: active or inactive equipment exists; the earlier draft-only schema cannot hold it' USING ERRCODE = '55000'; END IF; END $$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_Inactive",
                schema: "technical",
                table: "Assets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_Status",
                schema: "technical",
                table: "Assets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asset_StatusChange",
                schema: "technical",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "StatusChangedAt",
                schema: "technical",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                schema: "technical",
                table: "Assets");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asset_Draft",
                schema: "technical",
                table: "Assets",
                sql: "\"Status\" = 'Draft'");
        }
    }
}
