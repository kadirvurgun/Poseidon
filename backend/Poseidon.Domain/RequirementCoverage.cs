namespace Poseidon.Domain;

// How much of an approved company list has a usable record. Only a record that a person verified and that is valid today counts.
// Without an approved list there is no ratio at all, and a record the reader may not open is "withheld", never "missing" and never counted.
public static class RequirementCoverage
{
    public const string NotRecorded = "NOT_RECORDED", Withheld = "WITHHELD", ListNotApproved = "LIST_NOT_APPROVED";
    public static bool Same(string? a, string? b) => !string.IsNullOrWhiteSpace(a) && string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
    public static bool Applies(string? area, bool tug) => area == CompanyRulePolicy.AllVessels || area == (tug ? CompanyRulePolicy.Tugs : CompanyRulePolicy.Ships);

    // Calendar and survey come from VesselCertificatePolicy, verification from the recorded assertion of a person. Null: usable.
    public static string? Certificate(CertificateCalendarDto calendar, string? availability, string verification) =>
        calendar.State == "EXPIRED" ? "EXPIRED" : calendar.State == "REVIEW_REQUIRED" ? "REVIEW_REQUIRED" : calendar.SurveyState == "AFTER_WINDOW" ? "SURVEY_WINDOW_PASSED" :
        availability != "Available" ? "CERTIFICATE_NOT_AVAILABLE" : verification != "VERIFIED" ? "CERTIFICATE_" + verification : null;
    public static string? Evidence(string verification, string freshness) => verification != "VERIFIED" ? verification : freshness != "CURRENT" ? "EVIDENCE_" + freshness : null;
    // The state of an entry: covered by one usable record, or the reason of the first record found, or nothing found.
    public static string? State(IEnumerable<string?> found, bool withheld) { var all = found.ToArray(); return all.Length == 0 ? withheld ? Withheld : NotRecorded : all.Contains(null) ? null : all[0]; }
}
