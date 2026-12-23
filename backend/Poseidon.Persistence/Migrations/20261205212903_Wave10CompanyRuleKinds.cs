using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    // Wave 10: PTW (PermitToWork) and IDEAS-RISK (IdeasRiskReviews) each wrote their own list of rule kinds; this is the joined list, checked against every row.
    public partial class Wave10CompanyRuleKinds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Going back and up again keeps the rules of kinds that came later. SystemAdministratorSelfApproval checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Rules of every kind are records of the company: going back keeps their rows. The list of the step before then holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");
        }
    }
}
