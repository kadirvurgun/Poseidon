using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// DEF-GRID-20261215: an unused vessel, job title, user group or sign-in provider is really deleted with an audit trail; a used one
// is refused with resource_in_use; another tenant's id is not found. Actual host and owned PostgreSQL, FICTIONAL rows only.
// AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private WebApplicationFactory<Program> DefinitionDeleteHost() => IdentityHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) =>
        c.AddInMemoryCollection(new Dictionary<string, string?> { ["Authentication:Oidc:Memberships:0:Permissions:260"] = "identity.provider.manage" })));

    private async Task DeletedOnce(HttpClient client, string path, Guid id, uint version, string receiptAction, string entity)
    {
        using (var stale = await SendDelete(client, path, version + 1000))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        var key = Guid.NewGuid().ToString();
        Assert.Equal(id, (await Accepted<DeletedRecordDto>(await SendDelete(client, path, version, key))).Id);
        // A lost reply is replayed, not repeated; with a new key the row is simply gone.
        using (var replay = await SendDelete(client, path, version, key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }
        await Refused(await SendDelete(client, path, version), HttpStatusCode.NotFound, "resource_not_found");
        await using var db = Db();
        Assert.Equal(1, await db.CommandReceipts.CountAsync(r => r.Action == receiptAction && r.ResourceId == id, Ct));
        var audit = await db.AuditEvents.Where(e => e.EntityType == entity && e.ResourceId == id).ToArrayAsync(Ct);
        Assert.Contains(audit, e => e.Action == "Added");
        var removed = Assert.Single(audit, e => e.Action == "Deleted");
        Assert.Equal("WebCommand", removed.Source);
        Assert.DoesNotContain("FICTIONAL", removed.ChangeSummary ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "MD-01")]
    public async Task Unused_vessel_is_deleted_with_audit_and_a_used_or_foreign_one_is_kept()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var mistake = await RegistryVessel(client, "DEF-MISTAKE", "Ship");
        await DeletedOnce(client, $"vessels/{mistake.Id}", mistake.Id, mistake.Version, "VesselDelete", "Vessel");
        await using (var db = Db()) Assert.False(await db.Vessels.AnyAsync(v => v.Id == mistake.Id, Ct));
        // The code is free again.
        await RegistryVessel(client, "DEF-MISTAKE", "Ship");

        var used = SeedVessel;
        await using (var db = Db()) Assert.True(await VesselReferences.AnyAsync(db, used.Id, Ct));
        await Refused(await SendDelete(client, $"vessels/{used.Id}", await VesselVersion(used.Id)), HttpStatusCode.Conflict, "resource_in_use");
        var foreign = seed.Vessels.First(v => v.TenantId != seed.Tenants[0].Id);
        await Refused(await SendDelete(client, $"vessels/{foreign.Id}", 1), HttpStatusCode.NotFound, "resource_not_found");
        using (var noVersion = await client.SendAsync(WithKey(HttpMethod.Delete, $"/api/v1/vessels/{used.Id}", new { }), Ct)) Assert.Equal(HttpStatusCode.BadRequest, noVersion.StatusCode);
        await using var after = Db();
        Assert.Equal(2, await after.Vessels.IgnoreQueryFilters().CountAsync(v => v.Id == used.Id || v.Id == foreign.Id, Ct));
        Assert.False(await after.CommandReceipts.IgnoreQueryFilters().AnyAsync(r => r.Action == "VesselDelete" && (r.ResourceId == used.Id || r.ResourceId == foreign.Id), Ct));
    }

    // QA M1: a parameter names its vessel only in ScopeId, without a foreign key. Deleting the vessel would leave the parameter behind.
    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "MD-01")]
    public async Task A_vessel_with_a_pending_parameter_is_in_use()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var vessel = await RegistryVessel(client, "DEF-PARAM", "Ship"); ParameterActor(host, actorId, ConfigPermissions); await Token(client);
        using (var proposed = await Send(client, "parameter-changes", new { expectedVersion = 0, key = "mobile.offline.idleLockSeconds", definitionVersion = 1, scopeKind = "VESSEL", scopeId = vessel.Id, valueMode = "VALUE", value = 300, reason = "FICTIONAL vessel value" }))
            Assert.Equal(HttpStatusCode.OK, proposed.StatusCode);
        await using (var db = Db()) Assert.NotNull((await db.ParameterRoots.SingleAsync(r => r.ScopeKind == "VESSEL" && r.ScopeId == vessel.Id, Ct)).PendingRevisionId);
        await Refused(await SendDelete(client, $"vessels/{vessel.Id}", vessel.Version), HttpStatusCode.Conflict, "resource_in_use");
        await using var after = Db(); Assert.True(await after.Vessels.AnyAsync(v => v.Id == vessel.Id, Ct)); Assert.True(await after.ParameterRoots.AnyAsync(r => r.ScopeId == vessel.Id, Ct));
    }

    private static HttpRequestMessage WithKey(HttpMethod method, string path, object body)
    {
        var message = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return message;
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "MD-01")]
    public async Task A_reader_cannot_delete_a_vessel()
    {
        await using var host = Host(manage: false); using var client = Client(host); await Token(client);
        await Refused(await SendDelete(client, $"vessels/{SeedVessel.Id}", await VesselVersion(SeedVessel.Id)), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Unused_title_group_and_provider_are_deleted_and_used_or_foreign_ones_are_kept()
    {
        await using var host = DefinitionDeleteHost();
        using var admin = await Member(host, "synthetic");
        using var member = await Member(host, "member-b");
        await Imported(admin);

        var title = await Accepted<JobTitleDto>(await Post(admin, "identity/job-titles", new { code = "FICTIONAL_TITLE", name = "FICTIONAL title" }));
        var group = (await Accepted<UserGroupDetailDto>(await Post(admin, "identity/groups", new { code = "FICTIONAL_GROUP", name = "FICTIONAL group" }))).Group;
        using var made = await SendJson(admin, HttpMethod.Post, "/api/v1/identity/providers", new { kind = "Google", code = "FICTIONAL_G", displayName = "FICTIONAL provider", enabled = true, clientId = "client-1", clientSecret = SyntheticSecret.New() });
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var provider = (await made.Content.ReadFromJsonAsync<IdentityProviderDto>(Ct))!;

        // Without the administration right nothing is removed.
        foreach (var (path, version) in new[] { ($"identity/job-titles/{title.Id}", title.Version), ($"identity/groups/{group.Id}", group.Version), ($"identity/providers/{provider.Id}", provider.Version) })
            await Refused(await SendDelete(member, path, version), HttpStatusCode.Forbidden, "permission_denied");

        // In use: a title an account carries, a group with a permission, a provider with a linked account.
        var titled = await Accepted<AccountProfileDto>(await Put(admin, $"identity/accounts/{memberB}/profile", new { displayName = "FICTIONAL crew", jobTitleId = title.Id }));
        await Refused(await SendDelete(admin, $"identity/job-titles/{title.Id}", title.Version), HttpStatusCode.Conflict, "resource_in_use");
        await Accepted<AccountProfileDto>(await Put(admin, $"identity/accounts/{memberB}/profile", new { expectedVersion = titled.Version, displayName = "FICTIONAL crew", jobTitleId = (Guid?)null }));
        await Accepted<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "crew.read" }));
        await Refused(await SendDelete(admin, $"identity/groups/{group.Id}", group.Version), HttpStatusCode.Conflict, "resource_in_use");
        await Accepted<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/permissions/crew.read/remove", new { }));
        Guid link = Guid.NewGuid();
        await using (var db = Db())
        {
            db.ExternalLogins.Add(new ExternalLogin { TenantId = seed.Tenants[0].Id, Id = link, AccountId = memberB, ProviderId = provider.Id, Subject = "fictional-subject", LinkedBy = "synthetic-inspector", LinkedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(Ct);
        }
        await Refused(await SendDelete(admin, $"identity/providers/{provider.Id}", provider.Version), HttpStatusCode.Conflict, "resource_in_use");
        await using (var db = Db()) { db.ExternalLogins.Remove(await db.ExternalLogins.SingleAsync(l => l.Id == link, Ct)); await db.SaveChangesAsync(Ct); }

        // Another tenant's title is not found and stays.
        var foreign = Guid.NewGuid();
        await using (var db = Db(seed.Tenants[1].Id))
        {
            db.JobTitles.Add(new JobTitle { TenantId = seed.Tenants[1].Id, Id = foreign, Code = "FICTIONAL_FOREIGN", Name = "FICTIONAL foreign", Status = "Active", CreatedBy = "synthetic-inspector", CreatedAt = DateTimeOffset.UtcNow });
            db.UserGroups.Add(new UserGroup { TenantId = seed.Tenants[1].Id, Id = foreign, Code = "FICTIONAL_FOREIGN", Name = "FICTIONAL foreign", Status = "Active", CreatedBy = "synthetic-inspector", CreatedAt = DateTimeOffset.UtcNow });
            db.IdentityProviders.Add(new IdentityProvider { TenantId = seed.Tenants[1].Id, Id = foreign, Kind = LocalIdentityPolicy.ProviderLdap, Code = "FICTIONAL_FOREIGN", DisplayName = "FICTIONAL foreign",
                LdapHost = "ldap.example.invalid", LdapPort = 636, LdapUseSsl = true, LdapBaseDn = "dc=example,dc=invalid", CreatedBy = "synthetic-inspector", CreatedAt = DateTimeOffset.UtcNow, UpdatedBy = "synthetic-inspector" });
            await db.SaveChangesAsync(Ct);
        }
        foreach (var path in new[] { "job-titles", "groups", "providers" })
            await Refused(await SendDelete(admin, $"identity/{path}/{foreign}", 1), HttpStatusCode.NotFound, "resource_not_found");
        await using (var db = Db(seed.Tenants[1].Id))
            Assert.True(await db.JobTitles.AnyAsync(x => x.Id == foreign, Ct) && await db.UserGroups.AnyAsync(x => x.Id == foreign, Ct) && await db.IdentityProviders.AnyAsync(x => x.Id == foreign, Ct));

        await DeletedOnce(admin, $"identity/job-titles/{title.Id}", title.Id, title.Version, "IdentityJobTitleDelete", "JobTitle");
        await DeletedOnce(admin, $"identity/groups/{group.Id}", group.Id, group.Version, "UserGroupDelete", "UserGroup");
        await DeletedOnce(admin, $"identity/providers/{provider.Id}", provider.Id, provider.Version, "IdentityProviderDelete", "IdentityProvider");
    }
}

public sealed class VesselReferenceModelTests
{
    // The places that count as use come from the model: a record type that names a vessel cannot be forgotten, and the history
    // tables (audit, security log, receipts) are the only ones left out.
    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Every_mapped_vessel_column_counts_as_use_except_history()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql(_ => { });
        using var db = new PoseidonDbContext(options.Options, Guid.NewGuid(), new("synthetic-projection", "System", "synthetic-projection"));
        var columns = VesselReferences.Columns(db.Model);
        Assert.True(columns.Count > 40);
        foreach (var type in new[] { typeof(VesselProfile), typeof(TugProfile), typeof(CrewAssignment), typeof(Asset), typeof(WorkOrder), typeof(Document), typeof(Voyage), typeof(LegalEntityRole) })
            Assert.Contains(columns, c => c.Entity == type);
        Assert.DoesNotContain(columns, c => c.Entity == typeof(AuditEvent) || c.Entity == typeof(SecurityEvent) || c.Entity == typeof(CommandReceipt) || c.Entity == typeof(Vessel));
        var mapped = db.Model.GetEntityTypes().Where(e => !e.IsOwned() && e.FindProperty("VesselId") != null && e.ClrType != typeof(AuditEvent) && e.ClrType != typeof(SecurityEvent)).Select(e => e.ClrType);
        Assert.All(mapped, t => Assert.Contains(columns, c => c.Entity == t));
    }

    // A vessel id under another name (a scope, a subject, a tug) has no foreign key to find it by. Such a column is covered or listed with
    // the reason why it is not use; a new one fails here until somebody decides.
    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Every_column_that_can_hold_a_vessel_id_is_covered_or_listed_with_a_reason()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql(_ => { });
        using var db = new PoseidonDbContext(options.Options, Guid.NewGuid(), new("synthetic-projection", "System", "synthetic-projection"));
        Assert.Empty(VesselReferences.Undecided(db.Model).Select(c => c.Entity.Name + "." + c.Property));
        var columns = VesselReferences.Columns(db.Model).Select(c => (c.Entity, c.Property)).ToHashSet();
        foreach (var covered in new[] { (typeof(ParameterRoot), "ScopeId"), (typeof(TowagePlanDecision), "TugId"), (typeof(TugAssignmentResponse), "TugId"), (typeof(TugReadinessDecision), "TugId"), (typeof(ImportProvenance), "TargetId") })
            Assert.Contains(covered, columns);
        // The list holds no reason for a column that is gone or is covered after all.
        Assert.All(VesselReferences.NotUse, x => {
            Assert.NotNull(db.Model.FindEntityType(x.Key.Entity)?.FindProperty(x.Key.Property)); Assert.DoesNotContain(x.Key, columns); Assert.True(x.Value.Length > 20); });
    }

    // The search really finds a new column: a scope id on an unknown record, without a decision, is reported.
    [Fact]
    [Trait("Requirement", "MD-01")]
    public void A_new_scope_column_without_a_decision_is_found()
    {
        using var db = new NewScopeDb();
        Assert.Equal(["ScopeId", "TugId"], VesselReferences.Undecided(db.Model).Select(c => c.Property).Order(StringComparer.Ordinal));
        Assert.Equal("VesselId", Assert.Single(VesselReferences.Columns(db.Model)).Property);
    }
    private sealed class NewScope { public Guid Id { get; set; } public Guid ScopeId { get; set; } public Guid? TugId { get; set; } public Guid VesselId { get; set; } public Guid ActorId { get; set; } }
    private sealed class NewScopeDb : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql(_ => { });
        protected override void OnModelCreating(ModelBuilder model) => model.Entity<NewScope>();
    }
}
