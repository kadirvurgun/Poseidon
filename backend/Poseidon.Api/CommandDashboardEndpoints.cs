using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// State: RECORDED, NOT_RECORDED, WITHHELD (access needed) or UNREADABLE. Only RECORDED carries a value.
public sealed record CommandFactDto(string Key, string State, string? Value);
// Value is a lower bound when Partial: at least one task source could not be counted. null: no task source was read.
public sealed record CommandOpenTasksDto(int? Value, bool Partial);
public sealed record CommandDashboardDto(string ContractVersion, string ScreenId, string Scope, DateTimeOffset AsOf, Guid? VesselId, DashboardVesselDto[] Vessels, CommandFactDto[] Context,
    CommandOpenTasksDto OpenTasks, DashboardIndicatorDto[] Indicators, CommandSectionDto[] Sections, CommandRow[] Queue, WorkspaceLensItem[] Links, bool CanSearch);

// SCREENS-COMMAND (13.05 screens 5-14, 68, 126; 61.03 §14-27): one read for every command and role screen. The server
// decides screen access, vessel scope, sections and links from the caller's current permissions. Read-only composition:
// no status is computed, no decision is recorded and no person is ranked; every row opens the owning module.
public static class CommandDashboardEndpoints
{
    public const string ContractVersion = "command-dashboard.v1";
    private const string ReadAction = "CommandDashboardRead";

    internal static bool CanOpen(TrustedActor? actor, CommandScreen? screen) => actor?.CanRead == true && screen != null &&
        (screen.Mode != CommandDashboards.ShipMode || actor.CanSeeShip) && (screen.Mode != CommandDashboards.TugMode || actor.CanReadTug) &&
        (screen.Anchors.Length == 0 ? ExecutiveDashboardEndpoints.CanRead(actor) : screen.Anchors.Any(key => CommandDashboardReader.CanRead(actor, key)));

    public static void MapCommandDashboards(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/command-dashboards/{screen}", (string screen, HttpContext h, PoseidonDbContext db, [FromQuery] string? vesselId) => Read(screen, h, db)).RequireAuthorization("DirectoryRead")
            .WithName("GetCommandDashboard").Produces<CommandDashboardDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503)
            .WithSummary("Work lists, recorded decisions and indicators of one command or role screen, filtered by the caller's current permissions. Carries no readiness or safety verdict.");

    private static async Task<IResult> Read(string screenId, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (CommandDashboards.Find(screenId) is not { } screen) return await MetricEndpoints.Fail(h, ReadAction, 404, "resource_not_found");
        if (h.Request.Query.Keys.Any(k => k != "vesselId") || !ExecutiveDashboardEndpoints.Vessel(h, out var vesselId) ||
            vesselId != null && (screen.Scope is CommandDashboards.Tenant or CommandDashboards.Self))
            return await MetricEndpoints.Fail(h, ReadAction, 400, "invalid_query");
        var actor = MetricEndpoints.Actor(h);
        if (actor == null || !CanOpen(actor, screen)) return await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
        var access = MetricEndpoints.AccessHash(actor);
        var ct = h.RequestAborted;
        CommandDashboardDto dto;
        await using (var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct))
        {
            var asOf = h.UtcNow();
            var scope = actor.Scope(db.Vessels.AsNoTracking());
            // A vessel of the other kind is outside a ship or tug screen, so it answers like a vessel that is not visible.
            if (screen.Mode != null) { var kind = screen.Mode == CommandDashboards.TugMode ? VesselKind.Tug : VesselKind.Ship; scope = scope.Where(v => v.Kind == kind); }
            if (vesselId is { } selected) scope = scope.Where(v => v.Id == selected);
            var vessels = await MetricEndpoints.Vessels(scope, ct);
            if (vesselId != null && vessels.Length == 0)
            {
                await tx.RollbackAsync(ct);
                return await MetricEndpoints.Fail(h, ReadAction, 404, "resource_not_found");
            }
            var sections = new List<CommandSectionDto>();
            CommandRow[] queue = [];
            DashboardIndicatorDto[] indicators = [];
            CommandFactDto[] context = [];
            // Without a vessel a vessel screen answers only the caller's vessel list; nothing is aggregated or preselected.
            if (screen.Scope != CommandDashboards.VesselRequired || vesselId != null)
            {
                var exceeded = vessels.Length > MetricRegistry.MaxSourceVessels;
                var types = !exceeded && screen.Sections.Any(VesselTypeReader.Owns) ? await VesselTypeReader.Load(db, actor, vessels, ct) : [];
                // The work lists of a type workspace hold only the vessels whose recorded type matches. No match: no such list.
                var work = screen.VesselType is { } type && !exceeded ? types.Where(t => t.Types.Contains(type)).Select(t => t.Vessel).ToArray() : vessels;
                var reader = new CommandDashboardReader(h, db, actor, work, vesselId, asOf, ct);
                foreach (var key in screen.Sections)
                {
                    var definition = CommandDashboards.Section(key);
                    if (exceeded && definition is { Configured: true, VesselBound: false } && definition.Group != "ADMINISTRATION")
                    {
                        if (CommandDashboardReader.CanRead(actor, key)) sections.Add(CommandDashboardReader.Empty(definition, CommandDashboards.Unavailable, "QUERY_LIMIT_EXCEEDED", vessels.Length));
                    }
                    else if (VesselTypeReader.Owns(key)) sections.Add(VesselTypeReader.Section(definition, types, screen.VesselType));
                    else if (screen.VesselType != null && work.Length == 0 && definition.Configured) continue;
                    else if (await reader.Read(key) is { } section) sections.Add(section);
                }
                // A vessel without a matched type may belong to this workspace: every count read for the matched vessels is a lower bound.
                if (screen.VesselType != null && types.Any(t => t.Types.Length == 0))
                    sections = sections.Select(s => s.Total != null && !VesselTypeReader.Owns(s.Key) ? s with { Partial = true } : s).ToList();
                if (screen.Queue) queue = CommandDashboards.Queue(reader.Candidates);
                indicators = await ExecutiveDashboardEndpoints.Indicators(ExecutiveDashboardEndpoints.Definitions(actor).Where(d => screen.Metrics.Contains(d.Id)).ToArray(),
                    vessels, vesselId, new OperationalMetricReader(db, actor, asOf, ct), asOf);
                if (vesselId is { } vessel) context = await Context(db, actor, vessel, screen.Facts, ct);
            }
            await tx.RollbackAsync(ct);
            var links = WorkspaceLensPolicy.Available(actor, vesselId, vesselId == null ? null : vessels[0].Kind).ToDictionary(x => x.Key);
            dto = new(ContractVersion, screen.Id, screen.Scope, asOf, vesselId, ExecutiveDashboardEndpoints.VesselRows(vessels), context, OpenTasks(sections), indicators, sections.ToArray(), queue,
                screen.Links.Where(links.ContainsKey).Select(k => links[k]).ToArray(), actor.CanSearch);
        }
        // A grant or permission withdrawn during composition denies the response instead of returning a stale scope.
        bool Current() => MetricEndpoints.Actor(h) is { } live && MetricEndpoints.AccessHash(live) == access;
        if (!Current()) return await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success", resourceId: vesselId);
        return Current() ? Results.Ok(dto) : await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
    }

    private static CommandOpenTasksDto OpenTasks(IReadOnlyCollection<CommandSectionDto> sections)
    {
        var tasks = sections.Where(s => s.Kind == CommandDashboards.Task).ToArray();
        var read = tasks.Where(s => s.Total != null).ToArray();
        return new(read.Length == 0 ? null : read.Sum(s => s.Total!.Value), read.Any(s => s.Partial || s.ReadVessels < s.ExpectedVessels) || read.Length < tasks.Length);
    }

    // Company under the company list rule (tenant-wide readers); the other facts from the declared regulatory profile under its file rule.
    private static async Task<CommandFactDto[]> Context(PoseidonDbContext db, TrustedActor actor, Guid vessel, string[] fields, CancellationToken ct)
    {
        CommandFactDto company = new("company", "WITHHELD", null);
        if (actor.TenantWideRead || actor.TenantWideManage)
        {
            var name = await db.Vessels.AsNoTracking().Where(v => v.Id == vessel).Join(db.Companies.AsNoTracking(), v => v.CompanyId, c => c.Id, (v, c) => c.Name).SingleOrDefaultAsync(ct);
            company = Fact("company", name);
        }
        var files = actor.Permissions.Contains("file.read");
        var profile = await db.RegulatoryDrafts.AsNoTracking().Where(d => d.VesselId == vessel)
            .Select(d => new { Readable = files || d.ConstructionFileId == null, Content = files || d.ConstructionFileId == null ? d.ContentJson : null }).SingleOrDefaultAsync(ct);
        if (profile == null) return [company, .. fields.Select(f => Fact(f, null))];
        if (!profile.Readable) return [company, .. fields.Select(f => new CommandFactDto(f, "WITHHELD", null))];
        try
        {
            var content = RegulatoryDraftStorage.Deserialize(profile.Content!);
            return [company, .. fields.Select(f => Fact(f, VesselProfileFieldPolicy.Value(content, f) switch { ("Known", var value) => value, _ => null }))];
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or InvalidDataException or FormatException) { return [company, .. fields.Select(f => new CommandFactDto(f, "UNREADABLE", null))]; }
    }
    private static CommandFactDto Fact(string key, string? value) => string.IsNullOrWhiteSpace(value) ? new(key, "NOT_RECORDED", null) : new(key, "RECORDED", value);
}
