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

            // A change by one person that asks less of the readiness checks waits for a second person (safety decision of 16.12.2026).
            migrationBuilder.CreateTable(
                name: "ReadinessChanges",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    BeforeJson = table.Column<string>(type: "jsonb", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadinessChanges", x => new { x.TenantId, x.Kind, x.RecordId, x.Sequence });
                    table.CheckConstraint("CK_ReadinessChange", "\"Sequence\" > 0 AND \"Kind\" IN ('MAINTENANCE_PLAN','EQUIPMENT','MEASUREMENT_POINT','CRITICAL_SPARE','CREW_REQUIREMENT','SAFETY_EVENT','VESSEL_TYPE','REGULATORY_FACT') AND \"ActorId\" IS DISTINCT FROM '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_ReadinessChanges_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.CreateIndex(
                name: "IX_ReadinessChanges_TenantId_VesselId_Kind",
                schema: "core",
                table: "ReadinessChanges",
                columns: new[] { "TenantId", "VesselId", "Kind" });
            migrationBuilder.CreateTable(
                name: "ReadinessConfirmations",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReadinessConfirmations", x => new { x.TenantId, x.Kind, x.RecordId, x.Sequence });
                    table.CheckConstraint("CK_ReadinessConfirmation", "btrim(\"Reason\") <> '' AND \"ActorId\" <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_ReadinessConfirmations_ReadinessChanges_TenantId_Kind_Recor~",
                        columns: x => new { x.TenantId, x.Kind, x.RecordId, x.Sequence },
                        principalSchema: "core",
                        principalTable: "ReadinessChanges",
                        principalColumns: new[] { "TenantId", "Kind", "RecordId", "Sequence" },
                        onDelete: ReferentialAction.Restrict);
                });
            migrationBuilder.Sql("""
                CREATE FUNCTION hr.same_person(tenant uuid, a uuid, b uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
                  SELECT a=b OR EXISTS (SELECT 1 FROM hr."PersonAccounts" x JOIN hr."PersonAccounts" y ON y."TenantId"=x."TenantId" AND y."PersonId"=x."PersonId"
                    WHERE x."TenantId"=tenant AND x."AccountId"=a AND y."AccountId"=b AND x."ApprovedBy" IS NOT NULL AND y."ApprovedBy" IS NOT NULL) $$;
                -- NP-01/02 safety QA5: two accounts are two persons only when both are resolved to a person (an approved link, ended links count) and the persons differ.
                CREATE FUNCTION hr.known_person(tenant uuid, a uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
                  SELECT EXISTS (SELECT 1 FROM hr."PersonAccounts" x WHERE x."TenantId"=tenant AND x."AccountId"=a AND x."ApprovedBy" IS NOT NULL) $$;
                CREATE FUNCTION hr.distinct_persons(tenant uuid, a uuid, b uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
                  SELECT NOT hr.same_person(tenant,a,b) AND hr.known_person(tenant,a) AND hr.known_person(tenant,b) $$;
                CREATE FUNCTION core.guard_readiness_confirmation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM core."ReadinessChanges" c WHERE c."TenantId"=NEW."TenantId" AND c."Kind"=NEW."Kind" AND c."RecordId"=NEW."RecordId" AND c."Sequence">NEW."Sequence")
                    THEN RAISE EXCEPTION 'Only the newest change of a record is confirmed' USING ERRCODE='23514'; END IF;
                  IF NOT EXISTS (SELECT 1 FROM core."ReadinessChanges" c WHERE c."TenantId"=NEW."TenantId" AND c."Kind"=NEW."Kind" AND c."RecordId"=NEW."RecordId" AND c."Sequence"=NEW."Sequence" AND c."VesselId"=NEW."VesselId")
                    THEN RAISE EXCEPTION 'The confirmed change belongs to another vessel' USING ERRCODE='23514'; END IF;
                  IF EXISTS (SELECT 1 FROM core."ReadinessChanges" c WHERE c."TenantId"=NEW."TenantId" AND c."Kind"=NEW."Kind" AND c."RecordId"=NEW."RecordId" AND c."ActorId" IS NOT NULL AND NOT hr.distinct_persons(NEW."TenantId",c."ActorId",NEW."ActorId")
                    AND c."Sequence">COALESCE((SELECT max(x."Sequence") FROM core."ReadinessConfirmations" x WHERE x."TenantId"=NEW."TenantId" AND x."Kind"=NEW."Kind" AND x."RecordId"=NEW."RecordId"),0))
                    THEN RAISE EXCEPTION 'Who made a record less strict cannot confirm the change' USING ERRCODE='23514'; END IF;
                  IF NOT hr.known_person(NEW."TenantId",NEW."ActorId")
                    THEN RAISE EXCEPTION 'An account without a person link cannot confirm the change' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END $$;
                CREATE TRIGGER "ReadinessConfirmations_Guard" BEFORE INSERT ON core."ReadinessConfirmations" FOR EACH ROW EXECUTE FUNCTION core.guard_readiness_confirmation();
                CREATE TRIGGER "ReadinessConfirmations_Immutable" BEFORE UPDATE OR DELETE OR TRUNCATE ON core."ReadinessConfirmations" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "ReadinessChanges_Immutable" BEFORE UPDATE OR DELETE OR TRUNCATE ON core."ReadinessChanges" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);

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
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RemovesAdverse = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.CheckConstraint("CK_TugWeatherRevision_Action", "\"Action\" IN ('CREATE','CORRECT','VERIFY','RETURN','REQUEST_WITHDRAWAL','WITHDRAW','REFUSE_WITHDRAWAL') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND \"State\" = CASE \"Action\" WHEN 'VERIFY' THEN 'VERIFIED' WHEN 'RETURN' THEN 'RETURNED' WHEN 'WITHDRAW' THEN 'WITHDRAWN' WHEN 'REQUEST_WITHDRAWAL' THEN \"State\" WHEN 'REFUSE_WITHDRAWAL' THEN \"State\" ELSE 'DRAFT' END AND (\"State\" <> 'WITHDRAWN' OR \"Action\" = 'WITHDRAW') AND (NOT \"RemovesAdverse\" OR \"Action\" IN ('CORRECT','VERIFY','REQUEST_WITHDRAWAL','WITHDRAW')) AND (\"Action\" = 'CREATE' OR char_length(\"Reason\") >= 10)");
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

            // Unchecked: a later step (ReportSchedulePauseMasterSignature) added REPORT_SCHEDULE_RULE and checks the complete list, so going back and up
            // again keeps its rows (same pattern as SmsReviewsAndCrewAppraisals).
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE','SMS_REVIEW_INTERVAL','TUG_WEATHER_LIMITS','CREW_REST_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)" +
                ") NOT VALID;");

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

            // The author may withdraw an evidence draft that was never submitted; the step back is refused while such a record exists.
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
            // A record leaves only when a second person, who neither asked for it nor wrote it, confirms the request. Who took bad weather away does not give the GO for the job.
            migrationBuilder.Sql("""
                CREATE FUNCTION tug.guard_weather_review() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE last tug."WeatherRevisions"%ROWTYPE;
                BEGIN
                  SELECT * INTO last FROM tug."WeatherRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."RecordId" ORDER BY r."Revision" DESC LIMIT 1;
                  IF NEW."Revision" <> COALESCE(last."Revision",0)+1 OR last."State"='WITHDRAWN'
                  THEN RAISE EXCEPTION 'A weather record grows by one revision until it is withdrawn' USING ERRCODE='55000'; END IF;
                  IF last."Action"='REQUEST_WITHDRAWAL' AND NEW."Action" NOT IN ('WITHDRAW','REFUSE_WITHDRAWAL') OR NEW."Action" IN ('WITHDRAW','REFUSE_WITHDRAWAL') AND last."Action" IS DISTINCT FROM 'REQUEST_WITHDRAWAL'
                     OR NEW."Action" IN ('REQUEST_WITHDRAWAL','REFUSE_WITHDRAWAL') AND NEW."State" IS DISTINCT FROM last."State"
                  THEN RAISE EXCEPTION 'A withdrawal of a weather record is asked for first and then decided' USING ERRCODE='55000'; END IF;
                  IF NEW."Action"='WITHDRAW' AND (NOT hr.distinct_persons(NEW."TenantId",last."ActorId",NEW."ActorId") OR EXISTS (SELECT 1 FROM tug."WeatherRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."RecordId"
                     AND r."Action" IN ('CREATE','CORRECT') AND NOT hr.distinct_persons(NEW."TenantId",r."ActorId",NEW."ActorId")))
                  THEN RAISE EXCEPTION 'Who asked for the withdrawal of a weather record or wrote it cannot confirm it' USING ERRCODE='55000'; END IF;
                  IF NEW."Action" IN ('VERIFY','RETURN') AND EXISTS (SELECT 1 FROM tug."WeatherRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."RecordId"
                     AND r."Action" IN ('CREATE','CORRECT') AND CASE WHEN NEW."Action"='VERIFY' THEN NOT hr.distinct_persons(NEW."TenantId",r."ActorId",NEW."ActorId") ELSE hr.same_person(NEW."TenantId",r."ActorId",NEW."ActorId") END)
                  THEN RAISE EXCEPTION 'The author of a weather record cannot verify it' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER "WeatherRevisions_Independent" BEFORE INSERT ON tug."WeatherRevisions" FOR EACH ROW EXECUTE FUNCTION tug.guard_weather_review();
                CREATE TRIGGER "WeatherRevisions_Immutable" BEFORE UPDATE OR DELETE OR TRUNCATE ON tug."WeatherRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "WeatherRecords_NoDelete" BEFORE DELETE OR TRUNCATE ON tug."WeatherRecords" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE FUNCTION tug.guard_weather_record() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NOT EXISTS (SELECT 1 FROM tug."WeatherRecords" w JOIN tug."WeatherRevisions" r ON r."TenantId"=w."TenantId" AND r."RecordId"=w."Id" AND r."Revision"=w."Revision" WHERE w."TenantId"=NEW."TenantId" AND w."Id"=NEW."Id"
                     AND r."State"=w."State" AND r."JobRevision"=w."JobRevision" AND r."Kind"=w."Kind" AND r."Source"=w."Source" AND r."Location"=w."Location" AND (r."IssuedAt",r."ValidFrom",r."ValidTo")=(w."IssuedAt",w."ValidFrom",w."ValidTo")
                     AND (r."OperationArea",r."WindKnots",r."GustKnots",r."WaveMetres",r."VisibilityMiles",r."CurrentKnots",r."Notes") IS NOT DISTINCT FROM (w."OperationArea",w."WindKnots",w."GustKnots",w."WaveMetres",w."VisibilityMiles",w."CurrentKnots",w."Notes"))
                     OR TG_OP='UPDATE' AND NEW."JobId"<>OLD."JobId"
                  THEN RAISE EXCEPTION 'A weather record says what its newest revision says' USING ERRCODE='55000'; END IF;
                  RETURN NULL;
                END; $$;
                CREATE CONSTRAINT TRIGGER "WeatherRecords_Revision" AFTER INSERT OR UPDATE ON tug."WeatherRecords" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION tug.guard_weather_record();
                CREATE FUNCTION tug.guard_go_weather() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Decision"='GO' AND EXISTS (SELECT 1 FROM tug."AssignmentProposals" p JOIN tug."WeatherRecords" w ON w."TenantId"=p."TenantId" AND w."VesselId" IN (p."VesselId",p."TugId")
                     JOIN tug."WeatherRevisions" r ON r."TenantId"=w."TenantId" AND r."RecordId"=w."Id"
                     WHERE p."TenantId"=NEW."TenantId" AND p."Id"=NEW."AssignmentId" AND r."RemovesAdverse" AND NOT hr.distinct_persons(NEW."TenantId",r."ActorId",NEW."ActorId") AND (r."Action"<>'REQUEST_WITHDRAWAL' OR w."State"='WITHDRAWN')
                     AND (w."JobId"=p."JobId" OR EXISTS (SELECT 1 FROM tug."WeatherRevisions" o WHERE o."TenantId"=w."TenantId" AND o."RecordId"=w."Id" AND o."ValidFrom"<p."PlannedEnd" AND o."ValidTo">p."PlannedStart"-interval '1 day')))
                  THEN RAISE EXCEPTION 'Who took adverse weather away cannot give the GO' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER "ReadinessDecisions_Weather" BEFORE INSERT ON tug."ReadinessDecisions" FOR EACH ROW EXECUTE FUNCTION tug.guard_go_weather();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Weather history is evidence of decisions, and a withdrawn evidence draft would be a live draft again in the earlier schema. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM tug."WeatherRevisions") THEN RAISE EXCEPTION 'tug_weather_rollback_refused: weather history exists' USING ERRCODE='55000'; END IF;
                  IF EXISTS (SELECT 1 FROM core."ControlEvidenceHeads" WHERE "WithdrawnAt" IS NOT NULL) THEN RAISE EXCEPTION 'evidence_withdrawal_rollback_refused: withdrawn evidence drafts exist' USING ERRCODE='55000'; END IF;
                  IF EXISTS (SELECT 1 FROM core."ReadinessChanges") THEN RAISE EXCEPTION 'readiness_change_rollback_refused: changes that wait for or had a second person exist' USING ERRCODE='55000'; END IF;
                END $$;
                DROP TRIGGER "ReadinessDecisions_Weather" ON tug."ReadinessDecisions"; DROP FUNCTION tug.guard_go_weather();
                """);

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

            migrationBuilder.DropTable(name: "ReadinessConfirmations", schema: "core");
            migrationBuilder.DropTable(name: "ReadinessChanges", schema: "core");
            migrationBuilder.Sql("DROP FUNCTION core.guard_readiness_confirmation(); DROP FUNCTION IF EXISTS hr.distinct_persons(uuid,uuid,uuid); DROP FUNCTION IF EXISTS hr.known_person(uuid,uuid); DROP FUNCTION IF EXISTS hr.same_person(uuid,uuid,uuid);");

            migrationBuilder.DropTable(
                name: "WeatherRevisions",
                schema: "tug");

            migrationBuilder.DropTable(
                name: "WeatherRecords",
                schema: "tug");

            migrationBuilder.Sql("DROP FUNCTION tug.guard_weather_review(); DROP FUNCTION tug.guard_weather_record();");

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
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE','SMS_REVIEW_INTERVAL') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)" +
                ") NOT VALID;");
        }
    }
}
