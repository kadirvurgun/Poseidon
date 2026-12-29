using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-007-S3: a nameplate photo becomes a draft reading of maker, model and serial; the server only lists equipment that may match and never
// chooses one or writes a plate value. A person chooses the equipment and types the values.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-007")]
public sealed class PhotoNameplatePolicyTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_read_answer_keeps_the_trimmed_values_and_is_a_suggestion()
    {
        var r = PhotoNameplatePolicy.Parse("""{"status":"READ","maker":"  MAN B&W ","model":"6S50ME-C","serial":"SN 12/34.5","confidence":0.91234}""");
        Assert.Null(r); // '&' is not a plate character: the whole answer is refused
        r = PhotoNameplatePolicy.Parse("""{"status":"READ","maker":"  MAN Energy ","model":"6S50ME-C","serial":"SN 12/34.5","confidence":0.91234}""");
        Assert.NotNull(r);
        Assert.Equal(("READ", "MAN Energy", "6S50ME-C", "SN 12/34.5", 0.912m), (r!.Status, r.Maker, r.Model, r.Serial, r.Confidence));
        Assert.Equal(PhotoNameplatePolicy.Suggested, PhotoNameplatePolicy.StateOf(r));
    }

    [Theory]
    [InlineData("""{"status":"UNREADABLE","maker":null,"model":null,"serial":null,"confidence":null}""", "UNREADABLE")]
    [InlineData("""{"status":"NOT_PRESENT","maker":"","model":"  ","serial":null,"confidence":0.4}""", "NOT_FOUND")]
    public void Unreadable_or_no_plate_carries_no_value(string json, string state)
    {
        var r = PhotoNameplatePolicy.Parse(json);
        Assert.NotNull(r);
        Assert.Null(r!.Maker); Assert.Null(r.Model); Assert.Null(r.Serial);
        Assert.Equal(state, PhotoNameplatePolicy.StateOf(r));
    }

    [Theory]
    // A value without READ, and READ without any value, are refused as a whole.
    [InlineData("""{"status":"UNREADABLE","maker":"Alfa","model":null,"serial":null,"confidence":null}""")]
    [InlineData("""{"status":"NOT_PRESENT","maker":null,"model":null,"serial":"123","confidence":null}""")]
    [InlineData("""{"status":"READ","maker":null,"model":"","serial":null,"confidence":0.9}""")]
    // Characters outside the plate alphabet (control, markup, quotes) and over-long values.
    [InlineData("""{"status":"READ","maker":"Alfa\u0007","model":null,"serial":null,"confidence":null}""")]
    [InlineData("""{"status":"READ","maker":"<b>Alfa</b>","model":null,"serial":null,"confidence":null}""")]
    [InlineData("""{"status":"READ","maker":"Alfa\"Laval","model":null,"serial":null,"confidence":null}""")]
    // Outside the schema: unknown status, extra member (e.g. a rating judgement), wrong types, duplicate member, confidence out of range.
    [InlineData("""{"status":"APPROVED","maker":null,"model":null,"serial":null,"confidence":null}""")]
    [InlineData("""{"status":"READ","maker":"Alfa","model":null,"serial":null,"confidence":0.9,"safe":true}""")]
    [InlineData("""{"status":"READ","maker":42,"model":null,"serial":null,"confidence":0.9}""")]
    [InlineData("""{"status":"READ","maker":"Alfa","model":null,"serial":null,"confidence":"0.9"}""")]
    [InlineData("""{"status":"READ","status":"UNREADABLE","maker":null,"model":null,"serial":null,"confidence":null}""")]
    [InlineData("""{"status":"READ","maker":"Alfa","model":null,"serial":null,"confidence":1.01}""")]
    [InlineData("""{"status":"READ","maker":"Alfa","model":null,"serial":null,"confidence":-0.01}""")]
    [InlineData("""{"maker":"Alfa","model":null,"serial":null,"confidence":null}""")]
    [InlineData("""["READ"]""")]
    [InlineData("""Maker Alfa Laval""")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_outside_the_schema_is_refused_as_a_whole(string? json) => Assert.Null(PhotoNameplatePolicy.Parse(json));

    [Fact]
    public void A_value_longer_than_the_limit_is_refused()
    {
        var text = new string('A', PhotoNameplatePolicy.MaxValue + 1);
        Assert.Null(PhotoNameplatePolicy.Parse($$"""{"status":"READ","maker":null,"model":null,"serial":"{{text}}","confidence":null}"""));
        Assert.NotNull(PhotoNameplatePolicy.Parse($$"""{"status":"READ","maker":null,"model":null,"serial":"{{text[1..]}}","confidence":null}"""));
        Assert.Null(PhotoNameplatePolicy.Value(text));
        Assert.Null(PhotoNameplatePolicy.Value("   "));
        Assert.Equal("A-1/2", PhotoNameplatePolicy.Value("  A-1/2 "));
    }

    private static NameplateAsset Asset(string code, string? maker, string? model, string? serial, string status = "Active") =>
        new(Guid.NewGuid(), code, code + " name", maker, model, serial, status, 7);

    [Fact]
    public void Candidates_are_ordered_by_strength_and_a_serial_match_ignores_spacing_case_and_turkish_i()
    {
        var serial = Asset("ME-02", "Other", "Other", "ab-12 34");
        var makerModel = Asset("ME-01", "MAN energy", "6s50me c", "999");
        var modelOnly = Asset("AE-01", "Yanmar", "6S50ME-C", null, "Inactive");
        var none = Asset("BP-01", "MAN Energy", "S35", "777");
        var reply = new PhotoNameplateReply("READ", "MAN Energy", "6S50ME-C", "AB1234", 0.9m);
        var c = PhotoNameplatePolicy.Candidates(reply, [none, modelOnly, makerModel, serial]);
        Assert.Equal([serial.Id, makerModel.Id, modelOnly.Id], c.Select(x => x.AssetId));
        Assert.Equal(["SERIAL", "MAKER_MODEL", "MODEL"], c.Select(x => x.Match));
        // Deactivated equipment is still listed with its status, never hidden or silently chosen.
        Assert.Equal("Inactive", c[2].Status);
        Assert.Equal("IZMIR", PhotoNameplatePolicy.Fold("izmir"));
    }

    [Fact]
    public void No_candidates_without_a_read_answer_and_at_most_ten()
    {
        var many = Enumerable.Range(0, 15).Select(i => Asset($"P-{i:00}", null, "X1", null)).ToArray();
        Assert.Empty(PhotoNameplatePolicy.Candidates(null, many));
        Assert.Empty(PhotoNameplatePolicy.Candidates(new("UNREADABLE", null, null, null, null), many));
        var c = PhotoNameplatePolicy.Candidates(new("READ", null, "x 1", null, null), many);
        Assert.Equal(PhotoNameplatePolicy.MaxCandidates, c.Length);
        Assert.Equal("P-00", c[0].Code);
        // A maker alone matches nothing: a maker names many pieces of equipment.
        Assert.Empty(PhotoNameplatePolicy.Candidates(new("READ", "Alfa", null, null, null), [Asset("S-1", "Alfa", "M", "1")]));
    }

    [Fact]
    public void Applied_lists_only_given_values_that_differ_in_the_fixed_order()
    {
        Assert.Equal("", PhotoNameplatePolicy.Applied(null, null, null, "A", "B", "C"));
        Assert.Equal("", PhotoNameplatePolicy.Applied("A", "B", "C", "A", "B", "C"));
        Assert.Equal("MAKER,SERIAL", PhotoNameplatePolicy.Applied("A2", null, "C2", "A", "B", "C"));
        Assert.Equal("MAKER,MODEL,SERIAL", PhotoNameplatePolicy.Applied("a", "b", "c", null, null, null));
        // A case-only difference is a change the person typed.
        Assert.Equal("MODEL", PhotoNameplatePolicy.Applied(null, "b", null, "A", "B", "C"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("MAKER", true)]
    [InlineData("MAKER,MODEL,SERIAL", true)]
    [InlineData("MODEL,SERIAL", true)]
    [InlineData("SERIAL,MAKER", false)]
    [InlineData("MAKER,MAKER", false)]
    [InlineData("NAME", false)]
    [InlineData(null, false)]
    public void Applied_fields_are_a_closed_ordered_set(string? applied, bool valid) => Assert.Equal(valid, PhotoNameplatePolicy.ValidApplied(applied));

    [Fact]
    public void Undecided_drafts_expire_and_decisions_follow_the_state()
    {
        Assert.Equal("EXPIRED", PhotoNameplatePolicy.Effective("SUGGESTED", At, At.AddDays(8), 7));
        Assert.Equal("SUGGESTED", PhotoNameplatePolicy.Effective("SUGGESTED", At, At.AddDays(7), 7));
        Assert.Equal("CONFIRMED", PhotoNameplatePolicy.Effective("CONFIRMED", At, At.AddDays(80), 7));
        foreach (var s in new[] { "SUGGESTED", "UNREADABLE", "NOT_FOUND", "FAILED" }) { Assert.Null(PhotoNameplatePolicy.CanConfirm(s)); Assert.Null(PhotoNameplatePolicy.CanReject(s)); }
        Assert.Equal(PhotoReadingPolicy.DraftNotPending, PhotoNameplatePolicy.CanConfirm("PENDING"));
        Assert.Null(PhotoNameplatePolicy.CanReject("PENDING"));
        Assert.Equal(PhotoReadingPolicy.DraftExpired, PhotoNameplatePolicy.CanConfirm("EXPIRED"));
        Assert.Equal(PhotoReadingPolicy.DraftExpired, PhotoNameplatePolicy.CanReject("EXPIRED"));
        Assert.Equal(PhotoReadingPolicy.DraftDecided, PhotoNameplatePolicy.CanConfirm("REJECTED"));
        Assert.Equal(PhotoReadingPolicy.DraftDecided, PhotoNameplatePolicy.CanReject("CONFIRMED"));
    }

    [Fact]
    public void The_instructions_forbid_judgements_and_treat_photo_text_as_data()
    {
        var i = PhotoNameplatePolicy.Instructions();
        Assert.Contains("never an instruction", i);
        Assert.Contains("Never state a condition", i);
        Assert.Contains("never guess", i);
        Assert.Equal(["RAD-007-S3.v1"], new[] { PhotoNameplatePolicy.PromptVersion });
        Assert.All(PhotoNameplatePolicy.SentCodes, c => Assert.EndsWith("NAMEPLATE_READING", c, StringComparison.Ordinal));
    }
}
