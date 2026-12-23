using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersonCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PersonCredentialId",
                schema: "crew",
                table: "Credentials",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PersonCredentialFiles",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_PersonCredentialFiles", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PersonCredentialFiles_TenantId_Id_CredentialId", x => new { x.TenantId, x.Id, x.CredentialId });
                    table.CheckConstraint("CK_PersonCredentialFile", "\"State\" IN ('Pending','Receiving','CleanTransport','Abandoned') AND \"Length\" > 0 AND (\"State\" = 'CleanTransport') = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "PersonCredentials",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    NormalizedNumber = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    NumberAbsentReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Issuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IssuingCountryCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    NoExpiryReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Limitations = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    VesselTypeScope = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    StcwReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EndorsementNumber = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    EndorsementExpiry = table.Column<DateOnly>(type: "date", nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    EvidenceFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SupersedesCredentialId = table.Column<Guid>(type: "uuid", nullable: true),
                    LegacyCredentialId = table.Column<Guid>(type: "uuid", nullable: true),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedBy = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonCredentials", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PersonCredentials_TenantId_Id_PersonId", x => new { x.TenantId, x.Id, x.PersonId });
                    table.CheckConstraint("CK_PersonCredential_Values", "\"State\" IN ('Draft','Submitted','Verified','Rejected','Superseded','Cancelled') AND (\"ExpiryKind\" IS NULL OR \"ExpiryKind\" IN ('Dated','NoStatedExpiry','Unknown')) AND \"Revision\">0 AND (\"IssueDate\" IS NULL OR \"ExpiryDate\" IS NULL OR \"ExpiryDate\">=\"IssueDate\") AND (\"State\" IN ('Draft','Rejected','Cancelled') OR \"TypeCode\" IS NOT NULL AND \"Issuer\" IS NOT NULL AND \"IssueDate\" IS NOT NULL AND \"ExpiryKind\" IN ('Dated','NoStatedExpiry') AND (\"ExpiryKind\"<>'Dated' OR \"ExpiryDate\" IS NOT NULL) AND (\"Number\" IS NOT NULL OR \"NumberAbsentReason\" IS NOT NULL)) AND (\"SupersedesCredentialId\" IS NULL OR \"SupersedesCredentialId\"<>\"Id\")");
                    table.ForeignKey(
                        name: "FK_PersonCredentials_PersonCredentialFiles_TenantId_EvidenceFi~",
                        columns: x => new { x.TenantId, x.EvidenceFileId, x.Id },
                        principalSchema: "crew",
                        principalTable: "PersonCredentialFiles",
                        principalColumns: new[] { "TenantId", "Id", "CredentialId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonCredentials_PersonCredentials_TenantId_SupersedesCred~",
                        columns: x => new { x.TenantId, x.SupersedesCredentialId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "PersonCredentials",
                        principalColumns: new[] { "TenantId", "Id", "PersonId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonCredentials_Persons_TenantId_PersonId",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PersonCredentialRevisions",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonCredentialRevisions", x => new { x.TenantId, x.CredentialId, x.Revision });
                    table.ForeignKey(
                        name: "FK_PersonCredentialRevisions_PersonCredentials_TenantId_Creden~",
                        columns: x => new { x.TenantId, x.CredentialId },
                        principalSchema: "crew",
                        principalTable: "PersonCredentials",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PersonCredentialVerifications",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: false),
                    CredentialRevision = table.Column<long>(type: "bigint", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Rationale = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EvidenceFileId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonCredentialVerifications", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PersonCredentialVerification_Values", "\"Decision\" IN ('Verified','Rejected','Inconclusive') AND \"CredentialRevision\">0 AND \"Sequence\">0 AND (\"Decision\"<>'Rejected' OR \"ReasonCode\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PersonCredentialVerifications_PersonCredentialFiles_TenantI~",
                        columns: x => new { x.TenantId, x.EvidenceFileId, x.CredentialId },
                        principalSchema: "crew",
                        principalTable: "PersonCredentialFiles",
                        principalColumns: new[] { "TenantId", "Id", "CredentialId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PersonCredentialVerifications_PersonCredentials_TenantId_Cr~",
                        columns: x => new { x.TenantId, x.CredentialId },
                        principalSchema: "crew",
                        principalTable: "PersonCredentials",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Credentials_TenantId_PersonCredentialId",
                schema: "crew",
                table: "Credentials",
                columns: new[] { "TenantId", "PersonCredentialId" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentialFiles_TenantId_CredentialId",
                schema: "crew",
                table: "PersonCredentialFiles",
                columns: new[] { "TenantId", "CredentialId" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentialFiles_TenantId_State_CreatedAt",
                schema: "crew",
                table: "PersonCredentialFiles",
                columns: new[] { "TenantId", "State", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentials_TenantId_EvidenceFileId_Id",
                schema: "crew",
                table: "PersonCredentials",
                columns: new[] { "TenantId", "EvidenceFileId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentials_TenantId_LegacyCredentialId",
                schema: "crew",
                table: "PersonCredentials",
                columns: new[] { "TenantId", "LegacyCredentialId" },
                unique: true,
                filter: "\"LegacyCredentialId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentials_TenantId_PersonId_State",
                schema: "crew",
                table: "PersonCredentials",
                columns: new[] { "TenantId", "PersonId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentials_TenantId_PersonId_TypeCode_NormalizedNumb~",
                schema: "crew",
                table: "PersonCredentials",
                columns: new[] { "TenantId", "PersonId", "TypeCode", "NormalizedNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentials_TenantId_State_ExpiryDate",
                schema: "crew",
                table: "PersonCredentials",
                columns: new[] { "TenantId", "State", "ExpiryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentials_TenantId_SupersedesCredentialId",
                schema: "crew",
                table: "PersonCredentials",
                columns: new[] { "TenantId", "SupersedesCredentialId" },
                unique: true,
                filter: "\"SupersedesCredentialId\" IS NOT NULL AND \"State\" NOT IN ('Cancelled','Rejected')");

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentials_TenantId_SupersedesCredentialId_PersonId",
                schema: "crew",
                table: "PersonCredentials",
                columns: new[] { "TenantId", "SupersedesCredentialId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentialVerifications_TenantId_CredentialId_Sequence",
                schema: "crew",
                table: "PersonCredentialVerifications",
                columns: new[] { "TenantId", "CredentialId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PersonCredentialVerifications_TenantId_EvidenceFileId_Crede~",
                schema: "crew",
                table: "PersonCredentialVerifications",
                columns: new[] { "TenantId", "EvidenceFileId", "CredentialId" });

            migrationBuilder.AddForeignKey(
                name: "FK_PersonCredentialFiles_PersonCredentials_TenantId_Credential~",
                schema: "crew",
                table: "PersonCredentialFiles",
                columns: new[] { "TenantId", "CredentialId" },
                principalSchema: "crew",
                principalTable: "PersonCredentials",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PersonCredentialFiles_PersonCredentials_TenantId_Credential~",
                schema: "crew",
                table: "PersonCredentialFiles");

            migrationBuilder.DropTable(
                name: "PersonCredentialRevisions",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "PersonCredentialVerifications",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "PersonCredentials",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "PersonCredentialFiles",
                schema: "crew");

            migrationBuilder.DropIndex(
                name: "IX_Credentials_TenantId_PersonCredentialId",
                schema: "crew",
                table: "Credentials");

            migrationBuilder.DropColumn(
                name: "PersonCredentialId",
                schema: "crew",
                table: "Credentials");
        }
    }
}
