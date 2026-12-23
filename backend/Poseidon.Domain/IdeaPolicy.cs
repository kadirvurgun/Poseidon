using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// Employee improvement ideas (v6 coverage matrix IDEA-01..07, PO UAT 05.12.2026 U-01; 05.01 paragraph:318 "crew improvement suggestion" is a
// controlled input that never changes a published record by itself). The sources name no scoring scale, no criteria and no anonymity rule:
// the criteria and whether a name may be hidden are the company's IDEA_EVALUATION_METHOD rule. Accepting, rejecting or deferring is a
// human decision of a person who neither wrote nor sent the idea. No score is summed into a decision and nothing is decided by the system.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaContent(string? Title, string? Area, string? Problem, string? Proposal, string? ExpectedBenefit, bool Anonymous)
{ public override string ToString() => nameof(IdeaContent); }
// Estimated and realised benefit in one unit. A value nobody measured stays null ("not measured"), never zero.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaBenefit(string? Unit, decimal? Estimated, decimal? Realised, DateOnly? MeasuredOn, string? Note)
{
    public static readonly IdeaBenefit Empty = new(null, null, null, null, null);
    public override string ToString() => nameof(IdeaBenefit);
}
// One human score per criterion of the approved company method, in its order.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdeaScore([property: JsonRequired] string Key, [property: JsonRequired] int Score)
{ public override string ToString() => nameof(IdeaScore); }
public sealed record IdeaStep(string? ToState, string? Failure, string[] Missing)
{
    internal static IdeaStep To(string state) => new(state, null, []);
    internal static IdeaStep No(string failure, params string[] missing) => new(null, failure, missing);
}

public static class IdeaPolicy
{
    public const string SourceVersion = "v6:IDEA-01..07;05.01:paragraph318;57.01:paragraph94";
    public const string SubmitPermission = "improvement.idea.submit", DecidePermission = "improvement.idea.decide", BenefitPermission = "improvement.benefit.write";
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Accepted = "ACCEPTED", Rejected = "REJECTED", Deferred = "DEFERRED", Implemented = "IMPLEMENTED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Submitted, Accepted, Rejected, Deferred, Implemented, Withdrawn];
    public static readonly string[] Areas = ["SAFETY", "OPERATIONS", "TECHNICAL", "ENVIRONMENT", "CREW_WELFARE", "COST", "OTHER"];
    public static readonly string[] Units = ["HOURS", "MONEY", "LITRES", "KWH", "KG_CO2", "EVENTS", "PERCENT", "OTHER"];
    public const string Accept = "ACCEPT", Reject = "REJECT", Defer = "DEFER";
    public static readonly string[] Decisions = [Accept, Reject, Defer];
    public static readonly string[] ReasonCodes = ["CREATE", "EDIT", "SUBMIT", .. Decisions, "BENEFIT", "IMPLEMENT", "WITHDRAW"];
    // The company rule names the criteria; the scale of one score is fixed so that two evaluators read it the same way.
    public const int MinScore = 1, MaxScore = 5, MaxCriteria = 20;
    public const string Anonymous = "ANONYMOUS_SUBMISSION";
    public static readonly string[] Covered = [Anonymous];

    private static bool Optional(string? value, int max) => value == null || RecommendationPolicy.Text(value, 1, max);
    public static bool Valid(IdeaContent? c) => c != null && Optional(c.Title, 200) && (c.Area == null || Areas.Contains(c.Area)) && Optional(c.Problem, 4000) && Optional(c.Proposal, 4000) && Optional(c.ExpectedBenefit, 1000);
    public static bool Valid(IdeaBenefit? b) => b != null && (b.Unit == null || Units.Contains(b.Unit)) && Optional(b.Note, 1000) &&
        (b.Estimated == null || b.Estimated is >= 0 and <= 1_000_000_000m) && (b.Realised == null || b.Realised is >= 0 and <= 1_000_000_000m) && (b.Realised == null) == (b.MeasuredOn == null);
    // POL-DEFAULT-01: a draft may be incomplete; sending needs every field. Anonymity needs the company to allow it.
    public static string[] Missing(IdeaContent c, bool anonymityAllowed) => [.. new (string Name, bool Absent)[] {
        ("title", c.Title == null), ("area", c.Area == null), ("problem", c.Problem == null), ("proposal", c.Proposal == null), ("anonymous_not_allowed", c.Anonymous && !anonymityAllowed) }
        .Where(x => x.Absent).Select(x => x.Name)];
    // What a benefit entry still lacks before it can be compared: a unit and the estimate; the realised value may stay unmeasured.
    public static string[] BenefitMissing(IdeaBenefit b) => [.. new (string Name, bool Absent)[] { ("unit", b.Unit == null), ("estimated", b.Estimated == null) }.Where(x => x.Absent).Select(x => x.Name)];

    public static IdeaStep Edit(string state) => state == Draft ? IdeaStep.To(Draft) : IdeaStep.No("invalid_state");
    public static IdeaStep Submit(string state, string[] missing) => state != Draft ? IdeaStep.No("invalid_state") : missing.Length > 0 ? IdeaStep.No("idea_incomplete", missing) : IdeaStep.To(Submitted);
    // A person who wrote or sent the idea never evaluates it. Every criterion of the approved method gets one human score; without an approved
    // method there is nothing to score against and the evaluation stays closed (UNKNOWN is never read as "accepted").
    public static IdeaStep Evaluate(string state, string? decision, string? reason, Guid actor, Guid[] authors, string[]? criteria, IdeaScore[]? scores)
    {
        if (decision == null || !Decisions.Contains(decision) || !RecommendationPolicy.Reason(reason)) return IdeaStep.No("invalid_request");
        if (state is not (Submitted or Deferred)) return IdeaStep.No("invalid_state");
        if (actor == Guid.Empty || authors.Contains(actor)) return IdeaStep.No("separation_of_duties");
        if (criteria == null || criteria.Length == 0) return IdeaStep.No("idea_method_unconfigured");
        if (scores == null || scores.Length != criteria.Length || scores.Select(s => s?.Key).Distinct().Count() != scores.Length || scores.Any(s => s == null || !criteria.Contains(s.Key) || s.Score is < MinScore or > MaxScore))
            return IdeaStep.No("idea_incomplete", "scores");
        return IdeaStep.To(decision switch { Accept => Accepted, Reject => Rejected, _ => Deferred });
    }
    // The submitter writes an estimate while the idea is a draft; after acceptance a person with the benefit right records the measured value.
    public static IdeaStep Benefit(string state, bool owner, bool measurer, IdeaBenefit before, IdeaBenefit after)
    {
        if (state is Draft && owner) return after.Realised == null ? IdeaStep.To(Draft) : IdeaStep.No("invalid_request");
        if (state is Accepted or Implemented && measurer) return before.Unit != null && after.Unit != before.Unit && before.Realised != null ? IdeaStep.No("idea_unit_changed") : IdeaStep.To(state);
        return state is Draft or Accepted or Implemented ? IdeaStep.No("permission_denied") : IdeaStep.No("invalid_state");
    }
    public static IdeaStep Implement(string state, string? reason, Guid actor, Guid[] authors) => !RecommendationPolicy.Reason(reason) ? IdeaStep.No("invalid_request") : state != Accepted ? IdeaStep.No("invalid_state")
        : authors.Contains(actor) ? IdeaStep.No("separation_of_duties") : IdeaStep.To(Implemented);
    public static IdeaStep Withdraw(string state, string? reason) => !RecommendationPolicy.Reason(reason) ? IdeaStep.No("invalid_request") : state is Draft or Submitted or Deferred ? IdeaStep.To(Withdrawn) : IdeaStep.No("invalid_state");
    // An accepted or implemented idea may be proposed for recognition (57.01 IMPROVEMENT); the nomination is its own human step there.
    public static bool Recognisable(string state) => state is Accepted or Implemented;
    // Who sees the name of the person who sent the idea: always that person; others only when the idea is not anonymous.
    public static bool NameVisible(bool anonymous, Guid actor, Guid submitter) => !anonymous || actor == submitter;
}
