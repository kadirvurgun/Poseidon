using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// IDENTITY-LOCAL-01. Built-in identity provider state. Secrets (password hash, TOTP secret, provider client secret, token and
// recovery-code hashes, mail payload) never enter audit summaries, logs or API responses.

// Password sign-in credential of one account. LoginName is the normalized e-mail, unique across the installation (the one
// cross-tenant read at sign-in, keyed by the submitted login only).
public sealed class LocalCredential : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AccountId { get; set; }
    public required string LoginName { get; set; }
    public required string Email { get; set; }
    public DateTimeOffset? EmailVerifiedAt { get; set; }
    // ASP.NET Core Identity PasswordHasher v3 format; null until the holder sets a password (invitation) or for an
    // external-only account.
    public string? PasswordHash { get; set; }
    public DateTimeOffset? PasswordChangedAt { get; set; }
    public bool MustChangePassword { get; set; }
    public int FailedAttempts { get; set; }
    public DateTimeOffset? LockoutEndsAt { get; set; }
    public int LockoutCount { get; set; }
    // Data-protected TOTP secret; TotpEnabledAt marks a confirmed enrolment.
    public string? TotpSecret { get; set; }
    public DateTimeOffset? TotpEnabledAt { get; set; }
    public long? TotpLastStep { get; set; }
    public bool EmailOtpEnabled { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset? LastSignInAt { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class PasswordHistoryEntry : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AccountId { get; set; }
    public Guid Id { get; set; }
    public required string PasswordHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class RecoveryCode : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AccountId { get; set; }
    public Guid Id { get; set; }
    public required string CodeHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}

// Single-use, expiring token (e-mail verification, password reset, e-mail OTP). Only its SHA-256 is stored.
public sealed class IdentityToken : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public required string Purpose { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public int Attempts { get; set; }
    public uint Version { get; set; }
}

// Server session (52.02 §7 "Oturumlar ve cihazlar"). The cookie carries its id; a revoked or expired row ends the session on
// the next request.
public sealed class UserSession : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public required string Method { get; set; }
    public string? MfaMethod { get; set; }
    public Guid? ProviderId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public string? RevocationReason { get; set; }
    public Guid? ImpersonationId { get; set; }
    // Coarse client label (browser family / OS) derived server-side; no IP address and no full user agent.
    public string? ClientLabel { get; set; }
    public uint Version { get; set; }
}

// Login-as record (52.02 §9: off by default, reason, time box, audit). The impersonated session is read-only.
public sealed class ImpersonationRecord : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid ImpersonatorAccountId { get; set; }
    public Guid TargetAccountId { get; set; }
    public required string ReasonCode { get; set; }
    // Optional reference (ticket number); free text never copied into audit summaries.
    public string? Reference { get; set; }
    public Guid OriginSessionId { get; set; }
    public Guid SessionId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
    public uint Version { get; set; }
}

// External sign-in provider of a tenant (Google, Microsoft Entra, generic OIDC/OAuth2, LDAP).
public sealed class IdentityProvider : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Kind { get; set; }
    public required string Code { get; set; }
    public required string DisplayName { get; set; }
    public bool Enabled { get; set; }
    public string? Authority { get; set; }
    public string? ClientId { get; set; }
    // Data-protected client secret (OIDC) or bind password (LDAP).
    public string? ProtectedSecret { get; set; }
    public string? Scopes { get; set; }
    public string? LdapHost { get; set; }
    public int? LdapPort { get; set; }
    public bool LdapUseSsl { get; set; } = true;
    public string? LdapBaseDn { get; set; }
    public string? LdapBindDn { get; set; }
    public string? LdapUserFilter { get; set; }
    public string? LdapEmailAttribute { get; set; }
    public string? AllowedDomains { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public required string UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

// Explicit link between an account and an external identity (provider + validated subject). Never created by e-mail match.
public sealed class ExternalLogin : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public Guid ProviderId { get; set; }
    public required string Subject { get; set; }
    public required string LinkedBy { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
}

// Tenant identity policy revision. Effective = latest Approved; a Draft is approved or rejected by another administrator.
public sealed class IdentityPolicyRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public int Revision { get; set; }
    public required string State { get; set; }
    public int PasswordMinLength { get; set; }
    public int PasswordMaxLength { get; set; }
    public bool RequireUppercase { get; set; }
    public bool RequireLowercase { get; set; }
    public bool RequireDigit { get; set; }
    public bool RequireSymbol { get; set; }
    public int PasswordHistory { get; set; }
    public int PasswordMaxAgeDays { get; set; }
    public int LockoutThreshold { get; set; }
    public int LockoutMinutes { get; set; }
    public int ResetTokenMinutes { get; set; }
    public int VerificationTokenHours { get; set; }
    public bool RequireVerifiedEmail { get; set; }
    public required string MfaMode { get; set; }
    public bool AllowTotp { get; set; }
    public bool AllowEmailOtp { get; set; }
    public int SessionMinutes { get; set; }
    public bool ImpersonationEnabled { get; set; }
    public int ImpersonationMaxMinutes { get; set; }
    public bool AllowPasswordSignIn { get; set; }
    // SYSADMIN-02: tenant opt-in for the system administrator's self-approval of administrative configuration (default false).
    public bool SystemAdministratorSelfApproval { get; set; }
    public required string Reason { get; set; }
    public required string AuthorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    // SYSADMIN-02: true when the tenant's system administrator approved its own work (SystemAdministratorSelfApproval); set only with the approval.
    public bool SelfApproved { get; set; }
    public uint Version { get; set; }

    public IdentityPolicySettings ToSettings() => new()
    {
        PasswordMinLength = PasswordMinLength, PasswordMaxLength = PasswordMaxLength, RequireUppercase = RequireUppercase,
        RequireLowercase = RequireLowercase, RequireDigit = RequireDigit, RequireSymbol = RequireSymbol, PasswordHistory = PasswordHistory,
        PasswordMaxAgeDays = PasswordMaxAgeDays, LockoutThreshold = LockoutThreshold, LockoutMinutes = LockoutMinutes,
        ResetTokenMinutes = ResetTokenMinutes, VerificationTokenHours = VerificationTokenHours, RequireVerifiedEmail = RequireVerifiedEmail,
        MfaMode = MfaMode, AllowTotp = AllowTotp, AllowEmailOtp = AllowEmailOtp, SessionMinutes = SessionMinutes,
        ImpersonationEnabled = ImpersonationEnabled, ImpersonationMaxMinutes = ImpersonationMaxMinutes, AllowPasswordSignIn = AllowPasswordSignIn,
        SystemAdministratorSelfApproval = SystemAdministratorSelfApproval
    };

    public void Apply(IdentityPolicySettings s)
    {
        PasswordMinLength = s.PasswordMinLength; PasswordMaxLength = s.PasswordMaxLength; RequireUppercase = s.RequireUppercase;
        RequireLowercase = s.RequireLowercase; RequireDigit = s.RequireDigit; RequireSymbol = s.RequireSymbol; PasswordHistory = s.PasswordHistory;
        PasswordMaxAgeDays = s.PasswordMaxAgeDays; LockoutThreshold = s.LockoutThreshold; LockoutMinutes = s.LockoutMinutes;
        ResetTokenMinutes = s.ResetTokenMinutes; VerificationTokenHours = s.VerificationTokenHours; RequireVerifiedEmail = s.RequireVerifiedEmail;
        MfaMode = s.MfaMode; AllowTotp = s.AllowTotp; AllowEmailOtp = s.AllowEmailOtp; SessionMinutes = s.SessionMinutes;
        ImpersonationEnabled = s.ImpersonationEnabled; ImpersonationMaxMinutes = s.ImpersonationMaxMinutes; AllowPasswordSignIn = s.AllowPasswordSignIn;
        SystemAdministratorSelfApproval = s.SystemAdministratorSelfApproval;
    }
}

// Account management (52.02 §7): display name, contact e-mail, language, time zone, avatar, position and title. Preferences
// are not security policy; position/title/company are organisational labels and never grant a permission.
public sealed class AccountProfile : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid AccountId { get; set; }
    public string? DisplayName { get; set; }
    public string? Language { get; set; }
    public string? TimeZone { get; set; }
    public Guid? PositionId { get; set; }
    public Guid? JobTitleId { get; set; }
    public Guid? CompanyId { get; set; }
    public string? AvatarContentType { get; set; }
    public byte[]? Avatar { get; set; }
    public DateTimeOffset? AvatarUpdatedAt { get; set; }
    public required string UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

// Ünvan catalog (job title, e.g. "Fleet Manager", "Superintendent"). Code is immutable; rows are retired, never deleted.
public sealed class JobTitle : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

// User group: members inherit the group's published tenant roles and its direct permissions (never decision authority).
public sealed class UserGroup : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public required string Status { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class UserGroupMember : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid GroupId { get; set; }
    public Guid MembershipId { get; set; }
    public required string AddedBy { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

public sealed class UserGroupRole : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid GroupId { get; set; }
    public Guid RoleId { get; set; }
    public required string AddedBy { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

public sealed class UserGroupPermission : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid GroupId { get; set; }
    public required string Permission { get; set; }
    public required string AddedBy { get; set; }
    public DateTimeOffset AddedAt { get; set; }
}

// Identity mail outbox (verification, reset, OTP, security notices). The payload (recipient, link/code) is data-protected
// and cleared once sent or failed; the dispatcher never logs it.
public sealed class IdentityMail : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public required string Kind { get; set; }
    public string? ProtectedPayload { get; set; }
    public required string State { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public string? LastErrorCode { get; set; }
    public uint Version { get; set; }
}

// Installation-level tenancy switch (user decision 09.12.2026: SaaS = MultiTenant, on-prem = SingleTenant). Exactly one row,
// owned by the platform operator tenant. SingleTenant hides the organisation selector and tenant administration and refuses
// new tenants; the server keeps enforcing tenant isolation in both modes.
public sealed class PlatformSetting : ITenantEntity
{
    public Guid TenantId { get; set; }
    public bool Singleton { get; set; } = true;
    public required string TenancyMode { get; set; }
    public Guid DefaultTenantId { get; set; }
    public required string UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

public static class LocalIdentityStorage
{
    public const string MultiTenant = "MultiTenant";
    public const string SingleTenant = "SingleTenant";
    public static readonly string[] TenancyModes = [MultiTenant, SingleTenant];
    public static readonly string[] CredentialStatuses = ["Active", "Disabled"];
    public static readonly string[] PolicyStates = ["Draft", "Approved", "Rejected", "Superseded"];
    public static readonly string[] CatalogStatuses = ["Active", "Retired"];
    public static readonly string[] MailKinds = ["EmailVerification", "PasswordReset", "EmailOtp", "PasswordChanged", "AccountLocked", "Invitation"];
    public static readonly string[] MailStates = ["Queued", "Sent", "Failed"];
    public static readonly string[] ImpersonationEndReasons = ["Ended", "Expired", "SignOut", "Revoked"];

    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => $"'{v}'"))})";

    internal static void Configure(ModelBuilder model)
    {
        const string schema = AccountMembershipStorage.IdentitySchema;
        model.Entity<LocalCredential>(b =>
        {
            b.ToTable("LocalCredentials", schema, t => t.HasCheckConstraint("CK_LocalCredentials_Closed",
                In("Status", CredentialStatuses) + " AND length(\"LoginName\") BETWEEN 3 AND 254 AND \"LoginName\" = lower(\"LoginName\") AND " +
                "\"FailedAttempts\" >= 0 AND \"LockoutCount\" >= 0 AND (\"TotpEnabledAt\" IS NULL OR \"TotpSecret\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.AccountId });
            b.HasIndex(x => x.AccountId).IsUnique().HasDatabaseName("IX_LocalCredentials_Account");
            b.HasIndex(x => x.LoginName).IsUnique().HasDatabaseName("IX_LocalCredentials_LoginName");
            b.Property(x => x.LoginName).HasMaxLength(254);
            b.Property(x => x.Email).HasMaxLength(254);
            b.Property(x => x.PasswordHash).HasMaxLength(512);
            b.Property(x => x.TotpSecret).HasMaxLength(1024);
            b.Property(x => x.Status).HasMaxLength(16);
            b.Property(x => x.CreatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_LocalCredentials_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PasswordHistoryEntry>(b =>
        {
            b.ToTable("PasswordHistory", schema);
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.AccountId, x.CreatedAt }).HasDatabaseName("IX_PasswordHistory_Account");
            b.Property(x => x.PasswordHash).HasMaxLength(512);
            b.HasOne<LocalCredential>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).HasConstraintName("FK_PasswordHistory_Credential").OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<RecoveryCode>(b =>
        {
            b.ToTable("RecoveryCodes", schema, t => t.HasCheckConstraint("CK_RecoveryCodes_Hash", "length(\"CodeHash\") = 64"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.AccountId }).HasDatabaseName("IX_RecoveryCodes_Account");
            b.Property(x => x.CodeHash).HasMaxLength(64);
            b.HasOne<LocalCredential>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).HasConstraintName("FK_RecoveryCodes_Credential").OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<IdentityToken>(b =>
        {
            b.ToTable("IdentityTokens", schema, t => t.HasCheckConstraint("CK_IdentityTokens_Closed",
                In("Purpose", LocalIdentityPolicy.TokenPurposes) + " AND length(\"TokenHash\") = 64 AND \"Attempts\" >= 0 AND \"ExpiresAt\" > \"CreatedAt\""));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => x.TokenHash).IsUnique().HasDatabaseName("IX_IdentityTokens_Hash");
            b.HasIndex(x => new { x.TenantId, x.AccountId, x.Purpose }).HasDatabaseName("IX_IdentityTokens_Account");
            b.Property(x => x.Purpose).HasMaxLength(32);
            b.Property(x => x.TokenHash).HasMaxLength(64);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<LocalCredential>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).HasConstraintName("FK_IdentityTokens_Credential").OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<UserSession>(b =>
        {
            b.ToTable("UserSessions", schema, t => t.HasCheckConstraint("CK_UserSessions_Closed",
                In("Method", LocalIdentityPolicy.SignInMethods) + " AND (\"MfaMethod\" IS NULL OR " + In("MfaMethod", LocalIdentityPolicy.MfaMethods) + ") AND " +
                "(\"RevocationReason\" IS NULL OR " + In("RevocationReason", LocalIdentityPolicy.SessionRevocationReasons) + ") AND " +
                "((\"RevokedAt\" IS NULL AND \"RevocationReason\" IS NULL) OR (\"RevokedAt\" IS NOT NULL AND \"RevocationReason\" IS NOT NULL)) AND \"ExpiresAt\" > \"CreatedAt\""));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => x.Id).HasName("AK_UserSessions_Id");
            b.HasIndex(x => new { x.TenantId, x.AccountId, x.RevokedAt }).HasDatabaseName("IX_UserSessions_Account");
            b.Property(x => x.Method).HasMaxLength(16);
            b.Property(x => x.MfaMethod).HasMaxLength(16);
            b.Property(x => x.RevokedBy).HasMaxLength(200);
            b.Property(x => x.RevocationReason).HasMaxLength(32);
            b.Property(x => x.ClientLabel).HasMaxLength(80);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_UserSessions_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ImpersonationRecord>(b =>
        {
            b.ToTable("Impersonations", schema, t => t.HasCheckConstraint("CK_Impersonations_Closed",
                In("ReasonCode", LocalIdentityPolicy.ImpersonationReasons) + " AND \"ImpersonatorAccountId\" <> \"TargetAccountId\" AND \"ExpiresAt\" > \"StartedAt\" AND " +
                "((\"EndedAt\" IS NULL AND \"EndReason\" IS NULL) OR (\"EndedAt\" IS NOT NULL AND " + In("EndReason", ImpersonationEndReasons) + "))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.ImpersonatorAccountId, x.StartedAt }).HasDatabaseName("IX_Impersonations_Impersonator");
            b.HasIndex(x => new { x.TenantId, x.TargetAccountId, x.StartedAt }).HasDatabaseName("IX_Impersonations_Target");
            b.Property(x => x.ReasonCode).HasMaxLength(32);
            b.Property(x => x.Reference).HasMaxLength(120);
            b.Property(x => x.EndReason).HasMaxLength(16);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_Impersonations_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IdentityProvider>(b =>
        {
            b.ToTable("IdentityProviders", schema, t => t.HasCheckConstraint("CK_IdentityProviders_Closed",
                In("Kind", LocalIdentityPolicy.ProviderKinds) + " AND length(\"DisplayName\") BETWEEN 1 AND 80 AND " +
                "(\"Kind\" = 'Ldap' OR (\"Authority\" IS NOT NULL AND \"ClientId\" IS NOT NULL)) AND " +
                "(\"Kind\" <> 'Ldap' OR (\"LdapHost\" IS NOT NULL AND \"LdapBaseDn\" IS NOT NULL)) AND (\"LdapPort\" IS NULL OR \"LdapPort\" BETWEEN 1 AND 65535)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => x.Id).HasName("AK_IdentityProviders_Id");
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_IdentityProviders_Code");
            b.Property(x => x.Kind).HasMaxLength(16);
            b.Property(x => x.Code).HasMaxLength(40);
            b.Property(x => x.DisplayName).HasMaxLength(80);
            b.Property(x => x.Authority).HasMaxLength(512);
            b.Property(x => x.ClientId).HasMaxLength(256);
            b.Property(x => x.ProtectedSecret).HasMaxLength(2048);
            b.Property(x => x.Scopes).HasMaxLength(256);
            b.Property(x => x.LdapHost).HasMaxLength(255);
            b.Property(x => x.LdapBaseDn).HasMaxLength(512);
            b.Property(x => x.LdapBindDn).HasMaxLength(512);
            b.Property(x => x.LdapUserFilter).HasMaxLength(512);
            b.Property(x => x.LdapEmailAttribute).HasMaxLength(64);
            b.Property(x => x.AllowedDomains).HasMaxLength(512);
            b.Property(x => x.CreatedBy).HasMaxLength(200);
            b.Property(x => x.UpdatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_IdentityProviders_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ExternalLogin>(b =>
        {
            b.ToTable("ExternalLogins", schema, t => t.HasCheckConstraint("CK_ExternalLogins_Subject", "length(\"Subject\") BETWEEN 1 AND 512"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.ProviderId, x.Subject }).IsUnique().HasDatabaseName("IX_ExternalLogins_ProviderSubject");
            b.HasIndex(x => new { x.TenantId, x.AccountId, x.ProviderId }).IsUnique().HasDatabaseName("IX_ExternalLogins_AccountProvider");
            b.Property(x => x.Subject).HasMaxLength(512);
            b.Property(x => x.LinkedBy).HasMaxLength(200);
            b.HasOne<IdentityProvider>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProviderId }).HasConstraintName("FK_ExternalLogins_Provider").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<UserAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).HasConstraintName("FK_ExternalLogins_Account").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IdentityPolicyRevision>(b =>
        {
            b.ToTable("IdentityPolicyRevisions", schema, t => t.HasCheckConstraint("CK_IdentityPolicyRevisions_Closed",
                In("State", PolicyStates) + " AND " + In("MfaMode", LocalIdentityPolicy.MfaModes) + " AND \"Revision\" >= 1 AND " +
                "\"PasswordMinLength\" BETWEEN 8 AND 64 AND \"PasswordMaxLength\" BETWEEN 64 AND 256 AND \"LockoutThreshold\" BETWEEN 3 AND 20 AND " +
                "\"SessionMinutes\" BETWEEN 5 AND 720 AND length(\"Reason\") BETWEEN 1 AND 1000 AND " +
                "((\"State\" = 'Draft' AND \"DecidedBy\" IS NULL) OR (\"State\" = 'Superseded') OR (\"State\" IN ('Approved','Rejected') AND \"DecidedBy\" IS NOT NULL AND (\"DecidedBy\" <> \"AuthorId\" OR \"SelfApproved\"))) AND " +
                "(NOT \"SelfApproved\" OR \"DecidedBy\" = \"AuthorId\")"));
            b.HasKey(x => new { x.TenantId, x.Revision });
            b.HasIndex(x => x.TenantId).IsUnique().HasFilter("\"State\" = 'Draft'").HasDatabaseName("IX_IdentityPolicyRevisions_Draft");
            b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.MfaMode).HasMaxLength(24);
            b.Property(x => x.Reason).HasMaxLength(1000);
            b.Property(x => x.AuthorId).HasMaxLength(200);
            b.Property(x => x.DecidedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_IdentityPolicyRevisions_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<AccountProfile>(b =>
        {
            b.ToTable("AccountProfiles", schema, t => t.HasCheckConstraint("CK_AccountProfiles_Closed",
                "(\"Language\" IS NULL OR " + In("Language", LocalIdentityPolicy.Languages) + ") AND " +
                "(\"Avatar\" IS NULL OR (octet_length(\"Avatar\") <= 524288 AND \"AvatarContentType\" IN ('image/png','image/jpeg','image/webp')))"));
            b.HasKey(x => new { x.TenantId, x.AccountId });
            b.Property(x => x.DisplayName).HasMaxLength(120);
            b.Property(x => x.Language).HasMaxLength(8);
            b.Property(x => x.TimeZone).HasMaxLength(64);
            b.Property(x => x.AvatarContentType).HasMaxLength(16);
            b.Property(x => x.UpdatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<UserAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).HasConstraintName("FK_AccountProfiles_Account").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<JobTitle>().WithMany().HasForeignKey(x => new { x.TenantId, x.JobTitleId }).HasConstraintName("FK_AccountProfiles_JobTitle").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<HrPositionDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.PositionId }).HasConstraintName("FK_AccountProfiles_Position").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasConstraintName("FK_AccountProfiles_Company").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<JobTitle>(b =>
        {
            b.ToTable("JobTitles", schema, t => t.HasCheckConstraint("CK_JobTitles_Closed",
                In("Status", CatalogStatuses) + " AND length(\"Name\") BETWEEN 1 AND 120 AND \"Code\" ~ '^[A-Z][A-Z0-9_-]{1,39}$'"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_JobTitles_Code");
            b.Property(x => x.Code).HasMaxLength(40);
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.Status).HasMaxLength(16);
            b.Property(x => x.CreatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_JobTitles_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<UserGroup>(b =>
        {
            b.ToTable("UserGroups", schema, t => t.HasCheckConstraint("CK_UserGroups_Closed",
                In("Status", CatalogStatuses) + " AND length(\"Name\") BETWEEN 1 AND 120 AND \"Code\" ~ '^[A-Z][A-Z0-9_-]{1,39}$'"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_UserGroups_Code");
            b.Property(x => x.Code).HasMaxLength(40);
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.Description).HasMaxLength(500);
            b.Property(x => x.Status).HasMaxLength(16);
            b.Property(x => x.CreatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_UserGroups_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<UserGroupMember>(b =>
        {
            b.ToTable("UserGroupMembers", schema);
            b.HasKey(x => new { x.TenantId, x.GroupId, x.MembershipId });
            b.HasIndex(x => new { x.TenantId, x.MembershipId }).HasDatabaseName("IX_UserGroupMembers_Membership");
            b.Property(x => x.AddedBy).HasMaxLength(200);
            b.HasOne<UserGroup>().WithMany().HasForeignKey(x => new { x.TenantId, x.GroupId }).HasConstraintName("FK_UserGroupMembers_Group").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AccountMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.MembershipId }).HasConstraintName("FK_UserGroupMembers_Membership").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<UserGroupRole>(b =>
        {
            b.ToTable("UserGroupRoles", schema);
            b.HasKey(x => new { x.TenantId, x.GroupId, x.RoleId });
            b.Property(x => x.AddedBy).HasMaxLength(200);
            b.HasOne<UserGroup>().WithMany().HasForeignKey(x => new { x.TenantId, x.GroupId }).HasConstraintName("FK_UserGroupRoles_Group").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<TenantRole>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoleId }).HasConstraintName("FK_UserGroupRoles_Role").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<UserGroupPermission>(b =>
        {
            b.ToTable("UserGroupPermissions", schema, t => t.HasCheckConstraint("CK_UserGroupPermissions_Name", "\"Permission\" ~ '^[a-z][a-z0-9_.]{1,127}$'"));
            b.HasKey(x => new { x.TenantId, x.GroupId, x.Permission });
            b.Property(x => x.Permission).HasMaxLength(128);
            b.Property(x => x.AddedBy).HasMaxLength(200);
            b.HasOne<UserGroup>().WithMany().HasForeignKey(x => new { x.TenantId, x.GroupId }).HasConstraintName("FK_UserGroupPermissions_Group").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PlatformSetting>(b =>
        {
            b.ToTable("PlatformSettings", schema, t => t.HasCheckConstraint("CK_PlatformSettings_Closed",
                In("TenancyMode", TenancyModes) + " AND \"Singleton\" = true"));
            b.HasKey(x => x.TenantId);
            b.HasIndex(x => x.Singleton).IsUnique().HasDatabaseName("IX_PlatformSettings_Singleton");
            b.Property(x => x.TenancyMode).HasMaxLength(16);
            b.Property(x => x.UpdatedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_PlatformSettings_Tenant").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.DefaultTenantId).HasConstraintName("FK_PlatformSettings_DefaultTenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IdentityMail>(b =>
        {
            b.ToTable("IdentityMails", schema, t => t.HasCheckConstraint("CK_IdentityMails_Closed",
                In("Kind", MailKinds) + " AND " + In("State", MailStates) + " AND \"Attempts\" >= 0 AND " +
                "(\"State\" = 'Queued' OR \"ProtectedPayload\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.State, x.NextAttemptAt }).HasDatabaseName("IX_IdentityMails_Queue");
            b.Property(x => x.Kind).HasMaxLength(32);
            b.Property(x => x.ProtectedPayload).HasColumnType("text");
            b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.LastErrorCode).HasMaxLength(40);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_IdentityMails_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
    }

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var entry in changes)
        {
            switch (entry.Entity)
            {
                case LocalCredential c:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("A credential is disabled, never deleted.");
                    if (!CredentialStatuses.Contains(c.Status)) throw new InvalidOperationException("Credential status is outside its closed contract.");
                    if (entry.State == EntityState.Modified && (entry.Property(nameof(LocalCredential.AccountId)).IsModified || entry.Property(nameof(LocalCredential.CreatedAt)).IsModified))
                        throw new InvalidOperationException("Credential ownership is immutable.");
                    if (c.PasswordHash != null && !c.PasswordHash.StartsWith("AQAAAA", StringComparison.Ordinal))
                        throw new InvalidOperationException("Passwords are stored only in the Identity hash format.");
                    break;
                case PasswordHistoryEntry when entry.State == EntityState.Modified:
                    throw new InvalidOperationException("Password history is append-only.");
                case UserGroupMember or UserGroupRole or UserGroupPermission when entry.State == EntityState.Modified:
                    throw new InvalidOperationException("Group links are added or removed, never edited.");
                case ExternalLogin when entry.State == EntityState.Modified &&
                    entry.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(ExternalLogin.LastUsedAt)):
                    throw new InvalidOperationException("An external login link is immutable; unlink and link again.");
                case RecoveryCode r when entry.State == EntityState.Modified &&
                    (entry.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(RecoveryCode.UsedAt)) || entry.Property(nameof(RecoveryCode.UsedAt)).OriginalValue != null):
                    throw new InvalidOperationException("A recovery code is used exactly once.");
                case IdentityToken t:
                    if (entry.State == EntityState.Modified && (entry.Property(nameof(IdentityToken.ConsumedAt)).OriginalValue != null ||
                        entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(IdentityToken.ConsumedAt) or nameof(IdentityToken.Attempts) or nameof(IdentityToken.Version)))))
                        throw new InvalidOperationException("A consumed identity token is final; hash, purpose and expiry are immutable.");
                    break;
                case UserSession s:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Session history cannot be removed.");
                    if (entry.State == EntityState.Modified && (entry.Property(nameof(UserSession.RevokedAt)).OriginalValue != null && entry.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(UserSession.Version)) ||
                        entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(UserSession.LastSeenAt) or nameof(UserSession.RevokedAt) or nameof(UserSession.RevokedBy) or nameof(UserSession.RevocationReason) or nameof(UserSession.MfaMethod) or nameof(UserSession.Version)))))
                        throw new InvalidOperationException("A revoked session is final; session identity is immutable.");
                    break;
                case ImpersonationRecord i:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Impersonation history cannot be removed.");
                    if (entry.State == EntityState.Modified && (entry.Property(nameof(ImpersonationRecord.EndedAt)).OriginalValue != null ||
                        entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(ImpersonationRecord.EndedAt) or nameof(ImpersonationRecord.EndReason) or nameof(ImpersonationRecord.Version)))))
                        throw new InvalidOperationException("An impersonation ends exactly once.");
                    break;
                case IdentityPolicyRevision p:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Identity policy history cannot be removed.");
                    if (entry.State == EntityState.Added && p.State != "Draft") throw new InvalidOperationException("An identity policy revision starts as a draft.");
                    if (entry.State == EntityState.Modified)
                    {
                        var before = (string)entry.Property(nameof(IdentityPolicyRevision.State)).OriginalValue!;
                        var allowed = before == "Draft" || before == "Approved" && p.State == "Superseded" &&
                            entry.Properties.All(x => !x.IsModified || x.Metadata.Name is nameof(IdentityPolicyRevision.State) or nameof(IdentityPolicyRevision.Version));
                        if (!allowed) throw new InvalidOperationException("A decided identity policy revision is immutable.");
                        if (before == "Draft" && p.State is "Approved" or "Rejected" && (p.DecidedBy == null || (p.DecidedBy == p.AuthorId) != p.SelfApproved))
                            throw new InvalidOperationException("An identity policy revision is decided by another administrator.");
                        if (p.SelfApproved && p.State == "Draft") throw new InvalidOperationException("Only a decision records a self-approval.");
                    }
                    break;
                case PlatformSetting ps:
                    if (entry.State == EntityState.Deleted || !TenancyModes.Contains(ps.TenancyMode) || !ps.Singleton)
                        throw new InvalidOperationException("The platform setting is a single closed row.");
                    break;
                // DEF-GRID-20261215: an unused job title, group or sign-in provider may be deleted (JobTitleDelete, UserGroupDelete,
                // DeleteIdentityProvider). A used one is retired or disabled: the RESTRICT foreign keys refuse its removal here too.
                case UserGroupPermission gp when entry.State == EntityState.Added && MembershipRoleBundles.IsDecisionAuthority(gp.Permission):
                    throw new InvalidOperationException("Decision authority is assigned individually, never through a group.");
                case IdentityMail m:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Mail history cannot be removed.");
                    if (!MailStates.Contains(m.State) || m.State != "Queued" && m.ProtectedPayload != null)
                        throw new InvalidOperationException("A delivered or failed identity mail drops its payload.");
                    break;
            }
        }
    }
}
