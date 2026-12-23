using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT5-ACCESS. Actual host, antiforgery, idempotency and real PostgreSQL. Tenant roles are drafted by one person and published by another
// (54.02 Rev4 paragraphs 153-169, 187-220, 259-271; 52.02 Rev3 paragraphs 148-151); a published role changes only its assigned members.
public sealed partial class DirectoryWorkspaceTests
{
    private static string[] ModuleView(string module) => TenantRolePolicy.Permissions(
        TenantRolePolicy.Modules.ToDictionary(m => m, m => m == module ? AccessLevel.View : AccessLevel.None), ActorResolver.KnownPermissions, false);
    // Module X is the role's first content, module Y the later increase. Both need a non-empty View level: "reports" has no View
    // permission in the catalog (reporting.run.export is Create), so a View role on it grants nothing.
    private const string RoleModuleX = "safety-permit", RoleModuleY = "dashboards";

    // Administrator A ("synthetic") and administrator C ("admin-c") are configured persons who hold both modules and both role rights.
    private WebApplicationFactory<Program> RoleHost()
    {
        string[] modules = [.. ModuleView(RoleModuleX), .. ModuleView(RoleModuleY), "role.draft", "role.publish", "membership.read"];
        var config = new Dictionary<string, string?>
        {
            ["Authentication:Oidc:Memberships:0:ActorKind"] = "Human",
            ["Authentication:Oidc:Memberships:2:ActorKind"] = "Human",
            ["Authentication:Oidc:Memberships:2:TenantWideRead"] = "true",
        };
        for (var i = 0; i < modules.Length; i++)
        {
            config[$"Authentication:Oidc:Memberships:0:Permissions:{120 + i}"] = modules[i];
            config[$"Authentication:Oidc:Memberships:2:Permissions:{10 + i}"] = modules[i];
        }
        return UserAdminHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(config))
            .ConfigureLogging(l => l.AddProvider(new ServerExceptionCapture(roleServerExceptions))));
    }

    // Unhandled server exceptions of the role host, as type and Poseidon frames only (never the message, which may carry values).
    private readonly ConcurrentQueue<string> roleServerExceptions = new();

    private async Task<HttpResponseMessage> PutRole(HttpClient client, string path, object body, string? key = null)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, "/api/v1/" + path) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(message, Ct);
    }

    private async Task<T> Ok<T>(HttpResponseMessage response)
    {
        using (response)
        {
            if (response.StatusCode != HttpStatusCode.OK)
            {
                // The CI gate keeps no raw output; it records Expected/Actual only for HTTP status names and listed result
                // codes. Report status, refusal code and first field error code that way (never the response body).
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
                var root = body.RootElement;
                var code = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("code", out var c) ? c.GetString() : null;
                var field = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("errors", out var e) && e.ValueKind == JsonValueKind.Object
                    ? e.EnumerateObject().Select(p => p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() > 0 ? p.Value[0].GetString() : null).FirstOrDefault()
                    : null;
                // CI keeps no raw output: the server exception shape goes next to the gate evidence (see EndpointProfileRegistryTests).
                var profileOut = Environment.GetEnvironmentVariable("POSEIDON_ENDPOINT_PROFILE_FAILURES_OUT");
                if (!string.IsNullOrEmpty(profileOut) && !roleServerExceptions.IsEmpty)
                    await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(profileOut)!, "tenant-role-server-exceptions.json"),
                        JsonSerializer.Serialize(new { request = response.RequestMessage?.Method.Method + " " + response.RequestMessage?.RequestUri?.AbsolutePath, exceptions = roleServerExceptions.ToArray() }), Ct);
                Assert.Multiple(() => Assert.Equal(HttpStatusCode.OK, response.StatusCode), () => Assert.Equal("success", code), () => Assert.Equal("success", field));
            }
            return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
        }
    }

    private static Dictionary<string, string> RoleLevels(params (string Module, string Level)[] levels) => levels.ToDictionary(x => x.Module, x => x.Level);

    [Fact]
    [Trait("Requirement", "UAT5-ACCESS")]
    public async Task A_tenant_role_is_published_by_another_person_and_changes_only_its_assigned_member()
    {
        Assert.NotEmpty(ModuleView(RoleModuleX)); Assert.NotEmpty(ModuleView(RoleModuleY));
        await using var host = RoleHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        using var publisher = await Member(host, "admin-c");
        var tenant = seed.Tenants[0].Id;

        var catalog = (await admin.GetFromJsonAsync<TenantRoleCatalogDto>("/api/v1/access/roles", Ct))!;
        Assert.True(catalog.CanDraft); Assert.True(catalog.CanPublish);
        Assert.Equal(TenantRolePolicy.Modules, catalog.Modules.Select(m => m.Key));
        Assert.All(catalog.SystemRoles, s => Assert.Equal(TenantRolePolicy.Modules.Length, s.Levels.Count));
        Assert.DoesNotContain(catalog.Modules.SelectMany(m => m.Levels).SelectMany(l => l.Permissions), p => p.StartsWith("membership.", StringComparison.Ordinal) || p.StartsWith("role.", StringComparison.Ordinal));

        // Closed input; the author ceiling refuses permissions the author does not hold.
        using (var wider = await Post(admin, "access/roles", new { code = "HARBOUR_VIEW", name = "Harbour view", grants = RoleLevels(("technical", "Manage")), reason = "UAT role" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, wider.StatusCode);
            // The body is read once (the response stream is not rewindable). SYSADMIN-01: the refusal also names the module.
            var errors = (await wider.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
            Assert.Equal(TenantRolePolicy.ExceedsAuthority, errors.GetProperty("grants")[0].GetString());
            Assert.Equal(TenantRolePolicy.ExceedsAuthority, errors.GetProperty("grants.technical")[0].GetString());
        }
        Assert.NotEqual("Manage", catalog.AuthorMaxLevels["technical"]);
        Assert.NotEqual("None", catalog.AuthorMaxLevels[RoleModuleX]);
        using (var badCode = await Post(admin, "access/roles", new { code = "harbour", name = "Harbour view", grants = RoleLevels((RoleModuleX, "View")), reason = "UAT role" }))
            Assert.Equal("invalid", await FieldError(badCode, "code"));
        using (var automated = await Post(admin, "access/roles", new { code = "HARBOUR_BOT", name = "Bot", automated = true, grants = RoleLevels((RoleModuleX, "Approve")), reason = "UAT role" }))
            Assert.Equal(TenantRolePolicy.AutomatedLevel, await FieldError(automated, $"grants.{RoleModuleX}"));
        using (var unknown = await Post(admin, "access/roles", new { code = "HARBOUR_VIEW", name = "Harbour view", grants = RoleLevels((RoleModuleX, "View")), reason = "UAT role", permissions = new[] { "membership.manage" } }))
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        // Create (draft grants nothing), idempotent replay.
        var key = Guid.NewGuid().ToString();
        var created = await Ok<TenantRoleDetailDto>(await Post(admin, "access/roles", new { code = "HARBOUR_VIEW", name = "Harbour view", grants = RoleLevels((RoleModuleX, "View")), reason = "UAT role" }, key));
        var role = created.Role.Id;
        Assert.Null(created.Published); Assert.Equal(1, created.Draft!.Revision);
        Assert.Equal(TenantRolePolicy.PublisherIsAuthor, created.PublishBlockedReason);
        Assert.Equal(ModuleView(RoleModuleX), created.DraftDiff!.Added);
        using (var replay = await Post(admin, "access/roles", new { code = "HARBOUR_VIEW", name = "Harbour view", grants = RoleLevels((RoleModuleX, "View")), reason = "UAT role" }, key))
        { Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed"))); }
        using (var taken = await Post(admin, "access/roles", new { code = "HARBOUR_VIEW", name = "Again", grants = RoleLevels((RoleModuleX, "View")), reason = "UAT role" }))
            Assert.Equal(TenantRolePolicy.CodeTaken, await MembershipCode(taken));

        // The author cannot publish the own draft; another person can, with the reviewed hash.
        object Publish(TenantRoleRevisionDto d, string? hash = null) => new { expectedVersion = (long)d.Version, revision = d.Revision, contentHash = hash ?? d.ContentHash };
        using (var own = await Post(admin, $"access/roles/{role}/publish", Publish(created.Draft)))
        { Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode); Assert.Equal(TenantRolePolicy.PublisherIsAuthor, await MembershipCode(own)); }
        using (var changed = await Post(publisher, $"access/roles/{role}/publish", Publish(created.Draft, new string('0', 64))))
            Assert.Equal(TenantRolePolicy.HashChanged, await MembershipCode(changed));
        var review = (await publisher.GetFromJsonAsync<TenantRoleDetailDto>($"/api/v1/access/roles/{role}", Ct))!;
        Assert.Null(review.PublishBlockedReason);
        var published = await Ok<TenantRoleDetailDto>(await Post(publisher, $"access/roles/{role}/publish", Publish(review.Draft!)));
        Assert.Equal(1, published.Role.PublishedRevision); Assert.Null(published.Draft);
        Assert.Equal("Published", published.Published!.State); Assert.Equal(ModuleView(RoleModuleX), published.Published.Permissions);

        // Two provisioned members; P is a person who may also draft roles (holds module Y), Q only reads.
        var p = await Created(host, admin, Create("role-member-p", ["read-only"], manage: true,
            permissions: [.. ModuleView(RoleModuleY).Except(MembershipRoleBundles.Find("read-only")!.Permissions), "membership.read", "role.draft"]));
        var q = await Created(host, admin, Create("role-member-q", ["read-only"]));
        using var memberP = await Provisioned(host, "role-member-p", tenant, p.Membership.AccountId);
        using var memberQ = await Provisioned(host, "role-member-q", tenant, q.Membership.AccountId);
        var beforeQ = (await memberQ.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!;
        Assert.Empty(beforeQ.RolePermissions);

        // Assignment: only a published role, never one's own or a configured membership.
        var configuredB = await MembershipOf(admin, memberB);
        using (var configured = await Post(admin, $"memberships/{configuredB.Id}/tenant-roles", new { roleId = role }))
            Assert.Equal(MembershipGrantPolicy.ConfigurationManaged, await MembershipCode(configured));
        var assigned = await Ok<MembershipTenantRolesDto>(await Post(admin, $"memberships/{p.Membership.Id}/tenant-roles", new { roleId = role }));
        var assignment = Assert.Single(assigned.Roles);
        using (var again = await Post(admin, $"memberships/{p.Membership.Id}/tenant-roles", new { roleId = role }))
            Assert.Equal(TenantRolePolicy.AlreadyAssigned, await MembershipCode(again));

        var effectiveP = (await memberP.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!;
        Assert.Equal(ModuleView(RoleModuleX), effectiveP.RolePermissions);
        Assert.Superset(ModuleView(RoleModuleX).ToHashSet(), effectiveP.Permissions.ToHashSet());
        var afterQ = (await memberQ.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!;
        Assert.Equal(beforeQ.Permissions, afterQ.Permissions);
        Assert.Empty(afterQ.RolePermissions);

        // Self-elevation: P, an assigned member, drafts an increase; nobody may publish it while P is assigned.
        var revised = await Ok<TenantRoleDetailDto>(await Post(memberP, $"access/roles/{role}/revisions", new { sourceRevision = 1, reason = "Add dashboards" }));
        Assert.Equal((2, 1), (revised.Draft!.Revision, revised.Draft.SourceRevision));
        using (var open = await Post(admin, $"access/roles/{role}/revisions", new { sourceRevision = 1, reason = "Second draft" }))
            Assert.Equal(TenantRolePolicy.DraftExists, await MembershipCode(open));
        var saved = await Ok<TenantRoleDetailDto>(await PutRole(memberP, $"access/roles/{role}/draft",
            new { expectedVersion = (long)revised.Draft.Version, grants = RoleLevels((RoleModuleX, "View"), (RoleModuleY, "View")), reason = "Add dashboards" }));
        using (var stale = await PutRole(memberP, $"access/roles/{role}/draft",
            new { expectedVersion = (long)revised.Draft.Version, grants = RoleLevels((RoleModuleX, "View")), reason = "Stale" }))
            Assert.Equal("version_conflict", await MembershipCode(stale));
        using (var notAuthor = await PutRole(admin, $"access/roles/{role}/draft",
            new { expectedVersion = (long)saved.Draft!.Version, grants = RoleLevels((RoleModuleX, "View")), reason = "Not mine" }))
            Assert.Equal(HttpStatusCode.Forbidden, notAuthor.StatusCode);
        Assert.Equal([.. ModuleView(RoleModuleY).Order(StringComparer.Ordinal)], saved.DraftDiff!.Added);
        using (var elevated = await Post(publisher, $"access/roles/{role}/publish", Publish(saved.Draft!)))
        { Assert.Equal(HttpStatusCode.Forbidden, elevated.StatusCode); Assert.Equal(TenantRolePolicy.SelfElevation, await MembershipCode(elevated)); }
        Assert.Equal(TenantRolePolicy.SelfElevation, (await admin.GetFromJsonAsync<TenantRoleDetailDto>($"/api/v1/access/roles/{role}", Ct))!.PublishBlockedReason);

        // Removing P's assignment ends the benefit; C may then publish the increase, which supersedes revision 1.
        var removed = await Ok<MembershipTenantRolesDto>(await Post(admin, $"memberships/{p.Membership.Id}/tenant-roles/{assignment.AssignmentId}/remove",
            new { expectedVersion = (long)assignment.Version }));
        Assert.Empty(removed.Roles);
        Assert.Empty((await memberP.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!.RolePermissions);
        var second = await Ok<TenantRoleDetailDto>(await Post(publisher, $"access/roles/{role}/publish", Publish(saved.Draft!)));
        Assert.Equal(2, second.Role.PublishedRevision);
        Assert.Equal(["Published", "Superseded"], second.History.Select(h => h.State));
        Assert.Equal(adminC, second.Published!.PublishedBy);

        // Rollback is a new draft from revision 1; discard keeps it in the history.
        var rollback = await Ok<TenantRoleDetailDto>(await Post(admin, $"access/roles/{role}/revisions", new { sourceRevision = 1, reason = "Rollback" }));
        Assert.Equal(ModuleView(RoleModuleY).Order(StringComparer.Ordinal), rollback.DraftDiff!.Removed);
        var discarded = await Ok<TenantRoleDetailDto>(await Post(admin, $"access/roles/{role}/discard", new { expectedVersion = (long)rollback.Draft!.Version, revision = rollback.Draft.Revision }));
        Assert.Null(discarded.Draft); Assert.Contains(discarded.History, h => h.State == "Discarded");

        // Tenant isolation: the other tenant's administrator sees neither the role nor its members.
        using (var other = await Member(host, "other-tenant-admin"))
        {
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/access/roles/{role}", Ct)).StatusCode);
            Assert.DoesNotContain((await other.GetFromJsonAsync<TenantRoleCatalogDto>("/api/v1/access/roles", Ct))!.Roles, r => r.Id == role);
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/memberships/{p.Membership.Id}/tenant-roles", Ct)).StatusCode);
            using var foreign = await Post(other, $"memberships/{p.Membership.Id}/tenant-roles", new { roleId = role });
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        }
        // A member without membership read sees no editor.
        Assert.Equal(HttpStatusCode.Forbidden, (await memberQ.GetAsync("/api/v1/access/roles", Ct)).StatusCode);

        // Attributed before/after audit of the publication.
        await using var db = Db(tenant);
        var revisions = await db.TenantRoleRevisions.AsNoTracking().Where(v => v.RoleId == role).OrderBy(v => v.Revision).ToArrayAsync(Ct);
        Assert.Equal(["Superseded", "Published", "Discarded"], revisions.Select(v => v.State));
        Assert.All(revisions.Where(v => v.State != "Discarded"), v => Assert.NotEqual(v.AuthorId, v.PublishedBy));
        Assert.True(await db.AuditEvents.AsNoTracking().AnyAsync(a => a.ResourceId == role && a.AfterRevision == 2, Ct));
    }

    [Fact]
    [Trait("Requirement", "UAT5-ACCESS")]
    public async Task Tenant_role_fixture_is_add_missing_and_never_published()
    {
        for (var run = 0; run < 2; run++)
        {
            await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty,
                new("system:tenant-role-fixture", "System", "tenant-role-fixture-" + run), administrativeImport: true);
            await using var tx = await db.Database.BeginTransactionAsync(Ct);
            await TenantRoleFixtures.AddMissingAsync(db, seed.Tenants, Ct);
            await tx.CommitAsync(Ct);
        }
        await using var check = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty,
            new("system:tenant-role-fixture", "System", "inspect"), administrativeImport: true);
        var roles = await check.TenantRoles.AsNoTracking().Where(r => r.Code == TenantRoleFixtures.Code).ToArrayAsync(Ct);
        Assert.Equal(seed.Tenants.Length, roles.Length);
        Assert.All(roles, r => { Assert.Null(r.PublishedRevision); Assert.Equal("SyntheticUnverified", r.Provenance); });
        var ids = roles.Select(r => r.Id).ToArray();
        Assert.All(await check.TenantRoleRevisions.AsNoTracking().Where(v => ids.Contains(v.RoleId)).ToArrayAsync(Ct), v => Assert.Equal("Draft", v.State));
        Assert.False(await check.TenantRoleAssignments.AsNoTracking().AnyAsync(a => ids.Contains(a.RoleId), Ct));
    }
}

internal sealed class ServerExceptionCapture(ConcurrentQueue<string> sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Capture(sink);
    public void Dispose() { }

    private sealed class Capture(ConcurrentQueue<string> sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            for (var e = exception; e != null; e = e.InnerException)
            {
                var frames = (e.StackTrace ?? "").Split('\n').Select(f => f.Trim()).Where(f => f.StartsWith("at Poseidon.", StringComparison.Ordinal) || f.StartsWith("at Microsoft.EntityFrameworkCore.", StringComparison.Ordinal))
                    .Select(f => f.Split(" in ")[0]).Take(8);
                sink.Enqueue(e.GetType().FullName + " | " + string.Join(" <- ", frames));
            }
        }
    }
}
