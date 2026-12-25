using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string PermitNo, [property: JsonRequired] PermitContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitUpdateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] PermitContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Action, string? Reason, PermitHandback? Handback);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
// AssetId: optional exact equipment register reference of a new point (ADD only; N21/N28).
public sealed record PermitIsolationCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid PointId, [property: JsonRequired] string Action, string? Description, string? Method,
    Guid? AssetId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitGasCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid Id, [property: JsonRequired] DateTimeOffset MeasuredAt, [property: JsonRequired] string Location,
    decimal? O2, decimal? Lel, decimal? H2s, decimal? Co, [property: JsonRequired] string Device, DateOnly? CalibrationDueOn);


public sealed record PermitPersonDto(Guid ActorId, string Role, string[] AccountRoles, bool IsYou);
public sealed record PermitRiskDto(Guid Id, string AssessmentNo, string? Title, string State, long? PinnedRevision, string Currency);
// CapturedOffline (OFF-05): the point was added from an offline capture; it is a record, never verification evidence.
public sealed record PermitIsolationDto(Guid Id, string Description, string Method, string State, bool AppliedByYou, DateTimeOffset? AppliedAt, bool VerifiedByYou, DateTimeOffset? VerifiedAt,
    DateTimeOffset? RemovedAt, string[] Actions, PermitEquipmentDto? Asset, bool CapturedOffline);
// An equipment register reference (technical.Assets of the vessel). Code and name only for a reader with equipment.read; Available false when the asset is gone.
public sealed record PermitEquipmentDto(Guid Id, string? Code, string? Name, string? Level, bool Available);
// CapturedOffline (OFF-05): measured and captured without a connection, "captured offline, not verified"; never read by the gate.
public sealed record PermitGasReadingDto(Guid Id, DateTimeOffset MeasuredAt, string Location, decimal? O2, decimal? Lel, decimal? H2s, decimal? Co, string Device, DateOnly? CalibrationDueOn,
    string Result, string ResultWhenRecorded, bool MeasuredByYou, DateTimeOffset RecordedAt, bool CapturedOffline);
public sealed record PermitEventDto(long Revision, string Action, string State, string? Reason, bool ActorIsYou, DateTimeOffset RecordedAt);
public sealed record PermitSimopsConflictDto(Guid PermitId, string PermitNo, string? WorkType, string State, DateTimeOffset PlannedFrom, DateTimeOffset PlannedTo, string? Location, string[] Matches);
// The overlapping permits of the same vessel and the hash of that set; Reviewed = an APPROVED SIMOPS review covers exactly this set, Stale = an approved
// review covers another set. Review is the live review record of this permit (null without one), History the withdrawn ones; CanCreate = the reader may open one.
public sealed record PermitSimopsDto(PermitSimopsConflictDto[] Conflicts, string Hash, bool Reviewed, bool Stale, SimopsReviewDto? Review, SimopsReviewDto[] History, bool CanCreate);
public sealed record PermitGasLimitsDto(decimal O2Min, decimal O2Max, decimal LelMax, decimal H2sMax, decimal CoMax, int RetestMinutes, long RuleRevision);
// Gate: every prerequisite of the approval with its state; Actions: the steps this reader may take now (the gate is checked again when one is sent).
public sealed record PermitDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string PermitNo, long Revision, uint Version, string State, string Stage, string Authorization,
    string[] AuthorizationReasons, bool Expired, PermitContent Content, string Hash, PermitPersonDto[] Team, PermitRiskDto? Risk, PermitIsolationDto[] Isolations, PermitGasReadingDto[] GasReadings,
    PermitGasLimitsDto? GasLimits, PermitCheck[] Gate, PermitSimopsDto Simops, string[] Missing, PermitHandback? Handback, bool SubmittedByYou, bool ApprovedByYou, bool HandbackByYou, PermitEventDto[] Events,
    bool CanEdit, bool CanIsolate, bool CanVerifyIsolation, bool CanRecordGas, string[] Actions, string Provenance, DateTimeOffset SavedAt, DateTimeOffset EvaluatedAt, string SourceVersion,
    PermitEquipmentDto[] Equipment);
public sealed record PermitListItemDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string PermitNo, string? Title, string? WorkType, string? Location,
    DateTimeOffset? PlannedFrom, DateTimeOffset? PlannedTo, string State, string Stage, string Authorization, bool Expired, DateTimeOffset SavedAt, int SimopsConflicts, string SimopsState,
    bool CanEdit, bool CanCancel);
public sealed record PermitVesselDto(Guid Id, string Code, string Name, bool CanWrite, string Status);
public sealed record PermitWorkTypeDto(string Code, string Label);
public sealed record PermitPageDto(PermitListItemDto[] Items, int Offset, int Limit, bool HasMore, string[] Stages, PermitWorkTypeDto[] WorkTypes, PermitVesselDto[] Vessels, string[] Coverage, DateTimeOffset EvaluatedAt);
public sealed record PermitRiskControlDto(Guid Id, string Description, bool Required);
public sealed record PermitRiskHazardDto(Guid Id, string Description, PermitRiskControlDto[] Controls);
public sealed record PermitRiskOptionDto(Guid Id, string AssessmentNo, string? Title, string State, PermitRiskHazardDto[] Hazards);
// Equipment: the equipment register of the vessel for a reader with equipment.read (empty otherwise; EquipmentReadable says which). SIMOPS rights of the reader.
public sealed record PermitOptionsDto(Guid VesselId, bool CanWrite, bool CanApprove, bool CanVerifyIsolation, bool CanRecordGas, bool CanClose, string WorkTypeRule, PermitWorkTypeDto[] WorkTypes,
    PermitRiskOptionDto[] RiskAssessments, SafetyPersonDto[] People, PermitGasLimitsDto? GasLimits, string SourceVersion, PermitEquipmentDto[] Equipment, bool EquipmentReadable,
    string[] SimopsRights, string OfflineDraft);

// PTW register and record (50.01 Rev3 paragraphs 468-668, N19-N39, PF01-PF05). Every step is a record of a person; the product grants no legal
// permit, issues nothing by itself and never activates a permit (paragraph 20: permit families stay demo/administrative, HSE gates OPEN).
public static class PermitToWorkEndpoints
{
    private const string Read = "PermitRead", Command = "PermitCommand";
    // The register is one bounded list: the newest permits in scope, with the coverage code when more exist.
    private const int Page = 200, MaxSource = 200, MaxEquipmentOptions = 500;
    internal static bool CanRead(TrustedActor? a) => a?.CanRead == true && a.Permissions.Contains(PermitToWorkPolicy.ReadPermission);
    internal static bool CanWrite(TrustedActor? a, Guid vessel) => CanRead(a) && a!.HasWriteAttribution && a.CanEditVessel(vessel) && a.Permissions.Contains(PermitToWorkPolicy.WritePermission);
    internal static bool CanApprove(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(PermitToWorkPolicy.ApprovePermission);
    internal static bool CanVerifyIsolation(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(PermitToWorkPolicy.IsolationVerifyPermission);
    internal static bool CanRecordGas(TrustedActor? a, Guid vessel) => CanRead(a) && a!.HasWriteAttribution && a.CanEditVessel(vessel) &&
        (a.Permissions.Contains(PermitToWorkPolicy.GasRecordPermission) || a.Permissions.Contains(PermitToWorkPolicy.WritePermission));
    internal static bool CanVerifyIsolationOn(TrustedActor? a, Guid vessel) => CanVerifyIsolation(a) && a!.CanEditVessel(vessel);
    internal static bool CanReadEquipment(TrustedActor? a) => a?.Permissions.Contains("equipment.read") == true;
    internal static bool CanClose(TrustedActor? a) => CanRead(a) && a!.HasWriteAttribution && a.Permissions.Contains(PermitToWorkPolicy.ClosePermission);
    private static bool MayStep(TrustedActor? a, Guid vessel, string? step) => step switch
    {
        // SEC-HARDENING 25.12.2026 (05-safety-authz): a permit decision is a vessel edit action; a grant that only reads the vessel never decides.
        PermitToWorkPolicy.Return or PermitToWorkPolicy.Reject or PermitToWorkPolicy.Approve or PermitToWorkPolicy.Resume => CanApprove(a) && a!.CanEditVessel(vessel),
        PermitToWorkPolicy.Close => CanClose(a) && a!.CanEditVessel(vessel),
        // Anybody who may write on the vessel or decide permits may stop the work.
        PermitToWorkPolicy.Suspend => CanWrite(a, vessel) || CanApprove(a),
        null => CanWrite(a, vessel) || CanApprove(a) || CanClose(a),
        _ => CanWrite(a, vessel)
    };

    public static void MapPermitsToWork(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse/permits").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("PermitList").Produces<PermitPageDto>();
        g.MapGet("/options", (HttpContext h, PoseidonDbContext db) => Options(h, db)).WithName("PermitOptions").Produces<PermitOptionsDto>();
        g.MapGet("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("PermitRead").Produces<PermitDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<PermitCreateCommand>(h, db, "PermitCreate", Command, true, null, null,
                (a, v) => CanWrite(a, v!.Value) && CertificateRenewalEndpoints.Human(h, a), c => c.Id, c => Create(h, c), Fresh(h)))
            .WithName("PermitCreate").Accepts<PermitCreateCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        g.MapPut("/{id:guid}/draft", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<PermitUpdateCommand>(h, db, "PermitUpdate", Command, true, id, null,
                (a, v) => CanWrite(a, v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => Update(h, c), Fresh(h)))
            .WithName("PermitUpdate").Accepts<PermitUpdateCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        // The right of the exact step is checked again once the body is known, and again before the commit.
        g.MapPost("/{id:guid}/steps", (Guid id, HttpContext h, PoseidonDbContext db) =>
        {
            string? step = null;
            return RiskCommands.Run<PermitStepCommand>(h, db, "PermitStep", Command, true, id, null,
                (a, v) => MayStep(a, v!.Value, step) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => { step = c.Command.Action; return Step(c); }, Fresh(h));
        }).WithName("PermitStep").Accepts<PermitStepCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/isolations", (Guid id, HttpContext h, PoseidonDbContext db) =>
        {
            string? action = null;
            return RiskCommands.Run<PermitIsolationCommand>(h, db, "PermitIsolationRecord", Command, true, id, null,
                (a, v) => (action == null ? CanWrite(a, v!.Value) || CanVerifyIsolationOn(a, v!.Value) : action == "VERIFY" ? CanVerifyIsolationOn(a, v!.Value) : CanWrite(a, v!.Value)) && CertificateRenewalEndpoints.Human(h, a),
                _ => id, c => { action = c.Command.Action; return Isolation(c); }, Fresh(h));
        }).WithName("PermitIsolationRecord").Accepts<PermitIsolationCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        g.MapPost("/{id:guid}/gas-readings", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<PermitGasCommand>(h, db, "PermitGasRecord", Command, true, id, null,
                (a, v) => CanRecordGas(a, v!.Value) && CertificateRenewalEndpoints.Human(h, a), _ => id, c => Gas(c), Fresh(h)))
            .WithName("PermitGasRecord").Accepts<PermitGasCommand>("application/json").Produces<PermitDto>().Produces<RiskFailure>(422);
        // SIMOPS reviews have their own record and rights since UAT4: SimopsReviewEndpoints (/api/v1/hse/simops-reviews, 50.01 Rev3 paragraphs 831-838).
    }

    internal static PermitContent Content(string json) => JsonSerializer.Deserialize<PermitContent>(json, RiskCommands.Json) ?? throw new InvalidDataException("permit_content_unavailable");
    private static PermitHandback? HandbackOf(string? json) => json == null ? null : JsonSerializer.Deserialize<PermitHandback>(json, RiskCommands.Json);
    private static string Hash(WorkPermit r) => RegisterStorage.Hash(JsonSerializer.Serialize(new { r.VesselId, r.Id, r.PermitNo, content = r.ContentJson, PermitToWorkPolicy.SourceVersion }, RiskCommands.Json));
    private static Task<WorkPermit?> Tracked(PoseidonDbContext db, Guid vessel, Guid id, CancellationToken ct) => db.WorkPermits.SingleOrDefaultAsync(r => r.VesselId == vessel && r.Id == id, ct);
    private static RiskOutcome Failed(string code, string[]? missing = null) => RiskOutcome.Fail(code switch
    {
        "invalid_request" => 400, "separation_of_duties" or "permission_denied" => 403, "resource_not_found" => 404,
        "required_fields_missing" or "work_type_not_in_lookup" or "simops_scope_unknown" or "simops_no_overlap" or "permit_prerequisites_open" or "permit_handback_open" or "isolation_in_place" or "linked_resource_unavailable" or "gas_reading_time_invalid" or "permit_window_closed" or "permit_window_not_started" => 422,
        _ => 409
    }, code, missing is { Length: > 0 } ? missing : null);

    // One appended event per command: the head moves first, then its immutable event.
    private static async Task<RiskOutcome> Save<T>(RiskContext<T> c, WorkPermit r, string state, string action, string? reason)
    {
        r.Revision++; r.State = state; r.ActorId = c.Actor.Id; r.SavedAt = c.Now; r.Hash = Hash(r);
        await c.Db.SaveChangesAsync(c.Ct);
        Append(c.Db, r, action, reason);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static void Append(PoseidonDbContext db, WorkPermit r, string action, string? reason) => db.WorkPermitEvents.Add(new() { TenantId = r.TenantId, VesselId = r.VesselId, PermitId = r.Id,
        Revision = r.Revision, Action = action, State = r.State, Reason = reason, ContentJson = r.ContentJson, Hash = r.Hash, ActorId = r.ActorId, RecordedAt = r.SavedAt });

    // A stored risk link stays; a new one must be readable by the editor on this vessel. New team members must be able to open the vessel and read permits.
    private static async Task<string?> Links(HttpContext h, RiskContext<PermitCreateCommand>? create, RiskContext<PermitUpdateCommand>? update, PermitContent content, PermitContent? before)
    {
        var (db, a, vessel, ct) = create != null ? (create.Db, create.Actor, create.Vessel!.Value, create.Ct) : (update!.Db, update.Actor, update.Vessel!.Value, update.Ct);
        if (content.RiskAssessmentId is { } risk && risk != before?.RiskAssessmentId &&
            !(RiskAssessmentEndpoints.CanRead(a) && await db.RiskAssessments.AsNoTracking().AnyAsync(x => x.VesselId == vessel && x.Id == risk, ct))) return "risk_assessment";
        // A new equipment reference must be an asset of this vessel that the editor may read (N21 "Gemi/mahal/ekipman ilişki kontrolü"); a kept one stays.
        var newRefs = (content.EquipmentIds ?? []).Except(before?.EquipmentIds ?? []).ToArray();
        if (newRefs.Length > 0 && !(CanReadEquipment(a) && await db.Assets.AsNoTracking().CountAsync(x => x.VesselId == vessel && newRefs.Contains(x.Id), ct) == newRefs.Length)) return "equipment_refs";
        var added = content.Team.Select(t => t.ActorId).Except((before?.Team ?? []).Select(t => t.ActorId)).Distinct().ToArray();
        if (added.Length == 0) return null;
        var ship = await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == vessel, ct);
        var people = SafetyEventFileEndpoints.Accounts(h, a.TenantId, ship, CanRead);
        return added.All(id => people.Any(p => p.Id == id && p.CanOwn)) ? null : "team";
    }
    // An empty work type is "not chosen" (null), never a code.
    private static PermitContent Clean(PermitContent c) => c is { WorkType: { } w } && string.IsNullOrWhiteSpace(w) ? c with { WorkType = null } : c;
    // B-04 (GAP-DATA-03, AUD-06): a work type code must be in the company's approved PTW_WORK_TYPES list; with no approved list only "not chosen" is
    // stored, the field stays missing and the gate row reads UNKNOWN work_type_rule_missing.
    private static async Task<RiskOutcome?> WorkTypeRefused(PoseidonDbContext db, PermitContent content, CancellationToken ct) =>
        content.WorkType == null || Listed(await Rules(db, ct), content.WorkType) == true ? null : RiskOutcome.Fail(422, "work_type_not_in_lookup", ["work_type"]);

    private static void SetContent(WorkPermit r, PermitContent content)
    {
        r.ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json); r.RiskAssessmentId = content.RiskAssessmentId;
    }

    // Also the effect of an offline draft create replay (PermitToWorkOfflineEndpoints): same validation, links and lookups.
    internal static async Task<RiskOutcome> Create(HttpContext h, RiskContext<PermitCreateCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value; var content = Clean(cmd.Content);
        if (cmd.Id == Guid.Empty || !RiskPolicy.TextShort(cmd.PermitNo) || cmd.PermitNo.Length > 50 || !PermitToWorkPolicy.ValidDraft(content)) return RiskOutcome.Fail(400, "invalid_request");
        if (await WorkTypeRefused(c.Db, content, c.Ct) is { } refused) return refused;
        if (await Links(h, c, null, content, null) is { } field) return RiskOutcome.Fail(422, "linked_resource_unavailable", [field]);
        if (await c.Db.WorkPermits.AnyAsync(r => r.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.WorkPermits.AnyAsync(r => r.PermitNo == cmd.PermitNo, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
        var row = new WorkPermit { TenantId = c.Actor.TenantId, VesselId = vessel, Id = cmd.Id, PermitNo = cmd.PermitNo, AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), ActorId = c.Actor.Id, SavedAt = c.Now };
        SetContent(row, content); row.Hash = Hash(row); c.Db.WorkPermits.Add(row); await c.Db.SaveChangesAsync(c.Ct);
        Append(c.Db, row, "CREATE", null); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // Also the effect of a committed offline draft edit replay (expected version = the replay's base version).
    internal static async Task<RiskOutcome> Update(HttpContext h, RiskContext<PermitUpdateCommand> c)
    {
        var r = await Tracked(c.Db, c.Vessel!.Value, c.RouteId!.Value, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!PermitToWorkPolicy.Editable(r.State)) return RiskOutcome.Fail(409, "invalid_state");
        var content = Clean(c.Command.Content);
        if (!PermitToWorkPolicy.ValidDraft(content)) return RiskOutcome.Fail(400, "invalid_request");
        if (await WorkTypeRefused(c.Db, content, c.Ct) is { } refused) return refused;
        if (await Links(h, null, c, content, Content(r.ContentJson)) is { } field) return RiskOutcome.Fail(422, "linked_resource_unavailable", [field]);
        SetContent(r, content); r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id);
        // A person has now declared this content; a synthetic draft is no longer synthetic once it is edited.
        r.Provenance = "UserDeclaredUnverified";
        return await Save(c, r, r.State, "EDIT", null);
    }

    // ---- Gate inputs (read on the server, never taken from the request) ----------------------------------
    private sealed record Inputs(bool? WorkTypeListed, PermitWorkTypeDto[] WorkTypes, bool WorkTypeRule, PermitGasLimits? Limits, long? LimitsRevision, Guid? LimitsRuleId);
    private static async Task<Inputs> Rules(PoseidonDbContext db, CancellationToken ct)
    {
        var types = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.PtwWorkTypes, ct); var gas = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.PtwGasLimits, ct);
        var items = types == null ? [] : CompanyRuleEndpoints.Content(types).Items.Select(i => new PermitWorkTypeDto(i.Key, i.Text ?? i.Key)).ToArray();
        var limits = gas == null ? null : PermitToWorkPolicy.Limits(CompanyRuleEndpoints.Content(gas).Items.Select(i => (i.Area, i.Text)));
        return new(null, items, types != null, limits, limits == null ? null : gas!.Revision, limits == null ? null : gas!.Id);
    }
    private static bool? Listed(Inputs rules, string? workType) => !rules.WorkTypeRule ? null : rules.WorkTypes.Any(t => t.Code == workType);
    // APPROVED_CURRENT | NOT_APPROVED | CHANGED | UNAVAILABLE | null. After the approval the pinned revision must still be the approved one.
    private static string? RiskState(WorkPermit r, PermitContent c, IReadOnlyDictionary<Guid, (string State, long? Approved)> risks) =>
        c.RiskAssessmentId is not { } id ? null : !risks.TryGetValue(id, out var x) ? "UNAVAILABLE" : x.State != RiskPolicy.Approved || x.Approved == null ? "NOT_APPROVED"
        : r.RiskRevision != null && r.RiskRevision != x.Approved ? "CHANGED" : "APPROVED_CURRENT";
    private static async Task<Dictionary<Guid, (string State, long? Approved)>> Risks(PoseidonDbContext db, IEnumerable<(Guid Vessel, Guid? Risk)> links, CancellationToken ct)
    {
        var pairs = links.Where(l => l.Risk != null).Select(l => (l.Vessel, Risk: l.Risk!.Value)).ToHashSet();
        var ids = pairs.Select(l => l.Risk).Distinct().ToArray(); var vessels = pairs.Select(l => l.Vessel).Distinct().ToArray();
        // An assessment counts only on the vessel of the permit that links it.
        return (await db.RiskAssessments.AsNoTracking().Where(x => ids.Contains(x.Id) && vessels.Contains(x.VesselId)).Select(x => new { x.Id, x.VesselId, x.State, x.ApprovedRevision }).ToArrayAsync(ct))
            .Where(x => pairs.Contains((x.VesselId, x.Id))).ToDictionary(x => x.Id, x => (x.State, x.ApprovedRevision));
    }
    private static PermitGasValues Values(WorkPermitGasReading g) => new(g.O2, g.Lel, g.H2s, g.Co, g.CalibrationDueOn, g.MeasuredAt);
    internal sealed record Evaluated(PermitContent Content, PermitIsolationState[] Points, PermitGasValues? Latest, string? Risk, PermitCheck[] Gate, string Stage, string Authorization, string[] Reasons,
        PermitSimops Simops, bool? WorkTypeListed);
    private const int MaxSimopsCandidates = 1000;
    // Every not-ended permit of the vessels of the rows, with its live isolation points (one read each). More than the bound reads as incomplete, never as "no overlap".
    private static async Task<(ILookup<Guid, PermitSimopsCandidate> ByVessel, bool Incomplete)> SimopsCandidates(PoseidonDbContext db, Guid[] vessels, CancellationToken ct)
    {
        string[] ended = [PermitToWorkPolicy.Rejected, PermitToWorkPolicy.Closed, PermitToWorkPolicy.Cancelled];
        var heads = await db.WorkPermits.AsNoTracking().Where(o => vessels.Contains(o.VesselId) && !ended.Contains(o.State)).OrderBy(o => o.Id).Take(MaxSimopsCandidates + 1)
            .Select(o => new { o.Id, o.VesselId, o.PermitNo, o.State, o.ContentJson }).ToArrayAsync(ct);
        var incomplete = heads.Length > MaxSimopsCandidates; if (incomplete) heads = heads[..MaxSimopsCandidates];
        var ids = heads.Select(o => o.Id).ToArray();
        var live = await db.WorkPermitIsolations.AsNoTracking().Where(p => ids.Contains(p.PermitId) && p.State != PermitToWorkPolicy.Removed).Select(p => new { p.PermitId, p.Description, p.AssetId }).ToArrayAsync(ct);
        var points = live.ToLookup(p => p.PermitId, p => p.Description);
        var assets = live.Where(p => p.AssetId != null).ToLookup(p => p.PermitId, p => p.AssetId!.Value);
        PermitSimopsCandidate Candidate(Guid id, string no, string state, string json)
        {
            var x = Content(json);
            return new(id, no, x.WorkType, state, x.PlannedFrom, x.PlannedTo, x.Location, x.Equipment, [.. points[id]], x.EquipmentIds, [.. assets[id].Distinct()]);
        }
        return (heads.ToLookup(o => o.VesselId, o => Candidate(o.Id, o.PermitNo, o.State, o.ContentJson)), incomplete);
    }
    // Stage, gate and effective authorization of many permits with one read per source.
    internal static async Task<Dictionary<Guid, Evaluated>> Evaluate(PoseidonDbContext db, WorkPermit[] rows, DateTimeOffset now, Guid? decider, CancellationToken ct) =>
        await Evaluate(db, rows, await Rules(db, ct), now, decider, ct);
    private static async Task<Dictionary<Guid, Evaluated>> Evaluate(PoseidonDbContext db, WorkPermit[] rows, Inputs rules, DateTimeOffset now, Guid? decider, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray();
        var rowPoints = await db.WorkPermitIsolations.AsNoTracking().Where(p => ids.Contains(p.PermitId)).Select(p => new { p.PermitId, p.Id, p.State, p.AppliedBy, p.Description, p.AssetId }).ToArrayAsync(ct);
        var points = rowPoints.ToLookup(p => p.PermitId, p => new PermitIsolationState(p.Id, p.State, p.AppliedBy));
        var ownPoints = rowPoints.Where(p => p.State != PermitToWorkPolicy.Removed).ToLookup(p => p.PermitId, p => p.Description);
        var ownAssets = rowPoints.Where(p => p.State != PermitToWorkPolicy.Removed && p.AssetId != null).ToLookup(p => p.PermitId, p => p.AssetId!.Value);
        // The SIMOPS credit of a permit: the membership hash of its APPROVED review record (at most one live review per permit). The UAT3 column no longer counts.
        var approved = (await db.SimopsReviews.AsNoTracking().Where(x => ids.Contains(x.PermitId) && x.State == SimopsReviewPolicy.Approved).Select(x => new { x.PermitId, x.VesselId, x.MembershipHash }).ToArrayAsync(ct))
            .Where(x => rows.Any(r => r.Id == x.PermitId && r.VesselId == x.VesselId)).ToDictionary(x => x.PermitId, x => x.MembershipHash);
        // OFF-05: an offline-captured reading is "captured offline, not verified" and never evidence of an acceptable atmosphere;
        // EVERY offline reading not older than the latest online reading (EXISTS per permit) is read, so one OUTSIDE among them
        // keeps the gate blocked even after a later in-limits offline reading (PermitToWorkOfflineRules.GasEvidence, QA OFF-05 #1).
        var readings = (await db.WorkPermitGasReadings.AsNoTracking().Where(g => ids.Contains(g.PermitId) && !g.CapturedOffline).GroupBy(g => g.PermitId)
            .Select(g => g.OrderByDescending(x => x.MeasuredAt).ThenByDescending(x => x.RecordedAt).First()).ToArrayAsync(ct)).ToDictionary(g => g.PermitId);
        var offlineReadings = (await db.WorkPermitGasReadings.AsNoTracking().Where(g => ids.Contains(g.PermitId) && g.CapturedOffline &&
                !db.WorkPermitGasReadings.Any(n => n.PermitId == g.PermitId && !n.CapturedOffline && n.MeasuredAt > g.MeasuredAt)).ToArrayAsync(ct))
            .ToLookup(g => g.PermitId, Values);
        var contents = rows.ToDictionary(r => r.Id, r => Content(r.ContentJson));
        var risks = await Risks(db, rows.Select(r => (r.VesselId, contents[r.Id].RiskAssessmentId)), ct);
        var (candidates, incomplete) = rows.Length == 0 ? (Array.Empty<PermitSimopsCandidate>().ToLookup(_ => Guid.Empty), false) : await SimopsCandidates(db, [.. rows.Select(r => r.VesselId).Distinct()], ct);
        var result = new Dictionary<Guid, Evaluated>();
        foreach (var r in rows)
        {
            var c = contents[r.Id]; var p = points[r.Id].ToArray(); var latest = PermitToWorkOfflineRules.GasEvidence(rules.Limits, readings.TryGetValue(r.Id, out var g) ? Values(g) : null,
                offlineReadings[r.Id]); var risk = RiskState(r, c, risks);
            var conflicts = PermitToWorkPolicy.SimopsConflicts(r.Id, c, ownPoints[r.Id], candidates[r.VesselId], ownAssets[r.Id]);
            var simops = new PermitSimops(conflicts, PermitToWorkPolicy.SimopsHash(c, conflicts), approved.GetValueOrDefault(r.Id), incomplete);
            var listed = Listed(rules, c.WorkType);
            var gate = PermitToWorkPolicy.Gate(c, listed, risk, p, rules.Limits, latest, now, decider, RiskCommands.AuthorIds(r.AuthorsJson), simops);
            var stage = PermitToWorkPolicy.Stage(r.State, c, p, PermitToWorkPolicy.GasCheck(c, rules.Limits, latest, now));
            var (auth, reasons) = PermitToWorkPolicy.Authorization(r.State, c, now, gate);
            result[r.Id] = new(c, p, latest, risk, gate, stage, auth, reasons, simops, listed);
        }
        return result;
    }

    // ---- Steps -------------------------------------------------------------------------------------
    private static async Task<RiskOutcome> Step(RiskContext<PermitStepCommand> c)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (!PermitToWorkPolicy.Steps.Contains(cmd.Action) || (PermitToWorkPolicy.NeedsReason(cmd.Action) ? !RiskPolicy.Reason(cmd.Reason) : cmd.Reason != null && !RiskPolicy.TextLong(cmd.Reason)) ||
            (cmd.Action == PermitToWorkPolicy.Handback ? !PermitToWorkPolicy.ValidHandback(cmd.Handback) : cmd.Handback != null)) return RiskOutcome.Fail(400, "invalid_request");
        if (!MayStep(c.Actor, vessel, cmd.Action)) return RiskOutcome.Fail(403, "permission_denied");
        var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != cmd.ExpectedVersion || r.Hash != cmd.ContentHash) return RiskOutcome.Fail(409, "version_conflict");
        var content = Content(r.ContentJson);
        var t = PermitToWorkPolicy.Next(r.State, cmd.Action, r.EverActive, content, c.Now); if (t.ToState == null) return Failed(t.Failure!, t.Missing);
        // A stored work type that is not (or no longer) in the approved list is not a filled field (B-04).
        if (cmd.Action == PermitToWorkPolicy.Submit && PermitToWorkPolicy.SubmitMissing(content, Listed(await Rules(c.Db, c.Ct), content.WorkType)) is { Length: > 0 } gaps) return Failed("required_fields_missing", gaps);
        var authors = RiskCommands.AuthorIds(r.AuthorsJson);
        if (PermitToWorkPolicy.DecisionSteps.Contains(cmd.Action) && PermitToWorkPolicy.IndependenceCheck(c.Actor.Id, authors, content).State != "OK") return RiskOutcome.Fail(403, "separation_of_duties");
        if (cmd.Action is PermitToWorkPolicy.Approve or PermitToWorkPolicy.Resume or PermitToWorkPolicy.Activate)
        {
            var rules = await Rules(c.Db, c.Ct); var e = (await Evaluate(c.Db, [r], rules, c.Now, cmd.Action == PermitToWorkPolicy.Activate ? null : c.Actor.Id, c.Ct))[r.Id];
            if (!PermitToWorkPolicy.Open(e.Gate)) return Failed("permit_prerequisites_open", PermitToWorkPolicy.Blockers(e.Gate));
            if (cmd.Action == PermitToWorkPolicy.Approve)
            {
                r.ApprovedBy = c.Actor.Id;
                r.RiskRevision = await c.Db.RiskAssessments.AsNoTracking().Where(x => x.VesselId == vessel && x.Id == content.RiskAssessmentId).Select(x => x.ApprovedRevision).SingleAsync(c.Ct);
            }
            if (cmd.Action == PermitToWorkPolicy.Activate) r.EverActive = true;
        }
        if (cmd.Action == PermitToWorkPolicy.Submit) { r.SubmittedBy = c.Actor.Id; r.AuthorsJson = RiskCommands.WithAuthor(r.AuthorsJson, c.Actor.Id); }
        if (cmd.Action == PermitToWorkPolicy.Handback) { r.HandbackJson = JsonSerializer.Serialize(cmd.Handback, RiskCommands.Json); r.HandbackBy = c.Actor.Id; }
        if (cmd.Action == PermitToWorkPolicy.Close)
        {
            // Closing removes no isolation and hands nothing back by itself (N28, N39): both are recorded before, by other people.
            if (r.HandbackBy == c.Actor.Id) return RiskOutcome.Fail(403, "separation_of_duties");
            if (PermitToWorkPolicy.HandbackOpen(HandbackOf(r.HandbackJson)) is { Length: > 0 } open) return Failed("permit_handback_open", open);
            if (await c.Db.WorkPermitIsolations.AnyAsync(p => p.PermitId == r.Id && (p.State == PermitToWorkPolicy.Applied || p.State == PermitToWorkPolicy.Verified), c.Ct)) return Failed("isolation_in_place");
        }
        return await Save(c, r, t.ToState, cmd.Action, cmd.Reason);
    }

    // capturedOffline (OFF-05 replay): only ADD of a PLANNED point; APPLY/VERIFY/REMOVE stay online human records.
    internal static async Task<RiskOutcome> Isolation(RiskContext<PermitIsolationCommand> c, bool capturedOffline = false)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (capturedOffline && cmd.Action != "ADD") return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.PointId == Guid.Empty || !PermitToWorkPolicy.IsolationActions.Contains(cmd.Action) ||
            (cmd.Action == "ADD" ? !RiskPolicy.TextShort(cmd.Description) || !RiskPolicy.TextShort(cmd.Method) || cmd.AssetId == Guid.Empty : cmd.Description != null || cmd.Method != null || cmd.AssetId != null)) return RiskOutcome.Fail(400, "invalid_request");
        if (!(cmd.Action == "VERIFY" ? CanVerifyIsolationOn(c.Actor, vessel) : CanWrite(c.Actor, vessel))) return RiskOutcome.Fail(403, "permission_denied");
        var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        var point = await c.Db.WorkPermitIsolations.SingleOrDefaultAsync(p => p.Id == cmd.PointId, c.Ct);
        if (point != null && point.PermitId != r.Id) return RiskOutcome.Fail(404, "resource_not_found");
        if (PermitToWorkPolicy.IsolationFailure(r.State, point?.State, cmd.Action, c.Actor.Id, point?.AppliedBy) is { } failure) return Failed(failure);
        if (cmd.Action == "ADD" && await c.Db.WorkPermitIsolations.CountAsync(p => p.PermitId == r.Id, c.Ct) >= PermitToWorkPolicy.MaxIsolations) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.AssetId is { } asset && !(CanReadEquipment(c.Actor) && await c.Db.Assets.AsNoTracking().AnyAsync(x => x.VesselId == vessel && x.Id == asset, c.Ct)))
            return RiskOutcome.Fail(422, "linked_resource_unavailable", ["isolation_asset"]);
        switch (cmd.Action)
        {
            case "ADD": c.Db.WorkPermitIsolations.Add(new() { TenantId = r.TenantId, VesselId = vessel, PermitId = r.Id, Id = cmd.PointId, Description = cmd.Description!, Method = cmd.Method!, AssetId = cmd.AssetId, AddedBy = c.Actor.Id,
                CapturedOffline = capturedOffline }); break;
            case "APPLY": point!.State = PermitToWorkPolicy.Applied; point.AppliedBy = c.Actor.Id; point.AppliedAt = c.Now; break;
            case "VERIFY": point!.State = PermitToWorkPolicy.Verified; point.VerifiedBy = c.Actor.Id; point.VerifiedAt = c.Now; break;
            default: point!.State = PermitToWorkPolicy.Removed; point.RemovedBy = c.Actor.Id; point.RemovedAt = c.Now; break;
        }
        return await Save(c, r, r.State, "ISOLATION_" + cmd.Action, null);
    }

    // capturedAt (OFF-05 replay): the measurement time is judged against the claimed capture time (inside an issued lease
    // window) and the reading is stored as captured offline, not verified; it never becomes gate evidence.
    internal static async Task<RiskOutcome> Gas(RiskContext<PermitGasCommand> c, DateTimeOffset? capturedAt = null)
    {
        var cmd = c.Command; var vessel = c.Vessel!.Value;
        if (cmd.Id == Guid.Empty || !RiskPolicy.TextShort(cmd.Location) || !RiskPolicy.TextShort(cmd.Device) || !PermitToWorkPolicy.ValidReading(cmd.O2, cmd.Lel, cmd.H2s, cmd.Co)) return RiskOutcome.Fail(400, "invalid_request");
        if (capturedAt is { } captured ? !PermitToWorkOfflineRules.ValidMeasurementTime(cmd.MeasuredAt, captured)
            : cmd.MeasuredAt > c.Now.AddMinutes(5) || cmd.MeasuredAt < c.Now.AddHours(-24)) return Failed("gas_reading_time_invalid");
        var r = await Tracked(c.Db, vessel, c.RouteId!.Value, c.Ct);
        if (r == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (r.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (PermitToWorkPolicy.Ended(r.State) || r.State == PermitToWorkPolicy.HandbackPending) return RiskOutcome.Fail(409, "invalid_state");
        if (await c.Db.WorkPermitGasReadings.AnyAsync(g => g.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.WorkPermitGasReadings.CountAsync(g => g.PermitId == r.Id, c.Ct) >= PermitToWorkPolicy.MaxReadings) return RiskOutcome.Fail(400, "invalid_request");
        var rules = await Rules(c.Db, c.Ct);
        var reading = new WorkPermitGasReading { TenantId = r.TenantId, VesselId = vessel, PermitId = r.Id, Id = cmd.Id, MeasuredAt = cmd.MeasuredAt, Location = cmd.Location, O2 = cmd.O2, Lel = cmd.Lel, H2s = cmd.H2s, Co = cmd.Co,
            Device = cmd.Device, CalibrationDueOn = cmd.CalibrationDueOn, RuleId = rules.LimitsRuleId, RuleRevision = rules.LimitsRevision, ActorId = c.Actor.Id, RecordedAt = c.Now,
            CapturedOffline = capturedAt != null };
        reading.Result = PermitToWorkPolicy.GasResult(rules.Limits, Values(reading));
        c.Db.WorkPermitGasReadings.Add(reading);
        // A reading outside the limits leaves the stored workflow state as it is; the effective authorization reads REVIEW_REQUIRED at once (PF01).
        return await Save(c, r, r.State, PermitToWorkPolicy.GasRecord, null);
    }

    // ---- Reads -------------------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, Guid Vessel, IResult? Failure)> ReadGate(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, true, out var vessel)) return (null, Guid.Empty, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var actor = RiskCommands.Actor(h);
        if (!CanRead(actor) || db.TenantId != actor!.TenantId) return (null, vessel, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
        if (!await RiskCommands.Vessels(db, actor, vessel).AnyAsync(h.RequestAborted)) return (null, vessel, await RiskCommands.Fail(h, Read, 404, "resource_not_found"));
        return (actor, vessel, null);
    }

    private static bool ParseList(HttpContext h, out Guid? vessel, out string? workType, out string? stage, out int offset)
    {
        vessel = null; workType = null; stage = null; offset = 0;
        string[] allowed = ["vesselId", "workType", "stage", "offset"];
        if (h.Request.Query.Any(q => !allowed.Contains(q.Key) || q.Value.Count != 1)) return false;
        if (h.Request.Query.TryGetValue("vesselId", out var v)) { if (!Guid.TryParseExact(v, "D", out var id) || id == Guid.Empty) return false; vessel = id; }
        if (h.Request.Query.TryGetValue("workType", out var w)) { if (!ManagementReviewPolicy.Key(w)) return false; workType = w; }
        if (h.Request.Query.TryGetValue("stage", out var s)) { if (!PermitToWorkPolicy.Stages.Contains(s.ToString())) return false; stage = s; }
        if (h.Request.Query.TryGetValue("offset", out var o) && (!int.TryParse(o, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > 10000)) return false;
        return true;
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var a = RiskCommands.Actor(h);
        if (!CanRead(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        if (!ParseList(h, out var vesselFilter, out var workType, out var stage, out var offset)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        var scoped = await a.Scope(db.Vessels.AsNoTracking()).OrderBy(v => v.Code).ThenBy(v => v.Id).Take(500).ToArrayAsync(ct);
        // B-14: a vessel filter outside the reader's scope is 404 like every other permit endpoint; an unknown and a foreign vessel read the same, so no existence leaks.
        if (vesselFilter is { } wanted && !await RiskCommands.Vessels(db, a, wanted).AnyAsync(ct)) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        var vessels = scoped.Where(v => vesselFilter == null || v.Id == vesselFilter).ToDictionary(v => v.Id); var ids = vessels.Keys.ToArray();
        var rows = await db.WorkPermits.AsNoTracking().Where(r => ids.Contains(r.VesselId)).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(MaxSource + 1).ToArrayAsync(ct);
        var coverage = new List<string>();
        if (rows.Length > MaxSource) { coverage.Add("PermitSourceLimitExceeded"); rows = rows.Take(MaxSource).ToArray(); }
        var rules = await Rules(db, ct); if (!rules.WorkTypeRule) coverage.Add("WorkTypeRuleNotApproved"); if (rules.Limits == null) coverage.Add("GasLimitsRuleNotApproved");
        var evaluated = await Evaluate(db, rows, rules, now, null, ct); var human = CertificateRenewalEndpoints.Human(h, a);
        var all = rows.Select(r => (Row: r, E: evaluated[r.Id])).Where(x => (workType == null || x.E.Content.WorkType == workType) && (stage == null || x.E.Stage == stage)).ToArray();
        var items = all.Skip(offset).Take(Page).Select(x => new PermitListItemDto(x.Row.Id, x.Row.VesselId, vessels[x.Row.VesselId].Code, vessels[x.Row.VesselId].Name, x.Row.PermitNo, x.E.Content.Title,
            x.E.Content.WorkType, x.E.Content.Location, x.E.Content.PlannedFrom, x.E.Content.PlannedTo, x.Row.State, x.E.Stage, x.E.Authorization, PermitToWorkPolicy.Expired(x.Row.State, x.E.Content, now), x.Row.SavedAt,
            x.E.Simops.Conflicts.Length, x.E.Gate.Single(g => g.Key == "simops").State,
            human && CanWrite(a, x.Row.VesselId) && PermitToWorkPolicy.Editable(x.Row.State), human && MayStep(a, x.Row.VesselId, PermitToWorkPolicy.Cancel) && PermitToWorkPolicy.Open(x.Row.State))).ToArray();
        await RiskCommands.Audit(h, Read, "Success", vesselFilter);
        return Results.Json(new PermitPageDto(items, offset, Page, all.Length > offset + items.Length, PermitToWorkPolicy.Stages, rules.WorkTypes,
            [.. scoped.Select(v => new PermitVesselDto(v.Id, v.Code, v.Name, CanWrite(a, v.Id), v.Status.ToString()))], [.. coverage], now), RiskCommands.Json);
    }

    private static PermitGasLimitsDto? LimitsDto(Inputs rules) => rules.Limits is { } l ? new(l.O2Min, l.O2Max, l.LelMax, l.H2sMax, l.CoMax, l.RetestMinutes, rules.LimitsRevision!.Value) : null;

    private static async Task<IResult> Options(HttpContext h, PoseidonDbContext db)
    {
        var (found, vessel, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var rules = await Rules(db, ct);
        var ship = await RiskCommands.Vessels(db, a, vessel).SingleAsync(ct);
        // Assessments are offered only to a person who may read them; their hazards and controls can be taken over into the permit.
        var risks = RiskAssessmentEndpoints.CanRead(a) ? await db.RiskAssessments.AsNoTracking().Where(x => x.VesselId == vessel).OrderByDescending(x => x.SavedAt).Take(MaxSource)
            .Select(x => new { x.Id, x.AssessmentNo, x.State, x.ContentJson }).ToArrayAsync(ct) : [];
        var options = risks.Select(x => { var c = JsonSerializer.Deserialize<RiskAssessmentContent>(x.ContentJson, RiskCommands.Json)!; return new PermitRiskOptionDto(x.Id, x.AssessmentNo, c.Title, x.State,
            [.. c.Hazards.Select(z => new PermitRiskHazardDto(z.Id, z.Description, [.. z.Controls.Select(k => new PermitRiskControlDto(k.Id, k.Description, k.Required))]))]); }).ToArray();
        var equipment = CanReadEquipment(a) ? await db.Assets.AsNoTracking().Where(x => x.VesselId == vessel).OrderBy(x => x.Code).ThenBy(x => x.Name).ThenBy(x => x.Id).Take(MaxEquipmentOptions)
            .Select(x => new PermitEquipmentDto(x.Id, x.Code, x.Name, x.Level, true)).ToArrayAsync(ct) : [];
        await RiskCommands.Audit(h, Read, "Success", vessel);
        return Results.Json(new PermitOptionsDto(vessel, CanWrite(a, vessel), CanApprove(a) && a!.CanEditVessel(vessel), CanVerifyIsolationOn(a, vessel), CanRecordGas(a, vessel), CanClose(a) && a!.CanEditVessel(vessel), rules.WorkTypeRule ? "APPROVED" : "NONE", rules.WorkTypes,
            options, SafetyEventFileEndpoints.Accounts(h, a.TenantId, ship, CanRead), LimitsDto(rules), PermitToWorkPolicy.SourceVersion, equipment, CanReadEquipment(a),
            [.. SimopsReviewPolicy.Permissions.Where(p => a.Permissions.Contains(p))], PermitToWorkOfflineEndpoints.Capability(h, a, vessel)), RiskCommands.Json);
    }

    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (actor, vessel, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var dto = await Describe(h, db, actor!, vessel, id, h.RequestAborted);
        if (dto == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, actor, vessel, id, ct) => await Describe(h, db, actor, vessel!.Value, id, ct);

    internal static async Task<PermitDto?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, Guid id, CancellationToken ct)
    {
        var r = await db.WorkPermits.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct); if (r == null) return null;
        var ship = await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == vessel, ct);
        var now = RiskCommands.Now(h); var human = CertificateRenewalEndpoints.Human(h, a); var rules = await Rules(db, ct);
        var approver = CanApprove(a) && human && a.CanEditVessel(vessel);
        var e = (await Evaluate(db, [r], rules, now, approver ? a.Id : null, ct))[r.Id]; var c = e.Content; var authors = RiskCommands.AuthorIds(r.AuthorsJson);
        var simops = await SimopsReviewEndpoints.Describe(h, db, a, r, c, e.Simops, ct);
        PermitRiskDto? risk = null;
        if (c.RiskAssessmentId is { } riskId && RiskAssessmentEndpoints.CanRead(a) &&
            await db.RiskAssessments.AsNoTracking().Where(x => x.VesselId == vessel && x.Id == riskId).Select(x => new { x.AssessmentNo, x.State, x.ContentJson }).SingleOrDefaultAsync(ct) is { } row)
            risk = new(riskId, row.AssessmentNo, JsonSerializer.Deserialize<RiskAssessmentContent>(row.ContentJson, RiskCommands.Json)?.Title, row.State, r.RiskRevision,
                e.Risk switch { "APPROVED_CURRENT" => "CURRENT", "CHANGED" => "STALE", _ => "NOT_APPROVED" });
        var people = SafetyEventFileEndpoints.Accounts(h, a.TenantId, ship, CanRead);
        var team = c.Team.Select(t => new PermitPersonDto(t.ActorId, t.Role, people.FirstOrDefault(p => p.Id == t.ActorId)?.Roles ?? [], t.ActorId == a.Id)).ToArray();
        var write = CanWrite(a, vessel) && human; var verify = CanVerifyIsolationOn(a, vessel) && human;
        var points = await db.WorkPermitIsolations.AsNoTracking().Where(p => p.PermitId == id).OrderBy(p => p.Description).ThenBy(p => p.Id).ToArrayAsync(ct);
        var assets = await EquipmentRefs(db, a, vessel, [.. (c.EquipmentIds ?? []), .. points.Where(p => p.AssetId != null).Select(p => p.AssetId!.Value)], ct);
        var isolations = points.Select(p => new PermitIsolationDto(p.Id, p.Description, p.Method, p.State, p.AppliedBy == a.Id, p.AppliedAt, p.VerifiedBy == a.Id, p.VerifiedAt, p.RemovedAt,
            [.. new[] { "APPLY", "VERIFY", "REMOVE" }.Where(x => (x == "VERIFY" ? verify : write) && PermitToWorkPolicy.IsolationFailure(r.State, p.State, x, a.Id, p.AppliedBy) == null)],
            p.AssetId is { } asset ? assets[asset] : null, p.CapturedOffline)).ToArray();
        var readings = await db.WorkPermitGasReadings.AsNoTracking().Where(g => g.PermitId == id).OrderByDescending(g => g.MeasuredAt).ThenByDescending(g => g.RecordedAt).Take(50).ToArrayAsync(ct);
        var events = await db.WorkPermitEvents.AsNoTracking().Where(x => x.PermitId == id && x.VesselId == vessel).OrderByDescending(x => x.Revision).Take(100)
            .Select(x => new PermitEventDto(x.Revision, x.Action, x.State, x.Reason, x.ActorId == a.Id, x.RecordedAt)).ToArrayAsync(ct);
        // A step is offered when the right, the state and the independence hold. The gate itself is shown, and checked again when the step is sent.
        string[] actions = !human ? [] : [.. PermitToWorkPolicy.Steps.Where(s => MayStep(a, vessel, s) && PermitToWorkPolicy.Next(r.State, s, r.EverActive, c, now).ToState != null &&
            (!PermitToWorkPolicy.DecisionSteps.Contains(s) || PermitToWorkPolicy.IndependenceCheck(a.Id, authors, c).State == "OK") && (s != PermitToWorkPolicy.Close || r.HandbackBy != a.Id) &&
            (s != PermitToWorkPolicy.Submit || PermitToWorkPolicy.SubmitMissing(c, e.WorkTypeListed).Length == 0))];
        return new(r.Id, r.VesselId, ship.Code, ship.Name, r.PermitNo, r.Revision, r.Version, r.State, e.Stage, e.Authorization, e.Reasons, PermitToWorkPolicy.Expired(r.State, c, now), c, r.Hash, team, risk,
            isolations, [.. readings.Select(g => new PermitGasReadingDto(g.Id, g.MeasuredAt, g.Location, g.O2, g.Lel, g.H2s, g.Co, g.Device, g.CalibrationDueOn, PermitToWorkPolicy.GasResult(rules.Limits, Values(g)),
                g.Result, g.ActorId == a.Id, g.RecordedAt, g.CapturedOffline))],
            LimitsDto(rules), e.Gate, simops, PermitToWorkPolicy.Editable(r.State) ? PermitToWorkPolicy.SubmitMissing(c, e.WorkTypeListed) : [], HandbackOf(r.HandbackJson), r.SubmittedBy == a.Id, r.ApprovedBy == a.Id, r.HandbackBy == a.Id, events,
            PermitToWorkPolicy.Editable(r.State) && write, write && !PermitToWorkPolicy.Ended(r.State), verify, CanRecordGas(a, vessel) && human && !PermitToWorkPolicy.Ended(r.State) && r.State != PermitToWorkPolicy.HandbackPending,
            actions, r.Provenance, r.SavedAt, now, PermitToWorkPolicy.SourceVersion, [.. (c.EquipmentIds ?? []).Select(x => assets[x])]);
    }

    // Equipment register references as the reader may see them: code and name with equipment.read, the bare reference otherwise; a missing asset is not available.
    private static async Task<Dictionary<Guid, PermitEquipmentDto>> EquipmentRefs(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid[] ids, CancellationToken ct)
    {
        ids = [.. ids.Distinct()];
        var found = ids.Length == 0 ? [] : await db.Assets.AsNoTracking().Where(x => x.VesselId == vessel && ids.Contains(x.Id)).Select(x => new { x.Id, x.Code, x.Name, x.Level }).ToArrayAsync(ct);
        var read = CanReadEquipment(a);
        return ids.ToDictionary(id => id, id => found.FirstOrDefault(x => x.Id == id) is { } x
            ? new PermitEquipmentDto(id, read ? x.Code : null, read ? x.Name : null, read ? x.Level : null, true) : new PermitEquipmentDto(id, null, null, null, false));
    }

    // The permit dimension of the high-risk work view (50.01 paragraph 888, N35): the most recent permit of each assessment, by its effective authorization.
    // Without the PTW read right the dimension stays UNKNOWN with its reason; a work without a linked permit is UNKNOWN too, never "no permit needed".
    internal static async Task<Dictionary<Guid, HighRiskDimension>> ForRisks(PoseidonDbContext db, TrustedActor a, Guid[] vessels, Guid[] risks, DateTimeOffset now, CancellationToken ct)
    {
        var result = new Dictionary<Guid, HighRiskDimension>();
        if (risks.Length == 0) return result;
        if (!CanRead(a)) { foreach (var id in risks) result[id] = new("permit", "UNKNOWN", "PermitRequiresPtwRead"); return result; }
        var rows = await db.WorkPermits.AsNoTracking().Where(r => vessels.Contains(r.VesselId) && r.RiskAssessmentId != null && risks.Contains(r.RiskAssessmentId!.Value))
            .OrderByDescending(r => r.SavedAt).Take(MaxSource).ToArrayAsync(ct);
        var chosen = rows.GroupBy(r => r.RiskAssessmentId!.Value).Select(g => g.OrderBy(r => PermitToWorkPolicy.Ended(r.State) ? 1 : 0).ThenByDescending(r => r.SavedAt).First()).ToArray();
        var evaluated = await Evaluate(db, chosen, await Rules(db, ct), now, null, ct);
        foreach (var r in chosen)
        {
            var e = evaluated[r.Id];
            result[r.RiskAssessmentId!.Value] = new("permit", e.Authorization, e.Authorization switch
            {
                "VALID" => "PermitValid", "EXPIRED" => "PermitExpired", "SUSPENDED" => "PermitSuspended", "CLOSED" => "PermitClosed",
                "REVIEW_REQUIRED" => "PermitReviewRequired", _ => r.State == PermitToWorkPolicy.Issued ? "PermitNotActive" : "PermitNotIssued"
            }, r.Id);
        }
        foreach (var id in risks.Where(id => !result.ContainsKey(id))) result[id] = new("permit", "UNKNOWN", "NoPermitLinked");
        return result;
    }
}
