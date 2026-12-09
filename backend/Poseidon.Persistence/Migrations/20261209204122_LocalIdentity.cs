using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LocalIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks");

            migrationBuilder.AddColumn<bool>(
                name: "DecidedAsDeputy",
                schema: "workflow",
                table: "Tasks",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "IdentityMails",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ProtectedPayload = table.Column<string>(type: "text", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastErrorCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityMails", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IdentityMails_Closed", "\"Kind\" IN ('EmailVerification','PasswordReset','EmailOtp','PasswordChanged','AccountLocked','Invitation') AND \"State\" IN ('Queued','Sent','Failed') AND \"Attempts\" >= 0 AND (\"State\" = 'Queued' OR \"ProtectedPayload\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_IdentityMails_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IdentityPolicyRevisions",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PasswordMinLength = table.Column<int>(type: "integer", nullable: false),
                    PasswordMaxLength = table.Column<int>(type: "integer", nullable: false),
                    RequireUppercase = table.Column<bool>(type: "boolean", nullable: false),
                    RequireLowercase = table.Column<bool>(type: "boolean", nullable: false),
                    RequireDigit = table.Column<bool>(type: "boolean", nullable: false),
                    RequireSymbol = table.Column<bool>(type: "boolean", nullable: false),
                    PasswordHistory = table.Column<int>(type: "integer", nullable: false),
                    PasswordMaxAgeDays = table.Column<int>(type: "integer", nullable: false),
                    LockoutThreshold = table.Column<int>(type: "integer", nullable: false),
                    LockoutMinutes = table.Column<int>(type: "integer", nullable: false),
                    ResetTokenMinutes = table.Column<int>(type: "integer", nullable: false),
                    VerificationTokenHours = table.Column<int>(type: "integer", nullable: false),
                    RequireVerifiedEmail = table.Column<bool>(type: "boolean", nullable: false),
                    MfaMode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    AllowTotp = table.Column<bool>(type: "boolean", nullable: false),
                    AllowEmailOtp = table.Column<bool>(type: "boolean", nullable: false),
                    SessionMinutes = table.Column<int>(type: "integer", nullable: false),
                    ImpersonationEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    ImpersonationMaxMinutes = table.Column<int>(type: "integer", nullable: false),
                    AllowPasswordSignIn = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AuthorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityPolicyRevisions", x => new { x.TenantId, x.Revision });
                    table.CheckConstraint("CK_IdentityPolicyRevisions_Closed", "\"State\" IN ('Draft','Approved','Rejected','Superseded') AND \"MfaMode\" IN ('Off','Optional','Required','RequiredForAdmins') AND \"Revision\" >= 1 AND \"PasswordMinLength\" BETWEEN 8 AND 64 AND \"PasswordMaxLength\" BETWEEN 64 AND 256 AND \"LockoutThreshold\" BETWEEN 3 AND 20 AND \"SessionMinutes\" BETWEEN 5 AND 720 AND length(\"Reason\") BETWEEN 1 AND 1000 AND ((\"State\" = 'Draft' AND \"DecidedBy\" IS NULL) OR (\"State\" = 'Superseded') OR (\"State\" IN ('Approved','Rejected') AND \"DecidedBy\" IS NOT NULL AND \"DecidedBy\" <> \"AuthorId\"))");
                    table.ForeignKey(
                        name: "FK_IdentityPolicyRevisions_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IdentityProviders",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    Authority = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    ClientId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    ProtectedSecret = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Scopes = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    LdapHost = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    LdapPort = table.Column<int>(type: "integer", nullable: true),
                    LdapUseSsl = table.Column<bool>(type: "boolean", nullable: false),
                    LdapBaseDn = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    LdapBindDn = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    LdapUserFilter = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    LdapEmailAttribute = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AllowedDomains = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityProviders", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_IdentityProviders_Id", x => x.Id);
                    table.CheckConstraint("CK_IdentityProviders_Closed", "\"Kind\" IN ('Google','Microsoft','Oidc','Ldap') AND length(\"DisplayName\") BETWEEN 1 AND 80 AND (\"Kind\" = 'Ldap' OR (\"Authority\" IS NOT NULL AND \"ClientId\" IS NOT NULL)) AND (\"Kind\" <> 'Ldap' OR (\"LdapHost\" IS NOT NULL AND \"LdapBaseDn\" IS NOT NULL)) AND (\"LdapPort\" IS NULL OR \"LdapPort\" BETWEEN 1 AND 65535)");
                    table.ForeignKey(
                        name: "FK_IdentityProviders_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Impersonations",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ImpersonatorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    TargetAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    OriginSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Impersonations", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Impersonations_Closed", "\"ReasonCode\" IN ('SupportRequest','Troubleshooting','AccessReview','Training') AND \"ImpersonatorAccountId\" <> \"TargetAccountId\" AND \"ExpiresAt\" > \"StartedAt\" AND ((\"EndedAt\" IS NULL AND \"EndReason\" IS NULL) OR (\"EndedAt\" IS NOT NULL AND \"EndReason\" IN ('Ended','Expired','SignOut','Revoked')))");
                    table.ForeignKey(
                        name: "FK_Impersonations_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobTitles",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobTitles", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_JobTitles_Closed", "\"Status\" IN ('Active','Retired') AND length(\"Name\") BETWEEN 1 AND 120 AND \"Code\" ~ '^[A-Z][A-Z0-9_-]{1,39}$'");
                    table.ForeignKey(
                        name: "FK_JobTitles_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LocalCredentials",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    LoginName = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    EmailVerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PasswordHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    PasswordChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    MustChangePassword = table.Column<bool>(type: "boolean", nullable: false),
                    FailedAttempts = table.Column<int>(type: "integer", nullable: false),
                    LockoutEndsAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LockoutCount = table.Column<int>(type: "integer", nullable: false),
                    TotpSecret = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    TotpEnabledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TotpLastStep = table.Column<long>(type: "bigint", nullable: true),
                    EmailOtpEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    LastSignInAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocalCredentials", x => new { x.TenantId, x.AccountId });
                    table.CheckConstraint("CK_LocalCredentials_Closed", "\"Status\" IN ('Active','Disabled') AND length(\"LoginName\") BETWEEN 3 AND 254 AND \"LoginName\" = lower(\"LoginName\") AND \"FailedAttempts\" >= 0 AND \"LockoutCount\" >= 0 AND (\"TotpEnabledAt\" IS NULL OR \"TotpSecret\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_LocalCredentials_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformSettings",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Singleton = table.Column<bool>(type: "boolean", nullable: false),
                    TenancyMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DefaultTenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSettings", x => x.TenantId);
                    table.CheckConstraint("CK_PlatformSettings_Closed", "\"TenancyMode\" IN ('MultiTenant','SingleTenant') AND \"Singleton\" = true");
                    table.ForeignKey(
                        name: "FK_PlatformSettings_DefaultTenant",
                        column: x => x.DefaultTenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSettings_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserGroups",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserGroups", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_UserGroups_Closed", "\"Status\" IN ('Active','Retired') AND length(\"Name\") BETWEEN 1 AND 120 AND \"Code\" ~ '^[A-Z][A-Z0-9_-]{1,39}$'");
                    table.ForeignKey(
                        name: "FK_UserGroups_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserSessions",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MfaMethod = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RevocationReason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ImpersonationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClientLabel = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSessions", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_UserSessions_Id", x => x.Id);
                    table.CheckConstraint("CK_UserSessions_Closed", "\"Method\" IN ('Password','Oidc','Ldap','Impersonation') AND (\"MfaMethod\" IS NULL OR \"MfaMethod\" IN ('Totp','EmailOtp','RecoveryCode')) AND (\"RevocationReason\" IS NULL OR \"RevocationReason\" IN ('SignOut','UserRevoked','AdminRevoked','PasswordChanged','PasswordReset','MfaChanged','AccountDisabled','ImpersonationEnded','Expired')) AND ((\"RevokedAt\" IS NULL AND \"RevocationReason\" IS NULL) OR (\"RevokedAt\" IS NOT NULL AND \"RevocationReason\" IS NOT NULL)) AND \"ExpiresAt\" > \"CreatedAt\"");
                    table.ForeignKey(
                        name: "FK_UserSessions_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExternalLogins",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Subject = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    LinkedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastUsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalLogins", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ExternalLogins_Subject", "length(\"Subject\") BETWEEN 1 AND 512");
                    table.ForeignKey(
                        name: "FK_ExternalLogins_Account",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalSchema: "identity",
                        principalTable: "Accounts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExternalLogins_Provider",
                        columns: x => new { x.TenantId, x.ProviderId },
                        principalSchema: "identity",
                        principalTable: "IdentityProviders",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AccountProfiles",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    TimeZone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    JobTitleId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    AvatarContentType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Avatar = table.Column<byte[]>(type: "bytea", nullable: true),
                    AvatarUpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountProfiles", x => new { x.TenantId, x.AccountId });
                    table.CheckConstraint("CK_AccountProfiles_Closed", "(\"Language\" IS NULL OR \"Language\" IN ('tr','en','de','fr','es','it','pt','nl','el','ru','uk','pl','ro','bg','ar','zh','ja')) AND (\"Avatar\" IS NULL OR (octet_length(\"Avatar\") <= 524288 AND \"AvatarContentType\" IN ('image/png','image/jpeg','image/webp')))");
                    table.ForeignKey(
                        name: "FK_AccountProfiles_Account",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalSchema: "identity",
                        principalTable: "Accounts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AccountProfiles_Company",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AccountProfiles_JobTitle",
                        columns: x => new { x.TenantId, x.JobTitleId },
                        principalSchema: "identity",
                        principalTable: "JobTitles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AccountProfiles_Position",
                        columns: x => new { x.TenantId, x.PositionId },
                        principalSchema: "hr",
                        principalTable: "PositionDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IdentityTokens",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityTokens", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IdentityTokens_Closed", "\"Purpose\" IN ('EmailVerification','PasswordReset','EmailOtp') AND length(\"TokenHash\") = 64 AND \"Attempts\" >= 0 AND \"ExpiresAt\" > \"CreatedAt\"");
                    table.ForeignKey(
                        name: "FK_IdentityTokens_Credential",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalSchema: "identity",
                        principalTable: "LocalCredentials",
                        principalColumns: new[] { "TenantId", "AccountId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PasswordHistory",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PasswordHash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordHistory", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_PasswordHistory_Credential",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalSchema: "identity",
                        principalTable: "LocalCredentials",
                        principalColumns: new[] { "TenantId", "AccountId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecoveryCodes",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecoveryCodes", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RecoveryCodes_Hash", "length(\"CodeHash\") = 64");
                    table.ForeignKey(
                        name: "FK_RecoveryCodes_Credential",
                        columns: x => new { x.TenantId, x.AccountId },
                        principalSchema: "identity",
                        principalTable: "LocalCredentials",
                        principalColumns: new[] { "TenantId", "AccountId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserGroupMembers",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    MembershipId = table.Column<Guid>(type: "uuid", nullable: false),
                    AddedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserGroupMembers", x => new { x.TenantId, x.GroupId, x.MembershipId });
                    table.ForeignKey(
                        name: "FK_UserGroupMembers_Group",
                        columns: x => new { x.TenantId, x.GroupId },
                        principalSchema: "identity",
                        principalTable: "UserGroups",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserGroupMembers_Membership",
                        columns: x => new { x.TenantId, x.MembershipId },
                        principalSchema: "identity",
                        principalTable: "Memberships",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserGroupPermissions",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    Permission = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    AddedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserGroupPermissions", x => new { x.TenantId, x.GroupId, x.Permission });
                    table.CheckConstraint("CK_UserGroupPermissions_Name", "\"Permission\" ~ '^[a-z][a-z0-9_.]{1,127}$'");
                    table.ForeignKey(
                        name: "FK_UserGroupPermissions_Group",
                        columns: x => new { x.TenantId, x.GroupId },
                        principalSchema: "identity",
                        principalTable: "UserGroups",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserGroupRoles",
                schema: "identity",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    AddedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    AddedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserGroupRoles", x => new { x.TenantId, x.GroupId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_UserGroupRoles_Group",
                        columns: x => new { x.TenantId, x.GroupId },
                        principalSchema: "identity",
                        principalTable: "UserGroups",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserGroupRoles_Role",
                        columns: x => new { x.TenantId, x.RoleId },
                        principalSchema: "identity",
                        principalTable: "TenantRoles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks",
                sql: "\"State\" IN ('OPEN','DONE','REASSIGNED','CLOSED') AND (\"State\"='DONE')=(\"Outcome\" IS NOT NULL) AND (\"Outcome\" IS NULL)=(\"DecidedBy\" IS NULL) AND (\"Outcome\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('APPROVE','REJECT','RETURN')) AND (\"Step\" IS NOT NULL OR \"DecidedBy\" IS NULL OR \"DecidedBy\"=\"AssigneeId\" AND NOT \"DecidedAsDeputy\" OR \"DecidedBy\"<>\"AssigneeId\" AND \"DecidedAsDeputy\") AND (NOT \"DecidedAsDeputy\" OR \"Step\" IS NULL AND \"DecidedBy\" IS NOT NULL) AND (\"EscalateAt\" IS NULL)=(\"EscalationId\" IS NULL) AND \"DueAt\">\"OpenedAt\"");

            migrationBuilder.CreateIndex(
                name: "IX_AccountProfiles_TenantId_CompanyId",
                schema: "identity",
                table: "AccountProfiles",
                columns: new[] { "TenantId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountProfiles_TenantId_JobTitleId",
                schema: "identity",
                table: "AccountProfiles",
                columns: new[] { "TenantId", "JobTitleId" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountProfiles_TenantId_PositionId",
                schema: "identity",
                table: "AccountProfiles",
                columns: new[] { "TenantId", "PositionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLogins_AccountProvider",
                schema: "identity",
                table: "ExternalLogins",
                columns: new[] { "TenantId", "AccountId", "ProviderId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLogins_ProviderSubject",
                schema: "identity",
                table: "ExternalLogins",
                columns: new[] { "ProviderId", "Subject" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalLogins_TenantId_ProviderId",
                schema: "identity",
                table: "ExternalLogins",
                columns: new[] { "TenantId", "ProviderId" });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityMails_Queue",
                schema: "identity",
                table: "IdentityMails",
                columns: new[] { "State", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityPolicyRevisions_Draft",
                schema: "identity",
                table: "IdentityPolicyRevisions",
                column: "TenantId",
                unique: true,
                filter: "\"State\" = 'Draft'");

            migrationBuilder.CreateIndex(
                name: "IX_IdentityProviders_Code",
                schema: "identity",
                table: "IdentityProviders",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IdentityTokens_Account",
                schema: "identity",
                table: "IdentityTokens",
                columns: new[] { "TenantId", "AccountId", "Purpose" });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityTokens_Hash",
                schema: "identity",
                table: "IdentityTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Impersonations_Impersonator",
                schema: "identity",
                table: "Impersonations",
                columns: new[] { "TenantId", "ImpersonatorAccountId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Impersonations_Target",
                schema: "identity",
                table: "Impersonations",
                columns: new[] { "TenantId", "TargetAccountId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_JobTitles_Code",
                schema: "identity",
                table: "JobTitles",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LocalCredentials_Account",
                schema: "identity",
                table: "LocalCredentials",
                column: "AccountId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LocalCredentials_LoginName",
                schema: "identity",
                table: "LocalCredentials",
                column: "LoginName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PasswordHistory_Account",
                schema: "identity",
                table: "PasswordHistory",
                columns: new[] { "TenantId", "AccountId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSettings_DefaultTenantId",
                schema: "identity",
                table: "PlatformSettings",
                column: "DefaultTenantId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSettings_Singleton",
                schema: "identity",
                table: "PlatformSettings",
                column: "Singleton",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecoveryCodes_Account",
                schema: "identity",
                table: "RecoveryCodes",
                columns: new[] { "TenantId", "AccountId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserGroupMembers_Membership",
                schema: "identity",
                table: "UserGroupMembers",
                columns: new[] { "TenantId", "MembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserGroupRoles_TenantId_RoleId",
                schema: "identity",
                table: "UserGroupRoles",
                columns: new[] { "TenantId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserGroups_Code",
                schema: "identity",
                table: "UserGroups",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserSessions_Account",
                schema: "identity",
                table: "UserSessions",
                columns: new[] { "TenantId", "AccountId", "RevokedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountProfiles",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "ExternalLogins",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "IdentityMails",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "IdentityPolicyRevisions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "IdentityTokens",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "Impersonations",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "PasswordHistory",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "PlatformSettings",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "RecoveryCodes",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "UserGroupMembers",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "UserGroupPermissions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "UserGroupRoles",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "UserSessions",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "JobTitles",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "IdentityProviders",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "LocalCredentials",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "UserGroups",
                schema: "identity");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "DecidedAsDeputy",
                schema: "workflow",
                table: "Tasks");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkflowTask_State",
                schema: "workflow",
                table: "Tasks",
                sql: "\"State\" IN ('OPEN','DONE','REASSIGNED','CLOSED') AND (\"State\"='DONE')=(\"Outcome\" IS NOT NULL) AND (\"Outcome\" IS NULL)=(\"DecidedBy\" IS NULL) AND (\"Outcome\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('APPROVE','REJECT','RETURN')) AND (\"Step\" IS NOT NULL OR \"DecidedBy\" IS NULL OR \"DecidedBy\"=\"AssigneeId\") AND (\"EscalateAt\" IS NULL)=(\"EscalationId\" IS NULL) AND \"DueAt\">\"OpenedAt\"");
        }
    }
}
