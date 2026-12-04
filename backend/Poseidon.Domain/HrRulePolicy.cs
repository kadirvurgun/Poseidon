using System.Text.Json;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// OPEN-HR / 52.01 Rev6 (paragraph:345-401, 982). Company-defined, versioned settings. POSEIDON ships no law, no standard
// amount and no default: a calculation exists only while the company has a setting that another person of the company approved,
// and every result keeps the version it was calculated with.
public sealed record HrLeaveTier(int? FromYears, int? Minutes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrLeaveRuleContent(Guid? LeaveTypeId, string? CountryCode, Guid? ContractTypeId, string? EmploymentType, string? Basis, string? Grant, bool? Prorate,
    string? CarryOver, int? CarryOverMinutes, HrLeaveTier[]? Tiers);

public static class HrRulePolicy
{
    public static readonly string[] Kinds = ["LeaveEntitlement", "WorkTime", "TransitionChecklist"];
    public static readonly string[] States = ["Draft", "Active", "Superseded", "Retired", "Cancelled"];
    // A version that was approved once keeps governing the days before its successor or its retirement.
    public static readonly string[] ApprovedStates = ["Active", "Superseded", "Retired"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 4 };
    public const int MaxContent = 8000;

    public static string Write<T>(T content) => JsonSerializer.Serialize(content, Json);
    public static T Read<T>(string content) => JsonSerializer.Deserialize<T>(content, Json) ?? throw new JsonException();

    public sealed record Version<T>(Guid Id, Guid SeriesId, int RevisionNo, DateOnly From, DateOnly? To, T Content);

    // For one day: the latest started version of each series that had not been retired before that day. A retirement ends the whole series, also when the
    // retired version had not started yet, so `approved` holds every approved version of a series.
    public static Version<T>[] InForce<T>(IEnumerable<Version<T>> approved, DateOnly day) => approved.GroupBy(x => x.SeriesId).Where(x => !x.Any(v => v.To < day))
        .Select(x => x.Where(v => v.From <= day).OrderByDescending(v => v.From).ThenByDescending(v => v.RevisionNo).FirstOrDefault()).OfType<Version<T>>().ToArray();

    // One setting for one subject: the only one in force, nothing, or a named refusal. Two are never decided by order or by chance.
    public static (Version<T>? Rule, string? Rejection) Single<T>(IEnumerable<Version<T>> inForce, string ambiguous)
    {
        var found = inForce.Take(2).ToArray();
        return found.Length > 1 ? (null, ambiguous) : (found.FirstOrDefault(), null);
    }

    // A new version that starts on `from` would govern days on which another series still governs. A series that was retired before its start governs no day.
    public static bool Overlaps<T>(IEnumerable<Version<T>> approved, Guid series, DateOnly from) => approved.Where(x => x.SeriesId != series).GroupBy(x => x.SeriesId)
        .Any(x => x.Min(v => v.To) is not { } last || last >= from && last >= x.Min(v => v.From));

    // A later version starts later, so a day that already has a result never gets a second answer from the same series.
    public static string? SuccessorRejection(DateOnly previousFrom, DateOnly from) => from > previousFrom ? null : "hr_rule_start_not_later";
}

public static class HrLeaveRulePolicy
{
    public static readonly string[] Bases = ["CalendarYear", "EmploymentYear"];
    public static readonly string[] Grants = ["PeriodStart", "Monthly"];
    public static readonly string[] CarryOvers = ["None", "Limited", "All"];
    public const int MaxTiers = 8, MaxYears = 60;

    public static Dictionary<string, string[]> Validate(HrLeaveRuleContent? x)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (x is null) { errors["leave"] = ["required_for_kind"]; return errors; }
        if (x.LeaveTypeId is null || x.LeaveTypeId == Guid.Empty) errors["leaveTypeId"] = ["required"];
        if (x.ContractTypeId == Guid.Empty) errors["contractTypeId"] = ["invalid"];
        if (x.CountryCode is { } country && (country.Length != 2 || country.Any(c => c is < 'A' or > 'Z'))) errors["countryCode"] = ["iso_country_code"];
        if (x.EmploymentType is { } type && !HrEmploymentPolicy.Types.Contains(type, StringComparer.Ordinal)) errors["employmentType"] = ["closed_type"];
        if (!Bases.Contains(x.Basis, StringComparer.Ordinal)) errors["basis"] = ["closed_basis_required"];
        if (!Grants.Contains(x.Grant, StringComparer.Ordinal)) errors["grant"] = ["closed_grant_required"];
        if (x.Prorate is null) errors["prorate"] = ["required"];
        if (!CarryOvers.Contains(x.CarryOver, StringComparer.Ordinal)) errors["carryOver"] = ["closed_carry_over_required"];
        if (x.CarryOver == "Limited" ? x.CarryOverMinutes is null or < 1 or > HrLeavePolicy.MaxMinutes : x.CarryOverMinutes is not null) errors["carryOverMinutes"] = ["minutes_required_only_for_limited"];
        // The first step starts at zero years, so "no entitlement in the first year" is a written zero and not a gap.
        if (x.Tiers is not { Length: > 0 and <= MaxTiers } tiers || tiers.Any(t => t?.FromYears is null or < 0 or > MaxYears || t.Minutes is null or < 0 or > HrLeavePolicy.MaxMinutes) || tiers[0].FromYears != 0 ||
            tiers.Zip(tiers.Skip(1)).Any(p => p.Second.FromYears <= p.First.FromYears)) errors["tiers"] = ["ascending_from_zero_years"];
        return errors;
    }

    // The most specific applicable setting. Two equally specific settings give no answer instead of a chosen one.
    public static (HrRulePolicy.Version<HrLeaveRuleContent>? Rule, string? Rejection) Select(IEnumerable<HrRulePolicy.Version<HrLeaveRuleContent>> inForce, Guid leaveType, string? country, Guid? contractType, string employmentType)
    {
        static int Weight(HrLeaveRuleContent x) => (x.CountryCode == null ? 0 : 1) + (x.ContractTypeId == null ? 0 : 1) + (x.EmploymentType == null ? 0 : 1);
        var fits = inForce.Where(x => x.Content.LeaveTypeId == leaveType && (x.Content.CountryCode == null || x.Content.CountryCode == country) && (x.Content.ContractTypeId == null || x.Content.ContractTypeId == contractType) &&
            (x.Content.EmploymentType == null || x.Content.EmploymentType == employmentType)).OrderByDescending(x => Weight(x.Content)).ToArray();
        if (fits.Length == 0) return (null, "hr_leave_rule_missing");
        return fits.Length > 1 && Weight(fits[0].Content) == Weight(fits[1].Content) ? (null, "hr_leave_rule_ambiguous") : (fits[0], null);
    }

    public static DateOnly YearStart(string basis, DateOnly employed, DateOnly day)
    {
        if (basis == "CalendarYear") return new(day.Year, 1, 1);
        var start = employed.AddYears(day.Year - employed.Year);
        return start > day ? employed.AddYears(day.Year - employed.Year - 1) : start;
    }
    private static DateOnly NextYear(string basis, DateOnly employed, DateOnly start) => basis == "CalendarYear" ? start.AddYears(1) : employed.AddYears(start.Year - employed.Year + 1);
    // Years completed in this employment. Service in another company is unknown here and is never assumed.
    public static int FullYears(DateOnly employed, DateOnly day)
    {
        var years = day.Year - employed.Year;
        return employed.AddYears(years) > day ? years - 1 : years;
    }
    private static long Annual(HrLeaveRuleContent rule, DateOnly employed, DateOnly day) => rule.Tiers!.Last(x => x.FromYears <= Math.Max(0, FullYears(employed, day))).Minutes!.Value;

    // Credits whose day lies in [from, to]; both days belong to one leave year. Fractions of a minute are dropped, never rounded up.
    public static int Credit(HrLeaveRuleContent rule, DateOnly employed, DateOnly from, DateOnly to)
    {
        var (start, next) = (YearStart(rule.Basis!, employed, from), NextYear(rule.Basis!, employed, YearStart(rule.Basis!, employed, from)));
        long total = 0;
        if (rule.Grant == "PeriodStart")
        {
            var day = start < employed ? employed : start;
            if (day < from || day > to) return 0;
            total = Annual(rule, employed, day);
            return (int)(rule.Prorate == true && day > start ? total * (next.DayNumber - day.DayNumber) / (next.DayNumber - start.DayNumber) : total);
        }
        for (var month = 1; month <= 12; month++)
        {
            var (first, last) = (start.AddMonths(month - 1), (month == 12 ? next : start.AddMonths(month)).AddDays(-1));
            if (last < from || last > to || last < employed) continue;
            var annual = Annual(rule, employed, last);
            var credit = annual * month / 12 - annual * (month - 1) / 12;
            if (employed > first) credit = rule.Prorate == true ? credit * (last.DayNumber - employed.DayNumber + 1) / (last.DayNumber - first.DayNumber + 1) : 0;
            total += credit;
        }
        return (int)total;
    }

    // At the start of a new leave year the rest above the stated carry-over lapses. A negative rest is carried as it is.
    public static int Lapse(HrLeaveRuleContent rule, DateOnly employed, DateOnly from, long unused) =>
        from <= employed || YearStart(rule.Basis!, employed, from) != from || rule.CarryOver == "All" ? 0 : (int)Math.Max(0, unused - (rule.CarryOver == "Limited" ? rule.CarryOverMinutes!.Value : 0));

    // One entry covers at most one leave year under one setting. `changes` are first days on which another setting or contract may apply.
    public static DateOnly StepEnd(HrLeaveRuleContent rule, DateOnly employed, DateOnly from, DateOnly through, DateOnly? ruleEnd, IEnumerable<DateOnly> changes) =>
        changes.Where(x => x > from).Select(x => x.AddDays(-1)).Append(through).Append(ruleEnd ?? through).Append(NextYear(rule.Basis!, employed, YearStart(rule.Basis!, employed, from)).AddDays(-1)).Min();
}
