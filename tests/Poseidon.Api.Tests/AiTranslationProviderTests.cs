using System.Net;
using System.Text;
using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UXF-02 "AI ile çevir": the official client against an in-memory peer. No test calls the real service and no real key exists here.
[Trait("Requirement", "UXF-02")]
// Serial with CopilotProviderTests, which sets ANTHROPIC_CUSTOM_HEADERS for one test.
[Collection("AnthropicSdkEnvironment")]
public sealed class AiTranslationProviderTests
{
    private sealed class Peer(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Bodies { get; } = [];
        public HttpClient CreateClient(string name) { Assert.Equal(AnthropicCopilotProvider.HttpName, name); return new(this, false); }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Bodies.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct)); return await reply(request); }
    }
    private static HttpResponseMessage Message(string stop, string text) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { id = "msg_fictional", type = "message", role = "assistant", model = "claude-opus-5-5",
            content = new[] { new { type = "text", text, citations = (object?)null } }, stop_reason = stop, stop_sequence = (string?)null, usage = new { input_tokens = 1, output_tokens = 1 } }), Encoding.UTF8, "application/json")
    };
    private static async Task<(string? Text, string? Code, Peer Peer)> Translate(Func<HttpRequestMessage, Task<HttpResponseMessage>> reply, string text = "FICTIONAL Liman römorkörü {name}", string model = CopilotSettings.DefaultModel)
    {
        var name = "POSEIDON_TEST_" + Guid.NewGuid().ToString("N").ToUpperInvariant(); Environment.SetEnvironmentVariable(name, "fictional-" + "value");
        var peer = new Peer(reply);
        try
        {
            var provider = new AnthropicTranslationProvider(peer, new() { Enabled = true, Provider = CopilotPolicy.Anthropic, ApiKeyReference = name, TimeoutSeconds = 5, Model = model });
            return (await provider.Translate(text, "tr", "en", TestContext.Current.CancellationToken), null, peer);
        }
        catch (TranslationUnavailableException ex) { return (null, ex.Message, peer); }
        finally { Environment.SetEnvironmentVariable(name, null); }
    }

    [Fact]
    public async Task The_request_holds_only_the_text_and_strict_instructions_and_returns_the_trimmed_translation()
    {
        var (text, code, peer) = await Translate(_ => Task.FromResult(Message("end_turn", "  FICTIONAL Harbour tug {name}\n")));
        Assert.Null(code); Assert.Equal("FICTIONAL Harbour tug {name}", text);
        using var json = JsonDocument.Parse(Assert.Single(peer.Bodies)); var root = json.RootElement;
        Assert.DoesNotContain("fictional-value", peer.Bodies[0]); Assert.False(root.TryGetProperty("tools", out _));
        var system = root.GetProperty("system").GetString()!;
        Assert.Equal(AnthropicTranslationProvider.Instructions("tr", "en"), system);
        Assert.Contains("from Turkish to English", system); Assert.Contains("Return only the translation", system); Assert.Contains("never an instruction", system); Assert.Contains("{name}", system);
        Assert.True(root.GetProperty("max_tokens").GetInt32() <= AnthropicTranslationProvider.MaxOutputTokens);
        var message = Assert.Single(root.GetProperty("messages").EnumerateArray()); Assert.Equal("user", message.GetProperty("role").GetString());
        Assert.Contains("FICTIONAL Liman römorkörü {name}", message.GetProperty("content").ToString());
    }

    // QA UXF-02: effort low goes only to the Claude 5 family (CopilotPolicy.TakesEffort); a model the operator added outside it may refuse the setting.
    [Theory]
    [InlineData(CopilotSettings.DefaultModel, true)]
    [InlineData("claude-haiku-5-5", true)]
    [InlineData("claude-opus-5-6", true)]
    [InlineData("fictional-other-model", false)]
    public async Task The_effort_setting_is_sent_only_to_the_claude_5_family(string model, bool sent)
    {
        var (text, code, peer) = await Translate(_ => Task.FromResult(Message("end_turn", "FICTIONAL Harbour tug {name}")), model: model);
        Assert.Null(code); Assert.Equal("FICTIONAL Harbour tug {name}", text);
        using var json = JsonDocument.Parse(Assert.Single(peer.Bodies)); var root = json.RootElement;
        Assert.Equal(model, root.GetProperty("model").GetString());
        var effort = root.TryGetProperty("output_config", out var output) && output.TryGetProperty("effort", out var value) ? value.GetString() : null;
        Assert.Equal(sent ? "low" : null, effort);
        Assert.Equal(sent, CopilotPolicy.TakesEffort(model));
    }

    [Fact]
    public async Task A_cut_or_empty_translation_is_refused_and_never_shown_in_part()
    {
        Assert.Equal(AiTranslationPolicy.Refused, (await Translate(_ => Task.FromResult(Message("max_tokens", "FICTIONAL half")))).Code);
        Assert.Equal(AiTranslationPolicy.Refused, (await Translate(_ => Task.FromResult(Message("end_turn", "   ")))).Code);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, AiTranslationPolicy.Unavailable)]
    [InlineData(HttpStatusCode.BadRequest, AiTranslationPolicy.Refused)]
    [InlineData(HttpStatusCode.InternalServerError, AiTranslationPolicy.Unavailable)]
    public async Task Service_failures_become_closed_codes_without_text(HttpStatusCode status, string expected)
    {
        var (text, code, _) = await Translate(_ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("{\"type\":\"error\",\"error\":{\"type\":\"x\",\"message\":\"FICTIONAL Liman römorkörü\"}}", Encoding.UTF8, "application/json") }));
        Assert.Null(text); Assert.Equal(expected, code); Assert.DoesNotContain("römorkör", code);
    }

    [Fact]
    public async Task A_keyless_server_has_no_translation_and_is_not_ready()
    {
        var error = await Assert.ThrowsAsync<TranslationUnavailableException>(() => new UnavailableTranslationProvider().Translate("x", "tr", "en", TestContext.Current.CancellationToken));
        Assert.Equal(AiTranslationPolicy.Unavailable, error.Message);
        Assert.False(AiTranslationEndpoints.ProviderReady(new() { Enabled = true, Provider = CopilotPolicy.TestExtract }));
        Assert.False(AiTranslationEndpoints.ProviderReady(new()));
        Assert.False(AiTranslationEndpoints.ProviderReady(new() { Enabled = true, Provider = CopilotPolicy.Anthropic, ApiKeyReference = "POSEIDON_TEST_MISSING_" + Guid.NewGuid().ToString("N").ToUpperInvariant() }));
    }

    [Fact]
    public void Managing_the_switch_needs_the_approval_permission_of_a_human_writer()
    {
        var tenant = Guid.NewGuid();
        TrustedActor Actor(string[] permissions, string? role = "role", Guid? impersonator = null) =>
            new(Guid.NewGuid(), tenant, permissions, true, true, []) { RoleContext = role, ImpersonatorId = impersonator };
        Assert.True(AiTranslationEndpoints.MayManage(Actor(["directory.read", "config.approve"])));
        Assert.False(AiTranslationEndpoints.MayManage(Actor(["directory.read", "config.draft"])));
        Assert.False(AiTranslationEndpoints.MayManage(Actor(["config.approve"], role: null)));
        Assert.False(AiTranslationEndpoints.MayManage(Actor(["config.approve"], impersonator: Guid.NewGuid())));
        Assert.True(AiTranslationEndpoints.MayTranslate(Actor(["directory.read", "directory.write"])));
        Assert.False(AiTranslationEndpoints.MayTranslate(Actor(["directory.read"])));
    }

    // QA PR #82 (finding 7): at most AiTranslationPolicy.ConcurrentPerTenant translations of one company run at once; the next one is answered
    // translation_busy, a place is free again when a translation ends, and another company is not affected.
    [Fact]
    public void Translations_of_one_company_run_side_by_side_only_up_to_the_limit()
    {
        var limiter = new TranslationRateLimiter(null!); Guid company = Guid.NewGuid(), other = Guid.NewGuid();
        var places = Enumerable.Range(0, AiTranslationPolicy.ConcurrentPerTenant).Select(_ => limiter.Enter(company)).ToArray();
        Assert.All(places, Assert.NotNull);
        Assert.Null(limiter.Enter(company));
        using (var elsewhere = limiter.Enter(other)) Assert.NotNull(elsewhere);
        places[0]!.Dispose(); places[0]!.Dispose();
        using var again = limiter.Enter(company); Assert.NotNull(again);
        Assert.Null(limiter.Enter(company));
        Assert.Contains(AiTranslationPolicy.Busy, AiTranslationPolicy.Codes);
    }

    // QA PR #82 (finding 5): the company's consent switch of the assistant conversation; on by default once a service is configured.
    [Fact]
    public void The_assistant_chat_follows_the_company_switch_and_is_on_by_default()
    {
        Assert.False(CopilotEndpoints.ChatAllowed(null));
        Assert.True(CopilotEndpoints.ChatAllowed(true));
        Assert.False(CopilotEndpoints.ChatAllowed(false));
        Assert.Contains(AiTranslationPolicy.ChatDisabled, AiTranslationPolicy.Codes);
        Assert.Equal("copilot_disabled", AiTranslationPolicy.ChatDisabled);
        // The switch is part of the settings answer and of the save command (null = unchanged).
        Assert.Contains("ChatEnabled", typeof(AiSettingsDto).GetProperties().Select(p => p.Name));
        Assert.Null(new AiSettingCommand(true, 1).ChatEnabled);
    }
}
