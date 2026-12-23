using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FieldsSafety : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SafetyEventReceipt_Action",
                schema: "hse",
                table: "SafetyEventReceipts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.CreateTable(
                name: "SafetyEventFiles",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: true),
                    UploadedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Caption = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("PK_SafetyEventFiles", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SafetyEventFile", "\"State\" IN ('Pending','Receiving','CleanTransport','Abandoned','Withdrawn') AND \"Purpose\" IN ('REPORT','INVESTIGATION','ACTION') AND \"Length\" > 0 AND (\"Purpose\" = 'ACTION') = (\"ActionId\" IS NOT NULL) AND (\"Purpose\" = 'REPORT' OR \"UploadedBy\" IS NOT NULL) AND (\"State\" IN ('CleanTransport','Withdrawn')) = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SafetyEventFiles_Action",
                        columns: x => new { x.TenantId, x.ActionId },
                        principalSchema: "hse",
                        principalTable: "SafetyActions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SafetyEventFiles_Event",
                        columns: x => new { x.TenantId, x.VesselId, x.EventId },
                        principalSchema: "hse",
                        principalTable: "SafetyEvents",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SafetyRecords",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Scenario = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: true),
                    DrilledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    AssigneeId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SafetyRecords", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_SafetyRecords_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_SafetyRecord_State", "\"Revision\" > 0 AND (\"Kind\" = 'MUSTER' AND \"State\" IN ('DRAFT','IN_REVIEW','APPROVED','WITHDRAWN','SUPERSEDED') OR \"Kind\" = 'DRILL' AND \"State\" IN ('PLANNED','EXECUTED','CANCELLED','IN_REVIEW','REVIEWED','WITHDRAWN') OR \"Kind\" = 'SUPPORT' AND \"State\" IN ('REQUESTED','ASSIGNED','IN_PROGRESS','COMPLETION_REPORTED','COMPLETED','CANCELLED') OR \"Kind\" = 'DPA_ACK' AND \"State\" IN ('ACKNOWLEDGED') OR \"Kind\" = 'DEPARTURE_CONTEXT' AND \"State\" IN ('DRAFT','IN_REVIEW','CONFIRMED','WITHDRAWN'))");
                    table.CheckConstraint("CK_SafetyRecord_Values", "(\"Scenario\" IS NULL OR \"Scenario\" IN ('FIRE','COLLISION','GROUNDING','FLOODING','POLLUTION','MOB','BLACKOUT','STEERING_FAILURE','ABANDON_SHIP','MEDICAL','SECURITY') AND \"Kind\" IN ('MUSTER','DRILL')) AND (\"Kind\" = 'DPA_ACK') = (\"DecisionId\" IS NOT NULL) AND (\"VersionNo\" IS NULL OR \"VersionNo\" > 0 AND \"Kind\" = 'MUSTER' AND \"Scenario\" IS NOT NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"VersionNo\" IS NOT NULL) AND (\"State\" NOT IN ('ASSIGNED','IN_PROGRESS','COMPLETION_REPORTED','COMPLETED') OR \"AssigneeId\" IS NOT NULL) AND (\"AssigneeId\" IS NULL OR \"Kind\" = 'SUPPORT') AND (\"DrilledOn\" IS NULL OR \"Kind\" = 'DRILL' AND \"State\" = 'REVIEWED' AND \"Scenario\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_SafetyRecords_Decision",
                        columns: x => new { x.TenantId, x.DecisionId },
                        principalSchema: "ship",
                        principalTable: "DepartureDecisions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SafetyRecords_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SafetyRecordRevisions",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SafetyRecordRevisions", x => new { x.TenantId, x.RecordId, x.Revision });
                    table.CheckConstraint("CK_SafetyRecordRevision", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','IN_REVIEW','APPROVED','SUPERSEDED','WITHDRAWN','PLANNED','EXECUTED','REVIEWED','CANCELLED','REQUESTED','ASSIGNED','IN_PROGRESS','COMPLETION_REPORTED','COMPLETED','ACKNOWLEDGED','CONFIRMED') AND \"Action\" IN ('CREATE','SAVE','SUBMIT','RECALL','APPROVE','RETURN','WITHDRAW','SUPERSEDE','EXECUTE','ACCEPT','REOPEN','CANCEL','ASSIGN','START','REPORT','REVISE') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Reason\" IS NULL OR char_length(\"Reason\") >= 10) AND (\"Action\" IN ('CREATE','SAVE','SUBMIT','RECALL','SUPERSEDE','EXECUTE','ASSIGN','START') OR \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_SafetyRecordRevisions_Record",
                        columns: x => new { x.TenantId, x.VesselId, x.RecordId },
                        principalSchema: "hse",
                        principalTable: "SafetyRecords",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SafetyEventReceipt_Action",
                schema: "hse",
                table: "SafetyEventReceipts",
                sql: "\"Action\" IN ('SafetyEventCreate','SafetyEventUpdate','SafetyEventSubmit','SafetyEventWithdraw','SafetyEventTriage','SafetyEventIdentityAccess','SafetyEventMessage','SafetyInvestigationSave','SafetyInvestigationSubmit','SafetyInvestigationReview','SafetyActionCreate','SafetyActionStep','SafetyEventClose','SafetyEventFileStage','SafetyEventFileWithdraw') AND \"Revision\">0");

            // Going back and up again keeps the rules of kinds that came later. SystemAdministratorSelfApproval checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','DRILL_INTERVAL_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_SafetyEventFiles_TenantId_ActionId",
                schema: "hse",
                table: "SafetyEventFiles",
                columns: new[] { "TenantId", "ActionId" });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyEventFiles_TenantId_EventId_CreatedAt",
                schema: "hse",
                table: "SafetyEventFiles",
                columns: new[] { "TenantId", "EventId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyEventFiles_TenantId_State_CreatedAt",
                schema: "hse",
                table: "SafetyEventFiles",
                columns: new[] { "TenantId", "State", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyEventFiles_TenantId_VesselId_EventId",
                schema: "hse",
                table: "SafetyEventFiles",
                columns: new[] { "TenantId", "VesselId", "EventId" });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyRecordRevisions_TenantId_VesselId_RecordId",
                schema: "hse",
                table: "SafetyRecordRevisions",
                columns: new[] { "TenantId", "VesselId", "RecordId" });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyRecords_TenantId_VesselId_Kind_SavedAt",
                schema: "hse",
                table: "SafetyRecords",
                columns: new[] { "TenantId", "VesselId", "Kind", "SavedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_SafetyRecords_ApprovedList",
                schema: "hse",
                table: "SafetyRecords",
                columns: new[] { "TenantId", "VesselId", "Scenario" },
                unique: true,
                filter: "\"State\" = 'APPROVED'");

            migrationBuilder.CreateIndex(
                name: "UX_SafetyRecords_Decision",
                schema: "hse",
                table: "SafetyRecords",
                columns: new[] { "TenantId", "DecisionId" },
                unique: true,
                filter: "\"DecisionId\" IS NOT NULL");

            // History is append-only, also against TRUNCATE. The application checks the same rule before it writes: whoever wrote or submitted any
            // version does not decide, and for a muster list the people of every version of the same scenario count.
            migrationBuilder.Sql("""
                CREATE FUNCTION hse.safety_record_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    -- Every step of the reviewer is a decision: also withdrawing an approved list and reopening a reviewed drill (QA FIELDS-SAFETY L2).
                    IF NEW."Action" NOT IN ('APPROVE','RETURN','ACCEPT','REOPEN') AND NOT (NEW."Action" = 'WITHDRAW' AND EXISTS (SELECT 1 FROM hse."SafetyRecordRevisions" p
                        WHERE p."TenantId" = NEW."TenantId" AND p."RecordId" = NEW."RecordId" AND p."Revision" = NEW."Revision" - 1 AND p."State" = 'APPROVED')) THEN RETURN NEW; END IF;
                    IF EXISTS (SELECT 1 FROM hse."SafetyRecords" r WHERE r."TenantId" = NEW."TenantId" AND r."Id" = NEW."RecordId" AND (
                        r."Kind" = 'SUPPORT' AND (r."AssigneeId" = NEW."ActorId" OR EXISTS (SELECT 1 FROM hse."SafetyRecordRevisions" v WHERE v."TenantId" = r."TenantId" AND v."RecordId" = r."Id" AND v."Action" = 'REPORT' AND v."ActorId" = NEW."ActorId"))
                        OR r."Kind" <> 'SUPPORT' AND EXISTS (SELECT 1 FROM hse."SafetyRecordRevisions" v JOIN hse."SafetyRecords" o ON o."TenantId" = v."TenantId" AND o."Id" = v."RecordId"
                            WHERE v."TenantId" = r."TenantId" AND v."ActorId" = NEW."ActorId" AND v."Action" IN ('CREATE','SAVE','SUBMIT','EXECUTE','REVISE') AND (o."Id" = r."Id" OR
                                r."Kind" = 'MUSTER' AND o."Kind" = 'MUSTER' AND o."VesselId" = r."VesselId" AND o."Scenario" = r."Scenario")))) THEN
                        RAISE EXCEPTION 'An author of a safety record cannot decide about it.' USING ERRCODE = '23514';
                    END IF;
                    -- The leader of a drill does not review it: the account linked by an approved person link to the person of the leader's assignment.
                    IF EXISTS (SELECT 1 FROM hse."SafetyRecords" r JOIN crew."Assignments" a ON a."TenantId" = r."TenantId"
                            AND a."Id"::text = substring(r."ContentJson"::jsonb #>> '{drill,leader}' from '^crew-assignment:([0-9a-f-]{36})@')
                        JOIN hr."PersonAccounts" l ON l."TenantId" = a."TenantId" AND l."PersonId" = a."PersonId"
                        WHERE r."TenantId" = NEW."TenantId" AND r."Id" = NEW."RecordId" AND r."Kind" = 'DRILL' AND l."AccountId" = NEW."ActorId" AND l."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'The leader of a drill cannot review it.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                -- A record changes only together with its revision, and an approved list or a counted drill only through the step that decides it (QA FIELDS-SAFETY M2).
                CREATE FUNCTION hse.safety_record_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' AND NEW."Revision" <> OLD."Revision" + 1 THEN
                        RAISE EXCEPTION 'A safety record grows by one revision.' USING ERRCODE = '23514';
                    END IF;
                    IF NOT EXISTS (SELECT 1 FROM hse."SafetyRecordRevisions" v WHERE v."TenantId" = NEW."TenantId" AND v."RecordId" = NEW."Id" AND v."Revision" = NEW."Revision"
                            AND v."State" = NEW."State" AND v."Hash" = NEW."Hash" AND (NEW."DrilledOn" IS NULL OR v."Action" = 'ACCEPT')
                            AND (NEW."State" <> 'APPROVED' OR v."Action" = 'APPROVE') AND (NEW."State" <> 'CONFIRMED' OR v."Action" = 'APPROVE')) THEN
                        RAISE EXCEPTION 'A safety record changes only with its revision.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER safety_record_change AFTER INSERT OR UPDATE ON hse."SafetyRecords" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hse.safety_record_change();
                CREATE TRIGGER safety_record_authority BEFORE INSERT ON hse."SafetyRecordRevisions" FOR EACH ROW EXECUTE FUNCTION hse.safety_record_authority();
                CREATE TRIGGER immutable_safety_record BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."SafetyRecordRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_safety_record BEFORE DELETE OR TRUNCATE ON hse."SafetyRecords" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_safety_event_file BEFORE DELETE OR TRUNCATE ON hse."SafetyEventFiles" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back leaves no row that the older version cannot read: it is refused, with nothing changed, while the new records exist (QA FIELDS-SAFETY L4).
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM hse."SafetyRecords") OR EXISTS (SELECT 1 FROM hse."SafetyEventFiles") OR EXISTS (SELECT 1 FROM config."CompanyRules" WHERE "Kind" = 'DRILL_INTERVAL_RULE') THEN
                        RAISE EXCEPTION 'FieldsSafety cannot be rolled back while safety records, safety event files or drill interval rules exist; the older version cannot read them.' USING ERRCODE = '55000';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "SafetyEventFiles",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "SafetyRecordRevisions",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "SafetyRecords",
                schema: "hse");

            migrationBuilder.Sql("DROP FUNCTION hse.safety_record_authority(); DROP FUNCTION hse.safety_record_change();");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SafetyEventReceipt_Action",
                schema: "hse",
                table: "SafetyEventReceipts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Going back keeps the receipts and the rules of the company; the older lists then hold for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE hse.\"SafetyEventReceipts\" ADD CONSTRAINT \"CK_SafetyEventReceipt_Action\" CHECK (" +
                "\"Action\" IN ('SafetyEventCreate','SafetyEventUpdate','SafetyEventSubmit','SafetyEventWithdraw','SafetyEventTriage','SafetyEventIdentityAccess','SafetyEventMessage','SafetyInvestigationSave','SafetyInvestigationSubmit','SafetyInvestigationReview','SafetyActionCreate','SafetyActionStep','SafetyEventClose') AND \"Revision\">0" + ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" + ") NOT VALID;");
        }
    }
}
