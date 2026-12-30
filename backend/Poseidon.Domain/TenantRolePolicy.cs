using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// UAT5-ACCESS (PO design 021 "Kullanıcılar ve erişim / Roller ve yetkiler"). A tenant role is a governed, versioned set of
// module access levels. 54.02 Rev4 is the source:
// - paragraph 43-66: RoleDefinition code ^[A-Z][A-Z0-9_]{2,63}$, name is not an authority source, RoleRevision is versioned, its content is
//   hashed, maker and approver are different real people;
// - paragraph 70: the permission catalog is product-controlled; a tenant role author never invents a permission;
// - paragraph 156-157 and 167-169: a grant never exceeds what the grantor (and the checker) can use; a beneficiary can neither make nor check its
//   own increase; publishing a role revision does not move existing bindings;
// - paragraph 187-210: DRAFT -> PUBLISHED, PUBLISHED -> new DRAFT (revise) with a source revision; history is never rewritten;
// - paragraph 220: rollback is a NEW revision targeting the earlier access set, never an in-place change;
// - paragraph 266-271 / 744-747 / 752-753: editor, before/after difference, own increase blocked; 759: the UI matrix is never enforcement.
// 52.02 Rev3 paragraph 86-88 / 128 / 148-151: "Kullanıcı kendi yetkisini genişletemez; başka yetkili onayı ve sürüm kontrolü gerekir".
//
// A module level maps to the existing fine-grained server permissions of that module only (Classify). Levels are cumulative:
// View < Create < Approve < Manage. Every permission that records a human decision, verification, approval, closure, sign-off or review
// (IsApproval) needs at least Approve; it is never reached by View or Create. A role marked Automated (AI / automation / integration) is capped
// at Create, so it can never carry a decision right. Identity administration (membership.*, role.*), session modes, the audit trail, purge
// approval, reconciliation sign-off, UAT/pilot release gates and expert verdicts are outside every module: no tenant role can grant them.
public enum AccessLevel { None = 0, View = 1, Create = 2, Approve = 3, Manage = 4 }

public sealed record RoleGrantDiff(string[] Added, string[] Removed, (string Module, AccessLevel Before, AccessLevel After)[] Modules);

public static partial class TenantRolePolicy
{
    public const string Draft = "Draft", Published = "Published", Superseded = "Superseded", Discarded = "Discarded";
    public static readonly string[] States = [Draft, Published, Superseded, Discarded];
    public const string AssignmentActive = "Active", AssignmentRemoved = "Removed";
    public static readonly string[] AssignmentStates = [AssignmentActive, AssignmentRemoved];
    public const int MaximumRolesPerTenant = 100;

    // Failure codes (closed; SecurityEventCodes).
    public const string PublisherIsAuthor = "publisher_is_author", SelfElevation = "self_elevation", PublisherNotHuman = "publisher_not_human",
        ExceedsAuthority = "exceeds_grantor_authority", AutomatedLevel = "automated_role_level", DraftExists = "role_draft_exists",
        NoDraft = "role_draft_missing", GrantsEmpty = "role_grants_empty", RoleNotPublished = "role_not_published", HashChanged = "role_content_changed",
        CodeTaken = "role_code_taken", RoleLimit = "role_limit_reached", AlreadyAssigned = "role_already_assigned", NotAssigned = "role_not_assigned";

    // Design 021 module rows, in display order.
    public static readonly string[] Modules = ["today", "fleet", "operations", "safety-permit", "safety-risk", "technical", "personnel", "compliance",
        "dashboards", "reports", "settings"];
    public static readonly string[] LevelNames = [nameof(AccessLevel.None), nameof(AccessLevel.View), nameof(AccessLevel.Create), nameof(AccessLevel.Approve), nameof(AccessLevel.Manage)];

    // Module ownership of the permission catalog: the longest matching prefix wins ("hse.ptw." before "hse.", "hr.dashboard." before "hr.").
    private static readonly (string Prefix, string Module)[] Rules =
    [
        ("notification.", "today"), ("workspace.", "today"), ("ai.", "today"), ("improvement.", "today"), ("reward.", "today"), ("document.acknowledge", "today"),
        ("directory.", "fleet"), ("tug.", "fleet"), ("file.", "fleet"),
        ("operations.", "operations"), ("daily.", "operations"), ("departure.", "operations"), ("cargo.", "operations"), ("emergency.", "operations"),
        ("env.", "operations"), ("voice.", "operations"), ("remoteops.", "operations"),
        ("hse.ptw.", "safety-permit"), ("hse.simops.", "safety-permit"), ("hse.high_risk_work.", "safety-permit"),
        ("hse.", "safety-risk"), ("incident.", "safety-risk"), ("vdr.", "safety-risk"),
        ("equipment.", "technical"), ("maintenance.", "technical"), ("workorder.", "technical"), ("defect.", "technical"), ("service.", "technical"),
        ("spare.", "technical"), ("requisition.", "technical"), ("purchase.", "technical"), ("supplier.", "technical"), ("stock.", "technical"), ("finance.", "technical"), ("drydock.", "technical"), ("cyber.", "technical"),
        ("crew.", "personnel"), ("hr.", "personnel"), ("payroll.", "personnel"), ("training.", "personnel"), ("competence.", "personnel"),
        ("certificate.", "compliance"), ("control.", "compliance"), ("evidence.", "compliance"), ("applicability.", "compliance"), ("assurance.", "compliance"),
        ("regulatory.", "compliance"), ("rules.", "compliance"), ("governance.", "compliance"), ("recommendation.", "compliance"), ("document.", "compliance"),
        ("record.", "compliance"), ("human.", "compliance"),
        ("value.", "dashboards"), ("hr.dashboard.", "dashboards"),
        ("reporting.", "reports"),
        ("config.", "settings"), ("sync.", "settings"), ("workflow.", "settings"), ("integration.", "settings"), ("system.", "settings"), ("import.", "settings"),
    ];

    // Never grantable by a tenant role (identity administration, session mode, audit trail, release gates, expert verdicts, irreversible purge).
    private static readonly string[] ExcludedPrefixes = ["membership.", "role.", "identity.", "platform.", "mode.", "audit.", "uat.", "pilot."];
    private static readonly HashSet<string> ExcludedExact = new(["regulatory.review.verdict", "regulatory.qualify", "regulatory.facts.attest",
        "import.reconciliation.sign", "record.purge.approve",
        // RAD-008-S1 QA M1: integration ingestion belongs to a connected system's own membership, never to a person's role.
        "remoteops.ingest"], StringComparer.Ordinal);

    // Last segments that record a human decision, review, verification or closure (same vocabulary as the UAT AUTHORITY rule, infra/uat/manage.py).
    private static readonly HashSet<string> ApprovalSuffixes = new(["verify", "approve", "decide", "attest", "sign", "verdict", "assess", "effectiveness",
        "finalize", "qualify", "activate", "close", "release", "complete", "publish", "triage", "investigate", "review", "authorize", "apply", "accept",
        "reject", "return", "revoke"], StringComparer.Ordinal);
    // Reads of protected personal or restricted content are administration of the module, not ordinary viewing.
    private static readonly HashSet<string> SensitiveReads = new(["document.restricted.download", "hse.safety_event.identity.read", "crew.profile.medical.read",
        "crew.identity.read", "hr.legal_entity.identifier.read", "hr.contract.document.read"], StringComparer.Ordinal);
    private static readonly HashSet<string> ManageSuffixes = new(["manage", "govern", "eligible", "owner", "edit", "evaluate", "convert", "hold", "resolve",
        "draft", "assign", "configure"], StringComparer.Ordinal);
    private static readonly HashSet<string> ManageSegments = new(["template", "method", "type", "catalog", "rule", "mapping", "connector", "retention",
        "legal_entity", "organization", "position", "program", "balance"], StringComparer.Ordinal);

    /// <summary>True when the permission records a human decision, review, verification, closure or sign-off.</summary>
    public static bool IsApproval(string permission) =>
        MembershipRoleBundles.IsDecisionAuthority(permission) || ApprovalSuffixes.Contains(permission[(permission.LastIndexOf('.') + 1)..]) ||
        permission.EndsWith(".verify.record", StringComparison.Ordinal);

    /// <summary>Module and minimum level of one catalog permission, or null when no tenant role may grant it.</summary>
    public static (string Module, AccessLevel Level)? Classify(string permission)
    {
        if (string.IsNullOrEmpty(permission) || ExcludedExact.Contains(permission) || ExcludedPrefixes.Any(p => permission.StartsWith(p, StringComparison.Ordinal)))
            return null;
        var rule = Rules.Where(r => r.Prefix.EndsWith('.') ? permission.StartsWith(r.Prefix, StringComparison.Ordinal) : permission == r.Prefix)
            .OrderByDescending(r => r.Prefix.Length).Select(r => r.Module).FirstOrDefault();
        if (rule == null) return null;
        var segments = permission.Split('.');
        var last = segments[^1];
        AccessLevel level;
        if (IsApproval(permission)) level = AccessLevel.Approve;
        else if (SensitiveReads.Contains(permission)) level = AccessLevel.Manage;
        else if (last == "read" || permission == "workspace.search") level = AccessLevel.View;
        else if (ManageSuffixes.Contains(last) || segments.Skip(1).Any(s => ManageSegments.Contains(s) || s.EndsWith("_template", StringComparison.Ordinal) ||
                     s.EndsWith("_method", StringComparison.Ordinal))) level = AccessLevel.Manage;
        else level = AccessLevel.Create;
        return (rule, level);
    }

    /// <summary>The exact permissions a module level grants: the catalog permissions of that module whose level is at most the chosen one.</summary>
    public static string[] Permissions(IReadOnlyDictionary<string, AccessLevel> grants, IEnumerable<string> catalog, bool automated)
    {
        var result = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var permission in catalog)
        {
            if (Classify(permission) is not { } c || !grants.TryGetValue(c.Module, out var level)) continue;
            if (automated && (level > AccessLevel.Create || IsApproval(permission))) continue; // Defense in depth: never a decision right.
            if (c.Level <= level) result.Add(permission);
        }
        return [.. result];
    }

    /// <summary>Highest level of each module that a fixed permission list reaches (read-only projection of a system role bundle).</summary>
    public static Dictionary<string, AccessLevel> Reached(IEnumerable<string> permissions)
    {
        var result = Modules.ToDictionary(m => m, _ => AccessLevel.None, StringComparer.Ordinal);
        foreach (var p in permissions)
            if (Classify(p) is { } c && c.Level > result[c.Module]) result[c.Module] = c.Level;
        return result;
    }

    // Canonical text form: "module=Level" pairs in module order, None omitted. Stored in the revision and hashed.
    public static string Canonical(IReadOnlyDictionary<string, AccessLevel> grants) =>
        string.Join(',', Modules.Where(m => grants.TryGetValue(m, out var l) && l != AccessLevel.None).Select(m => m + "=" + grants[m]));

    public static Dictionary<string, AccessLevel> Parse(string? canonical)
    {
        var result = Modules.ToDictionary(m => m, _ => AccessLevel.None, StringComparer.Ordinal);
        foreach (var pair in (canonical ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=');
            if (parts.Length == 2 && result.ContainsKey(parts[0]) && Enum.TryParse<AccessLevel>(parts[1], false, out var level) && LevelNames.Contains(parts[1]))
                result[parts[0]] = level;
            else throw new FormatException("Role grant text is outside its closed form.");
        }
        return result;
    }

    public static string ContentHash(string code, bool automated, string canonical) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("POSEIDON-TENANT-ROLE-v1\n" + code + "\n" + (automated ? "automated" : "human") + "\n" + canonical)))
            .ToLowerInvariant();

    /// <summary>Closed validation of requested module levels. Unknown modules or levels and levels above Create for an automated role are refused.</summary>
    public static Dictionary<string, string[]> ValidateGrants(IReadOnlyDictionary<string, string>? requested, bool automated, out Dictionary<string, AccessLevel> grants)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        grants = Modules.ToDictionary(m => m, _ => AccessLevel.None, StringComparer.Ordinal);
        if (requested == null) { errors["grants"] = ["required"]; return errors; }
        foreach (var (module, value) in requested)
        {
            if (module == null || !grants.ContainsKey(module)) { errors["grants"] = ["unknown_module"]; continue; }
            if (value == null || !LevelNames.Contains(value)) { errors["grants." + module] = ["invalid_level"]; continue; }
            var level = Enum.Parse<AccessLevel>(value);
            if (automated && level > AccessLevel.Create) { errors["grants." + module] = [AutomatedLevel]; continue; }
            grants[module] = level;
        }
        return errors;
    }

    [GeneratedRegex(@"\A[A-Z][A-Z0-9_]{2,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    public static bool ValidCode(string? code) => code != null && CodePattern().IsMatch(code);

    public static bool ValidName(string? name) => name is { Length: > 0 and <= 120 } && name.Trim() == name && !name.Any(char.IsControl);

    // Change reason: 1-1000 characters (54.02 paragraph 761); line breaks allowed, other control characters not.
    public static bool ValidReason(string? reason) => reason is { Length: > 0 and <= 1000 } && reason.Trim().Length > 0 &&
        !reason.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));

    public static RoleGrantDiff Diff(IReadOnlyCollection<string> before, IReadOnlyCollection<string> after, IReadOnlyDictionary<string, AccessLevel> beforeLevels,
        IReadOnlyDictionary<string, AccessLevel> afterLevels) =>
        new([.. after.Except(before, StringComparer.Ordinal).Order(StringComparer.Ordinal)], [.. before.Except(after, StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            [.. Modules.Select(m => (m, beforeLevels.GetValueOrDefault(m), afterLevels.GetValueOrDefault(m))).Where(x => x.Item2 != x.Item3)]);

    /// <summary>
    /// Four-eyes publication rule. The publisher is a person (not an AI, service or automation identity), is not the author of the revision,
    /// holds every permission the revision adds, and neither the publisher nor the author may benefit from an increase (assigned to the role).
    /// A pure reduction (nothing added) is not an increase.
    /// </summary>
    /// selfApproval (SYSADMIN-02, SystemAdministratorSelfApproval) waives only "publisher is the author"; every other rule stays.
    public static string? PublishRefusal(Guid publisher, Guid author, bool publisherHuman, bool publisherAssigned, bool authorAssigned,
        IReadOnlyCollection<string> added, IReadOnlySet<string> publisherPermissions, bool selfApproval = false)
    {
        if (!publisherHuman) return PublisherNotHuman;
        if (publisher == author && !selfApproval) return PublisherIsAuthor;
        if (added.Count > 0 && (publisherAssigned || authorAssigned)) return SelfElevation;
        if (added.Any(p => !publisherPermissions.Contains(p))) return ExceedsAuthority;
        return null;
    }

    /// <summary>The author may only add permissions that the author currently holds (54.02 paragraph 156).</summary>
    public static bool WithinAuthorCeiling(IReadOnlyCollection<string> added, IReadOnlySet<string> authorPermissions) => added.All(authorPermissions.Contains);

    /// <summary>
    /// SYSADMIN-01 (PO UAT 13.12.2026, role editor "senden fazla yetki"): per module, the highest level whose permissions the author holds
    /// in full, so the editor can disable the levels the server would refuse instead of letting the author find out on save. Levels are
    /// cumulative, so the first level with a missing permission caps the module. A level with no catalog permission of its own adds nothing
    /// and does not cap. Presentation aid only: the save still runs WithinAuthorCeiling against the added permissions.
    /// </summary>
    public static Dictionary<string, AccessLevel> AuthorMaxLevels(IEnumerable<string> catalog, IReadOnlySet<string> authorPermissions, bool automated = false)
    {
        var all = catalog.ToArray();
        var result = new Dictionary<string, AccessLevel>(StringComparer.Ordinal);
        foreach (var module in Modules)
        {
            var max = AccessLevel.None;
            foreach (var level in new[] { AccessLevel.View, AccessLevel.Create, AccessLevel.Approve, AccessLevel.Manage })
            {
                if (automated && level > AccessLevel.Create) break;
                var needed = Permissions(new Dictionary<string, AccessLevel> { [module] = level }, all, automated);
                if (!needed.All(authorPermissions.Contains)) break;
                max = level;
            }
            result[module] = max;
        }
        return result;
    }

    /// <summary>The modules (in display order) of added permissions the author does not hold: the server names them as grants.&lt;module&gt;.</summary>
    public static string[] ExceedingModules(IEnumerable<string> added, IReadOnlySet<string> authorPermissions)
    {
        var missing = added.Where(p => !authorPermissions.Contains(p)).Select(p => Classify(p)?.Module).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return [.. Modules.Where(missing.Contains)];
    }

    // UXF-10 custom role retire (UXF-07 rank 6). 54.02 Rev4 paragraphs 167-169: a role change never moves existing bindings, so a role that is still
    // bound (active direct assignments or user-group links) is NOT retired implicitly: the command is refused with the counts and the administrator
    // removes each binding first, each as its own audited act (least privilege and access review, 52.02 Rev3 paragraphs 148-151). Paragraph 187-220:
    // history is never rewritten, so a retired role is kept (never deleted) with its revisions; it cannot be revised, published or assigned again.
    // Fixed system bundles are product-controlled (paragraph 70) and are never retired; a synthetic fixture role is never retired either.
    public const string RoleRetired = "role_retired", RoleInUse = "role_in_use", RoleSystem = "role_system", RoleSynthetic = "role_synthetic";

    /// <summary>Null when the role may be retired now; otherwise the closed refusal code (checked in this order).</summary>
    public static string? RetireRefusal(bool systemRole, bool operatorRole, bool retired, bool draftOpen, int activeAssignments, int groupLinks) =>
        systemRole ? RoleSystem : retired ? RoleRetired : !operatorRole ? RoleSynthetic : draftOpen ? DraftExists
        : activeAssignments > 0 || groupLinks > 0 ? RoleInUse : null;
}
