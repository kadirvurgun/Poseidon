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
using Xunit;

namespace Poseidon.Api.Tests;

// NP-07: a person registers a device for web push, receives only "open POSEIDON" and the kind, switches it off and removes the device. Real host,
// antiforgery and owned PostgreSQL; the push service is a FICTIONAL in-process handler, every person and device is FICTIONAL.
public sealed partial class DirectoryWorkspaceTests
{
    private const string PushEndpoint = "https://fcm.googleapis.com/fcm/send/FICTIONAL-device-";
    private WebApplicationFactory<Program> PushHost(WebPushVapid vapid, HttpMessageHandler service, MembershipClock clock, NoticeTransport? mail = null) => MembershipHost(clock, s =>
        {
            s.RemoveAll<WebPushVapid>(); s.AddSingleton(vapid);
            s.AddHttpClient(WebPushSender.HttpName).ConfigurePrimaryHttpMessageHandler(() => service);
            if (mail != null) { s.RemoveAll<IIdentityMailTransport>(); s.AddSingleton<IIdentityMailTransport>(mail); }
        })
        .WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DueNotices:Enabled"] = "false", ["InvitationDelivery:PollSeconds"] = "3600"
        })));
    private static WebPushVapid QuietVapid(WebPushUnitTests.Pair keys) => WebPushVapid.From(new()
        { PublicKey = keys.Public, PrivateKeyReference = "POSEIDON_FICTIONAL_VAPID_KEY", Subject = "mailto:operator@example.invalid", PollSeconds = 3600 }, _ => keys.Private);
    private static PushSubscriptionCommand Device(WebPushUnitTests.Browser browser, string? label = "FICTIONAL phone", string? endpoint = null) =>
        new(Guid.NewGuid(), endpoint ?? PushEndpoint + Guid.NewGuid().ToString("N"), browser.P256dh, browser.AuthText, label);
    private async Task<Guid> Notice(Guid recipient, string topic = WorkflowNoticePolicy.Assigned)
    {
        await using var db = Db(); var id = Guid.NewGuid();
        db.InboxNotices.Add(new() { TenantId = seed.Tenants[0].Id, Id = id, RecipientId = recipient, Topic = topic, RecordKind = topic == WorkflowNoticePolicy.Assigned ? WorkflowNoticePolicy.WorkflowTask : DueNoticePolicy.VesselCertificate,
            RecordId = Guid.NewGuid(), RecordState = "OPEN", Route = "/app/workflow-tasks", DedupeKey = "FICTIONAL-push-" + id.ToString("N"), CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(Ct); return id;
    }

    [Fact]
    [Trait("Requirement", "NP-07")]
    public async Task Without_vapid_keys_push_is_not_configured_and_no_device_is_registered()
    {
        var clock = new MembershipClock(DateTimeOffset.UtcNow); var service = new WebPushUnitTests.PushService(); using var browser = new WebPushUnitTests.Browser();
        await using var host = PushHost(WebPushVapid.NotConfigured, service, clock); using var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        var person = Guid.NewGuid(); await NoticeActor(c, settings, settings.Memberships[0], person);
        var status = (await c.GetFromJsonAsync<PushStatusDto>("/api/v1/me/push", Ct))!;
        Assert.Equal((NoticeDeliveryPolicy.NotConfigured, (string?)null), (status.State, status.PublicKey)); Assert.Empty(status.Devices);
        await AssertCode(await Send(c, "me/push/subscriptions", Device(browser)), HttpStatusCode.Conflict, "push_not_configured");
        Assert.Equal(NoticeDeliveryPolicy.NotConfigured, (await c.GetFromJsonAsync<NoticePreferenceDto>("/api/v1/me/notice-preferences", Ct))!.PushState);
        // Even a device that exists from an earlier configuration is never told: the delivery says NOT_CONFIGURED.
        await using (var db = Db())
        {
            var id = Guid.NewGuid();
            db.PushSubscriptions.Add(new() { TenantId = seed.Tenants[0].Id, Id = id, ActorId = person, EndpointHash = new string('a', 64), ProtectedSubscription = "FICTIONAL-protected", CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-1) });
            await db.SaveChangesAsync(Ct);
        }
        var notice = await Notice(person); await host.Services.GetRequiredService<PushInboxDispatcher>().RunTenantAsync(seed.Tenants[0].Id, Ct);
        // Npgsql translates ValueTuple.Create into a PostgreSQL row value, which cannot be read back as a column: project an anonymous type instead.
        await using (var db = Db()) Assert.Equal(new { State = NoticeDeliveryPolicy.NotConfigured, LastErrorCode = (string?)InvitationDeliveryPolicy.ErrorNotConfigured }, await db.PushDeliveries.Where(d => d.NoticeId == notice).Select(d => new { d.State, d.LastErrorCode }).SingleAsync(Ct));
        Assert.Empty(service.Requests);
    }

    [Fact]
    [Trait("Requirement", "NP-07")]
    public async Task A_person_registers_a_device_is_told_only_the_kind_switches_it_off_and_removes_the_device()
    {
        var keys = WebPushUnitTests.Keys(); var clock = new MembershipClock(DateTimeOffset.UtcNow); using var browser = new WebPushUnitTests.Browser();
        var service = new WebPushUnitTests.PushService(HttpStatusCode.Created, HttpStatusCode.Gone);
        await using var host = PushHost(QuietVapid(keys), service, clock); using var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var plain = settings.Memberships[0];
        var dispatcher = host.Services.GetRequiredService<PushInboxDispatcher>(); var tenant = seed.Tenants[0].Id;
        Guid person = Guid.NewGuid(), other = Guid.NewGuid(); await NoticeActor(c, settings, plain, person);
        var status = (await c.GetFromJsonAsync<PushStatusDto>("/api/v1/me/push", Ct))!;
        Assert.Equal(("CONFIGURED", keys.Public), (status.State, status.PublicKey)); Assert.Contains(WebPushPolicy.InboxKind, status.MuteCodes);

        // Refused: a server that is no push service, broken keys, a two-line name, no idempotency key.
        await AssertCode(await Send(c, "me/push/subscriptions", Device(browser, endpoint: "https://attacker.example.invalid/collect")), HttpStatusCode.UnprocessableEntity, "push_endpoint_refused");
        await AssertCode(await Send(c, "me/push/subscriptions", Device(browser) with { Auth = "short" }), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Send(c, "me/push/subscriptions", Device(browser, "two\nlines")), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Send(c, "me/push/subscriptions", Device(browser), key: ""), HttpStatusCode.BadRequest, "invalid_idempotency_key");

        var command = Device(browser); var key = Guid.NewGuid().ToString();
        status = await RiskOk<PushStatusDto>(await Send(c, "me/push/subscriptions", command, key));
        var device = Assert.Single(status.Devices); Assert.Equal((command.Id, WebPushPolicy.Active, "FICTIONAL phone"), (device.Id, device.State, device.Label));
        // A repeated tap is the same registration.
        Assert.Single((await RiskOk<PushStatusDto>(await Send(c, "me/push/subscriptions", command, key))).Devices);
        await using (var db = Db())
        {
            var row = await db.PushSubscriptions.SingleAsync(s => s.Id == command.Id, Ct);
            Assert.DoesNotContain("fcm.googleapis.com", row.ProtectedSubscription!, StringComparison.Ordinal); Assert.DoesNotContain(browser.AuthText, row.ProtectedSubscription!, StringComparison.Ordinal);
            var audit = await db.AuditEvents.Where(a => a.EntityType == "PushSubscription" && a.ResourceId == command.Id).ToArrayAsync(Ct);
            Assert.NotEmpty(audit);
            Assert.All(audit, a => { Assert.DoesNotContain("fcm.googleapis.com", a.ChangeSummary, StringComparison.Ordinal); Assert.DoesNotContain("FICTIONAL phone", a.ChangeSummary, StringComparison.Ordinal); });
        }

        // A new task in the inbox: one push, and it says only "INBOX".
        var task = await Notice(person); await dispatcher.RunTenantAsync(tenant, Ct); await dispatcher.RunTenantAsync(tenant, Ct);
        var sent = Assert.Single(service.Requests); Assert.StartsWith(PushEndpoint, sent.Uri.ToString(), StringComparison.Ordinal);
        Assert.Equal("{\"v\":1,\"kind\":\"INBOX\"}", browser.Decrypt(sent.Body));
        await using (var db = Db()) Assert.Equal(NoticeDeliveryPolicy.Sent, (await db.PushDeliveries.SingleAsync(d => d.NoticeId == task, Ct)).State);
        // A due reminder in the inbox is left to its own PUSH channel; somebody else's notice reaches nobody here.
        var due = await Notice(person, DueNoticePolicy.DueSoon); var foreign = await Notice(other); await dispatcher.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.False(await db.PushDeliveries.AnyAsync(d => d.NoticeId == due || d.NoticeId == foreign, Ct));

        // The person switches push off for the inbox.
        var own = (await c.GetFromJsonAsync<NoticePreferenceDto>("/api/v1/me/notice-preferences", Ct))!; Assert.True(own.PushDevice); Assert.Equal("CONFIGURED", own.PushState);
        await AssertCode(await Send(c, "me/notice-preferences", new NoticePreferenceCommand(own.Version, [], [], ["EMAIL"])), HttpStatusCode.BadRequest, "invalid_request");
        own = await RiskOk<NoticePreferenceDto>(await Send(c, "me/notice-preferences", new NoticePreferenceCommand(own.Version, [], [], [WebPushPolicy.InboxKind])));
        Assert.Equal([WebPushPolicy.InboxKind], own.MutedPush);
        // Left out, the push choice stays.
        own = await RiskOk<NoticePreferenceDto>(await Send(c, "me/notice-preferences", new NoticePreferenceCommand(own.Version, [], [])));
        Assert.Equal([WebPushPolicy.InboxKind], own.MutedPush);
        var quiet = await Notice(person); await dispatcher.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.Equal(new { State = NoticeDeliveryPolicy.Cancelled, LastErrorCode = (string?)NoticeDeliveryPolicy.MutedByPerson }, await db.PushDeliveries.Where(d => d.NoticeId == quiet).Select(d => new { d.State, d.LastErrorCode }).SingleAsync(Ct));
        Assert.Single(service.Requests);

        // The push service says the device is gone: it is revoked by the system and the message is not counted as told.
        own = await RiskOk<NoticePreferenceDto>(await Send(c, "me/notice-preferences", new NoticePreferenceCommand(own.Version, [], [], [])));
        var lost = await Notice(person); await dispatcher.RunTenantAsync(tenant, Ct);
        await using (var db = Db())
        {
            Assert.Equal(NoticeDeliveryPolicy.Failed, (await db.PushDeliveries.SingleAsync(d => d.NoticeId == lost, Ct)).State);
            var gone = await db.PushSubscriptions.SingleAsync(s => s.Id == command.Id, Ct);
            Assert.Equal((WebPushPolicy.Revoked, WebPushPolicy.Gone, PushInboxDispatcher.ActorId, (string?)null), (gone.State, gone.RevokeReason, gone.RevokedBy, gone.ProtectedSubscription));
        }

        // A new device; another person cannot remove it; the owner removes it once, with the current version.
        var second = Device(browser); status = await RiskOk<PushStatusDto>(await Send(c, "me/push/subscriptions", second));
        var current = status.Devices.Single(d => d.Id == second.Id);
        await NoticeActor(c, settings, plain, other);
        await AssertCode(await Send(c, $"me/push/subscriptions/{second.Id}/revoke", new PushSubscriptionRevokeCommand(current.Version)), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Empty((await c.GetFromJsonAsync<PushStatusDto>("/api/v1/me/push", Ct))!.Devices);
        await NoticeActor(c, settings, plain, person);
        await AssertCode(await Send(c, $"me/push/subscriptions/{second.Id}/revoke", new PushSubscriptionRevokeCommand(current.Version + 1)), HttpStatusCode.Conflict, "version_conflict");
        status = await RiskOk<PushStatusDto>(await Send(c, $"me/push/subscriptions/{second.Id}/revoke", new PushSubscriptionRevokeCommand(current.Version)));
        Assert.Equal((WebPushPolicy.Revoked, WebPushPolicy.ByPerson), status.Devices.Where(d => d.Id == second.Id).Select(d => (d.State, d.RevokeReason!)).Single());
        await AssertCode(await Send(c, $"me/push/subscriptions/{second.Id}/revoke", new PushSubscriptionRevokeCommand(status.Devices.Single(d => d.Id == second.Id).Version)), HttpStatusCode.Conflict, "invalid_state");
        // No device left: nothing is sent.
        var after = await Notice(person); await dispatcher.RunTenantAsync(tenant, Ct);
        await using (var db = Db()) Assert.False(await db.PushDeliveries.AnyAsync(d => d.NoticeId == after, Ct));
        Assert.Equal(2, service.Requests.Count);
    }

    [Fact]
    [Trait("Requirement", "NP-07")]
    public async Task The_same_browser_registered_again_replaces_its_row_and_the_device_limit_replaces_the_oldest()
    {
        var keys = WebPushUnitTests.Keys(); var clock = new MembershipClock(DateTimeOffset.UtcNow); using var browser = new WebPushUnitTests.Browser();
        await using var host = PushHost(QuietVapid(keys), new WebPushUnitTests.PushService(), clock); using var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        await NoticeActor(c, settings, settings.Memberships[0], Guid.NewGuid());
        var first = Device(browser); await RiskOk<PushStatusDto>(await Send(c, "me/push/subscriptions", first));
        var again = first with { Id = Guid.NewGuid() }; var status = await RiskOk<PushStatusDto>(await Send(c, "me/push/subscriptions", again));
        Assert.Equal([again.Id], status.Devices.Where(d => d.State == WebPushPolicy.Active).Select(d => d.Id));
        Assert.Equal(WebPushPolicy.Replaced, status.Devices.Single(d => d.Id == first.Id).RevokeReason);
        // The host clock is fixed: each later device is registered a second later, so that "the oldest" is the earliest CreatedAt and not a tie broken by id.
        for (var i = 0; i < WebPushPolicy.MaxDevicesPerPerson; i++) { clock.Now = clock.Now.AddSeconds(1); status = await RiskOk<PushStatusDto>(await Send(c, "me/push/subscriptions", Device(browser))); }
        Assert.Equal(WebPushPolicy.MaxDevicesPerPerson, status.Devices.Count(d => d.State == WebPushPolicy.Active));
        Assert.Equal(WebPushPolicy.Replaced, status.Devices.Single(d => d.Id == again.Id).RevokeReason);
        // The id of a device is never taken twice.
        await AssertCode(await Send(c, "me/push/subscriptions", Device(browser) with { Id = again.Id }), HttpStatusCode.Conflict, "version_conflict");
    }

    [Fact]
    [Trait("Requirement", "NP-07")]
    public async Task A_due_reminder_with_the_push_channel_reaches_the_device_of_the_reader_with_its_kind_only()
    {
        await QuietNotices(); var keys = WebPushUnitTests.Keys(); var clock = new MembershipClock(DateTimeOffset.UtcNow); var today = DateOnly.FromDateTime(clock.Now.UtcDateTime);
        using var browser = new WebPushUnitTests.Browser(); var service = new WebPushUnitTests.PushService();
        await using var host = PushHost(QuietVapid(keys), service, clock, new NoticeTransport()); using var c = NoticeClient(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        Guid reader = Guid.NewGuid(), muted = Guid.NewGuid(); var tenant = seed.Tenants[0].Id;
        Person(settings, 1, reader, "dpa-hseq", CertificateReaderRights); Person(settings, 2, muted, "dpa-hseq", CertificateReaderRights);
        var protection = host.Services.GetRequiredService<PushSubscriptionProtection>();
        await using (var db = Db())
        {
            foreach (var person in new[] { reader, muted })
            {
                var id = Guid.NewGuid(); var endpoint = PushEndpoint + id.ToString("N");
                db.PushSubscriptions.Add(new() { TenantId = tenant, Id = id, ActorId = person, EndpointHash = WebPushEndpoints.EndpointHash(endpoint), CreatedAt = clock.Now.AddMinutes(-5),
                    ProtectedSubscription = protection.Protect(tenant, id, new(endpoint, browser.P256dh, browser.AuthText)) });
            }
            db.NoticeChannelPreferences.Add(new() { TenantId = tenant, ActorId = muted, MutedPush = [DueNoticePolicy.VesselCertificate], SavedAt = clock.Now });
            await db.SaveChangesAsync(Ct);
        }
        var certificate = await Certificate(today.AddDays(25));
        await NoticeRule(c, settings, CertificateNotice with { EscalationRole = null, EscalateAfterDays = null, Channels = [DueNoticePolicy.InApp, DueNoticePolicy.Push] });
        await host.Services.GetRequiredService<DueNoticeEvaluator>().RunTenantAsync(tenant, Ct);
        var dispatcher = host.Services.GetRequiredService<NoticeDeliveryDispatcher>(); while (await dispatcher.RunOnceAsync(Ct) > 0) { }
        await using (var db = Db())
        {
            var rows = await db.NoticeDeliveries.Where(d => d.Channel == DueNoticePolicy.Push && db.DueNoticeEmissions.Any(e => e.Id == d.EmissionId && e.RecordId == certificate)).ToArrayAsync(Ct);
            Assert.Equal(NoticeDeliveryPolicy.Sent, rows.Single(r => r.RecipientId == reader).State);
            Assert.Equal(NoticeDeliveryPolicy.MutedByPerson, rows.Single(r => r.RecipientId == muted).LastErrorCode);
        }
        var sent = Assert.Single(service.Requests);
        var text = browser.Decrypt(sent.Body); Assert.Equal("{\"v\":1,\"kind\":\"DUE_NOTICE\"}", text);
        Assert.DoesNotContain(certificate.ToString("D"), text, StringComparison.Ordinal); Assert.DoesNotContain(SeedVessel.Name, text, StringComparison.Ordinal);
    }
}
