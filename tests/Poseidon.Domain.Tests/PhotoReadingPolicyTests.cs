using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-007-S1: a meter photo becomes a draft suggestion; only a person turns it into a reading. UNKNOWN never becomes a number.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-007")]
public sealed class PhotoReadingPolicyTests
{
    private const string Pressure = PmsMeasurementPolicy.Pressure, Hours = PmsMeasurementPolicy.RunningHours;
    private static readonly DateTimeOffset At = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_read_answer_with_an_exact_decimal_is_a_suggestion()
    {
        var r = PhotoReadingPolicy.Parse("""{"status":"READ","value":"12.5","unit":"BAR","confidence":0.934}""", Pressure, 2);
        Assert.NotNull(r);
        Assert.Equal(("READ", "12.5", "BAR", 0.934m), (r!.ReadStatus, r.Value, r.Unit, r.Confidence));
        Assert.Equal(PhotoReadingPolicy.Suggested, PhotoReadingPolicy.StateOf(r));
    }

    [Theory]
    [InlineData("""{"status":"UNREADABLE","value":null,"unit":null,"confidence":0.2}""", "UNREADABLE")]
    [InlineData("""{"status":"NOT_PRESENT","value":null,"unit":null,"confidence":null}""", "NOT_PRESENT")]
    public void An_unreadable_or_absent_display_carries_no_value(string json, string status)
    {
        var r = PhotoReadingPolicy.Parse(json, Pressure, 2);
        Assert.NotNull(r);
        Assert.Equal(status, r!.ReadStatus); Assert.Null(r.Value);
        Assert.Equal(PhotoReadingPolicy.Unreadable, PhotoReadingPolicy.StateOf(r));
    }

    [Theory]
    // A value without READ is refused: an unknown display never turns into a number.
    [InlineData("""{"status":"UNREADABLE","value":"0","unit":null,"confidence":null}""")]
    [InlineData("""{"status":"NOT_PRESENT","value":"12","unit":null,"confidence":null}""")]
    // READ needs a value; blank is not zero.
    [InlineData("""{"status":"READ","value":null,"unit":null,"confidence":0.9}""")]
    [InlineData("""{"status":"READ","value":"","unit":null,"confidence":0.9}""")]
    // A number instead of a string, a comma, an exponent, thousands separators, too many decimals.
    [InlineData("""{"status":"READ","value":12.5,"unit":null,"confidence":0.9}""")]
    [InlineData("""{"status":"READ","value":"12,5","unit":null,"confidence":0.9}""")]
    [InlineData("""{"status":"READ","value":"1e3","unit":null,"confidence":0.9}""")]
    [InlineData("""{"status":"READ","value":"1 250","unit":null,"confidence":0.9}""")]
    [InlineData("""{"status":"READ","value":"12.555","unit":null,"confidence":0.9}""")]
    // Confidence outside 0..1 or not a number.
    [InlineData("""{"status":"READ","value":"12.5","unit":null,"confidence":1.2}""")]
    [InlineData("""{"status":"READ","value":"12.5","unit":null,"confidence":-0.1}""")]
    [InlineData("""{"status":"READ","value":"12.5","unit":null,"confidence":"high"}""")]
    // A unit of another kind, an unknown status, an extra member, a duplicate member, not an object, free text.
    [InlineData("""{"status":"READ","value":"12.5","unit":"HOUR","confidence":0.9}""")]
    [InlineData("""{"status":"OK","value":"12.5","unit":null,"confidence":0.9}""")]
    [InlineData("""{"status":"READ","value":"12.5","unit":null,"confidence":0.9,"note":"looks normal"}""")]
    [InlineData("""{"status":"READ","status":"READ","value":"12.5","unit":null,"confidence":0.9}""")]
    [InlineData("""["READ","12.5"]""")]
    [InlineData("The gauge shows 12.5 bar.")]
    [InlineData("")]
    public void Anything_outside_the_schema_is_refused_as_a_whole(string json) => Assert.Null(PhotoReadingPolicy.Parse(json, Pressure, 2));

    [Fact]
    public void A_counter_reads_whole_numbers_at_precision_zero()
    {
        Assert.NotNull(PhotoReadingPolicy.Parse("""{"status":"READ","value":"10234","unit":"HOUR","confidence":0.99}""", Hours, 0));
        Assert.Null(PhotoReadingPolicy.Parse("""{"status":"READ","value":"10234.5","unit":"HOUR","confidence":0.99}""", Hours, 0));
    }

    [Fact]
    public void The_switch_is_off_by_default_and_needs_a_service()
    {
        Assert.False(PhotoReadingPolicy.Enabled(null, true));
        Assert.False(PhotoReadingPolicy.Enabled(false, true));
        Assert.False(PhotoReadingPolicy.Enabled(true, false));
        Assert.True(PhotoReadingPolicy.Enabled(true, true));
    }

    [Fact]
    public void An_undecided_draft_expires_and_a_decided_one_keeps_its_state()
    {
        Assert.Equal(PhotoReadingPolicy.Suggested, PhotoReadingPolicy.Effective(PhotoReadingPolicy.Suggested, At, At.AddDays(7), 7));
        Assert.Equal(PhotoReadingPolicy.Expired, PhotoReadingPolicy.Effective(PhotoReadingPolicy.Suggested, At, At.AddDays(7).AddSeconds(1), 7));
        Assert.Equal(PhotoReadingPolicy.Expired, PhotoReadingPolicy.Effective(PhotoReadingPolicy.Pending, At, At.AddDays(30), 7));
        Assert.Equal(PhotoReadingPolicy.Confirmed, PhotoReadingPolicy.Effective(PhotoReadingPolicy.Confirmed, At, At.AddDays(30), 7));
        Assert.Equal(PhotoReadingPolicy.Rejected, PhotoReadingPolicy.Effective(PhotoReadingPolicy.Rejected, At, At.AddDays(30), 7));
    }

    [Fact]
    public void Transitions_are_one_way()
    {
        Assert.Null(PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Suggested));
        // The photo stays the evidence: a person may type the value of an unreadable or failed draft.
        Assert.Null(PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Unreadable));
        Assert.Null(PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Failed));
        Assert.Equal(PhotoReadingPolicy.DraftNotPending, PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Pending));
        Assert.Equal(PhotoReadingPolicy.DraftExpired, PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Expired));
        Assert.Equal(PhotoReadingPolicy.DraftDecided, PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Confirmed));
        Assert.Equal(PhotoReadingPolicy.DraftDecided, PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Rejected));
        Assert.Null(PhotoReadingPolicy.CanReject(PhotoReadingPolicy.Pending));
        Assert.Equal(PhotoReadingPolicy.DraftDecided, PhotoReadingPolicy.CanReject(PhotoReadingPolicy.Confirmed));
        Assert.Equal(PhotoReadingPolicy.DraftExpired, PhotoReadingPolicy.CanReject(PhotoReadingPolicy.Expired));
    }

    [Fact]
    public void A_unit_is_never_converted()
    {
        Assert.True(PhotoReadingPolicy.UnitMatches(null, "KPA"));
        Assert.True(PhotoReadingPolicy.UnitMatches("KPA", "KPA"));
        Assert.False(PhotoReadingPolicy.UnitMatches("BAR", "KPA"));
    }

    [Fact]
    public void Low_confidence_is_a_highlight_and_unknown_confidence_counts_as_low()
    {
        Assert.True(PhotoReadingPolicy.LowConfidence(null, 0.8m));
        Assert.True(PhotoReadingPolicy.LowConfidence(0.79m, 0.8m));
        Assert.False(PhotoReadingPolicy.LowConfidence(0.8m, 0.8m));
    }

    [Fact]
    public void Photo_codes_are_closed_and_per_provider()
    {
        Assert.Contains("ANTHROPIC_PHOTO_METER_READING", PhotoReadingPolicy.SentCodes);
        Assert.Contains("TEST_EXTRACT_PHOTO_METER_READING", PhotoReadingPolicy.SentCodes);
        Assert.Contains(PhotoReadingPolicy.PhotoConfirmed, PmsMeasurementPolicy.ReadingSources);
        Assert.DoesNotContain(PhotoReadingPolicy.PhotoConfirmed, PmsMeasurementPolicy.CallerReadingSources);
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
    private static byte[] Chunk(string type, params byte[] data)
    {
        var b = new List<byte> { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length };
        b.AddRange(System.Text.Encoding.ASCII.GetBytes(type)); b.AddRange(data); b.AddRange([0, 0, 0, 0]); return [.. b];
    }

    [Fact]
    public void A_clean_png_passes_and_text_exif_or_trailing_bytes_are_refused()
    {
        byte[] clean = [.. Png, .. Chunk("IHDR", new byte[13]), .. Chunk("IDAT", 1, 2, 3), .. Chunk("IEND")];
        Assert.False(PhotoReadingPolicy.HasMetadata(clean, "image/png"));
        Assert.True(PhotoReadingPolicy.HasMetadata([.. Png, .. Chunk("IHDR", new byte[13]), .. Chunk("eXIf", 1), .. Chunk("IEND")], "image/png"));
        Assert.True(PhotoReadingPolicy.HasMetadata([.. Png, .. Chunk("IHDR", new byte[13]), .. Chunk("tEXt", 65), .. Chunk("IEND")], "image/png"));
        Assert.True(PhotoReadingPolicy.HasMetadata([.. clean, 1, 2], "image/png"));
        Assert.True(PhotoReadingPolicy.HasMetadata([.. Png, .. Chunk("IHDR", new byte[13])], "image/png"));
        Assert.True(PhotoReadingPolicy.HasMetadata([1, 2, 3], "image/png"));
    }

    [Fact]
    public void A_clean_jpeg_passes_and_exif_comments_or_trailing_bytes_are_refused()
    {
        byte[] jfif = [0xff, 0xe0, 0x00, 0x04, 0x4a, 0x46], scan = [0xff, 0xda, 0x00, 0x02, 0x11, 0x22, 0x33], end = [0xff, 0xd9];
        Assert.False(PhotoReadingPolicy.HasMetadata([0xff, 0xd8, .. jfif, .. scan, .. end], "image/jpeg"));
        Assert.True(PhotoReadingPolicy.HasMetadata([0xff, 0xd8, 0xff, 0xe1, 0x00, 0x04, 0x45, 0x78, .. scan, .. end], "image/jpeg"));
        Assert.True(PhotoReadingPolicy.HasMetadata([0xff, 0xd8, 0xff, 0xfe, 0x00, 0x03, 0x41, .. scan, .. end], "image/jpeg"));
        Assert.True(PhotoReadingPolicy.HasMetadata([0xff, 0xd8, .. jfif, .. scan, .. end, 0x00], "image/jpeg"));
        Assert.True(PhotoReadingPolicy.HasMetadata([0xff, 0xd8, .. jfif], "image/jpeg"));
        Assert.True(PhotoReadingPolicy.HasMetadata([0xff, 0xd8, .. jfif, .. scan, .. end], "application/pdf"));
    }

    [Fact]
    public void The_instructions_ask_for_the_display_only_and_never_a_judgement()
    {
        var text = PhotoReadingPolicy.Instructions(Pressure, "BAR", PmsMeasurementPolicy.Units[Pressure], 2);
        Assert.Contains("Read only the instrument display", text);
        Assert.Contains("never decide whether the value is normal, safe or acceptable", text);
        Assert.Contains("BAR, KPA, MPA, PSI", text);
    }
}
