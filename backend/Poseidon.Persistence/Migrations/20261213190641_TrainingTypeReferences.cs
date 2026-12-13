using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrainingTypeReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TrainingTypeId",
                schema: "hr",
                table: "TrainingPlanItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TrainingTypeId",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrainingPlanItems_TrainingType",
                schema: "hr",
                table: "TrainingPlanItems",
                columns: new[] { "TenantId", "TrainingTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_CompetenceRequirements_TrainingType",
                schema: "crew",
                table: "CompetenceRequirements",
                columns: new[] { "TenantId", "TrainingTypeId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CrewCompetenceRequirement_TrainingType",
                schema: "crew",
                table: "CompetenceRequirements",
                sql: "\"TrainingTypeId\" IS NULL OR \"RequirementType\" IN ('TRAINING', 'FAMILIARIZATION')");

            migrationBuilder.AddForeignKey(
                name: "FK_CompetenceRequirements_TrainingType",
                schema: "crew",
                table: "CompetenceRequirements",
                columns: new[] { "TenantId", "TrainingTypeId" },
                principalSchema: "core",
                principalTable: "TrainingTypes",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TrainingPlanItems_TrainingType",
                schema: "hr",
                table: "TrainingPlanItems",
                columns: new[] { "TenantId", "TrainingTypeId" },
                principalSchema: "core",
                principalTable: "TrainingTypes",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CompetenceRequirements_TrainingType",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropForeignKey(
                name: "FK_TrainingPlanItems_TrainingType",
                schema: "hr",
                table: "TrainingPlanItems");

            migrationBuilder.DropIndex(
                name: "IX_TrainingPlanItems_TrainingType",
                schema: "hr",
                table: "TrainingPlanItems");

            migrationBuilder.DropIndex(
                name: "IX_CompetenceRequirements_TrainingType",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CrewCompetenceRequirement_TrainingType",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "TrainingTypeId",
                schema: "hr",
                table: "TrainingPlanItems");

            migrationBuilder.DropColumn(
                name: "TrainingTypeId",
                schema: "crew",
                table: "CompetenceRequirements");
        }
    }
}
