using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfflineLeaseWindows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LeaseWindows",
                schema: "offline",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Module = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AuthorityDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Grants = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaseWindows", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_OfflineLeaseWindow_Module", "\"Module\" IN ('Crew','Daily','WorkOrder','SafetyEvent','CertRenewal','Tug')");
                    table.CheckConstraint("CK_OfflineLeaseWindow_Range", "\"ExpiresAt\" > \"IssuedAt\"");
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaseWindows_TenantId_Module_EnrollmentId_ActorId_IssuedAt",
                schema: "offline",
                table: "LeaseWindows",
                columns: new[] { "TenantId", "Module", "EnrollmentId", "ActorId", "IssuedAt" });
            // OFF-01: issued lease windows are append-only evidence (same guard as offline lineage).
            migrationBuilder.Sql("""
CREATE TRIGGER offline_lease_window_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON offline."LeaseWindows" FOR EACH STATEMENT EXECUTE FUNCTION offline.reject_lineage_mutation();
""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS offline_lease_window_immutable ON offline.\"LeaseWindows\";");
            migrationBuilder.DropTable(
                name: "LeaseWindows",
                schema: "offline");
        }
    }
}
