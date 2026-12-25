using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// STCW-02 (53.01 §9; PO-20261219-02 "Belge türü kataloğu", paragraph 79-99): the tenant catalog of personnel document types.
// A type is active only after a second person publishes it (four eyes). Candidate content (the STCW document types of the
// administration's list) arrives as drafts and is never active on its own. The catalog never states that an administration
// accepts a document; it only says what a type needs (expiry, endorsement) and when to warn.
public static partial class CredentialTypePolicy
{
    public const string Draft = "Draft", Active = "Active", Retired = "Retired", Cancelled = "Cancelled";
    public static readonly string[] States = [Draft, Active, Retired, Cancelled];
    public static readonly string[] Groups = ["Coc", "Endorsement", "Cop", "Medical", "Identity", "CompanyTraining"];
    public const string Manual = "Manual", Candidate = "CandidateUnverified";
    public const int MaxCode = 40, MaxName = 200, MaxReference = 200, MaxNotice = 8, MaxSubstitutes = 10;

    [GeneratedRegex("^[A-Z0-9][A-Z0-9_.-]{0,39}$")]
    private static partial Regex CodePattern();

    public static string? NormalizeCode(string? code) => PersonCredentialPolicy.Clean(code)?.ToUpperInvariant();
    public static bool ValidCode(string? code) => code is { Length: > 0 and <= MaxCode } && CodePattern().IsMatch(code);

    public static bool CanTransition(string from, string to) => (from, to) switch
    {
        (Draft, Active) or (Draft, Cancelled) or (Active, Retired) => true,
        _ => false
    };

    public sealed record TypeDraft(string? Code, string? Name, string? Group, string? StcwReference, int? DefaultValidityMonths, bool? NoExpiryAllowed,
        bool? EndorsementRequired, int[]? NoticeDays, string[]? Substitutes, string? Notes);

    public static Dictionary<string, string[]> Errors(TypeDraft d)
    {
        var e = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var code = NormalizeCode(d.Code);
        if (!ValidCode(code)) e["code"] = ["code_pattern"];
        if (PersonCredentialPolicy.Clean(d.Name) is not { Length: <= MaxName }) e["name"] = ["text_1_200"];
        if (d.Group == null || !Groups.Contains(d.Group, StringComparer.Ordinal)) e["group"] = ["closed_value"];
        if (d.StcwReference is { } r && r.Trim().Length > MaxReference) e["stcwReference"] = ["text_0_200"];
        if (d.DefaultValidityMonths is < 1 or > 240) e["defaultValidityMonths"] = ["range_1_240"];
        if (d.NoExpiryAllowed == null) e["noExpiryAllowed"] = ["required"];
        if (d.NoExpiryAllowed == true && d.DefaultValidityMonths != null) e["defaultValidityMonths"] = ["no_expiry_has_no_validity"];
        if (d.NoticeDays is { } n && (n.Length > MaxNotice || n.Any(x => x is < 0 or > 365) || n.Distinct().Count() != n.Length)) e["noticeDays"] = ["days_0_365_distinct_max_8"];
        if (d.Substitutes is { } s && (s.Length > MaxSubstitutes || s.Any(x => !ValidCode(NormalizeCode(x))) || s.Select(NormalizeCode).Contains(code)))
            e["substitutes"] = ["codes_max_10_not_self"];
        if (d.Notes is { } t && t.Length > 1000) e["notes"] = ["text_0_1000"];
        return e;
    }

    // Days kept in descending order; null when the type uses the tenant default (PersonCredentialPolicy.DefaultTiers).
    public static int[]? Notice(int[]? days) => days is { Length: > 0 } ? days.Distinct().OrderDescending().ToArray() : null;
    public static string? Join(IEnumerable<int>? days) => days == null ? null : string.Join(',', days);
    public static int[]? Split(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Split(',').Select(int.Parse).ToArray();
    public static string? JoinCodes(IEnumerable<string>? codes) => codes == null ? null : string.Join(',', codes.Select(NormalizeCode).Where(x => x != null).Distinct());
    public static string[] SplitCodes(string? text) => string.IsNullOrWhiteSpace(text) ? [] : text.Split(',', StringSplitOptions.RemoveEmptyEntries);

    // A credential of this type also satisfies a requirement for each listed code (PO: "II/1 sahibi için II/2 bu gereksinimi karşılar").
    public static IEnumerable<string> Satisfies(string typeCode, IReadOnlyCollection<string> substitutes) => substitutes.Prepend(typeCode).Distinct(StringComparer.OrdinalIgnoreCase);

    // Candidate content: the STCW Convention document types (Chapters II-VI, I/9 medical) and the common identity documents.
    // Validity months follow the Convention maxima (CoC/CoP revalidation every five years, medical certificate at most two years);
    // a reviewer confirms or corrects each before publishing. Nothing here is active.
    public sealed record CandidateType(string Code, string Name, string Group, string? Reference, int? ValidityMonths, bool NoExpiry, bool Endorsement, string[] Substitutes);
    public static readonly CandidateType[] Candidates =
    [
        new("STCW-II-1-COC", "STCW II/1 Certificate of competency - officer in charge of a navigational watch", "Coc", "STCW II/1, A-II/1", 60, false, true, []),
        new("STCW-II-2-COC-CM", "STCW II/2 Certificate of competency - chief mate", "Coc", "STCW II/2, A-II/2", 60, false, true, ["STCW-II-1-COC"]),
        new("STCW-II-2-COC-MASTER", "STCW II/2 Certificate of competency - master", "Coc", "STCW II/2, A-II/2", 60, false, true, ["STCW-II-2-COC-CM", "STCW-II-1-COC"]),
        new("STCW-II-3-COC", "STCW II/3 Certificate of competency - near-coastal (under 500 GT)", "Coc", "STCW II/3, A-II/3", 60, false, true, []),
        new("STCW-II-4-COP", "STCW II/4 Rating forming part of a navigational watch", "Cop", "STCW II/4, A-II/4", null, true, false, []),
        new("STCW-II-5-COP", "STCW II/5 Able seafarer deck", "Cop", "STCW II/5, A-II/5", null, true, false, ["STCW-II-4-COP"]),
        new("STCW-III-1-COC", "STCW III/1 Certificate of competency - officer in charge of an engineering watch", "Coc", "STCW III/1, A-III/1", 60, false, true, []),
        new("STCW-III-2-COC", "STCW III/2 Certificate of competency - chief/second engineer (3000 kW or more)", "Coc", "STCW III/2, A-III/2", 60, false, true, ["STCW-III-1-COC"]),
        new("STCW-III-3-COC", "STCW III/3 Certificate of competency - chief/second engineer (750-3000 kW)", "Coc", "STCW III/3, A-III/3", 60, false, true, ["STCW-III-1-COC"]),
        new("STCW-III-4-COP", "STCW III/4 Rating forming part of an engineering watch", "Cop", "STCW III/4, A-III/4", null, true, false, []),
        new("STCW-III-5-COP", "STCW III/5 Able seafarer engine", "Cop", "STCW III/5, A-III/5", null, true, false, ["STCW-III-4-COP"]),
        new("STCW-III-6-COC", "STCW III/6 Electro-technical officer", "Coc", "STCW III/6, A-III/6", 60, false, true, []),
        new("STCW-IV-2-GMDSS", "STCW IV/2 GMDSS radio operator", "Coc", "STCW IV/2, A-IV/2", 60, false, true, []),
        new("STCW-V-1-1-OIL-BASIC", "STCW V/1-1 Basic training for oil and chemical tanker cargo operations", "Cop", "STCW V/1-1, A-V/1-1", 60, false, false, []),
        new("STCW-V-1-1-OIL-ADV", "STCW V/1-1 Advanced training for oil tanker cargo operations", "Cop", "STCW V/1-1, A-V/1-1", 60, false, true, ["STCW-V-1-1-OIL-BASIC"]),
        new("STCW-V-1-1-CHEM-ADV", "STCW V/1-1 Advanced training for chemical tanker cargo operations", "Cop", "STCW V/1-1, A-V/1-1", 60, false, true, ["STCW-V-1-1-OIL-BASIC"]),
        new("STCW-V-1-2-LG-BASIC", "STCW V/1-2 Basic training for liquefied gas tanker cargo operations", "Cop", "STCW V/1-2, A-V/1-2", 60, false, false, []),
        new("STCW-V-1-2-LG-ADV", "STCW V/1-2 Advanced training for liquefied gas tanker cargo operations", "Cop", "STCW V/1-2, A-V/1-2", 60, false, true, ["STCW-V-1-2-LG-BASIC"]),
        new("STCW-VI-1-BST", "STCW VI/1 Basic safety training", "Cop", "STCW VI/1, A-VI/1", 60, false, false, []),
        new("STCW-VI-2-PSCRB", "STCW VI/2 Proficiency in survival craft and rescue boats", "Cop", "STCW VI/2, A-VI/2", 60, false, false, []),
        new("STCW-VI-2-FRB", "STCW VI/2 Proficiency in fast rescue boats", "Cop", "STCW VI/2, A-VI/2", 60, false, false, []),
        new("STCW-VI-3-AFF", "STCW VI/3 Advanced fire fighting", "Cop", "STCW VI/3, A-VI/3", 60, false, false, []),
        new("STCW-VI-4-MFA", "STCW VI/4 Medical first aid", "Cop", "STCW VI/4, A-VI/4", null, true, false, []),
        new("STCW-VI-4-MC", "STCW VI/4 Medical care", "Cop", "STCW VI/4, A-VI/4", null, true, false, ["STCW-VI-4-MFA"]),
        new("STCW-VI-5-SSO", "STCW VI/5 Ship security officer", "Cop", "STCW VI/5, A-VI/5", null, true, false, ["STCW-VI-6-SD", "STCW-VI-6-SA"]),
        new("STCW-VI-6-SA", "STCW VI/6 Security awareness", "Cop", "STCW VI/6, A-VI/6", null, true, false, []),
        new("STCW-VI-6-SD", "STCW VI/6 Designated security duties", "Cop", "STCW VI/6, A-VI/6", null, true, false, ["STCW-VI-6-SA"]),
        new("STCW-I-9-MEDICAL", "STCW I/9 Medical fitness certificate", "Medical", "STCW I/9, A-I/9", 24, false, false, []),
        new("SEAFARER-ID-BOOK", "Seafarer identity document / seaman's book", "Identity", null, null, false, false, []),
        new("PASSPORT", "Passport", "Identity", null, null, false, false, []),
    ];
}
