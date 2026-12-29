using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// USER-ADMIN-01 / UA-AC-06..14. Actual host, antiforgery, idempotency and real PostgreSQL. Synthetic identities only:
// no IdP account, password or credential is created; the provisioned session binding is what the OIDC login stamps.
public sealed partial class DirectoryWorkspaceTests
{
    // Administrator A ("synthetic") additionally holds the read-only and tenant-admin bundle permissions, but not the
    // Master bundle (no daily.noon.write ...), so least-privilege refusals are observable.
    private static readonly string[] AdminExtra = ["workspace.search", "notification.read", "certificate.read", "equipment.read", "maintenance.read",
        "workorder.read", "defect.read", "daily.noon.read", "daily.deck.read", "daily.engine.read", "membership.read", "audit.read", "config.read",
        "config.draft", "system.health.read", "crew.read", "role.draft"];

    private WebApplicationFactory<Program> UserAdminHost() => MembershipHost().WithWebHostBuilder(b =>
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(AdminExtra.Select((p, i) =>
            new KeyValuePair<string, string?>($"Authentication:Oidc:Memberships:0:Permissions:{50 + i}", p)))));

    // accessRevision: the revision the login stamps; an accepted invitation is at access revision 1 (USER-ADMIN-02).
    // IDENTITY-LOCAL-01: an accepted account is bound to urn:poseidon:local with its own id as subject; the label is unused.
    private static async Task<HttpClient> Provisioned(WebApplicationFactory<Program> host, string label, Guid tenant, Guid account, long accessRevision = 1)
    {
        var client = host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Membership-Subject", account.ToString("D"));
        client.DefaultRequestHeaders.Add("X-Membership-Issuer", Poseidon.Domain.LocalIdentityPolicy.LocalIssuer);
        client.DefaultRequestHeaders.Add("X-Membership-Arv", accessRevision.ToString(System.Globalization.CultureInfo.InvariantCulture));
        client.DefaultRequestHeaders.Add("X-Membership-Provisioned", $"{tenant:D}/{account:D}");
        using var session = await client.GetAsync("/api/v1/auth/session", TestContext.Current.CancellationToken);
        if (session.IsSuccessStatusCode && (await session.Content.ReadFromJsonAsync<SessionDto>(TestContext.Current.CancellationToken))?.CsrfToken is { Length: > 0 } csrf)
            client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", csrf);
        return client;
    }

    private static object Grant(string[] bundles, bool read = true, bool manage = false, string[]? permissions = null, object[]? vessels = null, long expected = 1) =>
        new { expectedVersion = expected, bundles, permissions = permissions ?? [], tenantWideRead = read, tenantWideManage = manage, vesselGrants = vessels ?? [] };

    // IDENTITY-LOCAL-01: the label only names the person in the test; accounts belong to the built-in issuer and carry no
    // expected subject (the issuer may be omitted).
    private static object Create(string label, string[] bundles, bool read = true, bool manage = false, string[]? permissions = null, object[]? vessels = null, string? issuer = null) =>
        new { issuer, bundles, permissions = permissions ?? [], tenantWideRead = read, tenantWideManage = manage, vesselGrants = vessels ?? [] };

    // USER-ADMIN-02 / IDENTITY-LOCAL-01: a created membership is an invitation; its holder accepts it by setting a password,
    // after which the administrator's view is the accepted, Active membership.
    private async Task<MembershipAccessDto> Created(WebApplicationFactory<Program> host, HttpClient admin, object body)
    {
        var issued = await Invited(admin, body);
        using var accepted = await LocalAccept(host, issued.InvitationToken);
        Assert.True(accepted.StatusCode == HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync(Ct));
        return (await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{issued.Membership.Membership.Id}/access", Ct))!;
    }

    [Fact]
    [Trait("Requirement", "USER-ADMIN-01")]
    public async Task Admin_provisions_a_database_membership_that_governs_the_members_next_request()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        var tenant = seed.Tenants[0].Id;

        var catalog = (await admin.GetFromJsonAsync<MembershipCatalogDto>("/api/v1/memberships/catalog", Ct))!;
        Assert.True(catalog.CanManage);
        Assert.True(Assert.Single(catalog.Bundles, b => b.Code == "read-only").Grantable);
        Assert.False(Assert.Single(catalog.Bundles, b => b.Code == "master").Grantable);
        Assert.Equal(ActorResolver.KnownPermissions.Length, catalog.Permissions.Length);
        Assert.Contains(catalog.Vessels, v => v.Id == SeedVessel.Id);
        Assert.DoesNotContain(catalog.Vessels, v => seed.Vessels.Any(s => s.Id == v.Id && s.TenantId != tenant));

        // Least privilege, closed input and the trusted issuer are checked before anything is written.
        using (var wider = await Post(admin, "memberships", Create("provisioned-e", ["master"])))
        { Assert.Equal(HttpStatusCode.BadRequest, wider.StatusCode); Assert.Equal("exceeds_grantor_authority", await FieldError(wider, "bundles")); }
        using (var individual = await Post(admin, "memberships", Create("provisioned-e", ["read-only"], permissions: ["departure.decide"])))
            Assert.Equal("exceeds_grantor_authority", await FieldError(individual, "permissions"));
        using (var plain = await Post(admin, "memberships", Create("provisioned-e", ["read-only"], issuer: "http://directory-test.example")))
            Assert.Equal("issuer_not_trusted", await FieldError(plain, "issuer"));
        using (var foreign = await Post(admin, "memberships", Create("provisioned-e", ["read-only"], read: false,
            vessels: [new { vesselId = seed.Vessels.First(v => v.TenantId != tenant).Id, canEdit = false }])))
            Assert.Equal("unknown_vessel", await FieldError(foreign, "vesselGrants"));
        using (var unknownField = await Post(admin, "memberships", new { bundles = new[] { "read-only" }, tenantWideRead = true, password = "x" }))
            Assert.Equal(HttpStatusCode.BadRequest, unknownField.StatusCode);
        // IDENTITY-LOCAL-01: an external issuer or an expected subject is no longer accepted.
        using (var external = await Post(admin, "memberships", Create("provisioned-e", ["read-only"], issuer: MemberIssuer)))
            Assert.Equal("issuer_not_trusted", await FieldError(external, "issuer"));
        using (var expected = await Post(admin, "memberships", new { subject = "member-b", bundles = new[] { "read-only" }, permissions = Array.Empty<string>(),
            tenantWideRead = true, tenantWideManage = false, vesselGrants = Array.Empty<object>() }))
            Assert.Equal("not_supported", await FieldError(expected, "subject"));

        var key = Guid.NewGuid().ToString();
        using var created = await Post(admin, "memberships", Create("provisioned-e", ["read-only"]), key);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var text = await created.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("provisioned-e", text); Assert.DoesNotContain(MemberIssuer, text);
        var issued = (await created.Content.ReadFromJsonAsync<MembershipInvitationIssueDto>(Ct))!;
        var invited = issued.Membership;
        // USER-ADMIN-02: the membership starts Invited (grants nothing) with a single-use token shown only here.
        Assert.Equal(("Database", "AdminProvisioned", "Invited", 1, "Pending"), (invited.Membership.ManagedBy, invited.Membership.Source, invited.Membership.Status,
            invited.Membership.GrantRevision, invited.Membership.InvitationState));
        Assert.True(issued.InvitationToken is { Length: > 40 });
        Assert.Equal(["read-only"], invited.Membership.Bundles);
        Assert.False(invited.Membership.Administrator);
        using (var replay = await Post(admin, "memberships", Create("provisioned-e", ["read-only"]), key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
            var replayed = (await replay.Content.ReadFromJsonAsync<MembershipInvitationIssueDto>(Ct))!;
            Assert.Equal(invited.Membership.Id, replayed.Membership.Membership.Id);
            Assert.Null(replayed.InvitationToken); // The token is never stored.
        }
        var account = invited.Membership.AccountId;
        using (var early = await Provisioned(host, "provisioned-e", tenant, account))
            Assert.Equal(HttpStatusCode.Unauthorized, (await early.GetAsync("/api/v1/vessels", Ct)).StatusCode);
        using (var accept = await LocalAccept(host, issued.InvitationToken, "provisioned-e@example.invalid"))
            Assert.True(accept.StatusCode == HttpStatusCode.OK, await accept.Content.ReadAsStringAsync(Ct));
        var view = (await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{invited.Membership.Id}/access", Ct))!;
        Assert.Equal(("Active", "Accepted"), (view.Membership.Status, view.Membership.InvitationState));
        Assert.True(view.Editable);
        // The login (e-mail) is unique across the installation: a second invitation cannot reuse it.
        var second = await Invited(admin, Create("provisioned-e2", ["read-only"]));
        using (var reused = await LocalAccept(host, second.InvitationToken, "Provisioned-E@example.invalid"))
        { Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode); Assert.Equal("identity_unavailable", await MembershipCode(reused)); }

        // The provisioned session resolves to the database grant on its next request; without the binding nothing.
        using var member = await Provisioned(host, "provisioned-e", tenant, account);
        var fleet = (await member.GetFromJsonAsync<PageDto<VesselDto>>("/api/v1/vessels?limit=100", Ct))!;
        Assert.NotEmpty(fleet.Items);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/memberships/catalog", Ct)).StatusCode);
        using (var unbound = await Member(host, "provisioned-e"))
            Assert.Equal(HttpStatusCode.Forbidden, (await unbound.GetAsync("/api/v1/vessels", Ct)).StatusCode);
        using (var forged = await Provisioned(host, "provisioned-e", seed.Tenants[1].Id, account))
            Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync("/api/v1/vessels", Ct)).StatusCode);

        // A grant change appends revision 2 and narrows the very next request to the granted vessel.
        using (var stale = await Post(admin, $"memberships/{view.Membership.Id}/grant", Grant(["read-only"], expected: 0)))
        { Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await MembershipCode(stale)); }
        using (var narrowed = await Post(admin, $"memberships/{view.Membership.Id}/grant", Grant(["read-only"], read: false,
            vessels: [new { vesselId = SeedVessel.Id, canEdit = false }], expected: 1)))
        {
            Assert.Equal(HttpStatusCode.OK, narrowed.StatusCode);
            var after = (await narrowed.Content.ReadFromJsonAsync<MembershipAccessDto>(Ct))!;
            Assert.Equal(2, after.Membership.GrantRevision);
            Assert.Equal([2, 1], after.History.Select(h => h.Revision));
            Assert.Equal(SeedVessel.Id, Assert.Single(after.VesselGrants).VesselId);
        }
        var scoped = (await member.GetFromJsonAsync<PageDto<VesselDto>>("/api/v1/vessels?limit=100", Ct))!;
        Assert.Equal(SeedVessel.Id.ToString(), Assert.Single(scoped.Items).Id.ToString());
        using (var again = await Post(admin, $"memberships/{view.Membership.Id}/grant", Grant(["read-only"], expected: 1)))
            Assert.Equal("version_conflict", await MembershipCode(again));

        // Search by exact subject (the account id for a local account; never returned) and by bundle; status filter.
        var bySubject = (await admin.GetFromJsonAsync<MembershipAccessPageDto>($"/api/v1/memberships/access?q={account:D}", Ct))!;
        Assert.Equal(view.Membership.Id, Assert.Single(bySubject.Items).Id);
        var byBundle = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?bundle=read-only", Ct))!;
        Assert.Contains(byBundle.Items, x => x.Id == view.Membership.Id);
        var none = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?q=no-such-subject", Ct))!;
        Assert.Empty(none.Items); Assert.False(none.SearchIncomplete);
        // UAT QA-003 review: a search needs at least 2 characters.
        foreach (var shortQuery in new[] { "x", "%20x%20" }) Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/memberships/access?q=" + shortQuery, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/memberships/access?bundle=captain", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/memberships/access?limit=abc", Ct)).StatusCode);

        // Lifecycle through the existing exact transitions: suspension denies the provisioned session's next request.
        var lifecycle = await MembershipOf(admin, account);
        using (var suspend = await Post(admin, $"memberships/{lifecycle.Id}/suspend", new { expectedVersion = lifecycle.Version }))
            Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/v1/vessels", Ct)).StatusCode);

        await using var db = Db();
        Assert.Equal(2, await db.MembershipGrantRevisions.AsNoTracking().CountAsync(g => g.MembershipId == view.Membership.Id, Ct));
        Assert.Equal("AdminProvisioned", (await db.UserAccounts.AsNoTracking().SingleAsync(a => a.Id == account, Ct)).Source);
        var located = await host.Services.GetRequiredService<ProvisionedIdentityLocator>().FindAsync(Poseidon.Domain.LocalIdentityPolicy.LocalIssuer, account.ToString("D"), "test", Ct);
        Assert.Equal((tenant, account, true), (located!.TenantId, located.ActorId, located.Provisioned));
        Assert.Null(await host.Services.GetRequiredService<ProvisionedIdentityLocator>().FindAsync(MemberIssuer, "member-b", "test", Ct));
    }

    [Fact]
    [Trait("Requirement", "USER-ADMIN-01")]
    public async Task Self_modification_last_admin_configuration_source_and_tenant_isolation_are_enforced()
    {
        // IDENTITY-LOCAL-01: the tenant-admin bundle now carries the identity administration permissions; the grantor must
        // hold every one of them (least privilege), so administrator A is configured with the whole bundle here.
        await using var host = UserAdminHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(
            Poseidon.Domain.MembershipRoleBundles.Find("tenant-admin")!.Permissions.Select((permission, i) =>
                new KeyValuePair<string, string?>($"Authentication:Oidc:Memberships:0:Permissions:{300 + i}", permission)))));
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        var tenant = seed.Tenants[0].Id;
        var p = await Created(host, admin, Create("provisioned-admin", ["tenant-admin"], manage: true));
        Assert.True(p.Membership.Administrator);
        using var provisionedAdmin = await Provisioned(host, "provisioned-admin", tenant, p.Membership.AccountId);
        Assert.Equal(HttpStatusCode.OK, (await provisionedAdmin.GetAsync("/api/v1/memberships/catalog", Ct)).StatusCode);

        // No self-escalation or self-lockout through the grant.
        var own = (await provisionedAdmin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{p.Membership.Id}/access", Ct))!;
        Assert.False(own.Editable); Assert.Equal("self_modification", own.EditBlockedReason);
        using (var self = await Post(provisionedAdmin, $"memberships/{p.Membership.Id}/grant", Grant(["read-only"], expected: 1)))
        { Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode); Assert.Equal("self_modification", await MembershipCode(self)); }

        // The operator configuration keeps governing its own identities (bootstrap/break-glass source).
        var a = await MembershipOf(admin, actorId);
        using (var configManaged = await Post(provisionedAdmin, $"memberships/{a.Id}/grant", Grant(["read-only"], expected: 1)))
        { Assert.Equal(HttpStatusCode.Conflict, configManaged.StatusCode); Assert.Equal("configuration_managed", await MembershipCode(configManaged)); }
        var configView = (await provisionedAdmin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{a.Id}/access", Ct))!;
        Assert.Equal(("Configuration", "configuration_managed"), (configView.Membership.ManagedBy, configView.EditBlockedReason));

        // A provisioned administrator counts for the last-admin guard: once the configured admins are suspended it is
        // the last one and cannot be suspended voluntarily.
        var c = await MembershipOf(admin, adminC);
        using (var suspendC = await Post(admin, $"memberships/{c.Id}/suspend", new { expectedVersion = c.Version })) Assert.Equal(HttpStatusCode.OK, suspendC.StatusCode);
        using (var suspendA = await Post(provisionedAdmin, $"memberships/{a.Id}/suspend", new { expectedVersion = a.Version })) Assert.Equal(HttpStatusCode.OK, suspendA.StatusCode);
        var last = (await provisionedAdmin.GetFromJsonAsync<MembershipPageDto>("/api/v1/memberships?limit=100", Ct))!.Items.Single(x => x.Id == p.Membership.Id);
        Assert.True(last.Administrator);
        using (var lastAdmin = await Post(provisionedAdmin, $"memberships/{p.Membership.Id}/suspend", new { expectedVersion = last.Version }))
        { Assert.Equal(HttpStatusCode.Conflict, lastAdmin.StatusCode); Assert.Equal("last_admin", await MembershipCode(lastAdmin)); }

        // Tenant isolation: the other tenant's administrator sees nothing of this tenant and cannot write it.
        using var foreign = await Member(host, "other-tenant-admin");
        Assert.Equal(HttpStatusCode.NotFound, (await foreign.GetAsync($"/api/v1/memberships/{p.Membership.Id}/access", Ct)).StatusCode);
        using (var foreignGrant = await Post(foreign, $"memberships/{p.Membership.Id}/grant", Grant(["read-only"], expected: 1)))
            Assert.Equal(HttpStatusCode.NotFound, foreignGrant.StatusCode);
        Assert.DoesNotContain((await foreign.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?limit=100", Ct))!.Items, x => x.Id == p.Membership.Id);

        // Non-administrators: 403 on catalog, reads and writes; nothing is written.
        using var member = await Member(host, "member-b");
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/memberships/catalog", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/memberships/access", Ct)).StatusCode);
        using (var denied = await Post(member, "memberships", Create("provisioned-x", ["read-only"])))
        { Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode); Assert.Equal("permission_denied", await MembershipCode(denied)); }
        await using var db = Db();
        Assert.False(await db.UserAccounts.AsNoTracking().AnyAsync(x => x.Subject == "provisioned-x", Ct));
    }

    [Fact]
    [Trait("Requirement", "USER-ADMIN-01")]
    public async Task Delegation_from_a_provisioned_source_follows_its_current_grant()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        var tenant = seed.Tenants[0].Id;
        var source = await Created(host, admin, Create("provisioned-source", ["read-only"], permissions: ["crew.read"], read: false,
            vessels: [new { vesselId = SeedVessel.Id, canEdit = false }]));
        var b = await MembershipOf(admin, memberB);
        var now = DateTimeOffset.UtcNow;
        using (var wider = await Post(admin, $"memberships/{source.Membership.Id}/delegations", new { delegateMembershipId = b.Id, permissions = new[] { "crew.write" },
            validFrom = now, validUntil = now.AddDays(2), reasonCode = "PlannedAbsence", vesselScope = new[] { new { vesselId = SeedVessel.Id, canEdit = false } } }))
            Assert.Equal("exceeds_source_authority", await FieldError(wider, "permissions"));
        using (var created = await Post(admin, $"memberships/{source.Membership.Id}/delegations", new { delegateMembershipId = b.Id, permissions = new[] { "crew.read" },
            validFrom = now, validUntil = now.AddDays(2), reasonCode = "PlannedAbsence", vesselScope = new[] { new { vesselId = SeedVessel.Id, canEdit = false } } }))
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var member = await Member(host, "member-b");
        var current = (await member.GetFromJsonAsync<CurrentMembershipDto>("/api/v1/memberships/current", Ct))!;
        Assert.Equal(["crew.read"], Assert.Single(current.ReceivedDelegations).Permissions);
        // Removing crew.read from the source's grant removes the delegated permission at request time.
        using (var narrowed = await Post(admin, $"memberships/{source.Membership.Id}/grant", Grant(["read-only"], read: false,
            vessels: [new { vesselId = SeedVessel.Id, canEdit = false }], expected: 1)))
            Assert.Equal(HttpStatusCode.OK, narrowed.StatusCode);
        Assert.Empty((await member.GetFromJsonAsync<CurrentMembershipDto>("/api/v1/memberships/current", Ct))!.ReceivedDelegations);
    }

    // QA N5: filters, totals and paging are computed in the database over the whole tenant, not over a capped read.
    [Fact]
    [Trait("Requirement", "USER-ADMIN-01")]
    public async Task Access_list_filters_counts_and_pages_in_the_database_beyond_two_thousand_rows()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        var tenant = seed.Tenants[0].Id;
        const int synthetic = 2005;
        await using (var import = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        {
            for (var i = 0; i < synthetic; i++)
            {
                var account = Guid.NewGuid();
                import.UserAccounts.Add(new UserAccount { TenantId = tenant, Id = account, Issuer = AccountMembershipFixtures.SyntheticIssuer,
                    Subject = $"synthetic-bulk-{i:D5}", Source = "SyntheticUnverified", CreatedAt = DateTimeOffset.UnixEpoch });
                import.AccountMemberships.Add(new AccountMembership { TenantId = tenant, Id = Guid.NewGuid(), AccountId = account, Status = "Active",
                    StatusReason = "SyntheticFixture", StatusChangedAt = DateTimeOffset.UnixEpoch, AccessRevision = 0, Source = "SyntheticUnverified", CreatedAt = DateTimeOffset.UnixEpoch });
            }
            await import.SaveChangesAsync(Ct);
        }
        var created = new List<Guid>();
        foreach (var subject in new[] { "bulk-reader-1", "bulk-reader-2", "bulk-reader-3" })
            created.Add((await Created(host, admin, Create(subject, ["read-only"]))).Membership.Id);

        var all = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?limit=100", Ct))!;
        Assert.Equal(synthetic + 3, all.Total);
        Assert.Equal(100, all.Items.Length); Assert.True(all.HasMore);
        var tail = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?limit=100&offset=2000", Ct))!;
        Assert.Equal(8, tail.Items.Length); Assert.False(tail.HasMore);
        var first = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?bundle=read-only&limit=2", Ct))!;
        Assert.Equal((3, 2, true), (first.Total, first.Items.Length, first.HasMore));
        var second = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?bundle=read-only&limit=2&offset=2", Ct))!;
        Assert.Equal((3, 1, false), (second.Total, second.Items.Length, second.HasMore));
        Assert.Equal(created.Order(), first.Items.Concat(second.Items).Select(x => x.Id).Order());
        var bySubject = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?q=synthetic-bulk-02004", Ct))!;
        Assert.Equal(1, bySubject.Total);
        // UAT QA-003 (29.12.2026): an id prefix is no longer a search term; the name and the sign-in e-mail are.
        var byPrefix = (await admin.GetFromJsonAsync<MembershipAccessPageDto>($"/api/v1/memberships/access?q={created[0].ToString("D")[..13].ToUpperInvariant()}", Ct))!;
        Assert.DoesNotContain(byPrefix.Items, x => x.Id == created[0]);
        Assert.Equal(0, (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?status=Suspended&limit=1", Ct))!.Total);
    }

    // QA N4: an operator entry for a provisioned identity (other tenant/actor) shadows the database grant: the screen
    // shows configuration governance without leaking that entry, grant edits are refused and the session gets no grant.
    [Fact]
    [Trait("Requirement", "USER-ADMIN-01")]
    public async Task A_configuration_entry_shadows_a_provisioned_grant_which_becomes_read_only()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        var tenant = seed.Tenants[0].Id;
        var view = await Created(host, admin, Create("provisioned-shadow", ["read-only"]));
        using var member = await Provisioned(host, "provisioned-shadow", tenant, view.Membership.AccountId);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/v1/vessels", Ct)).StatusCode);
        var settings = host.Services.GetRequiredService<FederationSettings>();
        var original = settings.Memberships[4]; // other-tenant-admin: different tenant and actor id.
        // IDENTITY-LOCAL-01: an accepted local account is the identity (urn:poseidon:local, account id); an operator entry for it
        // names that issuer and subject (LocalAccountAuthority), not the label the test gave the person.
        settings.Memberships[4] = original with { Issuer = Poseidon.Domain.LocalIdentityPolicy.LocalIssuer, Subject = view.Membership.AccountId.ToString("D") };
        try
        {
            var shadowed = (await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{view.Membership.Id}/access", Ct))!;
            Assert.Equal(("Configuration", "configuration_shadowed", false), (shadowed.Membership.ManagedBy, shadowed.EditBlockedReason, shadowed.Editable));
            Assert.Equal((0, (int?)null), (shadowed.Membership.PermissionCount, shadowed.Membership.GrantRevision));
            Assert.Empty(shadowed.Permissions); Assert.Empty(shadowed.Membership.Bundles);
            using (var edit = await Post(admin, $"memberships/{view.Membership.Id}/grant", Grant(["read-only"], expected: 1)))
            { Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode); Assert.Equal("configuration_managed", await MembershipCode(edit)); }
            Assert.DoesNotContain((await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?bundle=read-only&limit=100", Ct))!.Items,
                x => x.Id == view.Membership.Id);
            // Configuration governs the identity entirely: it resolves to the configured actor/tenant, never to the DB grant.
            var current = (await member.GetFromJsonAsync<CurrentMembershipDto>("/api/v1/memberships/current", Ct))!;
            Assert.Equal((otherTenantAdmin, seed.Tenants[1].Id), (current.ActorId, current.TenantId));
        }
        finally { settings.Memberships[4] = original; }
        Assert.Equal("Database", (await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{view.Membership.Id}/access", Ct))!.Membership.ManagedBy);
    }

    // An invited person decides like a configured one: the accepted invitation is the proof. Without it, or with a second operator entry
    // for the same person, the same permission decides nothing. Suspending the membership ends the session.
    [Fact]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    public async Task A_person_who_accepted_an_invitation_can_decide_and_every_unproven_or_double_identity_cannot()
    {
        await using var host = UserAdminHost(); var tenant = seed.Tenants[0].Id; var settings = host.Services.GetRequiredService<FederationSettings>();
        string[] risk = ["hse.risk.read", "hse.risk_method.write", "hse.risk_method.publish"];
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Union(risk)] };
        using var admin = await Member(host, "synthetic"); const string why = "FICTIONAL recorded reason";
        async Task<RiskMethodDto> Draft(string code) { using var r = await Post(admin, "hse/risk-methods", new RiskMethodCreateCommand(Guid.NewGuid(), RiskMatrix() with { Code = code })); Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await r.Content.ReadFromJsonAsync<RiskMethodDto>(Ct))!; }
        RiskMethodDto first = await Draft("FICTIONAL-INV-1"), second = await Draft("FICTIONAL-INV-2");
        var view = await Created(host, admin, Create("provisioned-decider", ["read-only"], permissions: ["hse.risk.read", "hse.risk_method.publish"])); var account = view.Membership.AccountId;
        using var member = await Provisioned(host, "provisioned-decider", tenant, account);
        async Task<bool> Offered(RiskMethodDto m) => (await member.GetFromJsonAsync<RiskMethodListDto>("/api/v1/hse/risk-methods", Ct))!.Items.Single(x => x.Id == m.Id).CanPublish;
        Task<HttpResponseMessage> Publish(RiskMethodDto m) => Post(member, $"hse/risk-methods/{m.Id}/publish", new RiskMethodPublishCommand(m.Version, m.Hash, why));
        async Task Refused() { Assert.False(await Offered(second)); using var r = await Publish(second); await AssertCode(r, HttpStatusCode.Forbidden, "permission_denied"); }

        Assert.True(await Offered(first)); using (var published = await Publish(first)) {
            Assert.Equal(HttpStatusCode.OK, published.StatusCode); Assert.Equal(("PUBLISHED", account), await published.Content.ReadFromJsonAsync<RiskMethodDto>(Ct) is { } m ? (m.Status, m.PublishedBy!.Value) : default);
        }
        // An operator entry for the same account under another identity: two kinds of membership, whatever the entry says.
        var original = settings.Memberships[4];
        foreach (var kind in new[] { "Human", "AI", "Service" }) {
            settings.Memberships[4] = original with { ActorId = account, TenantId = tenant, ActorKind = kind }; try { await Refused(); } finally { settings.Memberships[4] = original; }
        }
        Assert.True(await Offered(second));
        // An account from before the invitation flow has no accepted invitation. Arrangement in the test database only.
        await using (var db = Db()) Assert.Equal(1, await db.MembershipInvitations.Where(i => i.MembershipId == view.Membership.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.Status, "Superseded"), Ct));
        await Refused();
        await using (var db = Db()) {
            await db.MembershipInvitations.Where(i => i.MembershipId == view.Membership.Id).ExecuteUpdateAsync(u => u.SetProperty(i => i.Status, "Accepted"), Ct);
            Assert.True(await Offered(second)); await db.AccountMemberships.Where(m => m.Id == view.Membership.Id).ExecuteUpdateAsync(u => u.SetProperty(m => m.Status, "Suspended"), Ct);
        }
        using (var suspended = await Publish(second)) Assert.Equal(HttpStatusCode.Unauthorized, suspended.StatusCode);
        await using var check = Db(); Assert.Equal("DRAFT", (await check.RiskMethods.SingleAsync(m => m.Id == second.Id, Ct)).Status);
    }

    // QA N9: the user-admin destination is projected only with explicit membership.read and tenant-wide scope.
    [Fact]
    [Trait("Requirement", "USER-ADMIN-01")]
    public async Task User_admin_destination_needs_membership_read()
    {
        await using var host = UserAdminHost();
        async Task<bool> Has(string subject)
        {
            using var client = await Member(host, subject);
            var body = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/v1/workspace", Ct);
            return body.GetProperty("destinations").EnumerateArray().Any(d => d.GetProperty("key").GetString() == "user-admin" &&
                d.GetProperty("href").GetString() == "/app/user-admin");
        }
        Assert.True(await Has("synthetic"));   // membership.read + membership.manage, tenant-wide manage.
        Assert.False(await Has("admin-c"));    // membership.manage only.
        Assert.False(await Has("member-b"));   // no membership permission.
    }

    // UAT5-SCREENS-20261207 (PO 021): the member list names the person behind an account only for a reader of personnel links
    // (hr.employment.read + crew.read); everybody else reads Restricted, and an account without a person link reads NotLinked.
    // The account id is never sent as a name.
    [Fact]
    [Trait("Requirement", "UAT5-SCREENS-USER-NAMES")]
    public async Task Member_list_names_the_person_only_for_readers_of_personnel_links()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin); // The member list reads persisted memberships; the operator entries are imported first.
        var before = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?limit=100", Ct))!;
        Assert.NotEmpty(before.Items);
        Assert.All(before.Items, m => { Assert.Null(m.DisplayName); Assert.Equal("Restricted", m.NameState); });

        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions, "hr.employment.read"] };
        // One listed account gets an approved, active person link (synthetic person of the seed tenant without another active link).
        var target = before.Items[0];
        await using (var db = Db())
        {
            var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow;
            var linked = db.HrPersonAccounts.AsNoTracking().Where(x => x.State == "Proposed" || x.State == "Active");
            Assert.False(await linked.AnyAsync(x => x.AccountId == target.AccountId, Ct));
            var person = await db.Persons.AsNoTracking().Where(p => p.TenantId == tenant && !linked.Select(x => x.PersonId).Contains(p.Id)).OrderBy(p => p.Id).Select(p => p.Id).FirstAsync(Ct);
            var employment = Guid.NewGuid();
            db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SYN-" + employment.ToString("N")[..8],
                EmploymentType = "Employee", StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
            db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId,
                AccountId = target.AccountId, State = "Active", Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now });
            await db.SaveChangesAsync(Ct);
        }
        var after = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?limit=100", Ct))!;
        var named = Assert.Single(after.Items, m => m.Id == target.Id);
        Assert.Contains(named.NameState, new[] { "Visible", "NotRecorded", "Restricted", "Unavailable" });
        Assert.Equal(named.NameState == "Visible", named.DisplayName != null);
        Assert.All(after.Items.Where(m => m.Id != target.Id), m => Assert.Contains(m.NameState, new[] { "NotLinked", "Visible", "NotRecorded", "Restricted", "Unavailable" }));
        Assert.All(after.Items, m => Assert.NotEqual(m.AccountId.ToString(), m.DisplayName, StringComparer.OrdinalIgnoreCase));

        // The detail read resolves the same label and labels the grantors of its history; command results leave it unresolved.
        var detail = (await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{target.Id}/access", Ct))!;
        Assert.Equal(named.NameState, detail.Membership.NameState);
        Assert.NotNull(detail.People);
        Assert.All(detail.History.Where(r => r.GrantedBy != null), r => Assert.Contains(detail.People!, p => p.AccountId == r.GrantedBy));
    }

    // UAT5-SCREENS-20261207 (PO T20/T28/T34): the shared account label read discloses nothing without personnel-link rights,
    // refuses an open-ended or malformed query and answers one label per distinct id.
    [Fact]
    [Trait("Requirement", "UAT5-SCREENS-USER-NAMES")]
    public async Task Account_label_read_is_bounded_and_restricted_without_personnel_rights()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin); // A known account id comes from the persisted member list.
        var unknown = Guid.NewGuid();
        var page = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access", Ct))!;
        var known = page.Items[0].AccountId;
        var labels = (await admin.GetFromJsonAsync<AccountPersonLabelListDto>($"/api/v1/people/accounts?id={known:D}&id={unknown:D}&id={known:D}", Ct))!;
        Assert.Equal(2, labels.Items.Length);
        Assert.All(labels.Items, l => { Assert.Null(l.DisplayName); Assert.Equal("Restricted", l.NameState); });
        foreach (var bad in new[] { "", "?id=not-a-guid", $"?id={Guid.Empty:D}", $"?id={known:D}&tenant={Guid.NewGuid():D}",
            "?" + string.Join("&", Enumerable.Range(0, 51).Select(_ => $"id={Guid.NewGuid():D}")) })
        {
            using var refused = await admin.GetAsync("/api/v1/people/accounts" + bad, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions, "hr.employment.read"] };
        var linked = (await admin.GetFromJsonAsync<AccountPersonLabelListDto>($"/api/v1/people/accounts?id={unknown:D}", Ct))!;
        Assert.Equal("NotLinked", Assert.Single(linked.Items).NameState);
    }

    // IDENTITY-ADOPT (PO 13.12.2026): an account without a linked person is recognisable by its sign-in e-mail, but only for a
    // caller who may read credentials anyway (identity.account.read/manage, tenant-wide); everyone else gets null.
    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Member_list_shows_the_login_email_only_to_credential_readers()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        var email = $"fictional-{Guid.NewGuid():N}@example.invalid";
        var issued = await Invited(admin, Create("login-email", ["read-only"]));
        using (var accepted = await LocalAccept(host, issued.InvitationToken, email))
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var id = issued.Membership.Membership.Id;
        var hidden = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?limit=100", Ct))!;
        Assert.All(hidden.Items, x => Assert.Null(x.LoginEmail));
        Assert.Null((await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{id}/access", Ct))!.Membership.LoginEmail);

        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions, "identity.account.read"] };
        var shown = (await admin.GetFromJsonAsync<MembershipAccessPageDto>("/api/v1/memberships/access?limit=100", Ct))!;
        Assert.Equal(email, Assert.Single(shown.Items, x => x.Id == id).LoginEmail);
        var detail = (await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{id}/access", Ct))!;
        Assert.Equal(email, detail.Membership.LoginEmail);
        // The grant revision written by the inviting administrator names that account.
        Assert.All(detail.History, r => Assert.NotNull(r.GrantedBy));
    }
    // IDENTITY-ADOPT follow-up 2: the people of the tenant (pickers, re-validation of recorded acts) include a screen-managed person
    // from its database grant while it is active, and drop it once it is suspended. DEFERRED locally (PostgreSQL); CI runs it.
    [Fact]
    public async Task Tenant_people_list_an_active_screen_managed_person_and_drop_it_when_suspended()
    {
        await using var host = UserAdminHost();
        using var admin = await Member(host, "synthetic");
        var issued = await Invited(admin, Create("tenant-people", ["read-only"]));
        using (var accepted = await LocalAccept(host, issued.InvitationToken, $"fictional-{Guid.NewGuid():N}@example.invalid"))
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var settings = host.Services.GetRequiredService<FederationSettings>();
        var tenant = settings.Memberships[0].TenantId;
        var membership = issued.Membership.Membership.Id;
        await using (var db = Db())
        {
            var account = await db.AccountMemberships.AsNoTracking().Where(m => m.Id == membership).Select(m => m.AccountId).SingleAsync(Ct);
            var person = Assert.Single(settings.People(tenant), m => m.ActorId == account);
            Assert.Equal(("Human", Poseidon.Domain.MembershipRoleBundles.Find("read-only")!.RoleId.ToString("D")), (person.ActorKind, Assert.Single(person.RoleReferences!)));
            Assert.Contains("directory.read", person.Permissions);
            Assert.DoesNotContain(settings.People(Guid.NewGuid()), m => m.ActorId == account);

            var lifecycle = await MembershipOf(admin, account);
            using (var suspend = await Post(admin, $"memberships/{lifecycle.Id}/suspend", new { expectedVersion = lifecycle.Version }))
                Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
            Assert.DoesNotContain(settings.People(tenant), m => m.ActorId == account);
        }
    }
}
