using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-08 public read API keys (/app/api-keys). An integration administrator (connector write right, human membership) issues a key for a company
// system: a name, optionally one company, read scopes and a number of days within the operator limit (PublicApi:MaxKeyDays). The full key is in the
// answer to the issue only; a replay of the same request returns the record without it. Revoking needs a reason and is final. Every grid read,
// issue and revoke is security-audited; issue and revoke are S1 critical writes through RiskCommands (CSRF, Idempotency-Key, SERIALIZABLE).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApiKeyIssueCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Name, Guid? CompanyId, [property: JsonRequired] string[] Scopes, [property: JsonRequired] int Days)
{ public override string ToString() => nameof(ApiKeyIssueCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApiKeyRevokeCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(ApiKeyRevokeCommand); }
// KeyPrefix: "psk.…" with the six-character hint of the secret, enough to recognise a key, never enough to use it. Secret: only in the issue answer.
public sealed record ApiKeyDto(Guid Id, string Name, Guid? CompanyId, string? CompanyName, string KeyPrefix, string[] Scopes, string State, Guid CreatedBy, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, Guid? RevokedBy, DateTimeOffset? RevokedAt, string? RevokeReason, long Revision, uint Version, bool CanRevoke, string? Secret);
public sealed record ApiKeysDto(string SchemaVersion, ApiKeyDto[] Items, int Total, int Page, int PageSize, bool CanManage, string[] Scopes, int MaxDays, int RateLimitPerMinute);
public sealed record ErpTemplatesDto(string SchemaVersion, ErpTemplate[] Templates);

// Operator limits of the public read API (technical guards, not product quotas): the longest key life and requests per key and minute.
public sealed class PublicApiSettings
{
    public int MaxKeyDays { get; set; } = 90;
    public int RequestsPerMinute { get; set; } = 60;
    public void Validate()
    {
        if (MaxKeyDays is < 1 or > 730) throw new InvalidOperationException("PublicApi:MaxKeyDays must be between 1 and 730.");
        if (RequestsPerMinute is < 1 or > 6000) throw new InvalidOperationException("PublicApi:RequestsPerMinute must be between 1 and 6000.");
    }
}

public static class PublicApiKeyEndpoints
{
    private const string Read = "ApiKeyRead", Command = "ApiKeyCommand", TemplateRead = "ErpTemplateRead";

    public static void MapPublicApiKeys(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/integration/api-keys").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("ApiKeyList").Produces<ApiKeysDto>().Produces(400).Produces(401).Produces(403);
        g.MapGet("/{id:guid}", Get).WithName("ApiKeyRead").Produces<ApiKeyDto>().Produces(401).Produces(403).Produces(404);
        g.MapPost("", (HttpContext h, PoseidonDbContext db) =>
        {
            string? issued = null;
            return RiskCommands.Run<ApiKeyIssueCommand>(h, db, "ApiKeyIssue", Command, false, null, null, (a, _) => Manages(h, a), c => c.Id,
                async c => { var (outcome, token) = await Issue(h, c); issued = token; return outcome; },
                async (d, a, _, key, ct) => await d.PublicApiKeys.AsNoTracking().SingleOrDefaultAsync(k => k.Id == key, ct) is { } row ? (await Describe(h, d, a, [row], ct))[0] with { Secret = issued } : null);
        }).WithName("ApiKeyIssue").WithDescription("Issue a read-only API key (integration administrator). The key is returned once, in this answer; only the SHA-256 hash of its secret is kept. " +
            "Use it as 'Authorization: Bearer <key>' on GET /api/v1/public/*.").Accepts<ApiKeyIssueCommand>("application/json").Produces<ApiKeyDto>();
        g.MapPost("/{id:guid}/revoke", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ApiKeyRevokeCommand>(h, db, "ApiKeyRevoke", Command, false, id, null, (a, _) => Manages(h, a), _ => id, Revoke,
            async (d, a, _, key, ct) => await d.PublicApiKeys.AsNoTracking().SingleOrDefaultAsync(k => k.Id == key, ct) is { } row ? (await Describe(h, d, a, [row], ct))[0] : null))
            .WithName("ApiKeyRevoke").WithDescription("Revoke a key with a reason (final; the key stops working at once).").Accepts<ApiKeyRevokeCommand>("application/json").Produces<ApiKeyDto>();
        app.MapGet("/api/v1/integration/erp-templates", (HttpContext h, CancellationToken _) => Templates(h)).RequireAuthorization("DirectoryRead").WithName("ErpTemplateList")
            .WithDescription("NP-08 ERP field mapping templates (SAP S/4HANA, Dynamics 365 Business Central, Logo). Starting points from public vendor references; always NOT_VERIFIED.")
            .Produces<ErpTemplatesDto>().Produces(401).Produces(403);
    }

    internal static bool Reads(TrustedActor? a) => IntegrationProfileEndpoints.CanRead(a);
    internal static bool MayGrant(TrustedActor a, string scope) => a.CanRead && (a.TenantWideRead || a.TenantWideManage) && scope switch
    {
        PublicApiPolicy.VesselsRead => true,
        PublicApiPolicy.PurchaseOrdersRead => a.Permissions.Contains(PurchasePolicy.ReadPermission) && a.Permissions.Contains(PurchasePolicy.PricePermission),
        _ => false,
    };
    internal static bool Manages(HttpContext h, TrustedActor a) => a.HasWriteAttribution && IntegrationProfileEndpoints.CanManage(h, a);
    // With an active company in the session only that company's keys (and the tenant-wide keys it cannot see into) are shown: company keys only.
    private static IQueryable<PublicApiKey> Visible(PoseidonDbContext db, TrustedActor a) =>
        a.ActiveCompanyId is { } company ? db.PublicApiKeys.Where(k => k.CompanyId == company) : db.PublicApiKeys;

    private static async Task<ApiKeyDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, PublicApiKey[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.CompanyId).OfType<Guid>().Distinct().ToArray();
        var companies = ids.Length == 0 ? new Dictionary<Guid, string>() : await db.Companies.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
        var now = RiskCommands.Now(h); var manage = Manages(h, a);
        return [.. rows.Select(k =>
        {
            var state = PublicApiPolicy.State(k.ExpiresAt, k.RevokedAt, now);
            return new ApiKeyDto(k.Id, k.Name, k.CompanyId, k.CompanyId is { } c ? companies.GetValueOrDefault(c) : null, $"{PublicApiPolicy.TokenPrefix}.…{k.Hint}", JsonSerializer.Deserialize<string[]>(k.ScopesJson) ?? [],
                state, k.CreatedBy, k.CreatedAt, k.ExpiresAt, k.RevokedBy, k.RevokedAt, k.RevokeReason, k.Revision, k.Version, manage && state == PublicApiPolicy.Active, null);
        })];
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db, PublicApiSettings settings)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _, SupplyPage.Keys) || SupplyPage.Read(h.Request.Query) is not { } page) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        if (page.State != null && !PublicApiPolicy.States.Contains(page.State)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var now = RiskCommands.Now(h);
        var found = Visible(db, a).AsNoTracking().Where(k => (page.State == null || page.State == PublicApiPolicy.Active && k.RevokedAt == null && k.ExpiresAt > now ||
            page.State == PublicApiPolicy.Revoked && k.RevokedAt != null || page.State == PublicApiPolicy.Expired && k.RevokedAt == null && k.ExpiresAt <= now) &&
            (page.Q == "" || k.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || k.Hint.ToUpper().Contains(page.Q)));
        var rows = await page.Slice(page.Order(found, new() { ["createdAt"] = k => k.CreatedAt, ["expiresAt"] = k => k.ExpiresAt, ["name"] = k => k.Name }, "createdAt", true).ThenBy(k => k.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new ApiKeysDto("api-keys.v1", await Describe(h, db, a, rows, ct), await found.CountAsync(ct), page.Page, page.Size, Manages(h, a),
            PublicApiPolicy.Scopes, settings.MaxKeyDays, settings.RequestsPerMinute));
    }

    private static async Task<IResult> Get(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, Read, 400, "invalid_query", id);
        var a = RiskCommands.Actor(h); if (!Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied", id);
        var row = await Visible(db, a).AsNoTracking().SingleOrDefaultAsync(k => k.Id == id, h.RequestAborted);
        if (row == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        return await SupplyAccess.Ok(h, Read, (await Describe(h, db, a, [row], h.RequestAborted))[0], id);
    }

    private static async Task<IResult> Templates(HttpContext h)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, TemplateRead, 400, "invalid_query");
        if (!Reads(RiskCommands.Actor(h))) return await RiskCommands.Fail(h, TemplateRead, 403, "permission_denied");
        return await SupplyAccess.Ok(h, TemplateRead, new ErpTemplatesDto("erp-templates.v1", ErpMappingTemplates.All));
    }

    private static async Task<(RiskOutcome Outcome, string? Token)> Issue(HttpContext h, RiskContext<ApiKeyIssueCommand> c)
    {
        var cmd = c.Command; var settings = h.RequestServices.GetRequiredService<PublicApiSettings>();
        var errors = PublicApiPolicy.Validate(cmd.Name, cmd.Scopes, cmd.Days, settings.MaxKeyDays);
        if (cmd.Id == Guid.Empty) errors["id"] = ["required"];
        if (errors.Count > 0) return (RiskOutcome.Invalid(errors), null);
        // NP-08 QA: a key never reads more than its issuer may read tenant-wide (vessels: directory read; orders with prices: purchase read + price read).
        if (PublicApiPolicy.Normalized(cmd.Scopes).Any(s => !MayGrant(c.Actor, s)))
            return (RiskOutcome.Invalid(new() { ["scopes"] = ["not_permitted"] }, 403, "permission_denied"), null);
        // A session bound to one company issues keys of that company only.
        var company = cmd.CompanyId ?? c.Actor.ActiveCompanyId;
        if (company is { } wanted && (c.Actor.ActiveCompanyId is { } active && active != wanted || !await c.Db.Companies.AnyAsync(x => x.Id == wanted, c.Ct)))
            return (RiskOutcome.Invalid(new() { ["companyId"] = ["company_unavailable"] }, 422, "company_unavailable"), null);
        if (await c.Db.PublicApiKeys.AnyAsync(k => k.Id == cmd.Id, c.Ct)) return (RiskOutcome.Fail(409, "version_conflict"), null);
        var (token, hash, hint) = PublicApiPolicy.NewKey(c.Actor.TenantId);
        c.Db.PublicApiKeys.Add(new PublicApiKey { TenantId = c.Actor.TenantId, Id = cmd.Id, CompanyId = company, Name = cmd.Name.Trim(), SecretHash = hash, Hint = hint,
            ScopesJson = JsonSerializer.Serialize(PublicApiPolicy.Normalized(cmd.Scopes)), ExpiresAt = c.Now.AddDays(cmd.Days), CreatedBy = c.Actor.Id, CreatedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return (RiskOutcome.Ok(cmd.Id, 1), token);
    }

    private static async Task<RiskOutcome> Revoke(RiskContext<ApiKeyRevokeCommand> c)
    {
        var row = await (c.Actor.ActiveCompanyId is { } company ? c.Db.PublicApiKeys.Where(k => k.CompanyId == company) : c.Db.PublicApiKeys).SingleOrDefaultAsync(k => k.Id == c.RouteId, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!RiskPolicy.Reason(c.Command.Reason)) return RiskOutcome.Fail(400, "invalid_reason");
        if (row.RevokedAt != null) return RiskOutcome.Fail(409, "invalid_state");
        (row.RevokedBy, row.RevokedAt, row.RevokeReason) = (c.Actor.Id, c.Now, c.Command.Reason.Trim()); row.Revision++;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
}
