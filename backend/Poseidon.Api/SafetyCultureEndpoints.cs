using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LearningCardCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] LearningCardContent Content)
{ public override string ToString() => nameof(LearningCardCommand); }
// FollowUpDue: only for planning a check; the reason is then the text of the check. Result: only for verifying one.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LearningCardStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason, DateOnly? FollowUpDue, string? Result);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CultureRefreshCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid RuleId);

public sealed record LearningCardStepDto(long Revision, string Action, string State, string? Reason, DateOnly? FollowUpDue, string? Result, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt);
// History and the planned check are only for the people who work on cards; a reader gets the published lesson without any person.
public sealed record LearningCardDto(Guid Id, uint Version, long Revision, string State, LearningCardContent Content, DateTimeOffset? PublishedAt, string? FollowUpText, DateOnly? FollowUpDue, string? FollowUpResult,
    bool ContentReviewed, bool PrivacyReviewed, string[] Steps, LearningCardStepDto[] History);
public sealed record LearningCardList(LearningCardDto[] Items, bool Truncated, bool CanWrite);
public sealed record CultureMethodDto(CompanyRuleRefDto Rule, int MinimumReporters, int PeriodMonths);
// Values exist only together. An unavailable period gives no reason, because the reason would describe a small group.
public sealed record CultureSnapshotDto(Guid Id, DateOnly PeriodStart, DateOnly PeriodEnd, string State, int? Submissions, int? Published, decimal? FollowUpPercent, long RuleRevision, string RuleTitle, DateTimeOffset SavedAt);
public sealed record CulturePulseDto(CultureMethodDto? Method, DateOnly? NextStart, DateOnly? NextEnd, CultureSnapshotDto[] Snapshots, bool CanRefresh, string? Blocker);

// 61.01 §14 and §43-44. Ordinary named reports are counted only for the measures; confidential and anonymous reports are never read here.
public static class SafetyCultureEndpoints
{
    private const string Read = "SafetyCultureRead", Command = "SafetyCultureCommand", CardRead = "LearningCardRead", CardCommand = "LearningCardCommand";
    private const int Limit = 100, Periods = 12;
    private static readonly string[] CardWork = [LearningCardPolicy.WritePermission, LearningCardPolicy.ApprovePermission, LearningCardPolicy.PublishPermission, LearningCardPolicy.VerifyPermission];
    internal static bool ReadsCards(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(LearningCardPolicy.ReadPermission);
    private static bool Works(TrustedActor a) => ReadsCards(a) && CardWork.Any(a.Permissions.Contains);
    private static bool May(HttpContext h, TrustedActor a, string permission) => ReadsCards(a) && a.HasWriteAttribution && a.Permissions.Contains(permission) && CertificateRenewalEndpoints.Human(h, a);
    private static bool MayRefresh(HttpContext h, TrustedActor a) => ParameterEndpoints.CanWrite(a, SafetyCulturePolicy.RefreshPermission) && a.Permissions.Contains(SafetyCulturePolicy.ReadPermission) && CertificateRenewalEndpoints.Human(h, a);

    public static void MapSafetyCulture(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1").RequireAuthorization("DirectoryRead");
        g.MapGet("/safety-culture-pulse", (HttpContext h, PoseidonDbContext db) => Pulse(h, db)).WithName("SafetyCulturePulse").Produces<CulturePulseDto>();
        g.MapPost("/safety-culture-pulse/refresh", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<CultureRefreshCommand>(h, db, "SafetyCultureRefresh", Command, false, null, null, (a, _) => MayRefresh(h, a), c => c.Id, Refresh,
            async (d, a, _, id, ct) => (await Dto(h, d, a, ct)).Snapshots.SingleOrDefault(s => s.Id == id))).WithName("SafetyCultureRefresh").Accepts<CultureRefreshCommand>("application/json").Produces<CultureSnapshotDto>();
        g.MapGet("/learning-cards", (HttpContext h, PoseidonDbContext db) => Cards(h, db)).WithName("LearningCardList").Produces<LearningCardList>();
        g.MapPost("/learning-cards", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<LearningCardCommand>(h, db, "LearningCardSave", CardCommand, false, null, null, (a, _) => May(h, a, LearningCardPolicy.WritePermission), c => c.Id, Save, Fresh(h)))
            .WithName("LearningCardSave").Accepts<LearningCardCommand>("application/json").Produces<LearningCardDto>();
        g.MapPost("/learning-cards/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<LearningCardStepCommand>(h, db, "LearningCardStepRecord", CardCommand, false, id, null, (a, _) => CardWork.Any(p => May(h, a, p)), _ => id,
            c => Step(h, c), Fresh(h))).WithName("LearningCardStepRecord").Accepts<LearningCardStepCommand>("application/json").Produces<LearningCardDto>();
    }

    // The three counts come from closed queries over named reports and cards. Only the finished values are stored, never the size of the group.
    private static async Task<RiskOutcome> Refresh(RiskContext<CultureRefreshCommand> c)
    {
        if (c.Command.Id == Guid.Empty || c.Command.RuleId == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        var rule = await CompanyRuleEndpoints.Current(c.Db, CompanyRulePolicy.Culture, c.Ct); if (rule == null) return RiskOutcome.Fail(422, "rule_not_approved");
        if (rule.Id != c.Command.RuleId) return RiskOutcome.Fail(409, "rule_changed");
        var method = CompanyRuleEndpoints.Content(rule); var (start, end) = SafetyCulturePolicy.LastPeriod(method.PeriodMonths!.Value, Day(c.Now));
        if (await Overlaps(c.Db, start, end, c.Ct)) return RiskOutcome.Fail(409, "period_already_published");
        DateTimeOffset from = At(start), to = At(end); var categories = method.AcceptableAreas;
        var reports = c.Db.SafetyEvents.AsNoTracking().Where(e => e.ReportingMode == SafetyEventPolicy.Named && e.ReportedBy != null && e.Category != null && categories.Contains(e.Category) &&
            e.State != SafetyEventPolicy.Draft && e.State != SafetyEventPolicy.Withdrawn && e.SubmittedAt >= from && e.SubmittedAt < to);
        var cards = c.Db.LearningCards.AsNoTracking().Where(k => k.State == LearningCardPolicy.Published);
        // The planned checks come from the steps and not from the cards: a card only holds its last plan.
        var planned = c.Db.LearningCardSteps.AsNoTracking().Where(s => s.FollowUpDue >= start && s.FollowUpDue < end).Select(s => s.CardId);
        var steps = await c.Db.LearningCardSteps.AsNoTracking().Where(s => planned.Contains(s.CardId)).Select(s => new { s.CardId, s.Revision, s.Action, s.FollowUpDue, s.Result, s.SavedAt }).ToArrayAsync(c.Ct);
        var (due, verified) = LearningCardPolicy.Checks(steps.Select(s => new LearningCardPolicy.CheckStep(s.CardId, s.Revision, s.Action, s.FollowUpDue, s.Result, Day(s.SavedAt))), start, end);
        var values = SafetyCulturePolicy.Compute(new(await reports.Select(e => e.ReportedBy).Distinct().CountAsync(c.Ct), await reports.CountAsync(c.Ct), await cards.CountAsync(k => k.PublishedAt >= from && k.PublishedAt < to, c.Ct),
            due, verified), method.MinimumPresent!.Value);
        c.Db.SafetyCultureSnapshots.Add(new() { TenantId = c.Actor.TenantId, Id = c.Command.Id, PeriodStart = start, PeriodEnd = end, RuleId = rule.Id, RuleRevision = rule.Revision, State = values == null ? SafetyCulturePolicy.Unavailable : SafetyCulturePolicy.Available,
            Submissions = values?.Submissions, Published = values?.Published, FollowUpPercent = values?.FollowUpPercent, ActorId = c.Actor.Id, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(c.Command.Id, 1);
    }
    private static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.UtcDateTime);
    private static DateTimeOffset At(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    // Two published periods that overlap could be subtracted from each other to find a small group.
    private static Task<bool> Overlaps(PoseidonDbContext db, DateOnly start, DateOnly end, CancellationToken ct) =>
        db.SafetyCultureSnapshots.AsNoTracking().AnyAsync(s => s.State == SafetyCulturePolicy.Available && s.PeriodStart < end && s.PeriodEnd > start, ct);

    private static async Task<CulturePulseDto> Dto(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Culture, ct); var content = rule == null ? null : CompanyRuleEndpoints.Content(rule);
        (DateOnly Start, DateOnly End)? next = content == null ? null : SafetyCulturePolicy.LastPeriod(content.PeriodMonths!.Value, Day(RiskCommands.Now(h)));
        var published = next is { } n && await Overlaps(db, n.Start, n.End, ct);
        // One result for each of the last periods, however often a period without values was calculated again.
        var starts = await db.SafetyCultureSnapshots.AsNoTracking().Select(s => s.PeriodStart).Distinct().OrderByDescending(s => s).Take(Periods).ToArrayAsync(ct); var rows = new List<SafetyCultureSnapshot>();
        foreach (var start in starts) rows.Add(await db.SafetyCultureSnapshots.AsNoTracking().Where(s => s.PeriodStart == start).OrderByDescending(s => s.State == SafetyCulturePolicy.Available).ThenByDescending(s => s.SavedAt).FirstAsync(ct));
        var used = rows.Select(s => s.RuleId).Distinct().ToArray(); var rules = (await db.CompanyRules.AsNoTracking().Where(r => used.Contains(r.Id)).ToArrayAsync(ct)).ToDictionary(r => r.Id, r => CompanyRuleEndpoints.Content(r).Title!);
        return new CulturePulseDto(CompanyRuleEndpoints.Ref(rule) is { } shown ? new(shown, content!.MinimumPresent!.Value, content.PeriodMonths!.Value) : null, next?.Start, next?.End,
            [.. rows.Select(s => new CultureSnapshotDto(s.Id, s.PeriodStart, s.PeriodEnd, s.State, s.Submissions, s.Published, s.FollowUpPercent, s.RuleRevision, rules[s.RuleId], s.SavedAt))],
            rule != null && !published && MayRefresh(h, a), rule == null ? "rule_not_approved" : published ? "period_already_published" : null);
    }
    private static async Task<IResult> Pulse(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!ParameterEndpoints.Can(a, SafetyCulturePolicy.ReadPermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var dto = await Dto(h, db, a, h.RequestAborted); await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<RiskOutcome> Save(RiskContext<LearningCardCommand> c)
    {
        var cmd = c.Command; var x = cmd.Content;
        if (cmd.Id == Guid.Empty || x is not { Title.Length: >= 3 } || !RiskPolicy.TextShort(x.Title) || !RiskPolicy.TextLong(x.Lesson) || x.Lesson.Trim().Length < 10 || x.Change != null && !RiskPolicy.TextLong(x.Change)) return RiskOutcome.Fail(400, "invalid_request");
        if (LearningCardPolicy.Personal(x)) return RiskOutcome.Fail(422, "suspected_personal_data");
        var row = await c.Db.LearningCards.SingleOrDefaultAsync(r => r.Id == cmd.Id, c.Ct); if (row?.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row == null) { row = new() { TenantId = c.Actor.TenantId, Id = cmd.Id }; c.Db.LearningCards.Add(row); }
        else if (LearningCardPolicy.Refusal(Standing(row), LearningCardPolicy.Save, c.Actor.Id, Day(c.Now)) is { } refusal) return RiskOutcome.Fail(409, refusal);
        else { row.Revision++; row.State = LearningCardPolicy.Draft; }
        (row.Title, row.Lesson, row.Change) = (x.Title, x.Lesson, x.Change); row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        return await Record(c.Db, row, LearningCardPolicy.Save, c.Actor.Id, c.Now, JsonSerializer.Serialize(x, RiskCommands.Json), null, null, null, c.Ct);
    }

    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<LearningCardStepCommand> c)
    {
        var cmd = c.Command; var action = cmd.Action;
        if (!LearningCardPolicy.Steps.Contains(action) || (action == LearningCardPolicy.Submit ? cmd.Reason != null : !RiskPolicy.Reason(cmd.Reason)) || (action == LearningCardPolicy.PlanFollowUp) != (cmd.FollowUpDue != null) ||
            (action == LearningCardPolicy.VerifyFollowUp ? !LearningCardPolicy.Results.Contains(cmd.Result) : cmd.Result != null)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, LearningCardPolicy.Permission(action))) return RiskOutcome.Fail(403, "permission_denied");
        if (cmd.Reason != null && PilotFeedbackPolicy.SuspectedPersonalData(cmd.Reason)) return RiskOutcome.Fail(422, "suspected_personal_data");
        var row = await c.Db.LearningCards.SingleOrDefaultAsync(r => r.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var today = Day(c.Now); var standing = Standing(row);
        if (LearningCardPolicy.Refusal(standing, action, c.Actor.Id, today) is { } refusal) return RiskOutcome.Fail(refusal == "separation_of_duties" ? 403 : 409, refusal);
        if (cmd.FollowUpDue is { } due && (due <= today || due > today.AddYears(2))) return RiskOutcome.Fail(400, "invalid_request");
        row.State = LearningCardPolicy.Next(standing, action); row.Revision++;
        switch (action)
        {
            case LearningCardPolicy.Submit: row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id); break;
            case LearningCardPolicy.ApproveContent: row.ContentReviewedBy = c.Actor.Id; break;
            case LearningCardPolicy.ApprovePrivacy: row.PrivacyReviewedBy = c.Actor.Id; break;
            case LearningCardPolicy.Return: row.ContentReviewedBy = row.PrivacyReviewedBy = null; break;
            case LearningCardPolicy.Publish: row.PublishedBy = c.Actor.Id; row.PublishedAt = c.Now; break;
            case LearningCardPolicy.PlanFollowUp: (row.FollowUpText, row.FollowUpDue, row.FollowUpPlannedBy, row.FollowUpResult, row.FollowUpVerifiedBy) = (cmd.Reason, cmd.FollowUpDue, c.Actor.Id, null, null); break;
            case LearningCardPolicy.VerifyFollowUp: row.FollowUpResult = cmd.Result; row.FollowUpVerifiedBy = c.Actor.Id; break;
        }
        return await Record(c.Db, row, action, c.Actor.Id, c.Now, null, cmd.Reason, cmd.FollowUpDue, cmd.Result, c.Ct);
    }
    private static async Task<RiskOutcome> Record(PoseidonDbContext db, LearningCard row, string action, Guid actor, DateTimeOffset now, string? content, string? reason, DateOnly? due, string? result, CancellationToken ct)
    {
        row.ActorId = actor; row.SavedAt = now;
        db.LearningCardSteps.Add(new() { TenantId = row.TenantId, CardId = row.Id, Revision = row.Revision, Action = action, State = row.State, ContentJson = content, Reason = reason, FollowUpDue = due, Result = result, ActorId = actor, SavedAt = now });
        await db.SaveChangesAsync(ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static LearningCardPolicy.Standing Standing(LearningCard r) => new(r.State, RiskCommands.AuthorIds(r.AuthorsJson), r.ContentReviewedBy, r.PrivacyReviewedBy, r.PublishedBy, r.FollowUpPlannedBy, r.FollowUpDue, r.FollowUpResult);

    private static LearningCardDto Dto(HttpContext h, TrustedActor a, LearningCard r, IEnumerable<LearningCardStep> history)
    {
        var works = Works(a); var today = Day(RiskCommands.Now(h)); var standing = Standing(r);
        string[] steps = [.. LearningCardPolicy.Actions.Where(x => May(h, a, LearningCardPolicy.Permission(x)) && LearningCardPolicy.Refusal(standing, x, a.Id, today) == null)];
        return new(r.Id, r.Version, r.Revision, r.State, new(r.Title, r.Lesson, r.Change), r.PublishedAt, works ? r.FollowUpText : null, works ? r.FollowUpDue : null, works ? r.FollowUpResult : null,
            works && r.ContentReviewedBy != null, works && r.PrivacyReviewedBy != null, steps,
            !works ? [] : [.. history.OrderBy(s => s.Revision).Select(s => new LearningCardStepDto(s.Revision, s.Action, s.State, s.Reason, s.FollowUpDue, s.Result, s.ActorId, s.ActorId == a.Id, s.SavedAt))]);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, _, id, ct) =>
        await db.LearningCards.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct) is { } row ? Dto(h, a, row, await db.LearningCardSteps.AsNoTracking().Where(s => s.CardId == id).ToArrayAsync(ct)) : null;

    private static async Task<IResult> Cards(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, CardRead, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!ReadsCards(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, CardRead, 403, "permission_denied");
        var works = Works(a); var rows = await db.LearningCards.AsNoTracking().Where(r => works || r.State == LearningCardPolicy.Published).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Limit + 1).ToArrayAsync(ct);
        var ids = rows.Take(Limit).Select(r => r.Id).ToArray(); var history = works ? (await db.LearningCardSteps.AsNoTracking().Where(s => ids.Contains(s.CardId)).ToArrayAsync(ct)).ToLookup(s => s.CardId) : null;
        await RiskCommands.Audit(h, CardRead, "Success");
        return Results.Json(new LearningCardList([.. rows.Take(Limit).Select(r => Dto(h, a, r, history?[r.Id] ?? []))], rows.Length > Limit, May(h, a, LearningCardPolicy.WritePermission)), RiskCommands.Json);
    }
}
