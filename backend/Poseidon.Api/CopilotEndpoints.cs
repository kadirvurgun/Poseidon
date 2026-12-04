using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CopilotQuestionCommand([property: JsonRequired] string Question, [property: JsonRequired] Guid RuleId, Guid? VesselId)
{ public override string ToString() => nameof(CopilotQuestionCommand); }
// MissingSetting: the name of the server setting, never its value. Blocker: the first thing that keeps the field closed, or null.
public sealed record CopilotStatusDto(CompanyRuleRefDto? Rule, string[] Groups, string? Provider, string? Model, string? MissingSetting, string? Blocker, int QuestionsPerHour, int MaxQuestion);
public sealed record CopilotClaimDto(string Text, int[] Sources);
public sealed record CopilotSourceDto(string Group, string Kind, string Title, Guid? VesselId, DateTimeOffset? RecordedAt, string Href);
// Nothing of this is stored. Omitted: sentences without a source were left out. RecordsLimited: not every readable record was looked at.
public sealed record CopilotAnswerDto(string Status, string Provider, string? Model, CopilotClaimDto[] Claims, CopilotSourceDto[] Sources, int RecordsUsed, bool RecordsLimited, bool Omitted, long RuleRevision, DateTimeOffset AnsweredAt);

// 17.01 §32, 60.03: questions about the records the asking person may read. The server reads the records with the same readers and rights as the lists,
// sends only their short text, checks every source and builds every link. There is no tool, no write and no memory.
public static class CopilotEndpoints
{
    private const string Read = "CopilotRead", Answer = "CopilotAnswer";
    // No list with health data, personal crew data, safety reports or security documents.
    private static readonly (string Group, string Section)[] Lists =
    [
        (CopilotPolicy.Documents, "documents_effective"), (CopilotPolicy.Certificates, "certificate_register"), (CopilotPolicy.Certificates, "certificate_renewals_open"), (CopilotPolicy.Maintenance, "critical_overdue_jobs"),
        (CopilotPolicy.Maintenance, "open_work_orders"), (CopilotPolicy.Voyages, "voyage"), (CopilotPolicy.Voyages, "noon_reports"), (CopilotPolicy.Voyages, "port_events"), (CopilotPolicy.Cargo, "cargo_cases")
    ];
    private static bool May(HttpContext h, TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(CopilotPolicy.ReadPermission) && CertificateRenewalEndpoints.Human(h, a);

    public static void MapCopilot(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/copilot").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => Get(h, db)).WithName("CopilotStatus").Produces<CopilotStatusDto>();
        g.MapPost("/answers", (HttpContext h, PoseidonDbContext db) => Ask(h, db)).WithName("CopilotAsk").Accepts<CopilotQuestionCommand>("application/json").Produces<CopilotAnswerDto>();
    }
    private static string? Blocker(CompanyRule? rule, CopilotSettings s, string? missing) => rule == null ? "rule_not_approved" : missing != null ? "copilot_not_configured" :
        CompanyRuleEndpoints.Content(rule).RequiredInputs.Contains(s.Provider) ? null : "provider_not_allowed";

    private static async Task<IResult> Get(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!May(h, a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var s = h.RequestServices.GetRequiredService<CopilotSettings>(); var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Copilot, ct); var missing = s.Missing(Environment.GetEnvironmentVariable);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new CopilotStatusDto(CompanyRuleEndpoints.Ref(rule), rule == null ? [] : CompanyRuleEndpoints.Content(rule).AcceptableAreas, s.Enabled ? s.Provider : null,
            s.Enabled && s.Provider == CopilotPolicy.Anthropic ? s.Model : null, missing, Blocker(rule, s, missing), s.QuestionsPerHour, CopilotPolicy.MaxQuestion), RiskCommands.Json);
    }

    private static async Task<IResult> Ask(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Answer, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!May(h, a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Answer, 403, "permission_denied");
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await RiskCommands.Fail(h, Answer, 403, "csrf_invalid"); }
        if (await RiskCommands.Body<CopilotQuestionCommand>(h, ct) is not { Question: not null } x || x.Question.Trim() is not { Length: > 0 and <= CopilotPolicy.MaxQuestion } question ||
            question.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return await RiskCommands.Fail(h, Answer, 400, "invalid_request");
        var s = h.RequestServices.GetRequiredService<CopilotSettings>(); var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Copilot, ct);
        if (Blocker(rule, s, s.Missing(Environment.GetEnvironmentVariable)) is { } blocker) return await RiskCommands.Fail(h, Answer, blocker == "copilot_not_configured" ? 503 : 422, blocker);
        if (rule!.Id != x.RuleId) return await RiskCommands.Fail(h, Answer, 409, "rule_changed");
        var decision = await h.RequestServices.GetRequiredService<CopilotRateLimiter>().AcquireAsync(a.TenantId, a.Id, ct);
        if (!decision.Allowed) { RateLimitingRuntime.RetryAfter(h, decision); return await RiskCommands.Fail(h, Answer, 429, "request_limit"); }

        var access = MetricEndpoints.AccessHash(a); var vesselId = x.VesselId; var now = RiskCommands.Now(h); var groups = CompanyRuleEndpoints.Content(rule).AcceptableAreas;
        var scope = a.Scope(db.Vessels.AsNoTracking()); if (vesselId is { } one) scope = scope.Where(v => v.Id == one);
        var vessels = await MetricEndpoints.Vessels(scope, ct); if (vesselId != null && vessels.Length == 0) return await RiskCommands.Fail(h, Answer, 404, "resource_not_found");
        if (vessels.Length > MetricRegistry.MaxSourceVessels) return await RiskCommands.Fail(h, Answer, 422, "vessel_required");
        var (found, limited) = await Records(h, db, a, groups, vessels, vesselId, now, ct); var records = CopilotPolicy.Rank(found, question);
        // Without a readable record there is nothing to send and nothing to answer.
        CopilotReply reply = new(false, []); var provider = h.RequestServices.GetServices<ICopilotProvider>().Last(p => p.Name == s.Provider);
        if (records.Length > 0) try { reply = await provider.Answer(question, records, ct); } catch (CopilotUnavailableException) { return await RiskCommands.Fail(h, Answer, 503, "copilot_unavailable"); }
        // A right that was withdrawn while the service worked takes the answer back as well.
        if (RiskCommands.Actor(h) is not { } live || !May(h, live) || MetricEndpoints.AccessHash(live) != access) return await RiskCommands.Fail(h, Answer, 403, "permission_denied");
        var (status, claims, omitted) = reply.Blocked ? (CopilotPolicy.Blocked, [], false) : CopilotPolicy.Check(reply.Claims, records.Length);
        int[] used = [.. claims.SelectMany(c => c.Sources).Distinct().Order()];
        await RiskCommands.Audit(h, Answer, "Success", rule.Id);
        return Results.Json(new CopilotAnswerDto(status, provider.Name, provider.Name == CopilotPolicy.Anthropic ? s.Model : null, [.. claims.Select(c => new CopilotClaimDto(c.Text, [.. c.Sources.Select(i => Array.IndexOf(used, i))]))],
            [.. used.Select(i => records[i]).Select(r => new CopilotSourceDto(r.Group, r.Kind, r.Title, r.VesselId, r.RecordedAt, r.Href))], records.Length, limited || records.Length < found.Count, omitted, rule.Revision, now), RiskCommands.Json);
    }

    // The same readers as the lists of the product, with their own rights; a list the person may not open gives no record.
    private static async Task<(List<CopilotPolicy.Record> Records, bool Limited)> Records(HttpContext h, PoseidonDbContext db, TrustedActor a, string[] groups, MetricVessel[] vessels, Guid? vessel, DateTimeOffset now, CancellationToken ct)
    {
        var found = new List<CopilotPolicy.Record>(); var limited = false; var names = vessels.ToDictionary(v => v.Id, v => v.Name);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct); var reader = new CommandDashboardReader(h, db, a, vessels, vessel, now, ct);
        foreach (var (group, key) in Lists.Where(l => groups.Contains(l.Group)))
        {
            if (await reader.Read(key) is not { } section) continue;
            limited |= section.State != CommandDashboards.Available || section.Partial || section.Total > section.Rows.Length;
            found.AddRange(section.Rows.Where(r => r.Href != null).Select(r => Of(group, r, names)));
        }
        if (groups.Contains(CopilotPolicy.Learning) && SafetyCultureEndpoints.ReadsCards(a))
        {
            var cards = await db.LearningCards.AsNoTracking().Where(c => c.State == LearningCardPolicy.Published).OrderByDescending(c => c.PublishedAt).ThenBy(c => c.Id).Take(CommandDashboards.MaxRows + 1).ToArrayAsync(ct);
            limited |= cards.Length > CommandDashboards.MaxRows;
            found.AddRange(cards.Take(CommandDashboards.MaxRows).Select(c => new CopilotPolicy.Record(CopilotPolicy.Learning, "LEARNING_CARD", c.Id, null, c.Title, Short(c.Lesson + (c.Change == null ? "" : "\n" + c.Change)), c.PublishedAt, "/app/safety-culture-pulse")));
        }
        await tx.RollbackAsync(ct); return (found, limited);
    }
    private static CopilotPolicy.Record Of(string group, CommandRow r, Dictionary<Guid, string> vessels)
    {
        var title = string.Join(" - ", new[] { r.Reference, r.Title }.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct()); if (title.Length == 0) title = r.Kind;
        List<string> lines = ["kind: " + r.Kind, "title: " + title, "state: " + r.State];
        if (r.VesselId is { } v && vessels.TryGetValue(v, out var name)) lines.Add("vessel: " + name);
        if (r.Severity != null) lines.Add("severity: " + r.Severity);
        if (r.DueDate is { } due) lines.Add("due date: " + due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (r.At is { } at) lines.Add("recorded at: " + at.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC");
        if (r.Reasons.Length > 0) lines.Add("reasons: " + string.Join(", ", r.Reasons));
        lines.AddRange(r.Facts.Select(f => f.Key + ": " + f.Value));
        return new(group, r.Kind, r.SourceId, r.VesselId, title.Length > 200 ? title[..200] : title, Short(string.Join('\n', lines)), r.At, r.Href!);
    }
    private static string Short(string text) => text.Length > CopilotPolicy.MaxRecordText ? text[..CopilotPolicy.MaxRecordText] : text;
}
