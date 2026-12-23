using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// Rights and parts shared by the cyber records. A vessel outside the caller's scope answers like one that does not exist.
internal static class CyberAccess
{
    internal const int Limit = 100;
    internal static bool Has(TrustedActor? a, string permission) => a != null && a.CanRead && a.Permissions.Contains(permission);
    internal static bool Tenant(TrustedActor? a) => a != null && (a.TenantWideRead || a.TenantWideManage);
    internal static bool ReadsAssets(TrustedActor? a) => Has(a, CyberAssetPolicy.ReadPermission);
    // Controls and cases name systems of the inventory, so their readers need the inventory right as well.
    internal static bool ReadsControls(TrustedActor? a) => ReadsAssets(a) && Has(a, CyberControlPolicy.ReadPermission);
    internal static bool ReadsIncidents(TrustedActor? a) => ReadsAssets(a) && Has(a, CyberIncidentPolicy.ReadPermission);
    internal static bool ReadsReadiness(TrustedActor? a) => Has(a, CyberReadinessPolicy.ReadPermission);
    internal static async Task<IResult?> Denied(HttpContext h, PoseidonDbContext db, string action, Guid? vessel, bool permitted)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!permitted) return await Fail(h, action, 403, "permission_denied");
        if (vessel is { } id && !await InScope(db, Actor(h)!, id, h.RequestAborted)) return await Fail(h, action, 404, "resource_not_found");
        return h.Request.Query.Count != 0 ? await Fail(h, action, 400, "invalid_query") : null;
    }
    internal static bool Reason(string? reason, bool required) => Text(reason, 2000, required) && (reason == null || reason.Trim() == reason && reason.Length >= 10);
    internal static bool Line(string? text, int max, bool required, int min = 1) => Code(text, max) && (text == null ? !required : text.Length >= min);
    internal static bool Key(string? code) => Line(code, 40, true, 2) && code!.All(x => x is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-');
    internal static bool Ids(Guid[]? ids) => ids is { Length: <= 50 } && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Length;

    internal static CyberRevision Revision(string kind, Guid id, Guid? vessel, long revision, string state, string action, object content, CyberEvidencePin[] evidence, string? reason, TrustedActor a, DateTimeOffset now) => new() {
        TenantId = a.TenantId, Kind = kind, RecordId = id, Revision = revision, VesselId = vessel, State = state, Action = action, ContentJson = JsonSerializer.Serialize(content, Json),
        EvidenceJson = JsonSerializer.Serialize(evidence, Json), Reason = reason, ActorId = a.Id, SavedAt = now };
    internal static T Content<T>(CyberRevision r) => JsonSerializer.Deserialize<T>(r.ContentJson, Json)!;
    internal static CyberEvidencePin[] Pins(CyberRevision r) => JsonSerializer.Deserialize<CyberEvidencePin[]>(r.EvidenceJson, Json)!;

    internal static IQueryable<CyberRevision> Revisions(PoseidonDbContext db, string kind, Guid id) => db.CyberRevisions.AsNoTracking().Where(r => r.Kind == kind && r.RecordId == id);
    internal static async Task<Dictionary<Guid, CyberRevision>> Current(PoseidonDbContext db, string kind, Dictionary<Guid, long> heads, CancellationToken ct)
    {
        var ids = heads.Keys.ToArray(); var revisions = heads.Values.Distinct().ToArray();
        return (await db.CyberRevisions.AsNoTracking().Where(r => r.Kind == kind && ids.Contains(r.RecordId) && revisions.Contains(r.Revision)).ToArrayAsync(ct))
            .Where(r => heads[r.RecordId] == r.Revision).ToDictionary(r => r.RecordId);
    }
    // Separation of duties: every account that wrote any version of the content, over the whole history, not only the last editor.
    private static readonly string[] Preparing = [CyberControlPolicy.Submit, CyberControlPolicy.Revise, .. CyberIncidentPolicy.Prepares];
    internal static async Task<HashSet<Guid>> Prepared(PoseidonDbContext db, string kind, Guid[] ids, Guid actor, CancellationToken ct)
    {
        var prepared = (await db.CyberRevisions.AsNoTracking().Where(r => r.Kind == kind && ids.Contains(r.RecordId) && r.ActorId == actor && Preparing.Contains(r.Action))
            .Select(r => r.RecordId).Distinct().ToArrayAsync(ct)).ToHashSet();
        // Whoever carried out a containment does not judge the case either.
        if (kind == CyberIncidentPolicy.Kind) prepared.UnionWith(await db.CyberContainments.AsNoTracking().Where(c => ids.Contains(c.IncidentId) && c.PerformedBy == actor).Select(c => c.IncidentId).Distinct().ToArrayAsync(ct));
        return prepared;
    }
    // Who may approve is a list of the company rule; the permission alone is not enough.
    internal static bool Mandated(HttpContext h, TrustedActor a, CompanyRule? rule, string approval) => rule != null &&
        CompanyRulePolicy.Mandated(CompanyRuleEndpoints.Content(rule), approval, a.Id, ManagementReviewEndpoints.People(h, a.TenantId).SingleOrDefault(p => p.Id == a.Id)?.Roles ?? []);
    internal static RuleItem[] Items(CompanyRule rule, params string[] areas) => [.. CompanyRuleEndpoints.Content(rule).Items.Where(i => i.Area != null && areas.Contains(i.Area))];
    internal static string Answers(RuleAnswer[] answers) => JsonSerializer.Serialize(answers, Json);
    internal static RuleAnswer[]? Answers(string? json) => json == null ? null : JsonSerializer.Deserialize<RuleAnswer[]>(json, Json);
    // The answers of one step: all questions of its part of the rule, and no required question with "no" or "unknown".
    internal static string? AnswersRefusal(RuleItem[] items, RuleAnswer[]? answers) => !CompanyRulePolicy.ValidAnswers(items, answers, CompanyRulePolicy.CheckAnswers) ? "validation_failed" :
        CyberTextPolicy.Refusal(answers!.Select(a => a.Note)) ?? (CompanyRulePolicy.Open(items, answers!).Length > 0 ? "cyber_questions_open" : null);
    internal static int Status(string refusal) => refusal switch { "separation_of_duties" or "cyber_mandate_required" or "permission_denied" => 403, "validation_failed" => 400,
        CyberTextPolicy.Secret or CyberTextPolicy.Network or CyberTextPolicy.Exploit or "cyber_questions_open" => 422, _ => 409 };

    internal static Task<CyberAssetOption[]> Assets(PoseidonDbContext db, Guid vessel, CancellationToken ct) => db.CyberAssets.AsNoTracking().Where(a => a.VesselId == vessel)
        .OrderBy(a => a.Code).Take(500).Select(a => new CyberAssetOption(a.Id, a.Code, a.Name, a.ItOt, a.State)).ToArrayAsync(ct);
    // Systems that are clearly IT now and were so since the start of the case. One person can change the class of a system, so a change during the case never lowers what it needs.
    internal static async Task<HashSet<Guid>> AlwaysIt(PoseidonDbContext db, Guid vessel, Guid[] ids, DateTimeOffset since, CancellationToken ct)
    {
        var now = await db.CyberAssets.AsNoTracking().Where(a => a.VesselId == vessel && ids.Contains(a.Id) && a.ItOt == CyberAssetPolicy.It).Select(a => a.Id).ToArrayAsync(ct);
        var history = now.Length == 0 ? [] : await db.CyberRevisions.AsNoTracking().Where(r => r.Kind == CyberAssetPolicy.Kind && now.Contains(r.RecordId)).ToArrayAsync(ct);
        return [.. history.GroupBy(r => r.RecordId).Where(g => CyberAssetPolicy.AlwaysIt([.. g.OrderBy(r => r.Revision).Select(r => (Content<CyberAssetContent>(r).ItOt, r.SavedAt))], since)).Select(g => g.Key)];
    }
    // A retired system may stay linked, it may not be linked anew.
    internal static async Task<bool> Linkable(PoseidonDbContext db, Guid vessel, Guid[] ids, Guid[] kept, CancellationToken ct) => ids.Length == 0 ||
        await db.CyberAssets.CountAsync(a => a.VesselId == vessel && ids.Contains(a.Id) && (a.State == CyberAssetPolicy.Declared || kept.Contains(a.Id)), ct) == ids.Length;

    internal static async Task<DataTrustItemDto[]?> Evidence(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid vessel)
    {
        var trust = await h.RequestServices.GetRequiredService<IDataTrustSignalSource>().ForVessel(db, actor, vessel, Now(h), h.RequestAborted);
        return trust.State != "AVAILABLE" ? null : trust.Items.Where(i => i.SubjectKind == "Evidence" && i.SubjectId != null).ToArray();
    }
    internal static CyberEvidenceDto[] Evidence(CyberEvidencePin[] pins, DataTrustItemDto[]? readable) =>
        (from p in pins join i in readable ?? [] on p.Id equals i.SubjectId!.Value select new CyberEvidenceDto(p.Id, p.Revision, i.Title, i.Verification, i.Revision == p.Revision)).ToArray();
    internal static CyberOption[] Options(DataTrustItemDto[]? readable) => (readable ?? []).Select(i => new CyberOption(i.SubjectId!.Value, $"{i.Title ?? i.SubjectId.Value.ToString("N")[..8]} r{i.Revision}")).ToArray();
    // Links the current revision of the named evidence. Links the author cannot see stay untouched, unless nobody can open them any more; a hidden or missing one cannot be added.
    internal static async Task<CyberEvidencePin[]?> Link(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid[] ids, CyberEvidencePin[] kept, CancellationToken ct)
    {
        var visible = await Visible(db, actor, vessel, [.. ids, .. kept.Select(k => k.Id)], ct);
        if (ids.Any(id => !visible.ContainsKey(id))) return null;
        var hidden = kept.Where(k => !visible.ContainsKey(k.Id)).ToArray(); var held = await Held(db, vessel, [.. hidden.Select(k => k.Id)], ct);
        return [.. hidden.Where(k => held.ContainsKey(k.Id)), .. ids.Select(id => new CyberEvidencePin(id, visible[id]))];
    }
    // Evidence that exists today with a clean file, whoever asks: its current revision. Only for checks, never for an answer about content.
    internal static async Task<Dictionary<Guid, long>> Held(PoseidonDbContext db, Guid vessel, Guid[] ids, CancellationToken ct) => ids.Length == 0 ? [] :
        await db.ControlEvidenceRevisions.AsNoTracking().Where(r => r.VesselId == vessel && r.Kind == "Evidence" && ids.Contains(r.Id) &&
            db.ControlEvidenceHeads.Any(x => x.VesselId == vessel && x.Kind == r.Kind && x.Id == r.Id && x.Revision == r.Revision) &&
            (r.FileId == null || db.StoredFiles.Any(f => f.Id == r.FileId && f.VesselId == vessel && f.Revision == r.FileRevision && f.Checksum == r.Checksum &&
                db.FileStages.Any(s => s.Id == f.Id && s.VesselId == vessel && s.PersonId == null && s.DocumentId == null && s.State == "CleanTransport")))).ToDictionaryAsync(r => r.Id, r => r.Revision, ct);
    internal static async Task<Dictionary<Guid, long>> Visible(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid[] ids, CancellationToken ct) => ids.Length == 0 || !DataTrustSignalSource.CanRead(actor) ? [] :
        await HumanReviewEndpoints.Visible(db, vessel, actor).Where(r => r.Kind == "Evidence" && ids.Contains(r.Id) &&
            db.ControlEvidenceHeads.Any(x => x.VesselId == vessel && x.Kind == r.Kind && x.Id == r.Id && x.Revision == r.Revision)).ToDictionaryAsync(r => r.Id, r => r.Revision, ct);
}

// CYP-004: the declared OT/IT inventory of a vessel or of a company. The company list needs tenant-wide rights.
public static class CyberAssetEndpoints
{
    private const string ReadAction = "CyberAssetRead", WriteAction = "CyberAssetCommand";

    public static void MapCyberAssets(this IEndpointRouteBuilder app)
    {
        var v = app.MapGroup("/api/v1/vessels/{vessel:guid}/cyber-assets").RequireAuthorization("DirectoryRead");
        v.MapGet("", (Guid vessel, HttpContext h, PoseidonDbContext db) => List(vessel, h, db)).WithName("CyberAssetList").Produces<CyberAssetList>();
        v.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => Save(vessel, h, db)).WithName("CyberAssetSave").Accepts<CyberAssetCommand>("application/json").Produces<CrewCommandOutcome>();
        v.MapGet("/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => History(vessel, id, h, db)).WithName("CyberAssetHistory").Produces<CyberAssetHistory>();
        v.MapPost("/{id:guid}/state", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => State(vessel, id, h, db))
            .WithName("CyberAssetState").Accepts<CyberStateCommand>("application/json").Produces<CrewCommandOutcome>();
        var c = app.MapGroup("/api/v1/cyber-company-assets").RequireAuthorization("DirectoryRead");
        c.MapGet("", (HttpContext h, PoseidonDbContext db) => CompanyList(h, db)).WithName("CyberCompanyAssetList").Produces<CyberCompanyAssetList>();
        c.MapPost("", (HttpContext h, PoseidonDbContext db) => CompanySave(h, db)).WithName("CyberCompanyAssetSave").Accepts<CyberCompanyAssetCommand>("application/json").Produces<CrewCommandOutcome>();
        c.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => History(null, id, h, db)).WithName("CyberCompanyAssetHistory").Produces<CyberAssetHistory>();
        c.MapPost("/{id:guid}/state", (Guid id, HttpContext h, PoseidonDbContext db) => State(null, id, h, db))
            .WithName("CyberCompanyAssetState").Accepts<CyberStateCommand>("application/json").Produces<CrewCommandOutcome>();
        // RAD-005: the digital infrastructure inventory of every vessel the reader may see (OP-01); ?vesselId= narrows it to one vessel.
        app.MapGet("/api/v1/cyber-assets", (HttpContext h, PoseidonDbContext db) => FleetList(h, db)).RequireAuthorization("DirectoryRead")
            .WithName("CyberFleetAssetList").Produces<CyberFleetAssetPage>();
    }

    internal static bool ReadsCompany(TrustedActor? a) => CyberAccess.ReadsAssets(a) && CyberAccess.Tenant(a);
    private static bool Writes(TrustedActor? a, Guid? vessel) => CyberAccess.ReadsAssets(a) && a!.HasWriteAttribution && a.Permissions.Contains(CyberAssetPolicy.WritePermission) &&
        (vessel is { } id ? a.CanEditVessel(id) : a.CanManage);

    private static bool Valid(CyberAssetContent? c) => c != null && CyberAccess.Key(c.Code) && CyberAccess.Line(c.Name, 160, true) && Text(c.Function, 500, false) &&
        (c.ItOt == null || CyberAssetPolicy.Classes.Contains(c.ItOt)) && CyberAssetPolicy.Criticalities.Contains(c.Criticality) && CyberAccess.Line(c.ZoneName, 120, false) &&
        CyberAccess.Line(c.ResponsibleRole, 160, false) && c.EquipmentId != Guid.Empty && Text(c.Notes, 2000, false) &&
        CyberAccess.Line(c.Manufacturer, 120, false) && CyberAccess.Line(c.Model, 120, false) && CyberAccess.Line(c.SoftwareVersion, 80, false) && CyberAccess.Line(c.TypeApproval, 160, false) &&
        (c.DeviceClass == null || CyberAssetPolicy.DeviceClasses.Contains(c.DeviceClass)) && (c.ConnectionState == null || CyberAssetPolicy.ConnectionStates.Contains(c.ConnectionState));

    private static CyberAssetDto Dto(CyberAsset a, CyberAssetContent c, bool equipment, string? label, Inventory rule) => new(a.Id, a.CompanyId, a.State, a.Revision, a.Version, equipment ? c : c with { EquipmentId = null },
        a.VesselId == null ? "NOT_LINKED" : !equipment ? "WITHHELD" : a.EquipmentId == null ? "NOT_LINKED" : "LINKED", label, a.SavedAt,
        CyberAssetPolicy.InventoryReview(c, rule.Policy.MaxAgeDays, rule.Today), CyberAssetPolicy.InventoryGaps(c, rule.Policy.MaxAgeDays, rule.Today));

    // QA RAD-005 m1/m2: the approved CYBER_INVENTORY_RULE of the company (none: no age limit, no dotted versions) and the day the age is counted to (UTC).
    private sealed record Inventory(CompanyRule? Approved, CyberAssetPolicy.InventoryRule Policy, DateOnly Today);
    private static async Task<Inventory> InventoryRule(HttpContext h, PoseidonDbContext db, CancellationToken ct)
    {
        var approved = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberInventory, ct);
        return new(approved, CyberAssetPolicy.Rule(approved == null ? null : CompanyRuleEndpoints.Content(approved)), DateOnly.FromDateTime(Now(h).UtcDateTime));
    }

    // RAD-005 / OP-01: every vessel in the reader's scope, or one with ?vesselId=. A vessel outside the scope answers like an unknown one (404);
    // company entries never appear here. Each row carries its vessel; the equipment link follows the equipment register right as in the vessel list.
    internal const int FleetLimit = 500;
    private static async Task<IResult> FleetList(HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        h.Response.Headers.CacheControl = "no-store";
        if (!CyberAccess.ReadsAssets(actor)) return await Fail(h, ReadAction, 403, "permission_denied");
        if (!OperationVesselList.KnownKeys(h.Request.Query) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter)) return await Fail(h, ReadAction, 400, "invalid_query");
        var reach = await OperationVesselList.Reach(db, actor!, filter, ct);
        if (reach == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var ids = reach.Ids;
        var rows = await db.CyberAssets.AsNoTracking().Where(a => a.VesselId != null && ids.Contains(a.VesselId.Value)).OrderBy(a => a.State).ThenBy(a => a.Code).ThenBy(a => a.Id)
            .Take(FleetLimit + 1).ToArrayAsync(ct);
        var shown = rows.Take(FleetLimit).ToArray(); var current = await CyberAccess.Current(db, CyberAssetPolicy.Kind, shown.ToDictionary(a => a.Id, a => a.Revision), ct);
        var readable = TechnicalScreenEndpoints.CanReadAssets(actor); var rule = await InventoryRule(h, db, ct);
        var linked = shown.Where(a => a.EquipmentId != null).Select(a => a.EquipmentId!.Value).Distinct().ToArray();
        var labels = !readable || linked.Length == 0 ? [] : (await db.Assets.AsNoTracking().Where(e => ids.Contains(e.VesselId) && linked.Contains(e.Id)).Select(e => new { e.Id, e.Code, e.Name }).ToArrayAsync(ct))
            .ToDictionary(e => e.Id, e => string.Join(" · ", new[] { e.Code, e.Name }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } label ? label : e.Id.ToString("N")[..8]);
        var items = shown.Select(a => {
            var vessel = reach.Named(a.VesselId!.Value);
            return new CyberFleetAssetDto(vessel.Id, vessel.Code, vessel.Name, Dto(a, CyberAccess.Content<CyberAssetContent>(current[a.Id]), readable, a.EquipmentId is { } e && labels.TryGetValue(e, out var l) ? l : null, rule));
        }).ToArray();
        var vessels = OperationVesselList.Describe(reach.Scoped, v => Writes(actor, v));
        await Audit(h, ReadAction, "Success", filter);
        return Results.Ok(new CyberFleetAssetPage(items, rows.Length > shown.Length, readable ? "AVAILABLE" : "WITHHELD", vessels, reach.Coverage,
            filter is { } f ? Writes(actor, f) : vessels.Any(v => v.CanWrite), CyberAssetPolicy.DeviceClasses, CyberAssetPolicy.ConnectionStates, CyberAssetPolicy.Criticalities,
            CompanyRuleEndpoints.Ref(rule.Approved), rule.Policy.MaxAgeDays, rule.Policy.DottedVersions));
    }

    private static async Task<IResult> List(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, CyberAccess.ReadsAssets(actor)) is { } denied) return denied;
        var rows = await db.CyberAssets.AsNoTracking().Where(a => a.VesselId == vessel).OrderBy(a => a.State).ThenBy(a => a.Code).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var shown = rows.Take(CyberAccess.Limit).ToArray(); var current = await CyberAccess.Current(db, CyberAssetPolicy.Kind, shown.ToDictionary(a => a.Id, a => a.Revision), ct);
        var readable = TechnicalScreenEndpoints.CanReadAssets(actor);
        var equipment = !readable ? [] : await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel).OrderBy(a => a.Code).ThenBy(a => a.Id).Take(500).Select(a => new { a.Id, a.Code, a.Name }).ToArrayAsync(ct);
        var rule = await InventoryRule(h, db, ct);
        var options = equipment.Select(e => new CyberOption(e.Id, string.Join(" · ", new[] { e.Code, e.Name }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } label ? label : e.Id.ToString("N")[..8])).ToArray();
        await Audit(h, ReadAction, "Success", vessel);
        return Results.Ok(new CyberAssetList(vessel, shown.Select(a => Dto(a, CyberAccess.Content<CyberAssetContent>(current[a.Id]), readable, options.FirstOrDefault(o => o.Id == a.EquipmentId)?.Label, rule)).ToArray(),
            rows.Length > shown.Length, readable ? "AVAILABLE" : "WITHHELD", options, Writes(actor, vessel)));
    }

    private static async Task<IResult> CompanyList(HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, null, ReadsCompany(actor)) is { } denied) return denied;
        var companies = await db.Companies.AsNoTracking().OrderBy(c => c.Code).Take(200).Select(c => new { c.Id, c.Code, c.Name }).ToArrayAsync(ct);
        var rows = await db.CyberAssets.AsNoTracking().Where(a => a.CompanyId != null).OrderBy(a => a.State).ThenBy(a => a.Code).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var shown = rows.Take(CyberAccess.Limit).ToArray(); var current = await CyberAccess.Current(db, CyberAssetPolicy.Kind, shown.ToDictionary(a => a.Id, a => a.Revision), ct);
        var rule = await InventoryRule(h, db, ct);
        await Audit(h, ReadAction, "Success", null);
        return Results.Ok(new CyberCompanyAssetList(companies.Select(c => new CyberOption(c.Id, $"{c.Code} · {c.Name}")).ToArray(),
            shown.Select(a => Dto(a, CyberAccess.Content<CyberAssetContent>(current[a.Id]), true, null, rule)).ToArray(), rows.Length > shown.Length, Writes(actor, null)));
    }

    private static async Task<IResult> History(Guid? vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h);
        if (await CyberAccess.Denied(h, db, ReadAction, vessel, vessel == null ? ReadsCompany(actor) : CyberAccess.ReadsAssets(actor)) is { } denied) return denied;
        if (!await db.CyberAssets.AnyAsync(a => a.Id == id && a.VesselId == vessel, ct)) return await Fail(h, ReadAction, 404, "resource_not_found");
        var rows = await CyberAccess.Revisions(db, CyberAssetPolicy.Kind, id).OrderByDescending(r => r.Revision).Take(CyberAccess.Limit + 1).ToArrayAsync(ct);
        var readable = TechnicalScreenEndpoints.CanReadAssets(actor);
        await Audit(h, ReadAction, "Success", id);
        return Results.Ok(new CyberAssetHistory(id, rows.Take(CyberAccess.Limit).Select(r => { var c = CyberAccess.Content<CyberAssetContent>(r);
            return new CyberAssetRevisionDto(r.Revision, r.State, r.Action, r.Reason, r.ActorId, r.ActorId == actor!.Id, r.SavedAt, readable ? c : c with { EquipmentId = null }); }).ToArray(), rows.Length > CyberAccess.Limit));
    }

    private static Task<IResult> Save(Guid vessel, HttpContext h, PoseidonDbContext db) =>
        Command<CyberAssetCommand>(h, db, WriteAction, "CyberAssetSave", vessel, a => Writes(a, vessel), new { }, c => c.Id != Guid.Empty && Valid(c.Content),
            (actor, c) => Apply(h, db, actor, vessel, null, c.Id, c.ExpectedVersion, c.Content));
    private static Task<IResult> CompanySave(HttpContext h, PoseidonDbContext db) =>
        Command<CyberCompanyAssetCommand>(h, db, WriteAction, "CyberCompanyAssetSave", null, a => Writes(a, null), new { }, c => c.Id != Guid.Empty && c.CompanyId != Guid.Empty && Valid(c.Content) && c.Content.EquipmentId == null,
            (actor, c) => Apply(h, db, actor, null, c.CompanyId, c.Id, c.ExpectedVersion, c.Content));

    private static async Task<Applied> Apply(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid? vessel, Guid? company, Guid id, uint? expected, CyberAssetContent c)
    {
        var ct = h.RequestAborted;
        // QA RAD-005 m1: only the software version field may hold a dotted four-part version, and only while the approved company rule allows it.
        var rule = await InventoryRule(h, db, ct);
        if ((CyberTextPolicy.Refusal(c.Name, c.Function, c.ZoneName, c.ResponsibleRole, c.Notes, c.Manufacturer, c.Model, c.TypeApproval) ??
            CyberTextPolicy.VersionRefusal(c.SoftwareVersion, rule.Policy.DottedVersions)) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
        // RAD-005: a check day after today (in UTC) is not a recorded fact.
        // QA RAD-005 m3: "not in the future" is judged against the latest calendar day anywhere (UTC+14), so a ship's local today is never refused.
        if (!CyberAssetPolicy.ValidInventory(c, DateOnly.FromDateTime(Now(h).UtcDateTime.AddHours(14)))) return new(await Fail(h, WriteAction, 400, "validation_failed", "lastVerifiedOn"));
        var head = await db.CyberAssets.SingleOrDefaultAsync(a => a.Id == id, ct);
        if (head == null && expected != null || head != null && (head.VesselId != vessel || head.CompanyId != company || head.Version != expected)) return new(await Fail(h, WriteAction, 409, "version_conflict"));
        if (head is { State: not CyberAssetPolicy.Declared }) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
        if (company != null && !await db.Companies.AnyAsync(x => x.Id == company, ct)) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
        if (await db.CyberAssets.AnyAsync(a => a.Id != id && a.VesselId == vessel && a.CompanyId == company && a.Code == c.Code, ct)) return new(await Fail(h, WriteAction, 409, "duplicate_code"));
        // Equipment may only be named by someone who may read the register. An author without that right cannot remove the link either.
        if (!TechnicalScreenEndpoints.CanReadAssets(actor)) {
            if (c.EquipmentId != null) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
            c = c with { EquipmentId = head?.EquipmentId };
        } else if (c.EquipmentId is { } equipment && !await db.Assets.AnyAsync(a => a.Id == equipment && a.VesselId == vessel, ct)) return new(await Fail(h, WriteAction, 400, "linked_resource_unavailable"));
        if (head == null) { head = new() { TenantId = actor.TenantId, Id = id, VesselId = vessel, CompanyId = company }; db.CyberAssets.Add(head); }
        else head.Revision = checked(head.Revision + 1);
        head.Code = c.Code; head.Name = c.Name; head.ItOt = c.ItOt; head.Criticality = c.Criticality; head.EquipmentId = c.EquipmentId; head.SavedAt = Now(h);
        head.DeviceClass = c.DeviceClass; head.ConnectionState = c.ConnectionState; head.LastVerifiedOn = c.LastVerifiedOn;
        db.CyberRevisions.Add(CyberAccess.Revision(CyberAssetPolicy.Kind, id, vessel, head.Revision, head.State, CyberAssetPolicy.Save, c, [], null, actor, head.SavedAt));
        await db.SaveChangesAsync(ct);
        return new(null, head.Id, head.Revision, head.Version);
    }

    private static Task<IResult> State(Guid? vessel, Guid id, HttpContext h, PoseidonDbContext db) =>
        Command<CyberStateCommand>(h, db, WriteAction, vessel == null ? "CyberCompanyAssetState" : "CyberAssetState", vessel, a => Writes(a, vessel), new { id },
            c => CyberAssetPolicy.Actions.Contains(c.Action) && CyberAccess.Reason(c.Reason, true),
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (CyberTextPolicy.Refusal(command.Reason) is { } refused) return new(await Fail(h, WriteAction, 422, refused));
                var head = await db.CyberAssets.SingleOrDefaultAsync(a => a.Id == id && a.VesselId == vessel, ct);
                if (head == null) return new(await Fail(h, WriteAction, 404, "resource_not_found"));
                if (head.Version != command.ExpectedVersion) return new(await Fail(h, WriteAction, 409, "version_conflict"));
                if (CyberAssetPolicy.Next(head.State, command.Action) is not { } next) return new(await Fail(h, WriteAction, 409, "invalid_transition"));
                var content = CyberAccess.Content<CyberAssetContent>(await CyberAccess.Revisions(db, CyberAssetPolicy.Kind, id).SingleAsync(r => r.Revision == head.Revision, ct));
                head.Revision = checked(head.Revision + 1); head.State = next; head.SavedAt = Now(h);
                db.CyberRevisions.Add(CyberAccess.Revision(CyberAssetPolicy.Kind, id, vessel, head.Revision, next, command.Action, content, [], command.Reason, actor, head.SavedAt));
                await db.SaveChangesAsync(ct);
                return new(null, head.Id, head.Revision, head.Version);
            });
}
