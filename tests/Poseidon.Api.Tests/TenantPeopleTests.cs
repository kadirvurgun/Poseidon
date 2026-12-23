using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-ADOPT follow-up 2 (13.12.2026): a screen-managed person is listed by every people/owner picker and its recorded acts
// stay current, from its database grant resolved like ActorResolver resolves its session; a suspended or revoked person is absent.
// Unit level with a people-source double; the database reader (TenantPeopleSource) runs in the API integration suite (CI).
[Trait("Category", "Unit")]
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class TenantPeopleTests
{
    private static readonly Guid Tenant = Guid.Parse("10000000-0000-0000-0000-000000000001"), Vessel = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private const string Issuer = LocalIdentityPolicy.LocalIssuer;
    private static readonly RoleBundle Master = MembershipRoleBundles.Find("master")!;

    private sealed class Source(params Membership[] people) : ITenantPeopleSource
    {
        public int Calls { get; private set; }
        public Membership[] Load(FederationSettings settings, Guid tenant) { Calls++; return [.. people.Where(p => p.TenantId == tenant)]; }
    }

    private static ProvisionedGrant Grant(string[] bundles, string[] permissions, bool read = true, bool manage = false, VesselGrant[]? vessels = null) =>
        new(1, bundles, [], permissions, read, manage, null, vessels ?? []);

    private static FederationSettings Settings(params Membership[] people)
    {
        var settings = new FederationSettings();
        settings.Attach(new Source(people));
        return settings;
    }

    [Fact]
    public void A_database_entry_is_resolved_like_the_session_of_that_person()
    {
        var actor = Guid.NewGuid();
        var entry = TenantPeople.Entry(Issuer, actor.ToString("D"), actor, Tenant, Grant(["system-admin"], ["directory.read", "not.a.permission"], manage: true),
            ["maintenance.owner.eligible"], null)!;
        // grant snapshot ∪ current system administrator expansion ∪ tenant-role/group permissions, through the trusted allow-list
        Assert.Contains("membership.manage", entry.Permissions);
        Assert.Contains("maintenance.owner.eligible", entry.Permissions);
        Assert.DoesNotContain("not.a.permission", entry.Permissions);
        Assert.Equal(ActorResolver.TrustedPermissions([.. ActorResolver.GrantPermissions(Grant(["system-admin"], ["directory.read"])), "maintenance.owner.eligible"]).Order(),
            entry.Permissions.Order());
        Assert.Equal([MembershipRoleBundles.Find("system-admin")!.RoleId.ToString("D")], entry.RoleReferences!);
        Assert.Equal(("Human", false, true), (entry.ActorKind, entry.SystemAdministrator, entry.TenantWideManage));
        // No bundle, no role context: not a person who can own anything.
        Assert.Null(TenantPeople.Entry(Issuer, actor.ToString("D"), actor, Tenant, Grant([], ["directory.read"]), [], null));
    }

    [Fact]
    public void The_overlay_duties_of_the_person_and_only_its_own_are_carried()
    {
        Guid actor = Guid.NewGuid(), other = Guid.NewGuid();
        CrewAuthority Duty(Guid who) => new(Guid.NewGuid(), Vessel, CrewAuthorityResolver.CredentialVerification, Master.RoleId,
            CrewAuthorityResolver.Duties(CrewAuthorityResolver.CredentialVerification)[0], "FICTIONAL synthetic appointment", Now.AddDays(-1), Now.AddDays(30));
        var own = new AppointmentOverlay { Issuer = Issuer, Subject = actor.ToString("D"), ActorId = actor, TenantId = Tenant, ActorKind = "Human", CrewAuthorities = [Duty(actor)] };
        var settings = new FederationSettings { AppointmentOverlays = [own,
            new AppointmentOverlay { Issuer = Issuer, Subject = other.ToString("D"), ActorId = other, TenantId = Tenant, ActorKind = "Human", CrewAuthorities = [Duty(other)] }] };
        Assert.Same(own, TenantPeople.Overlay(settings, Tenant, actor));
        Assert.Null(TenantPeople.Overlay(settings, Guid.NewGuid(), actor));
        var entry = TenantPeople.Entry(Issuer, actor.ToString("D"), actor, Tenant, Grant(["master"], ["directory.read"]), [], own)!;
        Assert.Equal(own.CrewAuthorities, entry.CrewAuthorities);
        Assert.Empty(TenantPeople.Entry(Issuer, actor.ToString("D"), actor, Tenant, Grant(["master"], ["directory.read"]), [],
            TenantPeople.Overlay(settings, Tenant, other))!.CrewAuthorities);
    }

    [Fact]
    public void Owner_pickers_list_screen_managed_people_with_the_same_filters()
    {
        Guid owner = Guid.NewGuid(), reader = Guid.NewGuid(), elsewhere = Guid.NewGuid();
        var configured = new Membership(Issuer, Guid.NewGuid().ToString("D"), Guid.NewGuid(), Tenant, ["directory.read", "maintenance.owner.eligible"], true)
            { ActorKind = "Human", RoleReferences = [MembershipRoleBundles.Find("chief-engineer")!.RoleId.ToString("D")] };
        var settings = Settings(
            TenantPeople.Entry(Issuer, owner.ToString("D"), owner, Tenant, Grant(["master"], ["directory.read"]), ["maintenance.owner.eligible"], null)!,
            TenantPeople.Entry(Issuer, reader.ToString("D"), reader, Tenant, Grant(["read-only"], ["directory.read"]), [], null)!,
            TenantPeople.Entry(Issuer, elsewhere.ToString("D"), elsewhere, Tenant, Grant(["shore-ops"], ["directory.read", "maintenance.owner.eligible"], read: false,
                vessels: [new(Guid.NewGuid())]), [], null)!);
        settings.Memberships = [configured];
        var owners = TechnicalEndpoints.EligibleOwners(settings, Tenant, Vessel);
        Assert.Equal(new[] { Master.RoleId, MembershipRoleBundles.Find("chief-engineer")!.RoleId }.Order(), owners.Order());
        Assert.Empty(TechnicalEndpoints.EligibleOwners(settings, Guid.NewGuid(), Vessel)); // tenant-scoped
        // Workflow people: a screen-managed person is found and holds its database permissions.
        Assert.NotNull(WorkflowPeople.Find(settings, Tenant, owner));
        Assert.Null(WorkflowPeople.Find(settings, Tenant, Guid.NewGuid()));
    }

    [Fact]
    public void A_recorded_act_of_a_screen_managed_person_stays_current_only_while_that_person_is_listed()
    {
        var actor = Guid.NewGuid();
        var duty = new CrewAuthority(Guid.NewGuid(), Vessel, CrewAuthorityResolver.CredentialVerification, Master.RoleId,
            CrewAuthorityResolver.Duties(CrewAuthorityResolver.CredentialVerification)[0], "FICTIONAL synthetic appointment", Now.AddDays(-1), Now.AddDays(30));
        var overlay = new AppointmentOverlay { Issuer = Issuer, Subject = actor.ToString("D"), ActorId = actor, TenantId = Tenant, ActorKind = "Human", CrewAuthorities = [duty] };
        var active = Settings(TenantPeople.Entry(Issuer, actor.ToString("D"), actor, Tenant, Grant(["master"], ["directory.read"]), [], overlay)!);
        active.AppointmentOverlays = [overlay];
        Assert.True(CrewAuthorityResolver.StillValid(active, Tenant, actor, duty.Id, Master.RoleId, CrewAuthorityResolver.CredentialVerification, Vessel, Now));
        // Suspended or revoked: the database reader does not list the person, so the act is no longer current (the overlay alone is not enough).
        var suspended = Settings();
        suspended.AppointmentOverlays = [overlay];
        Assert.False(CrewAuthorityResolver.StillValid(suspended, Tenant, actor, duty.Id, Master.RoleId, CrewAuthorityResolver.CredentialVerification, Vessel, Now));
        // An operator membership keeps its behaviour.
        var configured = new FederationSettings { Memberships = [new Membership(Issuer, actor.ToString("D"), actor, Tenant, []) { ActorKind = "Human", CrewAuthorities = [duty] }] };
        Assert.True(CrewAuthorityResolver.StillValid(configured, Tenant, actor, duty.Id, Master.RoleId, CrewAuthorityResolver.CredentialVerification, Vessel, Now));
    }

    [Fact]
    public void The_trusted_identity_rule_accepts_the_built_in_issuer_and_one_binding()
    {
        var actor = Guid.NewGuid();
        var entry = new Membership(Issuer, actor.ToString("D"), actor, Tenant, []);
        var settings = new FederationSettings { Issuer = "https://legacy.invalid" };
        Assert.True(TenantPeople.TrustedIdentity(settings, entry));
        Assert.True(TenantPeople.TrustedIdentity(settings, entry with { Issuer = "https://legacy.invalid" }));
        Assert.False(TenantPeople.TrustedIdentity(settings, entry with { Issuer = "https://other.invalid" }));
        Assert.False(TenantPeople.TrustedIdentity(settings, entry with { Subject = " " }));
        settings.Memberships = [entry, entry with { ActorId = Guid.NewGuid() }];
        Assert.False(TenantPeople.TrustedIdentity(settings, entry));
        Assert.True(TenantPeople.Configured(settings, Tenant, actor, "x", "y"));
        Assert.True(TenantPeople.Configured(settings, Guid.NewGuid(), Guid.NewGuid(), Issuer, actor.ToString("D")));
        Assert.False(TenantPeople.Configured(settings, Tenant, Guid.NewGuid(), Issuer, Guid.NewGuid().ToString("D")));
    }

    [Fact]
    public void Without_an_attached_source_only_the_configuration_is_listed()
    {
        var configured = new Membership(Issuer, "s", Guid.NewGuid(), Tenant, []);
        var settings = new FederationSettings { Memberships = [configured, configured with { TenantId = Guid.NewGuid() }] };
        Assert.Equal([configured], settings.People(Tenant));
    }
}
