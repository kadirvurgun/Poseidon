using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrainingTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TrainingTypes",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ValidityMonths = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Active"),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingTypes", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_TrainingTypes_Category", "\"Category\" IN ('Stcw', 'Company', 'Familiarization', 'Other')");
                    table.CheckConstraint("CK_TrainingTypes_Inactive", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_TrainingTypes_Revision", "\"Revision\" >= 1");
                    table.CheckConstraint("CK_TrainingTypes_Status", "\"Status\" IN ('Active', 'Inactive')");
                    table.CheckConstraint("CK_TrainingTypes_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 200");
                    table.CheckConstraint("CK_TrainingTypes_Validity", "\"ValidityMonths\" IS NULL OR \"ValidityMonths\" BETWEEN 1 AND 240");
                    table.ForeignKey(
                        name: "FK_TrainingTypes_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingTypes_Code",
                schema: "core",
                table: "TrainingTypes",
                columns: new[] { "TenantId", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrainingTypes",
                schema: "core");
        }
    }
}
