namespace Poseidon.Domain;

// NP-06 crew self-service (Nozzle parity item 6, docs/analysis/nozzle-parity-plan-20261215.md). The authority of a seafarer here is the approved,
// active link of the own account to one person (HrPersonAccounts); no permission is needed and none is granted. What the person uploads is a
// DRAFT declaration: it never counts as a valid or verified certificate until another authorised PERSON (never the holder; an ended link of the
// reviewer to the holder still counts as the holder) reviews it. A correction of personal data is a request to HR, never a direct edit.
public static class CrewSelfServicePolicy
{
    public const string Draft = "DRAFT", Verified = "VERIFIED", Rejected = "REJECTED", Withdrawn = "WITHDRAWN";
    public static readonly string[] DraftStates = [Draft, Verified, Rejected, Withdrawn];
    public const string Open = "OPEN", Done = "DONE", Declined = "DECLINED";
    public static readonly string[] RequestStates = [Open, Done, Declined, Withdrawn];
    public static readonly string[] ReviewDecisions = ["VERIFY", "REJECT"], RequestDecisions = ["DONE", "DECLINED"];
    // The personal data a person may ask HR to correct. OTHER is a free description; it is still only a request.
    public static readonly string[] CorrectionFields = ["FULL_NAME", "NATIONALITY", "DATE_OF_BIRTH", "PASSPORT", "SEAMAN_BOOK", "MEDICAL", "CONTACT_PHONE", "EMAIL", "EMERGENCY_CONTACT", "PREFERRED_LANGUAGE", "OTHER"];
    // Link state of the account: LINKED (exactly one person), NOT_LINKED (no approved active link) or AMBIGUOUS (two people behind one account: a data defect).
    public const string Linked = "LINKED", NotLinked = "NOT_LINKED", Ambiguous = "AMBIGUOUS";
    // Expiry view of a certificate. A draft is NOT_VERIFIED whatever its dates say; no expiry date is UNKNOWN, never valid.
    public const string Current = "CURRENT", Expired = "EXPIRED", Unknown = "UNKNOWN", NotVerified = "NOT_VERIFIED";

    public static string LinkState(IReadOnlyCollection<Guid> activePersons) => activePersons.Distinct().Count() switch { 0 => NotLinked, 1 => Linked, _ => Ambiguous };

    private static bool Text(string? value, int max, bool required) => value == null ? !required : value.Length is > 0 && value.Length <= max && value == value.Trim() && !value.Any(char.IsControl);

    // Fields of a draft. A type is required; dates are optional (POL-DEFAULT-01) but an expiry before the issue date is refused.
    public static bool ValidDraft(string? type, string? number, string? issuer, DateOnly? issued, DateOnly? expires) =>
        Text(type, 120, true) && Text(number, 64, false) && Text(issuer, 200, false) && (issued == null || expires == null || expires >= issued);

    public static bool ValidRequest(string? field, string? requested) => field != null && CorrectionFields.Contains(field) && Text(requested, 1000, true) && requested!.Length >= 3;
    public static bool Reason(string? reason) => Text(reason, 1000, true) && reason!.Length >= 10;

    // Withdrawal: only the holder's own draft, and only while it is a draft.
    public static string? Withdraw(string state, bool own) => !own ? "permission_denied" : state != Draft ? "invalid_state" : null;

    // The review of a draft. reviewerPersons: every person the reviewer account is or was linked to (ended links count). reviewerActive: the
    // reviewer has an approved active link now, i.e. is a known person. fileClean: the uploaded document passed the scan.
    public static string? Review(string state, string decision, string? reason, Guid holder, IReadOnlyCollection<Guid> reviewerPersons, bool reviewerActive, bool fileClean)
    {
        if (!ReviewDecisions.Contains(decision) || !Reason(reason)) return "invalid_reason";
        if (state != Draft) return "invalid_state";
        if (reviewerPersons.Contains(holder)) return "separation_of_duties";
        if (!reviewerActive) return "reviewer_person_required";
        if (decision == "VERIFY" && !fileClean) return "credential_file_missing";
        return null;
    }

    // HR answers a request; the person asking never answers the own request.
    public static string? Decide(string state, string decision, string? note, Guid requester, IReadOnlyCollection<Guid> deciderPersons)
    {
        if (!RequestDecisions.Contains(decision) || !Reason(note)) return "invalid_reason";
        if (state != Open) return "invalid_state";
        return deciderPersons.Contains(requester) ? "separation_of_duties" : null;
    }

    public static string Expiry(bool verified, DateOnly? expires, DateOnly today) => !verified ? NotVerified : expires == null ? Unknown : expires < today ? Expired : Current;
    public static int? DaysLeft(DateOnly? expires, DateOnly today) => expires == null ? null : expires.Value.DayNumber - today.DayNumber;
}
