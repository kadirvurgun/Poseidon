using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Domain: only for an outbound connector; an inbound one takes the target of its mapping.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationActivateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid ConnectorId, [property: JsonRequired] long ConnectorRevision, Guid? MappingId, long? MappingRevision, [property: JsonRequired] Guid VesselId, string? Domain,
    [property: JsonRequired] string Reason) { public override string ToString() => nameof(IntegrationActivateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationActivationStateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, [property: JsonRequired] string Reason) { public override string ToString() => nameof(IntegrationActivationStateCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationStartCommand([property: JsonRequired] Guid Id, [property: JsonRequired] bool DryRun);
// Content: the bytes of the file in base64. They are read once and never stored.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationFileCommand([property: JsonRequired] Guid Id, [property: JsonRequired] bool DryRun, [property: JsonRequired] string Format, [property: JsonRequired] string Content) { public override string ToString() => nameof(IntegrationFileCommand); }
// AssignmentId: only to accept certificate rows; the person chooses whose certificates they are.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason, Guid? AssignmentId) { public override string ToString() => nameof(IntegrationReviewCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IntegrationReplayCommand([property: JsonRequired] Guid Id, [property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason) { public override string ToString() => nameof(IntegrationReplayCommand); }

public sealed record IntegrationVesselDto(Guid Id, string Code, string Name);
public sealed record IntegrationMappingOptionDto(Guid Id, string Code, int VersionNo, long Revision, string TargetSchema);
// Author: the reader wrote the connector and therefore cannot put it into use.
public sealed record IntegrationRunOptionsDto(Guid ConnectorId, int? VersionNo, long? Revision, string? Direction, string[] Domains, string[] Blockers, bool Author, bool CanActivate, IntegrationVesselDto[] Vessels, IntegrationMappingOptionDto[] Mappings);
// Missing: what stops a new run now. Health comes from the last finished attempt and names its time.
public sealed record IntegrationActivationDto(Guid Id, Guid ConnectorId, string ConnectorCode, int ConnectorVersionNo, string? MappingCode, int? MappingVersionNo, IntegrationVesselDto Vessel, string Category, string Direction, string Protocol, string State,
    string HealthState, string? LastRunState, DateTimeOffset? LastAttemptAt, DateTimeOffset? LastSuccessAt, int? IntervalSeconds, DateTimeOffset? NextRunAt, string[] Missing, Guid? OpenRunId, Guid ActivatedBy, DateTimeOffset ActivatedAt, string Reason, Guid? ChangedBy, string? ChangeReason, DateTimeOffset? EndedAt,
    ReviewPersonDto[] People, uint Version, bool CanPause, bool CanResume, bool CanEnd, bool CanStart, bool CanUpload, bool SampleFile);
public sealed record IntegrationActivationPageDto(IntegrationActivationDto[] Items, int Offset, int Limit, bool HasMore);
public sealed record IntegrationRunRowDto(Guid Id, Guid ConnectorId, string ConnectorCode, string? ConnectorName, IntegrationVesselDto Vessel, string Category, string Direction, string Trigger, bool DryRun, string State, string? ErrorCode, int TotalRows, int MappedRows, int Attempts,
    DateTimeOffset CreatedAt, DateTimeOffset SavedAt);
public sealed record IntegrationRunPageDto(IntegrationRunRowDto[] Items, int Offset, int Limit, bool HasMore);
public sealed record IntegrationRunEventDto(long Revision, string State, string? Code, string? Reason, Guid? ActorId, DateTimeOffset At);
// State: NONE, AVAILABLE or ACCESS_REQUIRED (the reader may not read records of this kind). Document: the prepared export text.
public sealed record IntegrationContentDto(string State, string[] Headers, string[][] Rows, string? Document);
public sealed record IntegrationRunDto(IntegrationRunRowDto Run, int ConnectorVersionNo, string? MappingCode, int? MappingVersionNo, string Protocol, string? SourceHash, int? HttpStatus, int MaxAttempts, DateTimeOffset? LastAttemptAt, DateTimeOffset? NextAttemptAt, DateTimeOffset? EndedAt, Guid? StartedBy, Guid? ReviewedBy,
    DateTimeOffset? ReviewedAt, Guid? ReplayOfId, Guid? ReplayedById, Guid? ImportBatchId, StagedRowResult[] Results, IntegrationContentDto Content, IntegrationRunEventDto[] History, ReviewPersonDto[] People, uint Version, bool CanAccept, bool CanReject, bool CanCancel, bool CanReplay, bool CanDownload);

// 63.02 §9-14 and §18: approved connectors in use. A run brings data to a person or prepares data for sending; it never changes a business
// record. Accepting staged rows opens the existing import of the reviewer, whose preview and commit go through the owner modules' commands.
public static class IntegrationRunEndpoints
{
    private const string Read = "IntegrationRunRead", Command = "IntegrationRunCommand";
    private const int Page = 25;
    internal static bool CanRead(TrustedActor? a) => IntegrationDefinitionEndpoints.CanRead(a, IntegrationPolicy.Connector) && a!.Permissions.Contains(IntegrationRuntime.RunRead);
    private static bool Holds(HttpContext h, TrustedActor a, string permission) => CanRead(a) && a.HasWriteAttribution && a.Permissions.Contains(permission) && CertificateRenewalEndpoints.Human(h, a);
    private static bool Starter(HttpContext h, TrustedActor a) => Holds(h, a, IntegrationRuntime.RunStart);
    // The worker checks this account again before every request, so it must be one it can find.
    private static bool Activator(HttpContext h, TrustedActor a) => Holds(h, a, IntegrationRuntime.Activate) && WorkflowPeople.Find(h.RequestServices.GetRequiredService<FederationSettings>(), a.TenantId, a.Id) != null;
    private static bool Reviewer(HttpContext h, TrustedActor a) => Holds(h, a, IntegrationRuntime.RunReview);
    private static IntegrationGate Gate(HttpContext h) => h.RequestServices.GetRequiredService<IntegrationGate>();
    private static CrewProfileProtection Protection(HttpContext h) => h.RequestServices.GetRequiredService<CrewProfileProtection>();

    internal static IQueryable<IntegrationActivation> Activations(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.IntegrationActivations.Where(x => x.CompanyId == company) : db.IntegrationActivations;
    internal static IQueryable<IntegrationRun> Runs(PoseidonDbContext db, TrustedActor a) => a.ActiveCompanyId is { } company ? db.IntegrationRuns.Where(x => x.CompanyId == company) : db.IntegrationRuns;

    public static void MapIntegrationRuns(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/integration").RequireAuthorization("DirectoryRead");
        g.MapGet("/run-options/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Options(id, h, db)).WithName("IntegrationRunOptions").Produces<IntegrationRunOptionsDto>();
        g.MapGet("/activations", (HttpContext h, PoseidonDbContext db) => ActivationList(h, db)).WithName("IntegrationActivationList").Produces<IntegrationActivationPageDto>();
        g.MapGet("/activations/{id:guid}/sample-file", (Guid id, HttpContext h, PoseidonDbContext db) => Sample(id, h, db)).WithName("IntegrationSampleFile");
        g.MapGet("/runs", (HttpContext h, PoseidonDbContext db) => RunList(h, db)).WithName("IntegrationRunList").Produces<IntegrationRunPageDto>();
        g.MapGet("/runs/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => Detail(id, h, db)).WithName("IntegrationRunRead").Produces<IntegrationRunDto>();
        g.MapGet("/runs/{id:guid}/file", (Guid id, HttpContext h, PoseidonDbContext db) => Download(id, h, db)).WithName("IntegrationRunDownload");

        g.MapPost("/activations", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<IntegrationActivateCommand>(h, db, "IntegrationActivationCreate", Command, false, null, null, (a, _) => Activator(h, a), c => c.Id, c => Activate(c, h), FreshActivation(h)))
            .WithName("IntegrationActivationCreate").Accepts<IntegrationActivateCommand>("application/json").Produces<IntegrationActivationDto>().Produces<RiskFailure>(422);
        g.MapPost("/activations/{id:guid}/state", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<IntegrationActivationStateCommand>(h, db, "IntegrationActivationState", Command, false, id, null, (a, _) => Activator(h, a), _ => id, c => ChangeState(c, h), FreshActivation(h)))
            .WithName("IntegrationActivationState").Accepts<IntegrationActivationStateCommand>("application/json").Produces<IntegrationActivationDto>().Produces<RiskFailure>(422);
        g.MapPost("/activations/{id:guid}/start", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<IntegrationStartCommand>(h, db, "IntegrationRunStart", Command, false, id, null, (a, _) => Starter(h, a), c => c.Id, c => Start(c, h), FreshRun(h)))
            .WithName("IntegrationRunStart").Accepts<IntegrationStartCommand>("application/json").Produces<IntegrationRunDto>().Produces<RiskFailure>(422);
        g.MapPost("/activations/{id:guid}/file", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<IntegrationFileCommand>(h, db, "IntegrationRunFile", Command, false, id, null, (a, _) => Starter(h, a), c => c.Id, c => Receive(c, h), FreshRun(h)))
            .WithFileRateLimit(FileTransferKind.Import).WithName("IntegrationRunFile").Accepts<IntegrationFileCommand>("application/json").Produces<IntegrationRunDto>().Produces<RiskFailure>(422);
        g.MapPost("/runs/{id:guid}/review", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<IntegrationReviewCommand>(h, db, "IntegrationRunReview", Command, false, id, null, (a, _) => Reviewer(h, a), _ => id, c => Review(c, h), FreshRun(h)))
            .WithName("IntegrationRunReview").Accepts<IntegrationReviewCommand>("application/json").Produces<IntegrationRunDto>().Produces<RiskFailure>(422);
        g.MapPost("/runs/{id:guid}/cancel", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<DefinitionReasonCommand>(h, db, "IntegrationRunCancel", Command, false, id, null, (a, _) => Starter(h, a), _ => id, Cancel, FreshRun(h)))
            .WithName("IntegrationRunCancel").Accepts<DefinitionReasonCommand>("application/json").Produces<IntegrationRunDto>();
        g.MapPost("/runs/{id:guid}/replay", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<IntegrationReplayCommand>(h, db, "IntegrationRunReplay", Command, false, id, null, (a, _) => Starter(h, a), c => c.Id, c => Replay(c, h), FreshRun(h)))
            .WithName("IntegrationRunReplay").Accepts<IntegrationReplayCommand>("application/json").Produces<IntegrationRunDto>().Produces<RiskFailure>(422);
    }

    // ---- Activation --------------------------------------------------------------------
    private static RiskOutcome? Reason(string? reason) => !RiskPolicy.Reason(reason) ? RiskOutcome.Fail(400, "invalid_request") : SecretText.Looks(reason) ? RiskOutcome.Fail(422, "secret_material_not_allowed") : null;
    private static Task<IntegrationDefinitionRevision> Revision(PoseidonDbContext db, Guid id, long revision, CancellationToken ct) => db.IntegrationDefinitionRevisions.AsNoTracking().SingleAsync(r => r.DefinitionId == id && r.Revision == revision, ct);
    private static bool Wrote(IntegrationDefinition d, Guid person) => RiskCommands.AuthorIds(d.AuthorsJson).Contains(person);
    private static async Task<RiskOutcome> Activate(RiskContext<IntegrationActivateCommand> c, HttpContext h)
    {
        var cmd = c.Command;
        if (cmd.Id == Guid.Empty || (cmd.MappingId == null) != (cmd.MappingRevision == null)) return RiskOutcome.Fail(400, "invalid_request");
        if (Reason(cmd.Reason) is { } refused) return refused;
        if (await c.Db.IntegrationActivations.AnyAsync(x => x.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var d = await IntegrationDefinitionEndpoints.Visible(c.Db, c.Actor, IntegrationPolicy.Connector).AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.ConnectorId, c.Ct);
        if (d == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (d.State == IntegrationPolicy.Retired) return RiskOutcome.Fail(409, "invalid_state");
        if (d.ApprovedRevision == null) return RiskOutcome.Fail(422, "integration_not_ready", ["approved_version"]);
        if (d.ApprovedRevision != cmd.ConnectorRevision) return RiskOutcome.Fail(409, "version_conflict");
        var source = await Revision(c.Db, d.Id, cmd.ConnectorRevision, c.Ct); var content = IntegrationDefinitionEndpoints.Content<ConnectorContent>(source.ContentJson);
        if (!await c.Actor.Scope(c.Db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == cmd.VesselId && v.CompanyId == d.CompanyId, c.Ct)) return RiskOutcome.Fail(422, "linked_resource_unavailable");
        IntegrationDefinition? mapping = null; var category = cmd.Domain; var target = false; var inbound = content.Direction == "INBOUND";
        if (inbound ? cmd.Domain != null : cmd.MappingId != null) return RiskOutcome.Fail(400, "invalid_request");
        if (cmd.MappingId != null)
        {
            mapping = await IntegrationDefinitionEndpoints.Visible(c.Db, c.Actor, IntegrationPolicy.Mapping).AsNoTracking().SingleOrDefaultAsync(x => x.Id == cmd.MappingId && x.ConnectorId == d.Id, c.Ct);
            if (mapping == null || mapping.State == IntegrationPolicy.Retired) return RiskOutcome.Fail(422, "linked_resource_unavailable");
            if (mapping.ApprovedRevision != cmd.MappingRevision) return RiskOutcome.Fail(409, "version_conflict");
            var text = await Revision(c.Db, mapping.Id, cmd.MappingRevision!.Value, c.Ct);
            category = IntegrationDefinitionEndpoints.Content<MappingContent>(text.ContentJson).TargetSchema; target = text.Pin == IntegrationDefinitionEndpoints.TargetPin(category);
        }
        // Nobody puts an own definition into use.
        if (Wrote(d, c.Actor.Id) || mapping != null && Wrote(mapping, c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        var blockers = Gate(h).Blockers(d.TenantId, d.CompanyId, content, source.Pin, target);
        if (blockers.Length > 0) return RiskOutcome.Fail(422, "integration_not_ready", blockers);
        if (category == null || !content.DomainCodes.Contains(category, StringComparer.Ordinal)) return RiskOutcome.Fail(422, "integration_not_ready", ["connector_domain"]);
        if (await c.Db.IntegrationActivations.AnyAsync(x => x.ConnectorId == d.Id && x.VesselId == cmd.VesselId && x.Category == category && x.State != IntegrationRuntime.Ended, c.Ct)) return RiskOutcome.Fail(409, "integration_already_active");
        var interval = content.Schedule is { Mode: "INTERVAL" } s ? s.IntervalSeconds : null;
        c.Db.IntegrationActivations.Add(new() { TenantId = d.TenantId, CompanyId = d.CompanyId, Id = cmd.Id, ConnectorId = d.Id, ConnectorRevision = cmd.ConnectorRevision, ConnectorVersionNo = source.VersionNo, MappingId = mapping?.Id, MappingRevision = mapping?.ApprovedRevision,
            MappingVersionNo = mapping?.ApprovedVersionNo, VesselId = cmd.VesselId, Category = category, IntervalSeconds = interval, NextRunAt = interval == null ? null : c.Now, ActivatedBy = c.Actor.Id, ActivatedAt = c.Now, Reason = cmd.Reason, SavedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(cmd.Id, 1);
    }
    private static async Task<RiskOutcome> ChangeState(RiskContext<IntegrationActivationStateCommand> c, HttpContext h)
    {
        var cmd = c.Command; var id = c.RouteId!.Value;
        if (!IntegrationRuntime.ActivationActions.Contains(cmd.Action, StringComparer.Ordinal)) return RiskOutcome.Fail(400, "invalid_request");
        if (Reason(cmd.Reason) is { } refused) return refused;
        var a = await Activations(c.Db, c.Actor).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        if (a == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (a.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (a.State == IntegrationRuntime.Ended || cmd.Action == "PAUSE" && a.State != IntegrationRuntime.Active || cmd.Action == "RESUME" && a.State != IntegrationRuntime.Paused) return RiskOutcome.Fail(409, "invalid_state");
        if (cmd.Action == "RESUME")
        {
            if ((await c.Db.IntegrationDefinitions.AsNoTracking().Where(d => d.Id == a.ConnectorId || d.Id == a.MappingId).ToArrayAsync(c.Ct)).Any(d => Wrote(d, c.Actor.Id))) return RiskOutcome.Fail(403, "separation_of_duties");
            if (Missing(h, await PinnedIntegration.Load(c.Db, a, c.Ct)) is { Length: > 0 } missing) return RiskOutcome.Fail(422, "integration_not_ready", missing);
        }
        // What is still open needs a person or an answer first; an end never drops it.
        if (cmd.Action == "END" && await Open(c.Db, a.Id, c.Ct)) return RiskOutcome.Fail(409, "integration_run_open");
        a.State = cmd.Action switch { "PAUSE" => IntegrationRuntime.Paused, "RESUME" => IntegrationRuntime.Active, _ => IntegrationRuntime.Ended };
        a.NextRunAt = cmd.Action == "RESUME" && a.IntervalSeconds != null ? c.Now : null; a.ChangedBy = c.Actor.Id; a.ChangeReason = cmd.Reason; a.EndedAt = cmd.Action == "END" ? c.Now : null; a.SavedAt = c.Now;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(a.Id, 1);
    }
    private static string[] Missing(HttpContext h, PinnedIntegration p) => Gate(h).Blockers(p.Activation.TenantId, p.Activation.CompanyId, p.Connector, p.Address, p.TargetCurrent);

    // ---- Runs --------------------------------------------------------------------------
    private static async Task<(PinnedIntegration? Pinned, RiskOutcome? Failure)> Ready<T>(RiskContext<T> c, HttpContext h, Guid activation, Guid run)
    {
        if (run == Guid.Empty) return (null, RiskOutcome.Fail(400, "invalid_request"));
        var a = await Activations(c.Db, c.Actor).AsNoTracking().SingleOrDefaultAsync(x => x.Id == activation, c.Ct);
        if (a == null) return (null, RiskOutcome.Fail(404, "resource_not_found"));
        if (await c.Db.IntegrationRuns.AnyAsync(r => r.Id == run, c.Ct)) return (null, RiskOutcome.Fail(409, "version_conflict"));
        if (a.State != IntegrationRuntime.Active) return (null, RiskOutcome.Fail(409, "invalid_state"));
        var p = await PinnedIntegration.Load(c.Db, a, c.Ct);
        return Missing(h, p) is { Length: > 0 } missing ? (null, RiskOutcome.Fail(422, "integration_not_ready", missing)) : (p, null);
    }
    private static Task<bool> Open(PoseidonDbContext db, Guid activation, CancellationToken ct) => db.IntegrationRuns.AnyAsync(r => r.ActivationId == activation && r.EndedAt == null, ct);
    private static async Task<RiskOutcome> Added<T>(RiskContext<T> c, IntegrationRun run, string? reason = null)
    {
        IntegrationRunEngine.Add(c.Db, run, reason, c.Actor.Id); await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(run.Id, 1);
    }
    private static bool FileImport(ConnectorContent c) => c is { Direction: "INBOUND", Protocol: IntegrationPolicy.ControlledFile };
    private static async Task<RiskOutcome> Start(RiskContext<IntegrationStartCommand> c, HttpContext h)
    {
        var (p, failure) = await Ready(c, h, c.RouteId!.Value, c.Command.Id); if (failure != null) return failure;
        var a = p!.Activation; if (FileImport(p.Connector)) return RiskOutcome.Fail(409, "invalid_state");
        if (await Open(c.Db, a.Id, c.Ct)) return RiskOutcome.Fail(409, "integration_run_open");
        var run = IntegrationRunEngine.Create(a, c.Command.Id, "MANUAL", c.Command.DryRun, c.Actor.Id, c.Now);
        // The worker asks the source; the answer of this command is the waiting run.
        if (p.Connector.Direction != "OUTBOUND") { run.NextAttemptAt = c.Now; return await Added(c, run); }
        if (!ImportEndpoints.Category(c.Actor, a.VesselId, a.Category, false)) return RiskOutcome.Fail(403, "permission_denied");
        var (json, rows) = await IntegrationRunEngine.Export(c.Db, a, c.Now, c.Ct);
        if (rows == 0) return RiskOutcome.Fail(422, "integration_export_empty");
        if (json == null) return RiskOutcome.Fail(422, "integration_export_too_large");
        run.TotalRows = run.MappedRows = rows; run.SourceHash = IntegrationRunEngine.Hash(Encoding.UTF8.GetBytes(json));
        IntegrationRunEngine.Set(run, c.Command.DryRun ? IntegrationRuntime.Checked : IntegrationRuntime.Prepared, null, c.Now); if (!c.Command.DryRun) run.StagedJson = json;
        return await Added(c, run);
    }
    private static async Task<RiskOutcome> Receive(RiskContext<IntegrationFileCommand> c, HttpContext h)
    {
        var cmd = c.Command; if (cmd.Format is not ("JSON" or "XLSX") || cmd.Content is not { Length: > 0 }) return RiskOutcome.Fail(400, "invalid_request");
        byte[] bytes; try { bytes = Convert.FromBase64String(cmd.Content); } catch (FormatException) { return RiskOutcome.Fail(400, "invalid_request"); }
        var (p, failure) = await Ready(c, h, c.RouteId!.Value, cmd.Id); if (failure != null) return failure;
        var a = p!.Activation; if (!FileImport(p.Connector)) return RiskOutcome.Fail(409, "invalid_state");
        if (await Open(c.Db, a.Id, c.Ct)) return RiskOutcome.Fail(409, "integration_run_open");
        (SourceRecord[]?, string?) records;
        if (cmd.Format == "JSON") records = IntegrationRuntime.ReadJson(bytes, p.Mapping!);
        else try { records = IntegrationRuntime.ReadTable(ImportWorkbook.Parse(bytes), p.Mapping!); } catch (ImportInputException) { records = (null, "SOURCE_INVALID"); }
        var run = IntegrationRunEngine.Create(a, cmd.Id, "FILE", cmd.DryRun, c.Actor.Id, c.Now); run.Attempts = 1; run.LastAttemptAt = c.Now;
        IntegrationRunEngine.Receive(run, p, bytes, records, await IntegrationRunEngine.Accepted(c.Db, a.Id, c.Ct), Protection(h), c.Now);
        return await Added(c, run);
    }
    private static async Task<(IntegrationRun? Run, RiskOutcome? Failure)> Tracked<T>(RiskContext<T> c, uint version)
    {
        var id = c.RouteId!.Value; var r = await Runs(c.Db, c.Actor).SingleOrDefaultAsync(x => x.Id == id, c.Ct);
        return r == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : r.Version != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (r, null);
    }

    // Who brought a run about: everybody who started it or a run that it repeats, and whether a schedule was the beginning.
    private static async Task<(Guid[] People, bool Scheduled)> Origin(PoseidonDbContext db, IntegrationRun r, CancellationToken ct)
    {
        var people = new HashSet<Guid>(); var scheduled = false; var seen = new HashSet<Guid> { r.Id }; var (starter, next) = (r.StartedBy, r.ReplayOfId);
        while (true)
        {
            if (starter is { } person) people.Add(person); else scheduled = true;
            if (next is not { } id || !seen.Add(id)) return ([.. people], scheduled);
            var before = await db.IntegrationRuns.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.StartedBy, x.ReplayOfId }).SingleAsync(ct); (starter, next) = (before.StartedBy, before.ReplayOfId);
        }
    }
    // Nobody started a scheduled run by hand. It comes from the person who put the schedule into use and from the authors of the definitions, so none of them accepts it.
    private static async Task<bool> BehindSchedule(PoseidonDbContext db, IntegrationActivation a, Guid person, CancellationToken ct) =>
        a.ActivatedBy == person || a.State == IntegrationRuntime.Active && a.ChangedBy == person || (await db.IntegrationDefinitions.AsNoTracking().Where(d => d.Id == a.ConnectorId || d.Id == a.MappingId).ToArrayAsync(ct)).Any(d => Wrote(d, person));

    private static async Task<RiskOutcome> Review(RiskContext<IntegrationReviewCommand> c, HttpContext h)
    {
        var cmd = c.Command;
        if (!IntegrationRuntime.Decisions.Contains(cmd.Decision, StringComparer.Ordinal) || cmd.AssignmentId == Guid.Empty) return RiskOutcome.Fail(400, "invalid_request");
        if (Reason(cmd.Reason) is { } refused) return refused;
        var (run, failure) = await Tracked(c, cmd.ExpectedVersion); if (failure != null) return failure;
        var r = run!; if (r.State is not (IntegrationRuntime.Staged or IntegrationRuntime.Prepared)) return RiskOutcome.Fail(409, "invalid_state");
        var (starters, scheduled) = await Origin(c.Db, r, c.Ct); if (starters.Contains(c.Actor.Id)) return RiskOutcome.Fail(403, "separation_of_duties");
        var a = await c.Db.IntegrationActivations.AsNoTracking().SingleAsync(x => x.Id == r.ActivationId, c.Ct); var p = await PinnedIntegration.Load(c.Db, a, c.Ct);
        if (cmd.Decision == "ACCEPT" && scheduled && await BehindSchedule(c.Db, a, c.Actor.Id, c.Ct)) return RiskOutcome.Fail(403, "separation_of_duties");
        var (state, outcome) = cmd.Decision == "REJECT" ? (IntegrationRuntime.Rejected, null) : r.State == IntegrationRuntime.Prepared ? Release(c, h, r, p) : await Accept(c, h, r, p);
        if (outcome != null) return outcome;
        r.ReviewedBy = c.Actor.Id; r.ReviewedAt = c.Now; IntegrationRunEngine.Move(c.Db, r, state, null, cmd.Reason, c.Actor.Id, c.Now);
        if (state == IntegrationRuntime.Queued) r.NextAttemptAt = c.Now; else if (state == IntegrationRuntime.Released) r.LastAttemptAt = c.Now;
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static (string State, RiskOutcome? Failure) Release(RiskContext<IntegrationReviewCommand> c, HttpContext h, IntegrationRun r, PinnedIntegration p)
    {
        if (c.Command.AssignmentId != null) return ("", RiskOutcome.Fail(400, "invalid_request"));
        if (!ImportEndpoints.Category(c.Actor, r.VesselId, p.Activation.Category, false)) return ("", RiskOutcome.Fail(403, "permission_denied"));
        if (p.Connector.Protocol == IntegrationPolicy.ControlledFile) return (IntegrationRuntime.Released, null);
        return Missing(h, p) is { Length: > 0 } missing ? ("", RiskOutcome.Fail(422, "integration_not_ready", missing)) : (IntegrationRuntime.Queued, null);
    }
    private static async Task<(string State, RiskOutcome? Failure)> Accept(RiskContext<IntegrationReviewCommand> c, HttpContext h, IntegrationRun r, PinnedIntegration p)
    {
        var category = p.Activation.Category; var assignment = c.Command.AssignmentId;
        if (!Importer(c.Actor, r.VesselId, category)) return ("", RiskOutcome.Fail(403, "permission_denied"));
        if (!p.TargetCurrent) return ("", RiskOutcome.Fail(422, "integration_not_ready", ["approved_mapping"]));
        if ((category == "certificate") != (assignment != null) || assignment != null && !await c.Db.CrewAssignments.AnyAsync(x => x.Id == assignment && x.VesselId == r.VesselId, c.Ct)) return ("", RiskOutcome.Fail(422, "linked_resource_unavailable"));
        ImportTable table; try { table = Table(h, r, category); } catch (CryptographicException) { return ("", RiskOutcome.Fail(503, "protected_storage_unavailable")); }
        if (!ImportEndpoints.Allowed(h, category, table.Headers, true)) return ("", RiskOutcome.Fail(403, "field_policy_denied"));
        var batch = ImportEndpoints.Staged(h, r.VesselId, category, assignment, r.SourceHash!, await WithVersions(c.Db, r.VesselId, category, assignment, table, c.Ct), c.Now);
        if (batch == null) return ("", RiskOutcome.Fail(503, "protected_storage_unavailable"));
        c.Db.ImportBatches.Add(batch); await c.Db.SaveChangesAsync(c.Ct); r.ImportBatchId = batch.Id;
        return (IntegrationRuntime.Accepted, null);
    }
    private static bool Importer(TrustedActor a, Guid vessel, string category) => a.Permissions.Contains("import.read") && a.Permissions.Contains("import.write") && ImportEndpoints.Category(a, vessel, category, true);
    // A partner does not know the version of a POSEIDON record. It is taken at the acceptance, so a change made after it is a conflict in the
    // import and never overwritten. A mapping that sets the version itself is kept.
    private static async Task<ImportTable> WithVersions(PoseidonDbContext db, Guid vessel, string category, Guid? assignment, ImportTable table, CancellationToken ct)
    {
        if (table.Headers.Contains("base_version") || table.Headers.Length >= ImportWorkbook.MaxColumns) return table;
        var versions = category switch
        {
            "equipment" => await db.Assets.AsNoTracking().Where(x => x.VesselId == vessel).ToDictionaryAsync(x => x.Id, x => x.Version, ct),
            "crew" => await db.CrewAssignments.AsNoTracking().Where(x => x.VesselId == vessel).ToDictionaryAsync(x => x.Id, x => x.Version, ct),
            "certificate" => await db.Credentials.AsNoTracking().Where(x => x.VesselId == vessel && x.AssignmentId == assignment).ToDictionaryAsync(x => x.Id, x => x.Version, ct),
            _ => await db.Vessels.AsNoTracking().Where(x => x.Id == vessel).ToDictionaryAsync(x => x.Id, x => x.Version, ct)
        };
        var key = Array.IndexOf(table.Headers, "record_key");
        string Version(string[] row) => key >= 0 && Guid.TryParseExact(row[key], "D", out var id) && versions.TryGetValue(id, out var v) ? v.ToString(CultureInfo.InvariantCulture) : "";
        return new([.. table.Headers, "base_version"], [.. table.Rows.Select(row => row.Append(Version(row)).ToArray())]);
    }
    private static ImportTable Table(HttpContext h, IntegrationRun r, string category) =>
        JsonSerializer.Deserialize<ImportTable>(category == "crew" ? Protection(h).DecryptImport(r.TenantId, r.Id, r.StagedJson!) : r.StagedJson!, RiskCommands.Json) ?? throw new InvalidDataException("integration_staged_content_unavailable");

    private static async Task<RiskOutcome> Cancel(RiskContext<DefinitionReasonCommand> c)
    {
        if (Reason(c.Command.Reason) is { } refused) return refused;
        var (run, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var r = run!; if (!Cancellable(r)) return RiskOutcome.Fail(409, "invalid_state");
        // An unknown result stays unknown; a person only records that nothing more is done with this run.
        var unknown = r.State == IntegrationRuntime.Unknown; IntegrationRunEngine.Move(c.Db, r, unknown ? IntegrationRuntime.Closed : IntegrationRuntime.Cancelled, unknown ? r.ErrorCode : null, c.Command.Reason, c.Actor.Id, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(r.Id, r.Revision);
    }
    private static bool Cancellable(IntegrationRun r) => r.State is IntegrationRuntime.Queued or IntegrationRuntime.RetryWait or IntegrationRuntime.Staged or IntegrationRuntime.Prepared or IntegrationRuntime.Unknown;
    private static bool Replayable(IntegrationRun r, ConnectorContent c) => c.Protocol == IntegrationPolicy.HttpsJson && r is { DryRun: false, State: IntegrationRuntime.DeadLetter or IntegrationRuntime.Unknown };
    // A new run of the same activation. An export repeats exactly the stored content under the same number and is reviewed again; a source is asked again.
    private static async Task<RiskOutcome> Replay(RiskContext<IntegrationReplayCommand> c, HttpContext h)
    {
        if (Reason(c.Command.Reason) is { } refused) return refused;
        var (run, failure) = await Tracked(c, c.Command.ExpectedVersion); if (failure != null) return failure;
        var r = run!; var (p, blocked) = await Ready(c, h, r.ActivationId, c.Command.Id); if (blocked != null) return blocked;
        var a = p!.Activation; if (!Replayable(r, p.Connector) || await c.Db.IntegrationRuns.AnyAsync(x => x.ReplayOfId == r.Id, c.Ct)) return RiskOutcome.Fail(409, "invalid_state");
        if (await c.Db.IntegrationRuns.AnyAsync(x => x.ActivationId == a.Id && x.EndedAt == null && x.Id != r.Id, c.Ct)) return RiskOutcome.Fail(409, "integration_run_open");
        var next = IntegrationRunEngine.Create(a, c.Command.Id, "REPLAY", false, c.Actor.Id, c.Now); next.ReplayOfId = r.Id;
        if (p.Connector.Direction == "OUTBOUND")
        {
            if (!ImportEndpoints.Category(c.Actor, a.VesselId, a.Category, false)) return RiskOutcome.Fail(403, "permission_denied");
            next.SourceHash = r.SourceHash; next.TotalRows = r.TotalRows; next.MappedRows = r.MappedRows; next.RemoteKey = r.RemoteKey; next.StagedJson = r.StagedJson; IntegrationRunEngine.Set(next, IntegrationRuntime.Prepared, null, c.Now);
        }
        else next.NextAttemptAt = c.Now;
        // First the old run ends, because only one run of an activation is open.
        if (r.State == IntegrationRuntime.Unknown) { IntegrationRunEngine.Move(c.Db, r, IntegrationRuntime.Closed, r.ErrorCode, c.Command.Reason, c.Actor.Id, c.Now); await c.Db.SaveChangesAsync(c.Ct); }
        return await Added(c, next, c.Command.Reason);
    }

    // ---- Reads -------------------------------------------------------------------------
    private static async Task<(TrustedActor? Actor, IResult? Failure)> ReadGate(HttpContext h, PoseidonDbContext db, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _, extra)) return (null, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var a = RiskCommands.Actor(h);
        return CanRead(a) && db.TenantId == a!.TenantId ? (a, null) : (null, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
    }
    private static bool Paged(HttpContext h, out int offset, out Guid? connector)
    {
        offset = 0; connector = null;
        if (h.Request.Query.ContainsKey("offset") && !(int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) && offset <= 100000)) return false;
        if (!h.Request.Query.ContainsKey("connectorId")) return true;
        if (!Guid.TryParseExact(h.Request.Query["connectorId"], "D", out var id) || id == Guid.Empty) return false;
        connector = id; return true;
    }
    private static async Task<IResult> Sent(HttpContext h, object? dto, Guid? id = null)
    {
        if (dto == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<IResult> Options(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (found, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var a = found!; var ct = h.RequestAborted; var d = await IntegrationDefinitionEndpoints.Visible(db, a, IntegrationPolicy.Connector).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (d == null) return await Sent(h, null, id);
        var source = d.ApprovedRevision == null ? null : await Revision(db, d.Id, d.ApprovedRevision.Value, ct); var content = source == null ? null : IntegrationDefinitionEndpoints.Content<ConnectorContent>(source.ContentJson);
        // An own mapping is no option for this person.
        var usable = await Mappings(db, d, ct); var readable = IntegrationDefinitionEndpoints.CanRead(a, IntegrationPolicy.Mapping);
        var mappings = usable.Where(m => readable && !Wrote(m.Row, a.Id)).Select(m => new IntegrationMappingOptionDto(m.Row.Id, m.Row.Code, m.Row.ApprovedVersionNo!.Value, m.Row.ApprovedRevision!.Value, m.Schema)).ToArray();
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).Where(v => v.CompanyId == d.CompanyId).OrderBy(v => v.Code).Take(500).Select(v => new IntegrationVesselDto(v.Id, v.Code, v.Name)).ToArrayAsync(ct);
        var blockers = d.State == IntegrationPolicy.Retired ? ["retired"] : Gate(h).Blockers(d.TenantId, d.CompanyId, content, source?.Pin, usable.Length > 0); var author = Wrote(d, a.Id);
        return await Sent(h, new IntegrationRunOptionsDto(d.Id, d.ApprovedVersionNo, d.ApprovedRevision, content?.Direction, content?.DomainCodes ?? [], blockers, author, blockers.Length == 0 && !author && Activator(h, a), vessels, mappings), id);
    }
    // Approved mappings whose target is still the target they were approved for.
    internal static async Task<(IntegrationDefinition Row, string Schema)[]> Mappings(PoseidonDbContext db, IntegrationDefinition connector, CancellationToken ct)
    {
        var rows = await db.IntegrationDefinitions.AsNoTracking().Where(x => x.ConnectorId == connector.Id && x.State != IntegrationPolicy.Retired && x.ApprovedRevision != null).OrderBy(x => x.Code).ThenBy(x => x.Id).Take(200).ToArrayAsync(ct);
        var found = new List<(IntegrationDefinition, string)>();
        foreach (var row in rows)
        {
            var text = await Revision(db, row.Id, row.ApprovedRevision!.Value, ct); var schema = IntegrationDefinitionEndpoints.Content<MappingContent>(text.ContentJson).TargetSchema;
            if (text.Pin == IntegrationDefinitionEndpoints.TargetPin(schema)) found.Add((row, schema));
        }
        return [.. found];
    }

    // Runtime and health of a definition from its activations and real runs. Dry runs and unfinished requests say nothing about a connection.
    internal sealed record Activity(string State, string Health);
    private static async Task<(string? State, DateTimeOffset? At)> Last(PoseidonDbContext db, Guid activation, CancellationToken ct) =>
        await db.IntegrationRuns.AsNoTracking().Where(r => r.ActivationId == activation && !r.DryRun && r.LastAttemptAt != null && r.State != IntegrationRuntime.Running).OrderByDescending(r => r.LastAttemptAt).ThenBy(r => r.Id)
            .Select(r => new { r.State, r.LastAttemptAt }).FirstOrDefaultAsync(ct) is { } last ? (last.State, last.LastAttemptAt) : (null, null);
    internal static async Task<Activity> Of(HttpContext h, PoseidonDbContext db, Guid definition, bool ready, CancellationToken ct)
    {
        var rows = await db.IntegrationActivations.AsNoTracking().Where(a => a.State != IntegrationRuntime.Ended && (a.ConnectorId == definition || a.MappingId == definition)).ToArrayAsync(ct);
        if (rows.Length == 0) return new(ready ? "READY" : "NOT_CONFIGURED", "UNKNOWN");
        var health = new List<string>();
        foreach (var a in rows) { var (state, at) = await Last(db, a.Id, ct); health.Add(IntegrationRuntime.Health(Missing(h, await PinnedIntegration.Load(db, a, ct)).Length > 0, state, at, a.IntervalSeconds, RiskCommands.Now(h))); }
        return new(rows.Any(a => a.State == IntegrationRuntime.Active) ? IntegrationRuntime.Active : IntegrationRuntime.Paused, IntegrationRuntime.Worst(health));
    }

    private static async Task<IResult> ActivationList(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, ["offset", "connectorId"]); if (failure != null) return failure;
        if (!Paged(h, out var offset, out var connector)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var ids = await Activations(db, a!).Where(x => connector == null || x.ConnectorId == connector).OrderBy(x => x.State == IntegrationRuntime.Ended).ThenByDescending(x => x.ActivatedAt).ThenBy(x => x.Id).Skip(offset).Take(Page + 1).Select(x => x.Id).ToArrayAsync(h.RequestAborted);
        var items = new List<IntegrationActivationDto>();
        foreach (var id in ids.Take(Page)) if (await Describe(h, db, a!, id, h.RequestAborted) is { } dto) items.Add(dto);
        return await Sent(h, new IntegrationActivationPageDto([.. items], offset, Page, ids.Length > Page));
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshActivation(HttpContext h) => async (db, a, _, id, ct) => await Describe(h, db, a, id, ct);
    private static async Task<IntegrationActivationDto?> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var x = await Activations(db, a).AsNoTracking().SingleOrDefaultAsync(v => v.Id == id, ct); if (x == null) return null;
        var p = await PinnedIntegration.Load(db, x, ct); var c = p.Connector; var ended = x.State == IntegrationRuntime.Ended; var missing = ended ? [] : Missing(h, p); var runs = db.IntegrationRuns.AsNoTracking().Where(r => r.ActivationId == id);
        var (last, at) = await Last(db, id, ct); string[] good = [IntegrationRuntime.Staged, IntegrationRuntime.Unchanged, IntegrationRuntime.Accepted, IntegrationRuntime.Rejected, IntegrationRuntime.Released, IntegrationRuntime.Delivered];
        var success = await runs.Where(r => !r.DryRun && r.LastAttemptAt != null && good.Contains(r.State)).MaxAsync(r => r.LastAttemptAt, ct); var open = await runs.Where(r => r.EndedAt == null).Select(r => (Guid?)r.Id).SingleOrDefaultAsync(ct);
        var named = await db.IntegrationDefinitions.AsNoTracking().Where(d => d.Id == x.ConnectorId || d.Id == x.MappingId).ToArrayAsync(ct); var vessel = await db.Vessels.AsNoTracking().Where(v => v.Id == x.VesselId).Select(v => new IntegrationVesselDto(v.Id, v.Code, v.Name)).SingleAsync(ct);
        var activate = Activator(h, a); var start = Starter(h, a) && x.State == IntegrationRuntime.Active && missing.Length == 0 && open == null; var file = FileImport(c); var health = ended ? "UNKNOWN" : IntegrationRuntime.Health(missing.Length > 0, last, at, x.IntervalSeconds, RiskCommands.Now(h));
        return new(x.Id, x.ConnectorId, named.Single(d => d.Id == x.ConnectorId).Code, x.ConnectorVersionNo, named.SingleOrDefault(d => d.Id == x.MappingId)?.Code, x.MappingVersionNo, vessel, x.Category, c.Direction!, c.Protocol!, x.State,
            health, last, at, success, x.IntervalSeconds, x.NextRunAt, missing, open, x.ActivatedBy, x.ActivatedAt, x.Reason, x.ChangedBy, x.ChangeReason, x.EndedAt,
            [.. ManagementReviewEndpoints.People(h, a.TenantId).Where(v => v.Id == x.ActivatedBy || v.Id == x.ChangedBy)], x.Version, activate && x.State == IntegrationRuntime.Active, activate && x.State == IntegrationRuntime.Paused && missing.Length == 0 && !named.Any(d => Wrote(d, a.Id)),
            activate && !ended && open == null, start && !file && (c.Direction != "OUTBOUND" || ImportEndpoints.Category(a, x.VesselId, x.Category, false)), start && file, start && file && x.Category == "equipment" && Gate(h).TestPartner);
    }
    private static async Task<IResult> Sample(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var vessel = Gate(h).TestPartner ? await Activations(db, a!).Where(x => x.Id == id && x.Category == "equipment").Select(x => (Guid?)x.VesselId).SingleOrDefaultAsync(h.RequestAborted) : null;
        if (vessel == null) return await Sent(h, null, id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.File(IntegrationTestPartner.Sample(vessel.Value), "application/json", "FICTIONAL-equipment.json");
    }

    private static async Task<IResult> RunList(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db, ["offset", "connectorId"]); if (failure != null) return failure;
        if (!Paged(h, out var offset, out var connector)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var rows = await Rows(db, Runs(db, a!).Where(r => connector == null || db.IntegrationActivations.Any(x => x.Id == r.ActivationId && x.ConnectorId == connector)).OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Skip(offset).Take(Page + 1), h.RequestAborted);
        return await Sent(h, new IntegrationRunPageDto([.. rows.Take(Page).Select(r => r.Row)], offset, Page, rows.Length > Page));
    }
    private static async Task<(IntegrationRun Run, PinnedIntegration Pinned, IntegrationRunRowDto Row)[]> Rows(PoseidonDbContext db, IQueryable<IntegrationRun> query, CancellationToken ct)
    {
        var runs = await query.AsNoTracking().ToArrayAsync(ct); var ids = runs.Select(r => r.ActivationId).Distinct().ToArray(); var pinned = new Dictionary<Guid, PinnedIntegration>();
        foreach (var a in await db.IntegrationActivations.AsNoTracking().Where(a => ids.Contains(a.Id)).ToArrayAsync(ct)) pinned[a.Id] = await PinnedIntegration.Load(db, a, ct);
        var connectors = pinned.Values.Select(p => p.Activation.ConnectorId).Distinct().ToArray(); var codes = await db.IntegrationDefinitions.AsNoTracking().Where(d => connectors.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Code, ct);
        var places = pinned.Values.Select(p => p.Activation.VesselId).Distinct().ToArray(); var vessels = await db.Vessels.AsNoTracking().Where(v => places.Contains(v.Id)).Select(v => new IntegrationVesselDto(v.Id, v.Code, v.Name)).ToDictionaryAsync(v => v.Id, ct);
        return [.. runs.Select(r =>
        {
            var p = pinned[r.ActivationId]; var a = p.Activation;
            return (r, p, new IntegrationRunRowDto(r.Id, a.ConnectorId, codes[a.ConnectorId], p.Connector.Name, vessels[a.VesselId], a.Category, p.Connector.Direction!, r.Trigger, r.DryRun, r.State, r.ErrorCode, r.TotalRows, r.MappedRows, r.Attempts, r.CreatedAt, r.SavedAt));
        })];
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db);
        return failure ?? await Sent(h, await DescribeRun(h, db, a!, id, h.RequestAborted), id);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshRun(HttpContext h) => async (db, a, _, id, ct) => await DescribeRun(h, db, a, id, ct);
    // Staged rows are shown like the records they would become: with the reading right of the module and its field rules.
    private static IntegrationContentDto Content(HttpContext h, TrustedActor a, IntegrationRun r, PinnedIntegration p)
    {
        if (r.StagedJson == null) return new("NONE", [], [], null);
        var category = p.Activation.Category; var hidden = new IntegrationContentDto("ACCESS_REQUIRED", [], [], null); if (!ImportEndpoints.Category(a, r.VesselId, category, false)) return hidden;
        if (p.Connector.Direction == "OUTBOUND") return new("AVAILABLE", [], [], r.StagedJson);
        try { var table = Table(h, r, category); return ImportEndpoints.Allowed(h, category, table.Headers, false) ? new("AVAILABLE", table.Headers, table.Rows, null) : hidden; } catch (CryptographicException) { return hidden; }
    }
    private static async Task<IntegrationRunDto?> DescribeRun(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid id, CancellationToken ct)
    {
        var found = await Rows(db, Runs(db, a).Where(x => x.Id == id), ct); if (found.Length == 0) return null;
        var (r, p, row) = found[0]; var x = p.Activation; var export = p.Connector.Direction == "OUTBOUND"; var content = Content(h, a, r, p);
        var events = await db.IntegrationRunEvents.AsNoTracking().Where(e => e.RunId == id).OrderByDescending(e => e.Revision).Take(50).Select(e => new IntegrationRunEventDto(e.Revision, e.State, e.Code, e.Reason, e.ActorId, e.At)).ToArrayAsync(ct);
        var replay = await db.IntegrationRuns.AsNoTracking().Where(v => v.ReplayOfId == id).Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct); var mapping = await db.IntegrationDefinitions.AsNoTracking().Where(d => d.Id == x.MappingId).Select(d => d.Code).SingleOrDefaultAsync(ct);
        var (starters, scheduled) = await Origin(db, r, ct);
        var review = r.State is IntegrationRuntime.Staged or IntegrationRuntime.Prepared && !starters.Contains(a.Id) && Reviewer(h, a); var start = Starter(h, a);
        var accept = review && !(scheduled && await BehindSchedule(db, x, a.Id, ct)) && content.State == "AVAILABLE" && (export || p.TargetCurrent && Importer(a, r.VesselId, x.Category) && ImportEndpoints.Allowed(h, x.Category, content.Headers, true));
        var again = start && replay == null && Replayable(r, p.Connector) && x.State == IntegrationRuntime.Active && Missing(h, p).Length == 0 && (!export || ImportEndpoints.Category(a, r.VesselId, x.Category, false)) &&
            !await db.IntegrationRuns.AnyAsync(v => v.ActivationId == x.Id && v.EndedAt == null && v.Id != id, ct);
        var named = events.Select(e => e.ActorId).Append(r.StartedBy).Append(r.ReviewedBy).ToHashSet();
        return new(row, x.ConnectorVersionNo, mapping, x.MappingVersionNo, p.Connector.Protocol!, r.SourceHash, r.HttpStatus, IntegrationRuntime.MaxAttempts, r.LastAttemptAt, r.NextAttemptAt, r.EndedAt, r.StartedBy, r.ReviewedBy, r.ReviewedAt, r.ReplayOfId, replay,
            // The import belongs to its person and session, so only that person gets the way to it.
            r.ReviewedBy == a.Id ? r.ImportBatchId : null, JsonSerializer.Deserialize<StagedRowResult[]>(r.ResultsJson, RiskCommands.Json) ?? [], content, events, [.. ManagementReviewEndpoints.People(h, a.TenantId).Where(v => named.Contains(v.Id))], r.Version,
            accept, review, start && Cancellable(r), again, r.State == IntegrationRuntime.Released && content.State == "AVAILABLE");
    }
    private static async Task<IResult> Download(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await ReadGate(h, db); if (failure != null) return failure;
        var r = await Runs(db, a!).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.State == IntegrationRuntime.Released, h.RequestAborted); if (r?.StagedJson == null) return await Sent(h, null, id);
        var category = await db.IntegrationActivations.Where(x => x.Id == r.ActivationId).Select(x => x.Category).SingleAsync(h.RequestAborted);
        if (!ImportEndpoints.Category(a!, r.VesselId, category, false)) return await RiskCommands.Fail(h, Read, 403, "permission_denied", id);
        await RiskCommands.Audit(h, Read, "Success", id);
        return Results.File(Encoding.UTF8.GetBytes(r.StagedJson), "application/json", $"poseidon-{category}-{id:N}.json");
    }
}
