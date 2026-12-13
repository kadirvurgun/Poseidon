using System.Globalization;
using System.Text;

namespace Poseidon.Domain;

// OFF-03 (RAD-001-AC4): what a crew certificate lookup may carry onto a device for offline reading.
// Source: docs/requirements/po-rad-20261210.md RAD-001-AC4; plan docs/analysis/rad-001-002-gap-20261213.md OFF-03, §5, §7.4.
// The snapshot is a READ copy with a server time and an expiry: it is never an eligibility, assignment or
// verification decision. Field minimization is provisional until the privacy/legal decision (§7.4):
// the plan's field list (holder, position, type, number, validity, verification state) minus health and
// personal sensitive data. Health/medical certificate categories are excluded as a whole and counted,
// never silently dropped. Verification and assertion states pass through exactly as stored.
public static class CrewCertificateOfflineSnapshotPolicy
{
    public const string Version = "crew-certificate-offline-snapshot.v2";
    public const string SourceLocator = "po-rad-20261210:RAD-001-AC4;rad-001-002-gap-20261213:OFF-03";
    // A device copy may be read for at most this long after the server time it was issued at. Equal to the
    // current maximum offline lease (86400 s); a longer window is a customer/safety decision (§7.2).
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    // Item cap per snapshot; more rows set Truncated. The raw read ceiling bounds the database read.
    public const int MaxItems = 200;
    public const int RawCeiling = 1000;

    // Exactly the item fields a snapshot carries.
    public static readonly string[] ProjectedFields = [
        "credentialId", "assignmentId", "holderDisplayName", "holderNameState", "positionCode", "rank",
        "certificateTypeReference", "issueDate", "expiryDate", "endorsementRequired", "endorsementExpiry",
        "verificationState", "assertionState", "assertionCurrent", "statusAtSnapshot"];
    // Certificate numbers stay out (data minimization, as in the online register which reveals a number only through
    // an audited per-certificate read) until the privacy/legal decision §7.4 says otherwise.
    // Personal sensitive and health fields that never enter the snapshot (declared for the contract and tests).
    public static readonly string[] ExcludedFields = [
        "CertificateNumber", "DateOfBirth", "NationalId", "PassportNo", "SeamanBookNo", "Address", "ContactPhone", "Email", "EmergencyContact",
        "Nationality", "MedicalExpiry", "MedicalData", "Issuer", "IssuingCountry", "Limitations", "EndorsementNumber", "Notes", "DocumentReference"];
    public static readonly string[] Qualifications = [
        "READ_ONLY_LAST_SYNCHRONIZED_COPY", "NOT_AN_ELIGIBILITY_OR_ASSIGNMENT_DECISION", "VERIFICATION_STATE_AS_STORED",
        "EXPIRED_OR_UNVERIFIED_NEVER_POSITIVE", "HEALTH_AND_PERSONAL_DATA_EXCLUDED", "FIELD_MINIMIZATION_PENDING_PRIVACY_DECISION"];

    // Words of health/medical certificate categories, compared on an upper-case ASCII letters/digits form so that
    // "Sağlık Raporu", "medical-fitness" and "ENG 1" are all recognized. Conservative: a training certificate whose
    // name carries such a word (e.g. "Medical First Aid") is also excluded until the privacy decision says otherwise.
    private static readonly string[] HealthMarkers = [
        "MEDIC", "HEALTH", "SAGLIK", "PEME", "ENG1", "FITNESS", "VACCIN", "DRUG", "ALCOHOL", "DOCTOR", "PHYSICIAN", "PSYCH",
        // QA finding 4: common seafarer health documents without the words above.
        "FEVER", "COVID", "DENTAL", "CHOLERA", "HEPATIT", "AUDIOM", "COLOURVISION", "COLORVISION", "EYESIGHT", "ASILAMA"];
    // Short markers that are matched only as whole words ("ASI" Turkish aşı/vaccination; "HIV" would match "ARCHIVE").
    private static readonly string[] HealthWords = ["ASI", "HIV", "ICV"];

    // A credential is a health category when its type is referenced by a MEDICAL competence requirement of the
    // vessel, or its type name carries a health marker. An unknown (null) type is not a health category.
    public static bool HealthCategory(string? certificateTypeReference, IReadOnlyCollection<string> medicalRequirementReferences)
    {
        if (string.IsNullOrWhiteSpace(certificateTypeReference)) return false;
        var type = certificateTypeReference.Trim();
        if (medicalRequirementReferences.Any(r => r != null && string.Equals(r.Trim(), type, StringComparison.OrdinalIgnoreCase))) return true;
        var compact = Compact(type);
        return HealthMarkers.Any(m => compact.Contains(m, StringComparison.Ordinal)) || Words(type).Any(w => HealthWords.Contains(w, StringComparer.Ordinal));
    }

    // An assignment is active when its declared period has not ended on the reference date. A period without an
    // end is open. Presence UNKNOWN is not a reason to hide the certificate: the snapshot is a lookup, not a decision.
    public static bool AssignmentActive(DateOnly? to, DateOnly reference) => to is null || to > reference;

    public static DateTimeOffset NotAfter(DateTimeOffset snapshotAt) => snapshotAt + Lifetime;

    // A device copy is current only strictly before NotAfter; at or after it the copy is expired and unverified.
    public static bool Expired(DateTimeOffset notAfter, DateTimeOffset now) => now >= notAfter;

    private static string Fold(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD)) {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(c switch { 'ı' or 'İ' => 'I', _ => char.ToUpperInvariant(c) });
        }
        return builder.ToString();
    }
    private static string Compact(string value) => new(Fold(value).Where(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9').ToArray());
    private static string[] Words(string value) =>
        new string(Fold(value).Select(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
