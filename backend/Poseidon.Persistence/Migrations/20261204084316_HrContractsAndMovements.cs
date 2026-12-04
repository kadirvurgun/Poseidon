using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrContractsAndMovements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.CreateTable(
                name: "ContractTypes",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    NoticeDays = table.Column<int>(type: "integer", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractTypes", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_ContractTypes_TenantId_Id_LegalEntityId", x => new { x.TenantId, x.Id, x.LegalEntityId });
                    table.CheckConstraint("CK_HrContractType", "\"State\" IN ('Draft','Active','Retired','Cancelled') AND (\"NoticeDays\" IS NULL OR \"NoticeDays\" BETWEEN 1 AND 365) AND (\"State\" NOT IN ('Active','Retired') OR (\"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\"))");
                    table.ForeignKey(
                        name: "FK_ContractTypes_Companies_TenantId_LegalEntityId",
                        columns: x => new { x.TenantId, x.LegalEntityId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExitPlans",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    EndAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    HandoverRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ImpactHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AppliedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AppliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExitPlans", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrExitPlan", "\"State\" IN ('Draft','InReview','Approved','Applied','Cancelled') AND \"CreatedBy\" = ANY (\"Authors\") AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL AND \"ImpactHash\" IS NOT NULL)) AND (\"State\" NOT IN ('Approved','Applied') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('Draft','InReview') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\"))) AND (\"State\" = 'Applied') = (\"AppliedBy\" IS NOT NULL) AND (\"AppliedBy\" IS NULL) = (\"AppliedAt\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_ExitPlans_Employments_TenantId_EmploymentId_PersonId_LegalE~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Transfers",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceEmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceLegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetEmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetLegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    BoundaryAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ChecklistRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ImpactHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SourceApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SourceApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TargetApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TargetApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AppliedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AppliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Transfers", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrTransfer", "\"State\" IN ('Draft','InReview','PartlyApproved','Approved','Applied','Cancelled') AND \"CreatedBy\" = ANY (\"Authors\") AND \"SourceLegalEntityId\" <> \"TargetLegalEntityId\" AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL AND \"ImpactHash\" IS NOT NULL AND \"ChecklistRef\" IS NOT NULL)) AND (\"State\" NOT IN ('Approved','Applied') OR (\"SourceApprovedBy\" IS NOT NULL AND \"TargetApprovedBy\" IS NOT NULL)) AND (\"State\" NOT IN ('Draft','InReview') OR (\"SourceApprovedBy\" IS NULL AND \"TargetApprovedBy\" IS NULL)) AND (\"SourceApprovedBy\" IS NULL) = (\"SourceApprovedAt\" IS NULL) AND (\"TargetApprovedBy\" IS NULL) = (\"TargetApprovedAt\" IS NULL) AND (\"SourceApprovedBy\" IS NULL OR NOT (\"SourceApprovedBy\" = ANY (\"Authors\"))) AND (\"TargetApprovedBy\" IS NULL OR NOT (\"TargetApprovedBy\" = ANY (\"Authors\"))) AND (\"SourceApprovedBy\" IS NULL OR \"TargetApprovedBy\" IS NULL OR \"SourceApprovedBy\" <> \"TargetApprovedBy\") AND (\"State\" = 'Applied') = (\"AppliedBy\" IS NOT NULL) AND (\"AppliedBy\" IS NULL) = (\"AppliedAt\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_Transfers_Employments_TenantId_SourceEmploymentId_PersonId_~",
                        columns: x => new { x.TenantId, x.SourceEmploymentId, x.PersonId, x.SourceLegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Transfers_Employments_TenantId_TargetEmploymentId_PersonId_~",
                        columns: x => new { x.TenantId, x.TargetEmploymentId, x.PersonId, x.TargetLegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Contracts",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousContractId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Rank = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    LastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    ZoneId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    SourceRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EvidenceState = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    EvidenceDecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EvidenceDecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActivatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EffectiveLastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    EndLastDay = table.Column<DateOnly>(type: "date", nullable: true),
                    EndSourceRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EndReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    EndRequestedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EndDecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EndDecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Contracts", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Contracts_TenantId_Id_EmploymentId", x => new { x.TenantId, x.Id, x.EmploymentId });
                    table.CheckConstraint("CK_HrContract_Content", "\"Kind\" IN ('Initial','Renewal','Correction') AND (\"Kind\" = 'Initial') = (\"PreviousContractId\" IS NULL) AND \"Rank\" IN ('Primary','Secondary') AND (\"LastDay\" IS NULL OR \"LastDay\" >= \"ValidFrom\") AND (\"SourceKind\" IS NULL) = (\"SourceRef\" IS NULL) AND \"CreatedBy\" = ANY (\"Authors\")");
                    table.CheckConstraint("CK_HrContract_Evidence", "\"EvidenceState\" IN ('NotProvided','PendingVerification','Verified','Rejected') AND (\"EvidenceState\" = 'NotProvided') = (\"SourceRef\" IS NULL) AND (\"EvidenceState\" IN ('Verified','Rejected')) = (\"EvidenceDecidedBy\" IS NOT NULL) AND (\"EvidenceDecidedBy\" IS NULL) = (\"EvidenceDecidedAt\" IS NULL) AND (\"EvidenceDecidedBy\" IS NULL OR NOT (\"EvidenceDecidedBy\" = ANY (\"Authors\")))");
                    table.CheckConstraint("CK_HrContract_State", "\"State\" IN ('Draft','InReview','Active','EndRequested','Terminated','Superseded','Cancelled') AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL)) AND (\"State\" IN ('Active','EndRequested','Terminated','Superseded')) = (\"ActivatedBy\" IS NOT NULL) AND (\"ActivatedBy\" IS NULL) = (\"ActivatedAt\" IS NULL) AND (\"ActivatedBy\" IS NULL OR NOT (\"ActivatedBy\" = ANY (\"Authors\"))) AND (\"ActivatedBy\" IS NULL OR \"EvidenceState\" = 'Verified') AND (\"State\" NOT IN ('EndRequested','Terminated') OR (\"EndRequestedBy\" IS NOT NULL AND \"EndLastDay\" IS NOT NULL AND \"EndSourceRef\" IS NOT NULL AND \"EndReasonCode\" IS NOT NULL)) AND (\"State\" = 'Terminated') = (\"EndDecidedBy\" IS NOT NULL) AND (\"EndDecidedBy\" IS NULL) = (\"EndDecidedAt\" IS NULL) AND (\"EndDecidedBy\" IS NULL OR \"EndDecidedBy\" <> \"EndRequestedBy\")");
                    table.ForeignKey(
                        name: "FK_Contracts_ContractTypes_TenantId_ContractTypeId_LegalEntity~",
                        columns: x => new { x.TenantId, x.ContractTypeId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "ContractTypes",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Contracts_Contracts_TenantId_PreviousContractId_EmploymentId",
                        columns: x => new { x.TenantId, x.PreviousContractId, x.EmploymentId },
                        principalSchema: "hr",
                        principalTable: "Contracts",
                        principalColumns: new[] { "TenantId", "Id", "EmploymentId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Contracts_Employments_TenantId_EmploymentId_PersonId_LegalE~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TenantId_ContractTypeId_LegalEntityId",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "ContractTypeId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TenantId_LegalEntityId_Code",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "LegalEntityId", "Code" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TenantId_PreviousContractId",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "PreviousContractId" },
                unique: true,
                filter: "\"PreviousContractId\" IS NOT NULL AND \"State\" <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TenantId_PreviousContractId_EmploymentId",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "PreviousContractId", "EmploymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TenantId_State_ValidFrom",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "State", "ValidFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractTypes_TenantId_LegalEntityId_Code",
                schema: "hr",
                table: "ContractTypes",
                columns: new[] { "TenantId", "LegalEntityId", "Code" },
                unique: true,
                filter: "\"State\" <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_ExitPlans_TenantId_EmploymentId",
                schema: "hr",
                table: "ExitPlans",
                columns: new[] { "TenantId", "EmploymentId" },
                unique: true,
                filter: "\"State\" IN ('Draft','InReview','Approved')");

            migrationBuilder.CreateIndex(
                name: "IX_ExitPlans_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "ExitPlans",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExitPlans_TenantId_State_EndAt",
                schema: "hr",
                table: "ExitPlans",
                columns: new[] { "TenantId", "State", "EndAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_TenantId_SourceEmploymentId",
                schema: "hr",
                table: "Transfers",
                columns: new[] { "TenantId", "SourceEmploymentId" },
                unique: true,
                filter: "\"State\" IN ('InReview','PartlyApproved','Approved')");

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_TenantId_SourceEmploymentId_PersonId_SourceLegalE~",
                schema: "hr",
                table: "Transfers",
                columns: new[] { "TenantId", "SourceEmploymentId", "PersonId", "SourceLegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_TenantId_State_BoundaryAt",
                schema: "hr",
                table: "Transfers",
                columns: new[] { "TenantId", "State", "BoundaryAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_TenantId_TargetEmploymentId",
                schema: "hr",
                table: "Transfers",
                columns: new[] { "TenantId", "TargetEmploymentId" },
                unique: true,
                filter: "\"State\" IN ('InReview','PartlyApproved','Approved')");

            migrationBuilder.CreateIndex(
                name: "IX_Transfers_TenantId_TargetEmploymentId_PersonId_TargetLegalE~",
                schema: "hr",
                table: "Transfers",
                columns: new[] { "TenantId", "TargetEmploymentId", "PersonId", "TargetLegalEntityId" });

            // One employment never has two approved primary contracts for the same day. The check waits for the commit because one
            // transaction shortens the replaced contract and activates the new one; a completely replaced contract holds no day.
            migrationBuilder.Sql("""
                ALTER TABLE hr."Contracts" ADD CONSTRAINT "EX_HrContract_Primary"
                  EXCLUDE USING gist ("TenantId" WITH =, "EmploymentId" WITH =, daterange("ValidFrom", "EffectiveLastDay", '[]') WITH &&)
                  WHERE ("Rank" = 'Primary' AND "State" IN ('Active','EndRequested','Terminated','Superseded') AND ("EffectiveLastDay" IS NULL OR "EffectiveLastDay" >= "ValidFrom"))
                  DEFERRABLE INITIALLY DEFERRED;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Append-only contract, exit and transfer decisions are never discarded: with such history the restored constraint fails and the rollback stops.
            migrationBuilder.DropTable(
                name: "Contracts",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "ExitPlans",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "Transfers",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "ContractTypes",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");
        }
    }
}
