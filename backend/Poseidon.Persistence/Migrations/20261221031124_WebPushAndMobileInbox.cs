using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WebPushAndMobileInbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NoticeDelivery_Closed",
                schema: "engagement",
                table: "NoticeDeliveries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NoticeChannelPreference_Closed",
                schema: "engagement",
                table: "NoticeChannelPreferences");

            migrationBuilder.AddColumn<string[]>(
                name: "MutedPush",
                schema: "engagement",
                table: "NoticeChannelPreferences",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.CreateTable(
                name: "PushDeliveries",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NoticeId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastErrorCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushDeliveries", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PushDelivery_Closed", "\"RecipientId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND \"Kind\" IN ('DUE_NOTICE','INBOX') AND \"State\" IN ('QUEUED','SENT','FAILED','NOT_CONFIGURED','CANCELLED') AND \"Attempts\">=0 AND \"Attempts\"<=5 AND (\"LastErrorCode\" IS NULL OR \"LastErrorCode\" IN ('smtp_transient','smtp_rejected','smtp_retries_exhausted','not_configured','payload_unavailable','muted_by_person','address_unavailable','recipient_no_access','source_changed','rule_ended','already_told')) AND ((\"State\"='QUEUED' AND \"NextAttemptAt\" IS NOT NULL AND \"CompletedAt\" IS NULL) OR (\"State\"<>'QUEUED' AND \"CompletedAt\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_PushDelivery_Notice",
                        columns: x => new { x.TenantId, x.NoticeId },
                        principalSchema: "engagement",
                        principalTable: "InboxNotices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PushSubscriptions",
                schema: "engagement",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    EndpointHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProtectedSubscription = table.Column<string>(type: "character varying(8192)", maxLength: 8192, nullable: true),
                    Label = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedBy = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    RevokeReason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PushSubscriptions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PushSubscription_Closed", "\"Revision\">0 AND \"ActorId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND \"State\" IN ('ACTIVE','REVOKED') AND length(\"EndpointHash\")=64 AND (\"RevokeReason\" IS NULL OR \"RevokeReason\" IN ('revoked_by_person','gone_at_push_service','replaced_by_newer_device')) AND ((\"State\"='ACTIVE' AND \"ProtectedSubscription\" IS NOT NULL AND \"RevokedAt\" IS NULL AND \"RevokedBy\" IS NULL AND \"RevokeReason\" IS NULL) OR (\"State\"='REVOKED' AND \"ProtectedSubscription\" IS NULL AND \"RevokedAt\" IS NOT NULL AND \"RevokedBy\" IS NOT NULL AND \"RevokeReason\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_PushSubscriptions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_NoticeDelivery_Closed",
                schema: "engagement",
                table: "NoticeDeliveries",
                sql: "\"Channel\" IN ('IN_APP','EMAIL','PUSH') AND \"State\" IN ('QUEUED','SENT','FAILED','NOT_CONFIGURED','CANCELLED') AND \"Attempts\">=0 AND \"Attempts\"<=5 AND \"RecipientId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND (\"LastErrorCode\" IS NULL OR \"LastErrorCode\" IN ('smtp_transient','smtp_rejected','smtp_retries_exhausted','not_configured','payload_unavailable','muted_by_person','address_unavailable','recipient_no_access','source_changed','rule_ended','already_told')) AND ((\"State\"='QUEUED' AND \"ProtectedPayload\" IS NOT NULL AND \"NextAttemptAt\" IS NOT NULL AND \"CompletedAt\" IS NULL) OR (\"State\"<>'QUEUED' AND \"ProtectedPayload\" IS NULL AND \"CompletedAt\" IS NOT NULL AND \"LeaseUntil\" IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NoticeChannelPreference_Closed",
                schema: "engagement",
                table: "NoticeChannelPreferences",
                sql: "\"Revision\">0 AND \"ActorId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND \"MutedInApp\" <@ ARRAY['VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC']::text[] AND \"MutedEmail\" <@ ARRAY['VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC']::text[] AND \"MutedPush\" <@ ARRAY['VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC','INBOX']::text[]");

            migrationBuilder.CreateIndex(
                name: "IX_PushDelivery_Due",
                schema: "engagement",
                table: "PushDeliveries",
                column: "NextAttemptAt",
                filter: "\"State\" = 'QUEUED'");

            migrationBuilder.CreateIndex(
                name: "UX_PushDelivery_Notice",
                schema: "engagement",
                table: "PushDeliveries",
                columns: new[] { "TenantId", "NoticeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PushSubscription_Person",
                schema: "engagement",
                table: "PushSubscriptions",
                columns: new[] { "TenantId", "ActorId", "State" });

            migrationBuilder.CreateIndex(
                name: "UX_PushSubscription_Device",
                schema: "engagement",
                table: "PushSubscriptions",
                columns: new[] { "TenantId", "ActorId", "EndpointHash" },
                unique: true,
                filter: "\"State\" = 'ACTIVE'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The earlier version knows no push channel: a rule or a delivery that uses it would break its checks. Push devices, deliveries and reminders are never dropped silently.
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM engagement.\"NoticeDeliveries\" WHERE \"Channel\"='PUSH') OR EXISTS (SELECT 1 FROM engagement.\"DueNoticeRules\" WHERE \"ContentJson\" LIKE '%\"PUSH\"%') OR EXISTS (SELECT 1 FROM engagement.\"PushSubscriptions\") OR EXISTS (SELECT 1 FROM engagement.\"PushDeliveries\") THEN RAISE EXCEPTION 'NP-07 rollback refused: push devices, deliveries or reminders exist'; END IF; END $$;");
            migrationBuilder.DropTable(
                name: "PushDeliveries",
                schema: "engagement");

            migrationBuilder.DropTable(
                name: "PushSubscriptions",
                schema: "engagement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NoticeDelivery_Closed",
                schema: "engagement",
                table: "NoticeDeliveries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NoticeChannelPreference_Closed",
                schema: "engagement",
                table: "NoticeChannelPreferences");

            migrationBuilder.DropColumn(
                name: "MutedPush",
                schema: "engagement",
                table: "NoticeChannelPreferences");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NoticeDelivery_Closed",
                schema: "engagement",
                table: "NoticeDeliveries",
                sql: "\"Channel\" IN ('IN_APP','EMAIL') AND \"State\" IN ('QUEUED','SENT','FAILED','NOT_CONFIGURED','CANCELLED') AND \"Attempts\">=0 AND \"Attempts\"<=5 AND \"RecipientId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND (\"LastErrorCode\" IS NULL OR \"LastErrorCode\" IN ('smtp_transient','smtp_rejected','smtp_retries_exhausted','not_configured','payload_unavailable','muted_by_person','address_unavailable','recipient_no_access','source_changed','rule_ended','already_told')) AND ((\"State\"='QUEUED' AND \"ProtectedPayload\" IS NOT NULL AND \"NextAttemptAt\" IS NOT NULL AND \"CompletedAt\" IS NULL) OR (\"State\"<>'QUEUED' AND \"ProtectedPayload\" IS NULL AND \"CompletedAt\" IS NOT NULL AND \"LeaseUntil\" IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NoticeChannelPreference_Closed",
                schema: "engagement",
                table: "NoticeChannelPreferences",
                sql: "\"Revision\">0 AND \"ActorId\"<>'00000000-0000-0000-0000-000000000000'::uuid AND \"MutedInApp\" <@ ARRAY['VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC']::text[] AND \"MutedEmail\" <@ ARRAY['VESSEL_CERTIFICATE','CREW_CERTIFICATE','DRILL','TRAINING_PLAN_ITEM','TEMPORARY_MOC']::text[]");
        }
    }
}
