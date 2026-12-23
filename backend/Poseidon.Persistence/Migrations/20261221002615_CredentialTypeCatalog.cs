using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CredentialTypeCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PersonCredential_Values",
                schema: "crew",
                table: "PersonCredentials");

            migrationBuilder.CreateTable(
                name: "CredentialTypes",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Group = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    StcwReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DefaultValidityMonths = table.Column<int>(type: "integer", nullable: true),
                    NoExpiryAllowed = table.Column<bool>(type: "boolean", nullable: false),
                    EndorsementRequired = table.Column<bool>(type: "boolean", nullable: false),
                    NoticeDays = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Substitutes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedBy = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CredentialTypes", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CredentialType_Values", "\"State\" IN ('Draft', 'Active', 'Retired', 'Cancelled') AND \"Group\" IN ('Coc', 'Endorsement', 'Cop', 'Medical', 'Identity', 'CompanyTraining') AND \"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 200 AND \"Revision\">0 AND (\"DefaultValidityMonths\" IS NULL OR \"DefaultValidityMonths\" BETWEEN 1 AND 240) AND NOT (\"NoExpiryAllowed\" AND \"DefaultValidityMonths\" IS NOT NULL) AND (\"State\"<>'Active' OR \"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\"<>\"CreatedBy\")");
                    table.ForeignKey(
                        name: "FK_CredentialTypes_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CredentialTypeRevisions",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CredentialTypeRevisions", x => new { x.TenantId, x.TypeId, x.Revision });
                    table.CheckConstraint("CK_CredentialTypeRevision_Values", "\"State\" IN ('Draft', 'Active', 'Retired', 'Cancelled') AND \"Revision\">0");
                    table.ForeignKey(
                        name: "FK_CredentialTypeRevisions_CredentialTypes_TenantId_TypeId",
                        columns: x => new { x.TenantId, x.TypeId },
                        principalSchema: "crew",
                        principalTable: "CredentialTypes",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PersonCredential_Values",
                schema: "crew",
                table: "PersonCredentials",
                sql: "\"State\" IN ('Draft','Submitted','Verified','Rejected','Superseded','Cancelled') AND (\"ExpiryKind\" IS NULL OR \"ExpiryKind\" IN ('Dated','NoStatedExpiry','Unknown')) AND \"Revision\">0 AND (\"State\" IN ('Draft','Rejected','Cancelled') OR \"IssueDate\" IS NULL OR \"ExpiryDate\" IS NULL OR \"ExpiryDate\">=\"IssueDate\") AND (\"State\" IN ('Draft','Rejected','Cancelled') OR \"TypeCode\" IS NOT NULL AND \"Issuer\" IS NOT NULL AND \"IssueDate\" IS NOT NULL AND \"ExpiryKind\" IN ('Dated','NoStatedExpiry') AND (\"ExpiryKind\"<>'Dated' OR \"ExpiryDate\" IS NOT NULL) AND (\"Number\" IS NOT NULL OR \"NumberAbsentReason\" IS NOT NULL)) AND (\"SupersedesCredentialId\" IS NULL OR \"SupersedesCredentialId\"<>\"Id\")");

            migrationBuilder.CreateIndex(
                name: "IX_CredentialTypes_OpenCode",
                schema: "crew",
                table: "CredentialTypes",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "\"State\" IN ('Draft', 'Active')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CredentialTypeRevisions",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "CredentialTypes",
                schema: "crew");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PersonCredential_Values",
                schema: "crew",
                table: "PersonCredentials");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PersonCredential_Values",
                schema: "crew",
                table: "PersonCredentials",
                sql: "\"State\" IN ('Draft','Submitted','Verified','Rejected','Superseded','Cancelled') AND (\"ExpiryKind\" IS NULL OR \"ExpiryKind\" IN ('Dated','NoStatedExpiry','Unknown')) AND \"Revision\">0 AND (\"IssueDate\" IS NULL OR \"ExpiryDate\" IS NULL OR \"ExpiryDate\">=\"IssueDate\") AND (\"State\" IN ('Draft','Rejected','Cancelled') OR \"TypeCode\" IS NOT NULL AND \"Issuer\" IS NOT NULL AND \"IssueDate\" IS NOT NULL AND \"ExpiryKind\" IN ('Dated','NoStatedExpiry') AND (\"ExpiryKind\"<>'Dated' OR \"ExpiryDate\" IS NOT NULL) AND (\"Number\" IS NOT NULL OR \"NumberAbsentReason\" IS NOT NULL)) AND (\"SupersedesCredentialId\" IS NULL OR \"SupersedesCredentialId\"<>\"Id\")");
        }
    }
}
