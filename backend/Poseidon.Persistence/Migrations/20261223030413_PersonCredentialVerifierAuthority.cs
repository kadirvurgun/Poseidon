using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersonCredentialVerifierAuthority : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PersonCredentialVerification_Values",
                schema: "crew",
                table: "PersonCredentialVerifications");

            migrationBuilder.AddColumn<Guid>(
                name: "AuthorityId",
                schema: "crew",
                table: "PersonCredentialVerifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AuthorityRoleId",
                schema: "crew",
                table: "PersonCredentialVerifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AuthorityVesselId",
                schema: "crew",
                table: "PersonCredentialVerifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PersonCredentialVerification_Values",
                schema: "crew",
                table: "PersonCredentialVerifications",
                sql: "\"Decision\" IN ('Verified','Rejected','Inconclusive') AND \"CredentialRevision\">0 AND \"Sequence\">0 AND (\"Decision\"<>'Rejected' OR \"ReasonCode\" IS NOT NULL) AND ((\"AuthorityId\" IS NULL AND \"AuthorityRoleId\" IS NULL AND \"AuthorityVesselId\" IS NULL) OR (\"AuthorityId\" IS NOT NULL AND \"AuthorityRoleId\" IS NOT NULL AND \"AuthorityVesselId\" IS NOT NULL AND \"Decision\"='Verified'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PersonCredentialVerification_Values",
                schema: "crew",
                table: "PersonCredentialVerifications");

            migrationBuilder.DropColumn(
                name: "AuthorityId",
                schema: "crew",
                table: "PersonCredentialVerifications");

            migrationBuilder.DropColumn(
                name: "AuthorityRoleId",
                schema: "crew",
                table: "PersonCredentialVerifications");

            migrationBuilder.DropColumn(
                name: "AuthorityVesselId",
                schema: "crew",
                table: "PersonCredentialVerifications");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PersonCredentialVerification_Values",
                schema: "crew",
                table: "PersonCredentialVerifications",
                sql: "\"Decision\" IN ('Verified','Rejected','Inconclusive') AND \"CredentialRevision\">0 AND \"Sequence\">0 AND (\"Decision\"<>'Rejected' OR \"ReasonCode\" IS NOT NULL)");
        }
    }
}
