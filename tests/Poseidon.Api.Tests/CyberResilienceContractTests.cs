using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-003-B without a database: the closed query vocabulary of the fleet restore test list, its filter/sort/paging and the registered audit
// vocabulary of the read it shares with the per-vessel list.
[Trait("Requirement", "RAD-003")]
public sealed class CyberResilienceContractTests
{
    private static IQueryCollection Q(params (string Key, string[] Values)[] pairs) => new QueryCollection(pairs.ToDictionary(p => p.Key, p => new StringValues(p.Values)));
    private static readonly DateTimeOffset T = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static CyberFleetRestoreTestDto Row(string vessel, string asset, string outcome, string state, int days, double recovery, double? loss) =>
        new(Guid.NewGuid(), Guid.NewGuid(), vessel, "FICTIONAL vessel " + vessel, Guid.NewGuid(), asset, "FICTIONAL system " + asset, state, outcome, recovery, loss, null, null, true, null, false,
            T.AddDays(days), null, T.AddDays(days), null);

    [Fact]
    public void Query_accepts_only_the_closed_keys_and_values()
    {
        var q = CyberResilienceEndpoints.Parse(Q());
        Assert.Equal(new CyberResilienceEndpoints.ListQuery(null, null, null, null, "completedAt", true, 1, CyberResilienceEndpoints.DefaultPageSize), q);
        var vessel = Guid.NewGuid();
        q = CyberResilienceEndpoints.Parse(Q(("vessel", [vessel.ToString()]), ("q", [" nav "]), ("outcome", ["FAIL"]), ("state", ["RECORDED"]), ("sort", ["vessel"]), ("dir", ["desc"]), ("page", ["3"]), ("pageSize", ["500"])));
        Assert.Equal(new CyberResilienceEndpoints.ListQuery(vessel, "nav", "FAIL", "RECORDED", "vessel", true, 3, 500), q);
        Assert.False(CyberResilienceEndpoints.Parse(Q(("sort", ["asset"])))!.Descending);
        foreach (var bad in new[] {
            Q(("vesselId", [vessel.ToString()])), Q(("vessel", ["not-a-guid"])), Q(("vessel", [Guid.Empty.ToString()])), Q(("outcome", ["No"])), Q(("outcome", ["OK"])), Q(("state", ["DONE"])),
            Q(("sort", ["summary"])), Q(("dir", ["up"])), Q(("page", ["0"])), Q(("page", ["-1"])), Q(("pageSize", ["501"])), Q(("pageSize", ["0"])), Q(("pageSize", ["1e2"])),
            Q(("q", [new string('x', 101)])), Q(("outcome", ["PASS", "FAIL"])), Q(("tenantId", [Guid.NewGuid().ToString()])) })
            Assert.Null(CyberResilienceEndpoints.Parse(bad));
    }

    [Fact]
    public void Rows_are_filtered_ordered_and_paged_with_the_total_and_unknown_data_loss_is_never_zero()
    {
        CyberFleetRestoreTestDto[] rows = [Row("V-B", "NAV", "PASS", "VERIFIED", 1, 100, 10), Row("V-A", "ECDIS", "FAIL", "RECORDED", 3, 400, null), Row("V-C", "NAVTEX", "UNKNOWN", "RETURNED", 2, 50, 0)];
        CyberResilienceEndpoints.ListQuery Query(string? q = null, string? outcome = null, string? state = null, string sort = "completedAt", bool desc = true, int page = 1, int size = 50) => new(null, q, outcome, state, sort, desc, page, size);

        var (items, total) = CyberResilienceEndpoints.Shape(rows, Query());
        Assert.Equal(["V-A", "V-C", "V-B"], items.Select(i => i.VesselCode)); Assert.Equal(3, total);
        (items, total) = CyberResilienceEndpoints.Shape(rows, Query(q: "nav"));
        Assert.Equal(2, total); Assert.All(items, i => Assert.Contains("NAV", i.AssetCode));
        (items, _) = CyberResilienceEndpoints.Shape(rows, Query(q: "v-b")); Assert.Equal("V-B", Assert.Single(items).VesselCode);
        (items, _) = CyberResilienceEndpoints.Shape(rows, Query(outcome: "FAIL")); Assert.Equal("V-A", Assert.Single(items).VesselCode);
        (items, _) = CyberResilienceEndpoints.Shape(rows, Query(state: "RETURNED")); Assert.Equal("V-C", Assert.Single(items).VesselCode);
        (items, _) = CyberResilienceEndpoints.Shape(rows, Query(sort: "vessel", desc: false)); Assert.Equal(["V-A", "V-B", "V-C"], items.Select(i => i.VesselCode));
        (items, _) = CyberResilienceEndpoints.Shape(rows, Query(sort: "recoveryMinutes")); Assert.Equal([400d, 100d, 50d], items.Select(i => i.RecoveryMinutes));
        // Unknown data loss sorts after every known value, both ways; zero stays a known value.
        (items, _) = CyberResilienceEndpoints.Shape(rows, Query(sort: "dataLossMinutes", desc: false)); Assert.Equal([0d, 10d, null], items.Select(i => i.DataLossMinutes));
        (items, _) = CyberResilienceEndpoints.Shape(rows, Query(sort: "dataLossMinutes")); Assert.Equal([10d, 0d, null], items.Select(i => i.DataLossMinutes));
        (items, total) = CyberResilienceEndpoints.Shape(rows, Query(page: 2, size: 2)); Assert.Equal((3, "V-B"), (total, Assert.Single(items).VesselCode));
        (items, total) = CyberResilienceEndpoints.Shape(rows, Query(page: 9, size: 2)); Assert.Equal((3, 0), (total, items.Length));
    }

    [Fact]
    public void The_read_and_every_refusal_are_registered_audit_codes()
    {
        foreach (var code in new[] { "Success", "permission_denied", "invalid_query", "resource_not_found" })
            Assert.True(SecurityEventCodes.Allows("CyberControlRead", code), code);
    }

    [Fact]
    public void Vessel_statuses_and_query_values_are_the_domain_vocabularies()
    {
        Assert.Equal(["NOT_CONFIGURED", "FAILED", "REVIEW_REQUIRED", "TARGETS_MET", "NO_REQUIRED_SYSTEMS"], CyberResiliencePolicy.Statuses);
        Assert.Equal(["UNKNOWN", "PASS", "FAIL"], CyberRestorePolicy.Integrities);
        Assert.Equal(["RECORDED", "VERIFIED", "RETURNED"], CyberRestorePolicy.States);
    }
}
