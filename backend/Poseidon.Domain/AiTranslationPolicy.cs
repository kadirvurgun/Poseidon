namespace Poseidon.Domain;

// UXF-02 (user feedback 21.12.2026): definition texts carry a Turkish and an English wording; "AI ile çevir" fills the English one from the
// Turkish one. The tenant setting "Yapay zekâ ile çeviri" (ai.translation.enabled) gates the endpoint and the button. The translation is a
// proposal the person edits before saving: it is never stored by the service, decides nothing and is never shown as verified text.
public static class AiTranslationPolicy
{
    public const string ParameterKey = "ai.translation.enabled";
    public const string TitleTr = "Yapay zekâ ile çeviri", TitleEn = "AI translation";
    public const string DescriptionTr = "Tanım ekranlarında Türkçe metnin yanında \"AI ile çevir\" düğmesini gösterir; düğme İngilizce karşılığı yapay zekâ ile önerir. Öneri kaydetmeden önce düzeltilebilir.";
    public const string DescriptionEn = "Shows the \"Translate with AI\" button next to the Turkish text on definition screens; the button proposes the English wording. The proposal can be edited before saving.";
    public const int MaxText = 2000;
    public const int PersonPerHour = 120, CompanyPerHour = 2000;
    public static readonly string[] Languages = ["tr", "en"];
    public const string SourceDefault = "DEFAULT", SourceTenant = "TENANT";
    // Closed refusal codes of the translation endpoint (SecurityEventCodes lists them; the text is never logged).
    public const string Disabled = "translation_disabled", Unavailable = "translation_unavailable", Refused = "translation_refused", Busy = "translation_busy";
    // QA PR #82: the Copilot conversation sends short texts of company records to the configured AI service. The company's consent switch
    // "Yapay zekâ asistanı (sohbet)" (ai.chat.enabled) follows the same default rule as translation: on while an AI service is configured.
    public const string ChatParameterKey = "ai.chat.enabled", ChatDisabled = "copilot_disabled";
    public static readonly string[] Codes = [Disabled, Unavailable, Refused, Busy, ChatDisabled];
    // Translations running at once per tenant (as CopilotRateLimiter.Enter): one more is answered 429 translation_busy instead of piling up on the service.
    public const int ConcurrentPerTenant = 4;

    // Null when the request may be translated; otherwise the closed field error.
    public static string? Validate(string? text, string? from, string? to)
    {
        if (from == null || to == null || !Languages.Contains(from) || !Languages.Contains(to) || from == to) return "invalid_language";
        if (text == null) return "text_required";
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return "text_required";
        if (trimmed.Length > MaxText) return "text_too_long";
        if (trimmed.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) return "text_invalid";
        return null;
    }

    // The effective switch: off while no AI service is configured on the server; otherwise the tenant's choice, by default on.
    public static bool Enabled(bool? tenantChoice, bool providerReady) => providerReady && (tenantChoice ?? true);
    // Translation helps someone who writes a definition: a human session with write attribution and at least one write-class permission.
    public static bool MayTranslate(IReadOnlyCollection<string> permissions, bool hasWriteAttribution, bool impersonated) =>
        hasWriteAttribution && !impersonated && permissions.Any(p => p.EndsWith(".write", StringComparison.Ordinal) || p.EndsWith(".draft", StringComparison.Ordinal) ||
            p.EndsWith(".manage", StringComparison.Ordinal) || p.EndsWith(".approve", StringComparison.Ordinal));
}

// The optional English wording of a definition text (UXF-02). Null or blank = not recorded; never derived from the Turkish text by the server.
public static class BilingualText
{
    public static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    public static void Validate(Dictionary<string, string[]> errors, string field, string? value, int max)
    {
        if (value == null || string.IsNullOrWhiteSpace(value)) return;
        var trimmed = value.Trim();
        if (trimmed.Length > max) errors[field] = ["too_long"];
        else if (trimmed.Any(char.IsControl)) errors[field] = ["invalid_text"];
    }
}
