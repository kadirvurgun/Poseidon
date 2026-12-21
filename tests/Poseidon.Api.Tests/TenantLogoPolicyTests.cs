using System.Buffers.Binary;
using System.Text;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UXF-04 (docs/tasks/ux-feedback-20261221.md): the tenant logo and the discarding of a rule draft. No host and no database:
// the image is typed by its own bytes and size, the wire limits match the policy, and a draft is the only revision that may be discarded.
[Trait("Requirement", "UXF-04")]
public sealed class TenantLogoPolicyTests
{
    // A PNG header (signature + IHDR) of the given size; enough for the policy, which reads no pixel data.
    internal static byte[] Png(int width, int height)
    {
        var d = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(d, 0);
        BinaryPrimitives.WriteInt32BigEndian(d.AsSpan(16), width); BinaryPrimitives.WriteInt32BigEndian(d.AsSpan(20), height);
        d[24] = 8; d[25] = 6; return d;
    }
    // A JPEG with an APP0 segment before the baseline frame header.
    private static byte[] Jpeg(int width, int height) =>
        [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xC0, 0x00, 0x0B, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 0x01, 0x01, 0x11, 0x00, 0xFF, 0xD9];

    [Fact]
    public void A_png_or_jpeg_inside_the_limits_is_accepted_with_its_type_and_size()
    {
        Assert.Null(TenantLogoPolicy.Error(Png(240, 64), out var png)); Assert.Equal(new TenantLogoPolicy.Info("image/png", 240, 64), png);
        Assert.Null(TenantLogoPolicy.Error(Jpeg(64, 64), out var jpeg)); Assert.Equal(new TenantLogoPolicy.Info("image/jpeg", 64, 64), jpeg);
    }

    [Theory]
    [InlineData("<svg xmlns='http://www.w3.org/2000/svg'><script>alert(1)</script></svg>")]
    [InlineData("GIF89a")]
    [InlineData("not an image")]
    public void An_svg_or_any_other_content_is_refused_whatever_it_is_called(string text) =>
        Assert.Equal("logo_unsupported_type", TenantLogoPolicy.Error(Encoding.UTF8.GetBytes(text), out _));

    [Fact]
    public void Size_limits_are_checked_on_bytes_and_pixels()
    {
        Assert.Equal("logo_empty", TenantLogoPolicy.Error([], out _));
        var big = new byte[TenantLogoPolicy.MaxBytes + 1]; Png(240, 64).CopyTo(big, 0);
        Assert.Equal("logo_too_large", TenantLogoPolicy.Error(big, out _));
        Assert.Equal("logo_dimensions", TenantLogoPolicy.Error(Png(8, 8), out _));
        Assert.Equal("logo_dimensions", TenantLogoPolicy.Error(Png(4000, 64), out _));
        Assert.Equal("logo_dimensions", TenantLogoPolicy.Error(Png(240, 600), out var none)); Assert.Null(none);
        Assert.Null(TenantLogoPolicy.Error(Png(TenantLogoPolicy.MaxWidth, TenantLogoPolicy.MaxHeight), out _));
    }

    [Fact]
    public void A_damaged_jpeg_header_is_refused_and_never_read_beyond_its_end()
    {
        Assert.Null(TenantLogoPolicy.Read([0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x40]));
        Assert.Null(TenantLogoPolicy.Read([0xFF, 0xD8, 0x00, 0x00]));
        Assert.Null(TenantLogoPolicy.Read([0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x02]));
    }

    [Fact]
    public void The_wire_carries_base64_within_the_byte_limit_and_names_the_recommended_sizes()
    {
        Assert.Equal(Png(64, 64), TenantBrandingEndpoints.Decode(Convert.ToBase64String(Png(64, 64))));
        Assert.Null(TenantBrandingEndpoints.Decode("%%% not base64"));
        Assert.Null(TenantBrandingEndpoints.Decode(Convert.ToBase64String(new byte[TenantLogoPolicy.MaxBytes + 3000])));
        Assert.Null(TenantBrandingEndpoints.Decode(null));
        var limits = TenantBrandingEndpoints.Limits;
        Assert.Equal((240, 64, 64, 128 * 1024), (limits.WideWidth, limits.WideHeight, limits.Square, limits.MaxBytes));
        Assert.Equal(["image/png", "image/jpeg"], limits.Types);
    }

    [Fact]
    public void Only_a_draft_is_discarded_and_only_by_a_person()
    {
        var person = Guid.NewGuid();
        Assert.Null(CompanyRulePolicy.Discard(CompanyRulePolicy.Draft, person, person, false));
        Assert.Equal("invalid_state", CompanyRulePolicy.Discard(CompanyRulePolicy.Approved, person, person, true));
        Assert.Equal("invalid_state", CompanyRulePolicy.Discard(CompanyRulePolicy.Superseded, person, person, true));
        Assert.Equal("invalid_state", CompanyRulePolicy.Discard(CompanyRulePolicy.Withdrawn, person, person, true));
        Assert.Equal("separation_of_duties", CompanyRulePolicy.Discard(CompanyRulePolicy.Draft, Guid.Empty, Guid.Empty, true));
    }
}
