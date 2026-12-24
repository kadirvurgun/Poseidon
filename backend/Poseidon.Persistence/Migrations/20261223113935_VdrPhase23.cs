using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VdrPhase23 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Settings",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProposedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProposalReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SupersededAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VdrSettings", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrSetting_State", "\"Revision\">0 AND \"State\" IN ('PROPOSED','APPROVED','SUPERSEDED','REJECTED','WITHDRAWN') AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL)=(\"DecisionReason\" IS NULL) AND (\"State\"='PROPOSED')=(\"DecidedBy\" IS NULL) AND (\"State\"='SUPERSEDED')=(\"SupersededAt\" IS NOT NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED','REJECTED') OR \"DecidedBy\"<>\"ProposedBy\") AND (\"State\"<>'WITHDRAWN' OR \"DecidedBy\"=\"ProposedBy\") AND \"ProposedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_VdrSetting_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Intakes",
                schema: "vdr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DeclaredSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ByteCount = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    PackageId = table.Column<Guid>(type: "uuid", nullable: true),
                    CopyId = table.Column<Guid>(type: "uuid", nullable: true),
                    SampleCount = table.Column<int>(type: "integer", nullable: false),
                    ExcludedCount = table.Column<int>(type: "integer", nullable: false),
                    SettingId = table.Column<Guid>(type: "uuid", nullable: false),
                    LocalRef = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ReceivedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VdrIntakes", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_VdrIntake_Shape", "\"State\" IN ('AUTO_RECEIVED_UNREVIEWED','HUMAN_REVIEWED','REJECTED','QUARANTINED') AND length(\"Sha256\")=64 AND length(\"DeclaredSha256\")=64 AND \"ByteCount\">0 AND \"ByteCount\"<=184320 AND \"SampleCount\">=0 AND \"ExcludedCount\">=0 AND (\"State\"='QUARANTINED')=(\"PackageId\" IS NULL) AND (\"PackageId\" IS NULL)=(\"CopyId\" IS NULL) AND (\"State\"='QUARANTINED')=(\"ErrorCode\" IS NOT NULL) AND (\"ErrorCode\" IS NULL OR \"ErrorCode\" IN ('HASH_MISMATCH','SCAN_FAILED')) AND (\"State\" IN ('HUMAN_REVIEWED','REJECTED'))=(\"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\"<>\"ReceivedBy\") AND (\"State\"<>'REJECTED' OR \"DecisionNote\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_VdrIntake_Case",
                        columns: x => new { x.TenantId, x.VesselId, x.CaseId },
                        principalSchema: "hse",
                        principalTable: "SafetyEvents",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VdrIntake_Device",
                        columns: x => new { x.TenantId, x.VesselId, x.DeviceId },
                        principalSchema: "vdr",
                        principalTable: "Devices",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VdrIntake_Setting",
                        columns: x => new { x.TenantId, x.SettingId },
                        principalSchema: "vdr",
                        principalTable: "Settings",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_TenantId_SettingId",
                schema: "vdr",
                table: "Intakes",
                columns: new[] { "TenantId", "SettingId" });

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_TenantId_VesselId_CaseId",
                schema: "vdr",
                table: "Intakes",
                columns: new[] { "TenantId", "VesselId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Intakes_TenantId_VesselId_DeviceId",
                schema: "vdr",
                table: "Intakes",
                columns: new[] { "TenantId", "VesselId", "DeviceId" });

            migrationBuilder.CreateIndex(
                name: "IX_VdrIntake_Copy",
                schema: "vdr",
                table: "Intakes",
                columns: new[] { "TenantId", "CopyId" });

            migrationBuilder.CreateIndex(
                name: "IX_VdrIntake_State",
                schema: "vdr",
                table: "Intakes",
                columns: new[] { "TenantId", "VesselId", "State" });

            migrationBuilder.CreateIndex(
                name: "UX_VdrIntake_Digest",
                schema: "vdr",
                table: "Intakes",
                columns: new[] { "TenantId", "DeviceId", "Sha256" },
                unique: true,
                filter: "\"State\" <> 'QUARANTINED'");

            migrationBuilder.CreateIndex(
                name: "UX_VdrSetting_OneOpen",
                schema: "vdr",
                table: "Settings",
                columns: new[] { "TenantId", "State" },
                unique: true,
                filter: "\"State\" IN ('PROPOSED','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "UX_VdrSetting_Revision",
                schema: "vdr",
                table: "Settings",
                columns: new[] { "TenantId", "Revision" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Intakes",
                schema: "vdr");

            migrationBuilder.DropTable(
                name: "Settings",
                schema: "vdr");
        }
    }
}
