using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OfflineLeaseWindowProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // OFF-01 QA: marks the single window derived lazily (audited SaveChanges, not SQL backfill) for an
            // enrollment issued before window history existed. Constant default: metadata-only, fires no UPDATE trigger.
            migrationBuilder.AddColumn<bool>(
                name: "LegacyDerived",
                schema: "offline",
                table: "LeaseWindows",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LegacyDerived",
                schema: "offline",
                table: "LeaseWindows");
        }
    }
}
