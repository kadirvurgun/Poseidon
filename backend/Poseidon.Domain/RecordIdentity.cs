namespace Poseidon.Domain;

// UAT QA-005 (29.12.2026): POL-DEFAULT-01 keeps a draft incomplete while facts are missing, so no single field is required. A save that
// states nothing that tells the record apart (no date, subject, number or other declared fact) is no record at all and is refused with
// this code, the same rule as an empty defect (DefectPolicy.IdentityMissing). Unknown is a declared state, never an identifying value.
public static class RecordIdentity
{
    public const string Missing = "record_identity_missing";
    public static bool Text(string? value) => !string.IsNullOrWhiteSpace(value);
}
