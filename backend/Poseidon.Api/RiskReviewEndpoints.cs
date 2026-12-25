using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// ExpectedLastReviewId names the newest review of the approved revision the person looked at (null: none), so two people never confirm on top of each other.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskReviewDecisionCommand([property: JsonRequired] long Revision, Guid? ExpectedLastReviewId, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(RiskReviewDecisionCommand); }

public sealed record RiskPeriodicReviewDto(Guid Id, long AssessmentRevision, string Decision, string Reason, int? IntervalDays, long? RuleRevision, DateOnly? NextDueOn, Guid ActorId, DateTimeOffset DecidedAt);
public sealed record RiskReviewRowDto(Guid AssessmentId, Guid VesselId, string VesselCode, string VesselName, string AssessmentNo, string? Title, string? WorkType, string State, long Revision,
    long? ApprovedRevision, int HazardCount, int ControlCount, RiskResult HighestResidual, string ReviewState, DateOnly? Basis, DateOnly? DueOn, int? IntervalDays,
    RiskPeriodicReviewDto[] Reviews, bool CanReview);
public sealed record RiskReviewListDto(string SchemaVersion, DateOnly AsOf, Guid? VesselId, RiskReviewRowDto[] Items, bool More, CompanyRuleRefDto? Rule, int DueSoonDays, string[] ReviewStates, string SourceVersion);

// risk-register and risk-periodic-review (v6 RISK-01..07, PO UAT 05.12.2026 U-01; 50.01 Rev3 §5-6). The register lists every assessment of
// the vessels a person may read with its highest residual result from the published method only (no method or no rating stays unknown);
// the periodic review lists approved assessments by the due date of the company interval and records a person's CONFIRM or REVISE.
public static class RiskReviewEndpoints
{
    private const string Read = "RiskReviewRead", Command = "RiskReviewCommand", Contract = "risk-reviews.v1";
    private const int Max = 500;

    public static void MapRiskReviews(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse/risk-reviews").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("RiskReviewList").Produces<RiskReviewListDto>();
        g.MapPost("/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskReviewDecisionCommand>(h, db, "RiskReviewDecide", Command, true, id, null,
                (a, v) => RiskAssessmentEndpoints.CanApproveOn(h, a, v!.Value), _ => id, Decide, async (d, a, vessel, key, ct) => (await Rows(h, d, a, vessel, key, ct)).Items.SingleOrDefault()))
            .WithName("RiskReviewDecide").Accepts<RiskReviewDecisionCommand>("application/json").Produces<RiskReviewRowDto>().Produces<RiskFailure>(422);
    }

    private static int? Interval(CompanyRuleContent? rule, string? workType) => rule?.Items.FirstOrDefault(i => i.Area != null && i.Area == workType)?.IntervalDays;

    private static async Task<RiskOutcome> Decide(RiskContext<RiskReviewDecisionCommand> c)
    {
        var cmd = c.Command; var id = c.RouteId!.Value;
        var r = await c.Db.RiskAssessments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.VesselId == c.Vessel, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        var last = await c.Db.RiskPeriodicReviews.AsNoTracking().Where(x => x.AssessmentId == id && x.AssessmentRevision == cmd.Revision).OrderByDescending(x => x.DecidedAt).ThenByDescending(x => x.Id)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(c.Ct);
        if (last != cmd.ExpectedLastReviewId) return RiskOutcome.Fail(409, "version_conflict");
        var rule = await CompanyRuleEndpoints.Current(c.Db, CompanyRulePolicy.RiskReview, c.Ct);
        var content = JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json);
        var interval = Interval(rule == null ? null : CompanyRuleEndpoints.Content(rule), content?.WorkType);
        var failure = RiskReviewPolicy.Decide(r.State, r.ApprovedRevision, cmd.Revision, cmd.Decision, cmd.Reason, c.Actor.Id, RiskCommands.AuthorIds(r.AuthorsJson), interval);
        if (failure != null) return RiskOutcome.Fail(failure switch { "invalid_request" => 400, "separation_of_duties" => 403, "review_interval_unset" => 422, _ => 409 }, failure);
        var confirm = cmd.Decision == RiskReviewPolicy.Confirm; var today = DateOnly.FromDateTime(c.Now.UtcDateTime);
        c.Db.RiskPeriodicReviews.Add(new() { TenantId = r.TenantId, VesselId = r.VesselId, Id = Guid.NewGuid(), AssessmentId = r.Id, AssessmentRevision = cmd.Revision, Decision = cmd.Decision, Reason = cmd.Reason,
            IntervalDays = confirm ? interval : null, RuleId = confirm ? rule!.Id : null, RuleRevision = confirm ? rule!.Revision : null, NextDueOn = confirm ? today.AddDays(interval!.Value) : null,
            AuthorsJson = r.AuthorsJson, ActorId = c.Actor.Id, DecidedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        // Fleet view without a vessel; one vessel with ?vesselId=.
        Guid? vessel = null;
        if (h.Request.Query.ContainsKey("vesselId")) { if (!RiskCommands.Query(h, true, out var one)) return await RiskCommands.Fail(h, Read, 400, "invalid_query"); vessel = one; }
        else if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!RiskAssessmentEndpoints.CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        if (vessel != null && !await RiskCommands.Vessels(db, a, vessel.Value).AnyAsync(ct)) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        var page = await Rows(h, db, a, vessel, null, ct);
        await RiskCommands.Audit(h, Read, "Success", vessel);
        return Results.Json(page, RiskCommands.Json);
    }

    private static async Task<RiskReviewListDto> Rows(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid? vessel, Guid? id, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(RiskCommands.Now(h).UtcDateTime);
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).Where(v => vessel == null || v.Id == vessel).Select(v => new { v.Id, v.Code, v.Name }).ToDictionaryAsync(v => v.Id, ct);
        var vesselIds = vessels.Keys.ToArray();
        var rows = await db.RiskAssessments.AsNoTracking().Where(r => vesselIds.Contains(r.VesselId) && (id == null || r.Id == id)).OrderBy(r => r.VesselId).ThenBy(r => r.AssessmentNo).Take(Max + 1).ToArrayAsync(ct);
        var ids = rows.Select(r => r.Id).ToArray();
        var approvals = await db.RiskAssessmentDecisions.AsNoTracking().Where(d => ids.Contains(d.AssessmentId) && d.Decision == "APPROVE").Select(d => new { d.AssessmentId, d.ResultRevision, d.DecidedAt }).ToArrayAsync(ct);
        var reviews = (await db.RiskPeriodicReviews.AsNoTracking().Where(x => ids.Contains(x.AssessmentId)).OrderByDescending(x => x.DecidedAt).ThenByDescending(x => x.Id).ToArrayAsync(ct)).ToLookup(x => x.AssessmentId);
        var methodIds = rows.Select(r => r.MethodId).OfType<Guid>().Distinct().ToArray();
        var methods = (await db.RiskMethods.AsNoTracking().Where(m => methodIds.Contains(m.Id) && m.Status == RiskPolicy.Published).Select(m => new { m.Id, m.ContentJson }).ToArrayAsync(ct))
            .ToDictionary(m => m.Id, m => JsonSerializer.Deserialize<RiskMethodContent>(m.ContentJson, RiskCommands.Json));
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.RiskReview, ct); var ruleContent = rule == null ? null : CompanyRuleEndpoints.Content(rule);
        var approver = RiskAssessmentEndpoints.CanApprove(h, a);
        var items = rows.Take(Max).Select(r =>
        {
            var content = JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json)!;
            var method = r.MethodId is { } m && methods.TryGetValue(m, out var found) ? found : null;
            var results = content.Hazards.Select(x => RiskPolicy.Rate(method, x.Residual)).ToArray();
            // The highest residual exists only when every hazard has a result from the published method; otherwise the gap is shown.
            var highest = results.Length == 0 ? new RiskResult("NOT_ASSESSED", null, null) : results.FirstOrDefault(x => x.State != "ASSESSED") ?? results.OrderByDescending(x => x.Rank).First();
            var approved = r.State == RiskPolicy.Approved && r.ApprovedRevision != null;
            var approvedOn = approvals.Where(d => d.AssessmentId == r.Id && d.ResultRevision == r.ApprovedRevision).Select(d => (DateTimeOffset?)d.DecidedAt).Max();
            var own = reviews[r.Id].Where(x => x.AssessmentRevision == r.ApprovedRevision).ToArray();
            var lastConfirm = own.FirstOrDefault(x => x.Decision == RiskReviewPolicy.Confirm);
            var revise = own.FirstOrDefault()?.Decision == RiskReviewPolicy.Revise;
            var interval = lastConfirm?.IntervalDays ?? Interval(ruleContent, content.WorkType);
            var status = RiskReviewPolicy.Status(approved, approvedOn is { } on ? DateOnly.FromDateTime(on.UtcDateTime) : null, lastConfirm is { } lc ? DateOnly.FromDateTime(lc.DecidedAt.UtcDateTime) : null, revise, interval, today);
            var v = vessels[r.VesselId];
            return new RiskReviewRowDto(r.Id, r.VesselId, v.Code, v.Name, r.AssessmentNo, content.Title, content.WorkType, r.State, r.Revision, r.ApprovedRevision, content.Hazards.Length, content.Hazards.Sum(x => x.Controls.Length),
                highest, status.State, status.Basis, status.DueOn, status.IntervalDays,
                [.. reviews[r.Id].Take(20).Select(x => new RiskPeriodicReviewDto(x.Id, x.AssessmentRevision, x.Decision, x.Reason, x.IntervalDays, x.RuleRevision, x.NextDueOn, x.ActorId, x.DecidedAt))],
                approver && a.CanEditVessel(r.VesselId) && approved && !RiskCommands.AuthorIds(r.AuthorsJson).Contains(a.Id));
        }).ToArray();
        return new(Contract, today, vessel, items, rows.Length > Max, CompanyRuleEndpoints.Ref(rule), RiskReviewPolicy.DueSoonDays, RiskReviewPolicy.States, RiskReviewPolicy.SourceVersion);
    }
}
