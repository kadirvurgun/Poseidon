using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-01 / RAD-001-AC6: real host + owned PostgreSQL. A renewal adds a NEW lease window; a
// replayed capture claimed inside the expired gap is never committed, a capture inside an
// issued window still is, and the issued authority snapshot plus current authority must both
// allow. AUTHORED; execution DEFERRED (Docker/PostgreSQL unavailable in the authoring session).
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    public async Task Renewed_lease_never_retroactively_accepts_a_capture_claimed_in_the_expired_gap()
    {
        var clock = new OfflineTestClock(); var t0 = clock.Utc;
        await using var host = OfflineHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); }));
        using var client = Client(host); await Token(client); var e = await EnrollOffline(client);
        Assert.Equal(t0, e.Authority.IssuedAt); Assert.Equal(e.ExpiresAt, e.Authority.NotAfter); Assert.Equal(e.VesselId, e.Authority.VesselId);
        Assert.Equal(OfflineApplicationEndpoints.RequiredGrants, e.Authority.Grants);
        Assert.Matches("^[0-9A-F]{64}$", e.Authority.Digest);
        var inside = Captured(e) with { CapturedAt = t0.AddMinutes(10) };
        var gap = Captured(e) with { CapturedAt = e.ExpiresAt.AddMinutes(10) }; // device claims capture after the lease expired
        clock.Utc = e.ExpiresAt.AddMinutes(30);
        using (var expired = await Deliver(client, e, inside)) Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        using var renew = await Send(client, $"{OfflinePath}/{e.Id}/renew", new { }); Assert.Equal(HttpStatusCode.OK, renew.StatusCode);
        var renewed = (await renew.Content.ReadFromJsonAsync<OfflineContextDto>(Ct))!;
        Assert.Equal(clock.Utc, renewed.Authority.IssuedAt); Assert.True(renewed.ExpiresAt > gap.CapturedAt);
        Assert.NotEqual(e.Authority.Digest, renewed.Authority.Digest);
        // The renewed expiry covers the claimed time, but no issued window does: refused, never committed.
        using (var refused = await Deliver(client, e, gap)) {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode); Assert.Equal("offline_capture_outside_lease", await Code(refused));
        }
        using (var accepted = await Deliver(client, e, inside)) {
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
            Assert.Equal("Committed", (await accepted.Content.ReadFromJsonAsync<OfflineOutcomeDto>(Ct))!.Result);
        }
        await using var db = Db();
        Assert.Single(await db.OfflineOutcomes.ToArrayAsync(Ct));
        Assert.DoesNotContain(await db.OfflineOutcomes.ToArrayAsync(Ct), o => o.CommandId == gap.CommandId);
        var windows = await db.OfflineLeaseWindows.Where(w => w.EnrollmentId == e.Id).OrderBy(w => w.IssuedAt).ToArrayAsync(Ct);
        Assert.Equal(2, windows.Length); Assert.All(windows, w => Assert.Equal("Crew", w.Module));
        Assert.Equal((t0, e.ExpiresAt), (windows[0].IssuedAt, windows[0].ExpiresAt));
        Assert.Equal((renewed.Authority.IssuedAt, renewed.ExpiresAt), (windows[1].IssuedAt, windows[1].ExpiresAt));
        Assert.Equal(string.Join(' ', OfflineApplicationEndpoints.RequiredGrants), windows[0].Grants);
        Assert.Equal(e.Authority.Digest, windows[0].AuthorityDigest);
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), x => x.Action == "OfflineRequest" && x.Result == "offline_capture_outside_lease");
        // Window history is append-only at the database too.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql("UPDATE offline.\"LeaseWindows\" SET \"ExpiresAt\" = \"ExpiresAt\" + interval '1 day'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql("DELETE FROM offline.\"LeaseWindows\""));
    }

    // QA fix: an enrollment issued before 20261213030811_OfflineLeaseWindows has no window rows.
    // Its honest captures stay judgeable (in-memory legacy window) and a renewal first records the
    // pre-renewal window (LegacyDerived, deterministic id) through the audited path.
    [Fact]
    public async Task Legacy_enrollment_without_window_history_keeps_honest_captures_across_renewal()
    {
        var clock = new OfflineTestClock(); var t0 = clock.Utc;
        await using var host = OfflineHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); }));
        using var client = Client(host); await Token(client); var e = await EnrollOffline(client);
        // Simulate a pre-history (legacy) enrollment: test-only removal of its window rows.
        await Sql("ALTER TABLE offline.\"LeaseWindows\" DISABLE TRIGGER offline_lease_window_immutable");
        await Sql($"DELETE FROM offline.\"LeaseWindows\" WHERE \"EnrollmentId\" = '{e.Id}'");
        await Sql("ALTER TABLE offline.\"LeaseWindows\" ENABLE TRIGGER offline_lease_window_immutable");
        var first = Captured(e) with { CapturedAt = t0.AddMinutes(5) };
        var second = Captured(e) with { CapturedAt = t0.AddMinutes(10) };
        var gap = Captured(e) with { CapturedAt = e.ExpiresAt.AddMinutes(10) };
        clock.Utc = t0.AddMinutes(20);
        // Before renewal: judged against the derived window; replay persists no history.
        using (var accepted = await Deliver(client, e, first)) Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await using (var db = Db()) Assert.Empty(await db.OfflineLeaseWindows.Where(w => w.EnrollmentId == e.Id).ToArrayAsync(Ct));
        clock.Utc = e.ExpiresAt.AddMinutes(30);
        using var renew = await Send(client, $"{OfflinePath}/{e.Id}/renew", new { }); Assert.Equal(HttpStatusCode.OK, renew.StatusCode);
        var renewed = (await renew.Content.ReadFromJsonAsync<OfflineContextDto>(Ct))!;
        using (var kept = await Deliver(client, e, second)) Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        using (var refused = await Deliver(client, e, gap)) {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode); Assert.Equal("offline_capture_outside_lease", await Code(refused));
        }
        await using var after = Db();
        var windows = await after.OfflineLeaseWindows.Where(w => w.EnrollmentId == e.Id).OrderBy(w => w.IssuedAt).ToArrayAsync(Ct);
        Assert.Equal(2, windows.Length);
        Assert.True(windows[0].LegacyDerived); Assert.False(windows[1].LegacyDerived);
        Assert.Equal(Poseidon.Domain.OfflineLeaseWindows.LegacyWindowId("Crew", e.Id), windows[0].Id);
        Assert.Equal((t0, e.ExpiresAt), (windows[0].IssuedAt, windows[0].ExpiresAt));
        Assert.Equal(string.Join(' ', OfflineApplicationEndpoints.RequiredGrants), windows[0].Grants);
        Assert.Equal((renewed.Authority.IssuedAt, renewed.ExpiresAt), (windows[1].IssuedAt, windows[1].ExpiresAt));
        Assert.Equal(2, await after.OfflineOutcomes.CountAsync(Ct));
        // A second renewal sees history and derives nothing more.
        clock.Utc = clock.Utc.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{OfflinePath}/{e.Id}/renew", new { })).StatusCode);
        await using var last = Db();
        Assert.Single(await last.OfflineLeaseWindows.Where(w => w.EnrollmentId == e.Id && w.LegacyDerived).ToArrayAsync(Ct));
    }

    [Fact]
    public async Task Capture_in_a_window_whose_issued_authority_copy_lacked_the_write_is_refused_even_with_current_rights()
    {
        var clock = new OfflineTestClock(); var t0 = clock.Utc;
        await using var host = OfflineHost().WithWebHostBuilder(b => b.ConfigureTestServices(s => { s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); }));
        using var client = Client(host); await Token(client); var e = await EnrollOffline(client);
        // Synthetic historical window issued with a read-only copy (no crew.write), after the first lease expired.
        var issued = e.ExpiresAt.AddMinutes(5); var until = issued.AddMinutes(20);
        await Sql($"INSERT INTO offline.\"LeaseWindows\" (\"TenantId\",\"Id\",\"Module\",\"EnrollmentId\",\"ActorId\",\"VesselId\",\"IssuedAt\",\"ExpiresAt\",\"AuthorityDigest\",\"Grants\") " +
            $"VALUES ('{e.TenantId}','{Guid.NewGuid()}','Crew','{e.Id}','{e.ActorId}','{e.VesselId}','{issued:O}','{until:O}','{new string('0', 64)}','crew.read read vessel.edit write.attribution')");
        var readOnlyCopy = Captured(e) with { CapturedAt = issued.AddMinutes(1) };
        clock.Utc = until.AddMinutes(1);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{OfflinePath}/{e.Id}/renew", new { })).StatusCode);
        using var refused = await Deliver(client, e, readOnlyCopy);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode); Assert.Equal("offline_authority_withdrawn", await Code(refused));
        await using var db = Db(); Assert.Empty(await db.OfflineOutcomes.ToArrayAsync(Ct));
    }

    [Fact]
    public async Task Authority_revoked_since_issue_is_refused_and_never_applied_even_inside_the_window()
    {
        await using var host = OfflineHost(); using var client = Client(host); await Token(client);
        var e = await EnrollOffline(client); var c = Captured(e);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var original = settings.Memberships[0];
        settings.Memberships[0] = original with { Permissions = ["directory.read", "crew.read"] };
        using (var revoked = await Deliver(client, e, c)) Assert.Contains(revoked.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
        await using (var db = Db()) {
            Assert.Empty(await db.OfflineOutcomes.ToArrayAsync(Ct));
            Assert.NotEqual("SYNTHETIC-A", (await db.CrewAssignments.SingleAsync(x => x.Id == e.AssignmentId, Ct)).WatchGroup);
        }
        // Restored current authority AND the issued copy both allow again: the frozen capture applies exactly once.
        settings.Memberships[0] = original;
        Assert.Equal(HttpStatusCode.OK, (await Deliver(client, e, c)).StatusCode);
        await using var after = Db(); Assert.Single(await after.OfflineOutcomes.ToArrayAsync(Ct));
    }
}
