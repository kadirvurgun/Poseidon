using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantBrandingLogo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "Logo",
                schema: "config",
                table: "TenantBrandings",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LogoHeight",
                schema: "config",
                table: "TenantBrandings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoType",
                schema: "config",
                table: "TenantBrandings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LogoWidth",
                schema: "config",
                table: "TenantBrandings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantBranding_Logo",
                schema: "config",
                table: "TenantBrandings",
                sql: "(\"Logo\" IS NULL)=(\"LogoType\" IS NULL) AND (\"Logo\" IS NULL)=(\"LogoWidth\" IS NULL) AND (\"Logo\" IS NULL)=(\"LogoHeight\" IS NULL) AND (\"Logo\" IS NULL OR octet_length(\"Logo\") BETWEEN 1 AND 131072 AND \"LogoType\" IN ('image/png','image/jpeg') AND \"LogoWidth\" BETWEEN 16 AND 1024 AND \"LogoHeight\" BETWEEN 16 AND 512)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantBranding_Logo",
                schema: "config",
                table: "TenantBrandings");

            migrationBuilder.DropColumn(
                name: "Logo",
                schema: "config",
                table: "TenantBrandings");

            migrationBuilder.DropColumn(
                name: "LogoHeight",
                schema: "config",
                table: "TenantBrandings");

            migrationBuilder.DropColumn(
                name: "LogoType",
                schema: "config",
                table: "TenantBrandings");

            migrationBuilder.DropColumn(
                name: "LogoWidth",
                schema: "config",
                table: "TenantBrandings");
        }
    }
}
