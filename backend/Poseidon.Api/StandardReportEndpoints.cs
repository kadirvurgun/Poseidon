using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record StandardReportDto(string Id, string DatasetState, string[] Columns, string[] Filters, string? PeriodField, int? DefaultPeriodDays, string OwnerModule, string Source);
public sealed record StandardReportListDto(string ContractVersion, StandardReportDto[] Items, DashboardVesselDto[] Vessels, bool CanExport);
// A null cell is UNKNOWN (not recorded). A column named in Withheld exists but current access hides it.
// VesselId null: a row of no vessel (an office training item, a company management review).
public sealed record StandardReportRowDto(Guid? VesselId, Guid SourceId, string?[] Cells, string[] Withheld);
// Vessels in scope = Read + NotCollected (no record in the dataset) + Unreadable. Partial: at least one read vessel also
// holds records the actor may not see (existence only).
public sealed record StandardReportCoverageDto(int Vessels, int Read, int NotCollected, int Unreadable, bool Partial);
public sealed record StandardReportResultDto(string ContractVersion, string ReportId, DateTimeOffset AsOf, Guid? VesselId, DateOnly? From, DateOnly? To, string[] Columns,
    StandardReportRowDto[] Rows, int Total, int Offset, int Limit, bool HasMore, StandardReportCoverageDto Coverage, string Basis);

// SCREENS-REPORTS, 55.01 RPT 01/04 and paragraph:1184-1185: read-only library of the fixed standard reports, one table view
// per active report and its CSV copy. NP-10: STD-04/06/07/08/09/10 read their owning modules (StandardReportDatasets.cs).
public static partial class StandardReportEndpoints
{
    public const string ContractVersion = "standard-reports.v1", Basis = "DECLARED_UNVERIFIED";
    private const string ReadAction = "StandardReportRead", ExportAction = "StandardReportExport";
    internal const string Withheld = "ACCESS_REQUIRED";
    private sealed record ReportQuery(Guid? Vessel, DateOnly? From, DateOnly? To, int Offset);
    internal sealed record Loaded(StandardReportRowDto[] Rows, StandardReportCoverageDto Coverage, bool LimitExceeded = false);
    internal sealed record Evaluation(Loaded? Result, DateTimeOffset AsOf, int Status = 200, string? Code = null);

    internal static bool CanExport(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(StandardReports.ExportPermission);

    public static void MapStandardReports(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/reporting/standard-reports").RequireAuthorization("DirectoryRead");
        g.MapGet("", (Delegate)List).WithName("ListStandardReports").Produces<StandardReportListDto>().Produces(400).Produces(401).Produces(403).Produces(503)
            .WithSummary("Standard report library. Reports whose dataset the actor may not read are omitted; templates without a dataset are listed as DATASET_NOT_ACTIVE.");
        // Query values are declared for OpenAPI only; the handler parses the raw query exactly.
        g.MapGet("/{reportId}", (string reportId, HttpContext h, PoseidonDbContext db, [FromQuery] string? vesselId, [FromQuery] string? from,
                [FromQuery] string? to, [FromQuery] string? offset) => Run(reportId, false, h, db))
            .WithName("RunStandardReport").Produces<StandardReportResultDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503);
        g.MapGet("/{reportId}/export", (string reportId, HttpContext h, PoseidonDbContext db, [FromQuery] string? vesselId, [FromQuery] string? from,
                [FromQuery] string? to) => Run(reportId, true, h, db))
            .WithName("ExportStandardReport").Produces(200, contentType: "text/csv").Produces(400).Produces(401).Produces(403).Produces(404).Produces(409).Produces(422).Produces(503)
            .WithSummary("CSV copy of the same filtered rows as the table view. Requires reporting.run.export in addition to the dataset read permissions.");
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Count != 0) return await MetricEndpoints.Fail(h, ReadAction, 400, "invalid_query");
        var actor = MetricEndpoints.Actor(h);
        if (actor?.CanRead != true) return await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
        var items = StandardReports.All.Where(r => Readable(r, actor))
            .Select(r => new StandardReportDto(r.Id, r.DatasetState, r.Columns, r.Filters, r.PeriodField, r.DefaultPeriodDays, r.OwnerModule, r.Source)).ToArray();
        // Vessel filter options: only vessels of the current scope, bounded like every report population.
        var vessels = (await MetricEndpoints.Vessels(actor.Scope(db.Vessels.AsNoTracking()), h.RequestAborted)).Take(MetricRegistry.MaxSourceVessels)
            .Select(v => new DashboardVesselDto(v.Id, v.Code, v.Name, v.Kind.ToString())).ToArray();
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new StandardReportListDto(ContractVersion, items, vessels, CanExport(actor)));
    }

    private static ReportQuery? Parse(HttpContext h, StandardReport report, bool export)
    {
        var query = h.Request.Query;
        if (query.Any(q => q.Value.Count != 1 || !(report.Filters.Contains(q.Key) || !export && q.Key == "offset"))) return null;
        if (!ExecutiveDashboardEndpoints.Vessel(h, out var vessel)) return null;
        var offset = 0;
        if (query.ContainsKey("offset") && (!int.TryParse(query["offset"].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out offset) ||
            offset > StandardReports.MaxRows)) return null;
        if (!Date(query, "from", out var from) || !Date(query, "to", out var to) || from > to) return null;
        return new(vessel, from, to, offset);
    }
    private static bool Date(IQueryCollection query, string key, out DateOnly? value)
    {
        value = null;
        if (!query.ContainsKey(key)) return true;
        if (!DateOnly.TryParseExact(query[key].ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)) return false;
        value = parsed;
        return true;
    }

    private static async Task<IResult> Run(string reportId, bool export, HttpContext h, PoseidonDbContext db)
    {
        var action = export ? ExportAction : ReadAction;
        h.Response.Headers.CacheControl = "no-store";
        var report = StandardReports.Find(reportId);
        if (report == null) return await MetricEndpoints.Fail(h, action, 404, "resource_not_found");
        var actor = MetricEndpoints.Actor(h);
        if (actor?.CanRead != true || !Readable(report, actor) || export && !CanExport(actor))
            return await MetricEndpoints.Fail(h, action, 403, "permission_denied");
        if (report.DatasetState != StandardReports.Active) return await MetricEndpoints.Fail(h, action, 409, "report_dataset_not_active");
        if (Parse(h, report, export) is not { } query) return await MetricEndpoints.Fail(h, action, 400, "invalid_query");
        var access = MetricEndpoints.AccessHash(actor);
        var evaluation = await Evaluate(h, db, actor, report, query.Vessel, query.From, query.To, h.RequestAborted);
        if (evaluation.Result is not { } loaded) return await MetricEndpoints.Fail(h, action, evaluation.Status, evaluation.Code!);
        var asOf = evaluation.AsOf;
        if (loaded.LimitExceeded) return await MetricEndpoints.Fail(h, action, 422, "report_row_limit_exceeded");
        // A grant or permission withdrawn during evaluation denies the response instead of returning a stale scope.
        bool Current() => MetricEndpoints.Actor(h) is { } live && MetricEndpoints.AccessHash(live) == access;
        if (!Current()) return await MetricEndpoints.Fail(h, action, 403, "permission_denied");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, "Success", resourceId: query.Vessel);
        if (!Current()) return await MetricEndpoints.Fail(h, action, 403, "permission_denied");
        if (!export)
        {
            var rows = loaded.Rows.Skip(query.Offset).Take(StandardReports.PageSize).ToArray();
            return Results.Ok(new StandardReportResultDto(ContractVersion, report.Id, asOf, query.Vessel, query.From, query.To, report.Columns, rows, loaded.Rows.Length,
                query.Offset, StandardReports.PageSize, query.Offset + rows.Length < loaded.Rows.Length, loaded.Coverage, Basis));
        }
        var text = StandardReports.Csv(report.Columns, loaded.Rows.Select(r =>
            (IReadOnlyList<string?>)r.Cells.Select((cell, i) => r.Withheld.Contains(report.Columns[i]) ? Withheld : cell).ToArray()));
        // The byte order mark makes spreadsheet programs read the UTF-8 (Turkish) text correctly.
        return Results.File(Encoding.UTF8.GetBytes("﻿" + text), "text/csv; charset=utf-8", $"poseidon-{report.Id.ToLowerInvariant()}.csv");
    }

    // One read-only snapshot of one active report under the actor's own scope (also used by saved reports, ReportDesignEndpoints).
    internal static async Task<Evaluation> Evaluate(HttpContext h, PoseidonDbContext db, TrustedActor actor, StandardReport report, Guid? vessel, DateOnly? from, DateOnly? to,
        CancellationToken ct)
    {
        Loaded loaded;
        DateTimeOffset asOf;
        var query = new ReportQuery(vessel, from, to, 0);
        // One read-only snapshot: scope, rows and coverage describe the same moment. Inside a command transaction (a saved report
        // stored to the ready-reports box) that transaction is the snapshot and stays the caller's.
        var own = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct) : null;
        try
        {
            asOf = h.UtcNow();
            var today = DateOnly.FromDateTime(asOf.UtcDateTime);
            var scope = actor.Scope(db.Vessels.AsNoTracking());
            if (query.Vessel is { } selected) scope = scope.Where(v => v.Id == selected);
            var vessels = await MetricEndpoints.Vessels(scope, ct);
            if (query.Vessel != null && vessels.Length == 0) return new(null, asOf, 404, "resource_not_found");
            var reader = new OperationalMetricReader(db, actor, asOf, ct);
            if (vessels.Length > MetricRegistry.MaxSourceVessels) loaded = new([], new(vessels.Length, 0, 0, 0, false), true);
            else if (report.Id == StandardReports.CertificateDates) loaded = await Certificates(h, db, actor, reader, vessels, query, today, ct);
            else if (report.Id == StandardReports.SafetyActions) loaded = await Actions(reader, vessels, query, today);
            else if (report.Id == StandardReports.FleetInventory) loaded = await Fleet(db, actor, vessels, ct);
            // NP-10: the owning module's own reading gate is checked again here (a saved or scheduled report reaches this without the list).
            else if (!Readable(report, actor)) return new(null, asOf, 403, "permission_denied");
            else loaded = await Dataset(report.Id, new(h, db, actor, vessels, query.Vessel, query.From, query.To, today, asOf, ct));
        }
        finally
        {
            if (own != null) { await own.RollbackAsync(CancellationToken.None); await own.DisposeAsync(); }
        }
        return loaded.LimitExceeded ? new(null, asOf, 422, "report_row_limit_exceeded") : new(loaded, asOf);
    }

    private static string? Known(TextInput? field) => field is { State: "Known" } && !string.IsNullOrWhiteSpace(field.Value) ? field.Value : null;

    // STD-01. Flag, ship type and IMO come from the declared regulatory profile under its own file rule
    // (RegulatoryDraftEndpoints); company names under the company list rule (tenant-wide readers). No administrative
    // state is recorded for a vessel, so that source column stays UNKNOWN.
    private static async Task<Loaded> Fleet(PoseidonDbContext db, TrustedActor actor, MetricVessel[] vessels, CancellationToken ct)
    {
        var ids = vessels.Select(v => v.Id).ToArray();
        var files = actor.Permissions.Contains("file.read");
        var companies = actor.TenantWideRead || actor.TenantWideManage;
        var names = new Dictionary<Guid, string>();
        if (companies)
            names = await db.Vessels.AsNoTracking().Where(v => ids.Contains(v.Id)).Join(db.Companies.AsNoTracking(), v => v.CompanyId, c => c.Id, (v, c) => new { v.Id, c.Name })
                .ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var profiles = await db.RegulatoryDrafts.AsNoTracking().Where(d => ids.Contains(d.VesselId))
            .Select(d => new { d.VesselId, Readable = files || d.ConstructionFileId == null, Content = files || d.ConstructionFileId == null ? d.ContentJson : null })
            .ToDictionaryAsync(d => d.VesselId, ct);
        var unreadable = 0;
        var rows = new List<StandardReportRowDto>();
        foreach (var v in vessels)
        {
            var withheld = new List<string>();
            RegulatoryDraftContent? content = null;
            if (!companies) withheld.Add("company");
            if (profiles.TryGetValue(v.Id, out var profile))
            {
                if (!profile.Readable) withheld.AddRange(["imo", "shipType", "flag"]);
                else
                {
                    try { content = RegulatoryDraftStorage.Deserialize(profile.Content!); }
                    catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or InvalidDataException or FormatException) { unreadable++; }
                }
            }
            rows.Add(new(v.Id, v.Id, [v.Code, v.Name, names.GetValueOrDefault(v.Id), v.Kind.ToString().ToUpperInvariant(),
                Known(content?.Imo), Known(content?.ShipType), Known(content?.Flag), null], [.. withheld]));
        }
        return new([.. rows], new(vessels.Length, profiles.Count - unreadable, vessels.Length - profiles.Count, unreadable, rows.Any(r => r.Withheld.Contains("flag"))));
    }

    // STD-02. Same visible, current, not superseded certificates as the expiry indicators. A certificate without an
    // expiry date is never dropped by the period filter: it stays listed as UNKNOWN.
    private static async Task<Loaded> Certificates(HttpContext h, PoseidonDbContext db, TrustedActor actor, OperationalMetricReader reader, MetricVessel[] vessels,
        ReportQuery query, DateOnly today, CancellationToken ct)
    {
        var byId = vessels.ToDictionary(v => v.Id);
        var sources = await reader.CertificateRows([.. byId.Keys]);
        var selected = sources.Values.OfType<VesselCertificateRows>().SelectMany(s => s.Rows)
            .Where(r => r.Revision.ExpiryDate == null || (query.From == null || r.Revision.ExpiryDate >= query.From) && (query.To == null || r.Revision.ExpiryDate <= query.To))
            .OrderBy(r => r.Revision.ExpiryDate == null).ThenBy(r => r.Revision.ExpiryDate).ThenBy(r => byId[r.Revision.VesselId].Code, StringComparer.Ordinal)
            .ThenBy(r => r.Revision.CertificateId).ToArray();
        var coverage = new StandardReportCoverageDto(vessels.Length, sources.Values.Count(s => s != null), vessels.Length - sources.Count, sources.Values.Count(s => s == null),
            sources.Values.Any(s => s is { Hidden: true }));
        if (selected.Length > StandardReports.MaxRows) return new([], coverage, true);
        var records = await CertificateAssertions.Decorate(h, db, actor, selected.Select(r => CertificateReader.Dto(r.Revision, actor, today)).ToArray(), ct);
        return new(records.Select(r => {
            var declaration = r.Content.Metadata.Declaration; var vessel = byId[r.VesselId];
            return new StandardReportRowDto(r.VesselId, r.Id, [vessel.Code, vessel.Name, r.Content.DocumentName ?? declaration.CertificateTypeReference, declaration.CertificateNumber,
                declaration.IssueDate is { } issue ? StandardReports.Date(issue) : null, declaration.ExpiryDate is { } expiry ? StandardReports.Date(expiry) : null,
                r.Calendar.State, Verification(r.Verification)], []);
        }).ToArray(), coverage);
    }
    internal static string Verification(CertificateVerificationDto? value) => value == null ? "NOT_RECORDED" : !value.Current ? "NOT_CURRENT" : value.State switch
    {
        "Verified" => "VERIFIED", "Not Verified" => "NOT_VERIFIED", "Suspicious" => "SUSPICIOUS", "Suspended / Revoked" => "SUSPENDED_REVOKED", _ => "NOT_CURRENT"
    };

    // STD-05. Open actions of submitted safety events. No owner, reporter or performer: this is not a person comparison.
    private static async Task<Loaded> Actions(OperationalMetricReader reader, MetricVessel[] vessels, ReportQuery query, DateOnly today)
    {
        var byId = vessels.ToDictionary(v => v.Id);
        Guid[] ids = [.. byId.Keys];
        var facts = await reader.Facts(MetricRegistry.SafetyActionsOverdue, ids);
        var coverage = new StandardReportCoverageDto(vessels.Length, facts.Count, vessels.Length - facts.Count, 0, false);
        var rows = await reader.OpenActions(ids, query.From, query.To, StandardReports.MaxRows + 1);
        if (rows.Length > StandardReports.MaxRows) return new([], coverage, true);
        return new(rows.Select(a => new StandardReportRowDto(a.VesselId, a.EventId, [byId[a.VesselId].Code, byId[a.VesselId].Name, a.EventNo, a.Title, a.Kind,
            StandardReports.Date(a.DueDate), a.DueDate < today ? "OVERDUE" : "OPEN"], [])).ToArray(), coverage);
    }
}
