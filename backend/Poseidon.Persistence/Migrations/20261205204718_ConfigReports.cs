using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConfigReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DynamicFieldValues",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    ValuesJson = table.Column<string>(type: "text", nullable: false),
                    FieldSetRevision = table.Column<long>(type: "bigint", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SavedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DynamicFieldValues", x => new { x.TenantId, x.RecordType, x.RecordId });
                    table.CheckConstraint("CK_DynamicFieldValues_Revision", "\"Revision\">0 AND \"FieldSetRevision\">0 AND \"RecordType\" IN ('MOC')");
                    table.ForeignKey(
                        name: "FK_DynamicFieldValues_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DynamicFieldValues_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReportDefinitions",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SourceReportId = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DesignJson = table.Column<string>(type: "text", nullable: false),
                    SharedRolesJson = table.Column<string>(type: "text", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportDefinitions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ReportDefinition_State", "\"Revision\">0 AND \"State\" IN ('ACTIVE','ARCHIVED') AND char_length(\"Name\") BETWEEN 1 AND 120");
                    table.ForeignKey(
                        name: "FK_ReportDefinitions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantBrandings",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ShortName = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Palette = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SavedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantBrandings", x => x.TenantId);
                    table.CheckConstraint("CK_TenantBranding_Values", "\"Revision\">0 AND \"Palette\" IN ('harbor','emerald','ocean','graphite') AND \"Mode\" IN ('system','light','dark') AND char_length(\"ShortName\") BETWEEN 1 AND 4 AND char_length(\"DisplayName\") BETWEEN 1 AND 80");
                    table.ForeignKey(
                        name: "FK_TenantBrandings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantDefinitions",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovalReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EffectiveTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantDefinitions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_TenantDefinition_State", "\"Revision\">0 AND \"Kind\" IN ('LOOKUP_LIST','FIELD_SET') AND \"State\" IN ('DRAFT','PUBLISHED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"EffectiveFrom\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('PUBLISHED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"EffectiveTo\" IS NULL OR \"EffectiveTo\">=\"EffectiveFrom\") AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_TenantDefinitions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DynamicFieldUses",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    FieldKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    ListCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ItemCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DynamicFieldUses", x => new { x.TenantId, x.RecordType, x.RecordId, x.FieldKey });
                    table.ForeignKey(
                        name: "FK_DynamicFieldUses_DynamicFieldValues_TenantId_RecordType_Rec~",
                        columns: x => new { x.TenantId, x.RecordType, x.RecordId },
                        principalSchema: "config",
                        principalTable: "DynamicFieldValues",
                        principalColumns: new[] { "TenantId", "RecordType", "RecordId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReportRuns",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Trigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ProducedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FailureCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ResultJson = table.Column<string>(type: "text", nullable: false),
                    RowCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportRuns", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ReportRun_State", "\"Trigger\" IN ('MANUAL','SCHEDULED') AND \"State\" IN ('READY','REFUSED') AND (\"State\"='REFUSED')=(\"FailureCode\" IS NOT NULL) AND (\"Trigger\"='SCHEDULED')=(\"ScheduleId\" IS NOT NULL) AND (\"Trigger\"='SCHEDULED')=(\"DueAt\" IS NOT NULL) AND \"RowCount\">=0");
                    table.ForeignKey(
                        name: "FK_ReportRuns_ReportDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "config",
                        principalTable: "ReportDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReportSchedules",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cadence = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MinuteOfDay = table.Column<int>(type: "integer", nullable: false),
                    Weekday = table.Column<int>(type: "integer", nullable: true),
                    MonthDay = table.Column<int>(type: "integer", nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    NextRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportSchedules", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ReportSchedule_Shape", "\"Revision\">0 AND \"Cadence\" IN ('DAILY','WEEKLY','MONTHLY') AND \"MinuteOfDay\" BETWEEN 0 AND 1439 AND (\"Cadence\"='WEEKLY')=(\"Weekday\" IS NOT NULL) AND (\"Weekday\" IS NULL OR \"Weekday\" BETWEEN 1 AND 7) AND (\"Cadence\"='MONTHLY')=(\"MonthDay\" IS NOT NULL) AND (\"MonthDay\" IS NULL OR \"MonthDay\" BETWEEN 1 AND 28)");
                    table.ForeignKey(
                        name: "FK_ReportSchedules_ReportDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "config",
                        principalTable: "ReportDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DynamicFieldUses_TenantId_ListCode_ItemCode",
                schema: "config",
                table: "DynamicFieldUses",
                columns: new[] { "TenantId", "ListCode", "ItemCode" });

            migrationBuilder.CreateIndex(
                name: "IX_DynamicFieldUses_TenantId_RecordType_FieldKey",
                schema: "config",
                table: "DynamicFieldUses",
                columns: new[] { "TenantId", "RecordType", "FieldKey" });

            migrationBuilder.CreateIndex(
                name: "IX_DynamicFieldValues_TenantId_VesselId",
                schema: "config",
                table: "DynamicFieldValues",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReportDefinitions_TenantId_OwnerId_State",
                schema: "config",
                table: "ReportDefinitions",
                columns: new[] { "TenantId", "OwnerId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_ReportRuns_TenantId_DefinitionId",
                schema: "config",
                table: "ReportRuns",
                columns: new[] { "TenantId", "DefinitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReportRuns_TenantId_RequestedBy_ProducedAt",
                schema: "config",
                table: "ReportRuns",
                columns: new[] { "TenantId", "RequestedBy", "ProducedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReportRuns_TenantId_ScheduleId_DueAt",
                schema: "config",
                table: "ReportRuns",
                columns: new[] { "TenantId", "ScheduleId", "DueAt" },
                unique: true,
                filter: "\"ScheduleId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReportSchedules_TenantId_DefinitionId",
                schema: "config",
                table: "ReportSchedules",
                columns: new[] { "TenantId", "DefinitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReportSchedules_TenantId_OwnerId_Active_NextRunAt",
                schema: "config",
                table: "ReportSchedules",
                columns: new[] { "TenantId", "OwnerId", "Active", "NextRunAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantDefinitions_TenantId_Kind_Code_Revision",
                schema: "config",
                table: "TenantDefinitions",
                columns: new[] { "TenantId", "Kind", "Code", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantDefinitions_TenantId_Kind_Code_State",
                schema: "config",
                table: "TenantDefinitions",
                columns: new[] { "TenantId", "Kind", "Code", "State" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','PUBLISHED')");
            // A published definition is never rewritten; a produced report run is never changed. The application checks the same rules first.
            migrationBuilder.Sql("""
                CREATE FUNCTION config.guard_tenant_definition() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='DELETE' OR OLD."Kind"<>NEW."Kind" OR OLD."Code"<>NEW."Code" OR OLD."Revision"<>NEW."Revision" OR OLD."Id"<>NEW."Id" OR OLD."TenantId"<>NEW."TenantId" OR
                     OLD."State" IN ('SUPERSEDED','WITHDRAWN') OR
                     (OLD."State"<>'DRAFT' OR NEW."State"<>'DRAFT') AND (OLD."ContentJson"<>NEW."ContentJson" OR OLD."Hash"<>NEW."Hash" OR OLD."AuthorsJson"<>NEW."AuthorsJson") OR
                     OLD."State"='PUBLISHED' AND (NEW."State"<>'SUPERSEDED' OR OLD."ApprovedBy" IS DISTINCT FROM NEW."ApprovedBy" OR OLD."EffectiveFrom" IS DISTINCT FROM NEW."EffectiveFrom")
                  THEN RAISE EXCEPTION 'Published tenant definitions are immutable' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER tenant_definition_guard BEFORE UPDATE OR DELETE ON config."TenantDefinitions" FOR EACH ROW EXECUTE FUNCTION config.guard_tenant_definition();
                CREATE FUNCTION config.reject_report_run_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'A produced report run is immutable' USING ERRCODE='55000'; END; $$;
                CREATE TRIGGER report_run_immutable BEFORE UPDATE ON config."ReportRuns" FOR EACH ROW EXECUTE FUNCTION config.reject_report_run_update();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP FUNCTION config.guard_tenant_definition() CASCADE; DROP FUNCTION config.reject_report_run_update() CASCADE;""");
            migrationBuilder.DropTable(
                name: "DynamicFieldUses",
                schema: "config");

            migrationBuilder.DropTable(
                name: "ReportRuns",
                schema: "config");

            migrationBuilder.DropTable(
                name: "ReportSchedules",
                schema: "config");

            migrationBuilder.DropTable(
                name: "TenantBrandings",
                schema: "config");

            migrationBuilder.DropTable(
                name: "TenantDefinitions",
                schema: "config");

            migrationBuilder.DropTable(
                name: "DynamicFieldValues",
                schema: "config");

            migrationBuilder.DropTable(
                name: "ReportDefinitions",
                schema: "config");
        }
    }
}
