using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 17.01 §32; OPEN-KNOWLEDGE. Synthetic records only.
[Trait("Requirement", "OPEN-KNOWLEDGE")]
public sealed class CopilotPolicyTests
{
    private static CopilotPolicy.Record Of(string title, string text = "", int day = 1) => new(CopilotPolicy.Documents, "ControlledDocument", Guid.NewGuid(), null, title, text, new DateTimeOffset(2026, 11, day, 0, 0, 0, TimeSpan.Zero), "/app/x");

    private static readonly CopilotPolicy.Record[] Sent = [Of("First", "The pump is not ready. It was checked."), Of("Second", "The valve is closed.")];
    private static CopilotPolicy.Part Part(string text, params (int Record, string Text)[] quotes) => new(text, [.. quotes.Select(q => new CopilotPolicy.Quote(q.Record, q.Text))]);

    [Fact]
    public void A_paragraph_without_a_real_quotation_is_left_out_and_without_any_there_is_no_answer()
    {
        var (status, claims, omitted) = CopilotPolicy.Check([Part(" The valve is closed. \n", (1, " The valve is closed. "), (9, "x"), (-1, "x")), Part("Uncited.\n"), Part(" ", (0, "The pump")), Part("Invented.\n", (0, "never written")), Part("Out of range.", (7, "x"))], Sent);
        Assert.Equal((CopilotPolicy.Answer, true), (status, omitted)); var only = Assert.Single(claims); Assert.Equal("The valve is closed.", only.Text); Assert.Equal([new(1, "The valve is closed.")], only.Quotes);
        Assert.Equal((CopilotPolicy.Abstain, true), (CopilotPolicy.Check([Part("Nothing found.")], Sent).Status, CopilotPolicy.Check([Part("Nothing found.")], Sent).Omitted)); Assert.Equal((CopilotPolicy.Abstain, false), (CopilotPolicy.Check([], []).Status, CopilotPolicy.Check([], []).Omitted));
    }

    // A service cuts its text where a quotation starts, also in the middle of a sentence. Dropping one piece could turn "not ready" into "ready".
    [Fact]
    public void A_sentence_in_several_pieces_is_kept_or_left_out_as_a_whole()
    {
        var quote = (0, "The pump is not ready."); string[] shown(params CopilotPolicy.Part[] parts) => [.. CopilotPolicy.Check(parts, Sent).Claims.Select(c => c.Text)];
        Assert.Equal(["The pump is not ready, says the list."], shown(Part("The pump is "), Part("not ready", quote), Part(", says the list.")));
        Assert.Equal(["It is wrong that the pump is ready."], shown(Part("It is wrong that "), Part("the pump is ready.", quote)));
        // A second sentence without a quotation takes the whole paragraph with it, because it can limit the first one. The next line stands on its own.
        Assert.Equal(["The valve is closed."], shown(Part("The pump is ready.", quote), Part(" This is only true for tests.\n"), Part("The valve is closed.", (1, "The valve is closed."))));
        Assert.Empty(shown(Part("Unless it was repaired, "), Part("the pump is out of order"), Part(". "), Part("The valve is closed.", (1, "The valve is closed."))));
        Assert.Empty(shown(Part(new string('a', CopilotPolicy.MaxClaim + 1), quote)));
    }

    [Fact]
    public void An_answer_loses_what_rests_on_a_record_that_is_gone_or_says_something_else_now()
    {
        var answer = CopilotPolicy.Check([Part("The pump is not ready.\n", (0, "The pump is not ready.")), Part("Both say so.", (0, "It was checked."), (1, "The valve is closed."))], Sent); Assert.Equal(2, answer.Claims.Length);
        Assert.Equal(answer, CopilotPolicy.StillTrue(answer, Sent, Sent)); var one = CopilotPolicy.StillTrue(answer, Sent, [Sent[0]]); Assert.Equal(("The pump is not ready.", true, CopilotPolicy.Answer), (Assert.Single(one.Claims).Text, one.Omitted, one.Status));
        var changed = CopilotPolicy.StillTrue(answer, Sent, [Sent[0] with { Text = "The pump is ready." }, Sent[1]]); Assert.Equal((CopilotPolicy.Abstain, true), (changed.Status, changed.Omitted)); Assert.Empty(changed.Claims);
        // The same words in another record are no source.
        Assert.Empty(CopilotPolicy.StillTrue(answer, Sent, [Sent[0] with { Id = Guid.NewGuid() }]).Claims);
    }

    [Fact]
    public void A_cut_never_halves_a_character()
    {
        Assert.Equal("ab", CopilotPolicy.Cut("ab\U0001F6A2c", 3)); Assert.Equal("ab\U0001F6A2", CopilotPolicy.Cut("ab\U0001F6A2c", 4)); Assert.Equal("ab", CopilotPolicy.Cut("ab", 2));
    }

    [Fact]
    public void Only_matching_records_are_sent_when_there_are_any_and_the_number_is_limited()
    {
        var old = Of("Bunker checklist", day: 1); var other = Of("Anchor plan", day: 9); Assert.Equal([old], CopilotPolicy.Rank([other, old], "Where is the BUNKER checklist?"));
        Assert.Equal([other, old], CopilotPolicy.Rank([old, other], "zzz")); Assert.Equal(CopilotPolicy.MaxRecords, CopilotPolicy.Rank(Enumerable.Range(0, 60).Select(i => Of("R" + i)), "x").Length); Assert.Empty(CopilotPolicy.Words("a ? ;"));
    }

    [Fact]
    public void No_group_holds_health_crew_safety_report_or_security_records() => Assert.Equal(["DOCUMENTS", "CERTIFICATES", "MAINTENANCE", "VOYAGES", "CARGO", "LEARNING"], CopilotPolicy.Groups);
}
