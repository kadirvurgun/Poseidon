namespace Poseidon.Domain;

// IDENTITY-LOCAL-01 WP-D (docs/tasks/IDENTITY-LOCAL-01.md "Effective permissions", IDN-08, IDN-11; 52.02 Rev3 §7 account
// management, ACC05 no self-escalation, §9 decision authority). Pure rules for user groups, the account profile, the
// identity-policy maker-checker and the tenancy mode. The API applies them; storage guards and CHECK constraints are the
// second line.
public static class UserGroupPolicy
{
    // Closed refusal codes (SecurityEventCodes / HTTP problem codes).
    public const string UnknownPermission = "unknown_permission";
    public const string DecisionAuthority = "decision_authority_not_groupable";
    public const string ExceedsAuthority = "exceeds_grantor_authority";
    public const string SelfElevation = "self_elevation";
    public const string ConfigurationManaged = "configuration_managed";
    public const string RoleNotPublished = "role_not_published";
    public const int MaximumGroupsPerTenant = 200;
    public const int MaximumLinksPerGroup = 500;

    public static bool ValidName(string? name) => name is { Length: > 0 and <= 120 } && name.Trim() == name && !name.Any(char.IsControl);

    public static bool ValidDescription(string? description) => description == null ||
        description.Length <= 500 && description.Trim() == description && !description.Any(c => char.IsControl(c) && c is not ('\n' or '\r'));

    public static bool ValidStatus(string? status) => status is "Active" or "Retired";

    // Permissions a group may carry: a known server permission that is never a decision authority (decisions are assigned
    // individually to a person, 13.03 paragraph:11-12; 52.02 §9).
    public static bool Groupable(string permission) => !MembershipRoleBundles.IsDecisionAuthority(permission);

    // A direct permission added to a group. Null means acceptable.
    public static string? PermissionRefusal(string? permission, IReadOnlySet<string> known, IReadOnlyCollection<string> editor)
    {
        if (permission is not { Length: > 0 and <= 128 } || !known.Contains(permission)) return UnknownPermission;
        if (!Groupable(permission)) return DecisionAuthority;
        return editor.Contains(permission) ? null : ExceedsAuthority;
    }

    // A published tenant role added to a group: every permission the role contributes through a group must be held by the editor.
    // Decision-authority permissions of the role never flow through a group, so they are not part of the comparison.
    public static string? RoleRefusal(bool published, IReadOnlyCollection<string> rolePermissions, IReadOnlyCollection<string> editor)
    {
        if (!published) return RoleNotPublished;
        return GroupGrants(true, [rolePermissions], []).All(editor.Contains) ? null : ExceedsAuthority;
    }

    // What one group grants to its members: the published permissions of its roles ∪ its direct permissions, never a decision
    // authority, and nothing while the group is retired.
    public static string[] GroupGrants(bool active, IEnumerable<IReadOnlyCollection<string>> rolePermissions, IEnumerable<string> direct)
    {
        if (!active) return [];
        return rolePermissions.SelectMany(r => r).Concat(direct).Where(p => !string.IsNullOrEmpty(p) && Groupable(p))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    // Adding a member (or re-activating a group): the editor never hands out a permission the editor does not hold. Adding
    // oneself is reported as self-elevation (52.02 ACC05) so the refusal is not mistaken for a missing administrator right.
    public static string? MemberRefusal(bool self, IReadOnlyCollection<string> groupGrants, IReadOnlyCollection<string> editor)
    {
        if (groupGrants.All(editor.Contains)) return null;
        return self ? SelfElevation : ExceedsAuthority;
    }
}

// Account management preferences and organisational labels (52.02 §7). Labels grant nothing.
public static class AccountProfilePolicy
{
    public const int DisplayNameMax = 120;

    public static bool ValidDisplayName(string? value) => value == null ||
        value.Length is > 0 and <= DisplayNameMax && value.Trim() == value && !value.Any(char.IsControl);

    public static Dictionary<string, string[]> ValidatePreferences(string? displayName, string? language, string? timeZone)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!ValidDisplayName(displayName)) errors["displayName"] = ["invalid"];
        if (language != null && !LocalIdentityPolicy.Languages.Contains(language, StringComparer.Ordinal)) errors["language"] = ["unsupported"];
        if (timeZone != null && !LocalIdentityPolicy.IsValidTimeZone(timeZone)) errors["timeZone"] = ["unknown"];
        return errors;
    }

    // a***@d***.com: enough for the holder to recognise the sign-in address, never the address itself.
    public static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var at = email.LastIndexOf('@');
        if (at <= 0 || at == email.Length - 1) return "***";
        var domain = email[(at + 1)..];
        var dot = domain.LastIndexOf('.');
        var host = dot > 0 ? domain[..dot] : domain;
        var tld = dot > 0 && dot < domain.Length - 1 ? domain[(dot + 1)..] : null;
        return email[0] + "***@" + host[0] + "***" + (tld == null ? "" : "." + tld);
    }
}

// Maker-checker for the tenant identity policy (52.02 Rev3 "Parola ve MFA": a local password engine exists only under a policy;
// the author never approves the own revision).
public static class IdentityPolicyWorkflow
{
    public const string SeparationOfDuties = "separation_of_duties";
    public const string DraftExists = "pending_change_exists";
    public const int ReasonMax = 1000;

    public static bool ValidReason(string? reason) => reason is { Length: > 0 and <= ReasonMax } && reason.Trim().Length > 0 &&
        !reason.Any(c => char.IsControl(c) && c is not ('\n' or '\r'));

    // Approve/reject: another person than the author, unless the tenant lets its system administrator approve its own
    // configuration (SYSADMIN-02, SystemAdministratorSelfApproval).
    public static string? DecisionRefusal(string authorId, string deciderId, bool selfApproval = false) =>
        string.Equals(authorId, deciderId, StringComparison.Ordinal) && !selfApproval ? SeparationOfDuties : null;

    // Every property of IdentityPolicySettings, for "the full settings object is required" (no silent default for a missing field).
    public static readonly string[] SettingNames = typeof(IdentityPolicySettings).GetProperties()
        .Where(p => p.CanRead && p.GetMethod?.IsPublic == true && p.Name != "EqualityContract").Select(p => p.Name).Order(StringComparer.Ordinal).ToArray();
}

// Installation tenancy mode (user decision 09.12.2026: SaaS = MultiTenant, on-prem = SingleTenant; IDN-11).
public static class TenancyPolicy
{
    public const string MultiTenant = "MultiTenant";
    public const string SingleTenant = "SingleTenant";
    public const string SingleTenantMode = "single_tenant_mode";
    public const string MultipleTenants = "tenancy_multiple_tenants";

    public static bool ValidMode(string? mode) => mode is MultiTenant or SingleTenant;

    public static bool ValidTenantCode(string? code) => LocalIdentityPolicy.IsCatalogCode(code);

    public static bool ValidTenantName(string? name) => name is { Length: > 0 and <= 200 } && name.Trim() == name && !name.Any(char.IsControl);

    public static string? CreateRefusal(string mode) => mode == SingleTenant ? SingleTenantMode : null;

    // Switching to SingleTenant is only allowed with exactly one tenant, which must be the default tenant.
    public static string? SwitchRefusal(string mode, int tenantCount, bool defaultIsTheOnlyTenant) =>
        mode == SingleTenant && (tenantCount != 1 || !defaultIsTheOnlyTenant) ? MultipleTenants : null;

    // Menu: tenant administration is hidden in SingleTenant mode, except for a manager who must be able to switch back.
    public static bool ShowsPlatformAdministration(bool canRead, bool canManage, string mode) =>
        canManage || canRead && mode != SingleTenant;
}
