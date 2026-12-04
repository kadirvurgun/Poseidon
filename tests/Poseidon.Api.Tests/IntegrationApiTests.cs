using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// 13.05 connector-catalog, integration-mapping, integration-events and integration-hub; 63.02 §3-7. Real host, antiforgery and owned PostgreSQL;
// synthetic people, .invalid addresses and FICTIONAL content only. AUTHORED; execution DEFERRED to the bundle gate.
public sealed partial class DirectoryWorkspaceTests
{
    private const string ConnectorRoute = "integration/connectors", MappingRoute = "integration/mappings", DefinitionWhy = "FICTIONAL recorded reason";
    private static readonly string[] DefinitionWriter = [IntegrationPolicy.ConnectorRead, IntegrationPolicy.ConnectorWrite, IntegrationPolicy.MappingRead, IntegrationPolicy.MappingWrite];
    private static readonly string[] DefinitionEverything = [.. DefinitionWriter, IntegrationPolicy.ConnectorApprove, IntegrationPolicy.MappingApprove];
    // The caller becomes this person with exactly these integration rights; the directory rights of the fixture stay.
    private async Task DefinitionActor(WebApplicationFactory<Program> host, HttpClient c, Guid actor, string[] permissions, string kind = "Human")
    {
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = kind, Permissions = [.. m.Permissions.Where(p => !p.StartsWith("integration.", StringComparison.Ordinal)), .. permissions] };
        await Token(c);
    }
    private WebApplicationFactory<Program> ListedHost(WebApplicationFactory<Program> host, string address = "https://erp.example.invalid/v1") => host.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        s.AddSingleton(new IntegrationEndpointPolicies([new(SeedVessel.TenantId, SeedVessel.CompanyId, "ERP-FEED", address)]))));
    private static ConnectorContent FileConnector(Guid owner) => new("FICTIONAL equipment file", "FILE_IMPORT", "INBOUND", IntegrationPolicy.ControlledFile, "NONE", null, null, ["equipment"], new("MANUAL", null), "STANDARD", owner, null);
    private static ConnectorContent PullConnector(Guid owner) => new("FICTIONAL equipment feed", "PULL_API", "INBOUND", IntegrationPolicy.HttpsJson, "OAUTH2_CLIENT", "ERP-FEED", new("vault/erp-feed/client", "3"), ["equipment"], new("INTERVAL", 3600), "STANDARD", owner, null);
    private static MappingContent EquipmentMapping() => new("equipment", [new("/id", "STRING", true), new("/level", "STRING", false), new("/note", "STRING", false)],
        [new("record_key", ["/id"], null, null, [], null, "REJECT_ROW", null), new("level", ["/level"], null, null, [new("CASE", "UPPER", "en-US", null)], null, "STOP_RUN", null), new("notes", ["/note"], null, null, [], "FICTIONAL default", "REJECT_ROW", null)], ["/id"]);
    private ConnectorCreateCommand NewConnector(ConnectorContent content) => new(Guid.NewGuid(), SeedVessel.CompanyId, "FICTIONAL-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), content);
    private Task<HttpResponseMessage> Submit(HttpClient c, string route, DefinitionHeadDto h) => Send(c, $"{route}/{h.Id}/submit", new DefinitionSubmitCommand(h.Version, h.ContentHash));
    private Task<HttpResponseMessage> Decide(HttpClient c, string route, DefinitionHeadDto h, string decision, string reason = DefinitionWhy) => Send(c, $"{route}/{h.Id}/decision", new DefinitionDecisionCommand(h.Version, h.ContentHash, decision, reason));
    private Task<HttpResponseMessage> Step(HttpClient c, string route, DefinitionHeadDto h, string step, string reason = DefinitionWhy) => Send(c, $"{route}/{h.Id}/{step}", new DefinitionReasonCommand(h.Version, reason));

    // Writer, submitter and approver are three people. Whoever opens a new version joins the authors for good.
    [Fact]
    [Trait("Requirement", "SCREENS-INTEGRATION")]
    public async Task A_connector_is_approved_by_a_third_person_and_is_still_not_connected()
    {
        await using var plain = Host(); await using var host = ListedHost(plain); using var c = Client(host); Guid writer = Guid.NewGuid(), submitter = Guid.NewGuid(), third = Guid.NewGuid(), owner = Guid.NewGuid(); var key = Guid.NewGuid().ToString();
        SafetyMember(host.Services, owner); await DefinitionActor(host, c, writer, DefinitionEverything);

        var create = NewConnector(PullConnector(owner) with { SecretRef = null }); var draft = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, create, key));
        Assert.Equal(("DRAFT", 1L, "NOT_CONFIGURED", "UNKNOWN", "CONFIGURED"), (draft.Head.State, draft.Head.Revision, draft.Head.RuntimeState, draft.Head.HealthState, draft.AllowList)); Assert.Equal(["secret_ref"], draft.Head.Missing);
        Assert.Equal(1L, (await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, create, key))).Head.Revision);
        await AssertCode(await Send(c, ConnectorRoute, create with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "duplicate_code");
        await AssertCode(await Submit(c, ConnectorRoute, draft.Head), HttpStatusCode.UnprocessableEntity, "integration_definition_incomplete");
        var saved = await RiskOk<ConnectorDto>(await Send(c, $"{ConnectorRoute}/{draft.Head.Id}/draft", new ConnectorDraftCommand(draft.Head.Version, PullConnector(owner)), update: true));
        Assert.Equal(("https://erp.example.invalid/v1", "LISTED"), (saved.Endpoint!.Address, saved.Endpoint.State)); Assert.Empty(saved.Head.Missing);
        await AssertCode(await Submit(c, ConnectorRoute, draft.Head), HttpStatusCode.Conflict, "version_conflict");

        await DefinitionActor(host, c, submitter, DefinitionEverything); var sent = await RiskOk<ConnectorDto>(await Submit(c, ConnectorRoute, saved.Head)); Assert.Equal("IN_REVIEW", sent.Head.State); Assert.False(sent.Head.CanDecide);
        foreach (var decision in IntegrationPolicy.Decisions) await AssertCode(await Decide(c, ConnectorRoute, sent.Head, decision), HttpStatusCode.Forbidden, "separation_of_duties");
        await DefinitionActor(host, c, writer, DefinitionEverything); Assert.False((await c.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{draft.Head.Id}", Ct))!.Head.CanDecide);
        await AssertCode(await Decide(c, ConnectorRoute, sent.Head, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await Send(c, $"{ConnectorRoute}/{draft.Head.Id}/draft", new ConnectorDraftCommand(sent.Head.Version, PullConnector(owner)), update: true), HttpStatusCode.Conflict, "invalid_state");

        await DefinitionActor(host, c, third, DefinitionEverything); Assert.True((await c.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{draft.Head.Id}", Ct))!.Head.CanDecide);
        var approved = await RiskOk<ConnectorDto>(await Decide(c, ConnectorRoute, sent.Head, "APPROVE"));
        Assert.Equal(("APPROVED", (int?)1, "NOT_CONFIGURED", "UNKNOWN"), (approved.Head.State, approved.Head.ApprovedVersionNo, approved.Head.RuntimeState, approved.Head.HealthState));
        Assert.Equal(["source_system", "adapter", "secret_broker", "worker"], approved.Head.ActivationBlockers);

        // The approver opens version 2 and is an author from then on. The approved text stays readable.
        var second = await RiskOk<ConnectorDto>(await Step(c, ConnectorRoute, approved.Head, "revise")); Assert.Equal(("DRAFT", 2, (int?)1), (second.Head.State, second.Head.VersionNo, second.Head.ApprovedVersionNo));
        Assert.Equal((1, "APPROVED"), (Assert.Single(second.OtherVersions).VersionNo, second.OtherVersions[0].State));
        await DefinitionActor(host, c, writer, DefinitionEverything); var again = await RiskOk<ConnectorDto>(await Submit(c, ConnectorRoute, second.Head));
        foreach (var author in new[] { submitter, third }) { await DefinitionActor(host, c, author, DefinitionEverything); await AssertCode(await Decide(c, ConnectorRoute, again.Head, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties"); }
        await using (var db = Db())
        {
            // The database holds the same rule when the command is bypassed.
            var row = await db.IntegrationDefinitions.SingleAsync(d => d.Id == draft.Head.Id, Ct);
            db.IntegrationDefinitionDecisions.Add(new() { TenantId = row.TenantId, Id = Guid.NewGuid(), DefinitionId = row.Id, Revision = row.Revision, Decision = "APPROVE", ContentHash = row.Hash, Reason = DefinitionWhy, AuthorsJson = row.AuthorsJson, SubmittedBy = writer, ActorId = third, DecidedAt = DateTimeOffset.UtcNow });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }
        var fourth = Guid.NewGuid(); await DefinitionActor(host, c, fourth, DefinitionEverything);
        var returned = await RiskOk<ConnectorDto>(await Decide(c, ConnectorRoute, again.Head, "RETURN")); Assert.Equal("RETURNED", returned.Head.State);
        var retired = await RiskOk<ConnectorDto>(await Step(c, ConnectorRoute, returned.Head, "retire")); Assert.Equal("RETIRED", retired.Head.State);
        await AssertCode(await Step(c, ConnectorRoute, retired.Head, "revise"), HttpStatusCode.Conflict, "invalid_state");
        await using var check = Db(); Assert.Equal(retired.Head.Revision, await check.IntegrationDefinitionRevisions.CountAsync(r => r.DefinitionId == draft.Head.Id, Ct)); Assert.Equal(2, await check.IntegrationDefinitionDecisions.CountAsync(d => d.DefinitionId == draft.Head.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-INTEGRATION")]
    public async Task Without_the_allow_list_no_address_is_accepted_and_a_changed_address_stops_the_approval()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(); SafetyMember(host.Services, owner); await DefinitionActor(host, c, writer, DefinitionEverything);
        await AssertCode(await Send(c, ConnectorRoute, NewConnector(PullConnector(owner))), HttpStatusCode.UnprocessableEntity, "endpoint_not_allowed");
        var draft = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, NewConnector(PullConnector(owner) with { EndpointPolicyCode = null })));
        Assert.Equal("NOT_CONFIGURED", draft.AllowList); Assert.Equal(["endpoint"], draft.Head.Missing); Assert.Contains("endpoint_allow_list", draft.Head.ActivationBlockers);
        await AssertCode(await Submit(c, ConnectorRoute, draft.Head), HttpStatusCode.UnprocessableEntity, "integration_definition_incomplete");

        // The operator changes the listed address after the submission: the pinned address no longer matches, so nobody can approve it.
        ConnectorDto sent;
        await using (var listed = ListedHost(host)) {
            using var first = Client(listed); SafetyMember(listed.Services, owner); await DefinitionActor(listed, first, writer, DefinitionEverything);
            var saved = await RiskOk<ConnectorDto>(await Send(first, $"{ConnectorRoute}/{draft.Head.Id}/draft", new ConnectorDraftCommand(draft.Head.Version, PullConnector(owner)), update: true));
            sent = await RiskOk<ConnectorDto>(await Submit(first, ConnectorRoute, saved.Head));
        }
        await using var moved = ListedHost(host, "https://other.example.invalid"); using var other = Client(moved); SafetyMember(moved.Services, owner); await DefinitionActor(moved, other, Guid.NewGuid(), DefinitionEverything);
        Assert.Equal("NOT_LISTED", (await other.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{draft.Head.Id}", Ct))!.Endpoint!.State);
        await AssertCode(await Decide(other, ConnectorRoute, sent.Head, "APPROVE"), HttpStatusCode.UnprocessableEntity, "integration_definition_incomplete");
        await RiskOk<ConnectorDto>(await Decide(other, ConnectorRoute, sent.Head, "REJECT"));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-INTEGRATION")]
    public async Task A_secret_value_is_refused_everywhere_and_never_stored_or_returned()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(); SafetyMember(host.Services, owner); await DefinitionActor(host, c, writer, DefinitionEverything);
        const string value = "Fictional0Random1Looking2Value3";
        foreach (var content in new[] { FileConnector(owner) with { Notes = "password" + ": " + value }, FileConnector(owner) with { Name = value }, FileConnector(owner) with { SecretRef = new(value, "1") }, FileConnector(owner) with { SecretRef = new("vault/crew", value) } })
        {
            using var refused = await Send(c, ConnectorRoute, NewConnector(content)); Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
            var body = await refused.Content.ReadAsStringAsync(Ct); Assert.Contains("secret_material_not_allowed", body); Assert.DoesNotContain(value, body);
        }
        await AssertCode(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner)) with { Code = "ABCDEF0123456789" + "ABCDEF0123456789" }), HttpStatusCode.UnprocessableEntity, "secret_material_not_allowed");
        // An unknown member such as a password is not ignored, it is refused.
        await AssertCode(await Send(c, ConnectorRoute, new { id = Guid.NewGuid(), companyId = SeedVessel.CompanyId, code = "FICTIONAL-X", content = new { domainCodes = Array.Empty<string>(), password = value } }), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner) with { Protocol = "SFTP_MANIFEST" })), HttpStatusCode.UnprocessableEntity, "protocol_unsupported");
        var draft = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner))));
        await AssertCode(await Step(c, ConnectorRoute, draft.Head, "retire", "token=" + value), HttpStatusCode.UnprocessableEntity, "secret_material_not_allowed");
        await using var db = Db();
        Assert.False(await db.IntegrationDefinitionRevisions.AnyAsync(r => r.ContentJson.Contains(value) || r.Reason!.Contains(value), Ct));
        Assert.DoesNotContain(await db.AuditEvents.Select(a => a.ChangeSummary).ToArrayAsync(Ct), m => m?.Contains(value) == true);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-INTEGRATION")]
    public async Task A_mapping_is_checked_with_sample_values_approved_by_a_third_person_and_keeps_its_connector_in_use()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), submitter = Guid.NewGuid(), third = Guid.NewGuid(), owner = Guid.NewGuid();
        SafetyMember(host.Services, owner); await DefinitionActor(host, c, writer, DefinitionEverything);
        var connector = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner))));
        var create = new MappingCreateCommand(Guid.NewGuid(), connector.Head.Id, "FICTIONAL-MAP-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), new("equipment", [], [], []));
        var draft = await RiskOk<MappingDto>(await Send(c, MappingRoute, create)); Assert.Equal(["source_fields", "identity_paths", "target_required:record_key", "target_required:level"], draft.Head.Missing);
        await AssertCode(await Send(c, MappingRoute, create with { Id = Guid.NewGuid(), ConnectorId = Guid.NewGuid() }), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        var certificate = new MappingContent("certificate", [new("/state", "STRING", false)], [new("verification_status", ["/state"], null, null, [], null, "REJECT_ROW", null)], []);
        await AssertCode(await Send(c, $"{MappingRoute}/{create.Id}/draft", new MappingDraftCommand(draft.Head.Version, certificate), update: true), HttpStatusCode.UnprocessableEntity, "protected_target_field");
        var saved = await RiskOk<MappingDto>(await Send(c, $"{MappingRoute}/{create.Id}/draft", new MappingDraftCommand(draft.Head.Version, EquipmentMapping()), update: true)); Assert.Empty(saved.Head.Missing);

        // The sample check answers the caller and leaves no trace of the values.
        var sample = new MappingDryRunCommand(saved.Head.Revision, [new("/id", "VALUE", "11111111-1111-4111-8111-111111111111"), new("/level", "VALUE", "fictional-level")]);
        var run = await RiskOk<MappingDryRun>(await Send(c, $"{MappingRoute}/{create.Id}/dry-run", sample)); Assert.Equal("MAPPED", run.Outcome); Assert.Equal(["11111111-1111-4111-8111-111111111111", "FICTIONAL-LEVEL", "FICTIONAL default"], run.Results.Select(r => r.Value));
        await AssertCode(await Send(c, $"{MappingRoute}/{create.Id}/dry-run", sample with { ExpectedRevision = 1 }), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await Send(c, $"{MappingRoute}/{create.Id}/dry-run", sample with { Values = [new("/other", "VALUE", "x")] }), HttpStatusCode.BadRequest, "invalid_request");
        await using (var db = Db()) { Assert.False(await db.IntegrationDefinitionRevisions.AnyAsync(r => r.ContentJson.Contains("fictional-level"), Ct)); Assert.DoesNotContain(await db.AuditEvents.Select(a => a.ChangeSummary).ToArrayAsync(Ct), m => m?.Contains("fictional-level") == true); }

        await DefinitionActor(host, c, submitter, DefinitionEverything); var sent = await RiskOk<MappingDto>(await Submit(c, MappingRoute, saved.Head)); Assert.False(sent.Head.CanDecide);
        await AssertCode(await Decide(c, MappingRoute, sent.Head, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await DefinitionActor(host, c, third, DefinitionEverything); var approved = await RiskOk<MappingDto>(await Decide(c, MappingRoute, sent.Head, "APPROVE"));
        Assert.Equal(("APPROVED", saved.Head.ContentHash, "NOT_CONFIGURED"), (approved.Head.State, approved.Head.ContentHash, approved.Head.RuntimeState));
        await AssertCode(await Step(c, ConnectorRoute, connector.Head, "retire"), HttpStatusCode.Conflict, "definition_in_use");
        var second = await RiskOk<MappingDto>(await Step(c, MappingRoute, approved.Head, "revise")); Assert.Equal(2, second.Head.VersionNo);
        await RiskOk<MappingDto>(await Step(c, MappingRoute, second.Head, "retire")); await RiskOk<ConnectorDto>(await Step(c, ConnectorRoute, connector.Head, "retire"));
        Assert.Contains((await c.GetFromJsonAsync<MappingPageDto>("/api/v1/" + MappingRoute, Ct))!.Items, i => i.Id == create.Id && i.RuntimeState == "NOT_CONFIGURED");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-INTEGRATION")]
    public async Task Reading_writing_and_approving_are_separate_and_an_automation_or_a_vessel_account_is_refused()
    {
        await using var plain = Host(); await using var host = ListedHost(plain); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(); SafetyMember(host.Services, owner); await DefinitionActor(host, c, writer, DefinitionWriter);
        var draft = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, NewConnector(PullConnector(owner)))); var sent = await RiskOk<ConnectorDto>(await Submit(c, ConnectorRoute, draft.Head));

        // A reader sees the definition without the address and without the name of the secret store entry, in every version.
        var reader = Guid.NewGuid(); await DefinitionActor(host, c, reader, [IntegrationPolicy.ConnectorRead]);
        var body = await c.GetStringAsync($"/api/v1/{ConnectorRoute}/{draft.Head.Id}", Ct); Assert.DoesNotContain("erp.example.invalid", body); Assert.DoesNotContain("vault/erp-feed", body); Assert.Contains("ACCESS_REQUIRED", body);
        await AssertCode(await Step(c, ConnectorRoute, sent.Head, "retire"), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await Decide(c, ConnectorRoute, sent.Head, "RETURN"), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync("/api/v1/integration/connector-options", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync("/api/v1/" + MappingRoute, Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync($"/api/v1/{ConnectorRoute}?companyId={SeedVessel.CompanyId}", Ct), HttpStatusCode.BadRequest, "invalid_query");

        // A program with the same rights decides on nothing and writes nothing.
        await DefinitionActor(host, c, Guid.NewGuid(), DefinitionEverything, "AI");
        await AssertCode(await Decide(c, ConnectorRoute, sent.Head, "APPROVE"), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner))), HttpStatusCode.Forbidden, "permission_denied");

        await DefinitionActor(host, c, writer, DefinitionEverything);
        await AssertCode(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner)) with { CompanyId = seed.Companies.First(x => x.TenantId != seed.Tenants[0].Id).Id }), HttpStatusCode.UnprocessableEntity, "company_unavailable");
        await AssertCode(await Send(c, ConnectorRoute, NewConnector(FileConnector(Guid.NewGuid()))), HttpStatusCode.UnprocessableEntity, "person_unavailable");
        await AssertCode(await c.GetAsync($"/api/v1/{MappingRoute}/{draft.Head.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        var settings = host.Services.GetRequiredService<FederationSettings>(); settings.Memberships[0] = settings.Memberships[0] with { TenantWideRead = false, TenantWideManage = false };
        await AssertCode(await c.GetAsync("/api/v1/" + ConnectorRoute, Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync($"/api/v1/{ConnectorRoute}/{draft.Head.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-INTEGRATION")]
    public async Task The_hub_and_the_exchange_list_show_stored_records_and_never_a_connection()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(); SafetyMember(host.Services, owner); await DefinitionActor(host, c, writer, DefinitionWriter);
        var hub = await Command(c, "integration-hub"); Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (PlatformSection(hub, "connector_events").State, PlatformSection(hub, "connector_events").Total));
        Assert.Equal((CommandDashboards.NotCollected, (int?)null), (PlatformSection(hub, "connector_records").State, PlatformSection(hub, "connector_records").Total));
        // The lists of other owners need the right of that owner.
        Assert.DoesNotContain("reconciliations_open", hub.Sections.Select(s => s.Key)); await AssertCode(await c.GetAsync(CommandPath + "integration-events", Ct), HttpStatusCode.Forbidden, "permission_denied");
        var connector = await RiskOk<ConnectorDto>(await Send(c, ConnectorRoute, NewConnector(FileConnector(owner))));
        var row = Assert.Single(PlatformSection(await Command(c, "integration-hub"), "connector_records").Rows); Assert.Equal((connector.Head.Id, "DRAFT", $"/app/connector-catalog?id={connector.Head.Id}", (Guid?)null), (row.SourceId, row.State, row.Href, row.VesselId));
        Assert.Equal(["CONNECTION_NOT_CONFIGURED"], row.Reasons);

        var me = Guid.NewGuid(); await DefinitionActor(host, c, me, []); ReportingActor(host.Services, "import.read"); await Token(c);
        var events = await Command(c, "integration-events"); Assert.Equal(CommandDashboards.NotConfigured, PlatformSection(events, "connector_events").State);
        Assert.Equal((CommandDashboards.NotCollected, (int?)null), (PlatformSection(events, "import_batches").State, PlatformSection(events, "import_batches").Total));
        Assert.DoesNotContain("assurance_imports", events.Sections.Select(s => s.Key)); Assert.DoesNotContain("invitation_deliveries", events.Sections.Select(s => s.Key));
        Assert.DoesNotContain("connector_records", (await Command(c, "integration-hub")).Sections.Select(s => s.Key));
        // A batch of another person or of another session is neither listed nor counted.
        await using (var db = Db())
        {
            ImportBatch Batch(Guid actor) => new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), VesselId = SeedVessel.Id, ActorId = actor, SessionHash = new('A', 64), Category = "vessel", TemplateVersion = "test", TemplateFingerprint = new('B', 64), SourceHash = new('C', 64), SourceName = "FICTIONAL.xlsx", TableJson = "{}", RowCount = 1, CreatedAt = DateTimeOffset.UtcNow };
            db.ImportBatches.AddRange(Batch(me), Batch(writer)); await db.SaveChangesAsync(Ct);
        }
        Assert.Equal(CommandDashboards.NotCollected, PlatformSection(await Command(c, "integration-events"), "import_batches").State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-INTEGRATION")]
    public async Task Integration_fixture_is_opt_in_idempotent_fictional_and_stays_a_draft()
    {
        var template = ImportTemplates.Describe("vessel"); var pin = template.Version + "|" + template.Fingerprint;
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) {
            await IntegrationFixtures.AddMissingAsync(db, seed.Companies, pin, Ct); await IntegrationFixtures.AddMissingAsync(db, seed.Companies, pin, Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db(); var rows = await check.IntegrationDefinitions.AsNoTracking().ToArrayAsync(Ct); Assert.Equal(2 * seed.Companies.Count(x => x.TenantId == seed.Tenants[0].Id), rows.Length);
        Assert.All(rows, r => { Assert.Equal(("DRAFT", "SyntheticUnverified", 1L), (r.State, r.Provenance, r.Revision)); Assert.StartsWith("FICTIONAL", r.Code); }); Assert.False(await check.IntegrationDefinitionDecisions.AnyAsync(Ct));
        await using var host = Host(); using var c = Client(host); await DefinitionActor(host, c, Guid.NewGuid(), DefinitionEverything);
        var mapping = (await c.GetFromJsonAsync<MappingDto>($"/api/v1/{MappingRoute}/{IntegrationFixtures.MappingId(SeedVessel.CompanyId)}", Ct))!; Assert.False(mapping.Head.CanSubmit); Assert.DoesNotContain("target_changed", mapping.Head.Missing);
        Assert.Equal(("RETIRED", "SyntheticUnverified"), ((await RiskOk<MappingDto>(await Step(c, MappingRoute, mapping.Head, "retire"))).Head is var h ? (h.State, h.Provenance) : default));
        var connector = (await c.GetFromJsonAsync<ConnectorDto>($"/api/v1/{ConnectorRoute}/{IntegrationFixtures.ConnectorId(SeedVessel.CompanyId)}", Ct))!;
        Assert.Equal("RETIRED", (await RiskOk<ConnectorDto>(await Step(c, ConnectorRoute, connector.Head, "retire"))).Head.State);
    }
}
