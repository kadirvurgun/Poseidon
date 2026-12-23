using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManagementReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "governance");

            migrationBuilder.CreateTable(
                name: "ManagementReviews",
                schema: "governance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PeriodFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodTo = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagementReviews", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ManagementReview_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_PROGRESS','CANCELLED') AND \"Kind\" IN ('PERIODIC','EXTRAORDINARY') AND \"PeriodTo\">=\"PeriodFrom\" AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED'))");
                    table.ForeignKey(
                        name: "FK_ManagementReviews_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManagementReviewEvents",
                schema: "governance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagementReviewEvents", x => new { x.TenantId, x.ReviewId, x.Revision });
                    table.CheckConstraint("CK_ManagementReviewEvent_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_PROGRESS','CANCELLED') AND \"ReasonCode\" IN ('CREATE','PLAN_SAVE','MINUTES_SAVE','DECISION_SAVE','FACT','FACT_CORRECTION','CANCEL','SYNTHETIC_INCOMPLETE_DRAFT')");
                    table.ForeignKey(
                        name: "FK_ManagementReviewEvent_Head",
                        columns: x => new { x.TenantId, x.ReviewId },
                        principalSchema: "governance",
                        principalTable: "ManagementReviews",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManagementReviewFacts",
                schema: "governance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Disposition = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    AgendaKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: true),
                    PersonName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    SupersedesId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagementReviewFacts", x => new { x.TenantId, x.ReviewId, x.Id });
                    table.CheckConstraint("CK_ManagementReviewFact_Kind", "\"Kind\" IN ('SESSION_START','SESSION_FINISH','ATTENDANCE','DISCUSSION','DECISION_REPORTED','GENERAL') AND (\"OccurredAt\" IS NULL OR \"OccurredAt\"<=\"RecordedAt\") AND (\"SupersedesId\" IS NULL)=(\"CorrectionReason\" IS NULL) AND (\"Kind\"<>'ATTENDANCE' OR (\"PersonId\" IS NULL)<>(\"PersonName\" IS NULL)) AND (\"Kind\" IN ('SESSION_FINISH','ATTENDANCE'))=(\"Disposition\" IS NOT NULL) AND (\"OccurredAt\" IS NOT NULL OR \"Text\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ManagementReviewFact_Corrected",
                        columns: x => new { x.TenantId, x.ReviewId, x.SupersedesId },
                        principalSchema: "governance",
                        principalTable: "ManagementReviewFacts",
                        principalColumns: new[] { "TenantId", "ReviewId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ManagementReviewFact_Head",
                        columns: x => new { x.TenantId, x.ReviewId },
                        principalSchema: "governance",
                        principalTable: "ManagementReviews",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManagementReviewItems",
                schema: "governance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ItemKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ItemRevision = table.Column<long>(type: "bigint", nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagementReviewItems", x => new { x.TenantId, x.ReviewId, x.Kind, x.ItemKey, x.ItemRevision });
                    table.CheckConstraint("CK_ManagementReviewItem_Kind", "\"ItemRevision\">0 AND \"Kind\" IN ('PLAN','MINUTES','DECISION') AND (\"Kind\"='DECISION')=(\"ItemKey\"<>'')");
                    table.ForeignKey(
                        name: "FK_ManagementReviewItem_Head",
                        columns: x => new { x.TenantId, x.ReviewId },
                        principalSchema: "governance",
                        principalTable: "ManagementReviews",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ManagementReviewFacts_TenantId_ReviewId_SupersedesId",
                schema: "governance",
                table: "ManagementReviewFacts",
                columns: new[] { "TenantId", "ReviewId", "SupersedesId" },
                unique: true,
                filter: "\"SupersedesId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ManagementReviews_TenantId_CompanyId_ReviewNo",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "CompanyId", "ReviewNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManagementReviews_TenantId_SavedAt_Id",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "SavedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ManagementReviewEvents",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "ManagementReviewFacts",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "ManagementReviewItems",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "ManagementReviews",
                schema: "governance");
        }
    }
}
