using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-D (IDN-08; 52.02 Rev3 ACC05; 13.03 paragraph:11-12 least privilege). User groups: members (admin-provisioned
// memberships of the tenant) inherit the published permissions of the group's tenant roles and the group's direct permissions while
// the group is Active. A group never carries a decision authority. The editor can only hand out what the editor holds (no
// self-escalation); configuration memberships are operator-governed and never join a group.
public sealed record UserGroupSummaryDto(Guid Id, string Code, string Name, string? Description, string Status, int MemberCount, int RoleCount, int PermissionCount, uint Version);
public sealed record UserGroupListDto(UserGroupSummaryDto[] Items, bool CanManage, string[] GroupablePermissions);
public sealed record UserGroupMemberDto(Guid MembershipId, Guid AccountId, string? DisplayName, string Status, DateTimeOffset AddedAt);
public sealed record UserGroupDetailDto(UserGroupSummaryDto Group, UserGroupMemberDto[] Members, AccessRoleDto[] Roles, string[] Permissions, string[] Grants,
    bool CanManage, string[] EditorMissing);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserGroupCreateCommand(string? Code, string? Name, string? Description);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserGroupUpdateCommand(long? ExpectedVersion, string? Name, string? Description, string? Status);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserGroupMemberCommand(Guid? MembershipId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserGroupRoleCommand(Guid? RoleId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserGroupPermissionCommand(string? Permission);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UserGroupUnlinkCommand;

public static class UserGroupEndpoints
{
    private const string Audit = "UserGroupAdministration";
    private static readonly HashSet<string> Known = new(ActorResolver.KnownPermissions, StringComparer.Ordinal);

    internal static bool CanReadGroups(TrustedActor a) => IdentityCommands.Reads(a, "identity.group.read", "identity.group.manage");
    internal static bool CanManageGroups(TrustedActor a) => IdentityCommands.Manages(a, "identity.group.manage");

    public static void MapUserGroups(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/identity/groups", List).RequireAuthorization("DirectoryRead").WithName("ListUserGroups")
            .WithSummary("User groups of the caller's tenant with member/role/permission counts and the permissions a group may carry. identity.group.read or identity.group.manage, tenant-wide.")
            .Produces<UserGroupListDto>().Produces(401).ProducesProblem(403).Produces(503);
        app.MapGet("/api/v1/identity/groups/{id:guid}", Detail).RequireAuthorization("DirectoryRead").WithName("GetUserGroup")
            .WithSummary("One user group: members, roles (published permissions), direct permissions, what it grants and which of them the caller lacks.")
            .Produces<UserGroupDetailDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/groups", (Delegate)(Create)), "UserGroupCreate",
            "Creates an empty Active group (identity.group.manage). code ^[A-Z][A-Z0-9_-]{1,39}$ unique and immutable (409 duplicate_code); name 1-120; description <=500.");
        IdentityCommands.RouteCommand(app.MapPut("/api/v1/identity/groups/{id:guid}", Update), "UserGroupUpdate",
            "Renames, describes, retires or reactivates a group (expectedVersion). A retired group grants nothing; reactivating needs the editor to hold everything the group grants (403 exceeds_grantor_authority).");
        IdentityCommands.RouteCommand(app.MapDelete("/api/v1/identity/groups/{id:guid}", Delete).Accepts<DefinitionDeleteCommand>("application/json").Produces<DeletedRecordDto>(), "UserGroupDelete",
            "Deletes an empty group (identity.group.manage, expectedVersion). A group with a member, a role or a permission answers 409 resource_in_use: empty it first or retire it.");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/groups/{id:guid}/members", AddMember), "UserGroupMemberAdd",
            "Adds an admin-provisioned membership of the tenant (configuration memberships: 409 configuration_managed). The editor must hold everything the group grants (403 exceeds_grantor_authority; own membership: 403 self_elevation). Effective on the member's next request.");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/groups/{id:guid}/members/{membershipId:guid}/remove", RemoveMember), "UserGroupMemberRemove",
            "Removes a member. Reducing access needs no ceiling; a repeat is a no-op.");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/groups/{id:guid}/roles", AddRole), "UserGroupRoleAdd",
            "Links a PUBLISHED tenant role of the tenant (409 role_not_published). The editor must hold every permission the role adds through the group (403 exceeds_grantor_authority). Decision authorities of a role never flow through a group.");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/groups/{id:guid}/roles/{roleId:guid}/remove", RemoveRole), "UserGroupRoleRemove",
            "Unlinks a tenant role. A repeat is a no-op.");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/groups/{id:guid}/permissions", AddPermission), "UserGroupPermissionAdd",
            "Adds a direct permission: a known server permission (400 unknown_permission) that is not a decision authority (400 decision_authority_not_groupable) and that the editor holds (403 exceeds_grantor_authority).");
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/identity/groups/{id:guid}/permissions/{permission}/remove", RemovePermission), "UserGroupPermissionRemove",
            "Removes a direct permission. A repeat is a no-op.");
    }

    private static async Task<UserGroupSummaryDto[]> Summaries(PoseidonDbContext db, IQueryable<UserGroup> query, CancellationToken ct)
    {
        var groups = await query.AsNoTracking().OrderBy(g => g.Code).Take(UserGroupPolicy.MaximumGroupsPerTenant).ToArrayAsync(ct);
        var ids = groups.Select(g => g.Id).ToArray();
        var members = await db.UserGroupMembers.AsNoTracking().Where(x => ids.Contains(x.GroupId)).GroupBy(x => x.GroupId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var roles = await db.UserGroupRoles.AsNoTracking().Where(x => ids.Contains(x.GroupId)).GroupBy(x => x.GroupId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var permissions = await db.UserGroupPermissions.AsNoTracking().Where(x => ids.Contains(x.GroupId)).GroupBy(x => x.GroupId).Select(x => new { x.Key, N = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        return [.. groups.Select(g => new UserGroupSummaryDto(g.Id, g.Code, g.Name, g.Description, g.Status, members.GetValueOrDefault(g.Id),
            roles.GetValueOrDefault(g.Id), permissions.GetValueOrDefault(g.Id), g.Version))];
    }

    // What the group grants if it were (or is) active; used for the editor ceiling.
    private static async Task<string[]> PotentialGrants(PoseidonDbContext db, Guid groupId, CancellationToken ct)
    {
        var roleIds = await db.UserGroupRoles.AsNoTracking().Where(r => r.GroupId == groupId).Select(r => r.RoleId).ToArrayAsync(ct);
        var published = await TenantRoleStorage.PublishedPermissionsAsync(db, roleIds, ct);
        var direct = await db.UserGroupPermissions.AsNoTracking().Where(p => p.GroupId == groupId).Select(p => p.Permission).ToArrayAsync(ct);
        return UserGroupPolicy.GroupGrants(true, published.Values, direct);
    }

    internal static async Task<UserGroupDetailDto?> View(PoseidonDbContext db, TrustedActor actor, Guid id, CancellationToken ct)
    {
        var summary = (await Summaries(db, db.UserGroups.Where(g => g.Id == id), ct)).SingleOrDefault();
        if (summary == null) return null;
        var access = (await UserGroupStorage.DescribeAsync(db, [id], ct)).Single();
        var members = await db.UserGroupMembers.AsNoTracking().Where(m => m.GroupId == id)
            .Join(db.AccountMemberships.AsNoTracking(), x => x.MembershipId, m => m.Id, (x, m) => new { x.MembershipId, m.AccountId, m.Status, x.AddedAt })
            .OrderBy(x => x.AddedAt).Take(UserGroupPolicy.MaximumLinksPerGroup).ToArrayAsync(ct);
        var accountIds = members.Select(m => m.AccountId).ToArray();
        var names = await db.AccountProfiles.AsNoTracking().Where(p => accountIds.Contains(p.AccountId)).ToDictionaryAsync(p => p.AccountId, p => p.DisplayName, ct);
        var potential = await PotentialGrants(db, id, ct);
        return new(summary, [.. members.Select(m => new UserGroupMemberDto(m.MembershipId, m.AccountId, names.GetValueOrDefault(m.AccountId), m.Status, m.AddedAt))],
            [.. access.Roles.Select(r => new AccessRoleDto(r.RoleId, r.Code, r.Name, r.Permissions))], access.Permissions, access.Grants,
            CanManageGroups(actor), [.. potential.Where(p => !actor.Permissions.Contains(p))]);
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadGroups(actor)) { await audit.WriteAsync(h, Audit, "permission_denied"); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        var items = await Summaries(db, db.UserGroups, h.RequestAborted);
        await audit.WriteAsync(h, Audit, "Success");
        return Results.Ok(new UserGroupListDto(items, CanManageGroups(actor),
            [.. ActorResolver.KnownPermissions.Where(UserGroupPolicy.Groupable).Order(StringComparer.Ordinal)]));
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadGroups(actor)) { await audit.WriteAsync(h, Audit, "permission_denied", resourceId: id); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        var view = await View(db, actor, id, h.RequestAborted);
        if (view == null) { await audit.WriteAsync(h, Audit, "resource_not_found", resourceId: id); return IdentityCommands.Problem(h, 404, "resource_not_found"); }
        await audit.WriteAsync(h, Audit, "Success", resourceId: id);
        return Results.Ok(view);
    }

    private static async Task<object?> Represent(IdentityCommands.Ctx ctx, Guid id) => await View(ctx.Db, ctx.Actor, id, ctx.Ct);

    private static Task<IResult> Create(HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupCreateCommand>(h, Audit, "UserGroupCreate", CanManageGroups, null, null, async (ctx, c) =>
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!LocalIdentityPolicy.IsCatalogCode(c.Code)) errors["code"] = ["invalid"];
            if (!UserGroupPolicy.ValidName(c.Name)) errors["name"] = ["invalid"];
            if (!UserGroupPolicy.ValidDescription(c.Description)) errors["description"] = ["invalid"];
            if (errors.Count > 0) return IdentityCommands.Outcome.Invalid(errors);
            if (await ctx.Db.UserGroups.AnyAsync(g => g.Code == c.Code, ctx.Ct)) return IdentityCommands.Outcome.Refuse(409, "duplicate_code");
            if (await ctx.Db.UserGroups.CountAsync(ctx.Ct) >= UserGroupPolicy.MaximumGroupsPerTenant) return IdentityCommands.Outcome.Refuse(409, "record_limit_reached");
            var group = new UserGroup { TenantId = ctx.Actor.TenantId, Id = Guid.NewGuid(), Code = c.Code!, Name = c.Name!, Description = c.Description,
                Status = UserGroupStorage.Active, CreatedBy = ctx.Actor.Id.ToString("D"), CreatedAt = ctx.Now };
            ctx.Db.UserGroups.Add(group);
            return IdentityCommands.Outcome.Done(group.Id);
        }, Represent);

    private static Task<IResult> Update(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupUpdateCommand>(h, Audit, "UserGroupUpdate", CanManageGroups, id, null, async (ctx, c) =>
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!UserGroupPolicy.ValidName(c.Name)) errors["name"] = ["invalid"];
            if (!UserGroupPolicy.ValidDescription(c.Description)) errors["description"] = ["invalid"];
            if (!UserGroupPolicy.ValidStatus(c.Status)) errors["status"] = ["invalid"];
            if (c.ExpectedVersion == null) errors["expectedVersion"] = ["required"];
            if (errors.Count > 0) return IdentityCommands.Outcome.Invalid(errors);
            var group = await ctx.Db.UserGroups.SingleOrDefaultAsync(g => g.Id == id, ctx.Ct);
            if (group == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            if (!IdentityCommands.Expect(ctx.Db, group, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            if (group.Status != UserGroupStorage.Active && c.Status == UserGroupStorage.Active &&
                UserGroupPolicy.MemberRefusal(false, await PotentialGrants(ctx.Db, id, ctx.Ct), ctx.Actor.Permissions) is { } refusal)
                return IdentityCommands.Outcome.Refuse(403, refusal);
            group.Name = c.Name!; group.Description = c.Description; group.Status = c.Status!;
            return IdentityCommands.Outcome.Done(id);
        }, Represent);

    // DEF-GRID-20261215: only an empty group is deleted, so no access is ever removed as a side effect; any other is emptied first or retired.
    private static Task<IResult> Delete(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<DefinitionDeleteCommand>(h, Audit, "UserGroupDelete", CanManageGroups, id, null, async (ctx, c) =>
        {
            if (c.ExpectedVersion == null) return IdentityCommands.Outcome.Invalid(new() { ["expectedVersion"] = ["required"] });
            var row = await ctx.Db.UserGroups.SingleOrDefaultAsync(x => x.Id == id, ctx.Ct);
            if (row == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            if (!IdentityCommands.Expect(ctx.Db, row, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            if (await ctx.Db.UserGroupMembers.AnyAsync(x => x.GroupId == id, ctx.Ct) || await ctx.Db.UserGroupRoles.AnyAsync(x => x.GroupId == id, ctx.Ct) ||
                await ctx.Db.UserGroupPermissions.AnyAsync(x => x.GroupId == id, ctx.Ct)) return IdentityCommands.Outcome.Refuse(409, "resource_in_use");
            ctx.Db.UserGroups.Remove(row);
            return IdentityCommands.Outcome.Done(id);
        }, IdentityCommands.Deleted);

    private static async Task<UserGroup?> Group(IdentityCommands.Ctx ctx, Guid id) => await ctx.Db.UserGroups.AsNoTracking().SingleOrDefaultAsync(g => g.Id == id, ctx.Ct);

    private static Task<IResult> AddMember(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupMemberCommand>(h, Audit, "UserGroupMemberAdd", CanManageGroups, id, null, async (ctx, c) =>
        {
            if (c.MembershipId is not { } membershipId) return IdentityCommands.Outcome.Invalid(new() { ["membershipId"] = ["required"] });
            if (await Group(ctx, id) == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            var row = await ctx.Db.AccountMemberships.AsNoTracking().Where(m => m.Id == membershipId)
                .Join(ctx.Db.UserAccounts.AsNoTracking(), m => m.AccountId, a => a.Id, (m, a) => new { m.Id, m.AccountId, m.Status, m.Source, a.Issuer, a.Subject })
                .SingleOrDefaultAsync(ctx.Ct);
            if (row == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            // Configuration memberships are operator-governed; a group never widens the operator configuration.
            var settings = ctx.Http.RequestServices.GetRequiredService<FederationSettings>();
            if (row.Source != ProvisionedGrants.Source || settings.Memberships.Any(m => m.Issuer == row.Issuer && m.Subject == row.Subject || m.TenantId == ctx.Actor.TenantId && m.ActorId == row.AccountId))
                return IdentityCommands.Outcome.Refuse(409, UserGroupPolicy.ConfigurationManaged);
            if (row.Status == "Revoked") return IdentityCommands.Outcome.Refuse(409, "invalid_state");
            if (UserGroupPolicy.MemberRefusal(row.AccountId == ctx.Actor.Id, await PotentialGrants(ctx.Db, id, ctx.Ct), ctx.Actor.Permissions) is { } refusal)
                return IdentityCommands.Outcome.Refuse(403, refusal);
            if (await ctx.Db.UserGroupMembers.AnyAsync(m => m.GroupId == id && m.MembershipId == membershipId, ctx.Ct)) return IdentityCommands.Outcome.Done(id);
            if (await ctx.Db.UserGroupMembers.CountAsync(m => m.GroupId == id, ctx.Ct) >= UserGroupPolicy.MaximumLinksPerGroup) return IdentityCommands.Outcome.Refuse(409, "record_limit_reached");
            ctx.Db.UserGroupMembers.Add(new UserGroupMember { TenantId = ctx.Actor.TenantId, GroupId = id, MembershipId = membershipId,
                AddedBy = ctx.Actor.Id.ToString("D"), AddedAt = ctx.Now });
            return IdentityCommands.Outcome.Done(id);
        }, Represent);

    private static Task<IResult> RemoveMember(Guid id, Guid membershipId, HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupUnlinkCommand>(h, Audit, "UserGroupMemberRemove", CanManageGroups, id, membershipId.ToString("D"), async (ctx, _) =>
        {
            if (await Group(ctx, id) == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            var link = await ctx.Db.UserGroupMembers.SingleOrDefaultAsync(m => m.GroupId == id && m.MembershipId == membershipId, ctx.Ct);
            if (link != null) ctx.Db.UserGroupMembers.Remove(link);
            return IdentityCommands.Outcome.Done(id);
        }, Represent);

    private static Task<IResult> AddRole(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupRoleCommand>(h, Audit, "UserGroupRoleAdd", CanManageGroups, id, null, async (ctx, c) =>
        {
            if (c.RoleId is not { } roleId) return IdentityCommands.Outcome.Invalid(new() { ["roleId"] = ["required"] });
            if (await Group(ctx, id) == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            var role = await ctx.Db.TenantRoles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == roleId, ctx.Ct);
            if (role == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            // UXF-10: a retired role is never linked again.
            if (role.RetiredAt != null) return IdentityCommands.Outcome.Refuse(409, TenantRolePolicy.RoleRetired);
            var permissions = (await TenantRoleStorage.PublishedPermissionsAsync(ctx.Db, [roleId], ctx.Ct)).GetValueOrDefault(roleId) ?? [];
            var published = role.PublishedRevision != null && role.Provenance == "Operator";
            if (UserGroupPolicy.RoleRefusal(published, ActorResolver.TrustedPermissions(permissions), ctx.Actor.Permissions) is { } refusal)
                return IdentityCommands.Outcome.Refuse(refusal == UserGroupPolicy.RoleNotPublished ? 409 : 403, refusal);
            if (await ctx.Db.UserGroupRoles.AnyAsync(r => r.GroupId == id && r.RoleId == roleId, ctx.Ct)) return IdentityCommands.Outcome.Done(id);
            if (await ctx.Db.UserGroupRoles.CountAsync(r => r.GroupId == id, ctx.Ct) >= UserGroupPolicy.MaximumLinksPerGroup) return IdentityCommands.Outcome.Refuse(409, "record_limit_reached");
            ctx.Db.UserGroupRoles.Add(new UserGroupRole { TenantId = ctx.Actor.TenantId, GroupId = id, RoleId = roleId, AddedBy = ctx.Actor.Id.ToString("D"), AddedAt = ctx.Now });
            return IdentityCommands.Outcome.Done(id);
        }, Represent);

    private static Task<IResult> RemoveRole(Guid id, Guid roleId, HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupUnlinkCommand>(h, Audit, "UserGroupRoleRemove", CanManageGroups, id, roleId.ToString("D"), async (ctx, _) =>
        {
            if (await Group(ctx, id) == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            var link = await ctx.Db.UserGroupRoles.SingleOrDefaultAsync(r => r.GroupId == id && r.RoleId == roleId, ctx.Ct);
            if (link != null) ctx.Db.UserGroupRoles.Remove(link);
            return IdentityCommands.Outcome.Done(id);
        }, Represent);

    private static Task<IResult> AddPermission(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupPermissionCommand>(h, Audit, "UserGroupPermissionAdd", CanManageGroups, id, null, async (ctx, c) =>
        {
            if (await Group(ctx, id) == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            switch (UserGroupPolicy.PermissionRefusal(c.Permission, Known, ctx.Actor.Permissions))
            {
                case UserGroupPolicy.UnknownPermission: return IdentityCommands.Outcome.Invalid(new() { ["permission"] = [UserGroupPolicy.UnknownPermission] });
                case UserGroupPolicy.DecisionAuthority: return IdentityCommands.Outcome.Refuse(400, UserGroupPolicy.DecisionAuthority);
                case { } refusal: return IdentityCommands.Outcome.Refuse(403, refusal);
            }
            if (await ctx.Db.UserGroupPermissions.AnyAsync(p => p.GroupId == id && p.Permission == c.Permission, ctx.Ct)) return IdentityCommands.Outcome.Done(id);
            if (await ctx.Db.UserGroupPermissions.CountAsync(p => p.GroupId == id, ctx.Ct) >= UserGroupPolicy.MaximumLinksPerGroup) return IdentityCommands.Outcome.Refuse(409, "record_limit_reached");
            ctx.Db.UserGroupPermissions.Add(new UserGroupPermission { TenantId = ctx.Actor.TenantId, GroupId = id, Permission = c.Permission!,
                AddedBy = ctx.Actor.Id.ToString("D"), AddedAt = ctx.Now });
            return IdentityCommands.Outcome.Done(id);
        }, Represent);

    private static Task<IResult> RemovePermission(Guid id, string permission, HttpContext h) =>
        IdentityCommands.RunAsync<UserGroupUnlinkCommand>(h, Audit, "UserGroupPermissionRemove", CanManageGroups, id, permission, async (ctx, _) =>
        {
            if (permission.Length > 128) return IdentityCommands.Outcome.Invalid(new() { ["permission"] = ["invalid"] });
            if (await Group(ctx, id) == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            var link = await ctx.Db.UserGroupPermissions.SingleOrDefaultAsync(p => p.GroupId == id && p.Permission == permission, ctx.Ct);
            if (link != null) ctx.Db.UserGroupPermissions.Remove(link);
            return IdentityCommands.Outcome.Done(id);
        }, Represent);
}
