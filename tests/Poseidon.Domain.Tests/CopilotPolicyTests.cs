using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 17.01 §32; OPEN-KNOWLEDGE. Synthetic records only.
[Trait("Requirement", "OPEN-KNOWLEDGE")]
public sealed class CopilotPolicyTests
{
    private static CopilotPolicy.Record Of(string title, string text = "", int day = 1) => new(CopilotPolicy.Documents, "ControlledDocument", Guid.NewGuid(), null, title, text, new DateTimeOffset(2026, 11, day, 0, 0, 0, TimeSpan.Zero), "/app/x");

    [Fact]
    public void A_statement_without_a_valid_source_is_left_out_and_without_any_there_is_no_answer()
    {
        var (status, claims, omitted) = CopilotPolicy.Check([new(" One. ", [1, 1, 9, -1]), new("Two.", []), new(" ", [0]), new("Three.", [7])], 2);
        Assert.Equal((CopilotPolicy.Answer, true), (status, omitted)); var only = Assert.Single(claims); Assert.Equal("One.", only.Text); Assert.Equal([1], only.Sources);
        Assert.Equal((CopilotPolicy.Abstain, true), (CopilotPolicy.Check([new("Nothing found.", [])], 2).Status, CopilotPolicy.Check([new("Nothing found.", [])], 2).Omitted)); Assert.Equal(CopilotPolicy.Abstain, CopilotPolicy.Check([], 0).Status);
    }

    [Fact]
    public void Matching_records_come_first_and_the_number_is_limited()
    {
        var old = Of("Bunker checklist", day: 1); var other = Of("Anchor plan", day: 9); Assert.Equal([old, other], CopilotPolicy.Rank([other, old], "Where is the BUNKER checklist?"));
        Assert.Equal([other, old], CopilotPolicy.Rank([old, other], "zzz")); Assert.Equal(CopilotPolicy.MaxRecords, CopilotPolicy.Rank(Enumerable.Range(0, 60).Select(i => Of("R" + i)), "x").Length); Assert.Empty(CopilotPolicy.Words("a ? ;"));
    }

    [Fact]
    public void No_group_holds_health_crew_safety_report_or_security_records() => Assert.Equal(["DOCUMENTS", "CERTIFICATES", "MAINTENANCE", "VOYAGES", "CARGO", "LEARNING"], CopilotPolicy.Groups);
}
