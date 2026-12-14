using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ShipRecordBooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.CreateTable(
                name: "ShipRecords",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Category = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AcceptedRevision = table.Column<long>(type: "bigint", nullable: true),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipRecords", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_ShipRecords_TenantId_Id_VesselId", x => new { x.TenantId, x.Id, x.VesselId });
                    table.UniqueConstraint("AK_ShipRecords_TenantId_Id_VesselId_Kind", x => new { x.TenantId, x.Id, x.VesselId, x.Kind });
                    table.CheckConstraint("CK_ShipRecord_Values", "\"Kind\" IN ('OIL_PART_I','OIL_PART_II','NLS','GARBAGE','BWM','OTHER_ENVIRONMENTAL','BWM_CONTEXT','BOOK_ACCEPTANCE','SECURITY','LOADLINE','NAVIGATION','OPERATION','WELFARE','DMLC') AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','VERIFIED','INCONCLUSIVE','RETRACTION_REQUESTED','RETRACTED','WITHDRAWN') AND \"Revision\">0 AND length(\"Hash\")=64 AND (\"AcceptedRevision\" IS NULL OR \"AcceptedRevision\">0 AND \"AcceptedRevision\"<=\"Revision\") AND (\"State\" NOT IN ('VERIFIED','RETRACTION_REQUESTED','RETRACTED') OR \"AcceptedRevision\" IS NOT NULL) AND (\"State\"<>'WITHDRAWN' OR \"AcceptedRevision\" IS NULL) AND (\"State\" NOT IN ('SUBMITTED','VERIFIED') OR \"OccurredAt\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ShipRecords_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShipRecordRevisions",
                schema: "ship",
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
                    Cause = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipRecordRevisions", x => new { x.TenantId, x.RecordId, x.Revision });
                    table.CheckConstraint("CK_ShipRecordRevision_Values", "\"State\" IN ('DRAFT','SUBMITTED','RETURNED','VERIFIED','INCONCLUSIVE','RETRACTION_REQUESTED','RETRACTED','WITHDRAWN') AND \"Action\" IN ('SAVE','SUBMIT','RECALL','CORRECT','WITHDRAW','RETRACT','VERIFY','INCONCLUSIVE','RETURN','ACCEPT_RETRACTION','REJECT_RETRACTION') AND \"Revision\">0 AND length(\"Hash\")=64 AND (\"Action\" IN ('SAVE','SUBMIT','RECALL','VERIFY') OR \"Reason\" IS NOT NULL) AND (\"Action\"='RETRACT')=(\"Cause\" IS NOT NULL) AND (\"Cause\" IS NULL OR \"Cause\" IN ('DUPLICATE','WRONG_VESSEL','NOT_OCCURRED','ERRONEOUS_SOURCE'))");
                    table.ForeignKey(
                        name: "FK_ShipRecordRevisions_ShipRecords_TenantId_RecordId_VesselId",
                        columns: x => new { x.TenantId, x.RecordId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "ShipRecords",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShipRecordEntries",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    EntryKind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    CorrectsSequence = table.Column<long>(type: "bigint", nullable: true),
                    PreviousHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AcceptanceId = table.Column<Guid>(type: "uuid", nullable: true),
                    AcceptanceRevision = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipRecordEntries", x => new { x.TenantId, x.VesselId, x.Kind, x.Sequence });
                    table.CheckConstraint("CK_ShipRecordEntry_Values", "\"Kind\" IN ('OIL_PART_I','OIL_PART_II','NLS','GARBAGE','BWM','OTHER_ENVIRONMENTAL') AND \"EntryKind\" IN ('ORIGINAL','CORRECTION','RETRACTION_NOTICE') AND \"Sequence\">0 AND length(\"Hash\")=64 AND (\"Sequence\"=1)=(\"PreviousHash\" IS NULL) AND (\"EntryKind\"='ORIGINAL')=(\"CorrectsSequence\" IS NULL) AND (\"CorrectsSequence\" IS NULL OR \"CorrectsSequence\"<\"Sequence\")");
                    table.ForeignKey(
                        name: "FK_ShipRecordEntries_ShipRecordRevisions_TenantId_RecordId_Rev~",
                        columns: x => new { x.TenantId, x.RecordId, x.Revision },
                        principalSchema: "ship",
                        principalTable: "ShipRecordRevisions",
                        principalColumns: new[] { "TenantId", "RecordId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipRecordEntries_ShipRecords_TenantId_RecordId_VesselId_Ki~",
                        columns: x => new { x.TenantId, x.RecordId, x.VesselId, x.Kind },
                        principalSchema: "ship",
                        principalTable: "ShipRecords",
                        principalColumns: new[] { "TenantId", "Id", "VesselId", "Kind" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShipRecordPages",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    FromSequence = table.Column<long>(type: "bigint", nullable: false),
                    ToSequence = table.Column<long>(type: "bigint", nullable: false),
                    LastHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipRecordPages", x => new { x.TenantId, x.VesselId, x.Kind, x.FromSequence });
                    table.CheckConstraint("CK_ShipRecordPage_Values", "\"Kind\" IN ('OIL_PART_I','OIL_PART_II','NLS','GARBAGE','BWM','OTHER_ENVIRONMENTAL') AND \"FromSequence\">0 AND \"ToSequence\">=\"FromSequence\" AND length(\"LastHash\")=64");
                    table.ForeignKey(
                        name: "FK_ShipRecordPages_ShipRecordEntries_TenantId_VesselId_Kind_To~",
                        columns: x => new { x.TenantId, x.VesselId, x.Kind, x.ToSequence },
                        principalSchema: "ship",
                        principalTable: "ShipRecordEntries",
                        principalColumns: new[] { "TenantId", "VesselId", "Kind", "Sequence" },
                        onDelete: ReferentialAction.Restrict);
                });

            // Going back and up again keeps the rules of kinds that came later. SystemAdministratorSelfApproval checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','RECORD_BOOK_CODES','LOADLINE_METHODS') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_ShipRecordEntries_TenantId_RecordId_Revision",
                schema: "ship",
                table: "ShipRecordEntries",
                columns: new[] { "TenantId", "RecordId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipRecordEntries_TenantId_RecordId_VesselId_Kind",
                schema: "ship",
                table: "ShipRecordEntries",
                columns: new[] { "TenantId", "RecordId", "VesselId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipRecordPages_TenantId_VesselId_Kind_ToSequence",
                schema: "ship",
                table: "ShipRecordPages",
                columns: new[] { "TenantId", "VesselId", "Kind", "ToSequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipRecordRevisions_TenantId_RecordId_VesselId",
                schema: "ship",
                table: "ShipRecordRevisions",
                columns: new[] { "TenantId", "RecordId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipRecords_TenantId_VesselId_Kind_SavedAt",
                schema: "ship",
                table: "ShipRecords",
                columns: new[] { "TenantId", "VesselId", "Kind", "SavedAt" });

            // Versions, book lines and signatures are never changed or removed; the head keeps its vessel and book and only moves on by one version.
            migrationBuilder.Sql("""
                CREATE FUNCTION ship.reject_ship_record_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Ship record history is immutable' USING ERRCODE='55000'; END; $$;
                CREATE TRIGGER ship_record_kept BEFORE DELETE OR TRUNCATE ON ship."ShipRecords" FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_ship_record_mutation();
                CREATE TRIGGER ship_record_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."ShipRecordRevisions" FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_ship_record_mutation();
                CREATE TRIGGER ship_record_entry_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."ShipRecordEntries" FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_ship_record_mutation();
                CREATE TRIGGER ship_record_page_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."ShipRecordPages" FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_ship_record_mutation();

                CREATE FUNCTION ship.guard_ship_record() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."TenantId"<>OLD."TenantId" OR NEW."Id"<>OLD."Id" OR NEW."VesselId"<>OLD."VesselId" OR NEW."Kind"<>OLD."Kind" OR NEW."Revision"<>OLD."Revision"+1
                  THEN RAISE EXCEPTION 'Ship record identity is immutable' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER ship_record_guard BEFORE UPDATE ON ship."ShipRecords" FOR EACH ROW EXECUTE FUNCTION ship.guard_ship_record();

                -- At commit the head is exactly its newest version, and a verified version in force is a verification of this record.
                CREATE FUNCTION ship.check_ship_record_head() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE last_revision bigint; last_state text; last_hash text; last_content text;
                BEGIN
                  SELECT r."Revision", r."State", r."Hash", r."ContentJson"::text INTO last_revision, last_state, last_hash, last_content FROM ship."ShipRecordRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."Id" ORDER BY r."Revision" DESC LIMIT 1;
                  IF last_revision IS DISTINCT FROM NEW."Revision" OR last_state IS DISTINCT FROM NEW."State" OR last_hash IS DISTINCT FROM NEW."Hash" OR last_content IS DISTINCT FROM NEW."ContentJson"::text
                  THEN RAISE EXCEPTION 'The record head does not match its newest version' USING ERRCODE='23514'; END IF;
                  IF NEW."AcceptedRevision" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM ship."ShipRecordRevisions" r
                      WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."Id" AND r."Revision"=NEW."AcceptedRevision" AND r."Action"='VERIFY')
                  THEN RAISE EXCEPTION 'The version in force is no verification of the record' USING ERRCODE='23514'; END IF;
                  RETURN NULL;
                END; $$;
                CREATE CONSTRAINT TRIGGER ship_record_head_check AFTER INSERT OR UPDATE ON ship."ShipRecords" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION ship.check_ship_record_head();

                CREATE FUNCTION ship.guard_ship_record_decision() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('VERIFY','INCONCLUSIVE','RETURN','ACCEPT_RETRACTION','REJECT_RETRACTION') AND EXISTS (
                    SELECT 1 FROM ship."ShipRecordRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."RecordId" AND r."ActorId"=NEW."ActorId"
                      AND r."Action" IN ('SAVE','SUBMIT','RECALL','CORRECT','WITHDRAW','RETRACT'))
                  THEN RAISE EXCEPTION 'An author does not decide on the record' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER ship_record_decision_guard BEFORE INSERT ON ship."ShipRecordRevisions" FOR EACH ROW EXECUTE FUNCTION ship.guard_ship_record_decision();

                CREATE FUNCTION ship.guard_ship_record_entry() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE last_sequence bigint; last_hash text;
                BEGIN
                  SELECT e."Sequence", e."Hash" INTO last_sequence, last_hash FROM ship."ShipRecordEntries" e
                    WHERE e."TenantId"=NEW."TenantId" AND e."VesselId"=NEW."VesselId" AND e."Kind"=NEW."Kind" ORDER BY e."Sequence" DESC LIMIT 1;
                  IF NEW."Sequence"<>COALESCE(last_sequence,0)+1 OR NEW."PreviousHash" IS DISTINCT FROM last_hash
                  THEN RAISE EXCEPTION 'The line does not follow the last line of the book' USING ERRCODE='23514'; END IF;
                  IF NOT EXISTS (SELECT 1 FROM ship."ShipRecordRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."RecordId" AND r."Revision"=NEW."Revision" AND r."ActorId"=NEW."ActorId"
                      AND r."Action"=CASE WHEN NEW."EntryKind"='RETRACTION_NOTICE' THEN 'ACCEPT_RETRACTION' ELSE 'VERIFY' END)
                  THEN RAISE EXCEPTION 'A line needs a verified version' USING ERRCODE='23514'; END IF;
                  IF (NEW."AcceptanceId" IS NULL)<>(NEW."AcceptanceRevision" IS NULL) OR NEW."AcceptanceId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM ship."ShipRecordRevisions" r
                      JOIN ship."ShipRecords" h ON h."TenantId"=r."TenantId" AND h."Id"=r."RecordId"
                      WHERE r."TenantId"=NEW."TenantId" AND r."RecordId"=NEW."AcceptanceId" AND r."Revision"=NEW."AcceptanceRevision" AND r."Action"='VERIFY' AND h."Kind"='BOOK_ACCEPTANCE' AND h."VesselId"=NEW."VesselId")
                  THEN RAISE EXCEPTION 'A line names no verified acceptance of its vessel' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER ship_record_entry_guard BEFORE INSERT ON ship."ShipRecordEntries" FOR EACH ROW EXECUTE FUNCTION ship.guard_ship_record_entry();

                CREATE FUNCTION ship.guard_ship_record_page() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."FromSequence"<>COALESCE((SELECT max(p."ToSequence") FROM ship."ShipRecordPages" p WHERE p."TenantId"=NEW."TenantId" AND p."VesselId"=NEW."VesselId" AND p."Kind"=NEW."Kind"),0)+1
                    OR NOT EXISTS (SELECT 1 FROM ship."ShipRecordEntries" e WHERE e."TenantId"=NEW."TenantId" AND e."VesselId"=NEW."VesselId" AND e."Kind"=NEW."Kind" AND e."Sequence"=NEW."ToSequence" AND e."Hash"=NEW."LastHash")
                  THEN RAISE EXCEPTION 'The signature does not follow the last signature of the book' USING ERRCODE='23514'; END IF;
                  IF EXISTS (SELECT 1 FROM ship."ShipRecordEntries" e JOIN ship."ShipRecordRevisions" r ON r."TenantId"=e."TenantId" AND r."RecordId"=e."RecordId"
                      WHERE e."TenantId"=NEW."TenantId" AND e."VesselId"=NEW."VesselId" AND e."Kind"=NEW."Kind" AND e."Sequence" BETWEEN NEW."FromSequence" AND NEW."ToSequence"
                        AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','RECALL','CORRECT','WITHDRAW','RETRACT'))
                  THEN RAISE EXCEPTION 'An author does not sign the line' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER ship_record_page_guard BEFORE INSERT ON ship."ShipRecordPages" FOR EACH ROW EXECUTE FUNCTION ship.guard_ship_record_page();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back would remove the ship's own records with their history; it is refused while one exists.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM ship."ShipRecords") THEN
                    RAISE EXCEPTION 'Ship records exist; going back before ShipRecordBooks would delete them. Export and archive them, then remove them under a controlled procedure first.' USING ERRCODE='55000';
                  END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "ShipRecordPages",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "ShipRecordEntries",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "ShipRecordRevisions",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "ShipRecords",
                schema: "ship");

            migrationBuilder.Sql("DROP FUNCTION ship.check_ship_record_head(); DROP FUNCTION ship.guard_ship_record_page(); DROP FUNCTION ship.guard_ship_record_entry(); DROP FUNCTION ship.guard_ship_record_decision(); DROP FUNCTION ship.guard_ship_record(); DROP FUNCTION ship.reject_ship_record_mutation();");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // A code list of the company is kept when going back. The older list then holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");
        }
    }
}
