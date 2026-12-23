namespace Poseidon.Domain;

// MD-04 "Ekipman yaşam döngüsü" (docs/analysis/product-ux-gap-20261211.md §3, §2.2): Draft → Active → Inactive → Active.
// Structural master-data rules only. Activating equipment says the record is complete enough to be used in lists, plans
// and work orders; it is not a condition, survey, class or safety decision. Used equipment is deactivated, never deleted,
// so its history, plans, defects and work orders stay readable. An unknown state never transitions (from or to).
public static class EquipmentLifecyclePolicy
{
    public const string Draft = "Draft";
    public const string Active = "Active";
    public const string Inactive = "Inactive";
    public const int ReasonMinimum = 3;
    public const int ReasonLimit = 500;
    public static readonly string[] States = [Draft, Active, Inactive];
    // The identity an equipment record must carry before it can be activated (field keys of EquipmentCommand).
    public static readonly string[] RequiredIdentityFields = ["code", "name"];

    public static bool IsState(string? value) => value is Draft or Active or Inactive;

    // Command shape (400): target state known, version present, a reason within bounds when one is sent.
    public static Dictionary<string, string[]> ValidateCommand(string? targetStatus, string? reason, uint? expectedVersion)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrEmpty(targetStatus)) errors["targetStatus"] = ["required"];
        else if (!IsState(targetStatus)) errors["targetStatus"] = ["unknown_status"];
        if (expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        if (reason != null && (reason.Length > ReasonLimit || reason.Any(char.IsControl))) errors["reason"] = ["invalid_length_or_control"];
        return errors;
    }

    public static string? NormalizeReason(string? reason) => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    // The identity fields that are still blank (an empty or whitespace text counts as missing).
    public static string[] MissingIdentity(string? code, string? name) =>
        [.. new[] { ("code", code), ("name", name) }.Where(f => string.IsNullOrWhiteSpace(f.Item2)).Select(f => f.Item1)];

    // Draft → Active needs the identity fields; Active ⇄ Inactive needs a reason of 3..500 characters. Nothing returns to
    // Draft, and a stored state outside the closed set (or an unknown target) is refused rather than guessed.
    public static EquipmentTransition Evaluate(string? current, string? target, string? reason, string? code, string? name)
    {
        if (!IsState(current) || !IsState(target)) return EquipmentTransition.Refused(EquipmentTransitionOutcome.NotAllowed);
        if (current == target) return EquipmentTransition.Refused(EquipmentTransitionOutcome.Unchanged);
        if (target == Draft) return EquipmentTransition.Refused(EquipmentTransitionOutcome.NotAllowed);
        var text = NormalizeReason(reason);
        if (current == Draft)
        {
            // Draft can only be activated (deactivating a draft that was never in use is not a lifecycle step).
            if (target != Active) return EquipmentTransition.Refused(EquipmentTransitionOutcome.NotAllowed);
            var missing = MissingIdentity(code, name);
            return missing.Length > 0 ? new(EquipmentTransitionOutcome.MissingFields, missing) : EquipmentTransition.Allowed;
        }
        // Active → Inactive and Inactive → Active.
        if (text == null || text.Length < ReasonMinimum || text.Length > ReasonLimit) return EquipmentTransition.Refused(EquipmentTransitionOutcome.ReasonRequired);
        return EquipmentTransition.Allowed;
    }
}

public enum EquipmentTransitionOutcome { Allowed, Unchanged, NotAllowed, MissingFields, ReasonRequired }

public sealed record EquipmentTransition(EquipmentTransitionOutcome Outcome, string[] MissingFields)
{
    public static readonly EquipmentTransition Allowed = new(EquipmentTransitionOutcome.Allowed, []);
    public static EquipmentTransition Refused(EquipmentTransitionOutcome outcome) => new(outcome, []);
}
