namespace Poseidon.Domain;

// IDENTITY-ADOPT (PO 13.12.2026: "Keycloak çıksın, normal ekrandan tüm kullanıcı, rol, yetki, şirketleri yöneteyim"). The
// operator CLI 'identity adopt-configured' turns an operator configuration membership (Authentication:Oidc:Memberships) of
// the built-in issuer into a database-managed membership with an immutable grant revision, exactly as the administration
// screen provisions one. This is the pure mapping; the CLI reads the configuration and writes through audited SaveChanges.
//
// The grant is the configured one, never more: the effective permissions equal the configured permissions, the scope flags
// and vessels are copied, and the role bundle is chosen among bundles that are a SUBSET of the configured permissions (so the
// bundle adds nothing). A bundle is required because a database grant derives its trusted role context (write attribution)
// from its bundles.
public sealed record ConfiguredMembershipEntry(string? Issuer, string? Subject, Guid ActorId, Guid TenantId, string[]? Permissions, bool TenantWideRead,
    bool TenantWideManage, VesselAccess[]? Vessels, Guid? ActiveCompanyId, string? ActorKind, bool HasAppointments);

public sealed record AdoptionPlan(string? Skip, string[] Bundles, string[] IndividualPermissions, string[] EffectivePermissions, bool TenantWideRead,
    bool TenantWideManage, Guid? ActiveCompanyId, VesselAccess[] Vessels, bool Administrator)
{
    public bool Adoptable => Skip == null;
}

public static class ConfiguredMembershipAdoption
{
    // Closed skip reasons. An entry that is skipped stays governed by the operator configuration (visible in the list with
    // the "Operatör yapılandırması" badge after the CLI imports its lifecycle record).
    public const string OtherTenant = "other_tenant", NotLocal = "not_local_issuer", SubjectMismatch = "subject_not_account_id",
        NotHuman = "not_human", Appointments = "appointments_in_configuration", InvalidPermissions = "invalid_permissions",
        DirectoryReadRequired = "directory_read_required", ScopeRequired = "scope_required", NoRoleBundle = "no_role_bundle",
        InvalidGrant = "invalid_grant";
    public static readonly string[] SkipReasons =
        [OtherTenant, NotLocal, SubjectMismatch, NotHuman, Appointments, InvalidPermissions, DirectoryReadRequired, ScopeRequired, NoRoleBundle, InvalidGrant];

    private static bool PermissionShape(string? p) => p is { Length: > 0 and <= 64 } &&
        p.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '_') && p[0] is >= 'a' and <= 'z' && p.Contains('.');

    public static AdoptionPlan Plan(ConfiguredMembershipEntry entry, Guid tenant)
    {
        static AdoptionPlan Refuse(string reason) => new(reason, [], [], [], false, false, null, [], false);
        if (entry.TenantId != tenant || tenant == Guid.Empty) return Refuse(OtherTenant);
        if (!string.Equals(entry.Issuer, LocalIdentityPolicy.LocalIssuer, StringComparison.Ordinal)) return Refuse(NotLocal);
        if (entry.ActorId == Guid.Empty || !string.Equals(entry.Subject, entry.ActorId.ToString("D"), StringComparison.Ordinal)) return Refuse(SubjectMismatch);
        // The database holds human accounts only (52.02 paragraph:136); a service identity stays an operator entry.
        if (!string.Equals(entry.ActorKind, "Human", StringComparison.Ordinal)) return Refuse(NotHuman);
        // Appointments (decision authorities) exist only in the operator configuration; adopting would silently drop them.
        if (entry.HasAppointments) return Refuse(Appointments);
        var permissions = entry.Permissions ?? [];
        if (permissions.Length == 0 || permissions.Any(p => !PermissionShape(p))) return Refuse(InvalidPermissions);
        var configured = permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (!configured.Contains("directory.read")) return Refuse(DirectoryReadRequired);
        var vessels = (entry.Vessels ?? []).Where(v => v != null && v.VesselId != Guid.Empty).GroupBy(v => v.VesselId)
            .Select(g => new VesselAccess(g.Key, g.All(v => v.CanEdit))).OrderBy(v => v.VesselId).ToArray();
        if (!entry.TenantWideRead && !entry.TenantWideManage && vessels.Length == 0) return Refuse(ScopeRequired);
        if (ChooseBundle(configured, entry.TenantWideManage) is not { } bundle) return Refuse(NoRoleBundle);
        var individual = configured.Except(bundle.Permissions, StringComparer.Ordinal).ToArray();
        // The same validation the administration screen applies, with the configured grant as the grantor's authority: the
        // adopted grant can never exceed what the operator configuration already granted.
        var outcome = MembershipGrantPolicy.Validate(new GrantRequest([bundle.Code], individual, entry.TenantWideRead, entry.TenantWideManage, vessels),
            new Grantor(entry.ActorId, configured, entry.TenantWideRead, entry.TenantWideManage), configured.ToHashSet(StringComparer.Ordinal));
        if (!outcome.Valid || !outcome.EffectivePermissions.SequenceEqual(configured, StringComparer.Ordinal)) return Refuse(InvalidGrant);
        var company = entry.ActiveCompanyId is { } c && c != Guid.Empty ? c : (Guid?)null;
        return new(null, outcome.Bundles, outcome.IndividualPermissions, outcome.EffectivePermissions, entry.TenantWideRead, entry.TenantWideManage,
            company, outcome.Vessels, outcome.Administrator);
    }

    // An identity administrator (tenant-wide manage + membership.manage) keeps the tenant-admin bundle when it fits; otherwise
    // the largest bundle contained in the configured permissions (ties by code), so the role shown is the closest fit.
    public static RoleBundle? ChooseBundle(IReadOnlyCollection<string> configured, bool tenantWideManage)
    {
        var set = configured as IReadOnlySet<string> ?? configured.ToHashSet(StringComparer.Ordinal);
        var fitting = MembershipRoleBundles.All.Where(b => b.Permissions.All(set.Contains)).ToArray();
        if (tenantWideManage && set.Contains("membership.manage") && fitting.FirstOrDefault(b => b.Code == "tenant-admin") is { } admin) return admin;
        return fitting.OrderByDescending(b => b.Permissions.Length).ThenBy(b => b.Code, StringComparer.Ordinal).FirstOrDefault();
    }
}
