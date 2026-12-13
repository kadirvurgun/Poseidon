using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// MD-01 demo fixture values are clearly fictional and pass the same rules as an operator entry (no PostgreSQL needed).
public sealed class VesselRegistryParticularsFixtureTests
{
    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Fixture_values_are_fictional_unique_and_valid()
    {
        var values = VesselRegistryParticularsFixtures.Values;
        Assert.Equal(values.Count, values.Values.Select(v => v.ImoNumber).Distinct().Count());
        Assert.Equal(values.Count, values.Values.Select(v => v.Mmsi).Distinct().Count());
        foreach (var (id, p) in values)
        {
            Assert.True(VesselRegistryParticularsPolicy.IsImoNumber(p.ImoNumber));
            Assert.StartsWith("1000", p.ImoNumber, StringComparison.Ordinal);
            // MID 200 is not allocated to any administration: never a real ship station.
            Assert.StartsWith("200", p.Mmsi, StringComparison.Ordinal);
            Assert.StartsWith("FIC", p.CallSign, StringComparison.Ordinal);
            Assert.StartsWith("KURGUSAL", p.PortOfRegistry, StringComparison.Ordinal);
            var tug = p.BollardPullTonnes != null;
            Assert.Empty(VesselRegistryParticularsPolicy.Validate(new(p.ImoNumber, p.Mmsi, p.CallSign, p.GrossTonnage, p.NetTonnage, p.Deadweight,
                p.BuildYear, p.PortOfRegistry, p.BollardPullTonnes, 1), tug, 2026));
            // The IMO numbers repeat the fictional regulatory profile fixture, so the two never disagree on a demo vessel.
            Assert.Equal(VesselProfileFixtures.Profiles[id].Imo, p.ImoNumber);
        }
    }
}
