using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OpenOn: the event types that open an intervention automatically; AlarmClasses: the alarm classes for ALARM_RAISED (empty = every class).
// AutonomyClass and the ROC texts are the customer's declaration (Provenance UserDeclaredUnverified), never a verified class or certificate.
// Kind: CONFIGURATION (approved -> ACTIVE) or RETIREMENT (approved -> RETIRED, the feature is off again).
public sealed record RemoteOperationProfileDto(Guid Id, Guid VesselId, long Revision, string State, string Kind, string AutonomyClass, string? RocName, string? RocIdentifier,
    string? RocContact, string[] OpenOn, string[] AlarmClasses, int ResponseMinutes, Guid DraftedBy, DateTimeOffset DraftedAt, Guid? ApprovedBy, DateTimeOffset? ApprovedAt,
    uint Version, string Provenance, int OpenDelayMinutes, Guid? OverdueTargetRoleId = null);
// RAD-008-S3: a role the overdue notice may go to (fixed role bundle or published operator role of the tenant). Name: the operator role's name; null for a bundle.
public sealed record RemoteOperationRoleOption(Guid Id, string Code, string? Name);
// InterventionId: the live intervention this event became visible on; OpenedInterventionId: the intervention this event opened.
// OpensAt (RAD-008-S2): a LINK_LOST that waits for the delay of the ACTIVE rule opens an intervention at this time unless the source restores the link first.
public sealed record RemoteOperationEventDto(Guid Id, Guid VesselId, string Type, string Origin, string? Source, string? ExternalId, string? SubjectCode, string? Note,
    DateTimeOffset SourceTime, DateTimeOffset ReceivedAt, Guid RecordedBy, Guid? InterventionId, Guid? OpenedInterventionId, DateTimeOffset? OpensAt = null);
// RAD-008-S2: who was told about an intervention, as closed codes and a count (never names). NO_RECIPIENT: nobody could be told yet.
// RAD-008-S3: an ESCALATION row is one step of the chain; Step numbers them by the time they were raised (1 = first), WaitMinutes is the wait of the
// step's rule now (null when the rule no longer exists or is not in force).
public sealed record RemoteInterventionNoticeDto(string Kind, string State, string? TargetKind, int RecipientCount, DateTimeOffset RaisedAt, DateTimeOffset UpdatedAt,
    int? Step = null, int? WaitMinutes = null);
// Overdue: derived (OPEN or CLAIMED after DueAt). CanClaim/CanClose: the caller's rights on this intervention now (a person only).
public sealed record RemoteOperationInterventionDto(Guid Id, Guid VesselId, string State, string Trigger, string? Summary, Guid? OpeningEventId, string? OpeningType,
    string? OpeningSource, string? OpeningSubject, Guid ProfileId, long ProfileRevision, Guid OpenedBy, DateTimeOffset OpenedAt, DateTimeOffset DueAt, bool Overdue,
    Guid? ClaimedBy, DateTimeOffset? ClaimedAt, Guid? ClosedBy, DateTimeOffset? ClosedAt, string? Reason, string? ActionTaken, string? Recipient, long Revision, uint Version,
    bool CanClaim, bool CanClose, RemoteInterventionNoticeDto[] Notices);
// State: NOT_CONFIGURED (no profile), PENDING_APPROVAL (a draft only) or ACTIVE. Without ACTIVE the feature is off and nothing is shown as normal.
public sealed record RemoteOperationOverview(Guid VesselId, string State, RemoteOperationProfileDto? Active, RemoteOperationProfileDto? Draft,
    RemoteOperationEventDto[] Events, RemoteOperationInterventionDto[] Interventions, int OpenInterventions, int OverdueInterventions, int PendingOpenings,
    bool CanWrite, bool CanConfigure, bool CanApprove, string[] EventTypes, string[] PersonEventTypes, string[] OpeningTypes, int MaxNote, DateTimeOffset Now,
    RemoteOperationRoleOption[]? TargetRoles = null);
public sealed record RemoteOperationProfileOutcome(RemoteOperationProfileDto Profile);
public sealed record RemoteOperationEventOutcome(RemoteOperationEventDto Event, RemoteOperationInterventionDto? Intervention);
public sealed record RemoteOperationInterventionOutcome(RemoteOperationInterventionDto Intervention, RemoteOperationEventDto[] Events);

// Id: the new profile revision. DraftVersion: the version of the open draft this one replaces (required when a draft exists).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationProfileDraftCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string AutonomyClass, [property: JsonRequired] string[] OpenOn,
    [property: JsonRequired] int ResponseMinutes, string[]? AlarmClasses = null, string? RocName = null, string? RocIdentifier = null, string? RocContact = null, uint? DraftVersion = null,
    int OpenDelayMinutes = 0, Guid? OverdueTargetRoleId = null);
// QA S1 m6: a retirement of the ACTIVE profile, approved by a second person like any draft. DraftVersion as for a draft.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationProfileRetireCommand([property: JsonRequired] Guid Id, uint? DraftVersion = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationProfileApproveCommand([property: JsonRequired] uint ExpectedVersion);
// A person's event: OPERATOR_NOTE, or a declared MODE_CHANGE / CONTROL_HANDOVER. SourceTime null = now. InterventionId: the intervention the note is about.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationEventCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Type, string? SubjectCode = null, string? Note = null,
    DateTimeOffset? SourceTime = null, Guid? InterventionId = null);
// A connected system's event; Source + ExternalId identify it (the same event twice is one row).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationIngestCommand([property: JsonRequired] string Source, [property: JsonRequired] string ExternalId, [property: JsonRequired] string Type,
    [property: JsonRequired] DateTimeOffset SourceTime, string? SubjectCode = null, string? Note = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationInterventionOpenCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Summary, Guid? EventId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationInterventionClaimCommand([property: JsonRequired] uint ExpectedVersion);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationInterventionResolveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason, [property: JsonRequired] string ActionTaken);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoteOperationInterventionHandOverCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason, [property: JsonRequired] string Recipient);

// RAD-008-S1 (design note docs/analysis/rad-008-remote-operations-20261230.md §3, §6): the remote operation profile (four eyes), the append-only
// operation event log (person or connected system) and the intervention queue that only a person claims and closes. Nothing is ever sent to a
// vessel or a remote operation centre. Same transport as the PMS commands (CSRF, Idempotency-Key receipt, SERIALIZABLE, attributed audit).
public static class RemoteOperationEndpoints
{
    private const string ReadAction = "RemoteOperationRead", CommandAction = "RemoteOperationCommand", ConfigureAction = "RemoteOperationConfigure", IngestAction = "RemoteOperationIngest";

    private static bool VesselEdit(TrustedActor a, Guid vessel) => a.HasWriteAttribution && (a.TenantWideManage || a.VesselGrants.Any(g => g.VesselId == vessel && g.CanEdit));
    internal static bool CanRead(TrustedActor? a) => a != null && a.CanRead && a.Permissions.Contains(RemoteOperationPolicy.ReadPermission);
    // Writing and configuring are a person's on this vessel; never while impersonating.
    internal static bool CanWrite(TrustedActor? a, Guid vessel) => CanRead(a) && a!.Permissions.Contains(RemoteOperationPolicy.WritePermission) && VesselEdit(a, vessel) && a.ImpersonatorId == null;
    internal static bool CanConfigure(TrustedActor? a, Guid vessel) => CanRead(a) && a!.Permissions.Contains(RemoteOperationPolicy.ConfigurePermission) && VesselEdit(a, vessel) && a.ImpersonatorId == null;
    // A connected system (service or integration principal) sends events of the vessels it is granted; it needs no person's rights. A person never
    // sends integration events (QA S1 M1: 403 integration_actor_required before the transport), so a person cannot forge a source event.
    internal static bool CanIngest(TrustedActor? a, Guid vessel) => a != null && a.CanRead && a.Permissions.Contains(RemoteOperationPolicy.IngestPermission) && VesselEdit(a, vessel) && a.ImpersonatorId == null;

    public static void MapRemoteOperations(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/remote-operations/{vessel:guid}").RequireAuthorization("DirectoryRead");
        g.MapGet("", Overview).WithName("RemoteOperationOverview").Produces<RemoteOperationOverview>().Produces<PmsFailure>(403).Produces<PmsFailure>(404)
            .WithDescription("Profile state (NOT_CONFIGURED / PENDING_APPROVAL / ACTIVE, never shown as normal without an approved profile), the latest 50 events and up to 50 interventions (live first). Overdue is derived.");
        g.MapGet("/interventions/{id:guid}", Intervention).WithName("RemoteOperationInterventionRead").Produces<RemoteOperationInterventionOutcome>().Produces<PmsFailure>(404);
        g.MapPost("/profiles", (Guid vessel, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationProfileDraftCommand>(h, db, vessel, "RemoteOperationProfileDraftSave",
                ConfigureAction, null, null, (a, v) => CanConfigure(a, v), c => c.Id, SaveDraft, ProfileOutcome, humanOnly: true))
            .WithName("RemoteOperationProfileDraftSave").Accepts<RemoteOperationProfileDraftCommand>("application/json").Produces<RemoteOperationProfileOutcome>().Produces<PmsFailure>(400).Produces<PmsFailure>(409)
            .WithDescription("Saves a new DRAFT revision of the vessel's remote operation profile (remoteops.configure). A newer draft discards the open one (DraftVersion required). Idempotency-Key.");
        g.MapPost("/profiles/retire", (Guid vessel, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationProfileRetireCommand>(h, db, vessel, "RemoteOperationProfileRetire",
                ConfigureAction, null, null, (a, v) => CanConfigure(a, v), c => c.Id, Retire, ProfileOutcome, humanOnly: true))
            .WithName("RemoteOperationProfileRetire").Accepts<RemoteOperationProfileRetireCommand>("application/json").Produces<RemoteOperationProfileOutcome>().Produces<PmsFailure>(409).Produces<PmsFailure>(422)
            .WithDescription("Saves a RETIREMENT draft of the ACTIVE profile (remoteops.configure; 422 remote_operations_not_configured without one). When a second person approves it the active revision is SUPERSEDED, the retirement is RETIRED and the feature is NOT_CONFIGURED again.");
        g.MapPost("/profiles/{id:guid}/approve", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationProfileApproveCommand>(h, db, vessel,
                "RemoteOperationProfileApprove", ConfigureAction, id, null, (a, v) => CanConfigure(a, v), _ => id, Approve, ProfileOutcome, humanOnly: true))
            .WithName("RemoteOperationProfileApprove").Accepts<RemoteOperationProfileApproveCommand>("application/json").Produces<RemoteOperationProfileOutcome>().Produces<PmsFailure>(403).Produces<PmsFailure>(409)
            .WithDescription("A second person (remoteops.configure, not the author: 403 separation_of_duties) makes the draft ACTIVE; the previous ACTIVE revision becomes SUPERSEDED.");
        g.MapPost("/events", (Guid vessel, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationEventCommand>(h, db, vessel, "RemoteOperationEventRecord",
                CommandAction, null, null, (a, v) => CanWrite(a, v), c => c.Id, Record, EventOutcome, humanOnly: true))
            .WithName("RemoteOperationEventRecord").Accepts<RemoteOperationEventCommand>("application/json").Produces<RemoteOperationEventOutcome>().Produces<PmsFailure>(400).Produces<PmsFailure>(422)
            .WithDescription("A person records an OPERATOR_NOTE or declares a MODE_CHANGE / CONTROL_HANDOVER (remoteops.write). 422 remote_operations_not_configured without an ACTIVE profile. Events are append-only. Idempotency-Key.");
        g.MapPost("/events/ingest", IngestEntry)
            .WithName("RemoteOperationEventIngest").Accepts<RemoteOperationIngestCommand>("application/json").Produces<RemoteOperationEventOutcome>().Produces<PmsFailure>(400).Produces<PmsFailure>(409).Produces<PmsFailure>(422)
            .WithDescription("A connected system sends one event (remoteops.ingest). Source + ExternalId make it idempotent (the same event again returns the stored row; different content 409 remote_event_conflict). A person gets 403 integration_actor_required. A lost concurrent race is 503 service_unavailable with Retry-After (retry). A match of the ACTIVE rule opens an intervention in the same transaction (a LINK_LOST under a rule with OpenDelayMinutes only waits: the monitor opens it once it lasted that long and was not restored); LINK_RESTORED / ALARM_CLEARED_BY_SOURCE only become visible on it. Nothing is sent back to the vessel.");
        g.MapPost("/interventions", (Guid vessel, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationInterventionOpenCommand>(h, db, vessel,
                "RemoteOperationInterventionOpen", CommandAction, null, null, (a, v) => CanWrite(a, v), c => c.Id, OpenIntervention, InterventionOutcome, humanOnly: true))
            .WithName("RemoteOperationInterventionOpen").Accepts<RemoteOperationInterventionOpenCommand>("application/json").Produces<RemoteOperationInterventionOutcome>().Produces<PmsFailure>(400).Produces<PmsFailure>(422)
            .WithDescription("A person opens an intervention (remoteops.write), optionally from a recorded event. DueAt = now + the ACTIVE profile's response minutes.");
        g.MapPost("/interventions/{id:guid}/claim", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationInterventionClaimCommand>(h, db, vessel,
                "RemoteOperationInterventionClaim", CommandAction, id, null, (a, v) => CanWrite(a, v), _ => id, Claim, InterventionOutcome, humanOnly: true))
            .WithName("RemoteOperationInterventionClaim").Accepts<RemoteOperationInterventionClaimCommand>("application/json").Produces<RemoteOperationInterventionOutcome>().Produces<PmsFailure>(409)
            .WithDescription("A person takes an OPEN intervention. Of two concurrent claims exactly one wins; the other gets 409 version_conflict.");
        g.MapPost("/interventions/{id:guid}/resolve", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationInterventionResolveCommand>(h, db, vessel,
                "RemoteOperationInterventionResolve", CommandAction, id, null, (a, v) => CanWrite(a, v), _ => id, Resolve, InterventionOutcome, humanOnly: true))
            .WithName("RemoteOperationInterventionResolve").Accepts<RemoteOperationInterventionResolveCommand>("application/json").Produces<RemoteOperationInterventionOutcome>().Produces<PmsFailure>(400).Produces<PmsFailure>(403).Produces<PmsFailure>(409)
            .WithDescription("The claimant resolves the intervention with a reason and the action taken (both required, 400 invalid_request when blank; another person 403 intervention_claimant_required).");
        g.MapPost("/interventions/{id:guid}/handover", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<RemoteOperationInterventionHandOverCommand>(h, db, vessel,
                "RemoteOperationInterventionHandOver", CommandAction, id, null, (a, v) => CanWrite(a, v), _ => id, HandOver, InterventionOutcome, humanOnly: true))
            .WithName("RemoteOperationInterventionHandOver").Accepts<RemoteOperationInterventionHandOverCommand>("application/json").Produces<RemoteOperationInterventionOutcome>().Produces<PmsFailure>(400).Produces<PmsFailure>(403).Produces<PmsFailure>(409)
            .WithDescription("The claimant hands the intervention over with a reason and a free-text recipient (both required).");
    }

    // QA S1 M1: the integration transport, never for a person (checked from the trusted membership before anything else of the command).
    private static async Task<IResult> IngestEntry(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        if (PmsCommands.Actor(h) is { } a && CertificateRenewalEndpoints.Human(h, a))
            return await PmsCommands.Fail(h, IngestAction, 403, RemoteOperationPolicy.IntegrationActorRequired);
        return await PmsCommands.Run<RemoteOperationIngestCommand>(h, db, vessel, "RemoteOperationEventIngest", IngestAction, null, null, (x, v) => CanIngest(x, v),
            _ => vessel, Ingest, EventOutcome, retryableConflict: true);
    }

    internal static RemoteOperationProfileDto Dto(RemoteOperationProfile p) => new(p.Id, p.VesselId, p.Revision, p.State, p.Kind, p.AutonomyClass, p.RocName, p.RocIdentifier, p.RocContact,
        RemoteOperationPolicy.Split(p.OpenOn), RemoteOperationPolicy.Split(p.AlarmClasses), p.ResponseMinutes, p.DraftedBy, p.DraftedAt, p.ApprovedBy, p.ApprovedAt, p.Version, p.Provenance,
        p.OpenDelayMinutes, p.OverdueTargetRoleId);
    internal static RemoteOperationEventDto Dto(RemoteOperationEvent e, Guid? opened, DateTimeOffset? opensAt = null) => new(e.Id, e.VesselId, e.Type, e.Origin, e.Source, e.ExternalId,
        e.SubjectCode, e.Note, e.SourceTime, e.ReceivedAt, e.RecordedBy, e.InterventionId, opened, opensAt);
    internal static RemoteInterventionNoticeDto Dto(RemoteInterventionNotice n, int? step = null, int? wait = null) => new(n.Kind, n.State, n.TargetKind, n.RecipientCount, n.RaisedAt, n.UpdatedAt, step, wait);
    // RAD-008-S3: the overdue notice first, then the steps of the chain in the order they were raised.
    private static RemoteInterventionNoticeDto[] NoticeDtos(IEnumerable<RemoteInterventionNotice> notices, IReadOnlyDictionary<Guid, int> waits)
    {
        var rows = notices.OrderBy(n => Array.IndexOf(RemoteOperationPolicy.NoticeKinds, n.Kind)).ThenBy(n => n.RaisedAt).ThenBy(n => n.Id).ToArray();
        var step = 0;
        return [.. rows.Select(n => n.Kind == RemoteOperationPolicy.EscalationNotice
            ? Dto(n, ++step, n.EscalationRuleId is { } r && waits.TryGetValue(r, out var w) ? w : null) : Dto(n))];
    }
    // The wait of the in-force escalation rules named by these notices (for the step label only).
    private static async Task<Dictionary<Guid, int>> StepWaits(PoseidonDbContext db, IEnumerable<RemoteInterventionNotice> notices, CancellationToken ct)
    {
        var ids = notices.Where(n => n.EscalationRuleId != null).Select(n => n.EscalationRuleId!.Value).Distinct().ToArray();
        return ids.Length == 0 ? [] : await db.NotificationEscalationRules.AsNoTracking().Where(r => ids.Contains(r.Id) && r.Active).ToDictionaryAsync(r => r.Id, r => r.WaitMinutes, ct);
    }
    // RAD-008-S3: the roles an overdue notice may go to now: the fixed role bundles and the published, not retired operator roles of the tenant.
    internal static async Task<RemoteOperationRoleOption[]> TargetRoles(PoseidonDbContext db, CancellationToken ct)
    {
        var operatorRoles = await db.TenantRoles.AsNoTracking().Where(r => r.PublishedRevision != null && r.RetiredAt == null && r.Provenance == "Operator")
            .OrderBy(r => r.Code).Take(TenantRolePolicy.MaximumRolesPerTenant).Select(r => new { r.Id, r.Code, r.Name }).ToArrayAsync(ct);
        return [.. MembershipRoleBundles.All.Select(b => new RemoteOperationRoleOption(b.RoleId, b.Code, null)),
            .. operatorRoles.Where(r => MembershipRoleBundles.All.All(b => b.RoleId != r.Id)).Select(r => new RemoteOperationRoleOption(r.Id, r.Code, r.Name))];
    }
    internal static async Task<bool> LiveRole(PoseidonDbContext db, Guid role, CancellationToken ct) =>
        MembershipRoleBundles.All.Any(b => b.RoleId == role) ||
        await db.TenantRoles.AsNoTracking().AnyAsync(r => r.Id == role && r.PublishedRevision != null && r.RetiredAt == null && r.Provenance == "Operator", ct);
    internal static RemoteOperationInterventionDto Dto(InterventionRequest i, DateTimeOffset now, TrustedActor? a, bool human, IEnumerable<RemoteInterventionNotice>? notices = null,
        IReadOnlyDictionary<Guid, int>? waits = null) => new(i.Id, i.VesselId, i.State, i.Trigger, i.Summary,
        i.OpeningEventId, i.OpeningType, i.OpeningSource, i.OpeningSubject, i.ProfileId, i.ProfileRevision, i.OpenedBy, i.OpenedAt, i.DueAt,
        RemoteOperationPolicy.Overdue(i.State, i.DueAt, now), i.ClaimedBy, i.ClaimedAt, i.ClosedBy, i.ClosedAt, i.Reason, i.ActionTaken, i.Recipient, i.Revision, i.Version,
        human && CanWrite(a, i.VesselId) && RemoteOperationPolicy.CanClaim(i.State) == null,
        human && CanWrite(a, i.VesselId) && a != null && RemoteOperationPolicy.CanClose(i.State, i.ClaimedBy, a.Id) == null,
        NoticeDtos((notices ?? []).Where(n => n.InterventionId == i.Id), waits ?? new Dictionary<Guid, int>()));

    private static async Task<RemoteInterventionNotice[]> Notices(PoseidonDbContext db, Guid vessel, Guid[] interventions, CancellationToken ct) =>
        interventions.Length == 0 ? [] : await db.RemoteInterventionNotices.AsNoTracking().Where(n => n.VesselId == vessel && interventions.Contains(n.InterventionId)).ToArrayAsync(ct);

    // RAD-008-S2: the LINK_LOST events that wait for the ACTIVE rule to open them: received while the LINK_LOST rule was in force without a break
    // (QA S2 #2: a newer revision never drops a loss that waited under the previous one, also when it has no delay any more), opened nothing,
    // became visible on nothing, were not restored by the same source since, and no intervention covers them. QA S2 #1: every condition is in SQL
    // before the bound, so restored losses can never fill it and hide a later one. QA S2 #3: a person's intervention covers only the loss it was
    // opened from; a rule's intervention of the same source covers while live and when it was opened or closed after the loss arrived.
    // The oldest first. Shared by the overview (OpensAt) and the monitor (which opens the due ones).
    internal static async Task<(RemoteOperationEvent Event, DateTimeOffset OpensAt)[]> PendingLosses(PoseidonDbContext db, RemoteOperationProfile profile, int take, CancellationToken ct)
    {
        if (!RemoteOperationPolicy.Split(profile.OpenOn).Contains(RemoteOperationPolicy.LinkLost) || profile.ApprovedAt == null) return [];
        var vessel = profile.VesselId;
        var since = await LinkRuleSince(db, profile, ct);
        string lost = RemoteOperationPolicy.LinkLost, restored = RemoteOperationPolicy.LinkRestored, rule = RemoteOperationPolicy.RuleTrigger; var live = RemoteOperationPolicy.Live;
        var losses = await db.RemoteOperationEvents.AsNoTracking().Where(e => e.VesselId == vessel && e.Type == lost && e.Origin == RemoteOperationPolicy.Integration &&
                e.InterventionId == null && e.ReceivedAt >= since && !db.InterventionRequests.Any(i => i.VesselId == vessel && i.OpeningEventId == e.Id) &&
                !db.RemoteOperationEvents.Any(r => r.VesselId == vessel && r.Type == restored && r.Source == e.Source && r.SourceTime >= e.SourceTime) &&
                !db.InterventionRequests.Any(i => i.VesselId == vessel && i.Trigger == rule && i.OpeningType == lost && i.OpeningSource == e.Source &&
                    (live.Contains(i.State) || i.OpenedAt >= e.ReceivedAt || i.ClosedAt >= e.ReceivedAt)))
            .OrderBy(e => e.SourceTime).ThenBy(e => e.Id).Take(take).ToArrayAsync(ct);
        return [.. losses.Select(e => (e, RemoteOperationPolicy.OpensAt(e.SourceTime, profile.OpenDelayMinutes)))];
    }

    // When the LINK_LOST rule came into force without a break up to the ACTIVE revision: the earliest approval of the run of approved configurations
    // that all open on LINK_LOST, ending at a retirement or a configuration without that rule.
    private static async Task<DateTimeOffset> LinkRuleSince(PoseidonDbContext db, RemoteOperationProfile active, CancellationToken ct)
    {
        string[] approved = [RemoteOperationPolicy.Active, RemoteOperationPolicy.Superseded, RemoteOperationPolicy.Retired];
        var history = await db.RemoteOperationProfiles.AsNoTracking().Where(p => p.VesselId == active.VesselId && approved.Contains(p.State) && p.ApprovedAt != null && p.ApprovedAt <= active.ApprovedAt)
            .OrderByDescending(p => p.ApprovedAt).ThenByDescending(p => p.Revision).Select(p => new { p.Kind, p.OpenOn, p.ApprovedAt }).ToArrayAsync(ct);
        var since = active.ApprovedAt!.Value;
        foreach (var p in history)
        {
            if (p.Kind != RemoteOperationPolicy.ConfigurationKind || !RemoteOperationPolicy.Split(p.OpenOn).Contains(RemoteOperationPolicy.LinkLost)) break;
            since = p.ApprovedAt!.Value;
        }
        return since;
    }

    private static async Task<IResult?> ReadGate(HttpContext h, PoseidonDbContext db, Guid vessel, Guid? id = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Count != 0) return await PmsCommands.Fail(h, ReadAction, 400, "invalid_query", id);
        var actor = PmsCommands.Actor(h);
        if (!CanRead(actor) || db.TenantId != actor!.TenantId) return await PmsCommands.Fail(h, ReadAction, 403, "permission_denied", id);
        if (!await PmsCommands.InScope(db, actor, vessel, h.RequestAborted)) return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        return null;
    }

    private static Task<RemoteOperationProfile?> ActiveProfile(PoseidonDbContext db, Guid vessel, CancellationToken ct) =>
        db.RemoteOperationProfiles.SingleOrDefaultAsync(p => p.VesselId == vessel && p.State == RemoteOperationPolicy.Active, ct);

    // The intervention each event opened (OpeningEventId), for the listed events only.
    private static async Task<Dictionary<Guid, Guid>> Opened(PoseidonDbContext db, Guid vessel, Guid[] events, CancellationToken ct) =>
        events.Length == 0 ? [] : (await db.InterventionRequests.AsNoTracking().Where(i => i.VesselId == vessel && i.OpeningEventId != null && events.Contains(i.OpeningEventId!.Value))
            .Select(i => new { Event = i.OpeningEventId!.Value, i.Id }).ToArrayAsync(ct)).GroupBy(x => x.Event).ToDictionary(x => x.Key, x => x.First().Id);

    private static async Task<IResult> Overview(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        if (await ReadGate(h, db, vessel) is { } denied) return denied;
        var ct = h.RequestAborted; var now = PmsCommands.Now(h); var a = PmsCommands.Actor(h)!; var human = CertificateRenewalEndpoints.Human(h, a);
        var profiles = await db.RemoteOperationProfiles.AsNoTracking().Where(p => p.VesselId == vessel && (p.State == RemoteOperationPolicy.Active || p.State == RemoteOperationPolicy.Draft))
            .ToArrayAsync(ct);
        var active = profiles.SingleOrDefault(p => p.State == RemoteOperationPolicy.Active); var draft = profiles.SingleOrDefault(p => p.State == RemoteOperationPolicy.Draft);
        var events = await db.RemoteOperationEvents.AsNoTracking().Where(e => e.VesselId == vessel).OrderByDescending(e => e.ReceivedAt).ThenByDescending(e => e.Id)
            .Take(RemoteOperationPolicy.MaxTake).ToArrayAsync(ct);
        var opened = await Opened(db, vessel, [.. events.Select(e => e.Id)], ct);
        var live = RemoteOperationPolicy.Live;
        var interventions = await db.InterventionRequests.AsNoTracking().Where(i => i.VesselId == vessel)
            .OrderBy(i => i.State == RemoteOperationPolicy.Resolved || i.State == RemoteOperationPolicy.HandedOver).ThenByDescending(i => i.OpenedAt).ThenByDescending(i => i.Id)
            .Take(RemoteOperationPolicy.MaxTake).ToArrayAsync(ct);
        var open = await db.InterventionRequests.AsNoTracking().CountAsync(i => i.VesselId == vessel && live.Contains(i.State), ct);
        var overdue = await db.InterventionRequests.AsNoTracking().CountAsync(i => i.VesselId == vessel && live.Contains(i.State) && i.DueAt < now, ct);
        var pending = active == null ? [] : await PendingLosses(db, active, RemoteOperationPolicy.MaxPending, ct);
        var opensAt = pending.ToDictionary(x => x.Event.Id, x => x.OpensAt);
        var notices = await Notices(db, vessel, [.. interventions.Select(i => i.Id)], ct);
        var waits = await StepWaits(db, notices, ct);
        var configure = human && CanConfigure(a, vessel);
        var roles = configure ? await TargetRoles(db, ct) : null;
        await PmsCommands.Audit(h, ReadAction, "Success", vessel);
        return Results.Json(new RemoteOperationOverview(vessel, RemoteOperationPolicy.OverviewState(active != null, draft != null), active == null ? null : Dto(active),
            draft == null ? null : Dto(draft), [.. events.Select(e => Dto(e, opened.TryGetValue(e.Id, out var o) ? o : null, opensAt.TryGetValue(e.Id, out var at) ? at : null))],
            [.. interventions.Select(i => Dto(i, now, a, human, notices, waits))], open, overdue, pending.Length, human && CanWrite(a, vessel), configure, configure && draft != null && draft.DraftedBy != a.Id,
            RemoteOperationPolicy.EventTypes, RemoteOperationPolicy.PersonTypes, RemoteOperationPolicy.OpeningTypes, RemoteOperationPolicy.MaxNote, now, roles), PmsCommands.Json);
    }

    private static async Task<IResult> Intervention(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        if (await ReadGate(h, db, vessel, id) is { } denied) return denied;
        if (await InterventionOutcome(db, PmsCommands.Actor(h)!, vessel, id, h, h.RequestAborted) is not RemoteOperationInterventionOutcome o)
            return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        await PmsCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(o, PmsCommands.Json);
    }

    private static async Task<object?> ProfileOutcome(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, HttpContext h, CancellationToken ct) =>
        await db.RemoteOperationProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == id, ct) is { } p ? new RemoteOperationProfileOutcome(Dto(p)) : null;

    private static async Task<object?> EventOutcome(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, HttpContext h, CancellationToken ct)
    {
        var e = await db.RemoteOperationEvents.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (e == null) return null;
        var opened = await db.InterventionRequests.AsNoTracking().Where(i => i.VesselId == vessel && i.OpeningEventId == id).OrderBy(i => i.OpenedAt).FirstOrDefaultAsync(ct);
        var linked = opened ?? (e.InterventionId is { } link ? await db.InterventionRequests.AsNoTracking().SingleOrDefaultAsync(i => i.VesselId == vessel && i.Id == link, ct) : null);
        var human = CertificateRenewalEndpoints.Human(h, actor);
        var notices = linked == null ? [] : await Notices(db, vessel, [linked.Id], ct);
        return new RemoteOperationEventOutcome(Dto(e, opened?.Id), linked == null ? null : Dto(linked, PmsCommands.Now(h), actor, human, notices, await StepWaits(db, notices, ct)));
    }

    private static async Task<object?> InterventionOutcome(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, HttpContext h, CancellationToken ct)
    {
        var i = await db.InterventionRequests.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (i == null) return null;
        var events = await db.RemoteOperationEvents.AsNoTracking().Where(e => e.VesselId == vessel && (e.InterventionId == id || e.Id == i.OpeningEventId))
            .OrderBy(e => e.ReceivedAt).ThenBy(e => e.Id).Take(RemoteOperationPolicy.MaxInterventionEvents).ToArrayAsync(ct);
        var notices = await Notices(db, vessel, [i.Id], ct);
        return new RemoteOperationInterventionOutcome(Dto(i, PmsCommands.Now(h), actor, CertificateRenewalEndpoints.Human(h, actor), notices, await StepWaits(db, notices, ct)),
            [.. events.Select(e => Dto(e, e.Id == i.OpeningEventId ? i.Id : null))]);
    }

    // Rights are read again from the current membership just before a person's decision is committed (as the RAD-007-S3 confirmation).
    private static async Task<PmsOutcome?> Recheck<T>(PmsContext<T> c, Func<TrustedActor, Guid, bool> allowed)
    {
        try
        {
            if (await MembershipSessionGate.RecheckAsync(c.Http, c.Ct) is not { } live || !allowed(live, c.Vessel) || !await PmsCommands.InScope(c.Db, live, c.Vessel, c.Ct))
                return PmsOutcome.Fail(403, "permission_denied");
            return null;
        }
        // QA S1 m2: a serialization failure or deadlock of the recheck is a conflict of this transaction, never an outage.
        catch (Exception ex) when (PostgresFailure.IsConflict(ex)) { return PmsOutcome.Fail(409, "version_conflict"); }
        catch (Exception ex) when (ex is not AuditUnavailableException && !c.Ct.IsCancellationRequested && MembershipSessionGate.StateUnavailable(ex))
        { return PmsOutcome.Fail(503, "service_unavailable"); }
    }

    private static async Task<PmsOutcome> SaveDraft(PmsContext<RemoteOperationProfileDraftCommand> c)
    {
        var cmd = c.Command; var db = c.Db;
        if (cmd.Id == Guid.Empty) return PmsOutcome.Fail(400, "invalid_request");
        var errors = RemoteOperationPolicy.ValidateProfile(cmd.AutonomyClass, cmd.RocName, cmd.RocIdentifier, cmd.RocContact, cmd.OpenOn, cmd.AlarmClasses, cmd.ResponseMinutes, cmd.OpenDelayMinutes,
            cmd.OverdueTargetRoleId);
        if (errors.Count == 0 && cmd.OverdueTargetRoleId is { } role && !await LiveRole(db, role, c.Ct)) errors["overdueTargetRoleId"] = ["unavailable"];
        if (errors.Count > 0) return PmsOutcome.Invalid(errors);
        if (await NextRevision(c, cmd.Id, cmd.DraftVersion) is not { } revision) return PmsOutcome.Fail(409, "version_conflict");
        db.RemoteOperationProfiles.Add(new RemoteOperationProfile
        {
            TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = cmd.Id, Revision = revision, State = RemoteOperationPolicy.Draft, Kind = RemoteOperationPolicy.ConfigurationKind,
            AutonomyClass = RemoteOperationPolicy.Text(cmd.AutonomyClass, RemoteOperationPolicy.MaxCode)!, RocName = RemoteOperationPolicy.Text(cmd.RocName, RemoteOperationPolicy.MaxText),
            RocIdentifier = RemoteOperationPolicy.Text(cmd.RocIdentifier, RemoteOperationPolicy.MaxText), RocContact = RemoteOperationPolicy.Text(cmd.RocContact, RemoteOperationPolicy.MaxContact),
            OpenOn = RemoteOperationPolicy.OpenOn(cmd.OpenOn)!, AlarmClasses = RemoteOperationPolicy.AlarmClasses(cmd.AlarmClasses)!, ResponseMinutes = cmd.ResponseMinutes,
            OpenDelayMinutes = cmd.OpenDelayMinutes, OverdueTargetRoleId = cmd.OverdueTargetRoleId, DraftedBy = c.Actor.Id, DraftedAt = c.Now, Provenance = RemoteOperationPolicy.Provenance,
        });
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(cmd.Id, revision);
    }

    // A newer draft replaces the open one the person saw (DraftVersion); it is kept as DISCARDED (revisions are never deleted). Null = conflict.
    private static async Task<long?> NextRevision<T>(PmsContext<T> c, Guid id, uint? draftVersion)
    {
        var db = c.Db;
        if (id == Guid.Empty || await db.RemoteOperationProfiles.AnyAsync(p => p.Id == id, c.Ct)) return null;
        var open = await db.RemoteOperationProfiles.SingleOrDefaultAsync(p => p.VesselId == c.Vessel && p.State == RemoteOperationPolicy.Draft, c.Ct);
        if (open != null)
        {
            if (draftVersion != open.Version) return null;
            open.State = RemoteOperationPolicy.Discarded;
            await db.SaveChangesAsync(c.Ct);
        }
        else if (draftVersion != null) return null;
        return (await db.RemoteOperationProfiles.Where(p => p.VesselId == c.Vessel).MaxAsync(p => (long?)p.Revision, c.Ct) ?? 0) + 1;
    }

    // The retirement keeps the content of the active revision it retires (for the record); only its kind differs.
    private static async Task<PmsOutcome> Retire(PmsContext<RemoteOperationProfileRetireCommand> c)
    {
        var cmd = c.Command; var db = c.Db;
        if (cmd.Id == Guid.Empty) return PmsOutcome.Fail(400, "invalid_request");
        if (await ActiveProfile(db, c.Vessel, c.Ct) is not { } active) return PmsOutcome.Fail(422, RemoteOperationPolicy.NotConfiguredCode);
        if (await NextRevision(c, cmd.Id, cmd.DraftVersion) is not { } revision) return PmsOutcome.Fail(409, "version_conflict");
        db.RemoteOperationProfiles.Add(new RemoteOperationProfile
        {
            TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = cmd.Id, Revision = revision, State = RemoteOperationPolicy.Draft, Kind = RemoteOperationPolicy.RetirementKind,
            AutonomyClass = active.AutonomyClass, RocName = active.RocName, RocIdentifier = active.RocIdentifier, RocContact = active.RocContact, OpenOn = active.OpenOn,
            AlarmClasses = active.AlarmClasses, ResponseMinutes = active.ResponseMinutes, OpenDelayMinutes = active.OpenDelayMinutes, OverdueTargetRoleId = active.OverdueTargetRoleId, DraftedBy = c.Actor.Id, DraftedAt = c.Now, Provenance = RemoteOperationPolicy.Provenance,
        });
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(cmd.Id, revision);
    }

    private static async Task<PmsOutcome> Approve(PmsContext<RemoteOperationProfileApproveCommand> c)
    {
        var db = c.Db; var id = c.RouteId!.Value;
        var draft = await db.RemoteOperationProfiles.SingleOrDefaultAsync(p => p.VesselId == c.Vessel && p.Id == id, c.Ct);
        if (draft == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (draft.Version != c.Command.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        switch (RemoteOperationPolicy.CanApprove(draft.State, draft.DraftedBy, c.Actor.Id))
        {
            case RemoteOperationPolicy.SeparationOfDuties: return PmsOutcome.Fail(403, RemoteOperationPolicy.SeparationOfDuties);
            case { } refused: return PmsOutcome.Fail(409, refused);
        }
        var previous = await ActiveProfile(db, c.Vessel, c.Ct);
        // A retirement retires the active revision; without one there is nothing to switch off.
        if (draft.Kind == RemoteOperationPolicy.RetirementKind && previous == null) return PmsOutcome.Fail(422, RemoteOperationPolicy.NotConfiguredCode);
        if (await Recheck(c, CanConfigure) is { } denied) return denied;
        // RAD-008-S3 (QA S3 #4: after the right is read again): a role retired since the draft was saved is not approved as the overdue target.
        if (draft.Kind == RemoteOperationPolicy.ConfigurationKind && draft.OverdueTargetRoleId is { } role && !await LiveRole(db, role, c.Ct))
            return PmsOutcome.Invalid(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["overdueTargetRoleId"] = ["unavailable"] });
        // The previous approved revision is superseded first (one ACTIVE per vessel), then the draft becomes ACTIVE (or RETIRED), in one transaction.
        if (previous != null)
        {
            previous.State = RemoteOperationPolicy.Superseded;
            await db.SaveChangesAsync(c.Ct);
        }
        db.Entry(draft).Property(p => p.Version).OriginalValue = c.Command.ExpectedVersion;
        draft.State = RemoteOperationPolicy.Approved(draft.Kind); draft.ApprovedBy = c.Actor.Id; draft.ApprovedAt = c.Now;
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(draft.Id, draft.Revision);
    }

    private static RemoteOperationEvent NewEvent<T>(PmsContext<T> c, Guid id, string origin, string type, string? source, string? externalId, string? subject, string? note,
        DateTimeOffset sourceTime) => new()
    {
        TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = id, Type = type, Origin = origin, Source = source, ExternalId = externalId, SubjectCode = subject,
        Note = RemoteOperationPolicy.Text(note, RemoteOperationPolicy.MaxNote), SourceTime = sourceTime, ReceivedAt = c.Now, RecordedBy = c.Actor.Id,
    };

    private static async Task<PmsOutcome> Record(PmsContext<RemoteOperationEventCommand> c)
    {
        var cmd = c.Command; var db = c.Db;
        if (cmd.Id == Guid.Empty) return PmsOutcome.Fail(400, "invalid_request");
        if (await ActiveProfile(db, c.Vessel, c.Ct) == null) return PmsOutcome.Fail(422, RemoteOperationPolicy.NotConfiguredCode);
        var errors = RemoteOperationPolicy.ValidateEvent(RemoteOperationPolicy.Person, cmd.Type, cmd.SubjectCode, cmd.Note, null, null, cmd.SourceTime, c.Now);
        if (errors.Count > 0) return PmsOutcome.Invalid(errors);
        if (cmd.InterventionId is { } about && !await db.InterventionRequests.AnyAsync(i => i.VesselId == c.Vessel && i.Id == about, c.Ct))
            return PmsOutcome.Fail(404, "resource_not_found");
        if (await db.RemoteOperationEvents.AnyAsync(e => e.Id == cmd.Id, c.Ct)) return PmsOutcome.Fail(409, "version_conflict");
        var e = NewEvent(c, cmd.Id, RemoteOperationPolicy.Person, cmd.Type, null, null, cmd.SubjectCode, cmd.Note, RemoteOperationPolicy.Utc(cmd.SourceTime ?? c.Now));
        e.InterventionId = cmd.InterventionId;
        db.RemoteOperationEvents.Add(e);
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(e.Id, 1);
    }

    private static async Task<PmsOutcome> Ingest(PmsContext<RemoteOperationIngestCommand> c)
    {
        var cmd = c.Command; var db = c.Db;
        var profile = await ActiveProfile(db, c.Vessel, c.Ct);
        if (profile == null) return PmsOutcome.Fail(422, RemoteOperationPolicy.NotConfiguredCode);
        var errors = RemoteOperationPolicy.ValidateEvent(RemoteOperationPolicy.Integration, cmd.Type, cmd.SubjectCode, cmd.Note, cmd.Source, cmd.ExternalId, cmd.SourceTime, c.Now);
        if (errors.Count > 0) return PmsOutcome.Invalid(errors);
        var note = RemoteOperationPolicy.Text(cmd.Note, RemoteOperationPolicy.MaxNote); var sourceTime = RemoteOperationPolicy.Utc(cmd.SourceTime);
        // The same external event again (same source and external id of this vessel) is the stored row: no second event and no second intervention.
        // Other content under the same external id is refused. QA S1 M4: the row id is random, so nobody can take an event's id in advance.
        var existing = await db.RemoteOperationEvents.AsNoTracking().SingleOrDefaultAsync(e => e.VesselId == c.Vessel && e.Source == cmd.Source && e.ExternalId == cmd.ExternalId, c.Ct);
        if (existing != null)
            return existing.Type == cmd.Type && existing.SubjectCode == cmd.SubjectCode && existing.Note == note && RemoteOperationPolicy.SameTime(existing.SourceTime, sourceTime)
                ? PmsOutcome.Ok(existing.Id, 1) : PmsOutcome.Fail(409, RemoteOperationPolicy.EventConflict);
        var e = NewEvent(c, Guid.NewGuid(), RemoteOperationPolicy.Integration, cmd.Type, cmd.Source, cmd.ExternalId, cmd.SubjectCode, cmd.Note, sourceTime);
        var live = RemoteOperationPolicy.Live;
        if (RemoteOperationPolicy.Counterpart(cmd.Type) is { } counterpart)
        {
            // A restored link or a cleared alarm never closes anything: it only becomes visible on the live intervention of the same source.
            e.InterventionId = await db.InterventionRequests.Where(i => i.VesselId == c.Vessel && live.Contains(i.State) && i.OpeningType == counterpart && i.OpeningSource == cmd.Source &&
                    (cmd.SubjectCode == null || i.OpeningSubject == cmd.SubjectCode))
                .OrderByDescending(i => i.OpenedAt).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(c.Ct);
        }
        InterventionRequest? opened = null;
        if (RemoteOperationPolicy.Opens(profile.OpenOn, profile.AlarmClasses, cmd.Type, cmd.SubjectCode))
        {
            // The same situation of the same source that is still live is not opened twice: the event becomes visible on it.
            var same = await db.InterventionRequests.Where(i => i.VesselId == c.Vessel && live.Contains(i.State) && i.OpeningType == cmd.Type && i.OpeningSource == cmd.Source &&
                    i.OpeningSubject == cmd.SubjectCode).OrderByDescending(i => i.OpenedAt).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(c.Ct);
            if (same != null) e.InterventionId = same;
            // RAD-008-S2: with a delay the loss is only recorded; RemoteOperationMonitor opens it once it lasted the delay and was not restored.
            else if (!RemoteOperationPolicy.OpensLater(profile.OpenDelayMinutes, cmd.Type)) opened = RuleIntervention(profile, e, c.Actor.Id, c.Now);
        }
        db.RemoteOperationEvents.Add(e);
        if (opened != null) db.InterventionRequests.Add(opened);
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(e.Id, 1);
    }

    // An intervention the ACTIVE rule opens from an event (at ingest, or later by the monitor for a delayed LINK_LOST).
    internal static InterventionRequest RuleIntervention(RemoteOperationProfile profile, RemoteOperationEvent e, Guid openedBy, DateTimeOffset now) => new()
    {
        TenantId = profile.TenantId, VesselId = profile.VesselId, Id = Guid.NewGuid(), State = RemoteOperationPolicy.Open, Trigger = RemoteOperationPolicy.RuleTrigger,
        OpeningEventId = e.Id, OpeningType = e.Type, OpeningSource = e.Source, OpeningSubject = e.SubjectCode, ProfileId = profile.Id, ProfileRevision = profile.Revision,
        OpenedBy = openedBy, OpenedAt = now, DueAt = RemoteOperationPolicy.Due(now, profile.ResponseMinutes), Revision = 1,
    };

    private static async Task<PmsOutcome> OpenIntervention(PmsContext<RemoteOperationInterventionOpenCommand> c)
    {
        var cmd = c.Command; var db = c.Db;
        if (cmd.Id == Guid.Empty || RemoteOperationPolicy.Text(cmd.Summary, RemoteOperationPolicy.MaxSummary) is not { } summary) return PmsOutcome.Fail(400, "invalid_request");
        var profile = await ActiveProfile(db, c.Vessel, c.Ct);
        if (profile == null) return PmsOutcome.Fail(422, RemoteOperationPolicy.NotConfiguredCode);
        RemoteOperationEvent? from = null;
        if (cmd.EventId is { } eventId && (from = await db.RemoteOperationEvents.AsNoTracking().SingleOrDefaultAsync(e => e.VesselId == c.Vessel && e.Id == eventId, c.Ct)) == null)
            return PmsOutcome.Fail(404, "resource_not_found");
        if (await db.InterventionRequests.AnyAsync(i => i.Id == cmd.Id, c.Ct)) return PmsOutcome.Fail(409, "version_conflict");
        db.InterventionRequests.Add(new InterventionRequest
        {
            TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = cmd.Id, State = RemoteOperationPolicy.Open, Trigger = RemoteOperationPolicy.PersonTrigger, Summary = summary,
            OpeningEventId = from?.Id, OpeningType = from?.Type, OpeningSource = from?.Source, OpeningSubject = from?.SubjectCode, ProfileId = profile.Id, ProfileRevision = profile.Revision,
            OpenedBy = c.Actor.Id, OpenedAt = c.Now, DueAt = RemoteOperationPolicy.Due(c.Now, profile.ResponseMinutes), Revision = 1,
        });
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(cmd.Id, 1);
    }

    // The intervention at the version the person saw, while the feature is configured.
    private static async Task<(InterventionRequest? Row, PmsOutcome? Failure)> Live<T>(PmsContext<T> c, uint expected)
    {
        if (await ActiveProfile(c.Db, c.Vessel, c.Ct) == null) return (null, PmsOutcome.Fail(422, RemoteOperationPolicy.NotConfiguredCode));
        var row = await c.Db.InterventionRequests.SingleOrDefaultAsync(i => i.VesselId == c.Vessel && i.Id == c.RouteId!.Value, c.Ct);
        if (row == null) return (null, PmsOutcome.Fail(404, "resource_not_found"));
        if (row.Version != expected) return (null, PmsOutcome.Fail(409, "version_conflict"));
        return (row, null);
    }
    private static PmsOutcome? Closable(InterventionRequest row, Guid actor) => RemoteOperationPolicy.CanClose(row.State, row.ClaimedBy, actor) switch
    {
        null => null,
        RemoteOperationPolicy.ClaimantRequired => PmsOutcome.Fail(403, RemoteOperationPolicy.ClaimantRequired),
        var refused => PmsOutcome.Fail(409, refused),
    };

    private static async Task<PmsOutcome> Claim(PmsContext<RemoteOperationInterventionClaimCommand> c)
    {
        var (row, failure) = await Live(c, c.Command.ExpectedVersion);
        if (failure != null) return failure;
        if (RemoteOperationPolicy.CanClaim(row!.State) is { } refused) return PmsOutcome.Fail(409, refused);
        if (await Recheck(c, CanWrite) is { } denied) return denied;
        c.Db.Entry(row).Property(i => i.Version).OriginalValue = c.Command.ExpectedVersion;
        row.State = RemoteOperationPolicy.Claimed; row.ClaimedBy = c.Actor.Id; row.ClaimedAt = c.Now; row.Revision = checked(row.Revision + 1);
        await c.Db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<PmsOutcome> Resolve(PmsContext<RemoteOperationInterventionResolveCommand> c)
    {
        var cmd = c.Command;
        if (RemoteOperationPolicy.Text(cmd.Reason, RemoteOperationPolicy.MaxReason) is not { } reason ||
            RemoteOperationPolicy.Text(cmd.ActionTaken, RemoteOperationPolicy.MaxActionTaken) is not { } action) return PmsOutcome.Fail(400, "invalid_request");
        var (row, failure) = await Live(c, cmd.ExpectedVersion);
        if (failure != null) return failure;
        if (Closable(row!, c.Actor.Id) is { } refused) return refused;
        if (await Recheck(c, CanWrite) is { } denied) return denied;
        c.Db.Entry(row!).Property(i => i.Version).OriginalValue = cmd.ExpectedVersion;
        row!.State = RemoteOperationPolicy.Resolved; row.ClosedBy = c.Actor.Id; row.ClosedAt = c.Now; row.Reason = reason; row.ActionTaken = action; row.Revision = checked(row.Revision + 1);
        await c.Db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(row.Id, row.Revision);
    }

    private static async Task<PmsOutcome> HandOver(PmsContext<RemoteOperationInterventionHandOverCommand> c)
    {
        var cmd = c.Command;
        if (RemoteOperationPolicy.Text(cmd.Reason, RemoteOperationPolicy.MaxReason) is not { } reason ||
            RemoteOperationPolicy.Text(cmd.Recipient, RemoteOperationPolicy.MaxRecipient) is not { } recipient) return PmsOutcome.Fail(400, "invalid_request");
        var (row, failure) = await Live(c, cmd.ExpectedVersion);
        if (failure != null) return failure;
        if (Closable(row!, c.Actor.Id) is { } refused) return refused;
        if (await Recheck(c, CanWrite) is { } denied) return denied;
        c.Db.Entry(row!).Property(i => i.Version).OriginalValue = cmd.ExpectedVersion;
        row!.State = RemoteOperationPolicy.HandedOver; row.ClosedBy = c.Actor.Id; row.ClosedAt = c.Now; row.Reason = reason; row.Recipient = recipient; row.Revision = checked(row.Revision + 1);
        await c.Db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(row.Id, row.Revision);
    }
}
