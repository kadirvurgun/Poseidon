using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-08 ERP mapping templates on the UXF-05 profile engine: three systems, four entities each, never verified here.
[Trait("Requirement", "NP-08")]
public sealed class ErpMappingTemplateTests
{
    [Fact]
    public void Sap_business_central_and_logo_each_map_suppliers_orders_lines_and_invoices_and_none_is_verified()
    {
        Assert.Equal([ErpMappingTemplates.Sap, ErpMappingTemplates.BusinessCentral, ErpMappingTemplates.Logo], ErpMappingTemplates.Codes);
        foreach (var t in ErpMappingTemplates.All)
        {
            Assert.Equal(ErpMappingTemplates.NotVerified, t.Verification);
            Assert.Equal(ErpMappingTemplates.Entities, t.Entities.Select(e => e.Entity).ToArray());
            foreach (var e in t.Entities)
            {
                Assert.Contains(e.Direction, IntegrationProfilePolicy.Directions);
                Assert.NotEmpty(e.Fields);
                Assert.All(e.Fields, f => { Assert.False(string.IsNullOrWhiteSpace(f.PoseidonField)); Assert.False(string.IsNullOrWhiteSpace(f.ErpField)); });
                Assert.Equal(e.Fields.Length, e.Fields.Select(f => f.PoseidonField).Distinct().Count());
                Assert.Contains(e.Fields, f => f.Required);
            }
        }
    }

    [Fact]
    public void An_erp_system_belongs_only_to_an_erp_profile_and_an_erp_draft_names_it_as_missing()
    {
        IntegrationProfileInput Input(string type, string? erp) => new("KURGUSAL ERP", Guid.NewGuid(), type, IntegrationProfilePolicy.Outbound, null, IntegrationProfilePolicy.NoAuth,
            null, null, [], "DAILY", null, null, erp);
        Assert.Empty(IntegrationProfilePolicy.Validate(Input(IntegrationProfilePolicy.Erp, ErpMappingTemplates.Logo), null, false));
        Assert.Empty(IntegrationProfilePolicy.Validate(Input(IntegrationProfilePolicy.Erp, null), null, false));
        Assert.Equal(["invalid"], IntegrationProfilePolicy.Validate(Input(IntegrationProfilePolicy.Erp, "ORACLE"), null, false)["erpSystem"]);
        Assert.Equal(["not_allowed"], IntegrationProfilePolicy.Validate(Input(IntegrationProfilePolicy.RestApi, ErpMappingTemplates.Sap), null, false)["erpSystem"]);
        Assert.Contains("erpSystem", IntegrationProfilePolicy.Missing(IntegrationProfilePolicy.Erp, IntegrationProfilePolicy.Outbound, null, IntegrationProfilePolicy.NoAuth, null, [], "DAILY"));
        Assert.DoesNotContain("erpSystem", IntegrationProfilePolicy.Missing(IntegrationProfilePolicy.Erp, IntegrationProfilePolicy.Outbound, null, IntegrationProfilePolicy.NoAuth, null, [], "DAILY", ErpMappingTemplates.Sap));
        Assert.DoesNotContain("erpSystem", IntegrationProfilePolicy.Missing(IntegrationProfilePolicy.RestApi, IntegrationProfilePolicy.Outbound, null, IntegrationProfilePolicy.NoAuth, null, [], "DAILY"));
    }
}
