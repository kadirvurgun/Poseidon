namespace Poseidon.Domain;

// 61.01 §43-44: three fixed measures over ordinary reports and learning cards. They are published together or not at all. Surveys, confidential and
// anonymous reports, crew complaints and the work of one person are never a source, and no value says that a culture is good.
public static class SafetyCulturePolicy
{
    public const string ReadPermission = "incident.culture.read", RefreshPermission = "incident.culture.refresh";
    public const string Submissions = "ORDINARY_OBSERVATION_SUBMISSIONS", Published = "PUBLISHED_LEARNING_CARDS", FollowUp = "VERIFIED_LEARNING_FOLLOWUP_RATIO";
    public static readonly string[] Measures = [Submissions, Published, FollowUp];
    // The ordinary kinds of reports a company may count.
    public static readonly string[] Categories = ["OBSERVATION", "NEAR_MISS"];
    // Fewer different reporters than this could recognise each other in a number. A company may ask for more, never for fewer.
    public const int MinimumGroup = 10;
    public const string Available = "AVAILABLE", Unavailable = "UNAVAILABLE";
    public static readonly string[] States = [Available, Unavailable];

    public sealed record Counts(int Reporters, int Submissions, int Published, int FollowUpsDue, int FollowUpsVerified);
    public sealed record Values(int Submissions, int Published, decimal FollowUpPercent);
    // Null: no value at all. A small group, a missing denominator and a missing source look the same.
    public static Values? Compute(Counts c, int minimumGroup) => c.Reporters < Math.Max(MinimumGroup, minimumGroup) || c.FollowUpsDue < 1 || c.FollowUpsVerified > c.FollowUpsDue ? null
        : new(c.Submissions, c.Published, decimal.Round(c.FollowUpsVerified * 100m / c.FollowUpsDue, 1, MidpointRounding.ToEven));

    // The last calendar period that is completely over (UTC). End is the first day after it. Nobody chooses dates, so two overlapping numbers can never be compared to find a person.
    public static (DateOnly Start, DateOnly End) LastPeriod(int months, DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1); var end = first.AddMonths(-((today.Month - 1) % months));
        return (end.AddMonths(-months), end);
    }
}

// A lesson for everybody, without names and without the report it comes from (61.01 §14). Another person looks at the content, a third one at privacy.
public sealed record LearningCardContent(string Title, string Lesson, string? Change);
public static class LearningCardPolicy
{
    public const string ReadPermission = "incident.learning.read", WritePermission = "incident.learning.update", ApprovePermission = "incident.learning.approve", PublishPermission = "incident.learning.publish",
        VerifyPermission = "incident.learning.verify";
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Returned = "RETURNED", Approved = "APPROVED", Published = "PUBLISHED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Submitted, Returned, Approved, Published, Withdrawn];
    public const string Save = "SAVE", Submit = "SUBMIT", ApproveContent = "APPROVE_CONTENT", ApprovePrivacy = "APPROVE_PRIVACY", Return = "RETURN", Publish = "PUBLISH", Withdraw = "WITHDRAW",
        PlanFollowUp = "PLAN_FOLLOW_UP", VerifyFollowUp = "VERIFY_FOLLOW_UP";
    public static readonly string[] Steps = [Submit, ApproveContent, ApprovePrivacy, Return, Publish, Withdraw, PlanFollowUp, VerifyFollowUp], Actions = [Save, .. Steps];
    public const string Inconclusive = "INCONCLUSIVE";
    public static readonly string[] Results = ["EFFECTIVE", "NOT_EFFECTIVE", Inconclusive];
    public static string Permission(string action) => action switch { Save or Submit or PlanFollowUp => WritePermission, ApproveContent or ApprovePrivacy or Return => ApprovePermission, VerifyFollowUp => VerifyPermission, _ => PublishPermission };

    public sealed record CheckStep(Guid CardId, long Revision, string Action, DateOnly? Due, string? Result, DateOnly Day);
    // Every check that was planned for a day of the period counts once, as it was planned: a new plan after an unclear result and a card that was withdrawn on or
    // after that day do not take it away. Only a card withdrawn before the day leaves nothing to check.
    public static (int Due, int Verified) Checks(IEnumerable<CheckStep> steps, DateOnly start, DateOnly end)
    {
        int due = 0, verified = 0;
        foreach (var card in steps.GroupBy(s => s.CardId).Select(g => g.OrderBy(s => s.Revision).ToArray()))
            for (var i = 0; i < card.Length; i++)
            {
                if (card[i] is not { Action: PlanFollowUp, Due: { } day } || day < start || day >= end) continue;
                var after = card.Skip(i + 1).TakeWhile(s => s.Action != PlanFollowUp).ToArray(); if (after.Any(s => s.Action == Withdraw && s.Day < day)) continue;
                due++; if (after.Any(s => s.Action == VerifyFollowUp && s.Result != Inconclusive)) verified++;
            }
        return (due, verified);
    }

    // A name cannot be recognised by software; e-mail addresses and long numbers can. The privacy look of a person stays necessary.
    public static bool Personal(LearningCardContent c) => PilotFeedbackPolicy.SuspectedPersonalData(c.Title) || PilotFeedbackPolicy.SuspectedPersonalData(c.Lesson) || c.Change != null && PilotFeedbackPolicy.SuspectedPersonalData(c.Change);

    public sealed record Standing(string State, IReadOnlyCollection<Guid> Authors, Guid? ContentReviewer, Guid? PrivacyReviewer, Guid? Publisher, Guid? Planner, DateOnly? FollowUpDue, string? FollowUpResult);
    // Null: the step is allowed. Authors include everybody who saved or submitted any version, also after a return.
    public static string? Refusal(Standing s, string action, Guid actor, DateOnly today)
    {
        var author = s.Authors.Contains(actor);
        return action switch {
            Save => s.State is Draft or Returned ? null : "invalid_state",
            Submit => s.State == Draft ? null : "invalid_state",
            ApproveContent => s.State != Submitted || s.ContentReviewer != null ? "invalid_state" : author || s.PrivacyReviewer == actor ? "separation_of_duties" : null,
            ApprovePrivacy => s.State != Submitted || s.PrivacyReviewer != null ? "invalid_state" : author || s.ContentReviewer == actor ? "separation_of_duties" : null,
            Return => s.State is not (Submitted or Approved) ? "invalid_state" : author ? "separation_of_duties" : null,
            Publish => s.State != Approved ? "invalid_state" : author ? "separation_of_duties" : null,
            Withdraw => s.State == Withdrawn ? "invalid_state" : null,
            PlanFollowUp => s.State != Published || s.FollowUpDue != null && s.FollowUpResult != Inconclusive ? "invalid_state" : null,
            // A look before the agreed day, or by somebody who wrote, published or planned it, proves nothing.
            VerifyFollowUp => s.State != Published || s.FollowUpDue == null || s.FollowUpResult != null || s.FollowUpDue > today ? "invalid_state" : author || s.Publisher == actor || s.Planner == actor ? "separation_of_duties" : null,
            _ => "invalid_request"
        };
    }
    public static string Next(Standing s, string action) => action switch { Submit => Submitted, ApproveContent => s.PrivacyReviewer == null ? Submitted : Approved, ApprovePrivacy => s.ContentReviewer == null ? Submitted : Approved,
        Return => Returned, Publish => Published, Withdraw => Withdrawn, Save => Draft, _ => s.State };
}
