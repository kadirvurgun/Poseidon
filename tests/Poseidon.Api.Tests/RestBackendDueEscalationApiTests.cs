using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// REST-BACKEND-20261224 item 1 through the real host and owned PostgreSQL: in-force company escalation rules (UXF-10) escalate due reminders of every
// NP-03 family once per record and date, only to a target that may read the record; an unavailable or non-reading target is recorded visibly
// (NO_RECIPIENT, level RULE) and told once it may read; inactive and foreign-tenant rules are never read; a reminder rule with its own escalation
// role keeps that route; every write carries a before/after audit without names. All people, records and rules are FICTIONAL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] AllDueReaderRights = ["directory.read", "mode.tug", "mode.cross", "certificate.read", "crew.read", "crew.certificate.read", "crew.identity.read",
        SafetyRecordPolicy.ReadPermission, "training.read", MocPolicy.ReadPermission];

    // Tenant-wide reader of every due family, holding one role bundle.
    private Membership DueReader(int place, Guid actor, string bundle, string[]? permissions = null) =>
        new(MemberIssuer, "due-escalation-person-" + place, actor, seed.Tenants[0].Id, permissions ?? AllDueReaderRights, TenantWideRead: true, VesselGrants: [new(SeedVessel.Id, false)])
        { ActorKind = "Human", RoleReferences = [RoleOf(bundle)] };

    // Company escalation rules of the due families in force from earlier tests of this collection are taken out of force (both tenants).
    private async Task QuietDueEscalationRules()
    {
        foreach (var tenant in new[] { seed.Tenants[0].Id, seed.Tenants.First(t => t.Id != seed.Tenants[0].Id).Id })
        {
            await using var db = Db(tenant);
            foreach (var r in await db.NotificationEscalationRules.Where(r => r.Active && NotificationEscalationRulePolicy.DueSourceKinds.Contains(r.SourceKind)).ToArrayAsync(Ct))
            { r.Active = false; r.Revision++; r.UpdatedAt = DateTimeOffset.UtcNow; }
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task<NotificationEscalationRule> DueEscalationRule(Guid tenant, string name, int wait, string kind, Guid? role = null, Guid? person = null, bool active = true)
    {
        var rule = EscalationRule(tenant, name, wait, role, person, active, kind, NotificationEscalationRulePolicy.Info);
        await using var db = Db(tenant); db.NotificationEscalationRules.Add(rule); await db.SaveChangesAsync(Ct); return rule;
    }

    // The membership row of an operator person, as the product derives it (needed for a PERSON target).
    private async Task<Guid> MembershipRow(Membership m)
    {
        var tenant = m.TenantId; var id = AccountMembershipIds.For(tenant, m.ActorId);
        await using var import = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true);
        await using var tx = await import.Database.BeginTransactionAsync(Ct); var now = DateTimeOffset.UtcNow;
        import.UserAccounts.Add(new UserAccount { TenantId = tenant, Id = m.ActorId, Issuer = m.Issuer, Subject = m.Subject, Source = "ConfigurationImport", CreatedAt = now });
        import.AccountMemberships.Add(new AccountMembership { TenantId = tenant, Id = id, AccountId = m.ActorId, Status = "Active", StatusReason = "SyntheticFixture", StatusChangedAt = now,
            AccessRevision = 0, Source = "ConfigurationImport", CreatedAt = now, RoleContext = ActorResolver.TrustedRoleContext(m.RoleReferences), ActiveCompanyId = m.ActiveCompanyId });
        foreach (var grant in m.VesselGrants ?? [])
            import.AccountMembershipVesselGrants.Add(new AccountMembershipVesselGrant { TenantId = tenant, MembershipId = id, VesselId = grant.VesselId, CanEdit = grant.CanEdit });
        await import.SaveChangesAsync(Ct); await tx.CommitAsync(Ct); return id;
    }

    // One FICTIONAL record of the family that falls due in 20 days, for the families the synthetic seed holds no record of (crew certificates and
    // drills come from the seed). A temporary MoC is written the way DueNoticeQaTests writes one: a controlled fixture, not a business write.
    private async Task DueRecordOf(string source, DateOnly today, Guid tenant)
    {
        if (source == DueNoticePolicy.VesselCertificate) { await Certificate(today.AddDays(20)); return; }
        await using var db = Db();
        if (source == DueNoticePolicy.TrainingItem)
        {
            db.HrTrainingPlanItems.Add(new HrTrainingPlanItem { TenantId = tenant, Id = Guid.NewGuid(), PersonId = SeedVessel.Id, VesselId = SeedVessel.Id, Title = "FICTIONAL due training",
                DueDate = today.AddDays(20), CreatedBy = "synthetic-test", CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(Ct); return;
        }
        if (source != DueNoticePolicy.TemporaryMoc) return;
        var id = Guid.NewGuid(); var due = new DateTimeOffset(today.AddDays(20), new(8, 0), TimeSpan.Zero);
        var text = System.Text.Json.JsonSerializer.Serialize(new MocContent("FICTIONAL", "FICTIONAL", null, null, null, [SeedVessel.Id], [], [], null, null, true, due, [], [], null, null, [], null, []), RiskCommands.Json);
        await Raw(db, """
            INSERT INTO hse."MocRecords" ("TenantId","VesselId","Id","MocNo","Revision","State","ContentJson","Hash","AuthorsJson","SubmittedBy","SubmittedRevision","RiskRevision","ApprovedRevision","CreatedBy","ActorId","SavedAt","Provenance")
            VALUES ({0},{1},{2},{3},2,'APPROVED',{4},'x','[]',{5},1,1,2,{5},{6},now(),'UserDeclaredUnverified')
            """, tenant, SeedVessel.Id, id, "FICTIONAL-" + id.ToString("N")[..8], text, Guid.NewGuid(), Guid.NewGuid());
    }

    [Theory]
    [InlineData(DueNoticePolicy.VesselCertificate)]
    [InlineData(DueNoticePolicy.CrewCertificate)]
    [InlineData(DueNoticePolicy.Drill)]
    [InlineData(DueNoticePolicy.TrainingItem)]
    [InlineData(DueNoticePolicy.TemporaryMoc)]
    [Trait("Requirement", "REST-BACKEND-20261224")]
    public async Task A_company_rule_escalates_every_due_family_once_to_its_reader_target_and_ignores_inactive_and_foreign_rules(string source)
    {
        await QuietDueEscalationRules(); await using var s = await Stage(new() { Configured = false });
        Guid reader = Guid.NewGuid(), target = Guid.NewGuid(), bystander = Guid.NewGuid();
        var foreignTenant = seed.Tenants.First(t => t.Id != s.Tenant).Id;
        s.Settings.Memberships[1] = DueReader(1, reader, "dpa-hseq"); s.Settings.Memberships[2] = DueReader(2, target, "shore-ops"); s.Settings.Memberships[3] = DueReader(3, bystander, "read-only");
        // Everything that falls due in three years, is overdue or has no date, told in the app to the dpa-hseq role; no escalation role of its own.
        await DueRecordOf(source, s.Today, s.Tenant);
        var rule = await NoticeRule(s.Client, s.Settings, InAppNotice with { Name = "FICTIONAL " + source, Source = source, ThresholdDays = [1095], NotifyOverdue = true });
        var start = s.Clock.Now; await s.Check();
        Guid[] records;
        await using (var db = Db())
            records = await db.DueNoticeEmissions.AsNoTracking().Where(e => e.RuleId == rule.Id && e.Level == DueNoticePolicy.Primary && e.State == DueNoticePolicy.Raised).Select(e => e.RecordId).Distinct().ToArrayAsync(Ct);
        Assert.NotEmpty(records);

        var company = await DueEscalationRule(s.Tenant, "FICTIONAL due escalation " + source, 10, source, role: MembershipRoleBundles.Find("shore-ops")!.RoleId);
        await DueEscalationRule(s.Tenant, "FICTIONAL inactive faster " + source, 5, NotificationEscalationRulePolicy.AnyKind, role: MembershipRoleBundles.Find("read-only")!.RoleId, active: false);
        await DueEscalationRule(foreignTenant, "FICTIONAL foreign faster " + source, 5, NotificationEscalationRulePolicy.AnyKind, role: MembershipRoleBundles.Find("read-only")!.RoleId);
        async Task<DueNoticeEmission[]> Ruled() { await using var db = Db(); return await db.DueNoticeEmissions.AsNoTracking().Where(e => e.Level == DueNoticePolicy.RuleEscalation && records.Contains(e.RecordId)).ToArrayAsync(Ct); }

        s.Clock.Now = start.AddMinutes(6); await s.Check();
        Assert.Empty(await Ruled()); // neither the inactive nor the foreign 5 minute rule is read
        s.Clock.Now = start.AddMinutes(11);
        // Two instances at the same time and a repeated run still give one escalation per record and date.
        await Task.WhenAll(s.Check(), s.Check()); await s.Check();
        var ruled = await Ruled();
        Assert.Equal(records.Order(), ruled.Select(e => e.RecordId).Distinct().Order());
        Assert.Equal(ruled.Length, ruled.Select(e => e.OccurrenceKey).Distinct().Count());
        Assert.All(ruled, e => Assert.Equal((DueNoticePolicy.Raised, (Guid?)company.Id, NotificationEscalationRulePolicy.RoleTarget, source), (e.State, e.EscalationRuleId, e.Role, e.Source)));
        await using (var db = Db())
        {
            var told = await db.InboxNotices.AsNoTracking().Where(n => records.Contains(n.RecordId) && n.Topic == DueNoticePolicy.Escalated).ToArrayAsync(Ct);
            Assert.All(told, n => Assert.Equal(target, n.RecipientId));
            Assert.Equal(records.Order(), told.Select(n => n.RecordId).Distinct().Order());
            Assert.False(await db.InboxNotices.AnyAsync(n => n.RecipientId == bystander, Ct));
            // System actor, before/after state, target kind only: no rule name, role id or person on the trail.
            var ids = ruled.Select(e => e.Id).ToArray();
            var audit = await db.AuditEvents.AsNoTracking().Where(a => a.EntityType == nameof(DueNoticeEmission) && ids.Contains(a.ResourceId!.Value)).ToArrayAsync(Ct);
            Assert.Equal(ids.Length, audit.Length);
            Assert.All(audit, a =>
            {
                Assert.Equal((DueNoticeEvaluator.ActorId, "System"), (a.ActorId, a.ActorType)); Assert.Contains("\"RULE\"", a.ChangeSummary!); Assert.Contains("\"ROLE\"", a.ChangeSummary!);
                Assert.DoesNotContain(company.Name, a.ChangeSummary!); Assert.DoesNotContain(company.Id.ToString("D"), a.ChangeSummary!);
                Assert.DoesNotContain(company.TargetRoleId!.Value.ToString("D"), a.ChangeSummary!); Assert.DoesNotContain(target.ToString("D"), a.ChangeSummary!);
            });
        }
        await QuietDueEscalationRules(); await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "REST-BACKEND-20261224")]
    public async Task A_person_target_that_may_not_read_the_record_is_shown_as_unavailable_and_told_once_it_may()
    {
        await QuietDueEscalationRules(); await using var s = await Stage(new() { Configured = false });
        Guid reader = Guid.NewGuid(), target = Guid.NewGuid();
        s.Settings.Memberships[1] = DueReader(1, reader, "dpa-hseq", CertificateReaderRights);
        var blind = DueReader(2, target, "read-only", ["directory.read", "mode.tug", "mode.cross"]) with { TenantWideRead = false };
        s.Settings.Memberships[2] = blind; var membership = await MembershipRow(blind);
        await NoticeRule(s.Client, s.Settings, InAppNotice with { ThresholdDays = [30] }); var start = s.Clock.Now;
        var id = await Certificate(s.Today.AddDays(20)); await s.Check();
        var company = await DueEscalationRule(s.Tenant, "FICTIONAL person due escalation", 5, DueNoticePolicy.VesselCertificate, person: membership);
        async Task<DueNoticeEmission> Ruled() { await using var db = Db(); return await db.DueNoticeEmissions.AsNoTracking().SingleAsync(e => e.Level == DueNoticePolicy.RuleEscalation && e.RecordId == id, Ct); }
        async Task<int> Audits(Guid emission) { await using var db = Db(); return await db.AuditEvents.CountAsync(a => a.EntityType == nameof(DueNoticeEmission) && a.ResourceId == emission, Ct); }

        // The person exists but may not read certificates: nothing is passed on, and the reminder says so once.
        s.Clock.Now = start.AddMinutes(6); await s.Check(); await s.Check();
        var blocked = await Ruled();
        Assert.Equal((DueNoticePolicy.NoRecipient, 0, (Guid?)company.Id, NotificationEscalationRulePolicy.PersonTarget), (blocked.State, blocked.RecipientCount, blocked.EscalationRuleId, blocked.Role));
        Assert.Equal(0, await Inbox(id, target)); Assert.Equal(1, await Audits(blocked.Id));
        // Administrators see it on the delivery grid as a company-rule escalation that reached nobody.
        var plain = s.Settings.Memberships[0]; await NoticeActor(s.Client, s.Settings, plain, Guid.NewGuid(), [.. RulePermissions, "certificate.read"]);
        var page = (await s.Client.GetFromJsonAsync<DueNoticeEmissionPageDto>("/api/v1/due-notices/deliveries?state=NO_RECIPIENT&limit=100", Ct))!;
        Assert.Contains(page.Items, e => e.Id == blocked.Id && e is { Level: DueNoticePolicy.RuleEscalation, State: DueNoticePolicy.NoRecipient });
        s.Settings.Memberships[0] = plain;

        // The person may read certificates now: told once, in the escalation topic, with a before/after audit without the person or the rule.
        s.Settings.Memberships[2] = blind with { Permissions = CertificateReaderRights }; await s.Check(); await s.Check();
        var raised = await Ruled();
        Assert.Equal((DueNoticePolicy.Raised, 1, blocked.Id), (raised.State, raised.RecipientCount, raised.Id));
        Assert.Equal(1, await Inbox(id, target, DueNoticePolicy.Escalated)); Assert.Equal(2, await Audits(blocked.Id));
        await using (var db = Db())
        {
            var change = await db.AuditEvents.AsNoTracking().Where(a => a.EntityType == nameof(DueNoticeEmission) && a.ResourceId == blocked.Id && a.Action == "Modified").SingleAsync(Ct);
            Assert.Contains("\"NO_RECIPIENT\"", change.ChangeSummary!); Assert.Contains("\"RAISED\"", change.ChangeSummary!);
            Assert.DoesNotContain(membership.ToString("D"), change.ChangeSummary!); Assert.DoesNotContain(target.ToString("D"), change.ChangeSummary!); Assert.DoesNotContain(company.Name, change.ChangeSummary!);
            // A raised escalation is immutable (EF guard) and the database refuses a RULE row without its rule.
            var tracked = await db.DueNoticeEmissions.SingleAsync(e => e.Id == blocked.Id, Ct); tracked.Role = NotificationEscalationRulePolicy.RoleTarget;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct)); db.ChangeTracker.Clear();
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                """UPDATE engagement."DueNoticeEmissions" SET "EscalationRuleId" = NULL WHERE "Level" = 'RULE'""", Ct));
        }
        await QuietDueEscalationRules(); await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "REST-BACKEND-20261224")]
    public async Task Foreign_and_inactive_rules_are_never_read_and_a_reminder_rule_with_its_own_escalation_role_keeps_that_route()
    {
        await QuietDueEscalationRules(); await using var s = await Stage(new() { Configured = false });
        Guid reader = Guid.NewGuid(), office = Guid.NewGuid(); var foreignTenant = seed.Tenants.First(t => t.Id != s.Tenant).Id;
        s.Settings.Memberships[1] = DueReader(1, reader, "dpa-hseq", CertificateReaderRights); s.Settings.Memberships[2] = DueReader(2, office, "shore-ops", CertificateReaderRights);
        var shoreOps = MembershipRoleBundles.Find("shore-ops")!.RoleId;
        await DueEscalationRule(foreignTenant, "FICTIONAL foreign due escalation", 5, NotificationEscalationRulePolicy.AnyKind, role: shoreOps);
        await DueEscalationRule(s.Tenant, "FICTIONAL inactive due escalation", 5, DueNoticePolicy.VesselCertificate, role: shoreOps, active: false);
        await NoticeRule(s.Client, s.Settings, InAppNotice with { ThresholdDays = [30] }); var start = s.Clock.Now;
        var quiet = await Certificate(s.Today.AddDays(20)); await s.Check();
        s.Clock.Now = start.AddMinutes(30); await s.Check();
        async Task<int> RuleRows(Guid record) { await using var db = Db(); return await db.DueNoticeEmissions.CountAsync(e => e.Level == DueNoticePolicy.RuleEscalation && e.RecordId == record, Ct); }
        Assert.Equal(0, await RuleRows(quiet)); Assert.Equal(0, await Inbox(quiet, office));

        // The company's own reminder route (escalation role + days) takes precedence over an in-force company escalation rule.
        await QuietNotices(); await NoticeRule(s.Client, s.Settings, InAppNotice with { ThresholdDays = [30], EscalationRole = "shore-ops", EscalateAfterDays = 7 });
        await DueEscalationRule(s.Tenant, "FICTIONAL in-force due escalation", 5, DueNoticePolicy.VesselCertificate, role: shoreOps);
        var routed = await Certificate(s.Today.AddDays(21)); await s.Check(); s.Clock.Now = s.Clock.Now.AddMinutes(30); await s.Check();
        Assert.Equal(0, await RuleRows(routed)); Assert.Equal(0, await Inbox(routed, office));
        await QuietDueEscalationRules(); await QuietNotices();
    }
}
