using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// PTW (permit to work), 50.01 Rev3 paragraphs 20, 152, 468-628, 660-668, 856, 888 and the N19-N39 / PF01-PF05 rows (1756-1836, 1980-1996).
// One canonical permit per job on one vessel. The product records what people declared and decided; it is no legal permit authority,
// no expert threshold profile and no work instruction (ISM/SOLAS context is informational only, paragraph 20: HSE-G01..G08 stay OPEN).
// Thresholds, retest interval and the list of work types are company rules (paragraph 152: "profil yoksa POLICY_UNRESOLVED"; N31 and PF02:
// "Gaz eşiği/ölçüm sıklığı bu dosyada yok"). A missing rule, an unanswered question or an unmeasured value is UNKNOWN and never READY.

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitControl([property: JsonRequired] Guid Id, [property: JsonRequired] string Description, [property: JsonRequired] bool Required, string? Confirmation)
{ public override string ToString() => nameof(PermitControl); }

// A hazard of this job. SourceHazardId names the hazard of the linked risk assessment it was taken from (same structure, 50.01 J-rows).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitHazard([property: JsonRequired] Guid Id, [property: JsonRequired] string Description, Guid? SourceHazardId, [property: JsonRequired] PermitControl[] Controls)
{ public override string ToString() => nameof(PermitHazard); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitTeamMember([property: JsonRequired] Guid ActorId, [property: JsonRequired] string Role)
{ public override string ToString() => nameof(PermitTeamMember); }

// PermitDraft (50.01 paragraph 468, N21-N27). Drafts may be incomplete (POL-DEFAULT-01); IsolationRequired/GasTestRequired null = not answered,
// "UNKNOWN" = answered as unknown. Both block approval; neither is ever read as "not needed".
// EquipmentIds (N21 paragraph 455 "equipment_ids[] 0..n, scoped FK"): optional references to equipment register assets (technical.Assets) of the same
// vessel. Null = none referenced (older drafts have no such field). The place stays free text: no structured vessel-space register exists yet (N21 location_id gap).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitContent(string? WorkType, string? Title, string? Location, string? Equipment, string? WorkScope, DateTimeOffset? PlannedFrom, DateTimeOffset? PlannedTo,
    Guid? RiskAssessmentId, [property: JsonRequired] PermitTeamMember[] Team, string? IsolationRequired, string? GasTestRequired, [property: JsonRequired] PermitHazard[] Hazards,
    Guid[]? EquipmentIds = null)
{
    public static readonly PermitContent Empty = new(null, null, null, null, null, null, null, null, [], null, null, []);
    public override string ToString() => nameof(PermitContent);
}

// Handback (50.01 paragraph 596, N38): unknown people, tools or site state block the closure, never the record.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitHandback([property: JsonRequired] string PersonnelAccounted, [property: JsonRequired] string ToolsRemoved, [property: JsonRequired] string SiteRestored, string? Remarks)
{ public override string ToString() => nameof(PermitHandback); }

// The approved company thresholds (PTW_GAS_LIMITS). Units are fixed by the product: O2 and LEL in percent, H2S and CO in ppm.
public sealed record PermitGasLimits(decimal O2Min, decimal O2Max, decimal LelMax, decimal H2sMax, decimal CoMax, int RetestMinutes);
public sealed record PermitGasValues(decimal? O2, decimal? Lel, decimal? H2s, decimal? Co, DateOnly? CalibrationDueOn, DateTimeOffset MeasuredAt);
// One prerequisite of the decision gate. State: OK | MISSING | UNKNOWN | BLOCKED. Reasons are codes, never content.
public sealed record PermitCheck(string Key, string State, string[] Reasons);
public sealed record PermitIsolationState(Guid Id, string State, Guid? AppliedBy);
// SIMOPS (50.01 Rev3 paragraphs 175-177, N21 paragraph 455, N29 paragraph 463, SIM-01 paragraph 639): another permit of the same vessel
// that is not ended. Its window, place, equipment and isolation points are read on the server, never taken from the request.
// EquipmentIds and IsolationAssets are exact equipment register references (N21); an exact shared reference is a stronger reason than equal text.
public sealed record PermitSimopsCandidate(Guid Id, string PermitNo, string? WorkType, string State, DateTimeOffset? PlannedFrom, DateTimeOffset? PlannedTo, string? Location,
    string? Equipment, string[] IsolationPoints, Guid[]? EquipmentIds = null, Guid[]? IsolationAssets = null);
// A permit whose window overlaps this one. Matches: SAME_EQUIPMENT_REF | SAME_ISOLATION_ASSET (exact register references) | SAME_LOCATION | SAME_EQUIPMENT |
// SAME_ISOLATION_POINT (equal text) | LOCATION_UNKNOWN | SAME_VESSEL_WINDOW.
// A free-text place that does not match is no proof of separation: every overlap on the vessel is listed and needs a human SIMOPS review. Neither is an exact
// reference match a product decision: it only names the stronger reason a person reviews.
public sealed record PermitSimopsConflict(Guid PermitId, string PermitNo, string? WorkType, string State, DateTimeOffset PlannedFrom, DateTimeOffset PlannedTo, string? Location, string[] Matches);
// The overlap set of one permit, its hash and the hash a person reviewed (null = never reviewed). Incomplete = the server could not read every candidate.
public sealed record PermitSimops(PermitSimopsConflict[] Conflicts, string Hash, string? ReviewedHash, bool Incomplete = false)
{
    public static readonly PermitSimops None = new([], "", null);
}
public sealed record PermitTransition(string? ToState, string? Failure, string[] Missing)
{
    public static PermitTransition To(string state) => new(state, null, []);
    public static PermitTransition Fail(string failure, params string[] missing) => new(null, failure, missing);
}

public static class PermitToWorkPolicy
{
    public const string SourceVersion = "50.01-Rev3:6eee8e317f011b1f9b4a98301230fb422e37a05e83d407fe216594eed7c83507:p20,152,468-628,660-668,856,N19-N39,PF01-PF05";
    public const string ReadPermission = "hse.ptw.read", WritePermission = "hse.ptw.write", ApprovePermission = "hse.ptw.approve",
        IsolationVerifyPermission = "hse.ptw.isolation.verify", GasRecordPermission = "hse.ptw.gas.record", ClosePermission = "hse.ptw.close";

    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Returned = "RETURNED", Rejected = "REJECTED", Issued = "ISSUED", Active = "ACTIVE",
        Suspended = "SUSPENDED", HandbackPending = "HANDBACK_PENDING", Closed = "CLOSED", Cancelled = "CANCELLED";
    public static readonly string[] States = [Draft, Submitted, Returned, Rejected, Issued, Active, Suspended, HandbackPending, Closed, Cancelled];
    public const string Submit = "SUBMIT", Return = "RETURN", Reject = "REJECT", Approve = "APPROVE", Activate = "ACTIVATE", Suspend = "SUSPEND", Resume = "RESUME",
        Handback = "HANDBACK", Close = "CLOSE", Cancel = "CANCEL";
    public static readonly string[] Steps = [Submit, Return, Reject, Approve, Activate, Suspend, Resume, Handback, Close, Cancel];
    // Steps that are a decision of an independent person (approver or closer); the people who wrote or submitted the permit give none of them.
    public static readonly string[] DecisionSteps = [Return, Reject, Approve, Resume];
    public static readonly string[] ReasonSteps = [Return, Reject, Approve, Suspend, Resume, Close, Cancel];
    public const string IsolationAdd = "ISOLATION_ADD", IsolationApply = "ISOLATION_APPLY", IsolationVerify = "ISOLATION_VERIFY", IsolationRemove = "ISOLATION_REMOVE", GasRecord = "GAS_RECORD";
    public static readonly string[] IsolationActions = ["ADD", "APPLY", "VERIFY", "REMOVE"];
    public const string SimopsReview = "SIMOPS_REVIEW";
    public static readonly string[] EventActions = ["CREATE", "EDIT", .. Steps, IsolationAdd, IsolationApply, IsolationVerify, IsolationRemove, GasRecord, SimopsReview];
    // Event actions that carry the reason of a person (the steps above and the SIMOPS review).
    public static readonly string[] ReasonActions = [.. ReasonSteps, SimopsReview];
    public static readonly string[] SimopsMatches = ["SAME_EQUIPMENT_REF", "SAME_ISOLATION_ASSET", "SAME_LOCATION", "SAME_EQUIPMENT", "SAME_ISOLATION_POINT", "LOCATION_UNKNOWN", "SAME_VESSEL_WINDOW"];
    public const string Planned = "PLANNED", Applied = "APPLIED", Verified = "VERIFIED", Removed = "REMOVED";
    public static readonly string[] IsolationStates = [Planned, Applied, Verified, Removed];
    public static readonly string[] Answers = ["YES", "NO", "UNKNOWN"];
    public static readonly string[] TeamRoles = ["PERFORMER", "SUPERVISOR", "STANDBY"];
    // Stage on the register (50.01 paragraph 888 projection): application -> hazards/controls -> isolation -> gas -> approval -> issued/active -> suspended/handback -> closed.
    public static readonly string[] Stages = ["APPLICATION", "HAZARDS", "ISOLATION", "GAS", "APPROVAL", "ISSUED", "ACTIVE", "SUSPENDED", "HANDBACK", "CLOSED", "ENDED"];
    // Current effective authorization (N35): never VALID without every current prerequisite; historic ACTIVE is not current.
    public static readonly string[] Authorizations = ["UNCONFIRMED", "VALID", "REVIEW_REQUIRED", "SUSPENDED", "EXPIRED", "CLOSED"];
    public static readonly string[] CheckStates = ["OK", "MISSING", "UNKNOWN", "BLOCKED"];
    public static readonly string[] GasResults = ["WITHIN", "OUTSIDE", "INCOMPLETE", "NO_LIMITS", "CALIBRATION_EXPIRED", "CALIBRATION_UNKNOWN"];
    // Company rule areas of PTW_GAS_LIMITS; each one exactly once with a decimal value.
    public const string O2Min = "O2_MIN", O2Max = "O2_MAX", LelMax = "LEL_MAX", H2sMax = "H2S_MAX", CoMax = "CO_MAX", RetestMinutes = "RETEST_MINUTES";
    public static readonly string[] GasLimitAreas = [O2Min, O2Max, LelMax, H2sMax, CoMax, RetestMinutes];
    public const int MaxHazards = 30, MaxControls = 30, MaxTeam = 50, MaxIsolations = 100, MaxReadings = 500, MaxRetestMinutes = 24 * 60, MaxEquipmentRefs = 20;

    public static bool Editable(string state) => state is Draft or Returned;
    // Only a permit that was never in force may be withdrawn; afterwards it is handed back and closed.
    /// <summary>Open before its approval: the register offers the cancel step. From the approval on a permit leaves force only in its own steps.</summary>
    public static bool Open(string state) => state is Draft or Returned or Submitted;
    public static bool Ended(string state) => state is Rejected or Closed or Cancelled;
    public static bool InForce(string state) => state is Issued or Active or Suspended;
    public static bool Expired(string state, PermitContent c, DateTimeOffset now) => InForce(state) && c.PlannedTo is { } to && now >= to;
    public static bool NeedsReason(string step) => ReasonSteps.Contains(step);

    private static bool Answer(string? value) => value == null || Answers.Contains(value);
    private static bool Short(string? value, int max = 200) => value == null || value.Length >= 1 && value.Length <= max && value.Trim().Length > 0 && !value.Any(char.IsControl);

    // Structural bounds for a storable draft. Completeness is a separate submit check.
    public static bool ValidDraft(PermitContent? c)
    {
        if (c?.Team == null || c.Hazards == null) return false;
        if (!Short(c.WorkType, 40) || c.WorkType != null && !c.WorkType.All(x => char.IsAsciiLetterOrDigit(x) || x is '_' or '-' or '.') || !Short(c.Title) || !Short(c.Location) || !Short(c.Equipment) ||
            c.WorkScope != null && !RiskPolicy.TextLong(c.WorkScope) || c.RiskAssessmentId == Guid.Empty || !Answer(c.IsolationRequired) || !Answer(c.GasTestRequired)) return false;
        if (c.PlannedFrom is { } from && c.PlannedTo is { } to && to <= from) return false;
        if (c.EquipmentIds is { } refs && (refs.Length > MaxEquipmentRefs || refs.Any(x => x == Guid.Empty) || refs.Distinct().Count() != refs.Length)) return false;
        if (c.Team.Length > MaxTeam || c.Team.Any(t => t == null || t.ActorId == Guid.Empty || !TeamRoles.Contains(t.Role)) || c.Team.Select(t => (t.ActorId, t.Role)).Distinct().Count() != c.Team.Length) return false;
        if (c.Hazards.Length > MaxHazards) return false;
        var ids = new HashSet<Guid>();
        foreach (var h in c.Hazards)
        {
            if (h == null || h.Id == Guid.Empty || !ids.Add(h.Id) || !RiskPolicy.TextLong(h.Description) || h.SourceHazardId == Guid.Empty || h.Controls == null || h.Controls.Length > MaxControls) return false;
            foreach (var x in h.Controls) if (x == null || x.Id == Guid.Empty || !ids.Add(x.Id) || !RiskPolicy.TextLong(x.Description) || !Answer(x.Confirmation)) return false;
        }
        return true;
    }

    // POL-DEFAULT-01: a draft is free, a submission needs every required field. UNKNOWN answers may be submitted; they keep the approval closed.
    public static string[] SubmitMissing(PermitContent c)
    {
        var missing = new List<string>();
        if (c.WorkType == null) missing.Add("work_type");
        if (c.Title == null) missing.Add("title");
        if (c.Location == null) missing.Add("location");
        if (c.WorkScope == null) missing.Add("work_scope");
        if (c.PlannedFrom == null) missing.Add("planned_from");
        if (c.PlannedTo == null) missing.Add("planned_to");
        if (c.RiskAssessmentId == null) missing.Add("risk_assessment");
        if (c.Team.All(t => t.Role != "PERFORMER")) missing.Add("team_performer");
        if (c.Team.All(t => t.Role != "SUPERVISOR")) missing.Add("team_supervisor");
        if (c.Hazards.Length == 0) missing.Add("hazards");
        if (c.Hazards.Any(h => h.Controls.Length == 0)) missing.Add("hazard_without_control");
        if (c.IsolationRequired == null) missing.Add("isolation_required");
        if (c.GasTestRequired == null) missing.Add("gas_test_required");
        return [.. missing];
    }

    // B-04 (GAP-DATA-03): a work type outside the approved company list, or any code while no list is approved, is not a filled field.
    public static string[] SubmitMissing(PermitContent c, bool? workTypeListed) => c.WorkType != null && workTypeListed != true ? [.. SubmitMissing(c), "work_type_invalid"] : SubmitMissing(c);

    // Company thresholds from the approved PTW_GAS_LIMITS rule; null when an area is missing, repeated or not a number (the rule is then incomplete).
    public static PermitGasLimits? Limits(IEnumerable<(string? Area, string? Text)> items)
    {
        var all = items.ToArray(); var values = new Dictionary<string, decimal>();
        foreach (var area in GasLimitAreas)
        {
            var hits = all.Where(i => i.Area == area).ToArray();
            if (hits.Length != 1 || !Decimal(hits[0].Text, out var value)) return null;
            values[area] = value;
        }
        var retest = values[RetestMinutes];
        if (values[O2Min] >= values[O2Max] || retest != decimal.Truncate(retest) || retest < 1 || retest > MaxRetestMinutes) return null;
        return new(values[O2Min], values[O2Max], values[LelMax], values[H2sMax], values[CoMax], (int)retest);
    }
    public static bool Decimal(string? text, out decimal value)
    {
        value = 0;
        return text is { Length: >= 1 and <= 12 } && text.All(c => char.IsAsciiDigit(c) || c == '.') && text.Count(c => c == '.') <= 1 && text[0] != '.' && text[^1] != '.' &&
            decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value >= 0 && value <= 100000;
    }
    public static bool ValidReading(decimal? o2, decimal? lel, decimal? h2s, decimal? co) =>
        (o2 == null || o2 is >= 0 and <= 100) && (lel == null || lel is >= 0 and <= 100) && (h2s == null || h2s is >= 0 and <= 100000) && (co == null || co is >= 0 and <= 100000) &&
        new[] { o2, lel, h2s, co }.Any(v => v != null) && new[] { o2, lel, h2s, co }.All(v => v == null || decimal.Round(v.Value, 2) == v.Value);

    // A reading against the current company thresholds. A value not measured is unknown, never zero; a calibration that is due before the day of the
    // measurement makes the device result unusable.
    public static string GasResult(PermitGasLimits? limits, PermitGasValues r)
    {
        if (limits == null) return "NO_LIMITS";
        if (r.O2 is { } o2 && (o2 < limits.O2Min || o2 > limits.O2Max) || r.Lel > limits.LelMax || r.H2s > limits.H2sMax || r.Co > limits.CoMax) return "OUTSIDE";
        if (r.CalibrationDueOn == null) return "CALIBRATION_UNKNOWN";
        if (r.CalibrationDueOn < DateOnly.FromDateTime(r.MeasuredAt.UtcDateTime)) return "CALIBRATION_EXPIRED";
        if (r.O2 == null || r.Lel == null || r.H2s == null || r.Co == null) return "INCOMPLETE";
        return "WITHIN";
    }

    public static PermitCheck GasCheck(PermitContent c, PermitGasLimits? limits, PermitGasValues? latest, DateTimeOffset now)
    {
        if (c.GasTestRequired == "NO") return new("gas", "OK", ["gas_test_not_required"]);
        if (c.GasTestRequired == null) return new("gas", "MISSING", ["gas_test_required"]);
        if (c.GasTestRequired == "UNKNOWN") return new("gas", "UNKNOWN", ["gas_requirement_unknown"]);
        if (limits == null) return new("gas", "UNKNOWN", ["gas_limits_rule_missing"]);
        if (latest == null) return new("gas", "MISSING", ["gas_reading"]);
        return GasResult(limits, latest) switch
        {
            "OUTSIDE" => new("gas", "BLOCKED", ["gas_outside_limits"]),
            "CALIBRATION_EXPIRED" => new("gas", "BLOCKED", ["calibration_expired"]),
            "CALIBRATION_UNKNOWN" => new("gas", "UNKNOWN", ["calibration_unknown"]),
            "INCOMPLETE" => new("gas", "UNKNOWN", ["gas_value_unknown"]),
            _ => now - latest.MeasuredAt > TimeSpan.FromMinutes(limits.RetestMinutes) ? new("gas", "MISSING", ["gas_reading_expired"]) : new("gas", "OK", [])
        };
    }

    public static PermitCheck IsolationCheck(PermitContent c, IReadOnlyCollection<PermitIsolationState> points)
    {
        if (c.IsolationRequired == "NO") return points.Any(p => p.State is Applied) ? new("isolation", "MISSING", ["isolation_not_verified"]) : new("isolation", "OK", ["isolation_not_required"]);
        if (c.IsolationRequired == null) return new("isolation", "MISSING", ["isolation_required"]);
        if (c.IsolationRequired == "UNKNOWN") return new("isolation", "UNKNOWN", ["isolation_requirement_unknown"]);
        var live = points.Where(p => p.State != Removed).ToArray();
        if (live.Length == 0) return new("isolation", "MISSING", ["isolation_points"]);
        return live.All(p => p.State == Verified) ? new("isolation", "OK", []) : new("isolation", "MISSING", ["isolation_not_verified"]);
    }

    public static PermitCheck HazardCheck(PermitContent c)
    {
        if (c.Hazards.Length == 0) return new("hazards", "MISSING", ["hazards"]);
        if (c.Hazards.Any(h => h.Controls.Length == 0)) return new("hazards", "MISSING", ["hazard_without_control"]);
        var required = c.Hazards.SelectMany(h => h.Controls).Where(x => x.Required).ToArray();
        if (required.Length == 0) return new("hazards", "MISSING", ["required_control"]);
        if (required.Any(x => x.Confirmation == "NO")) return new("hazards", "BLOCKED", ["control_not_in_place"]);
        if (required.Any(x => x.Confirmation != "YES")) return new("hazards", "UNKNOWN", ["control_unconfirmed"]);
        return new("hazards", "OK", []);
    }

    // Risk: "APPROVED_CURRENT" | "NOT_APPROVED" | "CHANGED" | "UNAVAILABLE" | null (no link).
    public static PermitCheck RiskCheck(string? risk) => risk switch
    {
        null => new("risk_assessment", "MISSING", ["risk_assessment"]),
        "APPROVED_CURRENT" => new("risk_assessment", "OK", []),
        "NOT_APPROVED" => new("risk_assessment", "BLOCKED", ["risk_assessment_not_approved"]),
        "CHANGED" => new("risk_assessment", "BLOCKED", ["risk_assessment_changed"]),
        _ => new("risk_assessment", "UNKNOWN", ["risk_assessment_unavailable"])
    };

    // Work type: true = in the approved company list; false = not in it; null = the company approved no list yet.
    // Without an approved list the row stays UNKNOWN whatever the draft holds; a code is accepted only from the list.
    public static PermitCheck WorkTypeCheck(PermitContent c, bool? listed) => listed == null ? new("work_type", "UNKNOWN", ["work_type_rule_missing"]) :
        c.WorkType == null ? new("work_type", "MISSING", ["work_type"]) : listed == true ? new("work_type", "OK", []) : new("work_type", "BLOCKED", ["work_type_not_listed"]);

    public static PermitCheck WindowCheck(PermitContent c, DateTimeOffset now) => c.PlannedFrom == null || c.PlannedTo == null ? new("window", "MISSING", ["planned_window"]) :
        now >= c.PlannedTo ? new("window", "BLOCKED", ["window_passed"]) : new("window", "OK", []);

    // Separation of duties (50.01 paragraph 856): the deciding person wrote, submitted or works under none of it.
    public static PermitCheck IndependenceCheck(Guid decider, IReadOnlyCollection<Guid> authors, PermitContent c) =>
        authors.Contains(decider) ? new("independence", "BLOCKED", ["decider_is_author"]) : c.Team.Any(t => t.ActorId == decider) ? new("independence", "BLOCKED", ["decider_in_team"]) : new("independence", "OK", []);

    // ---- SIMOPS / overlapping permits (B-03, GAP-V6-PTW-01) -------------------------------------------------------------
    // Free text compared without case and repeated blanks; "Engine room" and "E/R" stay different, which is why a place that does not match
    // never clears an overlap by itself.
    public static string? Normal(string? value) => string.IsNullOrWhiteSpace(value) ? null : string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    // Half-open windows [from, to): a permit ending exactly when the other starts does not overlap.
    public static bool Overlaps(DateTimeOffset fromA, DateTimeOffset toA, DateTimeOffset fromB, DateTimeOffset toB) => fromA < toB && fromB < toA;

    // Every not-ended permit of the same vessel whose window overlaps this one. A candidate without a window (only a draft can lack one; submission
    // requires it) is left out until it has one; giving it a window changes this permit's overlap hash, so an earlier review goes stale.
    public static PermitSimopsConflict[] SimopsConflicts(Guid self, PermitContent c, IEnumerable<string> ownPoints, IEnumerable<PermitSimopsCandidate> others,
        IEnumerable<Guid>? ownIsolationAssets = null)
    {
        if (c.PlannedFrom is not { } from || c.PlannedTo is not { } to) return [];
        var location = Normal(c.Location); var equipment = Normal(c.Equipment);
        var points = ownPoints.Select(Normal).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var ownRefs = (c.EquipmentIds ?? []).ToHashSet(); var ownAssets = (ownIsolationAssets ?? []).ToHashSet();
        var result = new List<PermitSimopsConflict>();
        foreach (var o in others)
        {
            if (o.Id == self || Ended(o.State) || o.PlannedFrom is not { } of || o.PlannedTo is not { } ot || !Overlaps(from, to, of, ot)) continue;
            var matches = new List<string>();
            var otherRefs = o.EquipmentIds ?? []; var otherAssets = o.IsolationAssets ?? [];
            // Exact register references (N21): the same asset named as work equipment, or an isolation point on an asset the other job works on or isolates.
            if (otherRefs.Any(ownRefs.Contains)) matches.Add("SAME_EQUIPMENT_REF");
            if (otherAssets.Any(x => ownRefs.Contains(x) || ownAssets.Contains(x)) || otherRefs.Any(ownAssets.Contains)) matches.Add("SAME_ISOLATION_ASSET");
            var otherLocation = Normal(o.Location);
            if (otherLocation == null) matches.Add("LOCATION_UNKNOWN"); else if (location != null && otherLocation == location) matches.Add("SAME_LOCATION");
            if (equipment != null && Normal(o.Equipment) == equipment) matches.Add("SAME_EQUIPMENT");
            if (o.IsolationPoints.Select(Normal).Any(p => p != null && points.Contains(p))) matches.Add("SAME_ISOLATION_POINT");
            if (matches.Count == 0) matches.Add("SAME_VESSEL_WINDOW");
            result.Add(new(o.Id, o.PermitNo, o.WorkType, o.State, of, ot, o.Location, [.. matches]));
        }
        return [.. result.OrderBy(x => x.PlannedFrom).ThenBy(x => x.PermitNo, StringComparer.Ordinal).ThenBy(x => x.PermitId)];
    }

    // The reviewed scope: this permit's window, place and equipment and, per overlapping permit, its id, window, place and matches. Any change of
    // one of them (a new overlapping permit, a moved window, another place) gives another hash and the earlier review no longer counts (SIM-01).
    public static string SimopsHash(PermitContent c, IEnumerable<PermitSimopsConflict> conflicts)
    {
        static string T(DateTimeOffset? v) => v?.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) ?? "-";
        // v2: the exact equipment references of this permit are part of the reviewed scope (a changed reference is a changed scope).
        var text = new StringBuilder("simops.v2|").Append(T(c.PlannedFrom)).Append('|').Append(T(c.PlannedTo)).Append('|').Append(Normal(c.Location)).Append('|').Append(Normal(c.Equipment))
            .Append('|').Append(string.Join(',', (c.EquipmentIds ?? []).Order().Select(x => x.ToString("D"))));
        foreach (var x in conflicts.OrderBy(x => x.PermitId))
            text.Append('\n').Append(x.PermitId.ToString("D")).Append('|').Append(T(x.PlannedFrom)).Append('|').Append(T(x.PlannedTo)).Append('|').Append(Normal(x.Location)).Append('|').Append(string.Join(',', x.Matches));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    // The SIMOPS row. The product never decides that two jobs may run together: an overlap needs an APPROVED SIMOPS review record of an independent
    // coordinator (SimopsReviewPolicy, 50.01 paragraphs 176-177, 831-838) bound to the exact overlap set. ReviewedHash is the membership hash of that
    // approved review, null without one. A missing window or place, or an incomplete read, is UNKNOWN and never OK.
    public static PermitCheck SimopsCheck(PermitContent c, PermitSimops s)
    {
        if (c.PlannedFrom == null || c.PlannedTo == null) return new("simops", "UNKNOWN", ["simops_window_unknown"]);
        if (Normal(c.Location) == null) return new("simops", "UNKNOWN", ["simops_location_unknown"]);
        if (s.Incomplete) return new("simops", "UNKNOWN", ["simops_source_incomplete"]);
        if (s.Conflicts.Length == 0) return new("simops", "OK", []);
        if (s.ReviewedHash != null && s.ReviewedHash == s.Hash) return new("simops", "OK", ["simops_reviewed"]);
        return new("simops", "UNKNOWN", [s.ReviewedHash == null ? "simops_review_required" : "simops_review_stale"]);
    }
    // A SIMOPS review may be submitted or approved while the permit can still be worked on or decided, and only when there is an overlap to review
    // whose set equals the expected one (the frozen membership hash at approval, the set the submitter saw at submission).
    public static string? SimopsReviewFailure(string state, PermitContent c, PermitSimops s, string expectedHash)
    {
        if (Ended(state) || state == HandbackPending) return "invalid_state";
        if (c.PlannedFrom == null || c.PlannedTo == null || Normal(c.Location) == null || s.Incomplete) return "simops_scope_unknown";
        if (s.Conflicts.Length == 0) return "simops_no_overlap";
        return s.Hash == expectedHash ? null : "simops_changed";
    }

    // The decision gate of the approval (and of a resumption). Every row is shown; the button opens only when all are OK.
    public static PermitCheck[] Gate(PermitContent c, bool? workTypeListed, string? risk, IReadOnlyCollection<PermitIsolationState> points, PermitGasLimits? limits, PermitGasValues? latest,
        DateTimeOffset now, Guid? decider, IReadOnlyCollection<Guid> authors, PermitSimops simops)
    {
        var missing = SubmitMissing(c, workTypeListed);
        var checks = new List<PermitCheck>
        {
            new("application", missing.Length == 0 ? "OK" : "MISSING", missing),
            WorkTypeCheck(c, workTypeListed), RiskCheck(risk), HazardCheck(c), IsolationCheck(c, points), GasCheck(c, limits, latest, now), WindowCheck(c, now), SimopsCheck(c, simops)
        };
        if (decider is { } d) checks.Add(IndependenceCheck(d, authors, c));
        return [.. checks];
    }
    public static bool Open(IEnumerable<PermitCheck> gate) => gate.All(g => g.State == "OK");
    public static string[] Blockers(IEnumerable<PermitCheck> gate) => [.. gate.Where(g => g.State != "OK").SelectMany(g => g.Reasons.Length == 0 ? [g.Key] : g.Reasons).Distinct()];

    // The register stage of a permit. Before submission the first open part of the application decides it.
    public static string Stage(string state, PermitContent c, IReadOnlyCollection<PermitIsolationState> points, PermitCheck gas) => state switch
    {
        Draft or Returned => SubmitMissing(c).Except(["hazards", "hazard_without_control", "isolation_required", "gas_test_required"]).Any() ? "APPLICATION"
            : HazardCheck(c).State != "OK" ? "HAZARDS" : IsolationCheck(c, points).State != "OK" ? "ISOLATION" : gas.State != "OK" ? "GAS" : "APPROVAL",
        Submitted => "APPROVAL",
        Issued => "ISSUED",
        Active => "ACTIVE",
        Suspended => "SUSPENDED",
        HandbackPending => "HANDBACK",
        Closed => "CLOSED",
        _ => "ENDED"
    };

    // Effective authorization (N35). Only an ACTIVE permit inside its window whose every current prerequisite holds is VALID.
    public static (string State, string[] Reasons) Authorization(string state, PermitContent c, DateTimeOffset now, PermitCheck[] currentGate)
    {
        if (state is Closed or HandbackPending) return ("CLOSED", []);
        if (Ended(state)) return ("CLOSED", [state.ToLowerInvariant()]);
        if (Expired(state, c, now)) return ("EXPIRED", ["window_passed"]);
        if (state == Suspended) return ("SUSPENDED", []);
        if (state != Active) return ("UNCONFIRMED", [state == Issued ? "permit_not_active" : "permit_not_issued"]);
        var open = currentGate.Where(g => g.Key is not ("independence" or "application")).ToArray();
        return Open(open) ? ("VALID", []) : ("REVIEW_REQUIRED", Blockers(open));
    }

    // Handback answers that still stop the closure: anything but YES.
    public static string[] HandbackOpen(PermitHandback? h) => h == null ? ["handback"] :
        [.. new[] { ("personnel_accounted", h.PersonnelAccounted), ("tools_removed", h.ToolsRemoved), ("site_restored", h.SiteRestored) }.Where(x => x.Item2 != "YES").Select(x => x.Item1)];
    public static bool ValidHandback(PermitHandback? h) => h != null && Answers.Contains(h.PersonnelAccounted) && Answers.Contains(h.ToolsRemoved) && Answers.Contains(h.SiteRestored) &&
        (h.Remarks == null || RiskPolicy.TextLong(h.Remarks));

    // Workflow transitions (50.01 paragraphs 484-628). Rights, the gate and the independence are checked by the caller with the same codes.
    public static PermitTransition Next(string state, string step, bool everActive, PermitContent c, DateTimeOffset now) => step switch
    {
        Submit => Editable(state) ? SubmitMissing(c) is { Length: > 0 } m ? PermitTransition.Fail("required_fields_missing", m) : PermitTransition.To(Submitted) : PermitTransition.Fail("invalid_state"),
        Return => state == Submitted ? PermitTransition.To(Returned) : PermitTransition.Fail("invalid_state"),
        Reject => state == Submitted ? PermitTransition.To(Rejected) : PermitTransition.Fail("invalid_state"),
        Approve => state == Submitted ? PermitTransition.To(Issued) : PermitTransition.Fail("invalid_state"),
        Activate => state != Issued ? PermitTransition.Fail("invalid_state") : Expired(state, c, now) ? PermitTransition.Fail("permit_window_closed")
            : c.PlannedFrom is { } from && now < from ? PermitTransition.Fail("permit_window_not_started") : PermitTransition.To(Active),
        Suspend => state is Issued or Active ? PermitTransition.To(Suspended) : PermitTransition.Fail("invalid_state"),
        // A permit that was never active goes back to ISSUED; a new activation is its own step.
        Resume => state != Suspended ? PermitTransition.Fail("invalid_state") : Expired(state, c, now) ? PermitTransition.Fail("permit_window_closed") : PermitTransition.To(everActive ? Active : Issued),
        Handback => state is Active or Suspended || state == Issued && everActive ? PermitTransition.To(HandbackPending) : PermitTransition.Fail("invalid_state"),
        Close => state == HandbackPending ? PermitTransition.To(Closed) : PermitTransition.Fail("invalid_state"),
        Cancel => state is Draft or Returned or Submitted || state is Issued or Suspended && !everActive ? PermitTransition.To(Cancelled) : PermitTransition.Fail("invalid_state"),
        _ => PermitTransition.Fail("invalid_request")
    };

    // Isolation point steps (paragraph 660-664, PF05): applied, verified by another person, removed only when no work relies on it any more.
    public static string? IsolationFailure(string permitState, string? pointState, string action, Guid actor, Guid? appliedBy) => action switch
    {
        "ADD" => pointState != null ? "invalid_state" : permitState is Draft or Returned or Submitted ? null : "invalid_state",
        "APPLY" => pointState != Planned || Ended(permitState) || permitState == HandbackPending ? "invalid_state" : null,
        "VERIFY" => pointState != Applied || Ended(permitState) || permitState == HandbackPending ? "invalid_state" : appliedBy == actor ? "separation_of_duties" : null,
        "REMOVE" => pointState is not (Applied or Verified) ? "invalid_state" : permitState is Submitted || InForce(permitState) ? "isolation_needed_by_permit" : null,
        _ => "invalid_request"
    };
}
