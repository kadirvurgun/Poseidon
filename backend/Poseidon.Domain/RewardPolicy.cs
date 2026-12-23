using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// REWARD-INCENTIVE-20261207 (PO UAT reward-and-incentive): 57.01 Rev3 beyond RECOGNITION_ONLY. Rubrics, reward catalog, program reward
// settings (POINTS / CONTROLLED_AWARD), independent rubric review, append-only points ledger, budget and stock controlled awards and
// independent appeals. Hard rules of 57.01 §2 (paragraph:9-15): no zero-accident or few-report criterion, no deduction for honest reporting,
// no confidential reporter identity, no public ranking, no employment/discipline/health use, no health data in a rubric. Points are not
// money; POSEIDON never moves money (paragraph:6, §8).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardCriterion([property: JsonRequired] string CriterionId, [property: JsonRequired] string Label, [property: JsonRequired] string Description,
    [property: JsonRequired] decimal MinScore, [property: JsonRequired] decimal MaxScore, [property: JsonRequired] decimal Weight, [property: JsonRequired] string RequiredEvidenceType);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardRubricContent([property: JsonRequired] string Name, [property: JsonRequired] RewardCriterion[] Criteria);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardCatalogContent([property: JsonRequired] string Name, [property: JsonRequired] string Kind, [property: JsonRequired] decimal UnitValue, [property: JsonRequired] string Currency,
    [property: JsonRequired] string StockMode, int? StockQuantity, string? PolicyRef);
// Value null = UNKNOWN (never zero). EvidenceRef names what the reviewer looked at.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RewardScore([property: JsonRequired] string CriterionId, decimal? Value, string? EvidenceRef);
public sealed record RewardSettingsInput(string? Mode, string? PrivacyMode, Guid? RubricRevisionId, Guid? BudgetRef, decimal? BudgetAmount, string? Currency, decimal? MaxPointsPerDecision, int? AppealDays);
public sealed record RewardStep(string? ToState, string? Failure, int Status = 200)
{
    public static RewardStep To(string state) => new(state, null);
    public static RewardStep No(int status, string failure) => new(null, failure, status);
}

public static partial class RewardPolicy
{
    public const string SourceVersion = "57.01:rev3";
    // 57.01 §3 paragraph:17-49. The four 13.05 recognition permissions stay; the rest are added by this package.
    public const string Nominate = RecognitionPolicy.NominatePermission, Decide = RecognitionPolicy.ReviewPermission, Manage = RecognitionPolicy.ManagePermission, Publish = RecognitionPolicy.PublishPermission;
    public const string ReviewAssign = "reward.review.assign", EvidenceVerify = "reward.evidence.verify", AwardReserve = "reward.award.reserve", AwardApprove = "reward.award.approve",
        FulfillmentRecord = "reward.fulfillment.record", AppealAssign = "reward.appeal.assign", AppealDecide = "reward.appeal.decide";
    public static readonly string[] AddedPermissions = [ReviewAssign, EvidenceVerify, AwardReserve, AwardApprove, FulfillmentRecord, AppealAssign, AppealDecide];
    public static readonly string[] StaffPermissions = [Decide, Manage, Publish, .. AddedPermissions];

    public const string RecognitionOnly = "RECOGNITION_ONLY", Points = "POINTS", ControlledAward = "CONTROLLED_AWARD";
    public static readonly string[] Modes = [RecognitionOnly, Points, ControlledAward];
    public static readonly string[] PrivacyModes = ["PRIVATE", "TEAM_AGGREGATE", "CONSENTED_INTERNAL"];
    public const string Rubric = "RUBRIC", Catalog = "CATALOG";
    public static readonly string[] DefinitionKinds = [Rubric, Catalog];
    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Published = "PUBLISHED", Retired = "RETIRED";
    public static readonly string[] DefinitionStates = [Draft, InReview, Published, Retired];
    public static readonly string[] DefinitionActions = ["submit", "approve", "return", "revise", "retire"];
    public static readonly string[] EvidenceTypes = ["DOCUMENT", "RECORD", "OBSERVATION", "TRAINING_RECORD", "WITNESS_STATEMENT"];
    public static readonly string[] CatalogKinds = ["NON_MONETARY", "MONETARY"];
    public static readonly string[] StockModes = ["UNLIMITED", "FINITE"];
    // 57.01 §9 paragraph:253-286 starting values.
    public const decimal DefaultMaxPoints = 100m;
    public const int DefaultAppealDays = 30, MaxCriteria = 20;

    [GeneratedRegex("^[A-Z][A-Z0-9._-]{2,63}$")] private static partial Regex CodePattern();
    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,31}$")] private static partial Regex CriterionPattern();
    [GeneratedRegex("^[A-Z]{3}$")] private static partial Regex CurrencyPattern();
    public static bool Code(string? value) => value != null && CodePattern().IsMatch(value);
    public static bool Text(string? value, int max) => value != null && value.Trim().Length > 0 && value.Length <= max && !value.Any(c => char.IsControl(c) && c is not ('\n' or '\t'));
    public static bool Reason(string? value) => RecommendationPolicy.Text(value, 10, 2000);
    public static bool Decimals(decimal value, int places) => decimal.Round(value, places) == value;

    // 57.01 §2 paragraph:9 and paragraph:14, §9 reward.allow_zero_incident_metric=false (fixed). A criterion that rewards few accidents or
    // few reports, deducts for reporting, uses health data or feeds an employment/discipline decision is refused by validation.
    private static readonly string[] Forbidden = [
        "zero accident", "zero incident", "zero harm", "accident free", "accident-free", "incident free", "incident-free", "no accident", "no incident", "fewer accident", "few accident",
        "lost time injur", "ltif", "trir", "fewer near miss", "few near miss", "fewer near-miss", "fewer report", "few report", "fewest", "least report", "least incident", "number of report", "report count", "reporting rate",
        "deduct", "penalt", "sifir kaza", "kazasiz", "kaza sayisi", "az kaza", "kaza orani", "ramak kala sayisi", "yakin kaza sayisi", "az yakin kaza", "az ramak kala", "bildirim sayisi", "bildirim adedi", "rapor sayisi", "az rapor",
        "az bildirim", "puan kesinti", "ceza", "kesinti",
        "health", "medical", "sickness", "sick leave", "illness", "diagnos", "medication", "pregnan", "disabilit", "mental", "saglik", "tibbi", "hastalik", "ilac", "engellilik", "hamile", "rapor gunu",
        "promotion", "dismiss", "termination", "disciplin", "hiring", "terfi", "isten cikar", "disiplin", "ise alim"];
    public static string Fold(string text)
    {
        var lowered = text.ToLowerInvariant().Replace('ı', 'i').Replace('ş', 's').Replace('ğ', 'g').Replace('ü', 'u').Replace('ö', 'o').Replace('ç', 'c').Replace('İ', 'i');
        var normalized = lowered.Normalize(NormalizationForm.FormD);
        return new string([.. normalized.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
    }
    // Terms match from the start of a word, so "environmental" or "multifunction" never hit "mental" or "ltif".
    public static bool ForbiddenCriterion(params string?[] texts) => texts.OfType<string>().Select(t => " " + new string([.. Fold(t).Select(c => char.IsLetterOrDigit(c) ? c : ' ')]) + " ")
        .Any(t => Forbidden.Any(f => t.Contains(" " + f.Replace('-', ' '), StringComparison.Ordinal)));

    public static Dictionary<string, string[]> ValidateRubric(RewardRubricContent? c)
    {
        var e = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (c == null || c.Criteria == null) { e["criteria"] = ["required"]; return e; }
        if (!Text(c.Name, 200)) e["name"] = ["text_1_200"];
        if (c.Criteria.Length is < 1 or > MaxCriteria) e["criteria"] = ["criteria_1_20"];
        for (var i = 0; i < c.Criteria.Length; i++)
        {
            var x = c.Criteria[i]; var p = $"criteria[{i}]";
            if (x == null) { e[p] = ["required"]; continue; }
            if (x.CriterionId == null || !CriterionPattern().IsMatch(x.CriterionId)) e[p + ".criterionId"] = ["criterion_id_pattern"];
            if (!Text(x.Label, 200)) e[p + ".label"] = ["text_1_200"];
            if (!Text(x.Description, 2000)) e[p + ".description"] = ["text_1_2000"];
            if (x.MinScore < 0 || x.MinScore >= x.MaxScore || x.MaxScore > 999999.99m || !Decimals(x.MinScore, 2) || !Decimals(x.MaxScore, 2)) e[p + ".score"] = ["min_0_below_max"];
            if (x.Weight <= 0 || x.Weight > 1 || !Decimals(x.Weight, 4)) e[p + ".weight"] = ["weight_0_1"];
            if (!EvidenceTypes.Contains(x.RequiredEvidenceType)) e[p + ".requiredEvidenceType"] = ["closed_value"];
            if (ForbiddenCriterion(x.Label, x.Description)) e[p + ".label"] = ["rw_forbidden_criterion"];
        }
        if (ForbiddenCriterion(c.Name)) e["name"] = ["rw_forbidden_criterion"];
        if (c.Criteria.Where(x => x != null).Select(x => x.CriterionId).Distinct(StringComparer.Ordinal).Count() != c.Criteria.Length) e["criteria"] = ["criterion_id_duplicate"];
        // 57.01 §5 paragraph:179: weights add up to exactly 1.0000; RW-35 0.9999 is refused.
        else if (c.Criteria.Length > 0 && c.Criteria.All(x => x != null) && c.Criteria.Sum(x => x.Weight) != 1m) e["criteria"] = ["weights_sum_1"];
        return e;
    }

    public static Dictionary<string, string[]> ValidateCatalog(RewardCatalogContent? c)
    {
        var e = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (c == null) { e["content"] = ["required"]; return e; }
        if (!Text(c.Name, 200)) e["name"] = ["text_1_200"];
        if (ForbiddenCriterion(c.Name)) e["name"] = ["rw_forbidden_criterion"];
        if (!CatalogKinds.Contains(c.Kind)) e["kind"] = ["closed_value"];
        if (c.UnitValue < 0 || c.UnitValue > 9999999999999999.99m || !Decimals(c.UnitValue, 2)) e["unitValue"] = ["decimal_18_2"];
        if (c.Currency == null || !CurrencyPattern().IsMatch(c.Currency)) e["currency"] = ["iso4217"];
        if (!StockModes.Contains(c.StockMode)) e["stockMode"] = ["closed_value"];
        else if (c.StockMode == "FINITE" ? c.StockQuantity is not >= 0 : c.StockQuantity != null) e["stockQuantity"] = ["finite_needs_quantity"];
        if (c.PolicyRef != null && !Text(c.PolicyRef, 200)) e["policyRef"] = ["text_1_200"];
        if (c.Kind == "MONETARY" && c.PolicyRef == null) e["policyRef"] = ["required_for_monetary"];
        return e;
    }

    // 57.01 §13 paragraph:399 and §16 paragraph:485: monetary catalog publication stays closed until the company's verified monetary policy and a
    // registered fulfillment adapter exist. This is a fixed block, not an open question.
    public static string? PublishBlock(RewardCatalogContent c) => c.Kind == "MONETARY" ? "rw_monetary_policy_unverified" : null;

    // Lifecycle of a rubric or catalog revision (57.01 §17 paragraph:488). Approve is by a person who never wrote or submitted the revision.
    public static RewardStep Definition(string state, string action, bool author, string? reason) => action switch
    {
        "submit" => state == Draft ? RewardStep.To(InReview) : RewardStep.No(409, "invalid_state"),
        "approve" when !Reason(reason) => RewardStep.No(400, "invalid_request"),
        "approve" => state != InReview ? RewardStep.No(409, "invalid_state") : author ? RewardStep.No(403, "rw_review_conflict") : RewardStep.To(Published),
        "return" when !Reason(reason) => RewardStep.No(400, "invalid_request"),
        "return" => state == InReview ? RewardStep.To(Draft) : RewardStep.No(409, "invalid_state"),
        "retire" when !Reason(reason) => RewardStep.No(400, "invalid_request"),
        "retire" => state == Published ? RewardStep.To(Retired) : RewardStep.No(409, "invalid_state"),
        "revise" when !Reason(reason) => RewardStep.No(400, "invalid_request"),
        "revise" => state is Published or Retired ? RewardStep.To(Draft) : RewardStep.No(409, "invalid_state"),
        _ => RewardStep.No(404, "resource_not_found"),
    };

    // 57.01 §4 paragraph:66-80, §9: a program in POINTS or CONTROLLED_AWARD mode pins one published rubric revision; a controlled award
    // program also names an authorised budget reference with amount and currency. A points program has no budget.
    public static Dictionary<string, string[]> ValidateSettings(RewardSettingsInput s)
    {
        var e = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (s.Mode == null || !Modes.Contains(s.Mode)) e["mode"] = ["closed_value"];
        if (s.PrivacyMode != null && !PrivacyModes.Contains(s.PrivacyMode)) e["privacyMode"] = ["closed_value"];
        if (s.Mode is Points or ControlledAward && s.RubricRevisionId is null) e["rubricRevisionId"] = ["required_for_mode"];
        if (s.Mode == RecognitionOnly && s.RubricRevisionId != null) e["rubricRevisionId"] = ["not_for_recognition_only"];
        var budget = s.BudgetRef != null || s.BudgetAmount != null || s.Currency != null;
        if (s.Mode == ControlledAward)
        {
            if (s.BudgetRef is null || s.BudgetRef == Guid.Empty) e["budgetRef"] = ["required_for_mode"];
            if (s.BudgetAmount is not > 0 || s.BudgetAmount > 9999999999999999.99m || !Decimals(s.BudgetAmount.Value, 2)) e["budgetAmount"] = ["decimal_18_2_positive"];
            if (s.Currency == null || !CurrencyPattern().IsMatch(s.Currency)) e["currency"] = ["iso4217"];
        }
        else if (budget) e["budgetRef"] = ["only_for_controlled_award"];
        if (s.MaxPointsPerDecision is { } max && (max <= 0 || max > 100 || !Decimals(max, 2))) e["maxPointsPerDecision"] = ["range_0_100"];
        if (s.AppealDays is { } days && days is < 1 or > 90) e["appealDays"] = ["range_1_90"];
        return e;
    }

    // 57.01 §5 paragraph:179: normalized=(score-min)/(max-min); total=round(100*sum(weight*normalized), 2) half up. A missing or unknown
    // required score yields UNKNOWN (null), never zero. A score outside its range or without evidence is refused.
    public static (decimal? Total, string? Failure) Score(RewardCriterion[] criteria, RewardScore[]? scores)
    {
        if (scores == null) return (null, null);
        if (scores.Length > criteria.Length || scores.Select(s => s?.CriterionId).Distinct(StringComparer.Ordinal).Count() != scores.Length) return (null, "rw_score_invalid");
        decimal sum = 0; var unknown = false;
        foreach (var s in scores) if (s == null || criteria.All(c => c.CriterionId != s.CriterionId)) return (null, "rw_score_invalid");
        foreach (var c in criteria)
        {
            var s = scores.SingleOrDefault(x => x.CriterionId == c.CriterionId);
            if (s?.Value is not { } v) { unknown = true; continue; }
            if (v < c.MinScore || v > c.MaxScore || !Decimals(v, 2)) return (null, "rw_score_invalid");
            if (!Text(s.EvidenceRef, 200)) return (null, "rw_score_evidence_missing");
            sum += c.Weight * (v - c.MinScore) / (c.MaxScore - c.MinScore);
        }
        return unknown ? (null, null) : (decimal.Round(100m * sum, 2, MidpointRounding.AwayFromZero), null);
    }

    public const string Open = "OPEN", Decided = "DECIDED", Superseded = "SUPERSEDED";
    public static readonly string[] ReviewStates = [Open, Decided, Superseded];
    public static readonly string[] AssignmentStates = ["UNASSIGNED", "ASSIGNED", "BLOCKED", "COMPLETED"];
    public static readonly string[] EvidenceStates = ["UNVERIFIED", "VERIFIED"];
    public static readonly string[] DuplicateStates = ["NONE", "REVIEW_REQUIRED", "RESOLVED_DISTINCT"];
    public static readonly string[] ReviewDecisions = ["APPROVE", "REJECT"];
    public static readonly string[] ReviewActions = ["assign", "block", "verifyEvidence", "resolveDuplicate", "decide"];
    public static readonly string[] ConflictDeclarations = ["NONE", "DECLARED"];

    // 57.01 §7 paragraph:221-229 and RW-02/RW-03/RW-05/RW-29: the assigned independent reviewer decides with a NONE conflict declaration;
    // an approval needs verified evidence, a resolved duplicate check, every score and a total inside the program limit (no clipping).
    public static (RewardStep Step, decimal? Points) DecideReview(string state, string assignment, bool assignedToActor, bool evidenceVerified, string duplicate, string? decision,
        string? conflict, string? reason, RewardCriterion[] criteria, RewardScore[]? scores, decimal maxPoints)
    {
        if (decision == null || !ReviewDecisions.Contains(decision) || conflict == null || !ConflictDeclarations.Contains(conflict) || !Reason(reason)) return (RewardStep.No(400, "invalid_request"), null);
        if (state != Open) return (RewardStep.No(409, "invalid_state"), null);
        if (assignment != "ASSIGNED" || !assignedToActor || conflict == "DECLARED") return (RewardStep.No(403, "rw_review_conflict"), null);
        if (duplicate == "REVIEW_REQUIRED") return (RewardStep.No(422, "rw_duplicate_review"), null);
        var (total, failure) = Score(criteria, scores);
        if (failure != null) return (RewardStep.No(422, failure), null);
        if (decision == "REJECT") return (RewardStep.To(Decided), null);
        if (!evidenceVerified) return (RewardStep.No(422, "rw_evidence_unverified"), null);
        if (total is not { } points) return (RewardStep.No(422, "rw_score_unknown"), null);
        return points > maxPoints ? (RewardStep.No(422, "rw_score_out_of_range"), null) : (RewardStep.To(Decided), points);
    }

    // Identity keys: an account and every person it was ever confirmed for. Two accounts of one person share a key (RW-30, RW-33).
    public static bool SamePerson(IEnumerable<Guid> actorKeys, IEnumerable<Guid> otherKeys) => actorKeys.Intersect(otherKeys).Any();

    // 57.01 §4 paragraph:107-109: a nomination of the same event (same evidence reference) or the same person, title and day in one program
    // goes to human duplicate review; the source report is never deleted.
    public static string[] Fingerprints(Guid program, Guid nominee, string? title, DateOnly? occurredOn, string? evidenceReference)
    {
        static string Key(string value) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        var keys = new List<string>();
        if (evidenceReference is { } e && Text(e, 500)) keys.Add(Key($"E|{program:D}|{Fold(e.Trim())}"));
        if (title is { } t && occurredOn is { } d) keys.Add(Key($"T|{program:D}|{nominee:D}|{Fold(t.Trim())}|{d:yyyy-MM-dd}"));
        return [.. keys];
    }

    public const string Credit = "CREDIT", Reversal = "REVERSAL", Adjustment = "ADJUSTMENT";
    public static readonly string[] EntryTypes = [Credit, Reversal, Adjustment];
    // 57.01 §8 paragraph:251 and RW-09: a reversal is linked to its credit and never exceeds what is left of it.
    public static string? Reverse(decimal credit, decimal reversedSoFar, decimal requested) =>
        requested <= 0 || !Decimals(requested, 2) ? "invalid_request" : reversedSoFar + requested > credit ? "rw_reversal_limit" : null;

    public static readonly string[] AwardStates = ["REQUESTED", "RESERVED", "APPROVED", "DISPATCH_PENDING", "DELIVERED", "CANCELLED", "RETURNED"];
    public static readonly string[] DeliveryStates = ["NOT_REQUESTED", "DISABLED_NOT_REGISTERED", "PENDING", "CONFIRMED", "UNKNOWN"];
    public static readonly string[] AwardActions = ["reserve", "approve", "dispatch", "confirm", "cancel", "return"];
    public static string? AwardPermission(string action) => action switch
    {
        "reserve" => AwardReserve, "approve" => AwardApprove, "dispatch" or "confirm" or "cancel" or "return" => FulfillmentRecord, _ => null
    };
    // 57.01 §7 paragraph:230-238, §14 paragraph:458-463. Dispatch needs a registered external adapter, which does not exist: it is refused.
    public static RewardStep Award(string state, string action) => action switch
    {
        "reserve" => state == "REQUESTED" ? RewardStep.To("RESERVED") : RewardStep.No(409, "invalid_state"),
        "approve" => state == "RESERVED" ? RewardStep.To("APPROVED") : RewardStep.No(409, "invalid_state"),
        "dispatch" => RewardStep.No(422, "rw_fulfillment_adapter_not_registered"),
        "confirm" => state == "APPROVED" ? RewardStep.To("DELIVERED") : RewardStep.No(409, "invalid_state"),
        "cancel" => state is "REQUESTED" or "RESERVED" or "APPROVED" ? RewardStep.To("CANCELLED") : RewardStep.No(409, "invalid_state"),
        "return" => state == "DELIVERED" ? RewardStep.To("RETURNED") : RewardStep.No(409, "invalid_state"),
        _ => RewardStep.No(404, "resource_not_found"),
    };
    // 57.01 §15 paragraph:470 and RW-24/RW-32: reserve adds to reserved; approve moves reserved to committed (never counted twice); a cancel
    // releases what it held; a return keeps committed until an external refund is confirmed, which this module never does.
    public static (int Reserved, int Committed) Moves(string from, string action) => (from, action) switch
    {
        ("REQUESTED", "reserve") => (1, 0),
        ("RESERVED", "approve") => (-1, 1),
        ("RESERVED", "cancel") => (-1, 0),
        ("APPROVED", "cancel") => (0, -1),
        _ => (0, 0),
    };
    public static decimal Available(decimal amount, decimal reserved, decimal committed) => amount - reserved - committed;
    public static string? Reserve(decimal available, decimal total, int? stockLeft, int quantity) =>
        total > available ? "rw_budget_exceeded" : stockLeft is { } left && quantity > left ? "rw_stock_exhausted" : null;

    public static readonly string[] AppealStates = ["OPEN", "IN_REVIEW", "UPHELD", "OVERTURNED", "REASSESS", "WITHDRAWN"];
    public static readonly string[] AppealOutcomes = ["UPHELD", "OVERTURNED", "REASSESS"];
    public static readonly string[] AppealActions = ["assign", "resolve", "withdraw"];
    public static bool Late(DateTimeOffset decidedAt, int days, DateTimeOffset now) => now > decidedAt.AddDays(days);
    public static RewardStep Appeal(string state, string action, string? outcome, string? reason) => action switch
    {
        "assign" => state == "OPEN" ? RewardStep.To("IN_REVIEW") : RewardStep.No(409, "invalid_state"),
        "resolve" when outcome == null || !AppealOutcomes.Contains(outcome) || !Reason(reason) => RewardStep.No(400, "invalid_request"),
        "resolve" => state == "IN_REVIEW" ? RewardStep.To(outcome!) : RewardStep.No(409, "invalid_state"),
        "withdraw" when !Reason(reason) => RewardStep.No(400, "invalid_request"),
        "withdraw" => state is "OPEN" or "IN_REVIEW" ? RewardStep.To("WITHDRAWN") : RewardStep.No(409, "invalid_state"),
        _ => RewardStep.No(404, "resource_not_found"),
    };
    // OVERTURNED and REASSESS of an approval reverse what is left of its credit; UPHELD changes nothing. A delivered award is never taken
    // back automatically and nothing negative is written about the person (57.01 §2 paragraph:15, §15 paragraph:471).
    public static bool ReversesCredit(string outcome) => outcome is "OVERTURNED" or "REASSESS";
}
