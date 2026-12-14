using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-ADOPT follow-up (PO 13.12.2026: the approval accounts esra/kadir/esra.onay must be managed on the screen). An adopted
// person is governed by its database grant; its operator appointments come from an appointments overlay that carries duty data
// only, is never an identity source and is usable only while the database membership is active. Unit level (no host, no
// database); the database path is IdentityAdoptCommandPostgresTests (CI).
[Trait("Category", "Unit")]
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class AppointmentOverlayTests
{
    private static readonly Guid Tenant = Guid.Parse("10000000-0000-0000-0000-000000000001"), Vessel = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private static readonly string Role = MembershipRoleBundles.Find("tenant-admin")!.RoleId.ToString("D");
    private const string Issuer = LocalIdentityPolicy.LocalIssuer;

    private static DepartureAuthority Master(Guid? role = null) =>
        new(Guid.NewGuid(), Vessel, role ?? Guid.Parse(Role), "Master", "FICTIONAL synthetic appointment; not operational", Now.AddDays(-1), Now.AddDays(30));

    private static AppointmentOverlay Overlay(Guid actor, string kind = "Human", DepartureAuthority[]? duties = null) =>
        new() { Issuer = Issuer, Subject = actor.ToString("D"), ActorId = actor, TenantId = Tenant, ActorKind = kind, DepartureAuthorities = duties ?? [Master()] };

    private static readonly string[] Granted = ["directory.read", "directory.write", "departure.readiness.read", "departure.decide", "membership.manage"];

    private static MembershipSnapshot Snapshot(Guid actor, MembershipStatus status = MembershipStatus.Active) =>
        new(actor, Guid.NewGuid(), Tenant, status, 1, null, null, [], false,
            new ProvisionedGrant(1, ["tenant-admin"], [], Granted, true, true, null, []), InvitationAccepted: true);

    private static ClaimsPrincipal Provisioned(Guid actor) => new(new ClaimsIdentity([new("sub", actor.ToString("D")), new("iss", Issuer),
        new(ActorResolver.SessionSourceClaim, ActorResolver.ProvisionedSource), new(ActorResolver.ProvisionedTenantClaim, Tenant.ToString("D")),
        new(ClaimTypes.NameIdentifier, actor.ToString("D"))], "test"));

    private static (ActorResolver Resolver, DefaultHttpContext Http) Resolver(FederationSettings settings, Guid actor, MembershipSnapshot? snapshot)
    {
        var http = new DefaultHttpContext();
        if (snapshot != null) http.Items[MembershipSession.OverlayItem] = new MembershipOverlay(Issuer, actor.ToString("D"), snapshot, false);
        return (new ActorResolver(settings, new HttpContextAccessor { HttpContext = http }), http);
    }

    [Fact]
    public void An_adopted_person_holds_its_overlay_duties_through_its_database_grant()
    {
        var actor = Guid.NewGuid();
        var settings = new FederationSettings { AppointmentOverlays = [Overlay(actor)] };
        Assert.Null(AppointmentOverlays.Problem(settings));
        var (resolver, http) = Resolver(settings, actor, Snapshot(actor));
        var trusted = resolver.Resolve(Provisioned(actor));
        Assert.NotNull(trusted);
        Assert.Equal(Role, trusted!.RoleContext);
        Assert.Single(DepartureAuthorities.Resolve(settings, trusted, Vessel, Now));
        Assert.NotNull(HumanMembership.Appointee(settings, trusted));
        // A person by the database rule (accepted invitation), not because of the overlay.
        Assert.True(HumanMembership.Is(settings, http.Items[MembershipSession.OverlayItem] as MembershipOverlay, trusted));
    }

    [Theory]
    [InlineData(MembershipStatus.Suspended)]
    [InlineData(MembershipStatus.Revoked)]
    public void A_suspended_or_revoked_membership_makes_the_overlay_unusable(MembershipStatus status)
    {
        var actor = Guid.NewGuid();
        var settings = new FederationSettings { AppointmentOverlays = [Overlay(actor)] };
        Assert.Null(Resolver(settings, actor, Snapshot(actor, status)).Resolver.Resolve(Provisioned(actor)));
        Assert.Null(Resolver(settings, actor, null).Resolver.Resolve(Provisioned(actor))); // no database snapshot, no actor
    }

    [Fact]
    public void An_overlay_is_never_an_identity_permission_or_shadowing_source()
    {
        var actor = Guid.NewGuid();
        var settings = new FederationSettings { AppointmentOverlays = [Overlay(actor)] };
        var principal = Provisioned(actor);
        var resolver = new ActorResolver(settings);
        Assert.Null(resolver.ConfiguredIdentityFor(principal));          // not an operator membership
        Assert.NotNull(resolver.ProvisionedIdentityFor(principal));      // the database binding is not shadowed
        Assert.Empty(settings.Memberships);
        var view = Assert.Single(settings.Appointees());
        Assert.Equal((Array.Empty<string>(), false, false, null, null, false), (view.Permissions, view.TenantWideRead, view.TenantWideManage,
            view.RoleReferences, view.ActiveCompanyId, view.SystemAdministrator));
        Assert.Null(view.VesselGrants);
        // Without a database grant the overlay makes nobody a person.
        var bare = new TrustedActor(actor, Tenant, Granted, true, true, []) { RoleContext = Role };
        Assert.False(HumanMembership.Is(settings, null, bare));
    }

    [Fact]
    public void A_duty_must_name_a_role_the_database_grant_holds()
    {
        var actor = Guid.NewGuid();
        var settings = new FederationSettings { AppointmentOverlays = [Overlay(actor, duties: [Master(Guid.NewGuid())])] };
        var trusted = Resolver(settings, actor, Snapshot(actor)).Resolver.Resolve(Provisioned(actor))!;
        Assert.Empty(DepartureAuthorities.Resolve(settings, trusted, Vessel, Now));
    }

    [Fact]
    public void A_non_human_overlay_resolves_no_duty_and_stops_the_start()
    {
        var actor = Guid.NewGuid();
        var settings = new FederationSettings { AppointmentOverlays = [Overlay(actor, kind: "AI")] };
        Assert.Equal("appointment_overlay_not_human", AppointmentOverlays.Problem(settings));
        var trusted = new TrustedActor(actor, Tenant, Granted, true, true, []) { RoleContext = Role };
        Assert.Empty(DepartureAuthorities.Resolve(settings, trusted, Vessel, Now));
        Assert.Null(HumanMembership.Appointee(settings, trusted));
    }

    [Fact]
    public void One_person_has_one_source_of_appointments()
    {
        var actor = Guid.NewGuid();
        var configured = new Membership(Issuer, actor.ToString("D"), actor, Tenant, ["directory.read"]) { ActorKind = "Human" };
        Assert.Equal("appointment_overlay_shadows_membership",
            AppointmentOverlays.Problem(new FederationSettings { Memberships = [configured], AppointmentOverlays = [Overlay(actor)] }));
        Assert.Equal("appointment_overlay_shadows_membership", AppointmentOverlays.Problem(new FederationSettings {
            Memberships = [configured with { ActorId = Guid.NewGuid() }], AppointmentOverlays = [Overlay(actor)] }));
        Assert.Equal("appointment_overlay_duplicate", AppointmentOverlays.Problem(new FederationSettings { AppointmentOverlays = [Overlay(actor), Overlay(actor)] }));
        Assert.Equal("appointment_overlay_incomplete", AppointmentOverlays.Problem(new FederationSettings {
            AppointmentOverlays = [new AppointmentOverlay { Issuer = Issuer, Subject = "x", ActorKind = "Human", TenantId = Tenant }] }));
        Assert.Throws<InvalidOperationException>(() => AppointmentOverlays.Refuse(new FederationSettings { AppointmentOverlays = [Overlay(actor), Overlay(actor)] }));
        // Should both exist anyway (a test double bypassing the start check), the reader sees two entries and fails closed.
        var both = new FederationSettings { Memberships = [configured], AppointmentOverlays = [Overlay(actor)] };
        var trusted = new TrustedActor(actor, Tenant, Granted, true, true, []) { RoleContext = Role };
        Assert.Empty(DepartureAuthorities.Resolve(both, trusted, Vessel, Now));
        Assert.Null(HumanMembership.Appointee(both, trusted));
    }

    [Fact]
    public void Appointees_are_the_memberships_when_no_overlay_exists()
    {
        var settings = new FederationSettings { Memberships = [new Membership(Issuer, "s", Guid.NewGuid(), Tenant, [])] };
        Assert.Same(settings.Memberships, settings.Appointees());
    }
}
