using System.Security.Cryptography;
using System.Text;

namespace Poseidon.Domain;

// The reference fields of every record family that stores exact pins (source:id@revision), in one value shape for the shared readers.
public static class RecordReferences
{
    public static readonly IReadOnlyDictionary<string, DailyValue> None = new Dictionary<string, DailyValue>();
    public static readonly string[] Kinds = [.. DailyOperationsPolicy.Kinds, .. ShipOperationsPolicy.Kinds, "Downtime", "WorkOrder", "Job", "Asset", "Spare", SafetyRecord, Risk, .. ShipRecordPolicy.Kinds];
    // The emergency records and the safety records of a departure.
    public const string SafetyRecord = "SafetyRecord";
    // The work a risk assessment belongs to (50.01 Rev3 §5). It keeps its own pin shape; only choosing and naming use the shared readers.
    public const string Risk = "Risk";

    // Every field with this name is an exact link to the evidence library.
    public static readonly string[] Evidence = ["evidence_ref", "letter_of_protest", "claim_evidence", "photo_evidence", "document_evidence", "checklist_ref", "drawing_ref", "manual_ref"];

    public static string[] Fields(string kind) => kind switch
    {
        "Noon" or "Deck" or "Engine" => [.. DailyOperationsPolicy.Schema(kind).Where(f => f.Type == "Reference" && !f.ReadOnly).Select(f => f.Key)],
        "Fuel" or "Port" => [.. ShipOperationsPolicy.Schema(kind).Where(f => f.Type == "Reference" && !f.ReadOnly).Select(f => f.Key)],
        "Downtime" => [.. DowntimePolicy.Schema().Where(f => f.Type == "Reference" && !f.ReadOnly).Select(f => f.Key)],
        "WorkOrder" => [.. WorkOrderPolicy.Schema().Where(f => f.Type == "Reference" && !f.KnownUnavailable).Select(f => f.Key)],
        "Job" => ["equipment_scope", "required_rank", "required_competence", "required_spares", "checklist_ref"],
        "Asset" => ["drawing_ref", "manual_ref"],
        "Spare" => ["preferred_supplier"],
        SafetyRecord => ["crew_member", "equipment", "muster_list", "safety_event", "voyage_id", "risk_assessment", "weather_log", "evidence_ref"],
        Risk => ["tug_job", "work_order", "defect", "operational_event", "evidence_ref"],
        _ when ShipRecordPolicy.Kinds.Contains(kind) => ShipRecordPolicy.ReferenceFields(kind),
        _ => []
    };

    public static Dictionary<string, DailyValue> Values(IReadOnlyDictionary<string, ShipOpsFact> fields) => fields.ToDictionary(f => f.Key, f => new DailyValue(f.Value.State, f.Value.Value));
    public static Dictionary<string, DailyValue> Values(IReadOnlyDictionary<string, DowntimeFact> fields) => fields.ToDictionary(f => f.Key, f => new DailyValue(f.Value.State, f.Value.Value));

    public static Dictionary<string, DailyValue> Values(IReadOnlyDictionary<string, WorkOrderFact> fields) => fields.ToDictionary(f => f.Key, f => new DailyValue(f.Value.State, f.Value.Value));

    // An entry of a company list has a code and no id of its own: the id is derived from list and code, so it stays the same in every version of the list.
    public static Guid ListItemId(string list, string code) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.company-list.v1:" + list + ":" + code)).AsSpan(0, 16));
}
