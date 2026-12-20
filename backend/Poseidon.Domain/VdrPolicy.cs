using System.Globalization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// PS-VDR-AN-01 rev 1.0 (test-po/5, 21.12.2026) Phase 1: VDR device profile and annual test (E01, G01-G02), record preservation task (E02, G03-G04),
// package receipt and integrity (E03, G05-G06), manoeuvre timeline (E04, G07-G10), evidence review (E05, G11-G12), source status (E06, G13-G14)
// and the DPA figures (E07, G15). POSEIDON never sends a command to the device, never preserves a recording by itself, never uploads the raw
// package and never decides blame, applicability or a legal period. Automatic intake (Phase 2) and AI summaries (Phase 3) are switched off.
public static partial class VdrPolicy
{
    public const string SourceVersion = "PS-VDR-AN-01/1.0";

    // ---- E01 device profile -------------------------------------------------------------------------------------------------
    public const string Vdr = "VDR", SVdr = "S_VDR", NoDevice = "NONE", Unknown = "UNKNOWN";
    public static readonly string[] DeviceStatuses = [Vdr, SVdr, NoDevice, Unknown];
    public const string ChannelPresent = "PRESENT", ChannelAbsent = "ABSENT", ChannelUnverified = "UNVERIFIED";
    public static readonly string[] ChannelSupport = [ChannelPresent, ChannelAbsent, ChannelUnverified];
    // Applicability is the regulatory person's reasoned assessment (SOLAS V/20 and national rules). Without one it stays REVIEW_REQUIRED;
    // "no device" never makes an exemption by itself (T09).
    public const string Required = "REQUIRED", OutOfScope = "OUT_OF_SCOPE", Exempted = "DOCUMENTED_EXEMPTION", ReviewRequired = "REVIEW_REQUIRED";
    public static readonly string[] Applicability = [Required, OutOfScope, Exempted, ReviewRequired];
    public const string TestPassed = "PASSED", TestFailed = "FAILED", TestUnknown = "UNKNOWN";
    public static readonly string[] TestResults = [TestPassed, TestFailed, TestUnknown];
    // What the software can say about the certificate of a test: MISSING (number or evidence absent) or DECLARED. It never says VALID (T01).
    public const string CertificateMissing = "MISSING", CertificateDeclared = "DECLARED";
    public static readonly string[] TestTaskStates = ["OPEN", "DONE", "CANCELLED"];

    // ---- channels (G09) -----------------------------------------------------------------------------------------------------
    // Closed catalogue. Command and feedback, port and starboard, SOG and STW, heading and COG are separate channels and never merged.
    public static readonly string[] Channels =
    [
        "POSITION_LAT", "POSITION_LON", "SOG", "STW", "HEADING", "COG", "RATE_OF_TURN",
        "RUDDER_ORDER", "RUDDER_FEEDBACK", "RUDDER_ORDER_PORT", "RUDDER_FEEDBACK_PORT", "RUDDER_ORDER_STBD", "RUDDER_FEEDBACK_STBD",
        "ENGINE_ORDER", "ENGINE_FEEDBACK", "ENGINE_ORDER_PORT", "ENGINE_FEEDBACK_PORT", "ENGINE_ORDER_STBD", "ENGINE_FEEDBACK_STBD",
        "THRUSTER_BOW", "THRUSTER_STERN", "AZIMUTH_ORDER", "AZIMUTH_FEEDBACK",
        "AIS_TARGET", "ALARM", "WIND_SPEED", "WIND_DIRECTION", "DEPTH",
        "TOWLINE_EVENT", "WINCH_LOAD",
        // Reference-only (manufacturer player) and audio channels: never converted, previewed, transcribed or sent ashore in Phase 1.
        "RADAR_IMAGE", "ECDIS_IMAGE", "BRIDGE_AUDIO", "VHF_AUDIO"
    ];
    public static readonly string[] AudioChannels = ["BRIDGE_AUDIO", "VHF_AUDIO"];
    public static readonly string[] ReferenceOnlyChannels = ["RADAR_IMAGE", "ECDIS_IMAGE", "BRIDGE_AUDIO", "VHF_AUDIO"];
    public static bool Convertible(string channel) => In(channel, Channels) && !In(channel, ReferenceOnlyChannels);

    // ---- E02 preservation task ----------------------------------------------------------------------------------------------
    public const string Assessment = "ASSESSMENT", Awaiting = "AWAITING_CONFIRMATION", Reported = "CONFIRMATION_REPORTED", Verified = "CONFIRMATION_VERIFIED",
        NotPreserved = "NOT_PRESERVED", NotApplicable = "NOT_APPLICABLE";
    public static readonly string[] TaskStates = [Assessment, Awaiting, Reported, Verified, NotPreserved, NotApplicable];
    public static readonly string[] OpenTaskStates = [Assessment, Awaiting, Reported];
    public static bool IsOpen(string state) => In(state, OpenTaskStates);
    // Statement kinds: what a person declared. A statement is never changed; a correction is a new statement pointing at the old one.
    public const string ConfirmNeed = "CONFIRM_NEED", Report = "REPORT", Verify = "VERIFY", Return = "RETURN", DeclareNotPreserved = "NOT_PRESERVED",
        DeclareNotApplicable = "NOT_APPLICABLE", ExceptionReview = "EXCEPTION_REVIEW";
    public static readonly string[] StatementKinds = [ConfirmNeed, Report, Verify, Return, DeclareNotPreserved, DeclareNotApplicable, ExceptionReview];
    public static readonly string[] Methods = ["MANUFACTURER_SAVE_FUNCTION", "REMOVABLE_MEDIA_COPY", "LONG_TERM_MEDIUM_RETAINED", "POWER_KEPT_PER_PROCEDURE", "OTHER"];

    // The next state of a task after one statement, or a refusal code. reporter: who made the REPORT now pending (null if none).
    public static (string? Next, string? Refusal) Transition(string state, string kind, Guid actor, Guid? reporter, bool hasEvidence)
    {
        if (!In(kind, StatementKinds)) return (null, "invalid_request");
        return (state, kind) switch
        {
            (Assessment, ConfirmNeed) => (Awaiting, null),
            (Assessment or Awaiting, Report) => hasEvidence ? (Reported, null) : (null, "evidence_required"),
            (Reported, Verify) => reporter == actor ? (null, "separation_of_duties") : hasEvidence ? (Verified, null) : (null, "evidence_required"),
            // Missing proof sends the task back with a reason; the reporter cannot return his own report either.
            (Reported, Return) => reporter == actor ? (null, "separation_of_duties") : (Awaiting, null),
            (Assessment or Awaiting or Reported, DeclareNotPreserved) => (NotPreserved, null),
            (Assessment or Awaiting, DeclareNotApplicable) => (NotApplicable, null),
            // The DPA records the gap and the next step; the outcome stays NOT_PRESERVED (an exception is never turned into success).
            (NotPreserved, ExceptionReview) => (NotPreserved, null),
            _ => (null, "invalid_state")
        };
    }

    // ---- E03 package --------------------------------------------------------------------------------------------------------
    public const string Audio = "AUDIO", NoAudio = "NO_AUDIO", UnknownContent = "UNKNOWN";
    public static readonly string[] ContentClasses = [Audio, NoAudio, UnknownContent];
    public const string Queued = "QUEUED", Verifying = "VERIFYING", Quarantined = "QUARANTINED", ReadyForReview = "READY_FOR_REVIEW", ReferenceOnly = "REFERENCE_ONLY";
    public static readonly string[] PackageStates = [Queued, Verifying, Quarantined, ReadyForReview, ReferenceOnly];
    // SOURCE_MATCHED: the manufacturer tool gave a digest and it equals the one computed on board. FIRST_RECEIPT: no source digest existed;
    // the first receipt digest is kept and nothing earlier is treated as verified (G05 step 3).
    public const string SourceMatched = "SOURCE_MATCHED", FirstReceipt = "FIRST_RECEIPT", Mismatch = "HASH_MISMATCH";
    public static readonly string[] HashBases = [SourceMatched, FirstReceipt, Mismatch];
    public static readonly string[] ScanResults = ["CLEAN", "INFECTED", "NOT_SCANNED", "SCAN_FAILED"];
    // Formats with an approved mapping in this build. Everything else is kept as an evidence reference only (G05 step 4).
    public const string SyntheticCsv = "POSEIDON_DERIVED_CSV_1";
    public static readonly string[] SupportedFormats = [SyntheticCsv];
    public const long MaxPackageBytes = 64L * 1024 * 1024 * 1024; // 64 GiB declared size limit (G22 default, company may lower)

    // Received state from what the board computed. A digest difference or a failed scan quarantines; an unknown format is a reference only.
    public static (string State, string HashBasis, string? Error) Receive(string sha256, string? sourceSha256, string scan, string format)
    {
        if (sourceSha256 != null && !string.Equals(sha256, sourceSha256, StringComparison.OrdinalIgnoreCase)) return (Quarantined, Mismatch, "HASH_MISMATCH");
        var basis = sourceSha256 == null ? FirstReceipt : SourceMatched;
        if (scan is "INFECTED" or "SCAN_FAILED") return (Quarantined, basis, "SCAN_FAILED");
        if (!In(format, SupportedFormats)) return (ReferenceOnly, basis, "PROFILE_MISMATCH");
        return (scan == "CLEAN" ? ReadyForReview : Verifying, basis, null);
    }

    // A derived (working) copy may go ashore only from a classified package with a recorded consent; it never carries an audio or reference channel.
    public static string? CopyRefusal(string packageState, string contentClass, string? consentRef, IReadOnlyCollection<string> channels)
    {
        if (packageState != ReadyForReview) return packageState == Quarantined ? "package_quarantined" : "package_not_ready";
        if (contentClass == UnknownContent) return "content_class_unknown";
        if (string.IsNullOrWhiteSpace(consentRef)) return "share_consent_required";
        if (channels.Count == 0 || channels.Count > Channels.Length || channels.Distinct().Count() != channels.Count) return "invalid_request";
        if (channels.Any(c => !Convertible(c))) return "channel_not_convertible";
        return null;
    }

    // ---- samples and time (G09-G10) -----------------------------------------------------------------------------------------
    public const string Measured = "MEASURED", Missing = "MISSING", Invalid = "INVALID", Undefined = "UNDEFINED";
    public static readonly string[] Qualities = [Measured, Missing, Invalid, Undefined];
    public const string Exact = "EXACT", Approximate = "APPROXIMATE", TimeUnknown = "UNKNOWN";
    public static readonly string[] TimeQualities = [Exact, Approximate, TimeUnknown];
    public const int MaxSamplesPerChunk = 1000, MaxChunks = 1000;

    [GeneratedRegex(@"\A(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,6})?)(Z|[+-]\d{2}:\d{2})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceTime();

    // The source value is kept as written. With a zone (Z or an offset) it has a UTC instant; without one it goes to the "time unknown" list,
    // never to an assumed zone. 13:14:18+03:00 without a correction is 10:14:18 UTC (G10).
    public static bool ParseSourceTime(string? text, out DateTimeOffset? utc, out int? offsetMinutes)
    {
        utc = null; offsetMinutes = null;
        if (text == null || text.Length > 40) return false;
        var m = SourceTime().Match(text);
        if (!m.Success) return false;
        if (!DateTime.TryParseExact(m.Groups[1].Value, ["yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFF"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return false;
        if (!m.Groups[2].Success) return true;
        var zone = m.Groups[2].Value;
        var offset = zone == "Z" ? TimeSpan.Zero : new TimeSpan(int.Parse(zone[1..3], CultureInfo.InvariantCulture), int.Parse(zone[4..6], CultureInfo.InvariantCulture), 0) * (zone[0] == '-' ? -1 : 1);
        if (offset.Duration() > TimeSpan.FromHours(14)) return false;
        offsetMinutes = (int)offset.TotalMinutes;
        utc = new DateTimeOffset(local, offset).ToUniversalTime();
        return true;
    }

    // A proven correction is added to the UTC value, with its direction, basis and approver kept in the review (G10).
    public static DateTimeOffset? Corrected(DateTimeOffset? utc, int correctionSeconds) => utc?.AddSeconds(correctionSeconds);

    // Value checks per channel: a position out of range or a non-number is INVALID, never zero; a missing measurement stays empty (T15).
    public static string SampleQuality(string channel, decimal? number, string? text, string declared)
    {
        if (declared is Missing or Undefined) return number == null && text == null ? declared : Invalid;
        if (number == null && text == null) return Missing;
        return channel switch
        {
            "POSITION_LAT" when number is null or < -90 or > 90 => Invalid,
            "POSITION_LON" when number is null or < -180 or > 180 => Invalid,
            "HEADING" or "COG" or "WIND_DIRECTION" or "AZIMUTH_ORDER" or "AZIMUTH_FEEDBACK" when number is null or < 0 or >= 360 => Invalid,
            "SOG" or "STW" or "WIND_SPEED" or "DEPTH" or "WINCH_LOAD" when number is < 0 => Invalid,
            _ => declared == Invalid ? Invalid : Measured
        };
    }

    // Exact order and delay are offered only when every entry of the range has a zone-resolved, exact time (G10, T13).
    public static bool ExactOrdering(IEnumerable<string> timeQualities) => timeQualities.All(q => q == Exact);

    // ---- timeline entries from other sources (E04) --------------------------------------------------------------------------
    public const string TugLog = "TUG_LOG", MasterStatement = "MASTER_STATEMENT", JobSummary = "JOB_SUMMARY", WitnessStatement = "WITNESS_STATEMENT", OtherSource = "OTHER";
    public static readonly string[] EntrySources = [TugLog, MasterStatement, JobSummary, WitnessStatement, OtherSource];
    // A job summary value (e.g. the highest tow load) has no second: it is never placed on the time axis (T04).
    public static string? EntryRefusal(string source, string? sourceTime, string timeQuality, Guid? tugJob)
    {
        if (!In(source, EntrySources) || !In(timeQuality, TimeQualities)) return "invalid_request";
        if (source == JobSummary && (sourceTime != null || timeQuality != TimeUnknown)) return "summary_has_no_time";
        if (source is TugLog or JobSummary && tugJob == null) return "tug_job_required";
        if (timeQuality == TimeUnknown != (sourceTime == null)) return "invalid_request";
        // EXACT needs a time that names its zone; a time without one is never placed on the UTC line and so cannot be exact.
        if (timeQuality == Exact && sourceTime != null && (!ParseSourceTime(sourceTime, out var utc, out _) || utc == null)) return "occurred_at_invalid";
        return null;
    }

    // ---- E05 review ---------------------------------------------------------------------------------------------------------
    public const string ReviewDraft = "DRAFT", ReviewSubmitted = "SUBMITTED", ReviewVerified = "VERIFIED", ReviewReturned = "RETURNED";
    public static readonly string[] ReviewStates = [ReviewDraft, ReviewSubmitted, ReviewVerified, ReviewReturned];
    public static string? ReviewDecisionRefusal(string state, string decision, Guid actor, Guid author, string? reason)
    {
        if (decision is not ("SUBMIT" or "VERIFY" or "RETURN") || !Text(reason, decision == "SUBMIT" ? 0 : MinReason, MaxText)) return "invalid_request";
        if (decision == "SUBMIT") return state == ReviewDraft ? actor == author ? null : "separation_of_duties" : "invalid_state";
        if (state != ReviewSubmitted) return "invalid_state";
        // The researcher never approves his own output (G11).
        return actor == author ? "separation_of_duties" : null;
    }

    // ---- E07 figures --------------------------------------------------------------------------------------------------------
    // Verified ratio: verified / tasks that needed preservation (NOT_APPLICABLE excluded, NOT_PRESERVED included). Zero denominator: no data (T23).
    public static decimal? VerifiedRatio(int verified, int needed) => needed == 0 ? null : Math.Round(100m * verified / needed, 1, MidpointRounding.AwayFromZero);

    // ---- settings (G22) -----------------------------------------------------------------------------------------------------
    // Phase 2 automatic intake and Phase 3 AI summary are separate switches; both are off in this build and no request can turn them on.
    public const bool AutomaticIntakeEnabled = false, AiSummaryEnabled = false;

    // ---- permissions (G17, 54.02 register) ----------------------------------------------------------------------------------
    public const string ProfileRead = "vdr.profile.read", ProfileEdit = "vdr.profile.edit", ApplicabilityAssess = "vdr.applicability.assess",
        TaskOpen = "vdr.task.open", TaskReport = "vdr.task.report", TaskVerify = "vdr.task.verify", PackageImport = "vdr.package.import",
        TimelineRead = "vdr.timeline.read", FindingDraft = "vdr.finding.draft", DashboardRead = "vdr.dashboard.read", ExceptionReviewPermission = "vdr.exception.review";
    public static readonly string[] Permissions = [ProfileRead, ProfileEdit, ApplicabilityAssess, TaskOpen, TaskReport, TaskVerify, PackageImport, TimelineRead, FindingDraft, DashboardRead, ExceptionReviewPermission];

    // ---- shared shape -------------------------------------------------------------------------------------------------------
    public const int MaxText = 4000, MinReason = 10, MaxRef = 500, MaxName = 200;
    public static bool In(string? value, string[] allowed) => value != null && allowed.Contains(value, StringComparer.Ordinal);
    private static bool Clean(string value) => !value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'));
    public static bool Text(string? value, int min, int max) => min == 0 && value == null || value != null && value.Trim().Length >= min && value.Length <= max && Clean(value);
    public static bool Optional(string? value, int max) => value == null || value.Length <= max && Clean(value);
    public static bool Sha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    public sealed record ChannelSupportItem(string Channel, string Support);

    // Device draft: every provided value is closed and bounded. A device that is absent or unknown needs an explanation and a source date (G01).
    public static string[] DeviceMissing(string status, string? reason, DateOnly? sourceDate, string? manufacturer, string? model, string? serial, DateOnly? installed, string? fileProfile, string? profileVersion)
    {
        var missing = new List<string>();
        if (status is NoDevice or Unknown) { if (string.IsNullOrWhiteSpace(reason)) missing.Add("status_reason"); if (sourceDate == null) missing.Add("status_source_date"); }
        if (status is Vdr or SVdr)
        {
            if (string.IsNullOrWhiteSpace(manufacturer)) missing.Add("manufacturer");
            if (string.IsNullOrWhiteSpace(model)) missing.Add("model");
            if (string.IsNullOrWhiteSpace(serial)) missing.Add("serial_no");
            if (installed == null) missing.Add("installed_on");
            // Automatic reading needs a verified model and file profile version; without them the file is kept as evidence only.
            if (string.IsNullOrWhiteSpace(fileProfile) || string.IsNullOrWhiteSpace(profileVersion)) missing.Add("file_profile");
        }
        return [.. missing];
    }

    public static bool ValidChannelSupport(IReadOnlyCollection<ChannelSupportItem>? items) => items != null && items.Count <= Channels.Length &&
        items.All(i => i != null && In(i.Channel, Channels) && In(i.Support, ChannelSupport)) && items.Select(i => i.Channel).Distinct().Count() == items.Count;

    // Applicability: an exemption needs the exemption document reference; a decision other than REVIEW_REQUIRED needs a reasoned basis.
    public static string? ApplicabilityRefusal(string state, string? basis, string? exemptionRef)
    {
        if (!In(state, Applicability) || !Optional(basis, MaxText) || !Optional(exemptionRef, MaxRef)) return "invalid_request";
        if (state != ReviewRequired && !Text(basis, MinReason, MaxText)) return "basis_required";
        if (state == Exempted && string.IsNullOrWhiteSpace(exemptionRef)) return "exemption_document_required";
        if (state != Exempted && exemptionRef != null) return "invalid_request";
        return null;
    }

    // Annual test (SOLAS V/18.8): the date cannot lie in the future; certificate number, evidence reference and validity source travel together.
    public static string? TestRefusal(DateOnly testedOn, DateOnly today, string result, string? organisation, string? certificateNo, string? evidenceRef, string? validityBasis)
    {
        if (!In(result, TestResults) || !Optional(organisation, MaxName) || !Optional(certificateNo, 100) || !Optional(evidenceRef, MaxRef) || !Optional(validityBasis, MaxText)) return "invalid_request";
        if (testedOn > today) return "test_date_in_future";
        var parts = new[] { certificateNo, evidenceRef, validityBasis }.Count(p => !string.IsNullOrWhiteSpace(p));
        if (parts is not (0 or 3)) return "certificate_fields_together";
        return null;
    }
    public static string CertificateState(string? certificateNo, string? evidenceRef) =>
        string.IsNullOrWhiteSpace(certificateNo) || string.IsNullOrWhiteSpace(evidenceRef) ? CertificateMissing : CertificateDeclared;
}
