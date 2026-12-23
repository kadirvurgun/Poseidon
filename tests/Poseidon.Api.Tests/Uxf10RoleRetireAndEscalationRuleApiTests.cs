using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// UXF-10 through the real host, antiforgery, idempotency and owned PostgreSQL: the critical writes TenantRoleRetire,
// CreateNotificationEscalationRule, UpdateNotificationEscalationRule and DeleteNotificationEscalationRule each succeed over HTTP and leave an
// attributed before/after audit row. Synthetic people only; no notice, escalation or acknowledgement is created. Execution in CI (PostgreSQL).
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "UXF-10")]
    public async Task A_custom_role_is_retired_only_when_unbound_and_is_never_assigned_again()
    {
        await using var host = RoleHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        using var publisher = await Member(host, "admin-c");
        var tenant = seed.Tenants[0].Id;
        object Retire(long version, string reason = "No longer used in UXF-10") => new { expectedVersion = version, reason };

        var created = await Ok<TenantRoleDetailDto>(await Post(admin, "access/roles", new { code = "RETIRE_VIEW", name = "Retire view", grants = RoleLevels((RoleModuleX, "View")), reason = "UXF-10 role" }));
        var role = created.Role.Id;
        Assert.Null(created.Role.RetiredAt);
        // An open draft is discarded or published first.
        using (var drafted = await Post(admin, $"access/roles/{role}/retire", Retire(created.Role.Version)))
            Assert.Equal(TenantRolePolicy.DraftExists, await MembershipCode(drafted));
        await Ok<TenantRoleDetailDto>(await Post(publisher, $"access/roles/{role}/publish",
            new { expectedVersion = (long)created.Draft!.Version, revision = created.Draft.Revision, contentHash = created.Draft.ContentHash }));

        // A bound role is refused with the binding counts; nothing is removed implicitly.
        var p = await Created(host, admin, Create("retire-member-p", ["read-only"]));
        var assigned = await Ok<MembershipTenantRolesDto>(await Post(admin, $"memberships/{p.Membership.Id}/tenant-roles", new { roleId = role }));
        var current = (await admin.GetFromJsonAsync<TenantRoleDetailDto>($"/api/v1/access/roles/{role}", Ct))!;
        Assert.Equal(1, current.Role.AssignedCount);
        using (var inUse = await Post(admin, $"access/roles/{role}/retire", Retire(current.Role.Version)))
        {
            Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
            var body = await inUse.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(TenantRolePolicy.RoleInUse, body.GetProperty("code").GetString());
            Assert.Equal((1, 0), (body.GetProperty("assignedCount").GetInt32(), body.GetProperty("groupCount").GetInt32()));
        }
        Assert.Single((await admin.GetFromJsonAsync<MembershipTenantRolesDto>($"/api/v1/memberships/{p.Membership.Id}/tenant-roles", Ct))!.Roles);
        var assignment = Assert.Single(assigned.Roles);
        await Ok<MembershipTenantRolesDto>(await Post(admin, $"memberships/{p.Membership.Id}/tenant-roles/{assignment.AssignmentId}/remove", new { expectedVersion = (long)assignment.Version }));

        // Closed input, stale version, a fixed system bundle and another tenant are refused.
        using (var noReason = await Post(admin, $"access/roles/{role}/retire", new { expectedVersion = (long)current.Role.Version, reason = " " }))
            Assert.Equal("invalid", await FieldError(noReason, "reason"));
        using (var stale = await Post(admin, $"access/roles/{role}/retire", Retire(current.Role.Version + 7L)))
            Assert.Equal("version_conflict", await MembershipCode(stale));
        using (var system = await Post(admin, $"access/roles/{MembershipRoleBundles.Find("read-only")!.RoleId}/retire", Retire(1)))
            Assert.Equal(TenantRolePolicy.RoleSystem, await MembershipCode(system));
        using (var other = await Member(host, "other-tenant-admin"))
        using (var foreign = await Post(other, $"access/roles/{role}/retire", Retire(current.Role.Version)))
            Assert.Contains(foreign.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
        await using (var check = Db(tenant))
            Assert.Null((await check.TenantRoles.AsNoTracking().SingleAsync(r => r.Id == role, Ct)).RetiredAt);

        // Retire, idempotent replay; the role stays in the catalog as history.
        var key = Guid.NewGuid().ToString();
        var retired = await Ok<TenantRoleDetailDto>(await Post(admin, $"access/roles/{role}/retire", Retire(current.Role.Version), key));
        Assert.NotNull(retired.Role.RetiredAt);
        Assert.Equal(1, retired.Role.PublishedRevision);
        using (var replay = await Post(admin, $"access/roles/{role}/retire", Retire(current.Role.Version), key))
        { Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed"))); }
        Assert.Contains((await admin.GetFromJsonAsync<TenantRoleCatalogDto>("/api/v1/access/roles", Ct))!.Roles, r => r.Id == role && r.RetiredAt != null);

        // A retired role is history only: no second retire, no assignment, no new revision.
        using (var again = await Post(admin, $"access/roles/{role}/retire", Retire(retired.Role.Version)))
            Assert.Equal(TenantRolePolicy.RoleRetired, await MembershipCode(again));
        using (var reassign = await Post(admin, $"memberships/{p.Membership.Id}/tenant-roles", new { roleId = role }))
            Assert.Equal(TenantRolePolicy.RoleRetired, await MembershipCode(reassign));
        using (var revise = await Post(admin, $"access/roles/{role}/revisions", new { sourceRevision = 1, reason = "Revive" }))
            Assert.Equal(TenantRolePolicy.RoleRetired, await MembershipCode(revise));

        // Attributed before/after audit of the retire (state IN_FORCE -> Withdrawn; the reason is withheld).
        await using var db = Db(tenant);
        var row = await db.TenantRoles.AsNoTracking().SingleAsync(r => r.Id == role, Ct);
        Assert.NotNull(row.RetiredAt); Assert.False(string.IsNullOrEmpty(row.RetiredBy));
        var audits = await db.AuditEvents.AsNoTracking().Where(a => a.ResourceId == role && a.ResourceKind == "TenantRole").ToArrayAsync(Ct);
        Assert.Contains(audits, a => a.ChangeSummary != null && a.ChangeSummary.Contains("Withdrawn", StringComparison.Ordinal) && a.ChangeSummary.Contains("IN_FORCE", StringComparison.Ordinal));
        Assert.DoesNotContain(audits, a => a.ChangeSummary != null && a.ChangeSummary.Contains("No longer used", StringComparison.Ordinal));
        // QA-UXF-10: the retire audit row names the person who retired the role.
        var actorId = (await admin.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!.ActorId;
        Assert.False(string.IsNullOrEmpty(actorId));
        Assert.Equal(actorId, row.RetiredBy);
        var retireAudit = Assert.Single(audits, a => a.ChangeSummary != null && a.ChangeSummary.Contains("Withdrawn", StringComparison.Ordinal));
        Assert.Equal(actorId, retireAudit.ActorId);
    }

    [Fact]
    [Trait("Requirement", "UXF-10")]
    public async Task A_role_is_retired_only_with_the_publication_right_is_never_linked_to_a_group_again_and_grants_nothing_through_a_leftover_binding()
    {
        var config = new Dictionary<string, string?>();
        for (var i = 0; i < IdentityAdminRights.Length; i++)
        {
            config[$"Authentication:Oidc:Memberships:0:Permissions:{200 + i}"] = IdentityAdminRights[i];
            config[$"Authentication:Oidc:Memberships:2:Permissions:{200 + i}"] = IdentityAdminRights[i];
        }
        await using var host = RoleHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(config)));
        using var admin = await Member(host, "synthetic");
        using var publisher = await Member(host, "admin-c");
        await Imported(admin);
        var tenant = seed.Tenants[0].Id;
        object Retire(long version) => new { expectedVersion = version, reason = "No longer used in UXF-10" };

        var created = await Ok<TenantRoleDetailDto>(await Post(admin, "access/roles", new { code = "RETIRE_GROUP", name = "Retire group", grants = RoleLevels((RoleModuleX, "View")), reason = "UXF-10 role" }));
        var role = created.Role.Id;
        await Ok<TenantRoleDetailDto>(await Post(publisher, $"access/roles/{role}/publish",
            new { expectedVersion = (long)created.Draft!.Version, revision = created.Draft.Revision, contentHash = created.Draft.ContentHash }));
        var current = (await admin.GetFromJsonAsync<TenantRoleDetailDto>($"/api/v1/access/roles/{role}", Ct))!;

        // A person who may draft roles but not publish them cannot retire one: retiring is irreversible (role.publish).
        var drafter = await Created(host, admin, Create("retire-drafter-d", ["read-only"], manage: true,
            permissions: [.. ModuleView(RoleModuleX).Except(MembershipRoleBundles.Find("read-only")!.Permissions), "membership.read", "role.draft"]));
        using (var drafterClient = await Provisioned(host, "retire-drafter-d", tenant, drafter.Membership.AccountId))
        using (var refused = await Post(drafterClient, $"access/roles/{role}/retire", Retire(current.Role.Version)))
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        // A group link binds the role: retire is refused with the group count until the link is removed as its own act.
        var group = (await Ok<UserGroupDetailDto>(await Post(admin, "identity/groups", new { code = "FIC_RETIRE_GROUP", name = "Fictional retire group" }))).Group;
        await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/roles", new { roleId = role }));
        using (var inUse = await Post(admin, $"access/roles/{role}/retire", Retire(current.Role.Version)))
        {
            Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
            var body = await inUse.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(TenantRolePolicy.RoleInUse, body.GetProperty("code").GetString());
            Assert.Equal((0, 1), (body.GetProperty("assignedCount").GetInt32(), body.GetProperty("groupCount").GetInt32()));
        }
        await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/roles/{role}/remove", new { }));
        await using (var before = Db(tenant))
            Assert.NotEmpty((await TenantRoleStorage.PublishedPermissionsAsync(before, [role], Ct))[role]);

        current = (await admin.GetFromJsonAsync<TenantRoleDetailDto>($"/api/v1/access/roles/{role}", Ct))!;
        await Ok<TenantRoleDetailDto>(await Post(admin, $"access/roles/{role}/retire", Retire(current.Role.Version)));

        // The retired role is never linked to a group again (409 role_retired).
        using (var relink = await Post(admin, $"identity/groups/{group.Id}/roles", new { roleId = role }))
        {
            Assert.Equal(HttpStatusCode.Conflict, relink.StatusCode);
            Assert.Equal(TenantRolePolicy.RoleRetired, await MembershipCode(relink));
        }

        // A leftover binding (an active assignment that outlived the role, written here directly) grants nothing: both readers exclude a retired role.
        var holder = await Created(host, admin, Create("retire-holder-h", ["read-only"]));
        await using (var db = Db(tenant))
        {
            db.TenantRoleAssignments.Add(new TenantRoleAssignment { TenantId = tenant, Id = Guid.NewGuid(), RoleId = role, MembershipId = holder.Membership.Id,
                Status = TenantRolePolicy.AssignmentActive, AssignedBy = Guid.NewGuid().ToString("D"), AssignedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(Ct);
        }
        await using (var after = Db(tenant))
        {
            Assert.Empty(await TenantRoleStorage.EffectivePermissionsAsync(after, holder.Membership.Id, Ct));
            Assert.Empty((await TenantRoleStorage.PublishedPermissionsAsync(after, [role], Ct))[role]);
        }
    }

    private const string EscalationRoute = "notification-escalation-rules";
    private static NotificationEscalationRuleCommand EscalationRule(string name, Guid role, uint? version = null, bool active = true, int minutes = 120) =>
        new(name, NotificationEscalationRulePolicy.MaintenanceDue, NotificationEscalationRulePolicy.Warning, minutes, NotificationEscalationRulePolicy.RoleTarget, role, null, active,
            "FICTIONAL notes", version);

    // The caller becomes a person with these notification rights and tenant-wide scope; the directory rights of the fixture stay.
    private async Task EscalationActor(WebApplicationFactory<Program> host, HttpClient c, string[] permissions)
    {
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = Guid.NewGuid(), ActorKind = "Human", TenantWideRead = true, TenantWideManage = true,
            Permissions = [.. m.Permissions.Where(x => !x.StartsWith("notification.", StringComparison.Ordinal)), .. permissions] };
        await Token(c);
    }

    [Fact]
    [Trait("Requirement", "UXF-10")]
    public async Task A_notification_escalation_rule_is_created_changed_and_deleted_by_the_notification_administrator()
    {
        await using var host = Host(); using var c = Client(host);
        var chief = MembershipRoleBundles.Find("chief-engineer")!.RoleId;
        // Reads are denied without a session (401) and without notification.read (403).
        using (var anonymous = Client(host, authenticated: false))
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/notification-escalation-rules/options", Ct)).StatusCode);
        await EscalationActor(host, c, []);
        await AssertCode(await c.GetAsync("/api/v1/notification-escalation-rules/options", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await EscalationActor(host, c, ["notification.read"]);
        await AssertCode(await Send(c, EscalationRoute, EscalationRule("FICTIONAL maintenance escalation", chief)), HttpStatusCode.Forbidden, "permission_denied");
        var readOnly = (await c.GetFromJsonAsync<NotificationEscalationRuleOptionsDto>("/api/v1/notification-escalation-rules/options", Ct))!;
        Assert.False(readOnly.CanManage); Assert.Empty(readOnly.People); Assert.True(readOnly.EngineReadsRules); // FINAL-CLEANUP-20261223: the engine reads in-force maintenance-family rules

        await EscalationActor(host, c, ["notification.read", "notification.manage"]);
        var options = (await c.GetFromJsonAsync<NotificationEscalationRuleOptionsDto>("/api/v1/notification-escalation-rules/options", Ct))!;
        Assert.True(options.CanManage); Assert.Contains(options.Roles, r => r.Id == chief && r.System);
        Assert.Equal(NotificationEscalationRulePolicy.SourceKinds, options.SourceKinds);

        var created = await RiskOk<NotificationEscalationRuleDto>(await Send(c, EscalationRoute, EscalationRule("FICTIONAL maintenance escalation", chief)));
        Assert.Equal((true, 120, "chief-engineer", true, 1L), (created.Active, created.WaitMinutes, created.TargetCode, created.TargetAvailable, created.Revision));
        await AssertCode(await Send(c, EscalationRoute, EscalationRule("FICTIONAL maintenance escalation", chief)), HttpStatusCode.Conflict, NotificationEscalationRulePolicy.DuplicateName);
        await AssertCode(await Send(c, EscalationRoute, EscalationRule("FICTIONAL unknown role", Guid.NewGuid())), (HttpStatusCode)422, NotificationEscalationRulePolicy.TargetUnavailable);
        await AssertCode(await Send(c, EscalationRoute, EscalationRule("FICTIONAL too short", chief, minutes: 1)), HttpStatusCode.BadRequest, "validation_failed");

        var page = (await c.GetFromJsonAsync<NotificationEscalationRulePageDto>($"/api/v1/{EscalationRoute}?q=maintenance&active=true&sort=waitMinutes", Ct))!;
        Assert.Contains(page.Items, r => r.Id == created.Id); Assert.True(page.EngineReadsRules);

        // QA-UXF-10: minSeverity sorts by severity rank (INFO < WARNING < CRITICAL), not by the text of the code.
        foreach (var (name, severity) in new[] { ("FICTIONAL sort critical", NotificationEscalationRulePolicy.Critical), ("FICTIONAL sort info", NotificationEscalationRulePolicy.Info) })
            await RiskOk<NotificationEscalationRuleDto>(await Send(c, EscalationRoute, new NotificationEscalationRuleCommand(name, DueNoticePolicy.Drill, severity, 60,
                NotificationEscalationRulePolicy.RoleTarget, chief, null, true, null, null)));
        var bySeverity = (await c.GetFromJsonAsync<NotificationEscalationRulePageDto>($"/api/v1/{EscalationRoute}?q=FICTIONAL&sort=minSeverity", Ct))!.Items.Select(r => r.MinSeverity).ToArray();
        Assert.Equal(bySeverity.OrderBy(NotificationEscalationRulePolicy.Rank).ToArray(), bySeverity);
        Assert.Equal([NotificationEscalationRulePolicy.Info, NotificationEscalationRulePolicy.Warning, NotificationEscalationRulePolicy.Critical], bySeverity.Distinct().ToArray());
        var descending = (await c.GetFromJsonAsync<NotificationEscalationRulePageDto>($"/api/v1/{EscalationRoute}?q=FICTIONAL&sort=minSeverity&dir=desc", Ct))!.Items;
        Assert.Equal(NotificationEscalationRulePolicy.Critical, descending[0].MinSeverity);

        // A person target is checked and shown by its membership id (not limited to the first people of a name-ordered list); the manager sees the
        // person, a reader without manage sees only that the rule targets a person (no name, no membership id).
        await using (var import = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        {
            await using var tx = await import.Database.BeginTransactionAsync(Ct);
            await AccountMembershipFixtures.AddMissingAsync(import, seed.Tenants.Where(t => t.Id == SeedVessel.TenantId), Ct);
            await import.SaveChangesAsync(Ct);
            await tx.CommitAsync(Ct);
        }
        var person = AccountMembershipFixtures.MembershipId(SeedVessel.TenantId);
        await using (var lookup = Db(SeedVessel.TenantId))
            Assert.Equal("Active", (await lookup.AccountMemberships.AsNoTracking().SingleAsync(m => m.Id == person, Ct)).Status);
        var personRule = await RiskOk<NotificationEscalationRuleDto>(await Send(c, EscalationRoute, new NotificationEscalationRuleCommand("FICTIONAL person escalation",
            DueNoticePolicy.Drill, NotificationEscalationRulePolicy.Warning, 60, NotificationEscalationRulePolicy.PersonTarget, null, person, true, null, null)));
        Assert.Equal((person, true), (personRule.TargetMembershipId!.Value, personRule.TargetAvailable));
        await AssertCode(await Send(c, EscalationRoute, new NotificationEscalationRuleCommand("FICTIONAL unknown person", DueNoticePolicy.Drill,
            NotificationEscalationRulePolicy.Warning, 60, NotificationEscalationRulePolicy.PersonTarget, null, Guid.NewGuid(), true, null, null)), (HttpStatusCode)422, NotificationEscalationRulePolicy.TargetUnavailable);
        await EscalationActor(host, c, ["notification.read"]);
        var asReader = (await c.GetFromJsonAsync<NotificationEscalationRuleDto>($"/api/v1/{EscalationRoute}/{personRule.Id}", Ct))!;
        Assert.Equal((NotificationEscalationRulePolicy.PersonTarget, (Guid?)null, (string?)null, true, false),
            (asReader.TargetKind, asReader.TargetMembershipId, asReader.TargetName, asReader.TargetAvailable, asReader.CanManage));
        var readerPage = (await c.GetFromJsonAsync<NotificationEscalationRulePageDto>($"/api/v1/{EscalationRoute}?q=person", Ct))!;
        var listed = Assert.Single(readerPage.Items, r => r.Id == personRule.Id);
        Assert.Null(listed.TargetMembershipId); Assert.Null(listed.TargetName);
        await EscalationActor(host, c, ["notification.read", "notification.manage"]);

        var changed = await RiskOk<NotificationEscalationRuleDto>(await Send(c, $"{EscalationRoute}/{created.Id}", EscalationRule("FICTIONAL maintenance escalation", chief, created.Version, active: false, minutes: 240), update: true));
        Assert.Equal((false, 240, 2L), (changed.Active, changed.WaitMinutes, changed.Revision));
        await AssertCode(await Send(c, $"{EscalationRoute}/{created.Id}", EscalationRule("FICTIONAL maintenance escalation", chief, created.Version), update: true), HttpStatusCode.Conflict, "version_conflict");

        using (var message = new HttpRequestMessage(HttpMethod.Delete, $"/api/v1/{EscalationRoute}/{created.Id}") { Content = JsonContent.Create(new NotificationEscalationRuleVersionCommand(changed.Version)) })
        {
            message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            using var deleted = await c.SendAsync(message, Ct);
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/{EscalationRoute}/{created.Id}", Ct)).StatusCode);

        // Attributed before/after audit of create, change and delete (closed codes only; name and notes withheld).
        await using var db = Db(SeedVessel.TenantId);
        var audits = await db.AuditEvents.AsNoTracking().Where(a => a.ResourceId == created.Id && a.ResourceKind == "NotificationEscalationRule").ToArrayAsync(Ct);
        Assert.True(audits.Length >= 3);
        Assert.All(audits, a => Assert.False(string.IsNullOrEmpty(a.ActorId)));
        Assert.DoesNotContain(audits, a => a.ChangeSummary != null && a.ChangeSummary.Contains("FICTIONAL", StringComparison.Ordinal));
    }
}
