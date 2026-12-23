using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DefectNumberKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DefectNoKey",
                schema: "technical",
                table: "Defects",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            // PO6-A (PO UAT 23.12.2026): the derived comparison key of the declared defect number (DefectPolicy.NumberKey: trimmed,
            // ASCII letters upper case; translate() folds exactly a-z, independent of the database locale). Existing copies of one number on one vessel are kept unchanged: only the first declared (revision 1 saved
            // first) receives the key, the others keep a null key, and their next save must choose another number (409
            // defect_no_duplicate). No declared field, revision, actor or hash changes; the key is a derived index column, so this
            // controlled backfill writes no business content and needs no user attribution.
            // The draft guard lets a save change the key like the other declared columns; ownership stays immutable.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION technical.guard_defect_draft() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'Defect history cannot be removed'; END IF;
                IF (to_jsonb(OLD)-ARRAY['FieldsJson','DefectNoKey','AssetId','AssetRevision','AssetVersion','AssetHash','SourceVersion','Hash','Provenance','ActorId','SavedAt','Revision'])
                IS DISTINCT FROM (to_jsonb(NEW)-ARRAY['FieldsJson','DefectNoKey','AssetId','AssetRevision','AssetVersion','AssetHash','SourceVersion','Hash','Provenance','ActorId','SavedAt','Revision'])
                OR NEW."Revision" <> OLD."Revision"+1 THEN RAISE EXCEPTION 'Immutable defect ownership'; END IF;RETURN NEW;
                END $$;
                """);
            // The guard also demands a new revision for every change. This backfill is not a revision, so the guard is set
            // aside for this one statement inside the migration transaction and restored right after it.
            migrationBuilder.Sql("""ALTER TABLE technical."Defects" DISABLE TRIGGER "Defect_Guard";""");
            migrationBuilder.Sql("""
                UPDATE technical."Defects" AS d SET "DefectNoKey" = k.number
                FROM (
                    SELECT x."TenantId", x."Id", translate(regexp_replace(x."FieldsJson"::jsonb -> 'defect_no' ->> 'value', '^[[:space:]]+|[[:space:]]+$', '', 'g'), 'abcdefghijklmnopqrstuvwxyz', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ') AS number,
                        row_number() OVER (PARTITION BY x."TenantId", x."VesselId", translate(regexp_replace(x."FieldsJson"::jsonb -> 'defect_no' ->> 'value', '^[[:space:]]+|[[:space:]]+$', '', 'g'), 'abcdefghijklmnopqrstuvwxyz', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ')
                            ORDER BY (SELECT r."SavedAt" FROM technical."DefectRevisions" AS r WHERE r."TenantId" = x."TenantId" AND r."DefectId" = x."Id" AND r."Revision" = 1) NULLS LAST, x."Id") AS n
                    FROM technical."Defects" AS x
                    WHERE x."FieldsJson"::jsonb -> 'defect_no' ->> 'state' = 'Known'
                ) AS k
                WHERE d."TenantId" = k."TenantId" AND d."Id" = k."Id" AND k.n = 1 AND k.number <> '';
                """);
            migrationBuilder.Sql("""ALTER TABLE technical."Defects" ENABLE TRIGGER "Defect_Guard";""");

            migrationBuilder.CreateIndex(
                name: "UX_Defect_Number",
                schema: "technical",
                table: "Defects",
                columns: new[] { "TenantId", "VesselId", "DefectNoKey" },
                unique: true,
                filter: "\"DefectNoKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Defect_Number",
                schema: "technical",
                table: "Defects");

            migrationBuilder.DropColumn(
                name: "DefectNoKey",
                schema: "technical",
                table: "Defects");

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION technical.guard_defect_draft() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                IF TG_OP <> 'UPDATE' THEN RAISE EXCEPTION 'Defect history cannot be removed'; END IF;
                IF (to_jsonb(OLD)-ARRAY['FieldsJson','AssetId','AssetRevision','AssetVersion','AssetHash','SourceVersion','Hash','Provenance','ActorId','SavedAt','Revision'])
                IS DISTINCT FROM (to_jsonb(NEW)-ARRAY['FieldsJson','AssetId','AssetRevision','AssetVersion','AssetHash','SourceVersion','Hash','Provenance','ActorId','SavedAt','Revision'])
                OR NEW."Revision" <> OLD."Revision"+1 THEN RAISE EXCEPTION 'Immutable defect ownership'; END IF;RETURN NEW;
                END $$;
                """);
        }
    }
}
