using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RewardIncentive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reward");

            migrationBuilder.CreateTable(
                name: "RewardDefinitions",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RootId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RevisionNo = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    PublishedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RetiredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardDefinitions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RewardDefinition_Publisher", "\"State\" NOT IN ('PUBLISHED','RETIRED') OR (\"PublishedBy\" IS NOT NULL AND \"PublishedAt\" IS NOT NULL AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"PublishedBy\"::text)))");
                    table.CheckConstraint("CK_RewardDefinition_State", "\"Kind\" IN ('RUBRIC','CATALOG') AND \"State\" IN ('DRAFT','IN_REVIEW','PUBLISHED','RETIRED') AND \"RevisionNo\">0 AND \"Revision\">0");
                    table.ForeignKey(
                        name: "FK_RewardDefinitions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RewardEvents",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    SubjectKind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardEvents", x => new { x.TenantId, x.SubjectId, x.Revision });
                    table.CheckConstraint("CK_RewardEvent", "\"Revision\">0 AND \"SubjectKind\" IN ('RUBRIC','CATALOG','SETTINGS','REVIEW','AWARD','APPEAL')");
                });

            migrationBuilder.CreateTable(
                name: "RewardProgramSettings",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProgramId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PrivacyMode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    RubricRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    BudgetRef = table.Column<Guid>(type: "uuid", nullable: true),
                    BudgetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    MaxPointsPerDecision = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    AppealDays = table.Column<int>(type: "integer", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardProgramSettings", x => new { x.TenantId, x.ProgramId });
                    table.CheckConstraint("CK_RewardProgramSetting", "\"Mode\" IN ('RECOGNITION_ONLY','POINTS','CONTROLLED_AWARD') AND \"PrivacyMode\" IN ('PRIVATE','TEAM_AGGREGATE','CONSENTED_INTERNAL') AND \"MaxPointsPerDecision\">0 AND \"MaxPointsPerDecision\"<=100 AND \"AppealDays\" BETWEEN 1 AND 90 AND \"Revision\">0 AND (\"Mode\"='RECOGNITION_ONLY' OR \"RubricRevisionId\" IS NOT NULL) AND ((\"Mode\"='CONTROLLED_AWARD' AND \"BudgetRef\" IS NOT NULL AND \"BudgetAmount\">0 AND \"Currency\" IS NOT NULL) OR (\"Mode\"<>'CONTROLLED_AWARD' AND \"BudgetRef\" IS NULL AND \"BudgetAmount\" IS NULL AND \"Currency\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_RewardProgramSetting_Program",
                        columns: x => new { x.TenantId, x.ProgramId },
                        principalSchema: "recognition",
                        principalTable: "Records",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RewardProgramSetting_Rubric",
                        columns: x => new { x.TenantId, x.RubricRevisionId },
                        principalSchema: "reward",
                        principalTable: "RewardDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RewardReviews",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NominationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProgramId = table.Column<Guid>(type: "uuid", nullable: false),
                    RubricRevisionId = table.Column<Guid>(type: "uuid", nullable: true),
                    NomineeId = table.Column<Guid>(type: "uuid", nullable: false),
                    NominatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    FingerprintsJson = table.Column<string>(type: "text", nullable: false),
                    DuplicateState = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AssignmentState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: true),
                    EvidenceState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EvidenceRevision = table.Column<long>(type: "bigint", nullable: true),
                    EvidenceVerifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ScoresJson = table.Column<string>(type: "text", nullable: false),
                    ComputedPoints = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardReviews", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RewardReview_Independent", "\"NomineeId\"<>\"NominatorId\" AND (\"ReviewerId\" IS NULL OR (\"ReviewerId\"<>\"NomineeId\" AND \"ReviewerId\"<>\"NominatorId\")) AND (\"EvidenceVerifiedBy\" IS NULL OR (\"EvidenceVerifiedBy\"<>\"NomineeId\" AND \"EvidenceVerifiedBy\"<>\"NominatorId\")) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\"=\"ReviewerId\")");
                    table.CheckConstraint("CK_RewardReview_State", "\"State\" IN ('OPEN','DECIDED','SUPERSEDED') AND \"AssignmentState\" IN ('UNASSIGNED','ASSIGNED','BLOCKED','COMPLETED') AND \"EvidenceState\" IN ('UNVERIFIED','VERIFIED') AND \"DuplicateState\" IN ('NONE','REVIEW_REQUIRED','RESOLVED_DISTINCT') AND \"Revision\">0 AND (\"Decision\" IS NULL OR \"Decision\" IN ('APPROVE','REJECT')) AND (\"State\"='OPEN' OR (\"Decision\" IS NOT NULL AND \"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL)) AND (\"Decision\" IS DISTINCT FROM 'APPROVE' OR \"EvidenceState\"='VERIFIED')");
                    table.ForeignKey(
                        name: "FK_RewardReview_Nomination",
                        columns: x => new { x.TenantId, x.NominationId },
                        principalSchema: "recognition",
                        principalTable: "Records",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RewardReview_Rubric",
                        columns: x => new { x.TenantId, x.RubricRevisionId },
                        principalSchema: "reward",
                        principalTable: "RewardDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RewardStocks",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Reserved = table.Column<int>(type: "integer", nullable: false),
                    Committed = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardStocks", x => new { x.TenantId, x.CatalogRevisionId });
                    table.CheckConstraint("CK_RewardStock", "\"Quantity\">=0 AND \"Reserved\">=0 AND \"Committed\">=0 AND \"Reserved\"+\"Committed\"<=\"Quantity\"");
                    table.ForeignKey(
                        name: "FK_RewardStock_Catalog",
                        columns: x => new { x.TenantId, x.CatalogRevisionId },
                        principalSchema: "reward",
                        principalTable: "RewardDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RewardBudgets",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProgramId = table.Column<Guid>(type: "uuid", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Reserved = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Committed = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardBudgets", x => new { x.TenantId, x.ProgramId });
                    table.CheckConstraint("CK_RewardBudget", "\"Amount\">0 AND \"Reserved\">=0 AND \"Committed\">=0 AND \"Reserved\"+\"Committed\"<=\"Amount\"");
                    table.ForeignKey(
                        name: "FK_RewardBudget_Settings",
                        columns: x => new { x.TenantId, x.ProgramId },
                        principalSchema: "reward",
                        principalTable: "RewardProgramSettings",
                        principalColumns: new[] { "TenantId", "ProgramId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RewardAppeals",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    NominationId = table.Column<Guid>(type: "uuid", nullable: false),
                    FiledBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Late = table.Column<bool>(type: "boolean", nullable: false),
                    LateReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    FiledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardAppeals", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RewardAppeal", "\"State\" IN ('OPEN','IN_REVIEW','UPHELD','OVERTURNED','REASSESS','WITHDRAWN') AND \"Revision\">0 AND (\"ReviewerId\" IS NULL OR \"ReviewerId\"<>\"FiledBy\") AND (\"DecidedBy\" IS NULL OR \"DecidedBy\"=\"ReviewerId\") AND ((\"State\" IN ('UPHELD','OVERTURNED','REASSESS')) = (\"Outcome\" IS NOT NULL AND \"Outcome\"=\"State\" AND \"DecidedBy\" IS NOT NULL)) AND (NOT \"Late\" OR \"LateReason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_RewardAppeal_Review",
                        columns: x => new { x.TenantId, x.ReviewId },
                        principalSchema: "reward",
                        principalTable: "RewardReviews",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RewardAwards",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProgramId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogRevisionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    UnitValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    TotalValue = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    DeliveryState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ReservedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    FulfilledBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ProofRef = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReturnProofRef = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardAwards", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RewardAward_Independent", "(\"ApprovedBy\" IS NULL OR (\"ApprovedBy\"<>\"RecipientId\" AND \"ApprovedBy\"<>\"ReservedBy\")) AND (\"FulfilledBy\" IS NULL OR \"FulfilledBy\"<>\"RecipientId\") AND \"RequestedBy\"<>\"RecipientId\"");
                    table.CheckConstraint("CK_RewardAward_State", "\"State\" IN ('REQUESTED','RESERVED','APPROVED','DISPATCH_PENDING','DELIVERED','CANCELLED','RETURNED') AND \"DeliveryState\" IN ('NOT_REQUESTED','DISABLED_NOT_REGISTERED','PENDING','CONFIRMED','UNKNOWN') AND \"Kind\" IN ('NON_MONETARY','MONETARY') AND \"Quantity\">=1 AND \"UnitValue\">=0 AND \"TotalValue\"=\"Quantity\"*\"UnitValue\" AND \"Revision\">0 AND (\"State\" NOT IN ('DELIVERED','RETURNED') OR (\"ProofRef\" IS NOT NULL AND \"ReceivedAt\" IS NOT NULL AND \"FulfilledBy\" IS NOT NULL)) AND (\"State\"<>'RETURNED' OR \"ReturnProofRef\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_RewardAward_Catalog",
                        columns: x => new { x.TenantId, x.CatalogRevisionId },
                        principalSchema: "reward",
                        principalTable: "RewardDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RewardAward_Review",
                        columns: x => new { x.TenantId, x.ReviewId },
                        principalSchema: "reward",
                        principalTable: "RewardReviews",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RewardLedgerEntries",
                schema: "reward",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProgramId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SignedPoints = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    OriginalEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RecordedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RewardLedgerEntries", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RewardLedgerEntry", "\"EntryType\" IN ('CREDIT','REVERSAL','ADJUSTMENT') AND ((\"EntryType\"='CREDIT' AND \"SignedPoints\">0 AND \"OriginalEntryId\" IS NULL) OR (\"EntryType\"='REVERSAL' AND \"SignedPoints\"<0 AND \"OriginalEntryId\" IS NOT NULL) OR (\"EntryType\"='ADJUSTMENT' AND \"SignedPoints\"<>0)) AND \"RecordedBy\"<>\"RecipientId\"");
                    table.ForeignKey(
                        name: "FK_RewardLedgerEntry_Original",
                        columns: x => new { x.TenantId, x.OriginalEntryId },
                        principalSchema: "reward",
                        principalTable: "RewardLedgerEntries",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RewardLedgerEntry_Review",
                        columns: x => new { x.TenantId, x.ReviewId },
                        principalSchema: "reward",
                        principalTable: "RewardReviews",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RewardAppeal_Open",
                schema: "reward",
                table: "RewardAppeals",
                columns: new[] { "TenantId", "ReviewId" },
                unique: true,
                filter: "\"State\" IN ('OPEN','IN_REVIEW')");

            migrationBuilder.CreateIndex(
                name: "IX_RewardAwards_TenantId_CatalogRevisionId",
                schema: "reward",
                table: "RewardAwards",
                columns: new[] { "TenantId", "CatalogRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_RewardAwards_TenantId_ProgramId",
                schema: "reward",
                table: "RewardAwards",
                columns: new[] { "TenantId", "ProgramId" });

            migrationBuilder.CreateIndex(
                name: "IX_RewardAwards_TenantId_ReviewId_RecipientId_CatalogRevisionId",
                schema: "reward",
                table: "RewardAwards",
                columns: new[] { "TenantId", "ReviewId", "RecipientId", "CatalogRevisionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RewardDefinition_Working",
                schema: "reward",
                table: "RewardDefinitions",
                columns: new[] { "TenantId", "RootId" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','IN_REVIEW')");

            migrationBuilder.CreateIndex(
                name: "IX_RewardDefinitions_TenantId_Kind_Code_RevisionNo",
                schema: "reward",
                table: "RewardDefinitions",
                columns: new[] { "TenantId", "Kind", "Code", "RevisionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RewardLedgerEntries_TenantId_OriginalEntryId",
                schema: "reward",
                table: "RewardLedgerEntries",
                columns: new[] { "TenantId", "OriginalEntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_RewardLedgerEntries_TenantId_RecipientId",
                schema: "reward",
                table: "RewardLedgerEntries",
                columns: new[] { "TenantId", "RecipientId" });

            migrationBuilder.CreateIndex(
                name: "IX_RewardLedgerEntries_TenantId_ReviewId_RecipientId_EntryType~",
                schema: "reward",
                table: "RewardLedgerEntries",
                columns: new[] { "TenantId", "ReviewId", "RecipientId", "EntryType", "OperationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RewardLedgerEntry_OneCredit",
                schema: "reward",
                table: "RewardLedgerEntries",
                columns: new[] { "TenantId", "ReviewId" },
                unique: true,
                filter: "\"EntryType\"='CREDIT'");

            migrationBuilder.CreateIndex(
                name: "IX_RewardProgramSettings_TenantId_RubricRevisionId",
                schema: "reward",
                table: "RewardProgramSettings",
                columns: new[] { "TenantId", "RubricRevisionId" });

            migrationBuilder.CreateIndex(
                name: "IX_RewardReview_Active",
                schema: "reward",
                table: "RewardReviews",
                columns: new[] { "TenantId", "NominationId" },
                unique: true,
                filter: "\"State\"<>'SUPERSEDED'");

            migrationBuilder.CreateIndex(
                name: "IX_RewardReviews_TenantId_ProgramId",
                schema: "reward",
                table: "RewardReviews",
                columns: new[] { "TenantId", "ProgramId" });

            migrationBuilder.CreateIndex(
                name: "IX_RewardReviews_TenantId_RubricRevisionId",
                schema: "reward",
                table: "RewardReviews",
                columns: new[] { "TenantId", "RubricRevisionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RewardAppeals",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardAwards",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardBudgets",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardEvents",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardLedgerEntries",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardStocks",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardProgramSettings",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardReviews",
                schema: "reward");

            migrationBuilder.DropTable(
                name: "RewardDefinitions",
                schema: "reward");
        }
    }
}
