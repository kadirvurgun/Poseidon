using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SYSADMIN-02: server side of SystemAdministratorSelfApproval (the covered and excluded commands are listed in the Domain class).
// The tenant setting is the identity policy field SystemAdministratorSelfApproval of the latest APPROVED revision. A tenant without an
// approved revision uses the secure defaults, where the operator may preset this one field (Identity:SystemAdministratorSelfApprovalDefault,
// false unless configured; the synthetic UAT installation sets it). The actor conditions are re-read from the server-resolved actor only.
internal static class SystemAdministration
{
    internal const string DefaultKey = "Identity:SystemAdministratorSelfApprovalDefault";
    private const string SelfApprovedItem = "poseidon:self-approved";

    /// <summary>The secure defaults with the operator preset of the self-approval switch.</summary>
    internal static IdentityPolicySettings Defaults(IConfiguration configuration) =>
        LocalIdentityPolicy.Defaults with { SystemAdministratorSelfApproval = configuration.GetValue<bool>(DefaultKey) };

    internal static IdentityPolicySettings Defaults(HttpContext h) => Defaults(h.RequestServices.GetRequiredService<IConfiguration>());

    /// <summary>The effective identity policy of the caller's tenant (tenant-filtered context).</summary>
    internal static async Task<IdentityPolicySettings> PolicyAsync(HttpContext h, PoseidonDbContext db, CancellationToken ct)
    {
        var approved = await db.IdentityPolicyRevisions.AsNoTracking().Where(r => r.State == "Approved").OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        return approved?.ToSettings() ?? Defaults(h);
    }

    /// <summary>True when this actor may approve its own administrative configuration in this request.</summary>
    internal static async Task<bool> SelfApprovalAsync(HttpContext h, PoseidonDbContext db, TrustedActor actor, CancellationToken ct) =>
        actor.SystemAdministrator && actor.ImpersonatorId == null && HumanMembership.Is(h, actor) &&
        SystemAdministratorSelfApproval.Applies((await PolicyAsync(h, db, ct)).SystemAdministratorSelfApproval, actor.SystemAdministrator, true, false);

    /// <summary>Marks the running command as self-approved; the command pipeline records it after the commit.</summary>
    internal static void MarkSelfApproved(HttpContext h) => h.Items[SelfApprovedItem] = true;

    internal static bool WasSelfApproved(HttpContext h) => h.Items.TryGetValue(SelfApprovedItem, out var value) && value is true;

    /// <summary>After a committed command: the security event of a self-approval (the row itself carries SelfApproved).</summary>
    internal static async Task AuditCommittedAsync(HttpContext h, string auditAction, Guid? resource)
    {
        if (!WasSelfApproved(h)) return;
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, auditAction, SystemAdministratorSelfApproval.Outcome, resourceId: resource);
    }
}
