using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-ADOPT follow-up 2 (13.12.2026): every list of "people of this company" (owner pickers, reviewers, workflow people,
// safety event people, ...) and every re-validation of a recorded act used to read the operator configuration only, so a
// person managed on the screen was missing from the pickers and its earlier acts stopped being current. FederationSettings.People
// is the one source for both:
//
// - the operator memberships of the tenant, exactly as before (their behaviour is unchanged);
// - plus every database-managed person of the tenant whose single membership is Active, was provisioned on the screen (or adopted),
//   came with an accepted invitation (HumanMembership: the database holds human accounts only) and is not also an operator entry.
//   Its entry is built from its current grant the way ActorResolver resolves the person: the grant snapshot plus the current
//   system administrator expansion (GrantPermissions) plus the published tenant-role and user-group permissions, through the
//   trusted allow-list; scope, vessels and company from the grant; role references = the bundle role ids (its role context);
//   ActorKind Human; and the duties of its appointments overlay, if any.
//
// A suspended, revoked, conflicting or unaccepted membership is absent, so a picker does not offer it and a recorded act of it is
// no longer current. The list is read once per request (cached in HttpContext.Items) through a dedicated read-only, tenant-bound
// context; without a request (background workers) it is read per call. Nothing is written.
/// <summary>Where FederationSettings.People reads the database-managed people of a tenant (a seam for unit tests).</summary>
public interface ITenantPeopleSource
{
    Membership[] Load(FederationSettings settings, Guid tenant);
}

public sealed class TenantPeopleSource(IConfiguration configuration, IHostEnvironment environment, IHttpContextAccessor? http = null) : ITenantPeopleSource
{
    private const string ItemPrefix = "Poseidon.TenantPeople:";
    private const int Limit = 2000;

    public Membership[] Load(FederationSettings settings, Guid tenant)
    {
        if (tenant == Guid.Empty) return [];
        var h = http?.HttpContext;
        var key = ItemPrefix + tenant.ToString("N");
        if (h?.Items[key] is Membership[] cached) return cached;
        // The callers are synchronous; ASP.NET Core has no synchronization context, and Task.Run keeps it that way for any caller.
        var result = Task.Run(() => ReadAsync(settings, tenant, h?.TraceIdentifier ?? "people-directory", h?.RequestAborted ?? default)).GetAwaiter().GetResult();
        if (h != null) h.Items[key] = result;
        return result;
    }

    private async Task<Membership[]> ReadAsync(FederationSettings settings, Guid tenant, string correlationId, CancellationToken ct)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        if (string.IsNullOrWhiteSpace(connection)) return [];
        await using var db = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options,
            tenant, new ActorContext("system:membership-resolver", "System", correlationId, Source: "MembershipResolver"));
        var rows = await db.AccountMemberships.AsNoTracking().Where(m => m.TenantId == tenant && m.Source == ProvisionedGrants.Source && m.Status == "Active" &&
                !db.AccountMemberships.Any(o => o.AccountId == m.AccountId && o.Id != m.Id) && db.MembershipInvitations.Any(i => i.MembershipId == m.Id && i.Status == "Accepted"))
            .Join(db.UserAccounts.AsNoTracking().Where(u => u.Source == ProvisionedGrants.Source), m => m.AccountId, u => u.Id, (m, u) => new { m.Id, m.AccountId, u.Issuer, u.Subject })
            .OrderBy(x => x.AccountId).Take(Limit).ToArrayAsync(ct);
        rows = [.. rows.Where(r => r.Subject != null && !TenantPeople.Configured(settings, tenant, r.AccountId, r.Issuer, r.Subject))];
        var grants = await ProvisionedGrants.LoadAsync(db, [.. rows.Select(r => r.Id)], ct);
        var result = new List<Membership>(rows.Length);
        foreach (var r in rows)
        {
            if (grants.GetValueOrDefault(r.Id) is not { } grant) continue;
            var roles = await TenantRoleStorage.EffectivePermissionsAsync(db, r.Id, ct);
            var groups = await UserGroupStorage.EffectivePermissionsAsync(db, r.Id, ct);
            if (TenantPeople.Entry(r.Issuer, r.Subject!, r.AccountId, tenant, grant, [.. roles, .. groups], TenantPeople.Overlay(settings, tenant, r.AccountId)) is { } entry)
                result.Add(entry);
        }
        return [.. result];
    }
}

public static class TenantPeople
{
    /// <summary>True when the operator configuration lists this actor or identity: the configuration governs it, never the database.</summary>
    public static bool Configured(FederationSettings settings, Guid tenant, Guid actor, string issuer, string? subject) =>
        settings.Memberships.Any(m => m.TenantId == tenant && m.ActorId == actor || m.Issuer == issuer && m.Subject == subject);

    /// <summary>The appointments overlay of this person, when exactly one exists.</summary>
    public static AppointmentOverlay? Overlay(FederationSettings settings, Guid tenant, Guid actor)
    {
        var matches = (settings.AppointmentOverlays ?? []).Where(o => o != null && o.TenantId == tenant && o.ActorId == actor).Take(2).ToArray();
        return matches.Length == 1 && string.Equals(matches[0].ActorKind, "Human", StringComparison.Ordinal) ? matches[0] : null;
    }

    /// <summary>The people entry of a database-managed person, resolved like ActorResolver resolves its session (null without a role).</summary>
    public static Membership? Entry(string issuer, string subject, Guid account, Guid tenant, ProvisionedGrant grant, string[] rolePermissions, AppointmentOverlay? overlay)
    {
        if (account == Guid.Empty || tenant == Guid.Empty || grant.RoleContext is not { } roleContext) return null;
        var duties = overlay?.TenantId == tenant && overlay.ActorId == account ? overlay.AsAppointee() : null;
        return new Membership(issuer, subject, account, tenant,
            ActorResolver.TrustedPermissions([.. ActorResolver.GrantPermissions(grant), .. rolePermissions ?? []]), grant.TenantWideRead, grant.TenantWideManage,
            [.. grant.VesselGrants.Where(g => g.VesselId != Guid.Empty)])
        {
            RoleReferences = roleContext.Split(','),
            ActiveCompanyId = grant.ActiveCompanyId,
            ActorKind = "Human",
            TugOperationsAuthorities = duties?.TugOperationsAuthorities ?? [],
            HumanAuthorities = duties?.HumanAuthorities ?? [],
            DailyReviewAuthorities = duties?.DailyReviewAuthorities ?? [],
            CertificateAssertionAuthorities = duties?.CertificateAssertionAuthorities ?? [],
            RegulatoryAuthorities = duties?.RegulatoryAuthorities ?? [],
            HumanTraceReaders = duties?.HumanTraceReaders ?? [],
            CrewCatalogAuthorities = duties?.CrewCatalogAuthorities ?? [],
            CrewAuthorities = duties?.CrewAuthorities ?? [],
            DepartureAuthorities = duties?.DepartureAuthorities ?? [],
            ShipOperationsAuthorities = duties?.ShipOperationsAuthorities ?? [],
            DataOwnerAuthorities = duties?.DataOwnerAuthorities ?? [],
            RegulatoryReviewerAuthorities = duties?.RegulatoryReviewerAuthorities ?? [],
            PilotGateAuthorities = duties?.PilotGateAuthorities ?? []
        };
    }

    /// <summary>One identity binding for this entry: the issuer+subject pair is listed at most once among the operator memberships
    /// (a database entry is never also listed there, and the database keeps issuer+subject unique).</summary>
    public static bool UniqueIdentity(FederationSettings settings, Membership m) =>
        settings.Memberships.Count(x => x.Issuer == m.Issuer && x.Subject == m.Subject) <= 1;

    /// <summary>The identity of an entry is one POSEIDON trusts: the configured issuer or, since IDENTITY-LOCAL-01 (POSEIDON is its own
    /// identity provider and Authentication:Oidc:Issuer is a legacy key), the built-in local issuer; a subject; one binding.</summary>
    public static bool TrustedIdentity(FederationSettings settings, Membership m) =>
        (m.Issuer == settings.Issuer || m.Issuer == LocalIdentityPolicy.LocalIssuer) && !string.IsNullOrWhiteSpace(m.Subject) && UniqueIdentity(settings, m);
}
