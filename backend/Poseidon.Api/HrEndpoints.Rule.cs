using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OPEN-HR. Company-defined, versioned HR settings and the calculations that use them. A setting is written by one person and approved
// by another one; it is the company's own rule and never shown as legal compliance. Without it there is no calculated value.
public sealed record HrRuleCapabilitiesDto(bool Read, bool Write, bool Approve);
// Exactly the content member of the version's own kind is filled.
public sealed record HrRuleSetDto(Guid Id, Guid SeriesId, int RevisionNo, Guid LegalEntityId, string Kind, string Code, string Name, string EffectiveFrom, string? EffectiveTo, HrLeaveRuleContent? Leave, HrWorkTimeContent? WorkTime, HrChecklistContent? Checklist,
    string State, DateTimeOffset? ApprovedAt, long Revision, uint Version, string[] AllowedActions, HrStateChangeDto[]? StateChanges = null);

// A new setting states its company, kind and code; a new version of an approved one only states which version it replaces.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrRuleSetCreateCommand(Guid? LegalEntityId, string? Kind, string? Code, Guid? RevisionOfId, string? Name, string? EffectiveFrom, HrLeaveRuleContent? Leave, HrWorkTimeContent? WorkTime = null, HrChecklistContent? Checklist = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrRuleSetUpdateCommand(uint? ExpectedVersion, string? Name, string? EffectiveFrom, HrLeaveRuleContent? Leave, HrWorkTimeContent? WorkTime = null, HrChecklistContent? Checklist = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrRuleActionCommand(uint? ExpectedVersion, string? Action, string? ReasonCode);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrLeaveAccrualCommand(Guid? EmploymentId, Guid? LeaveTypeId, string? Through);

public static partial class HrEndpoints
{
    internal static bool ShowsRules(TrustedActor? a) => Allowed(a, "hr.rule.read");
    private static HrRuleCapabilitiesDto RuleCapabilities(HttpContext h, TrustedActor a) => new(Allowed(a, "hr.rule.read"), Writes(a, "hr.rule.write"), Decides(h, a, "hr.rule.approve"));

    private static void MapRules(RouteGroupBuilder g)
    {
        g.MapGet("/rule-sets", (HttpContext h, string? legalEntityId, string? state) => ListRuleSets(h)).WithName("HrListRuleSets")
            .WithSummary("Company-defined HR settings with every version").Produces<HrListDto<HrRuleSetDto>>().ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503);
        Command<HrRuleSetCreateCommand, HrRuleSetDto>(g.MapPost("/rule-sets", (Delegate)((HttpContext h) =>
            Run<HrRuleSetCreateCommand>(h, "HrRuleSetCreate", "hr.rule.write", null, null, CreateRuleSet, RuleSetRepresentation, maxBytes: 32768))), "HrCreateRuleSet");
        Command<HrRuleSetUpdateCommand, HrRuleSetDto>(g.MapPut("/rule-sets/{id:guid}", (Guid id, HttpContext h) =>
            Run<HrRuleSetUpdateCommand>(h, "HrRuleSetUpdate", "hr.rule.write", id, null, UpdateRuleSet, RuleSetRepresentation, maxBytes: 32768)), "HrUpdateRuleSet");
        Command<HrRuleActionCommand, HrRuleSetDto>(g.MapPost("/rule-sets/{id:guid}/status", (Guid id, HttpContext h) =>
            Run<HrRuleActionCommand>(h, "HrRuleSetStatus", "hr.rule.write", id, null, RuleSetStatus, RuleSetRepresentation)), "HrChangeRuleSetStatus");
        Command<HrRuleActionCommand, HrRuleSetDto>(g.MapPost("/rule-sets/{id:guid}/decision", (Guid id, HttpContext h) =>
            Run<HrRuleActionCommand>(h, "HrRuleSetDecision", "hr.rule.approve", id, null, DecideRuleSet, RuleSetRepresentation)), "HrDecideRuleSet");
        Command<HrLeaveAccrualCommand, HrLeaveBalanceEntryDto>(g.MapPost("/leave-accruals", (Delegate)((HttpContext h) =>
            Run<HrLeaveAccrualCommand>(h, "HrLeaveBalanceAccrue", "hr.leave.balance.write", null, null, CreateLeaveAccrual, LeaveBalanceRepresentation))), "HrCreateLeaveAccrual");
    }

    // ---------- Settings ----------
    private static Dictionary<string, string[]> RuleContentErrors(string? kind, string? name, DateOnly? from, HrLeaveRuleContent? leave, HrWorkTimeContent? workTime, HrChecklistContent? checklist)
    {
        var errors = kind switch
        {
            "LeaveEntitlement" => HrLeaveRulePolicy.Validate(leave),
            "WorkTime" => HrWorkTimePolicy.Validate(workTime),
            "TransitionChecklist" => HrChecklistPolicy.Validate(checklist),
            _ => Errors(("kind", "closed_kind_required"))
        };
        // The content of another kind is refused instead of ignored.
        if (kind != "LeaveEntitlement" && leave != null) errors["leave"] = ["only_for_its_kind"];
        if (kind != "WorkTime" && workTime != null) errors["workTime"] = ["only_for_its_kind"];
        if (kind != "TransitionChecklist" && checklist != null) errors["checklist"] = ["only_for_its_kind"];
        if (!HrSourcePolicy.ValidText(name, 200)) errors["name"] = ["text_1_200"];
        if (from is null) errors["effectiveFrom"] = ["date_required"];
        return errors;
    }
    // Everything the content points to belongs to the same company.
    private static async Task<Outcome?> RuleReferences(Ctx c, Guid company, HrLeaveRuleContent? leave)
    {
        if (leave == null) return null;
        var mode = await c.Db.HrLeaveTypes.AsNoTracking().Where(x => x.Id == leave.LeaveTypeId && x.LegalEntityId == company && x.State != "Cancelled").Select(x => x.BalanceMode).SingleOrDefaultAsync(c.Ct);
        if (mode == null || leave.ContractTypeId is { } contract && !await c.Db.HrContractTypes.AnyAsync(x => x.Id == contract && x.LegalEntityId == company && x.State != "Cancelled", c.Ct)) return Outcome.Fail(404, "resource_not_found");
        return mode == "CompanyLedger" ? null : Outcome.Fail(409, "hr_leave_mode_without_balance");
    }
    private static string RuleContent(HrLeaveRuleContent? leave, HrWorkTimeContent? workTime, HrChecklistContent? checklist) =>
        workTime != null ? HrRulePolicy.Write(workTime) : checklist != null ? HrRulePolicy.Write(checklist) : HrRulePolicy.Write(leave!);

    private static async Task<Outcome> CreateRuleSet(Ctx c, Guid? _, Guid? __, HrRuleSetCreateCommand cmd)
    {
        var from = HrShiftPolicy.ParseDate(cmd.EffectiveFrom);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if ((cmd.LegalEntityId is null) != (cmd.RevisionOfId is not null) || cmd.LegalEntityId == Guid.Empty) errors["legalEntityId"] = ["required_only_for_new_setting"];
        if (cmd.RevisionOfId is null ? HrDepartmentPolicy.Validate(cmd.Code, true, "x", null).Count > 0 : cmd.Code != null) errors["code"] = ["code_required_only_for_new_setting"];
        if (cmd.RevisionOfId is not null && cmd.Kind != null) errors["kind"] = ["required_only_for_new_setting"];
        var source = cmd.RevisionOfId is { } previous && errors.Count == 0 ? await c.Db.HrRuleSets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == previous, c.Ct) : null;
        if (cmd.RevisionOfId is not null && errors.Count == 0 && source == null) return Outcome.Fail(404, "resource_not_found");
        var kind = source?.Kind ?? cmd.Kind;
        foreach (var error in RuleContentErrors(kind, cmd.Name, from, cmd.Leave, cmd.WorkTime, cmd.Checklist)) errors.TryAdd(error.Key, error.Value);
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var row = new HrRuleSet { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), Kind = kind!, Code = "", Name = cmd.Name!.Trim(), EffectiveFrom = from!.Value, Content = RuleContent(cmd.Leave, cmd.WorkTime, cmd.Checklist),
            CreatedBy = c.ActorId, CreatedAt = c.Now, Authors = [c.ActorId] };
        if (source != null)
        {
            if (source.State != "Active") return Outcome.Fail(409, "invalid_transition");
            var series = await c.Db.HrRuleSets.AsNoTracking().Where(x => x.SeriesId == source.SeriesId).Select(x => new { x.RevisionNo, x.State }).ToArrayAsync(c.Ct);
            if (series.Any(x => x.State == "Draft")) return Outcome.Fail(409, "hr_rule_revision_open");
            if (HrRulePolicy.SuccessorRejection(source.EffectiveFrom, from.Value) is { } early) return Outcome.Fail(422, early);
            (row.SeriesId, row.RevisionNo, row.LegalEntityId, row.Code) = (source.SeriesId, series.Max(x => x.RevisionNo) + 1, source.LegalEntityId, source.Code);
        }
        else
        {
            var (company, code) = (cmd.LegalEntityId!.Value, HrDepartmentPolicy.NormalizeCode(cmd.Code!));
            if (!await c.Db.Companies.AnyAsync(x => x.Id == company, c.Ct)) return Outcome.Fail(404, "resource_not_found");
            if (await c.Db.HrRuleSets.AnyAsync(x => x.LegalEntityId == company && x.Kind == kind && x.Code == code && x.RevisionNo == 1 && x.State != "Cancelled", c.Ct)) return Outcome.Fail(409, "hr_rule_code_duplicate");
            (row.SeriesId, row.LegalEntityId, row.Code) = (row.Id, company, code);
        }
        if (await RuleReferences(c, row.LegalEntityId, cmd.Leave) is { } refused) return refused;
        // Whoever wrote an earlier, a cancelled or a retired version of this setting does not approve a later one that may repeat the same content.
        row.Authors = (await c.Db.HrRuleSets.AsNoTracking().Where(x => x.LegalEntityId == row.LegalEntityId && x.Kind == row.Kind).Select(x => new { x.SeriesId, x.Code, x.Content, x.Authors }).ToArrayAsync(c.Ct))
            .Where(x => x.SeriesId == row.SeriesId || x.Code == row.Code || row.Kind == "WorkTime" || row.Kind == "TransitionChecklist" && HrRulePolicy.Read<HrChecklistContent>(x.Content).Process == cmd.Checklist!.Process)
            .Aggregate(row.Authors, (all, x) => x.Authors.Aggregate(all, HrAuthorship.Add));
        c.Db.HrRuleSets.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<Outcome> UpdateRuleSet(Ctx c, Guid? id, Guid? _, HrRuleSetUpdateCommand cmd)
    {
        var row = await c.Db.HrRuleSets.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        var from = HrShiftPolicy.ParseDate(cmd.EffectiveFrom);
        var errors = RuleContentErrors(row.Kind, cmd.Name, from, cmd.Leave, cmd.WorkTime, cmd.Checklist);
        if (cmd.ExpectedVersion is null) errors["expectedVersion"] = ["required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != "Draft") return Outcome.Fail(409, "invalid_transition");
        if (await RuleReferences(c, row.LegalEntityId, cmd.Leave) is { } refused) return refused;
        (row.Name, row.EffectiveFrom, row.Content, row.Authors, row.Revision) = (cmd.Name!.Trim(), from!.Value, RuleContent(cmd.Leave, cmd.WorkTime, cmd.Checklist), HrAuthorship.Add(row.Authors, c.ActorId), checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }

    private static Outcome MoveRuleSet(Ctx c, HrRuleSet row, string target, string? reasonCode)
    {
        StateChange(c, row.LegalEntityId, "RuleSet", row.Id, row.State, target, reasonCode ?? HrLeavePolicy.NoReason);
        (row.State, row.Revision) = (target, checked(row.Revision + 1));
        return Outcome.Ok(row.Id);
    }
    private static async Task<Outcome> RuleSetStatus(Ctx c, Guid? id, Guid? _, HrRuleActionCommand cmd)
    {
        var row = await c.Db.HrRuleSets.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Cancel"]) is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        return row.State == "Draft" ? MoveRuleSet(c, row, "Cancelled", cmd.ReasonCode) : Outcome.Fail(409, "invalid_transition");
    }
    private static async Task<Outcome> DecideRuleSet(Ctx c, Guid? id, Guid? _, HrRuleActionCommand cmd)
    {
        var row = await c.Db.HrRuleSets.SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (row == null) return Outcome.Fail(404, "resource_not_found");
        if (InvalidAction(cmd.ExpectedVersion, cmd.Action, cmd.ReasonCode, ["Retire"], "Approve") is { } invalid) return invalid;
        if (!Cas(c, row, cmd.ExpectedVersion)) return Outcome.Fail(409, "version_conflict");
        if (row.State != (cmd.Action == "Retire" ? "Active" : "Draft")) return Outcome.Fail(409, "invalid_transition");
        if (!HrAuthorship.Independent(row.Authors, c.ActorId)) return Outcome.Fail(403, "separation_of_duties");
        var company = await c.Db.Companies.AsNoTracking().SingleAsync(x => x.Id == row.LegalEntityId, c.Ct);
        if (cmd.Action == "Retire")
        {
            // Today in the company is the last governed day of the whole setting, also when this version had not started yet; results of earlier days keep their version.
            row.EffectiveTo = HrContractPolicy.Day(c.Now, company.HrTimeZone ?? "UTC");
            return MoveRuleSet(c, row, "Retired", cmd.ReasonCode);
        }
        if (company.LegalEntityStatus != "Active") return Outcome.Fail(409, "hr_legal_entity_inactive");
        var current = await c.Db.HrRuleSets.SingleOrDefaultAsync(x => x.SeriesId == row.SeriesId && x.State == "Active", c.Ct);
        // A company has one working-time setting, so there is never a choice between two.
        if (row.Kind == "WorkTime" && await c.Db.HrRuleSets.AnyAsync(x => x.LegalEntityId == row.LegalEntityId && x.Kind == row.Kind && x.SeriesId != row.SeriesId && x.State == "Active", c.Ct)) return Outcome.Fail(409, "hr_rule_kind_exists");
        // The same holds for each process that has a checklist.
        if (row.Kind == "TransitionChecklist")
        {
            var process = HrRulePolicy.Read<HrChecklistContent>(row.Content).Process;
            if ((await c.Db.HrRuleSets.AsNoTracking().Where(x => x.LegalEntityId == row.LegalEntityId && x.Kind == row.Kind && x.SeriesId != row.SeriesId && x.State == "Active").Select(x => x.Content).ToArrayAsync(c.Ct))
                .Any(x => HrRulePolicy.Read<HrChecklistContent>(x).Process == process)) return Outcome.Fail(409, "hr_rule_kind_exists");
            // A version of another process would leave the first one without a rule and nobody would notice.
            if (current != null && HrRulePolicy.Read<HrChecklistContent>(current.Content).Process != process) return Outcome.Fail(409, "hr_checklist_process_fixed");
        }
        // A retired setting still governs its last day and the days before it. A new one starts afterwards, so that no day has two.
        if (row.Kind == "WorkTime" && HrRulePolicy.Overlaps(await ApprovedRules<HrWorkTimeContent>(c.Db, row.LegalEntityId, row.Kind, c.Ct), row.SeriesId, row.EffectiveFrom) ||
            row.Kind == "TransitionChecklist" && HrRulePolicy.Overlaps((await ApprovedRules<HrChecklistContent>(c.Db, row.LegalEntityId, row.Kind, c.Ct))
                .Where(x => x.Content.Process == HrRulePolicy.Read<HrChecklistContent>(row.Content).Process), row.SeriesId, row.EffectiveFrom)) return Outcome.Fail(409, "hr_rule_period_overlap");
        if (current == null && row.RevisionNo > 1) return Outcome.Fail(409, "hr_rule_inactive"); // the series was retired meanwhile
        if (current != null && HrRulePolicy.SuccessorRejection(current.EffectiveFrom, row.EffectiveFrom) is { } early) return Outcome.Fail(422, early);
        if (current != null)
        {
            MoveRuleSet(c, current, "Superseded", null);
            await c.Db.SaveChangesAsync(c.Ct); // the old version leaves before the new one enters the unique index
        }
        (row.ApprovedBy, row.ApprovedAt) = (c.ActorId, c.Now);
        return MoveRuleSet(c, row, "Active", null);
    }

    private static async Task<HrRulePolicy.Version<T>[]> ApprovedRules<T>(PoseidonDbContext db, Guid company, string kind, CancellationToken ct) =>
        (await db.HrRuleSets.AsNoTracking().Where(x => x.LegalEntityId == company && x.Kind == kind && HrRulePolicy.ApprovedStates.Contains(x.State)).ToArrayAsync(ct))
            .Select(x => new HrRulePolicy.Version<T>(x.Id, x.SeriesId, x.RevisionNo, x.EffectiveFrom, x.EffectiveTo, HrRulePolicy.Read<T>(x.Content))).ToArray();

    // ---------- Leave entitlement ----------
    private sealed record AccrualInput(Employment Employment, Guid LeaveType, string Zone, string? Country, HrRulePolicy.Version<HrLeaveRuleContent>[] Rules, (Guid Type, DateOnly From, DateOnly? Last)[] Contracts,
        HrLeaveBalanceEntry[] Entries, (DateOnly Day, int Minutes)[] Held)
    {
        public DateOnly Employed => HrContractPolicy.Day(Employment.StartAt, Zone);
        public (HrRulePolicy.Version<HrLeaveRuleContent>? Rule, string? Rejection) Select(DateOnly day) => HrLeaveRulePolicy.Select(HrRulePolicy.InForce(Rules, day), LeaveType, Country,
            Contracts.Where(x => x.From <= day && (x.Last is not { } last || day <= last)).Select(x => (Guid?)x.Type).FirstOrDefault(), Employment.EmploymentType);
        // First days on which the governing setting can be another one.
        public DateOnly[] Changes => [.. Rules.Select(x => x.From), .. Rules.Where(x => x.To != null).Select(x => x.To!.Value.AddDays(1)), .. Contracts.Select(x => x.From), .. Contracts.Where(x => x.Last != null).Select(x => x.Last!.Value.AddDays(1))];
        public long UnusedBefore(DateOnly day) => Entries.Where(x => x.State == "Approved" && (x.Kind == "Accrual" ? x.PeriodTo < day : HrContractPolicy.Day(x.AsOf, Zone) < day)).Sum(x => (long)x.Minutes) -
            Held.Where(x => x.Day < day).Sum(x => (long)x.Minutes);
    }
    private static async Task<AccrualInput> AccrualData(PoseidonDbContext db, Employment employment, Guid type, CancellationToken ct)
    {
        var company = await db.Companies.AsNoTracking().SingleAsync(x => x.Id == employment.LegalEntityId, ct);
        var zone = company.HrTimeZone ?? "UTC";
        var contracts = await db.HrContracts.AsNoTracking().Where(x => x.EmploymentId == employment.Id && x.Rank == "Primary" && HrContractPolicy.ApprovedStates.Contains(x.State)).ToArrayAsync(ct);
        var held = await db.HrLeaveRequests.AsNoTracking().Where(x => x.EmploymentId == employment.Id && x.LeaveTypeId == type && HeldLeave.Contains(x.State)).Select(x => new { x.FromAt, x.DeclaredMinutes }).ToArrayAsync(ct);
        return new(employment, type, zone, company.CountryCode, await ApprovedRules<HrLeaveRuleContent>(db, employment.LegalEntityId, "LeaveEntitlement", ct),
            contracts.Select(x => (x.ContractTypeId, x.ValidFrom, x.EffectiveLastDay)).ToArray(),
            await db.HrLeaveBalanceEntries.AsNoTracking().Where(x => x.EmploymentId == employment.Id && x.LeaveTypeId == type).ToArrayAsync(ct), held.Select(x => (HrContractPolicy.Day(x.FromAt, zone), x.DeclaredMinutes ?? 0)).ToArray());
    }
    private sealed record Accrual(HrRulePolicy.Version<HrLeaveRuleContent> Rule, DateOnly From, DateOnly To, int Credited, int Lapsed);
    // The next calculated credit up to `through`, or the reason why there is none. Nothing is estimated for days without a setting.
    private static (Accrual? Step, string? Rejection) NextAccrual(AccrualInput x, DateOnly through)
    {
        var employed = x.Employed;
        if (x.Entries.Any(e => e.Kind == "Accrual" && e.State == "Proposed")) return (null, "hr_leave_accrual_open");
        var covered = x.Entries.Where(e => e.Kind == "Accrual" && e.State == "Approved").Select(e => e.PeriodTo).Max();
        var opening = x.Entries.SingleOrDefault(e => e.Kind == "Opening" && e.State == "Approved");
        var cursor = covered?.AddDays(1) ?? (opening == null ? employed : HrContractPolicy.Day(opening.AsOf, x.Zone).AddDays(1));
        if (cursor < employed) cursor = employed;
        if (x.Employment.EndAt is { } end && HrContractPolicy.Day(end.AddTicks(-1), x.Zone) is var last && last < through) through = last;
        if (cursor > through) return (null, "hr_leave_accrual_current");
        var (rule, rejection) = x.Select(cursor);
        foreach (var day in x.Changes.Where(d => d > cursor && d <= through).Distinct().Order())
        {
            if (rule != null || rejection != "hr_leave_rule_missing") break;
            // The time before the first setting is stated by an opening; it is never counted as zero.
            (rule, rejection) = x.Select(day);
            if (rule != null && covered == null && opening == null) return (null, "hr_leave_opening_required");
            if (rule != null) cursor = day;
        }
        if (rule == null) return (null, rejection);
        var to = HrLeaveRulePolicy.StepEnd(rule.Content, employed, cursor, through, rule.To, x.Changes);
        var (credited, lapsed) = (HrLeaveRulePolicy.Credit(rule.Content, employed, cursor, to), HrLeaveRulePolicy.Lapse(rule.Content, employed, cursor, x.UnusedBefore(cursor)));
        // A step without any credit is written only when it is finished, otherwise the same days are simply calculated later.
        return credited == 0 && lapsed == 0 && to == through ? (null, "hr_leave_accrual_current") : (new(rule, cursor, to, credited, lapsed), null);
    }

    private static async Task<Outcome> CreateLeaveAccrual(Ctx c, Guid? _, Guid? __, HrLeaveAccrualCommand cmd)
    {
        var through = HrShiftPolicy.ParseDate(cmd.Through);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.EmploymentId is null || cmd.EmploymentId == Guid.Empty) errors["employmentId"] = ["required"];
        if (cmd.LeaveTypeId is null || cmd.LeaveTypeId == Guid.Empty) errors["leaveTypeId"] = ["required"];
        if (through is null) errors["through"] = ["date_required"];
        if (errors.Count > 0) return Outcome.Fail(400, "validation_failed", errors);
        var employment = await c.Db.Employments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.EmploymentId, c.Ct);
        var type = employment == null ? null : await c.Db.HrLeaveTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.LeaveTypeId && x.LegalEntityId == employment.LegalEntityId, c.Ct);
        if (employment == null || type == null) return Outcome.Fail(404, "resource_not_found");
        if (employment.State is not ("Active" or "Ended")) return Outcome.Fail(409, "hr_employment_not_active");
        if (type.State != "Active") return Outcome.Fail(409, "hr_leave_type_inactive");
        if (type.BalanceMode != "CompanyLedger") return Outcome.Fail(409, "hr_leave_mode_without_balance");
        var input = await AccrualData(c.Db, employment, type.Id, c.Ct);
        // A credit is a fact about finished days: nothing is credited ahead of today.
        if (through > HrContractPolicy.Day(c.Now, input.Zone)) return Outcome.Fail(400, "validation_failed", Errors(("through", "not_in_future")));
        var (step, rejected) = NextAccrual(input, through!.Value);
        if (step == null) return Outcome.Fail(409, rejected!);
        var rule = await c.Db.HrRuleSets.AsNoTracking().SingleAsync(x => x.Id == step.Rule.Id, c.Ct);
        // For the ledger the entry belongs to the start of its first day, but never before the employment itself.
        var asOf = HrShiftPolicy.DayStart(step.From, input.Zone);
        var row = new HrLeaveBalanceEntry { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = employment.LegalEntityId, LeaveTypeId = type.Id,
            Kind = "Accrual", Minutes = step.Credited - step.Lapsed, AsOf = asOf < employment.StartAt ? employment.StartAt : asOf, SourceKind = "Document", SourceRef = rule.Code, RuleSetId = rule.Id,
            PeriodFrom = step.From, PeriodTo = step.To, CreditedMinutes = step.Credited, LapsedMinutes = step.Lapsed, ProposedBy = c.ActorId, ProposedAt = c.Now };
        c.Db.HrLeaveBalanceEntries.Add(row);
        return Outcome.Ok(row.Id);
    }

    // The approver decides on a value that is still correct: the same days are calculated again from the current records.
    private static async Task<string?> AccrualChanged(Ctx c, HrLeaveBalanceEntry row)
    {
        var input = await AccrualData(c.Db, await c.Db.Employments.AsNoTracking().SingleAsync(x => x.Id == row.EmploymentId, c.Ct), row.LeaveTypeId, c.Ct);
        var (step, _) = NextAccrual(input with { Entries = input.Entries.Where(x => x.Id != row.Id).ToArray() }, row.PeriodTo!.Value);
        return step != null && step.Rule.Id == row.RuleSetId && step.From == row.PeriodFrom && step.To == row.PeriodTo && step.Credited == row.CreditedMinutes && step.Lapsed == row.LapsedMinutes ? null : "hr_leave_accrual_changed";
    }

    // ---------- Representations ----------
    private static HrRuleSetDto RuleSetDto(HttpContext h, TrustedActor a, HrRuleSet x)
    {
        var (write, decides) = (Writes(a, "hr.rule.write"), Decides(h, a, "hr.rule.approve") && HrAuthorship.Independent(x.Authors, a.Id.ToString()));
        return new(x.Id, x.SeriesId, x.RevisionNo, x.LegalEntityId, x.Kind, x.Code, x.Name, Day(x.EffectiveFrom), x.EffectiveTo is { } to ? Day(to) : null,
            x.Kind == "LeaveEntitlement" ? HrRulePolicy.Read<HrLeaveRuleContent>(x.Content) : null, x.Kind == "WorkTime" ? HrRulePolicy.Read<HrWorkTimeContent>(x.Content) : null,
            x.Kind == "TransitionChecklist" ? HrRulePolicy.Read<HrChecklistContent>(x.Content) : null, x.State, x.ApprovedAt, x.Revision, x.Version,
            Actions((write && x.State == "Draft", "Edit"), (write && x.State == "Draft", "Cancel"), (decides && x.State == "Draft", "Approve"), (write && x.State == "Active", "Revise"), (decides && x.State == "Active", "Retire")));
    }
    private static async Task<object?> RuleSetRepresentation(Ctx c, Guid id) =>
        await c.Db.HrRuleSets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row ? RuleSetDto(c.Http, c.Actor, row) : null;

    private static async Task<IResult> ListRuleSets(HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.rule.read"); if (denied != null) return denied;
        if (!LeaveFilters(h, ["legalEntityId"], HrRulePolicy.States, out var f, out var state)) return await Fail(h, ReadAction, 400, "invalid_query");
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var query = db.HrRuleSets.AsNoTracking();
        if (f.TryGetValue("legalEntityId", out var entity)) query = query.Where(x => x.LegalEntityId == entity);
        if (state != null) query = query.Where(x => x.State == state);
        var rows = await query.OrderBy(x => x.LegalEntityId).ThenBy(x => x.Kind).ThenBy(x => x.Code).ThenByDescending(x => x.RevisionNo).ThenBy(x => x.Id).Take(LeavePage + 1).ToArrayAsync(ct);
        var shown = rows.Take(LeavePage).ToArray();
        var changes = (await StateChanges(db, ["RuleSet"], shown.Select(x => x.Id).ToArray(), ct)).ToLookup(x => x.SubjectId);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success");
        return Results.Ok(new HrListDto<HrRuleSetDto>(shown.Select(x => RuleSetDto(h, actor!, x) with { StateChanges = changes[x.Id].ToArray() }).ToArray(), rows.Length > LeavePage));
    }
}
