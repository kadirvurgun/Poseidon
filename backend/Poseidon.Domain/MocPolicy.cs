using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// 50.01 Rev3 §14 MocDraft. Every field may be empty in a draft (POL-DEFAULT-01); submission lists what is missing.
// Type and Temporary have no default: an unanswered question stays unanswered.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocContent(string? Type, string? Title, string? Description, string? Justification, string? OwnerRole,
    [property: JsonRequired] Guid[] VesselIds, [property: JsonRequired] string[] AffectedResources, [property: JsonRequired] string[] ChangeSources,
    DateTimeOffset? WindowFrom, DateTimeOffset? WindowTo, bool? Temporary, DateTimeOffset? ExpiryAt,
    [property: JsonRequired] string[] BaselineRefs, [property: JsonRequired] string[] TargetRefs, Guid? RiskAssessmentId, string? RollbackPlan,
    [property: JsonRequired] string[] VerificationCriteria, string? CommunicationPlan, [property: JsonRequired] string[] TrainingRequirements)
{ public override string ToString() => nameof(MocContent); }

// 50.01 Rev3 §14 (180): an effect that no owner resolver calculated is UNKNOWN. The default value is the closed one.
public enum MocImpact { Unknown, Complete }
public sealed record MocReview(string ReviewType, string Decision, Guid ActorId, string ContentHash);
public sealed record MocTransition(string? ToState, string? Failure, string[] Missing)
{
    internal static MocTransition To(string state) => new(state, null, []);
    internal static MocTransition Fail(string code, string[]? missing = null) => new(null, code, missing ?? []);
}

// 50.01 Rev3 §15, up to APPROVED. apply, implementation facts, verification, closing and rollback are gated by the open HSE gates
// and by owner impact resolvers that this product does not have: they are not offered here and APPROVED is not authority to change anything.
public static class MocPolicy
{
    public const string SourceVersion = "50.01-Rev3:s14-s15";
    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Returned = "RETURNED", Rejected = "REJECTED", Approved = "APPROVED", Cancelled = "CANCELLED";
    public static readonly string[] States = [Draft, InReview, Returned, Rejected, Approved, Cancelled];
    public static readonly string[] Types = ["EQUIPMENT", "PROCEDURE", "REGULATION", "SOFTWARE", "CREW_ORGANIZATION"];
    public static readonly string[] ReviewTypes = ["TECHNICAL", "SAFETY", "OPERATIONS"];
    public static readonly string[] ReviewDecisions = ["APPROVE", "RETURN", "REJECT"];
    public static readonly string[] ReasonCodes = ["CREATE", "EDIT", "SUBMIT", "REVIEW", "RETURN", "REJECT", "APPROVE", "CANCEL", "REVISE", "SYNTHETIC_INCOMPLETE_DRAFT"];
    public const string ReadPermission = "hse.moc.read", WritePermission = "hse.moc.write", ReviewPermission = "hse.moc.review", ApprovePermission = "hse.moc.approve";
    public const int MaxVessels = 1000, MaxRefs = 100;
    public const string ImpactMissing = "impact_snapshot";

    private static bool Refs(string[]? values) => values != null && values.Length <= MaxRefs && values.All(RiskPolicy.TextShort) && values.Distinct(StringComparer.Ordinal).Count() == values.Length;
    private static bool Criteria(string[]? values) => values != null && values.Length <= MaxRefs && values.All(RiskPolicy.TextLong) && values.Distinct(StringComparer.Ordinal).Count() == values.Length;

    // Structural bounds of a storable draft. A contradictory period or expiry is rejected even in a draft.
    public static bool ValidDraft(MocContent? c, Guid vessel)
    {
        if (c == null || c.Type != null && !Types.Contains(c.Type) || c.Title != null && !RiskPolicy.TextShort(c.Title) || c.OwnerRole != null && !RiskPolicy.TextShort(c.OwnerRole) ||
            new[] { c.Description, c.Justification, c.RollbackPlan, c.CommunicationPlan }.Any(x => x != null && !RiskPolicy.TextLong(x)) || c.RiskAssessmentId == Guid.Empty) return false;
        if (c.VesselIds == null || c.VesselIds.Length is 0 or > MaxVessels || c.VesselIds.Contains(Guid.Empty) || c.VesselIds.Distinct().Count() != c.VesselIds.Length || !c.VesselIds.Contains(vessel)) return false;
        if (!Refs(c.AffectedResources) || !Refs(c.ChangeSources) || !Refs(c.BaselineRefs) || !Refs(c.TargetRefs) || !Criteria(c.VerificationCriteria) || !Refs(c.TrainingRequirements)) return false;
        if (c.WindowFrom is { } from && c.WindowTo is { } to && to <= from) return false;
        // A permanent or undecided change has no expiry; a temporary one expires after its window starts.
        return c.ExpiryAt == null || c.Temporary == true && (c.WindowFrom == null || c.ExpiryAt > c.WindowFrom);
    }

    // riskApproved: the linked assessment is the currently approved revision of the lead vessel.
    // training and affected resources may honestly be empty; every other §14 field is needed for a review.
    // impact: the server calculation of this exact record. §14-15 (180, 191): submission stays closed until it is complete.
    public static string[] SubmitMissing(MocContent c, bool riskApproved, MocImpact impact)
    {
        var missing = new List<string>();
        if (c.Type == null) missing.Add("type");
        if (c.Title == null) missing.Add("title");
        if (c.Description == null) missing.Add("description");
        if (c.Justification == null) missing.Add("justification");
        if (c.OwnerRole == null) missing.Add("owner_role");
        if (c.ChangeSources.Length == 0) missing.Add("change_sources");
        if (c.WindowFrom == null || c.WindowTo == null) missing.Add("proposed_window");
        if (c.Temporary == null) missing.Add("temporary");
        if (c.Temporary == true && c.ExpiryAt == null) missing.Add("expiry_at");
        if (c.BaselineRefs.Length == 0) missing.Add("baseline_refs");
        if (c.TargetRefs.Length == 0) missing.Add("target_refs");
        if (c.RiskAssessmentId == null) missing.Add("risk_assessment");
        else if (!riskApproved) missing.Add("risk_assessment_not_approved");
        if (c.RollbackPlan == null) missing.Add("rollback_plan");
        if (c.VerificationCriteria.Length == 0) missing.Add("verification_criteria");
        if (c.CommunicationPlan == null) missing.Add("communication_plan");
        if (impact != MocImpact.Complete) missing.Add(ImpactMissing);
        return [.. missing];
    }

    public static bool Editable(string state) => state is Draft or Returned;

    public static MocTransition Submit(string state, string[] missing) =>
        !Editable(state) ? MocTransition.Fail("invalid_state") : missing.Length > 0 ? MocTransition.Fail("moc_incomplete", missing) : MocTransition.To(InReview);

    // Reviews of the current cycle and exact content only. One person gives one review: three types need three independent people.
    public static MocTransition Review(string state, string type, string decision, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, Guid? submitter, IReadOnlyCollection<MocReview> current)
    {
        if (!ReviewTypes.Contains(type) || !ReviewDecisions.Contains(decision) || !RiskPolicy.Reason(reason)) return MocTransition.Fail("invalid_request");
        if (state != InReview) return MocTransition.Fail("invalid_state");
        if (actor == Guid.Empty || authors.Contains(actor) || submitter == actor || current.Any(r => r.ActorId == actor)) return MocTransition.Fail("separation_of_duties");
        if (current.Any(r => r.ReviewType == type)) return MocTransition.Fail("review_exists");
        return MocTransition.To(decision switch { "RETURN" => Returned, "REJECT" => Rejected, _ => InReview });
    }

    public static string[] PendingReviews(IReadOnlyCollection<MocReview> current) => [.. ReviewTypes.Where(t => !current.Any(r => r.ReviewType == t && r.Decision == "APPROVE"))];

    // The required review types cannot be reduced by the caller. The approver is a further person: neither the preparer, nor the submitter, nor one of the reviewers.
    public static MocTransition Approve(string state, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, Guid? submitter, IReadOnlyCollection<MocReview> current, MocImpact impact)
    {
        if (!RiskPolicy.Reason(reason)) return MocTransition.Fail("invalid_request");
        if (state != InReview) return MocTransition.Fail("invalid_state");
        if (actor == Guid.Empty || authors.Contains(actor) || submitter == actor || current.Any(r => r.ActorId == actor)) return MocTransition.Fail("separation_of_duties");
        var pending = PendingReviews(current);
        if (pending.Length > 0) return MocTransition.Fail("moc_reviews_incomplete", pending);
        // §15 (195): the approval needs the current impact as well, not only the one at submission.
        return impact == MocImpact.Complete ? MocTransition.To(Approved) : MocTransition.Fail("moc_incomplete", [ImpactMissing]);
    }

    // The open step of a change for a work list. AWAIT_IMPACT is nobody's step: no person can open a submission or an approval without the calculation.
    public static string NextStep(string state, string[] submitMissing, bool reviewsPending, MocImpact impact) =>
        state != InReview ? submitMissing is [ImpactMissing] ? "AWAIT_IMPACT" : "PREPARE_CHANGE" : reviewsPending ? "REVIEW_CHANGE" : impact == MocImpact.Complete ? "APPROVE_CHANGE" : "AWAIT_IMPACT";

    public static MocTransition Cancel(string state, string? reason) => !RiskPolicy.Reason(reason) ? MocTransition.Fail("invalid_request") :
        state is Draft or Returned or InReview or Approved ? MocTransition.To(Cancelled) : MocTransition.Fail("invalid_state");
    // A revision opens a new draft: earlier reviews and the approval are kept as history and never carried over.
    public static MocTransition Revise(string state, string? reason) => !RiskPolicy.Reason(reason) ? MocTransition.Fail("invalid_request") :
        state is Approved or Rejected ? MocTransition.To(Draft) : MocTransition.Fail("invalid_state");

    // §15: an expired temporary change needs a new review. It is never extended or rolled back automatically.
    public static string CurrentUse(string state, MocContent c, bool riskCurrent, DateTimeOffset now) =>
        state != Approved ? "NOT_APPROVED" : !riskCurrent || c.Temporary == true && c.ExpiryAt <= now ? "REVIEW_REQUIRED" : "APPROVED_NOT_APPLIED";
}
