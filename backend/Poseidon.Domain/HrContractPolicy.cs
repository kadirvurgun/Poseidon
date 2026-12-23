namespace Poseidon.Domain;

// SCREENS-HR-CONTRACT / 52.01 Rev6 HR06-HR08 (paragraph:282-319, 971-979, 1041-1052, 1279-1328, 1360-1375).
// Closed vocabularies and pure rules only. No wage, bank, statutory notice period or severance rule exists here: a follow-up
// period that the company did not state stays "not configured".
public static class HrIndependence
{
    // Everybody who created, edited or submitted any version of the content is an author; no author may decide on it.
    public static string[] With(IEnumerable<string> authors, string actor) => authors.Append(actor).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    public static bool May(string actor, IEnumerable<string> authors) => !authors.Contains(actor, StringComparer.Ordinal);
}

public static class HrContractPolicy
{
    public static readonly string[] TypeStates = HrLeavePolicy.TypeStates;
    public static readonly string[] States = ["Draft", "InReview", "Active", "EndRequested", "Terminated", "Superseded", "Cancelled"];
    public static readonly string[] Ranks = ["Primary", "Secondary"];
    public static readonly string[] Kinds = ["Initial", "Renewal", "Correction"];
    public static readonly string[] EvidenceStates = ["NotProvided", "PendingVerification", "Verified", "Rejected"];
    // Approved content that counts for the period check, including a contract whose end is being decided or was decided.
    public static readonly string[] ApprovedStates = ["Active", "EndRequested", "Terminated", "Superseded"];
    // The source asks for a closed reason code and publishes no values. These are descriptive codes, never a legal ground.
    public static readonly string[] ReasonCodes = ["EnteredByMistake", "DatesChanged", "EvidenceMissing", "AgreedByParties", "PersonDecision", "CompanyDecision", "PeriodCompleted", "Other"];

    // Calendar days, both included. An open last day means "until further notice".
    public readonly record struct Days(DateOnly First, DateOnly? Last)
    {
        public bool IsEmpty => Last < First;
        public bool Overlaps(Days other) => !IsEmpty && !other.IsEmpty && (other.Last is not { } otherLast || First <= otherLast) && (Last is not { } last || other.First <= last);
        public bool Covers(Days other) => First <= other.First && (Last is not { } last || other.Last is { } otherLast && otherLast <= last);
        public bool Contains(DateOnly day) => First <= day && (Last is not { } last || day <= last);
    }

    // paragraph:49: date-only boundaries are read in the company time zone stored with the contract.
    public static DateOnly Day(DateTimeOffset instant, string zoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(zoneId)).DateTime);
    public static Days EmploymentDays(HrPeriod employment, string zoneId) =>
        new(Day(employment.From, zoneId), employment.To is { } end ? Day(end.AddTicks(-1), zoneId) : null);

    public static Dictionary<string, string[]> ValidateType(string? code, string? name, int? noticeDays)
    {
        var errors = HrDepartmentPolicy.Validate(code, true, name, null);
        if (noticeDays is < 1 or > 365) errors["noticeDays"] = ["days_1_365"];
        return errors;
    }

    // Evidence is a register or document number; a draft may be saved without it but not submitted (POL-DEFAULT-01).
    public static Dictionary<string, string[]> Validate(string? code, string? rank, DateOnly? validFrom, DateOnly? lastDay, string? sourceKind, string? sourceRef)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!HrLeavePolicy.ValidReference(code)) errors["code"] = ["reference_code_required"];
        if (rank is null || !Ranks.Contains(rank, StringComparer.Ordinal)) errors["rank"] = ["closed_rank_required"];
        if (validFrom is null) errors["validFrom"] = ["required"];
        else if (lastDay < validFrom) errors["lastDay"] = ["not_before_first_day"];
        if ((sourceKind is null) != (sourceRef is null)) errors["sourceRef"] = ["source_kind_and_reference_together"];
        else if (sourceKind is not null)
        {
            if (!HrSourcePolicy.ValidSourceKind(sourceKind)) errors["sourceKind"] = ["closed_source_kind_required"];
            if (!HrLeavePolicy.ValidReference(sourceRef)) errors["sourceRef"] = ["reference_code_required"];
        }
        return errors;
    }

    public static string? SuccessorRejection(string kind, string previousState, DateOnly previousFrom, DateOnly from)
    {
        if (previousState != "Active") return "hr_contract_previous_not_active";
        return kind == "Renewal" && from <= previousFrom ? "hr_contract_renewal_start" : null;
    }

    public static string? SubmitRejection(string typeState, Days employment, Days contract, string evidenceState)
    {
        if (typeState != "Active") return "hr_contract_type_inactive";
        if (!employment.Covers(contract)) return "hr_period_outside_employment";
        return evidenceState == "NotProvided" ? "hr_contract_evidence_missing" : null;
    }

    // `others` are the approved primary periods of the same employment, the replaced contract already shortened.
    public static string? ActivationRejection(string employmentState, string typeState, Days employment, Days contract, string evidenceState, string rank, IEnumerable<Days> others)
    {
        if (employmentState != "Active") return "hr_employment_not_active";
        if (SubmitRejection(typeState, employment, contract, evidenceState) is { } rejected) return rejected;
        if (evidenceState != "Verified") return "hr_contract_evidence_not_verified";
        return rank == "Primary" && others.Any(x => x.Overlaps(contract)) ? "hr_contract_overlap" : null;
    }

    // paragraph:1046: the replaced contract keeps its own content; only its effective last day moves before the new start.
    // The result may lie before its first day, which means it was replaced completely.
    public static DateOnly ReplacedLastDay(DateOnly? lastDay, DateOnly successorFrom)
    {
        var before = successorFrom.AddDays(-1);
        return lastDay is { } last && last < before ? last : before;
    }

    public static string? Phase(string state, Days effective, DateOnly today) => !ApprovedStates.Contains(state, StringComparer.Ordinal) || effective.IsEmpty ? null :
        today < effective.First ? "Upcoming" : effective.Contains(today) ? "Running" : "Past";

    // A hint for people. An expired contract never ends the employment.
    public static string? Attention(string state, Days effective, int? noticeDays, DateOnly today)
    {
        if (state is not ("Active" or "EndRequested") || effective.Last is not { } last) return null;
        if (today > last) return "Expired";
        if (noticeDays is not { } days) return "NoticeNotConfigured";
        return today >= last.AddDays(-days) ? "EndingSoon" : null;
    }
}

// Leaving (HR07) and transfer to another company (HR06). Records that still depend on the employment are listed and never closed.
public static class HrMovementPolicy
{
    public static readonly string[] ExitStates = ["Draft", "InReview", "Approved", "Applied", "Cancelled"];
    public static readonly string[] TransferStates = ["Draft", "InReview", "PartlyApproved", "Approved", "Applied", "Cancelled"];
    public static readonly string[] ReservedTransferStates = ["InReview", "PartlyApproved", "Approved"];

    public sealed record Dependant(string Kind, Guid Id, string State, DateTimeOffset? From, DateTimeOffset? To, bool Blocks);
    // Stable text of everything the approver decided on; the caller hashes it.
    public static string Canonical(DateTimeOffset endAt, IEnumerable<string> employments, IEnumerable<Dependant> dependants) => string.Join('\n',
        new[] { endAt.ToUniversalTime().ToString("O") }.Concat(employments)
            .Concat(dependants.Select(x => $"{x.Kind}|{x.Id:D}|{x.State}|{x.From?.ToUniversalTime():O}|{x.To?.ToUniversalTime():O}").Order(StringComparer.Ordinal)));

    public static Dictionary<string, string[]> Validate(string? reasonCode, string? reference, string referenceField, bool referenceRequired)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (reasonCode is null || !HrContractPolicy.ReasonCodes.Contains(reasonCode, StringComparer.Ordinal)) errors["reasonCode"] = ["closed_reason_code"];
        if (reference is null ? referenceRequired : !HrLeavePolicy.ValidReference(reference)) errors[referenceField] = ["reference_code_required"];
        return errors;
    }

    public static string? ExitRejection(string employmentState, HrPeriod employment, DateTimeOffset endAt, bool transferReserved)
    {
        if (employmentState != "Active") return "hr_employment_not_active";
        if (transferReserved) return "hr_transfer_reserved";
        return endAt <= employment.From || employment.To is { } to && endAt > to ? "hr_period_outside_employment" : null;
    }

    // An approved assignment beyond the end has to be resolved by a person first; nothing else blocks the end.
    public static string? ApplyRejection(string expectedHash, string currentHash, bool blocked, DateTimeOffset endAt, DateTimeOffset now)
    {
        if (expectedHash != currentHash) return "hr_impact_changed";
        if (blocked) return "hr_active_assignment_at_exit";
        return endAt > now ? "hr_effective_in_future" : null;
    }

    // paragraph:1372: an approved plan is cancelled only before its end. A plan whose impact changed can never be applied, so it may always be withdrawn.
    public static string? ExitCancellationRejection(DateTimeOffset endAt, DateTimeOffset now, bool impactChanged) => endAt <= now && !impactChanged ? "hr_exit_end_reached" : null;

    public static string? TransferRejection(string sourceState, HrPeriod source, Guid sourcePerson, Guid sourceCompany, string targetState, HrPeriod target, Guid targetPerson, Guid targetCompany)
    {
        if (sourcePerson != targetPerson) return "hr_transfer_other_person";
        if (sourceCompany == targetCompany) return "hr_transfer_same_company";
        if (sourceState != "Active") return "hr_employment_not_active";
        if (targetState != "Draft") return "hr_transfer_target_not_draft";
        // One boundary instant: the old employment ends where the new one starts.
        return target.From <= source.From || source.To is { } to && target.From > to ? "hr_period_outside_employment" : null;
    }
}
