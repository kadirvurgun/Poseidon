using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-03, one regression test or more for each behavioural finding of the independent QA. Real host and owned PostgreSQL; all data is FICTIONAL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly DueNoticeRuleContent InAppNotice = CertificateNotice with { Channels = [DueNoticePolicy.InApp], EscalationRole = null, EscalateAfterDays = null };
    // One host with its evaluator, dispatcher and people; the day is the company's own.
    private sealed record NoticeStage(WebApplicationFactory<Program> Host, HttpClient Client, FederationSettings Settings, DueNoticeEvaluator Evaluator, NoticeDeliveryDispatcher Dispatcher, MembershipClock Clock, DateOnly Today, Guid Tenant) : IAsyncDisposable
    {
        public Task<DueNoticeRun> Check() => Evaluator.RunTenantAsync(Tenant, TestContext.Current.CancellationToken);
        public async Task Drain() { while (await Dispatcher.RunOnceAsync(TestContext.Current.CancellationToken) > 0) { } }
        public async ValueTask DisposeAsync() { Client.Dispose(); await Host.DisposeAsync(); }
    }
    private async Task<NoticeStage> Stage(NoticeTransport mail)
    {
        await QuietNotices(); var clock = new MembershipClock(DateTimeOffset.UtcNow); var host = NoticeHost(mail, clock); var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        foreach (var i in new[] { 1, 2, 3, 4 }) Person(settings, i, Guid.NewGuid(), "read-only", ["directory.read"]);
        await using var db = Db(); var today = (await CompanyDay.Load(db, clock.Now, Ct)).Today;
        return new(host, c, settings, host.Services.GetRequiredService<DueNoticeEvaluator>(), host.Services.GetRequiredService<NoticeDeliveryDispatcher>(), clock, today, seed.Tenants[0].Id);
    }
    private async Task<NoticeDelivery[]> Rows(Guid record, Guid person, string channel)
    {
        await using var db = Db();
        return await db.NoticeDeliveries.AsNoTracking().Where(d => d.RecipientId == person && d.Channel == channel && db.DueNoticeEmissions.Any(e => e.Id == d.EmissionId && e.RecordId == record)).OrderBy(d => d.CreatedAt).ToArrayAsync(Ct);
    }
    private async Task<int> Inbox(Guid record, Guid person, string? topic = null) { await using var db = Db(); return await db.InboxNotices.CountAsync(n => n.RecordId == record && n.RecipientId == person && (topic == null || n.Topic == topic), Ct); }
    private async Task Mute(Guid person, string[] inApp, string[] email)
    {
        await using var db = Db(); db.NoticeChannelPreferences.Add(new() { TenantId = seed.Tenants[0].Id, ActorId = person, MutedInApp = inApp, MutedEmail = email, SavedAt = DateTimeOffset.UtcNow }); await db.SaveChangesAsync(Ct);
    }
    // A controlled fixture, not a business write: a stored text that no command could have written, or a row whose owners do not exist. Triggers and foreign keys are off.
    private async Task Raw(PoseidonDbContext db, string sql, params object[] values)
    {
        var own = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(Ct) : null;
        await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica", Ct); Assert.True(await db.Database.ExecuteSqlRawAsync(sql, values, Ct) > 0);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = origin", Ct);
        if (own != null) { await own.CommitAsync(Ct); await own.DisposeAsync(); }
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task Only_a_message_that_really_arrived_counts_as_told()
    {
        var mail = new NoticeTransport { Configured = false }; await using var s = await Stage(mail); var reader = Guid.NewGuid(); Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights);
        await LocalCredential(reader, $"fictional-{reader:N}@example.invalid"); await Mute(reader, [DueNoticePolicy.VesselCertificate], []); var id = await Certificate(s.Today.AddDays(20));
        // The optional rule comes first: switched off in the app by the person, and no mail server for the e-mail.
        await NoticeRule(s.Client, s.Settings, CertificateNotice with { EscalationRole = null, EscalateAfterDays = null }); await s.Check();
        Assert.Equal(NoticeDeliveryPolicy.MutedByPerson, Assert.Single(await Rows(id, reader, "IN_APP")).LastErrorCode); Assert.Equal("NOT_CONFIGURED", Assert.Single(await Rows(id, reader, "EMAIL")).State);
        // Neither reached the person, so the mandatory rule tells both.
        mail.Configured = true; var mandatory = CertificateNotice with { EscalationRole = null, EscalateAfterDays = null, Mandatory = true };
        await NoticeRule(s.Client, s.Settings, mandatory); await s.Check(); await s.Drain();
        Assert.Equal(1, await Inbox(id, reader)); Assert.Equal("SENT", (await Rows(id, reader, "IN_APP")).Last().State); Assert.Single(mail.Sent, m => m.Body.Contains(id.ToString("D"), StringComparison.Ordinal));
        // A third rule finds a person who was told: nothing is repeated, and its row says why.
        await NoticeRule(s.Client, s.Settings, mandatory with { Name = "FICTIONAL second mandatory rule" }); await s.Check(); await s.Drain();
        Assert.Equal(1, await Inbox(id, reader)); Assert.Single(mail.Sent, m => m.Body.Contains(id.ToString("D"), StringComparison.Ordinal));
        Assert.Equal(("CANCELLED", NoticeDeliveryPolicy.AlreadyTold), ((await Rows(id, reader, "IN_APP")).Last().State, (await Rows(id, reader, "EMAIL")).Last().LastErrorCode));
        // Two rules in the same check both wait in the outbox; one message leaves.
        var both = await Certificate(s.Today.AddDays(21)); await s.Check(); Assert.Equal(3, (await Rows(both, reader, "EMAIL")).Count(d => d.State == "QUEUED")); await s.Drain();
        Assert.Single(mail.Sent, m => m.Body.Contains(both.ToString("D"), StringComparison.Ordinal)); Assert.Equal(2, (await Rows(both, reader, "EMAIL")).Count(d => d.LastErrorCode == NoticeDeliveryPolicy.AlreadyTold));
        // The database refuses a second message of the same kind on its way to the same person.
        var third = await Certificate(s.Today.AddDays(22)); await s.Check();
        await using (var db = Db())
        {
            var waiting = await db.NoticeDeliveries.Where(d => d.State == "QUEUED" && d.RecipientId == reader && db.DueNoticeEmissions.Any(e => e.Id == d.EmissionId && e.RecordId == third)).ToArrayAsync(Ct);
            waiting[0].LeaseUntil = waiting[1].LeaseUntil = s.Clock.Now.AddMinutes(1); Assert.True(PostgresFailure.IsWriteConflict(await Assert.ThrowsAnyAsync<Exception>(() => db.SaveChangesAsync(Ct))));
        }
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task One_clock_runs_across_every_threshold_and_the_first_person_really_told_restarts_it_once()
    {
        await using var s = await Stage(new() { Configured = false }); Guid reader = Guid.NewGuid(), office = Guid.NewGuid();
        Person(s.Settings, 4, office, "shore-ops", CertificateReaderRights);
        await NoticeRule(s.Client, s.Settings, InAppNotice with { EscalationRole = "shore-ops", EscalateAfterDays = 45 }); var start = s.Clock.Now;
        Task On(int day) { s.Clock.Now = start.AddDays(day); return s.Check(); }
        // Raised on day 10 while nobody with the role may read it; the first person told on day 20 starts the clock once more.
        var id = await Certificate(s.Today.AddDays(100)); var opened = await Certificate(s.Today.AddDays(100)); var renewed = await Certificate(s.Today.AddDays(100)); await On(10);
        await using (var db = Db()) Assert.Equal("NO_RECIPIENT", (await db.DueNoticeEmissions.SingleAsync(e => e.RecordId == id, Ct)).State);
        Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights); await On(20); Assert.Equal(1, await Inbox(id, reader));
        await using (var db = Db()) { var n = await db.InboxNotices.SingleAsync(x => x.RecordId == opened && x.RecipientId == reader, Ct); n.ReadAt = s.Clock.Now.AddDays(1); await db.SaveChangesAsync(Ct); }
        // The 60-day point is told in between (day 40) and does not start the clock again: 45 days after day 20, not before, the office is told.
        await On(41); await On(64); Assert.Equal((2, 0), (await Inbox(id, reader), await Inbox(id, office)));
        await Certificate(s.Today.AddDays(120), renewed); await On(66); Assert.Equal(1, await Inbox(id, office, DueNoticePolicy.Escalated));
        // Opened before the date, or renewed: the clock ended.
        Assert.Equal(0, await Inbox(opened, office)); Assert.Equal(0, await Inbox(renewed, office));
        // Told once per date, also at the next point; an overdue record is passed on although somebody opened a reminder.
        await On(71); await On(102); Assert.Equal((4, 1), (await Inbox(id, reader), await Inbox(id, office))); Assert.Equal(1, await Inbox(opened, office));
        await QuietNotices();
    }

    private static CompanyDay Utc(DateOnly today) => new(today, "UTC", CompanyDay.NoCalendar);

    [Theory]
    [InlineData("vacant")]
    [InlineData("muted")]
    [InlineData("no mail")]
    [Trait("Requirement", "NP-03")]
    public async Task A_first_role_that_nobody_reaches_never_keeps_the_company_from_passing_it_on(string why)
    {
        await using var s = await Stage(new() { Configured = false }); Guid reader = Guid.NewGuid(), office = Guid.NewGuid(); Person(s.Settings, 4, office, "shore-ops", CertificateReaderRights);
        if (why != "vacant") Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights); if (why == "muted") await Mute(reader, [DueNoticePolicy.VesselCertificate], [DueNoticePolicy.VesselCertificate]);
        await NoticeRule(s.Client, s.Settings, CertificateNotice with { Channels = why == "no mail" ? [DueNoticePolicy.Email] : [DueNoticePolicy.InApp, DueNoticePolicy.Email] }); var start = s.Clock.Now;
        var id = await Certificate(s.Today.AddDays(45)); await s.Check(); Assert.Equal(0, await Inbox(id, reader));
        async Task<int> PassedOn() { await using var db = Db(); return await db.DueNoticeEmissions.CountAsync(e => e.RecordId == id && e.Level == "ESCALATION" && e.State == "RAISED", Ct); }
        s.Clock.Now = start.AddDays(6); await s.Check(); Assert.Equal(0, await PassedOn());
        s.Clock.Now = start.AddDays(7); await s.Check(); await s.Check(); Assert.Equal(1, await PassedOn()); Assert.Equal(why == "no mail" ? 0 : 1, await Inbox(id, office, DueNoticePolicy.Escalated));
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_message_names_the_point_the_record_has_reached_when_it_leaves()
    {
        var mail = new NoticeTransport(); await using var s = await Stage(mail); Guid reader = Guid.NewGuid(), office = Guid.NewGuid(); var start = s.Clock.Now;
        Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights); string first = $"fictional-{reader:N}@example.invalid", next = $"fictional-{office:N}@example.invalid"; await LocalCredential(reader, first); await LocalCredential(office, next);
        await NoticeRule(s.Client, s.Settings, CertificateNotice with { EscalateAfterDays = 1 }); var id = await Certificate(s.Today.AddDays(5)); await s.Check();
        s.Clock.Now = start.AddDays(2); await s.Check();
        await using (var db = Db()) { var e = await db.DueNoticeEmissions.SingleAsync(x => x.RecordId == id && x.Level == "ESCALATION", Ct); Assert.Equal(("NO_RECIPIENT", "D30", "shore-ops"), (e.State, e.Step, e.Role)); }
        // The date passes before the first message leaves and before anybody holds the next role.
        s.Clock.Now = start.AddDays(8); Person(s.Settings, 4, office, "shore-ops", CertificateReaderRights); await s.Check(); await s.Drain();
        await using (var db = Db()) Assert.Equal("OVERDUE", (await db.DueNoticeEmissions.SingleAsync(x => x.RecordId == id && x.Level == "ESCALATION", Ct)).Step);
        var sent = mail.Sent.Where(m => m.Body.Contains(id.ToString("D"), StringComparison.Ordinal)).ToArray(); Assert.Contains(sent, m => m.To == first); Assert.Single(sent, m => m.To == next);
        Assert.All(sent, m => Assert.True(m.Subject.EndsWith(", overdue", StringComparison.Ordinal) || m.Subject.EndsWith(", süresi geçti", StringComparison.Ordinal), m.Subject));
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task The_clock_of_a_new_first_role_starts_when_the_reminder_is_raised_for_it()
    {
        await using var s = await Stage(new() { Configured = false }); Guid reader = Guid.NewGuid(), office = Guid.NewGuid(), third = Guid.NewGuid(); var key = Guid.NewGuid(); var start = s.Clock.Now;
        Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights); Person(s.Settings, 2, office, "shore-ops", CertificateReaderRights); Person(s.Settings, 3, third, "read-only", CertificateReaderRights);
        var content = InAppNotice with { EscalationRole = "shore-ops", EscalateAfterDays = 7 }; var id = await Certificate(s.Today.AddDays(55)); await NoticeRule(s.Client, s.Settings, content, key); await s.Check();
        s.Clock.Now = start.AddDays(8); await NoticeRule(s.Client, s.Settings, content with { RecipientRole = "read-only" }, key); await s.Check(); await s.Check(); Assert.Equal((1, 1, 0), (await Inbox(id, reader), await Inbox(id, third), await Inbox(id, office)));
        s.Clock.Now = start.AddDays(14); await s.Check(); Assert.Equal(0, await Inbox(id, office)); s.Clock.Now = start.AddDays(15); await s.Check(); Assert.Equal(1, await Inbox(id, office, DueNoticePolicy.Escalated));
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_new_recipient_role_is_told_the_current_point_once_and_nobody_twice()
    {
        await using var s = await Stage(new() { Configured = false }); Guid reader = Guid.NewGuid(), office = Guid.NewGuid(), third = Guid.NewGuid(); var key = Guid.NewGuid();
        Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights); Person(s.Settings, 2, office, "shore-ops", CertificateReaderRights); Person(s.Settings, 3, third, "read-only", CertificateReaderRights);
        var id = await Certificate(s.Today.AddDays(45)); await NoticeRule(s.Client, s.Settings, InAppNotice, key); await s.Check(); Assert.Equal((1, 0), (await Inbox(id, reader), await Inbox(id, office)));
        // A version with the same role repeats nothing.
        await NoticeRule(s.Client, s.Settings, InAppNotice with { Name = "FICTIONAL new name" }, key); await s.Check(); Assert.Equal(1, await Inbox(id, reader)); Assert.Single(await Rows(id, reader, "IN_APP"));
        await NoticeRule(s.Client, s.Settings, InAppNotice with { RecipientRole = "shore-ops" }, key); await s.Check(); await s.Check(); Assert.Equal((1, 1, 0), (await Inbox(id, reader), await Inbox(id, office), await Inbox(id, third)));
        await NoticeRule(s.Client, s.Settings, InAppNotice with { RecipientRole = DueNoticePolicy.PermissionHolder }, key); await s.Check(); await s.Check();
        Assert.Equal((1, 1, 1), (await Inbox(id, reader), await Inbox(id, office), await Inbox(id, third))); Assert.Equal(NoticeDeliveryPolicy.AlreadyTold, (await Rows(id, office, "IN_APP")).Last().LastErrorCode);
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task What_cannot_be_read_costs_its_own_attempts_and_is_shown_and_everything_else_goes_on()
    {
        var mail = new NoticeTransport(); await using var s = await Stage(mail); var reader = Guid.NewGuid(); Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights); await LocalCredential(reader, $"fictional-{reader:N}@example.invalid");
        var plain = s.Settings.Memberships[0]; var content = CertificateNotice with { EscalationRole = null, EscalateAfterDays = null, Channels = [DueNoticePolicy.Email] };
        var broken = await NoticeRule(s.Client, s.Settings, content); var first = await Certificate(s.Today.AddDays(20)); await s.Check(); Assert.Equal("QUEUED", Assert.Single(await Rows(first, reader, "EMAIL")).State);
        // The stored text of the rule is damaged while its message waits.
        await using (var db = Db()) await Raw(db, """UPDATE engagement."DueNoticeRules" SET "ContentJson"='damaged' WHERE "Id"={0}""", broken.Id);
        for (var i = 1; i <= InvitationDeliveryPolicy.MaxAttempts; i++)
        {
            await s.Dispatcher.RunOnceAsync(Ct); var row = Assert.Single(await Rows(first, reader, "EMAIL")); Assert.Equal(i, row.Attempts);
            Assert.Equal(i < InvitationDeliveryPolicy.MaxAttempts ? "QUEUED" : "FAILED", row.State); s.Clock.Now = s.Clock.Now.AddHours(2);
        }
        Assert.Equal(InvitationDeliveryPolicy.ErrorExhausted, Assert.Single(await Rows(first, reader, "EMAIL")).LastErrorCode);
        // Another rule of the company is checked and sent as before.
        await NoticeRule(s.Client, s.Settings, content with { Name = "FICTIONAL healthy rule" }); var second = await Certificate(s.Today.AddDays(21)); await s.Check(); await s.Drain();
        Assert.Single(mail.Sent, m => m.Body.Contains(second.ToString("D"), StringComparison.Ordinal));
        // The rule screen still opens, names the damaged version and lets a person withdraw it.
        await NoticeActor(s.Client, s.Settings, plain, Guid.NewGuid(), RulePermissions); var rules = (await s.Client.GetFromJsonAsync<DueNoticeRuleListDto>("/api/v1/due-notices/rules", Ct))!; Assert.NotNull(rules.LastCheck);
        var shown = rules.Items.Single(r => r.Id == broken.Id); Assert.True(shown is { Unreadable: true, State: "APPROVED", Content.Name: null, CanWithdraw: true });
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/api/v1/due-notices/deliveries", Ct)).StatusCode); Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/api/v1/me/notice-preferences", Ct)).StatusCode);
        Assert.Equal("WITHDRAWN", (await RiskOk<DueNoticeRuleDto>(await DecideNotice(s.Client, shown, "WITHDRAW"))).State);

        // One change that cannot be read needs review itself and hides no other change.
        await using (var db = Db())
        {
            await using var tx = await db.Database.BeginTransactionAsync(Ct); Guid bad = Guid.NewGuid(), good = Guid.NewGuid(); var due = new DateTimeOffset(s.Today.AddDays(9), new(22, 30), TimeSpan.Zero);
            var text = JsonSerializer.Serialize(new MocContent("FICTIONAL", "FICTIONAL", null, null, null, [SeedVessel.Id], [], [], null, null, true, due, [], [], null, null, [], null, []), RiskCommands.Json);
            foreach (var (id, json) in new[] { (bad, "damaged"), (good, text) })
                await Raw(db, """
                    INSERT INTO hse."MocRecords" ("TenantId","VesselId","Id","MocNo","Revision","State","ContentJson","Hash","AuthorsJson","SubmittedBy","SubmittedRevision","RiskRevision","ApprovedRevision","CreatedBy","ActorId","SavedAt","Provenance")
                    VALUES ({0},{1},{2},{3},2,'APPROVED',{4},'x','[]',{5},1,1,2,{5},{6},now(),'UserDeclaredUnverified')
                    """, s.Tenant, SeedVessel.Id, id, "FICTIONAL-" + id.ToString("N")[..8], json, Guid.NewGuid(), Guid.NewGuid());
            var found = await DueNoticeSources.Load(db, DueNoticePolicy.TemporaryMoc, Utc(s.Today), null, Ct);
            Assert.Equal((DueNoticePolicy.Unreadable, (DateOnly?)null), (found.Single(r => r.Id == bad).Detail, found.Single(r => r.Id == bad).DueDate)); Assert.Equal((null, (DateOnly?)s.Today.AddDays(9)), (found.Single(r => r.Id == good).Detail, found.Single(r => r.Id == good).DueDate));
            // A moment is a day in the zone of the company, the same one that decides today: half past ten in the evening UTC is tomorrow in Istanbul.
            found = await DueNoticeSources.Load(db, DueNoticePolicy.TemporaryMoc, new CompanyDay(s.Today, "Europe/Istanbul", CompanyDay.Calendar), null, Ct); Assert.Equal(s.Today.AddDays(10), found.Single(r => r.Id == good).DueDate);
        }
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_protected_certificate_is_masked_in_the_inbox_and_withheld_from_administrators()
    {
        await using var s = await Stage(new() { Configured = false }); var reader = Guid.NewGuid(); Person(s.Settings, 1, reader, "dpa-hseq", CertificateReaderRights); var plain = s.Settings.Memberships[0];
        var open = await Certificate(s.Today.AddDays(45)); var closed = await Certificate(s.Today.AddDays(46)); await NoticeRule(s.Client, s.Settings, InAppNotice); await s.Check();
        // Afterwards a file is attached: the certificate module now shows it only to people who may read the file.
        await using (var db = Db()) await Raw(db, """UPDATE assurance."CertificateRevisions" SET "FileId"={1},"FileRevision"=1,"Checksum"='FICTIONAL' WHERE "CertificateId"={0}""", closed, Guid.NewGuid());
        Person(s.Settings, 1, Guid.NewGuid(), "read-only", ["directory.read"]); s.Settings.Memberships[0] = plain with { ActorId = reader, ActorKind = "Human", Permissions = [.. plain.Permissions.Except(["file.read", "certificate.read"]), "certificate.read"] }; await Token(s.Client);
        var items = (await s.Client.GetFromJsonAsync<InboxNoticePageDto>("/api/v1/me/notices", Ct))!.Items; Assert.Contains(items, n => n.RecordId == open && !n.Masked);
        Guid hidden; await using (var db = Db()) hidden = (await db.InboxNotices.SingleAsync(n => n.RecordId == closed && n.RecipientId == reader, Ct)).Id;
        Assert.True(items.Single(n => n.Id == hidden) is { Masked: true, RecordId: null, Href: null, DueDate: null, RecordState: null });
        // Who reads the settings, but no certificates, sees that a reminder went out and nothing of the record.
        async Task<DueNoticeEmissionDto[]> Seen() => (await s.Client.GetFromJsonAsync<DueNoticeEmissionPageDto>("/api/v1/due-notices/deliveries?source=VESSEL_CERTIFICATE&limit=100", Ct))!.Items;
        s.Settings.Memberships[0] = plain with { ActorId = Guid.NewGuid(), ActorKind = "Human", Permissions = [.. plain.Permissions.Except(["certificate.read"]), CompanyRulePolicy.ReadPermission] }; var seen = await Seen(); Assert.NotEmpty(seen);
        Assert.All(seen, e => Assert.True(e is { Withheld: true, DueDate: null, Detail: null, Step: null })); Assert.Contains(seen, e => e.Deliveries.Any(d => d.RecipientId == reader && d.State == "SENT"));
        s.Settings.Memberships[0] = s.Settings.Memberships[0] with { Permissions = [.. s.Settings.Memberships[0].Permissions.Except(["file.read"]), "certificate.read"] }; seen = await Seen();
        Assert.Contains(seen, e => e is { Withheld: false, Step: "D60" } && e.DueDate == s.Today.AddDays(45)); Assert.DoesNotContain(seen, e => e.DueDate == s.Today.AddDays(46) && e.Deliveries.Any(d => d.RecipientId == reader));
        await using (var db = Db()) await Raw(db, """UPDATE assurance."CertificateRevisions" SET "FileId"=NULL,"FileRevision"=NULL,"Checksum"=NULL WHERE "CertificateId"={0}""", closed);
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_renewal_on_either_vessel_of_a_person_ends_the_reminders_of_both()
    {
        await using var db = Db(); await using var tx = await db.Database.BeginTransactionAsync(Ct); var today = DateOnly.FromDateTime(DateTime.UtcNow); var tenant = seed.Tenants[0].Id; var person = Guid.NewGuid();
        var other = seed.Vessels.First(v => v.TenantId == SeedVessel.TenantId && v.Id != SeedVessel.Id && v.Status == VesselRegistryPolicy.Active);
        async Task<Guid> Held(Guid vessel, DateOnly expiry)
        {
            Guid assignment = Guid.NewGuid(), id = Guid.NewGuid();
            await Raw(db, """INSERT INTO crew."Assignments" ("TenantId","Id","VesselId","PersonId","Status","Provenance","Revision") VALUES ({0},{1},{2},{3},'Draft','UserDeclaredUnverified',1)""", tenant, assignment, vessel, person);
            await Raw(db, """
                INSERT INTO crew."Credentials" ("TenantId","Id","VesselId","AssignmentId","PersonId","CertificateTypeReference","ExpiryDate","VerificationState","AlertState","SyncState","Status","Provenance","Revision")
                VALUES ({0},{1},{2},{3},{4},'FICTIONAL-TYPE',{5},'Unverified','Unknown','Unknown','Draft','UserDeclaredUnverified',1)
                """, tenant, id, vessel, assignment, person, expiry);
            return id;
        }
        var old = await Held(SeedVessel.Id, today.AddDays(10)); Assert.Contains(await DueNoticeSources.Load(db, DueNoticePolicy.CrewCertificate, Utc(today), SeedVessel.Id, Ct), r => r.Id == old);
        var renewal = await Held(other.Id, today.AddYears(5));
        foreach (var vessel in new Guid?[] { null, SeedVessel.Id }) Assert.DoesNotContain(await DueNoticeSources.Load(db, DueNoticePolicy.CrewCertificate, Utc(today), vessel, Ct), r => r.Id == old);
        Assert.Contains(await DueNoticeSources.Load(db, DueNoticePolicy.CrewCertificate, Utc(today), other.Id, Ct), r => r.Id == renewal); Assert.DoesNotContain(await DueNoticeSources.Load(db, DueNoticePolicy.CrewCertificate, Utc(today), SeedVessel.Id, Ct), r => r.Id == renewal);
        await tx.RollbackAsync(Ct);
    }

    // Counts the commands and transactions of the calling flow only; other tests run at the same time.
    private sealed class DatabaseCounter : IObserver<System.Diagnostics.DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private static readonly AsyncLocal<DatabaseCounter?> Current = new(); private readonly List<IDisposable> subscriptions = [];
        public int Commands; public int Transactions;
        public DatabaseCounter() { Current.Value = this; subscriptions.Add(System.Diagnostics.DiagnosticListener.AllListeners.Subscribe(this)); }
        public void OnNext(System.Diagnostics.DiagnosticListener value) { if (value.Name == "Microsoft.EntityFrameworkCore") subscriptions.Add(value.Subscribe(this)); }
        public void OnNext(KeyValuePair<string, object?> value)
        {
            if (Current.Value != this) return;
            if (value.Key.EndsWith(".CommandExecuting", StringComparison.Ordinal)) Interlocked.Increment(ref Commands); else if (value.Key.EndsWith(".TransactionStarted", StringComparison.Ordinal)) Interlocked.Increment(ref Transactions);
        }
        public void OnCompleted() { } public void OnError(Exception error) { }
        public void Dispose() { foreach (var s in subscriptions.ToArray()) s.Dispose(); Current.Value = null; }
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task A_check_reads_access_in_one_go_and_opens_no_transaction_for_what_still_reaches_nobody()
    {
        await using var s = await Stage(new() { Configured = false }); var other = seed.Vessels.First(v => v.TenantId == SeedVessel.TenantId && v.Id != SeedVessel.Id);
        foreach (var i in new[] { 1, 2 }) Person(s.Settings, i, Guid.NewGuid(), "dpa-hseq", CertificateReaderRights, other.Id);
        await NoticeRule(s.Client, s.Settings, InAppNotice); await Certificate(s.Today.AddDays(20)); await s.Check();
        async Task<(int Commands, int Transactions, int Unheard)> Again() { using var counter = new DatabaseCounter(); var run = await s.Check(); return (counter.Commands, counter.Transactions, run.WithoutRecipient); }
        var few = await Again(); Assert.True(few is { Commands: > 0, Transactions: 0, Unheard: > 0 });
        for (var i = 0; i < 12; i++) await Certificate(s.Today.AddDays(20 + i)); await s.Check();
        var many = await Again(); Assert.Equal((few.Commands, 0, few.Unheard + 12), many);
        await QuietNotices();
    }

    [Fact]
    [Trait("Requirement", "NP-03")]
    public async Task The_day_of_the_company_comes_from_its_approved_calendar()
    {
        var tenant = seed.Tenants[1].Id; await using var db = Db(tenant); await using var tx = await db.Database.BeginTransactionAsync(Ct); var late = new DateTimeOffset(2026, 12, 15, 22, 30, 0, TimeSpan.Zero);
        Assert.False(await db.WorkflowSettings.AnyAsync(x => x.Kind == WorkflowSettingPolicy.Calendar && x.ApprovedRevision != null, Ct));
        Assert.Equal(new CompanyDay(new(2026, 12, 15), "UTC", CompanyDay.NoCalendar), await CompanyDay.Load(db, late, Ct));
        async Task Approved(string zone)
        {
            var id = Guid.NewGuid(); var text = JsonSerializer.Serialize(new WorkflowCalendarContent("FICTIONAL calendar", zone, [], [], null), RiskCommands.Json);
            await Raw(db, """
                INSERT INTO workflow."Settings" ("TenantId","CompanyId","Id","Kind","SubjectType","VersionNo","Revision","State","ContentJson","Hash","AuthorsJson","SubmittedBy","ApprovedRevision","ApprovedVersionNo","CreatedBy","ActorId","SavedAt","Provenance")
                VALUES ({0},{1},{2},'CALENDAR','',1,1,'APPROVED','unused','x','[]',{1},1,1,{1},{2},now(),'UserDeclaredUnverified')
                """, tenant, Guid.NewGuid(), id);
            await Raw(db, """INSERT INTO workflow."SettingRevisions" ("TenantId","SettingId","Revision","VersionNo","State","ReasonCode","ContentJson","Hash","ActorId","SavedAt") VALUES ({0},{1},1,1,'APPROVED','APPROVE',{2},'x',{1},now())""", tenant, id, text);
        }
        // Half past one at night in Istanbul: the company is a day ahead of UTC.
        await Approved("Europe/Istanbul"); Assert.Equal(new CompanyDay(new(2026, 12, 16), "Europe/Istanbul", CompanyDay.Calendar), await CompanyDay.Load(db, late, Ct));
        // Another name of the same zone is the same zone.
        await Approved("Turkey"); Assert.Equal(new CompanyDay(new(2026, 12, 16), "Europe/Istanbul", CompanyDay.Calendar), await CompanyDay.Load(db, late, Ct));
        await Approved("Asia/Tokyo"); Assert.Equal(new CompanyDay(new(2026, 12, 15), "UTC", CompanyDay.SeveralZones), await CompanyDay.Load(db, late, Ct));
        await tx.RollbackAsync(Ct);
    }
}
