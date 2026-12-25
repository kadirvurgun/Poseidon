using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// SCREENS-CREW read models and minimal commands behind the vessel crew screens. They show reasons and gaps;
// no endpoint here approves a person, releases a crew or ranks people. An approved rotation is applied by the assignment rules of the crew module.
public static class CrewPlanningEndpoints
{
    internal const int Limit = 100;

    public static void MapCrewPlanning(this IEndpointRouteBuilder app)
    {
        var crew = app.MapGroup("/api/v1/vessels/{vessel:guid}/crew").RequireAuthorization("DirectoryRead");
        crew.MapGet("/competency-management", (Guid vessel, HttpContext h, PoseidonDbContext db) => Management(vessel, h, db))
            .WithName("CompetenceManagement").Produces<CompetenceManagementView>();
        crew.MapGet("/eligibility", (Guid vessel, HttpContext h, PoseidonDbContext db) => Eligibility(vessel, h, db))
            .WithName("CrewEligibilityOverview").Produces<CrewEligibilityView>();
        crew.MapGet("/emergency-roles", (Guid vessel, HttpContext h, PoseidonDbContext db) => EmergencyRoles(vessel, h, db))
            .WithName("CrewEmergencyRoles").Produces<EmergencyRoleView>();
        crew.MapPost("/emergency-roles", (Guid vessel, HttpContext h, PoseidonDbContext db) => SaveEmergencyDuty(vessel, h, db))
            .WithName("CrewEmergencyDutySave").Accepts<EmergencyDutyCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapGet("/rotation-plans", (Guid vessel, HttpContext h, PoseidonDbContext db) => RotationPlans(vessel, h, db))
            .WithName("CrewRotationPlans").Produces<RotationPlanView>();
        crew.MapPost("/rotation-plans", (Guid vessel, HttpContext h, PoseidonDbContext db) => SaveRotationPlan(vessel, h, db))
            .WithName("CrewRotationPlanSave").Accepts<RotationPlanCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapPost("/rotation-plans/{id:guid}/state", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => RotationPlanState(vessel, id, h, db))
            .WithName("CrewRotationPlanState").Accepts<CrewPlanningStateCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapGet("/rotation-plans/{id:guid}", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => RotationPlan(vessel, id, h, db))
            .WithName("CrewRotationPlanDetail").Produces<RotationPlanDetail>();
        crew.MapPost("/rotation-plans/{id:guid}/approval", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => ApproveRotation(vessel, id, h, db))
            .WithName("CrewRotationPlanApprove").Accepts<RotationApprovalCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapPost("/rotation-plans/{id:guid}/application", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => ApplyRotation(vessel, id, h, db))
            .WithName("CrewRotationPlanApply").Accepts<RotationApplyCommand>("application/json").Produces<CrewCommandOutcome>();
        crew.MapGet("/ocimf-matrix", (Guid vessel, HttpContext h, PoseidonDbContext db) => Ocimf(vessel, h, db))
            .WithName("OcimfCrewMatrix").Produces<OcimfMatrixView>();
    }

    // ---- rights ----
    internal static bool Has(TrustedActor? a, string permission) => CrewRead(a) && a!.Permissions.Contains(permission);
    internal static bool Writes(TrustedActor? a, string read, string write, Guid vessel) => Has(a, read) && a!.HasWriteAttribution && a.Permissions.Contains(write) && a.CanEditCrew(vessel);
    // Independent review needs its own permission and the vessel scope, not crew editing rights.
    internal static bool Reviews(TrustedActor? a, string read, string review) => Has(a, read) && a!.HasWriteAttribution && a.Permissions.Contains(review);
    // A review is the act of one person: the permission without exactly one human membership offers and opens nothing.
    internal static bool Decides(HttpContext h, TrustedActor? a, string read, string review) => Reviews(a, read, review) && CertificateRenewalEndpoints.Human(h, a!);

    internal static async Task<IResult?> Denied(HttpContext h, PoseidonDbContext db, string action, Guid vessel, bool permitted)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!permitted) return await Fail(h, action, 403, "permission_denied");
        return await InScope(db, Actor(h)!, vessel, h.RequestAborted) ? null : await Fail(h, action, 404, "resource_not_found");
    }

    // ---- people ----
    internal sealed record Crew(CrewAssignment[] Assignments, CrewMemberLabel[] Members, bool Truncated);
    private static string Presence(HttpContext h, CrewAssignment a)
    {
        var policy = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>(); var now = Now(h);
        return CrewRosterPresencePolicy.Evaluate(a.Status, a.Provenance, a.From, a.To, a.SourceObservedAt, policy.ReferenceDate(now) ?? DateOnly.FromDateTime(now.UtcDateTime), now,
            policy.Configured, a.AssignmentPolicyVersion == policy.Version && a.AssignmentPolicyFingerprint == policy.Fingerprint(),
            policy.EffectiveStatuses, policy.PlannedStatuses, policy.Provenances, policy.RequireSourceObservation).State;
    }
    internal static async Task<Dictionary<Guid, HrPersonLabelDto>> Names(HttpContext h, PoseidonDbContext db, TrustedActor actor, IEnumerable<Guid> people, CancellationToken ct)
    {
        var ids = people.Distinct().ToArray();
        return (await db.Persons.AsNoTracking().Where(p => ids.Contains(p.Id)).ToArrayAsync(ct)).ToDictionary(p => p.Id, p => HrEndpoints.Label(h, actor, p));
    }
    // Declared assignments that touch the window, always in assignment-id order: no screen ranks people.
    internal static async Task<Crew> Members(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid vessel, CrewEligibilityWindow window, CancellationToken ct)
    {
        var rows = await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vessel && (a.From == null || a.From <= window.To) && (a.To == null || a.To > window.From))
            .OrderBy(a => a.Id).Take(Limit + 1).ToArrayAsync(ct);
        var assignments = rows.Take(Limit).ToArray();
        var positions = await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel).ToDictionaryAsync(p => p.Id, ct);
        var names = await Names(h, db, actor, assignments.Select(a => a.PersonId), ct);
        return new(assignments, assignments.Select(a => {
            var name = names.GetValueOrDefault(a.PersonId); var position = a.PositionId is { } id ? positions.GetValueOrDefault(id) : null;
            return new CrewMemberLabel(a.Id, a.PersonId, name?.DisplayName, name?.NameState ?? "Unavailable", position?.Code, position?.Rank, a.From, a.To, Presence(h, a));
        }).ToArray(), rows.Length > Limit);
    }
    // Requirement texts belong to the competence module; without its read permission only the codes of the evaluation are shown.
    private static async Task<CrewRequirementOption[]> Requirements(PoseidonDbContext db, TrustedActor actor, Guid vessel, CancellationToken ct) => !CompetenceRead(actor) ? [] :
        await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == vessel && r.Status == "ACTIVE").OrderBy(r => r.Reference).ThenBy(r => r.Id).Take(500)
            .Select(r => new CrewRequirementOption(r.Id, r.PositionId, r.RequirementType, r.Reference)).ToArrayAsync(ct);

    // ---- competency-management (53.02 paragraph:187-274): read-only standing per person and requirement ----
    private static async Task<IResult> Management(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewCompetenceRead"; var ct = h.RequestAborted; var actor = Actor(h);
        if (await Denied(h, db, audit, vessel, CompetenceRead(actor)) is { } denied) return denied;
        if (!Window(h, [], out var window, out _) || !window.Valid) return await Fail(h, audit, 400, "evaluation_window_invalid");
        var crew = await Members(h, db, actor!, vessel, window, ct);
        var requirements = await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == vessel && r.Status == "ACTIVE").ToDictionaryAsync(r => r.Id, ct);
        var codes = requirements.Values.Where(r => r.RequirementType == CrewRequirementTypes.Competence).Select(r => r.Reference).Distinct().ToArray();
        var definitions = (await (from d in db.CompetenceDefinitions.AsNoTracking()
                                  join r in db.CompetenceDefinitionRevisions.AsNoTracking() on new { d.TenantId, DefinitionId = d.Id, Revision = d.PublishedRevision ?? 0 } equals new { r.TenantId, r.DefinitionId, r.Revision }
                                  where codes.Contains(d.Code) && d.State != CompetenceDefinitionPolicy.Retired
                                  select new { d.Id, d.Code, r.Title, r.Critical, r.Revision, Standard = new CompetenceStandardDto(d.Id, r.Statement, r.Knowledge, r.EvaluationCriteria, r.EvidenceType, r.Scale,
                                      r.VesselTypeScope, r.ValidityMonths, r.SourceReference, r.RegulatoryReference) }).ToArrayAsync(ct)).ToDictionary(d => d.Code);
        var assignmentIds = crew.Assignments.Select(a => a.Id).ToArray();
        var records = (await db.CrewCompetenceRecords.AsNoTracking().Where(r => r.VesselId == vessel && assignmentIds.Contains(r.AssignmentId)).ToArrayAsync(ct)).ToDictionary(r => r.Id);
        var recordIds = records.Keys.ToArray();
        var signOffs = (await db.CrewCompetenceSignOffs.AsNoTracking().Where(s => s.VesselId == vessel && recordIds.Contains(s.RecordId)).ToArrayAsync(ct))
            .GroupBy(s => s.RecordId).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Sequence).First());
        var assessors = await AccountNames(h, db, actor!, signOffs.Values.Select(s => s.ActorId), ct); var evidence = await EvidenceLabels(db, actor!, vessel, records.Values, ct);
        var evaluator = h.RequestServices.GetRequiredService<CrewEligibilityEvaluator>(); var now = Now(h);
        var rows = new List<CompetenceStandingRow>();
        foreach (var assignment in crew.Assignments)
            foreach (var gap in (await evaluator.CoreAsync(assignment, window, now, ct)).Gaps)
            {
                if (!requirements.TryGetValue(gap.RequirementId, out var requirement)) continue;
                // The record the evaluation used, otherwise the latest declared one: shown as a fact, never as the result.
                var record = gap.SatisfiedBy is { } used && records.TryGetValue(used, out var match) ? match
                    : records.Values.Where(r => r.AssignmentId == assignment.Id && r.RequirementId == requirement.Id).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).FirstOrDefault();
                var definition = requirement.RequirementType == CrewRequirementTypes.Competence ? definitions.GetValueOrDefault(requirement.Reference) : null;
                var signOff = record == null ? null : signOffs.GetValueOrDefault(record.Id);
                rows.Add(new(assignment.Id, requirement.Id, requirement.RequirementType, requirement.Reference, requirement.Mandatory, gap.State, gap.Reason, record?.CompletedOn, record?.ValidUntil,
                    signOff?.Outcome, definition?.Id, definition?.Title, definition?.Critical, definition?.Revision, record?.Id, requirement.RequiredLevel, record?.CurrentLevel, record?.AssessmentMethod,
                    record?.Reference, record?.ObjectiveEvidence, record?.DevelopmentAction, record?.Notes, record == null ? null : evidence.GetValueOrDefault(record.Id), signOff?.Duty,
                    signOff == null ? null : assessors.GetValueOrDefault(signOff.ActorId), signOff?.SavedAt, requirement.RenewalRule, requirement.RegulatoryReference, requirement.CompanyStandardReference));
            }
        await Audit(h, audit, "Success", vessel);
        return Results.Ok(new CompetenceManagementView(vessel, window, crew.Members, rows.ToArray(), [.. definitions.Values.Select(d => d.Standard)], crew.Truncated,
            ["NO_RECORD_IS_UNKNOWN", "TRAINING_COMPLETION_IS_NOT_COMPETENCE", "NO_MANUAL_LEVEL_AND_NO_EMPLOYMENT_SCORE", "ADVISORY_ONLY"]));
    }

    // ---- crew-eligibility (58.04 paragraph:637-717): the advisory evaluation per person; no release ----
    private static async Task<IResult> Eligibility(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewEligibilityRead"; var ct = h.RequestAborted; var actor = Actor(h);
        if (await Denied(h, db, audit, vessel, Has(actor, "crew.eligibility.read")) is { } denied) return denied;
        if (!Window(h, [], out var window, out _) || !window.Valid) return await Fail(h, audit, 400, "evaluation_window_invalid");
        var crew = await Members(h, db, actor!, vessel, window, ct);
        var evaluator = h.RequestServices.GetRequiredService<CrewEligibilityEvaluator>(); var now = Now(h);
        var rows = new List<CrewEligibilityRow>();
        for (var i = 0; i < crew.Assignments.Length; i++)
        {
            var result = await evaluator.CoreAsync(crew.Assignments[i], window, now, ct);
            rows.Add(new(crew.Members[i], result.State, result.Reasons, result.Gaps));
        }
        var requirements = await Requirements(db, actor!, vessel, ct);
        await Audit(h, audit, "Success", vessel);
        return Results.Ok(new CrewEligibilityView(vessel, window, rows.ToArray(), requirements, crew.Truncated, CrewEligibilityPolicy.Authority, CrewEligibilityPolicy.Qualifications));
    }

    // ---- emergency-role-readiness (61.02 paragraph:145-198, 2250-2278) ----
    private static async Task<IResult> EmergencyRoles(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewEmergencyRoleRead"; var ct = h.RequestAborted; var actor = Actor(h);
        if (await Denied(h, db, audit, vessel, Has(actor, "crew.emergency_role.read")) is { } denied) return denied;
        if (!Window(h, [], out var window, out _) || !window.Valid) return await Fail(h, audit, 400, "evaluation_window_invalid");
        var duties = await db.CrewEmergencyDuties.AsNoTracking().Where(d => d.VesselId == vessel).OrderBy(d => d.Scenario).ThenBy(d => d.DutyCode).Take(201).ToArrayAsync(ct);
        var crew = await Members(h, db, actor!, vessel, window, ct);
        var members = crew.Members.ToDictionary(m => m.AssignmentId); var assignments = crew.Assignments.ToDictionary(a => a.Id);
        var evaluator = h.RequestServices.GetRequiredService<CrewEligibilityEvaluator>(); var now = Now(h);
        var gaps = new Dictionary<Guid, CrewRequirementGap[]>();
        foreach (var id in duties.Take(200).Where(d => d.Status == "ACTIVE" && d.RequirementId != null).SelectMany(d => new[] { d.PrimaryAssignmentId, d.SubstituteAssignmentId }).OfType<Guid>().Distinct())
            if (assignments.TryGetValue(id, out var assignment)) gaps[id] = (await evaluator.CoreAsync(assignment, window, now, ct)).Gaps;

        EmergencyRoleCheck[] Checks(CrewEmergencyDuty d)
        {
            var checks = new List<EmergencyRoleCheck> { new("PRIMARY_ASSIGNED", d.PrimaryAssignmentId == null ? EmergencyRolePolicy.Fail : EmergencyRolePolicy.Pass) };
            void Person(string prefix, Guid id)
            {
                // An assignment outside the window is a recorded fact: that person is not in the crew of these dates.
                checks.Add(EmergencyRolePolicy.Presence(prefix + "_IN_CREW", members.TryGetValue(id, out var m) ? m.Presence : crew.Truncated ? "Unknown" : "OutsidePeriod"));
                // A duty without a linked requirement has no competence criterion yet; that is unknown, not "not applicable".
                checks.Add(d.RequirementId is { } requirement ? EmergencyRolePolicy.Requirement(prefix + "_COMPETENCE", gaps.GetValueOrDefault(id)?.FirstOrDefault(g => g.RequirementId == requirement)?.State)
                    : new(prefix + "_COMPETENCE", EmergencyRolePolicy.Unknown));
            }
            if (d.PrimaryAssignmentId is { } primary) Person("PRIMARY", primary);
            if (d.SubstituteAssignmentId is { } substitute) Person("SUBSTITUTE", substitute); else checks.Add(new("SUBSTITUTE_ASSIGNED", EmergencyRolePolicy.Fail));
            checks.Add(new("ACKNOWLEDGEMENT", EmergencyRolePolicy.Unknown)); checks.Add(new("DRILL_RECORD", EmergencyRolePolicy.Unknown));
            return checks.ToArray();
        }
        var requirements = await Requirements(db, actor!, vessel, ct);
        await Audit(h, audit, "Success", vessel);
        return Results.Ok(new EmergencyRoleView(vessel, window, duties.Take(200).Select(d => {
            var active = d.Status == "ACTIVE"; var checks = active ? Checks(d) : [];
            return new EmergencyDutyDto(d.Id, d.Scenario, d.DutyCode, d.Duty, d.AssemblyPoint, d.PrimaryAssignmentId, d.SubstituteAssignmentId, d.RequirementId, d.VacancyReason, d.Status,
                d.Revision, d.Version, active ? EmergencyRolePolicy.Result(checks) : "RETIRED", checks);
        }).ToArray(), crew.Members, requirements, crew.Truncated || duties.Length > 200, Writes(actor, "crew.emergency_role.read", "crew.emergency_role.write", vessel),
            ["PLANNED_READINESS_NOT_PRESENCE", "LISTED_SUBSTITUTE_IS_NOT_AVAILABLE", "ACKNOWLEDGEMENT_AND_DRILL_SOURCE_UNAVAILABLE", "ASSIGNMENTS_CHANGE_ONLY_IN_CREW_ASSIGNMENTS"]));
    }

    private static Task<IResult> SaveEmergencyDuty(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewEmergencyRoleCommand";
        return Command<EmergencyDutyCommand>(h, db, audit, "CrewEmergencyDutySave", vessel, a => Writes(a, "crew.emergency_role.read", "crew.emergency_role.write", vessel), new { },
            c => c.Id != Guid.Empty && Text(c.Scenario, 64, true) && Code(c.Scenario, 64) && Text(c.DutyCode, 64, true) && Code(c.DutyCode, 64) && Code(c.Duty, 200) && Code(c.AssemblyPoint, 200) &&
                Text(c.VacancyReason, 500, c.PrimaryAssignmentId == null) && c.PrimaryAssignmentId != Guid.Empty && c.SubstituteAssignmentId != Guid.Empty && c.RequirementId != Guid.Empty &&
                (c.PrimaryAssignmentId == null || c.PrimaryAssignmentId != c.SubstituteAssignmentId) && EmergencyRolePolicy.Statuses.Contains(c.Status),
            async (actor, command) => {
                var ct = h.RequestAborted;
                var row = await db.CrewEmergencyDuties.SingleOrDefaultAsync(d => d.Id == command.Id, ct);
                if (row == null && command.ExpectedVersion != null || row != null && (row.VesselId != vessel || row.Version != command.ExpectedVersion)) return new(await Fail(h, audit, 409, "version_conflict"));
                if (row != null && (row.Scenario != command.Scenario || row.DutyCode != command.DutyCode)) return new(await Fail(h, audit, 400, "invalid_request"));
                // Primary and substitute are two different people of this vessel.
                var people = new[] { command.PrimaryAssignmentId, command.SubstituteAssignmentId }.OfType<Guid>().ToArray();
                var found = await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vessel && people.Contains(a.Id)).Select(a => a.PersonId).ToArrayAsync(ct);
                if (found.Length != people.Length || found.Distinct().Count() != found.Length) return new(await Fail(h, audit, 400, "linked_resource_unavailable"));
                if (command.RequirementId is { } requirement && !await db.CrewCompetenceRequirements.AnyAsync(r => r.VesselId == vessel && r.Id == requirement && r.Status == "ACTIVE", ct))
                    return new(await Fail(h, audit, 400, "linked_resource_unavailable"));
                if (row == null) {
                    if (await db.CrewEmergencyDuties.AnyAsync(d => d.VesselId == vessel && d.Scenario == command.Scenario && d.DutyCode == command.DutyCode, ct)) return new(await Fail(h, audit, 409, "code_already_used"));
                    row = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, Scenario = command.Scenario, DutyCode = command.DutyCode };
                    db.CrewEmergencyDuties.Add(row);
                } else row.Revision = checked(row.Revision + 1);
                row.Duty = command.Duty; row.AssemblyPoint = command.AssemblyPoint; row.PrimaryAssignmentId = command.PrimaryAssignmentId; row.SubstituteAssignmentId = command.SubstituteAssignmentId;
                row.RequirementId = command.RequirementId; row.VacancyReason = command.VacancyReason; row.Status = command.Status; row.Provenance = "UserDeclaredUnverified";
                row.ActorId = actor.Id; row.SavedAt = Now(h);
                await db.SaveChangesAsync(ct);
                return new(null, row.Id, row.Revision, row.Version);
            });
    }

    // ---- crew-rotation-planner (52.01 paragraph:1908-1980) ----
    private static string[] Missing(CrewRotationPlan p) =>
        CrewRotationPolicy.Missing(p.PlanningReason, p.PositionId, p.PlannedReliefOn, p.ProposedFrom, p.ProposedTo, p.CurrentAssignmentId, p.OutgoingAssignmentId);
    // Everybody who wrote or submitted any version. Nobody of them decides about the plan, also after a return or a correction.
    private static async Task<HashSet<Guid>> PreparedRotations(PoseidonDbContext db, Guid[] plans, Guid actor, CancellationToken ct) =>
        [.. await db.CrewRotationPlanRevisions.AsNoTracking().Where(r => plans.Contains(r.PlanId) && (r.PreparedBy == actor || r.ActorId == actor && CrewRotationPolicy.AuthorActions.Contains(r.Action))).Select(r => r.PlanId).Distinct().ToArrayAsync(ct)];
    // SEC-HARDEN-20261225 (06b): the reviewer of a rotation plan is another PERSON: not a preparer account, not an account ever linked to the planned person
    // (approved HR link, ended ones too: nobody approves their own sign-on/relief), and not an account sharing a linked person with a preparer account.
    private static async Task<bool> RotationNotIndependent(PoseidonDbContext db, CrewRotationPlan plan, Guid actor, CancellationToken ct)
    {
        if ((await PreparedRotations(db, [plan.Id], actor, ct)).Count > 0) return true;
        if (await db.HrPersonAccounts.AsNoTracking().AnyAsync(l => l.AccountId == actor && l.ApprovedBy != null && l.PersonId == plan.PersonId, ct)) return true;
        var preparers = await db.CrewRotationPlanRevisions.AsNoTracking().Where(r => r.PlanId == plan.Id).Select(r => new { r.PreparedBy, r.ActorId, r.Action }).ToArrayAsync(ct);
        var authors = preparers.Select(r => r.PreparedBy).Concat(preparers.Where(r => CrewRotationPolicy.AuthorActions.Contains(r.Action)).Select(r => r.ActorId)).Append(plan.PreparedBy)
            .Where(x => x != Guid.Empty && x != actor).Distinct().Select(x => (Guid?)x).ToArray();
        return authors.Length > 0 && await PersonAccounts.Same(db, actor, authors, ct);
    }
    private static RotationPlanDto Dto(CrewRotationPlan p, HrPersonLabelDto? name, bool prepared) => new(p.Id, p.PersonId, name?.DisplayName, name?.NameState ?? "Unavailable", p.CurrentAssignmentId, p.OutgoingAssignmentId, p.PositionId, p.PlanningReason,
        p.PlannedReliefOn, p.ProposedFrom, p.ProposedTo, p.TravelLeadDays, p.Notes, p.State, p.StateReason, Missing(p), prepared, p.Revision, p.Version, p.SavedAt);

    // What an approval was given for: the state of every source and the versions behind it. The versions stay on the server.
    private sealed record RotationPin(string Kind, Guid Id, string Value);
    private sealed record RotationSources(CrewRotationPolicy.Source[] Sources, RotationPin[] Pins);
    private static async Task<RotationSources> ReadRotationSources(CrewRotationPlan plan, HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var pins = new List<RotationPin>();
        // Records of a person belong to an assignment of one vessel. Nothing is taken over from another vessel.
        var basis = await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == plan.VesselId && a.PersonId == plan.PersonId && a.Id != plan.AssignmentId)
            .OrderByDescending(a => a.Id == plan.CurrentAssignmentId).ThenByDescending(a => a.From != null).ThenByDescending(a => a.From).ThenBy(a => a.Id).FirstOrDefaultAsync(ct);
        foreach (var a in await db.CrewAssignments.AsNoTracking().Where(a => a.Id == plan.CurrentAssignmentId || a.Id == plan.OutgoingAssignmentId).OrderBy(a => a.Id).Select(a => new { a.Id, a.Revision }).ToArrayAsync(ct))
            pins.Add(new("Assignment", a.Id, a.Revision.ToString(CultureInfo.InvariantCulture)));
        CrewEligibilityResult? result = null;
        if (basis != null && plan.PositionId != null && plan is { ProposedFrom: { } from, ProposedTo: { } to } && new CrewEligibilityWindow(from, to) is { Valid: true } window) {
            pins.Add(new("Basis", basis.Id, basis.Revision.ToString(CultureInfo.InvariantCulture)));
            basis.PositionId = plan.PositionId; basis.From = from; basis.To = to;
            result = await h.RequestServices.GetRequiredService<CrewEligibilityEvaluator>().CoreAsync(basis, window, Now(h), ct);
            pins.AddRange(result.Gaps.OrderBy(g => g.RequirementId).Select(g => new RotationPin("Requirement", g.RequirementId, g.State + ":" + g.SatisfiedBy)));
        }
        return new([CrewRotationPolicy.Suitability(result, CrewRotationPolicy.TooLong(plan.ProposedFrom, plan.ProposedTo)), CrewRotationPolicy.TravelUnknown], [.. pins]);
    }
    // The result of the suitability check belongs to the eligibility module and is shown with its right only.
    private static CrewRotationPolicy.Source[] Readable(TrustedActor? actor, CrewRotationPolicy.Source[] sources) =>
        [.. sources.Select(s => s.Code == CompanyRulePolicy.Suitability && !Has(actor, "crew.eligibility.read") ? new CrewRotationPolicy.Source(s.Code, CrewRotationPolicy.Withheld, []) : s)];
    private static bool AppliesRotation(HttpContext h, TrustedActor? a, Guid vessel) => Decides(h, a, "crew.rotation.read", CrewRotationPolicy.ApplyPermission) && CrewEndpoints.Writes(a, vessel);

    private static async Task<string?> ApprovalRefusal(CrewRotationPlan plan, RotationSources sources, CompanyRule? rule, HttpContext h, PoseidonDbContext db, TrustedActor actor) =>
        CrewRotationPolicy.ApprovalRefusal(plan.State, await RotationNotIndependent(db, plan, actor.Id, h.RequestAborted), Missing(plan), CrewRotationPolicy.TooLong(plan.ProposedFrom, plan.ProposedTo), rule == null ? null : CompanyRuleEndpoints.Content(rule), Readable(actor, sources.Sources)) ??
        // An approval that could not be applied helps nobody: the period is corrected first. A duty on a vessel this person may not see is not named here.
        (await CrewEndpoints.Overlaps(db, plan.PersonId, Guid.Empty, plan.ProposedFrom, plan.ProposedTo, h.RequestAborted, Seen(db, actor)) ? "rotation_period_overlap" : null);
    private static IQueryable<Guid> Seen(PoseidonDbContext db, TrustedActor actor) => actor.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
    // The screen and the command ask here, so that the button names every refusal before it is used.
    private static async Task<string?> ApplyRefusal(CrewRotationPlan plan, CompanyRule? rule, HttpContext h, PoseidonDbContext db, TrustedActor actor, CrewPositionPolicy positions)
    {
        var ct = h.RequestAborted;
        var approval = plan.ApprovedRevision is not { } revision ? null : await db.CrewRotationPlanRevisions.AsNoTracking().SingleOrDefaultAsync(r => r.PlanId == plan.Id && r.Revision == revision, ct);
        var current = plan.State == CrewRotationPolicy.Approved && approval?.SourcesJson == System.Text.Json.JsonSerializer.Serialize(await ReadRotationSources(plan, h, db), Json);
        var visible = Seen(db, actor);
        if (CrewRotationPolicy.ApplyRefusal(plan.State, plan.ApprovalValidUntil, Now(h), rule != null && approval?.RuleId == rule.Id, current,
            await CrewEndpoints.Overlaps(db, plan.PersonId, Guid.Empty, plan.ProposedFrom, plan.ProposedTo, ct, visible)) is { } refusal) return refusal;
        // A person who is out of sight and a duty on a hidden vessel answer the same way: the person is not available.
        if (!await db.CrewAssignments.AnyAsync(a => a.PersonId == plan.PersonId && visible.Contains(a.VesselId), ct) || await CrewEndpoints.Overlaps(db, plan.PersonId, Guid.Empty, plan.ProposedFrom, plan.ProposedTo, ct)) return "linked_resource_unavailable";
        return await CrewEndpoints.PositionAllowed(h, db, actor.TenantId, plan.VesselId, positions, plan.PositionId, positions.Version) ? null : "field_policy_denied";
    }
    private static int RotationStatus(string refusal) => refusal switch { "separation_of_duties" or "rotation_source_withheld" or "field_policy_denied" => 403, "required_fields_missing" or "validation_failed" or "linked_resource_unavailable" => 400, _ => 409 };

    private static async Task<IResult> RotationPlan(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewRotationRead"; var ct = h.RequestAborted; var actor = Actor(h);
        if (await Denied(h, db, audit, vessel, Has(actor, "crew.rotation.read")) is { } denied) return denied;
        if (h.Request.Query.Count != 0) return await Fail(h, audit, 400, "invalid_query");
        var plan = await db.CrewRotationPlans.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == id, ct);
        if (plan == null) return await Fail(h, audit, 404, "resource_not_found");
        var history = await db.CrewRotationPlanRevisions.AsNoTracking().Where(r => r.PlanId == id).OrderByDescending(r => r.Revision).Take(Limit).ToArrayAsync(ct);
        var used = history.Select(r => r.RuleId).OfType<Guid>().Distinct().ToArray(); var rules = await db.CompanyRules.AsNoTracking().Where(r => used.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CrewHandover, ct); var sources = await ReadRotationSources(plan, h, db); var steps = new List<RotationStepDto>();
        if (plan.State == CrewRotationPolicy.Submitted && Decides(h, actor, "crew.rotation.read", "crew.rotation.review")) steps.Add(new(CrewRotationPolicy.Approve, await ApprovalRefusal(plan, sources, rule, h, db, actor!)));
        if (plan.State == CrewRotationPolicy.Approved && AppliesRotation(h, actor, vessel)) steps.Add(new(CrewRotationPolicy.Apply, await ApplyRefusal(plan, rule, h, db, actor!, await CrewPositionPolicy.Current(h, db, vessel))));
        var prepared = (await PreparedRotations(db, [id], actor!.Id, ct)).Count > 0; var names = await Names(h, db, actor, [plan.PersonId], ct);
        await Audit(h, audit, "Success", id);
        return Results.Ok(new RotationPlanDetail(vessel, Dto(plan, names.GetValueOrDefault(plan.PersonId), prepared), Readable(actor, sources.Sources), CompanyRuleEndpoints.Ref(rule), plan.ApprovalValidUntil, plan.AssignmentId, [.. steps],
            [.. history.Select(r => new RotationRevisionDto(r.Revision, r.Action, r.State, r.Reason, r.ActorId == actor.Id, r.SavedAt, r.PositionId, r.PlanningReason, r.PlannedReliefOn, r.ProposedFrom, r.ProposedTo, r.TravelLeadDays, r.Notes,
                r.RuleId is { } pinned ? CompanyRuleEndpoints.Ref(rules.GetValueOrDefault(pinned)) : null, CyberAccess.Answers(r.AnswersJson),
                r.SourcesJson == null ? null : Readable(actor, System.Text.Json.JsonSerializer.Deserialize<RotationSources>(r.SourcesJson, Json)!.Sources)))]));
    }

    // 52.01 paragraph:1946-1965. The rule, the sources and the rights are read again in the transaction of the decision.
    private static Task<IResult> ApproveRotation(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewRotationCommand";
        return Command<RotationApprovalCommand>(h, db, audit, "CrewRotationPlanApprove", vessel, a => Reviews(a, "crew.rotation.read", "crew.rotation.review"), new { id },
            c => c.RuleId != Guid.Empty && c.Answers != null && c.AcceptedUnknown != null && c.AcceptedUnknown.All(CompanyRulePolicy.CrewSources.Contains) && Text(c.Reason, 1000, true) && c.Reason.Trim().Length >= 10,
            async (actor, command) => {
                var ct = h.RequestAborted; var now = Now(h);
                if (!CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, audit, 403, "human_actor_required"));
                var plan = await db.CrewRotationPlans.SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == id, ct);
                if (plan == null) return new(await Fail(h, audit, 404, "resource_not_found"));
                if (plan.Version != command.ExpectedVersion) return new(await Fail(h, audit, 409, "version_conflict"));
                var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CrewHandover, ct); var sources = await ReadRotationSources(plan, h, db);
                if (await ApprovalRefusal(plan, sources, rule, h, db, actor) is { } refusal) return new(await Fail(h, audit, RotationStatus(refusal), refusal));
                if (rule!.Id != command.RuleId) return new(await Fail(h, audit, 409, "rule_changed"));
                var content = CompanyRuleEndpoints.Content(rule);
                if (!CompanyRulePolicy.ValidAnswers(content.Items, command.Answers, CompanyRulePolicy.CheckAnswers)) return new(await Fail(h, audit, 400, "validation_failed"));
                if (CompanyRulePolicy.Open(content.Items, command.Answers).Length > 0) return new(await Fail(h, audit, 409, "handover_questions_open"));
                // Every unknown source is accepted by name; nothing that became unknown meanwhile passes with it.
                if (!sources.Sources.Where(s => s.State == CrewRotationPolicy.Unknown).Select(s => s.Code).Order().SequenceEqual(command.AcceptedUnknown.Order())) return new(await Fail(h, audit, 409, "evidence_changed"));
                plan.Revision = checked(plan.Revision + 1); plan.State = CrewRotationPolicy.Approved; plan.StateReason = command.Reason; plan.ActorId = actor.Id; plan.SavedAt = now;
                plan.ApprovedRevision = plan.Revision; plan.ApprovalValidUntil = now.AddMinutes(content.ValidityMinutes!.Value);
                var step = plan.Snapshot(CrewRotationPolicy.Approve); step.RuleId = rule.Id; step.RuleRevision = rule.Revision; step.AnswersJson = CyberAccess.Answers(command.Answers); step.SourcesJson = System.Text.Json.JsonSerializer.Serialize(sources, Json);
                db.CrewRotationPlanRevisions.Add(step);
                await db.SaveChangesAsync(ct);
                return new(null, plan.Id, plan.Revision, plan.Version);
            }, maxBytes: 65536);
    }

    // 52.01 paragraph:1966-1980. One application of one approval. It creates a preparation assignment and changes no other assignment; presence,
    // qualifications and the end of the assignment of the person who leaves are recorded in the crew module.
    private static Task<IResult> ApplyRotation(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewRotationCommand";
        return Command<RotationApplyCommand>(h, db, audit, "CrewRotationPlanApply", vessel, a => Reviews(a, "crew.rotation.read", CrewRotationPolicy.ApplyPermission) && CrewEndpoints.Writes(a, vessel), new { id }, _ => true,
            async (actor, command) => {
                var ct = h.RequestAborted;
                if (!CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, audit, 403, "human_actor_required"));
                var plan = await db.CrewRotationPlans.SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == id, ct);
                if (plan == null) return new(await Fail(h, audit, 404, "resource_not_found"));
                if (plan.Version != command.ExpectedVersion) return new(await Fail(h, audit, 409, "version_conflict"));
                var positions = await CrewPositionPolicy.Current(h, db, vessel);
                if (await ApplyRefusal(plan, await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CrewHandover, ct), h, db, actor, positions) is { } refusal) return new(await Fail(h, audit, RotationStatus(refusal), refusal));
                var assignment = new CrewAssignment { TenantId = actor.TenantId, Id = Guid.NewGuid(), VesselId = vessel, PersonId = plan.PersonId };
                db.CrewAssignments.Add(assignment);
                CrewEndpoints.Declare(h, db, assignment, new(assignment.Id, plan.PersonId, null, null, null, plan.PositionId, plan.ProposedFrom, plan.ProposedTo, null, null, null),
                    h.RequestServices.GetRequiredService<CrewAssignmentPolicy>(), positions, false, false);
                plan.Revision = checked(plan.Revision + 1); plan.State = CrewRotationPolicy.Applied; plan.StateReason = null; plan.AssignmentId = assignment.Id; plan.ActorId = actor.Id; plan.SavedAt = Now(h);
                var step = plan.Snapshot(CrewRotationPolicy.Apply); step.AssignmentId = assignment.Id; db.CrewRotationPlanRevisions.Add(step);
                await db.SaveChangesAsync(ct);
                return new(null, plan.Id, plan.Revision, plan.Version);
            });
    }

    private static async Task<IResult> RotationPlans(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewRotationRead"; var ct = h.RequestAborted; var actor = Actor(h);
        if (await Denied(h, db, audit, vessel, Has(actor, "crew.rotation.read")) is { } denied) return denied;
        if (h.Request.Query.Count != 0) return await Fail(h, audit, 400, "invalid_query");
        var plans = await db.CrewRotationPlans.AsNoTracking().Where(p => p.VesselId == vessel).OrderByDescending(p => p.SavedAt).ThenBy(p => p.Id).Take(201).ToArrayAsync(ct);
        var today = DateOnly.FromDateTime(Now(h).UtcDateTime);
        // Current and planned declarations on every vessel this actor may see; this vessel first.
        var assignments = await (from a in db.CrewAssignments.AsNoTracking()
                                 join v in actor!.Scope(db.Vessels.AsNoTracking()) on new { a.TenantId, a.VesselId } equals new { v.TenantId, VesselId = v.Id }
                                 where a.To == null || a.To > today
                                 orderby a.VesselId != vessel, a.Id
                                 select new { Assignment = a, v.Name }).Take(501).ToArrayAsync(ct);
        var positionIds = assignments.Select(a => a.Assignment.PositionId).OfType<Guid>().Distinct().ToArray();
        var codes = await db.CrewPositions.AsNoTracking().Where(p => positionIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        var positions = await db.CrewPositions.AsNoTracking().Where(p => p.VesselId == vessel).OrderBy(p => p.Code).Take(200).Select(p => new CrewPositionOption(p.Id, p.Code, p.Rank)).ToArrayAsync(ct);
        var names = await Names(h, db, actor, assignments.Select(a => a.Assignment.PersonId).Concat(plans.Select(p => p.PersonId)), ct);
        var prepared = await PreparedRotations(db, plans.Select(p => p.Id).ToArray(), actor.Id, ct); var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CrewHandover, ct);
        await Audit(h, audit, "Success", vessel);
        return Results.Ok(new RotationPlanView(vessel, plans.Take(200).Select(p => Dto(p, names.GetValueOrDefault(p.PersonId), prepared.Contains(p.Id))).ToArray(), assignments.Take(500).Select(a => {
            var name = names.GetValueOrDefault(a.Assignment.PersonId);
            return new RotationAssignmentOption(a.Assignment.Id, a.Assignment.PersonId, a.Assignment.VesselId, a.Name, name?.DisplayName, name?.NameState ?? "Unavailable",
                a.Assignment.PositionId is { } id ? codes.GetValueOrDefault(id) : null, a.Assignment.From, a.Assignment.To, a.Assignment.ContractEndDate);
        }).ToArray(), positions, plans.Length > 200 || assignments.Length > 500, Writes(actor, "crew.rotation.read", "crew.rotation.write", vessel),
            Decides(h, actor, "crew.rotation.read", "crew.rotation.review"), CrewRotationPolicy.Reasons, CompanyRuleEndpoints.Ref(rule),
            ["PLAN_IS_NOT_AN_ASSIGNMENT_OR_SIGN_ON", "PLAN_NEVER_CHANGES_SAFE_MANNING", "UNKNOWN_SOURCES_STAY_UNKNOWN"]));
    }

    private static Task<IResult> SaveRotationPlan(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewRotationCommand";
        return Command<RotationPlanCommand>(h, db, audit, "CrewRotationPlanSave", vessel, a => Writes(a, "crew.rotation.read", "crew.rotation.write", vessel), new { },
            c => c.Id != Guid.Empty && c.PersonId != Guid.Empty && c.PositionId != Guid.Empty && CrewRotationPolicy.Reasons.Contains(c.PlanningReason) && CrewRotationPolicy.Period(c.ProposedFrom, c.ProposedTo) &&
                c.TravelLeadDays is null or (>= 0 and <= 365) && Text(c.Notes, 2000, false) && (c.CurrentAssignmentId == null || c.CurrentAssignmentId != c.OutgoingAssignmentId),
            async (actor, command) => {
                var ct = h.RequestAborted;
                var plan = await db.CrewRotationPlans.SingleOrDefaultAsync(p => p.Id == command.Id, ct);
                if (plan == null && command.ExpectedVersion != null || plan != null && (plan.VesselId != vessel || plan.Version != command.ExpectedVersion)) return new(await Fail(h, audit, 409, "version_conflict"));
                if (plan != null && plan.PersonId != command.PersonId) return new(await Fail(h, audit, 400, "invalid_request"));
                if (plan != null && plan.State is not (CrewRotationPolicy.Draft or CrewRotationPolicy.Returned)) return new(await Fail(h, audit, 409, "invalid_transition"));
                // The person, the current assignment and the relieved colleague must all be visible to this actor.
                var visible = actor.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
                var own = await db.CrewAssignments.AsNoTracking().Where(a => a.PersonId == command.PersonId && visible.Contains(a.VesselId)).Select(a => a.Id).ToArrayAsync(ct);
                if (own.Length == 0 || command.CurrentAssignmentId is { } currentId && !own.Contains(currentId) ||
                    command.OutgoingAssignmentId is { } outgoing && !await db.CrewAssignments.AnyAsync(a => a.VesselId == vessel && a.Id == outgoing && a.PersonId != command.PersonId, ct) ||
                    command.PositionId is { } position && !await db.CrewPositions.AnyAsync(p => p.VesselId == vessel && p.Id == position, ct))
                    return new(await Fail(h, audit, 400, "linked_resource_unavailable"));
                if (plan == null) {
                    plan = new() { TenantId = actor.TenantId, Id = command.Id, VesselId = vessel, PersonId = command.PersonId };
                    db.CrewRotationPlans.Add(plan);
                } else plan.Revision = checked(plan.Revision + 1);
                plan.CurrentAssignmentId = command.CurrentAssignmentId; plan.OutgoingAssignmentId = command.OutgoingAssignmentId; plan.PositionId = command.PositionId;
                plan.PlanningReason = command.PlanningReason; plan.PlannedReliefOn = command.PlannedReliefOn; plan.ProposedFrom = command.ProposedFrom; plan.ProposedTo = command.ProposedTo;
                plan.TravelLeadDays = command.TravelLeadDays; plan.Notes = command.Notes; plan.State = CrewRotationPolicy.Draft; plan.StateReason = null;
                plan.PreparedBy = actor.Id; plan.ActorId = actor.Id; plan.SavedAt = Now(h);
                db.CrewRotationPlanRevisions.Add(plan.Snapshot(CrewRotationPolicy.Save));
                await db.SaveChangesAsync(ct);
                return new(null, plan.Id, plan.Revision, plan.Version);
            });
    }

    private static Task<IResult> RotationPlanState(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "CrewRotationCommand";
        bool Prepares(TrustedActor? a) => Writes(a, "crew.rotation.read", "crew.rotation.write", vessel);
        bool Permitted(TrustedActor? a) => Reviews(a, "crew.rotation.read", "crew.rotation.review");
        return Command<CrewPlanningStateCommand>(h, db, audit, "CrewRotationPlanState", vessel, a => Prepares(a) || Permitted(a), new { id },
            c => CrewRotationPolicy.Actions.Contains(c.Action) && CompetencePoolEndpoints.ReasonGiven(c.Action, c.Reason),
            async (actor, command) => {
                var ct = h.RequestAborted; var review = CrewRotationPolicy.Reviewer(command.Action);
                if (!(review ? Permitted(actor) : Prepares(actor))) return new(await Fail(h, audit, 403, "permission_denied"));
                if (review && !CertificateRenewalEndpoints.Human(h, actor)) return new(await Fail(h, audit, 403, "human_actor_required"));
                var plan = await db.CrewRotationPlans.SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == id, ct);
                if (plan == null) return new(await Fail(h, audit, 404, "resource_not_found"));
                if (plan.Version != command.ExpectedVersion) return new(await Fail(h, audit, 409, "version_conflict"));
                if (CrewRotationPolicy.Next(plan.State, command.Action) is not { } next) return new(await Fail(h, audit, 409, "invalid_transition"));
                if (command.Action == "SUBMIT" && Missing(plan).Length > 0) return new(await Fail(h, audit, 400, "required_fields_missing"));
                if (review && await RotationNotIndependent(db, plan, actor.Id, ct)) return new(await Fail(h, audit, 403, "separation_of_duties"));
                plan.Revision = checked(plan.Revision + 1); plan.State = next; plan.StateReason = command.Reason; plan.ActorId = actor.Id; plan.SavedAt = Now(h);
                // A correction or a cancellation ends the approval; the history keeps what it was given for.
                plan.ApprovedRevision = null; plan.ApprovalValidUntil = null;
                db.CrewRotationPlanRevisions.Add(plan.Snapshot(command.Action));
                await db.SaveChangesAsync(ct);
                return new(null, plan.Id, plan.Revision, plan.Version);
            });
    }

    // ---- ocimf-crew-matrix (53.01 paragraph:1998-2060): declared facts only; no threshold, no month conversion, no review result ----
    private static async Task<IResult> Ocimf(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        const string audit = "OcimfMatrixRead"; var ct = h.RequestAborted; var actor = Actor(h);
        if (await Denied(h, db, audit, vessel, CompetenceRead(actor)) is { } denied) return denied;
        var q = h.Request.Query; var date = DateOnly.FromDateTime(Now(h).UtcDateTime);
        if (q.Any(k => k.Key != "date" || k.Value.Count != 1) || q.ContainsKey("date") && !DateOnly.TryParseExact(q["date"], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return await Fail(h, audit, 400, "invalid_query");
        // Days that have not happened are not declared service.
        if (date > DateOnly.FromDateTime(Now(h).UtcDateTime)) return await Fail(h, audit, 400, "invalid_query");
        var crew = await Members(h, db, actor!, vessel, new(date, date), ct);
        var name = await db.Vessels.AsNoTracking().Where(v => v.Id == vessel).Select(v => v.Name).SingleAsync(ct);
        var people = crew.Assignments.Select(a => a.PersonId).Distinct().ToArray(); var assignmentIds = crew.Assignments.Select(a => a.Id).ToArray();
        var visible = actor!.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
        // A draft or planned declaration is not service. Only statuses the tenant assignment policy calls effective count.
        var effective = h.RequestServices.GetRequiredService<CrewAssignmentPolicy>().EffectiveStatuses;
        var service = (await db.CrewAssignments.AsNoTracking().Where(a => people.Contains(a.PersonId) && visible.Contains(a.VesselId) && effective.Contains(a.Status))
            .Select(a => new { a.PersonId, a.VesselId, a.From, a.To }).ToArrayAsync(ct)).ToLookup(a => a.PersonId);
        var certificatesAllowed = CredentialEndpoints.Permitted(actor, vessel, false);
        // STCW-01: the documents of the person, the same on every assignment.
        var credentials = certificatesAllowed ? await db.PersonCredentials.AsNoTracking().Where(c => people.Contains(c.PersonId) && PersonCredentialFacts.Evidence.Contains(c.State))
            .OrderBy(c => c.Id).Take(1000).ToArrayAsync(ct) : [];
        var credentialCatalog = await PersonCredentialFacts.CatalogAsync(db, credentials, ct);
        var credentialAuthorized = await PersonCredentialFacts.AuthorizedAsync(db, h.RequestServices.GetRequiredService<FederationSettings>(), credentials, Now(h), ct);
        var certificates = new List<(Guid Assignment, OcimfCertificateDto Dto)>();
        foreach (var member in crew.Assignments)
            foreach (var c in credentials.Where(x => x.PersonId == member.PersonId))
                certificates.Add((member.Id, new(c.TypeCode, c.StcwReference, null, c.ExpiryDate, CrewEligibilityPolicy.CredentialStatus(PersonCredentialFacts.Fact(c, credentialCatalog, credentialAuthorized), date))));
        var byAssignment = certificates.ToLookup(c => c.Assignment, c => c.Dto);
        // Declared experience comes from the protected profile under its own field policy; a denied field is withheld, not zero.
        var profilePolicy = h.RequestServices.GetRequiredService<CrewProfilePolicy>(); var protection = h.RequestServices.GetRequiredService<CrewProfileProtection>();
        CrewPersonalField[] fields = [CrewPersonalField.SeaServiceMonths, CrewPersonalField.TankerExperienceMonths, CrewPersonalField.CompanyExperienceMonths];
        var experienceAllowed = CrewProfileEndpoints.Permitted(actor, vessel, false) && fields.All(f => profilePolicy.Rule(f, profilePolicy.ImportPurpose, actor.Permissions, false) != null);
        var profiles = experienceAllowed ? (await db.CrewPersonalProfiles.AsNoTracking().Where(p => people.Contains(p.PersonId)).ToArrayAsync(ct)).ToDictionary(p => p.PersonId) : new();
        (string State, string?[] Values) Experience(Guid person)
        {
            if (!experienceAllowed) return ("WITHHELD", new string?[3]);
            if (!profiles.TryGetValue(person, out var profile)) return ("NOT_RECORDED", new string?[3]);
            try { return ("DECLARED_UNVERIFIED", fields.Select(f => protection.Decrypt(db.TenantId, person, f, profile.Ciphertext(f))).ToArray()); }
            catch (CryptographicException) { return ("UNAVAILABLE", new string?[3]); }
        }
        var rows = crew.Members.Select(m => {
            var (state, values) = Experience(m.PersonId);
            return new OcimfMatrixRow(m, DeclaredServicePolicy.Days(service[m.PersonId].Where(s => s.VesselId == vessel).Select(s => (s.From, s.To)), date),
                DeclaredServicePolicy.Days(service[m.PersonId].Select(s => (s.From, s.To)), date), state, values[0], values[1], values[2],
                certificatesAllowed ? "DECLARED" : "WITHHELD", byAssignment[m.AssignmentId].ToArray());
        }).ToArray();
        // Protected profile fields were read: record whose, the same way as the profile screen does.
        foreach (var person in profiles.Keys) await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "CrewProfileRead", "Success", resourceId: person);
        await Audit(h, audit, "Success", vessel);
        return Results.Ok(new OcimfMatrixView(vessel, name, date, rows, crew.Truncated || credentials.Length == 1000, "NOT_CONFIGURED",
            ["NATIONALITY", "COC_COUNTRY", "COC_CLASS", "RANK_EXPERIENCE", "VESSEL_TYPE_EXPERIENCE", "ENGLISH_PROFICIENCY", "RULE_RESULT", "REVIEWER", "REVIEW_STATE"],
            ["NO_UNIVERSAL_OCIMF_THRESHOLD", "DECLARED_ASSIGNMENT_DAYS_ARE_NOT_VERIFIED_SEA_SERVICE", "DAYS_ARE_NOT_CONVERTED_TO_MONTHS", "UNKNOWN_IS_NOT_ZERO"]));
    }
}
