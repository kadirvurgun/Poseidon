using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CrewSelfServiceAndRiskStarters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CorrectionRequests",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Field = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Requested = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorrectionRequests", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CrewCorrectionRequest", "\"Revision\" > 0 AND \"State\" IN ('OPEN','DONE','DECLINED','WITHDRAWN') AND \"Field\" IN ('FULL_NAME','NATIONALITY','DATE_OF_BIRTH','PASSPORT','SEAMAN_BOOK','MEDICAL','CONTACT_PHONE','EMAIL','EMERGENCY_CONTACT','PREFERRED_LANGUAGE','OTHER') AND char_length(\"Requested\") >= 3 AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"State\" IN ('DONE','DECLINED')) = (\"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND char_length(\"DecisionNote\") >= 10) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\" <> \"AccountId\")");
                    table.ForeignKey(
                        name: "FK_CorrectionRequests_Persons_TenantId_PersonId",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CredentialDrafts",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CertificateType = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    CertificateNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Issuer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewerPersonId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CredentialDrafts", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CrewCredentialDraft", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','VERIFIED','REJECTED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ExpiryDate\" IS NULL OR \"IssueDate\" IS NULL OR \"ExpiryDate\" >= \"IssueDate\") AND (\"State\" IN ('VERIFIED','REJECTED')) = (\"ReviewedBy\" IS NOT NULL AND \"ReviewerPersonId\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL AND char_length(\"ReviewReason\") >= 10) AND (\"ReviewerPersonId\" IS NULL OR \"ReviewerPersonId\" <> \"PersonId\") AND (\"ReviewedBy\" IS NULL OR \"ReviewedBy\" <> \"AccountId\") AND (\"Provenance\" <> 'SyntheticUnverified' OR \"State\" IN ('DRAFT','WITHDRAWN'))");
                    table.ForeignKey(
                        name: "FK_CredentialDrafts_Persons_TenantId_PersonId",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CredentialDrafts_Persons_TenantId_ReviewerPersonId",
                        columns: x => new { x.TenantId, x.ReviewerPersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RiskStarterCopies",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StarterCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    StarterVersion = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TargetKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CopiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskStarterCopies", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RiskStarterCopy", "\"TargetKind\" IN ('METHOD','TEMPLATE')");
                    table.ForeignKey(
                        name: "FK_RiskStarterCopies_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CredentialDraftFiles",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DraftId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_CredentialDraftFiles", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CrewCredentialDraftFile", "\"State\" IN ('Pending','Receiving','CleanTransport','Abandoned') AND \"Length\" > 0 AND (\"State\" = 'CleanTransport') = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_CredentialDraftFiles_CredentialDrafts_TenantId_DraftId",
                        columns: x => new { x.TenantId, x.DraftId },
                        principalSchema: "crew",
                        principalTable: "CredentialDrafts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CorrectionRequests_TenantId_PersonId_CreatedAt",
                schema: "crew",
                table: "CorrectionRequests",
                columns: new[] { "TenantId", "PersonId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CorrectionRequests_TenantId_State_CreatedAt",
                schema: "crew",
                table: "CorrectionRequests",
                columns: new[] { "TenantId", "State", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CredentialDraftFiles_TenantId_DraftId",
                schema: "crew",
                table: "CredentialDraftFiles",
                columns: new[] { "TenantId", "DraftId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CredentialDraftFiles_TenantId_State_CreatedAt",
                schema: "crew",
                table: "CredentialDraftFiles",
                columns: new[] { "TenantId", "State", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CredentialDrafts_TenantId_PersonId_CreatedAt",
                schema: "crew",
                table: "CredentialDrafts",
                columns: new[] { "TenantId", "PersonId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CredentialDrafts_TenantId_ReviewerPersonId",
                schema: "crew",
                table: "CredentialDrafts",
                columns: new[] { "TenantId", "ReviewerPersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_CredentialDrafts_TenantId_State_CreatedAt",
                schema: "crew",
                table: "CredentialDrafts",
                columns: new[] { "TenantId", "State", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskStarterCopies_TenantId_TargetKind_TargetId",
                schema: "hse",
                table: "RiskStarterCopies",
                columns: new[] { "TenantId", "TargetKind", "TargetId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CorrectionRequests",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "CredentialDraftFiles",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "RiskStarterCopies",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "CredentialDrafts",
                schema: "crew");
        }
    }
}
