using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SimopsReviewRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssetId",
                schema: "hse",
                table: "WorkPermitIsolations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SimopsReviews",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MembershipJson = table.Column<string>(type: "text", nullable: true),
                    MembershipHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SimopsReviews", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_SimopsReviews_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_SimopsReview_State", "\"Revision\">0 AND length(\"ContentHash\")=64 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','APPROVED','REJECTED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"MembershipHash\" IS NULL OR length(\"MembershipHash\")=64) AND ((\"MembershipHash\" IS NULL)=(\"MembershipJson\" IS NULL)) AND (\"State\" NOT IN ('IN_REVIEW','APPROVED','REJECTED') OR \"MembershipHash\" IS NOT NULL AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL) AND (\"Decision\" IS NULL AND \"DecidedBy\" IS NULL AND \"DecidedAt\" IS NULL AND \"DecisionReason\" IS NULL OR \"Decision\" IN ('APPROVE','RETURN','REJECT') AND \"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND \"DecisionReason\" IS NOT NULL AND \"DecidedBy\"<>\"SubmittedBy\") AND (\"State\"<>'APPROVED' OR \"Decision\"='APPROVE') AND (\"State\"<>'REJECTED' OR \"Decision\"='REJECT') AND (\"State\" NOT IN ('DRAFT','IN_REVIEW') OR \"Decision\" IS NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','WITHDRAWN') AND \"SubmittedBy\" IS NULL AND \"Decision\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SimopsReview_Permit",
                        columns: x => new { x.TenantId, x.VesselId, x.PermitId },
                        principalSchema: "hse",
                        principalTable: "WorkPermits",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SimopsReviewEvents",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MembershipJson = table.Column<string>(type: "text", nullable: true),
                    MembershipHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SimopsReviewEvents", x => new { x.TenantId, x.ReviewId, x.Revision });
                    table.CheckConstraint("CK_SimopsReviewEvent_Values", "\"Revision\">0 AND length(\"ContentHash\")=64 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','APPROVED','REJECTED','WITHDRAWN') AND \"Action\" IN ('CREATE','EDIT','SUBMIT','APPROVE','RETURN','REJECT','REVISE','WITHDRAW') AND (\"Action\" NOT IN ('SUBMIT','APPROVE','RETURN','REJECT','REVISE','WITHDRAW') OR \"Reason\" IS NOT NULL) AND (\"MembershipHash\" IS NULL OR length(\"MembershipHash\")=64)");
                    table.ForeignKey(
                        name: "FK_SimopsReviewEvent_Head",
                        columns: x => new { x.TenantId, x.VesselId, x.ReviewId },
                        principalSchema: "hse",
                        principalTable: "SimopsReviews",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermitIsolations_TenantId_VesselId_AssetId",
                schema: "hse",
                table: "WorkPermitIsolations",
                columns: new[] { "TenantId", "VesselId", "AssetId" });

            migrationBuilder.CreateIndex(
                name: "IX_SimopsReviewEvents_TenantId_VesselId_ReviewId",
                schema: "hse",
                table: "SimopsReviewEvents",
                columns: new[] { "TenantId", "VesselId", "ReviewId" });

            migrationBuilder.CreateIndex(
                name: "IX_SimopsReviews_LivePermit",
                schema: "hse",
                table: "SimopsReviews",
                columns: new[] { "TenantId", "PermitId" },
                unique: true,
                filter: "\"State\"<>'WITHDRAWN'");

            migrationBuilder.CreateIndex(
                name: "IX_SimopsReviews_TenantId_VesselId_PermitId_SavedAt",
                schema: "hse",
                table: "SimopsReviews",
                columns: new[] { "TenantId", "VesselId", "PermitId", "SavedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SimopsReviewEvents",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "SimopsReviews",
                schema: "hse");

            migrationBuilder.DropIndex(
                name: "IX_WorkPermitIsolations_TenantId_VesselId_AssetId",
                schema: "hse",
                table: "WorkPermitIsolations");

            migrationBuilder.DropColumn(
                name: "AssetId",
                schema: "hse",
                table: "WorkPermitIsolations");
        }
    }
}
