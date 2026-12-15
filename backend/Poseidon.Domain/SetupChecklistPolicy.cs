namespace Poseidon.Domain;

// SET-01 "İlk kurulum" (docs/analysis/product-ux-gap-20261211.md §1.5, §2.1): which master data a tenant still lacks after
// purchase, in the setup order company → fleet groups → vessel types → vessels → positions → training types → crew → equipment types → equipment → catalogs and
// company lists → users. A step the caller may not read, or whose source cannot be counted, is NOT_READABLE with no count:
// UNKNOWN is never shown as MISSING, 0 or COMPLETE (POL-DEFAULT-01).
public static class SetupChecklistPolicy
{
    public const string ContractVersion = "setup-checklist.v2";
    public const string Complete = "COMPLETE", Missing = "MISSING", NotReadable = "NOT_READABLE";
    public static readonly string[] States = [Complete, Missing, NotReadable];

    public const string Company = "company", FleetGroups = "fleet-groups", VesselTypes = "vessel-types", Vessels = "vessels", Positions = "positions",
        TrainingTypes = "training-types", EquipmentTypes = "equipment-types",
        Crew = "crew", Equipment = "equipment", PartCatalog = "part-catalog", Ports = "ports", Suppliers = "suppliers", PtwWorkTypes = "ptw-work-types",
        RequiredCertificates = "required-certificates", Users = "users";

    // The closed, ordered step list of the v2 contract (v2 adds training-types after positions and equipment-types before equipment, MD-03). The frontend decoder rejects any other key or order.
    public static readonly string[] Keys = [Company, FleetGroups, VesselTypes, Vessels, Positions, TrainingTypes, Crew, EquipmentTypes, Equipment, PartCatalog, Ports, Suppliers,
        PtwWorkTypes, RequiredCertificates, Users];

    public readonly record struct StepState(string State, int? Count);

    // readable=false or an uncountable source (null/negative count) ⇒ NOT_READABLE with no count; 0 ⇒ MISSING; >0 ⇒ COMPLETE.
    public static StepState Resolve(bool readable, int? count) =>
        !readable || count is not { } n || n < 0 ? new(NotReadable, null) : n == 0 ? new(Missing, 0) : new(Complete, n);
}
