namespace Poseidon.Domain;

// OFF-05 (RAD-001-AC2, docs/analysis/rad-001-002-gap-20261213.md "OFF-05", §5 Non-goals, §6, §7.6).
// The ONLY permit-to-work commands a device may capture without a connection:
// - create a new DRAFT permit and edit the fields of a DRAFT/RETURNED permit (PermitToWorkPolicy.ValidDraft;
//   an incomplete draft is allowed, POL-DEFAULT-01, and UNKNOWN answers stay UNKNOWN);
// - record a gas measurement or add a (PLANNED) isolation point. Both are stored as "captured offline, not
//   verified": they never count as gate evidence and verification stays an online human action (§7.6).
// Every workflow step (submit, sign, approve, activate, extend/resume, suspend, hand back, close, cancel),
// isolation APPLY/VERIFY/REMOVE and every SIMOPS decision stays online. A replay therefore never moves a permit
// to ISSUED/ACTIVE or any approval state: the state after a replay is the state before it (DRAFT for a new permit).
public static class PermitToWorkOfflineRules
{
    public const string Create = "permit-to-work.draft.create.v1", Edit = "permit-to-work.draft.edit.v1",
        Gas = "permit-to-work.gas.capture.v1", Isolation = "permit-to-work.isolation.capture.v1";
    public static readonly string[] Operations = [Create, Edit, Gas, Isolation];
    public const string Committed = "Committed", MaterialConflict = "MaterialConflict", ServerRetained = "ServerRetained";
    public static readonly string[] Results = [Committed, MaterialConflict, ServerRetained];
    public const string KeepServer = "keepServer", UseCaptured = "useCaptured";
    public const string KeepServerReason = "CURRENT_SERVER_RETAINED", UseCapturedReason = "INPUT_CORRECTED";

    // Whether the stored permit state admits the offline operation at all (null = the permit does not exist yet).
    public static bool StateAllows(string operation, string? state) => operation switch
    {
        Create => state == null,
        Edit => state != null && PermitToWorkPolicy.Editable(state),
        // Same rule as an online ADD (IsolationFailure "ADD"): only before the permit is issued.
        Isolation => state is PermitToWorkPolicy.Draft or PermitToWorkPolicy.Returned or PermitToWorkPolicy.Submitted,
        Gas => state != null && !PermitToWorkPolicy.Ended(state) && state != PermitToWorkPolicy.HandbackPending,
        _ => false,
    };

    // The workflow state a committed replay leaves behind: unchanged (DRAFT for a created permit), or null when
    // the operation is not admissible. Never a step, never ISSUED/ACTIVE/approval.
    public static string? StateAfter(string operation, string? state) =>
        !StateAllows(operation, state) ? null : operation == Create ? PermitToWorkPolicy.Draft : state;

    // An offline capture against an existing permit that moved since its base version is a material conflict
    // (no last-write-wins, no automatic merge, §5). A resolution keeping the server value is ServerRetained.
    public static string Result(bool resolution, string? choice, uint baseVersion, uint serverVersion) =>
        resolution && choice == KeepServer ? ServerRetained : baseVersion == serverVersion ? Committed : MaterialConflict;

    public static bool ValidChoice(string? choice, string? reason) =>
        choice == KeepServer && reason == KeepServerReason || choice == UseCaptured && reason == UseCapturedReason;

    // A measurement time is judged against the claimed capture time (which itself must lie inside an issued
    // lease window), never against the later replay time: the same 24 h / 5 min bounds as an online reading.
    public static bool ValidMeasurementTime(DateTimeOffset measuredAt, DateTimeOffset capturedAt) =>
        measuredAt <= capturedAt.AddMinutes(5) && measuredAt >= capturedAt.AddHours(-24);

    // The reading the gas gate reads: the latest ONLINE reading. An offline-captured reading is never evidence that
    // the atmosphere is acceptable; it may only make the gate stricter. EVERY offline reading OUTSIDE the approved limits
    // that is not older than the latest online reading is read (BLOCKED / REVIEW_REQUIRED) until a person measures again
    // online, even when a later offline reading is inside the limits (QA OFF-05 #1: 08:00 online WITHIN, 09:00 offline
    // OUTSIDE, 09:30 offline WITHIN stays blocked). The newest such OUTSIDE reading is returned.
    public static PermitGasValues? GasEvidence(PermitGasLimits? limits, PermitGasValues? online, IEnumerable<PermitGasValues> offline) =>
        offline.Where(o => (online == null || o.MeasuredAt >= online.MeasuredAt) && PermitToWorkPolicy.GasResult(limits, o) == "OUTSIDE")
            .OrderByDescending(o => o.MeasuredAt).FirstOrDefault() ?? online;
    public static PermitGasValues? GasEvidence(PermitGasLimits? limits, PermitGasValues? online, PermitGasValues? offline) =>
        GasEvidence(limits, online, offline == null ? [] : [offline]);

    // Steps are never offline operations (the names do not overlap by construction; checked by tests).
    public static bool IsOfflineOperation(string? value) => value != null && Operations.Contains(value, StringComparer.Ordinal);
}
