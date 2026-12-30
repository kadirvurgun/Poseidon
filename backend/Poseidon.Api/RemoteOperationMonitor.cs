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
// 3. passes an unclaimed intervention on to the target of an in-force company escalation rule (UXF-10, NotificationEscalationRulePolicy.DecideIntervention).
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

    private sealed record Candidate(InterventionRequest Intervention, string Kind);

    private async Task<RemoteOperationMonitorRun> TellAsync(PoseidonDbContext db, RemoteOperationProfile[] profiles, int budget, CancellationToken ct)
    {
        if (budget <= 0) return RemoteOperationMonitorRun.None;
        var now = time.GetUtcNow(); var vessels = profiles.Select(p => p.VesselId).ToArray(); var live = RemoteOperationPolicy.Live;
        // QA S2 #8: interventions told on both counts are left out in SQL, so they cannot fill the bound and starve newer ones.
        string raised = RemoteOperationPolicy.NoticeRaised, overdueKind = RemoteOperationPolicy.OverdueNotice, escalationKind = RemoteOperationPolicy.EscalationNotice;
        var interventions = await db.InterventionRequests.AsNoTracking().Where(i => vessels.Contains(i.VesselId) && live.Contains(i.State) &&
                !(db.RemoteInterventionNotices.Any(n => n.InterventionId == i.Id && n.Kind == overdueKind && n.State == raised) &&
                  db.RemoteInterventionNotices.Any(n => n.InterventionId == i.Id && n.Kind == escalationKind && n.State == raised)))
            .OrderBy(i => i.DueAt).ThenBy(i => i.Id).Take(MaxPerRun * 2).ToArrayAsync(ct);
        if (interventions.Length == 0) return RemoteOperationMonitorRun.None;
        var ids = interventions.Select(i => i.Id).ToArray();
        var known = (await db.RemoteInterventionNotices.AsNoTracking().Where(n => ids.Contains(n.InterventionId)).ToArrayAsync(ct)).ToDictionary(n => (n.InterventionId, n.Kind));
        var kinds = NotificationEscalationRulePolicy.InterventionSourceKinds;
        var rules = await db.NotificationEscalationRules.AsNoTracking().Where(r => r.Active && r.Provenance != "SyntheticUnverified" && kinds.Contains(r.SourceKind))
            .OrderBy(r => r.WaitMinutes).ThenBy(r => r.Name).ThenBy(r => r.Id).Take(NotificationEscalationRulePolicy.MaximumRulesPerTenant).ToArrayAsync(ct);
        var candidates = new List<Candidate>();
        foreach (var i in interventions)
        {
            if (RemoteOperationPolicy.NeedsOverdueNotice(i.State, i.DueAt, now) && known.GetValueOrDefault((i.Id, RemoteOperationPolicy.OverdueNotice)) is not { State: RemoteOperationPolicy.NoticeRaised })
                candidates.Add(new(i, RemoteOperationPolicy.OverdueNotice));
            // Cheap first: is any rule due at all, whatever its target?
            if (rules.Length > 0 && known.GetValueOrDefault((i.Id, RemoteOperationPolicy.EscalationNotice)) is not { State: RemoteOperationPolicy.NoticeRaised } &&
                NotificationEscalationRulePolicy.DecideIntervention(rules.Select(r => Snapshot(r, true)), i.State, i.OpenedAt, now).Outcome != NotificationEscalationRulePolicy.OutcomeNone)
                candidates.Add(new(i, RemoteOperationPolicy.EscalationNotice));
        }
        if (candidates.Count == 0) return RemoteOperationMonitorRun.None;
        var people = await NoticePeople.Load(settings, db, ct);
        var targets = rules.Length == 0 ? [] : await DueRuleTargets.LiveAsync(db, rules, ct);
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
            var i = c.Intervention; var existing = known.GetValueOrDefault((i.Id, c.Kind));
            try
            {
                List<Guid> recipients = []; NotificationEscalationRule? rule = null;
                if (c.Kind == RemoteOperationPolicy.OverdueNotice)
                {
                    // The people who may act on this vessel now: claim, resolve or hand over.
                    foreach (var p in people) if (RemoteOperationEndpoints.CanWrite(p.Actor, i.VesselId) && await Sees(p.Actor, i.VesselId)) recipients.Add(p.Actor.Id);
                    if (existing != null && recipients.Count == 0) { unheard++; continue; }
                }
                else
                {
                    var named = new Dictionary<Guid, List<Guid>>();
                    foreach (var r in rules)
                    {
                        var list = new List<Guid>(); named[r.Id] = list;
                        if (!targets.Contains(r.Id)) continue;
                        foreach (var p in people) if (DueRuleTargets.Names(db.TenantId, r, p) && await Sees(p.Actor, i.VesselId)) list.Add(p.Actor.Id);
                    }
                    var decision = NotificationEscalationRulePolicy.DecideIntervention(rules.Select(r => Snapshot(r, named[r.Id].Count > 0)), i.State, i.OpenedAt, now);
                    if (decision.RuleId is not { } chosen) continue;
                    // The same rule still reaches nobody: the intervention says so already, and nothing is written.
                    if (decision.Outcome == NotificationEscalationRulePolicy.OutcomeTargetUnavailable && existing?.EscalationRuleId == chosen) { unheard++; continue; }
                    rule = rules.Single(r => r.Id == chosen);
                    if (decision.Outcome == NotificationEscalationRulePolicy.OutcomeEscalate) recipients = named[chosen];
                }
                var state = await RaiseAsync(db, i, c.Kind, rule, recipients, ct);
                if (state == RemoteOperationPolicy.NoticeNoRecipient) { unheard++; written++; }
                else if (state == RemoteOperationPolicy.NoticeRaised) { written++; if (c.Kind == RemoteOperationPolicy.OverdueNotice) told++; else escalated++; }
            }
            catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { db.ChangeTracker.Clear(); errored++; logger.LogWarning("An intervention notice could not be written ({ExceptionType}).", e.GetType().Name); }
        }
        if (written > 0) logger.LogInformation("Remote operation check: {Told} overdue notices, {Escalated} passed on, {Unheard} without a recipient.", told, escalated, unheard);
        return new(0, told, escalated, unheard, errored);

        static EscalationRuleSnapshot Snapshot(NotificationEscalationRule r, bool available) => new(r.Id, r.Name, r.SourceKind, r.MinSeverity, r.WaitMinutes, r.Active, available);
    }

    // One notice in one transaction: the intervention must still need it (overdue and live, or still unclaimed), its profile must still be ACTIVE and the
    // rule still in force at the read revision. Returns the state written, or null when nothing was written.
    private async Task<string?> RaiseAsync(PoseidonDbContext db, InterventionRequest seen, string kind, NotificationEscalationRule? rule, List<Guid> recipients, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var now = time.GetUtcNow();
            var i = await db.InterventionRequests.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == seen.VesselId && x.Id == seen.Id, ct);
            if (i == null || !await db.RemoteOperationProfiles.AsNoTracking().AnyAsync(p => p.VesselId == i.VesselId && p.State == RemoteOperationPolicy.Active, ct)) return null;
            if (kind == RemoteOperationPolicy.OverdueNotice ? !RemoteOperationPolicy.NeedsOverdueNotice(i.State, i.DueAt, now) : i.State != RemoteOperationPolicy.Open) return null;
            if (rule != null && !await db.NotificationEscalationRules.AsNoTracking().AnyAsync(r => r.Id == rule.Id && r.Active && r.Revision == rule.Revision, ct)) return null;
            var notice = await db.RemoteInterventionNotices.SingleOrDefaultAsync(n => n.InterventionId == i.Id && n.Kind == kind, ct);
            if (notice is { State: RemoteOperationPolicy.NoticeRaised }) return null;
            if (notice != null && recipients.Count == 0 && notice.EscalationRuleId == rule?.Id) return RemoteOperationPolicy.NoticeNoRecipient;
            if (notice == null) db.RemoteInterventionNotices.Add(notice = new() { TenantId = db.TenantId, VesselId = i.VesselId, Id = Guid.NewGuid(), InterventionId = i.Id, Kind = kind, RaisedAt = now });
            notice.State = recipients.Count == 0 ? RemoteOperationPolicy.NoticeNoRecipient : RemoteOperationPolicy.NoticeRaised;
            notice.RecipientCount = recipients.Count; notice.EscalationRuleId = rule?.Id; notice.TargetKind = rule?.TargetKind; notice.UpdatedAt = now;
            if (recipients.Count > 0)
            {
                var keys = recipients.Select(r => Key(i.Id, kind, r)).ToArray();
                var shown = (await db.InboxNotices.AsNoTracking().Where(n => keys.Contains(n.DedupeKey)).Select(n => n.DedupeKey).ToArrayAsync(ct)).ToHashSet(StringComparer.Ordinal);
                // In the inbox (QA S2 #6: the inbox also offers it as web push, which the person may switch off); it carries no text of the situation.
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
