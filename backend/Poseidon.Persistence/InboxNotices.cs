using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// UAT4-NOTIFY: one in-app notice for one person (58.01 Rev3 PL-033/PL-042/PL-045). Only the record kind, id, state and in-app
// link are kept: no reason text, no actor, no content. ReadAt is set once by the recipient; the row is never deleted here
// (PL-046: retention is a separate policy lifecycle).
public sealed class InboxNotice : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RecipientId { get; set; }
    public string Topic { get; set; } = "";
    public string RecordKind { get; set; } = "";
    public Guid RecordId { get; set; }
    // The vessel of the record, if it has one: the inbox masks the notice when the recipient no longer sees the vessel.
    public Guid? VesselId { get; set; }
    public string RecordState { get; set; } = "";
    public string Route { get; set; } = "";
    public string DedupeKey { get; set; } = "";
    // NP-03: the date a reminder is about (empty: the record has no usable date) and whether the person may switch it off.
    public DateOnly? DueDate { get; set; }
    public bool Mandatory { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public uint Version { get; set; }
}

internal static class InboxNoticeStorage
{
    internal static void Configure(ModelBuilder model)
    {
        var topics = string.Join(',', WorkflowNoticePolicy.Topics.Select(t => $"'{t}'"));
        var kinds = string.Join(',', WorkflowNoticePolicy.Kinds.Select(k => $"'{k}'"));
        model.Entity<InboxNotice>(b =>
        {
            b.ToTable("InboxNotices", "engagement", t => t.HasCheckConstraint("CK_InboxNotice_Shape",
                $"\"Topic\" IN ({topics}) AND \"RecordKind\" IN ({kinds}) AND \"Route\" LIKE '/app/%' AND \"RecipientId\" <> '00000000-0000-0000-0000-000000000000' AND (\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\")"));
            b.HasKey(n => new { n.TenantId, n.Id });
            b.HasIndex(n => new { n.TenantId, n.DedupeKey }).IsUnique().HasDatabaseName("UX_InboxNotice_Dedupe");
            b.HasIndex(n => new { n.TenantId, n.RecipientId, n.CreatedAt }).HasDatabaseName("IX_InboxNotice_Recipient");
            b.Property(n => n.Topic).HasMaxLength(24); b.Property(n => n.RecordKind).HasMaxLength(32);
            b.Property(n => n.RecordState).HasMaxLength(WorkflowNoticePolicy.MaxState); b.Property(n => n.Route).HasMaxLength(WorkflowNoticePolicy.MaxRoute);
            b.Property(n => n.DedupeKey).HasMaxLength(WorkflowNoticePolicy.MaxKey);
            b.Property(n => n.Version).IsRowVersion();
        });
    }

    // Only the recipient's first read changes a notice; a notice is never deleted on the business path.
    internal static void Guard(IEnumerable<EntityEntry> changes)
    {
        foreach (var e in changes.Where(e => e.Entity is InboxNotice))
        {
            if (e.State == EntityState.Deleted) throw new InvalidOperationException("Inbox notices are kept; hiding or retention is a separate lifecycle.");
            if (e.State == EntityState.Modified && (e.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(InboxNotice.ReadAt)) ||
                e.Property(nameof(InboxNotice.ReadAt)).OriginalValue != null || e.Property(nameof(InboxNotice.ReadAt)).CurrentValue == null))
                throw new InvalidOperationException("An inbox notice only records its first read.");
            if (e.State == EntityState.Added && e.Entity is InboxNotice n && (!WorkflowNoticePolicy.Topics.Contains(n.Topic) || !WorkflowNoticePolicy.Kinds.Contains(n.RecordKind) ||
                !WorkflowNoticePolicy.SafeRoute(n.Route) || n.RecipientId == Guid.Empty || n.ReadAt != null))
                throw new InvalidOperationException("Inbox notice shape is invalid.");
        }
    }
}

// The one hook every decision path passes: the audited SaveChanges. It reads the state changes of the tracked records and adds
// the notices in the same transaction, so a rolled-back command leaves no notice and a replayed command (receipt) changes no
// state and adds none. Recipients come only from the stored record (authors, named reporter, task assignee, reviewer).
public static class InboxNoticeEmitter
{
    private sealed record Source(Type Type, string Kind, string StateProperty, Func<object, Guid> Record, Func<object, Guid?> Vessel,
        Func<object, string> Route, Func<EntityEntry, IEnumerable<Guid>> Preparers, Func<object, bool>? Applies = null);

    private static IEnumerable<Guid> Json(EntityEntry e) => Ids(e.Property("AuthorsJson").CurrentValue as string);
    private static IEnumerable<Guid> Ids(string? json)
    {
        if (string.IsNullOrEmpty(json)) return [];
        try { return JsonSerializer.Deserialize<Guid[]>(json) ?? []; } catch (JsonException) { return []; }
    }
    private static IEnumerable<Guid> Strings(IEnumerable<string>? values) =>
        (values ?? []).Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty);
    private static Source S<T>(string kind, Func<T, Guid> record, Func<T, Guid?> vessel, Func<T, string> route, Func<EntityEntry, IEnumerable<Guid>> preparers,
        string state = "State", Func<T, bool>? applies = null) where T : class =>
        new(typeof(T), kind, state, o => record((T)o), o => vessel((T)o), o => route((T)o), preparers, applies == null ? null : o => applies((T)o));

    private static readonly Source[] Sources =
    [
        S<TenantDefinition>(WorkflowNoticePolicy.TenantDefinition, d => d.Id, _ => null, d => d.Kind == TenantDefinitionPolicy.FieldSet ? "/app/dynamic-fields" : "/app/system-lookups", Json),
        S<RiskMethod>(WorkflowNoticePolicy.RiskMethod, m => m.Id, _ => null, _ => "/app/risk-template-library",
            e => e.Property(nameof(RiskMethod.ActorId)).OriginalValue is Guid g ? [g] : [], state: nameof(RiskMethod.Status)),
        S<WorkflowDefinition>(WorkflowNoticePolicy.WorkflowDefinition, d => d.Id, _ => null, d => $"/app/workflow-engine?id={d.Id:D}", Json),
        S<WorkflowSetting>(WorkflowNoticePolicy.WorkflowSetting, s => s.Id, _ => null, s => $"/app/workflow-engine?setting={s.Id:D}", Json),
        S<RiskTemplateRevision>(WorkflowNoticePolicy.RiskTemplate, r => r.TemplateId, _ => null, r => $"/app/risk-template-library?id={r.TemplateId:D}", Json, state: nameof(RiskTemplateRevision.Status)),
        S<RiskAssessment>(WorkflowNoticePolicy.RiskAssessment, r => r.Id, r => r.VesselId, r => $"/app/risk-assessment/{r.VesselId:D}?id={r.Id:D}", Json),
        S<RewardDefinition>(WorkflowNoticePolicy.RewardDefinition, d => d.Id, _ => null, d => $"/app/reward-and-incentive?tab={(d.Kind == RewardPolicy.Catalog ? "catalog" : "programs")}", Json),
        S<WorkPermit>(WorkflowNoticePolicy.WorkPermit, p => p.Id, p => p.VesselId, p => $"/app/ptw-center?vessel={p.VesselId:D}&permit={p.Id:D}", Json),
        S<SafetyInvestigation>(WorkflowNoticePolicy.SafetyInvestigation, i => i.EventId, i => i.VesselId, i => $"/app/safety-events?vessel={i.VesselId:D}&event={i.EventId:D}", Json),
        // Only a NAMED reporter is told; a confidential report keeps the reporter out of every notice row (61.01 §10).
        S<SafetyEvent>(WorkflowNoticePolicy.SafetyEvent, x => x.Id, x => x.VesselId, x => $"/app/safety-events?vessel={x.VesselId:D}&event={x.Id:D}",
            e => e.Entity is SafetyEvent { ReportedBy: { } by } ? [by] : [], applies: x => x.ReportingMode == SafetyEventPolicy.Named),
        S<MocRecord>(WorkflowNoticePolicy.Moc, m => m.Id, m => m.VesselId, m => $"/app/management-of-change/{m.VesselId:D}?id={m.Id:D}", Json),
        S<IntegrationDefinition>(WorkflowNoticePolicy.IntegrationDefinition, d => d.Id, _ => null,
            d => $"/app/{(d.Kind == IntegrationPolicy.Mapping ? "integration-mapping" : "connector-catalog")}?id={d.Id:D}", Json),
        S<HrLeaveRequest>(WorkflowNoticePolicy.HrLeaveRequest, r => r.Id, _ => null, _ => "/app/people-workspace/leave", e => Strings(((HrLeaveRequest)e.Entity).Authors)),
        S<HrContract>(WorkflowNoticePolicy.HrContract, r => r.Id, _ => null, _ => "/app/people-workspace/contracts", e => Strings(((HrContract)e.Entity).Authors)),
        S<HrPlacement>(WorkflowNoticePolicy.HrPlacement, r => r.Id, _ => null, _ => "/app/people-workspace", e => Strings(((HrPlacement)e.Entity).Authors)),
        S<HrExitPlan>(WorkflowNoticePolicy.HrExitPlan, r => r.Id, _ => null, _ => "/app/people-workspace", e => Strings(((HrExitPlan)e.Entity).Authors)),
        S<HrTransfer>(WorkflowNoticePolicy.HrTransfer, r => r.Id, _ => null, _ => "/app/people-workspace", e => Strings(((HrTransfer)e.Entity).Authors)),
        S<HrShiftRoster>(WorkflowNoticePolicy.HrShiftRoster, r => r.Id, _ => null, _ => "/app/people-workspace", e => Strings(((HrShiftRoster)e.Entity).Authors)),
    ];

    private static string Occurrence(EntityEntry e, string after)
    {
        var revision = e.Metadata.FindProperty("Revision") is { } r && e.Property(r.Name).CurrentValue is long rev ? rev : 0;
        var version = e.Metadata.FindProperty("Version") is { } v && e.State != EntityState.Added && e.Property(v.Name).OriginalValue is uint x ? x : 0;
        return $"{revision}.{version}.{after}";
    }

    internal static async ValueTask<List<InboxNotice>> Emit(PoseidonDbContext db, IReadOnlyList<EntityEntry> changes, string actorId, bool asynchronous, CancellationToken ct)
    {
        var notices = await Derive(db, changes, actorId, asynchronous, ct);
        db.InboxNotices.AddRange(notices);
        return notices;
    }

    // Derives the notices of a set of tracked changes without adding them (the audited save adds them). Reads only the tracked
    // entries and, for a new workflow task whose run is not tracked, the vessel of that run.
    public static async ValueTask<List<InboxNotice>> Derive(PoseidonDbContext db, IReadOnlyList<EntityEntry> changes, string actorId, bool asynchronous, CancellationToken ct)
    {
        Guid? actor = Guid.TryParse(actorId, out var parsed) ? parsed : null;
        var now = db.Clock.GetUtcNow(); var notices = new List<InboxNotice>();
        void Add(Guid tenant, Guid recipient, string topic, string kind, Guid record, Guid? vessel, string state, string route, string occurrence)
        {
            if (!WorkflowNoticePolicy.SafeRoute(route) || state.Length > WorkflowNoticePolicy.MaxState) return;
            var key = WorkflowNoticePolicy.DedupeKey(topic, kind, record, occurrence, recipient);
            if (notices.Any(n => n.TenantId == tenant && n.DedupeKey == key) ||
                db.ChangeTracker.Entries<InboxNotice>().Any(n => n.Entity.TenantId == tenant && n.Entity.DedupeKey == key)) return;
            notices.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), RecipientId = recipient, Topic = topic, RecordKind = kind, RecordId = record,
                VesselId = vessel, RecordState = state, Route = route, DedupeKey = key, CreatedAt = now });
        }
        foreach (var e in changes)
        {
            if (e.State != EntityState.Modified) continue;
            var source = Sources.FirstOrDefault(s => s.Type == e.Entity.GetType());
            if (source == null || source.Applies?.Invoke(e.Entity) == false) continue;
            var state = e.Property(source.StateProperty);
            if (!state.IsModified) continue;
            var (before, after) = (state.OriginalValue as string, state.CurrentValue as string);
            var preparers = source.Preparers(e).ToArray();
            var topic = WorkflowNoticePolicy.Outcome(WorkflowNoticePolicy.Rules[source.Kind], before, after, actor is { } a && preparers.Contains(a));
            if (topic == null) continue;
            var tenant = ((ITenantEntity)e.Entity).TenantId;
            foreach (var recipient in WorkflowNoticePolicy.Recipients(preparers, actor))
                Add(tenant, recipient, topic, source.Kind, source.Record(e.Entity), source.Vessel(e.Entity), after!, source.Route(e.Entity), Occurrence(e, after!));
        }
        // 54.03 §8: a decision task of the workflow engine assigned to a named person (also a reassignment).
        foreach (var e in changes.Where(e => e.State == EntityState.Added && e.Entity is WorkflowTask { State: WorkflowRuntime.Open }))
        {
            var task = (WorkflowTask)e.Entity;
            if (task.AssigneeId == Guid.Empty || task.AssigneeId == actor) continue;
            var instance = db.ChangeTracker.Entries<WorkflowInstance>().FirstOrDefault(i => i.Entity.TenantId == task.TenantId && i.Entity.Id == task.InstanceId)?.Entity;
            Guid? vessel = instance != null ? instance.VesselId : asynchronous
                ? await db.WorkflowInstances.AsNoTracking().Where(i => i.Id == task.InstanceId).Select(i => i.VesselId).FirstOrDefaultAsync(ct)
                : db.WorkflowInstances.AsNoTracking().Where(i => i.Id == task.InstanceId).Select(i => i.VesselId).FirstOrDefault();
            Add(task.TenantId, task.AssigneeId, WorkflowNoticePolicy.Assigned, WorkflowNoticePolicy.WorkflowTask, task.Id, vessel, task.State,
                $"/app/workflow-engine?run={task.InstanceId:D}", "0.0." + task.State);
        }
        // Reward review and appeal: the reviewer named by the assigning person.
        foreach (var e in changes.Where(e => e.State == EntityState.Modified && e.Entity is RewardReview or RewardAppeal))
        {
            var reviewer = e.Property("ReviewerId");
            if (!reviewer.IsModified || reviewer.CurrentValue is not Guid person || Equals(reviewer.OriginalValue, person) || person == actor) continue;
            var (kind, tab, id, tenant, state) = e.Entity switch
            {
                RewardReview r => (WorkflowNoticePolicy.RewardReview, "reviews", r.Id, r.TenantId, r.State),
                RewardAppeal p => (WorkflowNoticePolicy.RewardAppeal, "appeals", p.Id, p.TenantId, p.State),
                _ => throw new InvalidOperationException()
            };
            Add(tenant, person, WorkflowNoticePolicy.Assigned, kind, id, null, state, $"/app/reward-and-incentive?tab={tab}&id={id:D}", Occurrence(e, state));
        }
        return notices;
    }
}
