using System.Data;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-03 operator settings. The company decides what is told (DueNoticeRule); the operator only decides how often the server looks.
// Mail transport, lease, batch size and poll interval are the ones of InvitationDelivery: one SMTP configuration for the product.
public sealed class DueNoticeSettings
{
    // On unless the operator stops it: an approved rule works without any server setting.
    public bool Enabled { get; set; } = true;
    public int EvaluateSeconds { get; set; } = 900;
    internal DueNoticeSettings Validated() => EvaluateSeconds is >= 30 and <= 86400 ? this : throw new InvalidOperationException("DueNotices:EvaluateSeconds is outside 30-86400.");
}

// Shared by the two workers: a tenant-bound context of the named system actor. The only cross-tenant read is the list of tenant ids with work.
public sealed class DueNoticeDatabase(IConfiguration configuration, IHostEnvironment environment, TimeProvider time)
{
    internal PoseidonDbContext? Open(Guid tenant, string actor) => OperatorSecretReferences.Database(configuration, environment) is { Length: > 0 } connection
        ? new(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant, new ActorContext(actor, "System", Guid.NewGuid().ToString("N"), Source: "DueNotices"), timeProvider: time) : null;
    // Everything except shutdown stays with its row, source or tenant.
    internal static bool Isolated(Exception e, CancellationToken ct) => !(e is OperationCanceledException && ct.IsCancellationRequested);
}

// What the last check of a tenant on this instance could not do, for the administrators on the rule screen. A rule or a record that cannot be read is
// named by the rule and by its reminder themselves; this is the rest (a source or a reminder that failed, for example while the database was away).
public sealed record DueNoticeCheckDto(DateTimeOffset At, string[] FailedSources, int Failed);
public sealed class DueNoticeHealth
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, DueNoticeCheckDto> last = new();
    internal void Set(Guid tenant, DueNoticeCheckDto check) => last[tenant] = check;
    internal DueNoticeCheckDto? Last(Guid tenant) => last.GetValueOrDefault(tenant);
}

internal sealed record DueNoticeRun(int Raised, int Escalated, int WithoutRecipient, int Errored);

// Finds the point each record has reached and writes the reminder, the in-app notices and the outbox rows in one audited transaction. The unique
// occurrence key makes a restart, a second instance and a repeated run harmless. It decides nothing about a record.
public sealed class DueNoticeEvaluator(DueNoticeDatabase database, DueNoticeSettings options, FederationSettings settings, IEnumerable<INoticeChannel> channels, NoticePayloadProtection protection,
    DueNoticeHealth health, TimeProvider time, ILogger<DueNoticeEvaluator> logger) : BackgroundService
{
    public const string ActorId = "system:due-notices";
    // A bound for one tenant in one run; the rest follows in the next run.
    internal const int MaxPerRun = 1000;
    private static readonly TimeSpan FirstRun = TimeSpan.FromSeconds(30);
    private sealed record Due(DueNoticeRule Rule, DueNoticeRuleContent Content, DueRecord Record, string Step)
    {
        internal string Role(string level) => level == DueNoticePolicy.Primary ? Content.RecipientRole! : Content.EscalationRole!;
        internal string Key(string level) => DueNoticePolicy.OccurrenceKey(Rule.RuleKey, Record.Source, Record.Id, Record.Detail, Record.DueDate, Step, level, Role(level), Content.Mandatory == true);
        internal IEnumerable<string> Levels => Content.EscalationRole == null ? [DueNoticePolicy.Primary] : DueNoticePolicy.Levels;
    }

    internal async Task<DueNoticeRun> RunOnceAsync(CancellationToken ct)
    {
        Guid[] tenants;
        await using (var scan = database.Open(Guid.Empty, ActorId))
        {
            if (scan == null) return new(0, 0, 0, 0);
            tenants = await scan.DueNoticeRules.IgnoreQueryFilters().AsNoTracking().Where(r => r.State == CompanyRulePolicy.Approved).Select(r => r.TenantId).Distinct().OrderBy(t => t).ToArrayAsync(ct);
        }
        var total = new DueNoticeRun(0, 0, 0, 0);
        foreach (var tenant in tenants)
        {
            try { var run = await RunTenantAsync(tenant, ct); total = new(total.Raised + run.Raised, total.Escalated + run.Escalated, total.WithoutRecipient + run.WithoutRecipient, total.Errored + run.Errored); }
            catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { total = total with { Errored = total.Errored + 1 }; logger.LogWarning("Due dates of one tenant could not be checked ({ExceptionType}).", e.GetType().Name); }
        }
        return total;
    }

    internal async Task<DueNoticeRun> RunTenantAsync(Guid tenant, CancellationToken ct)
    {
        var failed = new List<string>();
        try { var run = await CheckTenantAsync(tenant, failed, ct); health.Set(tenant, new(time.GetUtcNow(), [.. failed], run.Errored)); return run; }
        catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { health.Set(tenant, new(time.GetUtcNow(), [.. failed], failed.Count + 1)); throw; }
    }

    private async Task<DueNoticeRun> CheckTenantAsync(Guid tenant, List<string> failed, CancellationToken ct)
    {
        await using var db = database.Open(tenant, ActorId); if (db == null) return new(0, 0, 0, 0);
        var now = time.GetUtcNow(); var day = await CompanyDay.Load(db, now, ct);
        // A rule that cannot be read is left out and shown as such on the rule screen; the other rules work on.
        var rules = (await db.DueNoticeRules.AsNoTracking().Where(r => r.State == CompanyRulePolicy.Approved).OrderBy(r => r.RuleKey).ToArrayAsync(ct))
            .Select(r => (Rule: r, Content: DueNoticeEndpoints.Readable(r)!)).Where(r => r.Content is { Active: true } && DueNoticePolicy.Missing(r.Content).Length == 0).ToArray();
        int raised = 0, escalated = 0, unheard = 0, errored = 0, written = 0; var due = new List<Due>();
        foreach (var group in rules.GroupBy(r => r.Content.Source!))
        {
            // One unreadable source does not silence the others.
            DueRecord[] records;
            try { records = await DueNoticeSources.Load(db, group.Key, day, null, ct); }
            catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { errored++; failed.Add(group.Key); logger.LogWarning("Due dates of source {Source} could not be read ({ExceptionType}).", group.Key, e.GetType().Name); continue; }
            foreach (var (rule, content) in group) foreach (var record in records)
                if (DueNoticePolicy.Step(record.DueDate, day.Today, content.ThresholdDays, content.NotifyOverdue == true) is { } step) due.Add(new(rule, content, record, step));
        }
        if (due.Count == 0) return new(0, 0, 0, errored);
        var people = await NoticePeople.Load(settings, db, ct);
        var reader = new DueNoticeReader(db, due.Select(d => d.Record.Id));
        // The earliest date first, also when the bound of one run is reached; records without a date follow. Of two rules the mandatory one speaks first.
        foreach (var chunk in due.OrderBy(d => d.Record.DueDate ?? DateOnly.MaxValue).ThenBy(d => d.Record.Id).ThenBy(d => d.Content.Mandatory != true).ThenBy(d => d.Key(DueNoticePolicy.Primary), StringComparer.Ordinal).Chunk(500))
        {
            var keys = chunk.SelectMany(d => d.Levels.Select(d.Key)).ToArray();
            var known = (await db.DueNoticeEmissions.AsNoTracking().Where(e => keys.Contains(e.OccurrenceKey)).Select(e => new { e.OccurrenceKey, e.State }).ToArrayAsync(ct)).ToDictionary(e => e.OccurrenceKey);
            var clocks = await ClocksAsync(db, [.. chunk.Where(d => d.Content.EscalationRole != null).Select(d => d.Record.Id).Distinct()], ct);
            foreach (var d in chunk) foreach (var level in d.Levels)
            {
                var existing = known.GetValueOrDefault(d.Key(level));
                if (existing is { State: DueNoticePolicy.Raised }) continue;
                if (level == DueNoticePolicy.Escalation)
                {
                    // Not raised for this first role yet: there is no clock. One that was passed on to a vacant role stays passed on.
                    if (!clocks.TryGetValue((d.Record.Source, d.Record.Id, d.Record.Detail, d.Record.DueDate, d.Content.RecipientRole!), out var clock) ||
                        !DueNoticePolicy.EscalationDue(DueNoticePolicy.ClockStart(clock.Raised, clock.Told, existing != null), d.Content.EscalateAfterDays, now, d.Step, clock.Read)) continue;
                }
                if (written >= MaxPerRun) return new(raised, escalated, unheard, errored);
                ct.ThrowIfCancellationRequested();
                try
                {
                    var recipients = new List<Guid>();
                    foreach (var p in people) if (p.Holds(d.Role(level)) && await reader.MayRead(p.Actor, d.Record, ct)) recipients.Add(p.Actor.Id);
                    // Still nobody: the reminder says so already, and nothing is written.
                    if (existing != null && recipients.Count == 0) { unheard++; continue; }
                    var state = await RaiseAsync(db, d, level, recipients, ct);
                    if (state == DueNoticePolicy.NoRecipient) { unheard++; if (existing == null) written++; }
                    else if (state == DueNoticePolicy.Raised) { written++; if (level == DueNoticePolicy.Primary) raised++; else escalated++; }
                }
                catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { db.ChangeTracker.Clear(); errored++; logger.LogWarning("A reminder of source {Source} could not be written ({ExceptionType}).", d.Record.Source, e.GetType().Name); }
            }
        }
        // REST-BACKEND-20261224: the company notification escalation rules of the due-notice families, for reminders without an escalation role.
        var ruled = await CompanyRulesAsync(db, due, people, reader, MaxPerRun - written, ct);
        escalated += ruled.Escalated; unheard += ruled.Unheard; errored += ruled.Errored; written += ruled.Written;
        if (written > 0) logger.LogInformation("Due date check: {Raised} reminders, {Escalated} passed on, {Unheard} without a recipient.", raised, escalated, unheard);
        return new(raised, escalated, unheard, errored);
    }

    // REST-BACKEND-20261224 (FINAL-CLEANUP-20261223 open item): in-force company escalation rules (NotificationEscalationRule, DueSourceKinds) escalate
    // a raised reminder that nobody acknowledged, once per record and due date (RuleOccurrenceKey), when no reminder rule of that record has an
    // escalation role of its own (that route takes precedence). The wait runs from the reminder's escalation clock. A target is told only when it
    // exists in this tenant now AND names somebody who may read the record in its vessel scope and module rights (DueNoticeReader); otherwise the
    // reminder records NO_RECIPIENT under the same key (visible on the delivery grid) and is raised once a target can be told. Inactive and synthetic
    // rules are never read; everything runs in this tenant-bound context; the unique occurrence key makes restarts and instances harmless.
    private sealed record CompanyRuleRun(int Escalated, int Unheard, int Errored, int Written);
    private async Task<CompanyRuleRun> CompanyRulesAsync(PoseidonDbContext db, List<Due> due, NoticePerson[] people, DueNoticeReader reader, int budget, CancellationToken ct)
    {
        if (budget <= 0) return new(0, 0, 0, 0);
        var kinds = NotificationEscalationRulePolicy.DueSourceKinds;
        var rules = await db.NotificationEscalationRules.AsNoTracking().Where(r => r.Active && r.Provenance != "SyntheticUnverified" && kinds.Contains(r.SourceKind))
            .OrderBy(r => r.WaitMinutes).ThenBy(r => r.Name).ThenBy(r => r.Id).Take(NotificationEscalationRulePolicy.MaximumRulesPerTenant).ToArrayAsync(ct);
        if (rules.Length == 0) return new(0, 0, 0, 0);
        // One record and date, one candidate: the mandatory reminder speaks first. Any reminder rule of it with its own escalation role keeps that route.
        var open = due.GroupBy(d => RuleKey(d)).Where(g => g.All(d => d.Content.EscalationRole == null))
            .Select(g => g.OrderBy(d => d.Content.Mandatory != true).ThenBy(d => d.Key(DueNoticePolicy.Primary), StringComparer.Ordinal).First())
            .OrderBy(d => d.Record.DueDate ?? DateOnly.MaxValue).ThenBy(d => d.Record.Id).ToArray();
        if (open.Length == 0) return new(0, 0, 0, 0);
        var live = await DueRuleTargets.LiveAsync(db, rules, ct);
        var now = time.GetUtcNow(); int escalated = 0, unheard = 0, errored = 0, written = 0;
        foreach (var chunk in open.Chunk(500))
        {
            var keys = chunk.Select(RuleKey).ToArray();
            var known = (await db.DueNoticeEmissions.AsNoTracking().Where(e => keys.Contains(e.OccurrenceKey)).Select(e => new { e.OccurrenceKey, e.State, e.EscalationRuleId }).ToArrayAsync(ct)).ToDictionary(e => e.OccurrenceKey);
            var clocks = await ClocksAsync(db, [.. chunk.Select(d => d.Record.Id).Distinct()], ct);
            foreach (var d in chunk)
            {
                var existing = known.GetValueOrDefault(RuleKey(d));
                if (existing is { State: DueNoticePolicy.Raised }) continue;
                // Not raised for its first role yet: no clock, nothing to escalate.
                if (!clocks.TryGetValue((d.Record.Source, d.Record.Id, d.Record.Detail, d.Record.DueDate, d.Content.RecipientRole!), out var clock)) continue;
                var start = DueNoticePolicy.ClockStart(clock.Raised, clock.Told, existing != null);
                var mandatory = d.Content.Mandatory == true;
                // Cheap first: is any rule due at all (whatever its target)?
                if (NotificationEscalationRulePolicy.DecideDue(rules.Select(r => Snapshot(r, true)), d.Record.Source, d.Step, mandatory, false, start, clock.Read, now).Outcome
                    == NotificationEscalationRulePolicy.OutcomeNone) continue;
                if (written >= budget) return new(escalated, unheard, errored, written);
                ct.ThrowIfCancellationRequested();
                try
                {
                    var recipients = new Dictionary<Guid, List<Guid>>();
                    foreach (var rule in rules)
                    {
                        var list = new List<Guid>(); recipients[rule.Id] = list;
                        if (!live.Contains(rule.Id)) continue;
                        foreach (var p in people) if (DueRuleTargets.Names(db.TenantId, rule, p) && await reader.MayRead(p.Actor, d.Record, ct)) list.Add(p.Actor.Id);
                    }
                    var decision = NotificationEscalationRulePolicy.DecideDue(rules.Select(r => Snapshot(r, recipients[r.Id].Count > 0)), d.Record.Source, d.Step, mandatory, false, start, clock.Read, now);
                    if (decision.RuleId is not { } chosen) continue;
                    // The same rule still reaches nobody: the reminder says so already, and nothing is written.
                    if (decision.Outcome == NotificationEscalationRulePolicy.OutcomeTargetUnavailable && existing?.EscalationRuleId == chosen) { unheard++; continue; }
                    var target = rules.Single(r => r.Id == chosen);
                    var state = await RaiseByRuleAsync(db, d, target, decision.Outcome == NotificationEscalationRulePolicy.OutcomeEscalate ? recipients[chosen] : [], ct);
                    if (state == DueNoticePolicy.NoRecipient) { unheard++; written++; }
                    else if (state == DueNoticePolicy.Raised) { escalated++; written++; }
                }
                catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { db.ChangeTracker.Clear(); errored++; logger.LogWarning("A company escalation of source {Source} could not be written ({ExceptionType}).", d.Record.Source, e.GetType().Name); }
            }
        }
        return new(escalated, unheard, errored, written);

        static string RuleKey(Due d) => DueNoticePolicy.RuleOccurrenceKey(d.Record.Source, d.Record.Id, d.Record.Detail, d.Record.DueDate);
        static EscalationRuleSnapshot Snapshot(NotificationEscalationRule r, bool available) => new(r.Id, r.Name, r.SourceKind, r.MinSeverity, r.WaitMinutes, r.Active, available);
    }

    // One company-rule escalation in one transaction: the reminder rule must still be approved and the escalation rule still in force at the read revision.
    // Returns the state written, or null when nothing was written (another instance was first, or a rule changed meanwhile).
    private async Task<string?> RaiseByRuleAsync(PoseidonDbContext db, Due d, NotificationEscalationRule rule, List<Guid> recipients, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var key = DueNoticePolicy.RuleOccurrenceKey(d.Record.Source, d.Record.Id, d.Record.Detail, d.Record.DueDate);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            if (!await db.DueNoticeRules.AsNoTracking().AnyAsync(r => r.Id == d.Rule.Id && r.State == CompanyRulePolicy.Approved, ct)) return null;
            if (!await db.NotificationEscalationRules.AsNoTracking().AnyAsync(r => r.Id == rule.Id && r.Active && r.Revision == rule.Revision, ct)) return null;
            var emission = await db.DueNoticeEmissions.SingleOrDefaultAsync(e => e.OccurrenceKey == key, ct);
            if (emission is { State: DueNoticePolicy.Raised }) return null;
            if (emission != null && recipients.Count == 0 && emission.EscalationRuleId == rule.Id) return DueNoticePolicy.NoRecipient;
            var now = time.GetUtcNow();
            if (emission == null) db.DueNoticeEmissions.Add(emission = new() { TenantId = db.TenantId, Id = Guid.NewGuid(), RuleId = d.Rule.Id, RuleKey = d.Rule.RuleKey, Source = d.Record.Source, RecordId = d.Record.Id,
                Detail = d.Record.Detail, VesselId = d.Record.VesselId, DueDate = d.Record.DueDate, Step = d.Step, Level = DueNoticePolicy.RuleEscalation, Role = rule.TargetKind, EscalationRuleId = rule.Id,
                OccurrenceKey = key, Mandatory = d.Content.Mandatory == true, Route = d.Record.Route, RaisedAt = now });
            else { emission.EscalationRuleId = rule.Id; emission.Role = rule.TargetKind; }
            emission.State = recipients.Count == 0 ? DueNoticePolicy.NoRecipient : DueNoticePolicy.Raised; emission.RecipientCount = recipients.Count;
            if (recipients.Count > 0) { emission.Step = d.Step; await TellAsync(db, emission, d, recipients, now, ct); }
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return emission.State;
        }
        catch (Exception e) when (PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); return null; }
    }

    // When a record and its date were first raised for a role, at whatever point and by whatever rule, when a message for it first reached a person, and
    // whether somebody of the role opened one (also one that another rule had written before).
    private static async Task<Dictionary<(string, Guid, string?, DateOnly?, string), (DateTimeOffset Raised, DateTimeOffset? Told, bool Read)>> ClocksAsync(PoseidonDbContext db, Guid[] records, CancellationToken ct)
    {
        if (records.Length == 0) return [];
        var first = db.DueNoticeEmissions.AsNoTracking().Where(e => e.Level == DueNoticePolicy.Primary && records.Contains(e.RecordId));
        var raised = await first.GroupBy(e => new { e.Source, e.RecordId, e.Detail, e.DueDate, e.Role }).Select(g => new { g.Key, At = g.Min(e => e.RaisedAt) }).ToArrayAsync(ct);
        var rows = db.NoticeDeliveries.AsNoTracking().Join(first, x => x.EmissionId, e => e.Id, (x, e) => new { e.Source, e.RecordId, e.Detail, e.DueDate, e.Role, x.State, x.CompletedAt, x.DeliveryKey });
        var told = (await rows.Where(x => x.State == NoticeDeliveryPolicy.Sent).GroupBy(x => new { x.Source, x.RecordId, x.Detail, x.DueDate, x.Role }).Select(g => new { g.Key, At = g.Min(x => x.CompletedAt) }).ToArrayAsync(ct)).ToDictionary(x => x.Key, x => x.At);
        var read = (await rows.Where(x => db.InboxNotices.Any(n => n.DedupeKey == x.DeliveryKey && n.ReadAt != null)).Select(x => new { x.Source, x.RecordId, x.Detail, x.DueDate, x.Role }).Distinct().ToArrayAsync(ct)).ToHashSet();
        return raised.ToDictionary(x => (x.Key.Source, x.Key.RecordId, x.Key.Detail, x.Key.DueDate, x.Key.Role), x => (x.At, told.GetValueOrDefault(x.Key), read.Contains(x.Key)));
    }

    // One reminder in one transaction. Returns its state, or null when nothing was written (another instance was first, or the rule ended).
    private async Task<string?> RaiseAsync(PoseidonDbContext db, Due d, string level, List<Guid> recipients, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var key = d.Key(level);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            if (!await db.DueNoticeRules.AsNoTracking().AnyAsync(r => r.Id == d.Rule.Id && r.State == CompanyRulePolicy.Approved, ct)) return null;
            var emission = await db.DueNoticeEmissions.SingleOrDefaultAsync(e => e.OccurrenceKey == key, ct);
            if (emission is { State: DueNoticePolicy.Raised }) return null;
            if (emission != null && recipients.Count == 0) return DueNoticePolicy.NoRecipient;
            var now = time.GetUtcNow();
            if (emission == null) db.DueNoticeEmissions.Add(emission = new() { TenantId = db.TenantId, Id = Guid.NewGuid(), RuleId = d.Rule.Id, RuleKey = d.Rule.RuleKey, Source = d.Record.Source, RecordId = d.Record.Id, Detail = d.Record.Detail,
                VesselId = d.Record.VesselId, DueDate = d.Record.DueDate, Step = d.Step, Level = level, Role = d.Role(level), OccurrenceKey = key, Mandatory = d.Content.Mandatory == true, Route = d.Record.Route, RaisedAt = now });
            emission.State = recipients.Count == 0 ? DueNoticePolicy.NoRecipient : DueNoticePolicy.Raised; emission.RecipientCount = recipients.Count;
            // Somebody can be told only now: the record may have reached another point since it was raised.
            if (recipients.Count > 0) emission.Step = d.Step;
            if (recipients.Count > 0) await TellAsync(db, emission, d, recipients, now, ct);
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return emission.State;
        }
        // Another instance wrote the same reminder, or a concurrent change won: the next run sees the result.
        catch (Exception e) when (PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); return null; }
    }

    private async Task TellAsync(PoseidonDbContext db, DueNoticeEmission emission, Due d, List<Guid> recipients, DateTimeOffset now, CancellationToken ct)
    {
        // A record without a date is told in the app when the rule uses the app: a first run over old records must not fill mailboxes.
        string[] codes = d.Step == DueNoticePolicy.ReviewStep && d.Content.Channels.Contains(DueNoticePolicy.InApp) ? [DueNoticePolicy.InApp] : d.Content.Channels;
        var preferences = await db.NoticeChannelPreferences.AsNoTracking().Where(p => recipients.Contains(p.ActorId)).ToDictionaryAsync(p => p.ActorId, ct);
        var languages = await db.AccountProfiles.AsNoTracking().Where(p => recipients.Contains(p.AccountId)).ToDictionaryAsync(p => p.AccountId, p => p.Language, ct);
        string Key(Guid person, string channel) => DueNoticePolicy.DeliveryKey(emission.Source, emission.RecordId, emission.Detail, emission.DueDate, emission.Step, emission.Level, person, channel);
        var keys = recipients.SelectMany(r => codes.Select(c => Key(r, c))).ToArray();
        // Two rules of the company, or two versions of one, can tell a person the same thing: it is told once. Only a message that was really sent counts; one
        // that was switched off, failed or is still waiting does not. A waiting one is compared again before it is sent.
        var told = (await db.NoticeDeliveries.AsNoTracking().Where(x => keys.Contains(x.DeliveryKey) && x.State == NoticeDeliveryPolicy.Sent).Select(x => x.DeliveryKey).ToArrayAsync(ct)).ToHashSet(StringComparer.Ordinal);
        // A notice can be in the inbox without its delivery row after the package was rolled back and installed again.
        var shown = await db.InboxNotices.AsNoTracking().Where(n => keys.Contains(n.DedupeKey)).ToDictionaryAsync(n => n.DedupeKey, n => n.CreatedAt, StringComparer.Ordinal, ct);
        foreach (var person in recipients) foreach (var code in codes)
        {
            var key = Key(person, code);
            var row = new NoticeDelivery { TenantId = db.TenantId, Id = Guid.NewGuid(), EmissionId = emission.Id, RecipientId = person, Channel = code, DeliveryKey = key, CreatedAt = now };
            db.NoticeDeliveries.Add(row); var p = preferences.GetValueOrDefault(person);
            void End(string state, string? error) { row.State = state; row.LastErrorCode = error; row.CompletedAt = now; }
            if (told.Contains(key)) { End(NoticeDeliveryPolicy.Cancelled, NoticeDeliveryPolicy.AlreadyTold); continue; }
            if (shown.TryGetValue(key, out var at)) { End(NoticeDeliveryPolicy.Sent, null); row.CompletedAt = at; continue; }
            if (DueNoticePolicy.Muted(code, emission.Mandatory, emission.Source, p?.MutedInApp ?? [], p?.MutedEmail ?? [], p?.MutedPush ?? [])) { End(NoticeDeliveryPolicy.Cancelled, NoticeDeliveryPolicy.MutedByPerson); continue; }
            if (code == DueNoticePolicy.InApp)
            {
                db.InboxNotices.Add(new() { TenantId = db.TenantId, Id = Guid.NewGuid(), RecipientId = person, Topic = DueNoticePolicy.TopicOf(emission.Step, emission.Level), RecordKind = DueNoticePolicy.KindOf(emission.Source),
                    RecordId = emission.RecordId, VesselId = emission.VesselId, RecordState = emission.Detail ?? emission.Step, Route = emission.Route, DedupeKey = key, DueDate = emission.DueDate, Mandatory = emission.Mandatory, CreatedAt = now });
                End(NoticeDeliveryPolicy.Sent, null); continue;
            }
            if (channels.SingleOrDefault(c => c.Code == code) is not { Configured: true } channel) End(NoticeDeliveryPolicy.NotConfigured, InvitationDeliveryPolicy.ErrorNotConfigured);
            else if (await channel.AddressAsync(db, person, ct) is not { } address) End(NoticeDeliveryPolicy.Cancelled, NoticeDeliveryPolicy.AddressUnavailable);
            else { row.NextAttemptAt = now; row.ProtectedPayload = protection.Protect(row.TenantId, row.Id, address, languages.GetValueOrDefault(person) ?? LocalIdentityEndpoints.DefaultMailLanguage); }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) { logger.LogInformation("The due date check is stopped by the operator (DueNotices:Enabled=false)."); return; }
        var wait = FirstRun;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(wait, time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("The due date check is unavailable ({ExceptionType}).", e.GetType().Name); }
            wait = TimeSpan.FromSeconds(options.EvaluateSeconds);
        }
    }
}

// Sends queued messages. Before every send it asks again: does the rule still work, does the record still have this date, may this person still read
// it, did the person switch the channel off, and is the address still confirmed? A crash after an accepted send can repeat one message (lease).
public sealed class NoticeDeliveryDispatcher(DueNoticeDatabase database, FederationSettings settings, InvitationDeliverySettings mail, IEnumerable<INoticeChannel> channels, NoticePayloadProtection protection,
    TimeProvider time, ILogger<NoticeDeliveryDispatcher> logger) : BackgroundService
{
    public const string ActorId = "system:notice-delivery";
    private const int TenantsPerRun = 64;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Guid cursor = Guid.Empty;

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct)) return 0;
        try
        {
            var now = time.GetUtcNow(); Guid[] due; var finished = 0;
            await using (var scan = database.Open(Guid.Empty, ActorId))
            {
                if (scan == null) return 0;
                due = await scan.NoticeDeliveries.IgnoreQueryFilters().AsNoTracking().Where(d => d.State == NoticeDeliveryPolicy.Queued && d.NextAttemptAt <= now && (d.LeaseUntil == null || d.LeaseUntil < now))
                    .Select(d => d.TenantId).Distinct().OrderBy(t => t).ToArrayAsync(ct);
            }
            var tenants = due.Where(t => t.CompareTo(cursor) > 0).Concat(due.Where(t => t.CompareTo(cursor) <= 0)).Take(TenantsPerRun).ToArray(); if (tenants.Length > 0) cursor = tenants[^1];
            foreach (var tenant in tenants)
            {
                try
                {
                    await using var db = database.Open(tenant, ActorId); if (db == null) return finished;
                    var rows = await db.NoticeDeliveries.AsNoTracking().Where(d => d.State == NoticeDeliveryPolicy.Queued && d.NextAttemptAt <= now && (d.LeaseUntil == null || d.LeaseUntil < now))
                        .OrderBy(d => d.NextAttemptAt).ThenBy(d => d.Id).Select(d => d.Id).Take(mail.BatchSize is >= 1 and <= 100 ? mail.BatchSize : 20).ToArrayAsync(ct);
                    foreach (var id in rows)
                    {
                        try { if (await DeliverAsync(db, id, ct) is { } state && state != NoticeDeliveryPolicy.Queued) finished++; }
                        catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { db.ChangeTracker.Clear(); logger.LogWarning("Notice delivery {DeliveryId} could not be processed ({ExceptionType}).", id, e.GetType().Name); }
                    }
                }
                catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { logger.LogWarning("Notice deliveries of one tenant could not be processed ({ExceptionType}).", e.GetType().Name); }
            }
            return finished;
        }
        finally { gate.Release(); }
    }

    // Whatever goes wrong with one message costs it one of its attempts, also before it could be sent: it waits longer each time and ends as FAILED, so
    // that it never blocks the messages behind it.
    private async Task<string?> DeliverAsync(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var attempt = new Attempt();
        try { return await TryDeliverAsync(db, id, attempt, ct); }
        // Another rule's message with the same words is on its way to the same person, or another instance changed the row: the next run sees the result.
        catch (Exception e) when (PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); return null; }
        catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct))
        {
            logger.LogWarning("Notice delivery {DeliveryId} could not be processed ({ExceptionType}).", id, e.GetType().Name);
            db.ChangeTracker.Clear(); var row = await db.NoticeDeliveries.SingleOrDefaultAsync(d => d.Id == id, ct);
            if (row == null || row.State != NoticeDeliveryPolicy.Queued || !attempt.Counted && row.LeaseUntil >= time.GetUtcNow()) return null;
            if (!attempt.Counted) row.Attempts = Math.Min(row.Attempts + 1, InvitationDeliveryPolicy.MaxAttempts);
            var step = InvitationDeliveryPolicy.After(row.Attempts, InvitationSendOutcome.TransientFailure, time.GetUtcNow());
            return await Finish(db, row, InvitationDeliveryPolicy.Wire(step.State), step.ErrorCode, step.NextAttemptAt, ct);
        }
    }
    private sealed class Attempt { internal bool Counted { get; set; } }

    private async Task<string?> TryDeliverAsync(PoseidonDbContext db, Guid id, Attempt counted, CancellationToken ct)
    {
        db.ChangeTracker.Clear(); var now = time.GetUtcNow();
        var row = await db.NoticeDeliveries.SingleOrDefaultAsync(d => d.Id == id, ct);
        if (row == null || row.State != NoticeDeliveryPolicy.Queued || row.NextAttemptAt > now || row.LeaseUntil >= now) return null;
        var emission = await db.DueNoticeEmissions.AsNoTracking().SingleAsync(e => e.Id == row.EmissionId, ct);
        var day = await CompanyDay.Load(db, now, ct);
        if (await StopAsync(db, row, emission, day, ct) is { } reason) return await Finish(db, row, NoticeDeliveryPolicy.Cancelled, reason, null, ct);
        // As with invitation mail: without a transport a row waits for an instance that can send, unless the operator disabled mail for the whole fleet.
        if (channels.SingleOrDefault(c => c.Code == row.Channel) is not { Configured: true } channel)
            return mail.SweepsUnsent ? await Finish(db, row, NoticeDeliveryPolicy.NotConfigured, InvitationDeliveryPolicy.ErrorNotConfigured, null, ct) : null;
        if (protection.Unprotect(row.TenantId, row.Id, row.ProtectedPayload!) is not { } payload) return await Finish(db, row, NoticeDeliveryPolicy.Failed, InvitationDeliveryPolicy.ErrorPayloadUnavailable, null, ct);
        // The message goes to the address it was written for. When the person has another confirmed address now, that one is used; never the old one.
        if (await channel.AddressAsync(db, row.RecipientId, ct) is not { } address) return await Finish(db, row, NoticeDeliveryPolicy.Cancelled, NoticeDeliveryPolicy.AddressUnavailable, null, ct);
        if (row.Attempts >= InvitationDeliveryPolicy.MaxAttempts) return await Finish(db, row, NoticeDeliveryPolicy.Failed, InvitationDeliveryPolicy.ErrorExhausted, null, ct);
        var attempt = row.Attempts + 1; row.Attempts = attempt; row.LeaseUntil = now + TimeSpan.FromSeconds(mail.LeaseSeconds);
        // The unique index refuses the lease while another row is sending the same message to the same person.
        await db.SaveChangesAsync(ct); counted.Counted = true;
        var vessel = emission.VesselId is { } v ? await db.Vessels.AsNoTracking().Where(x => x.Id == v).Select(x => x.Name).SingleAsync(ct) : null;
        InvitationSendOutcome outcome;
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            deadline.CancelAfter(TimeSpan.FromSeconds(mail.SendTimeoutSeconds + 5));
            try { outcome = await channel.SendAsync(new(address, payload.Language, emission.Source, emission.Detail, vessel, emission.DueDate, DueNoticePolicy.StepNow(emission.DueDate, day.Today, emission.Step), emission.Level, emission.Route), deadline.Token); }
            catch (Exception e) when (!ct.IsCancellationRequested) { outcome = InvitationSendOutcome.TransientFailure; logger.LogWarning("Notice transport fault ({ExceptionType}).", e.GetType().Name); }
        }
        var step = InvitationDeliveryPolicy.After(attempt, outcome, time.GetUtcNow());
        return await Finish(db, row, InvitationDeliveryPolicy.Wire(step.State), step.ErrorCode, step.NextAttemptAt, ct);
    }

    // Why a message is no longer sent; null when it still is.
    private async Task<string?> StopAsync(PoseidonDbContext db, NoticeDelivery row, DueNoticeEmission emission, CompanyDay day, CancellationToken ct)
    {
        if (await db.NoticeDeliveries.AsNoTracking().AnyAsync(d => d.DeliveryKey == row.DeliveryKey && d.State == NoticeDeliveryPolicy.Sent, ct)) return NoticeDeliveryPolicy.AlreadyTold;
        var rule = await db.DueNoticeRules.AsNoTracking().SingleOrDefaultAsync(r => r.RuleKey == emission.RuleKey && r.State == CompanyRulePolicy.Approved, ct);
        if (rule == null || DueNoticeEndpoints.Content(rule) is not { Active: true } content || content.Source != emission.Source || !content.Channels.Contains(row.Channel)) return NoticeDeliveryPolicy.RuleEnded;
        var record = (await DueNoticeSources.Load(db, emission.Source, day, emission.VesselId, ct)).SingleOrDefault(r => r.Id == emission.RecordId && r.Detail == emission.Detail);
        if (record == null || record.DueDate != emission.DueDate) return NoticeDeliveryPolicy.SourceChanged;
        var person = (await NoticePeople.Load(settings, db, ct)).SingleOrDefault(p => p.Actor.Id == row.RecipientId);
        if (emission.Level == DueNoticePolicy.RuleEscalation)
        {
            // REST-BACKEND-20261224: the company escalation rule is still in force, and this person is still its target now.
            var company = await db.NotificationEscalationRules.AsNoTracking().SingleOrDefaultAsync(r => r.Id == emission.EscalationRuleId, ct);
            if (company is not { Active: true } || !NotificationEscalationRulePolicy.DueSourceKinds.Contains(company.SourceKind)) return NoticeDeliveryPolicy.RuleEnded;
            if (person == null || !(await DueRuleTargets.LiveAsync(db, [company], ct)).Contains(company.Id) || !DueRuleTargets.Names(db.TenantId, company, person) ||
                !await new DueNoticeReader(db, [record.Id]).MayRead(person.Actor, record, ct)) return NoticeDeliveryPolicy.NoAccess;
        }
        else
        {
            var role = emission.Level == DueNoticePolicy.Primary ? content.RecipientRole : content.EscalationRole;
            if (person == null || role == null || !person.Holds(role) || !await new DueNoticeReader(db, [record.Id]).MayRead(person.Actor, record, ct)) return NoticeDeliveryPolicy.NoAccess;
        }
        var preference = await db.NoticeChannelPreferences.AsNoTracking().SingleOrDefaultAsync(p => p.ActorId == row.RecipientId, ct);
        return DueNoticePolicy.Muted(row.Channel, emission.Mandatory, emission.Source, preference?.MutedInApp ?? [], preference?.MutedEmail ?? [], preference?.MutedPush ?? []) ? NoticeDeliveryPolicy.MutedByPerson : null;
    }

    private async Task<string?> Finish(PoseidonDbContext db, NoticeDelivery row, string state, string? code, DateTimeOffset? next, CancellationToken ct)
    {
        row.State = state; row.LastErrorCode = code; row.LeaseUntil = null;
        if (state == NoticeDeliveryPolicy.Queued) row.NextAttemptAt = next; else { row.ProtectedPayload = null; row.CompletedAt = time.GetUtcNow(); }
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return null; }
        logger.LogInformation("Notice delivery {DeliveryId} is {State} ({Code}).", row.Id, state, code ?? "-");
        return state;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var wait = channels.Any(c => c.Configured) && mail.PollSeconds is >= 1 and <= 3600 ? TimeSpan.FromSeconds(mail.PollSeconds) : InvitationDeliveryDispatcher.UnconfiguredSweep;
            try { await Task.Delay(wait, time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("Notice delivery is unavailable ({ExceptionType}).", e.GetType().Name); }
        }
    }
}
