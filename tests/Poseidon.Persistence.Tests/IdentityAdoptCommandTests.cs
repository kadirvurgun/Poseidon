using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

// IDENTITY-ADOPT (PO 13.12.2026): 'identity adopt-configured' input parsing and the guard on the one allowed source change.
[Trait("Category", "Unit")]
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class IdentityAdoptCommandTests
{
    internal const string TenantText = "10000000-0000-0000-0000-000000000001";
    internal static readonly Guid Tenant = Guid.Parse(TenantText);

    internal static object Member(Guid actor, string[] permissions, bool manage, string kind = "Human", object? extra = null, string? subject = null,
        bool systemAdministrator = false) => new Dictionary<string, object?>
    {
        ["Issuer"] = "urn:poseidon:local", ["Subject"] = subject ?? actor.ToString("D"), ["ActorId"] = actor.ToString("D"), ["TenantId"] = TenantText,
        ["Permissions"] = permissions, ["TenantWideRead"] = true, ["TenantWideManage"] = manage, ["VesselGrants"] = Array.Empty<object>(),
        ["RoleReferences"] = new[] { "6a2f0e4c-5d1b-5f37-9c1e-1a2b3c4d5e6f" }, ["ActiveCompanyId"] = "20000000-0000-0000-0000-000000000001",
        ["ActorKind"] = kind, ["DepartureAuthorities"] = extra ?? Array.Empty<object>(), ["SystemAdministrator"] = systemAdministrator
    };

    [Fact]
    public void The_whole_appsettings_file_or_the_memberships_array_is_accepted()
    {
        var actor = Guid.NewGuid();
        var array = JsonSerializer.Serialize(new[] { Member(actor, ["directory.read"], true) });
        var file = JsonSerializer.Serialize(new { Logging = new { }, Authentication = new { Oidc = new { Memberships = new[] { Member(actor, ["directory.read"], true) } } } });
        foreach (var json in new[] { array, file })
        {
            var parsed = Assert.Single(IdentityAdoptCommand.Parse(json));
            Assert.Equal((actor, Tenant, "urn:poseidon:local", "Human"), (parsed.Entry.ActorId, parsed.Entry.TenantId, parsed.Entry.Issuer, parsed.Entry.ActorKind));
            Assert.Equal(["directory.read"], parsed.Entry.Permissions!);
            Assert.True(parsed.Entry.TenantWideManage);
            Assert.False(parsed.Entry.SystemAdministrator);
            Assert.Equal("6a2f0e4c-5d1b-5f37-9c1e-1a2b3c4d5e6f", parsed.RoleContext);
        }
        Assert.Empty(IdentityAdoptCommand.Parse("{\"Logging\":{}}"));
        Assert.Throws<FormatException>(() => IdentityAdoptCommand.Parse("\"text\""));
    }

    [Fact]
    public void The_system_administrator_switch_is_read_and_appointments_are_not_part_of_the_entry()
    {
        var parsed = Assert.Single(IdentityAdoptCommand.Parse(JsonSerializer.Serialize(new[] {
            Member(Guid.NewGuid(), ["directory.read"], true, extra: new[] { new { Id = Guid.NewGuid() } }, systemAdministrator: true) })));
        Assert.True(parsed.Entry.SystemAdministrator);
        Assert.True(Poseidon.Domain.ConfiguredMembershipAdoption.Plan(parsed.Entry, Tenant) is { Skip: not "appointments_in_configuration" });
    }

    [Fact]
    public void The_reported_roles_are_the_role_context_of_the_grant_bundles()
    {
        var admin = Poseidon.Domain.MembershipRoleBundles.Find("tenant-admin")!.RoleId.ToString("D");
        var root = Poseidon.Domain.MembershipRoleBundles.Find("system-admin")!.RoleId.ToString("D");
        Assert.Equal(new[] { admin, root }.Order(StringComparer.Ordinal), IdentityAdoptCommand.RoleIds(["tenant-admin", "system-admin", "tenant-admin", "unknown"]));
        Assert.Empty(IdentityAdoptCommand.RoleIds([]));
    }

    [Fact]
    public void Role_references_follow_the_trusted_role_context_rule()
    {
        Assert.Null(IdentityAdoptCommand.RoleContext([]));
        Assert.Null(IdentityAdoptCommand.RoleContext(["not-a-guid"]));
        Assert.Null(IdentityAdoptCommand.RoleContext(["00000000-0000-0000-0000-000000000000"]));
        Assert.Equal("1a2b3c4d-0000-0000-0000-000000000001,9a2b3c4d-0000-0000-0000-000000000001",
            IdentityAdoptCommand.RoleContext(["9a2b3c4d-0000-0000-0000-000000000001", "1a2b3c4d-0000-0000-0000-000000000001"]));
    }

    [Fact]
    public void The_membership_id_is_the_one_the_api_derives()
    {
        var actor = Guid.Parse("6f1b7c3e-0d8a-4a59-9a55-7f1f2b1e6c01");
        Assert.Equal(AccountMembershipIds.For(Tenant, actor), AccountMembershipIds.For(Tenant, actor));
        Assert.NotEqual(AccountMembershipIds.For(Tenant, actor), AccountMembershipIds.For(Guid.NewGuid(), actor));
    }

    private static PoseidonDbContext Unreachable() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void The_source_change_refuses_any_other_change_in_the_same_write()
    {
        var actor = Guid.NewGuid();
        using (var db = Unreachable())
        {
            var account = new UserAccount { TenantId = Tenant, Id = actor, Issuer = "urn:poseidon:local", Subject = actor.ToString("D"), Source = "ConfigurationImport" };
            db.Attach(account);
            account.Source = "AdminProvisioned"; account.Subject = "someone-else";
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        using (var db = Unreachable())
        {
            var account = new UserAccount { TenantId = Tenant, Id = actor, Issuer = "urn:poseidon:local", Subject = actor.ToString("D"), Source = "SyntheticUnverified" };
            db.Attach(account);
            account.Source = "AdminProvisioned";
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        using (var db = Unreachable())
        {
            var membership = new AccountMembership { TenantId = Tenant, Id = Guid.NewGuid(), AccountId = actor, Status = "Active", StatusReason = "ConfigurationImport",
                AccessRevision = 0, Source = "ConfigurationImport" };
            db.Attach(membership);
            // The source changes, but the access revision does not advance: refused.
            membership.Source = "AdminProvisioned";
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        using (var db = Unreachable())
        {
            var membership = new AccountMembership { TenantId = Tenant, Id = Guid.NewGuid(), AccountId = actor, Status = "Revoked", StatusReason = "AdministrativeRevocation",
                AccessRevision = 3, Source = "ConfigurationImport" };
            db.Attach(membership);
            // A revoked membership is terminal, also for adoption.
            membership.Source = "AdminProvisioned"; membership.AccessRevision = 4;
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
    }
}

// The whole command against a real PostgreSQL. DEFERRED locally (no Docker); CI runs it.
[Trait("Category", "Integration")]
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class IdentityAdoptCommandPostgresTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer container = new PostgreSqlBuilder("postgres:18.6").Build();
    public async ValueTask InitializeAsync() => await container.StartAsync(TestContext.Current.CancellationToken);
    public async ValueTask DisposeAsync() => await container.DisposeAsync();

    private static readonly string[] AdminPermissions = [.. Poseidon.Domain.MembershipRoleBundles.Find("tenant-admin")!.Permissions, "crew.read", "tug.read"];
    private static readonly string[] RootPermissions = [.. AdminPermissions, "uat.release.gate"];
    private static string[] RoleIdsOf(string bundle) => [Poseidon.Domain.MembershipRoleBundles.Find(bundle)!.RoleId.ToString("D")];
    private static string[] Roles(JsonElement result, Guid actor) => [.. result.GetProperty("roles").EnumerateArray()
        .Single(x => x.GetProperty("actorId").GetGuid() == actor).GetProperty("roleIds").EnumerateArray().Select(x => x.GetString()!)];
    private static readonly string[] PoPermissions = [.. Poseidon.Domain.MembershipRoleBundles.Find("read-only")!.Permissions, "membership.read", "crew.read"];

    private static async Task<JsonElement> Run(string connection, string json)
    {
        var output = new StringWriter();
        Assert.Equal(0, await IdentityAdoptCommand.RunAsync(connection, "DEMO-A", new StringReader(json), output));
        return JsonDocument.Parse(output.ToString()).RootElement.Clone();
    }

    private static Guid[] Ids(JsonElement result, string name) => [.. result.GetProperty(name).EnumerateArray().Select(x => x.GetGuid())];
    private static (Guid Actor, string Reason)[] Reasons(JsonElement result, string name) =>
        [.. result.GetProperty(name).EnumerateArray().Select(x => (x.GetProperty("actorId").GetGuid(), x.GetProperty("reason").GetString()!))];

    [Fact]
    public async Task Configuration_memberships_become_database_managed_idempotently_and_attributed_to_the_operator()
    {
        var ct = TestContext.Current.CancellationToken;
        var seed = SeedValidationTests.Demo();
        var connection = container.GetConnectionString();
        await using (var setup = new PoseidonDbContext(SeedImporter.Options(connection, seed), Guid.Empty, ActorContext.SeedImport(), administrativeImport: true))
            await setup.Database.MigrateAsync(ct);
        var tenant = IdentityAdoptCommandTests.Tenant;
        Guid admin = Guid.NewGuid(), po = Guid.NewGuid(), onay = Guid.NewGuid(), service = Guid.NewGuid(), twice = Guid.NewGuid(), root = Guid.NewGuid();
        // po was imported earlier from the configuration (the screen's import) and suspended since: the status survives.
        await using (var earlier = new PoseidonDbContext(SeedImporter.Options(connection), tenant, new ActorContext("system:test", "System", "setup")))
        {
            earlier.UserAccounts.Add(new UserAccount { TenantId = tenant, Id = po, Issuer = "urn:poseidon:local", Subject = po.ToString("D"), Source = "ConfigurationImport" });
            earlier.AccountMemberships.Add(new AccountMembership { TenantId = tenant, Id = AccountMembershipIds.For(tenant, po), AccountId = po, Status = "Active",
                StatusReason = "ConfigurationImport", Source = "ConfigurationImport" });
            await earlier.SaveChangesAsync(ct);
            var m = await earlier.AccountMemberships.SingleAsync(x => x.AccountId == po, ct);
            m.Status = "Suspended"; m.StatusReason = "AdministrativeSuspension"; m.AccessRevision = 1;
            await earlier.SaveChangesAsync(ct);
        }
        var json = JsonSerializer.Serialize(new[]
        {
            IdentityAdoptCommandTests.Member(admin, AdminPermissions, true),
            IdentityAdoptCommandTests.Member(po, PoPermissions, false),
            IdentityAdoptCommandTests.Member(onay, PoPermissions, false, extra: new[] { new { Id = Guid.NewGuid() } }),
            // admin-onay in UAT: the SYSADMIN-01 switch and appointments.
            IdentityAdoptCommandTests.Member(root, RootPermissions, true, extra: new[] { new { Id = Guid.NewGuid() } }, systemAdministrator: true),
            IdentityAdoptCommandTests.Member(service, PoPermissions, false, kind: "Service"),
            IdentityAdoptCommandTests.Member(twice, PoPermissions, false), IdentityAdoptCommandTests.Member(twice, PoPermissions, false),
        });

        var first = await Run(connection, json);
        // Follow-up 13.12.2026: the approval accounts (appointments in the configuration) are adopted too.
        Assert.Equal(new[] { admin, po, onay, root }.Order(), Ids(first, "adopted").Order());
        Assert.Equal(RoleIdsOf("system-admin"), Roles(first, root));
        Assert.Equal(RoleIdsOf("read-only"), Roles(first, onay));
        Assert.Contains((service, "not_human"), Reasons(first, "keptInConfiguration"));
        Assert.Equal([(twice, "duplicate_configuration"), (twice, "duplicate_configuration")], Reasons(first, "skipped"));

        await using var db = new PoseidonDbContext(SeedImporter.Options(connection), tenant, new ActorContext("system:test", "System", "read"));
        var adminAccount = await db.UserAccounts.SingleAsync(a => a.Id == admin, ct);
        Assert.Equal(("AdminProvisioned", admin.ToString("D")), (adminAccount.Source, adminAccount.Subject));
        var adminMembership = await db.AccountMemberships.SingleAsync(m => m.AccountId == admin, ct);
        Assert.Equal((AccountMembershipIds.For(tenant, admin), "Active", "AdminProvisioned", 0L), (adminMembership.Id, adminMembership.Status, adminMembership.Source, adminMembership.AccessRevision));
        var grant = await db.MembershipGrantRevisions.SingleAsync(g => g.MembershipId == adminMembership.Id, ct);
        Assert.Equal(("tenant-admin", 1, "system:operator-cli", true), (grant.Bundles, grant.Revision, grant.GrantedBy, grant.TenantWideManage));
        Assert.Equal(Poseidon.Domain.MembershipGrantPolicy.Canonical(AdminPermissions), grant.Permissions);
        Assert.Equal("Accepted", (await db.MembershipInvitations.SingleAsync(i => i.MembershipId == adminMembership.Id, ct)).Status);

        var poMembership = await db.AccountMemberships.SingleAsync(m => m.AccountId == po, ct);
        Assert.Equal(("Suspended", "AdminProvisioned", 2L), (poMembership.Status, poMembership.Source, poMembership.AccessRevision));
        Assert.Equal("AdminProvisioned", (await db.UserAccounts.SingleAsync(a => a.Id == po, ct)).Source);
        Assert.Equal("read-only", (await db.MembershipGrantRevisions.SingleAsync(g => g.MembershipId == poMembership.Id, ct)).Bundles);

        // The approval account is database-managed; its appointments are not in the grant (they move to an appointments overlay).
        var onayMembership = await db.AccountMemberships.SingleAsync(m => m.AccountId == onay, ct);
        Assert.Equal("AdminProvisioned", onayMembership.Source);
        Assert.Equal("read-only", (await db.MembershipGrantRevisions.SingleAsync(g => g.MembershipId == onayMembership.Id, ct)).Bundles);
        // The system administrator switch became the system-admin bundle; the excluded permissions it listed stay individual.
        var rootGrant = await db.MembershipGrantRevisions.SingleAsync(g => g.MembershipId == AccountMembershipIds.For(tenant, root), ct);
        Assert.Equal(("system-admin", "uat.release.gate", Poseidon.Domain.MembershipGrantPolicy.Canonical(RootPermissions)),
            (rootGrant.Bundles, rootGrant.IndividualPermissions, rootGrant.Permissions));
        // A kept entry is listed (configuration-managed lifecycle record) and carries no database grant.
        var serviceMembership = await db.AccountMemberships.SingleAsync(m => m.AccountId == service, ct);
        Assert.Equal("ConfigurationImport", serviceMembership.Source);
        Assert.False(await db.MembershipGrantRevisions.AnyAsync(g => g.MembershipId == serviceMembership.Id, ct));
        Assert.False(await db.UserAccounts.AnyAsync(a => a.Id == twice, ct));

        var audits = await db.AuditEvents.IgnoreQueryFilters().CountAsync(a => a.ActorId == "system:operator-cli", ct);
        Assert.True(audits > 0);
        var second = await Run(connection, json);
        Assert.Empty(Ids(second, "adopted"));
        Assert.Equal(new[] { admin, po, onay, root }.Order(), Ids(second, "alreadyAdopted").Order());
        Assert.Equal(RoleIdsOf("system-admin"), Roles(second, root));
        Assert.Equal(audits, await db.AuditEvents.IgnoreQueryFilters().CountAsync(a => a.ActorId == "system:operator-cli", ct));

        // Identity stays immutable after adoption.
        var adopted = await db.UserAccounts.SingleAsync(a => a.Id == admin, ct);
        adopted.Issuer = "https://elsewhere.invalid";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(ct));
    }
}
