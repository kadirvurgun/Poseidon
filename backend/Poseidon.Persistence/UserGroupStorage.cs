using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// IDENTITY-LOCAL-01 WP-D (IDN-08). Permissions an admin-provisioned membership receives through its user groups: the published
// permissions of the groups' tenant roles ∪ the groups' direct permissions, ACTIVE groups only, never a decision authority.
// Read per request (never cached); the caller still passes the result through ActorResolver.TrustedPermissions.
public sealed record GroupRoleAccess(Guid RoleId, string Code, string Name, string[] Permissions);
public sealed record GroupAccess(Guid GroupId, string Code, string Name, string Status, GroupRoleAccess[] Roles, string[] Permissions, string[] Grants);

public static class UserGroupStorage
{
    public const string Active = "Active";
    public const string Retired = "Retired";

    // Groups of one membership with what each contributes (inactive groups are listed with an empty Grants set).
    public static async Task<GroupAccess[]> ForMembershipAsync(PoseidonDbContext db, Guid membershipId, CancellationToken ct)
    {
        var groupIds = await db.UserGroupMembers.AsNoTracking().Where(m => m.MembershipId == membershipId).Select(m => m.GroupId)
            .Take(UserGroupPolicy.MaximumGroupsPerTenant).ToArrayAsync(ct);
        return await DescribeAsync(db, groupIds, ct);
    }

    public static async Task<GroupAccess[]> DescribeAsync(PoseidonDbContext db, IReadOnlyCollection<Guid> groupIds, CancellationToken ct)
    {
        if (groupIds.Count == 0) return [];
        var ids = groupIds.Distinct().ToArray();
        var groups = await db.UserGroups.AsNoTracking().Where(g => ids.Contains(g.Id)).OrderBy(g => g.Code).ToArrayAsync(ct);
        var links = await db.UserGroupRoles.AsNoTracking().Where(r => ids.Contains(r.GroupId))
            .Join(db.TenantRoles.AsNoTracking(), l => l.RoleId, r => r.Id, (l, r) => new { l.GroupId, r.Id, r.Code, r.Name })
            .ToArrayAsync(ct);
        var direct = (await db.UserGroupPermissions.AsNoTracking().Where(p => ids.Contains(p.GroupId)).ToArrayAsync(ct)).ToLookup(p => p.GroupId);
        var published = await TenantRoleStorage.PublishedPermissionsAsync(db, links.Select(l => l.Id).ToArray(), ct);
        return groups.Select(g =>
        {
            var roles = links.Where(l => l.GroupId == g.Id).OrderBy(l => l.Code)
                .Select(l => new GroupRoleAccess(l.Id, l.Code, l.Name, published.GetValueOrDefault(l.Id) ?? [])).ToArray();
            var permissions = direct[g.Id].Select(p => p.Permission).Order(StringComparer.Ordinal).ToArray();
            var grants = UserGroupPolicy.GroupGrants(g.Status == Active, roles.Select(r => (IReadOnlyCollection<string>)r.Permissions), permissions);
            return new GroupAccess(g.Id, g.Code, g.Name, g.Status, roles, permissions, grants);
        }).ToArray();
    }

    // The union of everything the membership's active groups grant (no decision authority).
    public static async Task<string[]> EffectivePermissionsAsync(PoseidonDbContext db, Guid membershipId, CancellationToken ct) =>
        [.. (await ForMembershipAsync(db, membershipId, ct)).SelectMany(g => g.Grants).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
}
