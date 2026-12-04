using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManagementOfChange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MocRecords",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    MocNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedRevision = table.Column<long>(type: "bigint", nullable: true),
                    RiskRevision = table.Column<long>(type: "bigint", nullable: true),
                    ApprovedRevision = table.Column<long>(type: "bigint", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MocRecords", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_MocRecords_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_MocRecord_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL AND \"SubmittedRevision\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL) AND (\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND \"RiskRevision\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_MocRecords_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MocRevisions",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MocId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MocRevisions", x => new { x.TenantId, x.MocId, x.Revision });
                    table.CheckConstraint("CK_MocRevision_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','REVIEW','RETURN','REJECT','APPROVE','CANCEL','REVISE','SYNTHETIC_INCOMPLETE_DRAFT')");
                    table.ForeignKey(
                        name: "FK_MocRevision_Head",
                        columns: x => new { x.TenantId, x.VesselId, x.MocId },
                        principalSchema: "hse",
                        principalTable: "MocRecords",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MocVessels",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MocId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeadVesselId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MocVessels", x => new { x.TenantId, x.MocId, x.VesselId });
                    table.ForeignKey(
                        name: "FK_MocVessel_Head",
                        columns: x => new { x.TenantId, x.LeadVesselId, x.MocId },
                        principalSchema: "hse",
                        principalTable: "MocRecords",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MocVessel_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MocDecisions",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    MocId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedRevision = table.Column<long>(type: "bigint", nullable: false),
                    ReviewType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MocDecisions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_MocDecision_Kind", "\"ReviewType\" IN ('TECHNICAL','SAFETY','OPERATIONS','APPROVAL') AND \"Decision\" IN ('APPROVE','RETURN','REJECT') AND (\"ReviewType\"<>'APPROVAL' OR \"Decision\"='APPROVE') AND length(\"Reason\")>=10");
                    table.ForeignKey(
                        name: "FK_MocDecision_Submission",
                        columns: x => new { x.TenantId, x.MocId, x.SubmittedRevision },
                        principalSchema: "hse",
                        principalTable: "MocRevisions",
                        principalColumns: new[] { "TenantId", "MocId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MocDecisions_TenantId_MocId_SubmittedRevision_ReviewType",
                schema: "hse",
                table: "MocDecisions",
                columns: new[] { "TenantId", "MocId", "SubmittedRevision", "ReviewType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MocRecords_TenantId_MocNo",
                schema: "hse",
                table: "MocRecords",
                columns: new[] { "TenantId", "MocNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MocRecords_TenantId_VesselId_SavedAt_Id",
                schema: "hse",
                table: "MocRecords",
                columns: new[] { "TenantId", "VesselId", "SavedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_MocRevisions_TenantId_VesselId_MocId",
                schema: "hse",
                table: "MocRevisions",
                columns: new[] { "TenantId", "VesselId", "MocId" });

            migrationBuilder.CreateIndex(
                name: "IX_MocVessels_TenantId_LeadVesselId_MocId",
                schema: "hse",
                table: "MocVessels",
                columns: new[] { "TenantId", "LeadVesselId", "MocId" });

            migrationBuilder.CreateIndex(
                name: "IX_MocVessels_TenantId_VesselId",
                schema: "hse",
                table: "MocVessels",
                columns: new[] { "TenantId", "VesselId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MocDecisions",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "MocVessels",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "MocRevisions",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "MocRecords",
                schema: "hse");
        }
    }
}
