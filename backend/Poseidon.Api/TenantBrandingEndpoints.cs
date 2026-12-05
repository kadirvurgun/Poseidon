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
    string[] Palettes, string[] Modes, bool CanEdit, string LogoState);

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
    }

    private static async Task<TenantBrandingDto> Dto(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var row = await db.TenantBrandings.AsNoTracking().SingleOrDefaultAsync(ct);
        return new(row != null, row?.DisplayName, row?.ShortName, row?.Palette ?? "harbor", row?.Mode ?? "system", row?.Revision ?? 0, row?.Version, row?.SavedAt,
            TenantBrandingPolicy.Palettes, TenantBrandingPolicy.Modes, CanEdit(h, a), "NOT_SUPPORTED");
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
}
