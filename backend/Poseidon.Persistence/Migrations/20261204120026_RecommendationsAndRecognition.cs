using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecommendationsAndRecognition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "recognition");

            migrationBuilder.EnsureSchema(
                name: "recommendation");

            migrationBuilder.CreateTable(
                name: "Records",
                schema: "recognition",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ProgramId = table.Column<Guid>(type: "uuid", nullable: true),
                    NomineeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Records", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Records_TenantId_CompanyId_Id", x => new { x.TenantId, x.CompanyId, x.Id });
                    table.CheckConstraint("CK_RecognitionRecord_Independent", "\"State\" NOT IN ('PUBLISHED','APPROVED','REJECTED') OR NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text)) AND (\"NomineeId\" IS NULL OR \"NomineeId\"<>\"ActorId\")");
                    table.CheckConstraint("CK_RecognitionRecord_State", "\"Revision\">0 AND ((\"Kind\"='PROGRAM' AND \"Code\" IS NOT NULL AND \"ProgramId\" IS NULL AND \"NomineeId\" IS NULL AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','PUBLISHED','CLOSED')) OR (\"Kind\"='NOMINATION' AND \"Code\" IS NULL AND \"ProgramId\" IS NOT NULL AND \"NomineeId\" IS NOT NULL AND \"NomineeId\"<>\"CreatedBy\" AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','APPROVED','REJECTED','WITHDRAWN')))");
                    table.ForeignKey(
                        name: "FK_RecognitionRecord_Program",
                        columns: x => new { x.TenantId, x.CompanyId, x.ProgramId },
                        principalSchema: "recognition",
                        principalTable: "Records",
                        principalColumns: new[] { "TenantId", "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Records_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reviews",
                schema: "recommendation",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceRevision = table.Column<long>(type: "bigint", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Domain = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Priority = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ResumeOn = table.Column<DateOnly>(type: "date", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Disposition = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reviews", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Reviews_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_RecommendationReview_Independent", "(\"OwnerId\" IS NULL OR NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"OwnerId\"::text))) AND (\"State\"<>'CLOSED' OR \"ActorId\"=\"OwnerId\")");
                    table.CheckConstraint("CK_RecommendationReview_Origin", "(\"Origin\"='SERVICE_REPORT' AND \"SourceId\" IS NOT NULL AND \"SourceRevision\" IS NOT NULL AND \"SourceRevision\">0 AND \"Title\" IS NULL AND \"Text\" IS NULL) OR (\"Origin\"='PERSON' AND \"SourceId\" IS NULL AND \"SourceRevision\" IS NULL AND \"Title\" IS NOT NULL AND \"Text\" IS NOT NULL)");
                    table.CheckConstraint("CK_RecommendationReview_State", "\"Revision\">0 AND \"State\" IN ('OPEN','IN_REVIEW','DEFERRED','CLOSED','CANCELLED') AND \"Domain\" IN ('OPERATIONS','TECHNICAL','SAFETY','CREW','COMPLIANCE') AND \"Priority\" IN ('LOW','NORMAL','HIGH') AND \"Disposition\" IN ('NONE','ACKNOWLEDGED','DISMISSED','DUPLICATE') AND (\"State\"='CLOSED')=(\"Disposition\"<>'NONE') AND (\"State\"='DEFERRED')=(\"ResumeOn\" IS NOT NULL) AND (\"State\" NOT IN ('IN_REVIEW','DEFERRED','CLOSED') OR \"OwnerId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Reviews_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RecordEvents",
                schema: "recognition",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecordEvents", x => new { x.TenantId, x.RecordId, x.Revision });
                    table.CheckConstraint("CK_RecognitionEvent_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','PUBLISHED','CLOSED','APPROVED','REJECTED','WITHDRAWN') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','APPROVE','REJECT','RETURN','CLOSE','WITHDRAW')");
                    table.ForeignKey(
                        name: "FK_RecognitionEvent_Record",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "recognition",
                        principalTable: "Records",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReviewEvents",
                schema: "recommendation",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Disposition = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Priority = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ResumeOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewEvents", x => new { x.TenantId, x.ReviewId, x.Revision });
                    table.CheckConstraint("CK_RecommendationEvent_State", "\"Revision\">0 AND \"State\" IN ('OPEN','IN_REVIEW','DEFERRED','CLOSED','CANCELLED') AND \"ReasonCode\" IN ('CREATE','PLAN','BEGIN','DEFER','RESUME','CLOSE','CANCEL','REOPEN')");
                    table.ForeignKey(
                        name: "FK_RecommendationEvent_Review",
                        columns: x => new { x.TenantId, x.VesselId, x.ReviewId },
                        principalSchema: "recommendation",
                        principalTable: "Reviews",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Decisions",
                schema: "recognition",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AssessmentJson = table.Column<string>(type: "text", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    NomineeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Decisions", x => new { x.TenantId, x.RecordId, x.Revision });
                    table.CheckConstraint("CK_RecognitionDecision_Independent", "\"Decision\" IN ('APPROVE','REJECT','RETURN') AND length(\"Reason\")>=10 AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text)) AND (\"NomineeId\" IS NULL OR \"NomineeId\"<>\"ActorId\")");
                    table.ForeignKey(
                        name: "FK_RecognitionDecision_Event",
                        columns: x => new { x.TenantId, x.RecordId, x.Revision },
                        principalSchema: "recognition",
                        principalTable: "RecordEvents",
                        principalColumns: new[] { "TenantId", "RecordId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Records_TenantId_CompanyId_Code",
                schema: "recognition",
                table: "Records",
                columns: new[] { "TenantId", "CompanyId", "Code" },
                unique: true,
                filter: "\"Code\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Records_TenantId_CompanyId_ProgramId",
                schema: "recognition",
                table: "Records",
                columns: new[] { "TenantId", "CompanyId", "ProgramId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReviewEvents_TenantId_VesselId_ReviewId",
                schema: "recommendation",
                table: "ReviewEvents",
                columns: new[] { "TenantId", "VesselId", "ReviewId" });

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_TenantId_SourceId_SourceRevision",
                schema: "recommendation",
                table: "Reviews",
                columns: new[] { "TenantId", "SourceId", "SourceRevision" },
                unique: true,
                filter: "\"SourceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_TenantId_VesselId_State",
                schema: "recommendation",
                table: "Reviews",
                columns: new[] { "TenantId", "VesselId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Decisions",
                schema: "recognition");

            migrationBuilder.DropTable(
                name: "ReviewEvents",
                schema: "recommendation");

            migrationBuilder.DropTable(
                name: "RecordEvents",
                schema: "recognition");

            migrationBuilder.DropTable(
                name: "Reviews",
                schema: "recommendation");

            migrationBuilder.DropTable(
                name: "Records",
                schema: "recognition");
        }
    }
}
