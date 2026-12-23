using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConnectorCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid CompanyId, [property: JsonRequired] string Code, [property: JsonRequired] ConnectorContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConnectorDraftCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] ConnectorContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid ConnectorId, [property: JsonRequired] string Code, [property: JsonRequired] MappingContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingDraftCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] MappingContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DefinitionSubmitCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DefinitionDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(DefinitionDecisionCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DefinitionReasonCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(DefinitionReasonCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingDryRunCommand([property: JsonRequired] long ExpectedRevision, [property: JsonRequired] MappingSampleValue[] Values)
{ public override string ToString() => nameof(MappingDryRunCommand); }

public sealed record DefinitionEventDto(long Revision, int VersionNo, string State, string ReasonCode, string? Reason, DateTimeOffset SavedAt, Guid ActorId);
// RuntimeState: NOT_CONFIGURED, READY, ACTIVE or PAUSED. HealthState comes only from real runs and the current configuration; without a run it is UNKNOWN.
public sealed record DefinitionHeadDto(Guid Id, ReviewCompanyDto Company, string Code, int VersionNo, long Revision, uint Version, string State, string ContentHash, int? ApprovedVersionNo, string RuntimeState, string HealthState,
    string[] Missing, string[] ActivationBlockers, DefinitionEventDto[] History, ReviewPersonDto[] People, bool CanEdit, bool CanSubmit, bool CanDecide, bool CanRevise, bool CanRetire, string Provenance, DateTimeOffset SavedAt, string SourceVersion);
// Address is the allow-listed address that was pinned when the draft was saved. State: LISTED or NOT_LISTED today.
public sealed record ConnectorEndpointDto(string Code, string Address, string State);
public sealed record ConnectorVersionDto(int VersionNo, string State, DateTimeOffset SavedAt, ConnectorContent Content);
// SecurityFields ACCESS_REQUIRED: the address and the secret store entry are not in the answer (63.02 §19, field profile F2).
public sealed record ConnectorDto(DefinitionHeadDto Head, ConnectorContent Content, ConnectorEndpointDto? Endpoint, string SecurityFields, string AllowList, ConnectorVersionDto[] OtherVersions);
public sealed record ConnectorRowDto(Guid Id, ReviewCompanyDto Company, string Code, string? Name, string? ConnectorType, string? Direction, int VersionNo, int? ApprovedVersionNo, string State, string RuntimeState, string HealthState, DateTimeOffset SavedAt);
public sealed record ConnectorPageDto(ConnectorRowDto[] Items, int Offset, int Limit, bool HasMore, bool CanWrite, string AllowList);
public sealed record EndpointOptionDto(Guid CompanyId, string Code, string Address);
public sealed record ConnectorOptionsDto(ReviewCompanyDto[] Companies, ReviewPersonDto[] People, EndpointOptionDto[] Endpoints);

public sealed record MappingTargetFieldDto(string Key, string Type, bool Required, bool Writable, bool Defaultable);
public sealed record MappingTargetDto(string Code, string TemplateVersion, string Fingerprint, MappingTargetFieldDto[] Fields);
public sealed record MappingConnectorDto(Guid Id, string Code, string? Name, string State);
public sealed record MappingVersionDto(int VersionNo, string State, DateTimeOffset SavedAt, MappingContent Content);
public sealed record MappingDto(DefinitionHeadDto Head, MappingConnectorDto Connector, MappingContent Content, MappingTargetDto Target, bool CanDryRun, MappingVersionDto[] OtherVersions);
public sealed record MappingRowDto(Guid Id, MappingConnectorDto Connector, string Code, string TargetSchema, int Entries, int VersionNo, int? ApprovedVersionNo, string State, string RuntimeState, DateTimeOffset SavedAt);
public sealed record MappingPageDto(MappingRowDto[] Items, int Offset, int Limit, bool HasMore, bool CanWrite);
public sealed record MappingOptionsDto(MappingConnectorDto[] Connectors, MappingTargetDto[] Targets);

// 63.02 §5: the allow-list is operator configuration (Integration:EndpointPolicies), never a record a user can write. An entry that breaks an
// address rule stops startup with a code and without the address. TokenUrl is the address of the OAuth 2.0 client login, under the same rules.
public sealed class IntegrationEndpointPolicies(IEnumerable<IntegrationEndpointPolicies.Entry> configured, bool testPartner = false)
{
    public sealed record Entry(Guid TenantId, Guid CompanyId, string Code, string Address, string? TokenAddress = null);
    private sealed class Option { public Guid TenantId { get; set; } public Guid CompanyId { get; set; } public string? Code { get; set; } public string? BaseUrl { get; set; } public string? TokenUrl { get; set; } }
    private readonly Entry[] entries = [.. configured];
    public static IntegrationEndpointPolicies Load(IConfiguration configuration, bool testPartner = false)
    {
        Entry[] loaded = [.. (configuration.GetSection("Integration:EndpointPolicies").Get<Option[]>() ?? []).Select(o => o.TenantId == Guid.Empty || o.CompanyId == Guid.Empty || !IntegrationPolicy.Code(o.Code) ||
            EndpointAddress.Canonical(o.BaseUrl) is not { } address || o.TokenUrl != null && EndpointAddress.Canonical(o.TokenUrl) == null || testPartner && o.Code is IntegrationTestPartner.Code or IntegrationTestPartner.DownCode ? throw new InvalidOperationException("integration_endpoint_policy_invalid") : new Entry(o.TenantId, o.CompanyId, o.Code!, address, EndpointAddress.Canonical(o.TokenUrl)))];
        return loaded.Select(e => (e.TenantId, e.CompanyId, e.Code)).Distinct().Count() == loaded.Length ? new(loaded, testPartner) : throw new InvalidOperationException("integration_endpoint_policy_duplicate");
    }
    public Entry[] For(Guid tenant, Guid company) => [.. entries.Where(e => e.TenantId == tenant && e.CompanyId == company),
        .. testPartner ? new Entry[] { new(tenant, company, IntegrationTestPartner.Code, IntegrationTestPartner.Address), new(tenant, company, IntegrationTestPartner.DownCode, IntegrationTestPartner.DownAddress) } : []];
    public string? Address(Guid tenant, Guid company, string? code) => For(tenant, company).SingleOrDefault(e => e.Code == code)?.Address;
    // UXF-05: an integration profile's address is listed when it is an entry of its company or lies below one (IntegrationProfilePolicy.Listed).
    public bool Lists(Guid tenant, Guid company, string? endpoint) => IntegrationProfilePolicy.Listed(endpoint, For(tenant, company).Select(e => e.Address));
}

// 13.05 connector-catalog and integration-mapping; 63.02 §3-7. Two kinds of one versioned definition. An approval covers the text of the
// definition; it selects nothing for use. IntegrationRunEndpoints puts an approved version into use. No code here opens a connection or
// resolves a secret.
public static class IntegrationDefinitionEndpoints
{
    private const string Read = "IntegrationDefinitionRead", Command = "IntegrationDefinitionCommand", Connector = IntegrationPolicy.Connector, Mapping = IntegrationPolicy.Mapping;
    private const int Page = 25;

    // Definitions belong to a company, so a vessel-only grant opens neither screen. A mapping names its connector and needs that right as well.
    internal static bool CanRead(TrustedActor? a, string kind) => a?.CanRead == true && (a.TenantWideRead || a.TenantWideManage) && a.Permissions.Contains(IntegrationPolicy.ConnectorRead) &&
        (kind == Connector || a.Permissions.Contains(IntegrationPolicy.MappingRead));
    internal static bool CanWrite(TrustedActor? a, string kind) => CanRead(a, kind) && a!.HasWriteAttribution && a.Permissions.Contains(kind == Connector ? IntegrationPolicy.ConnectorWrite : IntegrationPolicy.MappingWrite);
    internal static bool CanApprove(TrustedActor? a, string kind) => CanRead(a, kind) && a!.HasWriteAttribution && a.Permissions.Contains(kind == Connector ? IntegrationPolicy.ConnectorApprove : IntegrationPolicy.MappingApprove);
    // Every step is an attributed act of exactly one human membership: an automation or AI principal is refused.
    private static bool Writer(HttpContext h, TrustedActor a, string kind) => CanWrite(a, kind) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Approver(HttpContext h, TrustedActor a, string kind) => CanApprove(a, kind) && CertificateRenewalEndpoints.Human(h, a);

    public static void MapIntegrationDefinitions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/integration").RequireAuthorization("DirectoryRead");
        g.MapGet("/connectors", (HttpContext h, PoseidonDbContext db) => ConnectorList(h, db)).WithName("ConnectorList").Produces<ConnectorPageDto>();
        g.MapGet("/connector-options", (HttpContext h, PoseidonDbContext db) => ConnectorOptions(h, db)).WithName("ConnectorOptions").Produces<ConnectorOptionsDto>();
        g.MapGet("/connectors/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, Connector, h, db)).WithName("ConnectorRead").Produces<ConnectorDto>();
        g.MapGet("/mappings", (HttpContext h, PoseidonDbContext db) => MappingList(h, db)).WithName("IntegrationMappingList").Produces<MappingPageDto>();
        g.MapGet("/mapping-options", (HttpContext h, PoseidonDbContext db) => MappingOptions(h, db)).WithName("IntegrationMappingOptions").Produces<MappingOptionsDto>();
        g.MapGet("/mappings/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, Mapping, h, db)).WithName("IntegrationMappingRead").Produces<MappingDto>();

        g.MapPost("/connectors", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ConnectorCreateCommand>(h, db, "ConnectorCreate", Command, false, null, null,
                (a, _) => Writer(h, a, Connector), c => c.Id, c => CreateConnector(c, h), Fresh(h, Connector)))
            .WithName("ConnectorCreate").Accepts<ConnectorCreateCommand>("application/json").Produces<ConnectorDto>();
        g.MapPut("/connectors/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ConnectorDraftCommand>(h, db, "ConnectorDraftSave", Command, false, id, null,
                (a, _) => Writer(h, a, Connector), _ => id, c => SaveConnector(c, h), Fresh(h, Connector)))
            .WithName("ConnectorDraftSave").Accepts<ConnectorDraftCommand>("application/json").Produces<ConnectorDto>();
        g.MapPost("/mappings", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MappingCreateCommand>(h, db, "IntegrationMappingCreate", Command, false, null, null,
                (a, _) => Writer(h, a, Mapping), c => c.Id, CreateMapping, Fresh(h, Mapping)))
            .WithName("IntegrationMappingCreate").Accepts<MappingCreateCommand>("application/json").Produces<MappingDto>();
        g.MapPut("/mappings/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<MappingDraftCommand>(h, db, "IntegrationMappingDraftSave", Command, false, id, null,
                (a, _) => Writer(h, a, Mapping), _ => id, SaveMapping, Fresh(h, Mapping)))
            .WithName("IntegrationMappingDraftSave").Accepts<MappingDraftCommand>("application/json").Produces<MappingDto>();
        // Not a write: values a person typed in are evaluated and returned to that person only. Nothing is stored or logged.
        g.MapPost("/mappings/{id:guid}/dry-run", (Guid id, HttpContext h, PoseidonDbContext db) => DryRun(id, h, db))
            .WithName("IntegrationMappingDryRun").Accepts<MappingDryRunCommand>("application/json").Produces<MappingDryRun>();
        Steps<ConnectorDto>(g, "/connectors/{id:guid}", "Connector", Connector);
        Steps<MappingDto>(g, "/mappings/{id:guid}", "IntegrationMapping", Mapping);
    }
    private static void Steps<TDto>(RouteGroupBuilder g, string path, string name, string kind)
    {
        g.MapPost(path + "/submit", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionSubmitCommand>(h, db, name + "Submit", Command, false, id, null,
                (a, _) => Writer(h, a, kind), _ => id, c => Submit(c, h, kind), Fresh(h, kind)))
            .WithName(name + "Submit").Accepts<DefinitionSubmitCommand>("application/json").Produces<TDto>().Produces<RiskFailure>(422);
        g.MapPost(path + "/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionDecisionCommand>(h, db, name + "Decide", Command, false, id, null,
                (a, _) => Approver(h, a, kind), _ => id, c => Decide(c, h, kind), Fresh(h, kind)))
            .WithName(name + "Decide").Accepts<DefinitionDecisionCommand>("application/json").Produces<TDto>().Produces<RiskFailure>(422);
        g.MapPost(path + "/revise", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, name + "Revise", Command, false, id, null,
                (a, _) => Writer(h, a, kind), _ => id, c => Revise(c, kind), Fresh(h, kind)))
            .WithName(name + "Revise").Accepts<DefinitionReasonCommand>("application/json").Produces<TDto>();
        g.MapPost(path + "/retire", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, name + "Retire", Command, false, id, null,
                (a, _) => Writer(h, a, kind), _ => id, c => Retire(c, kind), Fresh(h, kind)))
            .WithName(name + "Retire").Accepts<DefinitionReasonCommand>("application/json").Produces<TDto>();
    }

    internal static T Content<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("integration_definition_content_unavailable");
    private static string Json<T>(T content) => JsonSerializer.Serialize(content, RiskCommands.Json);
    private static string Hash(Guid id, int version, string json, string? pin) => RegisterStorage.Hash(string.Join(':', id, version.ToString(CultureInfo.InvariantCulture), pin, json));
    private static RiskOutcome Failed(DefinitionStep s) => RiskOutcome.Fail(s.Failure switch { "invalid_request" => 400, "integration_definition_incomplete" => 422, "separation_of_duties" => 403, _ => 409 }, s.Failure!, s.Missing.Length == 0 ? null : s.Missing);
    private static RiskOutcome Refused(string code) => RiskOutcome.Fail(code == "invalid_request" ? 400 : 422, code);
    // With an active company in the session only that company's definitions exist for the caller.
    internal static IQueryable<IntegrationDefinition> Visible(PoseidonDbContext db, TrustedActor a, string kind)
    {
        var rows = db.IntegrationDefinitions.Where(d => d.Kind == kind);
        return a.ActiveCompanyId is { } company ? rows.Where(d => d.CompanyId == company) : rows;
    }
    private static IQueryable<Company> Companies(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.Companies.AsNoTracking().Where(c => c.Id == company) : db.Companies.AsNoTracking();
    private static IntegrationEndpointPolicies Endpoints(HttpContext h) => h.RequestServices.GetRequiredService<IntegrationEndpointPolicies>();
    internal static string TargetPin(string schema) { var t = ImportTemplates.Describe(schema); return t.Version + "|" + t.Fingerprint; }

    // ---- Commands ----------------------------------------------------------------------
    private static async Task<(IntegrationDefinition? Row, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, string kind, uint version, string? hash = null)
    {
        var id = c.RouteId!.Value; var d = await Visible(c.Db, c.Actor, kind).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        return d == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : d.Version != version || hash != null && d.Hash != hash ? (null, RiskOutcome.Fail(409, "version_conflict")) : (d, null);
    }
    private static IntegrationDefinitionRevision Entry(IntegrationDefinition d, string code, string? reason) => new() { TenantId = d.TenantId, DefinitionId = d.Id, Revision = d.Revision, VersionNo = d.VersionNo, State = d.State,
        ReasonCode = code, Reason = reason, ContentJson = d.ContentJson, Pin = d.Pin, Hash = d.Hash, ActorId = d.ActorId, SavedAt = d.SavedAt };
    // The head moves first, so a concurrent command on the same definition loses.
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, IntegrationDefinition d, string state, string code, string? reason, IntegrationDefinitionDecision? decision = null)
    {
        d.Revision++; d.State = state; d.ActorId = c.Actor.Id; d.SavedAt = c.Now; if (code != "RETIRE") d.Provenance = "UserDeclaredUnverified";
        if (state == IntegrationPolicy.Approved) { d.ApprovedRevision = d.Revision; d.ApprovedVersionNo = d.VersionNo; }
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.IntegrationDefinitionRevisions.Add(Entry(d, code, reason)); if (decision != null) c.Db.IntegrationDefinitionDecisions.Add(decision);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(d.Id, d.Revision);
    }
    private static async Task<RiskOutcome> Create<T>(RiskContext<T> c, string kind, Guid id, Guid company, Guid? connector, string code, string json, string? pin)
    {
        if (await c.Db.IntegrationDefinitions.AnyAsync(d => d.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.IntegrationDefinitions.AnyAsync(d => d.CompanyId == company && d.Kind == kind && d.Code == code, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        var row = new IntegrationDefinition { TenantId = c.Actor.TenantId, CompanyId = company, Id = id, Kind = kind, ConnectorId = connector, Code = code, ContentJson = json, Pin = pin, Hash = Hash(id, 1, json, pin),
            AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now };
        c.Db.IntegrationDefinitions.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        c.Db.IntegrationDefinitionRevisions.Add(Entry(row, "CREATE", null)); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(id, 1);
    }
    // UAT5 T25: whoever decided (returned or rejected) the current version reviewed it. Editing or resubmitting it would make the
    // reviewer an author of the text they judged; the correction belongs to the authors and a later review stays independent
    // (53.01 paragraph:249 "iade eski inceleme izini silmez"; 63.01 paragraph:2059 makerâ‰ checker).
    internal static async Task<bool> ReviewedCurrentVersion(PoseidonDbContext db, IntegrationDefinition d, Guid actor, CancellationToken ct)
    {
        var start = await db.IntegrationDefinitionRevisions.AsNoTracking().Where(r => r.DefinitionId == d.Id && r.VersionNo == d.VersionNo).MinAsync(r => (long?)r.Revision, ct);
        return start != null && await db.IntegrationDefinitionDecisions.AsNoTracking().AnyAsync(x => x.DefinitionId == d.Id && x.ActorId == actor && x.Revision >= start, ct);
    }
    private static async Task<RiskOutcome> Edit<T>(RiskContext<T> c, IntegrationDefinition d, string json, string? pin)
    {
        var step = IntegrationPolicy.Edit(d.State); if (step.ToState == null) return Failed(step);
        if (await ReviewedCurrentVersion(c.Db, d, c.Actor.Id, c.Ct)) return RiskOutcome.Fail(403, "separation_of_duties");
        d.ContentJson = json; d.Pin = pin; d.Hash = Hash(d.Id, d.VersionNo, json, pin); d.AuthorsJson = RiskCommands.WithAuthor(d.AuthorsJson, c.Actor.Id);
        return await Save(c, d, step.ToState, "EDIT", null);
    }

    // A draft takes only an address of the current list and an owner with a current account; a stored owner who left may stay in the text.
    private static (string? Pin, RiskOutcome? Failure) ConnectorPin(HttpContext h, Guid tenant, Guid company, ConnectorContent content, Guid? storedOwner)
    {
        if (IntegrationPolicy.CheckConnector(content) is { } refused) return (null, Refused(refused));
        if (content.OwnerId != null && content.OwnerId != storedOwner && ManagementReviewEndpoints.People(h, tenant).All(p => p.Id != content.OwnerId)) return (null, RiskOutcome.Fail(422, "person_unavailable"));
        var address = Endpoints(h).Address(tenant, company, content.EndpointPolicyCode);
        return content.EndpointPolicyCode != null && address == null ? (null, RiskOutcome.Fail(422, "endpoint_not_allowed")) : (address, null);
    }
    private static async Task<RiskOutcome> CreateConnector(RiskContext<ConnectorCreateCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || !IntegrationPolicy.Code(cmd.Code)) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(cmd.Code)) return Refused("secret_material_not_allowed");
        if (!await Companies(c.Db, c.Actor).AnyAsync(x => x.Id == cmd.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "company_unavailable");
        var (pin, failure) = ConnectorPin(h, c.Actor.TenantId, cmd.CompanyId, cmd.Content, null);
        return failure ?? await Create(c, Connector, cmd.Id, cmd.CompanyId, null, cmd.Code, Json(cmd.Content), pin);
    }
    private static async Task<RiskOutcome> SaveConnector(RiskContext<ConnectorDraftCommand> c, HttpContext h)
    {
        var (d, failure) = await Tracked(c, Connector, c.Command.ExpectedVersion); if (failure != null) return failure;
        var (pin, refused) = ConnectorPin(h, d!.TenantId, d.CompanyId, c.Command.Content, Content<ConnectorContent>(d.ContentJson).OwnerId);
        return refused ?? await Edit(c, d, Json(c.Command.Content), pin);
    }
    private static string? CheckMapping(MappingContent? content) => IntegrationPolicy.CheckMapping(content, ImportTemplates.Definition(content?.TargetSchema ?? ""));
    private static async Task<RiskOutcome> CreateMapping(RiskContext<MappingCreateCommand> c)
    {
        var cmd = c.Command; if (cmd.Id == Guid.Empty || !IntegrationPolicy.Code(cmd.Code)) return RiskOutcome.Fail(400, "invalid_request");
        if (SecretText.Looks(cmd.Code)) return Refused("secret_material_not_allowed");
        if (CheckMapping(cmd.Content) is { } refused) return Refused(refused);
        var company = await Visible(c.Db, c.Actor, Connector).Where(d => d.Id == cmd.ConnectorId && d.State != IntegrationPolicy.Retired).Select(d => (Guid?)d.CompanyId).SingleOrDefaultAsync(c.Ct);
        return company == null ? RiskOutcome.Fail(422, "linked_resource_unavailable") : await Create(c, Mapping, cmd.Id, company.Value, cmd.ConnectorId, cmd.Code, Json(cmd.Content), TargetPin(cmd.Content.TargetSchema));
    }
    private static async Task<RiskOutcome> SaveMapping(RiskContext<MappingDraftCommand> c)
    {
        var (d, failure) = await Tracked(c, Mapping, c.Command.ExpectedVersion); if (failure != null) return failure;
        return CheckMapping(c.Command.Content) is { } refused ? Refused(refused) : await Edit(c, d!, Json(c.Command.Content), TargetPin(c.Command.Content.TargetSchema));
    }

    // The same list at submission, at approval and on the screen, always against the current allow-list, accounts, template and connector.
    private static async Task<string[]> Missing(HttpContext h, PoseidonDbContext db, IntegrationDefinition d, CancellationToken ct)
    {
        var missing = new List<string>();
        if (d.Kind == Connector)
        {
            var content = Content<ConnectorContent>(d.ContentJson); missing.AddRange(IntegrationPolicy.ConnectorMissing(content, Listed(h, d, content)));
            if (content.OwnerId != null && ManagementReviewEndpoints.People(h, d.TenantId).All(p => p.Id != content.OwnerId)) missing.Add("owner_account");
            return [.. missing];
        }
        var mapping = Content<MappingContent>(d.ContentJson); var connector = await db.IntegrationDefinitions.AsNoTracking().SingleAsync(x => x.Id == d.ConnectorId, ct); var source = Content<ConnectorContent>(connector.ContentJson);
        // A template that changed since the last save is a change of the target: the mapping is saved again before anyone decides on it.
        if (d.Pin != TargetPin(mapping.TargetSchema)) missing.Add("target_changed"); else missing.AddRange(IntegrationPolicy.MappingMissing(mapping, ImportTemplates.Definition(mapping.TargetSchema)!));
        if (connector.State is IntegrationPolicy.Retired or IntegrationPolicy.Rejected) missing.Add("connector_state");
        if (source.Direction is not ("INBOUND" or "BIDIRECTIONAL")) missing.Add("connector_direction");
        if (!source.DomainCodes.Contains(mapping.TargetSchema)) missing.Add("connector_domain");
        return [.. missing];
    }
    private static bool Listed(HttpContext h, IntegrationDefinition d, ConnectorContent content) => content.EndpointPolicyCode != null && d.Pin != null && Endpoints(h).Address(d.TenantId, d.CompanyId, content.EndpointPolicyCode) == d.Pin;

    private static async Task<RiskOutcome> Submit(RiskContext<DefinitionSubmitCommand> c, HttpContext h, string kind)
    {
        var (d, failure) = await Tracked(c, kind, c.Command.ExpectedVersion, c.Command.ContentHash ?? ""); if (failure != null) return failure;
        var step = IntegrationPolicy.Submit(d!.State, await Missing(h, c.Db, d, c.Ct)); if (step.ToState == null) return Failed(step);
        if (await ReviewedCurrentVersion(c.Db, d, c.Actor.Id, c.Ct)) return RiskOutcome.Fail(403, "separation_of_duties");
        d.SubmittedBy = c.Actor.Id; d.AuthorsJson = RiskCommands.WithAuthor(d.AuthorsJson, c.Actor.Id);
        return await Save(c, d, step.ToState, "SUBMIT", null);
    }
    private static async Task<RiskOutcome> Decide(RiskContext<DefinitionDecisionCommand> c, HttpContext h, string kind)
    {
        var cmd = c.Command; var (d, failure) = await Tracked(c, kind, cmd.ExpectedVersion, cmd.ContentHash ?? ""); if (failure != null) return failure;
        var step = IntegrationPolicy.Decide(d!.State, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(d.AuthorsJson), d.SubmittedBy); if (step.ToState == null) return Failed(step);
        if (SecretText.Looks(cmd.Reason)) return Refused("secret_material_not_allowed");
        // What was complete at submission may have changed since: an approval is given on the current list only.
        if (step.ToState == IntegrationPolicy.Approved && await Missing(h, c.Db, d, c.Ct) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "integration_definition_incomplete", missing);
        return await Save(c, d, step.ToState, cmd.Decision, cmd.Reason, new() { TenantId = d.TenantId, Id = Guid.NewGuid(), DefinitionId = d.Id, Revision = d.Revision, Decision = cmd.Decision, ContentHash = d.Hash, Reason = cmd.Reason,
            AuthorsJson = d.AuthorsJson, SubmittedBy = d.SubmittedBy!.Value, ActorId = c.Actor.Id, DecidedAt = c.Now });
    }
    private static async Task<RiskOutcome> Revise(RiskContext<DefinitionReasonCommand> c, string kind)
    {
        var (d, failure) = await Tracked(c, kind, c.Command.ExpectedVersion); if (failure != null) return failure;
        var step = IntegrationPolicy.Revise(d!.State, c.Command.Reason); if (step.ToState == null) return Failed(step);
        if (SecretText.Looks(c.Command.Reason)) return Refused("secret_material_not_allowed");
        d.VersionNo++; d.SubmittedBy = null; d.Hash = Hash(d.Id, d.VersionNo, d.ContentJson, d.Pin); d.AuthorsJson = RiskCommands.WithAuthor(d.AuthorsJson, c.Actor.Id);
        return await Save(c, d, step.ToState, "REVISE", c.Command.Reason);
    }
    private static async Task<RiskOutcome> Retire(RiskContext<DefinitionReasonCommand> c, string kind)
    {
        var (d, failure) = await Tracked(c, kind, c.Command.ExpectedVersion); if (failure != null) return failure;
        var step = IntegrationPolicy.Retire(d!.State, c.Command.Reason, await InUse(c.Db, d, c.Ct)); if (step.ToState == null) return Failed(step);
        return SecretText.Looks(c.Command.Reason) ? Refused("secret_material_not_allowed") : await Save(c, d, step.ToState, "RETIRE", c.Command.Reason);
    }
    private static Task<bool> InUse(PoseidonDbContext db, IntegrationDefinition d, CancellationToken ct) => db.IntegrationDefinitions.Where(x => x.ConnectorId == d.Id && x.State != IntegrationPolicy.Retired).Select(x => x.Id)
        .Concat(db.IntegrationActivations.Where(a => (a.ConnectorId == d.Id || a.MappingId == d.Id) && a.State != IntegrationRuntime.Ended).Select(a => a.Id)).AnyAsync(ct);

    private static async Task<IResult> DryRun(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!CanWrite(a, Mapping) && !CanApprove(a, Mapping) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied", id);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await RiskCommands.Fail(h, Read, 403, "csrf_invalid", id); }
        if (await RiskCommands.Body<MappingDryRunCommand>(h, ct) is not { } cmd) return await RiskCommands.Fail(h, Read, 400, "invalid_request", id);
        var d = await Visible(db, a, Mapping).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (d == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        var content = Content<MappingContent>(d.ContentJson);
        if (d.Revision != cmd.ExpectedRevision || d.Pin != TargetPin(content.TargetSchema)) return await RiskCommands.Fail(h, Read, 409, "version_conflict", id);
        if (!IntegrationPolicy.ValidSample(content, cmd.Values)) return await RiskCommands.Fail(h, Read, 400, "invalid_request", id);
        if (cmd.Values.Any(v => SecretText.Looks(v.Value))) return await RiskCommands.Fail(h, Read, 422, "secret_material_not_allowed", id);
        var result = IntegrationPolicy.Run(content, ImportTemplates.Definition(content.TargetSchema)!, cmd.Values);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(result, RiskCommands.Json);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, IResult? Failure)> ReadGate(HttpContext h, PoseidonDbContext db, string kind, bool write = false, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _, extra)) return (null, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var actor = RiskCommands.Actor(h);
        return (write ? CanWrite(actor, kind) : CanRead(actor, kind)) && db.TenantId == actor!.TenantId ? (actor, null) : (null, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
    }
    private static bool Offset(HttpContext h, out int offset)
    {
        offset = 0; return !h.Request.Query.ContainsKey("offset") || int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) && offset <= 100000;
    }
    private static string AllowList(HttpContext h, Guid tenant, IEnumerable<Guid> companies) => companies.Any(c => Endpoints(h).For(tenant, c).Length > 0) ? "CONFIGURED" : "NOT_CONFIGURED";
    private static Task<ReviewCompanyDto[]> CompanyRows(PoseidonDbContext db, TrustedActor a, CancellationToken ct) => Companies(db, a).OrderBy(c => c.Code).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).ToArrayAsync(ct);
    private static MappingConnectorDto Named(IntegrationDefinition d) => new(d.Id, d.Code, Content<ConnectorContent>(d.ContentJson).Name, d.State);
    private static MappingTargetDto Target(string schema)
    {
        var t = ImportTemplates.Describe(schema);
        return new(schema, t.Version, t.Fingerprint, [.. t.Fields.Select(f => new MappingTargetFieldDto(f.Key, IntegrationPolicy.TargetType(f.Key), f.RequiredInput, f.UserWritable, IntegrationPolicy.DefaultableTargets.Contains(f.Key)))]);
    }

    private static async Task<IResult> ConnectorList(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, Connector, false, ["offset"]); if (failure != null) return failure;
        var a = found!; if (!Offset(h, out var offset)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var companies = (await CompanyRows(db, a, h.RequestAborted)).ToDictionary(c => c.Id);
        var rows = await Visible(db, a, Connector).AsNoTracking().OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id).Skip(offset).Take(Page + 1).ToArrayAsync(h.RequestAborted);
        var items = new List<ConnectorRowDto>();
        foreach (var d in rows.Take(Page))
        {
            var c = Content<ConnectorContent>(d.ContentJson); var (use, _) = await Use(h, db, d, d, h.RequestAborted);
            items.Add(new(d.Id, companies[d.CompanyId], d.Code, c.Name, c.ConnectorType, c.Direction, d.VersionNo, d.ApprovedVersionNo, d.State, use.State, use.Health, d.SavedAt));
        }
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new ConnectorPageDto([.. items], offset, Page, rows.Length > Page, Writer(h, a, Connector), AllowList(h, a.TenantId, companies.Keys)), RiskCommands.Json);
    }
    private static async Task<IResult> MappingList(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, Mapping, false, ["offset"]); if (failure != null) return failure;
        var a = found!; if (!Offset(h, out var offset)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var rows = await Visible(db, a, Mapping).AsNoTracking().OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id).Skip(offset).Take(Page + 1).ToArrayAsync(h.RequestAborted);
        var ids = rows.Select(d => d.ConnectorId!.Value).Distinct().ToArray();
        var connectors = (await db.IntegrationDefinitions.AsNoTracking().Where(d => ids.Contains(d.Id)).ToArrayAsync(h.RequestAborted)).ToDictionary(d => d.Id);
        var items = new List<MappingRowDto>();
        foreach (var d in rows.Take(Page))
        {
            var c = Content<MappingContent>(d.ContentJson); var connector = connectors[d.ConnectorId!.Value]; var (use, _) = await Use(h, db, d, connector, h.RequestAborted);
            items.Add(new(d.Id, Named(connector), d.Code, c.TargetSchema, c.Entries.Length, d.VersionNo, d.ApprovedVersionNo, d.State, use.State, d.SavedAt));
        }
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new MappingPageDto([.. items], offset, Page, rows.Length > Page, Writer(h, a, Mapping)), RiskCommands.Json);
    }
    private static async Task<IResult> ConnectorOptions(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, Connector, true); if (failure != null) return failure;
        var companies = await CompanyRows(db, a!, h.RequestAborted);
        var endpoints = companies.SelectMany(c => Endpoints(h).For(a!.TenantId, c.Id)).Select(e => new EndpointOptionDto(e.CompanyId, e.Code, e.Address)).ToArray();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new ConnectorOptionsDto(companies, ManagementReviewEndpoints.People(h, a!.TenantId), endpoints), RiskCommands.Json);
    }
    private static async Task<IResult> MappingOptions(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, Mapping, true); if (failure != null) return failure;
        var connectors = await Visible(db, a!, Connector).AsNoTracking().Where(d => d.State != IntegrationPolicy.Retired).OrderBy(d => d.Code).ThenBy(d => d.Id).Take(200).ToArrayAsync(h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new MappingOptionsDto([.. connectors.Select(Named)], [.. IntegrationPolicy.TargetSchemas.Select(Target)]), RiskCommands.Json);
    }
    private static async Task<IResult> Detail(Guid id, string kind, HttpContext h, PoseidonDbContext db)
    {
        var (actor, failure) = await ReadGate(h, db, kind); if (failure != null) return failure;
        var dto = await Describe(h, db, actor!, kind, id, h.RequestAborted);
        if (dto == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h, string kind) => (db, actor, _, id, ct) => Describe(h, db, actor, kind, id, ct);

    // What the approved version of a definition still needs, and whether it is in use. A draft changes neither.
    private static async Task<(IntegrationRunEndpoints.Activity Activity, string[] Blockers)> Use(HttpContext h, PoseidonDbContext db, IntegrationDefinition d, IntegrationDefinition connector, CancellationToken ct)
    {
        if (d.State == IntegrationPolicy.Retired || connector.State == IntegrationPolicy.Retired) return (new("NOT_CONFIGURED", "UNKNOWN"), ["retired"]);
        var approved = connector.ApprovedRevision == null ? null : await db.IntegrationDefinitionRevisions.AsNoTracking().SingleAsync(r => r.DefinitionId == connector.Id && r.Revision == connector.ApprovedRevision, ct);
        var mappings = await IntegrationRunEndpoints.Mappings(db, connector, ct); var usable = mappings.Any(m => d.Kind == Connector || m.Row.Id == d.Id);
        var blockers = h.RequestServices.GetRequiredService<IntegrationGate>().Blockers(d.TenantId, d.CompanyId, approved == null ? null : Content<ConnectorContent>(approved.ContentJson), approved?.Pin, usable);
        if (d.Kind == Mapping && !usable && !blockers.Contains("approved_mapping")) blockers = [.. blockers, "approved_mapping"];
        return (await IntegrationRunEndpoints.Of(h, db, d.Id, blockers.Length == 0, ct), blockers);
    }
    private static async Task<object?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, string kind, Guid id, CancellationToken ct)
    {
        var d = await Visible(db, a, kind).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (d == null) return null;
        var company = await db.Companies.AsNoTracking().Where(c => c.Id == d.CompanyId).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).SingleAsync(ct);
        var revisions = db.IntegrationDefinitionRevisions.AsNoTracking().Where(r => r.DefinitionId == id);
        var history = await revisions.OrderByDescending(r => r.Revision).Take(50).Select(r => new DefinitionEventDto(r.Revision, r.VersionNo, r.State, r.ReasonCode, r.Reason, r.SavedAt, r.ActorId)).ToArrayAsync(ct);
        // The last text of every earlier version: a decided text stays readable after a new version is opened.
        var versions = await revisions.Where(r => r.VersionNo < d.VersionNo && !revisions.Any(n => n.VersionNo == r.VersionNo && n.Revision > r.Revision)).OrderByDescending(r => r.VersionNo).Take(20).ToArrayAsync(ct);
        var connector = kind == Connector ? d : await db.IntegrationDefinitions.AsNoTracking().SingleAsync(x => x.Id == d.ConnectorId, ct);
        var source = Content<ConnectorContent>(connector.ContentJson); var configured = AllowList(h, d.TenantId, [d.CompanyId]); var listed = Listed(h, connector, source);
        var (use, blockers) = await Use(h, db, d, connector, ct); var missing = await Missing(h, db, d, ct); var write = Writer(h, a, kind); var why = new string('x', 10);
        var named = history.Select(e => e.ActorId).ToHashSet(); if (kind == Connector && source.OwnerId is { } owner) named.Add(owner);
        // UAT5 T25: the reviewer of the current version sees no edit or submit action (the commands refuse it too).
        var reviewer = write && d.State == IntegrationPolicy.Returned && await ReviewedCurrentVersion(db, d, a.Id, ct);
        var head = new DefinitionHeadDto(d.Id, company, d.Code, d.VersionNo, d.Revision, d.Version, d.State, d.Hash, d.ApprovedVersionNo, use.State, use.Health, missing, blockers, history,
            [.. ManagementReviewEndpoints.People(h, a.TenantId).Where(p => named.Contains(p.Id))], write && !reviewer && IntegrationPolicy.Edit(d.State).ToState != null, write && !reviewer && IntegrationPolicy.Submit(d.State, missing).ToState != null,
            Approver(h, a, kind) && IntegrationPolicy.Decide(d.State, "RETURN", why, a.Id, RiskCommands.AuthorIds(d.AuthorsJson), d.SubmittedBy).ToState != null, write && IntegrationPolicy.Revise(d.State, why).ToState != null,
            write && IntegrationPolicy.Retire(d.State, why, await InUse(db, d, ct)).ToState != null, d.Provenance, d.SavedAt, IntegrationPolicy.SourceVersion);
        if (kind == Mapping)
        {
            var mapping = Content<MappingContent>(d.ContentJson);
            return new MappingDto(head, Named(connector), mapping, Target(mapping.TargetSchema), CanWrite(a, Mapping) || CanApprove(a, Mapping),
                [.. versions.Select(v => new MappingVersionDto(v.VersionNo, v.State, v.SavedAt, Content<MappingContent>(v.ContentJson)))]);
        }
        var security = CanWrite(a, Connector) || CanApprove(a, Connector);
        ConnectorContent Shown(ConnectorContent c) => security ? c : c with { EndpointPolicyCode = null, SecretRef = null };
        return new ConnectorDto(head, Shown(source), security && source.EndpointPolicyCode != null ? new(source.EndpointPolicyCode, d.Pin!, listed ? "LISTED" : "NOT_LISTED") : null, security ? "AVAILABLE" : "ACCESS_REQUIRED",
            configured, [.. versions.Select(v => new ConnectorVersionDto(v.VersionNo, v.State, v.SavedAt, Shown(Content<ConnectorContent>(v.ContentJson))))]);
    }
}
