using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecordReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.CreateTable(
                name: "VoyagePortCalls",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoyageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    PortListId = table.Column<Guid>(type: "uuid", nullable: false),
                    PortCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Terminal = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PlannedArrivalAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PlannedDepartureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Withdrawn = table.Column<bool>(type: "boolean", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VoyagePortCalls", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_VoyagePortCalls_TenantId_Id_VoyageId_VesselId", x => new { x.TenantId, x.Id, x.VoyageId, x.VesselId });
                    table.CheckConstraint("CK_VoyagePortCall_Values", "\"Revision\">0 AND \"Sequence\">0 AND length(btrim(\"PortCode\"))>0 AND (\"PlannedArrivalAt\" IS NULL OR \"PlannedDepartureAt\" IS NULL OR \"PlannedDepartureAt\">\"PlannedArrivalAt\")");
                    table.ForeignKey(
                        name: "FK_VoyagePortCalls_CompanyRules_TenantId_PortListId",
                        columns: x => new { x.TenantId, x.PortListId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VoyagePortCalls_Voyages_TenantId_VoyageId_VesselId",
                        columns: x => new { x.TenantId, x.VoyageId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "Voyages",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VoyagePortCallRevisions",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PortCallId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoyageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    PortListId = table.Column<Guid>(type: "uuid", nullable: false),
                    PortCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Terminal = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PlannedArrivalAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PlannedDepartureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Withdrawn = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VoyagePortCallRevisions", x => new { x.TenantId, x.PortCallId, x.Revision });
                    table.CheckConstraint("CK_VoyagePortCallRevision_Values", "\"Revision\">0 AND (NOT \"Withdrawn\" OR \"Reason\" IS NOT NULL) AND \"Sequence\">0 AND length(btrim(\"PortCode\"))>0 AND (\"PlannedArrivalAt\" IS NULL OR \"PlannedDepartureAt\" IS NULL OR \"PlannedDepartureAt\">\"PlannedArrivalAt\")");
                    table.ForeignKey(
                        name: "FK_VoyagePortCallRevisions_CompanyRules_TenantId_PortListId",
                        columns: x => new { x.TenantId, x.PortListId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VoyagePortCallRevisions_VoyagePortCalls_TenantId_PortCallId~",
                        columns: x => new { x.TenantId, x.PortCallId, x.VoyageId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "VoyagePortCalls",
                        principalColumns: new[] { "TenantId", "Id", "VoyageId", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            // Company rules are kept when going back and forth, also kinds this step does not know. Wave8CompanyRuleKinds checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','PORT_LIST','SUPPLIER_LIST') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_VoyagePortCallRevisions_TenantId_PortCallId_VoyageId_Vessel~",
                schema: "ship",
                table: "VoyagePortCallRevisions",
                columns: new[] { "TenantId", "PortCallId", "VoyageId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_VoyagePortCallRevisions_TenantId_PortListId",
                schema: "ship",
                table: "VoyagePortCallRevisions",
                columns: new[] { "TenantId", "PortListId" });

            migrationBuilder.CreateIndex(
                name: "IX_VoyagePortCalls_TenantId_PortListId",
                schema: "ship",
                table: "VoyagePortCalls",
                columns: new[] { "TenantId", "PortListId" });

            migrationBuilder.CreateIndex(
                name: "IX_VoyagePortCalls_TenantId_VesselId_SavedAt",
                schema: "ship",
                table: "VoyagePortCalls",
                columns: new[] { "TenantId", "VesselId", "SavedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VoyagePortCalls_TenantId_VoyageId_Sequence",
                schema: "ship",
                table: "VoyagePortCalls",
                columns: new[] { "TenantId", "VoyageId", "Sequence" },
                unique: true,
                filter: "NOT \"Withdrawn\"");

            migrationBuilder.CreateIndex(
                name: "IX_VoyagePortCalls_TenantId_VoyageId_VesselId",
                schema: "ship",
                table: "VoyagePortCalls",
                columns: new[] { "TenantId", "VoyageId", "VesselId" });

            // Same rule as the other voyage history (20261204074016_VoyageRecords): a saved revision is never changed.
            migrationBuilder.Sql("""
                CREATE TRIGGER voyage_port_call_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."VoyagePortCallRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_voyage_record_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "VoyagePortCallRevisions",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "VoyagePortCalls",
                schema: "ship");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Approved port and supplier lists are records of the company: going back keeps their rows. The old rule then holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");
        }
    }
}
