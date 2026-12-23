using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-WAVE-2 QA notes: rules that need no database. Synthetic actors and FICTIONAL vessels only.
public sealed class CommandScreenPolicyTests
{
    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-B")]
    public void A_vessel_limited_user_never_opens_a_company_wide_screen_even_with_its_permissions()
    {
        var wide = new TrustedActor(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", "audit.read", "membership.read", "config.read", "system.health.read", "pilot.program.read", "uat.read",
            "pilot.gate.read", "regulatory.draft.read"], true, false, []) { RoleContext = Guid.NewGuid().ToString("D") };
        var limited = wide with { TenantWideRead = false, VesselGrants = [new(Guid.NewGuid(), true)] };
        string[] company = ["admin-dashboard", "pilot-mode", "production-readiness", .. RegulatoryScreens.Screens.Select(s => s.Id)];
        string[] Offered(TrustedActor actor) => WorkspaceEndpoints.Destinations(actor).Select(d => d.Key).ToArray();

        // The same permissions open every one of these screens for a company-wide reader, so the vessel limit is what refuses.
        Assert.Empty(company.Except(Offered(wide)));
        Assert.Empty(company.Intersect(Offered(limited)));
        Assert.False(limited.CanReadRegulatory);
        foreach (var id in company.Where(id => CommandDashboards.Find(id) != null))
        {
            Assert.True(CommandDashboardEndpoints.CanOpen(wide, CommandDashboards.Find(id)), id);
            Assert.False(CommandDashboardEndpoints.CanOpen(limited, CommandDashboards.Find(id)), id);
        }
        Assert.Contains("my-vessel", Offered(limited));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-A")]
    public void Work_counts_of_a_type_workspace_are_partial_while_a_vessel_has_no_matched_type()
    {
        static VesselTypeRow Row(string? type) => new(new(Guid.NewGuid(), "FIC", "FICTIONAL ship", VesselKind.Ship), type == null ? "NOT_RECORDED" : CommandDashboards.Declared, type, null,
            VesselTypeWorkspaces.Match(false, type));
        static CommandSectionDto Section(string key, int? total) => new(key, "G", CommandDashboards.Task, CommandDashboards.Available, null, 1, 1, total, false, []);
        List<CommandSectionDto> sections = [Section("certificates", 2), Section("cargo_profile", null), Section("vessel_types", 1)];
        bool[] Partial(params string?[] types) => VesselTypeReader.LowerBounds(sections, types.Select(Row).ToArray()).Select(s => s.Partial).ToArray();

        // Another recognised type certainly does not belong here; a missing or unrecognised one may.
        Assert.Equal([false, false, false], Partial("Oil tanker", "Bulk carrier"));
        Assert.Equal([true, false, false], Partial("Oil tanker", null));
        Assert.Equal([true, false, false], Partial("Oil tanker", "FICTIONAL research ship"));
    }
}
