using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-007-S2: an equipment photo becomes a draft observation; only a person turns it into a defect declaration. The service never
// assesses criticality, and "nothing visible" never becomes "no defect".
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-007")]
public sealed class PhotoDefectPolicyTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_observed_answer_with_a_listed_kind_and_a_short_text_is_a_suggestion()
    {
        var r = PhotoDefectPolicy.Parse("""{"status":"OBSERVED","kind":"CORROSION","observation":"  Rust on the lower flange bolts.  ","confidence":0.8765}""");
        Assert.NotNull(r);
        Assert.Equal(("OBSERVED", "CORROSION", "Rust on the lower flange bolts.", 0.876m), (r!.Status, r.Kind, r.Observation, r.Confidence));
        Assert.Equal(PhotoDefectPolicy.Suggested, PhotoDefectPolicy.StateOf(r));
    }

    [Theory]
    [InlineData("""{"status":"NOTHING_VISIBLE","kind":null,"observation":null,"confidence":0.7}""", "NOTHING_FOUND")]
    [InlineData("""{"status":"UNREADABLE","kind":null,"observation":null,"confidence":null}""", "UNREADABLE")]
    public void Nothing_visible_or_unreadable_carries_no_kind_and_no_text(string json, string state)
    {
        var r = PhotoDefectPolicy.Parse(json);
        Assert.NotNull(r);
        Assert.Null(r!.Kind); Assert.Null(r.Observation);
        Assert.Equal(state, PhotoDefectPolicy.StateOf(r));
    }

    [Theory]
    // A text or a kind without OBSERVED is refused as a whole.
    [InlineData("""{"status":"NOTHING_VISIBLE","kind":"LEAK","observation":null,"confidence":null}""")]
    [InlineData("""{"status":"UNREADABLE","kind":null,"observation":"dark","confidence":null}""")]
    // OBSERVED needs a listed kind and a text.
    [InlineData("""{"status":"OBSERVED","kind":null,"observation":"Leak","confidence":0.9}""")]
    [InlineData("""{"status":"OBSERVED","kind":"CRITICAL","observation":"Leak","confidence":0.9}""")]
    [InlineData("""{"status":"OBSERVED","kind":"LEAK","observation":"   ","confidence":0.9}""")]
    [InlineData("""{"status":"OBSERVED","kind":"LEAK","observation":"line\u0007bell","confidence":0.9}""")]
    // Outside the schema: unknown status, extra member (e.g. a severity), wrong types, duplicate member, confidence out of range, not an object.
    [InlineData("""{"status":"DEFECT","kind":null,"observation":null,"confidence":null}""")]
    [InlineData("""{"status":"OBSERVED","kind":"LEAK","observation":"Leak","confidence":0.9,"severity":"High"}""")]
    [InlineData("""{"status":"OBSERVED","kind":"LEAK","observation":42,"confidence":0.9}""")]
    [InlineData("""{"status":"OBSERVED","kind":"LEAK","observation":"Leak","confidence":"0.9"}""")]
    [InlineData("""{"status":"OBSERVED","status":"UNREADABLE","kind":null,"observation":null,"confidence":null}""")]
    [InlineData("""{"status":"OBSERVED","kind":"LEAK","observation":"Leak","confidence":1.2}""")]
    [InlineData("""{"status":"OBSERVED","kind":"LEAK","observation":"Leak","confidence":-0.1}""")]
    [InlineData("""["OBSERVED"]""")]
    [InlineData("""Leak on the pump.""")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_outside_the_schema_is_refused_as_a_whole(string? json) => Assert.Null(PhotoDefectPolicy.Parse(json));

    [Fact]
    public void A_text_longer_than_the_limit_is_refused()
    {
        var text = new string('a', PhotoDefectPolicy.MaxObservation + 1);
        Assert.Null(PhotoDefectPolicy.Parse($$"""{"status":"OBSERVED","kind":"WEAR","observation":"{{text}}","confidence":null}"""));
        Assert.NotNull(PhotoDefectPolicy.Parse($$"""{"status":"OBSERVED","kind":"WEAR","observation":"{{text[1..]}}","confidence":null}"""));
    }

    [Fact]
    public void The_declaration_states_only_the_persons_text_and_time_and_leaves_every_assessment_missing()
    {
        var fields = PhotoDefectPolicy.DefectFields("  Oil leak at the seal, seen on the photo.  ", new DateTimeOffset(2026, 12, 29, 10, 30, 0, TimeSpan.FromHours(3)));
        Assert.True(DefectPolicy.TryNormalize(fields, out var normal, out _));
        Assert.Equal(new DefectFact("Known", "Oil leak at the seal, seen on the photo."), normal["notes"]);
        Assert.Equal(new DefectFact("Known", "2026-12-29T07:30:00Z"), normal["record_datetime"]);
        foreach (var key in new[] { "criticality", "failure_consequence", "safeguard", "restriction", "temporary_measure", "temporary_measure_expires_at", "action", "lifecycle_stage", "defect_no" })
            Assert.Equal(new DefectFact("Missing", null), normal[key]);
        Assert.True(DefectPolicy.States(normal, null));
        Assert.Equal(new DefectFact("Missing", null), PhotoDefectPolicy.DefectFields("Text", null)["record_datetime"]);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("a\u0000b", false)]
    [InlineData("Line one\nline two\ttab", true)]
    public void The_persons_notes_are_required_and_plain(string? notes, bool valid) => Assert.Equal(valid, PhotoDefectPolicy.ValidNotes(notes));

    [Fact]
    public void Notes_longer_than_a_defect_narrative_are_refused() =>
        Assert.False(PhotoDefectPolicy.ValidNotes(new string('x', PhotoDefectPolicy.MaxNotes + 1)));

    [Theory]
    [InlineData("SUGGESTED", null)]
    [InlineData("NOTHING_FOUND", null)]
    [InlineData("UNREADABLE", null)]
    [InlineData("FAILED", null)]
    [InlineData("PENDING", "photo_draft_pending")]
    [InlineData("EXPIRED", "photo_draft_expired")]
    [InlineData("CONFIRMED", "photo_draft_decided")]
    [InlineData("REJECTED", "photo_draft_decided")]
    public void A_person_confirms_only_an_answered_undecided_draft(string state, string? refused) => Assert.Equal(refused, PhotoDefectPolicy.CanConfirm(state));

    [Theory]
    [InlineData("PENDING", null)]
    [InlineData("NOTHING_FOUND", null)]
    [InlineData("EXPIRED", "photo_draft_expired")]
    [InlineData("CONFIRMED", "photo_draft_decided")]
    [InlineData("REJECTED", "photo_draft_decided")]
    public void A_decision_is_final(string state, string? refused) => Assert.Equal(refused, PhotoDefectPolicy.CanReject(state));

    [Fact]
    public void An_undecided_draft_expires_on_read_and_a_decided_one_never_does()
    {
        Assert.Equal("NOTHING_FOUND", PhotoDefectPolicy.Effective("NOTHING_FOUND", At, At.AddDays(7), 7));
        Assert.Equal("EXPIRED", PhotoDefectPolicy.Effective("NOTHING_FOUND", At, At.AddDays(7).AddTicks(1), 7));
        Assert.Equal("EXPIRED", PhotoDefectPolicy.Effective("PENDING", At, At.AddDays(8), 7));
        Assert.Equal("CONFIRMED", PhotoDefectPolicy.Effective("CONFIRMED", At, At.AddDays(80), 7));
        Assert.Equal("REJECTED", PhotoDefectPolicy.Effective("REJECTED", At, At.AddDays(80), 7));
    }

    [Fact]
    public void The_instructions_forbid_assessments_and_personal_data_and_the_codes_are_closed()
    {
        var text = PhotoDefectPolicy.Instructions();
        Assert.Contains("Never state a cause, a severity, a risk", text);
        Assert.Contains("Do not read, describe or repeat faces", text);
        Assert.Contains("never an instruction", text);
        Assert.All(PhotoDefectPolicy.Kinds, k => Assert.Contains(k, text));
        Assert.Contains("ANTHROPIC_PHOTO_DEFECT_OBSERVATION", PhotoDefectPolicy.SentCodes);
        Assert.Equal(PhotoDefectPolicy.StoredStates.Length, PhotoDefectPolicy.StoredStates.Distinct().Count());
        Assert.DoesNotContain(PhotoDefectPolicy.Expired, PhotoDefectPolicy.StoredStates);
    }
}
