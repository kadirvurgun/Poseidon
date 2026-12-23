using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// RAD-004: one view of the six assignment factors for one person on one vessel and position (the assignment).
// Result is ELIGIBLE only when all six factors PASS; it is advisory and never the assignment decision.
public sealed record CrewAssignmentSuitabilityView(Guid VesselId, Guid AssignmentId, Guid? PositionId, string? VesselTypeCode,
    CrewEligibilityWindow? Window, string Result, CrewSuitabilityFactor[] Factors, string[] Reasons, DateTimeOffset EvaluatedAt,
    bool DecisionRequired, string Authority, string[] Qualifications, string Enforcement = CrewSuitabilityEnforcement.Enforced);

// How the completion gate acts on a result that is not ELIGIBLE in this deployment (CrewAssignmentPolicy.SuitabilityGate).
public static class CrewSuitabilityEnforcement
{
    public const string Enforced = "ENFORCED", Advisory = "ADVISORY";
    public static string Of(CrewAssignmentPolicy policy) => policy.SuitabilityAdvisory ? Advisory : Enforced;
}

// Test seam: hosts of unrelated tests may replace the gate; production registers CrewAssignmentSuitabilityReader.
public interface ICrewAssignmentSuitability
{
    // The caller has authorized the vessel scope. Reads only; the assignment may be a not yet saved proposal.
    Task<CrewAssignmentSuitabilityView> EvaluateAsync(CrewAssignment assignment, DateTimeOffset now, CancellationToken ct);
}

public sealed class CrewAssignmentSuitabilityReader(PoseidonDbContext db, CrewEligibilityEvaluator evaluator, CrewAssignmentPolicy declarations) : ICrewAssignmentSuitability
{
    public async Task<CrewAssignmentSuitabilityView> EvaluateAsync(CrewAssignment assignment, DateTimeOffset now, CancellationToken ct)
    {
        var vesselType = (await evaluator.VesselTypes(assignment.VesselId, ct)).Code;
        CrewAssignmentSuitabilityView View(CrewEligibilityWindow? window, CrewSuitabilityOutcome outcome) => new(assignment.VesselId, assignment.Id, assignment.PositionId,
            vesselType, window, outcome.Result, outcome.Factors, outcome.Reasons, now, true, CrewSuitabilityPolicy.Authority, CrewSuitabilityPolicy.Qualifications,
            CrewSuitabilityEnforcement.Of(declarations));
        if (assignment.From is not { } start) return View(null, CrewSuitabilityPolicy.Unevaluated("ASSIGNMENT_PERIOD_UNKNOWN", now));
        // The remaining part of the assignment is judged; a past assignment is judged over its own period.
        var today = declarations.ReferenceDate(now) ?? DateOnly.FromDateTime(now.UtcDateTime);
        var from = assignment.To is { } end && end < today || start > today ? start : today;
        var window = new CrewEligibilityWindow(from, assignment.To is { } to && to > from ? to : from);
        var result = await evaluator.CoreAsync(assignment, window, now, ct);
        var ids = result.Gaps.Select(g => g.RequirementId).ToArray();
        var scopes = await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == assignment.VesselId && ids.Contains(r.Id))
            .Select(r => new { r.Id, r.VesselTypeScope }).ToDictionaryAsync(r => r.Id, r => r.VesselTypeScope, ct);
        return View(window, CrewSuitabilityPolicy.Evaluate(result, scopes, vesselType, now));
    }
}

public static class CrewAssignmentSuitabilityEndpoints
{
    public const string NotEligible = "crew_assignment_not_eligible";
    public const string PositionRequired = "crew_assignment_position_required";

    public static void MapCrewAssignmentSuitability(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/vessels/{vessel:guid}/crew/{assignment:guid}/suitability", Read).RequireAuthorization("DirectoryRead")
            .WithName("CrewAssignmentSuitability").Produces<CrewAssignmentSuitabilityView>();

    private static async Task<IResult> Read(Guid vessel, Guid assignment, HttpContext h, PoseidonDbContext db, CrewAssignmentPolicy policy)
    {
        const string audit = "CrewEligibilityRead"; var ct = h.RequestAborted;
        if (await CrewPlanningEndpoints.Denied(h, db, audit, vessel, CrewPlanningEndpoints.Has(Actor(h), "crew.eligibility.read")) is { } denied) return denied;
        if (h.Request.Query.Count != 0) return await Fail(h, audit, 400, "invalid_query");
        var row = await db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vessel && a.Id == assignment, ct);
        if (row == null) return await Fail(h, audit, 404, "resource_not_found");
        var view = await h.RequestServices.GetRequiredService<ICrewAssignmentSuitability>().EvaluateAsync(row, Now(h), ct);
        await Audit(h, audit, "Success", assignment);
        // The deployment's gate mode is stated by the server, never inferred by a test seam or the client.
        return Results.Ok(view with { Enforcement = CrewSuitabilityEnforcement.Of(policy) });
    }

    // RAD-004 completion trigger (pure rule: CrewSuitabilityGate.Check). A command without a declared status keeps the current
    // one, so it is checked against the status it keeps.
    internal static string Gate(CrewAssignment? current, CrewSaveCommand command, CrewAssignmentPolicy policy) =>
        CrewSuitabilityGate.Check(current == null ? null : new(current.Status, current.AssignmentPolicyVersion, current.PositionId, current.From, current.To),
            command.DeclaredStatus, command.PositionId, command.From, command.To, policy.EffectiveStatuses, policy.Version);

    internal static string ResultingStatus(CrewAssignment? current, CrewSaveCommand command) => command.DeclaredStatus ?? current?.Status ?? "Draft";
}
