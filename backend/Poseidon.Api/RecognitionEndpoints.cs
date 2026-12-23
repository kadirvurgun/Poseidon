using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// ExpectedVersion 0 creates the record; CompanyId, Code, ProgramId and NomineeId never change afterwards.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecognitionProgramSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid CompanyId, [property: JsonRequired] string Code, [property: JsonRequired] RecognitionProgramContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecognitionNominationSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid ProgramId, [property: JsonRequired] Guid NomineeId, [property: JsonRequired] RecognitionNominationContent Content)
{ public override string ToString() => nameof(RecognitionNominationSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecognitionSubmitCommand([property: JsonRequired] uint ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecognitionDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason, string[]? Assessment, [property: JsonRequired] bool NoConflict)
{ public override string ToString() => nameof(RecognitionDecisionCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecognitionReasonCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(RecognitionReasonCommand); }

public sealed record RecognitionEventDto(long Revision, string State, string ReasonCode, string? Reason, Guid ActorId, DateTimeOffset SavedAt);
public sealed record RecognitionProgramDto(Guid Id, ReviewCompanyDto Company, string Code, RecognitionProgramContent Content, string State, long Revision, uint Version, string[] Missing, RecognitionEventDto[] History,
    bool CanEdit, bool CanSubmit, bool CanDecide, bool CanClose);
// AiImpact and SuggestedPoints are always NOT_AVAILABLE: no model and no points exist in this product (14.02 rows 8 and 9).
public sealed record RecognitionNominationDto(Guid Id, Guid ProgramId, string ProgramCode, string[] Criteria, Guid NomineeId, Guid NominatorId, RecognitionNominationContent Content, string State, long Revision, uint Version, string[] Missing,
    string AiImpact, string SuggestedPoints, string[] Assessment, RecognitionEventDto[] History, bool CanEdit, bool CanSubmit, bool CanDecide, bool CanWithdraw);
// No number of nominations is returned anywhere: in a small crew a count alone can point to a person.
public sealed record RecognitionDto(string SchemaVersion, string Mode, RecognitionProgramDto[] Programs, RecognitionNominationDto[] Nominations, bool MoreNominations, ReviewCompanyDto[] Companies, ReviewPersonDto[] People,
    bool CanNominate, bool CanReview, bool CanManage, bool CanPublish);

// 13.05 recognition-review; 57.01. A nomination is confidential: it exists only for its nominator, for a reviewer who is not the nominee and,
// once approved, for the nominee. Nothing here reads a safety event, so a confidential reporter cannot be found through it.
public static class RecognitionEndpoints
{
    private const string Read = "RecognitionRead", Command = "RecognitionCommand", Contract = "recognition.v1", Mode = "RECOGNITION_ONLY", NotAvailable = "NOT_AVAILABLE";
    private const string Program = RecognitionPolicy.Program, Nomination = RecognitionPolicy.Nomination;
    private const int Max = 100;
    private static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    // Reviewing and program work covers a whole company, so a vessel-only grant is not enough for it.
    internal static bool Wide(TrustedActor a) => a.TenantWideRead || a.TenantWideManage;
    internal static bool CanReview(TrustedActor? a) => Has(a, RecognitionPolicy.ReviewPermission) && Wide(a!);
    private static bool CanManage(TrustedActor? a) => Has(a, RecognitionPolicy.ManagePermission) && Wide(a!);
    private static bool CanPublish(TrustedActor? a) => Has(a, RecognitionPolicy.PublishPermission) && Wide(a!);
    internal static bool CanRead(TrustedActor? a) => Has(a, RecognitionPolicy.NominatePermission) || CanReview(a) || CanManage(a) || CanPublish(a);
    private static bool Human(HttpContext h, TrustedActor a) => a.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a);
    private static bool Nominator(HttpContext h, TrustedActor a) => Has(a, RecognitionPolicy.NominatePermission) && Human(h, a);
    private static bool Reviewer(HttpContext h, TrustedActor a) => CanReview(a) && Human(h, a);
    private static bool Manager(HttpContext h, TrustedActor a) => CanManage(a) && Human(h, a);
    private static bool Publisher(HttpContext h, TrustedActor a) => CanPublish(a) && Human(h, a);

    public static void MapRecognition(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/recognition").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("RecognitionRead").Produces<RecognitionDto>();
        void Map<T, TDto>(string method, string path, string name, Func<HttpContext, TrustedActor, bool> allowed, Func<RiskContext<T>, HttpContext, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Command, false, id, null, (a, _) => allowed(h, a), _ => id, c => apply(c, h),
                    async (d, a, _, key, ct) => await One(h, d, a, key, ct)))
                .WithName(name).Accepts<T>("application/json").Produces<TDto>().Produces<RiskFailure>(422);
        Map<RecognitionProgramSaveCommand, RecognitionProgramDto>("PUT", "/programs/{id:guid}", "RecognitionProgramSave", Manager, SaveProgram);
        Map<RecognitionSubmitCommand, RecognitionProgramDto>("POST", "/programs/{id:guid}/submit", "RecognitionProgramSubmit", Manager, (c, _) => Submit(c, Program));
        Map<RecognitionDecisionCommand, RecognitionProgramDto>("POST", "/programs/{id:guid}/decision", "RecognitionProgramDecide", Publisher, (c, _) => Decide(c, Program));
        Map<RecognitionReasonCommand, RecognitionProgramDto>("POST", "/programs/{id:guid}/close", "RecognitionProgramClose", Manager, (c, _) => End(c, Program));
        Map<RecognitionNominationSaveCommand, RecognitionNominationDto>("PUT", "/nominations/{id:guid}", "RecognitionNominationSave", Nominator, SaveNomination);
        Map<RecognitionSubmitCommand, RecognitionNominationDto>("POST", "/nominations/{id:guid}/submit", "RecognitionNominationSubmit", Nominator, (c, _) => Submit(c, Nomination));
        Map<RecognitionDecisionCommand, RecognitionNominationDto>("POST", "/nominations/{id:guid}/decision", "RecognitionNominationDecide", Reviewer, (c, _) => Decide(c, Nomination));
        Map<RecognitionReasonCommand, RecognitionNominationDto>("POST", "/nominations/{id:guid}/withdraw", "RecognitionNominationWithdraw", Nominator, (c, _) => End(c, Nomination));
    }

    internal static T Content<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("recognition_content_unavailable");
    private static string Json<T>(T content) => JsonSerializer.Serialize(content, RiskCommands.Json);
    private static DateOnly Day(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);
    // Never AsNoTracking here: inside Visible it would apply to the whole query, and an edit of the record would be lost without an error.
    internal static IQueryable<Company> Companies(PoseidonDbContext db, TrustedActor a)
    {
        IQueryable<Company> rows = db.Companies; if (a.ActiveCompanyId is { } active) return rows.Where(c => c.Id == active);
        if (Wide(a)) return rows;
        var owned = a.Scope(db.Vessels).Select(v => v.CompanyId); return rows.Where(c => owned.Contains(c.Id));
    }
    internal static IQueryable<RecognitionRecord> Visible(PoseidonDbContext db, TrustedActor a, string kind)
    {
        var companies = Companies(db, a).Select(c => c.Id); var rows = db.RecognitionRecords.Where(r => r.Kind == kind && companies.Contains(r.CompanyId)); var id = a.Id; var review = CanReview(a);
        if (kind == Program) return CanManage(a) || CanPublish(a) ? rows : rows.Where(r => r.State == RecognitionPolicy.Published || r.State == RecognitionPolicy.Closed);
        // RecognitionPolicy.MayRead as a query.
        return rows.Where(r => r.CreatedBy == id || r.NomineeId == id && r.State == RecognitionPolicy.Approved || review && r.NomineeId != id);
    }

    // ---- Commands ----------------------------------------------------------------------
    private static RiskOutcome Failed(RecognitionStep s) => RiskOutcome.Fail(s.Failure switch { "invalid_request" => 400, "recognition_incomplete" or "recognition_conflict_declared" => 422, "separation_of_duties" => 403, _ => 409 }, s.Failure!, s.Missing.Length == 0 ? null : s.Missing);
    private static async Task<(RecognitionRecord? Row, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, string kind, uint version)
    {
        var id = c.RouteId!.Value; var r = await Visible(c.Db, c.Actor, kind).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        // An untracked row would be "saved" without being stored.
        if (r != null && c.Db.Entry(r).State == EntityState.Detached) throw new InvalidOperationException("A recognition record must be read tracked before a change.");
        return r == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : r.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (r, null);
    }
    private static RecognitionEvent Entry(RecognitionRecord r, string code, string? reason) => new() { TenantId = r.TenantId, RecordId = r.Id, Revision = r.Revision, State = r.State, ReasonCode = code, Reason = reason, ContentJson = r.ContentJson, ActorId = r.ActorId, SavedAt = r.SavedAt };
    // The head moves first, so a concurrent command on the same record loses.
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, RecognitionRecord r, string state, string code, string? reason, RecognitionDecision? decision = null)
    {
        r.Revision++; r.State = state; r.ActorId = c.Actor.Id; r.SavedAt = c.Now; await c.Db.SaveChangesAsync(c.Ct);
        c.Db.RecognitionEvents.Add(Entry(r, code, reason)); if (decision != null) { decision.Revision = r.Revision; c.Db.RecognitionDecisions.Add(decision); }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static async Task<RiskOutcome> Create<T>(RiskContext<T> c, RecognitionRecord row)
    {
        if (await c.Db.RecognitionRecords.AnyAsync(r => r.Id == c.RouteId, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        row.TenantId = c.Actor.TenantId; row.Id = c.RouteId!.Value; row.AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id); row.CreatedBy = row.ActorId = c.Actor.Id; row.SavedAt = c.Now;
        c.Db.RecognitionRecords.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        c.Db.RecognitionEvents.Add(Entry(row, "CREATE", null)); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, 1);
    }
    private static async Task<RiskOutcome> Edit<T>(RiskContext<T> c, RecognitionRecord r, string json)
    {
        var step = RecognitionPolicy.Edit(r.State); if (step.ToState == null) return Failed(step);
        r.ContentJson = json; r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id); return await Save(c, r, step.ToState, "EDIT", null);
    }
    private static async Task<RiskOutcome> SaveProgram(RiskContext<RecognitionProgramSaveCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (!RecognitionPolicy.Valid(cmd.Content) || !IntegrationPolicy.Code(cmd.Code)) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.ExpectedVersion != 0)
        {
            var (r, failure) = await Tracked(c, Program, cmd.ExpectedVersion); if (failure != null) return failure;
            return r!.CompanyId != cmd.CompanyId || r.Code != cmd.Code ? RiskOutcome.Fail(400, "invalid_request") : await Edit(c, r, Json(cmd.Content));
        }
        if (!await Companies(c.Db, c.Actor).AnyAsync(x => x.Id == cmd.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "company_unavailable");
        if (await c.Db.RecognitionRecords.AnyAsync(r => r.CompanyId == cmd.CompanyId && r.Code == cmd.Code, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        return await Create(c, new() { CompanyId = cmd.CompanyId, Kind = Program, Code = cmd.Code, ContentJson = Json(cmd.Content) });
    }
    private static async Task<RiskOutcome> SaveNomination(RiskContext<RecognitionNominationSaveCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (!RecognitionPolicy.Valid(cmd.Content)) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.ExpectedVersion != 0)
        {
            var (r, failure) = await Tracked(c, Nomination, cmd.ExpectedVersion); if (failure != null) return failure;
            return r!.CreatedBy != c.Actor.Id ? RiskOutcome.Fail(403, "permission_denied") : r.ProgramId != cmd.ProgramId || r.NomineeId != cmd.NomineeId ? RiskOutcome.Fail(400, "invalid_request") : await Edit(c, r, Json(cmd.Content));
        }
        if (cmd.NomineeId == c.Actor.Id) return RiskOutcome.Fail(403, "separation_of_duties");
        var company = await Visible(c.Db, c.Actor, Program).Where(p => p.Id == cmd.ProgramId && p.State == RecognitionPolicy.Published).Select(p => (Guid?)p.CompanyId).SingleOrDefaultAsync(c.Ct);
        if (company == null) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        if (ManagementReviewEndpoints.People(h, c.Actor.TenantId).All(p => p.Id != cmd.NomineeId)) return RiskOutcome.Fail(422, "person_unavailable");
        return await Create(c, new() { CompanyId = company.Value, Kind = Nomination, ProgramId = cmd.ProgramId, NomineeId = cmd.NomineeId, ContentJson = Json(cmd.Content) });
    }
    private static string[] Missing(RecognitionRecord r, RecognitionRecord? program, DateOnly today) => r.Kind == Program ? RecognitionPolicy.Missing(Content<RecognitionProgramContent>(r.ContentJson))
        : RecognitionPolicy.Missing(Content<RecognitionNominationContent>(r.ContentJson), Content<RecognitionProgramContent>(program!.ContentJson), program.State, today);
    private static async Task<RecognitionRecord?> Parent(PoseidonDbContext db, RecognitionRecord r, CancellationToken ct) => r.ProgramId == null ? null : await db.RecognitionRecords.AsNoTracking().SingleAsync(p => p.Id == r.ProgramId, ct);
    private static async Task<RiskOutcome> Submit(RiskContext<RecognitionSubmitCommand> c, string kind)
    {
        var (r, failure) = await Tracked(c, kind, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (kind == Nomination && r!.CreatedBy != c.Actor.Id) return RiskOutcome.Fail(403, "permission_denied");
        var missing = Missing(r!, await Parent(c.Db, r!, c.Ct), Day(c.Now)); if (kind == Program) missing = await RewardEndpoints.ProgramMissing(c.Db, r!, missing, c.Ct);
        var step = RecognitionPolicy.Submit(r!.State, missing); if (step.ToState == null) return Failed(step);
        r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id); return await Save(c, r, step.ToState, "SUBMIT", null);
    }
    private static async Task<RiskOutcome> Decide(RiskContext<RecognitionDecisionCommand> c, string kind)
    {
        var cmd = c.Command; var (r, failure) = await Tracked(c, kind, cmd.ExpectedVersion); if (failure != null) return failure;
        var parent = await Parent(c.Db, r!, c.Ct); var criteria = parent == null ? 0 : Content<RecognitionProgramContent>(parent.ContentJson).Criteria.Length;
        // REWARD-INCENTIVE-20261207: a nomination of a POINTS or CONTROLLED_AWARD program is approved or rejected only through its rubric review.
        if (kind == Nomination && cmd.Decision != "RETURN" && await RewardEndpoints.RewardMode(c.Db, parent!.Id, c.Ct)) return RiskOutcome.Fail(422, "reward_review_required");
        if (kind == Program && cmd.Decision == "APPROVE" && await RewardEndpoints.ProgramMissing(c.Db, r!, [], c.Ct) is { Length: > 0 } open) return RiskOutcome.Fail(422, "recognition_incomplete", open);
        var step = RecognitionPolicy.Decide(kind, r!.State, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.NomineeId, criteria, cmd.Assessment, cmd.NoConflict); if (step.ToState == null) return Failed(step);
        return await Save(c, r, step.ToState, cmd.Decision, cmd.Reason, new() { TenantId = r.TenantId, RecordId = r.Id, Decision = cmd.Decision, Reason = cmd.Reason, AssessmentJson = Json(cmd.Assessment ?? []), AuthorsJson = r.AuthorsJson,
            NomineeId = r.NomineeId, ActorId = c.Actor.Id, DecidedAt = c.Now });
    }
    private static async Task<RiskOutcome> End(RiskContext<RecognitionReasonCommand> c, string kind)
    {
        var (r, failure) = await Tracked(c, kind, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (kind == Nomination && r!.CreatedBy != c.Actor.Id) return RiskOutcome.Fail(403, "permission_denied");
        var step = kind == Program ? RecognitionPolicy.Close(r!.State, c.Command.Reason) : RecognitionPolicy.Withdraw(r!.State, c.Command.Reason);
        return step.ToState == null ? Failed(step) : await Save(c, r, step.ToState, kind == Program ? "CLOSE" : "WITHDRAW", c.Command.Reason);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var programs = await Visible(db, a, Program).AsNoTracking().OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Max).ToArrayAsync(ct);
        // What still waits for a step comes first, so that a long history never hides it.
        var nominations = await Visible(db, a, Nomination).AsNoTracking().OrderBy(r => r.State == RecognitionPolicy.Approved || r.State == RecognitionPolicy.Rejected || r.State == RecognitionPolicy.Withdrawn)
            .ThenByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Max + 1).ToArrayAsync(ct);
        var companies = await Companies(db, a).OrderBy(c => c.Code).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).ToArrayAsync(ct);
        var shown = await Describe(h, db, a, [.. programs, .. nominations.Take(Max)], ct); var people = ManagementReviewEndpoints.People(h, a.TenantId); var nominate = Nominator(h, a);
        var named = shown.Nominations.SelectMany(n => n.History.Select(e => e.ActorId).Append(n.NomineeId).Append(n.NominatorId)).Concat(shown.Programs.SelectMany(p => p.History.Select(e => e.ActorId))).ToHashSet();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new RecognitionDto(Contract, Mode, shown.Programs, shown.Nominations, nominations.Length > Max, companies, nominate ? people : [.. people.Where(p => named.Contains(p.Id))],
            nominate, Reviewer(h, a), Manager(h, a), Publisher(h, a)), RiskCommands.Json);
    }
    private static async Task<object?> One(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var r = await Visible(db, a, Program).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? await Visible(db, a, Nomination).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (r == null) return null;
        var shown = await Describe(h, db, a, [r], ct); return r.Kind == Program ? shown.Programs[0] : shown.Nominations[0];
    }
    private static async Task<(RecognitionProgramDto[] Programs, RecognitionNominationDto[] Nominations)> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, RecognitionRecord[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var parents = rows.Select(r => r.ProgramId).OfType<Guid>().Distinct().ToArray(); var companyIds = rows.Select(r => r.CompanyId).Distinct().ToArray(); var today = Day(RiskCommands.Now(h));
        var events = (await db.RecognitionEvents.AsNoTracking().Where(e => ids.Contains(e.RecordId)).OrderByDescending(e => e.Revision).ToArrayAsync(ct)).ToLookup(e => e.RecordId, e => new RecognitionEventDto(e.Revision, e.State, e.ReasonCode, e.Reason, e.ActorId, e.SavedAt));
        var assessments = (await db.RecognitionDecisions.AsNoTracking().Where(d => ids.Contains(d.RecordId)).OrderByDescending(d => d.Revision).ToArrayAsync(ct)).ToLookup(d => d.RecordId, d => d.AssessmentJson);
        var programs = await db.RecognitionRecords.AsNoTracking().Where(p => parents.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var companies = await db.Companies.AsNoTracking().Where(c => companyIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => new ReviewCompanyDto(c.Id, c.Code, c.Name), ct);
        bool manage = Manager(h, a), publish = Publisher(h, a), nominate = Nominator(h, a), review = Reviewer(h, a); var why = new string('x', 10);
        var rewardMissing = new Dictionary<Guid, string[]>();
        foreach (var p in rows.Where(r => r.Kind == Program)) rewardMissing[p.Id] = await RewardEndpoints.ProgramMissing(db, p, Missing(p, null, today), ct);
        bool Decidable(RecognitionRecord r) => RecognitionPolicy.Decide(r.Kind, r.State, "RETURN", why, a.Id, RiskCommands.AuthorIds(r.AuthorsJson), r.NomineeId, 0, null, true).ToState != null;
        return ([.. rows.Where(r => r.Kind == Program).Select(r =>
        {
            var missing = rewardMissing.TryGetValue(r.Id, out var adjusted) ? adjusted : Missing(r, null, today);
            return new RecognitionProgramDto(r.Id, companies[r.CompanyId], r.Code!, Content<RecognitionProgramContent>(r.ContentJson), r.State, r.Revision, r.Version, missing, [.. events[r.Id].Take(50)],
                manage && RecognitionPolicy.Edit(r.State).ToState != null, manage && RecognitionPolicy.Submit(r.State, missing).ToState != null, publish && Decidable(r), manage && RecognitionPolicy.Close(r.State, why).ToState != null);
        })], [.. rows.Where(r => r.Kind == Nomination).Select(r =>
        {
            // The nominee learns the approval, not how the draft went back and forth.
            var parent = programs[r.ProgramId!.Value]; var own = nominate && r.CreatedBy == a.Id; var missing = RecognitionPolicy.Edit(r.State).ToState == null ? [] : Missing(r, parent, today);
            return new RecognitionNominationDto(r.Id, parent.Id, parent.Code!, Content<RecognitionProgramContent>(parent.ContentJson).Criteria, r.NomineeId!.Value, r.CreatedBy, Content<RecognitionNominationContent>(r.ContentJson), r.State, r.Revision, r.Version, missing,
                NotAvailable, NotAvailable, r.State is RecognitionPolicy.Approved or RecognitionPolicy.Rejected ? Content<string[]>(assessments[r.Id].First()) : [], [.. events[r.Id].Where(e => r.NomineeId != a.Id || e.ReasonCode == "APPROVE").Take(50)], own && RecognitionPolicy.Edit(r.State).ToState != null,
                own && RecognitionPolicy.Submit(r.State, missing).ToState != null, review && Decidable(r), own && RecognitionPolicy.Withdraw(r.State, why).ToState != null);
        })]);
    }
}
