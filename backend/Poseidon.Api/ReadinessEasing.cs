using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Codes only: CRITICALITY, NEXT_DUE and so on. The values are what the record said before and says now; null is nothing recorded.
public sealed record ReadinessFactDto(string Code, string? Before, string? Now);
public sealed record ReadinessChangeDto(long Sequence, DateTimeOffset RecordedAt, Guid? ActorId, ReadinessFactDto[] Facts);
// Waiting: the stricter earlier state counts until a second person confirms. Blocked says why this reader cannot confirm.
public sealed record ReadinessChangesDto(Guid VesselId, string Kind, Guid RecordId, long Sequence, bool Waiting, bool CanConfirm, string? Blocked, ReadinessChangeDto[] Changes);
// Where a list or a readiness answer points to: the record whose change waits.
public sealed record ReadinessWaitingRef(string Kind, Guid RecordId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReadinessConfirmCommand([property: JsonRequired] long ExpectedSequence, [property: JsonRequired] string Reason);

internal sealed record PendingChange(Guid RecordId, long Sequence, string BeforeJson, Guid? ActorId, DateTimeOffset RecordedAt)
{
    internal T Before<T>() => JsonSerializer.Deserialize<T>(BeforeJson, ReadinessEasing.Json) ?? throw new InvalidDataException("Readiness change content unavailable.");
}

// Two accounts of one human are one person here: the approved links between account and person count, also the ended ones.
internal static class PersonAccounts
{
    // NP-01/02 safety QA7, finding 3: the persons of every account (approved links, ended ones too); two accounts are one person when their sets of persons meet
    // (PersonIdentity.Same). No representative is chosen per group, so the answer does not depend on the order of the accounts.
    internal static async Task<ILookup<Guid, Guid>> PersonsOf(PoseidonDbContext db, IEnumerable<Guid> accounts, CancellationToken ct)
    {
        var ids = accounts.Where(a => a != Guid.Empty).Distinct().ToArray(); if (ids.Length == 0) return Array.Empty<Guid>().ToLookup(a => a);
        return (await db.HrPersonAccounts.AsNoTracking().Where(l => ids.Contains(l.AccountId) && l.ApprovedBy != null).Select(l => new { l.AccountId, l.PersonId }).ToArrayAsync(ct)).ToLookup(l => l.AccountId, l => l.PersonId);
    }
    internal static async Task<Func<Guid, Guid, bool>> Matcher(PoseidonDbContext db, IEnumerable<Guid> accounts, CancellationToken ct)
    {
        var persons = await PersonsOf(db, accounts, ct); return (a, b) => PersonIdentity.Same(a, b, persons);
    }
    // The same list, with every other account of the acting person shown as the acting one: rules that compare accounts then compare persons.
    internal static async Task<Guid[]> Own(PoseidonDbContext db, Guid actor, IEnumerable<Guid> others, CancellationToken ct)
    {
        var ids = others.ToArray(); return PersonIdentity.Toward(actor, ids, await PersonsOf(db, [actor, .. ids], ct));
    }
    // Every account with a link to the person of this account.
    internal static async Task<Guid[]> All(PoseidonDbContext db, Guid actor, CancellationToken ct) => [actor, .. await db.HrPersonAccounts.AsNoTracking().Where(l => l.ApprovedBy != null && l.AccountId != actor &&
        db.HrPersonAccounts.Any(o => o.ApprovedBy != null && o.AccountId == actor && o.PersonId == l.PersonId)).Select(l => l.AccountId).Distinct().ToArrayAsync(ct)];
    internal static async Task<bool> Same(PoseidonDbContext db, Guid actor, IEnumerable<Guid?> others, CancellationToken ct)
    {
        var ids = others.Where(o => o != null).Select(o => o!.Value).ToArray(); return PersonIdentity.Any(actor, ids, await PersonsOf(db, [actor, .. ids], ct));
    }
    // A second-person step needs to know who acts: without an approved, active link to a person, two accounts of one human could not be told apart.
    internal const string LinkRequired = "person_link_required_to_decide";
    internal static Task<bool> Linked(PoseidonDbContext db, Guid account, CancellationToken ct) =>
        db.HrPersonAccounts.AsNoTracking().AnyAsync(l => l.AccountId == account && l.State == "Active" && l.ApprovedBy != null, ct);
    // NP-01/02 safety QA5: the person comparison is symmetric. A second-person step needs the deciding account (an active link) and every earlier writer, declarer,
    // executor or requester involved (an approved link; ended links count) resolved to a person; otherwise one human with an unlinked second account could decide alone.
    // The one place for every second-person step that feeds GO or RELEASE (SecondPersonGuardTests). null: the step may go on; SamePerson: the decider is one of the
    // involved persons (each caller keeps its own refusal code for that); LinkRequired / WriterLinkRequired: 409 until HR links the account, then the step works.
    internal const string SamePerson = "same_person";
    internal const string WriterLinkRequired = "writer_person_link_required";
    internal static async Task<string?> Distinct(PoseidonDbContext db, Guid decider, IEnumerable<Guid?> involved, CancellationToken ct)
    {
        var ids = involved.OfType<Guid>().Where(i => i != Guid.Empty).Distinct().ToArray();
        if (ids.Contains(decider) || await Same(db, decider, [.. ids.Select(i => (Guid?)i)], ct)) return SamePerson;
        if (!await Linked(db, decider, ct)) return LinkRequired;
        if (ids.Length == 0) return null;
        return (await Resolved(db, ids, ct)).Count == ids.Length ? null : WriterLinkRequired;
    }
    // The accounts of the list that are resolved to a person (an approved link; ended links count). Readers that count a step of a second person, long after it was taken,
    // count it only when the person who took it and every account it is compared with are in this set (NP-01/02 QA5).
    internal static async Task<HashSet<Guid>> Resolved(PoseidonDbContext db, IEnumerable<Guid> accounts, CancellationToken ct)
    {
        var ids = accounts.Where(a => a != Guid.Empty).Distinct().ToArray(); if (ids.Length == 0) return [];
        return [.. await db.HrPersonAccounts.AsNoTracking().Where(l => ids.Contains(l.AccountId) && l.ApprovedBy != null).Select(l => l.AccountId).Distinct().ToArrayAsync(ct)];
    }
    // NP-01/02 safety QA6: the reader form of Distinct. A step taken earlier (a verification, a closure) counts only when its decider and every involved account are resolved
    // to persons (approved links; ended links count) and the decider is none of those persons. An unknown (null) involved account never counts: UNKNOWN is never ready.
    // Counter resolves the accounts of many steps with two queries; Counted is the one-step form.
    internal static async Task<Func<Guid, IEnumerable<Guid?>, bool>> Counter(PoseidonDbContext db, IEnumerable<Guid?> accounts, CancellationToken ct)
    {
        var ids = accounts.OfType<Guid>().Where(a => a != Guid.Empty).Distinct().ToArray();
        var known = await Resolved(db, ids, ct); var persons = await PersonsOf(db, ids, ct);
        return (decider, involved) =>
        {
            var others = involved.ToArray();
            return known.Contains(decider) && others.All(o => o is { } g && g != Guid.Empty && known.Contains(g)) && !PersonIdentity.Any(decider, others.Select(o => o!.Value), persons);
        };
    }
    internal static async Task<bool> Counted(PoseidonDbContext db, Guid decider, IEnumerable<Guid?> involved, CancellationToken ct)
    {
        var others = involved.ToArray(); return (await Counter(db, [decider, .. others], ct))(decider, others);
    }
    // The status of a refusal from Distinct when the caller has no own code for it.
    internal static int Status(string refusal) => refusal == SamePerson ? 403 : 409;
    // Every person this account was ever linked to; ended links count.
    internal static Task<Guid[]> Persons(PoseidonDbContext db, Guid account, CancellationToken ct) =>
        db.HrPersonAccounts.AsNoTracking().Where(l => l.AccountId == account && l.ApprovedBy != null).Select(l => l.PersonId).Distinct().ToArrayAsync(ct);
}

// The one place where changes that ask less of the readiness checks are written, read, shown and confirmed (ReadinessEasingPolicy). Writers call Note before they save; readers judge the pending changes themselves.
internal static class ReadinessEasing
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static async Task Note(PoseidonDbContext db, string kind, Guid vessel, Guid record, object before, Guid? actor, DateTimeOffset at, CancellationToken ct)
    {
        var last = await db.ReadinessChanges.AsNoTracking().Where(c => c.Kind == kind && c.RecordId == record).MaxAsync(c => (long?)c.Sequence, ct) ?? 0;
        last = db.ReadinessChanges.Local.Where(c => c.Kind == kind && c.RecordId == record).Select(c => c.Sequence).Append(last).Max();
        db.ReadinessChanges.Add(new() { TenantId = db.TenantId, Kind = kind, RecordId = record, Sequence = last + 1, VesselId = vessel, BeforeJson = JsonSerializer.Serialize(before, before.GetType(), Json), ActorId = actor == Guid.Empty ? null : actor, RecordedAt = at });
    }
    internal static async Task<ILookup<Guid, PendingChange>> Pending(PoseidonDbContext db, Guid vessel, string kind, CancellationToken ct) =>
        (await db.ReadinessChanges.AsNoTracking().Where(c => c.VesselId == vessel && c.Kind == kind && !db.ReadinessConfirmations.Any(x => x.Kind == c.Kind && x.RecordId == c.RecordId && x.Sequence >= c.Sequence))
            .OrderBy(c => c.Sequence).Select(c => new PendingChange(c.RecordId, c.Sequence, c.BeforeJson, c.ActorId, c.RecordedAt)).ToArrayAsync(ct)).ToLookup(c => c.RecordId);

    // ---- What counts until the confirmation ----
    internal static async Task<Dictionary<Guid, (string Criticality, bool Waiting)>> Equipment(PoseidonDbContext db, Guid vessel, CancellationToken ct)
    {
        var pending = await Pending(db, vessel, ReadinessEasingPolicy.Equipment, ct);
        return (await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel).Select(a => new { a.Id, a.Criticality }).ToArrayAsync(ct)).ToDictionary(a => a.Id, a =>
        {
            var now = EquipmentCriticality.Of(a.Criticality); var strict = pending[a.Id].Select(p => EquipmentCriticality.Of(p.Before<EquipmentBefore>().Criticality)).Aggregate(now, ReadinessEasingPolicy.StricterCriticality);
            return (strict, strict != now);
        });
    }
    internal static RequirementBefore Requirement(CrewCompetenceRequirement r) => new(r.PositionId, r.RequirementType, r.Reference, r.Mandatory, r.ValidityMonths, r.VesselTypeScope, r.CargoScope, r.CompetenceLinkId, r.FamiliarizationLinkId,
        r.RequiredLevel, r.RenewalRule, r.Status, r.EffectiveFrom, r.EffectiveTo);
    // The earlier requirements that a change retired, weakened or narrowed, with the id of their record.
    internal static async Task<(Guid Id, RequirementBefore Before)[]> Requirements(PoseidonDbContext db, Guid vessel, CancellationToken ct)
    {
        var pending = await Pending(db, vessel, ReadinessEasingPolicy.Requirement, ct); if (pending.Count == 0) return []; var ids = pending.Select(g => g.Key).ToArray();
        var now = (await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.Id)).ToArrayAsync(ct)).ToDictionary(r => r.Id, Requirement);
        return [.. pending.SelectMany(g => g.Select(p => (g.Key, Before: p.Before<RequirementBefore>()))).Where(p => ReadinessEasingPolicy.RequirementEases(p.Before, now.GetValueOrDefault(p.Key))).Distinct()];
    }
    // The earlier types (code and, since NP-02 QA4, the catalog id) that still count next to the type in force.
    internal static async Task<VesselTypeBefore[]> VesselTypes(PoseidonDbContext db, Guid vessel, string? code, Guid? id, CancellationToken ct) =>
        [.. (await Pending(db, vessel, ReadinessEasingPolicy.VesselType, ct))[vessel].Select(p => p.Before<VesselTypeBefore>()).Where(b => b.Code != code || b.Id != id).Distinct()];
    // The vessel list: the earlier types of each vessel whose type change waits (NP-02 QA4).
    internal static async Task<Dictionary<Guid, VesselTypeBefore[]>> VesselTypesWaiting(PoseidonDbContext db, Guid[] vessels, CancellationToken ct) =>
        vessels.Length == 0 ? [] : (await db.ReadinessChanges.AsNoTracking().Where(c => vessels.Contains(c.VesselId) && c.Kind == ReadinessEasingPolicy.VesselType && c.RecordId == c.VesselId &&
            !db.ReadinessConfirmations.Any(x => x.Kind == c.Kind && x.RecordId == c.RecordId && x.Sequence >= c.Sequence)).Select(c => new { c.VesselId, c.BeforeJson }).ToArrayAsync(ct))
            .GroupBy(c => c.VesselId).ToDictionary(g => g.Key, g => g.Select(c => JsonSerializer.Deserialize<VesselTypeBefore>(c.BeforeJson, Json)!).ToArray());
    // Events whose severity one person lowered, or that one person assessed and closed alone, with the earlier severities that still count.
    internal static async Task<Dictionary<Guid, string[]>> SafetyEvents(PoseidonDbContext db, Guid vessel, CancellationToken ct)
    {
        var pending = await Pending(db, vessel, ReadinessEasingPolicy.SafetyEvent, ct); if (pending.Count == 0) return []; var ids = pending.Select(g => g.Key).ToArray();
        return (await db.SafetyEvents.AsNoTracking().Where(e => e.VesselId == vessel && ids.Contains(e.Id)).Select(e => new { e.Id, e.State, e.Severity }).ToArrayAsync(ct))
            .Select(e => (e.Id, Before: pending[e.Id].Select(p => p.Before<SafetyEventBefore>().Severity).Distinct().Where(s => !SafetyEventPolicy.Open(e.State) || ReadinessEasingPolicy.SeverityRank(s) > ReadinessEasingPolicy.SeverityRank(e.Severity)).ToArray()))
            .Where(e => e.Before.Length > 0).ToDictionary(e => e.Id, e => e.Before);
    }

    // NP-01 safety QA7, finding 1: the events of this list that count as closed for a reader. A closure that waits for a second person (SafetyEvents) is no closure:
    // every reader of a closed safety event (drill findings, emergency readiness, the safety module's scenario line) reads it only through here.
    internal static async Task<HashSet<Guid>> ClosedEvents(PoseidonDbContext db, Guid vessel, Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var closed = (await db.SafetyEvents.AsNoTracking().Where(e => e.VesselId == vessel && ids.Contains(e.Id) && e.State == SafetyEventPolicy.Closed).Select(e => e.Id).ToArrayAsync(ct)).ToHashSet();
        if (closed.Count > 0) closed.ExceptWith((await SafetyEvents(db, vessel, ct)).Keys);
        return closed;
    }

    // The strictest stock and criticality of a spare over what it was before and is now.
    internal static (SpareStockProjection Stock, string Criticality, bool Waiting) Spare(CriticalSpareContent now, IReadOnlyCollection<SpareConsumption>? use, SpareLedger? ledger, IEnumerable<PendingChange> pending)
    {
        var plain = SpareLedger.Project(now, use, ledger); var changes = pending.Select(p => p.Before<SpareBefore>()).ToArray(); if (changes.Length == 0) return (plain, now.Definition.Criticality, false);
        // Stock that one person added is not there yet. What was issued since then is.
        var unseen = changes.Sum(c => c.Increase ?? 0); var held = ledger is { Stock.Balance: { } b } && unseen > 0 ? new SpareLedger(ledger.Stock with { Balance = Math.Max(0, b - unseen) }) : ledger;
        var states = changes.Where(c => c.Content != null).Select(c => (Stock: SpareLedger.Project(c.Content!, use, c.Unlinked ? null : held), c.Content!.Definition.Criticality)).Append((Stock: SpareLedger.Project(now, use, held), now.Definition.Criticality)).ToArray();
        var stock = states.Select(s => s.Stock).OrderByDescending(s => ReadinessEasingPolicy.StockRank(s.State)).ThenBy(s => Number(s.Projected) ?? 0).First(); var criticality = states.Select(s => s.Criticality).MaxBy(ReadinessEasingPolicy.SpareCriticalityRank)!;
        return (stock, criticality, unseen > 0 || criticality != now.Definition.Criticality || states.Any(s => ReadinessEasingPolicy.StockRank(s.Stock.State) > ReadinessEasingPolicy.StockRank(plain.State) ||
            Number(s.Stock.Minimum) > (Number(plain.Minimum) ?? -1) || Number(s.Stock.Projected) < Number(plain.Projected)));
    }
    private static decimal? Number(string? text) => decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v) ? v : null;

    // A reading, or the code that chooses the limits, that puts the point into a worse band than it is in now. measuredAfter: work that was verified later has answered for older readings.
    internal static MeasurementBefore[] Measurements(MeasurementPoint point, MeasurementReading? latest, IEnumerable<PendingChange> pending, MaintenanceObservationSettings settings, DateTimeOffset? measuredAfter = null)
    {
        if (PmsMeasurementPolicy.Counter(point.Kind)) return []; var now = Rank(settings, point, point.Code, latest?.Value);
        return [.. pending.Select(p => p.Before<MeasurementBefore>()).Select(b => b.Value != null ? b : b with { ReadingId = latest?.Id, Value = latest?.Value, MeasuredAt = latest?.MeasuredAt })
            .Where(b => b.MeasuredAt != null && (measuredAfter == null || b.MeasuredAt > measuredAfter) && Rank(settings, point, b.Code, b.Value) is { } r and >= Adverse && (now == null || r > now))];
    }
    // From the warning band upwards. null: no limits apply to this point.
    internal const int Adverse = 2;
    internal static int? Rank(MaintenanceObservationSettings settings, MeasurementPoint point, string code, string? value) => Band(settings, point, code, value) is { } band ? PmsMeasurementPolicy.Rank(band) : null;
    internal static string? Band(MaintenanceObservationSettings settings, MeasurementPoint point, string code, string? value) => !PmsMeasurementPolicy.Counter(point.Kind) && settings.Measurement(point.TenantId, point.VesselId, code) is { } rule &&
        PmsMeasurementPolicy.ValidPolicy(rule, point.Kind, point.Precision) && PmsMeasurementPolicy.Decimal(value, 18, out var v) ? PmsMeasurementPolicy.Band(v, rule) : null;

    // ---- The panel and the confirmation, the same for every kind ----
    private const string Read = "ReadinessChangeRead", Command = "ReadinessChangeCommand";
    internal static void Map(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/readiness-changes/{vessel:guid}/{kind}/{id:guid}").RequireAuthorization("DirectoryRead");
        g.MapGet("", async (Guid vessel, string kind, Guid id, HttpContext h, PoseidonDbContext db) =>
        {
            h.Response.Headers.CacheControl = "no-store"; var a = PmsCommands.Actor(h);
            if (h.Request.Query.Count != 0 || !ReadinessEasingPolicy.Kinds.Contains(kind, StringComparer.Ordinal)) return await PmsCommands.Fail(h, Read, 400, "invalid_query");
            if (a == null || !Reads(a, kind)) return await PmsCommands.Fail(h, Read, 403, "permission_denied");
            if (!await PmsCommands.InScope(db, a, vessel, h.RequestAborted) || await Describe(h, db, a, vessel, kind, id, PmsCommands.Now(h), h.RequestAborted) is not { } result) return await PmsCommands.Fail(h, Read, 404, "resource_not_found", id);
            await PmsCommands.Audit(h, Read, "Success", id); return Results.Json(result, PmsCommands.Json);
        }).WithName("ReadinessChangeRead").Produces<ReadinessChangesDto>();
        g.MapPost("/confirm", (Guid vessel, string kind, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<ReadinessConfirmCommand>(h, db, vessel, "ReadinessChangeConfirm", Command, id, null,
            (a, v) => ReadinessEasingPolicy.Kinds.Contains(kind, StringComparer.Ordinal) && Reads(a, kind) && Confirms(a, v, kind), _ => id, c => Confirm(c, kind),
            async (db, a, v, record, h, ct) => await Describe(h, db, a, v, kind, record, PmsCommands.Now(h), ct), humanOnly: true))
            .WithName("ReadinessChangeConfirm").Accepts<ReadinessConfirmCommand>("application/json").Produces<ReadinessChangesDto>().Produces<PmsFailure>(422);
    }
    internal static bool Reads(TrustedActor a, string kind) => kind switch
    {
        ReadinessEasingPolicy.Plan => MaintenanceCurrentReader.Permitted(a), ReadinessEasingPolicy.Equipment or ReadinessEasingPolicy.Measurement => TechnicalEndpoints.Read(a, "equipment"), ReadinessEasingPolicy.Spare => CriticalSpareEndpoints.CanRead(a),
        ReadinessEasingPolicy.Requirement => CrewComplianceEndpoints.CompetenceRead(a), ReadinessEasingPolicy.SafetyEvent => SafetyEventAccess.Reader(a), ReadinessEasingPolicy.VesselType => a.CanRead,
        ReadinessEasingPolicy.RegulatoryFact => a.CanRead && a.Permissions.Contains("regulatory.draft.read"), _ => false
    };
    // No new right: whoever decides about the same thing today. Postponements for maintenance, requisitions for spares, credentials for crew requirements, triage for safety events, the fleet register for the vessel type.
    internal static bool Confirms(TrustedActor a, Guid vessel, string kind) => a.HasWriteAttribution && kind switch
    {
        ReadinessEasingPolicy.Plan or ReadinessEasingPolicy.Equipment or ReadinessEasingPolicy.Measurement => a.CanEditVessel(vessel) && a.Permissions.Contains("maintenance.postponement.decide"),
        ReadinessEasingPolicy.Spare => a.CanEditVessel(vessel) && a.Permissions.Contains("requisition.approve"), ReadinessEasingPolicy.Requirement => CrewComplianceEndpoints.CredentialVerify(a, vessel),
        ReadinessEasingPolicy.SafetyEvent => SafetyEventAccess.Triager(a), ReadinessEasingPolicy.VesselType => a.CanManage,
        // Whoever may attest profile facts for this vessel; the database and Involved keep out every account of the person who attested.
        ReadinessEasingPolicy.RegulatoryFact => a.CanEditVessel(vessel) && a.Permissions.Contains("regulatory.draft.read") && a.Permissions.Contains("regulatory.facts.attest"), _ => false
    };
    private static async Task<PmsOutcome> Confirm(PmsContext<ReadinessConfirmCommand> c, string kind)
    {
        var id = c.RouteId!.Value; if (await Describe(c.Http, c.Db, c.Actor, c.Vessel, kind, id, c.Now, c.Ct) is not { } state) return PmsOutcome.Fail(404, "resource_not_found");
        if (state.Sequence != c.Command.ExpectedSequence) return PmsOutcome.Fail(409, "version_conflict");
        var refusal = await Involved(c.Db, c.Actor.Id, c.Vessel, kind, id, state.Changes.Select(x => x.ActorId), c.Ct);
        if (ReadinessEasingPolicy.Confirm(state.Waiting, c.Command.Reason, refusal == PersonAccounts.SamePerson) is { } failure) return PmsOutcome.Fail(failure switch { "separation_of_duties" => 403, "invalid_state" => 409, _ => 422 }, failure);
        // NP-02 QA4 / QA5: the second person and every writer of the waiting changes must be known as persons (PersonAccounts.Distinct).
        if (refusal != null) return PmsOutcome.Fail(409, refusal);
        c.Db.ReadinessConfirmations.Add(new() { TenantId = c.Actor.TenantId, Kind = kind, RecordId = id, Sequence = state.Sequence, VesselId = c.Vessel, ActorId = c.Actor.Id, Reason = c.Command.Reason.Trim(), RecordedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct); return PmsOutcome.Ok(id, state.Sequence);
    }
    // Whoever made one of the waiting changes, with any account; for a safety event also its reporters and the uploaders of investigation files (NP-01 safety QA7, finding 4).
    // null, PersonAccounts.SamePerson or a link refusal (PersonAccounts.Distinct).
    private static async Task<string?> Involved(PoseidonDbContext db, Guid actor, Guid vessel, string kind, Guid id, IEnumerable<Guid?> writers, CancellationToken ct)
    {
        Guid?[] judged = kind == ReadinessEasingPolicy.SafetyEvent && await db.SafetyEvents.AsNoTracking().SingleOrDefaultAsync(e => e.VesselId == vessel && e.Id == id, ct) is { } e
            ? [.. await SafetyEventReader.Reporters(db, e, ct), .. await SafetyEventFileEndpoints.InvestigationUploaders(db, e.Id, ct)] : [];
        return await PersonAccounts.Distinct(db, actor, [.. writers, .. judged], ct);
    }
    // null: there is no such record on this vessel for this reader.
    private static async Task<ReadinessChangesDto?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, string kind, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var pending = (await Pending(db, vessel, kind, ct))[id].ToArray(); bool waiting; Func<PendingChange, ReadinessFactDto[]> facts;
        switch (kind)
        {
            case ReadinessEasingPolicy.Plan:
                if ((await MaintenanceCurrentReader.Read(vessel, h, db, a, now, id))?.SingleOrDefault() is not { } plan) return null;
                waiting = plan.Row.Waiting?.Contains(new(kind, id)) == true; facts = p => { var b = p.Before<PlanBefore>(); var due = MaintenanceCalculation.Evaluate(b.Inputs, now); var today = plan.Held?.Proposed ?? plan.Row.Due;
                    return Facts(("DUE_STATE", due.State, today.State), ("NEXT_DUE", due.NextDueDate?.ToString("yyyy-MM-dd") ?? due.NextDueMeter, today.NextDueDate?.ToString("yyyy-MM-dd") ?? today.NextDueMeter), ("TRIGGER_TYPE", b.Inputs.TriggerType, plan.Row.Inputs.TriggerType),
                        ("CRITICALITY", b.Inputs.Criticality, plan.Row.Inputs.Criticality), ("EQUIPMENT", b.AssetId.ToString("D"), plan.Row.AssetId.ToString("D"))); }; break;
            case ReadinessEasingPolicy.Equipment:
                var equipment = await Equipment(db, vessel, ct); if (!equipment.TryGetValue(id, out var asset)) return null; var declared = await db.Assets.AsNoTracking().Where(x => x.Id == id).Select(x => x.Criticality).SingleAsync(ct);
                waiting = asset.Waiting; facts = p => Facts(("CRITICALITY", EquipmentCriticality.Of(p.Before<EquipmentBefore>().Criticality), EquipmentCriticality.Of(declared))); break;
            case ReadinessEasingPolicy.Measurement:
                if (await db.MeasurementPoints.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct) is not { } point) return null; var latest = await MeasurementPointEndpoints.LatestOf(db, vessel, id).FirstOrDefaultAsync(ct);
                waiting = Measurements(point, latest, pending, h.RequestServices.GetRequiredService<MaintenanceObservationSettings>()).Length > 0;
                facts = p => { var b = p.Before<MeasurementBefore>(); return Facts(("READING", b.Value ?? latest?.Value, latest?.Value), ("MEASUREMENT_POINT", b.Code, point.Code)); }; break;
            case ReadinessEasingPolicy.Spare:
                if (await CriticalSpareEndpoints.CurrentRevisions(db, vessel).SingleOrDefaultAsync(r => r.SpareId == id, ct) is not { } row) return null; var content = CriticalSpareEndpoints.Content(row); var use = await CriticalSpareEndpoints.Consumption(db, vessel, ct);
                var ledger = (await SpareLedger.Read(db, vessel, ct)).GetValueOrDefault(id); var spent = use == null ? null : (IReadOnlyCollection<SpareConsumption>)(use.GetValueOrDefault(id) ?? []); waiting = Spare(content, spent, ledger, pending).Waiting; var shown = SpareLedger.Project(content, spent, ledger);
                facts = p => { var b = p.Before<SpareBefore>(); return b.Content == null ? [new("STOCK_INCREASE", null, SupplyAmounts.Text(b.Increase))] :
                    Facts(("MINIMUM_QUANTITY", b.Content.Definition.MinQuantity, content.Definition.MinQuantity), ("CRITICALITY", b.Content.Definition.Criticality, content.Definition.Criticality), ("COUNTED_QUANTITY", b.Content.Count?.Quantity, shown.Counted)); }; break;
            case ReadinessEasingPolicy.Requirement:
                if (await db.CrewCompetenceRequirements.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct) is not { } requirement) return null; var asked = Requirement(requirement);
                waiting = pending.Any(p => ReadinessEasingPolicy.RequirementEases(p.Before<RequirementBefore>(), asked)); static string? Day(DateOnly? d) => d?.ToString("yyyy-MM-dd");
                facts = p => { var b = p.Before<RequirementBefore>(); return Facts(("STATUS", b.Status, asked.Status), ("REFERENCE", b.Reference, asked.Reference), ("MANDATORY", b.Mandatory ? "YES" : "NO", asked.Mandatory ? "YES" : "NO"),
                    ("VALIDITY_MONTHS", b.ValidityMonths?.ToString(CultureInfo.InvariantCulture), asked.ValidityMonths?.ToString(CultureInfo.InvariantCulture)), ("VESSEL_TYPE", b.VesselTypeScope, asked.VesselTypeScope), ("CARGO_SCOPE", b.CargoScope, asked.CargoScope),
                    ("REQUIRED_LEVEL", b.RequiredLevel, asked.RequiredLevel), ("EFFECTIVE_FROM", Day(b.EffectiveFrom), Day(asked.EffectiveFrom)), ("EFFECTIVE_TO", Day(b.EffectiveTo), Day(asked.EffectiveTo))); }; break;
            case ReadinessEasingPolicy.SafetyEvent:
                if (await db.SafetyEvents.AsNoTracking().SingleOrDefaultAsync(e => e.VesselId == vessel && e.Id == id, ct) is not { } happened) return null;
                waiting = (await SafetyEvents(db, vessel, ct)).ContainsKey(id);
                facts = p => Facts(("SEVERITY", p.Before<SafetyEventBefore>().Severity, happened.Severity), ("STATUS", SafetyEventPolicy.Open(happened.State) ? happened.State : SafetyEventPolicy.Triaged, happened.State)); break;
            case ReadinessEasingPolicy.VesselType:
                if (id != vessel) return null; var current = await db.Vessels.AsNoTracking().Where(v => v.Id == vessel).Select(v => new { v.VesselTypeId, Code = db.VesselTypes.Where(t => t.Id == v.VesselTypeId).Select(t => t.Code).FirstOrDefault() }).SingleOrDefaultAsync(ct);
                // NP-02 QA5: waiting is decided by code AND catalog id, like the evaluator (VesselTypes): a type renamed under the same code, or the same name on another id, still waits.
                var type = current?.Code; waiting = (await VesselTypes(db, vessel, type, current?.VesselTypeId, ct)).Length > 0; facts = p => Facts(("VESSEL_TYPE", p.Before<VesselTypeBefore>().Code, type)); break;
            case ReadinessEasingPolicy.RegulatoryFact:
                if (await db.RegulatoryFactAttestations.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct) is not { } attested) return null;
                waiting = pending.Length > 0 && await CurrentRegulatoryContext.AttestationLoosens(db, vessel, id, ct);
                facts = p => { var b = p.Before<RegulatoryFactBefore>(); return Facts(("RULE", null, b.RuleId.ToString("D")), ("ATTESTED_FIELDS", null, string.Join(", ", b.Fields))); }; break;
            default: return null;
        }
        var blocked = !Confirms(a, vessel, kind) || !CertificateRenewalEndpoints.Human(h, a) ? "permission_denied" : await Involved(db, a.Id, vessel, kind, id, pending.Select(p => p.ActorId), ct) is { } refusal ? (refusal == PersonAccounts.SamePerson ? "separation_of_duties" : refusal) : null;
        return new(vessel, kind, id, pending.Length == 0 ? 0 : pending[^1].Sequence, waiting, waiting && blocked == null, waiting ? blocked : null, [.. pending.Select(p => new ReadinessChangeDto(p.Sequence, p.RecordedAt, p.ActorId, facts(p)))]);
    }
    private static ReadinessFactDto[] Facts(params (string Code, string? Before, string? Now)[] all) => [.. all.Where(f => f.Before != f.Now).Select(f => new ReadinessFactDto(f.Code, f.Before, f.Now))];
}
