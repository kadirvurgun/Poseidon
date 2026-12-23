using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-03: the company approves a reminder rule, the server tells the people who may read the record, once, in the app and by e-mail. Real host,
// antiforgery and owned PostgreSQL; every person, vessel record and address is FICTIONAL.
public sealed partial class DirectoryWorkspaceTests
{
    private sealed class NoticeTransport : IIdentityMailTransport
    {
        public bool Configured { get; set; } = true;
        public Queue<IdentityMailOutcome> Script { get; } = new();
        public List<IdentityMailMessage> Sent { get; } = [];
        public Task<IdentityMailOutcome> SendAsync(IdentityMailMessage message, CancellationToken ct)
        {
            var outcome = Script.TryDequeue(out var next) ? next : IdentityMailOutcome.Accepted;
            if (outcome == IdentityMailOutcome.Accepted) Sent.Add(message);
            return Task.FromResult(outcome);
        }
    }
    private static string RoleOf(string bundle) => MembershipRoleBundles.Find(bundle)!.RoleId.ToString("D");
    private static readonly string[] CertificateReaderRights = ["directory.read", "mode.tug", "mode.cross", "certificate.read"];
    private static readonly DueNoticeRuleContent CertificateNotice = new("FICTIONAL certificate reminder", DueNoticePolicy.VesselCertificate, [90, 60, 30], true, "dpa-hseq", "shore-ops", 7,
        [DueNoticePolicy.InApp, DueNoticePolicy.Email], false, true);

    // The background loop is off: the tests drive every run.
    private WebApplicationFactory<Program> NoticeHost(NoticeTransport mail, MembershipClock clock) => MembershipHost(clock, s => { s.RemoveAll<IIdentityMailTransport>(); s.AddSingleton<IIdentityMailTransport>(mail); })
        .WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["InvitationDelivery:Enabled"] = "true", ["InvitationDelivery:PublicBaseUrl"] = "https://poseidon.example.invalid", ["InvitationDelivery:SmtpHost"] = "127.0.0.1", ["InvitationDelivery:SmtpPort"] = "1",
            ["InvitationDelivery:Security"] = "None", ["InvitationDelivery:From"] = "noreply@example.invalid", ["InvitationDelivery:PollSeconds"] = "3600", ["DueNotices:Enabled"] = "false"
        })));
    // The membership host knows its callers by subject; "synthetic" is the membership at place 0.
    private static HttpClient NoticeClient(WebApplicationFactory<Program> host) { var c = Client(host, false); c.DefaultRequestHeaders.Add("X-Membership-Subject", "synthetic"); return c; }
    // Operator people of the tenant at the places 1-4 of the membership host; place 0 is the person who uses the client.
    private void Person(FederationSettings settings, int place, Guid actor, string bundle, string[] permissions, Guid? vessel = null) =>
        settings.Memberships[place] = new(MemberIssuer, "notice-person-" + place, actor, seed.Tenants[0].Id, permissions, VesselGrants: [new(vessel ?? SeedVessel.Id, false)]) { ActorKind = "Human", RoleReferences = [RoleOf(bundle)] };
    private async Task NoticeActor(HttpClient c, FederationSettings settings, Membership plain, Guid actor, params string[] permissions)
    {
        settings.Memberships[0] = plain with { ActorId = actor, ActorKind = "Human", Permissions = [.. plain.Permissions.Except(RulePermissions), .. permissions] };
        await Token(c);
    }
    private async Task<DueNoticeRuleDto> NoticeRule(HttpClient c, FederationSettings settings, DueNoticeRuleContent content, Guid? ruleKey = null)
    {
        var before = settings.Memberships[0];
        await NoticeActor(c, settings, before, Guid.NewGuid(), RulePermissions);
        var draft = await RiskOk<DueNoticeRuleDto>(await Send(c, "due-notices/rules", new DueNoticeRuleCommand(Guid.NewGuid(), ruleKey ?? Guid.NewGuid(), null, content)));
        await NoticeActor(c, settings, before, Guid.NewGuid(), RulePermissions);
        var approved = await RiskOk<DueNoticeRuleDto>(await DecideNotice(c, draft));
        settings.Memberships[0] = before; await Token(c); return approved;
    }
    private Task<HttpResponseMessage> DecideNotice(HttpClient c, DueNoticeRuleDto r, string decision = "APPROVE") => Send(c, $"due-notices/rules/{r.Id}/decision", new DueNoticeRuleDecisionCommand(r.Version, r.Hash, decision, OpenWhy));
    // The database is shared by the collection: rules and queued messages of an earlier test end before the next one starts.
    private async Task QuietNotices()
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow;
        foreach (var r in await db.DueNoticeRules.Where(r => r.State == "APPROVED").ToArrayAsync(Ct)) { r.State = "WITHDRAWN"; r.EndedBy = Guid.NewGuid(); r.EndedAt = now; r.EndReason = "FICTIONAL end of a test"; }
        foreach (var d in await db.NoticeDeliveries.Where(d => d.State == "QUEUED").ToArrayAsync(Ct))
        { d.State = "CANCELLED"; d.LastErrorCode = NoticeDeliveryPolicy.RuleEnded; d.ProtectedPayload = null; d.LeaseUntil = null; d.CompletedAt = now; }
        await db.SaveChangesAsync(Ct);
    }
    // A FICTIONAL certificate, or the next revision of one with another date.
    private async Task<Guid> Certificate(DateOnly? expiry, Guid? id = null)
    {
        await using var db = Db(); await using var tx = await db.Database.BeginTransactionAsync(Ct);
        var head = id == null ? null : await db.VesselCertificates.SingleAsync(x => x.Id == id, Ct);
        if (head == null) db.VesselCertificates.Add(head = new() { TenantId = SeedVessel.TenantId, VesselId = SeedVessel.Id, Id = Guid.NewGuid() }); else head.Revision++;
        await db.SaveChangesAsync(Ct);
        db.VesselCertificateRevisions.Add(new() { TenantId = head.TenantId, VesselId = head.VesselId, CertificateId = head.Id, Revision = head.Revision, RecordVersion = head.Version, ContentJson = "{\"certificateNumber\":\"FICTIONAL-SECRET-NO\"}",
            Hash = RegisterStorage.Hash("{}"), SourceVersion = VesselCertificatePolicy.SourceVersion, ExpiryDate = expiry, SavedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(Ct); await tx.CommitAsync(Ct); return head.Id;
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_due_certificate_is_told_once_to_the_people_who_may_read_it_and_again_after_a_renewal()
    {
        await QuietNotices(); var clock = new MembershipClock(DateTimeOffset.UtcNow); var today = DateOnly.FromDateTime(clock.Now.UtcDateTime); var mail = new NoticeTransport();
        await using var host = NoticeHost(mail, clock); using var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        Guid reader = Guid.NewGuid(), blind = Guid.NewGuid(), elsewhere = Guid.NewGuid(), office = Guid.NewGuid();
        var other = seed.Vessels.First(v => v.TenantId == SeedVessel.TenantId && v.Id != SeedVessel.Id);
        Person(settings, 1, reader, "dpa-hseq", CertificateReaderRights); Person(settings, 2, blind, "dpa-hseq", ["directory.read", "mode.tug", "mode.cross"]);
        Person(settings, 3, elsewhere, "dpa-hseq", CertificateReaderRights, other.Id); Person(settings, 4, office, "shore-ops", CertificateReaderRights);
        var address = $"fictional-{reader:N}@example.invalid"; await LocalCredential(reader, address);
        var id = await Certificate(today.AddDays(45)); var unknown = await Certificate(null); var far = await Certificate(today.AddDays(400));
        var evaluator = host.Services.GetRequiredService<DueNoticeEvaluator>(); var dispatcher = host.Services.GetRequiredService<NoticeDeliveryDispatcher>(); var tenant = seed.Tenants[0].Id;
        // No approved rule: nothing is told.
        Assert.Equal(0, (await evaluator.RunTenantAsync(tenant, Ct)).Raised);
        var rule = await NoticeRule(c, settings, CertificateNotice);
        // Two instances at the same time and a repeated run still give one reminder.
        await Task.WhenAll(evaluator.RunTenantAsync(tenant, Ct), evaluator.RunTenantAsync(tenant, Ct)); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db())
        {
            var emission = await db.DueNoticeEmissions.SingleAsync(e => e.RecordId == id, Ct);
            Assert.Equal(("D60", "PRIMARY", "RAISED", 1, rule.Id), (emission.Step, emission.Level, emission.State, emission.RecipientCount, emission.RuleId));
            var notice = await db.InboxNotices.SingleAsync(n => n.RecordId == id, Ct);
            Assert.Equal((reader, DueNoticePolicy.DueSoon, (DateOnly?)today.AddDays(45)), (notice.RecipientId, notice.Topic, notice.DueDate));
            // Without a date: needs review, in the app only, so that old records do not fill a mailbox.
            Assert.Equal(DueNoticePolicy.Review, (await db.InboxNotices.SingleAsync(n => n.RecordId == unknown, Ct)).Topic);
            Assert.False(await db.NoticeDeliveries.AnyAsync(d => d.Channel == "EMAIL" && db.DueNoticeEmissions.Any(e => e.Id == d.EmissionId && e.RecordId == unknown), Ct));
            Assert.False(await db.DueNoticeEmissions.AnyAsync(e => e.RecordId == far, Ct));
            Assert.False(await db.InboxNotices.AnyAsync(n => n.RecipientId == blind || n.RecipientId == elsewhere || n.RecipientId == office, Ct));
            var queued = await db.NoticeDeliveries.SingleAsync(d => d.EmissionId == emission.Id && d.Channel == "EMAIL", Ct);
            Assert.Equal("QUEUED", queued.State); Assert.DoesNotContain("example.invalid", queued.ProtectedPayload!, StringComparison.Ordinal);
            // The system actor is on the audit trail; the address and the person are not.
            var audit = await db.AuditEvents.Where(x => x.ActorId == DueNoticeEvaluator.ActorId && (x.EntityType == "NoticeDelivery" || x.EntityType == "DueNoticeEmission")).ToArrayAsync(Ct);
            Assert.NotEmpty(audit);
            Assert.All(audit, x => { Assert.Equal("System", x.ActorType); Assert.DoesNotContain("example.invalid", x.ChangeSummary, StringComparison.Ordinal); Assert.DoesNotContain(reader.ToString("D"), x.ChangeSummary, StringComparison.Ordinal); });
        }
        while (await dispatcher.RunOnceAsync(Ct) > 0) { }
        var sent = Assert.Single(mail.Sent, m => m.Body.Contains(id.ToString("D"), StringComparison.Ordinal)); Assert.Equal(address, sent.To);
        Assert.Contains(SeedVessel.Name, sent.Body, StringComparison.Ordinal); Assert.Contains("https://poseidon.example.invalid/app/certificate-command-center/", sent.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("FICTIONAL-SECRET-NO", sent.Body, StringComparison.Ordinal);

        // Nobody opened it: after the delay, and not before, the office role is told once.
        clock.Now = clock.Now.AddDays(6); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.False(await db.InboxNotices.AnyAsync(n => n.RecordId == id && n.RecipientId == office, Ct));
        clock.Now = clock.Now.AddDays(2); await evaluator.RunTenantAsync(tenant, Ct); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.Equal(DueNoticePolicy.Escalated, (await db.InboxNotices.SingleAsync(n => n.RecordId == id && n.RecipientId == office, Ct)).Topic);

        // A renewal within the same threshold is a new date and is told again, once.
        await Certificate(today.AddDays(50), id); await evaluator.RunTenantAsync(tenant, Ct); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.Equal(2, await db.DueNoticeEmissions.CountAsync(e => e.RecordId == id && e.Level == "PRIMARY", Ct));

        // Administrators see what became of it; the address and the record id are not part of it.
        var plain = settings.Memberships[0]; await NoticeActor(c, settings, plain, Guid.NewGuid(), [.. RulePermissions, "certificate.read"]);
        var raw = await c.GetStringAsync($"/api/v1/due-notices/deliveries?vesselId={SeedVessel.Id}&source=VESSEL_CERTIFICATE", Ct);
        Assert.DoesNotContain("example.invalid", raw, StringComparison.Ordinal); Assert.DoesNotContain(id.ToString("D"), raw, StringComparison.Ordinal);
        var page = await c.GetFromJsonAsync<DueNoticeEmissionPageDto>("/api/v1/due-notices/deliveries?state=SENT", Ct);
        Assert.Contains(page!.Items, e => e.DueDate == today.AddDays(45) && e.Deliveries.Any(d => d is { Channel: "EMAIL", State: "SENT", Attempts: 1 }));
        await NoticeActor(c, settings, plain, Guid.NewGuid()); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/due-notices/deliveries", Ct)).StatusCode);

        // The inbox shows the reminder while the person may read such records and masks it afterwards.
        settings.Memberships[1] = settings.Memberships[1] with { ActorId = Guid.NewGuid() };
        await NoticeActor(c, settings, plain, reader, "certificate.read");
        Assert.Contains((await c.GetFromJsonAsync<InboxNoticePageDto>("/api/v1/me/notices", Ct))!.Items, n => n.RecordId == id && n is { Masked: false, DueDate: not null });
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Except(["certificate.read"])] };
        Assert.All((await c.GetFromJsonAsync<InboxNoticePageDto>("/api/v1/me/notices", Ct))!.Items, n => Assert.True(n is { Masked: true, RecordId: null, Href: null, DueDate: null }));
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_queued_message_is_checked_again_before_it_is_sent_and_failures_are_bounded()
    {
        await QuietNotices(); var clock = new MembershipClock(DateTimeOffset.UtcNow); var today = DateOnly.FromDateTime(clock.Now.UtcDateTime); var mail = new NoticeTransport();
        await using var host = NoticeHost(mail, clock); using var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var reader = Guid.NewGuid();
        Person(settings, 1, reader, "dpa-hseq", CertificateReaderRights); foreach (var i in new[] { 2, 3, 4 }) Person(settings, i, Guid.NewGuid(), "read-only", ["directory.read"]);
        await LocalCredential(reader, $"fictional-{reader:N}@example.invalid");
        await NoticeRule(c, settings, CertificateNotice with { ThresholdDays = [14], EscalationRole = null, EscalateAfterDays = null });
        var evaluator = host.Services.GetRequiredService<DueNoticeEvaluator>(); var dispatcher = host.Services.GetRequiredService<NoticeDeliveryDispatcher>(); var tenant = seed.Tenants[0].Id;
        async Task<NoticeDelivery> Mail(Guid record)
        {
            await using var db = Db();
            return await db.NoticeDeliveries.AsNoTracking().Where(d => d.Channel == "EMAIL" && db.DueNoticeEmissions.Any(e => e.Id == d.EmissionId && e.RecordId == record)).OrderByDescending(d => d.CreatedAt).FirstAsync(Ct);
        }
        async Task Drain() { while (await dispatcher.RunOnceAsync(Ct) > 0) { } }

        // The certificate was renewed after the message was written.
        var renewed = await Certificate(today.AddDays(3)); await evaluator.RunTenantAsync(tenant, Ct); await Certificate(today.AddDays(700), renewed); await Drain(); var row = await Mail(renewed);
        Assert.Equal(("CANCELLED", NoticeDeliveryPolicy.SourceChanged, (string?)null), (row.State, row.LastErrorCode, row.ProtectedPayload));
        // The person lost the right to read certificates.
        var lost = await Certificate(today.AddDays(4)); await evaluator.RunTenantAsync(tenant, Ct); var full = settings.Memberships[1];
        settings.Memberships[1] = full with { Permissions = ["directory.read"] }; await Drain(); row = await Mail(lost);
        Assert.Equal(("CANCELLED", NoticeDeliveryPolicy.NoAccess), (row.State, row.LastErrorCode)); settings.Memberships[1] = full;
        Assert.DoesNotContain(mail.Sent, m => m.Body.Contains(renewed.ToString("D"), StringComparison.Ordinal) || m.Body.Contains(lost.ToString("D"), StringComparison.Ordinal));
        // Five attempts with growing pauses, then FAILED; nothing is sent before the pause ends.
        var refused = await Certificate(today.AddDays(5)); await evaluator.RunTenantAsync(tenant, Ct); for (var i = 0; i < 5; i++) mail.Script.Enqueue(IdentityMailOutcome.TransientFailure);
        await dispatcher.RunOnceAsync(Ct); await dispatcher.RunOnceAsync(Ct); row = await Mail(refused);
        Assert.Equal(("QUEUED", 1, InvitationDeliveryPolicy.ErrorTransient), (row.State, row.Attempts, row.LastErrorCode));
        for (var i = 1; i < 5; i++) { clock.Now = clock.Now.AddMinutes(10); await dispatcher.RunOnceAsync(Ct); }
        row = await Mail(refused); Assert.Equal(("FAILED", 5, InvitationDeliveryPolicy.ErrorExhausted), (row.State, row.Attempts, row.LastErrorCode));
        // Without a mail server the row says so, and the in-app notice is still there.
        mail.Configured = false; var silent = await Certificate(today.AddDays(6)); await evaluator.RunTenantAsync(tenant, Ct); row = await Mail(silent);
        Assert.Equal(("NOT_CONFIGURED", InvitationDeliveryPolicy.ErrorNotConfigured, 0), (row.State, row.LastErrorCode, row.Attempts));
        await using (var db = Db()) Assert.True(await db.InboxNotices.AnyAsync(n => n.RecordId == silent && n.RecipientId == reader, Ct));
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_rule_needs_a_second_person_and_a_person_mutes_only_what_is_not_mandatory()
    {
        await QuietNotices(); var clock = new MembershipClock(DateTimeOffset.UtcNow); var today = DateOnly.FromDateTime(clock.Now.UtcDateTime); var tenant = seed.Tenants[0].Id;
        await using var host = NoticeHost(new() { Configured = false }, clock); using var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var plain = settings.Memberships[0];
        Guid author = Guid.NewGuid(), approver = Guid.NewGuid(), reader = Guid.NewGuid(); var evaluator = host.Services.GetRequiredService<DueNoticeEvaluator>();
        foreach (var i in new[] { 1, 2, 3, 4 }) Person(settings, i, Guid.NewGuid(), "read-only", ["directory.read"]);
        var key = Guid.NewGuid(); var content = CertificateNotice with { EscalationRole = null, EscalateAfterDays = null, Mandatory = null, Channels = [DueNoticePolicy.InApp] };
        await NoticeActor(c, settings, plain, author, RulePermissions);
        var draft = await RiskOk<DueNoticeRuleDto>(await Send(c, "due-notices/rules", new DueNoticeRuleCommand(Guid.NewGuid(), key, null, content)));
        Assert.Equal(["mandatory"], draft.Missing); Assert.False(draft.CanApprove);
        await AssertCode(await DecideNotice(c, draft), HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await Send(c, "due-notices/rules", new DueNoticeRuleCommand(Guid.NewGuid(), key, null, content with { ThresholdDays = [30, 30] })), HttpStatusCode.BadRequest, "invalid_request");
        await NoticeActor(c, settings, plain, approver, RulePermissions); Assert.Equal(HttpStatusCode.UnprocessableEntity, (await DecideNotice(c, draft)).StatusCode);
        await NoticeActor(c, settings, plain, author, RulePermissions);
        draft = await RiskOk<DueNoticeRuleDto>(await Send(c, "due-notices/rules", new DueNoticeRuleCommand(draft.Id, key, draft.Version, content with { Mandatory = false })));
        await NoticeActor(c, settings, plain, approver, RulePermissions); var first = await RiskOk<DueNoticeRuleDto>(await DecideNotice(c, draft)); Assert.Equal(("APPROVED", 1L), (first.State, first.Revision));

        // The person switches this source off in the app: the reminder is recorded as muted, not as told.
        async Task<NoticePreferenceDto> Own() => (await c.GetFromJsonAsync<NoticePreferenceDto>("/api/v1/me/notice-preferences", Ct))!;
        await NoticeActor(c, settings, plain, reader); var own = await Own(); Assert.Null(own.Version); Assert.Equal(NoticeDeliveryPolicy.NotConfigured, own.EmailState); Assert.False(own.EmailAddressConfirmed);
        own = await RiskOk<NoticePreferenceDto>(await Send(c, "me/notice-preferences", new NoticePreferenceCommand(null, [DueNoticePolicy.VesselCertificate], []))); Assert.Equal([DueNoticePolicy.VesselCertificate], own.MutedInApp);
        await AssertCode(await Send(c, "me/notice-preferences", new NoticePreferenceCommand(null, [], [])), HttpStatusCode.Conflict, "version_conflict");
        settings.Memberships[0] = plain; Person(settings, 1, reader, "dpa-hseq", CertificateReaderRights);
        var quiet = await Certificate(today.AddDays(20)); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db())
        {
            Assert.False(await db.InboxNotices.AnyAsync(n => n.RecordId == quiet, Ct));
            Assert.Equal(NoticeDeliveryPolicy.MutedByPerson, (await db.NoticeDeliveries.SingleAsync(d => db.DueNoticeEmissions.Any(e => e.Id == d.EmissionId && e.RecordId == quiet), Ct)).LastErrorCode);
        }
        // The next version is mandatory: it replaces the first one, reaches the person in spite of the preference, and can no longer be switched off.
        var second = await NoticeRule(c, settings, content with { Mandatory = true }, key); Assert.Equal(2, second.Revision);
        var loud = await Certificate(today.AddDays(21)); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db())
        {
            Assert.True((await db.InboxNotices.SingleAsync(n => n.RecordId == loud && n.RecipientId == reader, Ct)).Mandatory);
            Assert.Equal("SUPERSEDED", (await db.DueNoticeRules.SingleAsync(r => r.Id == first.Id, Ct)).State);
        }
        Person(settings, 1, Guid.NewGuid(), "read-only", ["directory.read"]); await NoticeActor(c, settings, plain, reader); own = await Own(); Assert.Contains(DueNoticePolicy.VesselCertificate, own.MandatorySources);
        await AssertCode(await Send(c, "me/notice-preferences", new NoticePreferenceCommand(own.Version, [DueNoticePolicy.VesselCertificate], [])), HttpStatusCode.Conflict, "mandatory_notice");

        // Nobody with the role may read it: the ledger says so, and the reminder is raised once somebody can.
        settings.Memberships[0] = plain; var alone = await Certificate(today.AddDays(22)); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.Equal("NO_RECIPIENT", (await db.DueNoticeEmissions.SingleAsync(e => e.RecordId == alone, Ct)).State);
        Person(settings, 1, reader, "dpa-hseq", CertificateReaderRights); await evaluator.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.Equal("RAISED", (await db.DueNoticeEmissions.SingleAsync(e => e.RecordId == alone, Ct)).State);

        // A withdrawn rule tells nobody.
        await NoticeActor(c, settings, plain, approver, RulePermissions); var current = (await c.GetFromJsonAsync<DueNoticeRuleListDto>("/api/v1/due-notices/rules", Ct))!.Items.Single(r => r.Id == second.Id);
        await RiskOk<DueNoticeRuleDto>(await DecideNotice(c, current, "WITHDRAW")); await Certificate(today.AddDays(23)); Assert.Equal(0, (await evaluator.RunTenantAsync(tenant, Ct)).Raised);
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task Every_source_can_be_read_and_the_fictional_drafts_approve_nothing()
    {
        await using var db = Db(); var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var source in DueNoticePolicy.Sources)
        {
            var all = await DueNoticeSources.Load(db, source, Utc(today), null, Ct); Assert.All(all, r => { Assert.Equal(source, r.Source); Assert.True(WorkflowNoticePolicy.SafeRoute(r.Route)); });
            Assert.All(await DueNoticeSources.Load(db, source, Utc(today), SeedVessel.Id, Ct), r => Assert.Equal(SeedVessel.Id, r.VesselId));
            Assert.Equal(all.Length, all.DistinctBy(r => (r.Id, r.Detail)).Count());
        }
        // A scenario without an interval or without a drill has no date: the ship needs review.
        Assert.Contains(await DueNoticeSources.Load(db, DueNoticePolicy.Drill, Utc(today), SeedVessel.Id, Ct), r => r.DueDate == null);

        await using var admin = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, new ActorContext("system:synthetic-demo-fixture", "System", Guid.NewGuid().ToString("D"), Source: "SyntheticFixture"), administrativeImport: true);
        await using var tx = await admin.Database.BeginTransactionAsync(Ct); Tenant[] tenants = [await admin.Tenants.SingleAsync(t => t.Id == seed.Tenants[0].Id, Ct)];
        await DueNoticeFixtures.AddMissingAsync(admin, tenants, Ct); await DueNoticeFixtures.AddMissingAsync(admin, tenants, Ct);
        var ids = DueNoticePolicy.Sources.Select(s => DueNoticeFixtures.RuleId(seed.Tenants[0].Id, s)).ToArray(); var rows = await admin.DueNoticeRules.Where(r => ids.Contains(r.Id)).ToArrayAsync(Ct);
        Assert.Equal(DueNoticePolicy.Sources.Length, rows.Length);
        Assert.All(rows, r => { Assert.Equal("DRAFT", r.State); Assert.Null(r.ApprovedBy); Assert.NotEmpty(DueNoticePolicy.Missing(DueNoticeEndpoints.Content(r))); Assert.Contains("FICTIONAL", r.ContentJson, StringComparison.Ordinal); });
        await tx.RollbackAsync(Ct);
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public void The_message_names_the_kind_the_vessel_the_date_and_the_link_in_the_language_of_the_person()
    {
        var message = new NoticeMessage("fictional@example.invalid", "tr", DueNoticePolicy.Drill, "FIRE", "FICTIONAL SHIP\r\nBcc: x", new DateOnly(2026, 12, 31), "D30", DueNoticePolicy.Primary, "/app/emergency-readiness/x");
        var tr = NoticeMail.Compose(message, "https://poseidon.example.invalid/");
        var en = NoticeMail.Compose(message with { Language = "de", DueDate = null, Step = "REVIEW", Level = DueNoticePolicy.Escalation }, "https://poseidon.example.invalid");
        Assert.Contains("Talim (yangın)", tr.Body, StringComparison.Ordinal); Assert.Contains("31.12.2026", tr.Body, StringComparison.Ordinal);
        Assert.Contains("https://poseidon.example.invalid/app/emergency-readiness/x", tr.Body, StringComparison.Ordinal); Assert.DoesNotContain("\r\nBcc", tr.Body, StringComparison.Ordinal);
        Assert.Contains("Due date: unknown", en.Body, StringComparison.Ordinal); Assert.Contains("needs review", en.Subject, StringComparison.Ordinal); Assert.DoesNotContain('\n', en.Subject);
        Assert.Equal(nameof(NoticeMessage), message.ToString());
        // Every source and detail has a name in both languages.
        foreach (var source in DueNoticePolicy.Sources) foreach (var detail in DueNoticePolicy.Details) Assert.NotEmpty(NoticeMail.Compose(message with { Source = source, Detail = detail }, "https://x.invalid").Subject);
    }
}
