using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// USER-ADMIN-01 "Kullanıcılar ve yetkiler" (13.03 §9 paragraph:102-106). Runtime membership administration for the
// caller's tenant. The account itself stays in the IdP (issuer+subject only, no password, e-mail or name is stored).
public sealed record RoleBundleDto(string Code, Guid RoleId, string Locator, string[] Permissions, bool Grantable);
public sealed record PermissionOptionDto(string Code, string Module, bool DecisionAuthority, bool Delegable, bool Grantable);
public sealed record VesselOptionDto(Guid Id, string Code, string Name, string Kind);
public sealed record CompanyOptionDto(Guid Id, string Code, string Name);
public sealed record MembershipCatalogDto(RoleBundleDto[] Bundles, PermissionOptionDto[] Permissions, bool CanManage, bool CanSecuritySuspend,
    bool GrantorTenantWideRead, bool GrantorTenantWideManage, VesselOptionDto[] Vessels, CompanyOptionDto[] Companies, string[] DelegationReasons,
    string? TrustedIssuer, Guid ActorId);
// ManagedBy: Configuration (operator appsettings grant, break-glass/bootstrap source), Database (admin-provisioned grant) or None
// (persisted lifecycle row without any grant source: grants nothing).
public sealed record MembershipAccessSummaryDto(Guid Id, Guid AccountId, string Status, string StatusReason, string Source, string ManagedBy,
    string[] Bundles, int PermissionCount, bool TenantWideRead, bool TenantWideManage, int VesselGrantCount, bool Administrator, bool Self,
    DateTimeOffset StatusChangedAt, uint Version, long AccessRevision, int? GrantRevision,
    // USER-ADMIN-02: latest invitation of an admin-provisioned membership (Pending | Expired | Accepted | Revoked | Superseded).
    string? InvitationState = null, DateTimeOffset? InvitationExpiresAt = null, bool InvitationSubjectExpected = false,
    // USER-ADMIN-03: e-mail delivery of the latest invitation (QUEUED | SENT | FAILED | NOT_CONFIGURED | CANCELLED); null = no e-mail requested.
    string? InvitationDeliveryState = null,
    // UAT5-SCREENS-20261207: the person behind the account (AccountPersonLabels). Command results carry Unavailable; the reads resolve it.
    string? DisplayName = null, string NameState = AccountPersonLabels.Unavailable,
    // IDENTITY-ADOPT (PO 13.12.2026): the sign-in e-mail of the account's local credential, so an account without a linked person
    // is still recognisable. Only for callers who may read credentials (identity.account.read/manage, tenant-wide): the same
    // value GET /api/v1/identity/accounts/{id}/credential returns them; null otherwise and in command results.
    string? LoginEmail = null);
// SearchIncomplete: the name search read only the first NameScanCap person links of the tenant (UAT QA-003 review); more may match.
public sealed record MembershipAccessPageDto(MembershipAccessSummaryDto[] Items, int Offset, int Limit, bool HasMore, int Total, bool SearchIncomplete = false);
// GrantedBy: the granting account; null when the revision was written by a system actor (IDENTITY-ADOPT: the operator CLI).
public sealed record GrantRevisionDto(int Revision, string[] Bundles, string[] IndividualPermissions, int PermissionCount, bool TenantWideRead,
    bool TenantWideManage, Guid? ActiveCompanyId, int VesselGrantCount, Guid? GrantedBy, DateTimeOffset CreatedAt);
// EditBlockedReason: self_modification | configuration_managed | revoked | not_manager | null.
public sealed record MembershipAccessDto(MembershipAccessSummaryDto Membership, string[] IndividualPermissions, string[] Permissions,
    Guid? ActiveCompanyId, VesselGrant[] VesselGrants, bool Editable, string? EditBlockedReason, GrantRevisionDto[] History,
    // UAT5-SCREENS-20261207: labels of the accounts named in History (GrantedBy); null in command results.
    AccountPersonLabelDto[]? People = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MembershipVesselGrantCommand(Guid VesselId, bool CanEdit = false);
// USER-ADMIN-02: Subject is optional. When present it is the EXPECTED IdP subject: only that identity can accept the
// invitation. It never reserves the identity; the account binds only when its holder accepts.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MembershipCreateCommand(string? Issuer, string? Subject, string[]? Bundles, string[]? Permissions, bool? TenantWideRead,
    bool? TenantWideManage, Guid? ActiveCompanyId, MembershipVesselGrantCommand[]? VesselGrants,
    // USER-ADMIN-03: optional recipient for the invitation e-mail (outbox). Never returned, logged or audited.
    string? DeliveryEmail = null);
// ExpectedVersion is the current grant revision (optimistic concurrency).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MembershipGrantCommand(long? ExpectedVersion, string[]? Bundles, string[]? Permissions, bool? TenantWideRead,
    bool? TenantWideManage, Guid? ActiveCompanyId, MembershipVesselGrantCommand[]? VesselGrants);

public static partial class MembershipEndpoints
{
    // IDENTITY-ADOPT: room for up to MaximumPermissions (512) individual permissions of an adopted administrator grant.
    private const int GrantBodyLimit = 32768;
    private static readonly HashSet<string> Known = new(ActorResolver.KnownPermissions, StringComparer.Ordinal);

    private static void MapMembershipAdministration(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/memberships/catalog", Catalog).RequireAuthorization("DirectoryRead").WithName("GetMembershipCatalog")
            .WithSummary("Role bundles, the trusted permission allow-list grouped by module, tenant vessels/companies and what the caller may grant. Requires membership.read or membership.manage with tenant-wide scope.")
            .Produces<MembershipCatalogDto>().Produces(401).ProducesProblem(403).Produces(503);
        app.MapGet("/api/v1/memberships/access", AccessList).RequireAuthorization("DirectoryRead").WithName("ListMembershipAccess")
            .WithSummary("Tenant memberships with their grant source, bundles and scope. Filters: status, bundle, q (membership/account id prefix or exact IdP subject; subjects are never returned).")
            .Produces<MembershipAccessPageDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        app.MapGet("/api/v1/memberships/{id:guid}/access", AccessDetail).RequireAuthorization("DirectoryRead").WithName("GetMembershipAccess")
            .WithSummary("Effective grant, scope and immutable grant revision history of one membership.")
            .Produces<MembershipAccessDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Command(app.MapPost("/api/v1/memberships", (HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            CreateMembership(h)), "CreateMembership", "Invites a person to a database membership (USER-ADMIN-02, IDENTITY-LOCAL-01). The account belongs to the built-in issuer urn:poseidon:local (issuer may be omitted; subject is not supported). The membership starts Invited and grants nothing; it binds only when the holder accepts the single-use invitation token by setting a password (POST /api/v1/auth/invitation/accept) returned once in this response (expiry: the tenant's 54.01 account.invite_hours value, 1-168 hours, default 24). deliveryEmail is optional and queues the invitation e-mail in the same transaction (delivery state QUEUED, or NOT_CONFIGURED without a mail transport); the address is never returned, logged or audited. Invitation create and reissue share a technical limit per administrator (60 per 15 minutes); beyond it 429 request_limit with Retry-After. subject is optional and, when given, is the only identity allowed to accept; it reserves nothing. Role bundles and individual permissions are limited to the trusted allow-list and to the caller's own permissions (400 exceeds_grantor_authority). A subject present in the operator configuration, already bound in this tenant or with a pending invitation here returns 409 identity_unavailable.")
            .Accepts<MembershipCreateCommand>("application/json").Produces<MembershipInvitationIssueDto>().ProducesProblem(429);
        Command(app.MapPost("/api/v1/memberships/{id:guid}/grant", (Guid id, HttpContext h, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            UpdateGrant(h, id)), "UpdateMembershipGrant", "Appends a new immutable grant revision to an admin-provisioned membership. expectedVersion is the current grant revision (stale ⇒ 409 version_conflict). Own membership ⇒ 403 self_modification; configuration-managed ⇒ 409 configuration_managed; removing the last active administrator ⇒ 409 last_admin. Takes effect on the member's next request.")
            .Accepts<MembershipGrantCommand>("application/json").Produces<MembershipAccessDto>();
    }

    // Shadowed (QA N4): the operator configuration has an entry for this identity that is not this exact tenant/actor
    // binding. Configuration always governs the identity (ActorResolver), so a database grant on it never applies.
    private sealed record AccessRow(AccountMembership Membership, string Issuer, string? Subject, ProvisionedGrant? Grant, Membership? Config, bool Shadowed,
        MembershipInvitation? Invitation = null, InvitationDelivery? Delivery = null);

    private static async Task<AccessRow[]> AccessRows(PoseidonDbContext db, FederationSettings settings, Guid tenant, IQueryable<AccountMembership> query, CancellationToken ct)
    {
        var rows = await query.Join(db.UserAccounts.AsNoTracking(), m => m.AccountId, a => a.Id, (m, a) => new { m, a.Issuer, a.Subject })
            .ToArrayAsync(ct);
        var provisionedIds = rows.Where(r => r.m.Source == ProvisionedGrants.Source).Select(r => r.m.Id).ToArray();
        var grants = await ProvisionedGrants.LoadAsync(db, provisionedIds, ct);
        var invitations = provisionedIds.Length == 0 ? [] : (await db.MembershipInvitations.AsNoTracking().Where(i => provisionedIds.Contains(i.MembershipId)).ToArrayAsync(ct))
            .GroupBy(i => i.MembershipId).ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.CreatedAt).ThenBy(i => i.Id).First());
        var latestIds = invitations.Values.Select(i => i.Id).ToArray();
        var deliveries = latestIds.Length == 0 ? [] : (await db.InvitationDeliveries.AsNoTracking().Where(d => latestIds.Contains(d.InvitationId)).ToArrayAsync(ct))
            .ToDictionary(d => d.InvitationId);
        return rows.Select(r =>
        {
            var config = r.Subject == null ? [] : settings.Memberships.Where(c => c.Issuer == r.Issuer && c.Subject == r.Subject).ToArray();
            var exact = config.Length == 1 && config[0].TenantId == tenant && config[0].ActorId == r.m.AccountId ? config[0] : null;
            return new AccessRow(r.m, r.Issuer, r.Subject, grants.GetValueOrDefault(r.m.Id), exact, exact == null && config.Length > 0, invitations.GetValueOrDefault(r.m.Id),
                invitations.GetValueOrDefault(r.m.Id) is { } latest ? deliveries.GetValueOrDefault(latest.Id) : null);
        }).ToArray();
    }

    private static MembershipAccessSummaryDto Summary(AccessRow r, HashSet<Guid> admins, Guid self, DateTimeOffset now) =>
        InvitationSummary(SummaryCore(r, admins, self), r.Invitation, now) with { InvitationDeliveryState = r.Invitation == null ? null : r.Delivery?.State };

    private static MembershipAccessSummaryDto InvitationSummary(MembershipAccessSummaryDto summary, MembershipInvitation? invitation, DateTimeOffset now) =>
        invitation == null || MembershipInvitationPolicy.Parse(invitation.Status) is not { } status ? summary
            : summary with { InvitationState = MembershipInvitationPolicy.State(status, invitation.ExpiresAt, now), InvitationExpiresAt = invitation.ExpiresAt,
                InvitationSubjectExpected = invitation.ExpectedSubject != null };

    private static MembershipAccessSummaryDto SummaryCore(AccessRow r, HashSet<Guid> admins, Guid self)
    {
        var m = r.Membership;
        if (r.Config is { } c)
            return new(m.Id, m.AccountId, m.Status, m.StatusReason, m.Source, "Configuration", [], ActorResolver.ConfiguredPermissions(c).Length,
                c.TenantWideRead, c.TenantWideManage, (c.VesselGrants ?? []).Count(g => g.VesselId != Guid.Empty), admins.Contains(m.AccountId),
                m.AccountId == self, m.StatusChangedAt, m.Version, m.AccessRevision, null);
        // A shadowed identity is governed by an operator entry this tenant must not see: no grant values are shown.
        if (r.Shadowed)
            return new(m.Id, m.AccountId, m.Status, m.StatusReason, m.Source, "Configuration", [], 0, false, false, 0, false, m.AccountId == self,
                m.StatusChangedAt, m.Version, m.AccessRevision, null);
        if (r.Grant is { } g)
            return new(m.Id, m.AccountId, m.Status, m.StatusReason, m.Source, "Database", g.Bundles, ActorResolver.GrantPermissions(g).Length,
                g.TenantWideRead, g.TenantWideManage, g.VesselGrants.Length, admins.Contains(m.AccountId), m.AccountId == self,
                m.StatusChangedAt, m.Version, m.AccessRevision, g.Revision);
        return new(m.Id, m.AccountId, m.Status, m.StatusReason, m.Source, "None", [], 0, false, false, 0, false, m.AccountId == self,
            m.StatusChangedAt, m.Version, m.AccessRevision, null);
    }

    // names: the request of a read; null in command results (no personnel read inside a command transaction).
    private static async Task<MembershipAccessDto?> AccessView(PoseidonDbContext db, FederationSettings settings, TrustedActor actor, Guid id, CancellationToken ct,
        HttpContext? names = null)
    {
        var row = (await AccessRows(db, settings, actor.TenantId, db.AccountMemberships.AsNoTracking().Where(m => m.Id == id), ct)).SingleOrDefault();
        if (row == null) return null;
        var admins = await ActiveAdministrators(db, settings, actor.TenantId, ct);
        var summary = Summary(row, admins, actor.Id, db.Clock.GetUtcNow());
        var history = await db.MembershipGrantRevisions.AsNoTracking().Where(g => g.MembershipId == id).OrderByDescending(g => g.Revision).Take(100).ToArrayAsync(ct);
        var counts = await db.MembershipGrantVessels.AsNoTracking().Where(v => v.MembershipId == id).GroupBy(v => v.Revision)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var revisions = history.Select(g => new GrantRevisionDto(g.Revision, MembershipGrantPolicy.Split(g.Bundles), MembershipGrantPolicy.Split(g.IndividualPermissions),
            MembershipGrantPolicy.Split(g.Permissions).Length, g.TenantWideRead, g.TenantWideManage, g.ActiveCompanyId, counts.GetValueOrDefault(g.Revision),
            Guid.TryParseExact(g.GrantedBy, "D", out var by) && by != Guid.Empty ? by : null, g.CreatedAt)).ToArray();
        string? blocked = !CanManageMemberships(actor) ? "not_manager" : MembershipGrantPolicy.IsSelf(actor.Id, row.Membership.AccountId) ? MembershipGrantPolicy.SelfModification
            : row.Config != null ? MembershipGrantPolicy.ConfigurationManaged : row.Shadowed ? ConfigurationShadowed
            : row.Grant == null ? MembershipGrantPolicy.ConfigurationManaged : row.Membership.Status == "Revoked" ? "revoked" : null;
        string[] individual = [], permissions = [];
        Guid? company = null; VesselGrant[] vessels = [];
        if (row.Config is { } c)
        {
            permissions = [.. ActorResolver.ConfiguredPermissions(c).Order(StringComparer.Ordinal)];
            company = c.ActiveCompanyId is { } configured && configured != Guid.Empty ? configured : null;
            vessels = [.. (c.VesselGrants ?? []).Where(v => v.VesselId != Guid.Empty).OrderBy(v => v.VesselId)];
        }
        else if (!row.Shadowed && row.Grant is { } g)
        {
            individual = g.IndividualPermissions; permissions = [.. ActorResolver.GrantPermissions(g)];
            company = g.ActiveCompanyId; vessels = g.VesselGrants;
        }
        if (names == null) return new(summary, individual, permissions, company, vessels, blocked == null, blocked, revisions);
        var grantors = revisions.Select(r => r.GrantedBy).OfType<Guid>().ToArray();
        var labels = await AccountPersonLabels.ResolveAsync(names, db, actor, [summary.AccountId, .. grantors], ct);
        var own = labels.GetValueOrDefault(summary.AccountId);
        var emails = await LoginEmails(db, actor, [summary.AccountId], ct);
        return new(summary with { DisplayName = own?.DisplayName, NameState = own?.NameState ?? AccountPersonLabels.Unavailable,
                LoginEmail = emails.GetValueOrDefault(summary.AccountId) }, individual, permissions, company,
            vessels, blocked == null, blocked, revisions, [.. grantors.Distinct().Order().Select(x => labels[x])]);
    }

    // IDENTITY-ADOPT: sign-in e-mails of local credentials (tenant query filter) for callers who may read credentials; empty otherwise.
    internal static bool MayReadLoginEmail(TrustedActor a) => (a.TenantWideRead || a.TenantWideManage) &&
        (a.Permissions.Contains("identity.account.read") || a.Permissions.Contains("identity.account.manage"));

    private static async Task<Dictionary<Guid, string>> LoginEmails(PoseidonDbContext db, TrustedActor actor, Guid[] accounts, CancellationToken ct)
    {
        if (accounts.Length == 0 || !MayReadLoginEmail(actor)) return [];
        return await db.LocalCredentials.AsNoTracking().Where(c => accounts.Contains(c.AccountId))
            .Select(c => new { c.AccountId, c.Email }).ToDictionaryAsync(c => c.AccountId, c => c.Email, ct);
    }

    private static async Task<IResult> Catalog(HttpContext h, PoseidonDbContext db, FederationSettings settings, SecurityAudit audit)
    {
        var actor = Actor(h);
        if (!CanReadMemberships(actor)) { await audit.WriteAsync(h, "MembershipRead", "permission_denied"); return Problem(h, 403, "permission_denied"); }
        var own = actor.Permissions.ToHashSet(StringComparer.Ordinal);
        var bundles = MembershipRoleBundles.All.Select(b => { var p = b.Expand(ActorResolver.KnownPermissions); return new RoleBundleDto(b.Code, b.RoleId, b.Locator, p, p.All(own.Contains)); }).ToArray();
        var permissions = ActorResolver.KnownPermissions.Order(StringComparer.Ordinal).Select(p => new PermissionOptionDto(p, MembershipRoleBundles.Module(p),
            MembershipRoleBundles.IsDecisionAuthority(p), !DelegationPolicy.NonDelegable(p), own.Contains(p))).ToArray();
        var vessels = await db.Vessels.AsNoTracking().OrderBy(v => v.Code).Take(500)
            .Select(v => new VesselOptionDto(v.Id, v.Code, v.Name, v.Kind == VesselKind.Tug ? "Tug" : "Ship")).ToArrayAsync(h.RequestAborted);
        var companies = await db.Companies.AsNoTracking().OrderBy(c => c.Code).Take(500)
            .Select(c => new CompanyOptionDto(c.Id, c.Code, c.Name)).ToArrayAsync(h.RequestAborted);
        await audit.WriteAsync(h, "MembershipRead", "Success");
        return Results.Ok(new MembershipCatalogDto(bundles, permissions, CanManageMemberships(actor), CanSecuritySuspend(actor), actor.TenantWideRead,
            actor.TenantWideManage, vessels, companies, DelegationPolicy.ReasonCodes, Poseidon.Domain.LocalIdentityPolicy.LocalIssuer, actor.Id));
    }

    // QA-003: accounts whose linked person shows this reader a name containing the needle. Names are stored protected, so they are
    // compared after the same label rule as the list (HrEndpoints.Label); a restricted or unrecorded name never matches.
    // Review fix: only accounts with a membership of this tenant are read (tenant query filters), in a fixed order (account, person) so a
    // capped read is the same every time; the single-link rule of AccountPersonLabels.ResolveAsync applies (an account with two linked
    // people shows no name, so it is not found by one either). When more than NameScanCap links exist the read stops at the last whole
    // account and Incomplete tells the caller that more accounts may match.
    internal const int NameScanCap = 5000;
    internal static async Task<(Guid[] Accounts, bool Incomplete)> NameMatches(HttpContext h, PoseidonDbContext db, TrustedActor actor, string needle, CancellationToken ct)
    {
        if (!AccountPersonLabels.MayLink(actor)) return ([], false);
        var links = await db.HrPersonAccounts.AsNoTracking().Where(l => l.State == "Active" && db.AccountMemberships.Any(m => m.AccountId == l.AccountId))
            .OrderBy(l => l.AccountId).ThenBy(l => l.PersonId).Select(l => new { l.AccountId, l.PersonId }).Take(NameScanCap + 1).ToArrayAsync(ct);
        var incomplete = links.Length > NameScanCap;
        // The account cut by the cap may have more links than were read: it is left out rather than judged on part of its links.
        var scanned = incomplete ? links.Take(NameScanCap).Where(l => l.AccountId != links[NameScanCap].AccountId).ToArray() : links;
        var single = scanned.GroupBy(l => l.AccountId).Select(g => (Account: g.Key, People: g.Select(l => l.PersonId).Distinct().ToArray()))
            .Where(x => x.People.Length == 1).ToDictionary(x => x.Account, x => x.People[0]);
        if (single.Count == 0) return ([], incomplete);
        var people = single.Values.Distinct().ToArray();
        var matched = (await db.Persons.AsNoTracking().Where(p => people.Contains(p.Id)).ToArrayAsync(ct))
            .Where(p => HrEndpoints.Label(h, actor, p) is { NameState: AccountPersonLabels.Visible, DisplayName: { } name } && NameContains(name, needle)).Select(p => p.Id).ToHashSet();
        return ([.. single.Where(x => matched.Contains(x.Value)).Select(x => x.Key).OrderBy(x => x)], incomplete);
    }
    internal const int SearchMin = 2;
    internal static bool NameContains(string name, string needle) =>
        System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(name, needle, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;

    private static async Task<IResult> AccessList(HttpContext h, PoseidonDbContext db, FederationSettings settings, SecurityAudit audit,
        string? offset, string? limit, string? status, string? bundle, string? q)
    {
        var actor = Actor(h);
        if (!CanReadMemberships(actor)) { await audit.WriteAsync(h, "MembershipRead", "permission_denied"); return Problem(h, 403, "permission_denied"); }
        var skip = 0; var take = 25;
        var invalid = offset != null && (!int.TryParse(offset, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out skip) || skip > 100000) ||
            limit != null && (!int.TryParse(limit, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out take) || take is < 1 or > 100) ||
            status != null && MembershipLifecyclePolicy.Parse(status) == null || bundle != null && MembershipRoleBundles.Find(bundle) == null ||
            q != null && (q.Trim().Length < SearchMin || q.Trim().Length > 255 || q.Any(char.IsControl));
        if (invalid) { await audit.WriteAsync(h, "MembershipRead", "invalid_query"); return Problem(h, 400, "invalid_query"); }
        var query = db.AccountMemberships.AsNoTracking().Join(db.UserAccounts.AsNoTracking(), m => m.AccountId, a => a.Id, (m, a) => new { m, a });
        if (status != null) query = query.Where(x => x.m.Status == status);
        var searchIncomplete = false;
        if (q?.Trim() is { } needle)
        {
            // UAT QA-003 (29.12.2026): the search matched only the start of a membership or account id, so the name and e-mail shown in
            // the grid found nothing. It now matches what this reader may see: the sign-in e-mail or login name (readers of credentials,
            // as the e-mail column) and the visible person name (readers of person links, under the crew identity policy), plus the
            // exact IdP subject. Tenant query filters apply to every table; no id prefix is searched.
            var lowered = needle.ToLowerInvariant(); var byEmail = MayReadLoginEmail(actor);
            var (named, nameScanIncomplete) = await NameMatches(h, db, actor, needle, h.RequestAborted); searchIncomplete = nameScanIncomplete;
            query = query.Where(x => x.a.Subject == needle || db.MembershipInvitations.Any(i => i.MembershipId == x.m.Id && i.ExpectedSubject == needle) ||
                byEmail && db.LocalCredentials.Any(c => c.AccountId == x.m.AccountId && (c.Email.ToLower().Contains(lowered) || c.LoginName.ToLower().Contains(lowered))) ||
                named.Contains(x.m.AccountId));
        }
        if (bundle != null)
        {
            // Only governing database grants: AdminProvisioned, not shadowed by any operator entry, bundle in the LATEST revision.
            var configured = settings.Memberships.Select(c => c.Issuer + "\n" + c.Subject).Distinct().ToArray();
            var token = "," + bundle + ",";
            query = query.Where(x => x.m.Source == ProvisionedGrants.Source && (x.a.Subject == null || !configured.Contains(x.a.Issuer + "\n" + x.a.Subject)) &&
                db.MembershipGrantRevisions.Any(g => g.MembershipId == x.m.Id && ("," + g.Bundles + ",").Contains(token) &&
                    g.Revision == db.MembershipGrantRevisions.Where(r => r.MembershipId == x.m.Id).Max(r => r.Revision)));
        }
        var total = await query.CountAsync(h.RequestAborted);
        var ids = await query.OrderBy(x => x.m.AccountId).ThenBy(x => x.m.Id).Skip(skip).Take(take).Select(x => x.m.Id).ToArrayAsync(h.RequestAborted);
        var rows = (await AccessRows(db, settings, actor.TenantId, db.AccountMemberships.AsNoTracking().Where(m => ids.Contains(m.Id)), h.RequestAborted))
            .ToDictionary(r => r.Membership.Id);
        var admins = await ActiveAdministrators(db, settings, actor.TenantId, h.RequestAborted);
        var now = db.Clock.GetUtcNow();
        var summaries = ids.Where(rows.ContainsKey).Select(id => Summary(rows[id], admins, actor.Id, now)).ToArray();
        var labels = await AccountPersonLabels.ResolveAsync(h, db, actor, summaries.Select(x => x.AccountId), h.RequestAborted);
        var emails = await LoginEmails(db, actor, [.. summaries.Select(x => x.AccountId)], h.RequestAborted);
        var page = summaries.Select(x => labels.GetValueOrDefault(x.AccountId) is { } l ? x with { DisplayName = l.DisplayName, NameState = l.NameState } : x)
            .Select(x => x with { LoginEmail = emails.GetValueOrDefault(x.AccountId) }).ToArray();
        await audit.WriteAsync(h, "MembershipRead", "Success");
        return Results.Ok(new MembershipAccessPageDto(page, skip, take, total > skip + take, total, searchIncomplete));
    }

    private static async Task<IResult> AccessDetail(Guid id, HttpContext h, PoseidonDbContext db, FederationSettings settings, SecurityAudit audit)
    {
        var actor = Actor(h);
        if (!CanReadMemberships(actor)) { await audit.WriteAsync(h, "MembershipRead", "permission_denied", resourceId: id); return Problem(h, 403, "permission_denied"); }
        var view = await AccessView(db, settings, actor, id, h.RequestAborted, h);
        if (view == null) { await audit.WriteAsync(h, "MembershipRead", "resource_not_found", resourceId: id); return Problem(h, 404, "resource_not_found"); }
        await audit.WriteAsync(h, "MembershipRead", "Success", resourceId: id);
        return Results.Ok(view);
    }

    internal const string ConfigurationShadowed = "configuration_shadowed";

    // QA N9: the navigation destination needs explicit membership.read (manage-only callers keep the API routes).
    internal static bool ShowsUserAdministration(TrustedActor a) => CanReadMemberships(a) && a.Permissions.Contains("membership.read");

    // QA N2: the grantor's CURRENT authority, read inside the command's SERIALIZABLE transaction. A configured actor's
    // grant is the static operator source (its persisted lifecycle is fenced by Run); a provisioned actor's grant is
    // re-read from its latest revision, so a concurrent demotion either serializes before this read or aborts (40001,
    // classified by Run through PostgresFailure). Null ⇒ the caller no longer manages memberships.
    private static async Task<Grantor?> CurrentGrantor(PoseidonDbContext db, HttpContext h, TrustedActor actor, CancellationToken ct)
    {
        if (h.RequestServices.GetRequiredService<ActorResolver>().ProvisionedIdentityFor(h.User) == null)
            return new Grantor(actor.Id, actor.Permissions, actor.TenantWideRead, actor.TenantWideManage);
        var self = await db.AccountMemberships.AsNoTracking().Where(m => m.AccountId == actor.Id && m.Source == ProvisionedGrants.Source && m.Status == "Active")
            .Select(m => m.Id).Take(2).ToArrayAsync(ct);
        if (self.Length != 1 || (await ProvisionedGrants.LoadAsync(db, self, ct)).GetValueOrDefault(self[0]) is not { } grant) return null;
        var permissions = ActorResolver.GrantPermissions(grant);
        var fresh = new TrustedActor(actor.Id, actor.TenantId, permissions, grant.TenantWideRead, grant.TenantWideManage, grant.VesselGrants)
            { RoleContext = grant.RoleContext, ActiveCompanyId = grant.ActiveCompanyId };
        return CanManageMemberships(fresh) ? new Grantor(actor.Id, permissions, grant.TenantWideRead, grant.TenantWideManage) : null;
    }

    // SEC-HARDENING-20261225 (old AUTH-M02): the authority a membership holds or will hold once its invitation is accepted (latest
    // grant revision ∪ assigned published tenant roles ∪ active groups, the same union MembershipStateReader resolves) is within the
    // grantor's current authority. A membership without a grant revision grants nothing.
    private static async Task<bool> MembershipWithinGrantor(PoseidonDbContext db, Grantor grantor, Guid membership, CancellationToken ct)
    {
        if ((await ProvisionedGrants.LoadAsync(db, [membership], ct)).GetValueOrDefault(membership) is not { } grant) return true;
        var roles = await TenantRoleStorage.EffectivePermissionsAsync(db, membership, ct);
        var groups = await UserGroupStorage.EffectivePermissionsAsync(db, membership, ct);
        return MembershipGrantPolicy.WithinGrantor(ActorResolver.TrustedPermissions([.. ActorResolver.GrantPermissions(grant), .. roles, .. groups]),
            grant.TenantWideRead, grant.TenantWideManage, grantor);
    }

    // Validates the grant against the grantor's current authority and the tenant's real vessels/companies (tenant
    // filter ⇒ a foreign vessel or company id is unknown here).
    private static async Task<(GrantOutcome Outcome, Dictionary<string, string[]> Errors)> CheckGrant(PoseidonDbContext db, Grantor grantor,
        string[]? bundles, string[]? permissions, bool tenantWideRead, bool tenantWideManage, Guid? company, MembershipVesselGrantCommand[]? vessels, CancellationToken ct)
    {
        var requested = (vessels ?? []).Select(v => v == null ? new VesselAccess(Guid.Empty, false) : new VesselAccess(v.VesselId, v.CanEdit)).ToArray();
        var outcome = MembershipGrantPolicy.Validate(new GrantRequest(bundles, permissions, tenantWideRead, tenantWideManage, requested), grantor, Known);
        var errors = new Dictionary<string, string[]>(outcome.Errors, StringComparer.Ordinal);
        if (outcome.Vessels.Length > 0)
        {
            var ids = outcome.Vessels.Select(v => v.VesselId).ToArray();
            var found = await db.Vessels.AsNoTracking().Where(v => ids.Contains(v.Id)).CountAsync(ct);
            if (found != ids.Length) errors["vesselGrants"] = ["unknown_vessel"];
        }
        if (company == Guid.Empty) errors["activeCompanyId"] = ["invalid"];
        else if (company is { } c && !await db.Companies.AsNoTracking().AnyAsync(x => x.Id == c, ct)) errors["activeCompanyId"] = ["unknown_company"];
        return (outcome, errors);
    }

    private static void AddRevision(PoseidonDbContext db, TrustedActor actor, Guid membership, int revision, GrantOutcome outcome, bool tenantWideRead,
        bool tenantWideManage, Guid? company, DateTimeOffset now)
    {
        db.MembershipGrantRevisions.Add(new MembershipGrantRevision { TenantId = actor.TenantId, MembershipId = membership, Revision = revision,
            Bundles = MembershipGrantPolicy.Canonical(outcome.Bundles), IndividualPermissions = MembershipGrantPolicy.Canonical(outcome.IndividualPermissions),
            Permissions = MembershipGrantPolicy.Canonical(outcome.EffectivePermissions), TenantWideRead = tenantWideRead, TenantWideManage = tenantWideManage,
            ActiveCompanyId = company, GrantedBy = actor.Id.ToString("D"), CreatedAt = now });
        foreach (var v in outcome.Vessels)
            db.MembershipGrantVessels.Add(new MembershipGrantVessel { TenantId = actor.TenantId, MembershipId = membership, Revision = revision, VesselId = v.VesselId, CanEdit = v.CanEdit });
    }

    private static string Scope(IEnumerable<MembershipVesselGrantCommand>? vessels) =>
        string.Join(',', (vessels ?? []).Select(v => v == null ? "null" : v.VesselId.ToString("D") + (v.CanEdit ? ":e" : ":r")).Order(StringComparer.Ordinal));

    // IDENTITY-LOCAL-01: every new account belongs to the built-in issuer. issuer may be omitted or must be urn:poseidon:local.
    internal static bool ValidIssuer(string? issuer, FederationSettings settings) =>
        issuer == null || string.Equals(issuer, Poseidon.Domain.LocalIdentityPolicy.LocalIssuer, StringComparison.Ordinal);

    internal static bool ValidSubject(string? subject) => subject is { Length: > 0 and <= 255 } && subject.Trim() == subject && !subject.Any(char.IsControl);

    private static async Task<IResult> CreateMembership(HttpContext h)
    {
        var (prelude, failure) = await Begin(h, null, CanManageMemberships, GrantBodyLimit, issuesInvitation: true);
        if (prelude == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = Parse<MembershipCreateCommand>(prelude.Body);
        if (command == null) { await audit.WriteAsync(h, "MembershipCommand", "invalid_request"); return Problem(h, 400, "invalid_request"); }
        var actor = prelude.Actor;
        var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        var now = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        const string action = "MembershipCreate";
        bool read = command.TenantWideRead ?? false, manage = command.TenantWideManage ?? false;
        // N4 (INVITE-RATELIMIT-FOLLOWUPS): a keyed digest of the normalized recipient enters the fingerprint (never the
        // address), so the same key with another address is 409 idempotency_key_reused instead of a replay.
        var email = h.RequestServices.GetRequiredService<InvitationAddressFingerprint>().For(command.DeliveryEmail);
        var fingerprint = Fingerprint(new { action, command.Issuer, command.Subject, email, bundles = MembershipGrantPolicy.Canonical(command.Bundles ?? []),
            permissions = MembershipGrantPolicy.Canonical(command.Permissions ?? []), read, manage, command.ActiveCompanyId, scope = Scope(command.VesselGrants) });
        return await Run(h, null, async db =>
        {
            var receipt = await Receipt(db, actor, prelude.Key, action, fingerprint, h.RequestAborted);
            if (receipt.Found && !receipt.Matches) return (Problem(h, 409, "idempotency_key_reused"), "idempotency_key_reused");
            if (receipt.Found)
            {
                h.Response.Headers["Idempotency-Replayed"] = "true";
                var replayId = (await db.MembershipCommandReceipts.AsNoTracking().SingleAsync(r => r.ActorId == actor.Id && r.Key == prelude.Key, h.RequestAborted)).ResourceId;
                var replay = await AccessView(db, settings, actor, replayId, h.RequestAborted);
                // The token is never stored: a replay returns the membership without it (reissue for a new link).
                return replay == null ? (Problem(h, 409, "conflict_changed"), "conflict_changed") : (Results.Ok(new MembershipInvitationIssueDto(replay, null, null)), "Success");
            }
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!ValidIssuer(command.Issuer, settings)) errors["issuer"] = ["issuer_not_trusted"];
            // IDENTITY-LOCAL-01: the subject of a built-in account is its own id, assigned when the holder accepts; an expected
            // external subject no longer applies.
            if (command.Subject != null) errors["subject"] = ["not_supported"];
            if (command.DeliveryEmail != null && !InvitationDeliveryPolicy.ValidEmail(command.DeliveryEmail)) errors["deliveryEmail"] = ["invalid"];
            if (await CurrentGrantor(db, h, actor, h.RequestAborted) is not { } grantor) return (Problem(h, 409, "conflict_changed"), "conflict_changed");
            var (outcome, grantErrors) = await CheckGrant(db, grantor, command.Bundles, command.Permissions, read, manage, command.ActiveCompanyId, command.VesselGrants, h.RequestAborted);
            foreach (var (k, v) in grantErrors) errors[k] = v;
            if (errors.Count > 0) return (Problem(h, 400, "validation_failed", errors), "validation_failed");
            var account = Guid.NewGuid();
            var membership = MembershipIdFor(actor.TenantId, account);
            // The account has no subject until its holder accepts: it reserves no identity in any tenant.
            db.UserAccounts.Add(new UserAccount { TenantId = actor.TenantId, Id = account, Issuer = Poseidon.Domain.LocalIdentityPolicy.LocalIssuer, Subject = null,
                Source = ProvisionedGrants.Source, CreatedAt = now });
            db.AccountMemberships.Add(new AccountMembership { TenantId = actor.TenantId, Id = membership, AccountId = account, Status = "Invited",
                StatusReason = "AdminInvitation", StatusChangedAt = now, AccessRevision = 0, Source = ProvisionedGrants.Source, CreatedAt = now });
            AddRevision(db, actor, membership, 1, outcome, read, manage, command.ActiveCompanyId, now);
            var invitation = NewInvitation(actor.TenantId, membership, null, actor.Id.ToString("D"), now,
                await InvitationLifetime(db, h.RequestAborted), out var token);
            db.MembershipInvitations.Add(invitation);
            // Outbox row in the same audited transaction as the invitation.
            if (command.DeliveryEmail != null) db.InvitationDeliveries.Add(NewDelivery(h, invitation, command.DeliveryEmail, token, actor.Id.ToString("D"), now));
            await db.SaveChangesAsync(h.RequestAborted);
            AddReceipt(db, actor, prelude.Key, action, fingerprint, membership, now);
            await db.SaveChangesAsync(h.RequestAborted);
            return (Results.Ok(new MembershipInvitationIssueDto((await AccessView(db, settings, actor, membership, h.RequestAborted))!, token, invitation.ExpiresAt)), "Success");
        });
    }

    private static async Task<IResult> UpdateGrant(HttpContext h, Guid id)
    {
        var (prelude, failure) = await Begin(h, id, CanManageMemberships, GrantBodyLimit);
        if (prelude == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = Parse<MembershipGrantCommand>(prelude.Body);
        if (command == null) { await audit.WriteAsync(h, "MembershipCommand", "invalid_request", resourceId: id); return Problem(h, 400, "invalid_request"); }
        if (command.ExpectedVersion is null)
        {
            await audit.WriteAsync(h, "MembershipCommand", "validation_failed", resourceId: id);
            return Problem(h, 400, "validation_failed", new() { ["expectedVersion"] = ["required"] });
        }
        var actor = prelude.Actor;
        var settings = h.RequestServices.GetRequiredService<FederationSettings>();
        var now = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        const string action = "MembershipGrantUpdate";
        bool read = command.TenantWideRead ?? false, manage = command.TenantWideManage ?? false;
        var fingerprint = Fingerprint(new { action, id, command.ExpectedVersion, bundles = MembershipGrantPolicy.Canonical(command.Bundles ?? []),
            permissions = MembershipGrantPolicy.Canonical(command.Permissions ?? []), read, manage, command.ActiveCompanyId, scope = Scope(command.VesselGrants) });
        return await Run(h, id, async db =>
        {
            // Fresh object authorization precedes receipt reads (tenant filter ⇒ cross-tenant 404).
            var row = (await AccessRows(db, settings, actor.TenantId, db.AccountMemberships.AsNoTracking().Where(m => m.Id == id), h.RequestAborted)).SingleOrDefault();
            if (row == null) return (Problem(h, 404, "resource_not_found"), "resource_not_found");
            if (MembershipGrantPolicy.IsSelf(actor.Id, row.Membership.AccountId))
                return (Problem(h, 403, MembershipGrantPolicy.SelfModification), MembershipGrantPolicy.SelfModification);
            var receipt = await Receipt(db, actor, prelude.Key, action, fingerprint, h.RequestAborted);
            if (receipt.Found && !receipt.Matches) return (Problem(h, 409, "idempotency_key_reused"), "idempotency_key_reused");
            if (receipt.Found)
            {
                h.Response.Headers["Idempotency-Replayed"] = "true";
                return (Results.Ok(await AccessView(db, settings, actor, id, h.RequestAborted)), "Success");
            }
            if (row.Config != null || row.Shadowed || row.Grant == null || row.Membership.Source != ProvisionedGrants.Source)
                return (Problem(h, 409, MembershipGrantPolicy.ConfigurationManaged), MembershipGrantPolicy.ConfigurationManaged);
            if (row.Membership.Status == "Revoked") return (Problem(h, 409, "invalid_transition"), "invalid_transition");
            if (row.Grant.Revision != command.ExpectedVersion) return (Problem(h, 409, "version_conflict"), "version_conflict");
            if (await CurrentGrantor(db, h, actor, h.RequestAborted) is not { } grantor) return (Problem(h, 409, "conflict_changed"), "conflict_changed");
            var (outcome, errors) = await CheckGrant(db, grantor, command.Bundles, command.Permissions, read, manage, command.ActiveCompanyId, command.VesselGrants, h.RequestAborted);
            if (errors.Count > 0) return (Problem(h, 400, "validation_failed", errors), "validation_failed");
            // Last-admin guard (P5202-D04 predicate) counted inside the same SERIALIZABLE transaction.
            var admins = await ActiveAdministrators(db, settings, actor.TenantId, h.RequestAborted);
            if (!outcome.Administrator && MembershipLifecyclePolicy.IsLastActiveAdministrator(row.Membership.AccountId, admins))
                return (Problem(h, 409, MembershipLifecyclePolicy.LastAdmin), MembershipLifecyclePolicy.LastAdmin);
            // A concurrent append of the same revision violates the primary key ⇒ 409 lineage_conflict (Run).
            AddRevision(db, actor, id, row.Grant.Revision + 1, outcome, read, manage, command.ActiveCompanyId, now);
            await db.SaveChangesAsync(h.RequestAborted);
            AddReceipt(db, actor, prelude.Key, action, fingerprint, id, now);
            await db.SaveChangesAsync(h.RequestAborted);
            return (Results.Ok(await AccessView(db, settings, actor, id, h.RequestAborted)), "Success");
        });
    }
}
