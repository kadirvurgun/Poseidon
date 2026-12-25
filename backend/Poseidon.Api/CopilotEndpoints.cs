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
// Model: the model in effect; ModelSource says why (CopilotPolicy.ModelSources); RuleModel: the one the approved rule chose, also when it is no longer in Models.
// Models: the catalogue of the configured service, from which a company rule may choose.
public sealed record CopilotStatusDto(CompanyRuleRefDto? Rule, string[] Groups, string? Provider, string? Model, string? MissingSetting, string? Blocker, int QuestionsPerHour, int MaxQuestion,
    string? ModelSource, string? RuleModel, string[] Models);
// Source: the position in Sources. Text: the words of the record that the paragraph rests on, so that the reader can compare them.
public sealed record CopilotQuoteDto(int Source, string Text);
public sealed record CopilotClaimDto(string Text, CopilotQuoteDto[] Quotes);
public sealed record CopilotSourceDto(string Group, string Kind, string Title, Guid? VesselId, DateTimeOffset? RecordedAt, string Href);
// Nothing of this is stored. Omitted: there was an answer, but it is not shown, because a part had no source or a record changed meanwhile. RecordsLimited: not every readable record was looked at.
public sealed record CopilotAnswerDto(string Status, string Provider, string? Model, CopilotClaimDto[] Claims, CopilotSourceDto[] Sources, int RecordsUsed, bool RecordsLimited, bool Omitted, long RuleRevision, DateTimeOffset AnsweredAt,
    string? ModelSource);
// UXF-01: one turn of the conversation the browser keeps; role is "user" or "assistant".
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CopilotChatTurnDto([property: JsonRequired] string Role, [property: JsonRequired] string Text)
{ public override string ToString() => nameof(CopilotChatTurnDto); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CopilotChatCommand([property: JsonRequired] CopilotChatTurnDto?[] Turns, Guid? VesselId)
{ public override string ToString() => nameof(CopilotChatCommand); }
// Status: CopilotChat.Statuses. Sources: the records a real quotation of the reply stands in, as links the server built. Nothing of this is stored.
public sealed record CopilotChatReplyDto(string Status, string Provider, string? Model, string Text, CopilotSourceDto[] Sources, int RecordsUsed, bool RecordsLimited, DateTimeOffset AnsweredAt);

// 17.01 §32, 60.03: questions about the records the asking person may read. The server reads the records with the same readers and rights as the lists,
// sends only their short text, checks every quotation and builds every link. There is no tool, no write and no memory.
public static class CopilotEndpoints
{
    private const string Read = "CopilotRead", Answer = "CopilotAnswer";
    // PO6-A: the command center's task queues (declared before Lists, which reads it while the type initialises).
    internal static readonly string[] Queue = ["tug_assignments_pending", "towage_plans_in_review", "deck_log_reviews", "port_sof_open", "engine_log_reviews", "service_reports_submitted",
        "postponements_requested", "risk_reviews", "parameter_decisions_pending"];
    // No list with health data, personal crew data or safety reports. Security documents (ISPS) stand in the document list; Reader() takes them out.
    private static readonly (string Group, string Section)[] Lists =
    [
        (CopilotPolicy.Documents, "documents_effective"), (CopilotPolicy.Certificates, "certificate_register"), (CopilotPolicy.Certificates, "certificate_renewals_open"), (CopilotPolicy.Maintenance, "critical_overdue_jobs"),
        (CopilotPolicy.Maintenance, "open_work_orders"), (CopilotPolicy.Voyages, "voyage"), (CopilotPolicy.Voyages, "noon_reports"), (CopilotPolicy.Voyages, "port_events"), (CopilotPolicy.Cargo, "cargo_cases"),
        // PO6-A: the queues the command center counts, read with the same reader and the same rights, so the assistant sees the waiting work it shows.
        // Safety event triage and investigations stay out (no safety reports leave the server).
        .. Queue.Select(k => (CopilotPolicy.Tasks, k))
    ];
    // Records with ISPS content never leave the server, also when the asking person may read them.
    private static TrustedActor Reader(TrustedActor a) => a with { Permissions = [.. a.Permissions.Where(p => p != ControlledDocumentSecurityPolicy.IspsReadPermission)] };
    private static bool May(HttpContext h, TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(CopilotPolicy.ReadPermission) && CertificateRenewalEndpoints.Human(h, a);

    public static void MapCopilot(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/copilot").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => Get(h, db)).WithName("CopilotStatus").Produces<CopilotStatusDto>();
        g.MapPost("/answers", (HttpContext h, PoseidonDbContext db) => Ask(h, db)).WithName("CopilotAsk").Accepts<CopilotQuestionCommand>("application/json").Produces<CopilotAnswerDto>();
        g.MapPost("/chat", (HttpContext h, PoseidonDbContext db) => Chat(h, db)).WithName("CopilotChat").Accepts<CopilotChatCommand>("application/json").Produces<CopilotChatReplyDto>();
    }
    // UXF-01: plain conversation needs no company rule; the default groups apply. An approved rule still narrows the groups, chooses the model and allows the service.
    internal static string? ChatBlocker(CompanyRule? rule, CopilotSettings s, string? missing) => missing != null ? "copilot_not_configured" :
        rule == null || CompanyRuleEndpoints.Content(rule).RequiredInputs.Contains(s.Provider) ? null : "provider_not_allowed";
    // Reached only with a configured service (ChatBlocker), so the default of the switch is on.
    // Chat sends the caller's readable record text to an external model: only an explicit tenant opt-in allows it (unset is not consent).
    internal static bool ChatAllowed(bool? tenantChoice) => tenantChoice == true;

    private static async Task<IResult> Chat(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Answer, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!May(h, a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Answer, 403, "permission_denied");
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await RiskCommands.Fail(h, Answer, 403, "csrf_invalid"); }
        if (await RiskCommands.Body<CopilotChatCommand>(h, ct) is not { Turns: not null } x ||
            CopilotChat.Normalize([.. x.Turns.Select(t => t == null ? null : new CopilotChat.Turn(t.Role, t.Text))]) is not { } turns) return await RiskCommands.Fail(h, Answer, 400, "invalid_request");
        var s = h.RequestServices.GetRequiredService<CopilotSettings>(); var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Copilot, ct);
        if (ChatBlocker(rule, s, s.Missing(Environment.GetEnvironmentVariable)) is { } blocker) return await RiskCommands.Fail(h, Answer, blocker == "copilot_not_configured" ? 503 : 422, blocker, rule?.Id);
        // QA PR #82: the company's consent switch ai.chat.enabled (Ayarlar › Yapay zekâ asistanı). The hidden toggle is a convenience, this is the gate.
        if (!ChatAllowed(await db.TenantAiSettings.AsNoTracking().Select(r => r.ChatEnabled).SingleOrDefaultAsync(ct)))
            return await RiskCommands.Fail(h, Answer, 422, AiTranslationPolicy.ChatDisabled, rule?.Id);
        var content = rule == null ? null : CompanyRuleEndpoints.Content(rule); var groups = content?.AcceptableAreas ?? CopilotChat.DefaultGroups;

        var vesselId = x.VesselId; var scope = await Vessels(db, a, vesselId, ct); if (vesselId != null && scope.Length == 0) return await RiskCommands.Fail(h, Answer, 404, "resource_not_found");
        // A fleet larger than the readers allow is read without records rather than refused: the conversation goes on, the records need a ship.
        var readable = scope.Length <= MetricRegistry.MaxSourceVessels;
        var limiter = h.RequestServices.GetRequiredService<CopilotRateLimiter>(); using var place = limiter.Enter(a.TenantId);
        if (place == null) { h.Response.Headers.RetryAfter = "5"; return await RiskCommands.Fail(h, Answer, 429, "copilot_busy"); }
        var (decision, limit) = await limiter.AcquireAsync(a.TenantId, a.Id, ct);
        if (!decision.Allowed) { RateLimitingRuntime.RetryAfter(h, decision); return await RiskCommands.Fail(h, Answer, 429, limit); }

        var (found, limited) = readable ? await Records(h, db, a, groups, scope, vesselId, ct) : (new List<CopilotPolicy.Record>(), true);
        var records = CopilotChat.Pick(found, CopilotChat.Subject(turns));
        // Written before anything leaves the server, with closed codes only: never a turn, an answer or a record.
        await RiskCommands.Audit(h, Answer, "Attempted", rule?.Id);
        var model = s.Effective(content?.Model).Model;
        await RiskCommands.Audit(h, "CopilotModel", CopilotPolicy.ModelCode(model), rule?.Id);
        foreach (var group in records.Select(r => r.Group).Distinct()) await RiskCommands.Audit(h, "CopilotSend", CopilotPolicy.Sent(s.Provider!, group), vesselId);
        try { return await Replied(h, a, s, rule, model, turns, records, limited || records.Length < found.Count); }
        catch (Exception ex) when (ex is not AuditUnavailableException) { await RiskCommands.Audit(h, Answer, ex is OperationCanceledException ? "copilot_cancelled" : "Failed", rule?.Id); throw; }
    }
    private static async Task<IResult> Replied(HttpContext h, TrustedActor a, CopilotSettings s, CompanyRule? rule, string? model, CopilotChat.Turn[] turns, CopilotPolicy.Record[] records, bool limited)
    {
        var ct = h.RequestAborted; CopilotChatReply reply;
        try { reply = await h.RequestServices.GetServices<ICopilotProvider>().Last(p => p.Name == s.Provider).Chat(turns, records, model, ct); }
        catch (CopilotUnavailableException ex)
        {
            h.RequestServices.GetRequiredService<ILogger<CopilotSettings>>().LogWarning("The chat service failed with {Code}. Correlation {CorrelationId}", ex.Message, h.TraceIdentifier);
            await RiskCommands.Audit(h, Answer, ex.Message, rule?.Id); return Results.Json(new { code = CopilotUnavailableException.Outage, correlationId = h.TraceIdentifier }, statusCode: 503);
        }
        // Rights can have changed while the service worked: the reply leaves only for a person who may still ask.
        try
        {
            if (await MembershipSessionGate.RecheckAsync(h, ct) is not { } live || !May(h, live) || MetricEndpoints.AccessHash(live) != MetricEndpoints.AccessHash(a)) return await RiskCommands.Fail(h, Answer, 403, "permission_denied", rule?.Id);
        }
        catch (Exception ex) when (ex is not AuditUnavailableException && !ct.IsCancellationRequested && MembershipSessionGate.StateUnavailable(ex)) { return await RiskCommands.Fail(h, Answer, 503, "service_unavailable", rule?.Id); }
        var status = CopilotChat.Status(reply.Blocked, reply.Cut, reply.Text); var text = status is CopilotChat.Answer or CopilotChat.Incomplete ? reply.Text.Trim() : "";
        var used = text.Length == 0 ? [] : CopilotPolicy.Cited(reply.Quotes, records);
        await RiskCommands.Audit(h, Answer, "Success", rule?.Id);
        return Results.Json(new CopilotChatReplyDto(status, s.Provider!, model, text, [.. used.Select(i => records[i]).Select(r => new CopilotSourceDto(r.Group, r.Kind, r.Title, r.VesselId, r.RecordedAt, r.Href))],
            records.Length, limited, RiskCommands.Now(h)), RiskCommands.Json);
    }
    private static string? Blocker(CompanyRule? rule, CopilotSettings s, string? missing) => rule == null ? "rule_not_approved" : missing != null ? "copilot_not_configured" :
        CompanyRuleEndpoints.Content(rule).RequiredInputs.Contains(s.Provider) ? null : "provider_not_allowed";

    private static async Task<IResult> Get(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!May(h, a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var s = h.RequestServices.GetRequiredService<CopilotSettings>(); var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Copilot, ct); var missing = s.Missing(Environment.GetEnvironmentVariable);
        var content = rule == null ? null : CompanyRuleEndpoints.Content(rule); var (model, source) = s.Enabled ? s.Effective(content?.Model) : (null, null);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new CopilotStatusDto(CompanyRuleEndpoints.Ref(rule), content?.AcceptableAreas ?? [], s.Enabled ? s.Provider : null,
            model, missing, Blocker(rule, s, missing), s.QuestionsPerHour, CopilotPolicy.MaxQuestion, source, content?.Model, s.Enabled ? s.Catalogue : []), RiskCommands.Json);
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

        // The ship is checked first: a question that cannot be asked uses no limit.
        var vesselId = x.VesselId; var scope = await Vessels(db, a, vesselId, ct); if (vesselId != null && scope.Length == 0) return await RiskCommands.Fail(h, Answer, 404, "resource_not_found");
        if (scope.Length > MetricRegistry.MaxSourceVessels) return await RiskCommands.Fail(h, Answer, 422, "vessel_required");
        var limiter = h.RequestServices.GetRequiredService<CopilotRateLimiter>(); using var place = limiter.Enter(a.TenantId);
        if (place == null) { h.Response.Headers.RetryAfter = "5"; return await RiskCommands.Fail(h, Answer, 429, "copilot_busy"); }
        var (decision, limit) = await limiter.AcquireAsync(a.TenantId, a.Id, ct);
        if (!decision.Allowed) { RateLimitingRuntime.RetryAfter(h, decision); return await RiskCommands.Fail(h, Answer, 429, limit); }

        var (found, limited) = await Records(h, db, a, rule, scope, vesselId, ct); var records = CopilotPolicy.Rank(found, question);
        // Without a readable record there is nothing to send and nothing to answer.
        if (records.Length == 0) return await Told(h, s, rule, (CopilotPolicy.Abstain, [], false), records, limited);
        // Written before anything leaves the server: the rule, the service, the ship and the groups of the records. Without this entry nothing is sent.
        await RiskCommands.Audit(h, Answer, "Attempted", rule.Id);
        // The model the question goes to, with a closed code: never the question or the answer.
        await RiskCommands.Audit(h, "CopilotModel", CopilotPolicy.ModelCode(s.Effective(CompanyRuleEndpoints.Content(rule).Model).Model), rule.Id);
        foreach (var group in records.Select(r => r.Group).Distinct()) await RiskCommands.Audit(h, "CopilotSend", CopilotPolicy.Sent(s.Provider!, group), vesselId);
        try { return await Answered(h, db, a, s, rule, question, vesselId, records, limited || records.Length < found.Count); }
        // SecurityAudit does not use the token of the request, so the end is also written when the person went away.
        catch (Exception ex) when (ex is not AuditUnavailableException) { await RiskCommands.Audit(h, Answer, ex is OperationCanceledException ? "copilot_cancelled" : "Failed", rule.Id); throw; }
    }
    private static async Task<IResult> Answered(HttpContext h, PoseidonDbContext db, TrustedActor a, CopilotSettings s, CompanyRule rule, string question, Guid? vesselId, CopilotPolicy.Record[] records, bool limited)
    {
        var ct = h.RequestAborted; CopilotReply reply;
        try { reply = await h.RequestServices.GetServices<ICopilotProvider>().Last(p => p.Name == s.Provider).Answer(question, records, s.Effective(CompanyRuleEndpoints.Content(rule).Model).Model, ct); }
        catch (CopilotUnavailableException ex)
        {
            h.RequestServices.GetRequiredService<ILogger<CopilotSettings>>().LogWarning("The answer service failed with {Code}. Correlation {CorrelationId}", ex.Message, h.TraceIdentifier);
            await RiskCommands.Audit(h, Answer, ex.Message, rule.Id); return Results.Json(new { code = CopilotUnavailableException.Outage, correlationId = h.TraceIdentifier }, statusCode: 503);
        }
        // Rights, rule and records can have changed while the service worked, so all three are read from the database again.
        try
        {
            if (await MembershipSessionGate.RecheckAsync(h, ct) is not { } live || !May(h, live) || MetricEndpoints.AccessHash(live) != MetricEndpoints.AccessHash(a)) return await RiskCommands.Fail(h, Answer, 403, "permission_denied", rule.Id);
            if ((await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Copilot, ct))?.Id != rule.Id) return await RiskCommands.Fail(h, Answer, 409, "rule_changed", rule.Id);
            var answer = reply.Blocked ? (CopilotPolicy.Blocked, [], false) : CopilotPolicy.Check(reply.Parts, records);
            if (answer.Claims.Length > 0) answer = CopilotPolicy.StillTrue(answer, records, (await Records(h, db, live, rule, await Vessels(db, live, vesselId, ct), vesselId, ct)).Records);
            return await Told(h, s, rule, answer, records, limited);
        }
        // What cannot be checked again is not shown. The entry is the end of this question, so the caller writes none.
        catch (Exception ex) when (ex is not AuditUnavailableException && !ct.IsCancellationRequested && MembershipSessionGate.StateUnavailable(ex)) { return await RiskCommands.Fail(h, Answer, 503, "service_unavailable", rule.Id); }
    }
    private static async Task<IResult> Told(HttpContext h, CopilotSettings s, CompanyRule rule, (string Status, CopilotPolicy.Claim[] Claims, bool Omitted) answer, CopilotPolicy.Record[] records, bool limited)
    {
        int[] used = [.. answer.Claims.SelectMany(c => c.Quotes).Select(q => q.Record).Distinct().Order()]; var (model, source) = s.Effective(CompanyRuleEndpoints.Content(rule).Model);
        await RiskCommands.Audit(h, Answer, "Success", rule.Id);
        return Results.Json(new CopilotAnswerDto(answer.Status, s.Provider!, model,
            [.. answer.Claims.Select(c => new CopilotClaimDto(c.Text, [.. c.Quotes.Select(q => new CopilotQuoteDto(Array.IndexOf(used, q.Record), q.Text))]))],
            [.. used.Select(i => records[i]).Select(r => new CopilotSourceDto(r.Group, r.Kind, r.Title, r.VesselId, r.RecordedAt, r.Href))], records.Length, limited, answer.Omitted, rule.Revision, RiskCommands.Now(h), source), RiskCommands.Json);
    }
    private static Task<MetricVessel[]> Vessels(PoseidonDbContext db, TrustedActor a, Guid? vessel, CancellationToken ct)
    { var scope = a.Scope(db.Vessels.AsNoTracking()); return MetricEndpoints.Vessels(vessel is { } one ? scope.Where(v => v.Id == one) : scope, ct); }

    // The same readers as the lists of the product, with their own rights; a list the person may not open gives no record.
    private static Task<(List<CopilotPolicy.Record> Records, bool Limited)> Records(HttpContext h, PoseidonDbContext db, TrustedActor a, CompanyRule rule, MetricVessel[] vessels, Guid? vessel, CancellationToken ct) =>
        Records(h, db, a, CompanyRuleEndpoints.Content(rule).AcceptableAreas, vessels, vessel, ct);
    private static async Task<(List<CopilotPolicy.Record> Records, bool Limited)> Records(HttpContext h, PoseidonDbContext db, TrustedActor a, IReadOnlyCollection<string> groups, MetricVessel[] vessels, Guid? vessel, CancellationToken ct)
    {
        a = Reader(a);
        var found = new List<CopilotPolicy.Record>(); var limited = false; var names = vessels.ToDictionary(v => v.Id, v => v.Name);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct); var reader = new CommandDashboardReader(h, db, a, vessels, vessel, RiskCommands.Now(h), ct);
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
            found.AddRange(cards.Take(CommandDashboards.MaxRows).Select(c => new CopilotPolicy.Record(CopilotPolicy.Learning, "LEARNING_CARD", c.Id, null, CopilotPolicy.Cut(c.Title, 200), Short(c.Lesson + (c.Change == null ? "" : "\n" + c.Change)), c.PublishedAt, "/app/safety-culture-pulse")));
        }
        await tx.RollbackAsync(ct); return (found, limited);
    }
    private static CopilotPolicy.Record Of(string group, CommandRow r, Dictionary<Guid, string> vessels)
    {
        var title = string.Join(" - ", new[] { r.Reference, r.Title }.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct()); if (title.Length == 0) title = r.Kind;
        Func<string, string> w = s => CopilotPolicy.Plain(s);
        List<string> lines = ["kind: " + w(r.Kind), "title: " + title, "state: " + w(r.State)];
        if (group == CopilotPolicy.Tasks) lines.Insert(0, "list: " + TaskList);
        if (r.VesselId is { } v && vessels.TryGetValue(v, out var name)) lines.Add("vessel: " + name);
        if (r.Severity != null) lines.Add("severity: " + w(r.Severity));
        if (r.DueDate is { } due) lines.Add("due date: " + due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (r.At is { } at) lines.Add("recorded at: " + at.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC");
        if (r.Reasons.Length > 0) lines.Add("reasons: " + string.Join(", ", r.Reasons.Select(w)));
        lines.AddRange(r.Facts.Select(f => f.Key.Replace('_', ' ') + ": " + CopilotPolicy.Plain(f.Value, closed: false)));
        return new(group, r.Kind, r.SourceId, r.VesselId, CopilotPolicy.Cut(title, 200), Short(string.Join('\n', lines)), r.At, r.Href!);
    }
    internal const string TaskList = "work waiting for a person";
    private static string Short(string text) => CopilotPolicy.Cut(text, CopilotPolicy.MaxRecordText);
}
