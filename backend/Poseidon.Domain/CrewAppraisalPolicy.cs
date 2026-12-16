using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-11 B, crew performance appraisal (03.01 row 144). The result is a record for people to read: it never changes eligibility, an assignment or pay, and no
// person is hired, promoted or refused by it (52.01 paragraph:439, 57.01 paragraph:14). A question without a rating is "not rated", never zero.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalScaleStep([property: JsonRequired] int Value, string? Label);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalSection([property: JsonRequired] string Code, string? Title);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalQuestion([property: JsonRequired] string Code, [property: JsonRequired] string Section, string? Text, [property: JsonRequired] bool Required);
// AllRanks true, or the ranks the template is for. Overall AVERAGE: the plain mean of the ratings; NONE: the company wants no overall result.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalTemplateContent(string? Title, string? Basis, [property: JsonRequired] AppraisalScaleStep[] Scale, [property: JsonRequired] AppraisalSection[] Sections,
    [property: JsonRequired] AppraisalQuestion[] Questions, [property: JsonRequired] bool AllRanks, [property: JsonRequired] string[] Ranks, [property: JsonRequired] string Overall);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalAnswer([property: JsonRequired] string Question, int? Rating, string? Remark, string? NotRatedReason) { public override string ToString() => nameof(AppraisalAnswer); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalTrainingNeed([property: JsonRequired] Guid Id, string? Title) { public override string ToString() => nameof(AppraisalTrainingNeed); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AppraisalContent([property: JsonRequired] AppraisalAnswer[] Answers, [property: JsonRequired] AppraisalTrainingNeed[] TrainingNeeds, string? Summary)
{
    public static readonly AppraisalContent Empty = new([], [], null);
    public override string ToString() => nameof(AppraisalContent);
}
public sealed record AppraisalOverall(string State, decimal? Value) { public override string ToString() => nameof(AppraisalOverall); }
public sealed record AppraisalStep(string From, string Action, string To, string Right, bool Reason = false);
// Who already acted on an appraisal, with every person their accounts are or were linked to. Witness: the person who saw the paper being signed.
public sealed record AppraisalPeople(Guid Person, Guid Appraiser, IReadOnlyCollection<Guid> AppraiserPersons, Guid? Recorder, IReadOnlyCollection<Guid> RecorderPersons, Guid? Witness,
    // Every account that created, saved or showed the appraisal, also before a reassignment, and the persons behind these accounts.
    IReadOnlyCollection<Guid> Authors, IReadOnlyCollection<Guid> AuthorPersons);

public static class CrewAppraisalPolicy
{
    // Read: the authorized HR staff. Write: the appraiser, who sees the own appraisals only. Witness: records a paper acknowledgement without seeing a rating.
    public const string ReadPermission = "crew.appraisal.read", WritePermission = "crew.appraisal.write", ReviewPermission = "crew.appraisal.review", WitnessPermission = "crew.appraisal.witness",
        TemplateWritePermission = "crew.appraisal.template.write", TemplateApprovePermission = "crew.appraisal.template.approve";
    public static readonly string[] Permissions = [ReadPermission, WritePermission, ReviewPermission, WitnessPermission, TemplateWritePermission, TemplateApprovePermission];

    // ---- Template: a company setting that a second person approves.
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Approved = "APPROVED", Superseded = "SUPERSEDED", Withdrawn = "WITHDRAWN", Author = "AUTHOR", Approver = "APPROVER";
    public static readonly string[] TemplateStates = [Draft, Submitted, Approved, Superseded, Withdrawn], TemplateActions = ["CREATE", "SAVE", "SUBMIT", "RETURN", "APPROVE", "SUPERSEDE", "WITHDRAW"], Overalls = ["NONE", "AVERAGE"];
    public static readonly AppraisalStep[] TemplateSteps = [new(Draft, "SUBMIT", Submitted, Author), new(Draft, "WITHDRAW", Withdrawn, Author, true), new(Submitted, "RETURN", Draft, Approver, true), new(Submitted, "APPROVE", Approved, Approver, true),
        new(Approved, "WITHDRAW", Withdrawn, Approver, true)];
    public static AppraisalStep? TemplateStep(string state, string action) => TemplateSteps.SingleOrDefault(s => s.From == state && s.Action == action);
    public const int MaxScale = 10, MaxSections = 20, MaxQuestions = 100, MaxRanks = 100, MaxNeeds = 20;

    private static bool Short(string? value) => value == null || RiskPolicy.TextShort(value);
    private static bool Text(string? value) => value == null || SafetyEventPolicy.Text(value, 1, 4000);
    private static bool Key(string? value) => value is { Length: >= 1 and <= 20 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
    private static bool Unique<T>(IEnumerable<T> values) { var all = values.ToArray(); return all.Distinct().Count() == all.Length; }

    public static bool ValidTemplate(AppraisalTemplateContent? c) => c is { Scale: not null, Sections: not null, Questions: not null, Ranks: not null } && Short(c.Title) && Text(c.Basis) && Overalls.Contains(c.Overall) &&
        c.Scale.Length <= MaxScale && c.Scale.All(s => s != null && s.Value is >= 0 and <= 100 && Short(s.Label)) && Unique(c.Scale.Select(s => s.Value)) &&
        c.Sections.Length <= MaxSections && c.Sections.All(s => s != null && Key(s.Code) && Short(s.Title)) && Unique(c.Sections.Select(s => s.Code)) &&
        c.Questions.Length <= MaxQuestions && c.Questions.All(q => q != null && Key(q.Code) && Text(q.Text) && c.Sections.Any(s => s.Code == q.Section)) && Unique(c.Questions.Select(q => q.Code)) &&
        c.Ranks.Length <= MaxRanks && c.Ranks.All(r => RiskPolicy.TextShort(r)) && Unique(c.Ranks.Select(Rank)) && !(c.AllRanks && c.Ranks.Length > 0);

    public static string[] MissingTemplate(AppraisalTemplateContent c)
    {
        var missing = new List<string>(); void Need(bool there, string field) { if (!there) missing.Add(field); }
        Need(c.Title != null, "title"); Need(c.Basis != null, "basis"); Need(c.Scale.Length >= 2 && c.Scale.All(s => s.Label != null), "scale");
        Need(c.Sections.Length > 0 && c.Sections.All(s => s.Title != null), "sections"); Need(c.Questions.Length > 0 && c.Questions.All(q => q.Text != null), "questions"); Need(c.AllRanks || c.Ranks.Length > 0, "ranks");
        return [.. missing];
    }
    private static string Rank(string value) => value.Trim().ToUpperInvariant();
    // An unknown rank is covered only by a template for every rank.
    public static bool Covers(AppraisalTemplateContent c, string? rank) => c.AllRanks || !string.IsNullOrWhiteSpace(rank) && c.Ranks.Any(r => Rank(r) == Rank(rank));

    // ---- Appraisal: the appraiser rates, the person sees it and acknowledges, a reviewer ashore closes it.
    public const string Shared = "SHARED", Acknowledged = "ACKNOWLEDGED", Closed = "CLOSED", Appraiser = "APPRAISER", Person = "PERSON", Witness = "WITNESS", Reviewer = "REVIEWER";
    // SELF: with the own account. PAPER: signed on paper, recorded by somebody else. REFUSED: the person saw it and did not sign. None of them means agreement.
    public const string Self = "SELF", Paper = "PAPER", Refused = "REFUSED";
    public static readonly string[] States = [Draft, Shared, Acknowledged, Closed, Withdrawn], Reasons = ["END_OF_CONTRACT", "PERIODIC", "PROMOTION"], Acknowledgements = [Self, Paper, Refused],
        Actions = ["CREATE", "SAVE", "SHARE", "ACKNOWLEDGE", "RECORD_PAPER", "RETURN", "CLOSE", "WITHDRAW", "REASSIGN", "DISCARD", "ADDENDUM"];
    public static readonly AppraisalStep[] Steps = [new(Draft, "SHARE", Shared, Appraiser), new(Draft, "WITHDRAW", Withdrawn, Appraiser, true), new(Shared, "ACKNOWLEDGE", Acknowledged, Person), new(Shared, "RECORD_PAPER", Acknowledged, Witness),
        new(Acknowledged, "RETURN", Draft, Reviewer, true), new(Acknowledged, "CLOSE", Closed, Reviewer),
        // A draft whose appraiser can no longer act: the reviewer gives it to another appraiser or ends it.
        new(Draft, "REASSIGN", Draft, Reviewer, true), new(Draft, "DISCARD", Withdrawn, Reviewer, true),
        // The own words of the person beside a paper, an earlier acknowledgement or a closed appraisal. The state does not change.
        new(Acknowledged, "ADDENDUM", Acknowledged, Person), new(Closed, "ADDENDUM", Closed, Person)];
    public static bool Orphaned(string action) => action is "REASSIGN" or "DISCARD";
    public static AppraisalStep? Step(string state, string action) => Steps.SingleOrDefault(s => s.From == state && s.Action == action);

    public static bool Valid(AppraisalContent? c, AppraisalTemplateContent t) => c is { Answers: not null, TrainingNeeds: not null } && Text(c.Summary) && Unique(c.Answers.Select(a => a?.Question)) &&
        c.Answers.All(a => a != null && t.Questions.Any(q => q.Code == a.Question) && (a.Rating == null || t.Scale.Any(s => s.Value == a.Rating)) && Text(a.Remark) && Short(a.NotRatedReason) && (a.Rating == null || a.NotRatedReason == null)) &&
        c.TrainingNeeds.Length <= MaxNeeds && c.TrainingNeeds.All(n => n != null && n.Id != Guid.Empty && Short(n.Title)) && Unique(c.TrainingNeeds.Select(n => n.Id));

    // Every required question has a rating, or a reason why there is none.
    public static string[] Missing(AppraisalContent c, AppraisalTemplateContent t, DateOnly to, DateOnly today)
    {
        var missing = new List<string>(); if (to > today) missing.Add("period_not_over");
        if (t.Questions.Any(q => q.Required && c.Answers.SingleOrDefault(a => a.Question == q.Code) is null or { Rating: null, NotRatedReason: null })) missing.Add("answers");
        if (c.TrainingNeeds.Any(n => n.Title == null)) missing.Add("training_needs");
        return [.. missing];
    }

    // WITHHELD: a required question is not rated, so a figure would say more than is known.
    public static AppraisalOverall Overall(AppraisalContent c, AppraisalTemplateContent t)
    {
        if (t.Overall != "AVERAGE") return new("NOT_USED", null);
        var rated = c.Answers.Where(a => a.Rating != null).ToArray();
        return rated.Length == 0 || t.Questions.Any(q => q.Required && rated.All(a => a.Question != q.Code)) ? new("WITHHELD", null) : new("SHOWN", Math.Round((decimal)rated.Average(a => a.Rating!.Value), 2, MidpointRounding.AwayFromZero));
    }

    // Nobody appraises, witnesses or reviews the own person, and the appraiser does neither of the other steps. persons: everybody the account is linked to now or was before.
    // A second account of the same person is the same person.
    public static string? Take(AppraisalStep step, string? reason, Guid actor, IReadOnlyCollection<Guid> persons, AppraisalPeople others)
    {
        if (step.Reason && !RiskPolicy.Reason(reason)) return "invalid_reason";
        if (step.Right == Person) return persons.Contains(others.Person) && actor != others.Appraiser ? null : "permission_denied";
        if (step.Right == Appraiser && actor != others.Appraiser) return "permission_denied";
        // Without a link nobody can tell whether the account belongs to the appraised person.
        if (persons.Count == 0) return "person_link_required";
        bool Same(Guid? account, IReadOnlyCollection<Guid> linked) => actor == account || persons.Any(linked.Contains);
        return persons.Contains(others.Person) || step.Right != Appraiser && Same(others.Appraiser, others.AppraiserPersons) ||
            step.Right == Reviewer && (Same(others.Recorder, others.RecorderPersons) || others.Witness is { } witness && persons.Contains(witness) ||
                !Orphaned(step.Action) && (others.Authors.Contains(actor) || persons.Any(others.AuthorPersons.Contains))) ? "separation_of_duties" : null;
    }
}
