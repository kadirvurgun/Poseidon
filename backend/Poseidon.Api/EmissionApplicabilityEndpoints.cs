using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// RAD-012 emission regulation applicability (docs/analysis/rad-012-emission-applicability-20261214.md). Read-only: no row is written,
// no evaluation is persisted and no control is created. The regimes are the candidate rules of Poseidon.Domain.EmissionApplicability,
// evaluated by the shared ApplicabilityEngine on the shared applicability context (ApplicabilityContextResolver). A regime reads
// IN_FORCE only when the tenant's own rule with the same ruleId holds a current RAD-015 IN_FORCE qualification
// (CurrentRegulatoryContext.Qualification); otherwise it is a candidate ("aday/bilgi") and never yields a mandatory control.
public sealed record EmissionRegimeDto(string Code, string RuleId, int RuleVersion, string TitleTr, string TitleEn, string Status, string Lifecycle,
    string SourceId, string SourceLocator, string SourceVerificationStatus, bool ExampleOnly, EmissionCriterion[] Criteria, string[] Blockers);
public sealed record EmissionVesselDto(Guid Id, string Code, string Name, string Kind, string Status);
public sealed record EmissionRowDto(Guid VesselId, string VesselCode, string VesselName, string Kind, string VesselStatus, string Regime, string Outcome,
    string Status, bool ReviewRequired, bool MandatoryControl, string[] UnknownInputs, string[] UnverifiedInputs, string[] Blockers);
public sealed record EmissionFleetDto(DateTimeOffset AsOf, EmissionRegimeDto[] Regimes, EmissionVesselDto[] Vessels, EmissionRowDto[] Items,
    int Offset, int Limit, bool HasMore, bool Computed = false);
public sealed record EmissionInputDto(string Field, string Knowledge, JsonElement Value, string Provenance);
public sealed record EmissionVesselDetailDto(DateTimeOffset AsOf, EmissionVesselDto Vessel, long? ProfileRevision, EmissionInputDto[] Inputs,
    EmissionRegimeDto[] Regimes, EmissionRegimeResult[] Results, bool Computed = false);

public static class EmissionApplicabilityEndpoints
{
    internal const string ReadAction = "EmissionApplicabilityRead";
    internal const int VesselPage = 25;
    internal static readonly string[] FleetQueryKeys = ["regime", "outcome", "kind", "offset"];
    // The same predicate as the generic applicability reads (rules, evaluations): tenant regulatory reader with applicability.read.
    internal static bool CanRead(TrustedActor actor) => LifecycleApplicabilityEndpoints.Read(actor);
    private static TrustedActor Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User)!;

    public static void MapEmissionApplicability(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/emission-applicability").RequireAuthorization("DirectoryRead");
        group.MapGet("", Fleet).WithName("ListEmissionApplicability")
            .WithDescription("Fleet emission applicability (RAD-012): vessel x regime outcome APPLIES|DOES_NOT_APPLY|UNKNOWN for the vessels in the reader's scope, " +
                "25 vessels per page in code order. Filters: regime (FUELEU_MARITIME|EU_ETS|EU_MRV|IMO_DCS|IMO_CII), outcome, kind (SHIP|TUG), offset. " +
                "Any other or repeated key => 400 invalid_query. Regimes are DRAFT candidates unless the tenant's own rule is IN_FORCE through RAD-015; no emission is computed.")
            .Produces<EmissionFleetDto>().Produces(400).Produces(401).Produces(403).Produces(503);
        group.MapGet("/vessels/{vesselId:guid}", Vessel).WithName("GetVesselEmissionApplicability")
            .WithDescription("One vessel's emission applicability with the inputs used (knowledge and provenance) and the reason tree of every regime. " +
                "A vessel outside the reader's scope => 404 resource_not_found.")
            .Produces<EmissionVesselDetailDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
    }

    private static async Task<IResult> Fail(HttpContext h, int status, string code, Guid? resource = null)
    {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, code, resourceId: resource);
        return Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?> { ["code"] = code, ["correlationId"] = h.TraceIdentifier });
    }

    internal static bool ValidFleetQuery(IQueryCollection query, out string? regime, out string? outcome, out string? kind, out int offset)
    {
        regime = outcome = kind = null; offset = 0;
        if (query.Any(p => !FleetQueryKeys.Contains(p.Key, StringComparer.Ordinal) || p.Value.Count != 1)) return false;
        regime = query.TryGetValue("regime", out var r) ? r[0] : null;
        outcome = query.TryGetValue("outcome", out var o) ? o[0] : null;
        kind = query.TryGetValue("kind", out var k) ? k[0] : null;
        if (regime != null && !EmissionApplicability.RegimeCodes.Contains(regime) || outcome != null && !EmissionApplicability.Outcomes.Contains(outcome) ||
            kind != null && kind is not ("SHIP" or "TUG")) return false;
        return !query.TryGetValue("offset", out var off) || int.TryParse(off[0], NumberStyles.None, CultureInfo.InvariantCulture, out offset) && offset is >= 0 and <= 100000;
    }

    private static EmissionVesselDto VesselDto(Vessel v) => new(v.Id, v.Code, v.Name, v.Kind == VesselKind.Tug ? "TUG" : "SHIP", v.Status);

    // The tenant's own rule head per regime ruleId whose current RAD-015 qualification is IN_FORCE (same check every qualified
    // consumer uses), with the lifecycle carried from the qualification exactly as the canonical evaluation does. Two current IN_FORCE
    // heads claiming one regime are a source conflict: neither becomes mandatory and the regime shows SOURCE_CONFLICT.
    internal sealed record QualifiedRegime(ApplicabilityRule Rule, RegulatoryQualificationEvent Qualification);
    internal sealed record QualifiedRegimes(Dictionary<string, QualifiedRegime> InForce, HashSet<string> Conflicts)
    {
        public ApplicabilityRule? Rule(string code) => Conflicts.Contains(code) ? null : InForce.GetValueOrDefault(code)?.Rule;
    }
    internal static async Task<QualifiedRegimes> InForceRules(PoseidonDbContext db, CancellationToken ct)
    {
        var found = new Dictionary<string, QualifiedRegime>(StringComparer.Ordinal);
        var conflicts = new HashSet<string>(StringComparer.Ordinal);
        var revisions = await db.RuleRevisions.AsNoTracking().Where(r => r.RuleJson != null && r.RuleJson.Contains("RAD012-") &&
            db.RuleDrafts.Any(d => d.Id == r.Id && d.Revision == r.Revision)).OrderBy(r => r.Id).ToArrayAsync(ct);
        foreach (var revision in revisions) {
            ApplicabilityRule rule;
            try { rule = ApplicabilityEngine.Parse(revision.RuleJson!); } catch (JsonException) { continue; }
            if (EmissionApplicability.RegimeForRule(rule.RuleId) is not { } regime) continue;
            var q = await CurrentRegulatoryContext.Qualification(db, revision, ct);
            if (q?.State != "IN_FORCE") continue;
            var qualified = new QualifiedRegime(EmissionApplicability.QualifiedLifecycle(rule, q.State, q.SupersedingRuleId, q.SupersedingRuleRevision), q);
            if (!found.TryAdd(regime.Code, qualified)) conflicts.Add(regime.Code);
        }
        return new(found, conflicts);
    }

    private static EmissionRegimeDto[] RegimeDtos(QualifiedRegimes qualified, DateTimeOffset asOf) => EmissionApplicability.Regimes.Select(r => {
        // The same status function every per-vessel result of this response uses.
        var status = EmissionApplicability.RegimeStatus(r, asOf, qualified.Rule(r.Code), qualified.Conflicts.Contains(r.Code));
        var rule = status.Rule;
        return new EmissionRegimeDto(r.Code, rule.RuleId, rule.Version, r.TitleTr, r.TitleEn, status.Status, rule.Lifecycle.State, rule.Source.SourceId, rule.Source.Locator,
            rule.SourceVerificationStatus, rule.ExampleOnly, EmissionApplicability.Criteria(rule), status.Blockers);
    }).ToArray();

    private static decimal? Registry(Vessel vessel) => vessel.GrossTonnage;
    private static string RegistryRevision(Vessel vessel) => vessel.Version.ToString(CultureInfo.InvariantCulture);

    // Candidate regimes read the shared context through the emission adapter; an IN_FORCE regime first qualifies the shared context
    // through the canonical RAD-015 path (CurrentRegulatoryContext.Facts) and only then applies the emission adapter, so a registry
    // tonnage filling a missing profile value is never lifted by a profile attestation.
    private static async Task<(long? Profile, SortedDictionary<string, ContextFact> Facts, EmissionRegimeResult[] Results)> Evaluate(HttpContext h, PoseidonDbContext db,
        Vessel vessel, DateTimeOffset asOf, QualifiedRegimes qualified, CancellationToken ct)
    {
        var (profile, resolved) = await ApplicabilityContextResolver.Resolve(db, vessel, asOf, ct);
        var facts = EmissionApplicability.Facts(resolved, Registry(vessel), RegistryRevision(vessel));
        var results = new List<EmissionRegimeResult>();
        foreach (var regime in EmissionApplicability.Regimes) {
            var rule = qualified.Rule(regime.Code);
            if (rule == null) { results.Add(EmissionApplicability.Evaluate(regime, facts, asOf, null, qualified.Conflicts.Contains(regime.Code))); continue; }
            var (qualifiedFacts, _) = await CurrentRegulatoryContext.Facts(db, qualified.InForce[regime.Code].Qualification, vessel.Id, profile, resolved, asOf, ct,
                h.RequestServices.GetRequiredService<FederationSettings>());
            results.Add(EmissionApplicability.Evaluate(regime, EmissionApplicability.Facts(qualifiedFacts, Registry(vessel), RegistryRevision(vessel)), asOf, rule));
        }
        return (profile, facts, results.ToArray());
    }

    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var actor = Actor(h); var ct = h.RequestAborted;
        if (!CanRead(actor)) return await Fail(h, 403, "permission_denied");
        if (!ValidFleetQuery(h.Request.Query, out var regime, out var outcome, out var kind, out var offset)) return await Fail(h, 400, "invalid_query");
        var asOf = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var vessels = actor.Scope(db.Vessels).AsNoTracking();
        if (kind != null) vessels = vessels.Where(v => v.Kind == (kind == "TUG" ? VesselKind.Tug : VesselKind.Ship));
        var page = await vessels.OrderBy(v => v.Code).ThenBy(v => v.Id).Skip(offset).Take(VesselPage + 1).ToArrayAsync(ct);
        var qualified = await InForceRules(db, ct);
        var rows = new List<EmissionRowDto>();
        foreach (var vessel in page.Take(VesselPage)) {
            var (_, _, results) = await Evaluate(h, db, vessel, asOf, qualified, ct);
            foreach (var result in results.Where(x => (regime == null || x.Regime == regime) && (outcome == null || x.Outcome == outcome)))
                rows.Add(new(vessel.Id, vessel.Code, vessel.Name, vessel.Kind == VesselKind.Tug ? "TUG" : "SHIP", vessel.Status, result.Regime, result.Outcome,
                    result.Status, result.ReviewRequired, result.MandatoryControl, result.UnknownInputs, result.UnverifiedInputs, result.Blockers));
        }
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new EmissionFleetDto(asOf, RegimeDtos(qualified, asOf), page.Take(VesselPage).Select(VesselDto).ToArray(), rows.ToArray(), offset, VesselPage, page.Length > VesselPage));
    }

    private static async Task<IResult> Vessel(Guid vesselId, HttpContext h, PoseidonDbContext db)
    {
        var actor = Actor(h); var ct = h.RequestAborted;
        if (!CanRead(actor)) return await Fail(h, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await Fail(h, 400, "invalid_query");
        // A vessel outside the scope (other tenant, ungranted, other kind) is indistinguishable from a missing one.
        var vessel = await actor.Scope(db.Vessels).AsNoTracking().SingleOrDefaultAsync(v => v.Id == vesselId, ct);
        if (vessel == null) return await Fail(h, 404, "resource_not_found", vesselId);
        var asOf = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var qualified = await InForceRules(db, ct);
        var (profile, facts, results) = await Evaluate(h, db, vessel, asOf, qualified, ct);
        var inputs = EmissionApplicability.InputFields.Select(f => new EmissionInputDto(f, facts[f].Knowledge, facts[f].Value, facts[f].Provenance)).ToArray();
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success", resourceId: vesselId);
        return Results.Ok(new EmissionVesselDetailDto(asOf, VesselDto(vessel), profile, inputs, RegimeDtos(qualified, asOf), results));
    }
}
