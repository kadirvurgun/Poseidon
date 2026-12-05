using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record TugNameDto(Guid Id, string Code, string Name);
// People: the accounts that can read the tug jobs of this vessel now. Name only with the personnel and the crew identity right; accounts themselves hold no name.
public sealed record TugPersonDto(Guid Id, string[] Roles, string? Name, string NameState);
public sealed record TugRoleDto(Guid Id, string? Bundle, string? Tr, string? En, bool Eligible);
public sealed record TugDirectoryDto(Guid VesselId, Guid ActorId, TugNameDto[] Tugs, bool HasMoreTugs, TugPersonDto[] People, TugRoleDto[] Roles);
// What the records of one tug say now. State: RECORDED | NOT_RECORDED for the fuel, AVAILABLE | ACCESS_REQUIRED for the crew. Attention: people with an open point in the advisory evaluation, null without the right to read it.
public sealed record TugFuelFactDto(string State, string? Quantity, string? Unit, DateOnly? LogDate, string? LogState);
public sealed record TugCrewPersonDto(Guid AssignmentId, string? Name, string NameState, string? Position, string? Rank, string Presence);
public sealed record TugCrewFactDto(string State, TugCrewPersonDto[] People, int? Attention, bool Truncated);
public sealed record TugJobFactDto(int Open, int NextFourHours, Guid? NextId, string? NextNumber, DateTimeOffset? NextStart);
public sealed record TugFactsDto(Guid VesselId, TugFuelFactDto Fuel, TugCrewFactDto Crew, TugJobFactDto Jobs, DateTimeOffset? LastSyncAt, DateTimeOffset ObservedAt);
public sealed record TugChoiceDto(Guid Id, string Label, string? State, long Revision);
// State: AVAILABLE | ACCESS_REQUIRED (the caller may not read the linked module).
public sealed record TugChoicesDto(Guid VesselId, string Field, string State, TugChoiceDto[] Items, bool HasMore);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugClosureRequestCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Outcome, [property: JsonRequired] string Note,
    [property: JsonRequired] Guid RuleId, [property: JsonRequired] RuleAnswer[] Answers)
{
    // The answer to every deviation the record names (a rejected check, a check without evidence). Left out when empty, so earlier commands keep their fingerprint.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public TugClosureDeviationAnswer[]? Deviations { get; init; }
}
// Sequence: the request this answer is about.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugClosureDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] long Sequence, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugClosureWithdrawCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] long Sequence, [property: JsonRequired] string Reason);

public sealed record TugRecordAssignmentDto(Guid TugId, string Role, string MasterAck, DateTimeOffset PlannedStart, DateTimeOffset PlannedEnd);
public sealed record TugRecordExecutionDto(Guid Id, Guid TugId, string State, string Verification, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, Guid StartedBy, int Evidence);
public sealed record TugClosureStepDto(long Sequence, string Action, string? Outcome, string? Note, string? Reason, RuleAnswer[] Answers, CompanyRuleRefDto? Rule, Guid ActorId, DateTimeOffset RecordedAt,
    TugClosureDeviationDto[] Deviations);
// Kind: REJECTED (another person rejected the record of the operation) | NO_EVIDENCE (checked without any evidence entry). Answer: what the request says about it.
// Reason: the text of the person who rejected the check (REJECTED only); the reader sees it because every tug of the job is visible to a person who asks or decides.
public sealed record TugClosureDeviationDto(Guid ExecutionId, Guid TugId, string Kind, string? Answer, string? Reason);
// Calculated from the records of the job. RiskState: LINKED | NONE | ACCESS_REQUIRED. ActualEnd stays empty while an execution runs or a tug is hidden from the reader.
public sealed record TugJobRecordDto(Guid VesselId, Guid JobId, uint Version, string Status, TugRecordAssignmentDto[] Assignments, Guid? LeadTug, Guid? TowMaster, string? Channel, string? StandbyChannel,
    Guid? PlanId, string? PlanState, long? PlanRevision, Guid? BriefingId, string? BriefingState, string? Weather, string? Wind, string? SeaState, string RiskState, string? RiskNo, Guid? RiskId, Guid? RiskVessel,
    DateTimeOffset? ActualStart, DateTimeOffset? ActualEnd, TugRecordExecutionDto[] Executions, int Evidence, bool HiddenTugs, DateTimeOffset? ClosedAt,
    CompanyRuleRefDto? Rule, string[] Blockers, TugClosureDeviationDto[] Deviations, TugClosureStepDto[] Steps, bool CanRequest, bool CanDecide, bool CanWithdraw,
    // Why the reader cannot decide an open request: PERMISSION_REQUIRED | PERSON_REQUIRED | TOOK_PART | TUG_NOT_VISIBLE; empty when nothing is open or the reader can decide.
    // CannotRequest: TUG_NOT_VISIBLE when the reader could ask but cannot see every tug of the job. Neither names the tug.
    string? CannotDecide, string? CannotRequest, DateTimeOffset? BriefingAt, string Meaning = "RecordCompleteness;NoSafetyStatement", string SourceVersion = TugJobClosurePolicy.SourceVersion);

// One job with the names of the people, tugs and roles in it, what can be chosen in its link fields, and its closing (60.02 paragraph 95-102).
public static class TugRecordEndpoints
{
    private const string DirectoryRead = "TugDirectoryRead", RecordRead = "TugJobRecordRead", Command = "TugClosureCommand"; private const int Page = 50, MaxIds = 60, MaxTugs = 500;
    public static readonly string[] Fields = ["TOWLINE", "EMERGENCY_RELEASE", "RISK_ASSESSMENT", "DEFECT", "ASSET", "CERTIFICATE"];
    public static readonly string[] DrydockFields = ["WORK_ORDER", "DEFECT", "CERTIFICATE", "SURVEY_CHECKLIST", "ASSET"];

    public static void MapTugRecord(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization("DirectoryRead");
        g.MapGet("/tug-directory", Directory).WithName("TugDirectory").Produces<TugDirectoryDto>();
        g.MapGet("/tug-facts", TugFacts).WithName("TugFacts").Produces<TugFactsDto>();
        g.MapGet("/drydock-choices", (HttpContext h, PoseidonDbContext db) => Choices(h, db, true)).WithName("DrydockChoices").Produces<TugChoicesDto>();
        g.MapGet("/tug-choices", (HttpContext h, PoseidonDbContext db) => Choices(h, db, false)).WithName("TugChoices").Produces<TugChoicesDto>();
        g.MapGet("/tug-jobs/{id:guid}/record", Record).WithName("TugJobRecord").Produces<TugJobRecordDto>();
        g.MapPost("/tug-jobs/{id:guid}/closure", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<TugClosureRequestCommand>(h, db, "TugClosureRequest", Command, true, id, null,
            (a, v) => Writes(h, a, v!.Value), _ => id, Request, (d, a, v, x, ct) => Found(h, d, a, v!.Value, x, ct))).WithName("TugClosureRequest").Accepts<TugClosureRequestCommand>("application/json").Produces<TugJobRecordDto>().Produces<RiskFailure>(422);
        g.MapPost("/tug-jobs/{id:guid}/closure/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<TugClosureDecisionCommand>(h, db, "TugClosureDecide", Command, true, id, null,
            (a, _) => Verifies(h, a), _ => id, Decide, (d, a, v, x, ct) => Found(h, d, a, v!.Value, x, ct))).WithName("TugClosureDecide").Accepts<TugClosureDecisionCommand>("application/json").Produces<TugJobRecordDto>().Produces<RiskFailure>(422);
        g.MapPost("/tug-jobs/{id:guid}/closure/withdrawal", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<TugClosureWithdrawCommand>(h, db, "TugClosureWithdraw", Command, true, id, null,
            (a, v) => Writes(h, a, v!.Value), _ => id, Withdraw, (d, a, v, x, ct) => Found(h, d, a, v!.Value, x, ct))).WithName("TugClosureWithdraw").Accepts<TugClosureWithdrawCommand>("application/json").Produces<TugJobRecordDto>();
    }

    private static bool Writes(HttpContext h, TrustedActor a, Guid vessel) => TugReadinessHttp.Write(a, vessel) && HumanMembership.Is(h, a);
    // The verifier needs the right and the vessel, not the right to edit the job.
    private static bool Verifies(HttpContext h, TrustedActor a) => a.CanReadTug && a.HasWriteAttribution && a.Permissions.Contains(TugJobClosurePolicy.ClosePermission) && HumanMembership.Is(h, a);

    // ---- names ----
    private static bool Reader(Membership m, Guid vessel)
    {
        var a = new TrustedActor(m.ActorId, m.TenantId, ActorResolver.TrustedPermissions(m.Permissions), m.TenantWideRead, m.TenantWideManage, m.VesselGrants ?? []);
        return a.CanReadTug && (a.TenantWideRead || a.TenantWideManage || a.VesselGrants.Any(g => g.VesselId == vessel));
    }
    // People of this company who can read the tug jobs of this vessel, from the same sources as HumanMembership.Is: a configured human account with exactly one
    // membership, or an invited account whose single persisted membership is active, came with an accepted invitation and is not also configured.
    internal static async Task<(Guid Id, string[] Roles)[]> People(HttpContext h, PoseidonDbContext db, Guid tenant, Guid vessel, CancellationToken ct)
    {
        var settings = h.RequestServices.GetRequiredService<FederationSettings>(); var members = settings.Memberships.Where(m => m.TenantId == tenant).ToLookup(m => m.ActorId);
        var configured = ManagementReviewEndpoints.People(h, tenant).Where(p => members[p.Id].All(m => Reader(m, vessel))).Select(p => (p.Id, p.Roles)).ToList();
        var rows = await db.AccountMemberships.AsNoTracking().Where(m => m.TenantId == tenant && m.Source == ProvisionedGrants.Source && m.Status == "Active" &&
                !db.AccountMemberships.Any(o => o.AccountId == m.AccountId && o.Id != m.Id) && db.MembershipInvitations.Any(i => i.MembershipId == m.Id && i.Status == "Accepted"))
            .Join(db.UserAccounts.AsNoTracking(), m => m.AccountId, u => u.Id, (m, u) => new { m.Id, m.AccountId, u.Issuer, u.Subject }).OrderBy(x => x.AccountId).Take(2000).ToArrayAsync(ct);
        rows = [.. rows.Where(r => r.Subject != null && !members.Contains(r.AccountId) && !settings.Memberships.Any(m => m.Issuer == r.Issuer && m.Subject == r.Subject))];
        var grants = await ProvisionedGrants.LoadAsync(db, [.. rows.Select(r => r.Id)], ct);
        foreach (var r in rows)
            if (grants.GetValueOrDefault(r.Id) is { } g && Reader(new Membership(r.Issuer, r.Subject!, r.AccountId, tenant, g.Permissions, g.TenantWideRead, g.TenantWideManage, g.VesselGrants), vessel))
                configured.Add((r.AccountId, [.. g.Bundles.Where(b => MembershipRoleBundles.Find(b) != null).Order(StringComparer.Ordinal)]));
        return [.. configured.OrderBy(p => string.Join(',', p.Roles), StringComparer.Ordinal).ThenBy(p => p.Id)];
    }
    internal static async Task<HashSet<Guid>> Readers(HttpContext h, PoseidonDbContext db, Guid tenant, Guid vessel, CancellationToken ct) => [.. (await People(h, db, tenant, vessel, ct)).Select(p => p.Id)];

    private static async Task<IResult> Directory(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, DirectoryRead, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (a?.CanReadTug != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, DirectoryRead, 403, "permission_denied");
        if (!await TugReadinessHttp.Tugs(db, a).AnyAsync(v => v.Id == vessel, ct)) return await RiskCommands.Fail(h, DirectoryRead, 404, "resource_not_found");
        var tugs = await TugReadinessHttp.Tugs(db, a).AsNoTracking().OrderBy(v => v.Name).ThenBy(v => v.Id).Take(MaxTugs + 1).Select(v => new TugNameDto(v.Id, v.Code, v.Name)).ToArrayAsync(ct);
        var people = await People(h, db, a.TenantId, vessel, ct); var ids = people.Select(p => p.Id).ToArray();
        // Which person an account belongs to is personnel data, and the name of that person follows the crew identity policy.
        var named = a.Permissions.Contains("hr.employment.read") && a.Permissions.Contains("crew.read"); var links = new Dictionary<Guid, Guid>(); var names = new Dictionary<Guid, HrPersonLabelDto>();
        if (named)
        {
            links = (await db.HrPersonAccounts.AsNoTracking().Where(l => l.State == "Active" && ids.Contains(l.AccountId)).Select(l => new { l.AccountId, l.PersonId }).ToArrayAsync(ct))
                .GroupBy(l => l.AccountId).Where(g => g.Select(l => l.PersonId).Distinct().Count() == 1).ToDictionary(g => g.Key, g => g.First().PersonId);
            var persons = links.Values.Distinct().ToArray(); names = (await db.Persons.AsNoTracking().Where(p => persons.Contains(p.Id)).ToArrayAsync(ct)).ToDictionary(p => p.Id, p => HrEndpoints.Label(h, a, p));
        }
        var config = h.RequestServices.GetRequiredService<IConfiguration>(); var owners = TugEndpoints.Owners(h, vessel);
        var used = await db.TugOwners.AsNoTracking().Where(o => o.VesselId == vessel).OrderBy(o => o.Id).Select(o => o.Id).Take(200).ToArrayAsync(ct);
        var roles = owners.Union(used).Select(id => {
            var local = WorkspaceRoleContext.Describe(a.TenantId, id.ToString("D"), config).Roles.SingleOrDefault();
            return new TugRoleDto(id, MembershipRoleBundles.All.SingleOrDefault(b => b.RoleId == id)?.Code, local?.Tr, local?.En, owners.Contains(id)); }).ToArray();
        await RiskCommands.Audit(h, DirectoryRead, "Success", vessel);
        return Results.Json(new TugDirectoryDto(vessel, a.Id, [.. tugs.Take(MaxTugs)], tugs.Length > MaxTugs, [.. people.Select(p => {
            var label = links.TryGetValue(p.Id, out var person) ? names.GetValueOrDefault(person) : null;
            return new TugPersonDto(p.Id, p.Roles, label?.DisplayName, !named ? "Restricted" : label?.NameState ?? "NotLinked"); })], roles), RiskCommands.Json);
    }

    // ---- facts of one tug ----
    private static async Task<IResult> TugFacts(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, true, out var tug)) return await RiskCommands.Fail(h, DirectoryRead, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (a?.CanReadTug != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, DirectoryRead, 403, "permission_denied");
        if (!await TugReadinessHttp.Tugs(db, a).AnyAsync(v => v.Id == tug, ct)) return await RiskCommands.Fail(h, DirectoryRead, 404, "resource_not_found");
        var now = RiskCommands.Now(h);
        // The last daily log that states a quantity. A newer log without one does not turn it into an empty tank.
        var fuel = new TugFuelFactDto("NOT_RECORDED", null, null, null, null);
        foreach (var log in await db.TugDailyLogs.AsNoTracking().Where(l => l.VesselId == tug).OrderByDescending(l => l.LogDate).ThenByDescending(l => l.SavedAt).Take(30).Select(l => new { l.LogDate, l.State, l.ContentJson }).ToArrayAsync(ct))
        {
            TugDailyFuel? stated; try { stated = JsonSerializer.Deserialize<TugDailyLogContent>(log.ContentJson, FieldOpsJson.Options)?.Fuel; } catch (JsonException) { continue; }
            if (stated?.Quantity == null) continue;
            fuel = new("RECORDED", stated.Quantity, stated.Unit, log.LogDate, log.State); break;
        }
        var synced = await db.TugDailyLogs.AsNoTracking().Where(l => l.VesselId == tug && l.CapturedAt != null).MaxAsync(l => (DateTimeOffset?)l.SyncedAt, ct);
        var crew = new TugCrewFactDto("ACCESS_REQUIRED", [], null, false);
        if (CrewComplianceEndpoints.CrewRead(a))
        {
            var today = DateOnly.FromDateTime(now.UtcDateTime); var window = new CrewEligibilityWindow(today, today); var found = await CrewPlanningEndpoints.Members(h, db, a, tug, window, ct); int? attention = null;
            if (a.Permissions.Contains("crew.eligibility.read"))
            {
                var evaluator = h.RequestServices.GetRequiredService<CrewEligibilityEvaluator>(); attention = 0;
                foreach (var assignment in found.Assignments) if ((await evaluator.CoreAsync(assignment, window, now, ct)).State != CrewEligibilityStates.Eligible) attention++;
            }
            crew = new("AVAILABLE", [.. found.Members.Select(m => new TugCrewPersonDto(m.AssignmentId, m.DisplayName, m.NameState, m.PositionCode, m.Rank, m.Presence))], attention, found.Truncated);
        }
        var jobs = db.TugJobs.AsNoTracking().Where(j => j.VesselId == tug && j.Status == TugJobLifecycle.Submitted); var soon = now.AddHours(4);
        var next = await jobs.Where(j => j.RequestedStart >= now).OrderBy(j => j.RequestedStart).ThenBy(j => j.Id).Select(j => new { j.Id, j.JobNumber, j.RequestedStart }).FirstOrDefaultAsync(ct);
        var dto = new TugFactsDto(tug, fuel, crew, new(await jobs.CountAsync(ct), await jobs.CountAsync(j => j.RequestedStart >= now && j.RequestedStart < soon, ct), next?.Id, next?.JobNumber, next?.RequestedStart), synced, now);
        await RiskCommands.Audit(h, DirectoryRead, "Success", tug);
        return Results.Json(dto, RiskCommands.Json);
    }

    // ---- choices ----
    // Options of a link field, or with ids the names of links that the caller already read. Every module is read with its own right.
    private static async Task<IResult> Choices(HttpContext h, PoseidonDbContext db, bool drydock)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; var q = h.Request.Query; var field = q["field"].ToString(); var search = q["search"].ToString().Trim(); var job = Guid.Empty;
        if (!RiskCommands.Query(h, true, out var vessel, ["field", "search", "job", "ids"]) || !(drydock ? DrydockFields : Fields).Contains(field) || search.Length > 100 || search.Any(char.IsControl) ||
            q.ContainsKey("job") && !Guid.TryParseExact(q["job"], "D", out job)) return await RiskCommands.Fail(h, DirectoryRead, 400, "invalid_query");
        Guid[]? ids = null;
        if (q.ContainsKey("ids"))
        {
            var parts = q["ids"].ToString().Split(','); ids = [.. parts.Select(p => Guid.TryParseExact(p, "D", out var id) ? id : Guid.Empty).Distinct()];
            if (parts.Length > MaxIds || ids.Contains(Guid.Empty)) return await RiskCommands.Fail(h, DirectoryRead, 400, "invalid_query");
        }
        var a = RiskCommands.Actor(h); if (a == null || !(drydock ? DrydockEndpoints.CanRead(a) : a.CanReadTug) || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, DirectoryRead, 403, "permission_denied");
        if (!await (drydock ? a.Scope(db.Vessels) : TugReadinessHttp.Tugs(db, a)).AnyAsync(v => v.Id == vessel, ct)) return await RiskCommands.Fail(h, DirectoryRead, 404, "resource_not_found");
        var available = field switch { "RISK_ASSESSMENT" => RiskAssessmentEndpoints.CanRead(a), "DEFECT" => DefectEndpoints.CanRead(a), "ASSET" => a.Permissions.Contains("equipment.read"), "CERTIFICATE" => CertificateReader.Read(a),
            "WORK_ORDER" => WorkOrderEndpoints.CanRead(a), "SURVEY_CHECKLIST" => PreSurveyChecklistEndpoints.Read(a), _ => true };
        var items = available ? await Find(db, a, vessel, job, field, ids, search == "" ? null : search, ct) : [];
        await RiskCommands.Audit(h, DirectoryRead, "Success", vessel);
        return Results.Json(new TugChoicesDto(vessel, field, available ? "AVAILABLE" : "ACCESS_REQUIRED", [.. items.Take(ids == null ? Page : MaxIds)], ids == null && items.Length > Page), RiskCommands.Json);
    }

    private static string? Day(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static TugChoiceDto Choice(Guid id, long revision, string? state, params string?[] parts) => new(id, ReferenceText.Name(ReferenceText.Join(parts), revision), state, revision);
    private static async Task<TugChoiceDto[]> Find(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid job, string field, Guid[]? ids, string? search, CancellationToken ct)
    {
        switch (field)
        {
            case "TOWLINE" or "EMERGENCY_RELEASE":
                var kind = field == "TOWLINE" ? "Towline" : "EmergencyRelease";
                return await Pick(db.TowEquipmentItems.AsNoTracking().Where(x => x.VesselId == vessel && x.Kind == kind && (ids == null || ids.Contains(x.Id))).OrderBy(x => x.Label).ThenBy(x => x.Id),
                    x => Choice(x.Id, x.Revision, x.Condition, x.Label, x.SwlTonnes is { } swl ? swl.ToString("0.##", CultureInfo.InvariantCulture) + " t" : null, Day(x.NextTestDue)), search, ct);
            case "RISK_ASSESSMENT":
                var plan = job == Guid.Empty ? null : await db.TowagePlans.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == vessel && p.JobId == job, ct);
                Guid[] allowed = [vessel, .. plan == null ? [] : TowageReader.PlanContent(plan.ContentJson).Tugs.Select(t => t.TugId)]; var scoped = a.Scope(db.Vessels).Select(v => v.Id);
                return await Pick(db.RiskAssessments.AsNoTracking().Where(r => allowed.Contains(r.VesselId) && scoped.Contains(r.VesselId) && (ids == null || ids.Contains(r.Id)))
                        .OrderBy(r => r.State == RiskPolicy.Approved ? 0 : 1).ThenByDescending(r => r.SavedAt).ThenBy(r => r.Id),
                    r => Choice(r.Id, r.Revision, r.State, r.AssessmentNo, JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json)?.Title), search, ct);
            case "DEFECT":
                return await Pick(db.Defects.AsNoTracking().Where(d => d.VesselId == vessel && (ids == null || ids.Contains(d.Id))).OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id), d => {
                    var f = DefectPolicy.ReadFields(d.FieldsJson);
                    return Choice(d.Id, d.Revision, null, f.GetValueOrDefault("defect_no")?.Value, ReferenceText.Short(f.GetValueOrDefault("failure_consequence")?.Value), ReferenceText.Day(d.SavedAt)); }, search, ct);
            case "WORK_ORDER":
                return await Pick(db.WorkOrders.AsNoTracking().Where(w => w.VesselId == vessel && (ids == null || ids.Contains(w.Id))).OrderByDescending(w => w.SavedAt).ThenBy(w => w.Id), w => {
                    var f = WorkOrderPolicy.ReadFields(w.FieldsJson);
                    return Choice(w.Id, w.Revision, null, f.GetValueOrDefault("work_order_no")?.Value, ReferenceText.Short(f.GetValueOrDefault("description")?.Value), ReferenceText.Day(w.SavedAt)); }, search, ct);
            case "SURVEY_CHECKLIST":
                return await Pick(PreSurveyChecklistEndpoints.Visible(db, a, vessel).Where(x => ids == null || ids.Contains(x.ChecklistId)).OrderByDescending(x => x.SavedAt).ThenBy(x => x.ChecklistId),
                    x => Choice(x.ChecklistId, x.Revision, null, x.TemplateCode, ReferenceText.Day(x.SavedAt)), search, ct);
            case "ASSET":
                return await Pick(db.Assets.AsNoTracking().Where(x => x.VesselId == vessel && (ids == null || ids.Contains(x.Id))).OrderBy(x => x.Code).ThenBy(x => x.Id),
                    x => ids == null && x.Details?.Status == AssetDetails.Retired ? null : Choice(x.Id, x.Revision, null, x.Code, x.Name, x.Location), search, ct);
            default:
                return await Pick(CertificateReader.Visible(db, a, vessel).Where(x => ids == null || ids.Contains(x.CertificateId)).OrderByDescending(x => x.SavedAt).ThenBy(x => x.CertificateId), x => {
                    var c = CertificateReader.Content(x); var d = c.Metadata.Declaration; return Choice(x.CertificateId, x.Revision, null, c.DocumentName, d.CertificateTypeReference, Day(d.ExpiryDate)); }, search, ct);
        }
    }
    // Read one by one until a page is full: the names come from stored text the database cannot search, and one row that cannot be read is left out.
    private static async Task<TugChoiceDto[]> Pick<T>(IQueryable<T> rows, Func<T, TugChoiceDto?> choice, string? search, CancellationToken ct)
    {
        var items = new List<TugChoiceDto>();
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(ct))
        {
            TugChoiceDto? item; try { item = choice(row); } catch (Exception ex) when (ex is InvalidDataException or JsonException) { continue; }
            if (item != null && ReferenceText.Matches(item.Label, search)) items.Add(item);
            if (items.Count > MaxIds) break;
        }
        return [.. items];
    }

    // ---- job record ----
    private static async Task<IResult> Record(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, true, out var vessel)) return await RiskCommands.Fail(h, RecordRead, 400, "invalid_query", id);
        var a = RiskCommands.Actor(h); if (a?.CanReadTug != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, RecordRead, 403, "permission_denied", id);
        if (await Found(h, db, a, vessel, id, ct) is not { } dto) return await RiskCommands.Fail(h, RecordRead, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, RecordRead, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }

    private sealed record JobFacts(TugClosureFacts Facts, TowageExecution[] Executions, TugAssignmentProposal[] Assignments)
    {
        public Guid[] Tugs => [.. Executions.Select(x => x.TugId).Union(Assignments.Select(p => p.TugId))];
    }
    // QA M7: asking and deciding answer for every operation of the job, so the person has to see every tug of it.
    private static async Task<bool> SeesEveryTug(PoseidonDbContext db, TrustedActor a, JobFacts f, CancellationToken ct)
    {
        var tugs = f.Tugs; return tugs.Length == await TugReadinessHttp.Tugs(db, a).CountAsync(v => tugs.Contains(v.Id), ct);
    }
    // The text of the latest rejection of each operation, read from its ledger.
    private static async Task<Dictionary<Guid, string?>> Rejections(PoseidonDbContext db, Guid[] executions, CancellationToken ct)
    {
        var rows = await db.TowageExecutionEvents.AsNoTracking().Where(e => executions.Contains(e.ExecutionId) && e.Kind == "VERIFICATION_REJECTED").Select(e => new { e.ExecutionId, e.Sequence, e.PayloadJson }).ToArrayAsync(ct);
        return rows.GroupBy(r => r.ExecutionId).ToDictionary(g => g.Key, g => { try { return TowageExecutionPolicy.Payload(g.MaxBy(r => r.Sequence)!.PayloadJson).Reason; } catch (Exception e) when (e is JsonException or InvalidDataException) { return null; } });
    }
    private static async Task<JobFacts> Facts(PoseidonDbContext db, TugJob job, CancellationToken ct)
    {
        var executions = await db.TowageExecutions.AsNoTracking().Where(x => x.VesselId == job.VesselId && x.JobId == job.Id).OrderBy(x => x.StartedAt).ThenBy(x => x.Id).ToArrayAsync(ct);
        var ids = executions.Select(x => x.Id).ToArray();
        var evidence = await db.TowageExecutionEvents.AsNoTracking().Where(e => ids.Contains(e.ExecutionId) && e.Kind == "EVIDENCE").GroupBy(e => e.ExecutionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var assignments = await db.TugAssignmentProposals.AsNoTracking().Where(p => p.VesselId == job.VesselId && p.JobId == job.Id && p.State == TugAssignmentWorkflow.Proposed).OrderBy(p => p.PlannedStart).ThenBy(p => p.Id).ToArrayAsync(ct);
        return new(new(job.Status, [.. assignments.Where(p => p.MasterAck == TugAssignmentWorkflow.Accepted).Select(p => p.TugId).Distinct()], [.. executions.Select(x => new TugClosureExecution(x.Id, x.TugId, x.Revision, x.State) { Verification = x.VerificationState, Evidence = evidence.GetValueOrDefault(x.Id) })]), executions, assignments);
    }
    // Everybody who wrote or submitted a version of the job, asked to close it, or started or ended the work it reports on.
    private static async Task<Guid[]> Authors(PoseidonDbContext db, TugJob job, TowageExecution[] executions, CancellationToken ct)
    {
        string[] actions = ["TugSave", "TugSubmit", "TugCancel"];
        var saved = await db.TugJobRevisions.AsNoTracking().Where(r => r.VesselId == job.VesselId && r.JobId == job.Id && r.ActorId != null).Select(r => r.ActorId!.Value).Distinct().ToArrayAsync(ct);
        var receipts = await db.CommandReceipts.AsNoTracking().Where(r => r.ResourceId == job.Id && actions.Contains(r.Action)).Select(r => r.ActorId).Distinct().ToArrayAsync(ct);
        var asked = await db.TugJobClosures.AsNoTracking().Where(c => c.VesselId == job.VesselId && c.JobId == job.Id && c.Action == TugJobClosurePolicy.Request).Select(c => c.ActorId).Distinct().ToArrayAsync(ct);
        return [.. saved.Union(receipts).Union(asked).Union(executions.Select(x => x.StartedBy)).Union(executions.Where(x => x.EndedBy != null).Select(x => x.EndedBy!.Value)).Order()];
    }
    private static Task<TugJobClosure?> Latest(PoseidonDbContext db, Guid vessel, Guid job, CancellationToken ct) =>
        db.TugJobClosures.AsNoTracking().Where(c => c.VesselId == vessel && c.JobId == job).OrderByDescending(c => c.Sequence).FirstOrDefaultAsync(ct);

    private static async Task<object?> Found(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, Guid id, CancellationToken ct)
    {
        if (!await TugReadinessHttp.Tugs(db, a).AnyAsync(v => v.Id == vessel, ct) || await db.TugJobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id && j.VesselId == vessel, ct) is not { } job) return null;
        var f = await Facts(db, job, ct); var towage = await TowageReader.Read(db, a, vessel, id, ct); var plan = towage.Plan; var briefing = towage.Briefing?.Content;
        Guid[] tugs = [.. f.Executions.Select(x => x.TugId).Union(f.Assignments.Select(p => p.TugId)).Union(plan?.Content.Tugs.Select(t => t.TugId) ?? [])];
        var visible = (await TugReadinessHttp.Tugs(db, a).Where(v => tugs.Contains(v.Id)).Select(v => v.Id).ToArrayAsync(ct)).ToHashSet(); var hidden = visible.Count != tugs.Length;
        // The plan names its tugs; with a tug the reader cannot see it stays closed, as on the plan screen.
        if (plan != null && plan.Content.Tugs.Any(t => !visible.Contains(t.TugId))) plan = null;
        var shown = f.Executions.Where(x => visible.Contains(x.TugId)).ToArray(); var shownIds = shown.Select(x => x.Id).ToArray();
        var evidence = await db.TowageExecutionEvents.AsNoTracking().Where(e => shownIds.Contains(e.ExecutionId) && e.Kind == "EVIDENCE").GroupBy(e => e.ExecutionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var lead = plan?.Content.Tugs.SingleOrDefault(t => t.Coordinating)?.TugId ?? f.Assignments.Where(p => visible.Contains(p.TugId) && p.Role == "Lead").Select(p => (Guid?)p.TugId).FirstOrDefault();
        var scoped = a.Scope(db.Vessels).Select(v => v.Id);
        var risk = briefing?.RiskAssessmentId is { } riskId && towage.RiskReadable ? await db.RiskAssessments.AsNoTracking().Where(r => r.Id == riskId && scoped.Contains(r.VesselId)).Select(r => new { r.Id, r.AssessmentNo, r.VesselId }).SingleOrDefaultAsync(ct) : null;
        var closures = await db.TugJobClosures.AsNoTracking().Where(c => c.VesselId == vessel && c.JobId == id).OrderBy(c => c.Sequence).ToArrayAsync(ct);
        var ruleIds = closures.Select(c => c.RuleId).Distinct().ToArray(); var rules = await db.CompanyRules.AsNoTracking().Where(r => ruleIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var current = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.TugClosure, ct); var open = TugJobClosurePolicy.Open(closures.LastOrDefault()?.Action); var submitted = job.Status == TugJobLifecycle.Submitted;
        var writes = submitted && Writes(h, a, vessel); Guid[] authors = submitted && open ? await Authors(db, job, f.Executions, ct) : []; var verifies = submitted && open && Verifies(h, a) && !authors.Contains(a.Id);
        // Only the person who asked takes the request back.
        var asker = open && closures[^1].ActorId == a.Id;
        var blind = f.Tugs.Any(t => !visible.Contains(t)); var mayDecide = verifies; verifies = verifies && !blind;
        var cannot = !submitted || !open || verifies ? null : !(a.CanReadTug && a.HasWriteAttribution && a.Permissions.Contains(TugJobClosurePolicy.ClosePermission)) ? "PERMISSION_REQUIRED" : !HumanMembership.Is(h, a) ? "PERSON_REQUIRED"
            : mayDecide ? "TUG_NOT_VISIBLE" : "TOOK_PART";
        var mayAsk = writes && !open && current != null; var reasons = await Rejections(db, shownIds, ct);
        return new TugJobRecordDto(vessel, id, job.Version, job.Status, [.. f.Assignments.Where(p => visible.Contains(p.TugId)).Select(p => new TugRecordAssignmentDto(p.TugId, p.Role, p.MasterAck, p.PlannedStart, p.PlannedEnd))], lead,
            lead == null ? null : briefing?.Participants.Where(p => p.Role == "TUG_MASTER" && p.TugId == lead).Select(p => (Guid?)p.ActorId).FirstOrDefault(), plan?.Content.Communication.PrimaryChannel, plan?.Content.Communication.StandbyChannel,
            plan?.Id, plan?.State, plan?.Revision, towage.Briefing?.Id, towage.Briefing?.State, briefing?.Weather, briefing?.Wind, briefing?.SeaState,
            briefing?.RiskAssessmentId == null ? "NONE" : risk == null ? "ACCESS_REQUIRED" : "LINKED", risk?.AssessmentNo, risk?.Id, risk?.VesselId,
            shown.Length == 0 ? null : shown.Min(x => x.StartedAt), hidden || shown.Length == 0 || shown.Any(x => x.EndedAt == null) ? null : shown.Max(x => x.EndedAt),
            [.. shown.Select(x => new TugRecordExecutionDto(x.Id, x.TugId, x.State, x.VerificationState, x.StartedAt, x.EndedAt, x.StartedBy, evidence.GetValueOrDefault(x.Id)))], evidence.Values.Sum(), hidden, job.ClosedAt,
            CompanyRuleEndpoints.Ref(current), TugJobLifecycle.Final(job.Status) ? [] : TugJobClosurePolicy.Blockers(f.Facts, null),
            TugJobLifecycle.Final(job.Status) ? [] : [.. TugJobClosurePolicy.Deviations(f.Facts).Select(d => (d, x: f.Facts.Executions.Single(e => e.Id == d.Execution))).Where(p => visible.Contains(p.x.TugId)).Select(p => new TugClosureDeviationDto(p.d.Execution, p.x.TugId, p.d.Kind, null, Reason(p.d.Kind, p.d.Execution)))],
            [.. closures.Select(c => new TugClosureStepDto(c.Sequence, c.Action, c.Outcome, c.Note, c.Reason, Stored<RuleAnswer>(c.AnswersJson), CompanyRuleEndpoints.Ref(rules.GetValueOrDefault(c.RuleId)), c.ActorId, c.RecordedAt,
                [.. Stored<TugClosureExecution>(c.ExecutionsJson).Where(x => x.Answer != null && visible.Contains(x.TugId)).Select(x => new TugClosureDeviationDto(x.Id, x.TugId, x.Deviation ?? "", x.Answer, Reason(x.Deviation, x.Id)))]))],
            mayAsk && !blind, verifies, writes && asker, cannot, mayAsk && blind ? "TUG_NOT_VISIBLE" : null, towage.BriefingRow?.SavedAt);
        string? Reason(string? kind, Guid execution) => kind == TugJobClosurePolicy.Rejected ? reasons.GetValueOrDefault(execution) : null;
    }
    private static T[] Stored<T>(string json) => JsonSerializer.Deserialize<T[]>(json, RiskCommands.Json) ?? [];

    // ---- closing ----
    private static async Task<(TugJob? Job, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, uint version)
    {
        var job = await TugReadinessHttp.Tugs(c.Db, c.Actor).AnyAsync(v => v.Id == c.Vessel, c.Ct) ? await c.Db.TugJobs.SingleOrDefaultAsync(j => j.Id == c.RouteId && j.VesselId == c.Vessel, c.Ct) : null;
        return job == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : job.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (job, null);
    }
    private static TugJobClosure Step<T>(RiskContext<T> c, TugJob job, long sequence, string action, CompanyRule rule) => new() { TenantId = job.TenantId, VesselId = job.VesselId, Id = Guid.NewGuid(), JobId = job.Id, Sequence = sequence,
        JobRevision = job.Revision, Action = action, RuleId = rule.Id, RuleRevision = rule.Revision, ActorId = c.Actor.Id, RecordedAt = c.Now };

    private static async Task<RiskOutcome> Request(RiskContext<TugClosureRequestCommand> c)
    {
        var cmd = c.Command; var (job, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (!TugJobClosurePolicy.Outcomes.Contains(cmd.Outcome) || !TugJobClosurePolicy.Note(cmd.Note)) return RiskOutcome.Fail(400, "validation_failed");
        var latest = await Latest(c.Db, job!.VesselId, job.Id, c.Ct);
        if (job.Status != TugJobLifecycle.Submitted || TugJobClosurePolicy.Open(latest?.Action)) return RiskOutcome.Fail(409, "invalid_state");
        if (await CompanyRuleEndpoints.Current(c.Db, CompanyRulePolicy.TugClosure, c.Ct) is not { } rule) return RiskOutcome.Fail(422, "rule_not_approved");
        if (rule.Id != cmd.RuleId) return RiskOutcome.Fail(409, "rule_changed");
        var items = CompanyRuleEndpoints.Content(rule).Items; if (!CompanyRulePolicy.ValidAnswers(items, cmd.Answers, CompanyRulePolicy.CheckAnswers)) return RiskOutcome.Fail(400, "validation_failed");
        var jobFacts = await Facts(c.Db, job, c.Ct); if (!await SeesEveryTug(c.Db, c.Actor, jobFacts, c.Ct)) return RiskOutcome.Fail(403, "tug_not_visible");
        var facts = jobFacts.Facts; string[] missing = [.. TugJobClosurePolicy.Blockers(facts, cmd.Outcome), .. CompanyRulePolicy.Open(items, cmd.Answers).Select(k => "rule:" + k)];
        // A deviation that can no longer be corrected is answered in the request; the person who decides reads the answer.
        var deviations = TugJobClosurePolicy.Deviations(facts); var given = cmd.Deviations ?? [];
        if (given.Any(a => deviations.All(d => d.Execution != a.ExecutionId)) || given.GroupBy(a => a.ExecutionId).Any(g => g.Count() > 1)) return RiskOutcome.Fail(400, "validation_failed");
        if (missing.Length > 0) return RiskOutcome.Fail(422, "tug_closure_open_points", missing);
        string[] unanswered = [.. deviations.Where(d => !given.Any(a => a.ExecutionId == d.Execution && TugJobClosurePolicy.Note(a.Text))).Select(d => "deviation:" + d.Execution)];
        if (unanswered.Length > 0) return RiskOutcome.Fail(422, "tug_closure_deviation_unanswered", unanswered);
        facts = facts with { Executions = [.. facts.Executions.Select(x => deviations.FirstOrDefault(d => d.Execution == x.Id) is { Kind: { } kind } ? x with { Deviation = kind, Answer = given.Single(a => a.ExecutionId == x.Id).Text } : x)] };
        var step = Step(c, job, (latest?.Sequence ?? 0) + 1, TugJobClosurePolicy.Request, rule); step.Outcome = cmd.Outcome; step.Note = cmd.Note;
        step.AnswersJson = JsonSerializer.Serialize(cmd.Answers, RiskCommands.Json); step.ExecutionsJson = JsonSerializer.Serialize(facts.Executions, RiskCommands.Json);
        c.Db.TugJobClosures.Add(step); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(job.Id, step.Sequence);
    }

    private static Task<RiskOutcome> Withdraw(RiskContext<TugClosureWithdrawCommand> c) => Answer(c, c.Command.ExpectedVersion, c.Command.Sequence, TugJobClosurePolicy.Withdraw, c.Command.Reason);
    private static Task<RiskOutcome> Decide(RiskContext<TugClosureDecisionCommand> c) => c.Command.Decision == TugJobClosurePolicy.Withdraw ? Task.FromResult(RiskOutcome.Fail(400, "validation_failed")) :
        Answer(c, c.Command.ExpectedVersion, c.Command.Sequence, c.Command.Decision, c.Command.Reason);

    private static async Task<RiskOutcome> Answer<T>(RiskContext<T> c, uint version, long sequence, string decision, string reason)
    {
        var (job, failure) = await Tracked(c, version); if (failure != null) return failure;
        var latest = await Latest(c.Db, job!.VesselId, job.Id, c.Ct); var f = await Facts(c.Db, job, c.Ct); var authors = await Authors(c.Db, job, f.Executions, c.Ct);
        var refusal = job.Status != TugJobLifecycle.Submitted ? "invalid_state" : TugJobClosurePolicy.Decide(latest?.Action, decision, reason, c.Actor.Id, authors);
        if (refusal != null) return RiskOutcome.Fail(refusal switch { "invalid_state" => 409, "separation_of_duties" => 403, _ => 400 }, refusal);
        if (decision == TugJobClosurePolicy.Withdraw && latest!.ActorId != c.Actor.Id) return RiskOutcome.Fail(403, "separation_of_duties");
        if (decision != TugJobClosurePolicy.Withdraw && !await SeesEveryTug(c.Db, c.Actor, f, c.Ct)) return RiskOutcome.Fail(403, "tug_not_visible");
        if (latest!.Sequence != sequence || latest.JobRevision != job.Revision) return RiskOutcome.Fail(409, "version_conflict");
        var rule = (await CompanyRuleEndpoints.Pinned(c.Db, latest.RuleId, c.Ct))!;
        if (decision == TugJobClosurePolicy.Close)
        {
            // The work the request reports on must still be exactly this work; a later check of it by another person is fine.
            var asked = Stored<TugClosureExecution>(latest.ExecutionsJson);
            if (!TugJobClosurePolicy.SameWork(f.Facts.Executions, asked) || !TugJobClosurePolicy.Covered(f.Facts, asked)) return RiskOutcome.Fail(409, "tug_closure_execution_changed");
            if (TugJobClosurePolicy.Blockers(f.Facts, latest.Outcome) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "tug_closure_open_points", missing);
            // A newer version of the rule does not hurt a request made under the older one; a withdrawn rule does.
            if (rule.State is not (CompanyRulePolicy.Approved or CompanyRulePolicy.Superseded)) return RiskOutcome.Fail(409, "rule_changed");
        }
        var step = Step(c, job, latest.Sequence + 1, decision, rule); step.Reason = reason; if (decision != TugJobClosurePolicy.Withdraw) step.AuthorsJson = JsonSerializer.Serialize(authors, RiskCommands.Json);
        c.Db.TugJobClosures.Add(step); await c.Db.SaveChangesAsync(c.Ct);
        if (decision == TugJobClosurePolicy.Close)
        {
            // Written after the step: the database accepts a closed job only behind its CLOSE step. The text of the job stays as it was submitted.
            var current = await c.Db.TugJobRevisions.AsNoTracking().SingleAsync(r => r.JobId == job.Id && r.VesselId == job.VesselId && r.Revision == job.Revision, c.Ct);
            job.Status = TugJobLifecycle.Closed; job.ClosedAt = job.SavedAt = c.Now; job.Revision = checked(job.Revision + 1);
            var snapshot = job.Snapshot(c.Actor.Id); snapshot.ContentJson = current.ContentJson; snapshot.SourceVersion = current.SourceVersion; c.Db.TugJobRevisions.Add(snapshot); await c.Db.SaveChangesAsync(c.Ct);
        }
        return RiskOutcome.Ok(job.Id, step.Sequence);
    }
}
