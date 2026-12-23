using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UXF-06 (PO UAT 21.12.2026 "Kullanım sağlığı bomboş ekran"): who uses the product and which modules are used, counted from what the
// system really recorded (sign-in sessions and the audited SaveChanges rows). Counts only: no record content, no request values.
// Nothing is estimated: a module without a recorded row shows zero, a person without a recorded sign-in has no sign-in date.
public sealed record UsageModuleDto(string Module, int Created30, int Changes30, int? ActiveUsers30, DateTimeOffset? LastActivityAt, bool EverUsed, bool PrivateActors);
// Status: ACTIVE (seen in the last 30 days), INACTIVE (signed in before, not in the last 30 days), NEVER_SIGNED_IN.
public sealed record UsageUserDto(Guid AccountId, string? Login, DateTimeOffset? LastSignInAt, DateTimeOffset? LastSeenAt, int SignIns30, int Changes30, string[] Modules30, string Status);
public sealed record UsageHealthDto(DateTimeOffset AsOf, int Accounts, int ActiveUsers7, int ActiveUsers30, int SignIns7, int SignIns30, int Created30, int ModulesUsed30,
    int ModulesNeverUsed, int NeverSignedIn, bool HasData, UsageModuleDto[] Modules, UsageUserDto[] Users);

public static class UsageHealthEndpoints
{
    public const string Action = "UsageHealthRead";
    public const string Active = "ACTIVE", Inactive = "INACTIVE", NeverSignedIn = "NEVER_SIGNED_IN";

    // Closed map of audited record types to the module that owns them. Head: a new row of this type is one new business record (its
    // revision and event rows are changes, not new records). A CLR rename breaks the build here, not the screen.
    internal sealed record Kind(string Module, bool Head);
    internal static readonly IReadOnlyDictionary<string, Kind> Types = Build(new (string Module, string[] Heads, string[] Others)[]
    {
        ("fleet", [nameof(Vessel), nameof(Company)], [nameof(VesselProfile)]),
        ("tug", [nameof(TugJob)], [nameof(TugJobRevision), nameof(TugAssignment), nameof(TugDraftPlan), nameof(TugDraftPlanRevision), nameof(TugDraftPlanTug), nameof(TugProfile), nameof(TugReadinessDecision)]),
        ("daily_operations", [nameof(DailyOperation), nameof(ShipOperation)], []),
        ("certificates", [nameof(VesselCertificate)], [nameof(CertificateRenewal)]),
        ("regulatory", [nameof(RegulatoryDraft), nameof(RegisterDraft)], [nameof(RegulatoryDraftRevision), nameof(RegisterRevision)]),
        ("documents", [nameof(ControlledDocument), nameof(StoredFile)], [nameof(FileStage)]),
        ("maintenance", [nameof(MaintenanceJob), nameof(WorkOrder)], [nameof(WorkOrderRevision), nameof(WorkOrderExecution), nameof(WorkOrderExecutionRevision)]),
        ("defects", [nameof(Defect)], [nameof(DefectRevision), nameof(DefectLifecycle), nameof(DefectLifecycleRecord)]),
        ("safety_events", [nameof(SafetyEvent)], [nameof(SafetyEventRevision), nameof(SafetyEventTriage), nameof(SafetyInvestigation), nameof(SafetyInvestigationRevision), nameof(SafetyInvestigationDecision)]),
        ("permits", [nameof(WorkPermit), nameof(SimopsReview)], [nameof(WorkPermitEvent), nameof(WorkPermitIsolation), nameof(WorkPermitGasReading), nameof(SimopsReviewEvent)]),
        ("risk", [nameof(RiskAssessment), nameof(RiskTemplate)], [nameof(RiskAssessmentRevision), nameof(RiskAssessmentDecision), nameof(RiskAssessmentAcknowledgement), nameof(RiskPeriodicReview),
            nameof(RiskTemplateRevision), nameof(RiskTemplateDecision), nameof(RiskTemplateSuggestion), nameof(RiskMethod)]),
        ("moc", [nameof(MocRecord)], [nameof(MocRevision), nameof(MocDecision), nameof(MocVessel), nameof(MocImpactAssessment), nameof(MocStep)]),
        ("ideas", [nameof(IdeaRecord)], [nameof(IdeaEvent), nameof(IdeaEvaluation)]),
        ("workflow", [nameof(WorkflowDefinition)], [nameof(WorkflowTask), nameof(WorkflowInstanceEvent), nameof(WorkflowDefinitionDecision), nameof(WorkflowSettingDecision)]),
        ("integrations", [nameof(IntegrationDefinition)], [nameof(IntegrationDefinitionDecision)]),
        ("reports", [nameof(ReportDefinition)], [nameof(ReportSchedule), nameof(ReportRun)]),
        ("definitions", [nameof(TenantDefinition)], []),
        ("hr", [nameof(Person), nameof(Employment), nameof(HrLeaveRequest), nameof(HrAbsence), nameof(HrContract), nameof(HrTransfer), nameof(HrDepartment), nameof(HrShiftRoster)],
            [nameof(PersonFieldRevision), nameof(HrExitPlan), nameof(HrPlacement), nameof(HrAssignment), nameof(HrLeaveBalanceEntry), nameof(HrRuleSet), nameof(HrShiftTemplate)]),
    });
    internal static readonly string[] Modules = [.. Types.Values.Select(k => k.Module).Distinct()];
    // A safety report and an idea may be anonymous: who wrote in these modules is never counted or listed per person.
    internal static readonly string[] PrivateModules = ["safety_events", "ideas"];

    private static Dictionary<string, Kind> Build((string Module, string[] Heads, string[] Others)[] rows)
    {
        var map = new Dictionary<string, Kind>(StringComparer.Ordinal);
        foreach (var (module, heads, others) in rows)
        {
            foreach (var t in heads) map.Add(t, new(module, true));
            foreach (var t in others) map.Add(t, new(module, false));
        }
        return map;
    }

    internal static bool CanRead(TrustedActor? a) => a is { CanReadAudit: true, TenantWideManage: true };

    public static void MapUsageHealth(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/usage-health", Read).RequireAuthorization("DirectoryRead").WithName("GetUsageHealth").Produces<UsageHealthDto>().Produces(400).Produces(401).Produces(403);

    // Grouped facts as read from storage; the aggregation below is pure so it is unit tested without a database.
    internal sealed record AuditGroup(string EntityType, string ActorId, string Action, int Count, DateTimeOffset Last);
    internal sealed record SessionFact(Guid AccountId, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt);
    internal sealed record AccountFact(Guid Id, string? Login, DateTimeOffset? CredentialLastSignIn);

    private static async Task<IResult> Read(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        h.Response.Headers.CacheControl = "no-store";
        var actor = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        if (h.Request.Query.Count != 0) { await audit.WriteAsync(h, Action, "Invalid"); return Results.BadRequest(new { code = "invalid_query" }); }
        if (!CanRead(actor) || db.TenantId != actor!.TenantId) { await audit.WriteAsync(h, Action, "Denied"); return Results.Json(new { code = "permission_denied" }, statusCode: 403); }
        var ct = h.RequestAborted; var now = RiskCommands.Now(h); var since = now.AddDays(-30); var tenant = actor.TenantId;
        var types = Types.Keys.ToArray();
        // Tenant filter is explicit as well as in EF. Only user actions: system, seed and import rows are no usage.
        var audited = db.AuditEvents.AsNoTracking().Where(e => e.TenantId == tenant && e.ActorType == "User" && types.Contains(e.EntityType));
        var recent = await audited.Where(e => e.OccurredAt >= since).GroupBy(e => new { e.EntityType, e.ActorId, e.Action })
            .Select(g => new { g.Key.EntityType, g.Key.ActorId, g.Key.Action, Count = g.Count(), Last = g.Max(e => e.OccurredAt) }).ToArrayAsync(ct);
        var ever = await audited.Select(e => e.EntityType).Distinct().ToArrayAsync(ct);
        var lastEver = await audited.GroupBy(e => e.EntityType).Select(g => new { g.Key, Last = g.Max(e => e.OccurredAt) }).ToArrayAsync(ct);
        var accounts = await db.UserAccounts.AsNoTracking().Where(a => a.TenantId == tenant && a.AccountType == "Human")
            .GroupJoin(db.LocalCredentials.AsNoTracking().Where(c => c.TenantId == tenant), a => a.Id, c => c.AccountId, (a, c) => new { a.Id, c })
            .SelectMany(x => x.c.DefaultIfEmpty(), (x, c) => new AccountFact(x.Id, c == null ? null : c.LoginName, c == null ? null : c.LastSignInAt)).ToArrayAsync(ct);
        // Impersonated sessions are an administrator's act, not the person's own use.
        var sessions = await db.UserSessions.AsNoTracking().Where(s => s.TenantId == tenant && s.ImpersonationId == null)
            .GroupBy(s => s.AccountId).Select(g => new { AccountId = g.Key, Last = g.Max(s => s.CreatedAt), Seen = g.Max(s => s.LastSeenAt) }).ToArrayAsync(ct);
        var recentSessions = await db.UserSessions.AsNoTracking().Where(s => s.TenantId == tenant && s.ImpersonationId == null && (s.CreatedAt >= since || s.LastSeenAt >= since))
            .Select(s => new SessionFact(s.AccountId, s.CreatedAt, s.LastSeenAt)).ToArrayAsync(ct);
        var dto = Aggregate(now, [.. recent.Select(r => new AuditGroup(r.EntityType, r.ActorId, r.Action, r.Count, r.Last))], ever,
            lastEver.ToDictionary(x => x.Key, x => x.Last), accounts, recentSessions,
            sessions.ToDictionary(s => s.AccountId, s => (s.Last, s.Seen)));
        await audit.WriteAsync(h, Action, "Success");
        return Results.Ok(dto);
    }

    internal static UsageHealthDto Aggregate(DateTimeOffset now, AuditGroup[] recent, string[] everUsedTypes, IReadOnlyDictionary<string, DateTimeOffset> lastByType,
        AccountFact[] accounts, SessionFact[] recentSessions, IReadOnlyDictionary<Guid, (DateTimeOffset LastSignIn, DateTimeOffset LastSeen)> sessionsByAccount)
    {
        var d30 = now.AddDays(-30); var d7 = now.AddDays(-7);
        var known = accounts.Select(a => a.Id).ToHashSet();
        // Only rows of a current human account of this tenant count as a person's use.
        Guid? Person(string actorId) => Guid.TryParse(actorId, out var id) && known.Contains(id) ? id : null;
        var rows = recent.Where(r => Types.ContainsKey(r.EntityType) && r.Last >= d30).Select(r => (Row: r, Kind: Types[r.EntityType], Person: Person(r.ActorId))).ToArray();
        var everModules = everUsedTypes.Where(Types.ContainsKey).Select(t => Types[t].Module).ToHashSet();

        var modules = Modules.Select(m =>
        {
            var mine = rows.Where(r => r.Kind.Module == m).ToArray(); var isPrivate = PrivateModules.Contains(m);
            DateTimeOffset? last = lastByType.Where(x => Types.TryGetValue(x.Key, out var k) && k.Module == m).Select(x => (DateTimeOffset?)x.Value).Max();
            return new UsageModuleDto(m, mine.Where(r => r.Kind.Head && r.Row.Action == "Added").Sum(r => r.Row.Count), mine.Sum(r => r.Row.Count),
                isPrivate ? null : mine.Where(r => r.Person != null).Select(r => r.Person).Distinct().Count(), last, everModules.Contains(m), isPrivate);
        }).OrderByDescending(m => m.Changes30).ThenBy(m => m.Module, StringComparer.Ordinal).ToArray();

        bool SeenSince(Guid id, DateTimeOffset at) => recentSessions.Any(s => s.AccountId == id && (s.CreatedAt >= at || s.LastSeenAt >= at)) ||
            rows.Any(r => r.Person == id && r.Row.Last >= at && !PrivateModules.Contains(r.Kind.Module));
        var users = accounts.Select(a =>
        {
            var session = sessionsByAccount.TryGetValue(a.Id, out var s) ? s : ((DateTimeOffset, DateTimeOffset)?)null;
            DateTimeOffset? lastSignIn = new[] { a.CredentialLastSignIn, session?.Item1 }.Max();
            var own = rows.Where(r => r.Person == a.Id && !PrivateModules.Contains(r.Kind.Module)).ToArray();
            var status = SeenSince(a.Id, d30) ? Active : lastSignIn != null || session != null ? Inactive : NeverSignedIn;
            return new UsageUserDto(a.Id, a.Login, lastSignIn, session?.Item2, recentSessions.Count(x => x.AccountId == a.Id && x.CreatedAt >= d30), own.Sum(r => r.Row.Count),
                [.. own.Select(r => r.Kind.Module).Distinct().Order(StringComparer.Ordinal)], status);
        }).OrderBy(u => u.Status == Active ? 0 : u.Status == Inactive ? 1 : 2).ThenByDescending(u => u.LastSignInAt).ThenBy(u => u.AccountId).ToArray();

        var signIns30 = recentSessions.Count(s => s.CreatedAt >= d30 && known.Contains(s.AccountId)); var signIns7 = recentSessions.Count(s => s.CreatedAt >= d7 && known.Contains(s.AccountId));
        var hasData = signIns30 > 0 || rows.Length > 0 || users.Any(u => u.LastSignInAt != null) || everModules.Count > 0;
        return new UsageHealthDto(now, accounts.Length, accounts.Count(a => SeenSince(a.Id, d7)), users.Count(u => u.Status == Active), signIns7, signIns30,
            modules.Sum(m => m.Created30), modules.Count(m => m.Changes30 > 0), modules.Count(m => !m.EverUsed), users.Count(u => u.Status == NeverSignedIn), hasData, modules, users);
    }
}
