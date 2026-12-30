using System.Data;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// RAD-008-S2 operator settings. The company decides the rule (profile delay, response minutes, escalation rules); the operator only decides how often
// the server looks. On unless the operator stops it: an approved profile works without any server setting.
public sealed class RemoteOperationMonitorSettings
{
    public bool Enabled { get; set; } = true;
    public int EvaluateSeconds { get; set; } = 60;
    internal RemoteOperationMonitorSettings Validated() => EvaluateSeconds is >= 15 and <= 3600 ? this : throw new InvalidOperationException("RemoteOperations:Monitor:EvaluateSeconds is outside 15-3600.");
}

internal sealed record RemoteOperationMonitorRun(int Opened, int Told, int Escalated, int WithoutRecipient, int Errored)
{
    internal static readonly RemoteOperationMonitorRun None = new(0, 0, 0, 0, 0);
    internal RemoteOperationMonitorRun Plus(RemoteOperationMonitorRun o) => new(Opened + o.Opened, Told + o.Told, Escalated + o.Escalated, WithoutRecipient + o.WithoutRecipient, Errored + o.Errored);
}

// RAD-008-S2 (design note docs/analysis/rad-008-remote-operations-20261230.md §3): for the vessels with an ACTIVE remote operation profile it
// 1. opens the intervention of a LINK_LOST that lasted the delay of the rule and was not restored by the same source,
// 2. tells the people who may act on the vessel once that an intervention is past its response time (in-app),
// 3. passes an unclaimed intervention on to the target of each in-force company escalation rule whose wait elapsed (UXF-10; RAD-008-S3 chain,
//    NotificationEscalationRulePolicy.DueInterventionSteps), one step per rule.
// It never claims, resolves or hands over an intervention, sends nothing to a vessel or a remote operation centre, and an unknown or unavailable target
// is recorded as NO_RECIPIENT on the intervention instead of being dropped. Each step is one audited SERIALIZABLE transaction; unique keys make a restart,
// a second instance and a repeated run harmless.
public sealed class RemoteOperationMonitor(DueNoticeDatabase database, RemoteOperationMonitorSettings options, FederationSettings settings, TimeProvider time,
    ILogger<RemoteOperationMonitor> logger) : BackgroundService
{
    public const string ActorId = "system:remote-operations";
    // A bound for one tenant in one run; the rest follows in the next run.
    internal const int MaxPerRun = 500;
    private static readonly TimeSpan FirstRun = TimeSpan.FromSeconds(20);

    internal async Task<RemoteOperationMonitorRun> RunOnceAsync(CancellationToken ct)
    {
        Guid[] tenants;
        await using (var scan = database.Open(Guid.Empty, ActorId))
        {
            if (scan == null) return RemoteOperationMonitorRun.None;
            tenants = await scan.RemoteOperationProfiles.IgnoreQueryFilters().AsNoTracking().Where(p => p.State == RemoteOperationPolicy.Active).Select(p => p.TenantId).Distinct().OrderBy(t => t).ToArrayAsync(ct);
        }
        var total = RemoteOperationMonitorRun.None;
        foreach (var tenant in tenants)
        {
            try { total = total.Plus(await RunTenantAsync(tenant, ct)); }
            catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { total = total.Plus(RemoteOperationMonitorRun.None with { Errored = 1 }); logger.LogWarning("Remote operations of one tenant could not be checked ({ExceptionType}).", e.GetType().Name); }
        }
        return total;
    }

    internal async Task<RemoteOperationMonitorRun> RunTenantAsync(Guid tenant, CancellationToken ct)
    {
        await using var db = database.Open(tenant, ActorId); if (db == null) return RemoteOperationMonitorRun.None;
        var profiles = await db.RemoteOperationProfiles.AsNoTracking().Where(p => p.State == RemoteOperationPolicy.Active).OrderBy(p => p.VesselId).ToArrayAsync(ct);
        if (profiles.Length == 0) return RemoteOperationMonitorRun.None;
        var run = await OpenDelayedAsync(db, profiles, ct);
        return run.Plus(await TellAsync(db, profiles, MaxPerRun - run.Opened, ct));
    }

    private async Task<RemoteOperationMonitorRun> OpenDelayedAsync(PoseidonDbContext db, RemoteOperationProfile[] profiles, CancellationToken ct)
    {
        int opened = 0, errored = 0;
        // QA S2 #2: also a rule without a delay opens the losses that waited under an earlier revision.
        foreach (var profile in profiles.Where(p => RemoteOperationPolicy.Split(p.OpenOn).Contains(RemoteOperationPolicy.LinkLost)))
        {
            var now = time.GetUtcNow();
            (RemoteOperationEvent Event, DateTimeOffset OpensAt)[] pending;
            try { pending = await RemoteOperationEndpoints.PendingLosses(db, profile, RemoteOperationPolicy.MaxPending, ct); }
            catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { errored++; logger.LogWarning("Pending link losses could not be read ({ExceptionType}).", e.GetType().Name); continue; }
            foreach (var (loss, at) in pending.Where(x => x.OpensAt <= now))
            {
                if (opened >= MaxPerRun) return new(opened, 0, 0, 0, errored);
                ct.ThrowIfCancellationRequested();
                try { if (await OpenAsync(db, profile, loss.Id, ct)) opened++; }
                catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { db.ChangeTracker.Clear(); errored++; logger.LogWarning("A delayed intervention could not be opened ({ExceptionType}).", e.GetType().Name); }
            }
        }
        return new(opened, 0, 0, 0, errored);
    }

    // Opens the intervention of one pending loss in one transaction, after reading again that the same revision is still ACTIVE and the loss still pending.
    private async Task<bool> OpenAsync(PoseidonDbContext db, RemoteOperationProfile seen, Guid loss, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var profile = await db.RemoteOperationProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == seen.VesselId && p.State == RemoteOperationPolicy.Active, ct);
            if (profile == null || profile.Id != seen.Id) return false;
            var now = time.GetUtcNow();
            var still = (await RemoteOperationEndpoints.PendingLosses(db, profile, RemoteOperationPolicy.MaxPending, ct)).Where(x => x.OpensAt <= now).ToArray();
            // Only the oldest pending loss of a source opens: the others of that source are covered by it.
            var first = still.Where(x => x.Event.Id == loss).Select(x => x.Event).SingleOrDefault();
            if (first == null || still.Any(x => x.Event.Source == first.Source && (x.Event.SourceTime < first.SourceTime || x.Event.SourceTime == first.SourceTime && x.Event.Id.CompareTo(first.Id) < 0))) return false;
            db.InterventionRequests.Add(RemoteOperationEndpoints.RuleIntervention(profile, first, first.RecordedBy, now));
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return true;
        }
        catch (Exception e) when (PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); return false; }
    }

    // Rule: the escalation rule of the step (ESCALATION only).
    private sealed record Candidate(InterventionRequest Intervention, string Kind, NotificationEscalationRule? Rule = null);

    private async Task<RemoteOperationMonitorRun> TellAsync(PoseidonDbContext db, RemoteOperationProfile[] profiles, int budget, CancellationToken ct)
    {
        if (budget <= 0) return RemoteOperationMonitorRun.None;
        var now = time.GetUtcNow(); var vessels = profiles.Select(p => p.VesselId).ToArray(); var live = RemoteOperationPolicy.Live;
        var byVessel = profiles.ToDictionary(p => p.VesselId);
        var kinds = NotificationEscalationRulePolicy.InterventionSourceKinds;
        var rules = await db.NotificationEscalationRules.AsNoTracking().Where(r => r.Active && r.Provenance != "SyntheticUnverified" && kinds.Contains(r.SourceKind))
            .OrderBy(r => r.WaitMinutes).ThenBy(r => r.Name).ThenBy(r => r.Id).Take(NotificationEscalationRulePolicy.MaximumRulesPerTenant).ToArrayAsync(ct);
        var ruleIds = rules.Select(r => r.Id).ToArray();
        // QA S2 #8: interventions with nothing left to tell are left out in SQL, so they cannot fill the bound and starve newer ones. RAD-008-S3: an
        // OPEN one still has steps left while an in-force rule has no RAISED row of it (QA S3 #3, accepted: a rule not due yet or a step that stays
        // NO_RECIPIENT keeps it in the read; the bound of 1000 per tenant and run is reached only with more open interventions than that).
        string raised = RemoteOperationPolicy.NoticeRaised, overdueKind = RemoteOperationPolicy.OverdueNotice, escalationKind = RemoteOperationPolicy.EscalationNotice, open = RemoteOperationPolicy.Open;
        var interventions = await db.InterventionRequests.AsNoTracking().Where(i => vessels.Contains(i.VesselId) && live.Contains(i.State) &&
                !(db.RemoteInterventionNotices.Any(n => n.InterventionId == i.Id && n.Kind == overdueKind && n.State == raised) &&
                  (i.State != open || db.RemoteInterventionNotices.Count(n => n.InterventionId == i.Id && n.Kind == escalationKind && n.State == raised &&
                    n.EscalationRuleId != null && ruleIds.Contains(n.EscalationRuleId.Value)) >= ruleIds.Length)))
            .OrderBy(i => i.DueAt).ThenBy(i => i.Id).Take(MaxPerRun * 2).ToArrayAsync(ct);
        if (interventions.Length == 0) return RemoteOperationMonitorRun.None;
        var ids = interventions.Select(i => i.Id).ToArray();
        var known = (await db.RemoteInterventionNotices.AsNoTracking().Where(n => ids.Contains(n.InterventionId)).ToArrayAsync(ct)).ToDictionary(n => (n.InterventionId, n.Kind, n.EscalationRuleId));
        var candidates = new List<Candidate>();
        foreach (var i in interventions)
        {
            if (RemoteOperationPolicy.NeedsOverdueNotice(i.State, i.DueAt, now) && known.GetValueOrDefault((i.Id, overdueKind, null)) is not { State: RemoteOperationPolicy.NoticeRaised })
                candidates.Add(new(i, overdueKind));
            // RAD-008-S3: every due rule is one step of the chain, whatever its target.
            if (rules.Length == 0) continue;
            foreach (var step in NotificationEscalationRulePolicy.DueInterventionSteps(rules.Select(r => Snapshot(r, true)), i.State, i.OpenedAt, now))
                if (known.GetValueOrDefault((i.Id, escalationKind, step)) is not { State: RemoteOperationPolicy.NoticeRaised })
                    candidates.Add(new(i, escalationKind, rules.Single(r => r.Id == step)));
        }
        if (candidates.Count == 0) return RemoteOperationMonitorRun.None;
        var people = await NoticePeople.Load(settings, db, ct);
        var targets = rules.Length == 0 ? [] : await DueRuleTargets.LiveAsync(db, rules, ct);
        var roleLive = new Dictionary<Guid, bool>();
        var scopes = new Dictionary<Guid, HashSet<Guid>>();
        async Task<bool> Sees(TrustedActor a, Guid vessel)
        {
            if (!RemoteOperationEndpoints.CanRead(a)) return false;
            if (!scopes.TryGetValue(a.Id, out var scope)) scopes[a.Id] = scope = [.. await a.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id).ToArrayAsync(ct)];
            return scope.Contains(vessel);
        }
        int told = 0, escalated = 0, unheard = 0, errored = 0, written = 0;
        foreach (var c in candidates)
        {
            if (written >= budget) break;
            ct.ThrowIfCancellationRequested();
            var i = c.Intervention; var existing = known.GetValueOrDefault((i.Id, c.Kind, c.Rule?.Id));
            try
            {
                List<Guid> recipients = []; string? targetKind;
                if (c.Kind == overdueKind)
                {
                    // RAD-008-S3: the role the ACTIVE profile names (holders who may read the vessel), or the people who may act on this vessel now.
                    var role = byVessel[i.VesselId].OverdueTargetRoleId; targetKind = RemoteOperationPolicy.OverdueTargetKind(role);
                    if (role is { } r)
                    {
                        if (!roleLive.TryGetValue(r, out var alive)) roleLive[r] = alive = await RemoteOperationEndpoints.LiveRole(db, r, ct);
                        if (alive) foreach (var p in people) if (p.Roles.Contains(r.ToString("D"), StringComparer.OrdinalIgnoreCase) && await Sees(p.Actor, i.VesselId)) recipients.Add(p.Actor.Id);
                    }
                    else foreach (var p in people) if (RemoteOperationEndpoints.CanWrite(p.Actor, i.VesselId) && await Sees(p.Actor, i.VesselId)) recipients.Add(p.Actor.Id);
                    // Still nobody for the same target: the intervention says so already, and nothing is written.
                    if (existing != null && recipients.Count == 0 && existing.TargetKind == targetKind) { unheard++; continue; }
                }
                else
                {
                    var rule = c.Rule!; targetKind = rule.TargetKind;
                    if (targets.Contains(rule.Id))
                        foreach (var p in people) if (DueRuleTargets.Names(db.TenantId, rule, p) && await Sees(p.Actor, i.VesselId)) recipients.Add(p.Actor.Id);
                    if (existing != null && recipients.Count == 0) { unheard++; continue; }
                }
                var state = await RaiseAsync(db, i, c.Kind, c.Rule, targetKind, recipients, ct);
                if (state == RemoteOperationPolicy.NoticeNoRecipient) { unheard++; written++; }
                else if (state == RemoteOperationPolicy.NoticeRaised) { written++; if (c.Kind == overdueKind) told++; else escalated++; }
            }
            catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { db.ChangeTracker.Clear(); errored++; logger.LogWarning("An intervention notice could not be written ({ExceptionType}).", e.GetType().Name); }
        }
        if (written > 0) logger.LogInformation("Remote operation check: {Told} overdue notices, {Escalated} passed on, {Unheard} without a recipient.", told, escalated, unheard);
        return new(0, told, escalated, unheard, errored);

        static EscalationRuleSnapshot Snapshot(NotificationEscalationRule r, bool available) => new(r.Id, r.Name, r.SourceKind, r.MinSeverity, r.WaitMinutes, r.Active, available);
    }

    // One notice in one transaction: the intervention must still need it (overdue and live, or still unclaimed), its profile must still be ACTIVE (and,
    // for an overdue notice, name the same target) and the rule of the step still in force at the read revision. Returns the state written, or null.
    private async Task<string?> RaiseAsync(PoseidonDbContext db, InterventionRequest seen, string kind, NotificationEscalationRule? rule, string? targetKind, List<Guid> recipients, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var now = time.GetUtcNow();
            var i = await db.InterventionRequests.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == seen.VesselId && x.Id == seen.Id, ct);
            if (i == null) return null;
            var profile = await db.RemoteOperationProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == i.VesselId && p.State == RemoteOperationPolicy.Active, ct);
            if (profile == null) return null;
            if (kind == RemoteOperationPolicy.OverdueNotice ? !RemoteOperationPolicy.NeedsOverdueNotice(i.State, i.DueAt, now) || RemoteOperationPolicy.OverdueTargetKind(profile.OverdueTargetRoleId) != targetKind
                    : i.State != RemoteOperationPolicy.Open) return null;
            // QA S3 #5: a role retired since the recipients were read reaches nobody any more.
            if (kind == RemoteOperationPolicy.OverdueNotice && recipients.Count > 0 && profile.OverdueTargetRoleId is { } role && !await RemoteOperationEndpoints.LiveRole(db, role, ct)) return null;
            if (rule != null && !await db.NotificationEscalationRules.AsNoTracking().AnyAsync(r => r.Id == rule.Id && r.Active && r.Revision == rule.Revision, ct)) return null;
            var ruleId = rule?.Id;
            var notice = await db.RemoteInterventionNotices.SingleOrDefaultAsync(n => n.InterventionId == i.Id && n.Kind == kind && n.EscalationRuleId == ruleId, ct);
            if (notice is { State: RemoteOperationPolicy.NoticeRaised }) return null;
            if (notice != null && recipients.Count == 0 && notice.TargetKind == targetKind) return RemoteOperationPolicy.NoticeNoRecipient;
            if (notice == null) db.RemoteInterventionNotices.Add(notice = new() { TenantId = db.TenantId, VesselId = i.VesselId, Id = Guid.NewGuid(), InterventionId = i.Id, Kind = kind,
                EscalationRuleId = ruleId, RaisedAt = now });
            notice.State = recipients.Count == 0 ? RemoteOperationPolicy.NoticeNoRecipient : RemoteOperationPolicy.NoticeRaised;
            notice.RecipientCount = recipients.Count; notice.TargetKind = targetKind; notice.UpdatedAt = now;
            if (recipients.Count > 0)
            {
                var keys = recipients.Select(r => Key(i.Id, kind, r)).ToArray();
                var shown = (await db.InboxNotices.AsNoTracking().Where(n => keys.Contains(n.DedupeKey)).Select(n => n.DedupeKey).ToArrayAsync(ct)).ToHashSet(StringComparer.Ordinal);
                // In the inbox (QA S2 #6: the inbox also offers it as web push, which the person may switch off); it carries no text of the situation.
                // A person named by two steps of the chain gets one inbox entry (the key is per intervention and kind).
                foreach (var person in recipients) if (!shown.Contains(Key(i.Id, kind, person)))
                    db.InboxNotices.Add(new() { TenantId = db.TenantId, Id = Guid.NewGuid(), RecipientId = person, Topic = RemoteOperationPolicy.TopicOf(kind), RecordKind = RemoteOperationPolicy.InterventionKind,
                        RecordId = i.Id, VesselId = i.VesselId, RecordState = i.State, Route = RemoteOperationPolicy.InterventionRoute(i.VesselId, i.Id), DedupeKey = Key(i.Id, kind, person),
                        Mandatory = true, CreatedAt = now });
            }
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return notice.State;
        }
        catch (Exception e) when (PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); return null; }
    }

    internal static string Key(Guid intervention, string kind, Guid person) => $"RIN:{intervention:N}:{kind}:{person:N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) { logger.LogInformation("The remote operation check is stopped by the operator (RemoteOperations:Monitor:Enabled=false)."); return; }
        var wait = FirstRun;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(wait, time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("The remote operation check is unavailable ({ExceptionType}).", e.GetType().Name); }
            wait = TimeSpan.FromSeconds(options.EvaluateSeconds);
        }
    }
}
