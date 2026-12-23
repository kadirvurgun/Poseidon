using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VesselIdentityHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "VesselIdentityEntries",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Attribute = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Value = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SupersedesId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VesselIdentityEntries", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_VesselIdentityEntries_Scope", x => new { x.TenantId, x.VesselId, x.Attribute, x.Id });
                    table.CheckConstraint("CK_VesselIdentityEntries_Attribute", "\"Attribute\" IN ('Name', 'Flag', 'RegisteredOwner', 'Operator', 'Mmsi', 'CallSign')");
                    table.CheckConstraint("CK_VesselIdentityEntries_CorrectionNote", "\"SupersedesId\" IS NULL OR \"Note\" IS NOT NULL");
                    table.CheckConstraint("CK_VesselIdentityEntries_Effective", "\"EffectiveFrom\" >= DATE '1850-01-01'");
                    table.CheckConstraint("CK_VesselIdentityEntries_Supersedes", "\"SupersedesId\" IS NULL OR \"SupersedesId\" <> \"Id\"");
                    table.CheckConstraint("CK_VesselIdentityEntries_Value", "length(btrim(\"Value\")) BETWEEN 1 AND 200");
                    table.ForeignKey(
                        name: "FK_VesselIdentityEntries_Supersedes",
                        columns: x => new { x.TenantId, x.VesselId, x.Attribute, x.SupersedesId },
                        principalSchema: "core",
                        principalTable: "VesselIdentityEntries",
                        principalColumns: new[] { "TenantId", "VesselId", "Attribute", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VesselIdentityEntries_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VesselIdentityEntries_History",
                schema: "core",
                table: "VesselIdentityEntries",
                columns: new[] { "TenantId", "VesselId", "Attribute", "EffectiveFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_VesselIdentityEntries_Supersedes",
                schema: "core",
                table: "VesselIdentityEntries",
                columns: new[] { "TenantId", "SupersedesId" },
                unique: true,
                filter: "\"SupersedesId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VesselIdentityEntries_TenantId_VesselId_Attribute_Supersede~",
                schema: "core",
                table: "VesselIdentityEntries",
                columns: new[] { "TenantId", "VesselId", "Attribute", "SupersedesId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VesselIdentityEntries",
                schema: "core");
        }
    }
}
