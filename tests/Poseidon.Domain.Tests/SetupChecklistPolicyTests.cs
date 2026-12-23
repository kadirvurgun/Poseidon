using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SET-01 first-time setup checklist: closed step order and the state mapping (UNKNOWN never becomes MISSING or COMPLETE).
public sealed class SetupChecklistPolicyTests
{
    [Fact]
    [Trait("Requirement", "SET-01")]
    public void Steps_are_the_closed_v2_list_in_setup_order()
    {
        Assert.Equal("setup-checklist.v2", SetupChecklistPolicy.ContractVersion);
        Assert.Equal(["company", "fleet-groups", "vessel-types", "vessels", "positions", "training-types", "crew", "equipment-types", "equipment", "part-catalog", "ports", "suppliers",
            "ptw-work-types", "required-certificates", "users"], SetupChecklistPolicy.Keys);
        Assert.Equal(SetupChecklistPolicy.Keys.Length, SetupChecklistPolicy.Keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(["COMPLETE", "MISSING", "NOT_READABLE"], SetupChecklistPolicy.States);
    }

    [Theory]
    [Trait("Requirement", "SET-01")]
    [InlineData(true, 1, "COMPLETE", 1)]
    [InlineData(true, 42, "COMPLETE", 42)]
    [InlineData(true, 0, "MISSING", 0)]
    [InlineData(true, null, "NOT_READABLE", null)]
    [InlineData(true, -1, "NOT_READABLE", null)]
    [InlineData(false, 0, "NOT_READABLE", null)]
    [InlineData(false, 5, "NOT_READABLE", null)]
    [InlineData(false, null, "NOT_READABLE", null)]
    public void State_follows_readability_then_count(bool readable, int? count, string state, int? shown)
    {
        var resolved = SetupChecklistPolicy.Resolve(readable, count);
        Assert.Equal((state, shown), (resolved.State, resolved.Count));
    }
}
