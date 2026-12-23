using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Server implementation of ICrewEligibilityEvaluator. Reads only tenant/vessel-scoped
// rows through the query-filtered context; never IgnoreQueryFilters, never writes.
public sealed class CrewEligibilityEvaluator(PoseidonDbContext db, FederationSettings settings, CrewAssignmentPolicy declarations,
    ICrewWorkRestSource workRest, TimeProvider time) : ICrewEligibilityEvaluator
{
    private const int MaxMembers = 500;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static bool CanEvaluate(TrustedActor? a) => a != null && a.CanRead && a.Permissions.Contains("crew.read") &&
        (a.Permissions.Contains("crew.eligibility.read") || a.Permissions.Contains("crew.safe_manning.read"));

    private static CrewEligibilityResult Withheld(Guid assignment, string code) =>
        new(assignment, null, CrewEligibilityStates.ReviewRequired, [new(code, "ACCESS", CrewEligibilityStates.ReviewRequired)], [], CrewEligibilityPolicy.Qualifications);

    private async Task<bool> InScope(TrustedActor actor, Guid vessel, CancellationToken ct) =>
        CanEvaluate(actor) && db.TenantId == actor.TenantId && await actor.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel, ct);

    public async Task<CrewEligibilityResult> EvaluateAssignmentAsync(TrustedActor actor, Guid vesselId, Guid assignmentId, CrewEligibilityWindow window, CancellationToken ct)
    {
        if (!await InScope(actor, vesselId, ct)) return Withheld(assignmentId, "PROTECTED_CREW_SOURCE_ACCESS_REQUIRED");
        var assignment = await db.CrewAssignments.AsNoTracking().SingleOrDefaultAsync(a => a.VesselId == vesselId && a.Id == assignmentId, ct);
        if (assignment == null) return Withheld(assignmentId, "PROTECTED_CREW_SOURCE_ACCESS_REQUIRED");
        return await CoreAsync(assignment, window, time.GetUtcNow(), ct);
    }

    public async Task<SafeManningEvaluation> EvaluateVesselAsync(TrustedActor actor, Guid vesselId, CrewEligibilityWindow window, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        SafeManningEvaluation Result(string state, CrewEligibilityReason[] reasons, string msmd, Guid? msmdId, long? msmdRevision, ManningRoleCoverage[] roles, CrewEligibilityResult[] members) {
            var hash = RegisterStorage.Hash(JsonSerializer.Serialize(new { vesselId, state, reasons, msmd, msmdId, msmdRevision, roles,
                members = members.Select(m => new { m.AssignmentId, m.PositionId, m.State, m.Reasons }), window }, Json));
            return new(vesselId, state, reasons, msmd, msmdId, msmdRevision, roles, members, window, now, hash, SafeManningPolicy.Qualifications);
        }
        if (!await InScope(actor, vesselId, ct))
            return Result(CrewEligibilityStates.ReviewRequired, [new("PROTECTED_CREW_SOURCE_ACCESS_REQUIRED", "ACCESS", CrewEligibilityStates.ReviewRequired)], "ACCESS_REQUIRED", null, null, [], []);
        if (!window.Valid)
            return Result(CrewEligibilityStates.ReviewRequired, [new("EVALUATION_WINDOW_INVALID", "ASSIGNMENT", CrewEligibilityStates.ReviewRequired)], "NOT_EVALUATED", null, null, [], []);
        var assignments = await db.CrewAssignments.AsNoTracking().Where(a => a.VesselId == vesselId &&
                (a.From == null || a.From <= window.To) && (a.To == null || a.To > window.From))
            .OrderBy(a => a.Id).Take(MaxMembers + 1).ToArrayAsync(ct);
        if (assignments.Length > MaxMembers)
            return Result(CrewEligibilityStates.ReviewRequired, [new("CREW_PROJECTION_LIMIT_EXCEEDED", "CREW", CrewEligibilityStates.ReviewRequired)], "NOT_EVALUATED", null, null, [], []);
        var members = new List<CrewEligibilityResult>();
        foreach (var assignment in assignments) members.Add(await CoreAsync(assignment, window, now, ct));
        var msmd = await Msmd(actor, vesselId, window, now, ct);
        var (state, reasons, roles) = SafeManningPolicy.Evaluate(msmd.State, msmd.Roles, members.ToArray());
        return Result(state, reasons, msmd.State, msmd.Id, msmd.Revision, roles, members.ToArray());
    }

    // Caller has already authorized vessel scope and the owning read permission.
    internal async Task<CrewEligibilityResult> CoreAsync(CrewAssignment assignment, CrewEligibilityWindow window, DateTimeOffset now, CancellationToken ct)
    {
        var vessel = assignment.VesselId;
        var date = declarations.ReferenceDate(now) ?? DateOnly.FromDateTime(now.UtcDateTime);
        var presence = CrewRosterPresencePolicy.Evaluate(assignment.Status, assignment.Provenance, assignment.From, assignment.To, assignment.SourceObservedAt,
            date, now, declarations.Configured,
            assignment.AssignmentPolicyVersion == declarations.Version && assignment.AssignmentPolicyFingerprint == declarations.Fingerprint(),
            declarations.EffectiveStatuses, declarations.PlannedStatuses, declarations.Provenances, declarations.RequireSourceObservation);
        var requirements = assignment.PositionId is { } position
            ? await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == vessel && r.PositionId == position && r.Status == "ACTIVE" &&
                // A requirement counts when its period touches the dates; without dates it always counts.
                (r.EffectiveFrom == null || r.EffectiveFrom <= window.To) && (r.EffectiveTo == null || r.EffectiveTo >= window.From))
                .OrderBy(r => r.Id).Take(201).ToArrayAsync(ct) : [];
        // Retired, weakened or narrowed by one person: the earlier requirement still counts next to the new one.
        var earlier = assignment.PositionId is { } held ? (await ReadinessEasing.Requirements(db, vessel, ct)).Where(r => r.Before.PositionId == held && (r.Before.EffectiveFrom == null || r.Before.EffectiveFrom <= window.To) &&
            (r.Before.EffectiveTo == null || r.Before.EffectiveTo >= window.From)).ToArray() : [];
        // STCW-01: documents belong to the person (53.01 §11); every assignment of that person reads the same records.
        var credentials = await PersonCredentialFacts.ReadAsync(db, assignment.PersonId, ct);
        var records = await db.CrewCompetenceRecords.AsNoTracking().Where(r => r.VesselId == vessel && r.AssignmentId == assignment.Id)
            .OrderBy(r => r.Id).Take(201).ToArrayAsync(ct);
        var recordIds = records.Select(r => r.Id).ToArray();
        var signOffs = (await db.CrewCompetenceSignOffs.AsNoTracking().Where(s => s.VesselId == vessel && recordIds.Contains(s.RecordId)).ToArrayAsync(ct))
            .GroupBy(s => s.RecordId).ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Sequence).First());
        // NP-02 safety QA8, finding 1: a credential verification or a competence sign-off counts only when the verifier and every declarer or recorder are distinct
        // persons resolved by approved links (PersonAccounts.Counter, the reader form of the step), and the verifier is not the crew member it is about; an unattributed
        // declaration or an unlinked account is UNKNOWN and never counts. A negative statement asks more of the reader and stays current as before.
        // STCW-01 merge (UAT 23.12): person credentials are read as facts (PersonCredentialFacts). QA8 applies to them as well: a Verified document counts only while
        // its latest verifier and every declarer of the record (each revision writer, the creator and the submitter) are distinct persons resolved by approved links
        // and the verifier is not the holder; otherwise the verification is not current. Account ids of person credentials are text; one that is no id is unattributed.
        static Guid? Account(string? id) => Guid.TryParse(id, out var g) ? g : null;
        var verifiedIds = credentials.Where(c => c.AssertionCurrent).Select(c => c.Id).ToArray();
        var verifiers = (await db.PersonCredentialVerifications.AsNoTracking().Where(v => verifiedIds.Contains(v.CredentialId)).Select(v => new { v.CredentialId, v.Sequence, v.ActorId }).ToArrayAsync(ct))
            .GroupBy(v => v.CredentialId).ToDictionary(g => g.Key, g => Account(g.OrderByDescending(v => v.Sequence).First().ActorId));
        var credentialDeclarers = (await db.PersonCredentialRevisions.AsNoTracking().Where(r => verifiedIds.Contains(r.CredentialId) && r.Action != "Verify")
                .Select(r => new { r.CredentialId, Actor = r.ActorId }).ToArrayAsync(ct))
            .Concat((await db.PersonCredentials.AsNoTracking().Where(c => verifiedIds.Contains(c.Id)).Select(c => new { c.Id, c.CreatedBy, c.SubmittedBy }).ToArrayAsync(ct))
                .SelectMany(c => new[] { new { CredentialId = c.Id, Actor = c.CreatedBy }, new { CredentialId = c.Id, Actor = c.SubmittedBy ?? c.CreatedBy } }))
            .ToLookup(r => r.CredentialId, r => Account(r.Actor));
        var recorders = (await CrewComplianceEndpoints.Recorders(db, recordIds, ct)).ToLookup(r => r.Record, r => (Guid?)r.Actor);
        Guid[] deciders = [.. signOffs.Values.Select(s => s.ActorId), .. verifiers.Values.OfType<Guid>()];
        var counts = await PersonAccounts.Counter(db, [.. deciders.Select(d => (Guid?)d), .. credentialDeclarers.SelectMany(g => g), .. records.Select(r => (Guid?)r.ActorId), .. recorders.SelectMany(g => g)], ct);
        var persons = await PersonAccounts.PersonsOf(db, deciders, ct);
        bool Counts(Guid decider, Guid subject, IEnumerable<Guid?> involved) => counts(decider, involved) && !persons[decider].Contains(subject);
        credentials = [.. credentials.Select(c => !c.AssertionCurrent || verifiers.GetValueOrDefault(c.Id) is { } verifier && Counts(verifier, assignment.PersonId, credentialDeclarers[c.Id])
            ? c : c with { AssertionCurrent = false })];
        var rest = await workRest.ReadAsync(vessel, assignment.Id, window, ct);
        var vesselType = await VesselTypes(vessel, ct);
        var inputs = new CrewEligibilityInputs(assignment.Id, assignment.PositionId, presence.State, window, assignment.From, assignment.To,
            requirements.Length > 200 ? [] : [.. requirements.Select(r => new CrewRequirementFact(r.Id, r.RequirementType, r.Reference, r.Mandatory, r.ValidityMonths,
                r.VesselTypeScope, r.CargoScope, r.CompetenceLinkId, r.FamiliarizationLinkId)), .. earlier.Select(r => new CrewRequirementFact(r.Id, r.Before.RequirementType, r.Before.Reference, r.Before.Mandatory,
                r.Before.ValidityMonths, r.Before.VesselTypeScope, r.Before.CargoScope, r.Before.CompetenceLinkId, r.Before.FamiliarizationLinkId))],
            credentials.Take(100).ToArray(),
            records.Take(200).Select(r => {
                var s = signOffs.GetValueOrDefault(r.Id);
                var current = s != null && s.RecordRevision == r.Revision &&
                    CrewAuthorityResolver.StillValid(settings, r.TenantId, s.ActorId, s.AuthorityId, s.RoleId, CrewAuthorityResolver.CompetenceAssessment, vessel, now) &&
                    (s.Outcome != "CONFIRMED" || Counts(s.ActorId, r.PersonId, [r.ActorId, .. recorders[r.Id]]));
                return new CrewCompetenceFact(r.Id, r.RequirementId, r.Kind, r.CompletedOn, r.ValidUntil, s?.Outcome, current);
            }).ToArray(), rest, VesselTypeContext: vesselType.Code, KnownVesselTypes: vesselType.Known, VesselTypeIdContext: vesselType.Id);
        var result = CrewEligibilityPolicy.Evaluate(inputs);
        // One person gave the vessel another type: what applied to the earlier type counts as well.
        foreach (var type in await PendingTypes(vessel, vesselType.Code, vesselType.Id, ct)) result = CrewEligibilityPolicy.Stricter(result, CrewEligibilityPolicy.Evaluate(inputs with { VesselTypeContext = type.Code, VesselTypeIdContext = type.Id }));
        // Truncated inputs can never be complete evidence.
        if (requirements.Length > 200 || credentials.Length > 100 || records.Length > 200)
            result = result with { State = result.State == CrewEligibilityStates.NotEligible ? result.State : CrewEligibilityStates.ReviewRequired,
                Reasons = [.. result.Reasons, new("CREW_INPUT_LIMIT_EXCEEDED", "CREW", CrewEligibilityStates.ReviewRequired)] };
        return result;
    }

    // RAD-004: the vessel's own catalog type (MD-02) is the context a requirement's vessel-type scope is matched against. A scope that names a
    // catalog type by id is resolved against the tenant's catalog ids (NOT_APPLICABLE for another type); free text only applies when it equals the own code.
    // A vessel without a type keeps every type-scoped requirement unknown (VESSEL_TYPE_SCOPE_CONTEXT_UNKNOWN).
    // Read once per vessel for the evaluator's (request) lifetime: a vessel evaluation reads it once, not per assignment.
    private const int MaxVesselTypes = 1000;
    private readonly Dictionary<Guid, (string? Code, Guid? Id, Guid[] Known)> vesselTypes = [];
    private readonly Dictionary<Guid, VesselTypeBefore[]> pendingTypes = [];
    private async Task<VesselTypeBefore[]> PendingTypes(Guid vessel, string? code, Guid? id, CancellationToken ct) =>
        pendingTypes.TryGetValue(vessel, out var known) ? known : pendingTypes[vessel] = await ReadinessEasing.VesselTypes(db, vessel, code, id, ct);
    internal async Task<(string? Code, Guid? Id, Guid[] Known)> VesselTypes(Guid vessel, CancellationToken ct)
    {
        if (vesselTypes.TryGetValue(vessel, out var cached)) return cached;
        var own = await (from v in db.Vessels.AsNoTracking().Where(v => v.Id == vessel)
            join t in db.VesselTypes.AsNoTracking() on new { v.TenantId, Id = v.VesselTypeId } equals new { t.TenantId, Id = (Guid?)t.Id }
            select new { t.Code, t.Id }).SingleOrDefaultAsync(ct);
        var known = await (from v in db.Vessels.AsNoTracking().Where(v => v.Id == vessel)
            join t in db.VesselTypes.AsNoTracking() on v.TenantId equals t.TenantId
            orderby t.Id select t.Id).Take(MaxVesselTypes + 1).ToArrayAsync(ct);
        // A truncated catalog cannot prove that a scope is another known type: every differing scope stays unresolved.
        var result = (own?.Code, own?.Id, known.Length > MaxVesselTypes ? Array.Empty<Guid>() : known);
        vesselTypes[vessel] = result;
        return result;
    }

    private async Task<(string State, MsmdRoleRequirement[]? Roles, Guid? Id, long? Revision)> Msmd(TrustedActor actor, Guid vessel, CrewEligibilityWindow window, DateTimeOffset now, CancellationToken ct)
    {
        if (!OperationEquipmentCommands.Read(actor)) return ("SOURCE_ACCESS_REQUIRED", null, null, null);
        var documents = await OperationEquipmentCommands.Visible(db, actor, db.ControlEvidenceRevisions.AsNoTracking())
            .Where(r => r.VesselId == vessel && r.Kind == "Evidence" && (r.Lifecycle == "SUBMITTED" || r.Lifecycle == "COMPLETED") &&
                db.ControlEvidenceHeads.Any(h => h.VesselId == vessel && h.Kind == r.Kind && h.Id == r.Id && h.Revision == r.Revision) &&
                db.OperationEquipmentBindings.Any(b => b.VesselId == vessel && b.Id == r.Id && b.Revision == r.Revision && b.DocumentKind == "Msmd"))
            .OrderBy(r => r.Id).Take(129).ToArrayAsync(ct);
        var complete = documents.Where(r => {
            var c = JsonSerializer.Deserialize<ControlEvidenceContent>(r.ContentJson, RegulatoryQualificationEndpoints.Json)!;
            return c.Msmd != null && ComplianceInputs.Complete(c) && c.ValidFrom <= now && c.ValidUntil > now;
        }).ToArray();
        if (documents.Length > 128) return ("REFERENCES_AMBIGUOUS", null, null, null);
        if (complete.Length != 1) return (complete.Length == 0 ? "SOURCE_QUALIFIED_MSMD_REQUIRED" : "REFERENCES_AMBIGUOUS", null, null, null);
        var document = await QualifiedOwningDocumentReader.Read(db, settings, vessel, complete[0].Id, "Msmd", now, ct);
        if (document == null) return ("NOT_SOURCE_QUALIFIED", null, null, null);
        var windowEnd = new DateTimeOffset(window.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        if (document.Value.Until <= windowEnd) return ("DOES_NOT_COVER_WINDOW", null, document.Value.Row.Id, document.Value.Row.Revision);
        return (SafeManningPolicy.MsmdCurrent, document.Value.Content.Msmd!.Roles, document.Value.Row.Id, document.Value.Row.Revision);
    }
}
