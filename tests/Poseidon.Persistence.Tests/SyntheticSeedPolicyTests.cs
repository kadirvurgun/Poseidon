using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// Security hardening 25.12.2026: the UAT seed no longer runs the migrator as Development. Staging needs the exact switch;
// Production and every other name are refused whatever the switch says.
public sealed class SyntheticSeedPolicyTests
{
    [Theory]
    [InlineData("Development", null)]
    [InlineData("Test", null)]
    [InlineData("Development", "anything")]
    [InlineData("Staging", "synthetic-only")]
    public void Synthetic_seed_is_allowed_in_development_test_and_switched_staging(string environment, string? uatSwitch)
    {
        Assert.True(SyntheticSeedPolicy.Allowed(environment, uatSwitch));
        SyntheticSeedPolicy.EnsureAllowed(environment, uatSwitch, "seed");
        DemoFixtureCommand.EnsureAllowed(environment, uatSwitch);
    }

    [Theory]
    [InlineData("Production", "synthetic-only")]
    [InlineData("Production", null)]
    [InlineData(null, "synthetic-only")]
    [InlineData("", "synthetic-only")]
    [InlineData("Staging", null)]
    [InlineData("Staging", "")]
    [InlineData("Staging", "1")]
    [InlineData("Staging", "true")]
    [InlineData("Staging", "Synthetic-Only")]
    [InlineData("Staging", " synthetic-only")]
    [InlineData("staging", "synthetic-only")]
    [InlineData("STAGING", "synthetic-only")]
    [InlineData("Uat", "synthetic-only")]
    [InlineData("production", "synthetic-only")]
    public void Synthetic_seed_is_refused_everywhere_else(string? environment, string? uatSwitch)
    {
        Assert.False(SyntheticSeedPolicy.Allowed(environment, uatSwitch));
        var refused = Assert.Throws<InvalidOperationException>(() => SyntheticSeedPolicy.EnsureAllowed(environment, uatSwitch, "seed"));
        Assert.Contains("never in Production", refused.Message);
        if (environment is not null)
            Assert.Throws<InvalidOperationException>(() => DemoFixtureCommand.EnsureAllowed(environment, uatSwitch));
    }

    [Fact]
    public async Task Demo_fixture_command_checks_the_switch_before_any_connection()
    {
        // The guard runs before a connection is opened, so an unusable connection string proves the order.
        await Assert.ThrowsAsync<InvalidOperationException>(() => DemoFixtureCommand.RunAsync(
            "not-used-before-environment-guard", "Staging", SeedValidationTests.Demo(), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => DemoFixtureCommand.RunAsync(
            "not-used-before-environment-guard", "Production", SeedValidationTests.Demo(), TestContext.Current.CancellationToken, "synthetic-only"));
    }

    [Fact]
    public void The_uat_deploy_never_runs_the_migrator_as_development()
    {
        var deploy = File.ReadAllText(Path.Combine(RepositoryRoot.Find(), "infra", "uat", "deploy.sh"));
        Assert.DoesNotContain("DOTNET_ENVIRONMENT=Development", deploy);
        Assert.Contains($"{SyntheticSeedPolicy.UatSwitchVariable}={SyntheticSeedPolicy.UatSwitchValue}", deploy);
        Assert.Contains("DOTNET_ENVIRONMENT=Staging", deploy);
    }
}

internal static class RepositoryRoot
{
    public static string Find()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "infra", "uat", "app-role.sql")) && File.Exists(Path.Combine(dir.FullName, "global.json")))
                return dir.FullName;
        throw new InvalidOperationException("repository root not found above " + AppContext.BaseDirectory);
    }
}
