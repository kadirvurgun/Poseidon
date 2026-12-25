namespace Poseidon.Persistence.Seeding;

// Security hardening 25.12.2026 (TP-02 / deploy item 8): who may load the synthetic seed and the FICTIONAL demo fixtures.
// Development and Test always may. The single-VPS UAT runs the migrator as Staging and asks for them with an explicit,
// exactly spelled switch, instead of pretending to be Development (which also changes other framework behaviour).
// Production, a missing environment name and every other name are refused, whatever the switch says. Exact, case-sensitive
// comparison: "staging", "STAGING" or a switch value with spaces are refused (fail closed).
public static class SyntheticSeedPolicy
{
    /// <summary>Process environment variable of the UAT switch (infra/uat/deploy.sh sets it for the seed runs only).</summary>
    public const string UatSwitchVariable = "POSEIDON_UAT_SYNTHETIC_SEED";

    /// <summary>The only value that enables the switch.</summary>
    public const string UatSwitchValue = "synthetic-only";

    public static bool Allowed(string? environment, string? uatSwitch) =>
        environment is "Development" or "Test"
        || (environment == "Staging" && string.Equals(uatSwitch, UatSwitchValue, StringComparison.Ordinal));

    public static void EnsureAllowed(string? environment, string? uatSwitch, string what)
    {
        if (!Allowed(environment, uatSwitch))
            throw new InvalidOperationException(
                $"{what} is allowed only in Development or Test, or in Staging with {UatSwitchVariable}={UatSwitchValue} (synthetic UAT); never in Production.");
    }

    /// <summary>The switch as the current process sees it.</summary>
    public static string? UatSwitchFromEnvironment() => Environment.GetEnvironmentVariable(UatSwitchVariable);
}
