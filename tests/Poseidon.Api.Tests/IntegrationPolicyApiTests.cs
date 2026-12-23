using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-INTEGRATION: menu, route and configuration rules that need no database. Synthetic actors and .invalid addresses only.
[Trait("Requirement", "SCREENS-INTEGRATION")]
public sealed class IntegrationPolicyApiTests
{
    private static readonly string[] Screens = ["connector-catalog", "integration-events", "integration-hub", "integration-mapping"];
    private static TrustedActor Actor(bool company, params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. permissions], company, false, [new(Guid.NewGuid(), true)]) { RoleContext = Guid.NewGuid().ToString("D") };
    private static string[] Offered(TrustedActor actor) => [.. WorkspaceEndpoints.Destinations(actor).Select(d => d.Key).Intersect(Screens).Order(StringComparer.Ordinal)];

    [Fact]
    public void Definition_screens_need_their_own_read_right_for_the_whole_company()
    {
        Assert.Equal(["connector-catalog", "integration-hub"], Offered(Actor(true, IntegrationPolicy.ConnectorRead)));
        Assert.Equal(["connector-catalog", "integration-hub", "integration-mapping"], Offered(Actor(true, IntegrationPolicy.ConnectorRead, IntegrationPolicy.MappingRead)));
        Assert.Empty(Offered(Actor(false, IntegrationPolicy.ConnectorRead, IntegrationPolicy.MappingRead)));
        Assert.Empty(Offered(Actor(true, IntegrationPolicy.MappingRead, IntegrationPolicy.ConnectorWrite, IntegrationPolicy.ConnectorApprove)));
        // The exchange list and the hub open with the right of an owner of such a record, not with a definition right.
        Assert.Equal(["integration-events", "integration-hub"], Offered(Actor(false, "import.read")));
    }

    [Fact]
    public void Writing_and_approving_are_separate_rights_on_top_of_reading()
    {
        var read = Actor(true, IntegrationPolicy.ConnectorRead); Assert.False(IntegrationDefinitionEndpoints.CanWrite(read, "CONNECTOR")); Assert.False(IntegrationDefinitionEndpoints.CanApprove(read, "CONNECTOR"));
        var write = Actor(true, IntegrationPolicy.ConnectorRead, IntegrationPolicy.ConnectorWrite); Assert.True(IntegrationDefinitionEndpoints.CanWrite(write, "CONNECTOR"));
        Assert.False(IntegrationDefinitionEndpoints.CanApprove(write, "CONNECTOR")); Assert.False(IntegrationDefinitionEndpoints.CanWrite(write, "MAPPING")); Assert.False(IntegrationDefinitionEndpoints.CanWrite(write with { RoleContext = null }, "CONNECTOR"));
    }

    // An operation that can never succeed here does not exist, so nothing can open it by accident.
    [Fact]
    public async Task No_route_activates_tests_calls_or_receives_anything()
    {
        var builder = WebApplication.CreateSlimBuilder(); builder.Services.AddAuthorization();
        builder.Services.AddScoped<PoseidonDbContext>(_ => throw new InvalidOperationException("no database in this test"));
        await using var app = builder.Build(); app.MapIntegrationDefinitions();
        var writes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).Where(e => !e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("GET"))
            .Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName!).Order(StringComparer.Ordinal).ToArray();
        string[] steps = ["Create", "Decide", "DraftSave", "Retire", "Revise", "Submit"];
        Assert.Equal([.. steps.Select(s => "Connector" + s), "IntegrationMappingCreate", "IntegrationMappingDecide", "IntegrationMappingDraftSave", "IntegrationMappingDryRun", "IntegrationMappingRetire", "IntegrationMappingRevise", "IntegrationMappingSubmit"], writes);
    }

    private static IntegrationEndpointPolicies Load(params (string Key, string? Value)[] entries) =>
        IntegrationEndpointPolicies.Load(new ConfigurationBuilder().AddInMemoryCollection(entries.Select(e => new KeyValuePair<string, string?>("Integration:EndpointPolicies:" + e.Key, e.Value))).Build());
    private static (string, string?)[] One(string index, Guid tenant, Guid company, string code, string address) => [(index + ":TenantId", tenant.ToString()), (index + ":CompanyId", company.ToString()), (index + ":Code", code), (index + ":BaseUrl", address)];

    [Fact]
    public void The_allow_list_is_empty_by_default_and_belongs_to_one_company()
    {
        Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(); Assert.Empty(Load().For(tenant, company));
        var listed = Load(One("0", tenant, company, "ERP-FEED", "https://ERP.example.invalid/v1/"));
        Assert.Equal("https://erp.example.invalid/v1", listed.Address(tenant, company, "ERP-FEED")); Assert.Null(listed.Address(tenant, company, null));
        Assert.Null(listed.Address(tenant, Guid.NewGuid(), "ERP-FEED")); Assert.Null(listed.Address(Guid.NewGuid(), company, "ERP-FEED"));
    }

    [Fact]
    public void A_wrong_entry_stops_the_start_without_showing_the_address()
    {
        Guid tenant = Guid.NewGuid(), company = Guid.NewGuid();
        var wrong = Assert.Throws<InvalidOperationException>(() => Load(One("0", tenant, company, "ERP-FEED", "https://user@erp.example.invalid"))); Assert.Equal("integration_endpoint_policy_invalid", wrong.Message);
        Assert.Throws<InvalidOperationException>(() => Load(One("0", tenant, Guid.Empty, "ERP-FEED", "https://erp.example.invalid")));
        Assert.Equal("integration_endpoint_policy_duplicate", Assert.Throws<InvalidOperationException>(() => Load([.. One("0", tenant, company, "ERP-FEED", "https://a.example.invalid"), .. One("1", tenant, company, "ERP-FEED", "https://b.example.invalid")])).Message);
    }

    // Each registered import template can be mapped completely, so no target is a dead end.
    [Theory]
    [InlineData("vessel")]
    [InlineData("crew")]
    [InlineData("certificate")]
    [InlineData("equipment")]
    public void Every_registered_target_can_be_mapped(string schema)
    {
        var target = ImportTemplates.Definition(schema)!; var required = target.Fields.Where(f => f.RequiredInput).ToArray(); Assert.NotEmpty(required);
        var content = new MappingContent(schema, [.. required.Select((f, i) => new MappingSourceField("/f" + i, IntegrationPolicy.TargetType(f.Key), f.Key == "record_key"))],
            [.. required.Select((f, i) => new MappingEntry(f.Key, ["/f" + i], null, null, [], null, "REJECT_ROW", null))], ["/f" + Array.FindIndex(required, f => f.Key == "record_key")]);
        Assert.Null(IntegrationPolicy.CheckMapping(content, target)); Assert.Empty(IntegrationPolicy.MappingMissing(content, target));
    }
}
