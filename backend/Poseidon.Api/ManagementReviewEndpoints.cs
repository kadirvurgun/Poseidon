using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ManagementReviewCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid CompanyId, [property: JsonRequired] string ReviewNo, [property: JsonRequired] string Kind,
    [property: JsonRequired] string Title, [property: JsonRequired] DateOnly PeriodFrom, [property: JsonRequired] DateOnly PeriodTo, string? Reason)
{ public override string ToString() => nameof(ManagementReviewCreateCommand); }
// Exactly one of Plan, Minutes and Decision. DecisionKey belongs to Decision only.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ManagementReviewDraftCommand([property: JsonRequired] uint ExpectedVersion, ReviewPlanContent? Plan, ReviewMinutesContent? Minutes, string? DecisionKey, ReviewDecisionContent? Decision)
{ public override string ToString() => nameof(ManagementReviewDraftCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ManagementReviewFactCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid FactId, [property: JsonRequired] Guid SessionId, [property: JsonRequired] string Kind,
    DateTimeOffset? OccurredAt, string? Disposition, string? AgendaKey, Guid? PersonId, string? PersonName, string? Text, Guid? SupersedesId, string? CorrectionReason)
{ public override string ToString() => nameof(ManagementReviewFactCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ManagementReviewReasonCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);

public sealed record ReviewCompanyDto(Guid Id, string Code, string Name);
public sealed record ReviewPersonDto(Guid Id, string[] Roles);
public sealed record ReviewInputDto(string Kind, Guid Id, Guid VesselId, string Label, string? Title, string State, long Revision, string Href);
public sealed record ReviewPlanDto(long Revision, ReviewPlanContent Content, bool InputsComplete, string[] Missing, DateTimeOffset SavedAt, Guid ActorId);
public sealed record ReviewMinutesDto(long Revision, ReviewMinutesContent Content, string[] Missing, DateTimeOffset SavedAt, Guid ActorId);
public sealed record ReviewDecisionDto(string Key, long Revision, ReviewDecisionContent Content, string[] Missing, DateTimeOffset SavedAt, Guid ActorId);
public sealed record ReviewFactDto(Guid Id, Guid SessionId, string Kind, string? Disposition, string? AgendaKey, DateTimeOffset? OccurredAt, Guid? PersonId, string? PersonName, string? Text, Guid? SupersedesId,
    string? CorrectionReason, bool Current, DateTimeOffset RecordedAt, Guid ActorId);
public sealed record ReviewEventDto(long Revision, string State, string ReasonCode, string? Reason, DateTimeOffset SavedAt, Guid ActorId);
// ApprovalState is always POLICY_UNAVAILABLE: see ManagementReviewPolicy. CurrentUse is therefore always UNASSESSED.
public sealed record ManagementReviewDto(Guid Id, ReviewCompanyDto Company, string ReviewNo, string Kind, string Title, DateOnly PeriodFrom, DateOnly PeriodTo, string State, long Revision, uint Version,
    ReviewPlanDto? Plan, ReviewMinutesDto? Minutes, ReviewDecisionDto[] Decisions, ReviewFactDto[] Facts, string AttendanceState, Guid? OpenSessionId, ReviewInputDto[] Inputs, ReviewPersonDto[] People, ReviewEventDto[] History,
    string ApprovalState, string CurrentUse, bool CanSavePlan, bool CanSaveMinutes, bool CanSaveDecision, bool CanRecordFact, bool CanStartSession, bool CanRecordAttendance, bool CanCancel,
    string Provenance, DateTimeOffset SavedAt, string SourceVersion);
public sealed record ManagementReviewRowDto(Guid Id, string ReviewNo, string Kind, string Title, ReviewCompanyDto Company, DateOnly PeriodFrom, DateOnly PeriodTo, string State, int Meetings, int Decisions, int Commitments,
    DateOnly? EarliestDue, DateTimeOffset SavedAt);
public sealed record ManagementReviewPageDto(ManagementReviewRowDto[] Items, int Offset, int Limit, bool HasMore, bool CanWrite);
public sealed record ManagementReviewOptionsDto(ReviewCompanyDto[] Companies, ReviewPersonDto[] People, ReviewInputDto[] Inputs, bool InputsTruncated);

// 13.05 management-review and management-governance; 63.04 §4-10. One company record with two views. It records the preparation and what
// really happened; it approves nothing. Submission, approval, commitment opening, effectiveness and closing need the governance policy
// source of §23, which this product does not have, so no operation exists for them and the record says so.
public static class ManagementReviewEndpoints
{
    private const string Read = "ManagementReviewRead", Command = "ManagementReviewCommand";
    private const int Page = 25, InputLimit = 100;
    // Company-wide minutes may name any vessel, so a vessel-only grant opens neither screen.
    internal static bool CanRead(TrustedActor? a) => a?.CanRead == true && (a.TenantWideRead || a.TenantWideManage) && a.Permissions.Contains(ManagementReviewPolicy.ReadPermission);
    internal static bool CanWrite(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(ManagementReviewPolicy.WritePermission);
    // 63.04 §20: the list of people who were present is a separate field permission.
    internal static bool CanReadAttendance(TrustedActor? a) => CanRead(a) && a!.Permissions.Contains(ManagementReviewPolicy.AttendancePermission);

    public static void MapManagementReviews(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/governance").RequireAuthorization("DirectoryRead");
        g.MapGet("/reviews", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("ManagementReviewList").Produces<ManagementReviewPageDto>();
        g.MapGet("/review-options", (HttpContext h, PoseidonDbContext db) => Options(h, db)).WithName("ManagementReviewOptions").Produces<ManagementReviewOptionsDto>();
        g.MapGet("/reviews/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("ManagementReviewRead").Produces<ManagementReviewDto>();
        // Preparation and meeting facts are attributed human records: an automation or AI principal is refused.
        g.MapPost("/reviews", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ManagementReviewCreateCommand>(h, db, "ManagementReviewCreate", Command, false, null, null,
                (a, _) => Writer(h, a), c => c.Id, Create, Fresh(h)))
            .WithName("ManagementReviewCreate").Accepts<ManagementReviewCreateCommand>("application/json").Produces<ManagementReviewDto>();
        g.MapPut("/reviews/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ManagementReviewDraftCommand>(h, db, "ManagementReviewDraftSave", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, c => SaveDraft(c, h), Fresh(h)))
            .WithName("ManagementReviewDraftSave").Accepts<ManagementReviewDraftCommand>("application/json").Produces<ManagementReviewDto>().Produces<RiskFailure>(422);
        g.MapPost("/reviews/{id:guid}/facts", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ManagementReviewFactCommand>(h, db, "ManagementReviewFactRecord", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, c => RecordFact(c, h), Fresh(h)))
            .WithName("ManagementReviewFactRecord").Accepts<ManagementReviewFactCommand>("application/json").Produces<ManagementReviewDto>();
        g.MapPost("/reviews/{id:guid}/cancel", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ManagementReviewReasonCommand>(h, db, "ManagementReviewCancel", Command, false, id, null,
                (a, _) => Writer(h, a), _ => id, Cancel, Fresh(h)))
            .WithName("ManagementReviewCancel").Accepts<ManagementReviewReasonCommand>("application/json").Produces<ManagementReviewDto>();
    }

    private static bool Writer(HttpContext h, TrustedActor a) => CanWrite(a) && CertificateRenewalEndpoints.Human(h, a);
    private static T Content<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("management_review_content_unavailable");
    private static RiskOutcome Failed(ReviewStep s) => RiskOutcome.Fail(s.Failure switch { "invalid_request" => 400, "management_review_incomplete" => 422, _ => 409 }, s.Failure!, s.Missing.Length == 0 ? null : s.Missing);
    // With an active company in the session only that company's reviews exist for the caller.
    private static IQueryable<ManagementReview> Visible(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.ManagementReviews.Where(r => r.CompanyId == company) : db.ManagementReviews;
    private static IQueryable<Company> Companies(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.Companies.AsNoTracking().Where(c => c.Id == company) : db.Companies.AsNoTracking();
    // Accounts hold no name (52.02): a person is offered with the role bundles of the membership.
    internal static ReviewPersonDto[] People(HttpContext h, Guid tenant) => [.. h.RequestServices.GetRequiredService<FederationSettings>().Memberships
        .Where(m => m.TenantId == tenant && m.ActorKind == "Human" && ActorResolver.TrustedRoleContext(m.RoleReferences) != null).GroupBy(m => m.ActorId).Where(m => m.Count() == 1)
        .Select(m => new ReviewPersonDto(m.Key, [.. MembershipRoleBundles.All.Where(b => m.Single().RoleReferences!.Contains(b.RoleId.ToString("D"), StringComparer.OrdinalIgnoreCase)).Select(b => b.Code)]))
        .OrderBy(p => string.Join(',', p.Roles), StringComparer.Ordinal).ThenBy(p => p.Id)];
    // Only the newest revision of the plan, the minutes and every decision key.
    private static IQueryable<ManagementReviewItem> Latest(PoseidonDbContext db) => db.ManagementReviewItems.AsNoTracking()
        .Where(i => !db.ManagementReviewItems.Any(n => n.ReviewId == i.ReviewId && n.Kind == i.Kind && n.ItemKey == i.ItemKey && n.ItemRevision > i.ItemRevision));
    private static Task<ReviewFact[]> Facts(PoseidonDbContext db, Guid review, CancellationToken ct) => db.ManagementReviewFacts.AsNoTracking().Where(f => f.ReviewId == review)
        .OrderBy(f => f.RecordedAt).ThenBy(f => f.Id).Select(f => new ReviewFact(f.Id, f.SessionId, f.Kind, f.OccurredAt, f.PersonId, f.Disposition, f.SupersedesId)).ToArrayAsync(ct);

    private static async Task<(ManagementReview? Row, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, uint version)
    {
        var id = c.RouteId!.Value; var r = await Visible(c.Db, c.Actor).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        return r == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : r.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (r, null);
    }
    // One appended event per command. The head moves first so that a concurrent command on the same review loses.
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, ManagementReview r, string state, string code, string? reason, object? child = null)
    {
        // Once a person adds content the record is no longer the synthetic draft; a cancellation adds none.
        r.Revision++; r.State = state; r.ActorId = c.Actor.Id; r.SavedAt = c.Now; if (child != null) r.Provenance = "UserDeclaredUnverified";
        await c.Db.SaveChangesAsync(c.Ct);
        if (child != null) c.Db.Add(child);
        c.Db.ManagementReviewEvents.Add(new() { TenantId = r.TenantId, ReviewId = r.Id, Revision = r.Revision, State = state, ReasonCode = code, Reason = reason, ActorId = c.Actor.Id, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }

    private static async Task<RiskOutcome> Create(RiskContext<ManagementReviewCreateCommand> c)
    {
        var cmd = c.Command;
        // An extraordinary review says why it is held; a periodic one takes its reason from its cycle (§6).
        if (cmd.Id == Guid.Empty || !RiskPolicy.TextShort(cmd.ReviewNo) || cmd.ReviewNo.Length > 50 || !ManagementReviewPolicy.Kinds.Contains(cmd.Kind) || !RiskPolicy.TextShort(cmd.Title) || cmd.PeriodTo < cmd.PeriodFrom ||
            (cmd.Reason != null || cmd.Kind == "EXTRAORDINARY") && !RiskPolicy.Reason(cmd.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        if (!await Companies(c.Db, c.Actor).AnyAsync(x => x.Id == cmd.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "company_unavailable");
        if (await c.Db.ManagementReviews.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.ManagementReviews.AnyAsync(r => r.CompanyId == cmd.CompanyId && r.ReviewNo == cmd.ReviewNo, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        c.Db.ManagementReviews.Add(new() { TenantId = c.Actor.TenantId, Id = cmd.Id, CompanyId = cmd.CompanyId, ReviewNo = cmd.ReviewNo, Kind = cmd.Kind, Title = cmd.Title, PeriodFrom = cmd.PeriodFrom, PeriodTo = cmd.PeriodTo,
            CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.ManagementReviewEvents.Add(new() { TenantId = c.Actor.TenantId, ReviewId = cmd.Id, Revision = 1, ReasonCode = "CREATE", Reason = cmd.Reason, ActorId = c.Actor.Id, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<RiskOutcome> SaveDraft(RiskContext<ManagementReviewDraftCommand> c, HttpContext h)
    {
        var cmd = c.Command; var (r, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (new object?[] { cmd.Plan, cmd.Minutes, cmd.Decision }.Count(x => x != null) != 1 || (cmd.Decision != null) != (cmd.DecisionKey != null) || cmd.DecisionKey != null && !ManagementReviewPolicy.Key(cmd.DecisionKey))
            return RiskOutcome.Fail(400, "invalid_request");
        var kind = cmd.Plan != null ? ManagementReviewPolicy.Plan : cmd.Minutes != null ? ManagementReviewPolicy.Minutes : ManagementReviewPolicy.Decision;
        if (!(cmd.Plan != null ? ManagementReviewPolicy.ValidPlan(cmd.Plan) : cmd.Minutes != null ? ManagementReviewPolicy.ValidMinutes(cmd.Minutes) : ManagementReviewPolicy.ValidDecision(cmd.Decision)))
            return RiskOutcome.Fail(400, "invalid_request");
        var step = ManagementReviewPolicy.SaveDraft(r!.State, kind, await Facts(c.Db, r.Id, c.Ct)); if (step.ToState == null) return Failed(step);
        var key = cmd.DecisionKey ?? ""; var stored = await Latest(c.Db).SingleOrDefaultAsync(i => i.ReviewId == r.Id && i.Kind == kind && i.ItemKey == key, c.Ct);
        if (kind == ManagementReviewPolicy.Decision && stored == null && await Latest(c.Db).CountAsync(i => i.ReviewId == r.Id && i.Kind == kind, c.Ct) >= ManagementReviewPolicy.MaxDecisions)
            return RiskOutcome.Fail(409, "record_limit_reached");
        object content = cmd.Plan ?? (object?)cmd.Minutes ?? cmd.Decision!; var json = JsonSerializer.Serialize(content, content.GetType(), RiskCommands.Json);
        // A person who is no longer a member may stay in a saved text but cannot be chosen again.
        Guid[] before = stored == null ? [] : PeopleIn(kind, stored.ContentJson); var members = People(h, c.Actor.TenantId).Select(p => p.Id).ToHashSet();
        if (PeopleIn(kind, json).Except(before).Any(p => !members.Contains(p))) return RiskOutcome.Fail(422, "person_unavailable");
        if (cmd.Plan != null)
        {
            var (plan, refused) = await Inputs(c, stored == null ? null : Content<ReviewPlanContent>(stored.ContentJson), cmd.Plan); if (refused != null) return refused;
            json = JsonSerializer.Serialize(plan, RiskCommands.Json);
        }
        var row = new ManagementReviewItem { TenantId = r.TenantId, ReviewId = r.Id, Kind = kind, ItemKey = key, ItemRevision = (stored?.ItemRevision ?? 0) + 1, ContentJson = json,
            Hash = RegisterStorage.Hash(r.Id + ":" + kind + ":" + key + ":" + json), ActorId = c.Actor.Id, SavedAt = c.Now };
        return await Save(c, r, step.ToState, kind + "_SAVE", null, row);
    }
    private static Guid[] PeopleIn(string kind, string json)
    {
        if (kind == ManagementReviewPolicy.Plan) { var p = Content<ReviewPlanContent>(json); return [.. p.Agenda.Select(a => a.OwnerId).Append(p.ChairId).OfType<Guid>().Concat(p.ParticipantIds).Distinct()]; }
        return kind == ManagementReviewPolicy.Decision ? [.. Content<ReviewDecisionContent>(json).Commitments.SelectMany(s => new[] { s.OwnerId, s.EvaluatorId }).OfType<Guid>().Distinct()] : [];
    }
    // New links must be readable by the editor. Links the editor cannot see stay on their agenda item; an editor cannot drop them unseen.
    private static async Task<(ReviewPlanContent? Plan, RiskOutcome? Failure)> Inputs(RiskContext<ManagementReviewDraftCommand> c, ReviewPlanContent? stored, ReviewPlanContent next)
    {
        ReviewAgendaItem[] old = stored?.Agenda ?? [];
        var seen = (await ManagementReviewInputs.Resolve(c.Db, c.Actor, [.. old.Concat(next.Agenda).SelectMany(a => a.Inputs).Distinct()], c.Ct)).Select(i => new ReviewInputRef(i.Kind, i.Id)).ToHashSet();
        if (next.Agenda.Any(a => a.Inputs.Any(i => !seen.Contains(i)))) return (null, RiskOutcome.Fail(422, "linked_resource_unavailable"));
        var hidden = old.Where(a => a.Inputs.Any(i => !seen.Contains(i))).ToDictionary(a => a.Key, a => a.Inputs.Where(i => !seen.Contains(i)).ToArray());
        if (hidden.Keys.Any(k => next.Agenda.All(a => a.Key != k))) return (null, RiskOutcome.Fail(422, "scope_incomplete"));
        var merged = next with { Agenda = [.. next.Agenda.Select(a => hidden.TryGetValue(a.Key, out var kept) ? a with { Inputs = [.. a.Inputs, .. kept] } : a)] };
        return ManagementReviewPolicy.ValidPlan(merged) ? (merged, null) : (null, RiskOutcome.Fail(409, "record_limit_reached"));
    }

    private static async Task<RiskOutcome> RecordFact(RiskContext<ManagementReviewFactCommand> c, HttpContext h)
    {
        var cmd = c.Command; var (r, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        // A person is named only in an attendance record, either as a member or by the reported name, never both.
        var attendance = cmd.Kind == ManagementReviewPolicy.Attendance; var hasPerson = cmd.PersonId != null || cmd.PersonName != null;
        if (cmd.PersonId != null && cmd.PersonName != null || !attendance && hasPerson || cmd.PersonName != null && !RiskPolicy.TextShort(cmd.PersonName) || cmd.AgendaKey != null && !ManagementReviewPolicy.Key(cmd.AgendaKey))
            return RiskOutcome.Fail(400, "invalid_request");
        if (attendance && !CanReadAttendance(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
        var facts = await Facts(c.Db, r!.Id, c.Ct); var fact = new ReviewFact(cmd.FactId, cmd.SessionId, cmd.Kind, cmd.OccurredAt, cmd.PersonId, cmd.Disposition, cmd.SupersedesId);
        var step = ManagementReviewPolicy.RecordFact(r.State, fact, cmd.Text, cmd.CorrectionReason, facts, hasPerson, c.Now); if (step.ToState == null) return Failed(step);
        if (facts.Any(f => f.Id == cmd.FactId)) return RiskOutcome.Fail(409, "version_conflict");
        if (cmd.PersonId is { } person && People(h, c.Actor.TenantId).All(p => p.Id != person) && facts.All(f => f.PersonId != person)) return RiskOutcome.Fail(422, "person_unavailable");
        if (cmd.AgendaKey is { } agenda)
        {
            var plan = await Latest(c.Db).Where(i => i.ReviewId == r.Id && i.Kind == ManagementReviewPolicy.Plan).Select(i => i.ContentJson).SingleOrDefaultAsync(c.Ct);
            if (plan == null || Content<ReviewPlanContent>(plan).Agenda.All(a => a.Key != agenda)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        }
        return await Save(c, r, step.ToState, cmd.SupersedesId == null ? "FACT" : "FACT_CORRECTION", null, new ManagementReviewFact { TenantId = r.TenantId, ReviewId = r.Id, Id = cmd.FactId, SessionId = cmd.SessionId,
            Kind = cmd.Kind, Disposition = cmd.Disposition, AgendaKey = cmd.AgendaKey, OccurredAt = cmd.OccurredAt?.ToUniversalTime(), PersonId = cmd.PersonId, PersonName = cmd.PersonName, Text = cmd.Text, SupersedesId = cmd.SupersedesId,
            CorrectionReason = cmd.CorrectionReason, ActorId = c.Actor.Id, RecordedAt = c.Now });
    }

    private static async Task<RiskOutcome> Cancel(RiskContext<ManagementReviewReasonCommand> c)
    {
        var (r, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var step = ManagementReviewPolicy.Cancel(r!.State, c.Command.Reason, await c.Db.ManagementReviewFacts.AnyAsync(f => f.ReviewId == r.Id, c.Ct));
        return step.ToState == null ? Failed(step) : await Save(c, r, step.ToState, "CANCEL", c.Command.Reason);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, IResult? Failure)> ReadGate(HttpContext h, PoseidonDbContext db, bool write = false, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _, extra)) return (null, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var actor = RiskCommands.Actor(h);
        return (write ? actor != null && Writer(h, actor) : CanRead(actor)) && db.TenantId == actor!.TenantId ? (actor, null) : (null, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db, false, ["offset"]); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var offset = 0;
        if (h.Request.Query.ContainsKey("offset") && (!int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 100000))
            return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var rows = await Visible(db, a).AsNoTracking().OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Skip(offset).Take(Page + 1).ToArrayAsync(ct);
        var shown = rows.Take(Page).ToArray(); var ids = shown.Select(r => r.Id).ToArray();
        var companies = (await Companies(db, a).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).ToArrayAsync(ct)).ToDictionary(c => c.Id);
        var decisions = (await Latest(db).Where(i => ids.Contains(i.ReviewId) && i.Kind == ManagementReviewPolicy.Decision).Select(i => new { i.ReviewId, i.ContentJson }).ToArrayAsync(ct))
            .ToLookup(i => i.ReviewId, i => Content<ReviewDecisionContent>(i.ContentJson));
        var meetings = (await db.ManagementReviewFacts.AsNoTracking().Where(f => ids.Contains(f.ReviewId) && f.Kind == ManagementReviewPolicy.SessionStart).Select(f => new { f.ReviewId, f.SessionId }).Distinct().ToArrayAsync(ct)).ToLookup(f => f.ReviewId);
        var items = shown.Select(r =>
        {
            var specs = decisions[r.Id].SelectMany(d => d.Commitments).ToArray();
            return new ManagementReviewRowDto(r.Id, r.ReviewNo, r.Kind, r.Title, companies[r.CompanyId], r.PeriodFrom, r.PeriodTo, r.State, meetings[r.Id].Count(), decisions[r.Id].Count(), specs.Length, specs.Min(s => s.DueDate), r.SavedAt);
        }).ToArray();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new ManagementReviewPageDto(items, offset, Page, rows.Length > Page, Writer(h, a)), RiskCommands.Json);
    }

    private static async Task<IResult> Options(HttpContext h, PoseidonDbContext db)
    {
        var (actor, failure) = await ReadGate(h, db, true); if (failure != null) return failure;
        var companies = await Companies(db, actor!).OrderBy(c => c.Code).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).ToArrayAsync(h.RequestAborted);
        var (inputs, truncated) = await ManagementReviewInputs.Offer(db, actor!, InputLimit, h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new ManagementReviewOptionsDto(companies, People(h, actor!.TenantId), inputs, truncated), RiskCommands.Json);
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (actor, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var dto = await Describe(h, db, actor!, id, h.RequestAborted);
        if (dto == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, actor, _, id, ct) => await Describe(h, db, actor, id, ct);

    private static async Task<ManagementReviewDto?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var r = await Visible(db, a).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (r == null) return null;
        var company = await db.Companies.AsNoTracking().Where(c => c.Id == r.CompanyId).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).SingleAsync(ct);
        var items = await Latest(db).Where(i => i.ReviewId == id).OrderBy(i => i.ItemKey).ToArrayAsync(ct);
        var stored = await db.ManagementReviewFacts.AsNoTracking().Where(f => f.ReviewId == id).OrderBy(f => f.RecordedAt).ThenBy(f => f.Id).ToArrayAsync(ct);
        var facts = stored.Select(f => new ReviewFact(f.Id, f.SessionId, f.Kind, f.OccurredAt, f.PersonId, f.Disposition, f.SupersedesId)).ToArray();
        var effective = ManagementReviewPolicy.Effective(facts).Select(f => f.Id).ToHashSet();
        ReviewPlanDto? plan = null; ReviewInputDto[] inputs = [];
        if (items.SingleOrDefault(i => i.Kind == ManagementReviewPolicy.Plan) is { } planRow)
        {
            var content = Content<ReviewPlanContent>(planRow.ContentJson); ReviewInputRef[] links = [.. content.Agenda.SelectMany(x => x.Inputs).Distinct()];
            inputs = await ManagementReviewInputs.Resolve(db, a, links, ct); var seen = inputs.Select(i => new ReviewInputRef(i.Kind, i.Id)).ToHashSet();
            // A linked record outside the reader's access is not returned, not even as an identifier or a number.
            plan = new(planRow.ItemRevision, content with { Agenda = [.. content.Agenda.Select(x => x with { Inputs = [.. x.Inputs.Where(seen.Contains)] })] }, seen.Count == links.Length,
                ManagementReviewPolicy.PlanMissing(content), planRow.SavedAt, planRow.ActorId);
        }
        ReviewDecisionDto[] decisions = [.. items.Where(i => i.Kind == ManagementReviewPolicy.Decision).Select(i =>
            { var d = Content<ReviewDecisionContent>(i.ContentJson); return new ReviewDecisionDto(i.ItemKey, i.ItemRevision, d, ManagementReviewPolicy.DecisionMissing(d), i.SavedAt, i.ActorId); })];
        ReviewMinutesDto? minutes = null;
        if (items.SingleOrDefault(i => i.Kind == ManagementReviewPolicy.Minutes) is { } m)
        {
            var content = Content<ReviewMinutesContent>(m.ContentJson);
            minutes = new(m.ItemRevision, content, ManagementReviewPolicy.MinutesMissing(content, facts, plan?.Missing is [ManagementReviewPolicy.PolicyMissing], decisions.Length > 0), m.SavedAt, m.ActorId);
        }
        var history = await db.ManagementReviewEvents.AsNoTracking().Where(e => e.ReviewId == id).OrderByDescending(e => e.Revision).Take(50)
            .Select(e => new ReviewEventDto(e.Revision, e.State, e.ReasonCode, e.Reason, e.SavedAt, e.ActorId)).ToArrayAsync(ct);
        var names = CanReadAttendance(a); var write = Writer(h, a); var open = ManagementReviewPolicy.OpenSession(facts);
        if (!names) stored = [.. stored.Where(f => f.Kind != ManagementReviewPolicy.Attendance)];
        var named = items.SelectMany(i => PeopleIn(i.Kind, i.ContentJson)).Concat(stored.Select(f => f.PersonId).OfType<Guid>()).Concat(items.Select(i => i.ActorId)).Concat(stored.Select(f => f.ActorId))
            .Concat(history.Select(e => e.ActorId)).ToHashSet();
        return new(r.Id, company, r.ReviewNo, r.Kind, r.Title, r.PeriodFrom, r.PeriodTo, r.State, r.Revision, r.Version, plan, minutes, decisions,
            [.. stored.Select(f => new ReviewFactDto(f.Id, f.SessionId, f.Kind, f.Disposition, f.AgendaKey, f.OccurredAt, f.PersonId, f.PersonName, f.Text, f.SupersedesId, f.CorrectionReason, effective.Contains(f.Id), f.RecordedAt, f.ActorId))],
            names ? "AVAILABLE" : "ACCESS_REQUIRED", open, inputs, [.. People(h, a.TenantId).Where(p => named.Contains(p.Id))], history, "POLICY_UNAVAILABLE", "UNASSESSED",
            write && Saves(ManagementReviewPolicy.Plan), write && Saves(ManagementReviewPolicy.Minutes), write && Saves(ManagementReviewPolicy.Decision), write && r.State == ManagementReviewPolicy.InProgress, write && open == null,
            write && names && r.State == ManagementReviewPolicy.InProgress, write && ManagementReviewPolicy.Cancel(r.State, new string('x', 10), facts.Length > 0).ToState != null, r.Provenance, r.SavedAt, ManagementReviewPolicy.SourceVersion);
        bool Saves(string kind) => ManagementReviewPolicy.SaveDraft(r.State, kind, facts).ToState != null;
    }
}

// Agenda inputs: existing records of other modules under their own read rule and the reader's vessel scope. Safety reports, investigations
// and their actions are not a source here, and neither are security plans, so none of them can be linked, named or counted.
internal static class ManagementReviewInputs
{
    private static bool Readable(TrustedActor a, string kind) => kind switch
    {
        "DOCUMENT" => ControlledDocumentEndpoints.CanReadDocuments(a),
        "INSPECTION" or "FINDING" => AssuranceAccess.Reader(a),
        "RISK" => RiskAssessmentEndpoints.CanRead(a),
        "CHANGE" => MocEndpoints.CanRead(a),
        _ => false
    };
    internal static async Task<ReviewInputDto[]> Resolve(PoseidonDbContext db, TrustedActor a, ReviewInputRef[] links, CancellationToken ct)
    {
        var result = new List<ReviewInputDto>();
        foreach (var kind in links.GroupBy(l => l.Kind)) { var ids = kind.Select(l => l.Id).ToArray(); result.AddRange(await Rows(db, a, kind.Key, ids, ids.Length, ct)); }
        return [.. result.OrderBy(i => i.Kind, StringComparer.Ordinal).ThenBy(i => i.Label, StringComparer.Ordinal).ThenBy(i => i.Id)];
    }
    internal static async Task<(ReviewInputDto[] Items, bool Truncated)> Offer(PoseidonDbContext db, TrustedActor a, int limit, CancellationToken ct)
    {
        var result = new List<ReviewInputDto>(); var truncated = false;
        foreach (var kind in ManagementReviewPolicy.InputKinds) { var rows = await Rows(db, a, kind, null, limit + 1, ct); truncated |= rows.Length > limit; result.AddRange(rows.Take(limit)); }
        return ([.. result], truncated);
    }
    // ids null: records that may be offered. Of risk assessments only approved ones, of documents only published ones.
    private static async Task<ReviewInputDto[]> Rows(PoseidonDbContext db, TrustedActor a, string kind, Guid[]? ids, int take, CancellationToken ct)
    {
        if (!Readable(a, kind)) return [];
        var scope = a.Scope(db.Vessels.AsNoTracking()); var all = ids == null; var wanted = ids ?? [];
        switch (kind)
        {
            case "DOCUMENT":
                return [.. (await db.ControlledDocuments.AsNoTracking().Where(d => scope.Any(v => v.Id == d.VesselId) && !d.IspsRestricted && d.CurrentRevision != null && (all ? d.DisposalState != "APPROVED" : wanted.Contains(d.Id)))
                    .OrderBy(d => d.Code).ThenBy(d => d.Id).Take(take).Select(d => new { d.Id, d.VesselId, d.Code, d.Title, d.CurrentRevision, d.DisposalState }).ToArrayAsync(ct))
                    .Select(d => new ReviewInputDto(kind, d.Id, d.VesselId, d.Code, d.Title, d.DisposalState == "APPROVED" ? "DISPOSED" : "PUBLISHED", d.CurrentRevision!.Value, $"/app/document-compare/{d.VesselId}?document={d.Id}"))];
            case "INSPECTION":
                return [.. (await db.AssuranceInspections.AsNoTracking().Where(i => scope.Any(v => v.Id == i.VesselId) && (all || wanted.Contains(i.Id))).OrderByDescending(i => i.InspectionDate).ThenBy(i => i.Id).Take(take)
                    .Select(i => new { i.Id, i.VesselId, i.ReferenceNo, i.Programme, i.State, i.Revision }).ToArrayAsync(ct))
                    .Select(i => new ReviewInputDto(kind, i.Id, i.VesselId, i.ReferenceNo, i.Programme, i.State, i.Revision, $"/app/industry-assurance?vessel={i.VesselId}&inspection={i.Id}"))];
            case "FINDING":
                return [.. (await db.AssuranceFindings.AsNoTracking().Where(f => scope.Any(v => v.Id == f.VesselId) && (all || wanted.Contains(f.Id)))
                    .Join(db.AssuranceInspections.AsNoTracking(), f => new { f.VesselId, Id = f.InspectionId }, i => new { i.VesselId, i.Id }, (f, i) => new { f.Id, f.VesselId, f.InspectionId, f.QuestionRef, f.State, f.Revision, f.CreatedAt, i.ReferenceNo })
                    .OrderByDescending(f => f.CreatedAt).ThenBy(f => f.Id).Take(take).ToArrayAsync(ct))
                    .Select(f => new ReviewInputDto(kind, f.Id, f.VesselId, f.ReferenceNo, f.QuestionRef, f.State, f.Revision, $"/app/industry-assurance?vessel={f.VesselId}&inspection={f.InspectionId}"))];
            case "RISK":
                return [.. (await db.RiskAssessments.AsNoTracking().Where(r => scope.Any(v => v.Id == r.VesselId) && (all ? r.State == RiskPolicy.Approved : wanted.Contains(r.Id))).OrderBy(r => r.AssessmentNo).ThenBy(r => r.Id).Take(take)
                    .Select(r => new { r.Id, r.VesselId, r.AssessmentNo, r.ContentJson, r.State, r.Revision }).ToArrayAsync(ct))
                    .Select(r => new ReviewInputDto(kind, r.Id, r.VesselId, r.AssessmentNo, JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json)?.Title, r.State, r.Revision, $"/app/risk-assessment/{r.VesselId}?id={r.Id}"))];
            default:
                return [.. (await db.MocRecords.AsNoTracking().Where(r => scope.Any(v => v.Id == r.VesselId) && (all ? r.State != MocPolicy.Cancelled : wanted.Contains(r.Id))).OrderBy(r => r.MocNo).ThenBy(r => r.Id).Take(take)
                    .Select(r => new { r.Id, r.VesselId, r.MocNo, r.ContentJson, r.State, r.Revision }).ToArrayAsync(ct))
                    .Select(r => new ReviewInputDto(kind, r.Id, r.VesselId, r.MocNo, MocEndpoints.Content(r.ContentJson).Title, r.State, r.Revision, $"/app/management-of-change/{r.VesselId}?id={r.Id}"))];
        }
    }
}
