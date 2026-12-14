using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SystemAdministratorSelfApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantRoleRevisions_Closed",
                schema: "identity",
                table: "TenantRoleRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantDefinition_State",
                schema: "config",
                table: "TenantDefinitions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_IdentityPolicyRevisions_Closed",
                schema: "identity",
                table: "IdentityPolicyRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.AddColumn<bool>(
                name: "SelfApproved",
                schema: "identity",
                table: "TenantRoleRevisions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SelfApproved",
                schema: "config",
                table: "TenantDefinitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SelfApproved",
                schema: "identity",
                table: "IdentityPolicyRevisions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SystemAdministratorSelfApproval",
                schema: "identity",
                table: "IdentityPolicyRevisions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SelfApproved",
                schema: "config",
                table: "CompanyRules",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantRoleRevisions_Closed",
                schema: "identity",
                table: "TenantRoleRevisions",
                sql: "\"Revision\" >= 1 AND \"State\" IN ('Draft','Published','Superseded','Discarded') AND length(\"ContentHash\") = 64 AND length(\"Reason\") BETWEEN 1 AND 1000 AND length(\"AuthorId\") > 0 AND (\"SourceRevision\" IS NULL OR \"SourceRevision\" >= 1) AND ((\"State\" = 'Draft' AND \"PublishedBy\" IS NULL AND \"PublishedAt\" IS NULL AND \"ClosedAt\" IS NULL) OR (\"State\" = 'Discarded' AND \"PublishedBy\" IS NULL AND \"ClosedAt\" IS NOT NULL) OR (\"State\" IN ('Published','Superseded') AND \"PublishedBy\" IS NOT NULL AND \"PublishedAt\" IS NOT NULL AND (\"PublishedBy\" <> \"AuthorId\" OR \"SelfApproved\") AND length(\"Grants\") > 0)) AND (NOT \"SelfApproved\" OR \"PublishedBy\" = \"AuthorId\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TenantDefinition_State",
                schema: "config",
                table: "TenantDefinitions",
                sql: "\"Revision\">0 AND \"Kind\" IN ('LOOKUP_LIST','FIELD_SET','SEVERITY_POLICY') AND \"State\" IN ('DRAFT','PUBLISHED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"EffectiveFrom\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('PUBLISHED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"EffectiveTo\" IS NULL OR \"EffectiveTo\">=\"EffectiveFrom\") AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_IdentityPolicyRevisions_Closed",
                schema: "identity",
                table: "IdentityPolicyRevisions",
                sql: "\"State\" IN ('Draft','Approved','Rejected','Superseded') AND \"MfaMode\" IN ('Off','Optional','Required','RequiredForAdmins') AND \"Revision\" >= 1 AND \"PasswordMinLength\" BETWEEN 8 AND 64 AND \"PasswordMaxLength\" BETWEEN 64 AND 256 AND \"LockoutThreshold\" BETWEEN 3 AND 20 AND \"SessionMinutes\" BETWEEN 5 AND 720 AND length(\"Reason\") BETWEEN 1 AND 1000 AND ((\"State\" = 'Draft' AND \"DecidedBy\" IS NULL) OR (\"State\" = 'Superseded') OR (\"State\" IN ('Approved','Rejected') AND \"DecidedBy\" IS NOT NULL AND (\"DecidedBy\" <> \"AuthorId\" OR \"SelfApproved\"))) AND (NOT \"SelfApproved\" OR \"DecidedBy\" = \"AuthorId\")");

            // CyberInventoryRuleKind (QA RAD-005) came later and checks the complete list; this step adds its list unchecked, so going back and up
            // again keeps the rules of later kinds.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)" +
                ") NOT VALID;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Records are kept on the way back (as in every earlier step): a self-approved row cannot meet the older rule, so the
            // older constraints hold for new and changed rows only. The way up again validates the current ones.
            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantRoleRevisions_Closed",
                schema: "identity",
                table: "TenantRoleRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TenantDefinition_State",
                schema: "config",
                table: "TenantDefinitions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_IdentityPolicyRevisions_Closed",
                schema: "identity",
                table: "IdentityPolicyRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.DropColumn(
                name: "SelfApproved",
                schema: "identity",
                table: "TenantRoleRevisions");

            migrationBuilder.DropColumn(
                name: "SelfApproved",
                schema: "config",
                table: "TenantDefinitions");

            migrationBuilder.DropColumn(
                name: "SelfApproved",
                schema: "identity",
                table: "IdentityPolicyRevisions");

            migrationBuilder.DropColumn(
                name: "SystemAdministratorSelfApproval",
                schema: "identity",
                table: "IdentityPolicyRevisions");

            migrationBuilder.DropColumn(
                name: "SelfApproved",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.Sql("ALTER TABLE identity.\"TenantRoleRevisions\" ADD CONSTRAINT \"CK_TenantRoleRevisions_Closed\" CHECK (" +
                "\"Revision\" >= 1 AND \"State\" IN ('Draft','Published','Superseded','Discarded') AND length(\"ContentHash\") = 64 AND length(\"Reason\") BETWEEN 1 AND 1000 AND length(\"AuthorId\") > 0 AND (\"SourceRevision\" IS NULL OR \"SourceRevision\" >= 1) AND ((\"State\" = 'Draft' AND \"PublishedBy\" IS NULL AND \"PublishedAt\" IS NULL AND \"ClosedAt\" IS NULL) OR (\"State\" = 'Discarded' AND \"PublishedBy\" IS NULL AND \"ClosedAt\" IS NOT NULL) OR (\"State\" IN ('Published','Superseded') AND \"PublishedBy\" IS NOT NULL AND \"PublishedAt\" IS NOT NULL AND \"PublishedBy\" <> \"AuthorId\" AND length(\"Grants\") > 0))" +
                ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE config.\"TenantDefinitions\" ADD CONSTRAINT \"CK_TenantDefinition_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('LOOKUP_LIST','FIELD_SET','SEVERITY_POLICY') AND \"State\" IN ('DRAFT','PUBLISHED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"EffectiveFrom\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('PUBLISHED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"EffectiveTo\" IS NULL OR \"EffectiveTo\">=\"EffectiveFrom\") AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE identity.\"IdentityPolicyRevisions\" ADD CONSTRAINT \"CK_IdentityPolicyRevisions_Closed\" CHECK (" +
                "\"State\" IN ('Draft','Approved','Rejected','Superseded') AND \"MfaMode\" IN ('Off','Optional','Required','RequiredForAdmins') AND \"Revision\" >= 1 AND \"PasswordMinLength\" BETWEEN 8 AND 64 AND \"PasswordMaxLength\" BETWEEN 64 AND 256 AND \"LockoutThreshold\" BETWEEN 3 AND 20 AND \"SessionMinutes\" BETWEEN 5 AND 720 AND length(\"Reason\") BETWEEN 1 AND 1000 AND ((\"State\" = 'Draft' AND \"DecidedBy\" IS NULL) OR (\"State\" = 'Superseded') OR (\"State\" IN ('Approved','Rejected') AND \"DecidedBy\" IS NOT NULL AND \"DecidedBy\" <> \"AuthorId\"))" +
                ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");
        }
    }
}
