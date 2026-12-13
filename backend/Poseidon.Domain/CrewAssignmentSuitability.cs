namespace Poseidon.Domain;

// RAD-004 (docs/requirements/po-rad-20261210.md "RAD-004 — uygunluk ekranı", source L39-L42, görsel 2):
// STCW competency, medical fitness, vessel-type suitability, mandatory trainings, rest hours and position
// competencies on one view. Any Missing/UNKNOWN factor keeps the assignment from being completed; "Uygun"
// (ELIGIBLE) never replaces the assignment decision, which stays an explicit act of an authorised person.
// Pure projection of the advisory CrewEligibilityPolicy result: it adds no regulatory threshold, and a
// rule the company has not configured (requirement matrix, vessel-type requirement, approved rest-hour
// rule) is UNKNOWN with a reason, never PASS.
public static class CrewSuitabilityFactors
{
    public const string StcwCompetency = "STCW_COMPETENCY", MedicalFitness = "MEDICAL_FITNESS", VesselType = "VESSEL_TYPE",
        MandatoryTraining = "MANDATORY_TRAINING", RestHours = "REST_HOURS", PositionCompetence = "POSITION_COMPETENCE";
    public static readonly string[] All = [StcwCompetency, MedicalFitness, VesselType, MandatoryTraining, RestHours, PositionCompetence];

    // The factor a requirement type belongs to. An unrecognised type stays with the position it was declared for.
    public static string For(string requirementType) => requirementType switch {
        CrewRequirementTypes.Certificate or CrewRequirementTypes.Endorsement => StcwCompetency,
        CrewRequirementTypes.Medical => MedicalFitness,
        CrewRequirementTypes.Training or CrewRequirementTypes.Familiarization => MandatoryTraining,
        _ => PositionCompetence
    };
}

public static class CrewSuitabilityStates
{
    public const string Pass = "PASS", Fail = "FAIL", Missing = "MISSING", Unknown = "UNKNOWN";
    public static readonly string[] All = [Pass, Fail, Missing, Unknown];
}

// One requirement behind a factor: its own state and, when a record was used, that record.
public sealed record CrewSuitabilitySource(Guid RequirementId, string RequirementType, string State, string Reason, Guid? RecordId, string? RecordKind);
public sealed record CrewSuitabilityFactor(string Code, string State, string[] Reasons, CrewSuitabilitySource[] Sources, DateTimeOffset AsOf);
public sealed record CrewSuitabilityOutcome(string Result, CrewSuitabilityFactor[] Factors, string[] Reasons);

// The saved state of an assignment as the completion gate sees it.
public sealed record CrewAssignmentDeclarationState(string Status, string? PolicyVersion, Guid? PositionId, DateOnly? From, DateOnly? To);

// RAD-004 completion trigger: which saves of a crew assignment must be checked against the six factors.
// Completing an assignment means declaring one of the configured effective (onboard) statuses. A draft or planned
// declaration is never checked (POL-DEFAULT-01). For an assignment that is already effective, a new position, an earlier
// or unknown start, a later or open end is a new completion and is checked again. Keeping or shortening the period
// (signing off) is never checked, even when it re-declares the same status under a newer policy version; a re-declaration
// under a newer policy version that does not shorten the period re-activates the lineage and is checked.
// A completion without a position can never be eligible (no requirement can be selected): POSITION_REQUIRED.
public static class CrewSuitabilityGate
{
    public const string None = "NONE", Completion = "COMPLETION", PositionRequired = "POSITION_REQUIRED";

    public static string Check(CrewAssignmentDeclarationState? current, string? declaredStatus, Guid? positionId, DateOnly? from, DateOnly? to,
        IReadOnlyCollection<string> effectiveStatuses, string policyVersion)
    {
        ArgumentNullException.ThrowIfNull(effectiveStatuses);
        bool Effective(string? status) => status != null && effectiveStatuses.Contains(status, StringComparer.Ordinal);
        if (!Effective(declaredStatus ?? current?.Status)) return None;
        bool completes;
        if (current == null || !Effective(current.Status)) completes = true;
        else {
            var earlier = from == null ? current.From != null : current.From != null && from < current.From;
            var later = to == null ? current.To != null : current.To != null && to > current.To;
            var shortens = to != null && (current.To == null || to < current.To);
            var relineage = declaredStatus != null && current.PolicyVersion != policyVersion;
            completes = current.PositionId != positionId || earlier || later || relineage && !shortens;
        }
        return !completes ? None : positionId == null ? PositionRequired : Completion;
    }
}

public static class CrewSuitabilityPolicy
{
    public const string Authority = "ELIGIBILITY_IS_NOT_THE_ASSIGNMENT_DECISION";
    public static readonly string[] Qualifications = ["ADVISORY_ONLY", "ASSIGNMENT_DECISION_BY_AUTHORISED_PERSON", "UNKNOWN_NEVER_POSITIVE",
        "MISSING_OR_UNKNOWN_BLOCKS_COMPLETION", "TRAINING_COMPLETION_IS_NOT_COMPETENCE"];
    public const string RequirementNotConfigured = "REQUIREMENT_NOT_CONFIGURED_FOR_POSITION";
    public const string VesselTypeNotDefined = "VESSEL_TYPE_NOT_DEFINED";
    public const string VesselTypeRequirementNotConfigured = "VESSEL_TYPE_REQUIREMENT_NOT_CONFIGURED";
    public const string PositionMissing = "POSITION_MISSING";
    // Reasons of the evaluation that make every factor unknown: nothing in it can be relied on.
    public static readonly string[] Unevaluable = ["EVALUATION_WINDOW_INVALID", "ASSIGNMENT_PERIOD_UNKNOWN", "CREW_INPUT_LIMIT_EXCEEDED", "PROTECTED_CREW_SOURCE_ACCESS_REQUIRED"];

    // ELIGIBLE only when exactly the six factors are present and all PASS. A known negative (FAIL) dominates;
    // any MISSING or UNKNOWN (or an unrecognised state) is REVIEW_REQUIRED.
    public static string Overall(IReadOnlyCollection<CrewSuitabilityFactor> factors)
    {
        ArgumentNullException.ThrowIfNull(factors);
        if (factors.Any(f => f.State == CrewSuitabilityStates.Fail)) return CrewEligibilityStates.NotEligible;
        var complete = factors.Count == CrewSuitabilityFactors.All.Length &&
            CrewSuitabilityFactors.All.All(code => factors.Count(f => f.Code == code) == 1);
        return complete && factors.All(f => f.State == CrewSuitabilityStates.Pass) ? CrewEligibilityStates.Eligible : CrewEligibilityStates.ReviewRequired;
    }

    // Every factor unknown for one reason (no period, no access, invalid window, truncated inputs).
    public static CrewSuitabilityOutcome Unevaluated(string reason, DateTimeOffset asOf)
    {
        var factors = CrewSuitabilityFactors.All.Select(code => new CrewSuitabilityFactor(code, CrewSuitabilityStates.Unknown, [reason], [], asOf)).ToArray();
        return new(CrewEligibilityStates.ReviewRequired, factors, [reason]);
    }

    // vesselTypeScopes: the declared vessel-type scope of each requirement of the evaluation (requirement id → scope).
    // vesselTypeContext: the vessel's own type code, or null when the vessel has none.
    public static CrewSuitabilityOutcome Evaluate(CrewEligibilityResult result, IReadOnlyDictionary<Guid, string?> vesselTypeScopes, string? vesselTypeContext, DateTimeOffset asOf)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(vesselTypeScopes);
        var global = result.Reasons.Select(r => r.Code).Where(Unevaluable.Contains).Distinct().ToArray();
        if (global.Length > 0) {
            var unevaluated = Unevaluated(global[0], asOf);
            return unevaluated with { Factors = [.. unevaluated.Factors.Select(f => f with { Reasons = global })], Reasons = global };
        }
        // Only mandatory requirements decide; a scope that does not apply to this vessel is not a requirement here.
        var gaps = result.Gaps.Where(g => g.Mandatory && g.State != CrewGapStates.NotApplicable).ToArray();
        var factors = new List<CrewSuitabilityFactor>();
        foreach (var code in CrewSuitabilityFactors.All) {
            if (code == CrewSuitabilityFactors.RestHours) { factors.Add(Rest(result, asOf)); continue; }
            var mine = code == CrewSuitabilityFactors.VesselType
                ? gaps.Where(g => !string.IsNullOrWhiteSpace(vesselTypeScopes.GetValueOrDefault(g.RequirementId))).ToArray()
                : gaps.Where(g => CrewSuitabilityFactors.For(g.Type) == code).ToArray();
            var sources = mine.Select(g => new CrewSuitabilitySource(g.RequirementId, g.Type, State(g), g.Reason, g.SatisfiedBy,
                g.SatisfiedBy == null ? null : CrewRequirementTypes.CredentialBacked(g.Type) ? "CREDENTIAL" : "COMPETENCE_RECORD")).ToArray();
            if (result.PositionId == null) {
                // Without a position no requirement can be selected; the position factor itself is missing.
                factors.Add(new(code, code == CrewSuitabilityFactors.PositionCompetence ? CrewSuitabilityStates.Missing : CrewSuitabilityStates.Unknown, [PositionMissing], [], asOf));
                continue;
            }
            if (sources.Length == 0) {
                var reason = code != CrewSuitabilityFactors.VesselType ? RequirementNotConfigured
                    : string.IsNullOrWhiteSpace(vesselTypeContext) ? VesselTypeNotDefined : VesselTypeRequirementNotConfigured;
                factors.Add(new(code, CrewSuitabilityStates.Unknown, [reason], [], asOf));
                continue;
            }
            var state = Worst(sources.Select(s => s.State));
            var reasons = sources.Where(s => s.State != CrewSuitabilityStates.Pass).Select(s => s.Reason).Distinct().Order(StringComparer.Ordinal).ToArray();
            factors.Add(new(code, state, reasons, sources, asOf));
        }
        var outcome = factors.ToArray();
        // An unresolved fact about the assignment itself (presence policy mismatch, provenance, missing source observation,
        // ...) is not one of the six factors, but nothing about an assignment that is itself in doubt can be ELIGIBLE.
        var doubts = result.Reasons.Where(r => r.Dimension == "ASSIGNMENT" && r.Code != PositionMissing &&
                r.Severity is CrewEligibilityStates.ReviewRequired or CrewEligibilityStates.NotEligible)
            .Select(r => r.Code).Distinct().Order(StringComparer.Ordinal).ToArray();
        var overall = Overall(outcome);
        if (doubts.Length > 0 && overall == CrewEligibilityStates.Eligible) overall = CrewEligibilityStates.ReviewRequired;
        return new(overall, outcome, doubts);
    }

    // A missing record is MISSING; an expired, negative or not-yet-completed one is a known FAIL; anything
    // unverified, unknown or needing attention is UNKNOWN. Only a satisfied requirement is PASS.
    public static string State(CrewRequirementGap gap) => gap.State switch {
        CrewGapStates.Satisfied => CrewSuitabilityStates.Pass,
        CrewGapStates.Gap => gap.Reason == "CREDENTIAL_MISSING" || gap.Reason == "TRAINING_COMPLETION_IS_NOT_COMPETENCE" ||
            gap.Reason.EndsWith("_RECORD_MISSING", StringComparison.Ordinal) ? CrewSuitabilityStates.Missing : CrewSuitabilityStates.Fail,
        _ => CrewSuitabilityStates.Unknown
    };

    private static CrewSuitabilityFactor Rest(CrewEligibilityResult result, DateTimeOffset asOf)
    {
        var reasons = result.Reasons.Where(r => r.Dimension == "WORK_REST").Select(r => r.Code).Distinct().ToArray();
        var state = reasons.Length == 0 ? CrewSuitabilityStates.Pass
            : reasons.Contains("WORK_REST_NON_COMPLIANT") ? CrewSuitabilityStates.Fail : CrewSuitabilityStates.Unknown;
        return new(CrewSuitabilityFactors.RestHours, state, reasons, [], asOf);
    }

    private static string Worst(IEnumerable<string> states)
    {
        var all = states.ToArray();
        return all.Contains(CrewSuitabilityStates.Fail) ? CrewSuitabilityStates.Fail
            : all.Contains(CrewSuitabilityStates.Missing) ? CrewSuitabilityStates.Missing
            : all.All(s => s == CrewSuitabilityStates.Pass) && all.Length > 0 ? CrewSuitabilityStates.Pass : CrewSuitabilityStates.Unknown;
    }
}
