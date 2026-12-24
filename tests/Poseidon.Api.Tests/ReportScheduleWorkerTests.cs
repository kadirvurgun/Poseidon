using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Security;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-10: the server produces due scheduled reports with the owner's CURRENT rights, once per occurrence, and e-mails only the owner's own
// verified address (name, time, row count, link; no rows). The remaining standard datasets read their owning modules and keep UNKNOWN as null.
// Real host, antiforgery and owned PostgreSQL; the background loop is off and the tests drive every run. Every person and record is FICTIONAL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] ScheduleRights = ["certificate.read", StandardReports.ExportPermission, TenantDefinitionPolicy.ReadPermission, TenantDefinitionPolicy.DraftPermission];

    private WebApplicationFactory<Program> ScheduleHost(NoticeTransport mail, MembershipClock clock) => Host().WithWebHostBuilder(b =>
    {
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["InvitationDelivery:Enabled"] = "true", ["InvitationDelivery:PublicBaseUrl"] = "https://poseidon.example.invalid", ["InvitationDelivery:SmtpHost"] = "127.0.0.1", ["InvitationDelivery:SmtpPort"] = "1",
            ["InvitationDelivery:Security"] = "None", ["InvitationDelivery:From"] = "noreply@example.invalid", ["InvitationDelivery:PollSeconds"] = "3600",
            ["DueNotices:Enabled"] = "false", ["ReportSchedules:Enabled"] = "false"
        }));
        b.ConfigureTestServices(s => { s.AddSingleton<TimeProvider>(clock); s.RemoveAll<IIdentityMailTransport>(); s.AddSingleton<IIdentityMailTransport>(mail); });
    });
    private async Task ScheduleOwner(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => !ScheduleRights.Contains(p))] };
        HseActor(services, actor, permissions); await Token(c);
    }
    private async Task VerifiedAddress(Guid account, string address)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow;
        db.LocalCredentials.Add(new LocalCredential { TenantId = seed.Tenants[0].Id, AccountId = account, LoginName = address, Email = address, Status = "Active",
            PasswordHash = new PasswordHashing().Hash(LocalPassword), PasswordChangedAt = now, EmailVerifiedAt = now, CreatedBy = "synthetic-test", CreatedAt = now });
        await db.SaveChangesAsync(Ct);
    }
    private async Task<ReportDefinitionDto> EmailedSchedule(HttpClient c, string name)
    {
        var saved = await RiskOk<ReportDefinitionDto>(await Send(c, "reporting/definitions", new ReportDefinitionCommand(Guid.NewGuid(), null, name,
            StandardReports.CertificateDates, new(["vesselCode", "expiryDate"], null, null, null), [])));
        return await RiskOk<ReportDefinitionDto>(await Send(c, "reporting/definitions/schedules", new ReportScheduleCommand(Guid.NewGuid(), saved.Id, null, "DAILY", 0, null, null, true, true)));
    }
    private async Task<ReportRun[]> ScheduledRuns(Guid schedule)
    {
        await using var db = Db();
        return await db.ReportRuns.AsNoTracking().Where(r => r.ScheduleId == schedule).OrderBy(r => r.DueAt).ToArrayAsync(Ct);
    }
    private async Task<ReportRunDelivery?> DeliveryOf(Guid run)
    {
        await using var db = Db();
        return await db.ReportRunDeliveries.AsNoTracking().SingleOrDefaultAsync(d => d.RunId == run, Ct);
    }

    [Fact]
    [Trait("Requirement", "NP-10")]
    public async Task The_server_produces_a_due_schedule_once_with_the_owners_rights_and_e_mails_only_the_owners_verified_address()
    {
        var clock = new MembershipClock(DateTimeOffset.UtcNow); var mail = new NoticeTransport();
        await using var host = ScheduleHost(mail, clock); using var c = Client(host);
        var owner = Guid.NewGuid(); const string address = "fictional-report-owner@example.invalid";
        await ScheduleOwner(host.Services, c, owner, ScheduleRights);
        await VerifiedAddress(owner, address);
        var center = (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!;
        Assert.Equal((ReportDesignPolicy.DeliveryEmail, true), (center.Delivery, center.EmailAddressVerified));
        var scheduled = await EmailedSchedule(c, "FICTIONAL weekly expiry list");
        Assert.True(scheduled.Schedule!.EmailDelivery);
        var schedule = scheduled.Schedule.Id; var due = scheduled.Schedule.NextRunAt;
        var worker = host.Services.GetRequiredService<ReportScheduleWorker>();

        // Not due yet: nothing is produced and nothing is sent.
        await worker.RunOnceAsync(Ct);
        Assert.Empty(await ScheduledRuns(schedule)); Assert.Empty(mail.Sent);

        // Two server days later one occurrence is produced (missed ones are not back-filled) and e-mailed in the same check.
        clock.Now = clock.Now.AddDays(2);
        await worker.RunOnceAsync(Ct);
        var run = Assert.Single(await ScheduledRuns(schedule));
        Assert.Equal((ReportDesignPolicy.Scheduled, ReportDesignPolicy.Ready, due, owner), (run.Trigger, run.State, run.DueAt!.Value, run.RequestedBy));
        var delivery = (await DeliveryOf(run.Id))!;
        Assert.Equal((ReportDesignPolicy.DeliverySent, 1, (string?)null), (delivery.State, delivery.Attempts, delivery.FailureCode));
        var message = Assert.Single(mail.Sent);
        Assert.Equal(address, message.To);
        Assert.Contains("FICTIONAL weekly expiry list", message.Subject);
        Assert.Contains("https://poseidon.example.invalid/app/scheduled-reports", message.Body);
        // No row, vessel or date of the report is in the message.
        Assert.DoesNotContain(SeedVessel.Code, message.Body); Assert.DoesNotContain(SeedVessel.Name, message.Body);

        // A second check, a restart or another instance adds nothing: one run per occurrence, one e-mail per run.
        await worker.RunOnceAsync(Ct);
        Assert.Single(await ScheduledRuns(schedule)); Assert.Single(mail.Sent);

        // The ready-reports box shows the run with its delivery state; the schedule moved on.
        await Token(c);
        var inbox = (await c.GetFromJsonAsync<ReportInboxDto>("/api/v1/reporting/inbox", Ct))!;
        var shown = Assert.Single(inbox.Items, i => i.Id == run.Id);
        Assert.Equal((ReportDesignPolicy.DeliverySent, (string?)null, ReportDesignPolicy.DeliveryEmail), (shown.DeliveryState, shown.DeliveryFailureCode, inbox.Delivery));
        var after = (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!.Definitions.Single(d => d.Id == scheduled.Id).Schedule!;
        Assert.True(after.NextRunAt > clock.Now); Assert.NotNull(after.LastRunAt);

        // Every write of the server is attributed to its system actor through the audited path; the address is in no audit row.
        await using var db = Db();
        var audit = await db.AuditEvents.AsNoTracking().Where(e => e.ActorId == ReportScheduleWorker.ActorId).ToArrayAsync(Ct);
        Assert.Contains(audit, e => e.EntityType == nameof(ReportRun) && e.ResourceId == scheduled.Id);
        Assert.Contains(audit, e => e.EntityType == nameof(ReportSchedule) && e.ResourceId == scheduled.Id);
        Assert.Contains(audit, e => e.EntityType == nameof(ReportRunDelivery) && e.ResourceId == run.Id && e.Action == "Modified");
        Assert.All(audit, e => Assert.DoesNotContain(address, e.ChangeSummary ?? ""));
    }

    private async Task<ReportScheduleDto> OwnSchedule(HttpClient c, Guid definition) =>
        (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!.Definitions.Single(d => d.Id == definition).Schedule!;
    private async Task<ReportSchedule> StoredSchedule(Guid schedule)
    {
        await using var db = Db();
        return await db.ReportSchedules.AsNoTracking().SingleAsync(s => s.Id == schedule, Ct);
    }
    private static void WithoutApprove(IServiceProvider services)
    {
        var settings = services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => p != CompanyRulePolicy.ApprovePermission)] };
    }

    [Fact]
    [Trait("Requirement", "NP-10")]
    public async Task An_owner_who_is_no_longer_valid_pauses_the_schedule_with_the_reason_and_the_owner_or_an_approver_starts_it_again()
    {
        var clock = new MembershipClock(DateTimeOffset.UtcNow); var mail = new NoticeTransport();
        await using var host = ScheduleHost(mail, clock); using var c = Client(host);
        var owner = Guid.NewGuid();
        await ScheduleOwner(host.Services, c, owner, ScheduleRights); WithoutApprove(host.Services); await Token(c);
        // No verified sign-in e-mail: the switch can be saved, but nothing is sent anywhere.
        Assert.False((await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!.EmailAddressVerified);
        var scheduled = await EmailedSchedule(c, "FICTIONAL rights check");
        var schedule = scheduled.Schedule!.Id;
        var worker = host.Services.GetRequiredService<ReportScheduleWorker>();

        // 55.01 paragraph:1178: the owner lost the certificate right. The run is refused without rows, the e-mail has no address to go to,
        // and the schedule pauses with the reason (audited as the system actor).
        await ScheduleOwner(host.Services, c, owner, [.. ScheduleRights.Where(p => p != "certificate.read")]); WithoutApprove(host.Services);
        clock.Now = clock.Now.AddDays(2);
        await worker.RunOnceAsync(Ct);
        var refused = Assert.Single(await ScheduledRuns(schedule));
        Assert.Equal((ReportDesignPolicy.Refused, "report_source_unavailable", 0, "{}"), (refused.State, refused.FailureCode, refused.RowCount, refused.ResultJson));
        var failed = (await DeliveryOf(refused.Id))!;
        Assert.Equal((ReportDesignPolicy.DeliveryFailed, ReportDesignPolicy.AddressUnavailable), (failed.State, failed.FailureCode));
        Assert.Empty(mail.Sent);
        var paused = await StoredSchedule(schedule);
        Assert.Equal((false, ReportDesignPolicy.PausedOwnerPermission), (paused.Active, paused.PausedReason)); Assert.NotNull(paused.PausedAt);
        await using (var db = Db())
            Assert.Contains(await db.AuditEvents.AsNoTracking().Where(e => e.ActorId == ReportScheduleWorker.ActorId && e.EntityType == nameof(ReportSchedule) && e.ResourceId == scheduled.Id).ToArrayAsync(Ct),
                e => (e.ChangeSummary ?? "").Contains(ReportDesignPolicy.PausedOwnerPermission));

        // A paused schedule produces nothing more.
        clock.Now = clock.Now.AddDays(1);
        await worker.RunOnceAsync(Ct);
        Assert.Single(await ScheduledRuns(schedule));

        // Somebody else without config.approve does not see or start it; the owner (rights back) starts it again. The next run is after now.
        HseActor(host.Services, Guid.NewGuid(), ScheduleRights); WithoutApprove(host.Services); await Token(c);
        var stranger = (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!;
        Assert.False(stranger.CanResumeOthers); Assert.DoesNotContain(stranger.PausedSchedules, p => p.ScheduleId == schedule);
        await AssertCode(await Send(c, $"reporting/definitions/schedules/{schedule}/resume", new ReportScheduleResumeCommand(paused.Version)), HttpStatusCode.NotFound, "resource_not_found");
        await ScheduleOwner(host.Services, c, owner, ScheduleRights); WithoutApprove(host.Services); await Token(c);
        var own = await OwnSchedule(c, scheduled.Id);
        Assert.Equal((false, ReportDesignPolicy.PausedOwnerPermission), (own.Active, own.PausedReason));
        Assert.Contains((await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!.PausedSchedules, p => p.ScheduleId == schedule && p.Mine);
        var resumed = await RiskOk<ReportScheduleDto>(await Send(c, $"reporting/definitions/schedules/{schedule}/resume", new ReportScheduleResumeCommand(own.Version)));
        Assert.Equal((true, (string?)null, 0), (resumed.Active, resumed.PausedReason, resumed.ConsecutiveFailures)); Assert.True(resumed.NextRunAt > clock.Now);
        await AssertCode(await Send(c, $"reporting/definitions/schedules/{schedule}/resume", new ReportScheduleResumeCommand(resumed.Version)), HttpStatusCode.Conflict, "invalid_state");

        // The server sends e-mail but the owner has no verified address: the report is produced into the box and the schedule pauses (owner_email_unverified).
        clock.Now = clock.Now.AddDays(1);
        await worker.RunOnceAsync(Ct);
        Assert.Equal(ReportDesignPolicy.Ready, (await ScheduledRuns(schedule)).Last().State);
        Assert.Equal(ReportDesignPolicy.PausedOwnerEmail, (await StoredSchedule(schedule)).PausedReason);

        // The owner switches it on again by saving it; without a mail transport the delivery is NOT_CONFIGURED and nothing pauses.
        mail.Configured = false; await Token(c);
        Assert.Equal(ReportDesignPolicy.DeliveryInAppOnly, (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!.Delivery);
        own = await OwnSchedule(c, scheduled.Id);
        var saved = await RiskOk<ReportDefinitionDto>(await Send(c, "reporting/definitions/schedules", new ReportScheduleCommand(schedule, scheduled.Id, own.Version, "DAILY", 0, null, null, true, true)));
        Assert.Equal((true, (string?)null), (saved.Schedule!.Active, saved.Schedule.PausedReason));
        clock.Now = clock.Now.AddDays(1);
        await worker.RunOnceAsync(Ct);
        var ready = (await ScheduledRuns(schedule)).Last();
        Assert.Equal(ReportDesignPolicy.Ready, ready.State);
        Assert.Equal(ReportDesignPolicy.DeliveryNotConfigured, (await DeliveryOf(ready.Id))!.State);
        Assert.True((await StoredSchedule(schedule)).Active);

        // The owner has no current account any more: the run is refused as owner_unavailable, no stored right is used, nothing is sent and the schedule pauses.
        HseActor(host.Services, Guid.NewGuid(), ScheduleRights);
        clock.Now = clock.Now.AddDays(1);
        await worker.RunOnceAsync(Ct);
        var orphan = (await ScheduledRuns(schedule)).Last();
        Assert.Equal((ReportDesignPolicy.Refused, ReportDesignPolicy.OwnerUnavailable, owner), (orphan.State, orphan.FailureCode, orphan.RequestedBy));
        Assert.Null(await DeliveryOf(orphan.Id));
        Assert.Empty(mail.Sent);
        Assert.Equal(ReportDesignPolicy.PausedOwnerUnavailable, (await StoredSchedule(schedule)).PausedReason);

        // A human with config.approve sees the paused schedule of another person and may start it again (the owner's current rights still apply).
        var approver = Guid.NewGuid();
        HseActor(host.Services, approver, [.. ScheduleRights, CompanyRulePolicy.ApprovePermission]); await Token(c);
        var center = (await c.GetFromJsonAsync<ReportCenterDto>("/api/v1/reporting/definitions", Ct))!;
        Assert.True(center.CanResumeOthers);
        var listed = Assert.Single(center.PausedSchedules, p => p.ScheduleId == schedule);
        Assert.Equal((false, ReportDesignPolicy.PausedOwnerUnavailable, "FICTIONAL rights check"), (listed.Mine, listed.PausedReason, listed.DefinitionName));
        var started = await RiskOk<ReportScheduleDto>(await Send(c, $"reporting/definitions/schedules/{schedule}/resume", new ReportScheduleResumeCommand(listed.Version)));
        Assert.True(started.Active);
        await using (var db = Db())
            Assert.Contains(await db.AuditEvents.AsNoTracking().Where(e => e.EntityType == nameof(ReportSchedule) && e.ResourceId == scheduled.Id).ToArrayAsync(Ct), e => e.ActorId == approver.ToString("D"));
    }

    [Fact]
    [Trait("Requirement", "NP-10")]
    public async Task A_schedule_that_keeps_failing_waits_longer_each_time_and_pauses_after_the_companys_limit()
    {
        // Whole seconds, so the stored retry time compares exactly.
        var clock = new MembershipClock(DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds())); var mail = new NoticeTransport { Configured = false };
        await using var host = ScheduleHost(mail, clock); using var c = Client(host);
        var owner = Guid.NewGuid();
        await ScheduleOwner(host.Services, c, owner, ScheduleRights);
        var scheduled = await EmailedSchedule(c, "FICTIONAL broken design");
        var schedule = scheduled.Schedule!.Id;
        var worker = host.Services.GetRequiredService<ReportScheduleWorker>();
        // Test-only damage of the stored design (no product path writes this): every evaluation now throws.
        await using (var db = Db())
            Assert.Equal(1, await db.Database.ExecuteSqlAsync($"""UPDATE config."ReportDefinitions" SET "DesignJson"='null' WHERE "Id"={scheduled.Id}""", Ct));
        clock.Now = clock.Now.AddDays(2);
        var limit = ReportDesignPolicy.DefaultFailuresBeforePause;
        for (var failure = 1; failure <= limit; failure++)
        {
            Assert.Equal(1, (await worker.RunOnceAsync(Ct)).Errored);
            var s = await StoredSchedule(schedule);
            Assert.Equal(failure, s.ConsecutiveFailures); Assert.Empty(await ScheduledRuns(schedule));
            if (failure < limit)
            {
                Assert.True(s.Active); Assert.Equal(clock.Now + ReportDesignPolicy.Backoff(failure), s.RetryAt);
                // Not retried before its time.
                Assert.Equal(0, (await worker.RunOnceAsync(Ct)).Errored);
                clock.Now = s.RetryAt!.Value;
            }
            else Assert.Equal((false, ReportDesignPolicy.PausedRepeatedFailures, (DateTimeOffset?)null), (s.Active, s.PausedReason, s.RetryAt));
        }
        clock.Now = clock.Now.AddDays(1);
        Assert.Equal(0, (await worker.RunOnceAsync(Ct)).Errored);
    }

    [Fact]
    [Trait("Requirement", "NP-10")]
    public async Task The_remaining_standard_datasets_read_their_owning_modules_and_keep_unknown_values_null()
    {
        await using var host = Host(); using var client = Client(host);
        string[] all = ["maintenance.read", "equipment.read", "crew.read", "crew.certificate.read", "crew.identity.read", "training.read", "mode.tug", "tug.read",
            "operations.downtime.read", ManagementReviewPolicy.ReadPermission];
        ReportingActor(host.Services, all); await Token(client);
        // A training item without a due date on the vessel and one of the office: the date stays UNKNOWN, the office item is SHORE.
        Guid dated = Guid.NewGuid(), office = Guid.NewGuid();
        await using (var db = Db())
        {
            var now = DateTimeOffset.UtcNow; var person = Guid.NewGuid();
            db.Persons.Add(new() { TenantId = seed.Tenants[0].Id, Id = person, Provenance = "SyntheticUnverified" });
            db.HrTrainingPlanItems.Add(new HrTrainingPlanItem { TenantId = seed.Tenants[0].Id, Id = dated, PersonId = person, VesselId = SeedVessel.Id, Title = "FICTIONAL training", CreatedBy = "synthetic-test", CreatedAt = now });
            db.HrTrainingPlanItems.Add(new HrTrainingPlanItem { TenantId = seed.Tenants[0].Id, Id = office, PersonId = person, Title = "FICTIONAL office training", CreatedBy = "synthetic-test", CreatedAt = now });
            await db.SaveChangesAsync(Ct);
        }
        var library = (await client.GetFromJsonAsync<StandardReportListDto>(ReportsPath, Ct))!;
        foreach (var id in new[] { "STD-04", "STD-06", "STD-07", "STD-08", "STD-09", "STD-10" })
        {
            var item = Assert.Single(library.Items, r => r.Id == id);
            Assert.Equal(StandardReports.Active, item.DatasetState);
            using var response = await client.GetAsync($"{ReportsPath}/{id}", Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var result = (await response.Content.ReadFromJsonAsync<StandardReportResultDto>(Ct))!;
            Assert.Equal(StandardReports.Find(id)!.Columns, result.Columns);
            Assert.All(result.Rows, r => { Assert.Equal(result.Columns.Length, r.Cells.Length); Assert.All(r.Withheld, w => Assert.Contains(w, result.Columns)); });
            Assert.Equal(result.Coverage.Vessels, result.Coverage.Read + result.Coverage.NotCollected + result.Coverage.Unreadable);
        }
        var training = (await client.GetFromJsonAsync<StandardReportResultDto>($"{ReportsPath}/STD-07", Ct))!;
        var undated = Assert.Single(training.Rows, r => r.SourceId == dated).Cells;
        Assert.Equal((SeedVessel.Code, (string?)null, "NO_DUE_DATE", "NOT_VERIFIED"), (undated[0], undated[4], undated[9], undated[8]));
        // QA NP-10: the training column is the catalog name of the training type, never the free-text title of the plan item; no type gives no name.
        Assert.DoesNotContain(training.Rows.SelectMany(r => r.Cells), cell => cell != null && cell.Contains("FICTIONAL training", StringComparison.Ordinal));
        Assert.Equal(StandardReports.Shore, Assert.Single(training.Rows, r => r.SourceId == office).Cells[0]);
        var onVessel = (await client.GetFromJsonAsync<StandardReportResultDto>($"{ReportsPath}/STD-07?vesselId={SeedVessel.Id}", Ct))!;
        Assert.DoesNotContain(onVessel.Rows, r => r.SourceId == office);
        // The company dataset has no vessel filter.
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-10?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.BadRequest, "invalid_query");

        // Each dataset needs its own module right; the HR training plan is read tenant-wide only.
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions.Where(p => p != "training.read")] }; await Token(client);
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-07", Ct), HttpStatusCode.Forbidden, "permission_denied");
        Assert.DoesNotContain((await client.GetFromJsonAsync<StandardReportListDto>(ReportsPath, Ct))!.Items, r => r.Id == "STD-07");
    }
}
