namespace Poseidon.Api;

// IDENTITY-ADOPT follow-up (PO 13.12.2026: the approval accounts must be managed on the screen too). Appointments (decision
// authorities) are operator data that the administration screen deliberately never creates. When a configured membership is
// adopted into the database, its appointments move to an APPOINTMENTS OVERLAY (Authentication:Oidc:AppointmentOverlays):
//
// - The overlay carries duty data only. The type has no Permissions, TenantWideRead/Manage, VesselGrants, RoleReferences,
//   ActiveCompanyId or SystemAdministrator member, and the section binds with ErrorOnUnknownConfiguration, so an overlay that
//   tries to carry any of them stops the API at start-up instead of being silently honoured.
// - It is never an identity source. ActorResolver, HumanMembership.Is, the administrator count, the delegation ceiling, the
//   member list's "configuration-managed"/"shadowed" marks and the sign-in path read FederationSettings.Memberships only, so an
//   overlay neither authenticates, nor grants, nor shadows the database membership; the database grant governs the person.
// - Appointment readers read FederationSettings.Appointees(): the operator memberships plus the overlays. Every one of them
//   starts from a resolved TrustedActor (or a recorded act of one) and still requires the actor's own permission and role
//   context. A database actor resolves only while its membership is Active (ActorResolver.Provisioned), so a suspended or
//   revoked membership makes the overlay unusable for every new act. An overlay appointment names a role id the database
//   actor holds (its grant's bundle role ids); otherwise it simply matches nothing.
// - Start-up refuses an overlay that is not a human entry, is incomplete, is listed twice, or names an identity/actor that also
//   has an operator membership (one person, one source of appointments).
public sealed class AppointmentOverlay
{
    public string Issuer { get; set; } = "";
    public string Subject { get; set; } = "";
    public Guid ActorId { get; set; }
    public Guid TenantId { get; set; }
    public string ActorKind { get; set; } = "Unspecified";
    public TugOperationsAuthority[] TugOperationsAuthorities { get; set; } = [];
    public HumanAuthority[] HumanAuthorities { get; set; } = [];
    public DailyReviewAuthority[] DailyReviewAuthorities { get; set; } = [];
    public CertificateAssertionAuthority[] CertificateAssertionAuthorities { get; set; } = [];
    public RegulatoryAuthority[] RegulatoryAuthorities { get; set; } = [];
    public HumanTraceReader[] HumanTraceReaders { get; set; } = [];
    public CrewCatalogAuthority[] CrewCatalogAuthorities { get; set; } = [];
    public CrewAuthority[] CrewAuthorities { get; set; } = [];
    public DepartureAuthority[] DepartureAuthorities { get; set; } = [];
    public ShipOperationsAuthority[] ShipOperationsAuthorities { get; set; } = [];
    public DataOwnerAuthority[] DataOwnerAuthorities { get; set; } = [];
    public RegulatoryReviewerAuthority[] RegulatoryReviewerAuthorities { get; set; } = [];
    public PilotGateAuthority[] PilotGateAuthorities { get; set; } = [];

    /// <summary>The appointment view of this overlay: no permission, scope, role reference, company or system administrator switch.</summary>
    public Membership AsAppointee() => new(Issuer, Subject, ActorId, TenantId, [])
    {
        ActorKind = ActorKind,
        TugOperationsAuthorities = TugOperationsAuthorities ?? [],
        HumanAuthorities = HumanAuthorities ?? [],
        DailyReviewAuthorities = DailyReviewAuthorities ?? [],
        CertificateAssertionAuthorities = CertificateAssertionAuthorities ?? [],
        RegulatoryAuthorities = RegulatoryAuthorities ?? [],
        HumanTraceReaders = HumanTraceReaders ?? [],
        CrewCatalogAuthorities = CrewCatalogAuthorities ?? [],
        CrewAuthorities = CrewAuthorities ?? [],
        DepartureAuthorities = DepartureAuthorities ?? [],
        ShipOperationsAuthorities = ShipOperationsAuthorities ?? [],
        DataOwnerAuthorities = DataOwnerAuthorities ?? [],
        RegulatoryReviewerAuthorities = RegulatoryReviewerAuthorities ?? [],
        PilotGateAuthorities = PilotGateAuthorities ?? []
    };
}

internal static class AppointmentOverlays
{
    internal const string Section = "Authentication:Oidc:AppointmentOverlays";

    /// <summary>Null when the overlays are acceptable; otherwise a closed reason code (no identity value).</summary>
    internal static string? Problem(FederationSettings settings)
    {
        var overlays = settings.AppointmentOverlays ?? [];
        foreach (var o in overlays)
        {
            if (o == null || o.ActorId == Guid.Empty || o.TenantId == Guid.Empty || string.IsNullOrWhiteSpace(o.Issuer) || string.IsNullOrWhiteSpace(o.Subject))
                return "appointment_overlay_incomplete";
            if (!string.Equals(o.ActorKind, "Human", StringComparison.Ordinal)) return "appointment_overlay_not_human";
            if (overlays.Count(x => x != null && (x.TenantId == o.TenantId && x.ActorId == o.ActorId || x.Issuer == o.Issuer && x.Subject == o.Subject)) != 1)
                return "appointment_overlay_duplicate";
            if (settings.Memberships.Any(m => m.TenantId == o.TenantId && m.ActorId == o.ActorId || m.Issuer == o.Issuer && m.Subject == o.Subject))
                return "appointment_overlay_shadows_membership";
        }
        return null;
    }

    internal static void Refuse(FederationSettings settings)
    {
        if (Problem(settings) is { } problem) throw new InvalidOperationException(problem);
    }
}
