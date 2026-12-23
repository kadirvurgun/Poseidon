using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UXF-02: "AI ile çevir" of definition texts, its tenant switch ai.translation.enabled and the optional English wording.
public sealed class AiTranslationPolicyTests
{
    [Fact]
    [Trait("Requirement", "UXF-02")]
    public void Request_is_one_bounded_text_between_turkish_and_english()
    {
        Assert.Null(AiTranslationPolicy.Validate("Römorkör tipi", "tr", "en"));
        Assert.Null(AiTranslationPolicy.Validate("Tug type", "en", "tr"));
        Assert.Null(AiTranslationPolicy.Validate("Satır 1\nSatır 2\tsekme", "tr", "en"));
        Assert.Null(AiTranslationPolicy.Validate(new string('a', AiTranslationPolicy.MaxText), "tr", "en"));
        Assert.Equal("text_too_long", AiTranslationPolicy.Validate(new string('a', AiTranslationPolicy.MaxText + 1), "tr", "en"));
        Assert.Equal("text_required", AiTranslationPolicy.Validate("   ", "tr", "en"));
        Assert.Equal("text_required", AiTranslationPolicy.Validate(null, "tr", "en"));
        Assert.Equal("text_invalid", AiTranslationPolicy.Validate("a\u0000b", "tr", "en"));
        Assert.Equal("invalid_language", AiTranslationPolicy.Validate("x", "tr", "tr"));
        Assert.Equal("invalid_language", AiTranslationPolicy.Validate("x", "tr", "de"));
        Assert.Equal("invalid_language", AiTranslationPolicy.Validate("x", "TR", "en"));
        Assert.Equal("invalid_language", AiTranslationPolicy.Validate("x", null, "en"));
    }

    [Fact]
    [Trait("Requirement", "UXF-02")]
    public void Switch_defaults_to_on_with_a_configured_service_and_is_always_off_without_one()
    {
        Assert.True(AiTranslationPolicy.Enabled(null, providerReady: true));
        Assert.True(AiTranslationPolicy.Enabled(true, providerReady: true));
        Assert.False(AiTranslationPolicy.Enabled(false, providerReady: true));
        // A keyless server (TEST_EXTRACT or no Copilot section) never offers a translation, whatever the company chose.
        Assert.False(AiTranslationPolicy.Enabled(null, providerReady: false));
        Assert.False(AiTranslationPolicy.Enabled(true, providerReady: false));
        Assert.Equal("ai.translation.enabled", AiTranslationPolicy.ParameterKey);
        Assert.Equal("Yapay zekâ ile çeviri", AiTranslationPolicy.TitleTr);
    }

    [Fact]
    [Trait("Requirement", "UXF-02")]
    public void Only_a_writer_of_a_human_session_may_translate()
    {
        Assert.True(AiTranslationPolicy.MayTranslate(["directory.read", "directory.write"], true, false));
        Assert.True(AiTranslationPolicy.MayTranslate(["config.draft"], true, false));
        Assert.False(AiTranslationPolicy.MayTranslate(["directory.read", "audit.read"], true, false));
        Assert.False(AiTranslationPolicy.MayTranslate(["directory.write"], false, false));
        // An impersonated (login-as) session is read-only.
        Assert.False(AiTranslationPolicy.MayTranslate(["directory.write"], true, true));
    }

    [Fact]
    [Trait("Requirement", "UXF-02")]
    public void English_wording_is_optional_bounded_and_normalized()
    {
        var errors = new Dictionary<string, string[]>();
        BilingualText.Validate(errors, "nameEn", null, 120);
        BilingualText.Validate(errors, "nameEn", "  ", 120);
        BilingualText.Validate(errors, "nameEn", new string('a', 120), 120);
        Assert.Empty(errors);
        BilingualText.Validate(errors, "nameEn", new string('a', 121), 120);
        Assert.Equal(["too_long"], errors["nameEn"]);
        errors.Clear();
        BilingualText.Validate(errors, "nameEn", "Tug\nType", 120);
        Assert.Equal(["invalid_text"], errors["nameEn"]);
        Assert.Null(BilingualText.Normalize("   "));
        Assert.Equal("Harbour tug", BilingualText.Normalize("  Harbour tug "));
        Assert.All(AiTranslationPolicy.Codes, c => Assert.Matches("^[a-z_]+$", c));
    }
}
