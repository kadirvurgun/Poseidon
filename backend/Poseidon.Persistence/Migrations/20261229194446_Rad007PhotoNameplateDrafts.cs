using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rad007PhotoNameplateDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PhotoNameplateDrafts",
                schema: "technical",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileRevision = table.Column<long>(type: "bigint", nullable: false),
                    FileChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Task = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PromptVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProviderCode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    ModelCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReadStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    SuggestedMaker = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    SuggestedModel = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    SuggestedSerial = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Confidence = table.Column<decimal>(type: "numeric(4,3)", precision: 4, scale: 3, nullable: true),
                    FailureCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssetRevision = table.Column<long>(type: "bigint", nullable: true),
                    AppliedFields = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    Provenance = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoNameplateDrafts", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PhotoNameplateDrafts_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_PhotoNameplateDraft_Answer", "(\"ReadStatus\" IS NULL OR \"ReadStatus\" IN ('READ','UNREADABLE','NOT_PRESENT')) AND ((\"ReadStatus\" = 'READ') = (\"SuggestedMaker\" IS NOT NULL OR \"SuggestedModel\" IS NOT NULL OR \"SuggestedSerial\" IS NOT NULL)) AND (\"Confidence\" IS NULL OR \"Confidence\" BETWEEN 0 AND 1) AND (\"State\" <> 'PENDING' OR \"ReadStatus\" IS NULL AND \"AnsweredAt\" IS NULL) AND (\"State\" <> 'SUGGESTED' OR \"ReadStatus\" = 'READ') AND (\"State\" <> 'UNREADABLE' OR \"ReadStatus\" = 'UNREADABLE') AND (\"State\" <> 'NOT_FOUND' OR \"ReadStatus\" = 'NOT_PRESENT') AND (\"State\" <> 'FAILED' OR \"FailureCode\" IS NOT NULL AND \"ReadStatus\" IS NULL)");
                    table.CheckConstraint("CK_PhotoNameplateDraft_Decision", "((\"State\" IN ('CONFIRMED','REJECTED')) = (\"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL)) AND ((\"State\" = 'CONFIRMED') = (\"AssetId\" IS NOT NULL)) AND ((\"AssetId\" IS NULL) = (\"AssetRevision\" IS NULL)) AND ((\"AssetId\" IS NULL) = (\"AppliedFields\" IS NULL)) AND (\"AppliedFields\" IS NULL OR \"AppliedFields\" IN ('','MAKER','MODEL','SERIAL','MAKER,MODEL','MAKER,SERIAL','MODEL,SERIAL','MAKER,MODEL,SERIAL')) AND (\"State\" <> 'REJECTED' OR \"DecisionReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_PhotoNameplateDraft_State", "\"State\" IN ('PENDING','SUGGESTED','UNREADABLE','NOT_FOUND','FAILED','CONFIRMED','REJECTED') AND \"Task\" = 'NAMEPLATE_READING' AND \"Revision\" > 0 AND \"FileRevision\" > 0 AND \"Provenance\" = 'AiSuggestionUnverified'");
                    table.ForeignKey(
                        name: "FK_PhotoNameplateDraft_Asset",
                        columns: x => new { x.TenantId, x.VesselId, x.AssetId },
                        principalSchema: "technical",
                        principalTable: "Assets",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoNameplateDraft_File",
                        columns: x => new { x.TenantId, x.VesselId, x.FileId, x.FileRevision, x.FileChecksum },
                        principalSchema: "files",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "VesselId", "Id", "Revision", "Checksum" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoNameplateDraft_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoNameplateDrafts_TenantId_VesselId_AssetId",
                schema: "technical",
                table: "PhotoNameplateDrafts",
                columns: new[] { "TenantId", "VesselId", "AssetId" });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoNameplateDrafts_TenantId_VesselId_FileId_FileRevision_~",
                schema: "technical",
                table: "PhotoNameplateDrafts",
                columns: new[] { "TenantId", "VesselId", "FileId", "FileRevision", "FileChecksum" });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoNameplateDrafts_TenantId_VesselId_RequestedAt",
                schema: "technical",
                table: "PhotoNameplateDrafts",
                columns: new[] { "TenantId", "VesselId", "RequestedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhotoNameplateDrafts",
                schema: "technical");
        }
    }
}
