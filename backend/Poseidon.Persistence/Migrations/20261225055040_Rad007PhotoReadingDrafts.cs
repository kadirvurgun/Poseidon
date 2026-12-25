using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rad007PhotoReadingDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MeasurementReading_Source",
                schema: "technical",
                table: "MeasurementReadings");

            migrationBuilder.AddColumn<bool>(
                name: "VisionEnabled",
                schema: "core",
                table: "TenantAiSettings",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PhotoReadingDrafts",
                schema: "technical",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PointId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileRevision = table.Column<long>(type: "bigint", nullable: false),
                    FileChecksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Task = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PromptVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProviderCode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    ModelCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ReadStatus = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    SuggestedValue = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    SuggestedUnit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Confidence = table.Column<decimal>(type: "numeric(4,3)", precision: 4, scale: 3, nullable: true),
                    FailureCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AnsweredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReadingId = table.Column<Guid>(type: "uuid", nullable: true),
                    Provenance = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotoReadingDrafts", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PhotoReadingDrafts_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_PhotoReadingDraft_Decision", "((\"State\" IN ('CONFIRMED','REJECTED')) = (\"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL)) AND ((\"State\" = 'CONFIRMED') = (\"ReadingId\" IS NOT NULL)) AND (\"State\" <> 'REJECTED' OR \"DecisionReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_PhotoReadingDraft_Read", "(\"ReadStatus\" IS NULL OR \"ReadStatus\" IN ('READ','UNREADABLE','NOT_PRESENT')) AND ((\"ReadStatus\" = 'READ') = (\"SuggestedValue\" IS NOT NULL)) AND (\"Confidence\" IS NULL OR \"Confidence\" BETWEEN 0 AND 1) AND (\"State\" <> 'PENDING' OR \"ReadStatus\" IS NULL AND \"AnsweredAt\" IS NULL) AND (\"State\" <> 'SUGGESTED' OR \"ReadStatus\" = 'READ') AND (\"State\" <> 'UNREADABLE' OR \"ReadStatus\" IN ('UNREADABLE','NOT_PRESENT')) AND (\"State\" <> 'FAILED' OR \"FailureCode\" IS NOT NULL AND \"ReadStatus\" IS NULL)");
                    table.CheckConstraint("CK_PhotoReadingDraft_State", "\"State\" IN ('PENDING','SUGGESTED','UNREADABLE','FAILED','CONFIRMED','REJECTED') AND \"Task\" = 'METER_READING' AND \"Revision\" > 0 AND \"FileRevision\" > 0 AND \"Provenance\" = 'AiSuggestionUnverified'");
                    table.ForeignKey(
                        name: "FK_PhotoReadingDraft_File",
                        columns: x => new { x.TenantId, x.FileId },
                        principalSchema: "files",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoReadingDraft_Point",
                        columns: x => new { x.TenantId, x.VesselId, x.PointId },
                        principalSchema: "technical",
                        principalTable: "MeasurementPoints",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PhotoReadingDraft_Reading",
                        columns: x => new { x.TenantId, x.VesselId, x.ReadingId },
                        principalSchema: "technical",
                        principalTable: "MeasurementReadings",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MeasurementReading_Source",
                schema: "technical",
                table: "MeasurementReadings",
                sql: "\"SourceType\" IN ('MANUAL','DEVICE','IMPORT','PROPAGATED','PHOTO_CONFIRMED')");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoReadingDrafts_TenantId_FileId",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "FileId" });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoReadingDrafts_TenantId_ReadingId",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "ReadingId" },
                unique: true,
                filter: "\"ReadingId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PhotoReadingDrafts_TenantId_VesselId_PointId_RequestedAt",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "VesselId", "PointId", "RequestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PhotoReadingDrafts_TenantId_VesselId_ReadingId",
                schema: "technical",
                table: "PhotoReadingDrafts",
                columns: new[] { "TenantId", "VesselId", "ReadingId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhotoReadingDrafts",
                schema: "technical");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MeasurementReading_Source",
                schema: "technical",
                table: "MeasurementReadings");

            migrationBuilder.DropColumn(
                name: "VisionEnabled",
                schema: "core",
                table: "TenantAiSettings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MeasurementReading_Source",
                schema: "technical",
                table: "MeasurementReadings",
                sql: "\"SourceType\" IN ('MANUAL','DEVICE','IMPORT','PROPAGATED')");
        }
    }
}
