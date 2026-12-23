using System.Text.RegularExpressions;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// PO-UAT2 (07.12.2026) blockers 2 and 4: the FICTIONAL master data is valid for the product's own policies and seeds no decision.
public sealed class UatMasterDataFixtureTests
{
    private static Vessel[] AllVessels() => SeedValidationTests.Demo().Vessels
        .Concat(SeedData.Load(Path.Combine(AppContext.BaseDirectory, "synthetic-fleet.json")).Vessels).ToArray();

    [Fact]
    public void Company_completion_fills_only_unknown_values_with_values_the_legal_entity_policy_accepts()
    {
        var company = new Company { TenantId = Guid.NewGuid(), Id = Guid.NewGuid(), Code = "DEMO-OP", Name = "Synthetic Operator A" };
        var fields = UatMasterDataFixtures.MissingCompanyFields(company);
        Assert.Equal(["LegalName", "CountryCode", "HrTimeZone", "BaseLocale", "EffectiveFrom"], fields.Select(f => f.Field).ToArray());
        Assert.StartsWith("KURGUSAL ", UatMasterDataFixtures.LegalName(company), StringComparison.Ordinal);
        Assert.Empty(HrLegalEntityPolicy.Validate(UatMasterDataFixtures.LegalName(company), UatMasterDataFixtures.CountryCode, UatMasterDataFixtures.HrTimeZone,
            UatMasterDataFixtures.BaseLocale, UatMasterDataFixtures.CompanyEffectiveFrom, null));
        Assert.Empty(HrLegalEntityPolicy.MissingForActivation(UatMasterDataFixtures.LegalName(company), UatMasterDataFixtures.CountryCode,
            UatMasterDataFixtures.HrTimeZone, UatMasterDataFixtures.BaseLocale, UatMasterDataFixtures.CompanyEffectiveFrom));
        // The company period covers every seeded employment and the employer role of the HR fixture.
        Assert.True(UatMasterDataFixtures.CompanyEffectiveFrom <= UatMasterDataFixtures.EmploymentStart);
        Assert.True(UatMasterDataFixtures.CompanyEffectiveFrom <= new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));   // HrFixtures employer role start
        Assert.Equal(TimeSpan.Zero, UatMasterDataFixtures.CompanyEffectiveFrom.Offset);

        // An operator's recorded value is never replaced.
        company.LegalName = "Operator name"; company.CountryCode = "GR";
        Assert.Equal(["HrTimeZone", "BaseLocale", "EffectiveFrom"], UatMasterDataFixtures.MissingCompanyFields(company).Select(f => f.Field).ToArray());
        Assert.True(HrLegalEntityPolicy.CanTransition("Draft", "Active"));
        Assert.False(HrLegalEntityPolicy.CanTransition("Inactive", "Draft"));
    }

    [Fact]
    public void Equipment_hierarchy_is_acyclic_closed_level_coded_and_leaves_criticality_unassessed()
    {
        foreach (var assets in new[] { UatMasterDataFixtures.ShipAssets, UatMasterDataFixtures.TugAssets })
        {
            var slots = assets.Select(a => a.Slot).ToArray();
            Assert.Equal(slots.Length, slots.Distinct().Count());
            Assert.Equal(assets.Length, assets.Select(a => a.Code).Distinct().Count());
            for (var i = 0; i < assets.Length; i++)
            {
                var a = assets[i];
                Assert.Contains(a.Level, new[] { "System", "Equipment", "Component" });
                Assert.Contains("KURGUSAL", a.Name, StringComparison.Ordinal);
                // A parent is declared before its children, so the hierarchy cannot form a cycle.
                if (a.Parent != null) Assert.Contains(a.Parent, slots[..i]);
                if (a.Level == "Component") Assert.NotNull(a.Parent);
            }
        }
        Assert.Contains(UatMasterDataFixtures.ShipAssets, a => a.Type == "Main engine");
        Assert.Contains(UatMasterDataFixtures.ShipAssets, a => a.Type == "Diesel generator");
        Assert.Contains(UatMasterDataFixtures.ShipAssets, a => a.Type == "Steering gear");
        Assert.Contains(UatMasterDataFixtures.ShipAssets, a => a.Type == "Lifeboat");
        Assert.Contains(UatMasterDataFixtures.TugAssets, a => a.Type == "Towing winch");
        Assert.Contains(UatMasterDataFixtures.TugAssets, a => a.Type == "Tow hook");
        // The tow equipment register of the tug (towline included) comes from TowEquipmentFixtures.
        Assert.Contains(TowEquipmentPolicy.Towline, TowEquipmentPolicy.Kinds);
    }

    [Fact]
    public void Crew_has_a_master_per_vessel_unique_employee_numbers_and_deterministic_distinct_ids()
    {
        Assert.Contains(UatMasterDataFixtures.ShipCrew, c => c.Code == "MASTER" && c.Rank == "Master");
        Assert.Contains(UatMasterDataFixtures.ShipCrew, c => c.Department == "Engine");
        Assert.Contains(UatMasterDataFixtures.TugCrew, c => c.Code == "TUG_MASTER" && c.Rank == "Master");
        var vessels = AllVessels();
        var numbers = vessels.SelectMany(v => (v.Kind == VesselKind.Tug ? UatMasterDataFixtures.TugCrew : UatMasterDataFixtures.ShipCrew)
            .Select(c => (v.TenantId, v.CompanyId, No: UatMasterDataFixtures.EmployeeNo(v, c)))).ToArray();
        Assert.Equal(numbers.Length, numbers.Distinct().Count());
        Assert.All(numbers, n => Assert.True(n.No.Length <= 64));
        var ids = vessels.SelectMany(v => new[] { "person/master", "position/master", "crew-assignment/master", "employment/master", "voyage", "asset/propulsion" }
            .Select(s => UatMasterDataFixtures.Id(v.Id, s))).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Equal(UatMasterDataFixtures.Id(vessels[0].Id, "voyage"), UatMasterDataFixtures.Id(vessels[0].Id, "voyage"));
        Assert.True(UatMasterDataFixtures.CrewFrom >= DateOnly.FromDateTime(UatMasterDataFixtures.EmploymentStart.UtcDateTime));
    }

    [Fact]
    public void Port_list_is_a_valid_unapproved_draft_of_turkish_un_locodes()
    {
        var draft = UatMasterDataFixtures.PortListDraft();
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Ports, draft));
        Assert.True(CompanyRulePolicy.IsList(CompanyRulePolicy.Ports));
        Assert.All(draft.Items, i => Assert.Matches(new Regex("^TR[A-Z]{3}$"), i.Key));
        Assert.All(draft.Items, i => Assert.Contains("(" + i.Key + ")", i.Text, StringComparison.Ordinal));
        Assert.Contains("FICTIONAL", draft.Basis, StringComparison.Ordinal);
        Assert.NotEqual(CompanyRuleFixtures.Example(CompanyRulePolicy.Ports), draft);
    }
}
