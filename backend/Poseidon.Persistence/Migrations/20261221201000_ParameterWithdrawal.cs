using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParameterWithdrawal : Migration
    {
        // UXF-03: the author may withdraw (or replace) an own open proposal. A WITHDRAWN decision is the only one whose decider is
        // the author; every APPROVED/REJECTED decision still needs an independent decider. The rest of the guard is unchanged.
        private static string DecisionGuard(bool withdrawal) => $$"""
            CREATE OR REPLACE FUNCTION config.guard_parameter_decision() RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE revision record;
            BEGIN
              IF TG_OP <> 'INSERT' THEN RAISE EXCEPTION 'Parameter lineage is immutable' USING ERRCODE='55000'; END IF;
              SELECT v."AuthorId", v."Provenance", v."EffectiveFrom", v."EffectiveTo" INTO revision FROM config."ParameterRevisions" v
                WHERE v."TenantId"=NEW."TenantId" AND v."RootId"=NEW."RootId" AND v."Id"=NEW."RevisionId";
              IF NOT FOUND THEN RAISE EXCEPTION 'Parameter decision requires an independent decider' USING ERRCODE='23514'; END IF;
            {{(withdrawal ? WithdrawalRule : "")}}
              IF revision."AuthorId" = NEW."DeciderId"
              THEN RAISE EXCEPTION 'Parameter decision requires an independent decider' USING ERRCODE='23514'; END IF;
              IF NEW."Outcome" = 'APPROVED' AND (revision."Provenance" <> 'DeclaredUnverified' OR NEW."SelectedFrom" < revision."EffectiveFrom"
                 OR NEW."SelectedFrom" < NEW."DecidedAt" OR (revision."EffectiveTo" IS NOT NULL AND NEW."SelectedFrom" >= revision."EffectiveTo"))
              THEN RAISE EXCEPTION 'Invalid parameter approval' USING ERRCODE='23514'; END IF;
              RETURN NEW;
            END $$;
            """;

        private const string WithdrawalRule = """
              IF NEW."Outcome" = 'WITHDRAWN' THEN
                IF revision."AuthorId" <> NEW."DeciderId" OR revision."Provenance" <> 'DeclaredUnverified'
                THEN RAISE EXCEPTION 'Only the author withdraws a parameter proposal' USING ERRCODE='23514'; END IF;
                RETURN NEW;
              END IF;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DecisionGuard(true));
            migrationBuilder.DropCheckConstraint(
                name: "CK_ParameterDecisions_Outcome",
                schema: "config",
                table: "ParameterDecisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ParameterCommandReceipts_Action",
                schema: "config",
                table: "ParameterCommandReceipts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ParameterDecisions_Outcome",
                schema: "config",
                table: "ParameterDecisions",
                sql: "\"Outcome\" IN ('APPROVED','REJECTED','WITHDRAWN') AND ((\"Outcome\" = 'APPROVED') = (\"SelectedFrom\" IS NOT NULL)) AND \"Sequence\" > 0 AND char_length(\"Reason\") BETWEEN 10 AND 2000 AND \"DeciderId\" <> '00000000-0000-0000-0000-000000000000'::uuid");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ParameterCommandReceipts_Action",
                schema: "config",
                table: "ParameterCommandReceipts",
                sql: "\"Action\" IN ('ParameterPropose','ParameterApprove','ParameterReject','ParameterWithdraw') AND \"RootRevision\" > 0 AND \"Fingerprint\" ~ '^[0-9a-f]{64}$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reverting requires that no WITHDRAWN decision or ParameterWithdraw receipt exists (the old constraints reject them).
            migrationBuilder.Sql(DecisionGuard(false));

            migrationBuilder.DropCheckConstraint(
                name: "CK_ParameterDecisions_Outcome",
                schema: "config",
                table: "ParameterDecisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ParameterCommandReceipts_Action",
                schema: "config",
                table: "ParameterCommandReceipts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ParameterDecisions_Outcome",
                schema: "config",
                table: "ParameterDecisions",
                sql: "\"Outcome\" IN ('APPROVED','REJECTED') AND ((\"Outcome\" = 'APPROVED') = (\"SelectedFrom\" IS NOT NULL)) AND \"Sequence\" > 0 AND char_length(\"Reason\") BETWEEN 10 AND 2000 AND \"DeciderId\" <> '00000000-0000-0000-0000-000000000000'::uuid");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ParameterCommandReceipts_Action",
                schema: "config",
                table: "ParameterCommandReceipts",
                sql: "\"Action\" IN ('ParameterPropose','ParameterApprove','ParameterReject') AND \"RootRevision\" > 0 AND \"Fingerprint\" ~ '^[0-9a-f]{64}$'");
        }
    }
}
