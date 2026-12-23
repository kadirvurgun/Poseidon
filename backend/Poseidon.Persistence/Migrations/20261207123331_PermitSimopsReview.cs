using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PermitSimopsReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkPermit_State",
                schema: "hse",
                table: "WorkPermits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkPermitEvent_Values",
                schema: "hse",
                table: "WorkPermitEvents");

            migrationBuilder.AddColumn<string>(
                name: "SimopsReviewHash",
                schema: "hse",
                table: "WorkPermits",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SimopsReviewedAt",
                schema: "hse",
                table: "WorkPermits",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SimopsReviewedBy",
                schema: "hse",
                table: "WorkPermits",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkPermit_State",
                schema: "hse",
                table: "WorkPermits",
                sql: "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED','CANCELLED') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"State\" IN ('DRAFT','CANCELLED') OR \"SubmittedBy\" IS NOT NULL) AND (\"State\" NOT IN ('ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED') OR \"ApprovedBy\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL AND \"ApprovedBy\"<>\"SubmittedBy\") AND (\"State\" NOT IN ('HANDBACK_PENDING','CLOSED') OR \"HandbackJson\" IS NOT NULL AND \"HandbackBy\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedBy\" IS NULL AND \"SubmittedBy\" IS NULL AND \"SimopsReviewHash\" IS NULL) AND (\"SimopsReviewHash\" IS NULL AND \"SimopsReviewedBy\" IS NULL AND \"SimopsReviewedAt\" IS NULL OR length(\"SimopsReviewHash\")=64 AND \"SimopsReviewedBy\" IS NOT NULL AND \"SimopsReviewedAt\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkPermitEvent_Values",
                schema: "hse",
                table: "WorkPermitEvents",
                sql: "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED','CANCELLED') AND \"Action\" IN ('CREATE','EDIT','SUBMIT','RETURN','REJECT','APPROVE','ACTIVATE','SUSPEND','RESUME','HANDBACK','CLOSE','CANCEL','ISOLATION_ADD','ISOLATION_APPLY','ISOLATION_VERIFY','ISOLATION_REMOVE','GAS_RECORD','SIMOPS_REVIEW') AND (\"Action\" NOT IN ('RETURN','REJECT','APPROVE','SUSPEND','RESUME','CLOSE','CANCEL','SIMOPS_REVIEW') OR \"Reason\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkPermit_State",
                schema: "hse",
                table: "WorkPermits");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkPermitEvent_Values",
                schema: "hse",
                table: "WorkPermitEvents");

            migrationBuilder.DropColumn(
                name: "SimopsReviewHash",
                schema: "hse",
                table: "WorkPermits");

            migrationBuilder.DropColumn(
                name: "SimopsReviewedAt",
                schema: "hse",
                table: "WorkPermits");

            migrationBuilder.DropColumn(
                name: "SimopsReviewedBy",
                schema: "hse",
                table: "WorkPermits");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkPermit_State",
                schema: "hse",
                table: "WorkPermits",
                sql: "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED','CANCELLED') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"State\" IN ('DRAFT','CANCELLED') OR \"SubmittedBy\" IS NOT NULL) AND (\"State\" NOT IN ('ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED') OR \"ApprovedBy\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL AND \"ApprovedBy\"<>\"SubmittedBy\") AND (\"State\" NOT IN ('HANDBACK_PENDING','CLOSED') OR \"HandbackJson\" IS NOT NULL AND \"HandbackBy\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedBy\" IS NULL AND \"SubmittedBy\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkPermitEvent_Values",
                schema: "hse",
                table: "WorkPermitEvents",
                sql: "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED','CANCELLED') AND \"Action\" IN ('CREATE','EDIT','SUBMIT','RETURN','REJECT','APPROVE','ACTIVATE','SUSPEND','RESUME','HANDBACK','CLOSE','CANCEL','ISOLATION_ADD','ISOLATION_APPLY','ISOLATION_VERIFY','ISOLATION_REMOVE','GAS_RECORD') AND (\"Action\" NOT IN ('RETURN','REJECT','APPROVE','SUSPEND','RESUME','CLOSE','CANCEL') OR \"Reason\" IS NOT NULL)");
        }
    }
}
