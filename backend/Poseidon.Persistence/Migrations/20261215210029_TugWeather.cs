using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    // NP-01/NP-02: weather records of towage requests with their history and the check of a second person, the company rules TUG_WEATHER_LIMITS and CREW_REST_RULE, every
    // recordable kind of tow equipment (the old list refused Fender and NavigationComms although the application offers them; OtherEquipment is new) and the condition NotFitted.
    public partial class TugWeather : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TowEquipment_Condition",
                schema: "tug",
                table: "TowEquipment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TowEquipment_Kind",
                schema: "tug",
                table: "TowEquipment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.CreateTable(
                name: "WeatherRecords",
                schema: "tug",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    JobRevision = table.Column<long>(type: "bigint", nullable: false),
                    OperationArea = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    WindKnots = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    GustKnots = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    WaveMetres = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    VisibilityMiles = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    CurrentKnots = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeatherRecords", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_WeatherRecords_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_TugWeatherRecord_Values", "\"Revision\" > 0 AND \"JobRevision\" > 0 AND \"Kind\" IN ('FORECAST','OBSERVATION') AND \"State\" IN ('DRAFT','VERIFIED','RETURNED','WITHDRAWN') AND \"ValidTo\" > \"ValidFrom\" AND (\"Kind\" <> 'OBSERVATION' OR \"ValidTo\" <= \"IssuedAt\") AND (\"WindKnots\" IS NULL OR \"WindKnots\" BETWEEN 0 AND 250) AND (\"GustKnots\" IS NULL OR \"GustKnots\" BETWEEN 0 AND 250) AND (\"WaveMetres\" IS NULL OR \"WaveMetres\" BETWEEN 0 AND 40) AND (\"VisibilityMiles\" IS NULL OR \"VisibilityMiles\" BETWEEN 0 AND 100) AND (\"CurrentKnots\" IS NULL OR \"CurrentKnots\" BETWEEN 0 AND 250) AND (\"GustKnots\" IS NULL OR \"WindKnots\" IS NULL OR \"GustKnots\" >= \"WindKnots\")");
                    table.ForeignKey(
                        name: "FK_TugWeatherRecords_Job",
                        columns: x => new { x.TenantId, x.VesselId, x.JobId },
                        principalSchema: "tug",
                        principalTable: "Jobs",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WeatherRevisions",
                schema: "tug",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    JobRevision = table.Column<long>(type: "bigint", nullable: false),
                    OperationArea = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    WindKnots = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    GustKnots = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    WaveMetres = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    VisibilityMiles = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    CurrentKnots = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeatherRevisions", x => new { x.TenantId, x.RecordId, x.Revision });
                    table.CheckConstraint("CK_TugWeatherRevision_Action", "\"Action\" IN ('CREATE','CORRECT','VERIFY','RETURN','WITHDRAW') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND \"State\" = CASE \"Action\" WHEN 'VERIFY' THEN 'VERIFIED' WHEN 'RETURN' THEN 'RETURNED' WHEN 'WITHDRAW' THEN 'WITHDRAWN' ELSE 'DRAFT' END AND (\"Action\" = 'CREATE' OR char_length(\"Reason\") >= 10)");
                    table.CheckConstraint("CK_TugWeatherRevision_Values", "\"Revision\" > 0 AND \"JobRevision\" > 0 AND \"Kind\" IN ('FORECAST','OBSERVATION') AND \"State\" IN ('DRAFT','VERIFIED','RETURNED','WITHDRAWN') AND \"ValidTo\" > \"ValidFrom\" AND (\"Kind\" <> 'OBSERVATION' OR \"ValidTo\" <= \"IssuedAt\") AND (\"WindKnots\" IS NULL OR \"WindKnots\" BETWEEN 0 AND 250) AND (\"GustKnots\" IS NULL OR \"GustKnots\" BETWEEN 0 AND 250) AND (\"WaveMetres\" IS NULL OR \"WaveMetres\" BETWEEN 0 AND 40) AND (\"VisibilityMiles\" IS NULL OR \"VisibilityMiles\" BETWEEN 0 AND 100) AND (\"CurrentKnots\" IS NULL OR \"CurrentKnots\" BETWEEN 0 AND 250) AND (\"GustKnots\" IS NULL OR \"WindKnots\" IS NULL OR \"GustKnots\" >= \"WindKnots\")");
                    table.ForeignKey(
                        name: "FK_TugWeatherRevisions_Record",
                        columns: x => new { x.TenantId, x.VesselId, x.RecordId },
                        principalSchema: "tug",
                        principalTable: "WeatherRecords",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TowEquipment_Condition",
                schema: "tug",
                table: "TowEquipment",
                sql: "\"Condition\" IN ('Serviceable', 'Degraded', 'Failed', 'Unknown', 'NotFitted')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TowEquipment_Kind",
                schema: "tug",
                table: "TowEquipment",
                sql: "\"Kind\" IN ('Winch', 'TowHook', 'Towline', 'EmergencyRelease', 'FiFi', 'Fender', 'NavigationComms', 'OtherEquipment')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules",
                sql: "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE','TUG_WEATHER_LIMITS','CREW_REST_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_WeatherRecords_TenantId_VesselId_JobId_ValidFrom",
                schema: "tug",
                table: "WeatherRecords",
                columns: new[] { "TenantId", "VesselId", "JobId", "ValidFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_WeatherRevisions_TenantId_VesselId_RecordId",
                schema: "tug",
                table: "WeatherRevisions",
                columns: new[] { "TenantId", "VesselId", "RecordId" });

            // The author may withdraw an evidence draft that was never submitted; before this step such a record is a draft again, which blocks and never counts.
            migrationBuilder.AddColumn<string>(
                name: "WithdrawalReason",
                schema: "core",
                table: "ControlEvidenceHeads",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "WithdrawnAt",
                schema: "core",
                table: "ControlEvidenceHeads",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WithdrawnBy",
                schema: "core",
                table: "ControlEvidenceHeads",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ControlEvidenceHeads_Withdrawal",
                schema: "core",
                table: "ControlEvidenceHeads",
                sql: "(\"WithdrawnAt\" IS NULL AND \"WithdrawnBy\" IS NULL AND \"WithdrawalReason\" IS NULL) OR (\"Kind\" = 'Evidence' AND \"WithdrawnAt\" IS NOT NULL AND \"WithdrawnBy\" IS NOT NULL AND \"WithdrawalReason\" IS NOT NULL AND length(btrim(\"WithdrawalReason\")) > 0)");

            // The history of a weather record is evidence: no statement changes or removes it. Who wrote a revision of a record never verifies it (60.02 paragraph 180).
            migrationBuilder.Sql("""
                CREATE FUNCTION tug.guard_weather_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('VERIFY','RETURN') AND EXISTS (SELECT 1 FROM tug."WeatherRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."RecordId"
                     AND r."Action" IN ('CREATE','CORRECT') AND r."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'The author of a weather record cannot verify it' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER "WeatherRevisions_Independent" BEFORE INSERT ON tug."WeatherRevisions" FOR EACH ROW EXECUTE FUNCTION tug.guard_weather_review();
                CREATE TRIGGER "WeatherRevisions_Immutable" BEFORE UPDATE OR DELETE OR TRUNCATE ON tug."WeatherRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "WeatherRecords_NoDelete" BEFORE DELETE OR TRUNCATE ON tug."WeatherRecords" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ControlEvidenceHeads_Withdrawal",
                schema: "core",
                table: "ControlEvidenceHeads");

            migrationBuilder.DropColumn(
                name: "WithdrawalReason",
                schema: "core",
                table: "ControlEvidenceHeads");

            migrationBuilder.DropColumn(
                name: "WithdrawnAt",
                schema: "core",
                table: "ControlEvidenceHeads");

            migrationBuilder.DropColumn(
                name: "WithdrawnBy",
                schema: "core",
                table: "ControlEvidenceHeads");

            migrationBuilder.DropTable(
                name: "WeatherRevisions",
                schema: "tug");

            migrationBuilder.DropTable(
                name: "WeatherRecords",
                schema: "tug");

            migrationBuilder.Sql("DROP FUNCTION tug.guard_weather_review();");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TowEquipment_Condition",
                schema: "tug",
                table: "TowEquipment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TowEquipment_Kind",
                schema: "tug",
                table: "TowEquipment");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Company rules and equipment records of the new kinds are kept when going back. The older lists hold for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE tug.\"TowEquipment\" ADD CONSTRAINT \"CK_TowEquipment_Condition\" CHECK (" +
                "\"Condition\" IN ('Serviceable', 'Degraded', 'Failed', 'Unknown')" +
                ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE tug.\"TowEquipment\" ADD CONSTRAINT \"CK_TowEquipment_Kind\" CHECK (" +
                "\"Kind\" IN ('Winch', 'TowHook', 'Towline', 'EmergencyRelease', 'FiFi')" +
                ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)" +
                ") NOT VALID;");
        }
    }
}
