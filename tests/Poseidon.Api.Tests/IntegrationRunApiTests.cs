using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// 63.02 §9-14 and §18: approved connectors in use. Real host, antiforgery, owned PostgreSQL and the fictional partner inside the process; no
// connection is opened. The worker is called by the test and its own timer is far away. AUTHORED; execution DEFERRED to CI.
public sealed partial class DirectoryWorkspaceTests
{
    private const string ActivationRoute = "integration/activations", ExchangeRoute = "integration/runs", ExchangeWhy = "FICTIONAL recorded reason";
    private static readonly string[] ExchangeReader = [IntegrationPolicy.ConnectorRead, IntegrationRuntime.RunRead];
    private sealed class FictionalTransport : IIntegrationTransport
    {
        public List<(Guid Key, string Body)> Sent { get; } = [];
        public IntegrationAnswer Next { get; set; } = IntegrationAnswer.Fail("UNKNOWN", "RESULT_UNKNOWN");
        public Task<IntegrationAnswer> SendAsync(IntegrationRequest request, CancellationToken ct) { Sent.Add((request.RemoteKey, Encoding.UTF8.GetString(request.Body ?? []))); return Task.FromResult(Next); }
    }
    private static WebApplicationFactory<Program> ExchangeHost(WebApplicationFactory<Program> host, FictionalTransport? transport = null) => host.WithWebHostBuilder(b =>
    {
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?> { ["Integration:TestPartner:Enabled"] = "true", ["Integration:Runtime:PollSeconds"] = "3600" }));
        if (transport != null) b.ConfigureTestServices(s => s.AddSingleton<IIntegrationTransport>(transport));
    });
    private static ConnectorContent PartnerConnector(Guid owner, string endpoint, int? interval = null) => FileConnector(owner) with
    {
        Name = "FICTIONAL partner feed", ConnectorType = "PULL_API", Protocol = IntegrationPolicy.HttpsJson, AuthType = "OAUTH2_CLIENT", EndpointPolicyCode = endpoint,
        SecretRef = new(IntegrationFixtures.PartnerSecret, IntegrationFixtures.PartnerSecretVersion), Schedule = interval == null ? new("MANUAL", null) : new("INTERVAL", interval)
    };
    private static ConnectorContent OutConnector(Guid owner) => FileConnector(owner) with { Name = "FICTIONAL vessel export", ConnectorType = "OUTBOUND_COMMAND", Direction = "OUTBOUND", DomainCodes = ["vessel"] };
    private static MappingContent PartnerMapping()
    {
        static MappingEntry Copy(string target, string path) => new(target, [path], null, null, [new("TRIM", null, null, null)], null, "REJECT_ROW", null);
        return new("equipment", [new("/id", "STRING", true), new("/number", "STRING", false), new("/title", "STRING", false), new("/kind", "STRING", false), new("/maker", "STRING", false)],
            [Copy("record_key", "/id"), Copy("code", "/number"), Copy("name", "/title"), Copy("level", "/kind"), Copy("maker", "/maker")], ["/id"]);
    }
    private sealed record ExchangeStage(RunCast Cast, Guid Writer, Guid Approver, Guid Starter, Guid Reviewer);
    private ExchangeStage Exchange(WebApplicationFactory<Program> host, HttpClient c)
    {
        var cast = new RunCast(host, c, Token);
        return new(cast, cast.Add([.. DefinitionWriter, IntegrationRuntime.RunRead, IntegrationRuntime.Activate, IntegrationRuntime.RunReview]),
            cast.Add([.. ExchangeReader, IntegrationPolicy.MappingRead, IntegrationPolicy.ConnectorApprove, IntegrationPolicy.MappingApprove, IntegrationRuntime.Activate, IntegrationRuntime.RunReview]),
            cast.Add([.. ExchangeReader, IntegrationRuntime.RunStart, IntegrationRuntime.RunReview]), cast.Add([.. ExchangeReader, IntegrationRuntime.RunReview]));
    }
    // The writer writes and sends, the approver decides. The caller is the approver afterwards.
    private async Task<(ConnectorDto Connector, MappingDto? Mapping)> ApprovedExchange(HttpClient c, ExchangeStage s, ConnectorContent content, MappingContent? mapping)
    {
        await s.Cast.As(s.Writer); var connector = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, NewConnector(content)));
        Assert.Equal(["approved_version"], connector.Head.ActivationBlockers); connector = await RiskOk<ConnectorDto>(await Submit(c, ConnectorRoute, connector.Head));
        MappingDto? map = null;
        if (mapping != null)
        {
            map = await RiskOk<MappingDto>(await Send(c, MappingRoute, new MappingCreateCommand(Guid.NewGuid(), connector.Head.Id, "FICTIONAL-MAP-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), mapping)));
            map = await RiskOk<MappingDto>(await Submit(c, MappingRoute, map.Head));
        }
        await s.Cast.As(s.Approver); connector = await RiskOk<ConnectorDto>(await Decide(c, ConnectorRoute, connector.Head, "APPROVE"));
        if (map != null) map = await RiskOk<MappingDto>(await Decide(c, MappingRoute, map.Head, "APPROVE"));
        return (connector, map);
    }
    private IntegrationActivateCommand NewActivation(ConnectorDto connector, MappingDto? mapping, string? domain = null) =>
        new(Guid.NewGuid(), connector.Head.Id, connector.Head.Revision, mapping?.Head.Id, mapping?.Head.Revision, SeedVessel.Id, domain, ExchangeWhy);
    private async Task<IntegrationRunDto> ReadExchange(HttpClient c, Guid id) => (await c.GetFromJsonAsync<IntegrationRunDto>($"/api/v1/{ExchangeRoute}/{id}", Ct))!;
    private async Task<IntegrationActivationDto> ReadActivation(HttpClient c, Guid id) => Assert.Single((await c.GetFromJsonAsync<IntegrationActivationPageDto>("/api/v1/" + ActivationRoute, Ct))!.Items, a => a.Id == id);
    private Task<HttpResponseMessage> ReviewExchange(HttpClient c, IntegrationRunDto r, string decision = "ACCEPT") => Send(c, $"{ExchangeRoute}/{r.Run.Id}/review", new IntegrationReviewCommand(r.Version, decision, ExchangeWhy, null));
    private Task<HttpResponseMessage> StartExchange(HttpClient c, Guid activation, bool dryRun = false) => Send(c, $"{ActivationRoute}/{activation}/start", new IntegrationStartCommand(Guid.NewGuid(), dryRun));
    private Task<HttpResponseMessage> SendExchangeFile(HttpClient c, Guid activation, byte[] bytes, bool dryRun = false) =>
        Send(c, $"{ActivationRoute}/{activation}/file", new IntegrationFileCommand(Guid.NewGuid(), dryRun, "JSON", Convert.ToBase64String(bytes)));
    private Task<HttpResponseMessage> ChangeActivation(HttpClient c, IntegrationActivationDto a, string action) => Send(c, $"{ActivationRoute}/{a.Id}/state", new IntegrationActivationStateCommand(a.Version, action, ExchangeWhy));
    private Task<int> WorkExchange(WebApplicationFactory<Program> host) => host.Services.GetRequiredService<IntegrationRunWorker>().RunOnceAsync(Ct);
    private async Task CommitExchange(HttpClient c, Guid batch)
    {
        var import = (await c.GetFromJsonAsync<ImportBatchDto>($"/api/v1/{Imports}/{batch}", Ct))!; var preview = await PreviewImport(c, import); Assert.Equal((3, 3, 0), (preview.TotalRows, preview.ValidRows, preview.RejectedRows));
        using var done = await Send(c, $"{Imports}/{batch}/commit", new ImportCommitCommand(preview.PreviewId, long.Parse(preview.Revision), preview.TemplateFingerprint)); Assert.Equal(HttpStatusCode.OK, done.StatusCode);
    }
    private async Task<Asset[]> PartnerAssets() { await using var db = Db(); return await db.Assets.AsNoTracking().Where(x => x.VesselId == SeedVessel.Id && x.Maker == "FICTIONAL maker").ToArrayAsync(Ct); }

    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task A_file_becomes_equipment_only_after_the_review_and_the_import_of_another_person()
    {
        await using var plain = ImportHost(); await using var host = ExchangeHost(plain); using var c = Client(host); var s = Exchange(host, c); var (connector, mapping) = await ApprovedExchange(c, s, FileConnector(s.Writer), PartnerMapping());
        var options = (await c.GetFromJsonAsync<IntegrationRunOptionsDto>($"/api/v1/integration/run-options/{connector.Head.Id}", Ct))!; Assert.True(options.CanActivate); Assert.Empty(options.Blockers);
        Assert.Equal(mapping!.Head.Id, Assert.Single(options.Mappings).Id); Assert.Contains(options.Vessels, v => v.Id == SeedVessel.Id);
        var use = NewActivation(connector, mapping); var key = Guid.NewGuid().ToString();
        await AssertCode(await Send(c, ActivationRoute, use with { ConnectorRevision = 1 }), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await Send(c, ActivationRoute, use with { MappingId = null, MappingRevision = null }), HttpStatusCode.UnprocessableEntity, "integration_not_ready");
        await AssertCode(await Send(c, ActivationRoute, use with { VesselId = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id }), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        await s.Cast.As(s.Writer); await AssertCode(await Send(c, ActivationRoute, use), HttpStatusCode.Forbidden, "separation_of_duties");
        await s.Cast.As(s.Approver); var active = await RiskOk<IntegrationActivationDto>(await Send(c, ActivationRoute, use, key)); Assert.Equal(("ACTIVE", "UNKNOWN", 1), (active.State, active.HealthState, active.ConnectorVersionNo));
        Assert.Equal(active.Id, (await RiskOk<IntegrationActivationDto>(await Send(c, ActivationRoute, use, key))).Id); await AssertCode(await Send(c, ActivationRoute, use with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "integration_already_active");
        var head = (await c.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{connector.Head.Id}", Ct))!.Head; Assert.Equal(("ACTIVE", "UNKNOWN"), (head.RuntimeState, head.HealthState)); Assert.Empty(head.ActivationBlockers);
        await s.Cast.As(s.Writer); await AssertCode(await Step(c, MappingRoute, mapping.Head, "retire"), HttpStatusCode.Conflict, "definition_in_use");

        await s.Cast.As(s.Starter); var sample = await c.GetByteArrayAsync($"/api/v1/{ActivationRoute}/{active.Id}/sample-file", Ct); await AssertCode(await StartExchange(c, active.Id), HttpStatusCode.Conflict, "invalid_state");
        // A check stores no content and says nothing about the connection.
        var tried = await RiskOk<IntegrationRunDto>(await SendExchangeFile(c, active.Id, sample, true)); Assert.Equal(("CHECKED", 3, 3, "NONE"), (tried.Run.State, tried.Run.TotalRows, tried.Run.MappedRows, tried.Content.State));
        Assert.Equal("UNKNOWN", (await ReadActivation(c, active.Id)).HealthState);
        var broken = await RiskOk<IntegrationRunDto>(await SendExchangeFile(c, active.Id, "no document"u8.ToArray())); Assert.Equal(("DEAD_LETTER", "SOURCE_INVALID"), (broken.Run.State, broken.Run.ErrorCode)); Assert.False(broken.CanReplay);
        var staged = await RiskOk<IntegrationRunDto>(await SendExchangeFile(c, active.Id, sample)); Assert.Equal(("STAGED", "AVAILABLE", 3), (staged.Run.State, staged.Content.State, staged.Content.Rows.Length)); Assert.False(staged.CanAccept);
        await AssertCode(await SendExchangeFile(c, active.Id, sample), HttpStatusCode.Conflict, "integration_run_open"); await AssertCode(await ReviewExchange(c, staged), HttpStatusCode.Forbidden, "separation_of_duties");
        await s.Cast.As(s.Approver); await AssertCode(await ChangeActivation(c, active, "END"), HttpStatusCode.Conflict, "integration_run_open");

        await s.Cast.As(s.Reviewer); var accepted = await RiskOk<IntegrationRunDto>(await ReviewExchange(c, await ReadExchange(c, staged.Run.Id)));
        Assert.Equal(("ACCEPTED", "NONE", (Guid?)s.Reviewer), (accepted.Run.State, accepted.Content.State, accepted.ReviewedBy)); Assert.NotNull(accepted.ImportBatchId); Assert.Empty(await PartnerAssets());
        await CommitExchange(c, accepted.ImportBatchId.Value); await AssertCode(await ReviewExchange(c, accepted), HttpStatusCode.Conflict, "invalid_state");
        var rows = await PartnerAssets(); Assert.Equal(3, rows.Length); Assert.All(rows, r => Assert.Equal("ImportedDeclaredUnverified", r.Provenance));

        // The same content again changes nothing; a changed name updates the same record on its current version.
        await s.Cast.As(s.Starter); Assert.Null((await ReadExchange(c, staged.Run.Id)).ImportBatchId); Assert.Equal("UNCHANGED", (await RiskOk<IntegrationRunDto>(await SendExchangeFile(c, active.Id, sample))).Run.State);
        var other = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sample).Replace("FICTIONAL fire pump", "FICTIONAL second fire pump")); var changed = await RiskOk<IntegrationRunDto>(await SendExchangeFile(c, active.Id, other)); Assert.Equal("STAGED", changed.Run.State);
        await s.Cast.As(s.Reviewer); var second = await RiskOk<IntegrationRunDto>(await ReviewExchange(c, await ReadExchange(c, changed.Run.Id))); await CommitExchange(c, second.ImportBatchId!.Value);
        rows = await PartnerAssets(); Assert.Equal(3, rows.Length); Assert.Contains("FICTIONAL second fire pump", rows.Select(r => r.Name));

        await s.Cast.As(s.Approver); var now = await ReadActivation(c, active.Id); Assert.Equal("HEALTHY", now.HealthState); var paused = await RiskOk<IntegrationActivationDto>(await ChangeActivation(c, now, "PAUSE")); Assert.Equal("PAUSED", paused.State);
        await s.Cast.As(s.Starter); await AssertCode(await SendExchangeFile(c, active.Id, sample), HttpStatusCode.Conflict, "invalid_state");
        await s.Cast.As(s.Writer); await AssertCode(await ChangeActivation(c, paused, "RESUME"), HttpStatusCode.Forbidden, "separation_of_duties");
        await s.Cast.As(s.Approver); var resumed = await RiskOk<IntegrationActivationDto>(await ChangeActivation(c, paused, "RESUME")); var ended = await RiskOk<IntegrationActivationDto>(await ChangeActivation(c, resumed, "END"));
        Assert.Equal("ENDED", ended.State); Assert.NotNull(ended.EndedAt); await AssertCode(await ChangeActivation(c, ended, "RESUME"), HttpStatusCode.Conflict, "invalid_state");
    }

    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task The_schedule_asks_the_partner_once_and_stops_when_the_activating_account_is_gone()
    {
        await using var plain = ImportHost(); await using var host = ExchangeHost(plain); using var c = Client(host); var s = Exchange(host, c);
        var (connector, mapping) = await ApprovedExchange(c, s, PartnerConnector(s.Writer, IntegrationFixtures.PartnerCode, 3600), PartnerMapping());
        var active = await RiskOk<IntegrationActivationDto>(await Send(c, ActivationRoute, NewActivation(connector, mapping))); Assert.Equal(3600, active.IntervalSeconds); Assert.NotNull(active.NextRunAt);
        // One step starts the due run, one asks the partner. The next pass finds nothing.
        Assert.Equal(2, await WorkExchange(host)); Assert.Equal(0, await WorkExchange(host));
        await s.Cast.As(s.Reviewer); var row = Assert.Single((await c.GetFromJsonAsync<IntegrationRunPageDto>($"/api/v1/{ExchangeRoute}?connectorId={connector.Head.Id}", Ct))!.Items);
        Assert.Equal(("SCHEDULE", "STAGED", 1, 3), (row.Trigger, row.State, row.Attempts, row.MappedRows));
        var waiting = Assert.Single(PlatformSection(await Command(c, "integration-hub"), "connector_reviews").Rows); Assert.Equal((row.Id, "STAGED", $"/app/connector-catalog?run={row.Id}"), (waiting.SourceId, waiting.State, waiting.Href));
        var run = await ReadExchange(c, row.Id); Assert.Null(run.StartedBy); Assert.True(run.CanAccept); Assert.Equal(["STAGED", "RUNNING", "QUEUED"], run.History.Select(e => e.State)); Assert.All(run.History, e => Assert.Null(e.ActorId));
        // Nobody started a scheduled run by hand, so the people who wrote it or put it in use stand in for the starter.
        foreach (var behind in new[] { s.Writer, s.Approver })
        {
            await s.Cast.As(behind); Assert.False((await ReadExchange(c, row.Id)).CanAccept); await AssertCode(await ReviewExchange(c, run), HttpStatusCode.Forbidden, "separation_of_duties");
        }
        await s.Cast.As(s.Reviewer); var rejected = await RiskOk<IntegrationRunDto>(await ReviewExchange(c, run, "REJECT")); Assert.Equal(("REJECTED", "NONE"), (rejected.Run.State, rejected.Content.State));
        await using (var db = Db())
        {
            Assert.False(await db.ImportBatches.AnyAsync(b => b.SourceName == "integration-run", Ct));
            Assert.True(await db.AuditEvents.AnyAsync(a => a.ActorId == "system:integration-runtime" && a.EntityType == "IntegrationRun", Ct));
        }

        await s.Cast.As(s.Starter); var asked = await RiskOk<IntegrationRunDto>(await StartExchange(c, active.Id)); Assert.Equal("QUEUED", asked.Run.State); await AssertCode(await StartExchange(c, active.Id), HttpStatusCode.Conflict, "integration_run_open");
        Assert.Equal(1, await WorkExchange(host)); var again = await ReadExchange(c, asked.Run.Id); Assert.Equal("STAGED", again.Run.State);
        Assert.Equal("CANCELLED", (await RiskOk<IntegrationRunDto>(await Send(c, $"{ExchangeRoute}/{again.Run.Id}/cancel", new DefinitionReasonCommand(again.Version, ExchangeWhy)))).Run.State);

        s.Cast.Remove(s.Approver); await s.Cast.As(s.Starter); var orphan = await RiskOk<IntegrationRunDto>(await StartExchange(c, active.Id)); Assert.Equal(1, await WorkExchange(host));
        var stopped = await ReadExchange(c, orphan.Run.Id); Assert.Equal(("DEAD_LETTER", "ACTIVATOR_UNAVAILABLE", 0), (stopped.Run.State, stopped.Run.ErrorCode, stopped.Run.Attempts));
    }

    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task A_source_that_does_not_answer_is_tried_four_times_and_then_waits_for_a_person()
    {
        await using var plain = ImportHost(); await using var host = ExchangeHost(plain); using var c = Client(host); var s = Exchange(host, c);
        var (connector, mapping) = await ApprovedExchange(c, s, PartnerConnector(s.Writer, IntegrationTestPartner.DownCode), PartnerMapping());
        var active = await RiskOk<IntegrationActivationDto>(await Send(c, ActivationRoute, NewActivation(connector, mapping))); Assert.Null(active.NextRunAt);
        await s.Cast.As(s.Starter); var run = await RiskOk<IntegrationRunDto>(await StartExchange(c, active.Id));
        for (var attempt = 1; attempt <= IntegrationRuntime.MaxAttempts; attempt++)
        {
            Assert.Equal(1, await WorkExchange(host)); Assert.Equal(0, await WorkExchange(host)); run = await ReadExchange(c, run.Run.Id);
            Assert.Equal((attempt, "SOURCE_UNAVAILABLE", (int?)503), (run.Run.Attempts, run.Run.ErrorCode, run.HttpStatus)); if (attempt == IntegrationRuntime.MaxAttempts) break;
            Assert.Equal("RETRY_WAIT", run.Run.State); Assert.NotNull(run.NextAttemptAt); Assert.Equal("DEGRADED", (await ReadActivation(c, active.Id)).HealthState);
            await Sql($"UPDATE integration.\"Runs\" SET \"NextAttemptAt\"=now()-interval '1 minute' WHERE \"Id\"='{run.Run.Id}'");
        }
        Assert.Equal("DEAD_LETTER", run.Run.State); Assert.True(run.CanReplay); Assert.Equal("UNAVAILABLE", (await ReadActivation(c, active.Id)).HealthState);
        var failed = Assert.Single(PlatformSection(await Command(c, "integration-hub"), "connector_reviews").Rows); Assert.Equal(run.Run.Id, failed.SourceId); Assert.Equal(["INTEGRATION_SOURCE_UNAVAILABLE"], failed.Reasons);
        var next = await RiskOk<IntegrationRunDto>(await Send(c, $"{ExchangeRoute}/{run.Run.Id}/replay", new IntegrationReplayCommand(Guid.NewGuid(), run.Version, ExchangeWhy)));
        Assert.Equal(("REPLAY", "QUEUED", (Guid?)run.Run.Id), (next.Run.Trigger, next.Run.State, next.ReplayOfId)); var old = await ReadExchange(c, run.Run.Id); Assert.Equal(next.Run.Id, old.ReplayedById); Assert.False(old.CanReplay);
        await RiskOk<IntegrationRunDto>(await Send(c, $"{ExchangeRoute}/{next.Run.Id}/cancel", new DefinitionReasonCommand(next.Version, ExchangeWhy)));
        await AssertCode(await Send(c, $"{ExchangeRoute}/{run.Run.Id}/replay", new IntegrationReplayCommand(Guid.NewGuid(), run.Version, ExchangeWhy)), HttpStatusCode.Conflict, "invalid_state");
    }

    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task An_export_leaves_only_after_a_review_and_an_unknown_result_is_never_sent_again_by_itself()
    {
        var transport = new FictionalTransport(); await using var plain = ImportHost(); await using var host = ExchangeHost(plain, transport); using var c = Client(host); var s = Exchange(host, c); var second = s.Cast.Add([.. ExchangeReader, IntegrationRuntime.RunStart, IntegrationRuntime.RunReview]);
        var (file, _) = await ApprovedExchange(c, s, OutConnector(s.Writer), null); await AssertCode(await Send(c, ActivationRoute, NewActivation(file, null, "equipment")), HttpStatusCode.UnprocessableEntity, "integration_not_ready");
        var byFile = await RiskOk<IntegrationActivationDto>(await Send(c, ActivationRoute, NewActivation(file, null, "vessel")));
        await s.Cast.As(s.Starter); Assert.Equal("CHECKED", (await RiskOk<IntegrationRunDto>(await StartExchange(c, byFile.Id, true))).Run.State);
        var prepared = await RiskOk<IntegrationRunDto>(await StartExchange(c, byFile.Id)); Assert.Equal("PREPARED", prepared.Run.State); Assert.Contains("poseidon.export.v1", prepared.Content.Document); Assert.Contains(SeedVessel.Id.ToString(), prepared.Content.Document);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/{ExchangeRoute}/{prepared.Run.Id}/file", Ct)).StatusCode); await AssertCode(await ReviewExchange(c, prepared), HttpStatusCode.Forbidden, "separation_of_duties");
        await s.Cast.As(s.Reviewer); var released = await RiskOk<IntegrationRunDto>(await ReviewExchange(c, prepared)); Assert.Equal("RELEASED", released.Run.State); Assert.True(released.CanDownload);
        Assert.Equal(prepared.Content.Document, await c.GetStringAsync($"/api/v1/{ExchangeRoute}/{released.Run.Id}/file", Ct)); Assert.Empty(transport.Sent);

        var (push, _) = await ApprovedExchange(c, s, PartnerConnector(s.Writer, IntegrationFixtures.PartnerCode) with { ConnectorType = "OUTBOUND_COMMAND", Direction = "OUTBOUND", DomainCodes = ["vessel"] }, null);
        var byHttps = await RiskOk<IntegrationActivationDto>(await Send(c, ActivationRoute, NewActivation(push, null, "vessel")));
        await s.Cast.As(s.Starter); var first = await RiskOk<IntegrationRunDto>(await StartExchange(c, byHttps.Id)); Assert.Equal(0, await WorkExchange(host));
        await s.Cast.As(s.Reviewer); Assert.Equal("QUEUED", (await RiskOk<IntegrationRunDto>(await ReviewExchange(c, first))).Run.State); Assert.Equal(1, await WorkExchange(host)); Assert.Equal(0, await WorkExchange(host));
        await s.Cast.As(s.Starter); var unknown = await ReadExchange(c, first.Run.Id); Assert.Equal(("UNKNOWN", "RESULT_UNKNOWN"), (unknown.Run.State, unknown.Run.ErrorCode)); Assert.Single(transport.Sent);
        // Another person repeats it. The first starter stays a starter of the same content.
        await s.Cast.As(second); var next = await RiskOk<IntegrationRunDto>(await Send(c, $"{ExchangeRoute}/{unknown.Run.Id}/replay", new IntegrationReplayCommand(Guid.NewGuid(), unknown.Version, ExchangeWhy))); Assert.Equal("PREPARED", next.Run.State);
        Assert.Equal("CLOSED", (await ReadExchange(c, unknown.Run.Id)).Run.State);
        foreach (var starter in new[] { second, s.Starter }) { await s.Cast.As(starter); Assert.False((await ReadExchange(c, next.Run.Id)).CanAccept); await AssertCode(await ReviewExchange(c, next), HttpStatusCode.Forbidden, "separation_of_duties"); }
        await s.Cast.As(s.Reviewer); await RiskOk<IntegrationRunDto>(await ReviewExchange(c, next)); transport.Next = new("OK", null, 202, []); Assert.Equal(1, await WorkExchange(host));
        Assert.Equal("DELIVERED", (await ReadExchange(c, next.Run.Id)).Run.State); Assert.Equal(2, transport.Sent.Count); Assert.Equal(transport.Sent[0], transport.Sent[1]);
        // Raw SQL on purpose: the history of a run is kept by the database as well.
        await using var db = Db(); var id = next.Run.Id; await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""DELETE FROM integration."RunEvents" WHERE "RunId"={id}""", Ct));
    }

    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task Runs_need_their_own_rights_and_staged_rows_need_the_right_of_the_module()
    {
        await using var plain = ImportHost(); await using var host = ExchangeHost(plain); using var c = Client(host); var s = Exchange(host, c); var outsider = s.Cast.Add(IntegrationPolicy.ConnectorRead);
        var (connector, mapping) = await ApprovedExchange(c, s, FileConnector(s.Writer), PartnerMapping()); var use = NewActivation(connector, mapping);
        await s.Cast.As(s.Starter); await AssertCode(await Send(c, ActivationRoute, use), HttpStatusCode.Forbidden, "permission_denied");
        await s.Cast.As(s.Approver); var active = await RiskOk<IntegrationActivationDto>(await Send(c, ActivationRoute, use)); var bytes = IntegrationTestPartner.Sample(SeedVessel.Id);
        await AssertCode(await SendExchangeFile(c, active.Id, bytes), HttpStatusCode.Forbidden, "permission_denied");
        await s.Cast.As(s.Starter); var staged = await RiskOk<IntegrationRunDto>(await SendExchangeFile(c, active.Id, bytes));
        await s.Cast.As(outsider); Assert.DoesNotContain("connector_reviews", (await Command(c, "integration-hub")).Sections.Select(x => x.Key));
        foreach (var path in new[] { ActivationRoute, ExchangeRoute, $"{ExchangeRoute}/{staged.Run.Id}", $"{ExchangeRoute}/{staged.Run.Id}/file", $"integration/run-options/{connector.Head.Id}" })
            await AssertCode(await c.GetAsync("/api/v1/" + path, Ct), HttpStatusCode.Forbidden, "permission_denied");

        await s.Cast.As(s.Reviewer); await AssertCode(await c.GetAsync($"/api/v1/{ExchangeRoute}?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.BadRequest, "invalid_query");
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions.Where(p => !p.StartsWith("equipment.", StringComparison.Ordinal))] }; await Token(c);
        var hidden = await ReadExchange(c, staged.Run.Id); Assert.Equal(("ACCESS_REQUIRED", false), (hidden.Content.State, hidden.CanAccept)); Assert.Empty(hidden.Content.Rows);
        await AssertCode(await ReviewExchange(c, hidden), HttpStatusCode.Forbidden, "permission_denied");
        // A program with the same rights decides nothing.
        settings.Memberships[0] = m with { ActorKind = "AI" }; await Token(c); await AssertCode(await ReviewExchange(c, staged), HttpStatusCode.Forbidden, "permission_denied");
        settings.Memberships[0] = m; await Token(c); await AssertCode(await ReviewExchange(c, staged with { Version = staged.Version + 1 }), HttpStatusCode.Conflict, "version_conflict");
        await RiskOk<IntegrationRunDto>(await ReviewExchange(c, staged, "REJECT"));
    }

    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task Integration_samples_are_opt_in_idempotent_drafts_without_a_person()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) { await IntegrationFixtures.AddMissingSamplesAsync(db, seed.Companies, Ct); await IntegrationFixtures.AddMissingSamplesAsync(db, seed.Companies, Ct); await tx.CommitAsync(Ct); }
        await using var check = Db(); var rows = await check.IntegrationDefinitions.AsNoTracking().ToArrayAsync(Ct); Assert.Equal(5 * seed.Companies.Count(x => x.TenantId == seed.Tenants[0].Id), rows.Length);
        Assert.All(rows, r => { Assert.Equal(("DRAFT", "SyntheticUnverified", 1L, "[]"), (r.State, r.Provenance, r.Revision, r.AuthorsJson)); Assert.StartsWith("FICTIONAL", r.Code); }); Assert.False(await check.IntegrationActivations.AnyAsync(Ct));
        await using var plain = ImportHost(); await using var host = ExchangeHost(plain); using var c = Client(host); var s = Exchange(host, c); await s.Cast.As(s.Writer);
        foreach (var sample in new[] { "file", "pull", "export" })
        {
            // Only the owner is missing. The tester chooses a person, saves and sends it for review.
            var id = IntegrationFixtures.SampleId(SeedVessel.CompanyId, sample); var draft = (await c.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{id}", Ct))!; Assert.Equal(["owner"], draft.Head.Missing);
            var saved = await RiskOk<ConnectorDto>(await Send(c, $"{ConnectorRoute}/{id}/draft", new ConnectorDraftCommand(draft.Head.Version, draft.Content with { OwnerId = s.Writer }), update: true));
            Assert.Empty(saved.Head.Missing); await RiskOk<ConnectorDto>(await Submit(c, ConnectorRoute, saved.Head)); if (sample == "export") continue;
            var map = (await c.GetFromJsonAsync<MappingDto>($"/api/v1/{MappingRoute}/{IntegrationFixtures.SampleId(SeedVessel.CompanyId, sample + "-map")}", Ct))!; Assert.Equal(["target_changed"], map.Head.Missing); Assert.False(map.Head.CanSubmit);
            var kept = await RiskOk<MappingDto>(await Send(c, $"{MappingRoute}/{map.Head.Id}/draft", new MappingDraftCommand(map.Head.Version, map.Content), update: true)); Assert.Empty(kept.Head.Missing);
            await RiskOk<MappingDto>(await Submit(c, MappingRoute, kept.Head));
        }
    }
}
