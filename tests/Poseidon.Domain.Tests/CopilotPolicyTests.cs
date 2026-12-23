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

    private static void Refused((string Status, CopilotPolicy.Claim[] Claims, bool Omitted) answer, bool omitted = true) { Assert.Equal((CopilotPolicy.Abstain, omitted), (answer.Status, answer.Omitted)); Assert.Empty(answer.Claims); }

    [Fact]
    public void An_answer_needs_a_real_quotation_for_every_part()
    {
        var valve = Part(" The valve is closed. \n", (1, " The valve is closed. "), (9, "x"), (-1, "x"));
        var (status, claims, omitted) = CopilotPolicy.Check([valve, Part(" "), Part(" ", (0, "The pump"))], Sent);
        Assert.Equal((CopilotPolicy.Answer, false), (status, omitted)); var only = Assert.Single(claims); Assert.Equal("The valve is closed.", only.Text); Assert.Equal([new(1, "The valve is closed.")], only.Quotes);
        foreach (var bad in new[] { Part("Uncited."), Part("Invented.", (0, "never written")), Part("Out of range.", (7, "x")) }) { Refused(CopilotPolicy.Check([valve, bad], Sent)); Refused(CopilotPolicy.Check([Part(bad.Text + "\n", [.. bad.Quotes.Select(q => (q.Record, q.Text))]), valve], Sent)); Refused(CopilotPolicy.Check([bad], Sent), omitted: false); }
        Refused(CopilotPolicy.Check([], []), omitted: false); Refused(CopilotPolicy.Check([.. Enumerable.Repeat(valve, CopilotPolicy.MaxClaims + 1)], Sent));
    }

    // Without the line that has no source the rest would say the opposite.
    [Fact]
    public void A_line_without_a_source_never_leaves_its_neighbours_behind()
    {
        CopilotPolicy.Record[] iopp = [Of("IOPP", "title: IOPP\ndue date: 2027-01-01")]; var valid = (0, "due date: 2027-01-01");
        Refused(CopilotPolicy.Check([Part("These certificates are NOT confirmed as valid:\n"), Part("- IOPP, valid until 2027-01-01", valid)], iopp));
        Refused(CopilotPolicy.Check([Part("IOPP is valid until 2027-01-01.", valid), Part("\nHowever, this record was withdrawn.")], iopp));
        Refused(CopilotPolicy.Check([Part("IOPP is valid until 2027-01-01.", valid), Part(" However, this record was withdrawn.")], iopp));
    }

    // A service cuts its text where a quotation starts, also in the middle of a sentence. Dropping one piece could turn "not ready" into "ready".
    [Fact]
    public void A_sentence_in_several_pieces_is_kept_as_a_whole()
    {
        var quote = (0, "The pump is not ready."); string[] shown(params CopilotPolicy.Part[] parts) => [.. CopilotPolicy.Check(parts, Sent).Claims.Select(c => c.Text)];
        Assert.Equal(["The pump is not ready, says the list."], shown(Part("The pump is "), Part("not ready", quote), Part(", says the list.")));
        Assert.Equal(["It is wrong that the pump is ready."], shown(Part("It is wrong that "), Part("the pump is ready.", quote)));
        Assert.Empty(shown(Part("Unless it was repaired, "), Part("the pump is out of order"), Part(". "), Part("The valve is closed.", (1, "The valve is closed."))));
        Assert.Empty(shown(Part(new string('a', CopilotPolicy.MaxClaim + 1), quote)));
    }

    [Fact]
    public void The_number_of_a_list_entry_needs_no_source_of_its_own()
    {
        var pump = (0, "The pump is not ready."); var valve = (1, "The valve is closed.");
        Assert.Equal(["The pump is not ready.", "The valve is closed."], CopilotPolicy.Check([Part("1. "), Part("The pump is not ready.", pump), Part("\n2. "), Part("The valve is closed.", valve)], Sent).Claims.Select(c => c.Text));
        // A number that is not the next one of the list can be an answer to "how many".
        foreach (var number in new[] { "12. ", "0. ", "2. ", "01. " }) Refused(CopilotPolicy.Check([Part(number), Part("The pump is not ready.", pump)], Sent));
        // A number alone is a statement, and a number inside a line or a year is one too.
        Refused(CopilotPolicy.Check([Part("3.\n"), Part("The valve is closed.", valve)], Sent)); Refused(CopilotPolicy.Check([Part("The valve is closed.", valve), Part(" 3. "), Part("The pump is not ready.", pump)], Sent));
        Refused(CopilotPolicy.Check([Part("2027. "), Part("The valve is closed.", valve)], Sent)); Refused(CopilotPolicy.Check([Part("1. "), Part("Uncited.\n"), Part("The valve is closed.", valve)], Sent));
    }

    [Fact]
    public void An_answer_is_gone_when_a_record_it_rests_on_is_gone_or_changed_in_any_part()
    {
        var answer = CopilotPolicy.Check([Part("The pump is not ready.\n", (0, "The pump is not ready.")), Part("The valve is closed.", (1, "The valve is closed."))], Sent); Assert.Equal(2, answer.Claims.Length);
        Assert.Equal(answer, CopilotPolicy.StillTrue(answer, Sent, [.. Sent, Of("Third")])); Refused(CopilotPolicy.StillTrue(answer, Sent, [Sent[0]]));
        // The quoted words still stand there, but the record says something else in another place.
        Refused(CopilotPolicy.StillTrue(answer, Sent, [Sent[0], Sent[1] with { Text = Sent[1].Text + "\nstate: WITHDRAWN" }])); Refused(CopilotPolicy.StillTrue(answer, Sent, [Sent[0], Sent[1] with { Title = "Second, withdrawn" }]));
        // The same words in another record are no source. A record that was sent but not used may change.
        Refused(CopilotPolicy.StillTrue(answer, Sent, [Sent[0] with { Id = Guid.NewGuid() }, Sent[1]])); var one = CopilotPolicy.Check([Part("The valve is closed.", (1, "The valve is closed."))], Sent); Assert.Equal(one, CopilotPolicy.StillTrue(one, Sent, [Sent[1]]));
        // One record can stand in two lists with different details; the one that was sent counts.
        Assert.Equal(answer, CopilotPolicy.StillTrue(answer, Sent, [Sent[0] with { Text = "other list" }, .. Sent]));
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
    public void No_group_holds_health_crew_safety_report_or_security_records() => Assert.Equal(["DOCUMENTS", "CERTIFICATES", "MAINTENANCE", "VOYAGES", "CARGO", "LEARNING", "TASKS"], CopilotPolicy.Groups);

    // UAT5-COPILOT-MODEL: the model of the answer service.
    [Fact]
    [Trait("Requirement", "UAT5-COPILOT-MODEL")]
    public void A_model_name_is_short_ascii_and_a_catalogue_is_small_and_distinct()
    {
        Assert.Equal(["claude-haiku-5-5", "claude-sonnet-5-5", "claude-opus-5-5", "claude-sonnet-5-6", "claude-opus-5-6"], CopilotPolicy.AnthropicModels);
        Assert.True(CopilotPolicy.TakesEffort("claude-sonnet-5-6")); Assert.False(CopilotPolicy.TakesEffort("fictional-model")); Assert.False(CopilotPolicy.TakesEffort(null));
        foreach (var good in new[] { "claude-opus-5-5", "a", "model_1.2-x", new string('m', 128) }) Assert.True(CopilotPolicy.ValidModel(good), good);
        foreach (var bad in new[] { null, "", "a b", "model/1", "modèl", new string('m', 129), "model\n" }) Assert.False(CopilotPolicy.ValidModel(bad), bad);
        Assert.True(CopilotPolicy.ValidCatalogue(CopilotPolicy.AnthropicModels)); Assert.True(CopilotPolicy.ValidCatalogue([.. Enumerable.Range(0, 20).Select(i => "m" + i)]));
        Assert.False(CopilotPolicy.ValidCatalogue([])); Assert.False(CopilotPolicy.ValidCatalogue([.. Enumerable.Range(0, 21).Select(i => "m" + i)])); Assert.False(CopilotPolicy.ValidCatalogue(["a", "a"])); Assert.False(CopilotPolicy.ValidCatalogue(["a", null]));
    }

    [Fact]
    [Trait("Requirement", "UAT5-COPILOT-MODEL")]
    public void The_rule_model_answers_only_from_the_catalogue_and_never_moves_the_service()
    {
        string[] catalogue = ["claude-sonnet-5-5", "claude-opus-5-5"];
        Assert.Equal(("claude-sonnet-5-5", CopilotPolicy.FromRule), CopilotPolicy.Effective(CopilotPolicy.Anthropic, catalogue, "claude-opus-5-5", "claude-sonnet-5-5"));
        Assert.Equal(("claude-opus-5-5", CopilotPolicy.ServerDefault), CopilotPolicy.Effective(CopilotPolicy.Anthropic, catalogue, "claude-opus-5-5", null));
        Assert.Equal(("claude-opus-5-5", CopilotPolicy.RuleModelUnavailable), CopilotPolicy.Effective(CopilotPolicy.Anthropic, catalogue, "claude-opus-5-5", "claude-haiku-5-5"));
        // The built-in test service has no model, whatever the rule says; a missing service has none either.
        Assert.Equal(((string?)null, (string?)null), CopilotPolicy.Effective(CopilotPolicy.TestExtract, [], "claude-opus-5-5", "claude-sonnet-5-5"));
        Assert.Equal(((string?)null, (string?)null), CopilotPolicy.Effective(null, catalogue, "claude-opus-5-5", null));
        Assert.Equal(["MODEL_BUILT_IN", "MODEL_CLAUDE_HAIKU_5_5", "MODEL_CLAUDE_SONNET_5_5", "MODEL_CLAUDE_OPUS_5_5", "MODEL_CLAUDE_SONNET_5_6", "MODEL_CLAUDE_OPUS_5_6", "MODEL_OPERATOR_DEFINED"], CopilotPolicy.ModelCodes);
        Assert.Equal("MODEL_OPERATOR_DEFINED", CopilotPolicy.ModelCode("fictional-model")); Assert.All(CopilotPolicy.ModelCodes, code => Assert.True(code.Length <= 64));
    }
}
