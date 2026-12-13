namespace Poseidon.Domain;

// OFF-06 (RAD-001-AC3, docs/analysis/rad-001-002-gap-20261213.md "OFF-06", §5 Non-goals, §6).
// The ONLY risk assessment commands a device may capture without a connection:
// - create a new DRAFT assessment from typed content (a template copy needs the online template register);
// - edit the content of a DRAFT assessment: hazard rows, their control measures, ratings and the other draft
//   fields (RiskPolicy.ValidDraft; an incomplete draft is allowed, POL-DEFAULT-01, and UNKNOWN stays UNKNOWN).
// Submit, review (APPROVE / RETURN), amend and acknowledgement stay online human commands. A replay therefore
// never changes the assessment's state or approval: the state after a replay is the state before it (DRAFT for
// a new assessment). A RETURNED assessment is edited online, because an edit would move it back to DRAFT.
// A control effectiveness PASS is the assessor's statement that lets a residual result leave REVIEW_REQUIRED
// (RiskPolicy.Residual, CONTROLS_EVIDENCED): it is the residual-risk acceptance basis and stays an online human
// statement. An offline capture may keep a PASS already stated on the server copy it was made from, but never
// state a new one.
public static class RiskAssessmentOfflineRules
{
    public const string Create = "risk-assessment.draft.create.v1", Edit = "risk-assessment.draft.edit.v1";
    public static readonly string[] Operations = [Create, Edit];
    public const string Committed = "Committed", MaterialConflict = "MaterialConflict", ServerRetained = "ServerRetained";
    public static readonly string[] Results = [Committed, MaterialConflict, ServerRetained];
    public const string KeepServer = "keepServer", UseCaptured = "useCaptured";
    public const string KeepServerReason = "CURRENT_SERVER_RETAINED", UseCapturedReason = "INPUT_CORRECTED";

    // Whether the stored assessment state admits the offline operation at all (null = the assessment does not exist yet).
    public static bool StateAllows(string operation, string? state) => operation switch
    {
        Create => state == null,
        Edit => state == RiskPolicy.Draft,
        _ => false,
    };

    // The state a committed replay leaves behind: unchanged (DRAFT for a created assessment), or null when the operation
    // is not admissible. Never IN_REVIEW, never APPROVED.
    public static string? StateAfter(string operation, string? state) =>
        !StateAllows(operation, state) ? null : operation == Create ? RiskPolicy.Draft : state;

    // An offline capture against an assessment that moved since its base version is a material conflict (no
    // last-write-wins, no automatic merge, §5). A resolution keeping the server value is ServerRetained.
    public static string Result(bool resolution, string? choice, uint baseVersion, uint serverVersion) =>
        resolution && choice == KeepServer ? ServerRetained : baseVersion == serverVersion ? Committed : MaterialConflict;

    public static bool ValidChoice(string? choice, string? reason) =>
        choice == KeepServer && reason == KeepServerReason || choice == UseCaptured && reason == UseCapturedReason;

    // The controls of the captured content that state PASS although the server copy the device edited (base, null for
    // a create) did not state PASS for that same statement. Any such control refuses the capture (online statement).
    // QA OFF-06 #3: a PASS is a statement about one control measure of one hazard. It is "kept" only when the base states
    // PASS for the same control id under the same hazard AND the content the statement was made about is unchanged
    // (description, kind, required, barrier references, barrier type, evidence references). Reusing a control id for new
    // or changed content, or moving it to another hazard, is a new statement and stays online.
    public static Guid[] NewEffectivenessClaims(RiskAssessmentContent? baseContent, RiskAssessmentContent? captured)
    {
        if (captured?.Hazards == null) return [];
        var stated = new Dictionary<Guid, (Guid Hazard, RiskControl Control)>();
        foreach (var h in baseContent?.Hazards ?? [])
            if (h?.Controls != null)
                foreach (var c in h.Controls)
                    if (c != null && c.Effectiveness == RiskPolicy.Pass) stated.TryAdd(c.Id, (h.Id, c));
        return [.. captured.Hazards.Where(h => h?.Controls != null).SelectMany(h => h.Controls.Where(c => c != null && c.Effectiveness == RiskPolicy.Pass &&
            !(stated.TryGetValue(c.Id, out var s) && s.Hazard == h.Id && SameStatement(s.Control, c))).Select(c => c.Id))];
    }

    // QA OFF-06 #5: applying a captured copy ("useCaptured") never states a PASS that the CURRENT server copy does not state (the
    // server may have withdrawn it since the base), nor one the base did not state: the union of both refusals.
    public static Guid[] ResolutionClaims(RiskAssessmentContent? baseContent, RiskAssessmentContent? captured, RiskAssessmentContent? server) =>
        [.. NewEffectivenessClaims(baseContent, captured).Union(NewEffectivenessClaims(server, captured))];

    // The content a control effectiveness statement was made about (the owner is not part of it).
    public static bool SameStatement(RiskControl stated, RiskControl captured) =>
        stated.Description == captured.Description && stated.Kind == captured.Kind && stated.Required == captured.Required &&
        (stated.BarrierRefs ?? []).SequenceEqual(captured.BarrierRefs ?? [], StringComparer.Ordinal) && stated.BarrierType == captured.BarrierType &&
        (stated.EvidenceRefs ?? []).SequenceEqual(captured.EvidenceRefs ?? []);

    public static bool IsOfflineOperation(string? value) => value != null && Operations.Contains(value, StringComparer.Ordinal);
}
