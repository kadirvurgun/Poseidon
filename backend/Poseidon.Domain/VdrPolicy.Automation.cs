using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// PS-VDR-AN-01 rev 1.0 phases 2 and 3 (G22 settings), opened by the product owner on 23.12.2026 ("aç devam et, her şey %100 olsun").
// That is a product decision only: no expert or safety sign-off is implied or recorded. Both switches stay OFF until a company setting
// proposed by one person is approved by a different person (maker-checker, the OFF-09 setting pattern).
//   Phase 2, read-only automatic intake: an onboard export (POSEIDON_DERIVED_CSV_1) uploaded by the drop-folder agent or a person. The bytes
//   are checked against the declared SHA-256, scanned by the operator's clamd (SecureFiles path), taken once per device and digest, and the
//   resulting timeline stays "automatically received, not reviewed" until a human looks at it. Nothing is ever written to the recorder.
//   Phase 3, AI summary: a draft written by the configured Copilot service from the derived timeline only, with citations to the rows it
//   was given. It is labelled as an AI draft, never a safety or accident assessment, it changes no state and it is stored nowhere.
public static partial class VdrPolicy
{
    // ---- G22 company setting --------------------------------------------------------------------------------------------------
    // AiObservationText: free-text observations of tug logs and "other" entries may go to the model, after redaction. Statements of the
    // master or a witness never do (they are personal accounts), and audio never leaves the vessel in any phase.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record SettingContent([property: JsonRequired] bool AutomaticIntake, [property: JsonRequired] bool AiSummary, [property: JsonRequired] bool AiObservationText,
        string? IntakeConsentRef)
    { public override string ToString() => nameof(SettingContent); }
    public static readonly SettingContent SettingDefault = new(false, false, false, null);
    public const string SettingDraftPermission = "vdr.settings.draft", SettingApprovePermission = "vdr.settings.approve";

    // Field-path errors; empty when the proposal may be stored. Automatic intake creates derived copies, so it needs the recorded share
    // consent (G09) the copies will cite; observation text is a refinement of the AI summary and means nothing without it.
    public static Dictionary<string, string[]> SettingErrors(SettingContent? c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (c == null) { errors["content"] = ["invalid_request"]; return errors; }
        if (c.IntakeConsentRef != null && (!Text(c.IntakeConsentRef, 1, MaxRef) || c.IntakeConsentRef.Trim() != c.IntakeConsentRef)) errors["intakeConsentRef"] = ["invalid_reference"];
        else if (c.AutomaticIntake && c.IntakeConsentRef == null) errors["intakeConsentRef"] = ["share_consent_required"];
        else if (!c.AutomaticIntake && c.IntakeConsentRef != null) errors["intakeConsentRef"] = ["invalid_request"];
        if (c.AiObservationText && !c.AiSummary) errors["aiObservationText"] = ["invalid_request"];
        return errors;
    }
    public static string SettingHash(Guid id, long revision, SettingContent c) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { id, revision, c.AutomaticIntake, c.AiSummary, c.AiObservationText, c.IntakeConsentRef })))).ToLowerInvariant();

    // ---- phase 2 automatic intake ---------------------------------------------------------------------------------------------
    // AUTO_RECEIVED_UNREVIEWED: in the timeline with that mark; HUMAN_REVIEWED: a person looked at it (still not verified evidence, E05 decides);
    // REJECTED: a person kept it out of the timeline and the reviews; QUARANTINED: digest or scan failed, nothing was read from it.
    public const string IntakeUnreviewed = "AUTO_RECEIVED_UNREVIEWED", IntakeReviewed = "HUMAN_REVIEWED", IntakeRejected = "REJECTED", IntakeQuarantined = "QUARANTINED";
    public static readonly string[] IntakeStates = [IntakeUnreviewed, IntakeReviewed, IntakeRejected, IntakeQuarantined];
    public const string IntakeAccept = "ACCEPT_FOR_REVIEW", IntakeReject = "REJECT";
    public static readonly string[] IntakeDecisions = [IntakeAccept, IntakeReject];
    // The shared transport takes at most 256 KiB of JSON; base64 adds a third. A longer export is split by the agent into several files.
    public const int MaxIntakeBytes = 180 * 1024, MaxIntakeSamples = 5000;
    public const string IntakeMapping = SyntheticCsv + "/auto-1";
    public const string IntakeHeader = "channel,seq,source_time,value,text,unit,quality";
    public static readonly string[] IntakeErrors = ["HASH_MISMATCH", "SCAN_FAILED"];

    public sealed record CsvRow(string Channel, long Seq, string SourceTime, decimal? Value, string? Text, string? Unit, string Quality);
    // Strict UTF-8 CSV without quoting: the header above, then one sample per line. Audio and reference-only channels are counted and never
    // kept (a transcript in a text column is audio content too). Null: the file is not this format and nothing of it is used.
    public static (CsvRow[] Rows, int Excluded, bool HadAudio)? ParseIntake(byte[] bytes)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); } catch (DecoderFallbackException) { return null; }
        if (text.Length > 0 && text[0] == (char)0xFEFF) text = text[1..];
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        if (lines.Length < 2 || lines[0] != IntakeHeader) return null;
        var rows = new List<CsvRow>(); var excluded = 0; var audio = false;
        foreach (var line in lines.Skip(1))
        {
            if (line.Length == 0) continue;
            var f = line.Split(',');
            if (f.Length != 7 || f.Any(x => x.Any(char.IsControl))) return null;
            if (In(f[0], ReferenceOnlyChannels)) { excluded++; audio |= In(f[0], AudioChannels); continue; }
            if (!long.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seq) || seq <= 0) return null;
            decimal? value = null;
            if (f[3].Length > 0) { if (!decimal.TryParse(f[3], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return null; value = v; }
            if (f[2].Length is 0 or > 40 || f[0].Length is 0 or > 40 || f[4].Length > 200 || f[5].Length > 16 || !In(f[6], Qualities)) return null;
            rows.Add(new(f[0], seq, f[2], value, f[4].Length == 0 ? null : f[4], f[5].Length == 0 ? null : f[5], f[6]));
            if (rows.Count > MaxIntakeSamples) return null;
        }
        if (rows.Select(r => (r.Channel, r.Seq)).Distinct().Count() != rows.Count) return null;
        return ([.. rows], excluded, audio);
    }
    public static string Sha256Of(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    // A person decides about an automatic intake; the agent or person who uploaded it never does (maker-checker), and a reason is required to reject.
    public static string? IntakeDecisionRefusal(string state, string decision, Guid actor, Guid receivedBy, string? note)
    {
        if (!In(decision, IntakeDecisions) || !Optional(note, MaxText) || decision == IntakeReject && !Text(note, MinReason, MaxText)) return "invalid_request";
        if (state != IntakeUnreviewed) return "invalid_state";
        return actor == receivedBy ? "separation_of_duties" : null;
    }

    // ---- phase 3 AI summary ---------------------------------------------------------------------------------------------------
    public const string AiLabel = "AI_DRAFT_NOT_A_SAFETY_ASSESSMENT";
    public const int AiMaxRecords = 20, AiRowsPerRecord = 60;
    public const string AiTimelineGroup = "VDR_TIMELINE", AiObservationGroup = "VDR_OBSERVATION_TEXT";
    public static bool PersonalStatement(string source) => source is MasterStatement or WitnessStatement;

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Email();
    [GeneratedRegex(@"\+?\d[\d ()-]{6,}\d", RegexOptions.CultureInvariant)]
    private static partial Regex Phone();
    // Capitalised word pairs ("Ahmet Yılmaz", "Capt. John Smith") are treated as possible names.
    [GeneratedRegex(@"(?:\b(?:Capt|Kpt|Mr|Mrs|Ms)\.\s?)?\b\p{Lu}\p{Ll}+(?:\s+\p{Lu}\p{Ll}+)+\b", RegexOptions.CultureInvariant)]
    private static partial Regex Name();
    // A rank or role followed by a word ("C/O Ahmet", "Bosun Ali", "Kaptan Veli", "pilot SMITH") names a person.
    [GeneratedRegex(@"(?:(?<![\p{L}/])(?:capt|kpt|kaptan|master|pilot|kılavuz|bosun|lostromo|oow|ab|mate|officer|zabit|chief|c/o|2/o|3/o|c/e|2/e|3/e|ch\.?\s?eng)\.?)\s+\p{L}[\p{L}'-]*(?:\s+\p{Lu}[\p{L}'-]*)?", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex RankName();
    // Upper-case word runs ("AHMET YILMAZ"), as ship logs often write names.
    [GeneratedRegex(@"\b\p{Lu}{2,}(?:\s+\p{Lu}{2,})+\b", RegexOptions.CultureInvariant)]
    private static partial Regex UpperRun();
    // Best-effort data minimisation before anything goes to the model: e-mail addresses, phone-like numbers, a rank followed by a word, capitalised
    // word pairs and upper-case word runs are replaced. It is rule based and over-removes on purpose; it is not a full privacy review.
    // upperRuns: false for recorder sample text, where upper case is the alarm vocabulary ("STEERING GEAR FAILURE"), not a name.
    public static string Redact(string text, bool upperRuns = true)
    {
        var x = Name().Replace(RankName().Replace(Phone().Replace(Email().Replace(text, "[e-mail]"), "[number]"), "[redacted]"), "[redacted]");
        return upperRuns ? UpperRun().Replace(x, "[redacted]") : x;
    }
    public const int AiMaxEntryRecords = 8;

    // Closed audit codes of phases 2 and 3 (SecurityEventCodes): refusals and what went to the model, never content.
    public static readonly string[] AutomationCodes = ["vdr_intake_disabled", "vdr_ai_disabled", "intake_duplicate", "intake_format_invalid", "intake_too_large", "intake_not_reviewed",
        .. CopilotPolicy.Providers.SelectMany(p => new[] { CopilotPolicy.Sent(p, AiTimelineGroup), CopilotPolicy.Sent(p, AiObservationGroup) })];
}
