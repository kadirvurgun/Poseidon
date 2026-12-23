namespace Poseidon.Domain;

// STCW-01 (53.01 §11 S03-010, ANALYSIS53-R10; PO-20261219-01 #1/#4/#5): a personnel document belongs to the person.
// The person never changes after creation; ships and assignments only read it. A draft may be incomplete
// (POL-DEFAULT-01); submission checks the required fields and the date rules on the server.
public static class PersonCredentialStates
{
    public const string Draft = "Draft", Submitted = "Submitted", Verified = "Verified", Rejected = "Rejected",
        Superseded = "Superseded", Cancelled = "Cancelled";
    public static readonly string[] All = [Draft, Submitted, Verified, Rejected, Superseded, Cancelled];
    // Only a draft or a rejected record is corrected in place; a submitted or verified revision never changes.
    public static readonly string[] Editable = [Draft, Rejected];
}

public static class PersonCredentialExpiryKinds
{
    public const string Dated = "Dated", NoStatedExpiry = "NoStatedExpiry", Unknown = "Unknown";
    public static readonly string[] All = [Dated, NoStatedExpiry, Unknown];
}

// 53.01 §12 local decision; the person who declared a revision never decides it (four eyes).
public static class PersonCredentialDecisions
{
    public const string Verified = "Verified", Rejected = "Rejected", Inconclusive = "Inconclusive";
    public static readonly string[] All = [Verified, Rejected, Inconclusive];
    public static readonly string[] RejectReasons = ["WRONG_PERSON", "UNREADABLE_EVIDENCE", "NOT_VERIFIABLE", "DATA_MISMATCH", "OTHER"];
}

// 53.01 §26 alert_state, shown in this order of precedence.
public static class PersonCredentialAlertStates
{
    public const string Blocking = "BLOCKING", ReviewRequired = "REVIEW_REQUIRED", Expired = "EXPIRED", DueSoon = "DUE_SOON", None = "NONE";
    public static readonly string[] All = [Blocking, ReviewRequired, Expired, DueSoon, None];
}

public sealed record PersonCredentialDraft(
    string? TypeCode, string? Number, string? NumberAbsentReason, string? Issuer, string? IssuingCountryCode,
    DateOnly? IssueDate, string? ExpiryKind, DateOnly? ExpiryDate, string? NoExpiryReason,
    string? Limitations, string? VesselTypeScope, string? StcwReference,
    string? EndorsementNumber, DateOnly? EndorsementExpiry, string? Notes)
{
    public override string ToString() => nameof(PersonCredentialDraft);
}

public sealed record PersonCredentialAlert(string State, int? DaysLeft, int? Tier, string[] Reasons);

public static class PersonCredentialPolicy
{
    public const int MaxCode = 64, MaxNumber = 128, MaxIssuer = 200, MaxReason = 500, MaxText = 4000;
    // Default notice tiers (PO-20261219-02 "Kademeler", PO answer: 7 and 0 apply to every type). A tenant or type value replaces them.
    public static readonly int[] DefaultTiers = [90, 60, 30, 7, 0];

    private static bool Text(string? value, int max) => value is null ||
        value.Length <= max && !string.IsNullOrWhiteSpace(value) && !value.Any(c => char.IsControl(c) && c is not '\r' and not '\n' and not '\t');
    private static bool Present(string? value) => !string.IsNullOrWhiteSpace(value);

    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().Normalize(System.Text.NormalizationForm.FormC);

    // Upper-case, no spaces, dashes, dots or slashes: "TR 12/345-a" and "tr12345A" are the same document number.
    public static string? NormalizeNumber(string? number) => Clean(number) is { } n
        ? new string(n.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray()) is { Length: > 0 } s ? s : null
        : null;

    // Shape checks that also apply to a draft. Missing fields are allowed in a draft.
    public static Dictionary<string, string[]> DraftErrors(PersonCredentialDraft d)
    {
        var e = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!Text(d.TypeCode, MaxCode)) e["typeCode"] = ["text_1_64"];
        if (!Text(d.Number, MaxNumber)) e["number"] = ["text_1_128"];
        if (!Text(d.NumberAbsentReason, MaxReason)) e["numberAbsentReason"] = ["text_1_500"];
        if (!Text(d.Issuer, MaxIssuer)) e["issuer"] = ["text_1_200"];
        if (d.IssuingCountryCode is { } country && (country.Length is not (2 or 3) || !country.All(char.IsAsciiLetterUpper))) e["issuingCountryCode"] = ["iso_country_code"];
        if (d.ExpiryKind is { } kind && !PersonCredentialExpiryKinds.All.Contains(kind)) e["expiryKind"] = ["closed_value"];
        if (!Text(d.NoExpiryReason, MaxReason)) e["noExpiryReason"] = ["text_1_500"];
        if (!Text(d.Limitations, MaxText)) e["limitations"] = ["text_1_4000"];
        if (!Text(d.VesselTypeScope, MaxIssuer)) e["vesselTypeScope"] = ["text_1_200"];
        if (!Text(d.StcwReference, MaxIssuer)) e["stcwReference"] = ["text_1_200"];
        if (!Text(d.EndorsementNumber, MaxNumber)) e["endorsementNumber"] = ["text_1_128"];
        if (!Text(d.Notes, MaxText)) e["notes"] = ["text_1_4000"];
        return e;
    }

    // Submission rules (53.01 §11 table, PO-20261219-02 "Kişi belgesi"): a reversed or future date is refused, never only noted.
    // typeAllowsNoExpiry / typeRequiresEndorsement come from the published catalog type; null means "not known" and keeps the strict rule.
    public static Dictionary<string, string[]> SubmitErrors(PersonCredentialDraft d, DateOnly today, bool? typeAllowsNoExpiry = null, bool? typeRequiresEndorsement = null)
    {
        var e = DraftErrors(d);
        if (!Present(d.TypeCode)) e.TryAdd("typeCode", ["required"]);
        if (!Present(d.Number) && !Present(d.NumberAbsentReason)) e.TryAdd("number", ["number_or_absent_reason_required"]);
        if (!Present(d.Issuer)) e.TryAdd("issuer", ["required"]);
        if (d.IssueDate is not { } issue) e.TryAdd("issueDate", ["required"]);
        else if (issue > today) e.TryAdd("issueDate", ["issue_date_in_future"]);
        switch (d.ExpiryKind)
        {
            case null: e.TryAdd("expiryKind", ["required"]); break;
            case PersonCredentialExpiryKinds.Unknown: e.TryAdd("expiryKind", ["expiry_unknown_not_submittable"]); break;
            case PersonCredentialExpiryKinds.NoStatedExpiry:
                if (typeAllowsNoExpiry != true) e.TryAdd("expiryKind", ["type_requires_expiry"]);
                if (!Present(d.NoExpiryReason)) e.TryAdd("noExpiryReason", ["required"]);
                if (d.ExpiryDate != null) e.TryAdd("expiryDate", ["no_expiry_has_no_date"]);
                break;
            case PersonCredentialExpiryKinds.Dated:
                if (d.ExpiryDate is not { } expiry) e.TryAdd("expiryDate", ["required"]);
                else if (d.IssueDate is { } i && expiry < i) e.TryAdd("expiryDate", ["expiry_before_issue"]);
                break;
        }
        if (typeRequiresEndorsement == true)
        {
            if (!Present(d.EndorsementNumber)) e.TryAdd("endorsementNumber", ["required"]);
            if (d.EndorsementExpiry == null) e.TryAdd("endorsementExpiry", ["required"]);
        }
        if (d.EndorsementExpiry is { } endorsement)
        {
            if (d.ExpiryDate is { } main && endorsement > main) e.TryAdd("endorsementExpiry", ["endorsement_after_main_expiry"]);
            if (d.IssueDate is { } i2 && endorsement < i2) e.TryAdd("endorsementExpiry", ["endorsement_before_issue"]);
        }
        return e;
    }

    // The highest tier already reached: 90 when 90 or fewer days are left, ... 0 on and after the expiry day.
    public static int? ReachedTier(int daysLeft, IReadOnlyList<int> tiers)
    {
        int? reached = null;
        foreach (var tier in tiers.Distinct().OrderByDescending(t => t))
            if (daysLeft <= tier) reached = tier;
        return reached;
    }

    // 53.01 §26: NONE only when every input is known and no condition holds. Unverified records keep their time state first
    // ("Kritik · doğrulanmadı"): verification is a separate axis and never makes an expired document usable.
    public static PersonCredentialAlert Alert(string state, string? expiryKind, DateOnly? expiry, DateOnly? endorsementExpiry, DateOnly today,
        IReadOnlyList<int>? tiers = null, bool duplicateReview = false)
    {
        tiers ??= DefaultTiers;
        var reasons = new List<string>();
        if (state is PersonCredentialStates.Superseded or PersonCredentialStates.Cancelled) return new(PersonCredentialAlertStates.None, null, null, ["NOT_CURRENT"]);
        if (state == PersonCredentialStates.Rejected) reasons.Add("CREDENTIAL_REJECTED");
        if (duplicateReview) reasons.Add("DUPLICATE_REVIEW_REQUIRED");
        DateOnly? earliest = expiry;
        if (endorsementExpiry is { } en && (earliest == null || en < earliest)) earliest = en;
        if (expiryKind == PersonCredentialExpiryKinds.NoStatedExpiry && expiry == null && endorsementExpiry == null)
        {
            reasons.Add("NO_STATED_EXPIRY");
            return new(state == PersonCredentialStates.Rejected ? PersonCredentialAlertStates.Blocking : duplicateReview ? PersonCredentialAlertStates.ReviewRequired : PersonCredentialAlertStates.None, null, null, reasons.ToArray());
        }
        if (earliest is not { } end)
        {
            reasons.Add("EXPIRY_UNKNOWN");
            return new(state == PersonCredentialStates.Rejected ? PersonCredentialAlertStates.Blocking : PersonCredentialAlertStates.ReviewRequired, null, null, reasons.ToArray());
        }
        var days = end.DayNumber - today.DayNumber;
        var tier = ReachedTier(days, tiers);
        if (state != PersonCredentialStates.Verified) reasons.Add("CREDENTIAL_UNVERIFIED");
        string alert;
        if (state == PersonCredentialStates.Rejected) alert = PersonCredentialAlertStates.Blocking;
        else if (days <= 0) { alert = PersonCredentialAlertStates.Expired; reasons.Add("CREDENTIAL_EXPIRED"); }
        else if (duplicateReview) alert = PersonCredentialAlertStates.ReviewRequired;
        else if (tier != null) { alert = PersonCredentialAlertStates.DueSoon; reasons.Add("CREDENTIAL_EXPIRES_WITHIN_WINDOW"); }
        else alert = PersonCredentialAlertStates.None;
        return new(alert, days, tier, reasons.ToArray());
    }

    // Badge of the person card: 30 days and below is "Kritik", above that inside a tier "Yenileme yaklaşıyor".
    public static string Badge(PersonCredentialAlert alert) => alert.State switch
    {
        PersonCredentialAlertStates.Blocking => "BLOCKED",
        PersonCredentialAlertStates.Expired => "EXPIRED",
        PersonCredentialAlertStates.ReviewRequired => "REVIEW_REQUIRED",
        PersonCredentialAlertStates.DueSoon => alert.DaysLeft is <= 30 ? "CRITICAL" : "RENEWAL_DUE",
        _ => "OK"
    };

    // Expires while the person is on an assignment that is planned or running: warned whatever the tier (PO-20261219-01 madde B).
    // An open-ended assignment (no end date) cannot be checked and is reported by the caller as review required.
    public static bool ExpiresDuringAssignment(DateOnly? expiry, DateOnly? assignmentTo, DateOnly today) =>
        expiry is { } end && assignmentTo is { } to && to >= today && end <= to;
}
