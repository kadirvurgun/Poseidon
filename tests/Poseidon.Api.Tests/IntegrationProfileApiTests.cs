using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UXF-05 integration profiles and UXF-02 AI settings through the real host, antiforgery and owned PostgreSQL: the critical writes
// CreateIntegrationProfile, UpdateIntegrationProfile, ChangeIntegrationProfileStatus, DeleteIntegrationProfile and AiSettingsSave each leave an
// attributed audit row. Synthetic people, ".invalid" addresses, no secret value. Execution in CI (PostgreSQL).
public sealed partial class DirectoryWorkspaceTests
{
    private const string ProfileRoute = "integration/profiles";
    private static IntegrationProfileCommand NewProfile(Guid company, string name, uint? version = null) => new(name, company, IntegrationProfilePolicy.Webhook,
        IntegrationProfilePolicy.Outbound, "https://erp.example.invalid/v1/hook", IntegrationProfilePolicy.NoAuth, null, null, [IntegrationProfilePolicy.RunFinished],
        IntegrationProfilePolicy.OnEvent, null, "FICTIONAL notes", version);

    private async Task<HttpResponseMessage> Remove(HttpClient c, string path, object body)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/" + path) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await c.SendAsync(message, Ct);
    }

    [Fact]
    [Trait("Requirement", "UXF-05")]
    public async Task An_integration_profile_is_created_changed_switched_off_and_deleted_by_the_connector_writer()
    {
        await using var host = Host(); using var c = Client(host); var writer = Guid.NewGuid();
        await DefinitionActor(host, c, Guid.NewGuid(), [IntegrationPolicy.ConnectorRead]);
        await AssertCode(await Send(c, ProfileRoute, NewProfile(SeedVessel.CompanyId, "FICTIONAL webhook")), HttpStatusCode.Forbidden, "permission_denied");

        await DefinitionActor(host, c, writer, DefinitionWriter);
        var draft = await RiskOk<IntegrationProfileDto>(await Send(c, ProfileRoute, NewProfile(SeedVessel.CompanyId, "FICTIONAL webhook")));
        Assert.Equal((IntegrationProfilePolicy.Draft, "https://erp.example.invalid/v1/hook"), (draft.Status, draft.EndpointUrl));

        var changed = await RiskOk<IntegrationProfileDto>(await Send(c, $"{ProfileRoute}/{draft.Id}", NewProfile(SeedVessel.CompanyId, "FICTIONAL webhook 2", draft.Version), update: true));
        Assert.Equal("FICTIONAL webhook 2", changed.Name);
        await AssertCode(await Send(c, $"{ProfileRoute}/{draft.Id}", NewProfile(SeedVessel.CompanyId, "FICTIONAL webhook 3", draft.Version), update: true), HttpStatusCode.Conflict, "version_conflict");

        var off = await RiskOk<IntegrationProfileDto>(await Send(c, $"{ProfileRoute}/{draft.Id}/status", new IntegrationProfileStatusCommand(IntegrationProfilePolicy.Disabled, changed.Version)));
        Assert.Equal(IntegrationProfilePolicy.Disabled, off.Status);

        Assert.Equal(HttpStatusCode.NoContent, (await Remove(c, $"{ProfileRoute}/{draft.Id}", new IntegrationProfileVersionCommand(off.Version))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/{ProfileRoute}/{draft.Id}", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "UXF-02")]
    public async Task The_company_ai_switches_are_saved_only_with_the_configuration_approval_right()
    {
        await using var host = Host(); using var c = Client(host);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = Guid.NewGuid(), ActorKind = "Human", Permissions = [.. m.Permissions.Where(p => p != CompanyRulePolicy.ApprovePermission)] }; await Token(c);
        await AssertCode(await Send(c, "ai-settings", new AiSettingCommand(false, null), update: true), HttpStatusCode.Forbidden, "permission_denied");

        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions, CompanyRulePolicy.ApprovePermission] }; await Token(c);
        var saved = await RiskOk<AiSettingsDto>(await Send(c, "ai-settings", new AiSettingCommand(false, null, false), update: true));
        Assert.Equal((false, (bool?)false, false, (bool?)false), (saved.TranslationEnabled, saved.TenantChoice, saved.ChatEnabled, saved.ChatChoice));
        var again = await RiskOk<AiSettingsDto>(await Send(c, "ai-settings", new AiSettingCommand(true, saved.Version), update: true));
        Assert.Equal(((bool?)true, (bool?)false), (again.TenantChoice, again.ChatChoice));
        await AssertCode(await Send(c, "ai-settings", new AiSettingCommand(false, saved.Version), update: true), HttpStatusCode.Conflict, "version_conflict");
    }
}
