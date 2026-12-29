using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantBrandingCommand(uint? ExpectedVersion, [property: JsonRequired] string DisplayName, [property: JsonRequired] string ShortName,
    [property: JsonRequired] string Palette, [property: JsonRequired] string Mode)
{ public override string ToString() => nameof(TenantBrandingCommand); }
// Configured false: no tenant value is stored and the product defaults apply.
public sealed record TenantBrandingDto(bool Configured, string? DisplayName, string? ShortName, string Palette, string Mode, long Revision, uint? Version, DateTimeOffset? SavedAt,
    string[] Palettes, string[] Modes, bool CanEdit, string LogoState, TenantLogoDto? Logo = null, TenantLogoLimitsDto? LogoLimits = null);
// UXF-04: the logo of the tenant (a URL with the revision so that the browser never shows an older one) and the limits the server checks.
public sealed record TenantLogoDto(string Url, string Type, int Width, int Height, int Bytes);
public sealed record TenantLogoLimitsDto(string[] Types, int MaxBytes, int MinPixels, int MaxWidth, int MaxHeight, int WideWidth, int WideHeight, int Square);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TenantLogoCommand([property: JsonRequired] uint ExpectedVersion, string? Data)
{ public override string ToString() => nameof(TenantLogoCommand); }

// v6 system-branding (Ayarlar design). The tenant's name, a short text mark and the default palette/mode of the closed product themes. File storage is
// closed in UAT, so there is no logo upload, no URL and no inline SVG (LogoState NOT_SUPPORTED). Every member reads it to render the shell; a person's
// own appearance choice in the browser overrides the default.
public static class TenantBrandingEndpoints
{
    private const string Read = "TenantBrandingRead", Command = "TenantBrandingCommand";
    private static bool CanEdit(HttpContext h, TrustedActor? a) => ParameterEndpoints.CanWrite(a, TenantBrandingPolicy.WritePermission) && CertificateRenewalEndpoints.Human(h, a!);

    public static void MapTenantBranding(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/tenant-branding").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => Get(h, db)).WithName("TenantBrandingRead").Produces<TenantBrandingDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<TenantBrandingCommand>(h, db, "TenantBrandingSave", Command, false, null, null, (a, _) => CanEdit(h, a),
                _ => db.TenantId, Save, async (db2, a, _, _, ct) => await Dto(h, db2, a, ct)))
            .WithName("TenantBrandingSave").Accepts<TenantBrandingCommand>("application/json").Produces<TenantBrandingDto>();
        // UXF-04: the logo is set (Data: base64 PNG/JPEG) or removed (Data: null) on the saved branding row; read by every member to draw the shell.
        g.MapPost("/logo", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<TenantLogoCommand>(h, db, "TenantLogoSave", Command, false, null, null, (a, _) => CanEdit(h, a),
                _ => db.TenantId, SaveLogo, async (db2, a, _, _, ct) => await Dto(h, db2, a, ct)))
            .WithFileRateLimit(FileTransferKind.Upload).WithName("TenantLogoSave").Accepts<TenantLogoCommand>("application/json").Produces<TenantBrandingDto>();
        g.MapGet("/logo", (HttpContext h, PoseidonDbContext db) => Logo(h, db)).WithName("TenantLogoRead");
    }

    internal static TenantLogoLimitsDto Limits { get; } = new(TenantLogoPolicy.Types, TenantLogoPolicy.MaxBytes, TenantLogoPolicy.MinPixels, TenantLogoPolicy.MaxWidth, TenantLogoPolicy.MaxHeight,
        TenantLogoPolicy.RecommendedWideWidth, TenantLogoPolicy.RecommendedWideHeight, TenantLogoPolicy.RecommendedSquare);

    private static async Task<TenantBrandingDto> Dto(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        // The logo bytes stay in the database; the answer names their size only.
        var row = await db.TenantBrandings.AsNoTracking().Select(r => new { r.DisplayName, r.ShortName, r.Palette, r.Mode, r.Revision, r.Version, r.SavedAt, r.LogoType, r.LogoWidth, r.LogoHeight, Bytes = r.Logo == null ? (int?)null : r.Logo.Length })
            .SingleOrDefaultAsync(ct);
        var logo = row is { LogoType: { } type, LogoWidth: { } w, LogoHeight: { } hh, Bytes: { } bytes } ? new TenantLogoDto($"/api/v1/tenant-branding/logo?v={row.Revision}", type, w, hh, bytes) : null;
        return new(row != null, row?.DisplayName, row?.ShortName, row?.Palette ?? "harbor", row?.Mode ?? "system", row?.Revision ?? 0, row?.Version, row?.SavedAt,
            TenantBrandingPolicy.Palettes, TenantBrandingPolicy.Modes, CanEdit(h, a), logo == null ? "NONE" : "PRESENT", logo, Limits);
    }

    private static async Task<IResult> Get(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (a?.CanRead != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var dto = await Dto(h, db, a, h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<RiskOutcome> Save(RiskContext<TenantBrandingCommand> c)
    {
        var cmd = c.Command;
        if (TenantBrandingPolicy.Errors(cmd.DisplayName, cmd.ShortName, cmd.Palette, cmd.Mode) is { Count: > 0 } errors) return RiskOutcome.Invalid(errors);
        var row = await c.Db.TenantBrandings.SingleOrDefaultAsync(c.Ct);
        if (row == null ? cmd.ExpectedVersion != null : row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row == null) { row = new() { TenantId = c.Actor.TenantId, Revision = 1 }; c.Db.TenantBrandings.Add(row); }
        else row.Revision++;
        row.DisplayName = cmd.DisplayName.Trim(); row.ShortName = cmd.ShortName.ToUpperInvariant(); row.Palette = cmd.Palette; row.Mode = cmd.Mode; row.SavedBy = c.Actor.Id; row.SavedAt = c.Now;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.TenantId, row.Revision);
    }

    internal static byte[]? Decode(string? data)
    {
        if (data == null || data.Length > (TenantLogoPolicy.MaxBytes + 2) / 3 * 4 + 4) return null;
        var buffer = new byte[TenantLogoPolicy.MaxBytes + 3];
        return Convert.TryFromBase64String(data, buffer, out var written) ? buffer[..written] : null;
    }

    private static async Task<RiskOutcome> SaveLogo(RiskContext<TenantLogoCommand> c)
    {
        var cmd = c.Command; byte[]? image = null; TenantLogoPolicy.Info? info = null;
        if (cmd.Data != null)
        {
            image = Decode(cmd.Data);
            if (image == null) return RiskOutcome.Invalid(new() { ["logo"] = [cmd.Data.Length > TenantLogoPolicy.MaxBytes * 4 / 3 + 4 ? "logo_too_large" : "logo_unsupported_type"] });
            if (TenantLogoPolicy.Error(image, out info) is { } error) return RiskOutcome.Invalid(new() { ["logo"] = [error] });
        }
        // The logo belongs to a saved name and mark: without them there is nothing to show it with.
        var row = await c.Db.TenantBrandings.SingleOrDefaultAsync(c.Ct);
        if (row == null) return RiskOutcome.Fail(409, "branding_not_configured");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        row.Logo = image; row.LogoType = info?.Type; row.LogoWidth = info?.Width; row.LogoHeight = info?.Height;
        row.Revision++; row.SavedBy = c.Actor.Id; row.SavedAt = c.Now;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.TenantId, row.Revision);
    }

    // The image only, typed by its own bytes, nosniff and without any active content (as the avatar of IDN-09).
    private static async Task<IResult> Logo(HttpContext h, PoseidonDbContext db)
    {
        var a = RiskCommands.Actor(h);
        if (a?.CanRead != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, "TenantLogoRead", 403, "permission_denied");
        var row = await db.TenantBrandings.AsNoTracking().Where(r => r.Logo != null).Select(r => new { r.Logo, r.LogoType }).SingleOrDefaultAsync(h.RequestAborted);
        if (row?.Logo == null || TenantLogoPolicy.Read(row.Logo)?.Type is not { } type || type != row.LogoType) return await RiskCommands.Fail(h, "TenantLogoRead", 404, "resource_not_found");
        h.Response.Headers.XContentTypeOptions = "nosniff";
        h.Response.Headers.ContentSecurityPolicy = "default-src 'none'";
        h.Response.Headers.CacheControl = "private, no-cache";
        return Results.Bytes(row.Logo, type);
    }
}