using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-006 vessel identity history on /api/v1/vessels/{id}/identity-history. Real host and owned PostgreSQL; synthetic FICTIONAL
// names/owners only. AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private Task<HttpResponseMessage> SendIdentity(HttpClient client, Guid vessel, object body, string? key = null) =>
        Send(client, $"vessels/{vessel}/identity-history", body, key);

    private static object IdentityEntry(string attribute, string value, string effectiveFrom, string? note = null, Guid? supersedesId = null, string? sourceReference = null) =>
        new { attribute, value, effectiveFrom, sourceReference, note, supersedesId };

    [Fact]
    [Trait("Requirement", "RAD-006")]
    public async Task Identity_history_is_appended_corrected_never_rewritten_and_marks_the_current_values()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var ship = await RegistryVessel(client, "RAD006-S", "Ship");
        var empty = (await client.GetFromJsonAsync<VesselIdentityHistoryDto>($"/api/v1/vessels/{ship.Id}/identity-history", Ct))!;
        Assert.Empty(empty.Items); Assert.Equal("NotConfigured", empty.Screening); Assert.True(empty.CanRecord);

        using (var bad = await SendIdentity(client, ship.Id, IdentityEntry("Flag", "TUR", "2099-01-01")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode); Assert.Equal("validation_failed", await RegistryCode(bad));
            var errors = JsonDocument.Parse(await bad.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors");
            Assert.Equal("iso_country_code_required", errors.GetProperty("value")[0].GetString());
            Assert.Equal("out_of_range", errors.GetProperty("effectiveFrom")[0].GetString());
        }
        using (var mass = await Send(client, $"vessels/{ship.Id}/identity-history", new { attribute = "Name", value = "X", effectiveFrom = "2020-01-01", tenantId = Guid.NewGuid() }))
            Assert.Equal(HttpStatusCode.BadRequest, mass.StatusCode);

        var key = Guid.NewGuid().ToString();
        var first = IdentityEntry("Name", "KURGUSAL Yıldız", "2010-03-01", sourceReference: "KURGUSAL sicil özeti 2010");
        using (var saved = await SendIdentity(client, ship.Id, first, key)) Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using (var replay = await SendIdentity(client, ship.Id, first, key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }
        using (var reused = await SendIdentity(client, ship.Id, IdentityEntry("Name", "KURGUSAL Başka", "2010-03-01"), key))
            Assert.Equal("idempotency_key_reused", await RegistryCode(reused));
        using var renamed = await SendIdentity(client, ship.Id, IdentityEntry("Name", "KURGUSAL Ufk", "2019-07-15"));
        var afterRename = (await renamed.Content.ReadFromJsonAsync<VesselIdentityHistoryDto>(Ct))!;
        Assert.Equal(2, afterRename.Total);
        var wrong = afterRename.Items.Single(x => x.Value == "KURGUSAL Ufk");
        Assert.True(wrong.Current); Assert.False(afterRename.Items.Single(x => x.Value == "KURGUSAL Yıldız").Current);
        Assert.All(afterRename.Items, x => Assert.Equal("Declared", x.Provenance));

        // A correction keeps the wrong entry, needs a reason and may happen only once per entry and only for the same attribute.
        using (var noReason = await SendIdentity(client, ship.Id, IdentityEntry("Name", "KURGUSAL Ufuk", "2019-07-15", supersedesId: wrong.Id)))
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        using (var otherAttribute = await SendIdentity(client, ship.Id, IdentityEntry("Flag", "TR", "2019-07-15", note: "düzeltme", supersedesId: wrong.Id)))
            Assert.Equal("identity_entry_mismatch", await RegistryCode(otherAttribute));
        using var corrected = await SendIdentity(client, ship.Id, IdentityEntry("Name", "KURGUSAL Ufuk", "2019-07-15", note: "Yazım hatası", supersedesId: wrong.Id));
        var history = (await corrected.Content.ReadFromJsonAsync<VesselIdentityHistoryDto>(Ct))!;
        Assert.Equal(3, history.Total);
        var fix = history.Items.Single(x => x.Value == "KURGUSAL Ufuk");
        Assert.True(fix.Current); Assert.Equal(wrong.Id, fix.SupersedesId);
        var old = history.Items.Single(x => x.Id == wrong.Id);
        Assert.False(old.Current); Assert.Equal(fix.Id, old.SupersededById);
        using (var twice = await SendIdentity(client, ship.Id, IdentityEntry("Name", "KURGUSAL Ufuk 2", "2019-07-15", note: "tekrar", supersedesId: wrong.Id)))
            Assert.Equal("identity_entry_superseded", await RegistryCode(twice));

        // Another vessel's entry is never a correction target; the vessel definition's own name is not changed by history.
        var other = await RegistryVessel(client, "RAD006-O", "Ship");
        using (var foreignEntry = await SendIdentity(client, other.Id, IdentityEntry("Name", "KURGUSAL X", "2019-07-15", note: "x", supersedesId: fix.Id)))
            Assert.Equal("identity_entry_mismatch", await RegistryCode(foreignEntry));
        var row = (await client.GetFromJsonAsync<VesselRegistryRowDto>($"/api/v1/vessel-registry/{ship.Id}", Ct))!;
        Assert.Equal(ship.Name, row.Name);

        await using var db = Db();
        var stored = await db.VesselIdentityEntries.IgnoreQueryFilters().SingleAsync(x => x.Id == wrong.Id, Ct);
        stored.Value = "rewritten";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        // The audit records the attribute and correction marker, never the declared values.
        // The projection is stored as JSON text in ChangeSummary; the default serializer would escape its quotes and the Turkish letters,
        // so the rows are serialized unescaped to check both the closed fields and the absence of the declared values.
        var audit = JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.EntityType == "VesselIdentityEntry").ToArrayAsync(Ct),
            new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.Contains("\\\"field\\\":\\\"Attribute\\\"", audit, StringComparison.Ordinal); Assert.Contains("Supersedes", audit, StringComparison.Ordinal);
        Assert.DoesNotContain("KURGUSAL Ufuk", audit); Assert.DoesNotContain("Yazım hatası", audit);
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "VesselIdentityRecord" && e.Result == "validation_failed");
    }

    [Fact]
    [Trait("Requirement", "RAD-006")]
    public async Task Identity_history_needs_csrf_a_key_and_stays_inside_the_tenant()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var ship = await RegistryVessel(client, "RAD006-X", "Ship");
        using (var noCsrf = Client(host))
        using (var refused = await SendIdentity(noCsrf, ship.Id, IdentityEntry("Flag", "MT", "2015-01-01")))
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using (var noKey = await SendIdentity(client, ship.Id, IdentityEntry("Flag", "MT", "2015-01-01"), ""))
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        using (var page = await client.GetAsync($"/api/v1/vessels/{ship.Id}/identity-history?limit=101", Ct))
            Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
        using (var saved = await SendIdentity(client, ship.Id, IdentityEntry("Flag", "MT", "2015-01-01")))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships[0] = member with { TenantId = seed.Tenants[1].Id };
        await Token(client);
        using (var foreignRead = await client.GetAsync($"/api/v1/vessels/{ship.Id}/identity-history", Ct))
            Assert.Equal(HttpStatusCode.NotFound, foreignRead.StatusCode);
        using (var foreignWrite = await SendIdentity(client, ship.Id, IdentityEntry("Flag", "PA", "2016-01-01")))
            Assert.Equal(HttpStatusCode.NotFound, foreignWrite.StatusCode);
    }
}
