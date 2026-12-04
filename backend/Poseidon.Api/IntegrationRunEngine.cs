using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// The pinned texts of one activation.
internal sealed record PinnedIntegration(IntegrationActivation Activation, ConnectorContent Connector, string? Address, MappingContent? Mapping, string? TargetPin)
{
    internal bool TargetCurrent => Mapping == null || TargetPin == IntegrationDefinitionEndpoints.TargetPin(Mapping.TargetSchema);
    internal static async Task<PinnedIntegration> Load(PoseidonDbContext db, IntegrationActivation a, CancellationToken ct)
    {
        var connector = await db.IntegrationDefinitionRevisions.AsNoTracking().SingleAsync(r => r.DefinitionId == a.ConnectorId && r.Revision == a.ConnectorRevision, ct);
        var mapping = a.MappingId == null ? null : await db.IntegrationDefinitionRevisions.AsNoTracking().SingleAsync(r => r.DefinitionId == a.MappingId && r.Revision == a.MappingRevision, ct);
        return new(a, IntegrationDefinitionEndpoints.Content<ConnectorContent>(connector.ContentJson), connector.Pin, mapping == null ? null : IntegrationDefinitionEndpoints.Content<MappingContent>(mapping.ContentJson), mapping?.Pin);
    }
}

// What the server of this installation can do for a connector. Only operator configuration answers; no value of it leaves this class.
public sealed class IntegrationGate(IntegrationEndpointPolicies endpoints, IntegrationSecrets secrets, IntegrationRuntimeSettings settings, bool testPartner)
{
    public bool TestPartner => testPartner;
    private IntegrationEndpointPolicies.Entry? Entry(Guid tenant, Guid company, ConnectorContent c, string? pin) => endpoints.For(tenant, company).SingleOrDefault(e => e.Code == c.EndpointPolicyCode && e.Address == pin);
    internal string[] Blockers(Guid tenant, Guid company, ConnectorContent? approved, string? pin, bool mappingApproved)
    {
        var entry = approved == null ? null : Entry(tenant, company, approved, pin); var partner = entry != null && IntegrationTestPartner.Owns(entry.Address);
        return IntegrationRuntime.Blockers(approved, endpoints.For(tenant, company).Length > 0, entry != null, partner || entry?.TokenAddress != null,
            approved != null && (partner ? approved.SecretRef == IntegrationTestPartner.Secret : secrets.Available(tenant, company, approved.SecretRef)), mappingApproved, settings.WorkerOn);
    }
    internal IntegrationRequest? Request(PinnedIntegration p, IntegrationRun run) => Entry(run.TenantId, run.CompanyId, p.Connector, p.Address) is not { } entry ? null :
        new(entry.Address, entry.TokenAddress, p.Connector.AuthType!, () => secrets.Value(run.TenantId, run.CompanyId, p.Connector.SecretRef), p.Connector.Direction == "OUTBOUND" ? Encoding.UTF8.GetBytes(run.StagedJson!) : null, run.RemoteKey, run.VesselId);
}

// The steps of one run. Every change is one audited save of the head together with its event.
internal static class IntegrationRunEngine
{
    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    internal static IntegrationRun Create(IntegrationActivation a, Guid id, string trigger, bool dryRun, Guid? startedBy, DateTimeOffset now) => new()
    { TenantId = a.TenantId, CompanyId = a.CompanyId, Id = id, ActivationId = a.Id, VesselId = a.VesselId, Trigger = trigger, DryRun = dryRun, StartedBy = startedBy, RemoteKey = id, CreatedAt = now, SavedAt = now };
    internal static IntegrationRunEvent Event(IntegrationRun r, string? reason, Guid? actor) => new() { TenantId = r.TenantId, RunId = r.Id, Revision = r.Revision, State = r.State, Code = r.ErrorCode, Reason = reason, ActorId = actor, At = r.SavedAt };
    // A new run enters the store in the state it already has.
    internal static void Add(PoseidonDbContext db, IntegrationRun r, string? reason, Guid? actor) { db.IntegrationRuns.Add(r); db.IntegrationRunEvents.Add(Event(r, reason, actor)); }
    internal static void Set(IntegrationRun r, string state, string? code, DateTimeOffset now)
    {
        r.State = state; r.ErrorCode = code; r.SavedAt = now; r.EndedAt = IntegrationRuntime.OpenStates.Contains(state) ? null : now; r.LeaseUntil = null; r.NextAttemptAt = null;
        if (state is IntegrationRuntime.Accepted or IntegrationRuntime.Rejected or IntegrationRuntime.Cancelled or IntegrationRuntime.Closed or IntegrationRuntime.Delivered) r.StagedJson = null;
    }
    internal static void Move(PoseidonDbContext db, IntegrationRun r, string state, string? code, string? reason, Guid? actor, DateTimeOffset now) { Set(r, state, code, now); r.Revision++; db.IntegrationRunEvents.Add(Event(r, reason, actor)); }

    // The answer of a source becomes rows of the target template. accepted: hash of the last content that really entered the records.
    // Content that cannot be used ends the run, because the same content would fail again.
    internal static void Receive(IntegrationRun r, PinnedIntegration p, byte[] bytes, (SourceRecord[]? Records, string? Failure) source, string? accepted, CrewProfileProtection protection, DateTimeOffset now)
    {
        r.SourceHash = Hash(bytes); var mapping = p.Mapping!;
        if (source.Failure != null) { r.TotalRows = 0; Set(r, r.DryRun ? IntegrationRuntime.Checked : IntegrationRuntime.DeadLetter, source.Failure, now); return; }
        var staged = IntegrationRuntime.Map(mapping, ImportTemplates.Definition(mapping.TargetSchema)!, source.Records!);
        r.TotalRows = source.Records!.Length; r.MappedRows = staged.Failure == null ? staged.Table.Rows.Length : 0;
        r.ResultsJson = JsonSerializer.Serialize(staged.Rows.Where(x => x.Outcome != "MAPPED").Select(x => x with { Codes = [.. x.Codes.Take(20)] }), RiskCommands.Json);
        if (staged.Failure != null || r.DryRun) { Set(r, r.DryRun ? IntegrationRuntime.Checked : IntegrationRuntime.DeadLetter, staged.Failure, now); return; }
        if (accepted == r.SourceHash) { Set(r, IntegrationRuntime.Unchanged, null, now); return; }
        var table = JsonSerializer.Serialize(staged.Table, RiskCommands.Json);
        if (mapping.TargetSchema == "crew")
        {
            if (!protection.Available) { r.MappedRows = 0; Set(r, IntegrationRuntime.DeadLetter, "PROTECTED_STORAGE_UNAVAILABLE", now); return; }
            table = protection.EncryptImport(r.TenantId, r.Id, table);
        }
        r.StagedJson = table; Set(r, IntegrationRuntime.Staged, null, now);
    }
    // Only a committed import counts: a review whose import was never completed does not hide the same content.
    internal static Task<string?> Accepted(PoseidonDbContext db, Guid activation, CancellationToken ct) => db.IntegrationRuns.AsNoTracking().Where(r => r.ActivationId == activation && r.State == IntegrationRuntime.Accepted && db.ImportBatches.Any(b => b.Id == r.ImportBatchId && b.State == "Committed"))
        .OrderByDescending(r => r.ReviewedAt).Select(r => r.SourceHash).FirstOrDefaultAsync(ct);

    // The fixed export format. Vessel and equipment only; free notes are left out because they can hold personal data.
    internal static async Task<(string? Json, int Rows)> Export(PoseidonDbContext db, IntegrationActivation a, DateTimeOffset now, CancellationToken ct)
    {
        var vessel = await db.Vessels.AsNoTracking().SingleAsync(v => v.Id == a.VesselId, ct); object[] items;
        if (a.Category == "vessel") items = [new { recordKey = vessel.Id, baseVersion = vessel.Version, vessel.Code, vessel.Name }];
        else items = [.. (await db.Assets.AsNoTracking().Where(x => x.VesselId == a.VesselId).OrderBy(x => x.Code).ThenBy(x => x.Id).Take(IntegrationRuntime.MaxExport + 1).ToArrayAsync(ct))
            .Select(x => new { recordKey = x.Id, baseVersion = x.Version, parentRef = x.ParentId, x.Code, x.Name, x.Level, x.SystemFamily, x.EquipmentType, x.Criticality, x.Maker, x.Model, x.SerialNumber, x.Location, x.CommissionDate })];
        var json = JsonSerializer.Serialize(new { schema = "poseidon.export.v1", domain = a.Category, vesselId = vessel.Id, vesselCode = vessel.Code, createdAt = now, items }, RiskCommands.Json);
        return items.Length > IntegrationRuntime.MaxExport || Encoding.UTF8.GetByteCount(json) > IntegrationRuntime.MaxBytes ? (null, items.Length) : (json, items.Length);
    }
}

// 63.02 §9-14: starts due scheduled runs and carries out the HTTPS requests. A run is claimed with a lease in one save, the request happens outside
// of any transaction, and the result is saved only on the claimed revision. It decides nothing and writes no business record.
internal sealed class IntegrationRunWorker : BackgroundService
{
    public const string ActorId = "system:integration-runtime";
    private const int TenantsPerRun = 64, RunsPerTenant = 10;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(3);
    private readonly IConfiguration configuration; private readonly IHostEnvironment environment; private readonly IntegrationRuntimeSettings options; private readonly FederationSettings people; private readonly IntegrationGate gate;
    private readonly IIntegrationTransport transport; private readonly CrewProfileProtection protection; private readonly TimeProvider time; private readonly ILogger<IntegrationRunWorker> logger; private Guid cursor = Guid.Empty;
    public IntegrationRunWorker(IConfiguration configuration, IHostEnvironment environment, IntegrationRuntimeSettings options, FederationSettings people, IntegrationGate gate, IIntegrationTransport transport, CrewProfileProtection protection, TimeProvider time, ILogger<IntegrationRunWorker> logger)
    { this.configuration = configuration; this.environment = environment; this.options = options; this.people = people; this.gate = gate; this.transport = transport; this.protection = protection; this.time = time; this.logger = logger; }

    private PoseidonDbContext? Open(Guid tenant)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        return string.IsNullOrWhiteSpace(connection) ? null : new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant,
            new ActorContext(ActorId, "System", Guid.NewGuid().ToString("N"), Source: "IntegrationRuntime"), timeProvider: time);
    }
    // Requests whose process stopped are cleared up whatever the state of the activation is. A waiting run counts only while its activation is in use:
    // otherwise runs of paused activations would fill every check and nothing behind them would move.
    internal static IQueryable<IntegrationRun> Lost(IQueryable<IntegrationRun> runs, DateTimeOffset now) => runs.Where(r => r.State == IntegrationRuntime.Running && r.LeaseUntil < now);
    internal static IQueryable<IntegrationRun> Due(IQueryable<IntegrationRun> runs, IQueryable<IntegrationActivation> activations, DateTimeOffset now) => runs.Where(r => (r.State == IntegrationRuntime.Queued || r.State == IntegrationRuntime.RetryWait) && r.NextAttemptAt <= now &&
        activations.Any(a => a.TenantId == r.TenantId && a.Id == r.ActivationId && a.State == IntegrationRuntime.Active));
    private static IQueryable<IntegrationActivation> Scheduled(IQueryable<IntegrationActivation> rows, DateTimeOffset now) => rows.Where(a => a.State == IntegrationRuntime.Active && a.NextRunAt <= now);

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        Guid[] due; var moved = 0; var now = time.GetUtcNow();
        await using (var scan = Open(Guid.Empty))
        {
            if (scan == null) return 0;
            var runs = scan.IntegrationRuns.IgnoreQueryFilters().AsNoTracking();
            due = await Lost(runs, now).Select(r => r.TenantId).Union(Due(runs, scan.IntegrationActivations.IgnoreQueryFilters(), now).Select(r => r.TenantId)).Union(Scheduled(scan.IntegrationActivations.IgnoreQueryFilters().AsNoTracking(), now).Select(a => a.TenantId)).ToArrayAsync(ct);
        }
        var tenants = due.Order().Where(t => t.CompareTo(cursor) > 0).Concat(due.Order().Where(t => t.CompareTo(cursor) <= 0)).Take(TenantsPerRun).ToArray(); if (tenants.Length > 0) cursor = tenants[^1];
        foreach (var tenant in tenants)
        {
            try
            {
                await using var db = Open(tenant); if (db == null) return moved;
                var skipped = HeldBack(now);
                foreach (var id in await Lost(db.IntegrationRuns, now).Where(r => !skipped.Contains(r.Id)).OrderBy(r => r.LeaseUntil).ThenBy(r => r.Id).Select(r => r.Id).Take(RunsPerTenant).ToArrayAsync(ct)) moved += await One(db, id, "run", () => Dispatch(db, id, ct), ct);
                foreach (var id in await Scheduled(db.IntegrationActivations, now).Where(a => !skipped.Contains(a.Id)).OrderBy(a => a.NextRunAt).ThenBy(a => a.Id).Select(a => a.Id).Take(RunsPerTenant).ToArrayAsync(ct)) moved += await One(db, id, "schedule", () => Schedule(db, id, ct), ct);
                foreach (var id in await Due(db.IntegrationRuns, db.IntegrationActivations, time.GetUtcNow()).Where(r => !skipped.Contains(r.Id)).OrderBy(r => r.SavedAt).ThenBy(r => r.Id).Select(r => r.Id).Take(RunsPerTenant).ToArrayAsync(ct)) moved += await One(db, id, "run", () => Dispatch(db, id, ct), ct);
            }
            catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested)) { logger.LogWarning("Integration runs of one tenant could not be checked ({ExceptionType}).", e.GetType().Name); }
        }
        return moved;
    }
    // A record that failed is left out for a while, so that the ones behind it get their turn. It is tried again later and is never given up.
    private static readonly TimeSpan HoldBack = TimeSpan.FromMinutes(5);
    private readonly Dictionary<Guid, DateTimeOffset> held = [];
    private Guid[] HeldBack(DateTimeOffset now) { foreach (var id in held.Where(x => x.Value <= now).Select(x => x.Key).ToArray()) held.Remove(id); return [.. held.Keys]; }
    // A command on the same record wins; the next check sees its result. One failing record does not stop the others.
    private async Task<int> One(PoseidonDbContext db, Guid id, string step, Func<Task<bool>> work, CancellationToken ct)
    {
        try { db.ChangeTracker.Clear(); return await work() ? 1 : 0; }
        catch (Exception e) when (e is DbUpdateConcurrencyException || PostgresFailure.IsSerialization(e)) { return 0; }
        catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested)) { held[id] = time.GetUtcNow() + HoldBack; logger.LogWarning("Integration {Step} {RecordId} could not be carried out ({ExceptionType}).", step, id, e.GetType().Name); return 0; }
        finally { db.ChangeTracker.Clear(); }
    }
    private async Task<bool> Schedule(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var now = time.GetUtcNow(); var a = await db.IntegrationActivations.SingleAsync(x => x.Id == id, ct); if (a.State != IntegrationRuntime.Active || a.NextRunAt > now) return false;
        // Missed times are not made up for, and a run that waits for a person is not overtaken.
        a.NextRunAt = now + TimeSpan.FromSeconds(a.IntervalSeconds!.Value); var open = await db.IntegrationRuns.AnyAsync(r => r.ActivationId == id && r.EndedAt == null, ct);
        if (!open) { var run = IntegrationRunEngine.Create(a, Guid.NewGuid(), "SCHEDULE", false, null, now); run.NextAttemptAt = now; IntegrationRunEngine.Add(db, run, null, null); }
        await db.SaveChangesAsync(ct); return !open;
    }
    private async Task<bool> Dispatch(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        var now = time.GetUtcNow(); var run = await db.IntegrationRuns.SingleAsync(r => r.Id == id, ct); var a = await db.IntegrationActivations.SingleAsync(x => x.Id == run.ActivationId, ct); var p = await PinnedIntegration.Load(db, a, ct); var export = p.Connector.Direction == "OUTBOUND";
        if (run.State == IntegrationRuntime.Running)
        {
            if (!(run.LeaseUntil < now)) return false;
            // The process stopped during a request. An export may have arrived, so it is never repeated without a person.
            if (export) IntegrationRunEngine.Move(db, run, IntegrationRuntime.Unknown, "RESULT_UNKNOWN", null, null, now); else Later(db, run, "LEASE_LOST", now);
            await db.SaveChangesAsync(ct); return true;
        }
        if (run.State is not (IntegrationRuntime.Queued or IntegrationRuntime.RetryWait) || !(run.NextAttemptAt <= now) || a.State != IntegrationRuntime.Active) return false;
        // Configuration and accounts are checked again at every attempt, so a withdrawn address, secret or right stops the exchange.
        var blocked = !Activator(a) ? "ACTIVATOR_UNAVAILABLE" : gate.Blockers(a.TenantId, a.CompanyId, p.Connector, p.Address, p.TargetCurrent).Length > 0 ? "NOT_CONFIGURED" : null;
        if (blocked != null || gate.Request(p, run) is not { } request) { IntegrationRunEngine.Move(db, run, IntegrationRuntime.DeadLetter, blocked ?? "NOT_CONFIGURED", null, null, now); await db.SaveChangesAsync(ct); return true; }
        IntegrationRunEngine.Move(db, run, IntegrationRuntime.Running, null, null, null, now); run.Attempts++; run.LastAttemptAt = now; run.LeaseUntil = now + Lease; run.HttpStatus = null;
        await db.SaveChangesAsync(ct);

        IntegrationAnswer answer;
        try { answer = await transport.SendAsync(request, ct); }
        catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested)) { logger.LogWarning("Integration run {RunId} failed in the transport ({ExceptionType}).", id, e.GetType().Name); answer = export ? IntegrationAnswer.Fail("UNKNOWN", "RESULT_UNKNOWN") : IntegrationAnswer.Fail("TRANSIENT", "CONNECTION_FAILED"); }

        now = time.GetUtcNow(); run.HttpStatus = answer.Status;
        if (answer.Kind == "UNKNOWN") IntegrationRunEngine.Move(db, run, IntegrationRuntime.Unknown, "RESULT_UNKNOWN", null, null, now);
        else if (answer.Kind == "TRANSIENT") Later(db, run, answer.Code!, now);
        else if (answer.Kind != "OK") IntegrationRunEngine.Move(db, run, IntegrationRuntime.DeadLetter, answer.Code, null, null, now);
        else if (export) IntegrationRunEngine.Move(db, run, IntegrationRuntime.Delivered, null, null, null, now);
        else
        {
            IntegrationRunEngine.Receive(run, p, answer.Body, IntegrationRuntime.ReadJson(answer.Body, p.Mapping!), await IntegrationRunEngine.Accepted(db, a.Id, ct), protection, now);
            run.Revision++; db.IntegrationRunEvents.Add(IntegrationRunEngine.Event(run, null, null));
        }
        // xmin of the claimed row: a result after a lost lease is dropped.
        await db.SaveChangesAsync(ct); return true;
    }
    private static void Later(PoseidonDbContext db, IntegrationRun run, string code, DateTimeOffset now)
    {
        var wait = IntegrationRuntime.RetryAfter(run.Attempts); IntegrationRunEngine.Move(db, run, wait == null ? IntegrationRuntime.DeadLetter : IntegrationRuntime.RetryWait, code, null, null, now); if (wait != null) run.NextAttemptAt = now + wait;
    }
    private bool Activator(IntegrationActivation a) => WorkflowPeople.Find(people, a.TenantId, a.ActivatedBy) is { } m && (m.TenantWideRead || m.TenantWideManage) && ActorResolver.TrustedPermissions(m.Permissions).Contains(IntegrationRuntime.Activate);
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.WorkerOn) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(options.PollSeconds), time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("The integration check is unavailable ({ExceptionType}).", e.GetType().Name); }
        }
    }
}
