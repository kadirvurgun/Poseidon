using Microsoft.Extensions.Configuration;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-004 QA finding 1: the suitability gate mode is a deployment/customer setting. It is not part of the declaration
// lineage (switching it never turns saved assignments PolicyStale) and anything but the exact "Advisory" is Enforced.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-004")]
public sealed class CrewSuitabilityGateSettingTests
{
    private static CrewAssignmentPolicy Bind(string? gate)
    {
        var values = new Dictionary<string, string?> {
            ["CrewAssignmentPolicy:Version"] = "FICTIONAL-v1", ["CrewAssignmentPolicy:TimeZone"] = "UTC",
            ["CrewAssignmentPolicy:EffectiveStatuses:0"] = "Onboard", ["CrewAssignmentPolicy:Provenances:0"] = "UserDeclaredUnverified" };
        if (gate != null) values["CrewAssignmentPolicy:SuitabilityGate"] = gate;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build().GetSection("CrewAssignmentPolicy")
            .Get<CrewAssignmentPolicy>(o => o.ErrorOnUnknownConfiguration = true)!;
    }

    [Theory]
    [InlineData(null, false, "ENFORCED")]
    [InlineData("Enforced", false, "ENFORCED")]
    [InlineData("Advisory", true, "ADVISORY")]
    [InlineData("advisory", false, "ENFORCED")]
    [InlineData("Off", false, "ENFORCED")]
    [InlineData("", false, "ENFORCED")]
    public void Only_the_exact_advisory_value_relaxes_the_gate(string? gate, bool advisory, string enforcement)
    {
        var policy = Bind(gate);
        Assert.Equal(advisory, policy.SuitabilityAdvisory);
        Assert.Equal(enforcement, CrewSuitabilityEnforcement.Of(policy));
    }

    [Fact]
    public void Gate_mode_is_not_part_of_the_declaration_fingerprint()
    {
        var enforced = Bind(null);
        Assert.True(enforced.Configured);
        Assert.Equal(enforced.Fingerprint(), Bind("Advisory").Fingerprint());
        Assert.DoesNotContain("Suitability", System.Text.Json.JsonSerializer.Serialize(enforced));
    }
}
