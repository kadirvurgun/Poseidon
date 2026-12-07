using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// ExpectedVersion 0 creates the idea; CompanyId and VesselId never change afterwards.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid CompanyId, Guid? VesselId, [property: JsonRequired] IdeaContent Content, IdeaBenefit? Benefit)
{ public override string ToString() => nameof(IdeaSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaSubmitCommand([property: JsonRequired] uint ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaEvaluateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason, [property: JsonRequired] IdeaScore[] Scores)
{ public override string ToString() => nameof(IdeaEvaluateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaBenefitCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] IdeaBenefit Benefit)
{ public override string ToString() => nameof(IdeaBenefitCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaReasonCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(IdeaReasonCommand); }

// ActorId is null where it would name the submitter of an anonymous idea to somebody else.
public sealed record IdeaEventDto(long Revision, string State, string ReasonCode, string? Reason, Guid? ActorId, DateTimeOffset SavedAt);
public sealed record IdeaEvaluationDto(long Revision, string Decision, string Reason, IdeaScore[] Scores, long RuleRevision, Guid ActorId, DateTimeOffset DecidedAt);
public sealed record IdeaVesselDto(Guid Id, Guid CompanyId, string Code, string Name);
public sealed record IdeaDto(Guid Id, ReviewCompanyDto Company, Guid? VesselId, string Code, IdeaContent Content, IdeaBenefit Benefit, string State, long Revision, uint Version,
    Guid? SubmitterId, bool Mine, string[] Missing, string[] BenefitMissing, IdeaEventDto[] History, IdeaEvaluationDto[] Evaluations,
    bool CanEdit, bool CanSubmit, bool CanEvaluate, bool CanRecordBenefit, bool CanImplement, bool CanWithdraw, bool Recognisable);
public sealed record IdeasDto(string SchemaVersion, IdeaDto[] Items, bool More, ReviewCompanyDto[] Companies, IdeaVesselDto[] Vessels, CompanyRuleRefDto? Method, bool AnonymityAllowed,
    string[] Areas, string[] Units, string[] States, ReviewPersonDto[] People, bool CanSubmit, bool CanEvaluate, bool CanRecordBenefit, string SourceVersion);

// idea-inbox, idea-new, idea-evaluation, idea-benefit and idea-history (v6 IDEA-01..07). A person sends an idea; a person who neither wrote
// nor sent it scores it against the approved company criteria and accepts, rejects or defers it; a person with the benefit right records
// what was measured. An accepted idea may then be proposed for recognition (57.01 IMPROVEMENT) on the recognition screen.
public static class IdeaEndpoints
{
    private const string Read = "IdeaRead", Command = "IdeaCommand", Contract = "ideas.v1";
    private const int Max = 200;
    private static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    private static bool Wide(TrustedActor a) => a.TenantWideRead || a.TenantWideManage;
    internal static bool CanRead(TrustedActor? a) => Has(a, IdeaPolicy.SubmitPermission) || Has(a, IdeaPolicy.DecidePermission) || Has(a, IdeaPolicy.BenefitPermission);
    private static bool Human(HttpContext h, TrustedActor a) => a.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a);
    private static bool Submitter(HttpContext h, TrustedActor a) => Has(a, IdeaPolicy.SubmitPermission) && Human(h, a);
    private static bool Evaluator(HttpContext h, TrustedActor a) => Has(a, IdeaPolicy.DecidePermission) && Human(h, a);
    private static bool Measurer(HttpContext h, TrustedActor a) => Has(a, IdeaPolicy.BenefitPermission) && Human(h, a);
    private static bool Anyone(HttpContext h, TrustedActor a) => Submitter(h, a) || Evaluator(h, a) || Measurer(h, a);

    public static void MapIdeas(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/ideas").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("IdeaRead").Produces<IdeasDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, bool> allowed, Func<RiskContext<T>, HttpContext, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Command, false, id, null, (a, _) => allowed(h, a), _ => id, c => apply(c, h),
                    async (d, a, _, key, ct) => await One(h, d, a, key, ct)))
                .WithName(name).Accepts<T>("application/json").Produces<IdeaDto>().Produces<RiskFailure>(422);
        Map<IdeaSaveCommand>("PUT", "/{id:guid}", "IdeaSave", Submitter, Save);
        Map<IdeaSubmitCommand>("POST", "/{id:guid}/submit", "IdeaSubmit", Submitter, (c, _) => Submit(c));
        Map<IdeaEvaluateCommand>("POST", "/{id:guid}/evaluate", "IdeaEvaluate", Evaluator, (c, _) => Evaluate(c));
        Map<IdeaBenefitCommand>("POST", "/{id:guid}/benefit", "IdeaBenefitRecord", Anyone, Benefit);
        Map<IdeaReasonCommand>("POST", "/{id:guid}/implement", "IdeaImplement", Evaluator, (c, _) => Implement(c));
        Map<IdeaReasonCommand>("POST", "/{id:guid}/withdraw", "IdeaWithdraw", Submitter, (c, _) => Withdraw(c));
    }

    private static T Of<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("idea_content_unavailable");
    private static IdeaBenefit BenefitOf(string json) => json == "{}" ? IdeaBenefit.Empty : Of<IdeaBenefit>(json);
    private static string Json<T>(T value) => JsonSerializer.Serialize(value, RiskCommands.Json);
    private static IQueryable<Company> Companies(PoseidonDbContext db, TrustedActor a)
    {
        IQueryable<Company> rows = db.Companies; if (a.ActiveCompanyId is { } active) return rows.Where(c => c.Id == active);
        if (Wide(a)) return rows;
        var owned = a.Scope(db.Vessels).Select(v => v.CompanyId); return rows.Where(c => owned.Contains(c.Id));
    }
    // A submitter sees the ideas they sent; an evaluator or a measurer sees every sent idea of their companies. Nobody sees another person's draft.
    // Never AsNoTracking here: inside Visible it would apply to the whole query and a change would be lost.
    internal static IQueryable<IdeaRecord> Visible(PoseidonDbContext db, TrustedActor a)
    {
        var companies = Companies(db, a).Select(c => c.Id); var id = a.Id; var wide = Has(a, IdeaPolicy.DecidePermission) || Has(a, IdeaPolicy.BenefitPermission);
        return db.Ideas.Where(r => companies.Contains(r.CompanyId) && (r.CreatedBy == id || wide && r.SubmittedAt != null));
    }
    private static async Task<(bool Allowed, string[] Criteria, CompanyRule? Rule)> Method(PoseidonDbContext db, CancellationToken ct)
    {
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.IdeaMethod, ct); if (rule == null) return (false, [], null);
        var c = CompanyRuleEndpoints.Content(rule); return (c.AcceptableAreas.Contains(IdeaPolicy.Anonymous), [.. c.Items.Select(i => i.Key)], rule);
    }

    // ---- Commands ----------------------------------------------------------------------
    private static RiskOutcome Failed(IdeaStep s) => RiskOutcome.Fail(s.Failure switch { "invalid_request" => 400, "idea_incomplete" or "idea_method_unconfigured" or "idea_unit_changed" => 422, "separation_of_duties" or "permission_denied" => 403, _ => 409 },
        s.Failure!, s.Missing.Length == 0 ? null : s.Missing);
    private static async Task<(IdeaRecord? Row, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, uint version)
    {
        var id = c.RouteId!.Value; var r = await Visible(c.Db, c.Actor).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (r != null && c.Db.Entry(r).State == EntityState.Detached) throw new InvalidOperationException("An idea must be read tracked before a change.");
        return r == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : r.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (r, null);
    }
    private static IdeaEvent Entry(IdeaRecord r, string code, string? reason) => new() { TenantId = r.TenantId, IdeaId = r.Id, Revision = r.Revision, State = r.State, ReasonCode = code, Reason = reason,
        ContentJson = r.ContentJson, BenefitJson = r.BenefitJson, ActorId = r.ActorId, SavedAt = r.SavedAt };
    // The head moves first, so a concurrent command on the same idea loses.
    private static async Task<RiskOutcome> Step<T>(RiskContext<T> c, IdeaRecord r, string state, string code, string? reason, IdeaEvaluation? evaluation = null)
    {
        r.Revision++; r.State = state; r.ActorId = c.Actor.Id; r.SavedAt = c.Now; await c.Db.SaveChangesAsync(c.Ct);
        c.Db.IdeaEvents.Add(Entry(r, code, reason)); if (evaluation != null) { evaluation.Revision = r.Revision; c.Db.IdeaEvaluations.Add(evaluation); }
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static async Task<RiskOutcome> Save(RiskContext<IdeaSaveCommand> c, HttpContext h)
    {
        var cmd = c.Command; var benefit = cmd.Benefit ?? IdeaBenefit.Empty;
        if (!IdeaPolicy.Valid(cmd.Content) || !IdeaPolicy.Valid(benefit) || benefit.Realised != null) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.ExpectedVersion != 0)
        {
            var (r, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
            if (r!.CreatedBy != c.Actor.Id) return RiskOutcome.Fail(403, "permission_denied");
            if (r.CompanyId != cmd.CompanyId || r.VesselId != cmd.VesselId) return RiskOutcome.Fail(400, "invalid_request");
            var step = IdeaPolicy.Edit(r.State); if (step.ToState == null) return Failed(step);
            r.ContentJson = Json(cmd.Content); r.BenefitJson = Json(benefit); r.Anonymous = cmd.Content.Anonymous; r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id);
            return await Step(c, r, step.ToState, "EDIT", null);
        }
        if (!await Companies(c.Db, c.Actor).AnyAsync(x => x.Id == cmd.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "company_unavailable");
        if (cmd.VesselId is { } vessel && !await c.Actor.Scope(c.Db.Vessels).AnyAsync(v => v.Id == vessel && v.CompanyId == cmd.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        if (await c.Db.Ideas.AnyAsync(r => r.Id == c.RouteId, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var row = new IdeaRecord { TenantId = c.Actor.TenantId, CompanyId = cmd.CompanyId, VesselId = cmd.VesselId, Id = c.RouteId!.Value, Code = "IDEA-" + c.RouteId.Value.ToString("N")[..8].ToUpperInvariant(),
            ContentJson = Json(cmd.Content), BenefitJson = Json(benefit), Anonymous = cmd.Content.Anonymous, AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), CreatedBy = c.Actor.Id, ActorId = c.Actor.Id, SavedAt = c.Now };
        c.Db.Ideas.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        c.Db.IdeaEvents.Add(Entry(row, "CREATE", null)); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, 1);
    }
    private static async Task<RiskOutcome> Submit(RiskContext<IdeaSubmitCommand> c)
    {
        var (r, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (r!.CreatedBy != c.Actor.Id) return RiskOutcome.Fail(403, "permission_denied");
        var (allowed, _, _) = await Method(c.Db, c.Ct);
        var step = IdeaPolicy.Submit(r.State, IdeaPolicy.Missing(Of<IdeaContent>(r.ContentJson), allowed)); if (step.ToState == null) return Failed(step);
        r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id); r.SubmittedAt = c.Now; return await Step(c, r, step.ToState, "SUBMIT", null);
    }
    private static async Task<RiskOutcome> Evaluate(RiskContext<IdeaEvaluateCommand> c)
    {
        var cmd = c.Command; var (r, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var (_, criteria, rule) = await Method(c.Db, c.Ct);
        var step = IdeaPolicy.Evaluate(r!.State, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson), rule == null ? null : criteria, cmd.Scores); if (step.ToState == null) return Failed(step);
        // Scores are stored in the order of the criteria of the rule revision used.
        var scores = criteria.Select(k => cmd.Scores.Single(s => s.Key == k)).ToArray();
        return await Step(c, r, step.ToState, cmd.Decision, cmd.Reason, new() { TenantId = r.TenantId, IdeaId = r.Id, Decision = cmd.Decision, Reason = cmd.Reason, ScoresJson = Json(scores),
            RuleId = rule!.Id, RuleRevision = rule.Revision, AuthorsJson = r.AuthorsJson, ActorId = c.Actor.Id, DecidedAt = c.Now });
    }
    private static async Task<RiskOutcome> Benefit(RiskContext<IdeaBenefitCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (!IdeaPolicy.Valid(cmd.Benefit) || cmd.Benefit.MeasuredOn > DateOnly.FromDateTime(c.Now.UtcDateTime)) return RiskOutcome.Fail(400, "invalid_request");
        var (r, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var step = IdeaPolicy.Benefit(r!.State, r.CreatedBy == c.Actor.Id && Submitter(h, c.Actor), Measurer(h, c.Actor), BenefitOf(r.BenefitJson), cmd.Benefit); if (step.ToState == null) return Failed(step);
        r.BenefitJson = Json(cmd.Benefit); return await Step(c, r, step.ToState, "BENEFIT", null);
    }
    private static async Task<RiskOutcome> Implement(RiskContext<IdeaReasonCommand> c)
    {
        var (r, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var step = IdeaPolicy.Implement(r!.State, c.Command.Reason, c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson)); return step.ToState == null ? Failed(step) : await Step(c, r, step.ToState, "IMPLEMENT", c.Command.Reason);
    }
    private static async Task<RiskOutcome> Withdraw(RiskContext<IdeaReasonCommand> c)
    {
        var (r, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        if (r!.CreatedBy != c.Actor.Id) return RiskOutcome.Fail(403, "permission_denied");
        var step = IdeaPolicy.Withdraw(r.State, c.Command.Reason); return step.ToState == null ? Failed(step) : await Step(c, r, step.ToState, "WITHDRAW", c.Command.Reason);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        // What still waits for a person comes first.
        var rows = await Visible(db, a).AsNoTracking().OrderBy(r => r.State == IdeaPolicy.Rejected || r.State == IdeaPolicy.Implemented || r.State == IdeaPolicy.Withdrawn)
            .ThenByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(Max + 1).ToArrayAsync(ct);
        var companies = await Companies(db, a).AsNoTracking().OrderBy(c => c.Code).Select(c => new ReviewCompanyDto(c.Id, c.Code, c.Name)).ToArrayAsync(ct);
        var companyIds = companies.Select(c => c.Id).ToArray();
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).Where(v => companyIds.Contains(v.CompanyId)).OrderBy(v => v.Code).Select(v => new IdeaVesselDto(v.Id, v.CompanyId, v.Code, v.Name)).ToArrayAsync(ct);
        var (allowed, _, rule) = await Method(db, ct);
        var items = await Describe(h, db, a, [.. rows.Take(Max)], ct);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new IdeasDto(Contract, items, rows.Length > Max, companies, vessels, CompanyRuleEndpoints.Ref(rule), allowed, IdeaPolicy.Areas, IdeaPolicy.Units, IdeaPolicy.States,
            ManagementReviewEndpoints.People(h, a.TenantId), Submitter(h, a), Evaluator(h, a), Measurer(h, a), IdeaPolicy.SourceVersion), RiskCommands.Json);
    }
    private static async Task<object?> One(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var r = await Visible(db, a).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); return r == null ? null : (await Describe(h, db, a, [r], ct))[0];
    }
    private static async Task<IdeaDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, IdeaRecord[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var companyIds = rows.Select(r => r.CompanyId).Distinct().ToArray();
        var events = (await db.IdeaEvents.AsNoTracking().Where(e => ids.Contains(e.IdeaId)).OrderByDescending(e => e.Revision).ToArrayAsync(ct)).ToLookup(e => e.IdeaId);
        var evaluations = (await db.IdeaEvaluations.AsNoTracking().Where(e => ids.Contains(e.IdeaId)).OrderByDescending(e => e.Revision).ToArrayAsync(ct)).ToLookup(e => e.IdeaId);
        var companies = await db.Companies.AsNoTracking().Where(c => companyIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => new ReviewCompanyDto(c.Id, c.Code, c.Name), ct);
        var (allowed, criteria, rule) = await Method(db, ct); bool submit = Submitter(h, a), evaluate = Evaluator(h, a), measure = Measurer(h, a); var why = new string('x', 10);
        return [.. rows.Select(r =>
        {
            var content = Of<IdeaContent>(r.ContentJson); var benefit = BenefitOf(r.BenefitJson); var own = r.CreatedBy == a.Id; var authors = RiskCommands.AuthorIds(r.AuthorsJson);
            var named = IdeaPolicy.NameVisible(r.Anonymous, a.Id, r.CreatedBy);
            var missing = r.State == IdeaPolicy.Draft ? IdeaPolicy.Missing(content, allowed) : [];
            var scores = criteria.Select(k => new IdeaScore(k, IdeaPolicy.MinScore)).ToArray();
            return new IdeaDto(r.Id, companies[r.CompanyId], r.VesselId, r.Code, content, benefit, r.State, r.Revision, r.Version, named ? r.CreatedBy : null, own, missing, IdeaPolicy.BenefitMissing(benefit),
                [.. events[r.Id].Take(50).Select(e => new IdeaEventDto(e.Revision, e.State, e.ReasonCode, e.Reason, named || e.ActorId != r.CreatedBy ? e.ActorId : null, e.SavedAt))],
                [.. evaluations[r.Id].Select(e => new IdeaEvaluationDto(e.Revision, e.Decision, e.Reason, Of<IdeaScore[]>(e.ScoresJson), e.RuleRevision, e.ActorId, e.DecidedAt))],
                own && submit && IdeaPolicy.Edit(r.State).ToState != null, own && submit && IdeaPolicy.Submit(r.State, missing).ToState != null,
                evaluate && rule != null && IdeaPolicy.Evaluate(r.State, IdeaPolicy.Defer, why, a.Id, authors, criteria, scores).ToState != null,
                own && submit && r.State == IdeaPolicy.Draft || measure && r.State is IdeaPolicy.Accepted or IdeaPolicy.Implemented,
                evaluate && IdeaPolicy.Implement(r.State, why, a.Id, authors).ToState != null, own && submit && IdeaPolicy.Withdraw(r.State, why).ToState != null, IdeaPolicy.Recognisable(r.State));
        })];
    }
}
