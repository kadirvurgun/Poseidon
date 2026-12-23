using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TenantRoleGovernance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts");

            migrationBuilder.CreateTable(
                name: "TenantRoles",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Automated = table.Column<bool>(type: "boolean", nullable: false),
                    PublishedRevision = table.Column<int>(type: "integer", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantRoles", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_TenantRoles_Closed", "\"Code\" ~ '^[A-Z][A-Z0-9_]{2,63}$' AND length(\"Name\") BETWEEN 1 AND 120 AND length(\"CreatedBy\") > 0 AND (\"PublishedRevision\" IS NULL OR \"PublishedRevision\" >= 1) AND \"Provenance\" IN ('Operator','SyntheticUnverified') AND (\"Provenance\" = 'Operator' OR \"PublishedRevision\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_TenantRoles_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantRoleAssignments",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    MembershipId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AssignedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RemovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RemovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantRoleAssignments", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_TenantRoleAssignments_Closed", "\"Status\" IN ('Active','Removed') AND length(\"AssignedBy\") > 0 AND ((\"Status\" = 'Active' AND \"RemovedAt\" IS NULL AND \"RemovedBy\" IS NULL) OR (\"Status\" = 'Removed' AND \"RemovedAt\" IS NOT NULL AND \"RemovedBy\" IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_TenantRoleAssignments_Membership",
                        columns: x => new { x.TenantId, x.MembershipId },
                        principalSchema: "identity",
                        principalTable: "Memberships",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantRoleAssignments_Role",
                        columns: x => new { x.TenantId, x.RoleId },
                        principalSchema: "identity",
                        principalTable: "TenantRoles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantRoleRevisions",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Grants = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Permissions = table.Column<string>(type: "text", nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    SourceRevision = table.Column<int>(type: "integer", nullable: true),
                    AuthorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PublishedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ClosedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantRoleRevisions", x => new { x.TenantId, x.RoleId, x.Revision });
                    table.CheckConstraint("CK_TenantRoleRevisions_Closed", "\"Revision\" >= 1 AND \"State\" IN ('Draft','Published','Superseded','Discarded') AND length(\"ContentHash\") = 64 AND length(\"Reason\") BETWEEN 1 AND 1000 AND length(\"AuthorId\") > 0 AND (\"SourceRevision\" IS NULL OR \"SourceRevision\" >= 1) AND ((\"State\" = 'Draft' AND \"PublishedBy\" IS NULL AND \"PublishedAt\" IS NULL AND \"ClosedAt\" IS NULL) OR (\"State\" = 'Discarded' AND \"PublishedBy\" IS NULL AND \"ClosedAt\" IS NOT NULL) OR (\"State\" IN ('Published','Superseded') AND \"PublishedBy\" IS NOT NULL AND \"PublishedAt\" IS NOT NULL AND \"PublishedBy\" <> \"AuthorId\" AND length(\"Grants\") > 0))");
                    table.ForeignKey(
                        name: "FK_TenantRoleRevisions_Role",
                        columns: x => new { x.TenantId, x.RoleId },
                        principalSchema: "identity",
                        principalTable: "TenantRoles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts",
                sql: "\"Action\" IN ('MembershipImport','MembershipSuspend','MembershipResume','MembershipRevoke','MembershipSecuritySuspend','DelegationCreate','DelegationRevoke','MembershipCreate','MembershipGrantUpdate','MembershipInvitationReissue','MembershipInvitationAccept','InvitationLifetimeUpdate','TenantRoleCreate','TenantRoleDraftSave','TenantRoleRevise','TenantRolePublish','TenantRoleDiscard','TenantRoleAssign','TenantRoleUnassign')");

            migrationBuilder.CreateIndex(
                name: "IX_TenantRoleAssignments_Active",
                schema: "identity",
                table: "TenantRoleAssignments",
                columns: new[] { "TenantId", "RoleId", "MembershipId" },
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_TenantRoleAssignments_Membership",
                schema: "identity",
                table: "TenantRoleAssignments",
                columns: new[] { "TenantId", "MembershipId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantRoleRevisions_Draft",
                schema: "identity",
                table: "TenantRoleRevisions",
                columns: new[] { "TenantId", "RoleId" },
                unique: true,
                filter: "\"State\" = 'Draft'");

            migrationBuilder.CreateIndex(
                name: "IX_TenantRoleRevisions_Published",
                schema: "identity",
                table: "TenantRoleRevisions",
                columns: new[] { "TenantId", "RoleId", "State" },
                unique: true,
                filter: "\"State\" = 'Published'");

            migrationBuilder.CreateIndex(
                name: "IX_TenantRoles_Code",
                schema: "identity",
                table: "TenantRoles",
                columns: new[] { "TenantId", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantRoleAssignments",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "TenantRoleRevisions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "TenantRoles",
                schema: "identity");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MembershipCommandReceipts_Action",
                schema: "identity",
                table: "MembershipCommandReceipts",
                sql: "\"Action\" IN ('MembershipImport','MembershipSuspend','MembershipResume','MembershipRevoke','MembershipSecuritySuspend','DelegationCreate','DelegationRevoke','MembershipCreate','MembershipGrantUpdate','MembershipInvitationReissue','MembershipInvitationAccept','InvitationLifetimeUpdate')");
        }
    }
}
