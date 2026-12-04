using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ValueMeasurementCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid RuleId, [property: JsonRequired] string Measure, [property: JsonRequired] string Mode, [property: JsonRequired] string Phase,
    [property: JsonRequired] DateOnly PeriodStart, [property: JsonRequired] CustomerValuePolicy.Raw Raw, [property: JsonRequired] string Reference, string? Note,
    // Only to replace a confirmed value: that value and why it was wrong.
    Guid? Replaces = null, string? ReplaceReason = null)
{ public override string ToString() => nameof(ValueMeasurementCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ValueReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Result, [property: JsonRequired] string Reason);

public sealed record ValueMeasurementDto(Guid Id, uint Version, string Measure, string Mode, string Phase, DateOnly PeriodStart, DateOnly PeriodEnd, CustomerValuePolicy.Raw Raw, string Unit, decimal? Value, int Sample, string Reference, string? Note,
    long RuleRevision, bool CurrentRule, string State, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, Guid? ReviewedBy, DateTimeOffset? ReviewedAt, string? ReviewReason, bool CanReview, Guid? Replaces, string? ReplaceReason);
// The confirmed value that stood in this place before, and the reason of the person who replaced it.
public sealed record ValueReplacementDto(Guid Id, decimal? Value, int Sample, DateOnly PeriodStart, DateOnly PeriodEnd, string Reason, DateTimeOffset ReplacedAt);
// One line per measure and mode of the method. A side without a confirmed measurement is null; no difference is calculated then.
public sealed record ValueResultDto(string Measure, string Definition, string Mode, string Unit, Guid? BaselineId, decimal? Baseline, int? BaselineSample, Guid? CurrentId, decimal? Current, int? CurrentSample, string State, decimal? Delta,
    ValueReplacementDto? BaselineReplaced, ValueReplacementDto? CurrentReplaced);
public sealed record ValueMethodDto(CompanyRuleRefDto Rule, int MinimumSample, int PeriodMonths);
public sealed record CustomerValueDto(ValueMethodDto? Method, ValueResultDto[] Results, ValueMeasurementDto[] Measurements, bool Truncated, string[] Modes, bool CanMeasure, bool CanReview);

// 63.05. Measured values of the company against a starting value measured in the same way. No money, saving, cause or success is calculated.
public static class CustomerValueEndpoints
{
    private const string Read = "CustomerValueRead", Command = "CustomerValueCommand";
    private const int Limit = 200;
    private static bool CanMeasure(HttpContext h, TrustedActor a) => Can(h, a, CustomerValuePolicy.WritePermission);
    private static bool CanReview(HttpContext h, TrustedActor a) => Can(h, a, CustomerValuePolicy.VerifyPermission);
    private static bool Can(HttpContext h, TrustedActor a, string permission) => ParameterEndpoints.CanWrite(a, permission) && a.Permissions.Contains(CustomerValuePolicy.ReadPermission) && CertificateRenewalEndpoints.Human(h, a);

    public static void MapCustomerValue(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/customer-value").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => Get(h, db)).WithName("CustomerValue").Produces<CustomerValueDto>();
        g.MapPost("/measurements", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ValueMeasurementCommand>(h, db, "ValueMeasurementRecord", Command, false, null, null, (a, _) => CanMeasure(h, a), c => c.Id, Record, Fresh(h)))
            .WithName("ValueMeasurementRecord").Accepts<ValueMeasurementCommand>("application/json").Produces<ValueMeasurementDto>();
        g.MapPost("/measurements/{id:guid}/review", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<ValueReviewCommand>(h, db, "ValueMeasurementReview", Command, false, id, null, (a, _) => CanReview(h, a), _ => id, Review, Fresh(h)))
            .WithName("ValueMeasurementReview").Accepts<ValueReviewCommand>("application/json").Produces<ValueMeasurementDto>();
    }

    private static async Task<RiskOutcome> Record(RiskContext<ValueMeasurementCommand> c)
    {
        var x = c.Command;
        if (x.Id == Guid.Empty || !CustomerValuePolicy.Measures.Contains(x.Measure) || !CustomerValuePolicy.Modes.Contains(x.Mode) || !CustomerValuePolicy.Phases.Contains(x.Phase) || !CustomerValuePolicy.Valid(x.Measure, x.Raw) ||
            !RiskPolicy.TextShort(x.Reference) || x.Note != null && !RiskPolicy.TextLong(x.Note) || x.Replaces == Guid.Empty || (x.Replaces == null ? x.ReplaceReason != null : !RiskPolicy.Reason(x.ReplaceReason))) return RiskOutcome.Fail(400, "invalid_request");
        if (!Modes(c.Actor).Contains(x.Mode)) return RiskOutcome.Fail(403, "permission_denied");
        var rule = await CompanyRuleEndpoints.Current(c.Db, CompanyRulePolicy.Value, c.Ct); if (rule == null) return RiskOutcome.Fail(422, "rule_not_approved");
        if (rule.Id != x.RuleId) return RiskOutcome.Fail(409, "rule_changed");
        var method = CompanyRuleEndpoints.Content(rule); if (method.Items.All(i => i.Area != x.Measure)) return RiskOutcome.Fail(422, "measure_not_defined");
        var months = method.PeriodMonths!.Value; if (!CustomerValuePolicy.ValidPeriod(x.PeriodStart, months, Day(c.Now))) return RiskOutcome.Fail(422, "period_not_finished");
        if (await c.Db.ValueMeasurements.AnyAsync(m => m.Id == x.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        // A second value for the same place is recorded only as a replacement of the confirmed one.
        if ((await Standing(c.Db, x.Measure, x.Mode, x.Phase, x.PeriodStart, c.Ct))?.Id != x.Replaces) return RiskOutcome.Fail(409, "value_already_confirmed");
        var (value, sample) = CustomerValuePolicy.Compute(x.Measure, x.Raw);
        c.Db.ValueMeasurements.Add(new() { TenantId = c.Actor.TenantId, Id = x.Id, Measure = x.Measure, Mode = x.Mode, Phase = x.Phase, PeriodStart = x.PeriodStart, PeriodEnd = x.PeriodStart.AddMonths(months), RawJson = JsonSerializer.Serialize(x.Raw, RiskCommands.Json),
            Value = value, Sample = sample, Reference = x.Reference, Note = x.Note, RuleId = rule.Id, RuleRevision = rule.Revision, ActorId = c.Actor.Id, SavedAt = c.Now, Replaces = x.Replaces, ReplaceReason = x.ReplaceReason });
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(x.Id, 1);
    }
    private static Task<ValueMeasurement?> Standing(PoseidonDbContext db, string measure, string mode, string phase, DateOnly start, CancellationToken ct) =>
        db.ValueMeasurements.SingleOrDefaultAsync(m => m.Measure == measure && m.Mode == mode && m.Phase == phase && m.State == CustomerValuePolicy.Confirmed && (phase == CustomerValuePolicy.Baseline || m.PeriodStart == start), ct);

    private static async Task<RiskOutcome> Review(RiskContext<ValueReviewCommand> c)
    {
        var x = c.Command; if (x.Result is not (CustomerValuePolicy.Confirmed or CustomerValuePolicy.Rejected) || !RiskPolicy.Reason(x.Reason)) return RiskOutcome.Fail(400, "invalid_request");
        var row = await c.Db.ValueMeasurements.SingleOrDefaultAsync(m => m.Id == c.RouteId, c.Ct); if (row == null || !Modes(c.Actor).Contains(row.Mode)) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != x.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict"); if (row.State != CustomerValuePolicy.Recorded) return RiskOutcome.Fail(409, "invalid_state");
        if (row.ActorId == c.Actor.Id) return RiskOutcome.Fail(403, "separation_of_duties");
        // Nothing was observed, so there is no value that could be confirmed.
        if (x.Result == CustomerValuePolicy.Confirmed && row.Value == null) return RiskOutcome.Fail(422, "no_value_to_confirm");
        if (x.Result == CustomerValuePolicy.Confirmed)
        {
            var standing = await Standing(c.Db, row.Measure, row.Mode, row.Phase, row.PeriodStart, c.Ct); if (standing?.Id != row.Replaces) return RiskOutcome.Fail(409, "value_already_confirmed");
            // First the old value, then the new one: the database allows one confirmed value in this place at any moment.
            if (standing != null) { standing.State = CustomerValuePolicy.Replaced; await c.Db.SaveChangesAsync(c.Ct); }
        }
        (row.State, row.ReviewedBy, row.ReviewedAt, row.ReviewReason) = (x.Result, c.Actor.Id, c.Now, x.Reason);
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, 2);
    }
    // Ship and tug work stay apart here as well; a mode the account may not see does not exist for it.
    private static string[] Modes(TrustedActor a) => [.. (a.CanSeeShip ? ["SHIP"] : Array.Empty<string>()), .. (a.CanSeeTug ? ["TUG"] : Array.Empty<string>())];
    private static DateOnly Day(DateTimeOffset at) => DateOnly.FromDateTime(at.UtcDateTime);

    private static ValueMeasurementDto Dto(HttpContext h, TrustedActor a, ValueMeasurement m, Guid? rule) => new(m.Id, m.Version, m.Measure, m.Mode, m.Phase, m.PeriodStart, m.PeriodEnd, JsonSerializer.Deserialize<CustomerValuePolicy.Raw>(m.RawJson, RiskCommands.Json)!,
        CustomerValuePolicy.Unit(m.Measure), m.Value, m.Sample, m.Reference, m.Note, m.RuleRevision, m.RuleId == rule, m.State, m.ActorId, m.ActorId == a.Id, m.SavedAt, m.ReviewedBy, m.ReviewedAt, m.ReviewReason,
        m.State == CustomerValuePolicy.Recorded && m.ActorId != a.Id && CanReview(h, a), m.Replaces, m.ReplaceReason);
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, _, id, ct) =>
        await db.ValueMeasurements.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, ct) is { } row && Modes(a).Contains(row.Mode) ? Dto(h, a, row, (await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Value, ct))?.Id) : null;

    private static async Task<ValueReplacementDto?> Replaced(PoseidonDbContext db, ValueMeasurement? now, CancellationToken ct) => now?.Replaces is not { } id ? null :
        await db.ValueMeasurements.AsNoTracking().SingleAsync(m => m.Id == id, ct) is var old ? new(old.Id, old.Value, old.Sample, old.PeriodStart, old.PeriodEnd, now.ReplaceReason!, now.ReviewedAt!.Value) : null;

    private static async Task<IResult> Get(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!ParameterEndpoints.Can(a, CustomerValuePolicy.ReadPermission) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Value, ct); var method = rule == null ? null : CompanyRuleEndpoints.Content(rule);
        var modes = Modes(a);
        var rows = await db.ValueMeasurements.AsNoTracking().Where(m => modes.Contains(m.Mode)).OrderByDescending(m => m.SavedAt).ThenBy(m => m.Id).Take(Limit + 1).ToArrayAsync(ct); var results = new List<ValueResultDto>();
        if (method != null) foreach (var item in method.Items) foreach (var mode in modes)
        {
            // The newest confirmed measurement of each side, whatever method it used; another method makes the two sides not comparable.
            Task<ValueMeasurement?> Newest(string phase) => db.ValueMeasurements.AsNoTracking().Where(m => m.Measure == item.Area && m.Mode == mode && m.Phase == phase && m.State == CustomerValuePolicy.Confirmed)
                .OrderByDescending(m => m.PeriodStart).ThenByDescending(m => m.ReviewedAt).FirstOrDefaultAsync(ct);
            var before = await Newest(CustomerValuePolicy.Baseline); var after = await Newest(CustomerValuePolicy.Current); if (before == null && after == null) { results.Add(new(item.Area!, item.Text!, mode, CustomerValuePolicy.Unit(item.Area!), null, null, null, null, null, null, CustomerValuePolicy.NotMeasured, null, null, null)); continue; }
            static CustomerValuePolicy.Measurement? Of(ValueMeasurement? m) => m == null ? null : new(m.Id, m.RuleId, m.Value, m.Sample);
            var (state, delta) = CustomerValuePolicy.Compare(item.Area!, Of(before), Of(after), rule!.Id, method.MinimumPresent!.Value);
            // A current value from before the starting value shows nothing about a change.
            if (state == CustomerValuePolicy.Comparable && after!.PeriodStart < before!.PeriodEnd) (state, delta) = (CustomerValuePolicy.NotComparable, null);
            results.Add(new(item.Area!, item.Text!, mode, CustomerValuePolicy.Unit(item.Area!), before?.Id, before?.Value, before?.Sample, after?.Id, after?.Value, after?.Sample, state, delta, await Replaced(db, before, ct), await Replaced(db, after, ct)));
        }
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new CustomerValueDto(CompanyRuleEndpoints.Ref(rule) is { } shown ? new(shown, method!.MinimumPresent!.Value, method.PeriodMonths!.Value) : null, [.. results], [.. rows.Take(Limit).Select(m => Dto(h, a, m, rule?.Id))],
            rows.Length > Limit, modes, rule != null && CanMeasure(h, a), CanReview(h, a)), RiskCommands.Json);
    }
}
