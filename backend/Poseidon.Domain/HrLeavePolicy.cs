using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// SCREENS-HR-LEAVE / 52.01 Rev6 HR09 (paragraph:345-401, 1403-1422, 1454-1545). Closed vocabularies and pure rules only.
// No statutory entitlement, accrual, seniority or standard-day rule is built in (paragraph:8, 346, 347): a balance exists only
// from entries approved by a second person, either entered by the company or calculated from its own approved setting (HrLeaveRulePolicy).
// No diagnosis and no free medical text: decisions carry a closed reason code and evidence is a short reference code.
public static partial class HrLeavePolicy
{
    public static readonly string[] TypeStates = ["Draft", "Active", "Retired", "Cancelled"];
    // paragraph:346/1422. EXTERNAL_BALANCE has no connected source and is therefore not offered.
    public static readonly string[] BalanceModes = ["None", "CompanyLedger"];
    // paragraph:375/1479-1482. CancelRequested is an approved leave whose cancellation waits for a second person; it stays effective.
    public static readonly string[] RequestStates = ["Draft", "Submitted", "Approved", "CancelRequested", "Rejected", "Cancelled"];
    // The source requires a closed reasonCode but publishes no values; these are technical, non-medical codes.
    public static readonly string[] ReasonCodes = ["PersonWithdrew", "EnteredByMistake", "DatesChanged", "OperationalConflict", "EvidenceMissing", "Other"];
    public const string NoReason = "NotRequired";
    public const int MaxMinutes = 10_000_000;

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._/#:\\-]{0,63}$", RegexOptions.CultureInvariant)] private static partial Regex Reference();
    // A register or document number. Spaces are refused so that the field cannot become a free description of a health reason.
    public static bool ValidReference(string? value) => value is not null && Reference().IsMatch(value);
    // paragraph:1403: leave boundaries are whole UTC minutes; nothing is rounded silently.
    public static bool WholeMinute(DateTimeOffset value) => value.Ticks % TimeSpan.TicksPerMinute == 0;

    public static Dictionary<string, string[]> ValidateType(string? code, string? name, string? balanceMode)
    {
        var errors = HrDepartmentPolicy.Validate(code, true, name, null);
        if (balanceMode is null || !BalanceModes.Contains(balanceMode, StringComparer.Ordinal)) errors["balanceMode"] = ["closed_balance_mode_required"];
        return errors;
    }
    public static bool CanTransitionType(string from, string to) => (from, to) is ("Draft", "Active") or ("Draft", "Cancelled") or ("Active", "Retired");
    public static string? TypeActivationRejection(string legalEntityStatus, string creator, string approver)
    {
        if (creator == approver) return "separation_of_duties";
        return legalEntityStatus == "Active" ? null : "hr_legal_entity_inactive";
    }

    public static Dictionary<string, string[]> ValidatePlan(DateTimeOffset? from, DateTimeOffset? to, string? zone, int? declaredMinutes, bool? personInformed)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (from is not { } start || !WholeMinute(start)) errors["fromAt"] = ["whole_minute_instant_required"];
        if (to is not { } end || !WholeMinute(end)) errors["toAt"] = ["whole_minute_instant_required"];
        else if (from is not null && end <= from) errors["toAt"] = ["must_follow_from"];
        if (zone is null || !HrLegalEntityPolicy.ValidTimeZone(zone)) errors["zoneId"] = ["iana_zone_required"];
        // Declared working time can never exceed the leave interval itself.
        if (declaredMinutes is { } minutes && (minutes < 1 || minutes > MaxMinutes || from is not null && to is not null && minutes > (to.Value - from.Value).TotalMinutes))
            errors["declaredMinutes"] = ["working_minutes_inside_period"];
        if (personInformed is null) errors["personInformed"] = ["required"];
        return errors;
    }

    // Credited minutes are approved company entries. Reserved and used minutes are read from the requests themselves, so one
    // request can never be deducted twice and a cancelled one returns exactly its own minutes (paragraph:373, 377).
    public readonly record struct Balance(DateTimeOffset? AsOf, long Credited, long Reserved, long Used)
    {
        public bool Configured => AsOf is not null;
        public long Available => Credited - Reserved - Used;
    }

    // paragraph:376: every reference is checked again at submission and at approval. `balance` excludes this request.
    public static string? PlanRejection(string employmentState, HrPeriod employment, HrPeriod plan, string typeState, string balanceMode,
        int? declaredMinutes, Balance balance, IEnumerable<HrPeriod> otherLeave)
    {
        if (employmentState != "Active") return "hr_employment_not_active";
        if (!employment.Covers(plan)) return "hr_period_outside_employment";
        if (typeState != "Active") return "hr_leave_type_inactive";
        if (otherLeave.Any(x => x.Overlaps(plan))) return "hr_leave_overlap";
        if (balanceMode == "None") return null;
        if (declaredMinutes is not { } minutes) return "hr_leave_minutes_required";
        // An empty balance is not zero and not unlimited (paragraph:8, 982).
        if (balance.AsOf is not { } asOf) return "hr_leave_balance_not_configured";
        if (plan.From < asOf) return "hr_leave_before_opening";
        return balance.Available < minutes ? "hr_leave_balance_insufficient" : null;
    }

    public static bool Independent(string actor, params string?[] preparers) => !preparers.Contains(actor, StringComparer.Ordinal);

    // paragraph:377/1479: an approved leave is cancelled only before it starts; a started one needs a later correction case.
    public static string? CancellationRejection(DateTimeOffset from, DateTimeOffset now) => from <= now ? "hr_leave_started" : null;

    // Calendar position of an approved plan. It never proves that the person is really absent (paragraph:378).
    public static string? Phase(string state, HrPeriod plan, DateTimeOffset now) => state is not ("Approved" or "CancelRequested") ? null :
        now < plan.From ? "Upcoming" : plan.Contains(now) ? "Running" : "Past";
}

// Company-entered balance entries. An opening may be zero, which is a recorded answer and differs from "not configured".
public static class HrLeaveBalancePolicy
{
    public static readonly string[] Kinds = ["Opening", "Adjustment", "Accrual"];
    // An accrual is only ever written by the calculation, never typed in.
    public static readonly string[] EnteredKinds = ["Opening", "Adjustment"];
    public static readonly string[] States = ["Proposed", "Approved", "Rejected"];

    public static Dictionary<string, string[]> Validate(string? kind, int? minutes, DateTimeOffset? asOf, string? sourceKind, string? sourceRef, DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (kind is null || !EnteredKinds.Contains(kind, StringComparer.Ordinal)) errors["kind"] = ["closed_kind_required"];
        if (minutes is not { } m || Math.Abs((long)m) > HrLeavePolicy.MaxMinutes || kind == "Opening" && m < 0 || kind == "Adjustment" && m == 0) errors["minutes"] = ["bounded_minutes_required"];
        if (asOf is not { } at || !HrLeavePolicy.WholeMinute(at) || at > now) errors["asOf"] = ["past_whole_minute_instant_required"];
        if (!HrSourcePolicy.ValidSourceKind(sourceKind)) errors["sourceKind"] = ["closed_source_kind_required"];
        if (!HrLeavePolicy.ValidReference(sourceRef)) errors["sourceRef"] = ["reference_code_required"];
        return errors;
    }

    // One approved opening per employment and leave type; an adjustment corrects an existing opening.
    // An opening states everything credited before it, so it cannot arrive after a calculated credit.
    public static string? ApprovalRejection(string kind, bool hasOpening, bool hasAccrual = false) => kind switch
    {
        "Opening" => hasOpening ? "hr_leave_opening_exists" : hasAccrual ? "hr_leave_opening_after_accrual" : null,
        "Accrual" => null,
        _ => hasOpening || hasAccrual ? null : "hr_leave_balance_not_configured"
    };
}

// Actual (fiilî) absence, paragraph:1515-1545: a fact about the past, never derived from the leave calendar.
public static class HrAbsencePolicy
{
    public static readonly string[] States = ["Recorded", "Verified", "ReturnRecorded", "Cancelled"];
    // paragraph:542: closed categories without any health meaning.
    public static readonly string[] Categories = ["NotProvided", "ApprovedLeave", "Personal", "Other"];

    public static Dictionary<string, string[]> Validate(Guid? leaveRequestId, DateTimeOffset? from, DateTimeOffset? to, string? zone, string? category,
        string? sourceKind, string? sourceRef, DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (from is not { } start || !HrLeavePolicy.WholeMinute(start) || start > now) errors["actualFrom"] = ["past_whole_minute_instant_required"];
        if (to is { } end && (!HrLeavePolicy.WholeMinute(end) || end > now || end <= from)) errors["actualTo"] = ["past_whole_minute_after_start"];
        if (zone is null || !HrLegalEntityPolicy.ValidTimeZone(zone)) errors["zoneId"] = ["iana_zone_required"];
        if (category is null || !Categories.Contains(category, StringComparer.Ordinal)) errors["reasonCategory"] = ["closed_category_required"];
        else if ((category == "ApprovedLeave") != (leaveRequestId is not null)) errors["leaveRequestId"] = ["required_only_for_approved_leave"];
        if (!HrSourcePolicy.ValidSourceKind(sourceKind)) errors["sourceKind"] = ["closed_source_kind_required"];
        if (!HrLeavePolicy.ValidReference(sourceRef)) errors["sourceRef"] = ["reference_code_required"];
        return errors;
    }

    public static string? VerificationRejection(HrPeriod absence, IEnumerable<HrPeriod> verified) => verified.Any(x => x.Overlaps(absence)) ? "hr_absence_overlap" : null;
}
