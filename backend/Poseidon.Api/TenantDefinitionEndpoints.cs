using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantDefinitionCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Kind, [property: JsonRequired] string Code, uint? ExpectedVersion,
    [property: JsonRequired] TenantDefinitionContent Content)
{ public override string ToString() => nameof(TenantDefinitionCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantDefinitionDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Decision,
    [property: JsonRequired] string Reason, DateTimeOffset? EffectiveFrom);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DynamicFieldValuesCommand(uint? ExpectedVersion, [property: JsonRequired] Dictionary<string, string?> Values)
{ public override string ToString() => nameof(DynamicFieldValuesCommand); }

public sealed record TenantDefinitionDto(Guid Id, string Kind, string Code, long Revision, uint Version, string State, TenantDefinitionContent Content, string Hash, string[] Missing,
    DateTimeOffset SavedAt, string Provenance, DateTimeOffset? ApprovedAt, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo, bool InForce, string[] InUse,
    bool CanEdit, bool CanPublish, bool CanWithdraw);
public sealed record SystemListDto(string Code, string[] Codes);
// RecordAttributes: per record type the host attributes a field condition may test ("record.<key>", UAT4-FIELDS-ATTR-20261207).
// SeverityOutcomes/Severities: the closed codes of a SEVERITY_POLICY (UAT4-SEVERITY-POLICY-20261207).
public sealed record TenantDefinitionListDto(string Kind, TenantDefinitionDto[] Items, SystemListDto[] SystemLists, string[] RecordTypes, string[] FieldTypes, bool CanDraft, bool CanApprove,
    Dictionary<string, RecordAttribute[]> RecordAttributes, string[] Severities, string[] SeverityOutcomes);
public sealed record DynamicFieldOptionDto(string Code, string? Label, bool Active, string? LabelEn = null);
// Required is the declared (unconditional) flag; VisibleWhen/RequiredWhen are the declared conditions; State is the server evaluation of the stored values
// (UAT3-DYNFIELD-CONDITIONS-20261207). The client re-evaluates the same conditions live while the user types.
public sealed record DynamicFieldDto(string Key, string Label, string Type, bool Required, bool Active, string? Help, int Order, string? ListCode, bool SystemList, DynamicFieldOptionDto[] Options,
    DynamicFieldCondition? VisibleWhen, DynamicFieldCondition? RequiredWhen, DynamicFieldState State, string? LabelEn = null, string? HelpEn = null);
// Attributes: the stored host record's attributes the server evaluated the conditions with (UAT4-FIELDS-ATTR-20261207).
public sealed record DynamicFieldValuesDto(string RecordType, Guid RecordId, Guid VesselId, long? FieldSetRevision, DynamicFieldDto[] Fields, Dictionary<string, string?> Values,
    string[] Missing, uint? Version, long Revision, bool Editable, Dictionary<string, RecordAttributeValue> Attributes);

// A form that shows added fields. The host decides who reads and writes the record and in which states its draft is still open;
// the added fields never widen that. Extension pattern: add the record type to TenantDefinitionPolicy.RecordTypes, register its host here,
// render <DynamicFieldsSection recordType=...> in its form and add DynamicFieldGate.Missing to its submit missing list.
// Attributes: the text values of the record's registered attributes (DynamicFieldHostAttributes), read from the stored record by id.
internal sealed record DynamicFieldHost(Func<TrustedActor, Guid, bool> CanRead, Func<TrustedActor, Guid, bool> CanWrite,
    Func<PoseidonDbContext, Guid, Guid, CancellationToken, Task<string?>> State, Func<string, bool> Editable,
    Func<PoseidonDbContext, Guid, CancellationToken, Task<Dictionary<string, string?>>> Attributes);

internal static class DynamicFieldGate
{
    internal static readonly IReadOnlyDictionary<string, DynamicFieldHost> Hosts = new Dictionary<string, DynamicFieldHost>
    {
        [TenantDefinitionPolicy.Moc] = new((a, _) => MocEndpoints.CanRead(a), MocEndpoints.CanWrite,
            (db, vessel, id, ct) => db.MocRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.Id == id).Select(r => r.State).SingleOrDefaultAsync(ct), MocPolicy.Editable,
            MocAttributes),
    };

    // 50.01 §14 MocDraft: the change type and the temporary flag; an unanswered one stays null (UNKNOWN for a comparison), never "no".
    private static async Task<Dictionary<string, string?>> MocAttributes(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var json = await db.MocRecords.AsNoTracking().Where(r => r.Id == id).Select(r => r.ContentJson).SingleOrDefaultAsync(ct);
        var c = json == null ? null : JsonSerializer.Deserialize<MocContent>(json, RiskCommands.Json);
        return new(StringComparer.Ordinal) { ["type"] = c?.Type, ["temporary"] = c?.Temporary is { } t ? (t ? "true" : "false") : null };
    }

    internal static async Task<Dictionary<string, RecordAttributeValue>> Attributes(PoseidonDbContext db, string recordType, Guid recordId, CancellationToken ct) =>
        Hosts.TryGetValue(recordType, out var host) ? DynamicFieldHostAttributes.Values(recordType, await host.Attributes(db, recordId, ct)) : [];

    internal static Task<TenantDefinition?> InForce(PoseidonDbContext db, string kind, string code, DateTimeOffset at, CancellationToken ct) =>
        db.TenantDefinitions.AsNoTracking().Where(d => d.Kind == kind && d.Code == code && (d.State == TenantDefinitionPolicy.Published || d.State == TenantDefinitionPolicy.Superseded) &&
            d.EffectiveFrom <= at && (d.EffectiveTo == null || d.EffectiveTo > at)).OrderByDescending(d => d.Revision).FirstOrDefaultAsync(ct);
    internal static TenantDefinitionContent Content(TenantDefinition d) => JsonSerializer.Deserialize<TenantDefinitionContent>(d.ContentJson, RiskCommands.Json) ?? throw new InvalidDataException("definition_unavailable");
    internal static Dictionary<string, string?> Values(string json) => JsonSerializer.Deserialize<Dictionary<string, string?>>(json, RiskCommands.Json) ?? [];

    // The added required fields a host submission still lacks ("extra_field:<key>"). No field set in force: nothing is required.
    internal static async Task<string[]> Missing(PoseidonDbContext db, string recordType, Guid recordId, DateTimeOffset at, CancellationToken ct)
    {
        if (await InForce(db, TenantDefinitionPolicy.FieldSet, recordType, at, ct) is not { } set) return [];
        var stored = await db.DynamicFieldValues.AsNoTracking().Where(v => v.RecordType == recordType && v.RecordId == recordId).Select(v => v.ValuesJson).SingleOrDefaultAsync(ct);
        return TenantDefinitionPolicy.MissingValues(Content(set).Fields, stored == null ? new Dictionary<string, string?>() : Values(stored), await Attributes(db, recordType, recordId, ct));
    }

    // Options of one lookup field: the tenant list in force, or a read-only product list (labels are product text, localized by the client).
    internal static async Task<DynamicFieldOptionDto[]> Options(PoseidonDbContext db, DynamicFieldDefinition f, DateTimeOffset at, CancellationToken ct)
    {
        if (f.Type != TenantDefinitionPolicy.Lookup || f.ListCode == null) return [];
        if (TenantDefinitionPolicy.SystemLists.TryGetValue(f.ListCode, out var system)) return [.. system.Select(c => new DynamicFieldOptionDto(c, null, true))];
        return await InForce(db, TenantDefinitionPolicy.LookupList, f.ListCode, at, ct) is { } list
            ? [.. Content(list).Items.OrderBy(i => i.Order).ThenBy(i => i.Code, StringComparer.Ordinal).Select(i => new DynamicFieldOptionDto(i.Code, i.Label, i.Active, i.LabelEn))] : [];
    }

    // Known codes (active or not) of the lists that lookup fields of a field set use: a product list or the published tenant list. An unpublished list is absent.
    internal static async Task<Dictionary<string, IReadOnlyCollection<string>>> ListCodes(PoseidonDbContext db, TenantDefinitionContent c, CancellationToken ct)
    {
        var codes = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.Ordinal);
        foreach (var list in c.Fields.Where(f => f?.Type == TenantDefinitionPolicy.Lookup && f.ListCode != null).Select(f => f.ListCode!).Distinct(StringComparer.Ordinal))
        {
            if (TenantDefinitionPolicy.SystemLists.TryGetValue(list, out var system)) { codes[list] = system; continue; }
            var published = await db.TenantDefinitions.AsNoTracking().Where(d => d.Kind == TenantDefinitionPolicy.LookupList && d.Code == list && d.State == TenantDefinitionPolicy.Published)
                .Select(d => d.ContentJson).SingleOrDefaultAsync(ct);
            if (published != null) codes[list] = (JsonSerializer.Deserialize<TenantDefinitionContent>(published, RiskCommands.Json)?.Items ?? []).Select(i => i.Code).ToHashSet(StringComparer.Ordinal);
        }
        return codes;
    }
}

// v6 system-lookups and dynamic-fields (Parametreler design: "Formlara kod yazmadan alan ekleyin" and "Kayıtlarda kullanılan bir kod silinemez,
// yalnız pasif yapılır"). Tenant configuration with the rights of the parameter register: config.draft prepares, config.approve of another person publishes.
public static class TenantDefinitionEndpoints
{
    private const string Read = "TenantDefinitionRead", Command = "TenantDefinitionCommand", ValuesRead = "DynamicFieldValuesRead", ValuesCommand = "DynamicFieldValuesCommand";
    private const int Limit = 300;
    private static bool CanDraft(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, TenantDefinitionPolicy.DraftPermission) && CertificateRenewalEndpoints.Human(h, a!);
    private static bool CanApprove(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, TenantDefinitionPolicy.ApprovePermission) && CertificateRenewalEndpoints.Human(h, a!);
    internal static bool CanRead(TrustedActor? a) => ParameterEndpoints.Can(a, TenantDefinitionPolicy.ReadPermission);

    public static void MapTenantDefinitions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tenant-definitions").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("TenantDefinitionList").Produces<TenantDefinitionListDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<TenantDefinitionCommand>(h, db, "TenantDefinitionSave", Command, false, null, null, (a, _) => CanDraft(h, a), c => c.Id, Save, Fresh(h)))
            .WithName("TenantDefinitionSave").Accepts<TenantDefinitionCommand>("application/json").Produces<TenantDefinitionDto>();
        g.MapPost("/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<TenantDefinitionDecisionCommand>(h, db, "TenantDefinitionDecide", Command, false, id, null,
                (a, _) => CanApprove(h, a), _ => id, c => Decide(c, h), Fresh(h)))
            .WithName("TenantDefinitionDecide").Accepts<TenantDefinitionDecisionCommand>("application/json").Produces<TenantDefinitionDto>().Produces<RiskFailure>(422);
        var v = app.MapGroup("/api/v1/dynamic-field-values").RequireAuthorization("DirectoryRead");
        v.MapGet("/{recordType}/{id:guid}", (string recordType, Guid id, HttpContext h, PoseidonDbContext db) => ReadValues(recordType, id, h, db))
            .WithName("DynamicFieldValuesRead").Produces<DynamicFieldValuesDto>();
        v.MapPut("/{recordType}/{id:guid}", (string recordType, Guid id, HttpContext h, PoseidonDbContext db) => !DynamicFieldGate.Hosts.TryGetValue(recordType, out var host)
                ? RiskCommands.Fail(h, ValuesCommand, 404, "resource_not_found", id)
                : RiskCommands.Run<DynamicFieldValuesCommand>(h, db, "DynamicFieldValuesSave", ValuesCommand, true, id, null, (a, vessel) => host.CanWrite(a, vessel!.Value), _ => id,
                    c => SaveValues(c, recordType, host), FreshValues(h, recordType, host)))
            .WithName("DynamicFieldValuesSave").Accepts<DynamicFieldValuesCommand>("application/json").Produces<DynamicFieldValuesDto>();
    }

    private static string Hash(TenantDefinition r) => RegisterStorage.Hash(JsonSerializer.Serialize(new { r.Id, r.Kind, r.Code, r.Revision, content = r.ContentJson }, RiskCommands.Json));

    // Codes of a list (LOOKUP_LIST) or keys of a record type (FIELD_SET) that stored records use.
    private static async Task<string[]> Used(PoseidonDbContext db, string kind, string code, CancellationToken ct) => kind == TenantDefinitionPolicy.LookupList
        ? await db.DynamicFieldUses.AsNoTracking().Where(u => u.ListCode == code && u.ItemCode != null).Select(u => u.ItemCode!).Distinct().ToArrayAsync(ct)
        : await db.DynamicFieldUses.AsNoTracking().Where(u => u.RecordType == code).Select(u => u.FieldKey).Distinct().ToArrayAsync(ct);
    private static Task<TenantDefinition?> Published(PoseidonDbContext db, string kind, string code, CancellationToken ct) =>
        db.TenantDefinitions.AsNoTracking().SingleOrDefaultAsync(r => r.Kind == kind && r.Code == code && r.State == TenantDefinitionPolicy.Published, ct);

    // A field set may only point to a list that is published (or is a product list) when it is published itself.
    private static async Task<string[]> Missing(PoseidonDbContext db, TenantDefinition r, TenantDefinitionContent c, CancellationToken ct)
    {
        var publishedBefore = r.Kind == TenantDefinitionPolicy.LookupList && TenantDefinitionPolicy.Deactivated(c) && await db.TenantDefinitions.AsNoTracking()
            .AnyAsync(d => d.Kind == r.Kind && d.Code == r.Code && (d.State == TenantDefinitionPolicy.Published || d.State == TenantDefinitionPolicy.Superseded), ct);
        var missing = TenantDefinitionPolicy.Missing(r.Kind, c, publishedBefore).ToList();
        // UXF-07: a passive list cannot feed an active field of a published form; that field is made inactive first.
        if (publishedBefore)
            foreach (var set in await db.TenantDefinitions.AsNoTracking().Where(d => d.Kind == TenantDefinitionPolicy.FieldSet && d.State == TenantDefinitionPolicy.Published).ToListAsync(ct))
                foreach (var field in DynamicFieldGate.Content(set).Fields.Where(f => f.Active && f.ListCode == r.Code))
                    missing.Add($"field:{set.Code}.{field.Key}");
        if (r.Kind == TenantDefinitionPolicy.FieldSet)
            foreach (var list in c.Fields.Where(f => f.Active && f.ListCode != null && !TenantDefinitionPolicy.SystemLists.ContainsKey(f.ListCode)).Select(f => f.ListCode!).Distinct())
                if (!await db.TenantDefinitions.AsNoTracking().AnyAsync(d => d.Kind == TenantDefinitionPolicy.LookupList && d.Code == list && d.State == TenantDefinitionPolicy.Published, ct))
                    missing.Add("list:" + list);
        if (r.Kind == TenantDefinitionPolicy.FieldSet)
        {
            // A condition compares lookup codes that the published list must hold at publication (UAT3-DYNFIELD-CONDITIONS-20261207).
            var codes = await DynamicFieldGate.ListCodes(db, c, ct);
            foreach (var path in DynamicFieldConditions.ValueErrors(c.Fields, l => codes.GetValueOrDefault(l), true).Keys)
                missing.Add("condition:" + c.Fields[int.Parse(path[7..path.IndexOf(']')], System.Globalization.CultureInfo.InvariantCulture)].Key);
        }
        return [.. missing.Distinct(StringComparer.Ordinal)];
    }

    private static async Task<RiskOutcome> Save(RiskContext<TenantDefinitionCommand> c)
    {
        var cmd = c.Command;
        if (cmd.Id == Guid.Empty || !TenantDefinitionPolicy.Kinds.Contains(cmd.Kind)) return RiskOutcome.Fail(400, "invalid_request");
        if (!TenantDefinitionPolicy.ValidCode(cmd.Kind, cmd.Code)) return RiskOutcome.Invalid(new() { ["code"] = ["invalid_code"] });
        if (TenantDefinitionPolicy.DraftErrors(cmd.Kind, cmd.Content, cmd.Code) is { Count: > 0 } errors) return RiskOutcome.Invalid(errors);
        if (cmd.Kind == TenantDefinitionPolicy.FieldSet && await DynamicFieldGate.ListCodes(c.Db, cmd.Content, c.Ct) is var listCodes &&
            DynamicFieldConditions.ValueErrors(cmd.Content.Fields, l => listCodes.GetValueOrDefault(l), false) is { Count: > 0 } valueErrors) return RiskOutcome.Invalid(valueErrors);
        var published = await Published(c.Db, cmd.Kind, cmd.Code, c.Ct);
        var used = await Used(c.Db, cmd.Kind, cmd.Code, c.Ct);
        if (TenantDefinitionPolicy.ChangeErrors(cmd.Kind, cmd.Content, published == null ? null : DynamicFieldGate.Content(published), used.Contains) is { Count: > 0 } changes)
            return RiskOutcome.Invalid(changes, 409, changes.Values.SelectMany(x => x).First());
        var row = await c.Db.TenantDefinitions.SingleOrDefaultAsync(r => r.Id == cmd.Id, c.Ct);
        if (row == null ? cmd.ExpectedVersion != null : row.Kind != cmd.Kind || row.Code != cmd.Code || row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row != null && row.State != TenantDefinitionPolicy.Draft) return RiskOutcome.Fail(409, "invalid_state");
        if (row == null)
        {
            if (await c.Db.TenantDefinitions.AnyAsync(r => r.Kind == cmd.Kind && r.Code == cmd.Code && r.State == TenantDefinitionPolicy.Draft, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            row = new() { TenantId = c.Actor.TenantId, Id = cmd.Id, Kind = cmd.Kind, Code = cmd.Code,
                Revision = (await c.Db.TenantDefinitions.Where(r => r.Kind == cmd.Kind && r.Code == cmd.Code).MaxAsync(r => (long?)r.Revision, c.Ct) ?? 0) + 1 };
            // Whoever wrote an earlier revision does not publish a later one that may repeat the same content.
            var earlier = await c.Db.TenantDefinitions.AsNoTracking().Where(r => r.Kind == cmd.Kind && r.Code == cmd.Code).Select(r => r.AuthorsJson).ToArrayAsync(c.Ct);
            row.AuthorsJson = JsonSerializer.Serialize(earlier.SelectMany(RiskCommands.AuthorIds).Distinct().Order().ToArray(), RiskCommands.Json);
            c.Db.TenantDefinitions.Add(row);
        }
        row.ContentJson = JsonSerializer.Serialize(cmd.Content, RiskCommands.Json); row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        row.Hash = Hash(row); row.ActorId = c.Actor.Id; row.SavedAt = c.Now; row.Provenance = "UserDeclaredUnverified";
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<RiskOutcome> Decide(RiskContext<TenantDefinitionDecisionCommand> c, HttpContext h)
    {
        var cmd = c.Command; var row = await c.Db.TenantDefinitions.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion || row.Hash != cmd.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        var content = DynamicFieldGate.Content(row); var missing = await Missing(c.Db, row, content, c.Ct);
        var from = cmd.EffectiveFrom?.ToUniversalTime() ?? c.Now;
        // SYSADMIN-02: the tenant may let its system administrator publish its own definition (SystemAdministratorSelfApproval).
        var authors = RiskCommands.AuthorIds(row.AuthorsJson);
        var self = cmd.Decision == "PUBLISH" && !TenantDefinitionPolicy.SecondPersonOnly(row.Kind) && authors.Contains(c.Actor.Id) && await SystemAdministration.SelfApprovalAsync(h, c.Db, c.Actor, c.Ct);
        if (TenantDefinitionPolicy.Decide(row.State, cmd.Decision, cmd.Reason, c.Actor.Id, await PersonAccounts.Own(c.Db, c.Actor.Id, authors, c.Ct), missing, cmd.EffectiveFrom, c.Now, self) is { } failure)
            return RiskOutcome.Fail(failure switch { "invalid_request" => 400, "separation_of_duties" => 403, "definition_incomplete" => 422, _ => 409 }, failure, failure == "definition_incomplete" ? missing : null);
        // NP-01 QA5: the severity policy that RELEASE reads compares persons both ways: publisher and every author linked to persons (PersonAccounts.Distinct).
        if (cmd.Decision == "PUBLISH" && TenantDefinitionPolicy.SecondPersonOnly(row.Kind) && await PersonAccounts.Distinct(c.Db, c.Actor.Id, [.. authors.Select(x => (Guid?)x)], c.Ct) is { } distinct)
            return RiskOutcome.Fail(PersonAccounts.Status(distinct), distinct == PersonAccounts.SamePerson ? "separation_of_duties" : distinct);
        if (cmd.Decision == "WITHDRAW") { row.State = TenantDefinitionPolicy.Withdrawn; row.EndedBy = c.Actor.Id; row.EndedAt = c.Now; row.EndReason = cmd.Reason; }
        else
        {
            var before = await c.Db.TenantDefinitions.SingleOrDefaultAsync(r => r.Kind == row.Kind && r.Code == row.Code && r.State == TenantDefinitionPolicy.Published, c.Ct);
            // A record may have started to use a code since the draft was saved: the same rule is checked again at publication.
            var used = await Used(c.Db, row.Kind, row.Code, c.Ct);
            if (TenantDefinitionPolicy.ChangeErrors(row.Kind, content, before == null ? null : DynamicFieldGate.Content(before), used.Contains) is { Count: > 0 } changes)
                return RiskOutcome.Invalid(changes, 409, changes.Values.SelectMany(x => x).First());
            if (before != null)
            {
                if (before.EffectiveFrom > from) return RiskOutcome.Fail(400, "invalid_request");
                before.State = TenantDefinitionPolicy.Superseded; before.EndedBy = c.Actor.Id; before.EndedAt = c.Now; before.EndReason = cmd.Reason; before.EffectiveTo = from;
                await c.Db.SaveChangesAsync(c.Ct);
            }
            row.State = TenantDefinitionPolicy.Published; row.ApprovedBy = c.Actor.Id; row.ApprovedAt = c.Now; row.ApprovalReason = cmd.Reason; row.EffectiveFrom = from;
            row.SelfApproved = self;
            if (self) SystemAdministration.MarkSelfApproved(h);
        }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // self: SystemAdministration.SelfApprovalAsync for this request (SYSADMIN-02).
    private static TenantDefinitionDto Dto(HttpContext h, TrustedActor a, TenantDefinition r, string[] missing, string[] used, DateTimeOffset now, bool self)
    {
        var content = DynamicFieldGate.Content(r); var authors = RiskCommands.AuthorIds(r.AuthorsJson); var reason = new string('x', 10); var approve = CanApprove(h, a);
        return new(r.Id, r.Kind, r.Code, r.Revision, r.Version, r.State, content, r.Hash, r.State == TenantDefinitionPolicy.Draft ? missing : [], r.SavedAt, r.Provenance, r.ApprovedAt,
            r.EffectiveFrom, r.EffectiveTo, TenantDefinitionPolicy.InForce(r.State, r.EffectiveFrom, r.EffectiveTo, now), used,
            r.State == TenantDefinitionPolicy.Draft && CanDraft(h, a),
            approve && TenantDefinitionPolicy.Decide(r.State, "PUBLISH", reason, a.Id, authors, missing, null, now, self && !TenantDefinitionPolicy.SecondPersonOnly(r.Kind)) == null,
            approve && TenantDefinitionPolicy.Decide(r.State, "WITHDRAW", reason, a.Id, authors, missing, null, now) == null);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, _, id, ct) =>
    {
        if (await db.TenantDefinitions.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) is not { } row) return null;
        return Dto(h, a, row, await Missing(db, row, DynamicFieldGate.Content(row), ct), await Used(db, row.Kind, row.Code, ct), RiskCommands.Now(h),
            await SystemAdministration.SelfApprovalAsync(h, db, a, ct));
    };

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var kind = h.Request.Query["kind"].ToString();
        if (!RiskCommands.Query(h, false, out _, ["kind"]) || !TenantDefinitionPolicy.Kinds.Contains(kind)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        var rows = await db.TenantDefinitions.AsNoTracking().Where(r => r.Kind == kind && r.State != TenantDefinitionPolicy.Withdrawn)
            .OrderBy(r => r.Code).ThenByDescending(r => r.Revision).Take(Limit).ToArrayAsync(ct);
        var uses = kind == TenantDefinitionPolicy.LookupList
            ? (await db.DynamicFieldUses.AsNoTracking().Where(u => u.ListCode != null && u.ItemCode != null).Select(u => new { Code = u.ListCode!, Item = u.ItemCode! }).Distinct().ToArrayAsync(ct))
                .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(y => y.Item).Order(StringComparer.Ordinal).ToArray())
            : (await db.DynamicFieldUses.AsNoTracking().Select(u => new { Code = u.RecordType, Item = u.FieldKey }).Distinct().ToArrayAsync(ct))
                .GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(y => y.Item).Order(StringComparer.Ordinal).ToArray());
        var items = new List<TenantDefinitionDto>();
        var self = await SystemAdministration.SelfApprovalAsync(h, db, a, ct);
        foreach (var r in rows) items.Add(Dto(h, a, r, r.State == TenantDefinitionPolicy.Draft ? await Missing(db, r, DynamicFieldGate.Content(r), ct) : [], uses.GetValueOrDefault(r.Code) ?? [], now, self));
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new TenantDefinitionListDto(kind, [.. items], [.. TenantDefinitionPolicy.SystemLists.Select(x => new SystemListDto(x.Key, x.Value))],
            kind == TenantDefinitionPolicy.SeverityPolicy ? [SafetyEventSeverityPolicy.Code] : TenantDefinitionPolicy.RecordTypes, TenantDefinitionPolicy.FieldTypes, CanDraft(h, a), CanApprove(h, a),
            TenantDefinitionPolicy.RecordTypes.ToDictionary(t => t, t => DynamicFieldHostAttributes.ByRecordType.GetValueOrDefault(t) ?? [], StringComparer.Ordinal),
            SafetyEventSeverityPolicy.Severities, SafetyEventSeverityPolicy.Outcomes), RiskCommands.Json);
    }

    // ---- Values of one host record ----------------------------------------------------------------------------------------
    private static async Task<DynamicFieldValuesDto?> Describe(PoseidonDbContext db, TrustedActor a, string recordType, DynamicFieldHost host, Guid vessel, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        if (await host.State(db, vessel, id, ct) is not { } state) return null;
        var set = await DynamicFieldGate.InForce(db, TenantDefinitionPolicy.FieldSet, recordType, now, ct);
        var row = await db.DynamicFieldValues.AsNoTracking().SingleOrDefaultAsync(v => v.RecordType == recordType && v.RecordId == id && v.VesselId == vessel, ct);
        var values = row == null ? new Dictionary<string, string?>() : DynamicFieldGate.Values(row.ValuesJson);
        var definitions = set == null ? [] : DynamicFieldGate.Content(set).Fields.OrderBy(f => f.Order).ThenBy(f => f.Key, StringComparer.Ordinal).ToArray();
        var attributes = await DynamicFieldGate.Attributes(db, recordType, id, ct);
        var fields = new List<DynamicFieldDto>(); var states = DynamicFieldConditions.Evaluate(definitions, values, attributes);
        // An inactive field stays visible only on a record that already holds a value for it. A field hidden by its condition is still described (the client
        // shows it as soon as its condition holds) and a value it holds is kept and flagged (State.HiddenValue), never silently dropped.
        foreach (var f in definitions.Where(f => f.Active || values.GetValueOrDefault(f.Key) != null))
            fields.Add(new(f.Key, f.Label, f.Type, f.Required, f.Active, f.Help, f.Order, f.ListCode, f.ListCode != null && TenantDefinitionPolicy.SystemLists.ContainsKey(f.ListCode),
                await DynamicFieldGate.Options(db, f, now, ct), f.VisibleWhen, f.RequiredWhen, states[f.Key], f.LabelEn, f.HelpEn));
        return new(recordType, id, vessel, set?.Revision, [.. fields], values.Where(v => fields.Any(f => f.Key == v.Key)).ToDictionary(v => v.Key, v => v.Value),
            TenantDefinitionPolicy.MissingValues(definitions, values, attributes), row?.Version, row?.Revision ?? 0, host.Editable(state) && host.CanWrite(a, vessel) && set != null, attributes);
    }

    private static async Task<IResult> ReadValues(string recordType, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!DynamicFieldGate.Hosts.TryGetValue(recordType, out var host)) return await RiskCommands.Fail(h, ValuesRead, 404, "resource_not_found", id);
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, ValuesRead, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId || !host.CanRead(a, vessel)) return await RiskCommands.Fail(h, ValuesRead, 403, "permission_denied", id);
        if (!await RiskCommands.Vessels(db, a, vessel).AnyAsync(h.RequestAborted)) return await RiskCommands.Fail(h, ValuesRead, 404, "resource_not_found", id);
        var dto = await Describe(db, a, recordType, host, vessel, id, RiskCommands.Now(h), h.RequestAborted);
        if (dto == null) return await RiskCommands.Fail(h, ValuesRead, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, ValuesRead, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshValues(HttpContext h, string recordType, DynamicFieldHost host) =>
        async (db, a, vessel, id, ct) => await Describe(db, a, recordType, host, vessel!.Value, id, RiskCommands.Now(h), ct);

    private static async Task<RiskOutcome> SaveValues(RiskContext<DynamicFieldValuesCommand> c, string recordType, DynamicFieldHost host)
    {
        var vessel = c.Vessel!.Value; var id = c.RouteId!.Value;
        if (await host.State(c.Db, vessel, id, c.Ct) is not { } state) return RiskOutcome.Fail(404, "resource_not_found");
        if (!host.Editable(state)) return RiskOutcome.Fail(409, "invalid_state");
        if (await DynamicFieldGate.InForce(c.Db, TenantDefinitionPolicy.FieldSet, recordType, c.Now, c.Ct) is not { } set) return RiskOutcome.Fail(409, "invalid_state");
        var row = await c.Db.DynamicFieldValues.SingleOrDefaultAsync(v => v.RecordType == recordType && v.RecordId == id, c.Ct);
        if (row == null ? c.Command.ExpectedVersion != null : row.VesselId != vessel || row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var stored = row == null ? new Dictionary<string, string?>() : DynamicFieldGate.Values(row.ValuesJson);
        var fields = DynamicFieldGate.Content(set).Fields.ToDictionary(f => f.Key, StringComparer.Ordinal);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var next = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, raw) in c.Command.Values)
        {
            var value = raw?.Trim() is { Length: > 0 } trimmed ? trimmed : null;
            if (!fields.TryGetValue(key, out var field)) { errors[$"values.{key}"] = ["unknown_field"]; continue; }
            // An inactive field keeps the value it already had; nobody enters a new one.
            if (!field.Active && value != stored.GetValueOrDefault(key)) { errors[$"values.{key}"] = ["field_inactive"]; continue; }
            var options = await DynamicFieldGate.Options(c.Db, field, c.Now, c.Ct);
            var keep = stored.GetValueOrDefault(key) == value ? new[] { value! } : null;
            if (TenantDefinitionPolicy.ValueError(field, value, [.. options.Where(o => o.Active).Select(o => o.Code)], keep) is { } error) { errors[$"values.{key}"] = [error]; continue; }
            if (value != null) next[key] = value;
        }
        // A field that the command leaves out keeps its stored value.
        foreach (var (key, value) in stored) if (!c.Command.Values.ContainsKey(key) && value != null && fields.ContainsKey(key)) next[key] = value;
        // A field hidden by its condition (for the values after this save) takes no new value; its stored value is kept or explicitly cleared.
        var states = DynamicFieldConditions.Evaluate(fields.Values, next, await DynamicFieldGate.Attributes(c.Db, recordType, id, c.Ct));
        foreach (var key in c.Command.Values.Keys.Where(k => !errors.ContainsKey($"values.{k}") && fields.ContainsKey(k)))
            if (!states[key].Visible && next.GetValueOrDefault(key) is { } value && value != stored.GetValueOrDefault(key)) errors[$"values.{key}"] = ["field_hidden"];
        if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        if (row == null)
        {
            row = new() { TenantId = c.Actor.TenantId, RecordType = recordType, RecordId = id, VesselId = vessel, Revision = 1 };
            c.Db.DynamicFieldValues.Add(row);
        }
        else row.Revision++;
        row.ValuesJson = JsonSerializer.Serialize(next, RiskCommands.Json); row.FieldSetRevision = set.Revision; row.SavedBy = c.Actor.Id; row.SavedAt = c.Now;
        await c.Db.SaveChangesAsync(c.Ct);
        var uses = await c.Db.DynamicFieldUses.Where(u => u.RecordType == recordType && u.RecordId == id).ToArrayAsync(c.Ct);
        c.Db.DynamicFieldUses.RemoveRange(uses);
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.DynamicFieldUses.AddRange(next.Select(v => new DynamicFieldUse { TenantId = row.TenantId, RecordType = recordType, RecordId = id, FieldKey = v.Key, VesselId = vessel,
            ListCode = fields[v.Key].Type == TenantDefinitionPolicy.Lookup ? fields[v.Key].ListCode : null, ItemCode = fields[v.Key].Type == TenantDefinitionPolicy.Lookup ? v.Value : null }));
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(id, row.Revision);
    }
}
