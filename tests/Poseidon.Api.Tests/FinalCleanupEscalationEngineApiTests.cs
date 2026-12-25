using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// FINAL-CLEANUP-20261223 item 1 through the real host (refresh command = the engine run) and owned PostgreSQL: in-force tenant escalation
// rules escalate an unacknowledged notice without an operator route once, to a ROLE or PERSON target, with an attributed before/after audit;
// another tenant's rule and an inactive rule are never read; an unavailable target is recorded visibly once (EscalationIssue) and withdrawn
// when the rule leaves force; the database guard refuses routing changes outside these transitions. Synthetic values only.
public sealed partial class DirectoryWorkspaceTests
{
    private static NotificationEscalationRule EscalationRule(Guid tenant, string name, int wait, Guid? role = null, Guid? person = null, bool active = true,
        string kind = NotificationEscalationRulePolicy.MaintenanceDue, string severity = NotificationEscalationRulePolicy.Warning) => new()
    {
        TenantId = tenant, Id = Guid.NewGuid(), Name = name, SourceKind = kind, MinSeverity = severity, WaitMinutes = wait,
        TargetKind = person != null ? NotificationEscalationRulePolicy.PersonTarget : NotificationEscalationRulePolicy.RoleTarget,
        TargetRoleId = person != null ? null : role, TargetMembershipId = person, Active = active, CreatedBy = "synthetic-inspector",
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
    };

    private async Task<Notification> Advisory() { await using var db = Db(); return await db.Notifications.AsNoTracking().SingleAsync(n => n.Severity == "Warning", Ct); }

    [Fact]
    [Trait("Requirement", "FINAL-CLEANUP-20261223")]
    public async Task An_in_force_tenant_rule_escalates_an_unrouted_notice_once_with_audit_and_ignores_inactive_and_foreign_rules()
    {
        var tenant = seed.Tenants[0].Id; var foreignTenant = seed.Tenants.First(t => t.Id != tenant).Id;
        var master = MembershipRoleBundles.Find("master")!.RoleId; var other = MembershipRoleBundles.Find("read-only")!.RoleId;
        var rule = EscalationRule(tenant, "FICTIONAL advisory escalation", 6, role: master);
        await using (var db = Db()) {
            db.NotificationEscalationRules.AddRange(rule, EscalationRule(tenant, "FICTIONAL inactive faster rule", 5, role: other, active: false));
            await db.SaveChangesAsync(Ct);
        }
        await using (var foreign = Db(foreignTenant)) {
            foreign.NotificationEscalationRules.Add(EscalationRule(foreignTenant, "FICTIONAL foreign faster rule", 5, role: other));
            await foreign.SaveChangesAsync(Ct);
        }
        var clock = new NotificationClock(); await using var host = NotificationHost(clock); using var c = Client(host);
        NotificationPermissions(host.Services); await Token(c);
        // A reader holds the target role on this vessel; without one the target counts as unavailable (see the next test).
        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships = [.. settings.Memberships, new(member.Issuer, "fictional-master-reader", Guid.NewGuid(), member.TenantId,
            ["directory.read", "notification.read", "maintenance.read", "equipment.read"], TenantWideRead: true) { RoleReferences = [master.ToString("D")] }];
        Assert.Equal(HttpStatusCode.OK, (await Send(c, PlansUrl, CurrentCalendar())).StatusCode);
        clock.Current = DateTimeOffset.UtcNow; await RefreshNotifications(c);
        var advisory = await Advisory();
        Assert.Equal("Open", advisory.State); Assert.Null(advisory.EscalationRoleId); Assert.Null(advisory.EscalateAt);

        clock.Current = clock.Current.AddMinutes(5).AddSeconds(30); await RefreshNotifications(c);
        Assert.Equal("Open", (await Advisory()).State); // neither the inactive nor the foreign 5 minute rule is read

        clock.Current = clock.Current.AddMinutes(1); await RefreshNotifications(c); await RefreshNotifications(c);
        advisory = await Advisory();
        Assert.Equal(("Escalated", rule.Id, (Guid?)master), (advisory.State, advisory.EscalationRuleId, advisory.EscalationRoleId));
        Assert.Null(advisory.EscalationMembershipId); Assert.Null(advisory.EscalationIssue);
        var dto = Assert.Single((await Inbox(c)).Items, n => n.Id == advisory.Id);
        Assert.Equal(("Escalated", (Guid?)rule.Id, NotificationEscalationRulePolicy.RoleTarget, (string?)null), (dto.State, dto.EscalationRuleId, dto.EscalationTarget, dto.EscalationIssue));
        // The critical notice keeps its operator route (Notifications:Rules) and is not attributed to the tenant rule.
        var critical = Assert.Single((await Inbox(c)).Items, n => n.Severity == "Critical");
        Assert.Null(critical.EscalationRuleId); Assert.Equal(NotificationEscalationRole, critical.EscalationRoleId);

        await using var check = Db();
        Assert.Single(await check.NotificationEvents.AsNoTracking().Where(e => e.NotificationId == advisory.Id && e.Kind == "Escalated").ToArrayAsync(Ct));
        var audits = await check.AuditEvents.AsNoTracking().Where(a => a.EntityType == nameof(Notification) && a.ResourceId == advisory.Id && a.Action == "Modified").ToArrayAsync(Ct);
        var escalation = Assert.Single(audits, a => a.ChangeSummary!.Contains("\"Escalated\""));
        using var summary = JsonDocument.Parse(escalation.ChangeSummary!);
        var fields = summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!);
        Assert.Equal(("Open", "Escalated"), (fields["State"].GetProperty("before").GetString(), fields["State"].GetProperty("after").GetString()));
        Assert.Equal(JsonValueKind.Null, fields["EscalationTarget"].GetProperty("before").ValueKind);
        Assert.Equal(NotificationEscalationRulePolicy.RoleTarget, fields["EscalationTarget"].GetProperty("after").GetString());
        Assert.Equal(advisory.TenantId, escalation.TenantId); Assert.Equal(SeedVessel.Id, escalation.VesselId);
        Assert.False(string.IsNullOrWhiteSpace(escalation.ActorId));
        Assert.DoesNotContain(rule.Name, escalation.ChangeSummary!); Assert.DoesNotContain(master.ToString("D"), escalation.ChangeSummary!);
    }

    [Fact]
    [Trait("Requirement", "FINAL-CLEANUP-20261223")]
    public async Task An_unavailable_rule_target_is_recorded_visibly_once_and_withdrawn_when_the_rule_leaves_force()
    {
        var tenant = seed.Tenants[0].Id;
        var gone = EscalationRule(tenant, "FICTIONAL rule with an unknown role", 5, role: Guid.NewGuid());
        // A real system bundle that nobody holding the read permissions has on this vessel is no target either: no fallback escalation to it.
        var unread = EscalationRule(tenant, "FICTIONAL rule to an unread bundle", 7, role: MembershipRoleBundles.Find("master")!.RoleId);
        await using (var db = Db()) { db.NotificationEscalationRules.AddRange(gone, unread); await db.SaveChangesAsync(Ct); }
        var clock = new NotificationClock(); await using var host = NotificationHost(clock); using var c = Client(host);
        NotificationPermissions(host.Services); await Token(c);
        Assert.Equal(HttpStatusCode.OK, (await Send(c, PlansUrl, CurrentCalendar())).StatusCode);
        clock.Current = DateTimeOffset.UtcNow; await RefreshNotifications(c);
        clock.Current = clock.Current.AddMinutes(10); await RefreshNotifications(c); await RefreshNotifications(c);
        var advisory = await Advisory();
        Assert.Equal(("Open", NotificationEscalationRulePolicy.TargetUnavailableIssue, (Guid?)gone.Id), (advisory.State, advisory.EscalationIssue, advisory.EscalationRuleId));
        Assert.Null(advisory.EscalationRoleId);
        var dto = Assert.Single((await Inbox(c)).Items, n => n.Id == advisory.Id);
        Assert.Equal(("Open", NotificationEscalationRulePolicy.TargetUnavailableIssue), (dto.State, dto.EscalationIssue));
        await using (var check = Db())
            Assert.Single(await check.NotificationEvents.AsNoTracking().Where(e => e.NotificationId == advisory.Id && e.Kind == "EscalationBlocked").ToArrayAsync(Ct));

        await using (var db = Db()) {
            foreach (var row in await db.NotificationEscalationRules.Where(r => r.Id == gone.Id || r.Id == unread.Id).ToArrayAsync(Ct))
            { row.Active = false; row.Revision++; row.UpdatedAt = DateTimeOffset.UtcNow; }
            await db.SaveChangesAsync(Ct);
        }
        clock.Current = clock.Current.AddMinutes(1); await RefreshNotifications(c); await RefreshNotifications(c);
        advisory = await Advisory();
        Assert.Equal("Open", advisory.State); Assert.Null(advisory.EscalationIssue); Assert.Null(advisory.EscalationRuleId);
        await using var verify = Db();
        Assert.Single(await verify.NotificationEvents.AsNoTracking().Where(e => e.NotificationId == advisory.Id && e.Kind == "EscalationCleared").ToArrayAsync(Ct));
        // Outside the tenant-rule transitions the routing stays immutable (EF guard and database trigger).
        var tracked = await verify.Notifications.SingleAsync(n => n.Id == advisory.Id, Ct);
        tracked.EscalationRoleId = Guid.NewGuid(); tracked.Revision++;
        await Assert.ThrowsAsync<InvalidOperationException>(() => verify.SaveChangesAsync(Ct)); verify.ChangeTracker.Clear();
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => verify.Database.ExecuteSqlRawAsync(
            """UPDATE engagement."Notifications" SET "EscalationRoleId" = gen_random_uuid(), "Revision" = "Revision" + 1 WHERE "Severity" = 'Warning'""", Ct));
    }

    [Fact]
    [Trait("Requirement", "FINAL-CLEANUP-20261223")]
    public async Task A_person_rule_escalates_to_a_reader_membership_who_then_sees_and_acknowledges_only_the_escalated_notice()
    {
        var tenant = seed.Tenants[0].Id;
        var clock = new NotificationClock(); await using var host = NotificationHost(clock); using var c = Client(host);
        NotificationPermissions(host.Services); await Token(c);
        var settings = host.Services.GetRequiredService<FederationSettings>();
        // The signed-in person holds only the escalation role (not the plan's recipient role); a separate eligible owner keeps the plan owned.
        var member = settings.Memberships[0] with { RoleReferences = [NotificationEscalationRole.ToString("D")] };
        settings.Memberships = [member, .. settings.Memberships.Skip(1), new(member.Issuer, "fictional-original-plan-owner", Guid.NewGuid(), member.TenantId,
            ["directory.read", "maintenance.owner.eligible"], VesselGrants: [new(SeedVessel.Id)]) { RoleReferences = [ReviewRole.ToString("D")] }];
        var others = settings.Memberships.Skip(1).ToArray();
        // The signed-in person's own membership row (same issuer/subject/actor id; id derived exactly as the product derives it).
        var person = AccountMembershipIds.For(tenant, member.ActorId);
        await using (var import = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        {
            await using var tx = await import.Database.BeginTransactionAsync(Ct);
            var now = DateTimeOffset.UtcNow;
            import.UserAccounts.Add(new UserAccount { TenantId = tenant, Id = member.ActorId, Issuer = member.Issuer,
                Subject = member.Subject, Source = "ConfigurationImport", CreatedAt = now });
            import.AccountMemberships.Add(new AccountMembership { TenantId = tenant, Id = person, AccountId = member.ActorId, Status = "Active",
                StatusReason = "SyntheticFixture", StatusChangedAt = now, AccessRevision = 0, Source = "ConfigurationImport", CreatedAt = now,
                RoleContext = ActorResolver.TrustedRoleContext(member.RoleReferences), ActiveCompanyId = member.ActiveCompanyId });
            // The imported scope snapshot equals the operator grant, so the signed-in person keeps exactly the configured scope.
            foreach (var grant in member.VesselGrants ?? [])
                import.AccountMembershipVesselGrants.Add(new AccountMembershipVesselGrant { TenantId = tenant, MembershipId = person, VesselId = grant.VesselId, CanEdit = grant.CanEdit });
            await import.SaveChangesAsync(Ct); await tx.CommitAsync(Ct);
        }
        var rule = EscalationRule(tenant, "FICTIONAL person escalation", 5, person: person);
        await using (var db = Db()) { db.NotificationEscalationRules.Add(rule); await db.SaveChangesAsync(Ct); }
        Assert.Equal(HttpStatusCode.OK, (await Send(c, PlansUrl, CurrentCalendar())).StatusCode);
        clock.Current = DateTimeOffset.UtcNow; await RefreshNotifications(c);
        var advisoryId = (await Advisory()).Id;

        // A reader: the same person without notification.manage (so Visible() cannot take the manager branch).
        void AsReader(bool reader) => settings.Memberships = [reader ? member with { Permissions = member.Permissions.Where(p => p != "notification.manage").ToArray() } : member, .. others];
        AsReader(true);
        Assert.DoesNotContain((await Inbox(c)).Items, n => n.Id == advisoryId); // not escalated yet: neither recipient nor target
        AsReader(false);
        clock.Current = clock.Current.AddMinutes(6); await RefreshNotifications(c); await RefreshNotifications(c);
        var advisory = await Advisory();
        Assert.Equal(("Escalated", (Guid?)person, (Guid?)null, (Guid?)rule.Id), (advisory.State, advisory.EscalationMembershipId, advisory.EscalationRoleId, advisory.EscalationRuleId));
        await using (var check = Db())
            Assert.Single(await check.NotificationEvents.AsNoTracking().Where(e => e.NotificationId == advisoryId && e.Kind == "Escalated").ToArrayAsync(Ct));

        AsReader(true);
        var seen = Assert.Single((await Inbox(c)).Items, n => n.Id == advisoryId);
        Assert.Equal(("Escalated", NotificationEscalationRulePolicy.PersonTarget), (seen.State, seen.EscalationTarget));
        using (var ack = await Send(c, NotificationPath($"/{advisoryId}/acknowledge"), new NotificationAckCommand(seen.Version), Guid.NewGuid().ToString()))
            Assert.Equal(HttpStatusCode.OK, ack.StatusCode);
        Assert.Equal("Acknowledged", (await Advisory()).State);
    }
}
