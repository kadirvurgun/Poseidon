using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeverityPolicyDefinition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantDefinition_State",
                schema: "config",
                table: "TenantDefinitions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantDefinition_State",
                schema: "config",
                table: "TenantDefinitions",
                sql: "\"Revision\">0 AND \"Kind\" IN ('LOOKUP_LIST','FIELD_SET','SEVERITY_POLICY') AND \"State\" IN ('DRAFT','PUBLISHED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"EffectiveFrom\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('PUBLISHED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"EffectiveTo\" IS NULL OR \"EffectiveTo\">=\"EffectiveFrom\") AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantDefinition_State",
                schema: "config",
                table: "TenantDefinitions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantDefinition_State",
                schema: "config",
                table: "TenantDefinitions",
                sql: "\"Revision\">0 AND \"Kind\" IN ('LOOKUP_LIST','FIELD_SET') AND \"State\" IN ('DRAFT','PUBLISHED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"EffectiveFrom\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('PUBLISHED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"EffectiveTo\" IS NULL OR \"EffectiveTo\">=\"EffectiveFrom\") AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
        }
    }
}
