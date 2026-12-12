using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// MD-03 "Tanımlamalar › Şirketler": the company registry grid over the single company master (52.01 LegalEntity).
// Read-only: the existing /api/v1/companies contract (CompanyDto) is unchanged and the status change stays on the
// audited HR command POST /api/v1/hr/legal-entities/{id}/status. CanEdit equals CompanyDto.CanEdit (directory manager);
// CanChangeStatus is the exact gate of that HR command (HrEndpoints.CanWriteLegalEntity).
public sealed record CompanyRegistryRowDto(Guid Id, string Code, string Name, string? LegalName, string? CountryCode, string Status,
    DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveTo, int VesselCount, uint Version, bool CanEdit, bool CanChangeStatus);
public sealed record CompanyRegistryPageDto(CompanyRegistryRowDto[] Items, int Offset, int Limit, int Total);

public static class CompanyRegistryEndpoints
{
    private const string ReadAction = "CompanyRegistryRead";

    public static void MapCompanyRegistry(this IEndpointRouteBuilder app)
    {
        var registry = app.MapGroup("/api/v1/company-registry").RequireAuthorization("DirectoryRead");
        registry.MapGet("", List).WithName("ListCompanyRegistry")
            .WithDescription("Company registry grid (tenant-wide directory readers and managers): q searches code, name and legal name; " +
                "status Draft|Active|Inactive|all; sort code|name|status|vessels; dir asc|desc. Unknown or repeated query keys ⇒ 400. " +
                "Status changes use POST /api/v1/hr/legal-entities/{id}/status.")
            .Produces<CompanyRegistryPageDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        registry.MapGet("/{id:guid}", Get).WithName("GetCompanyRegistryRow")
            .Produces<CompanyRegistryRowDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
    }

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;

    // Same visibility as GET /api/v1/companies: the company list belongs to tenant-wide readers and managers only.
    private static bool Visible(TrustedActor actor) => actor.TenantWideRead || actor.TenantWideManage;

    private sealed class Row
    {
        public Guid Id { get; init; }
        public string Code { get; init; } = "";
        public string Name { get; init; } = "";
        public string? LegalName { get; init; }
        public string? CountryCode { get; init; }
        public string Status { get; init; } = "";
        public DateTimeOffset? EffectiveFrom { get; init; }
        public DateTimeOffset? EffectiveTo { get; init; }
        public int VesselCount { get; init; }
        public uint Version { get; init; }
    }

    // Companies follow the tenant query filter; VesselCount follows the actor's vessel scope (Vessel.CompanyId).
    private static IQueryable<Row> Rows(TrustedActor actor, PoseidonDbContext db)
    {
        var vessels = actor.Scope(db.Vessels.AsNoTracking());
        return db.Companies.AsNoTracking().Select(c => new Row {
            Id = c.Id, Code = c.Code, Name = c.Name, LegalName = c.LegalName, CountryCode = c.CountryCode, Status = c.LegalEntityStatus,
            EffectiveFrom = c.EffectiveFrom, EffectiveTo = c.EffectiveTo, VesselCount = vessels.Count(v => v.CompanyId == c.Id), Version = c.Version });
    }

    private static CompanyRegistryRowDto Dto(TrustedActor actor, Row r) => new(r.Id, r.Code, r.Name, r.LegalName, r.CountryCode, r.Status,
        r.EffectiveFrom, r.EffectiveTo, r.VesselCount, r.Version, actor.CanManage, HrEndpoints.CanWriteLegalEntity(actor));

    private static IResult Problem(HttpContext http, int status, string code) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = new Dictionary<string, string[]>(), ["correlationId"] = http.TraceIdentifier });

    private static async Task<IResult> Get(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = Actor(http);
        if (http.Request.Query.Count != 0) { await audit.WriteAsync(http, ReadAction, "Invalid", resourceId: id); return Results.BadRequest(new { code = "invalid_filter" }); }
        if (!Visible(actor)) { await audit.WriteAsync(http, ReadAction, "Denied", resourceId: id); return Problem(http, 403, "permission_denied"); }
        var row = await Rows(actor, db).SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, row == null ? "NotFound" : "Success", resourceId: id);
        return row == null ? Results.NotFound(new { code = "resource_not_found" }) : Results.Ok(Dto(actor, row));
    }

    private static async Task<IResult> List(HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit, string? q,
        string? status, string? sort, string? dir)
    {
        async Task<IResult> Invalid(string code) { await audit.WriteAsync(http, ReadAction, "Invalid"); return Results.BadRequest(new { code }); }
        if (!CompanyRegistryPolicy.IsQueryClosed(http.Request.Query.Select(p => new KeyValuePair<string, int>(p.Key, p.Value.Count))))
            return await Invalid("invalid_filter");
        if (!CompanyRegistryPolicy.IsSearch(q)) return await Invalid("invalid_search");
        if (offset is < 0 or > 100000 || limit is < 1 or > 100) return await Invalid("invalid_pagination");
        if (!CompanyRegistryPolicy.IsStatusFilter(status) || !CompanyRegistryPolicy.IsSort(sort) || !CompanyRegistryPolicy.IsDirection(dir))
            return await Invalid("invalid_filter");
        var actor = Actor(http);
        if (!Visible(actor)) { await audit.WriteAsync(http, ReadAction, "Denied"); return Problem(http, 403, "permission_denied"); }
        var (skip, take) = (offset ?? 0, limit ?? 25);
        var query = Rows(actor, db);
        // Codes are matched case-insensitively in SQL (EF escapes the LIKE pattern); an unknown legal name never matches.
        var search = q?.Trim() ?? "";
        if (search != "")
        {
            var upper = search.ToUpperInvariant();
            query = query.Where(x => x.Code.ToUpper().Contains(upper) || x.Name.ToUpper().Contains(upper) ||
                (x.LegalName != null && x.LegalName.ToUpper().Contains(upper)));
        }
        if (status is not (null or CompanyRegistryPolicy.AllStatuses)) query = query.Where(x => x.Status == status);
        var descending = dir == "desc";
        var ordered = (sort ?? "code") switch
        {
            "name" => descending ? query.OrderByDescending(x => x.Name) : query.OrderBy(x => x.Name),
            "status" => descending ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
            "vessels" => descending ? query.OrderByDescending(x => x.VesselCount) : query.OrderBy(x => x.VesselCount),
            _ => descending ? query.OrderByDescending(x => x.Code) : query.OrderBy(x => x.Code)
        };
        var total = await query.CountAsync(http.RequestAborted);
        var page = await ordered.ThenBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take).ToArrayAsync(http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, "Success");
        return Results.Ok(new CompanyRegistryPageDto(page.Select(r => Dto(actor, r)).ToArray(), skip, take, total));
    }
}
