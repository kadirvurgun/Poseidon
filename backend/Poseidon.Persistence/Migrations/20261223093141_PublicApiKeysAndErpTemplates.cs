using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PublicApiKeysAndErpTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ErpSystem",
                schema: "integration",
                table: "Profiles",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ApiKeys",
                schema: "integration",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SecretHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Hint = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    ScopesJson = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokeReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiKeys", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PublicApiKey_Revoked", "(\"RevokedBy\" IS NULL) = (\"RevokedAt\" IS NULL) AND (\"RevokedAt\" IS NULL) = (\"RevokeReason\" IS NULL)");
                    table.CheckConstraint("CK_PublicApiKey_Values", "\"Revision\" >= 1 AND \"SecretHash\" ~ '^[0-9a-f]{64}$' AND length(\"Hint\") = 6 AND \"ExpiresAt\" > \"CreatedAt\" AND length(btrim(\"Name\")) BETWEEN 2 AND 120 AND \"ScopesJson\" <> '[]'");
                    table.ForeignKey(
                        name: "FK_PublicApiKeys_Company",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_IntegrationProfile_Erp",
                schema: "integration",
                table: "Profiles",
                sql: "\"ErpSystem\" IS NULL OR (\"ConnectorType\" = 'ERP' AND \"ErpSystem\" IN ('SAP_S4HANA','D365_BC','LOGO'))");

            migrationBuilder.CreateIndex(
                name: "IX_ApiKeys_TenantId_CompanyId",
                schema: "integration",
                table: "ApiKeys",
                columns: new[] { "TenantId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_PublicApiKeys_Created",
                schema: "integration",
                table: "ApiKeys",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PublicApiKeys_SecretHash",
                schema: "integration",
                table: "ApiKeys",
                column: "SecretHash",
                unique: true);

            // NP-08: an API key is never deleted; after issue only a revocation may change it (who, when, why, revision), once.
            migrationBuilder.Sql("""
                CREATE TRIGGER "ApiKeys_NoDelete" BEFORE DELETE OR TRUNCATE ON integration."ApiKeys" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE FUNCTION integration.api_key_revoke_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD."RevokedAt" IS NOT NULL OR NEW."RevokedAt" IS NULL OR NEW."TenantId" <> OLD."TenantId" OR NEW."Id" <> OLD."Id" OR NEW."CompanyId" IS DISTINCT FROM OLD."CompanyId"
                        OR NEW."Name" <> OLD."Name" OR NEW."SecretHash" <> OLD."SecretHash" OR NEW."Hint" <> OLD."Hint" OR NEW."ScopesJson" <> OLD."ScopesJson" OR NEW."ExpiresAt" <> OLD."ExpiresAt"
                        OR NEW."CreatedBy" <> OLD."CreatedBy" OR NEW."CreatedAt" <> OLD."CreatedAt" OR NEW."Revision" <> OLD."Revision" + 1 THEN
                        RAISE EXCEPTION 'api_key_revoke_only' USING ERRCODE = '55000';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "ApiKeys_RevokeOnly" BEFORE UPDATE ON integration."ApiKeys" FOR EACH ROW EXECUTE FUNCTION integration.api_key_revoke_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Issued keys are attributed records of who could read what; going back would drop them.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM integration."ApiKeys") THEN RAISE EXCEPTION 'api_key_rollback_refused: API keys exist; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                DROP FUNCTION IF EXISTS integration.api_key_revoke_only() CASCADE;
                """);
            migrationBuilder.DropTable(
                name: "ApiKeys",
                schema: "integration");

            migrationBuilder.DropCheckConstraint(
                name: "CK_IntegrationProfile_Erp",
                schema: "integration",
                table: "Profiles");

            migrationBuilder.DropColumn(
                name: "ErpSystem",
                schema: "integration",
                table: "Profiles");
        }
    }
}
