using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// OE-04 (security hardening 25.12.2026): fictional (KURGUSAL) appointments start only in Development/Test, or in Staging with
// the explicit UAT opt-in. A Staging name alone, a misspelled switch and Production are refused. Pure unit test, no database.
public sealed class FictionalAppointmentsGuardTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Poseidon.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IConfiguration Config(string? uatSwitch) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Authentication:Oidc:Memberships:0:Appointments:0:Reference"] = "KURGUSAL-MASTER-01",
        ["Uat:FictionalAppointments"] = uatSwitch,
    }).Build();

    [Theory]
    [InlineData("Development", null)]
    [InlineData("Test", null)]
    [InlineData("Staging", "synthetic-only")]
    public void Allowed_hosts_start_with_fictional_appointments(string environment, string? uatSwitch) =>
        FictionalAppointments.Refuse(Config(uatSwitch), new Env(environment));

    [Theory]
    [InlineData("Staging", null)]
    [InlineData("Staging", "Synthetic-Only")]
    [InlineData("Staging", "true")]
    [InlineData("Production", "synthetic-only")]
    [InlineData("Pilot", "synthetic-only")]
    public void Other_hosts_refuse_fictional_appointments(string environment, string? uatSwitch) =>
        Assert.Equal("fictional_appointment_not_allowed",
            Assert.Throws<InvalidOperationException>(() => FictionalAppointments.Refuse(Config(uatSwitch), new Env(environment))).Message);

    [Fact]
    public void A_host_without_fictional_appointments_never_needs_the_switch()
    {
        var plain = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Authentication:Oidc:Memberships:0:Appointments:0:Reference"] = "MASTER-01" }).Build();
        FictionalAppointments.Refuse(plain, new Env("Production"));
    }
}
