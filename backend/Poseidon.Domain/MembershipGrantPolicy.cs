using System.Security.Cryptography;
using System.Text;

namespace Poseidon.Domain;

// USER-ADMIN-01. Fixed role bundles derived from 13.03 v46.3 "Rol Bazlı Kullanıcı El Kitabı" role sections
// (Master §2 paragraph:25-48, Tug Master §3 paragraph:50-56, DPA/HSEQ §4 paragraph:57-78, Chief Engineer §5
// paragraph:79-85, Crew/OOW §6 paragraph:86-91, Shore Ops/Tug Coordinator §7 paragraph:92-96, Regulatory/Assurance
// §8 paragraph:97-101, System/Tenant Admin §9 paragraph:102-106; least-privilege principle paragraph:11-12).
// A bundle is a fixed, code-versioned list of existing server permissions; it is a technical starting set, not an
// approved production role catalog. Decision-authority permissions (decide/verify/approve/attest/sign/verdict,
// human sign-offs, security suspension, purge approval) are never part of a bundle: they are assigned individually
// by an administrator who holds them, and appointment-gated actions additionally need the operator-provisioned
// appointment (TugOperations/Departure/... authorities), which this package never creates.
public sealed record RoleBundle(string Code, Guid RoleId, string Locator, string[] Permissions)
{
    // SYSADMIN-01: true for the system administrator profile, whose permissions are the product permission catalog itself.
    // The Domain cannot see that catalog (ActorResolver.KnownPermissions, API layer), so Permissions is empty here and
    // every caller expands the bundle with the catalog it validates against (Expand).
    public bool CatalogResolved { get; init; }

    /// <summary>The permissions this bundle grants against the given product catalog.</summary>
    public string[] Expand(IEnumerable<string> catalog) => CatalogResolved ? MembershipRoleBundles.SystemAdministratorPermissions(catalog) : Permissions;
}

public static class MembershipRoleBundles
{
    private static Guid RoleId(string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("POSEIDON-ROLE-BUNDLE-v1:" + code)).AsSpan(0, 16));

    private static RoleBundle Bundle(string code, string locator, params string[] permissions) => new(code, RoleId(code), locator, permissions);

    public static readonly IReadOnlyList<RoleBundle> All =
    [
        Bundle("master", "13.03 §2 paragraph:25-48",
            "directory.read", "workspace.search", "notification.read", "notification.acknowledge", "document.acknowledge",
            "daily.noon.read", "daily.noon.write", "daily.noon.review", "daily.deck.read", "daily.deck.write", "daily.deck.review",
            "departure.readiness.read", "crew.read", "crew.eligibility.read", "crew.safe_manning.read", "crew.competence.read",
            "equipment.read", "maintenance.read", "workorder.read", "defect.read", "certificate.read",
            "hse.risk.read", "hse.risk.write", "hse.risk.acknowledge", "hse.safety_event.read", "hse.safety_event.report",
            "hse.emergency.read", "hse.emergency.write", "hse.sms_review.read", "hse.sms_review.write", "departure.context.write", "operations.port.read", "operations.port.write",
            "hse.ptw.read", "hse.ptw.write", "hse.ptw.gas.record", "improvement.idea.submit",
            // UAT4: preparing a SIMOPS review of overlapping permits (50.01 Rev3 paragraphs 831-833, 837-838); the review decision is never bundled.
            "hse.simops.create", "hse.simops.update", "hse.simops.submit", "hse.simops.revise", "hse.simops.withdraw",
            // PS-VDR-AN-01 G17: the master opens and reports preservation on his own vessel; reporting gives no audio access and no verification.
            "vdr.profile.read", "vdr.task.open", "vdr.task.report", "vdr.timeline.read"),
        Bundle("tug-master", "13.03 §3 paragraph:50-56",
            "directory.read", "workspace.search", "mode.tug", "tug.read", "tug.write", "tug.plan.write",
            "notification.read", "notification.acknowledge", "document.acknowledge",
            "crew.read", "crew.eligibility.read", "crew.safe_manning.read", "crew.competence.read",
            "equipment.read", "defect.read", "hse.risk.read", "hse.risk.write", "hse.risk.acknowledge",
            "hse.safety_event.read", "hse.safety_event.report", "hse.emergency.read", "hse.emergency.write", "hse.sms_review.read", "hse.sms_review.write", "hse.ptw.read", "hse.ptw.write", "hse.ptw.gas.record", "improvement.idea.submit",
            "vdr.profile.read", "vdr.task.open", "vdr.task.report", "vdr.timeline.read"),
        Bundle("dpa-hseq", "13.03 §4 paragraph:57-78",
            "directory.read", "workspace.search", "notification.read",
            "hse.risk.read", "hse.risk_template.read", "hse.risk_template.write", "hse.risk_template.suggest", "hse.high_risk_work.read", "hse.ptw.read",
            "hse.simops.create", "hse.simops.update", "hse.simops.submit", "hse.simops.revise", "hse.simops.withdraw",
            "hse.safety_event.read", "hse.safety_event.triage", "hse.safety_event.investigate", "hse.safety_event.review", "hse.safety_action.write",
            "assurance.inspection.read", "assurance.evidence.write", "assurance.finding.link", "control.read", "evidence.read",
            "hse.emergency.read", "hse.emergency.support", "hse.emergency.dpa.acknowledge", "hse.sms_review.read", "hse.sms_review.dpa.respond", "departure.readiness.read", "improvement.idea.submit", "improvement.benefit.write",
            // PS-VDR-AN-01 G17: DPA figures and exception review, and the investigator's import, timeline and finding draft. Verification is assigned individually.
            "vdr.profile.read", "vdr.dashboard.read", "vdr.exception.review", "vdr.package.import", "vdr.timeline.read", "vdr.finding.draft"),
        Bundle("chief-engineer", "13.03 §5 paragraph:79-85",
            "directory.read", "workspace.search", "notification.read",
            "equipment.read", "equipment.write", "equipment.history.read", "maintenance.read", "maintenance.write", "maintenance.history.read",
            "maintenance.measurement.write", "maintenance.postponement.request", "maintenance.observation.write",
            "workorder.read", "workorder.write", "workorder.execute", "defect.read", "defect.write",
            "service.report.read", "service.report.write", "spare.read", "spare.write", "requisition.propose",
            "drydock.read", "drydock.write", "daily.engine.read", "daily.engine.write", "daily.engine.review", "certificate.read", "hse.ptw.read", "hse.ptw.write",
            // PS-VDR-AN-01 G17: the technical owner proposes the device profile and annual test plan.
            "vdr.profile.read", "vdr.profile.edit"),
        Bundle("crew-oow", "13.03 §6 paragraph:86-91",
            "directory.read", "notification.read", "notification.acknowledge", "document.acknowledge",
            "daily.deck.read", "daily.deck.write", "daily.engine.read", "daily.engine.write",
            "workorder.read", "workorder.execute", "maintenance.observation.write", "hse.risk.acknowledge", "hse.safety_event.report", "hse.ptw.read", "hse.ptw.gas.record", "improvement.idea.submit"),
        Bundle("shore-ops", "13.03 §7 paragraph:92-96",
            "directory.read", "workspace.search", "notification.read", "mode.tug", "mode.cross", "tug.read", "tug.write",
            "operations.downtime.read", "operations.downtime.write", "defect.read"),
        Bundle("regulatory-assurance", "13.03 §8 paragraph:97-101",
            "directory.read", "workspace.search", "regulatory.draft.read", "regulatory.draft.write", "regulatory.review.read",
            "applicability.read", "applicability.evaluate", "rules.write", "control.read", "control.write",
            "evidence.read", "evidence.write", "assurance.inspection.read", "certificate.read",
            // PS-VDR-AN-01 §02: the regulatory owner assesses carriage applicability separately from the device record.
            "vdr.profile.read", "vdr.applicability.assess"),
        Bundle("tenant-admin", "13.03 §9 paragraph:102-106",
            "directory.read", "directory.write", "workspace.search", "membership.read", "membership.manage",
            "audit.read", "config.read", "config.draft", "system.health.read", "notification.read",
            // UAT5-ACCESS: preparing tenant role drafts; publication (role.publish) is a decision right and never bundled.
            "role.draft",
            // IDENTITY-LOCAL-01: identity administration. Policy approval and impersonation are assigned individually.
            "identity.account.read", "identity.account.manage", "identity.session.manage", "identity.policy.read", "identity.policy.manage",
            "identity.provider.manage", "identity.group.read", "identity.group.manage", "identity.title.manage"),
        Bundle("read-only", "13.03 paragraph:11-12 (least privilege)",
            "directory.read", "workspace.search", "notification.read", "certificate.read", "equipment.read", "maintenance.read",
            "workorder.read", "defect.read", "daily.noon.read", "daily.deck.read", "daily.engine.read"),
        // SYSADMIN-01 (product owner request 13.12.2026: "Admin her şeyi yapabilen kullanıcı lazım; sattığımız yerde de sistem
        // yöneticisi isteyecek"). A built-in profile holding every permission of the product catalog, including identity,
        // membership and role administration and the decision rights. It is deliberately the one exception to "decision
        // authority is never bundled"; 13.03 §9 tenant-admin stays the least-privilege option. What it does NOT change:
        // - the grant ceiling: only a grantor who already holds everything it expands to can grant it, so the first one comes
        //   from the operator configuration (Authentication:Oidc:Memberships:N:SystemAdministrator, human ActorKind only);
        // - action-level separation of duties (four-eyes publication, author != approver, self-elevation, data-owner and
        //   appointment rules): the holder still needs the operator appointments and still cannot approve its own work,
        //   except the administrative configuration commands a tenant opts into (SystemAdministratorSelfApproval);
        // - excluded (SystemAdministratorExcluded): installation/platform administration of other tenants, UAT/pilot release
        //   gates and regulatory expert verdicts/qualifications, which belong to named people, not to an administrator.
        new RoleBundle(SystemAdministratorCode, RoleId(SystemAdministratorCode), "PO request 13.12.2026 (system administrator)", []) { CatalogResolved = true },
    ];

    public const string SystemAdministratorCode = "system-admin";

    // Never part of the system administrator profile (assigned individually by whoever holds them, if ever).
    public static bool SystemAdministratorExcluded(string permission) =>
        permission.StartsWith("platform.", StringComparison.Ordinal) || permission.StartsWith("uat.", StringComparison.Ordinal) ||
        permission.StartsWith("pilot.", StringComparison.Ordinal) ||
        permission is "regulatory.review.verdict" or "regulatory.qualify" or "regulatory.facts.attest";

    /// <summary>Every catalog permission except SystemAdministratorExcluded, distinct and ordered.</summary>
    public static string[] SystemAdministratorPermissions(IEnumerable<string> catalog) =>
        [.. catalog.Where(p => !string.IsNullOrEmpty(p) && !SystemAdministratorExcluded(p)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    public static bool IsSystemAdministrator(IEnumerable<string>? bundles) => bundles?.Contains(SystemAdministratorCode, StringComparer.Ordinal) == true;

    public static readonly string[] Codes = [.. All.Select(b => b.Code)];

    public static RoleBundle? Find(string? code) => All.FirstOrDefault(b => string.Equals(b.Code, code, StringComparison.Ordinal));

    // Permissions that record a human decision, verification, approval, attestation or a security/purge authority.
    public static bool IsDecisionAuthority(string permission) =>
        permission.StartsWith("human.", StringComparison.Ordinal) && permission != "human.review.read" && permission != "human.trace.read" ||
        permission.EndsWith(".decide", StringComparison.Ordinal) || permission.EndsWith(".verify", StringComparison.Ordinal) ||
        permission.EndsWith(".approve", StringComparison.Ordinal) || permission.EndsWith(".attest", StringComparison.Ordinal) ||
        permission.EndsWith(".sign", StringComparison.Ordinal) || permission.EndsWith(".verdict", StringComparison.Ordinal) ||
        permission.EndsWith(".effectiveness", StringComparison.Ordinal) || permission.EndsWith(".finalize", StringComparison.Ordinal) ||
        permission is "membership.security.suspend" or "certificate.verify.record" or "regulatory.qualify" or "regulatory.facts.attest" or
            "crew.catalog.govern" or "crew.appraisal.review" or "uat.attest" or "import.reconciliation.sign" or "record.purge.approve" or "workorder.close" or
            "defect.close" or "hse.ptw.close" or "workorder.release" or "certificate.renewal.complete" or "document.publish" or "workflow.publish" or "integration.run.activate" or "integration.run.review" or "reward.program.publish" or "incident.learning.publish" or "hse.risk_template.publish" or "competence.catalog.publish" or "operations.watch.accept" or "operations.voyage.close" or "cargo.observation.review" or "cyber.ot.authorize" or "crew.rotation.review" or "crew.rotation.apply" or
            "hse.risk_method.publish" or "hse.moc.review" or "hse.simops.review.return" or "hse.simops.review.reject" or "applicability.override.approve" or "applicability.override.revoke" or "rules.review" or "config.approve" or "role.publish";

    // Module grouping for display: the segment before the first '.'.
    public static string Module(string permission) => permission.Split('.', 2)[0];
}

public sealed record VesselAccess(Guid VesselId, bool CanEdit);

public sealed record GrantRequest(string[]? Bundles, string[]? Permissions, bool TenantWideRead, bool TenantWideManage, VesselAccess[]? Vessels);

// The administrator's own CURRENT authority. A grant can never exceed it (least privilege, 13.03 paragraph:11-12/103).
public sealed record Grantor(Guid ActorId, IReadOnlyCollection<string> Permissions, bool TenantWideRead, bool TenantWideManage);

public sealed record GrantOutcome(Dictionary<string, string[]> Errors, string[] Bundles, string[] IndividualPermissions, string[] EffectivePermissions,
    VesselAccess[] Vessels, bool Administrator)
{
    public bool Valid => Errors.Count == 0;
}

public static class MembershipGrantPolicy
{
    public const int MaximumBundles = 10;
    // IDENTITY-ADOPT: a technical bound above the trusted allow-list size, so an adopted administrator grant (every ordinary
    // permission, most of them individual) stays editable on the screen. Least privilege is enforced by the grantor rule.
    public const int MaximumPermissions = 512;
    public const int MaximumVessels = 64;
    public const string SelfModification = "self_modification";
    public const string ExceedsGrantorAuthority = "exceeds_grantor_authority";
    public const string ConfigurationManaged = "configuration_managed";

    // Same predicate as the persisted/config administrator count (P5202-D04): tenant-wide manage, membership.manage,
    // directory.read and a trusted role context (here: at least one bundle).
    public static bool IsAdministrator(IReadOnlyCollection<string> effective, bool tenantWideManage, int bundleCount) =>
        tenantWideManage && bundleCount > 0 && effective.Contains("membership.manage") && effective.Contains("directory.read");

    // Editing one's own membership (escalation or lockout) is never allowed; another administrator must do it.
    public static bool IsSelf(Guid grantor, Guid targetAccount) => grantor == targetAccount;

    public static GrantOutcome Validate(GrantRequest request, Grantor grantor, IReadOnlySet<string> knownPermissions)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var bundles = request.Bundles ?? [];
        if (bundles.Length == 0) errors["bundles"] = ["required"];
        else if (bundles.Length > MaximumBundles || bundles.Any(b => b is not { Length: > 0 and <= 40 })) errors["bundles"] = ["invalid"];
        else if (bundles.Distinct(StringComparer.Ordinal).Count() != bundles.Length) errors["bundles"] = ["duplicate"];
        else if (bundles.Any(b => MembershipRoleBundles.Find(b) == null)) errors["bundles"] = ["unknown_bundle"];
        var individual = request.Permissions ?? [];
        if (individual.Length > MaximumPermissions || individual.Any(p => p is not { Length: > 0 and <= 64 })) errors["permissions"] = ["invalid"];
        else if (individual.Distinct(StringComparer.Ordinal).Count() != individual.Length) errors["permissions"] = ["duplicate"];
        else if (individual.Any(p => !knownPermissions.Contains(p))) errors["permissions"] = ["unknown_permission"];
        var vessels = request.Vessels ?? [];
        if (vessels.Length > MaximumVessels || vessels.Any(v => v is null || v.VesselId == Guid.Empty)) errors["vesselGrants"] = ["invalid"];
        else if (vessels.Select(v => v.VesselId).Distinct().Count() != vessels.Length) errors["vesselGrants"] = ["duplicate"];
        if (!request.TenantWideRead && !request.TenantWideManage && vessels.Length == 0 && !errors.ContainsKey("vesselGrants")) errors["scope"] = ["required"];
        var canonicalBundles = errors.ContainsKey("bundles") ? [] : bundles.Order(StringComparer.Ordinal).ToArray();
        var canonicalIndividual = errors.ContainsKey("permissions") ? [] : individual.Order(StringComparer.Ordinal).ToArray();
        var effective = canonicalBundles.SelectMany(b => MembershipRoleBundles.Find(b)!.Expand(knownPermissions)).Concat(canonicalIndividual)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        // Least privilege: never grant what the administrator does not hold, including tenant-wide scope. The offending bundles
        // are named (bundles.<code>) so the form can say which one is out of reach.
        var exceeding = errors.ContainsKey("bundles") ? [] : canonicalBundles
            .Where(b => MembershipRoleBundles.Find(b)!.Expand(knownPermissions).Any(p => !grantor.Permissions.Contains(p))).ToArray();
        if (exceeding.Length > 0)
        {
            errors["bundles"] = [ExceedsGrantorAuthority];
            foreach (var b in exceeding) errors["bundles." + b] = [ExceedsGrantorAuthority];
        }
        if (!errors.ContainsKey("permissions") && canonicalIndividual.Any(p => !grantor.Permissions.Contains(p)))
            errors["permissions"] = [ExceedsGrantorAuthority];
        if (request.TenantWideManage && !grantor.TenantWideManage) errors["tenantWideManage"] = [ExceedsGrantorAuthority];
        if (request.TenantWideRead && !(grantor.TenantWideRead || grantor.TenantWideManage)) errors["tenantWideRead"] = [ExceedsGrantorAuthority];
        if (!effective.Contains("directory.read") && errors.Count == 0) errors["permissions"] = ["directory_read_required"];
        var canonicalVessels = errors.ContainsKey("vesselGrants") ? [] : vessels.OrderBy(v => v.VesselId).ToArray();
        return new(errors, canonicalBundles, canonicalIndividual, effective, canonicalVessels,
            IsAdministrator(effective, request.TenantWideManage, canonicalBundles.Length));
    }

    // SEC-HARDENING-20261225 (old AUTH-M02): an existing grant (effective permissions and scope) re-issued or delegated by an
    // administrator must lie within that administrator's current authority, exactly like a new or edited grant.
    public static bool WithinGrantor(IEnumerable<string> effective, bool tenantWideRead, bool tenantWideManage, Grantor grantor) =>
        effective.All(p => grantor.Permissions.Contains(p)) && (!tenantWideManage || grantor.TenantWideManage) &&
        (!tenantWideRead || grantor.TenantWideRead || grantor.TenantWideManage);

    public static string Canonical(IEnumerable<string> values) => string.Join(',', values.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    public static string[] Split(string? csv) => string.IsNullOrEmpty(csv) ? [] : csv.Split(',');
}
