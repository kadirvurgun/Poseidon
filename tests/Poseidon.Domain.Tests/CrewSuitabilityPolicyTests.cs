using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-004 (docs/requirements/po-rad-20261210.md "RAD-004 — uygunluk ekranı"): six factors on one view;
// ELIGIBLE only when all six PASS, any FAIL is NOT_ELIGIBLE, any MISSING/UNKNOWN is REVIEW_REQUIRED.
[Trait("Requirement", "RAD-004")]
public sealed class CrewSuitabilityPolicyTests
{
    private static readonly Guid Assignment = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly Guid Position = Guid.Parse("40000000-0000-0000-0000-000000000002");
    private static readonly Guid CocReq = Guid.Parse("40000000-0000-0000-0000-000000000010");
    private static readonly Guid MedReq = Guid.Parse("40000000-0000-0000-0000-000000000011");
    private static readonly Guid TrainReq = Guid.Parse("40000000-0000-0000-0000-000000000012");
    private static readonly Guid CompReq = Guid.Parse("40000000-0000-0000-0000-000000000013");
    private static readonly Guid Coc = Guid.Parse("40000000-0000-0000-0000-000000000020");
    private static readonly Guid Med = Guid.Parse("40000000-0000-0000-0000-000000000021");
    private static readonly CrewEligibilityWindow Window = new(new(2026, 12, 1), new(2026, 12, 31));
    private static readonly DateTimeOffset At = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly CrewWorkRestFact Compliant = new(CrewWorkRestStates.Compliant, "FICTIONAL_SOURCE");
    private const string TugType = "FICTIONAL-TUG";
    private static readonly Dictionary<Guid, string?> Scopes = new() { [CocReq] = TugType, [MedReq] = null, [TrainReq] = null, [CompReq] = null };

    private static CrewRequirementFact[] Requirements() => [
        new(CocReq, CrewRequirementTypes.Certificate, "FICTIONAL-COC", true, null, TugType, null, null, null),
        new(MedReq, CrewRequirementTypes.Medical, "FICTIONAL-MEDICAL", true, null, null, null, null, null),
        new(TrainReq, CrewRequirementTypes.Training, "FICTIONAL-BST", true, null, null, null, null, null),
        new(CompReq, CrewRequirementTypes.Competence, "FICTIONAL-TOWING", true, null, null, null, null, null)];
    private static CrewCredentialFact Credential(Guid id, string type, string? assertion = "Verified", DateOnly? expiry = null) =>
        new(id, type, expiry ?? new DateOnly(2028, 1, 1), false, null, assertion, true);
    private static CrewCompetenceFact Record(Guid requirement, string kind) => new(Guid.NewGuid(), requirement, kind, new DateOnly(2026, 6, 1), null, "CONFIRMED", true);

    private static CrewEligibilityResult Result(CrewCredentialFact[]? credentials = null, CrewCompetenceFact[]? records = null, CrewWorkRestFact? rest = null,
        string? vesselType = TugType, Guid? position = null, bool noPosition = false) =>
        CrewEligibilityPolicy.Evaluate(new(Assignment, noPosition ? null : position ?? Position, "PlannedDeclaration", Window, new(2026, 11, 1), null, Requirements(),
            credentials ?? [Credential(Coc, "FICTIONAL-COC"), Credential(Med, "FICTIONAL-MEDICAL")],
            records ?? [Record(TrainReq, CrewCompetenceKinds.TrainingCompletion), Record(CompReq, CrewCompetenceKinds.CompetenceAssessment)],
            rest ?? Compliant, vesselType));

    private static CrewSuitabilityOutcome Evaluate(CrewEligibilityResult result, string? vesselType = TugType) =>
        CrewSuitabilityPolicy.Evaluate(result, Scopes, vesselType, At);

    private static string Factor(CrewSuitabilityOutcome outcome, string code) => outcome.Factors.Single(f => f.Code == code).State;

    [Fact]
    public void All_six_factors_pass_is_eligible_and_still_not_the_decision()
    {
        var outcome = Evaluate(Result());
        Assert.Equal(CrewEligibilityStates.Eligible, outcome.Result);
        Assert.Equal(CrewSuitabilityFactors.All, outcome.Factors.Select(f => f.Code));
        Assert.All(outcome.Factors, f => Assert.Equal(CrewSuitabilityStates.Pass, f.State));
        Assert.All(outcome.Factors, f => Assert.Equal(At, f.AsOf));
        Assert.Contains(outcome.Factors.Single(f => f.Code == CrewSuitabilityFactors.StcwCompetency).Sources, s => s.RecordId == Coc && s.RecordKind == "CREDENTIAL");
        Assert.Contains("ASSIGNMENT_DECISION_BY_AUTHORISED_PERSON", CrewSuitabilityPolicy.Qualifications);
    }

    [Fact]
    public void Unknown_rest_hours_is_review_required_never_eligible()
    {
        var outcome = Evaluate(Result(rest: new(CrewWorkRestStates.Unknown, "WORK_REST_RULE_NOT_APPROVED")));
        Assert.Equal(CrewEligibilityStates.ReviewRequired, outcome.Result);
        Assert.Equal(CrewSuitabilityStates.Unknown, Factor(outcome, CrewSuitabilityFactors.RestHours));
        Assert.Contains("WORK_REST_RULE_NOT_APPROVED", outcome.Factors.Single(f => f.Code == CrewSuitabilityFactors.RestHours).Reasons);
    }

    [Fact]
    public void Unverified_medical_is_unknown_and_missing_training_is_missing_both_review_required()
    {
        var unverified = Evaluate(Result(credentials: [Credential(Coc, "FICTIONAL-COC"), Credential(Med, "FICTIONAL-MEDICAL", assertion: null)]));
        Assert.Equal(CrewSuitabilityStates.Unknown, Factor(unverified, CrewSuitabilityFactors.MedicalFitness));
        Assert.Equal(CrewEligibilityStates.ReviewRequired, unverified.Result);
        var missing = Evaluate(Result(records: [Record(CompReq, CrewCompetenceKinds.CompetenceAssessment)]));
        Assert.Equal(CrewSuitabilityStates.Missing, Factor(missing, CrewSuitabilityFactors.MandatoryTraining));
        Assert.Equal(CrewEligibilityStates.ReviewRequired, missing.Result);
    }

    [Fact]
    public void Expired_certificate_or_non_compliant_rest_is_not_eligible_even_with_unknowns()
    {
        var expired = Evaluate(Result(credentials: [Credential(Coc, "FICTIONAL-COC", expiry: new DateOnly(2026, 11, 1)), Credential(Med, "FICTIONAL-MEDICAL", assertion: null)]));
        Assert.Equal(CrewSuitabilityStates.Fail, Factor(expired, CrewSuitabilityFactors.StcwCompetency));
        Assert.Equal(CrewSuitabilityStates.Fail, Factor(expired, CrewSuitabilityFactors.VesselType));
        Assert.Equal(CrewEligibilityStates.NotEligible, expired.Result);
        var rest = Evaluate(Result(rest: new(CrewWorkRestStates.NonCompliant, "X")));
        Assert.Equal(CrewSuitabilityStates.Fail, Factor(rest, CrewSuitabilityFactors.RestHours));
        Assert.Equal(CrewEligibilityStates.NotEligible, rest.Result);
    }

    [Fact]
    public void Vessel_without_type_or_type_requirement_is_unknown_with_a_reason()
    {
        var noType = Evaluate(Result(vesselType: null), vesselType: null);
        Assert.Equal(CrewSuitabilityStates.Unknown, Factor(noType, CrewSuitabilityFactors.VesselType));
        Assert.Equal(CrewEligibilityStates.ReviewRequired, noType.Result);
        // A type-scoped requirement for another type is not applicable here: no vessel-type requirement is configured.
        var other = CrewSuitabilityPolicy.Evaluate(Result(vesselType: "FICTIONAL-BULK"), Scopes, "FICTIONAL-BULK", At);
        var factor = other.Factors.Single(f => f.Code == CrewSuitabilityFactors.VesselType);
        Assert.Equal(CrewSuitabilityStates.Unknown, factor.State);
        Assert.Equal([CrewSuitabilityPolicy.VesselTypeRequirementNotConfigured], factor.Reasons);
        Assert.Equal(CrewEligibilityStates.ReviewRequired, other.Result);
    }

    [Fact]
    public void No_position_or_unevaluable_window_makes_every_factor_unknown_or_missing()
    {
        var noPosition = Evaluate(Result(noPosition: true));
        Assert.Equal(CrewSuitabilityStates.Missing, Factor(noPosition, CrewSuitabilityFactors.PositionCompetence));
        Assert.Equal(CrewEligibilityStates.ReviewRequired, noPosition.Result);
        var limited = Result() with { Reasons = [new("CREW_INPUT_LIMIT_EXCEEDED", "CREW", CrewEligibilityStates.ReviewRequired)] };
        var outcome = Evaluate(limited);
        Assert.All(outcome.Factors, f => Assert.Equal(CrewSuitabilityStates.Unknown, f.State));
        Assert.Equal(CrewEligibilityStates.ReviewRequired, outcome.Result);
    }

    [Theory]
    [InlineData(new[] { "PASS", "PASS", "PASS", "PASS", "PASS", "PASS" }, "ELIGIBLE")]
    [InlineData(new[] { "PASS", "PASS", "UNKNOWN", "PASS", "PASS", "PASS" }, "REVIEW_REQUIRED")]
    [InlineData(new[] { "PASS", "MISSING", "PASS", "PASS", "PASS", "PASS" }, "REVIEW_REQUIRED")]
    [InlineData(new[] { "FAIL", "UNKNOWN", "MISSING", "PASS", "PASS", "PASS" }, "NOT_ELIGIBLE")]
    [InlineData(new[] { "PASS", "PASS", "PASS", "PASS", "PASS", "SOMETHING" }, "REVIEW_REQUIRED")]
    [InlineData(new[] { "PASS", "PASS", "PASS", "PASS", "PASS" }, "REVIEW_REQUIRED")]
    public void Overall_result_rule(string[] states, string expected)
    {
        var factors = states.Select((s, i) => new CrewSuitabilityFactor(CrewSuitabilityFactors.All[i], s, [], [], At)).ToArray();
        Assert.Equal(expected, CrewSuitabilityPolicy.Overall(factors));
    }

    [Fact]
    public void Duplicated_factor_never_completes_the_six()
    {
        var factors = CrewSuitabilityFactors.All.Take(5).Append(CrewSuitabilityFactors.StcwCompetency)
            .Select(code => new CrewSuitabilityFactor(code, CrewSuitabilityStates.Pass, [], [], At)).ToArray();
        Assert.Equal(CrewEligibilityStates.ReviewRequired, CrewSuitabilityPolicy.Overall(factors));
    }
}
