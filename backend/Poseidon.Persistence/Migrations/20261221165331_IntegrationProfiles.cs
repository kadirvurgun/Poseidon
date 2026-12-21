using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Profiles",
                schema: "integration",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ConnectorType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EndpointUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    AuthType = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    SecretId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SecretVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    EventsJson = table.Column<string>(type: "text", nullable: false),
                    Schedule = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    CatalogConnectorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    LastTestAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastTestOutcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    LastTestStatusCode = table.Column<int>(type: "integer", nullable: true),
                    LastTestDurationMs = table.Column<int>(type: "integer", nullable: true),
                    LastTestErrorCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    LastTestRevision = table.Column<long>(type: "bigint", nullable: true),
                    DeliveryCursor = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Profiles", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IntegrationProfile_Codes", "\"Status\" IN ('DRAFT','ENABLED','DISABLED') AND \"ConnectorType\" IN ('WEBHOOK_OUT','REST_API','SFTP_CSV','EMAIL','ERP') AND \"Direction\" IN ('OUTBOUND','INBOUND') AND \"AuthType\" IN ('NONE','BEARER_TOKEN','BASIC','HMAC_SIGNATURE') AND (\"Schedule\" IS NULL OR \"Schedule\" IN ('ON_EVENT','HOURLY','DAILY','MANUAL')) AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified')");
                    table.CheckConstraint("CK_IntegrationProfile_Secret", "(\"SecretId\" IS NULL) = (\"SecretVersion\" IS NULL) AND (\"AuthType\" <> 'NONE' OR \"SecretId\" IS NULL)");
                    table.CheckConstraint("CK_IntegrationProfile_Synthetic", "\"Provenance\" <> 'SyntheticUnverified' OR \"Status\" <> 'ENABLED'");
                    table.CheckConstraint("CK_IntegrationProfile_Test", "(\"LastTestOutcome\" IS NULL OR \"LastTestOutcome\" IN ('OK','FAILED')) AND (\"LastTestOutcome\" IS NULL) = (\"LastTestAt\" IS NULL)");
                    table.CheckConstraint("CK_IntegrationProfile_Text", "length(btrim(\"Name\")) BETWEEN 2 AND 120 AND \"Revision\" >= 1");
                    table.ForeignKey(
                        name: "FK_IntegrationProfiles_Company",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProfileDeliveries",
                schema: "integration",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProfileId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusCode = table.Column<int>(type: "integer", nullable: true),
                    DurationMs = table.Column<int>(type: "integer", nullable: true),
                    ErrorCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProfileDeliveries", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IntegrationProfileDelivery_State", "\"State\" IN ('PENDING','DELIVERED','FAILED') AND \"Attempts\" >= 0 AND (\"State\" <> 'PENDING' OR \"NextAttemptAt\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_IntegrationProfileDeliveries_Profile",
                        columns: x => new { x.TenantId, x.ProfileId },
                        principalSchema: "integration",
                        principalTable: "Profiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationProfileDeliveries_Due",
                schema: "integration",
                table: "ProfileDeliveries",
                columns: new[] { "TenantId", "State", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationProfileDeliveries_Event",
                schema: "integration",
                table: "ProfileDeliveries",
                columns: new[] { "TenantId", "ProfileId", "EventType", "SourceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationProfiles_Name",
                schema: "integration",
                table: "Profiles",
                columns: new[] { "TenantId", "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationProfiles_Status",
                schema: "integration",
                table: "Profiles",
                columns: new[] { "TenantId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProfileDeliveries",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "Profiles",
                schema: "integration");
        }
    }
}
