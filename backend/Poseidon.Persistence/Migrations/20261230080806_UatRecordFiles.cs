using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UatRecordFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecordFiles",
                schema: "assurance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    OwnerKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CertificateId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Mime = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Length = table.Column<long>(type: "bigint", nullable: false),
                    Checksum = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UploadedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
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
                    table.PrimaryKey("PK_RecordFiles", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RecordFile", "\"State\" IN ('Pending','Receiving','CleanTransport','Abandoned','Withdrawn') AND \"OwnerKind\" IN ('CERTIFICATE','INVOICE') AND \"Length\" > 0 AND (\"OwnerKind\" = 'CERTIFICATE') = (\"CertificateId\" IS NOT NULL) AND (\"OwnerKind\" = 'INVOICE') = (\"InvoiceId\" IS NOT NULL) AND (\"OwnerKind\" = 'INVOICE' OR \"VesselId\" IS NOT NULL) AND (\"State\" IN ('CleanTransport','Withdrawn')) = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_RecordFiles_Certificate",
                        columns: x => new { x.TenantId, x.CertificateId },
                        principalSchema: "assurance",
                        principalTable: "Certificates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RecordFiles_Invoice",
                        columns: x => new { x.TenantId, x.InvoiceId },
                        principalSchema: "finance",
                        principalTable: "Invoices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecordFiles_TenantId_CertificateId_CreatedAt",
                schema: "assurance",
                table: "RecordFiles",
                columns: new[] { "TenantId", "CertificateId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RecordFiles_TenantId_InvoiceId_CreatedAt",
                schema: "assurance",
                table: "RecordFiles",
                columns: new[] { "TenantId", "InvoiceId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RecordFiles_TenantId_State_CreatedAt",
                schema: "assurance",
                table: "RecordFiles",
                columns: new[] { "TenantId", "State", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RecordFiles_TenantId_UploadedBy_Key",
                schema: "assurance",
                table: "RecordFiles",
                columns: new[] { "TenantId", "UploadedBy", "Key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecordFiles",
                schema: "assurance");
        }
    }
}
