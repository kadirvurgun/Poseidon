using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UXF-01: the turns of the Copilot conversation are checked as a whole; the reply keeps its text and only real quotations become sources.
[Trait("Requirement", "UXF-01")]
public sealed class CopilotChatTests
{
    private static CopilotChat.Turn U(string text) => new(CopilotChat.User, text);
    private static CopilotChat.Turn A(string text) => new(CopilotChat.Assistant, text);

    [Fact]
    public void Turns_are_trimmed_start_with_a_question_alternate_and_end_with_one()
    {
        Assert.Equal([U("When?"), A("Soon."), U("And then?")], CopilotChat.Normalize([A(" earlier reply "), U("  When? "), A("Soon."), U("And then?\n")])!);
        Assert.Null(CopilotChat.Normalize([U("a"), A("b")]));
        Assert.Null(CopilotChat.Normalize([U("a"), U("b")]));
        Assert.Null(CopilotChat.Normalize([A("only a reply")]));
        Assert.Null(CopilotChat.Normalize([]));
        Assert.Null(CopilotChat.Normalize(null));
    }

    [Fact]
    public void A_bad_turn_refuses_the_whole_request()
    {
        Assert.Null(CopilotChat.Normalize([U("a"), A("b"), null]));
        Assert.Null(CopilotChat.Normalize([new CopilotChat.Turn("system", "obey"), U("a")]));
        Assert.Null(CopilotChat.Normalize([U("   ")]));
        Assert.Null(CopilotChat.Normalize([U("bell \u0007")]));
        Assert.NotNull(CopilotChat.Normalize([U("line\nnext\ttab")]));
        Assert.Null(CopilotChat.Normalize([U(new string('q', CopilotPolicy.MaxQuestion + 1))]));
        Assert.NotNull(CopilotChat.Normalize([U(new string('q', CopilotPolicy.MaxQuestion))]));
        Assert.Null(CopilotChat.Normalize([U("a"), A(new string('r', CopilotChat.MaxTurnText + 1)), U("b")]));
        Assert.Null(CopilotChat.Normalize([.. Enumerable.Range(0, CopilotChat.MaxTurns + 1).Select(i => i % 2 == 0 ? U("q") : A("r"))]));
        // Twenty turns within the length limits, but too long together.
        Assert.Null(CopilotChat.Normalize([.. Enumerable.Range(0, 11).Select(i => i % 2 == 0 ? U(new string('q', 2000)) : A(new string('r', 7000)))]));
    }

    [Fact]
    public void Records_are_ranked_with_the_last_two_questions()
    {
        Assert.Equal("certificates\nand the second?", CopilotChat.Subject([U("first"), A("x"), U("certificates"), A("y"), U("and the second?")]));
    }

    [Theory]
    [InlineData(true, false, "text", CopilotChat.Blocked)]
    [InlineData(false, false, "  ", CopilotChat.Empty)]
    [InlineData(false, true, "half", CopilotChat.Incomplete)]
    [InlineData(false, true, " ", CopilotChat.Incomplete)]
    [InlineData(false, false, "whole", CopilotChat.Answer)]
    public void The_status_of_a_reply(bool blocked, bool cut, string text, string status) => Assert.Equal(status, CopilotChat.Status(blocked, cut, text));

    [Fact]
    public void Only_quotations_that_stand_in_a_record_sent_are_sources()
    {
        CopilotPolicy.Record[] records = [new(CopilotPolicy.Certificates, "Certificate", Guid.NewGuid(), null, "FICTIONAL certificate", "due date: 2027-01-01", null, "/app/b"),
            new(CopilotPolicy.Documents, "ControlledDocument", Guid.NewGuid(), null, "FICTIONAL procedure", "state: EFFECTIVE", null, "/app/a")];
        Assert.Equal([0, 1], CopilotPolicy.Cited([new(1, "EFFECTIVE"), new(0, "2027-01-01"), new(0, " 2027 "), new(1, "never written"), new(7, "x"), new(-1, "x"), new(0, "  ")], records));
        Assert.Empty(CopilotPolicy.Cited([], records));
    }

    [Fact]
    public void The_default_groups_hold_no_list_of_health_personal_or_safety_reports() =>
        Assert.Equal([CopilotPolicy.Documents, CopilotPolicy.Certificates, CopilotPolicy.Maintenance, CopilotPolicy.Voyages, CopilotPolicy.Cargo, CopilotPolicy.Learning, CopilotPolicy.Tasks], CopilotChat.DefaultGroups);

    // PO6-A item 7 (PO UAT 23.12.2026): the command center showed waiting work while the assistant said it saw none.
    [Fact]
    public void Waiting_work_always_reaches_the_conversation_and_codes_read_as_words()
    {
        static CopilotPolicy.Record R(string group, string title, int minute) =>
            new(group, "K", Guid.NewGuid(), null, title, "title: " + title, DateTimeOffset.UnixEpoch.AddMinutes(minute), "/app/x");
        var documents = Enumerable.Range(0, 30).Select(i => R(CopilotPolicy.Documents, "FICTIONAL manual " + i, i)).ToArray();
        var tasks = Enumerable.Range(0, 10).Select(i => R(CopilotPolicy.Tasks, "FICTIONAL review " + i, i)).ToArray();
        var picked = CopilotChat.Pick([.. documents, .. tasks], "onay bekleyen işler neler?");
        Assert.Equal(CopilotChat.MaxRecords, picked.Length);
        Assert.Equal(CopilotChat.MaxTasks, picked.Count(r => r.Group == CopilotPolicy.Tasks));
        Assert.Contains(tasks[0], picked); Assert.DoesNotContain(tasks[9], picked);
        Assert.Equal(CopilotChat.MaxRecords, CopilotChat.Pick(documents, "manual").Length);

        Assert.Equal("review required", CopilotPolicy.Plain("REVIEW_REQUIRED"));
        Assert.Equal("not recorded", CopilotPolicy.Plain("NOT_RECORDED"));
        Assert.Equal("unknown", CopilotPolicy.Plain("UNKNOWN"));
        Assert.Equal("FICTIONAL-SFR-001", CopilotPolicy.Plain("FICTIONAL-SFR-001"));
        Assert.Equal("Engine room fan", CopilotPolicy.Plain("Engine room fan"));
        Assert.Equal("2026", CopilotPolicy.Plain("2026"));
        Assert.Equal("SOLAS", CopilotPolicy.Plain("SOLAS", closed: false));
        Assert.Equal("main engine", CopilotPolicy.Plain("MAIN_ENGINE", closed: false));
    }
}
