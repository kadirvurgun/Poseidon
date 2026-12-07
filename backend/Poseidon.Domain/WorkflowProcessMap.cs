namespace Poseidon.Domain;

// One source process (P-01 ... P-24) that a workflow record type belongs to. State is always REVIEW_REQUIRED: the link is a proposal read from
// the analysis documents, not an approved process catalogue entry. SourceRef names the exact sheet row the link was read from.
public sealed record WorkflowProcessLink(string ProcessId, string Title, string SourceStatus, string State, string SourceRef);

// AUD-11. Reference data for the traceability of workflow record types to the source process catalogue. Source:
// 13.06_POSEIDON_v46.3_Modul_Isleyis_Surec_ve_Veri_Master_Katalogu_TR.xlsx, sheet "Süreç Master" rows 2-25 (P-01 ... P-24; P-01 ... P-15 also
// 11.01 sheet "Süreç Kataloğu" rows 2-16) and sheet "Modül - Ekran - Veri" column L (process IDs per screen). P-16 ... P-24 are themselves
// "PROPOSED — REVIEW_REQUIRED" in the source (13.06 "Süreç Master" column E; "Gap ve Karar" row 2 GAP-PROC-01). This list describes and
// controls nothing; nothing here can be approved, and no human decision is recorded or implied.
public static class WorkflowProcessMap
{
    public const string ReviewRequired = "REVIEW_REQUIRED";
    public const string SourceVersion = "13.06-v46.3:3c7eef571e8836fb311e972335997a2ceefcf2404d89f772de7d1b9747e90997";
    private const string Screens = "13.06 Modül - Ekran - Veri/row:", Master = "13.06 Süreç Master/row:";

    // P-ID, source title, source status (13.06 "Süreç Master" column E). The titles are source text and are not translated.
    public static readonly (string Id, string Title, string Status)[] Processes =
    [
        ("P-01", "Vessel onboarding & applicability", "SOURCE"), ("P-02", "Departure readiness", "SOURCE"), ("P-03", "Voyage/watch handover", "SOURCE"),
        ("P-04", "Arrival readiness", "SOURCE"), ("P-05", "Defect & critical equipment", "SOURCE"), ("P-06", "Maintenance evidence", "SOURCE"),
        ("P-07", "Crew eligibility", "SOURCE"), ("P-08", "Emergency readiness", "SOURCE"), ("P-09", "Safety event / near miss", "SOURCE"),
        ("P-10", "Confidential report", "SOURCE"), ("P-11", "Regulatory change", "SOURCE"), ("P-12", "Audit/PSC readiness", "SOURCE"),
        ("P-13", "Tanker vetting readiness", "SOURCE"), ("P-14", "MOC", "SOURCE"), ("P-15", "Offline sync", "SOURCE"),
        ("P-16", "Römorkör operasyon yaşam döngüsü", "PROPOSED"), ("P-17", "Sertifika ve sörvey yaşam döngüsü", "PROPOSED"), ("P-18", "Müşteri onboarding ve veri göçü", "PROPOSED"),
        ("P-19", "Entegrasyon yaşam döngüsü", "PROPOSED"), ("P-20", "AI öneri ve insan kararı", "PROPOSED"), ("P-21", "Platform/Tenant yönetimi", "PROPOSED"),
        ("P-22", "Siber güvenlik hazırlık ve olay", "PROPOSED"), ("P-23", "Yönetimin gözden geçirmesi", "PROPOSED"), ("P-24", "Pilot ve müşteri değeri", "PROPOSED"),
    ];

    // Record type -> process IDs and the row the link was read from (the screen of the owning module, or the process row itself).
    private static readonly Dictionary<string, (string[] Ids, string Row)> Links = new(StringComparer.Ordinal)
    {
        ["RISK_ASSESSMENT"] = (["P-14", "P-09"], Screens + "106"),
        ["RISK_TEMPLATE"] = (["P-14", "P-09"], Screens + "107"),
        ["MANAGEMENT_OF_CHANGE"] = (["P-14", "P-09"], Screens + "103"),
        ["TOWAGE_PLAN"] = (["P-16"], Screens + "49"),
        ["TUG_DAILY_LOG"] = (["P-16"], Screens + "54"),
        ["DECK_LOG"] = (["P-02", "P-03", "P-04"], Screens + "38"),
        ["ENGINE_LOG"] = (["P-02", "P-03", "P-04"], Screens + "39"),
        ["MAINTENANCE_POSTPONEMENT"] = (["P-06"], Screens + "78"),
        ["SERVICE_REPORT"] = (["P-06"], Screens + "86"),
        // No screen row names the defect closure; the process row itself describes detect -> verify -> effectiveness.
        ["DEFECT_CLOSURE"] = (["P-05"], Master + "6"),
        ["CERTIFICATE_RENEWAL"] = (["P-12", "P-17"], Screens + "160"),
        ["CYBER_CONTROL"] = (["P-22"], Screens + "195"),
        ["LEAVE_REQUEST"] = (["P-07"], Screens + "56"),
        ["LEAVE_CANCELLATION"] = (["P-07"], Screens + "56"),
        ["EMPLOYMENT_CONTRACT"] = (["P-07"], Screens + "56"),
        ["EMPLOYMENT_TRANSFER"] = (["P-07"], Screens + "56"),
        ["EMPLOYMENT_EXIT"] = (["P-07"], Screens + "56"),
        ["SHIFT_ROSTER"] = (["P-07"], Screens + "57"),
        ["PARAMETER_CHANGE"] = (["P-18", "P-21"], Screens + "191"),
        ["CONNECTOR_DEFINITION"] = (["P-19"], Screens + "173"),
        ["MAPPING_DEFINITION"] = (["P-19"], Screens + "174"),
        [WorkflowCatalog.Definition] = (["P-18", "P-21"], Screens + "189"),
    };

    public static string[] MappedTypes => [.. Links.Keys.Order(StringComparer.Ordinal)];

    // Always REVIEW_REQUIRED. An unknown record type has no link, which is shown as "not mapped", never as an approved empty set.
    public static WorkflowProcessLink[] For(string? subjectType) => subjectType != null && Links.TryGetValue(subjectType, out var link)
        ? [.. link.Ids.Select(id => Processes.Single(p => p.Id == id)).Select(p => new WorkflowProcessLink(p.Id, p.Title, p.Status, ReviewRequired, link.Row))]
        : [];
}
