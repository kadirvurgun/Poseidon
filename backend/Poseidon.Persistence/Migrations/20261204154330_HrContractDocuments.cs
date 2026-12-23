using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrContractDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DocumentFileId",
                schema: "hr",
                table: "Contracts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ContractFiles",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mime = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    Checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StorageReference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProviderVersion = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    ProviderETag = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    RetentionReference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ScannerReference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ScannedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractFiles", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_ContractFiles_TenantId_Id_ContractId", x => new { x.TenantId, x.Id, x.ContractId });
                    table.CheckConstraint("CK_HrContractFile", "\"State\" IN ('Pending','Receiving','CleanTransport','Abandoned') AND \"Length\" > 0 AND (\"State\" = 'CleanTransport') = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_ContractFiles_Contracts_TenantId_ContractId",
                        columns: x => new { x.TenantId, x.ContractId },
                        principalSchema: "hr",
                        principalTable: "Contracts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Contracts_TenantId_DocumentFileId_Id",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "DocumentFileId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractFiles_TenantId_ContractId",
                schema: "hr",
                table: "ContractFiles",
                columns: new[] { "TenantId", "ContractId" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractFiles_TenantId_State_CreatedAt",
                schema: "hr",
                table: "ContractFiles",
                columns: new[] { "TenantId", "State", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Contracts_ContractFiles_TenantId_DocumentFileId_Id",
                schema: "hr",
                table: "Contracts",
                columns: new[] { "TenantId", "DocumentFileId", "Id" },
                principalSchema: "hr",
                principalTable: "ContractFiles",
                principalColumns: new[] { "TenantId", "Id", "ContractId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Contracts_ContractFiles_TenantId_DocumentFileId_Id",
                schema: "hr",
                table: "Contracts");

            migrationBuilder.DropTable(
                name: "ContractFiles",
                schema: "hr");

            migrationBuilder.DropIndex(
                name: "IX_Contracts_TenantId_DocumentFileId_Id",
                schema: "hr",
                table: "Contracts");

            migrationBuilder.DropColumn(
                name: "DocumentFileId",
                schema: "hr",
                table: "Contracts");
        }
    }
}
