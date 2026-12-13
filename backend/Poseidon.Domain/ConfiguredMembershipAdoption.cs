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
//
// Follow-up (13.12.2026): approval-profile entries are adopted too. Their appointments (decision authorities) are not part of
// a grant; the operator keeps them as an appointments overlay (Authentication:Oidc:AppointmentOverlays) that carries duty data
// only and never governs the identity, so an entry with appointments is no longer a reason to stay in the configuration.
// An entry with the SystemAdministrator bootstrap switch receives the system-admin bundle instead of the switch: the configured
// actor already holds that bundle's whole expansion, so the adopted grant is equivalent, not wider.
public sealed record ConfiguredMembershipEntry(string? Issuer, string? Subject, Guid ActorId, Guid TenantId, string[]? Permissions, bool TenantWideRead,
    bool TenantWideManage, VesselAccess[]? Vessels, Guid? ActiveCompanyId, string? ActorKind, bool SystemAdministrator = false);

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
        NotHuman = "not_human", InvalidPermissions = "invalid_permissions",
        DirectoryReadRequired = "directory_read_required", ScopeRequired = "scope_required", NoRoleBundle = "no_role_bundle",
        InvalidGrant = "invalid_grant";
    public static readonly string[] SkipReasons =
        [OtherTenant, NotLocal, SubjectMismatch, NotHuman, InvalidPermissions, DirectoryReadRequired, ScopeRequired, NoRoleBundle, InvalidGrant];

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
        var permissions = entry.Permissions ?? [];
        if (permissions.Length == 0 || permissions.Any(p => !PermissionShape(p))) return Refuse(InvalidPermissions);
        var configured = permissions.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (!configured.Contains("directory.read")) return Refuse(DirectoryReadRequired);
        var vessels = (entry.Vessels ?? []).Where(v => v != null && v.VesselId != Guid.Empty).GroupBy(v => v.VesselId)
            .Select(g => new VesselAccess(g.Key, g.All(v => v.CanEdit))).OrderBy(v => v.VesselId).ToArray();
        if (!entry.TenantWideRead && !entry.TenantWideManage && vessels.Length == 0) return Refuse(ScopeRequired);
        // SYSADMIN-01 bootstrap switch (Human only, checked above): the system-admin bundle. Its expansion against the configured set is
        // the configured set minus SystemAdministratorExcluded, so the excluded ones the operator listed stay individual permissions.
        // At runtime both the switch and the bundle add the same current catalog expansion (ActorResolver.ConfiguredPermissions /
        // GrantPermissions), so the adopted actor holds exactly what the configured one held.
        if ((entry.SystemAdministrator ? MembershipRoleBundles.Find(MembershipRoleBundles.SystemAdministratorCode)
                : ChooseBundle(configured, entry.TenantWideManage)) is not { } bundle) return Refuse(NoRoleBundle);
        var individual = configured.Except(bundle.Expand(configured), StringComparer.Ordinal).ToArray();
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
    // the largest bundle contained in the configured permissions (ties by code), so the role shown is the closest fit. A
    // catalog-resolved bundle (system-admin) is never chosen here: its fixed list is empty, so "contained" would be vacuous and
    // would widen the grant to the whole catalog. It is assigned only for the SystemAdministrator switch (Plan).
    public static RoleBundle? ChooseBundle(IReadOnlyCollection<string> configured, bool tenantWideManage)
    {
        var set = configured as IReadOnlySet<string> ?? configured.ToHashSet(StringComparer.Ordinal);
        var fitting = MembershipRoleBundles.All.Where(b => !b.CatalogResolved && b.Permissions.Length > 0 && b.Permissions.All(set.Contains)).ToArray();
        if (tenantWideManage && set.Contains("membership.manage") && fitting.FirstOrDefault(b => b.Code == "tenant-admin") is { } admin) return admin;
        return fitting.OrderByDescending(b => b.Permissions.Length).ThenBy(b => b.Code, StringComparer.Ordinal).FirstOrDefault();
    }
}
