namespace Poseidon.Domain;

// UX-OPS-REMOVE (product owner 15.12.2026): an operational record is never deleted. A draft or open record that was made by mistake is
// cancelled with a reason; the record, its revisions and its history stay readable. The step exists only while nobody signed, submitted,
// reviewed, verified or closed the record and while it holds nothing back: a cancellation never lifts a restriction.
public static class RecordCancellationPolicy
{
    public const string WorkOrder = "WorkOrder", Defect = "Defect", Noon = "Noon", Deck = "Deck", Engine = "Engine", WatchHandover = "WatchHandover", Port = "Port", Fuel = "Fuel", Downtime = "Downtime";
    public static readonly string[] Modules = [WorkOrder, Defect, Noon, Deck, Engine, WatchHandover, Port, Fuel, Downtime];
    // The address of a module in the API is the address of its records.
    public static readonly IReadOnlyDictionary<string, string> Routes = new Dictionary<string, string>(StringComparer.Ordinal) {
        ["work-orders"] = WorkOrder, ["defects"] = Defect, ["noon-reports"] = Noon, ["deck-daily-logs"] = Deck, ["engine-daily-logs"] = Engine, ["watch-handovers"] = WatchHandover,
        ["port-activity-sof"] = Port, ["fuel-bunker-logs"] = Fuel, ["operational-downtime"] = Downtime };
    public const int MinReason = 3, MaxReason = 1000;

    // Why a record is not cancelled. Closed codes; the screen shows the matching sentence.
    public const string Already = "record_cancelled", Released = "work_order_released", WorkRecorded = "work_already_recorded", Started = "defect_lifecycle_started", Holds = "defect_restricts_vessel",
        Signed = "record_signed", Reviewed = "record_reviewed", Final = "record_finalized", InReview = "record_in_review", Evidence = "record_has_evidence", Linked = "record_in_use";
    public static readonly string[] Refusals = [Already, Released, WorkRecorded, Started, Holds, Signed, Reviewed, Final, InReview, Evidence, Linked];

    // Declared work or evidence of a work order. Whoever wrote one of these says that something was done.
    public static readonly string[] WorkFields = ["actual_start", "actual_finish", "meter_before", "meter_after", "findings", "work_done", "spares_used", "measurements", "photo_evidence", "document_evidence", "verification_result", "execution_stage"];
    // Every saved revision counts: clearing a field does not undo what was declared.
    public static string? WorkOrderRefusal(bool released, bool linked, IEnumerable<IReadOnlyDictionary<string, WorkOrderFact>> revisions) => released ? Released :
        revisions.Any(f => WorkFields.Any(k => f.GetValueOrDefault(k)?.State == "Known")) ? WorkRecorded : linked ? Linked : null;

    // A defect is cancelled only when its present criticality is declared and low, and no revision ever declared it critical or high or named
    // a restriction, a safeguard, a temporary measure or an action. An unknown criticality blocks readiness, so it has to be assessed first.
    private static readonly string[] HoldFields = ["restriction", "safeguard", "temporary_measure", "temporary_measure_expires_at", "action"];
    public static string? DefectRefusal(bool started, bool linked, IReadOnlyDictionary<string, DefectFact> current, IEnumerable<IReadOnlyDictionary<string, DefectFact>> revisions) => started ? Started :
        current.GetValueOrDefault("criticality") is not { State: "Known", Value: "Medium" or "Low" } ||
        revisions.Any(f => f.GetValueOrDefault("criticality") is { State: "Known", Value: "Critical" or "High" } || HoldFields.Any(k => f.GetValueOrDefault(k)?.State is "Known" or "Unknown")) ? Holds : linked ? Linked : null;

    // A recorded review (also a return for correction) belongs to the log it was given for.
    public static string? DailyRefusal(bool reviewed, bool inWorkflow = false) => reviewed ? Reviewed : inWorkflow ? InReview : null;
    // An offered handover waits for the relieving officer; an accepted revision carries two signatures, also after a correction was opened.
    // A return is the recorded decision of the relieving officer, also after the text was changed and saved again: the same rule as for a returned daily log.
    public static string? HandoverRefusal(string state, long? acceptedRevision, bool everReturned) => acceptedRevision != null || state is WatchHandoverPolicy.Offered or WatchHandoverPolicy.Accepted ? Signed :
        everReturned || !WatchHandoverPolicy.Editable(state) || state == WatchHandoverPolicy.Returned ? Reviewed : null;
    public static string? PortRefusal(string? sofState, long? finalRevision) => sofState == ShipOperationsLifecycle.SofFinal || finalRevision != null ? Final : null;
    public static string? DowntimeRefusal(string? closureState, bool everVerified, bool claimEvidence) => !ShipOperationsLifecycle.Editable(closureState) ? InReview : everVerified ? Reviewed : claimEvidence ? Evidence : null;
}
