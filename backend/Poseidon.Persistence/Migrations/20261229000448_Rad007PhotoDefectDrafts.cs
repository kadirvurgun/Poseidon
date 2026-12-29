using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rad007PhotoDefectDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PhotoReadingDraft_File",
                schema: "technical",
                table: "PhotoReadingDrafts");

            migrationBuilder.DropIndex(
                name: "IX_PhotoReadingDrafts_TenantId_FileId",
                schema: "technical",
                table: "PhotoReadingDrafts");

            migrationBuilder.CreateTable(
                name: "PhotoDefectDrafts",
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
                    ObservationStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    SuggestedKind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    SuggestedText = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    Confidence = table.Column<decimal>(type: "numeric(4,3)", precision: 4, scale: 3, nullable: true),
                    FailureCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DefectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Provenance = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoDefectDrafts", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PhotoDefectDrafts_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_PhotoDefectDraft_Answer", "(\"ObservationStatus\" IS NULL OR \"ObservationStatus\" IN ('OBSERVED','NOTHING_VISIBLE','UNREADABLE')) AND ((\"ObservationStatus\" = 'OBSERVED') = (\"SuggestedKind\" IS NOT NULL)) AND ((\"ObservationStatus\" = 'OBSERVED') = (\"SuggestedText\" IS NOT NULL)) AND (\"Confidence\" IS NULL OR \"Confidence\" BETWEEN 0 AND 1) AND (\"State\" <> 'PENDING' OR \"ObservationStatus\" IS NULL AND \"AnsweredAt\" IS NULL) AND (\"State\" <> 'SUGGESTED' OR \"ObservationStatus\" = 'OBSERVED') AND (\"State\" <> 'NOTHING_FOUND' OR \"ObservationStatus\" = 'NOTHING_VISIBLE') AND (\"State\" <> 'UNREADABLE' OR \"ObservationStatus\" = 'UNREADABLE') AND (\"State\" <> 'FAILED' OR \"FailureCode\" IS NOT NULL AND \"ObservationStatus\" IS NULL)");
                    table.CheckConstraint("CK_PhotoDefectDraft_Decision", "((\"State\" IN ('CONFIRMED','REJECTED')) = (\"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL)) AND ((\"State\" = 'CONFIRMED') = (\"DefectId\" IS NOT NULL)) AND (\"State\" <> 'REJECTED' OR \"DecisionReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_PhotoDefectDraft_State", "\"State\" IN ('PENDING','SUGGESTED','NOTHING_FOUND','UNREADABLE','FAILED','CONFIRMED','REJECTED') AND \"Task\" = 'DEFECT_OBSERVATION' AND \"Revision\" > 0 AND \"FileRevision\" > 0 AND \"Provenance\" = 'AiSuggestionUnverified'");
                    table.ForeignKey(
                        name: "FK_PhotoDefectDraft_Defect",
                        columns: x => new { x.TenantId, x.VesselId, x.DefectId },
                        principalSchema: "technical",
                        principalTable: "Defects",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoDefectDraft_File",
                        columns: x => new { x.TenantId, x.VesselId, x.FileId, x.FileRevision, x.FileChecksum },
                        principalSchema: "files",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "VesselId", "Id", "Revision", "Checksum" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoDefectDraft_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoReadingDrafts_TenantId_VesselId_FileId_FileRevision_Fi~",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "VesselId", "FileId", "FileRevision", "FileChecksum" });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoDefectDrafts_TenantId_DefectId",
                schema: "technical",
                table: "PhotoDefectDrafts",
                columns: new[] { "TenantId", "DefectId" },
                unique: true,
                filter: "\"DefectId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoDefectDrafts_TenantId_VesselId_DefectId",
                schema: "technical",
                table: "PhotoDefectDrafts",
                columns: new[] { "TenantId", "VesselId", "DefectId" });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoDefectDrafts_TenantId_VesselId_FileId_FileRevision_Fil~",
                schema: "technical",
                table: "PhotoDefectDrafts",
                columns: new[] { "TenantId", "VesselId", "FileId", "FileRevision", "FileChecksum" });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoDefectDrafts_TenantId_VesselId_RequestedAt",
                schema: "technical",
                table: "PhotoDefectDrafts",
                columns: new[] { "TenantId", "VesselId", "RequestedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_PhotoReadingDraft_File",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "VesselId", "FileId", "FileRevision", "FileChecksum" },
                principalSchema: "files",
                principalTable: "StoredFiles",
                principalColumns: new[] { "TenantId", "VesselId", "Id", "Revision", "Checksum" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PhotoReadingDraft_File",
                schema: "technical",
                table: "PhotoReadingDrafts");

            migrationBuilder.DropTable(
                name: "PhotoDefectDrafts",
                schema: "technical");

            migrationBuilder.DropIndex(
                name: "IX_PhotoReadingDrafts_TenantId_VesselId_FileId_FileRevision_Fi~",
                schema: "technical",
                table: "PhotoReadingDrafts");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoReadingDrafts_TenantId_FileId",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "FileId" });

            migrationBuilder.AddForeignKey(
                name: "FK_PhotoReadingDraft_File",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "FileId" },
                principalSchema: "files",
                principalTable: "StoredFiles",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
