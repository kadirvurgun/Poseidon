using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfflineOutcomeVesselResultIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderOfflineOutcome_VesselResult",
                schema: "offline",
                table: "WorkOrderOutcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentOfflineOutcome_VesselResult",
                schema: "offline",
                table: "RiskAssessmentOutcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkOfflineOutcome_VesselResult",
                schema: "offline",
                table: "PermitToWorkOutcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });

            migrationBuilder.CreateIndex(
                name: "IX_OfflineOutcome_VesselResult",
                schema: "offline",
                table: "Outcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });

            migrationBuilder.CreateIndex(
                name: "IX_TugOperationOfflineOutcome_VesselResult",
                schema: "tug",
                table: "OperationOfflineOutcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });

            migrationBuilder.CreateIndex(
                name: "IX_TugOfflineOutcome_VesselResult",
                schema: "tug",
                table: "OfflineOutcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });

            migrationBuilder.CreateIndex(
                name: "IX_DailyOfflineOutcome_VesselResult",
                schema: "offline",
                table: "DailyOutcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });

            migrationBuilder.CreateIndex(
                name: "IX_CertificateRenewalOfflineOutcome_VesselResult",
                schema: "offline",
                table: "CertificateRenewalOutcomes",
                columns: new[] { "TenantId", "VesselId", "Result" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WorkOrderOfflineOutcome_VesselResult",
                schema: "offline",
                table: "WorkOrderOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_RiskAssessmentOfflineOutcome_VesselResult",
                schema: "offline",
                table: "RiskAssessmentOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_PermitToWorkOfflineOutcome_VesselResult",
                schema: "offline",
                table: "PermitToWorkOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_OfflineOutcome_VesselResult",
                schema: "offline",
                table: "Outcomes");

            migrationBuilder.DropIndex(
                name: "IX_TugOperationOfflineOutcome_VesselResult",
                schema: "tug",
                table: "OperationOfflineOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_TugOfflineOutcome_VesselResult",
                schema: "tug",
                table: "OfflineOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_DailyOfflineOutcome_VesselResult",
                schema: "offline",
                table: "DailyOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_CertificateRenewalOfflineOutcome_VesselResult",
                schema: "offline",
                table: "CertificateRenewalOutcomes");
        }
    }
}
