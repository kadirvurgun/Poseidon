using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrDepartments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.CreateTable(
                name: "Departments",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PreparedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Departments_TenantId_Id_LegalEntityId", x => new { x.TenantId, x.Id, x.LegalEntityId });
                    table.CheckConstraint("CK_HrDepartment_Period", "\"EffectiveTo\" IS NULL OR (\"EffectiveFrom\" IS NOT NULL AND \"EffectiveTo\" > \"EffectiveFrom\")");
                    table.CheckConstraint("CK_HrDepartment_State", "\"State\" IN ('Draft','Active','Retired','Cancelled') AND (\"ParentId\" IS NULL OR \"ParentId\" <> \"Id\") AND (\"State\" NOT IN ('Active','Retired') OR (\"EffectiveFrom\" IS NOT NULL AND \"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\" AND \"ApprovedBy\" <> \"PreparedBy\")) AND ((\"State\" = 'Retired') = (\"EffectiveTo\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_Departments_Companies_TenantId_LegalEntityId",
                        columns: x => new { x.TenantId, x.LegalEntityId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Departments_Departments_TenantId_ParentId_LegalEntityId",
                        columns: x => new { x.TenantId, x.ParentId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Departments",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_TenantId_LegalEntityId_Code",
                schema: "hr",
                table: "Departments",
                columns: new[] { "TenantId", "LegalEntityId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Departments_TenantId_ParentId_LegalEntityId",
                schema: "hr",
                table: "Departments",
                columns: new[] { "TenantId", "ParentId", "LegalEntityId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Append-only department decisions are never discarded: with such history the restored constraint fails and the rollback stops.
            migrationBuilder.DropTable(
                name: "Departments",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");
        }
    }
}
