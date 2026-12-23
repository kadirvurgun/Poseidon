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

// One step after the approval. Which fields count depends on the action; everything else stays empty.
// Targets: what the fact or rollback changed, or the planned targets that were not implemented at SUBMIT_VERIFICATION.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MocStepDetail(string? PlanRef, DateTimeOffset? ObservedAt, [property: JsonRequired] string[] Targets, string? Deviations, [property: JsonRequired] string[] EvidenceRefs,
    [property: JsonRequired] RuleAnswer[] Criteria, string? Communication, [property: JsonRequired] string[] TrainingDone, string? TemporaryResolution)
{
    public static readonly MocStepDetail Empty = new(null, null, [], null, [], [], null, [], null);
    public override string ToString() => nameof(MocStepDetail);
}
public sealed record MocStepRecord(long Revision, string Action, MocStepDetail Detail, Guid ActorId);

// 50.01 Rev3 §15. The steps after APPROVED are human records of what was done and checked. The product changes nothing on board,
// and an approval is no permit: an applied change is verified by a person who did not prepare or implement it.
public static class MocPolicy
{
    public const string SourceVersion = "50.01-Rev3:s14-s15";
    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Returned = "RETURNED", Rejected = "REJECTED", Approved = "APPROVED", Cancelled = "CANCELLED",
        Implementing = "IMPLEMENTING", Verifying = "VERIFYING", Verified = "VERIFIED", Closed = "CLOSED", RollbackPending = "ROLLBACK_PENDING", RollbackAuthorized = "ROLLBACK_AUTHORIZED",
        RollbackReported = "ROLLBACK_REPORTED", RolledBack = "ROLLED_BACK";
    public static readonly string[] AppliedStates = [Implementing, Verifying, Verified, Closed, RollbackPending, RollbackAuthorized, RollbackReported, RolledBack];
    public static readonly string[] States = [Draft, InReview, Returned, Rejected, Approved, Cancelled, .. AppliedStates];
    // Who takes a step: the implementer, the independent verifier or the approver.
    public static readonly string[] ImplementActions = ["APPLY", "FACT", "SUBMIT_VERIFICATION", "ROLLBACK_REQUEST", "ROLLBACK_RECORD", "ROLLBACK_WITHDRAW"];
    public static readonly string[] VerifyActions = ["VERIFY_PASS", "VERIFY_FAIL", "VERIFY_INCONCLUSIVE", "ROLLBACK_PASS", "ROLLBACK_FAIL", "ROLLBACK_INCONCLUSIVE"];
    public static readonly string[] ApproveActions = ["CLOSE", "ROLLBACK_APPROVE", "ROLLBACK_REJECT"];
    public static readonly string[] Actions = [.. ImplementActions, .. VerifyActions, .. ApproveActions];
    public static readonly string[] Types = ["EQUIPMENT", "PROCEDURE", "REGULATION", "SOFTWARE", "CREW_ORGANIZATION"];
    public static readonly string[] ReviewTypes = ["TECHNICAL", "SAFETY", "OPERATIONS"];
    public static readonly string[] ReviewDecisions = ["APPROVE", "RETURN", "REJECT"];
    public static readonly string[] ReasonCodes = ["CREATE", "EDIT", "SUBMIT", "REVIEW", "RETURN", "REJECT", "APPROVE", "CANCEL", "REVISE", "SYNTHETIC_INCOMPLETE_DRAFT", "IMPACT", .. Actions];
    public const string ReadPermission = "hse.moc.read", WritePermission = "hse.moc.write", ReviewPermission = "hse.moc.review", ApprovePermission = "hse.moc.approve",
        ImplementPermission = "hse.moc.implement", VerifyPermission = "hse.moc.verify";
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

    // The open step of a change for a work list. AWAIT_IMPACT is nobody's step: the company has no approved impact method yet.
    public static string NextStep(string state, string[] submitMissing, bool reviewsPending, MocImpact impact, bool methodReady = false) => state switch
    {
        Approved or Implementing or RollbackAuthorized => "IMPLEMENT_CHANGE",
        Verifying or RollbackReported => "VERIFY_CHANGE",
        Verified => "CLOSE_CHANGE",
        RollbackPending => "DECIDE_ROLLBACK",
        InReview => reviewsPending ? "REVIEW_CHANGE" : impact == MocImpact.Complete ? "APPROVE_CHANGE" : "AWAIT_IMPACT",
        _ => submitMissing is [ImpactMissing] && !methodReady ? "AWAIT_IMPACT" : "PREPARE_CHANGE"
    };

    // Who stands behind the change: the preparers and the submitters (kept among the authors) and everybody who implemented, reported or requested.
    public static bool Independent(Guid actor, IReadOnlyCollection<Guid> authors, Guid? submitter, IEnumerable<MocStepRecord> steps) =>
        actor != Guid.Empty && !authors.Contains(actor) && submitter != actor && !steps.Any(s => s.ActorId == actor && ImplementActions.Contains(s.Action));
    private static bool Known(DateTimeOffset? at, DateTimeOffset now) => at is { } t && t <= now && t.Year >= 1900;

    // steps: every earlier step of this change, oldest first. riskCurrent: the reviewed risk revision is still the approved one.
    // rollbackImpact: the effects of going back, assessed for the open request with the company method.
    public static MocTransition Step(string state, string? rollbackFrom, MocContent c, string action, MocStepDetail? d, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, Guid? submitter,
        IReadOnlyCollection<MocStepRecord> steps, bool riskCurrent, MocImpact rollbackImpact, DateTimeOffset now)
    {
        if (!Actions.Contains(action) || !RiskPolicy.Reason(reason) || d is not { Targets: not null, EvidenceRefs: not null, Criteria: not null, TrainingDone: not null } ||
            !Refs(d.Targets) || !Refs(d.EvidenceRefs) || !Refs(d.TrainingDone) || d.PlanRef != null && !RiskPolicy.TextShort(d.PlanRef) ||
            new[] { d.Deviations, d.Communication, d.TemporaryResolution }.Any(x => x != null && !RiskPolicy.TextLong(x)) || d.Criteria.Length > MaxRefs) return MocTransition.Fail("invalid_request");
        if (action is not ("FACT" or "SUBMIT_VERIFICATION" or "ROLLBACK_RECORD") && d.Targets.Length > 0 || d.Targets.Any(t => !c.TargetRefs.Contains(t) && !(action == "ROLLBACK_RECORD" && c.BaselineRefs.Contains(t))) ||
            action != "SUBMIT_VERIFICATION" && d.Criteria.Length > 0 || action != "CLOSE" && (d.TrainingDone.Length > 0 || d.Communication != null || d.TemporaryResolution != null) ||
            action is not ("FACT" or "ROLLBACK_RECORD") && d.ObservedAt != null) return MocTransition.Fail("invalid_request");
        var to = (state, action) switch
        {
            (Approved, "APPLY") => Implementing,
            (Implementing, "FACT") => Implementing,
            (Implementing, "SUBMIT_VERIFICATION") => Verifying,
            (Verifying, "VERIFY_PASS") => Verified,
            (Verifying, "VERIFY_FAIL") => Implementing,
            (Verifying, "VERIFY_INCONCLUSIVE") => Verifying,
            (Verified, "CLOSE") => Closed,
            (Implementing or Verifying or Verified or Closed, "ROLLBACK_REQUEST") => RollbackPending,
            (RollbackPending, "ROLLBACK_APPROVE") => RollbackAuthorized,
            (RollbackPending, "ROLLBACK_REJECT") => rollbackFrom,
            (RollbackPending or RollbackAuthorized, "ROLLBACK_WITHDRAW") => rollbackFrom,
            (RollbackAuthorized or RollbackReported, "ROLLBACK_RECORD") => RollbackReported,
            (RollbackReported, "ROLLBACK_PASS") => RolledBack,
            (RollbackReported, "ROLLBACK_FAIL" or "ROLLBACK_INCONCLUSIVE") => RollbackReported,
            _ => null
        };
        if (to == null) return MocTransition.Fail("invalid_state");
        if (!ImplementActions.Contains(action) && !Independent(actor, authors, submitter, steps)) return MocTransition.Fail("separation_of_duties");
        var missing = new List<string>(); var applied = steps.Where(s => s.Action == "APPLY").Select(s => s.Revision).DefaultIfEmpty(0).Max();
        switch (action)
        {
            case "APPLY":
                if (d.PlanRef == null) missing.Add("plan_ref");
                // The approval covers one risk revision and one period; outside of them the change needs a new review.
                if (!riskCurrent) return MocTransition.Fail("risk_assessment_changed");
                if (now < c.WindowFrom || now > c.WindowTo || c.Temporary == true && c.ExpiryAt <= now) return MocTransition.Fail("change_window_closed");
                break;
            case "FACT" or "ROLLBACK_RECORD":
                if (!Known(d.ObservedAt, now)) missing.Add("observed_at");
                if (d.Targets.Length == 0) missing.Add("targets");
                if (d.EvidenceRefs.Length == 0) missing.Add("evidence");
                break;
            case "SUBMIT_VERIFICATION":
                var done = steps.Where(s => s.Action == "FACT" && s.Revision > applied).SelectMany(s => s.Detail.Targets).ToHashSet(StringComparer.Ordinal);
                if (c.TargetRefs.Any(t => !done.Contains(t) && !d.Targets.Contains(t)) || d.Targets.Any(done.Contains) || d.Targets.Length > 0 && d.Deviations == null) missing.Add("target_dispositions");
                if (!CompanyRulePolicy.ValidAnswers(CriterionItems(c), d.Criteria, ["YES", "NO", "UNKNOWN"])) missing.Add("criteria");
                break;
            case "VERIFY_PASS":
                // A criterion that is not met or not known is never a pass.
                if (steps.LastOrDefault(s => s.Action == "SUBMIT_VERIFICATION")?.Detail.Criteria is not { Length: > 0 } results || results.Any(r => r.Answer != "YES")) missing.Add("criteria_not_met");
                // A change of which nothing was recorded on board has nothing to verify.
                if (!steps.Any(s => s.Action == "FACT" && s.Revision > applied)) missing.Add("recorded_fact");
                if (Outdated() is { } changed) return changed;
                break;
            case "CLOSE":
                if (Outdated() is { } late) return late;
                if (d.Communication == null) missing.Add("communication");
                if (c.TrainingRequirements.Except(d.TrainingDone).Any() || d.TrainingDone.Except(c.TrainingRequirements).Any()) missing.Add("training");
                if (c.Temporary == true && d.TemporaryResolution == null) missing.Add("temporary_resolution");
                break;
            case "ROLLBACK_APPROVE" when rollbackImpact != MocImpact.Complete: missing.Add("rollback_impact"); break;
            case "ROLLBACK_PASS" when steps.LastOrDefault()?.Action is not ("ROLLBACK_RECORD" or "ROLLBACK_INCONCLUSIVE"): missing.Add("new_rollback_record"); break;
        }
        return missing.Count > 0 ? MocTransition.Fail("moc_incomplete", [.. missing]) : MocTransition.To(to);
        // §15: a change under another risk revision and an expired temporary change need a new review; neither is verified or closed as it is.
        MocTransition? Outdated() => !riskCurrent ? MocTransition.Fail("risk_assessment_changed") : c.Temporary == true && c.ExpiryAt <= now ? MocTransition.Fail("temporary_change_expired") : null;
    }
    // The verification criteria of the plan as items C1, C2, ... so that a result names its criterion by position.
    public static RuleItem[] CriterionItems(MocContent c) => [.. c.VerificationCriteria.Select((_, i) => new RuleItem("C" + (i + 1), null, null, true, false))];

    public static MocTransition Cancel(string state, string? reason) => !RiskPolicy.Reason(reason) ? MocTransition.Fail("invalid_request") :
        state is Draft or Returned or InReview or Approved ? MocTransition.To(Cancelled) : MocTransition.Fail("invalid_state");
    // A revision opens a new draft: earlier reviews and the approval are kept as history and never carried over.
    public static MocTransition Revise(string state, string? reason) => !RiskPolicy.Reason(reason) ? MocTransition.Fail("invalid_request") :
        state is Approved or Rejected ? MocTransition.To(Draft) : MocTransition.Fail("invalid_state");

    // §15: an expired temporary change needs a new review. It is never extended or rolled back automatically.
    // An open or rejected rollback request keeps the use under review (§15); a person decides what happens on board.
    public static string CurrentUse(string state, MocContent c, bool riskCurrent, DateTimeOffset now, bool rollbackOpen = false) => state switch
    {
        RolledBack => "ROLLED_BACK",
        Approved or Implementing or Verifying or Verified or Closed when !riskCurrent || rollbackOpen || c.Temporary == true && c.ExpiryAt <= now => "REVIEW_REQUIRED",
        Approved => "APPROVED_NOT_APPLIED",
        Implementing or Verifying => "APPLIED_NOT_VERIFIED",
        Verified or Closed => "VERIFIED",
        RollbackPending or RollbackAuthorized or RollbackReported => "REVIEW_REQUIRED",
        _ => "NOT_APPROVED"
    };
}
