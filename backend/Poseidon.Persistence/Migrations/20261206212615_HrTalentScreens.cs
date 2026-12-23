using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrTalentScreens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PositionDefinitions",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Department = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RankLevel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RequiredCertificates = table.Column<string[]>(type: "text[]", nullable: false),
                    RequiredCompetences = table.Column<string[]>(type: "text[]", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PositionDefinitions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrPositionDefinition", "\"State\" IN ('Active','Retired') AND \"Revision\" > 0 AND cardinality(\"RequiredCertificates\") <= 32 AND cardinality(\"RequiredCompetences\") <= 32");
                    table.ForeignKey(
                        name: "FK_PositionDefinitions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TrainingPlanItems",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequirementId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequirementCode = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PlannedDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Provider = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CompletedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CompletedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VerificationState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    VerifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingPlanItems", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrTrainingPlanItem", "\"State\" IN ('Planned','Scheduled','Completed','Cancelled') AND \"Source\" IN ('MatrixGap','Manual') AND \"VerificationState\" IN ('NotVerified','Verified') AND \"Revision\" > 0");
                    table.CheckConstraint("CK_HrTrainingPlanItem_Completion", "(\"State\" = 'Completed') = (\"CompletedOn\" IS NOT NULL AND \"CompletedBy\" IS NOT NULL) AND (\"VerificationState\" = 'Verified') = (\"VerifiedBy\" IS NOT NULL AND \"VerifiedAt\" IS NOT NULL) AND (\"VerificationState\" = 'NotVerified' OR (\"State\" = 'Completed' AND \"VerifiedBy\" <> \"CompletedBy\"))");
                    table.CheckConstraint("CK_HrTrainingPlanItem_Gap", "\"Source\" <> 'MatrixGap' OR \"RequirementId\" IS NOT NULL");
                    table.CheckConstraint("CK_HrTrainingPlanItem_Scheduled", "\"State\" <> 'Scheduled' OR (\"PlannedDate\" IS NOT NULL AND \"Provider\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_TrainingPlanItems_Persons_TenantId_PersonId",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TrainingPlanItems_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PositionDefinitionRevisions",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Department = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RankLevel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RequiredCertificates = table.Column<string[]>(type: "text[]", nullable: false),
                    RequiredCompetences = table.Column<string[]>(type: "text[]", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Change = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ActorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PositionDefinitionRevisions", x => new { x.TenantId, x.DefinitionId, x.Revision });
                    table.CheckConstraint("CK_HrPositionDefinitionRevision", "\"Revision\" > 0 AND \"State\" IN ('Active','Retired') AND \"Change\" IN ('Create','Edit','Retire','Reactivate')");
                    table.ForeignKey(
                        name: "FK_PositionDefinitionRevisions_PositionDefinitions_TenantId_De~",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "hr",
                        principalTable: "PositionDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PositionLinks",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CrewPositionId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    LinkedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PositionLinks", x => new { x.TenantId, x.CrewPositionId });
                    table.CheckConstraint("CK_HrPositionLink", "\"Revision\" > 0");
                    table.ForeignKey(
                        name: "FK_PositionLinks_PositionDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "hr",
                        principalTable: "PositionDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PositionLinks_Positions_TenantId_CrewPositionId_VesselId",
                        columns: x => new { x.TenantId, x.CrewPositionId, x.VesselId },
                        principalSchema: "crew",
                        principalTable: "Positions",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "QualificationReviews",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    PositionDefinitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OpenedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QualificationReviews", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrQualificationReview", "\"State\" IN ('Open','NeedsInfo','Accepted','Rejected') AND \"Revision\" > 0");
                    table.ForeignKey(
                        name: "FK_QualificationReviews_Persons_TenantId_PersonId",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QualificationReviews_PositionDefinitions_TenantId_PositionD~",
                        columns: x => new { x.TenantId, x.PositionDefinitionId },
                        principalSchema: "hr",
                        principalTable: "PositionDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QualificationReviews_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TrainingPlanEvents",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    VerificationState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ActorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingPlanEvents", x => new { x.TenantId, x.ItemId, x.Revision });
                    table.CheckConstraint("CK_HrTrainingPlanEvent", "\"Revision\" > 0 AND \"Action\" IN ('Create','Edit','Schedule','Complete','Cancel','Verify') AND \"State\" IN ('Planned','Scheduled','Completed','Cancelled') AND \"VerificationState\" IN ('NotVerified','Verified')");
                    table.ForeignKey(
                        name: "FK_TrainingPlanEvents_TrainingPlanItems_TenantId_ItemId",
                        columns: x => new { x.TenantId, x.ItemId },
                        principalSchema: "hr",
                        principalTable: "TrainingPlanItems",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "QualificationDecisions",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    EvidenceRefs = table.Column<string[]>(type: "text[]", nullable: false),
                    ReviewerId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QualificationDecisions", x => new { x.TenantId, x.ReviewId, x.Sequence });
                    table.CheckConstraint("CK_HrQualificationDecision", "\"Sequence\" > 0 AND \"Decision\" IN ('Accepted','Rejected','NeedsInfo') AND cardinality(\"EvidenceRefs\") <= 16 AND (\"Decision\" <> 'Accepted' OR cardinality(\"EvidenceRefs\") > 0)");
                    table.ForeignKey(
                        name: "FK_QualificationDecisions_QualificationReviews_TenantId_Review~",
                        columns: x => new { x.TenantId, x.ReviewId },
                        principalSchema: "hr",
                        principalTable: "QualificationReviews",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PositionDefinitions_TenantId_Code",
                schema: "hr",
                table: "PositionDefinitions",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PositionLinks_TenantId_CrewPositionId_VesselId",
                schema: "hr",
                table: "PositionLinks",
                columns: new[] { "TenantId", "CrewPositionId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_PositionLinks_TenantId_DefinitionId",
                schema: "hr",
                table: "PositionLinks",
                columns: new[] { "TenantId", "DefinitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_QualificationReviews_TenantId_PersonId",
                schema: "hr",
                table: "QualificationReviews",
                columns: new[] { "TenantId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_QualificationReviews_TenantId_PositionDefinitionId",
                schema: "hr",
                table: "QualificationReviews",
                columns: new[] { "TenantId", "PositionDefinitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_QualificationReviews_TenantId_State",
                schema: "hr",
                table: "QualificationReviews",
                columns: new[] { "TenantId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_QualificationReviews_TenantId_VesselId",
                schema: "hr",
                table: "QualificationReviews",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingPlanItems_TenantId_PersonId",
                schema: "hr",
                table: "TrainingPlanItems",
                columns: new[] { "TenantId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingPlanItems_TenantId_PersonId_RequirementId",
                schema: "hr",
                table: "TrainingPlanItems",
                columns: new[] { "TenantId", "PersonId", "RequirementId" },
                unique: true,
                filter: "\"RequirementId\" IS NOT NULL AND \"State\" IN ('Planned','Scheduled')");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingPlanItems_TenantId_VesselId",
                schema: "hr",
                table: "TrainingPlanItems",
                columns: new[] { "TenantId", "VesselId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PositionDefinitionRevisions",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "PositionLinks",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "QualificationDecisions",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "TrainingPlanEvents",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "QualificationReviews",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "TrainingPlanItems",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "PositionDefinitions",
                schema: "hr");
        }
    }
}
