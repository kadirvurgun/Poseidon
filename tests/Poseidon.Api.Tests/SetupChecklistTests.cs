using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SET-01 "İlk kurulum": read-only setup checklist (GET /api/v1/setup-checklist). Lives in the DirectoryWorkspaceTests host
// (same owned PostgreSQL fixture and synthetic membership). Real host; synthetic FICTIONAL data only; nothing is seeded as verified.
// AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] SetupKeys = ["company", "fleet-groups", "vessel-types", "vessels", "positions", "training-types", "crew", "equipment-types", "equipment", "part-catalog",
        "ports", "suppliers", "ptw-work-types", "required-certificates", "users"];

    private async Task<JsonElement> SetupChecklist(HttpClient client)
    {
        using var response = await client.GetAsync("/api/v1/setup-checklist", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.Clone();
        // Closed shape: exactly these members, steps exactly the 15 keys in setup order.
        Assert.Equal(["contractVersion", "asOf", "steps"], root.EnumerateObject().Select(p => p.Name));
        Assert.Equal("setup-checklist.v2", root.GetProperty("contractVersion").GetString());
        Assert.Equal(TimeSpan.Zero, root.GetProperty("asOf").GetDateTimeOffset().Offset);
        var steps = root.GetProperty("steps").EnumerateArray().ToArray();
        Assert.Equal(SetupKeys, steps.Select(s => s.GetProperty("key").GetString()));
        foreach (var step in steps)
        {
            Assert.Equal(["key", "state", "count"], step.EnumerateObject().Select(p => p.Name));
            var state = step.GetProperty("state").GetString();
            var count = step.GetProperty("count");
            switch (state)
            {
                case "NOT_READABLE": Assert.Equal(JsonValueKind.Null, count.ValueKind); break;
                case "MISSING": Assert.Equal(0, count.GetInt32()); break;
                case "COMPLETE": Assert.True(count.GetInt32() > 0); break;
                default: Assert.Fail("unexpected state " + state); break;
            }
        }
        return root;
    }

    private static JsonElement SetupStep(JsonElement root, string key) => root.GetProperty("steps").EnumerateArray().Single(s => s.GetProperty("key").GetString() == key);
    private static int? SetupCount(JsonElement root, string key) => SetupStep(root, key).GetProperty("count") is { ValueKind: JsonValueKind.Number } n ? n.GetInt32() : null;

    private static async Task<int> ApprovedListEntries(PoseidonDbContext db, string kind, CancellationToken ct) =>
        await db.CompanyRules.AsNoTracking().SingleOrDefaultAsync(r => r.Kind == kind && r.State == CompanyRulePolicy.Approved, ct) is { } row
            ? CompanyRuleEndpoints.Content(row).Items.Length : 0;

    [Fact]
    [Trait("Requirement", "SET-01")]
    public async Task Setup_checklist_counts_each_step_with_its_own_read_gate_inside_the_tenant()
    {
        await using var host = Host(technicalRead: true); using var client = Client(host);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships[0] = member with { Permissions = [.. member.Permissions, "hr.position.read", "hr.person.read", "config.read", "membership.read"] };
        await Token(client);
        await RegistryVessel(client, "SET01-A", "Ship");
        var root = await SetupChecklist(client);

        await using var db = Db();
        var vessels = await db.Vessels.CountAsync(v => v.Status == VesselRegistryPolicy.Active, Ct);
        var expected = new Dictionary<string, int>
        {
            ["company"] = await db.Companies.CountAsync(c => c.LegalEntityStatus == "Active", Ct),
            ["fleet-groups"] = await db.FleetGroups.CountAsync(g => g.Status == "Active", Ct),
            ["vessel-types"] = await db.VesselTypes.CountAsync(t => t.Status == "Active", Ct),
            ["vessels"] = vessels,
            ["positions"] = await db.HrPositionDefinitions.CountAsync(p => p.State == "Active", Ct),
            ["training-types"] = await db.TrainingTypes.CountAsync(t => t.Status == "Active", Ct),
            ["crew"] = await db.Persons.CountAsync(Ct),
            ["equipment-types"] = await db.EquipmentTypes.CountAsync(t => t.Status == "Active", Ct),
            ["equipment"] = await db.Assets.CountAsync(a => a.Status != "Inactive", Ct),
            ["part-catalog"] = await db.PartCatalogItems.CountAsync(p => p.Status == "Active", Ct),
            ["ports"] = await ApprovedListEntries(db, CompanyRulePolicy.Ports, Ct),
            ["suppliers"] = await ApprovedListEntries(db, CompanyRulePolicy.Suppliers, Ct),
            ["ptw-work-types"] = await ApprovedListEntries(db, CompanyRulePolicy.PtwWorkTypes, Ct),
            ["required-certificates"] = await ApprovedListEntries(db, CompanyRulePolicy.Certificates, Ct),
            ["users"] = await db.AccountMemberships.CountAsync(m => m.Status == "Active", Ct),
        };
        foreach (var key in SetupKeys)
        {
            Assert.Equal(expected[key], SetupCount(root, key));
            Assert.Equal(expected[key] > 0 ? "COMPLETE" : "MISSING", SetupStep(root, key).GetProperty("state").GetString());
        }
        Assert.True(vessels >= 1);

        var events = await db.Set<SecurityEvent>().ToArrayAsync(Ct);
        Assert.Contains(events, e => e.Action == "SetupChecklistRead" && e.Result == "Success");
    }

    [Fact]
    [Trait("Requirement", "SET-01")]
    public async Task Setup_checklist_shows_steps_without_their_read_right_as_not_readable_never_missing()
    {
        // The default synthetic member is a tenant-wide directory reader without HR, configuration, membership or equipment rights.
        await using var host = Host(); using var client = Client(host); await Token(client);
        var root = await SetupChecklist(client);
        foreach (var key in new[] { "positions", "crew", "equipment", "ports", "suppliers", "ptw-work-types", "required-certificates", "users" })
        {
            Assert.Equal("NOT_READABLE", SetupStep(root, key).GetProperty("state").GetString());
            Assert.Null(SetupCount(root, key));
        }
        foreach (var key in new[] { "company", "fleet-groups", "vessel-types", "vessels", "training-types", "equipment-types", "part-catalog" })
            Assert.NotEqual("NOT_READABLE", SetupStep(root, key).GetProperty("state").GetString());
    }

    [Fact]
    [Trait("Requirement", "SET-01")]
    public async Task Setup_checklist_never_counts_another_tenant_and_refuses_query_keys_and_non_tenant_wide_readers()
    {
        var other = seed.Tenants[1].Id;
        int otherVessels;
        await using (var db = Db(other)) otherVessels = await db.Vessels.CountAsync(v => v.Status == VesselRegistryPolicy.Active, Ct);

        await using (var host = Host())
        {
            using var client = Client(host); await Token(client);
            // A new vessel of tenant 0 raises tenant 0 only.
            var before = SetupCount(await SetupChecklist(client), "vessels");
            await RegistryVessel(client, "SET01-X", "Tug");
            Assert.Equal(before + 1, SetupCount(await SetupChecklist(client), "vessels"));

            foreach (var query in new[] { "?tenantId=" + other, "?q=a", "?x=" })
            {
                using var refused = await client.GetAsync("/api/v1/setup-checklist" + query, Ct);
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                Assert.Equal("invalid_filter", await RegistryCode(refused));
            }
        }
        await using (var host = Host())
        {
            using var client = Client(host);
            var settings = host.Services.GetRequiredService<FederationSettings>();
            settings.Memberships[0] = settings.Memberships[0] with { TenantId = other };
            await Token(client);
            Assert.Equal(otherVessels, SetupCount(await SetupChecklist(client), "vessels"));
        }
        await using (var host = Host(manage: false, read: false))
        {
            using var client = Client(host); await Token(client);
            using var denied = await client.GetAsync("/api/v1/setup-checklist", Ct);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            Assert.Equal("permission_denied", await RegistryCode(denied));
        }
        await using var check = Db();
        var events = await check.Set<SecurityEvent>().ToArrayAsync(Ct);
        Assert.Contains(events, e => e.Action == "SetupChecklistRead" && e.Result == "Invalid");
        Assert.Contains(events, e => e.Action == "SetupChecklistRead" && e.Result == "Denied");
    }
}
