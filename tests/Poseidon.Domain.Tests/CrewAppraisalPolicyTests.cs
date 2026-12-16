using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-11 B. FICTIONAL content and synthetic people only.
[Trait("Requirement", "NP-11")]
public sealed class CrewAppraisalPolicyTests
{
    private static readonly AppraisalTemplateContent Template = new("FICTIONAL", "FICTIONAL basis", [new(1, "low"), new(2, "mid"), new(3, "high")], [new("W", "Work")], [new("Q1", "W", "First", true), new("Q2", "W", "Second", true), new("Q3", "W", "Third", false)], false, ["Chief Officer"], "AVERAGE");
    private static readonly DateOnly To = new(2026, 6, 30);
    private static AppraisalContent Content(params AppraisalAnswer[] answers) => new(answers, [], null);

    [Fact]
    public void A_template_is_complete_before_it_is_submitted()
    {
        Assert.True(CrewAppraisalPolicy.ValidTemplate(Template)); Assert.Empty(CrewAppraisalPolicy.MissingTemplate(Template));
        var empty = new AppraisalTemplateContent(null, null, [], [], [], false, [], "NONE"); Assert.True(CrewAppraisalPolicy.ValidTemplate(empty));
        Assert.Equal(["title", "basis", "scale", "sections", "questions", "ranks"], CrewAppraisalPolicy.MissingTemplate(empty));
        Assert.False(CrewAppraisalPolicy.ValidTemplate(null)); Assert.False(CrewAppraisalPolicy.ValidTemplate(Template with { Scale = [new(1, "a"), new(1, "b")] })); Assert.False(CrewAppraisalPolicy.ValidTemplate(Template with { Questions = [new("Q1", "OTHER", "x", true)] }));
        Assert.False(CrewAppraisalPolicy.ValidTemplate(Template with { AllRanks = true })); Assert.False(CrewAppraisalPolicy.ValidTemplate(Template with { Overall = "BEST" })); Assert.False(CrewAppraisalPolicy.ValidTemplate(Template with { Ranks = ["Master", " master "] }));
    }

    [Theory]
    [InlineData("chief officer ", true)]
    [InlineData("Master", false)]
    [InlineData(null, false)]
    public void An_unknown_rank_is_covered_only_by_a_template_for_every_rank(string? rank, bool covered)
    { Assert.Equal(covered, CrewAppraisalPolicy.Covers(Template, rank)); Assert.True(CrewAppraisalPolicy.Covers(Template with { AllRanks = true, Ranks = [] }, rank)); }

    [Fact]
    public void A_question_without_a_rating_is_not_rated_and_never_zero()
    {
        var rated = Content(new("Q1", 2, null, null), new("Q2", 3, "FICTIONAL remark", null)); Assert.Equal(new("SHOWN", 2.5m), CrewAppraisalPolicy.Overall(rated, Template));
        // The optional question is left out of the mean, it does not lower it.
        Assert.Equal(new("SHOWN", 2m), CrewAppraisalPolicy.Overall(rated with { Answers = [.. rated.Answers, new("Q3", 1, null, null)] }, Template));
        var open = Content(new("Q1", 2, null, null), new("Q2", null, null, "FICTIONAL not observed")); Assert.Equal(new("WITHHELD", null), CrewAppraisalPolicy.Overall(open, Template)); Assert.Equal(new("WITHHELD", null), CrewAppraisalPolicy.Overall(Content(), Template));
        Assert.Equal(new("NOT_USED", null), CrewAppraisalPolicy.Overall(rated, Template with { Overall = "NONE" }));
        // A reason may stand in the place of a rating, silence may not.
        Assert.Empty(CrewAppraisalPolicy.Missing(open, Template, To, To)); Assert.Equal(["answers"], CrewAppraisalPolicy.Missing(Content(new AppraisalAnswer("Q1", 2, null, null)), Template, To, To));
        Assert.Equal(["period_not_over", "answers", "training_needs"], CrewAppraisalPolicy.Missing(Content() with { TrainingNeeds = [new(Guid.NewGuid(), null)] }, Template, To, To.AddDays(-1)));
    }

    [Fact]
    public void Only_values_of_the_scale_and_questions_of_the_template_are_accepted()
    {
        Assert.True(CrewAppraisalPolicy.Valid(AppraisalContent.Empty, Template)); Assert.False(CrewAppraisalPolicy.Valid(null, Template));
        foreach (var bad in new AppraisalAnswer[] { new("Q1", 0, null, null), new("Q1", 4, null, null), new("Q9", 1, null, null), new("Q1", 1, null, "both") }) Assert.False(CrewAppraisalPolicy.Valid(Content(bad), Template));
        Assert.False(CrewAppraisalPolicy.Valid(Content(new("Q1", 1, null, null), new("Q1", 2, null, null)), Template)); var id = Guid.NewGuid(); Assert.False(CrewAppraisalPolicy.Valid(Content() with { TrainingNeeds = [new(id, "a"), new(id, "b")] }, Template));
    }

    [Fact]
    public void Nobody_appraises_witnesses_or_reviews_the_own_person_and_an_unlinked_account_is_not_trusted()
    {
        Guid person = Guid.NewGuid(), appraiser = Guid.NewGuid(), other = Guid.NewGuid(), recorder = Guid.NewGuid(); Guid[] stranger = [Guid.NewGuid()], writer = [Guid.NewGuid()], clerk = [Guid.NewGuid()]; Guid witness = Guid.NewGuid(), author = Guid.NewGuid(), authorPerson = Guid.NewGuid(); const string why = "FICTIONAL reason text";
        string? Take(string state, string action, Guid actor, Guid[] persons, string? reason = why) => CrewAppraisalPolicy.Take(CrewAppraisalPolicy.Step(state, action)!, reason, actor, persons, new(person, appraiser, writer, recorder, clerk, witness, [author], [authorPerson]));
        Assert.Null(Take("DRAFT", "SHARE", appraiser, stranger)); Assert.Equal("permission_denied", Take("DRAFT", "SHARE", other, stranger)); Assert.Equal("separation_of_duties", Take("DRAFT", "SHARE", appraiser, [person])); Assert.Equal("person_link_required", Take("DRAFT", "SHARE", appraiser, []));
        Assert.Null(Take("SHARED", "ACKNOWLEDGE", other, [person])); Assert.Equal("permission_denied", Take("SHARED", "ACKNOWLEDGE", other, stranger));
        Assert.Null(Take("SHARED", "RECORD_PAPER", recorder, stranger)); Assert.Equal("separation_of_duties", Take("SHARED", "RECORD_PAPER", appraiser, stranger)); Assert.Equal("separation_of_duties", Take("SHARED", "RECORD_PAPER", other, [person]));
        Assert.Null(Take("ACKNOWLEDGED", "CLOSE", other, stranger)); foreach (var (actor, persons) in new[] { (appraiser, stranger), (recorder, stranger), (other, new[] { person }) }) Assert.Equal("separation_of_duties", Take("ACKNOWLEDGED", "CLOSE", actor, persons));
        Assert.Equal("person_link_required", Take("ACKNOWLEDGED", "CLOSE", other, [])); Assert.Equal("invalid_reason", Take("ACKNOWLEDGED", "RETURN", other, stranger, null));
        // A second account of the appraiser, of the recorder or of the witness is the same person.
        Assert.Equal("separation_of_duties", Take("SHARED", "RECORD_PAPER", other, writer)); foreach (var same in new[] { writer, clerk, [witness] }) foreach (var action in new[] { "CLOSE", "RETURN" }) Assert.Equal("separation_of_duties", Take("ACKNOWLEDGED", action, other, same));
        // Who wrote an earlier text does not review it either, with this account or another one of the same person.
        foreach (var action in new[] { "CLOSE", "RETURN" }) { Assert.Equal("separation_of_duties", Take("ACKNOWLEDGED", action, author, stranger)); Assert.Equal("separation_of_duties", Take("ACKNOWLEDGED", action, other, [authorPerson])); Assert.Null(Take("ACKNOWLEDGED", action, other, stranger)); }
        // A draft without an appraiser goes on only through somebody else, with a reason; the person adds own words at any time after the appraisal was shown.
        foreach (var action in new[] { "REASSIGN", "DISCARD" }) { Assert.Null(Take("DRAFT", action, other, stranger)); Assert.Equal("invalid_reason", Take("DRAFT", action, other, stranger, null)); Assert.Equal("separation_of_duties", Take("DRAFT", action, other, [person])); Assert.Equal("separation_of_duties", Take("DRAFT", action, other, writer)); }
        foreach (var state in new[] { "ACKNOWLEDGED", "CLOSED" }) { Assert.Null(Take(state, "ADDENDUM", other, [person])); Assert.Equal("permission_denied", Take(state, "ADDENDUM", other, stranger)); }
        // Nothing is closed before the person saw it, and nothing leaves the closed state.
        Assert.Null(CrewAppraisalPolicy.Step("SHARED", "CLOSE")); Assert.DoesNotContain(CrewAppraisalPolicy.Steps, s => s.From is "CLOSED" or "WITHDRAWN" && s.To != s.From);
    }

    [Fact]
    public void The_text_of_a_record_never_holds_personal_content()
    {
        var content = Content(new AppraisalAnswer("Q1", 1, "SECRET-REMARK", null)) with { Summary = "SECRET-SUMMARY", TrainingNeeds = [new(Guid.NewGuid(), "SECRET-NEED")] };
        Assert.DoesNotContain("SECRET", $"{content} {content.Answers[0]} {content.TrainingNeeds[0]} {CrewAppraisalPolicy.Overall(content, Template)}", StringComparison.Ordinal);
        Assert.True(MembershipRoleBundles.IsDecisionAuthority(CrewAppraisalPolicy.ReviewPermission)); Assert.True(MembershipRoleBundles.IsDecisionAuthority(CrewAppraisalPolicy.TemplateApprovePermission));
        // Personal data of people: no standard role brings a right to it, every one is given on purpose.
        Assert.DoesNotContain(MembershipRoleBundles.All.SelectMany(b => b.Permissions), CrewAppraisalPolicy.Permissions.Contains);
    }
}
