using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UAT5-ACCESS (PO design 021 "Roller ve yetkiler"; 54.02 Rev4 paragraphs 43-70, 153-169, 183-220, 259-271, 737-759; 52.02 Rev3 paragraphs 86-88,
// 128, 148-151). Governed tenant roles: module access levels mapped to the existing server permissions (TenantRolePolicy), drafted by one person and
// published by ANOTHER person who holds every added permission and is not a beneficiary of the increase. Effective permissions are computed on the
// server per request: the membership grant ∪ the published revisions of the member's assigned roles (MembershipStateReader). System role bundles
// stay read-only. Assignment uses the membership administration authority (membership.manage), never the caller's own membership, and only for
// admin-provisioned (database-governed) memberships: the operator configuration is never widened.
public sealed record RoleModuleLevelDto(string Level, string[] Permissions, string[] ApprovalPermissions);
public sealed record RoleModuleDto(string Key, RoleModuleLevelDto[] Levels);
public sealed record TenantRoleSummaryDto(Guid Id, string Code, string Name, bool Automated, bool Synthetic, int? PublishedRevision,
    Dictionary<string, string> Published, int? DraftRevision, Guid? DraftAuthor, int AssignedCount, DateTimeOffset CreatedAt, int GroupCount, DateTimeOffset? RetiredAt, uint Version);
public sealed record SystemRoleDto(string Code, Guid RoleId, Dictionary<string, string> Levels, int PermissionCount);
// AuthorMaxLevels (SYSADMIN-01): per module, the highest level the CALLER can put into a role in full (TenantRolePolicy.AuthorMaxLevels);
// the editor disables higher levels. Display aid only: every save still checks the author ceiling.
public sealed record TenantRoleCatalogDto(RoleModuleDto[] Modules, string[] Levels, TenantRoleSummaryDto[] Roles, SystemRoleDto[] SystemRoles,
    bool CanDraft, bool CanPublish, bool CanAssign, Guid ActorId, Dictionary<string, string> AuthorMaxLevels);
public sealed record TenantRoleRevisionDto(int Revision, string State, Dictionary<string, string> Grants, string[] Permissions, string ContentHash,
    string Reason, int? SourceRevision, Guid AuthorId, DateTimeOffset CreatedAt, DateTimeOffset SavedAt, Guid? PublishedBy, DateTimeOffset? PublishedAt, uint Version);
public sealed record RoleModuleChangeDto(string Module, string Before, string After);
public sealed record TenantRoleDiffDto(string[] Added, string[] Removed, RoleModuleChangeDto[] Modules);
public sealed record TenantRoleMemberDto(Guid AssignmentId, Guid MembershipId, Guid AccountId, DateTimeOffset AssignedAt, Guid AssignedBy, uint Version);
// PublishBlockedReason for the caller: not_publisher | role_draft_missing | role_synthetic | role_grants_empty | publisher_not_human |
// publisher_is_author | self_elevation | exceeds_grantor_authority | null (the caller may publish the current draft).
public sealed record TenantRoleDetailDto(TenantRoleSummaryDto Role, TenantRoleRevisionDto? Published, TenantRoleRevisionDto? Draft, TenantRoleDiffDto? DraftDiff,
    TenantRoleRevisionDto[] History, TenantRoleMemberDto[] Members, bool CanEditDraft, string? PublishBlockedReason);
public sealed record TenantRoleRefDto(Guid AssignmentId, Guid RoleId, string Code, string Name, int? PublishedRevision, uint Version);
public sealed record MembershipTenantRolesDto(Guid MembershipId, TenantRoleRefDto[] Roles, string[] RolePermissions, bool Editable, string? EditBlockedReason);
public sealed record EffectiveAccessDto(Guid ActorId, string[] Permissions, string[] RolePermissions, Dictionary<string, string> ModuleLevels);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRoleCreateCommand(string? Code, string? Name, bool? Automated, Dictionary<string, string>? Grants, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRoleDraftCommand(long? ExpectedVersion, Dictionary<string, string>? Grants, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRoleReviseCommand(int? SourceRevision, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRolePublishCommand(long? ExpectedVersion, int? Revision, string? ContentHash);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRoleDiscardCommand(long? ExpectedVersion, int? Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRoleAssignCommand(Guid? RoleId);
// UXF-10: expectedVersion is the role's version (TenantRoleSummaryDto.Version); reason 1-1000 characters.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRoleRetireCommand(long? ExpectedVersion, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantRoleUnassignCommand(long? ExpectedVersion);

public static partial class MembershipEndpoints
{
    internal static bool CanDraftRoles(TrustedActor a) => a.HasWriteAttribution && a.CanRead && a.TenantWideManage && CanReadMemberships(a) && a.Permissions.Contains("role.draft");
    internal static bool CanPublishRoles(TrustedActor a) => a.HasWriteAttribution && a.CanRead && a.TenantWideManage && CanReadMemberships(a) && a.Permissions.Contains("role.publish");

    private static void MapTenantRoles(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/access/roles", RoleCatalog).RequireAuthorization("DirectoryRead").WithName("GetTenantRoleCatalog")
            .WithSummary("Modules and their access levels (exact server permissions per level), tenant roles with their published levels and open drafts, and the read-only system role bundles. Requires membership.read or membership.manage with tenant-wide scope.")
            .Produces<TenantRoleCatalogDto>().Produces(401).ProducesProblem(403).Produces(503);
        app.MapGet("/api/v1/access/roles/{id:guid}", RoleDetail).RequireAuthorization("DirectoryRead").WithName("GetTenantRole")
            .WithSummary("One tenant role: published and draft revision, the draft's difference from the published access, revision history, assigned memberships and whether the caller may publish the draft.")
            .Produces<TenantRoleDetailDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        app.MapGet("/api/v1/access/me", EffectiveAccess).RequireAuthorization("DirectoryRead").WithName("GetEffectiveAccess")
            .WithSummary("The caller's own server-computed permissions, the part added by published tenant roles and the module levels they reach. Display only; every command still checks its own permission.")
            .Produces<EffectiveAccessDto>().Produces(401).ProducesProblem(403).Produces(503);
        app.MapGet("/api/v1/memberships/{id:guid}/tenant-roles", MemberRoles).RequireAuthorization("DirectoryRead").WithName("GetMembershipTenantRoles")
            .WithSummary("Tenant roles assigned to one membership and the permissions their published revisions add.")
            .Produces<MembershipTenantRolesDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Command(app.MapPost("/api/v1/access/roles", (HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            CreateRole(h)), "TenantRoleCreate", "Creates a tenant role with its first DRAFT revision (role.draft). code ^[A-Z][A-Z0-9_]{2,63}$ is unique in the tenant and never reused; automated marks an AI/automation role, capped at Create. grants maps module keys to None|View|Create|Approve|Manage; the author can only include permissions the author holds (400 exceeds_grantor_authority on grants and on each grants.<module> it exceeds; the catalog's authorMaxLevels shows the reachable level per module). A draft grants nothing.")
            .Accepts<TenantRoleCreateCommand>("application/json").Produces<TenantRoleDetailDto>();
        Command(app.MapPut("/api/v1/access/roles/{id:guid}/draft", (Guid id, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            SaveRoleDraft(h, id)), "TenantRoleDraftSave", "Saves the open DRAFT (its author only, role.draft). expectedVersion is the draft's version (stale ⇒ 409 version_conflict). A new content hash invalidates any earlier review of the draft.")
            .Accepts<TenantRoleDraftCommand>("application/json").Produces<TenantRoleDetailDto>();
        Command(app.MapPost("/api/v1/access/roles/{id:guid}/revisions", (Guid id, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            ReviseRole(h, id)), "TenantRoleRevise", "Opens a new DRAFT copied from a published or superseded revision (revise or rollback, role.draft). History is never rewritten; 409 role_draft_exists while a draft is open.")
            .Accepts<TenantRoleReviseCommand>("application/json").Produces<TenantRoleDetailDto>();
        Command(app.MapPost("/api/v1/access/roles/{id:guid}/publish", (Guid id, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            PublishRole(h, id)), "TenantRolePublish", "Independent four-eyes publication (role.publish, a person). The publisher is not the draft's author (403 publisher_is_author; waived only for a system administrator when the tenant's identity policy enables SystemAdministratorSelfApproval, recorded as self_approved_by_system_administrator), holds every permission the draft adds (403 exceeds_grantor_authority), and neither publisher nor author is assigned to the role when the draft adds permissions (403 self_elevation). contentHash must be the reviewed draft's hash (409 role_content_changed). The previous published revision becomes SUPERSEDED; assigned members get the new access on their next request.")
            .Accepts<TenantRolePublishCommand>("application/json").Produces<TenantRoleDetailDto>();
        Command(app.MapPost("/api/v1/access/roles/{id:guid}/discard", (Guid id, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            DiscardRoleDraft(h, id)), "TenantRoleDiscard", "Discards the open DRAFT (role.draft). The revision stays in the history as DISCARDED; the published access is unchanged.")
            .Accepts<TenantRoleDiscardCommand>("application/json").Produces<TenantRoleDetailDto>();
        Command(app.MapPost("/api/v1/access/roles/{id:guid}/retire", (Guid id, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            RetireRole(h, id)), "TenantRoleRetire", "Retires a company (tenant) role (role.publish: retiring is irreversible, so it needs the publication right, not only drafting). expectedVersion is the role's version (stale ⇒ 409 version_conflict); reason 1-1000 characters. A fixed system role ⇒ 409 role_system; a synthetic fixture role ⇒ 409 role_synthetic; already retired ⇒ 409 role_retired; an open draft ⇒ 409 role_draft_exists (discard it first). A role that is still bound ⇒ 409 role_in_use with assignedCount (active member assignments) and groupCount (user-group links): each binding is removed first as its own act, nothing is removed implicitly. A retired role keeps its history, grants nothing and cannot be revised, published or assigned again (409 role_retired).")
            .Accepts<TenantRoleRetireCommand>("application/json").Produces<TenantRoleDetailDto>();
        Command(app.MapPost("/api/v1/memberships/{id:guid}/tenant-roles", (Guid id, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            AssignRole(h, id)), "TenantRoleAssign", "Assigns a published tenant role to an admin-provisioned membership (membership.manage). Own membership ⇒ 403 self_modification; configuration-managed ⇒ 409 configuration_managed; unpublished role ⇒ 409 role_not_published; the administrator must hold every permission of the role (400 exceeds_grantor_authority). Takes effect on the member's next request.")
            .Accepts<TenantRoleAssignCommand>("application/json").Produces<MembershipTenantRolesDto>();
        Command(app.MapPost("/api/v1/memberships/{id:guid}/tenant-roles/{assignmentId:guid}/remove", (Guid id, Guid assignmentId, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            UnassignRole(h, id, assignmentId)), "TenantRoleUnassign", "Removes a tenant role assignment (membership.manage; not one's own). Removal needs no second approval and takes effect on the member's next request; the history is kept.")
            .Accepts<TenantRoleUnassignCommand>("application/json").Produces<MembershipTenantRolesDto>();
    }

    private static Dictionary<string, string> Levels(IReadOnlyDictionary<string, AccessLevel> grants) =>
        TenantRolePolicy.Modules.ToDictionary(m => m, m => grants.GetValueOrDefault(m).ToString(), StringComparer.Ordinal);

    private static Guid ActorGuid(string? value) => Guid.TryParse(value, out var id) ? id : Guid.Empty;

    private static TenantRoleRevisionDto RevisionDto(TenantRoleRevision r) => new(r.Revision, r.State, Levels(TenantRolePolicy.Parse(r.Grants)),
        MembershipGrantPolicy.Split(r.Permissions), r.ContentHash, r.Reason, r.SourceRevision, ActorGuid(r.AuthorId), r.CreatedAt, r.SavedAt,
        r.PublishedBy == null ? null : ActorGuid(r.PublishedBy), r.PublishedAt, r.Version);

    private static async Task<TenantRoleSummaryDto[]> RoleSummaries(PoseidonDbContext db, IQueryable<TenantRole> query, CancellationToken ct)
    {
        var roles = await query.AsNoTracking().OrderBy(r => r.Code).Take(TenantRolePolicy.MaximumRolesPerTenant).ToArrayAsync(ct);
        var ids = roles.Select(r => r.Id).ToArray();
        var revisions = await db.TenantRoleRevisions.AsNoTracking().Where(v => ids.Contains(v.RoleId) && (v.State == TenantRolePolicy.Draft || v.State == TenantRolePolicy.Published))
            .ToArrayAsync(ct);
        var counts = await db.TenantRoleAssignments.AsNoTracking().Where(a => ids.Contains(a.RoleId) && a.Status == TenantRolePolicy.AssignmentActive)
            .GroupBy(a => a.RoleId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var groups = await db.UserGroupRoles.AsNoTracking().Where(l => ids.Contains(l.RoleId))
            .GroupBy(l => l.RoleId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return roles.Select(r =>
        {
            var published = revisions.SingleOrDefault(v => v.RoleId == r.Id && v.State == TenantRolePolicy.Published);
            var draft = revisions.SingleOrDefault(v => v.RoleId == r.Id && v.State == TenantRolePolicy.Draft);
            return new TenantRoleSummaryDto(r.Id, r.Code, r.Name, r.Automated, r.Provenance != "Operator", r.PublishedRevision,
                Levels(TenantRolePolicy.Parse(published?.Grants)), draft?.Revision, draft == null ? null : ActorGuid(draft.AuthorId), counts.GetValueOrDefault(r.Id), r.CreatedAt,
                groups.GetValueOrDefault(r.Id), r.RetiredAt, r.Version);
        }).ToArray();
    }

    private static async Task<bool> Assigned(PoseidonDbContext db, Guid role, Guid account, CancellationToken ct) =>
        await db.TenantRoleAssignments.AsNoTracking().Where(a => a.RoleId == role && a.Status == TenantRolePolicy.AssignmentActive)
            .Join(db.AccountMemberships.AsNoTracking(), a => a.MembershipId, m => m.Id, (a, m) => m.AccountId).AnyAsync(x => x == account, ct);

    // The caller's publication refusal for the current draft, computed with the same rule the publish command applies.
    private static async Task<string?> PublishBlocked(HttpContext h, PoseidonDbContext db, TrustedActor actor, TenantRole role, TenantRoleRevision? draft,
        TenantRoleRevision? published, CancellationToken ct)
    {
        if (!CanPublishRoles(actor)) return "not_publisher";
        if (draft == null) return TenantRolePolicy.NoDraft;
        if (role.Provenance != "Operator") return "role_synthetic";
        var grants = TenantRolePolicy.Parse(draft.Grants);
        if (grants.Values.All(l => l == AccessLevel.None)) return TenantRolePolicy.GrantsEmpty;
        var after = TenantRolePolicy.Permissions(grants, ActorResolver.KnownPermissions, role.Automated);
        var added = after.Except(MembershipGrantPolicy.Split(published?.Permissions), StringComparer.Ordinal).ToArray();
        var author = ActorGuid(draft.AuthorId);
        return TenantRolePolicy.PublishRefusal(actor.Id, author, HumanMembership.Is(h, actor), await Assigned(db, role.Id, actor.Id, ct),
            await Assigned(db, role.Id, author, ct), added, actor.Permissions.ToHashSet(StringComparer.Ordinal),
            author == actor.Id && await SystemAdministration.SelfApprovalAsync(h, db, actor, ct));
    }

    private static async Task<TenantRoleDetailDto?> RoleView(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid id, CancellationToken ct)
    {
        var role = await db.TenantRoles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        if (role == null) return null;
        var summary = (await RoleSummaries(db, db.TenantRoles.Where(r => r.Id == id), ct)).Single();
        var history = await db.TenantRoleRevisions.AsNoTracking().Where(v => v.RoleId == id).OrderByDescending(v => v.Revision).Take(100).ToArrayAsync(ct);
        var published = history.SingleOrDefault(v => v.State == TenantRolePolicy.Published);
        var draft = history.SingleOrDefault(v => v.State == TenantRolePolicy.Draft);
        TenantRoleDiffDto? diff = null;
        if (draft != null)
        {
            var before = TenantRolePolicy.Parse(published?.Grants); var after = TenantRolePolicy.Parse(draft.Grants);
            var d = TenantRolePolicy.Diff(MembershipGrantPolicy.Split(published?.Permissions), TenantRolePolicy.Permissions(after, ActorResolver.KnownPermissions, role.Automated), before, after);
            diff = new(d.Added, d.Removed, [.. d.Modules.Select(m => new RoleModuleChangeDto(m.Module, m.Before.ToString(), m.After.ToString()))]);
        }
        var members = await db.TenantRoleAssignments.AsNoTracking().Where(a => a.RoleId == id && a.Status == TenantRolePolicy.AssignmentActive)
            .Join(db.AccountMemberships.AsNoTracking(), a => a.MembershipId, m => m.Id, (a, m) => new { a, m.AccountId })
            .OrderBy(x => x.a.AssignedAt).Take(500).ToArrayAsync(ct);
        return new(summary, published == null ? null : RevisionDto(published), draft == null ? null : RevisionDto(draft), diff,
            [.. history.Select(RevisionDto)],
            [.. members.Select(x => new TenantRoleMemberDto(x.a.Id, x.a.MembershipId, x.AccountId, x.a.AssignedAt, ActorGuid(x.a.AssignedBy), x.a.Version))],
            draft != null && CanDraftRoles(actor) && ActorGuid(draft.AuthorId) == actor.Id && role.Provenance == "Operator",
            await PublishBlocked(h, db, actor, role, draft, published, ct));
    }

    private static async Task<IResult> RoleCatalog(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = Actor(h);
        if (!CanReadMemberships(actor)) { await audit.WriteAsync(h, "MembershipRead", "permission_denied"); return Problem(h, 403, "permission_denied"); }
        var modules = TenantRolePolicy.Modules.Select(m => new RoleModuleDto(m, [.. Enum.GetValues<AccessLevel>().Where(l => l != AccessLevel.None).Select(l =>
        {
            var exact = ActorResolver.KnownPermissions.Where(p => TenantRolePolicy.Classify(p) is { } c && c.Module == m && c.Level == l).Order(StringComparer.Ordinal).ToArray();
            return new RoleModuleLevelDto(l.ToString(), exact, [.. exact.Where(TenantRolePolicy.IsApproval)]);
        })])).ToArray();
        var system = MembershipRoleBundles.All.Select(b => { var p = b.Expand(ActorResolver.KnownPermissions); return new SystemRoleDto(b.Code, b.RoleId, Levels(TenantRolePolicy.Reached(p)), p.Length); }).ToArray();
        var roles = await RoleSummaries(db, db.TenantRoles, h.RequestAborted);
        await audit.WriteAsync(h, "MembershipRead", "Success");
        return Results.Ok(new TenantRoleCatalogDto(modules, TenantRolePolicy.LevelNames, roles, system, CanDraftRoles(actor), CanPublishRoles(actor),
            CanManageMemberships(actor), actor.Id,
            Levels(TenantRolePolicy.AuthorMaxLevels(ActorResolver.KnownPermissions, actor.Permissions.ToHashSet(StringComparer.Ordinal)))));
    }

    private static async Task<IResult> RoleDetail(Guid id, HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = Actor(h);
        if (!CanReadMemberships(actor)) { await audit.WriteAsync(h, "MembershipRead", "permission_denied", resourceId: id); return Problem(h, 403, "permission_denied"); }
        var view = await RoleView(h, db, actor, id, h.RequestAborted);
        if (view == null) { await audit.WriteAsync(h, "MembershipRead", "resource_not_found", resourceId: id); return Problem(h, 404, "resource_not_found"); }
        await audit.WriteAsync(h, "MembershipRead", "Success", resourceId: id);
        return Results.Ok(view);
    }

    private static async Task<IResult> EffectiveAccess(HttpContext h, SecurityAudit audit)
    {
        var actor = Actor(h);
        if (!actor.CanRead) { await audit.WriteAsync(h, "MembershipRead", "permission_denied"); return Problem(h, 403, "permission_denied"); }
        var snapshot = (h.Items[MembershipSession.OverlayItem] as MembershipOverlay)?.Snapshot;
        var fromRoles = snapshot?.Grant != null ? ActorResolver.TrustedPermissions(snapshot.RolePermissions) : [];
        await audit.WriteAsync(h, "MembershipRead", "Success");
        return Results.Ok(new EffectiveAccessDto(actor.Id, [.. actor.Permissions.Order(StringComparer.Ordinal)], [.. fromRoles.Order(StringComparer.Ordinal)],
            Levels(TenantRolePolicy.Reached(actor.Permissions))));
    }

    private static async Task<MembershipTenantRolesDto?> MemberRolesView(PoseidonDbContext db, FederationSettings settings, TrustedActor actor, Guid id, CancellationToken ct)
    {
        var row = (await AccessRows(db, settings, actor.TenantId, db.AccountMemberships.AsNoTracking().Where(m => m.Id == id), ct)).SingleOrDefault();
        if (row == null) return null;
        var roles = await db.TenantRoleAssignments.AsNoTracking().Where(a => a.MembershipId == id && a.Status == TenantRolePolicy.AssignmentActive)
            .Join(db.TenantRoles.AsNoTracking(), a => a.RoleId, r => r.Id, (a, r) => new { a, r })
            // Order on entity columns; EF Core cannot translate an ordering on a constructor-projected record.
            .OrderBy(x => x.r.Code).ThenBy(x => x.a.Id)
            .Select(x => new TenantRoleRefDto(x.a.Id, x.r.Id, x.r.Code, x.r.Name, x.r.PublishedRevision, x.a.Version))
            .ToArrayAsync(ct);
        var blocked = AssignBlocked(actor, row);
        return new(id, roles, ActorResolver.TrustedPermissions(await TenantRoleStorage.EffectivePermissionsAsync(db, id, ct)), blocked == null, blocked);
    }

    private static string? AssignBlocked(TrustedActor actor, AccessRow row) =>
        !CanManageMemberships(actor) ? "not_manager" : MembershipGrantPolicy.IsSelf(actor.Id, row.Membership.AccountId) ? MembershipGrantPolicy.SelfModification
        : row.Config != null || row.Shadowed || row.Grant == null || row.Membership.Source != ProvisionedGrants.Source ? MembershipGrantPolicy.ConfigurationManaged
        : row.Membership.Status == "Revoked" ? "revoked" : null;

    private static async Task<IResult> MemberRoles(Guid id, HttpContext h, PoseidonDbContext db, FederationSettings settings, SecurityAudit audit)
    {
        var actor = Actor(h);
        if (!CanReadMemberships(actor)) { await audit.WriteAsync(h, "MembershipRead", "permission_denied", resourceId: id); return Problem(h, 403, "permission_denied"); }
        var view = await MemberRolesView(db, settings, actor, id, h.RequestAborted);
        if (view == null) { await audit.WriteAsync(h, "MembershipRead", "resource_not_found", resourceId: id); return Problem(h, 404, "resource_not_found"); }
        await audit.WriteAsync(h, "MembershipRead", "Success", resourceId: id);
        return Results.Ok(view);
    }

    // Shared validation of requested levels and the author ceiling (only permissions the author holds may be added).
    private static Dictionary<string, string[]> CheckRoleContent(TrustedActor actor, Dictionary<string, string>? requested, bool automated, string? reason,
        string[] published, out Dictionary<string, AccessLevel> grants, out string[] permissions)
    {
        var errors = TenantRolePolicy.ValidateGrants(requested, automated, out grants);
        if (!TenantRolePolicy.ValidReason(reason)) errors["reason"] = [reason == null ? "required" : "invalid"];
        permissions = TenantRolePolicy.Permissions(grants, ActorResolver.KnownPermissions, automated);
        var added = permissions.Except(published, StringComparer.Ordinal).ToArray();
        var held = actor.Permissions.ToHashSet(StringComparer.Ordinal);
        if (errors.Count == 0 && !TenantRolePolicy.WithinAuthorCeiling(added, held))
        {
            // SYSADMIN-01: the generic error stays (existing clients) and each module the author cannot grant is named.
            errors["grants"] = [TenantRolePolicy.ExceedsAuthority];
            foreach (var module in TenantRolePolicy.ExceedingModules(added, held)) errors["grants." + module] = [TenantRolePolicy.ExceedsAuthority];
        }
        return errors;
    }

    private static async Task<IResult> CreateRole(HttpContext h)
    {
        var (prelude, failure) = await Begin(h, null, CanDraftRoles, GrantBodyLimit);
        if (prelude == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = Parse<TenantRoleCreateCommand>(prelude.Body);
        if (command == null) { await audit.WriteAsync(h, "MembershipCommand", "invalid_request"); return Problem(h, 400, "invalid_request"); }
        var actor = prelude.Actor;
        var now = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        const string action = "TenantRoleCreate";
        var automated = command.Automated ?? false;
        var fingerprint = Fingerprint(new { action, command.Code, command.Name, automated, grants = command.Grants?.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray(), command.Reason });
        return await Run(h, null, async db =>
        {
            var receipt = await Receipt(db, actor, prelude.Key, action, fingerprint, h.RequestAborted);
            if (receipt.Found && !receipt.Matches) return (Problem(h, 409, "idempotency_key_reused"), "idempotency_key_reused");
            if (receipt.Found)
            {
                h.Response.Headers["Idempotency-Replayed"] = "true";
                var replayId = (await db.MembershipCommandReceipts.AsNoTracking().SingleAsync(r => r.ActorId == actor.Id && r.Key == prelude.Key, h.RequestAborted)).ResourceId;
                return (Results.Ok(await RoleView(h, db, actor, replayId, h.RequestAborted)), "Success");
            }
            var errors = CheckRoleContent(actor, command.Grants, automated, command.Reason, [], out var grants, out var permissions);
            if (!TenantRolePolicy.ValidCode(command.Code)) errors["code"] = [command.Code == null ? "required" : "invalid"];
            if (!TenantRolePolicy.ValidName(command.Name)) errors["name"] = [command.Name == null ? "required" : "invalid"];
            if (errors.Count > 0) return (Problem(h, 400, "validation_failed", errors), "validation_failed");
            if (await db.TenantRoles.AsNoTracking().AnyAsync(r => r.Code == command.Code, h.RequestAborted))
                return (Problem(h, 409, TenantRolePolicy.CodeTaken), TenantRolePolicy.CodeTaken);
            if (await db.TenantRoles.AsNoTracking().CountAsync(h.RequestAborted) >= TenantRolePolicy.MaximumRolesPerTenant)
                return (Problem(h, 409, TenantRolePolicy.RoleLimit), TenantRolePolicy.RoleLimit);
            var id = Guid.NewGuid(); var canonical = TenantRolePolicy.Canonical(grants);
            db.TenantRoles.Add(new TenantRole { TenantId = actor.TenantId, Id = id, Code = command.Code!, Name = command.Name!, Automated = automated,
                CreatedBy = actor.Id.ToString("D"), CreatedAt = now });
            await db.SaveChangesAsync(h.RequestAborted);
            db.TenantRoleRevisions.Add(new TenantRoleRevision { TenantId = actor.TenantId, RoleId = id, Revision = 1, State = TenantRolePolicy.Draft, Grants = canonical,
                Permissions = MembershipGrantPolicy.Canonical(permissions), ContentHash = TenantRolePolicy.ContentHash(command.Code!, automated, canonical),
                Reason = command.Reason!, AuthorId = actor.Id.ToString("D"), CreatedAt = now, SavedAt = now });
            await db.SaveChangesAsync(h.RequestAborted);
            AddReceipt(db, actor, prelude.Key, action, fingerprint, id, now);
            await db.SaveChangesAsync(h.RequestAborted);
            return (Results.Ok(await RoleView(h, db, actor, id, h.RequestAborted)), "Success");
        });
    }

    // Common prelude of the commands on one role: parse, receipt replay and the role row (tenant filter ⇒ cross-tenant 404).
    private static async Task<IResult> RoleCommand<T>(HttpContext h, Guid id, string action, Func<TrustedActor, bool> authorized, Func<T, object> intent,
        Func<PoseidonDbContext, TrustedActor, T, TenantRole, DateTimeOffset, Task<(IResult Result, string Outcome)?>> body) where T : class
    {
        var (prelude, failure) = await Begin(h, id, authorized, GrantBodyLimit);
        if (prelude == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = Parse<T>(prelude.Body);
        if (command == null) { await audit.WriteAsync(h, "MembershipCommand", "invalid_request", resourceId: id); return Problem(h, 400, "invalid_request"); }
        var actor = prelude.Actor;
        var now = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var fingerprint = Fingerprint(new { action, id, intent = intent(command) });
        return await Run(h, id, async db =>
        {
            var role = await db.TenantRoles.SingleOrDefaultAsync(r => r.Id == id, h.RequestAborted);
            // UXF-10: the fixed system bundles are not tenant rows; retiring one is refused by name rather than "not found".
            if (role == null && action == "TenantRoleRetire" && MembershipRoleBundles.All.Any(b => b.RoleId == id))
                return (Problem(h, 409, TenantRolePolicy.RoleSystem), TenantRolePolicy.RoleSystem);
            if (role == null) return (Problem(h, 404, "resource_not_found"), "resource_not_found");
            var receipt = await Receipt(db, actor, prelude.Key, action, fingerprint, h.RequestAborted);
            if (receipt.Found && !receipt.Matches) return (Problem(h, 409, "idempotency_key_reused"), "idempotency_key_reused");
            if (receipt.Found)
            {
                h.Response.Headers["Idempotency-Replayed"] = "true";
                return (Results.Ok(await RoleView(h, db, actor, id, h.RequestAborted)), "Success");
            }
            if (role.Provenance != "Operator" && action == "TenantRolePublish") return (Problem(h, 409, "role_synthetic"), "role_synthetic");
            // UXF-10: a retired role is history only.
            if (role.RetiredAt != null && action != "TenantRoleRetire") return (Problem(h, 409, TenantRolePolicy.RoleRetired), TenantRolePolicy.RoleRetired);
            var refused = await body(db, actor, command, role, now);
            if (refused != null) return refused.Value;
            AddReceipt(db, actor, prelude.Key, action, fingerprint, id, now);
            await db.SaveChangesAsync(h.RequestAborted);
            return (Results.Ok(await RoleView(h, db, actor, id, h.RequestAborted)), "Success");
        });
    }

    private static async Task<TenantRoleRevision?> OpenDraft(PoseidonDbContext db, Guid role, CancellationToken ct) =>
        await db.TenantRoleRevisions.SingleOrDefaultAsync(v => v.RoleId == role && v.State == TenantRolePolicy.Draft, ct);

    private static async Task<string[]> PublishedPermissions(PoseidonDbContext db, Guid role, CancellationToken ct) =>
        MembershipGrantPolicy.Split(await db.TenantRoleRevisions.AsNoTracking().Where(v => v.RoleId == role && v.State == TenantRolePolicy.Published)
            .Select(v => v.Permissions).SingleOrDefaultAsync(ct));

    private static Task<IResult> SaveRoleDraft(HttpContext h, Guid id) =>
        RoleCommand<TenantRoleDraftCommand>(h, id, "TenantRoleDraftSave", CanDraftRoles,
            // Grants are flattened to "module=level" text: the shared fingerprint serializer has MaxDepth 4 and the nested
            // { intent: { grants: [ { Key, Value } ] } } shape exceeded it (JsonException, HTTP 500).
            c => new { c.ExpectedVersion, grants = c.Grants?.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value).ToArray(), c.Reason }, async (db, actor, c, role, now) =>
        {
            if (c.ExpectedVersion is null) return (Problem(h, 400, "validation_failed", new() { ["expectedVersion"] = ["required"] }), "validation_failed");
            var draft = await OpenDraft(db, id, h.RequestAborted);
            if (draft == null) return (Problem(h, 409, TenantRolePolicy.NoDraft), TenantRolePolicy.NoDraft);
            if (ActorGuid(draft.AuthorId) != actor.Id || role.Provenance != "Operator") return (Problem(h, 403, "permission_denied"), "permission_denied");
            if (draft.Version != c.ExpectedVersion) return (Problem(h, 409, "version_conflict"), "version_conflict");
            var errors = CheckRoleContent(actor, c.Grants, role.Automated, c.Reason, await PublishedPermissions(db, id, h.RequestAborted), out var grants, out var permissions);
            if (errors.Count > 0) return (Problem(h, 400, "validation_failed", errors), "validation_failed");
            var canonical = TenantRolePolicy.Canonical(grants);
            draft.Grants = canonical; draft.Permissions = MembershipGrantPolicy.Canonical(permissions);
            draft.ContentHash = TenantRolePolicy.ContentHash(role.Code, role.Automated, canonical); draft.Reason = c.Reason!; draft.SavedAt = now;
            await db.SaveChangesAsync(h.RequestAborted);
            return null;
        });

    private static Task<IResult> ReviseRole(HttpContext h, Guid id) =>
        RoleCommand<TenantRoleReviseCommand>(h, id, "TenantRoleRevise", CanDraftRoles, c => new { c.SourceRevision, c.Reason }, async (db, actor, c, role, now) =>
        {
            if (c.SourceRevision is null || !TenantRolePolicy.ValidReason(c.Reason))
                return (Problem(h, 400, "validation_failed", c.SourceRevision is null ? new() { ["sourceRevision"] = ["required"] } : new() { ["reason"] = ["required"] }), "validation_failed");
            if (role.Provenance != "Operator") return (Problem(h, 409, "role_synthetic"), "role_synthetic");
            if (await OpenDraft(db, id, h.RequestAborted) != null) return (Problem(h, 409, TenantRolePolicy.DraftExists), TenantRolePolicy.DraftExists);
            var source = await db.TenantRoleRevisions.AsNoTracking().SingleOrDefaultAsync(v => v.RoleId == id && v.Revision == c.SourceRevision, h.RequestAborted);
            if (source == null || source.State is not (TenantRolePolicy.Published or TenantRolePolicy.Superseded))
                return (Problem(h, 400, "validation_failed", new() { ["sourceRevision"] = ["unknown_revision"] }), "validation_failed");
            var grants = TenantRolePolicy.Parse(source.Grants);
            var errors = CheckRoleContent(actor, Levels(grants), role.Automated, c.Reason, await PublishedPermissions(db, id, h.RequestAborted), out grants, out var permissions);
            if (errors.Count > 0) return (Problem(h, 400, "validation_failed", errors), "validation_failed");
            var next = await db.TenantRoleRevisions.AsNoTracking().Where(v => v.RoleId == id).MaxAsync(v => v.Revision, h.RequestAborted) + 1;
            var canonical = TenantRolePolicy.Canonical(grants);
            db.TenantRoleRevisions.Add(new TenantRoleRevision { TenantId = actor.TenantId, RoleId = id, Revision = next, State = TenantRolePolicy.Draft, Grants = canonical,
                Permissions = MembershipGrantPolicy.Canonical(permissions), ContentHash = TenantRolePolicy.ContentHash(role.Code, role.Automated, canonical),
                Reason = c.Reason!, SourceRevision = source.Revision, AuthorId = actor.Id.ToString("D"), CreatedAt = now, SavedAt = now });
            await db.SaveChangesAsync(h.RequestAborted);
            return null;
        });

    private static Task<IResult> PublishRole(HttpContext h, Guid id) =>
        RoleCommand<TenantRolePublishCommand>(h, id, "TenantRolePublish", CanPublishRoles, c => new { c.ExpectedVersion, c.Revision, c.ContentHash }, async (db, actor, c, role, now) =>
        {
            if (c.ExpectedVersion is null || c.Revision is null || c.ContentHash is null)
                return (Problem(h, 400, "validation_failed", new() { ["expectedVersion"] = ["required"] }), "validation_failed");
            var draft = await OpenDraft(db, id, h.RequestAborted);
            if (draft == null || draft.Revision != c.Revision) return (Problem(h, 409, TenantRolePolicy.NoDraft), TenantRolePolicy.NoDraft);
            if (draft.Version != c.ExpectedVersion) return (Problem(h, 409, "version_conflict"), "version_conflict");
            if (!string.Equals(draft.ContentHash, c.ContentHash, StringComparison.Ordinal)) return (Problem(h, 409, TenantRolePolicy.HashChanged), TenantRolePolicy.HashChanged);
            var grants = TenantRolePolicy.Parse(draft.Grants);
            if (grants.Values.All(l => l == AccessLevel.None)) return (Problem(h, 409, TenantRolePolicy.GrantsEmpty), TenantRolePolicy.GrantsEmpty);
            if (role.Automated && grants.Values.Any(l => l > AccessLevel.Create)) return (Problem(h, 409, TenantRolePolicy.AutomatedLevel), TenantRolePolicy.AutomatedLevel);
            // The frozen snapshot is recomputed from the reviewed levels against the current catalog at the moment of publication.
            var permissions = TenantRolePolicy.Permissions(grants, ActorResolver.KnownPermissions, role.Automated);
            var published = await db.TenantRoleRevisions.SingleOrDefaultAsync(v => v.RoleId == id && v.State == TenantRolePolicy.Published, h.RequestAborted);
            var added = permissions.Except(MembershipGrantPolicy.Split(published?.Permissions), StringComparer.Ordinal).ToArray();
            var author = ActorGuid(draft.AuthorId);
            // SYSADMIN-02: the tenant may let its system administrator publish its own draft (SystemAdministratorSelfApproval).
            var selfApproval = author == actor.Id && await SystemAdministration.SelfApprovalAsync(h, db, actor, h.RequestAborted);
            var refusal = TenantRolePolicy.PublishRefusal(actor.Id, author, HumanMembership.Is(h, actor), await Assigned(db, id, actor.Id, h.RequestAborted),
                await Assigned(db, id, author, h.RequestAborted), added, actor.Permissions.ToHashSet(StringComparer.Ordinal), selfApproval);
            if (refusal != null) return (Problem(h, 403, refusal), refusal);
            // Two steps: the unique "one published revision" index is checked per row.
            if (published != null)
            {
                published.State = TenantRolePolicy.Superseded; published.ClosedBy = actor.Id.ToString("D"); published.ClosedAt = now;
                await db.SaveChangesAsync(h.RequestAborted);
            }
            draft.State = TenantRolePolicy.Published; draft.PublishedBy = actor.Id.ToString("D"); draft.PublishedAt = now; draft.SelfApproved = selfApproval;
            if (selfApproval) SystemAdministration.MarkSelfApproved(h);
            draft.Permissions = MembershipGrantPolicy.Canonical(permissions);
            role.PublishedRevision = draft.Revision;
            await db.SaveChangesAsync(h.RequestAborted);
            return null;
        });

    private static Task<IResult> DiscardRoleDraft(HttpContext h, Guid id) =>
        RoleCommand<TenantRoleDiscardCommand>(h, id, "TenantRoleDiscard", CanDraftRoles, c => new { c.ExpectedVersion, c.Revision }, async (db, actor, c, role, now) =>
        {
            if (c.ExpectedVersion is null || c.Revision is null) return (Problem(h, 400, "validation_failed", new() { ["expectedVersion"] = ["required"] }), "validation_failed");
            if (role.Provenance != "Operator") return (Problem(h, 409, "role_synthetic"), "role_synthetic");
            var draft = await OpenDraft(db, id, h.RequestAborted);
            if (draft == null || draft.Revision != c.Revision) return (Problem(h, 409, TenantRolePolicy.NoDraft), TenantRolePolicy.NoDraft);
            if (draft.Version != c.ExpectedVersion) return (Problem(h, 409, "version_conflict"), "version_conflict");
            draft.State = TenantRolePolicy.Discarded; draft.ClosedBy = actor.Id.ToString("D"); draft.ClosedAt = now;
            await db.SaveChangesAsync(h.RequestAborted);
            return null;
        });

    // UXF-10 custom role retire (TenantRolePolicy.RetireRefusal). Serializable with the assignment and group-link commands (Run), so a binding added
    // concurrently either commits first (then the count refuses) or fails with conflict_changed; the role row's version fences a concurrent change.
    private static Task<IResult> RetireRole(HttpContext h, Guid id) =>
        RoleCommand<TenantRoleRetireCommand>(h, id, "TenantRoleRetire", CanPublishRoles, c => new { c.ExpectedVersion, c.Reason }, async (db, actor, c, role, now) =>
        {
            if (c.ExpectedVersion is null || !TenantRolePolicy.ValidReason(c.Reason))
                return (Problem(h, 400, "validation_failed", c.ExpectedVersion is null ? new() { ["expectedVersion"] = ["required"] } : new() { ["reason"] = [c.Reason == null ? "required" : "invalid"] }), "validation_failed");
            if (role.Version != c.ExpectedVersion) return (Problem(h, 409, "version_conflict"), "version_conflict");
            var draftOpen = await OpenDraft(db, id, h.RequestAborted) != null;
            var assigned = await db.TenantRoleAssignments.CountAsync(a => a.RoleId == id && a.Status == TenantRolePolicy.AssignmentActive, h.RequestAborted);
            var groups = await db.UserGroupRoles.CountAsync(l => l.RoleId == id, h.RequestAborted);
            var refusal = TenantRolePolicy.RetireRefusal(false, role.Provenance == "Operator", role.RetiredAt != null, draftOpen, assigned, groups);
            if (refusal == TenantRolePolicy.RoleInUse)
                return (Results.Problem(statusCode: 409, title: refusal, extensions: new Dictionary<string, object?>
                    { ["code"] = refusal, ["errors"] = new Dictionary<string, string[]>(), ["correlationId"] = h.TraceIdentifier, ["assignedCount"] = assigned, ["groupCount"] = groups }), refusal);
            if (refusal != null) return (Problem(h, 409, refusal), refusal);
            role.RetiredAt = now; role.RetiredBy = actor.Id.ToString("D"); role.RetireReason = c.Reason!;
            db.Entry(role).Property(x => x.Version).OriginalValue = (uint)c.ExpectedVersion.Value;
            await db.SaveChangesAsync(h.RequestAborted);
            return null;
        });

    private static async Task<IResult> AssignRole(HttpContext h, Guid id)
    {
        var (prelude, failure) = await Begin(h, id, CanManageMemberships);
        if (prelude == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = Parse<TenantRoleAssignCommand>(prelude.Body);
        if (command == null) { await audit.WriteAsync(h, "MembershipCommand", "invalid_request", resourceId: id); return Problem(h, 400, "invalid_request"); }
        var actor = prelude.Actor;
        var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        var now = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        const string action = "TenantRoleAssign";
        var fingerprint = Fingerprint(new { action, id, command.RoleId });
        return await Run(h, id, async db =>
        {
            var row = (await AccessRows(db, settings, actor.TenantId, db.AccountMemberships.AsNoTracking().Where(m => m.Id == id), h.RequestAborted)).SingleOrDefault();
            if (row == null) return (Problem(h, 404, "resource_not_found"), "resource_not_found");
            if (MembershipGrantPolicy.IsSelf(actor.Id, row.Membership.AccountId))
                return (Problem(h, 403, MembershipGrantPolicy.SelfModification), MembershipGrantPolicy.SelfModification);
            var receipt = await Receipt(db, actor, prelude.Key, action, fingerprint, h.RequestAborted);
            if (receipt.Found && !receipt.Matches) return (Problem(h, 409, "idempotency_key_reused"), "idempotency_key_reused");
            if (receipt.Found)
            {
                h.Response.Headers["Idempotency-Replayed"] = "true";
                return (Results.Ok(await MemberRolesView(db, settings, actor, id, h.RequestAborted)), "Success");
            }
            if (AssignBlocked(actor, row) is { } blocked)
                return blocked == "revoked" ? (Problem(h, 409, "invalid_transition"), "invalid_transition") : (Problem(h, 409, blocked), blocked);
            if (command.RoleId is not { } roleId || roleId == Guid.Empty)
                return (Problem(h, 400, "validation_failed", new() { ["roleId"] = ["required"] }), "validation_failed");
            var role = await db.TenantRoles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == roleId, h.RequestAborted);
            if (role == null) return (Problem(h, 400, "validation_failed", new() { ["roleId"] = ["unknown_role"] }), "validation_failed");
            if (role.RetiredAt != null) return (Problem(h, 409, TenantRolePolicy.RoleRetired), TenantRolePolicy.RoleRetired);
            if (role.PublishedRevision == null) return (Problem(h, 409, TenantRolePolicy.RoleNotPublished), TenantRolePolicy.RoleNotPublished);
            var permissions = await PublishedPermissions(db, roleId, h.RequestAborted);
            // Least privilege: the administrator's CURRENT authority (re-read in this transaction) covers every permission of the role.
            if (await CurrentGrantor(db, h, actor, h.RequestAborted) is not { } grantor) return (Problem(h, 409, "conflict_changed"), "conflict_changed");
            var holds = grantor.Permissions.ToHashSet(StringComparer.Ordinal);
            if (permissions.Any(p => !holds.Contains(p)))
                return (Problem(h, 400, "validation_failed", new() { ["roleId"] = [TenantRolePolicy.ExceedsAuthority] }), "validation_failed");
            if (await db.TenantRoleAssignments.AsNoTracking().AnyAsync(a => a.MembershipId == id && a.RoleId == roleId && a.Status == TenantRolePolicy.AssignmentActive, h.RequestAborted))
                return (Problem(h, 409, TenantRolePolicy.AlreadyAssigned), TenantRolePolicy.AlreadyAssigned);
            db.TenantRoleAssignments.Add(new TenantRoleAssignment { TenantId = actor.TenantId, Id = Guid.NewGuid(), RoleId = roleId, MembershipId = id,
                Status = TenantRolePolicy.AssignmentActive, AssignedBy = actor.Id.ToString("D"), AssignedAt = now });
            await db.SaveChangesAsync(h.RequestAborted);
            AddReceipt(db, actor, prelude.Key, action, fingerprint, id, now);
            await db.SaveChangesAsync(h.RequestAborted);
            return (Results.Ok(await MemberRolesView(db, settings, actor, id, h.RequestAborted)), "Success");
        });
    }

    private static async Task<IResult> UnassignRole(HttpContext h, Guid id, Guid assignmentId)
    {
        var (prelude, failure) = await Begin(h, id, CanManageMemberships);
        if (prelude == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = Parse<TenantRoleUnassignCommand>(prelude.Body);
        if (command == null) { await audit.WriteAsync(h, "MembershipCommand", "invalid_request", resourceId: id); return Problem(h, 400, "invalid_request"); }
        var actor = prelude.Actor;
        var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        var now = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        const string action = "TenantRoleUnassign";
        var fingerprint = Fingerprint(new { action, id, assignmentId, command.ExpectedVersion });
        return await Run(h, id, async db =>
        {
            var row = (await AccessRows(db, settings, actor.TenantId, db.AccountMemberships.AsNoTracking().Where(m => m.Id == id), h.RequestAborted)).SingleOrDefault();
            if (row == null) return (Problem(h, 404, "resource_not_found"), "resource_not_found");
            if (MembershipGrantPolicy.IsSelf(actor.Id, row.Membership.AccountId))
                return (Problem(h, 403, MembershipGrantPolicy.SelfModification), MembershipGrantPolicy.SelfModification);
            var receipt = await Receipt(db, actor, prelude.Key, action, fingerprint, h.RequestAborted);
            if (receipt.Found && !receipt.Matches) return (Problem(h, 409, "idempotency_key_reused"), "idempotency_key_reused");
            if (receipt.Found)
            {
                h.Response.Headers["Idempotency-Replayed"] = "true";
                return (Results.Ok(await MemberRolesView(db, settings, actor, id, h.RequestAborted)), "Success");
            }
            if (command.ExpectedVersion is null) return (Problem(h, 400, "validation_failed", new() { ["expectedVersion"] = ["required"] }), "validation_failed");
            var assignment = await db.TenantRoleAssignments.SingleOrDefaultAsync(a => a.Id == assignmentId && a.MembershipId == id, h.RequestAborted);
            if (assignment == null) return (Problem(h, 404, "resource_not_found"), "resource_not_found");
            if (assignment.Status != TenantRolePolicy.AssignmentActive) return (Problem(h, 409, TenantRolePolicy.NotAssigned), TenantRolePolicy.NotAssigned);
            if (assignment.Version != command.ExpectedVersion) return (Problem(h, 409, "version_conflict"), "version_conflict");
            assignment.Status = TenantRolePolicy.AssignmentRemoved; assignment.RemovedBy = actor.Id.ToString("D"); assignment.RemovedAt = now;
            await db.SaveChangesAsync(h.RequestAborted);
            AddReceipt(db, actor, prelude.Key, action, fingerprint, id, now);
            await db.SaveChangesAsync(h.RequestAborted);
            return (Results.Ok(await MemberRolesView(db, settings, actor, id, h.RequestAborted)), "Success");
        });
    }
}
