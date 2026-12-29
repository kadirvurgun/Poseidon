namespace Poseidon.Api;

// UAT-DEPLOY-01: infra/uat/manage.py marks the appointments of its approval profiles as fictional. Decisions made with them
// are synthetic, so a host that could be a real one must not start with them. An unset environment name is Production.
// Every value below a membership or an appointments overlay is read, so an appointment type added later is covered without a change here.
internal static class FictionalAppointments
{
    internal const string Marker = "KURGUSAL";
    // OE-04 (security hardening 25.12.2026): Staging alone is not proof of a UAT host (a production server set to Staging by
    // mistake would pass). Staging also needs this exact, case-sensitive opt-in; infra/uat/compose.uat.yaml sets it for UAT.
    internal const string SwitchKey = "Uat:FictionalAppointments";

    internal static void Refuse(IConfiguration configuration, IHostEnvironment environment)
    {
        if (environment.IsDevelopment() || environment.IsEnvironment("Test")) return;
        if (environment.IsStaging() && string.Equals(configuration[SwitchKey], Poseidon.Persistence.Seeding.SyntheticSeedPolicy.UatSwitchValue, StringComparison.Ordinal)) return;
        if (new[] { "Authentication:Oidc:Memberships", AppointmentOverlays.Section }.SelectMany(s => configuration.GetSection(s).AsEnumerable())
            .Any(x => x.Value?.Contains(Marker, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidOperationException("fictional_appointment_not_allowed");
    }
}
