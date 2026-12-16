namespace Poseidon.Domain;

// A revision of a maintenance plan as it stood when the next one replaced it. Settled: a second person confirmed a later revision, or the work of this one was done and independently verified.
public sealed record MaintenancePlanStep(long Revision, MaintenanceDue Due, bool Critical, bool Settled, Guid AssetId);

// One person does not make due maintenance disappear by editing the plan (safety decision of 16.12.2026): the earlier due state counts until somebody who wrote no revision since then confirms the change.
public static class MaintenanceDueRemovalPolicy
{
    public const string Reason = "DueStateRemovedUnconfirmed", Why = "DUE_STATE_REMOVED_UNCONFIRMED";
    public const int MinReason = 10, MaxReason = 2000;

    // The earlier state that still counts, or null. A critical job outweighs a later one that is not critical. The current revision that is as bad by itself needs no reminder of an earlier one.
    public static MaintenancePlanStep? Held(IEnumerable<MaintenancePlanStep> earlier, MaintenanceDue current, bool critical)
    {
        var held = earlier.Where(s => s.Due.State == "Due" && !s.Settled).OrderByDescending(s => s.Critical).ThenByDescending(s => s.Revision).FirstOrDefault();
        return held == null || current.State == "Due" && (critical || !held.Critical) ? null : held;
    }
    // The confirmation reaches back to the first of them, so that it answers for every edit since then.
    public static long? From(IEnumerable<MaintenancePlanStep> earlier) => earlier.Where(s => s.Due.State == "Due" && !s.Settled).Select(s => (long?)s.Revision).Min();

    // editors: who wrote the revisions after the first due state; null where the writer is not known.
    public static string? Confirm(MaintenancePlanStep? held, string? reason, Guid actor, IReadOnlyCollection<Guid?> editors) => held == null ? "invalid_state" :
        reason?.Trim().Length is not (>= MinReason and <= MaxReason) ? "invalid_reason" : actor == Guid.Empty || editors.Any(e => e == null || e == actor) ? "separation_of_duties" : null;
}
