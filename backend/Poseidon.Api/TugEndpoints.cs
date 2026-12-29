using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugSaveCommand(Guid ClientId, uint? BaseVersion, TugRequestInputs Inputs);
public sealed record TugRequestDto(Guid Id, Guid VesselId, string JobNumber, long Revision, uint Version,
    TugRequestInputs Inputs, string Provenance, DateTimeOffset SavedAt, string[] Missing, bool Replayed = false, string SourceVersion = TugRequestPolicy.SourceVersion, string State = TugJobLifecycle.Draft);
public sealed record TugDeclaredComparison(Guid JobId, string Relation);
public sealed record TugBoardRow(TugRequestDto Request, string WindowState, string PlannedTimeSource,
    Guid[] AssignedTugs, string AssignmentCoverage, string? AvailableBollardPull, string Readiness,
    string Conflict, TugDeclaredComparison[] DeclaredComparisons, string ComparisonCoverage, string[] BlockingReasons, string NextAction, string DetailHref, TugPlanDto? DraftPlan = null, TugPlanningEvidence? PlanningEvidence = null);

public static partial class TugEndpoints
{
    public static void MapTug(this IEndpointRouteBuilder app) {
        MapPlanning(app);
        MapTugOffline(app);
        MapTugLifecycle(app);
        var g = app.MapGroup("/api/v1").RequireAuthorization("DirectoryRead");
        g.MapGet("/tug-command", Context).WithName("TugContext");
        g.MapGet("/tug-job-board", Board).WithName("TugBoard");
        g.MapGet("/tug-jobs/{id:guid}", Detail).WithName("TugDetail");
        g.MapGet("/tug-jobs", FleetJobs).WithName("TugFleetJobs").Produces<TugFleetJobPageDto>(); // OP-05
        // Raw bounded parser rejects duplicate JSON members as well as unknown keys.
        g.MapPost("/tug-jobs", Save).WithName("TugSave").Accepts<TugSaveCommand>("application/json").Produces<TugRequestDto>();
        g.MapPut("/tug-jobs/{id:guid}", Save).WithName("TugUpdate").Accepts<TugSaveCommand>("application/json").Produces<TugRequestDto>();
        app.MapTugRecord();
        app.MapTugAssignments(); // S7 WP-B DEV-083
        app.MapTugReadiness(); // S7 WP-B DEV-084..086
        app.MapTowage(); // S8 WP-D DEV-087/088
        app.MapHighRiskWork(); // S8 WP-D DEV-107
        app.MapTowageExecutions(); // S9 WP-D DEV-089
        app.MapTugDailyLogs(); // S9 WP-D DEV-090
    }
    private static TrustedActor Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User)!;
    private static bool Write(TrustedActor a, Guid vessel) => a.CanReadTug && a.HasWriteAttribution && a.Permissions.Contains("tug.write") &&
        (a.TenantWideManage || a.VesselGrants.Any(g => g.VesselId == vessel && g.CanEdit));
    private static Task Observe(HttpContext h, string result, Guid? id = null) {
        h.Items["TugObserved"] = true;
        return h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, h.Request.Method == "GET" ? "TugRead" : "TugSave", result, resourceId: id);
    }
    private static async Task<IResult> Fail(HttpContext h, int status, string code) {
        await Observe(h, code); return Results.Json(new { code, correlationId = h.TraceIdentifier }, statusCode: status);
    }
    // U-14: validation refusals carry field paths and stable codes (same shape as ReferenceText.Refusal).
    private static async Task<IResult> Invalid(HttpContext h, Dictionary<string, string[]> errors) {
        await Observe(h, "validation_failed");
        return Results.Json(new { code = "validation_failed", errors, correlationId = h.TraceIdentifier }, statusCode: 400);
    }
    private static IQueryable<Vessel> Tugs(PoseidonDbContext db, TrustedActor a) => a.Scope(db.Vessels).Where(v => v.Kind == VesselKind.Tug);
    internal static Guid[] Owners(HttpContext h, Guid vessel) => h.RequestServices.GetRequiredService<FederationSettings>().People(Actor(h).TenantId)
        .Where(m => m.ActorId != Guid.Empty && m.Permissions.Contains("tug.owner.eligible") &&
            m.Permissions.Contains("tug.read") && m.Permissions.Contains("mode.tug") && m.Permissions.Contains("directory.read") &&
            (m.TenantWideManage || m.TenantWideRead || (m.VesselGrants ?? []).Any(g => g.VesselId == vessel)) && ActorResolver.TrustedRoleContext(m.RoleReferences) != null)
        .SelectMany(m => m.RoleReferences!).Select(Guid.Parse).Distinct().Order().ToArray();
    private static async Task<(Guid Vessel, IResult? Failure)> Gate(HttpContext h, PoseidonDbContext db, bool write = false) {
        var a = Actor(h);
        if (!a.CanReadTug) return (default, await Fail(h, 403, "permission_denied"));
        var allowed = h.Request.Method == "GET" ? new[] { "vessel", "offset", "limit", "priority", "q", "state", "window" } : ["vessel"];
        if (h.Request.Query.Any(q => !allowed.Contains(q.Key) || q.Value.Count != 1) ||
            !Guid.TryParseExact(h.Request.Query["vessel"], "D", out var vessel) || vessel == Guid.Empty)
            return (default, await Fail(h, 400, "invalid_request"));
        if (!await Tugs(db, a).AnyAsync(v => v.Id == vessel, h.RequestAborted)) return (default, await Fail(h, 404, "resource_not_found"));
        if (write && !Write(a, vessel)) return (default, await Fail(h, 403, "permission_denied"));
        return (vessel, null);
    }
    private static TugRequestDto Dto(TugJob j) => new(j.Id, j.VesselId, j.JobNumber, j.Revision, j.Version,
        j.Inputs(), j.Provenance, j.SavedAt, TugRequestPolicy.Missing(j.Inputs()), SourceVersion: j.SourceVersion, State: j.Status);
    private static TugRequestDto Dto(TugJobRevision r, uint version, bool replayed) {
        var inputs = JsonSerializer.Deserialize<TugRequestInputs>(r.ContentJson)!;
        return new(r.JobId, r.VesselId, r.JobNumber, r.Revision, version, inputs, r.Provenance, r.SavedAt, TugRequestPolicy.Missing(inputs), replayed, r.SourceVersion, r.JobState);
    }
    private static async Task<IResult> Context(HttpContext h, PoseidonDbContext db) {
        var a = Actor(h);
        if (!a.CanReadTug) return await Fail(h, 403, "permission_denied");
        if (!h.Request.Query.ContainsKey("vessel")) {
            if (h.Request.Query.Count != 0) return await Fail(h, 400, "invalid_request");
            var vessels = await Tugs(db, a).AsNoTracking().OrderBy(v => v.Code).Select(v => new { v.Id, v.Code, v.Name }).ToArrayAsync(h.RequestAborted);
            await Observe(h, "Success"); return Results.Ok(new { vessels });
        }
        var (vessel, failure) = await Gate(h, db); if (failure != null) return failure;
        var v = await Tugs(db, a).AsNoTracking().SingleAsync(v => v.Id == vessel, h.RequestAborted);
        var bp = await db.TugProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == vessel, h.RequestAborted);
        var assets = a.Permissions.Contains("equipment.read") ? await db.Assets.AsNoTracking().Where(x => x.VesselId == vessel)
            .Select(x => new { x.Id, x.Level, x.EquipmentType, x.Revision, x.Provenance }).ToArrayAsync(h.RequestAborted) : null;
        var policy = Planning(h); var configuredContext = policy.Scope(a, vessel, h.UtcNow()) != null;
        var bindings = configuredContext ? policy.Contexts.Where(x => x.TenantId == a.TenantId && x.VesselId == vessel).Take(2).ToArray() : [];
        var binding = configuredContext && bindings.Length == 1 && bindings[0].ObservedAt <= h.UtcNow() && bindings[0].SourceRevision > 0 &&
            policy.Types.Any(t => t.Code == bindings[0].Code) ? bindings[0] : null;
        // DEV-080 role lens: server-provisioned role labels and Tug-mode lens references only;
        // Ship Mode screens appear only when the server lens policy grants mode.cross.
        var config = h.RequestServices.GetRequiredService<IConfiguration>();
        var roleContext = WorkspaceRoleContext.Describe(a.TenantId, a.RoleContext, config);
        var lenses = WorkspaceLensPolicy.Describe(a, vessel, VesselKind.Tug, config);
        var shipModeDestinations = WorkspaceLensPolicy.Available(a, vessel, VesselKind.Tug)
            .Where(x => x.Key is "noon-report" or "deck-daily-log" or "engine-daily-log").Select(x => new { x.Key, x.Href }).ToArray();
        await Observe(h, "Success", vessel);
        return Results.Ok(new { vessel = new { v.Id, v.Code, v.Name }, mode = "Tug", crossMode = a.Permissions.Contains("mode.cross"),
            roleReferences = a.RoleContext, roleLens = new { roleState = roleContext.State, roleCatalogVersion = roleContext.CatalogVersion, roles = roleContext.Roles,
                lensState = lenses.State, lensVersion = lenses.Version, lenses = lenses.Lenses.Select(l => new { l.Reference, l.Tr, l.En }).ToArray() },
            shipModeDestinations, canWrite = Write(a, vessel), owners = Owners(h, vessel),
            bollardPull = new { value = bp?.BollardPullTonnes.ToString(CultureInfo.InvariantCulture), version = bp?.Version,
                provenance = bp == null ? "Missing" : "LegacyMeasurementUnverified", source = "TugProfile", observedAt = (DateTimeOffset?)null, freshness = "Unknown" },
            tugType = binding?.Code ?? "Unavailable", tugTypeContext = binding, tugTypeOptions = configuredContext ? policy.Types : [], tugTypePolicyVersion = configuredContext ? policy.Version : null, equipment = assets, equipmentCoverage = assets == null ? "Unavailable" : "DraftDeclarationsOnly",
            readiness = "Unknown", reason = "VerifiedMeasurementCertificateCrewAndAssignmentAdaptersUnavailable", jobTypes = TugRequestPolicy.JobTypes, priorities = TugRequestPolicy.Priorities, requestSources = TugRequestPolicy.RequestSources });
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db) {
        var (vessel, failure) = await Gate(h, db); if (failure != null) return failure;
        var row = await db.TugJobs.AsNoTracking().SingleOrDefaultAsync(j => j.Id == id && j.VesselId == vessel, h.RequestAborted);
        if (row == null) return await Fail(h, 404, "resource_not_found");
        await Observe(h, "Success", id); return Results.Ok(Dto(row));
    }
    private static async Task<IResult> Board(HttpContext h, PoseidonDbContext db) {
        var (vessel, failure) = await Gate(h, db); if (failure != null) return failure;
        int ReadInt(string key, int fallback) => h.Request.Query.ContainsKey(key) && int.TryParse(h.Request.Query[key], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : h.Request.Query.ContainsKey(key) ? -1 : fallback;
        var offset = ReadInt("offset", 0); var limit = ReadInt("limit", 25); var priority = h.Request.Query["priority"].ToString(); var q = h.Request.Query["q"].ToString();
        var state = h.Request.Query["state"].ToString(); var window = h.Request.Query["window"].ToString();
        if (offset is < 0 or > 100000 || limit is < 1 or > 100 || q.Length > 100 || q.Any(char.IsControl) || priority != "" && !TugRequestPolicy.Priorities.Contains(priority) ||
            h.Request.Query.ContainsKey("state") && !TugJobLifecycle.States.Contains(state) || h.Request.Query.ContainsKey("window") && !TugBoardWindows.Hours.ContainsKey(window))
            return await Fail(h, 400, "invalid_request");
        // DEV-082 short/frequent board: default excludes cancelled and closed requests. A relative
        // window uses the server clock and keeps requests whose start is still UNKNOWN visible.
        var now = h.UtcNow(); var horizon = window == "" ? now : now.AddHours(TugBoardWindows.Hours[window]);
        var jobs = await db.TugJobs.AsNoTracking().Where(j => j.VesselId == vessel && (priority == "" || j.Priority == priority) &&
            (state == "" ? j.Status != TugJobLifecycle.Cancelled && j.Status != TugJobLifecycle.Closed : j.Status == state) &&
            (window == "" || j.RequestedStart == null || j.RequestedStart < horizon && (j.RequestedEnd ?? j.RequestedStart) >= now) &&
            (q == "" || j.JobNumber.Contains(q) || j.AssistedVessel != null && j.AssistedVessel.Contains(q)))
            .OrderBy(j => j.RequestedStart).ThenBy(j => j.Id).Skip(offset).Take(limit + 1).ToArrayAsync(h.RequestAborted);
        var ids = jobs.Take(limit).Select(j => j.Id).ToArray();
        var authorizedTugs = Tugs(db, Actor(h)).Select(v => v.Id);
        var assignments = await db.TugAssignments.AsNoTracking().Where(x => x.VesselId == vessel && ids.Contains(x.JobId) && authorizedTugs.Contains(x.TugId)).ToArrayAsync(h.RequestAborted);
        var rows = new List<TugBoardRow>();
        foreach (var j in jobs.Take(limit)) {
            TugPlanDto? draft = null; TugPlanningEvidence? planningEvidence = null;
            var p = await db.TugDraftPlans.AsNoTracking().SingleOrDefaultAsync(p => p.JobId == j.Id && p.VesselId == vessel, h.RequestAborted);
            if (p != null) {
                var r = await db.TugDraftPlanRevisions.AsNoTracking().SingleAsync(r => r.JobId == j.Id && r.VesselId == vessel && r.Revision == p.Revision, h.RequestAborted);
                if (await PlanVisible(h, db, r.Inputs())) {
                    draft = PlanDto(r, p.Version);
                    planningEvidence = await TugPlanningEvidenceAdapter.Read(db, Actor(h), Planning(h), h.RequestServices.GetRequiredService<MaintenanceObservationSettings>(), j.Id, r.Inputs(), h.RequestAborted, h.RequestServices.GetRequiredService<FederationSettings>(), CrewFilePolicy.Current(h), h);
                }
            }
            var actual = assignments.Where(x => x.JobId == j.Id && x.JobRevision == j.Revision).Select(x => x.TugId).Distinct().ToArray();
            var missing = TugRequestPolicy.Missing(j.Inputs());
            if (draft != null) actual = draft.Inputs.AssignedTugs;
            rows.Add(new TugBoardRow(Dto(j), TugPlanningWindowPolicy.Assess(new(j.RequestedStart, j.RequestedEnd)).ToString(),
                draft == null ? "RequestedWindowOnly;NoApprovedPlan" : "DraftPlanUnverified;NoOperationalApproval", actual, draft == null ? "UnavailableControlledAssignmentAdapter" : "CurrentDraftAssignmentsOnly", planningEvidence?.AvailableBollardPull, planningEvidence?.Readiness ?? "Unknown", planningEvidence?.ConflictState ?? "Unknown",
                jobs.Take(limit).Where(other => other.Id != j.Id).Select(other => new TugDeclaredComparison(other.Id, TugPlanningWindowPolicy.CompareDeclared(new(j.RequestedStart, j.RequestedEnd), new(other.RequestedStart, other.RequestedEnd)).ToString())).ToArray(), "VisiblePageEnteredDataOnly;NoBufferOrOperationalAssessment",
                [.. missing.Select(x => "Missing:" + x), draft == null ? "AssignmentCoverageUnavailable" : "DraftAssignmentsUnverified", .. (draft != null && draft.RequestRevision != j.Revision ? new[] { "RequestChangedSincePlan" } : Array.Empty<string>()), .. (planningEvidence?.OwnedBp?.Where(c => c.State != "CurrentPlanningCapacity").Select(c => c.Why) ?? new[] { "OwningCapacityMissing" }), .. (planningEvidence?.ReadinessFacts?.Where(f => f.State != "Current").Select(f => f.Why).Distinct() ?? new[] { "OwningReadinessMissing" }), "OperationalConflictInputsIncomplete", .. (planningEvidence?.ConflictState == "HumanReviewRequired" ? new[] { "AuthorizedHumanConflictReviewRequired" } : Array.Empty<string>()), "D-STATE-01"],
                j.Status == TugJobLifecycle.Cancelled ? "NoFurtherActionCancelled" : j.Status == TugJobLifecycle.Closed ? "NoFurtherActionClosed" :
                planningEvidence?.ConflictState == "HumanReviewRequired" ? "AuthorizedHumanConflictReviewRequired" : draft != null && draft.RequestRevision != j.Revision ? "RequestChangedSincePlan" :
                    planningEvidence?.Readiness == "Blocked" ? "ResolveOwningReadinessBlockers" : missing.Length > 0 ? "CompleteDraft" :
                    draft?.Inputs.AssignedTugs.Length > 0 && planningEvidence?.CapacityState != "CurrentPlanningCapacity" ? "RefreshOwningCapacityEvidence" : j.Status == TugJobLifecycle.Draft ? "SubmitRequest" : "AuthorizedPlanningReviewRequired", $"/app/tug-job-detail/{j.Id}?vessel={vessel}", draft, planningEvidence));
        }
        await Observe(h, "Success", vessel); return Results.Ok(new PageDto<TugBoardRow>(rows.ToArray(), offset, limit, jobs.Length > limit));
    }
    internal static bool UniqueMembers(JsonElement e) => Unique(e);
    private static bool Unique(JsonElement e) => e.ValueKind switch {
        JsonValueKind.Object => e.EnumerateObject().Select(p => p.Name.ToUpperInvariant()).Distinct().Count() == e.EnumerateObject().Count() && e.EnumerateObject().All(p => Unique(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().All(Unique), _ => true
    };
    private static async Task<IResult> Save(HttpContext h, PoseidonDbContext db) {
        var (vessel, failure) = await Gate(h, db, true); if (failure != null) return failure;
        if (h.Request.Headers["X-CSRF-TOKEN"].Count != 1) return await Fail(h, 400, "csrf_invalid");
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, 400, "csrf_invalid"); }
        var keys = h.Request.Headers["Idempotency-Key"];
        if (keys.Count != 1 || !Guid.TryParseExact(keys[0], "D", out var parsedKey) || parsedKey == Guid.Empty) return await Fail(h, 400, "invalid_idempotency_key");
        var key = parsedKey.ToString("D");
        if (!h.Request.HasJsonContentType() || h.Request.ContentLength > 16384) return await Fail(h, 400, "invalid_request");
        TugSaveCommand command;
        try {
            using var buffer = new MemoryStream(); var bytes = new byte[4096]; int count;
            while ((count = await h.Request.Body.ReadAsync(bytes, h.RequestAborted)) > 0) {
                if (buffer.Length + count > 16384) return await Fail(h, 400, "invalid_request"); buffer.Write(bytes, 0, count);
            }
            using var doc = JsonDocument.Parse(buffer.ToArray(), new() { MaxDepth = 5 });
            if (!Unique(doc.RootElement)) return await Fail(h, 400, "invalid_request");
            // Offset is explicit; never interpret a zone-free local datetime using the server clock zone.
            foreach (var p in doc.RootElement.GetProperty("inputs").EnumerateObject().Where(p => (p.Name is "requestedStart" or "requestedEnd") && p.Value.ValueKind != JsonValueKind.Null)) {
                if (p.Value.ValueKind != JsonValueKind.String || !System.Text.RegularExpressions.Regex.IsMatch(p.Value.GetString()!, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$")) return await Invalid(h, new() { ["inputs." + p.Name] = ["invalid_datetime"] });
            }
            command = doc.RootElement.Deserialize<TugSaveCommand>(new JsonSerializerOptions(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = false }) ?? throw new JsonException();
        } catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return await Fail(h, 400, "invalid_request"); }
        if (command.ClientId == Guid.Empty || command.Inputs == null) return await Invalid(h, new() { [command.Inputs == null ? "inputs" : "clientId"] = ["required"] });
        if (command.BaseVersion == 0) return await Invalid(h, new() { ["baseVersion"] = ["invalid"] });
        if (TugRequestPolicy.FieldErrors(command.Inputs) is { Count: > 0 } fieldErrors) return await Invalid(h, fieldErrors);
        var update = h.Request.Method == "PUT";
        if (update != (command.BaseVersion != null) || update && h.Request.RouteValues["id"]?.ToString() != command.ClientId.ToString()) return await Fail(h, 400, "validation_failed");
        // Authorize referenced owner on every attempt, including a replay after revocation.
        if (command.Inputs.RequestOwner is Guid owner && !Owners(h, vessel).Contains(owner)) return await Fail(h, 403, "permission_denied");
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { vessel, command })));
        var a = Actor(h); var ct = h.RequestAborted;
        await Observe(h, "Attempted", command.ClientId);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        try {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(r => r.ActorId == a.Id && r.Key == key, ct);
            if (receipt != null) {
                if (receipt.Action != "TugSave" || receipt.ResourceId != command.ClientId || receipt.Fingerprint != fingerprint) return await Fail(h, 409, "idempotency_key_reused");
                var revision = await db.TugJobRevisions.AsNoTracking().SingleOrDefaultAsync(r => r.JobId == receipt.ResourceId && r.VesselId == vessel && r.Revision == receipt.RegisterRevision, ct);
                if (revision == null) return await Fail(h, 409, "source_revision_unavailable");
                await Observe(h, "Success", revision.JobId); return Results.Ok(Dto(revision, receipt.RegisterVersion!.Value, true));
            }
            var job = await db.TugJobs.SingleOrDefaultAsync(j => j.Id == command.ClientId, ct);
            if (job != null && job.VesselId != vessel) return await Fail(h, 404, "resource_not_found");
            if (job == null && update || job != null && (!update || job.Version != command.BaseVersion)) return await Fail(h, 409, "version_conflict");
            // 60.02 §5: only DRAFT accepts PUT draftFields; a submitted body changes only through a later revise command.
            if (job != null && !TugJobLifecycle.Editable(job.Status)) return await Fail(h, 409, "invalid_state");
            if (job == null) {
                // UAT-QA-016: a short sequential number per tenant and year (tenant query filter, unique (TenantId, JobNumber) index), given inside
                // this serializable save. A concurrent creation of the same number ends in the catch below as 409 version_conflict; the
                // client's retry with the same key takes the next free number.
                var year = h.UtcNow().UtcDateTime.Year; var prefix = TugJobNumbers.YearPrefix(year);
                var taken = await db.TugJobs.Where(j => j.JobNumber.StartsWith(prefix)).Select(j => j.JobNumber).ToArrayAsync(ct);
                job = new() { TenantId = a.TenantId, VesselId = vessel, Id = command.ClientId, JobNumber = TugJobNumbers.Next(taken, year) };
                db.TugJobs.Add(job);
            } else job.Revision = checked(job.Revision + 1);
            if (command.Inputs.RequestOwner is Guid role && !await db.TugOwners.AnyAsync(o => o.VesselId == vessel && o.Id == role, ct)) db.TugOwners.Add(new() { TenantId = a.TenantId, VesselId = vessel, Id = role });
            job.Apply(command.Inputs, h.UtcNow()); job.Provenance = "UserDeclaredUnverified";
            var snapshot = job.Snapshot(a.Id); db.TugJobRevisions.Add(snapshot); await db.SaveChangesAsync(ct);
            db.CommandReceipts.Add(new() { TenantId = a.TenantId, ActorId = a.Id, Key = key, Action = "TugSave", Fingerprint = fingerprint,
                ResourceId = job.Id, RegisterRevision = job.Revision, RegisterVersion = job.Version, CommittedAt = job.SavedAt });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); await Observe(h, "Success", job.Id);
            return Results.Ok(Dto(snapshot, job.Version, false));
        } catch (Exception e) when (PostgresFailure.IsDatabase(e)) {
            // U-02: only a real concurrency conflict is 409. The UAT 409s on a fresh POST and on a PUT whose baseVersion
            // matched were an audit-row 22001 rejection classified as a conflict.
            DatabaseFailureObservation.Record(h, e);
            await tx.RollbackAsync(CancellationToken.None);
            return PostgresFailure.IsWriteConflict(e) ? await Fail(h, 409, "version_conflict") : await Fail(h, 503, "service_unavailable");
        }
    }
}
