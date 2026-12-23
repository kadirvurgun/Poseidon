using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// PS-VDR-AN-01 reads. Default closed (G17): every read checks tenant, vessel scope, the VDR right and, for a case, the case visibility. Out-of-scope
// records are left out of counts and searches before anything is counted (G15); "not found" and "not yours" give the same answer (G21 404).
public static partial class VdrEndpoints
{
    private const int DefaultPage = 25, MaxPage = 100;

    private static async Task<(TrustedActor? Actor, IResult? Failure)> Reader(HttpContext h, PoseidonDbContext db, bool vesselScoped, Func<TrustedActor, bool> right, string[]? extra = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, vesselScoped, out var vessel, extra)) return (null, await RiskCommands.Fail(h, Read, 400, "invalid_query"));
        var a = RiskCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId || !right(a)) return (null, await RiskCommands.Fail(h, Read, 403, "permission_denied"));
        if (vesselScoped && !await RiskCommands.Vessels(db, a, vessel).AnyAsync(h.RequestAborted)) return (null, await RiskCommands.Fail(h, Read, 404, "resource_not_found"));
        return (a, null);
    }
    private static Guid VesselOf(HttpContext h) => Guid.ParseExact(h.Request.Query["vesselId"].ToString(), "D");

    // ---- E01 ---------------------------------------------------------------------------------------------------------------
    internal static VdrDeviceDto DeviceDto(VdrDevice d)
    {
        var missing = VdrPolicy.DeviceMissing(d.DeviceStatus, d.StatusReason, d.StatusSourceDate, d.Manufacturer, d.Model, d.SerialNo, d.InstalledOn, d.FileProfile, d.ProfileVersion);
        return new(d.Id, d.Revision, d.Version, d.DeviceStatus, d.StatusReason, d.StatusSourceDate, d.EquipmentId, d.Manufacturer, d.Model, d.SerialNo, d.InstalledOn, d.FileProfile, d.ProfileVersion,
            Channels(d), d.MaintenancePlanRef, d.Applicability, d.ApplicabilityBasis, d.ExemptionRef, d.ApplicabilityBy, d.ApplicabilityAt, missing,
            // Automatic reading of the file needs a verified model and file profile (G01 screen message); phase 2 intake stays off regardless.
            d.DeviceStatus is VdrPolicy.Vdr or VdrPolicy.SVdr && !missing.Contains("file_profile") && !missing.Contains("model"), d.SavedBy, d.SavedAt, d.Provenance);
    }
    private static VdrTestDto TestDto(VdrAnnualTest t) => new(t.Id, t.TestedOn, t.Result, t.Organisation, t.CertificateNo, t.EvidenceRef, t.ValidityBasis,
        VdrPolicy.CertificateState(t.CertificateNo, t.EvidenceRef), t.Result == VdrPolicy.TestFailed, t.ActorId, t.SavedAt);
    // DUE_DATE_UNKNOWN: no planned date is known ("Tarih doğrulanmalı"); OVERDUE/DUE_SOON within 30 days. An undeclared or UNKNOWN device is
    // DEVICE_UNKNOWN (UNKNOWN never becomes "not applicable"); a declared "no device" is NO_DEVICE until a person records an out-of-scope or
    // exemption decision, and only then NOT_APPLICABLE.
    internal static string TestDue(VdrDevice? d, VdrTestTask? task, DateOnly today) =>
        d == null || d.DeviceStatus == VdrPolicy.Unknown ? "DEVICE_UNKNOWN" :
        d.DeviceStatus == VdrPolicy.NoDevice ? (d.Applicability is VdrPolicy.OutOfScope or VdrPolicy.Exempted ? "NOT_APPLICABLE" : "NO_DEVICE") :
        task?.DueOn is not { } due ? "DUE_DATE_UNKNOWN" : due < today ? "OVERDUE" : due <= today.AddDays(30) ? "DUE_SOON" : "PLANNED";

    /// <summary>Case ids among <paramref name="cases"/> this actor may see (G15: every count and list is filtered before it is shown).</summary>
    private static async Task<HashSet<Guid>> VisibleCases(PoseidonDbContext db, TrustedActor a, IEnumerable<(Guid Vessel, Guid Case)> cases, CancellationToken ct)
    {
        var visible = new HashSet<Guid>();
        foreach (var (vessel, id) in cases.Distinct()) if (await CaseOf(db, a, vessel, id, ct) != null) visible.Add(id);
        return visible;
    }

    private static async Task<VdrDeviceViewDto?> DeviceViewOf(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, CancellationToken ct)
    {
        var v = await RiskCommands.Vessels(db, a, vessel).SingleOrDefaultAsync(ct); if (v == null) return null;
        var d = await db.VdrDevices.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel, ct);
        var tests = d == null ? [] : await db.VdrAnnualTests.AsNoTracking().Where(t => t.DeviceId == d.Id).OrderByDescending(t => t.TestedOn).ThenByDescending(t => t.SavedAt).Take(50).ToArrayAsync(ct);
        var task = d == null ? null : await db.VdrTestTasks.AsNoTracking().SingleOrDefaultAsync(t => t.DeviceId == d.Id && t.State == "OPEN", ct);
        var today = Today(RiskCommands.Now(h));
        return new(v.Id, v.Name, d == null ? null : DeviceDto(d), [.. tests.Select(TestDto)], task == null ? null : new(task.Id, task.Period, task.DueOn, task.State, task.CreatedAt), TestDue(d, task, today),
            Writer(a, VdrPolicy.ProfileEdit), Writer(a, VdrPolicy.ApplicabilityAssess) && CertificateRenewalEndpoints.Human(h, a), VdrPolicy.Channels, VdrPolicy.AudioChannels, VdrPolicy.Methods);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshDevice(HttpContext h) => async (db, a, vessel, _, ct) => await DeviceViewOf(h, db, a, vessel!.Value, ct);

    private static async Task<IResult> DeviceView(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Reader(h, db, true, x => Has(x, VdrPolicy.ProfileRead) || Has(x, VdrPolicy.ProfileEdit) || Has(x, VdrPolicy.ApplicabilityAssess)); if (failure != null) return failure;
        var view = await DeviceViewOf(h, db, a!, VesselOf(h), h.RequestAborted);
        if (view == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(view, RiskCommands.Json);
    }

    private static async Task<IResult> Fleet(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Reader(h, db, false, x => Has(x, VdrPolicy.ProfileRead) || Has(x, VdrPolicy.ProfileEdit) || Has(x, VdrPolicy.ApplicabilityAssess) || Has(x, VdrPolicy.DashboardRead)); if (failure != null) return failure;
        var ct = h.RequestAborted; var today = Today(RiskCommands.Now(h));
        var vessels = await a!.Scope(db.Vessels.AsNoTracking()).OrderBy(v => v.Name).ThenBy(v => v.Id).Select(v => new { v.Id, v.Name, v.Kind }).Take(2000).ToArrayAsync(ct);
        var ids = vessels.Select(v => v.Id).ToArray();
        var devices = await db.VdrDevices.AsNoTracking().Where(d => ids.Contains(d.VesselId)).ToDictionaryAsync(d => d.VesselId, ct);
        var deviceIds = devices.Values.Select(d => d.Id).ToArray();
        var lastTests = (await db.VdrAnnualTests.AsNoTracking().Where(t => deviceIds.Contains(t.DeviceId)).ToArrayAsync(ct)).GroupBy(t => t.DeviceId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.TestedOn).ThenByDescending(t => t.SavedAt).First());
        var tasks = await db.VdrTestTasks.AsNoTracking().Where(t => deviceIds.Contains(t.DeviceId) && t.State == "OPEN").ToDictionaryAsync(t => t.DeviceId, ct);
        var openTasks = await db.VdrPreservationTasks.AsNoTracking().Where(t => ids.Contains(t.VesselId) && VdrPolicy.OpenTaskStates.Contains(t.State)).Select(t => new { t.VesselId, t.CaseId }).ToArrayAsync(ct);
        // A confidential case is not counted for a reader who may not see it (G15).
        var seen = await VisibleCases(db, a, openTasks.Select(t => (t.VesselId, t.CaseId)), ct);
        var open = openTasks.Where(t => seen.Contains(t.CaseId)).GroupBy(t => t.VesselId).ToDictionary(g => g.Key, g => g.Count());
        var rows = vessels.Select(v =>
        {
            var d = devices.GetValueOrDefault(v.Id); var test = d == null ? null : lastTests.GetValueOrDefault(d.Id); var task = d == null ? null : tasks.GetValueOrDefault(d.Id);
            return new VdrFleetRowDto(v.Id, v.Name, v.Kind.ToString(), d?.DeviceStatus ?? VdrPolicy.Unknown, d?.Applicability ?? VdrPolicy.ReviewRequired, test?.TestedOn, test?.Result, task?.DueOn,
                TestDue(d, task, today), open.GetValueOrDefault(v.Id), d == null ? 1 : DeviceDto(d).Missing.Length);
        }).ToArray();
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new VdrFleetDto(rows, Has(a, VdrPolicy.ProfileEdit) && a.HasWriteAttribution), RiskCommands.Json);
    }

    // ---- cases -------------------------------------------------------------------------------------------------------------
    private static async Task<IResult> Cases(HttpContext h, PoseidonDbContext db)
    {
        // Every vessel in the reader's scope (OP-01 grid); each event still passes the case visibility check.
        var (a, failure) = await Reader(h, db, false, AnyCaseRight); if (failure != null) return failure;
        var ct = h.RequestAborted;
        var names = await a!.Scope(db.Vessels.AsNoTracking()).Select(v => new { v.Id, v.Name }).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
        var scope = names.Keys.ToArray();
        var events = await db.SafetyEvents.AsNoTracking().Where(e => scope.Contains(e.VesselId) && e.State != SafetyEventPolicy.Withdrawn).OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id).Take(500).ToArrayAsync(ct);
        var seen = await VisibleCases(db, a, events.Select(e => (e.VesselId, e.Id)), ct);
        var visible = events.Where(e => seen.Contains(e.Id)).ToList();
        var ids = visible.Select(e => e.Id).ToArray();
        var tasks = (await db.VdrPreservationTasks.AsNoTracking().Where(t => ids.Contains(t.CaseId)).ToArrayAsync(ct)).ToLookup(t => t.CaseId);
        var packages = (await db.VdrCaseLinks.AsNoTracking().Where(l => ids.Contains(l.CaseId) && l.Kind == "PACKAGE").ToArrayAsync(ct)).ToLookup(l => l.CaseId);
        var reviews = (await db.VdrReviews.AsNoTracking().Where(r => ids.Contains(r.CaseId)).ToArrayAsync(ct)).ToLookup(r => r.CaseId);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new VdrCaseListDto([.. visible.Select(e => new VdrCaseRowDto(e.Id, e.VesselId, names[e.VesselId], e.EventNo, e.State, e.Category, Restricted(e),
            tasks[e.Id].OrderByDescending(t => t.AttemptNo).ThenByDescending(t => t.OpenedAt).FirstOrDefault()?.State, packages[e.Id].Count(),
            reviews[e.Id].OrderByDescending(r => r.Revision).FirstOrDefault()?.State))]), RiskCommands.Json);
    }

    private static string[] AllowedStatements(TrustedActor a, VdrPreservationTask t) =>
        [.. VdrPolicy.StatementKinds.Where(k => VdrPolicy.Transition(t.State, k, a.Id, t.PendingReporterId, true).Next != null && !(k == VdrPolicy.ExceptionReview && t.ExceptionReviewed) && k switch
        {
            VdrPolicy.Verify or VdrPolicy.Return => Writer(a, VdrPolicy.TaskVerify),
            VdrPolicy.ExceptionReview => Writer(a, VdrPolicy.ExceptionReviewPermission),
            VdrPolicy.ConfirmNeed => Writer(a, VdrPolicy.TaskOpen),
            _ => Writer(a, VdrPolicy.TaskReport)
        })];

    internal static async Task<VdrCaseDto?> CaseView(HttpContext h, PoseidonDbContext db, TrustedActor a, Guid vessel, Guid caseId, CancellationToken ct)
    {
        var e = await CaseOf(db, a, vessel, caseId, ct); if (e == null) return null;
        var device = await db.VdrDevices.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == vessel, ct);
        var tasks = await db.VdrPreservationTasks.AsNoTracking().Where(t => t.CaseId == caseId).OrderBy(t => t.OpenedAt).ToArrayAsync(ct);
        var taskIds = tasks.Select(t => t.Id).ToArray();
        var statements = (await db.VdrTaskStatements.AsNoTracking().Where(s => taskIds.Contains(s.TaskId)).OrderBy(s => s.Seq).ToArrayAsync(ct)).ToLookup(s => s.TaskId);
        var links = await db.VdrCaseLinks.AsNoTracking().Where(l => l.CaseId == caseId).OrderBy(l => l.LinkedAt).ToArrayAsync(ct);
        var packageIds = links.Where(l => l.Kind == "PACKAGE").Select(l => l.TargetId).ToArray();
        var packages = await db.VdrSourcePackages.AsNoTracking().Where(p => p.VesselId == vessel && packageIds.Contains(p.Id)).OrderBy(p => p.ReceivedAt).ToArrayAsync(ct);
        var copies = await db.VdrDerivedCopies.AsNoTracking().Where(k => packageIds.Contains(k.PackageId)).OrderBy(k => k.CreatedAt).ToArrayAsync(ct);
        var copyIds = copies.Select(k => k.Id).ToArray();
        var chunks = (await db.VdrCopyChunks.AsNoTracking().Where(k => copyIds.Contains(k.CopyId)).Select(k => new { k.CopyId, k.ChunkNo }).ToArrayAsync(ct)).ToLookup(k => k.CopyId, k => k.ChunkNo);
        var entries = await db.VdrTimelineEntries.AsNoTracking().Where(x => x.CaseId == caseId).OrderBy(x => x.Utc).ThenBy(x => x.SavedAt).ToArrayAsync(ct);
        var jobIds = links.Where(l => l.Kind == "TUG_JOB").Select(l => l.TargetId).ToArray();
        // A tug job the actor can no longer read keeps its link row, but its number and tug name are not shown (G18 revoked access).
        var scope = a.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
        var jobs = a.CanReadTug ? await db.TugJobs.AsNoTracking().Where(j => jobIds.Contains(j.Id) && scope.Contains(j.VesselId)).Select(j => new { j.Id, j.JobNumber, j.VesselId }).ToDictionaryAsync(j => j.Id, ct) : [];
        var tugIds = jobs.Values.Select(j => j.VesselId).Distinct().ToArray();
        var tugs = await db.Vessels.AsNoTracking().Where(v => tugIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
        var reviews = await db.VdrReviews.AsNoTracking().Where(r => r.CaseId == caseId).OrderBy(r => r.Revision).ToArrayAsync(ct);
        var copyHashes = copies.ToDictionary(k => k.Id, k => k.ContentHash);
        var (_, setting) = await CurrentSetting(db, ct);
        var packageIdList = packages.Select(p => p.Id).ToArray();
        var packageIntakes = await db.VdrIntakes.AsNoTracking().Where(i => i.PackageId != null && packageIdList.Contains(i.PackageId.Value)).ToDictionaryAsync(i => i.PackageId!.Value, i => i.State, ct);
        var rights = new VdrCaseRights(Writer(a, VdrPolicy.TaskOpen), Writer(a, VdrPolicy.TaskReport), Writer(a, VdrPolicy.TaskVerify), Writer(a, VdrPolicy.ExceptionReviewPermission),
            Writer(a, VdrPolicy.PackageImport), Writer(a, VdrPolicy.FindingDraft), Writer(a, VdrPolicy.TaskVerify) && SafetyEventAccess.Reviewer(a) && CertificateRenewalEndpoints.Human(h, a),
            Has(a, VdrPolicy.TimelineRead));
        VdrCopyDto CopyDto(VdrDerivedCopy k) => new(k.Id, k.PackageId, k.MappingRevision, JsonSerializer.Deserialize<string[]>(k.ChannelsJson, RiskCommands.Json) ?? [], k.State, k.ChunkCount,
            [.. chunks[k.Id].Order()], k.SampleCount, k.UnmappedCount, k.ContentHash, k.Version, k.CreatedAt, k.SealedAt);
        return new(e.Id, vessel, e.EventNo, e.State, e.Category, Restricted(e), device == null ? null : DeviceDto(device),
            [.. tasks.Select(t => new VdrTaskDto(t.Id, t.DeviceId, t.State, t.AttemptNo, t.PreviousTaskId, t.PolicyRef, t.OpenReason, t.OpenedBy, t.OpenedAt, t.AssigneeId, t.DueAt, t.Revision, t.ExceptionReviewed,
                [.. statements[t.Id].Select(s => new VdrStatementDto(s.Id, s.Seq, s.Kind, s.FromState, s.ToState, s.OccurredAtSource, s.OccurredAtUtc, s.Method, s.EvidenceRef, s.Reason, s.AlternativeSource, s.ActorId, s.SavedAt))],
                AllowedStatements(a, t)))],
            [.. packages.Select(p => new VdrPackageDto(p.Id, p.DeviceId, p.Sha256, p.SourceSha256, p.HashBasis, p.ByteCount, p.ContentClass, p.Format, p.SourceVersion, p.RangeFrom, p.RangeTo, p.ScanResult,
                p.State, p.ErrorCode, p.ContentClass != VdrPolicy.NoAudio, p.ReceivedBy, p.ReceivedAt, [.. copies.Where(k => k.PackageId == p.Id).Select(CopyDto)], packageIntakes.GetValueOrDefault(p.Id)))],
            [.. entries.Select(x => new VdrEntryDto(x.Id, x.Source, x.TugJobId, x.SourceTime, x.Utc, x.TimeQuality, x.Observation, x.ValueNumber, x.Unit, x.EvidenceRef, x.ActorId, x.SavedAt))],
            [.. links.Where(l => l.Kind == "TUG_JOB").Select(l => new VdrTugLinkDto(l.Id, l.TargetId, jobs.GetValueOrDefault(l.TargetId)?.JobNumber,
                jobs.GetValueOrDefault(l.TargetId)?.VesselId, jobs.GetValueOrDefault(l.TargetId) is { } j ? tugs.GetValueOrDefault(j.VesselId) : null, l.Reason, l.LinkedAt))],
            [.. reviews.Select(r => ReviewDto(r, copyHashes))], rights, setting.AutomaticIntake, setting.AiSummary,
            await CaseIntakes(h, db, a, e, await db.Vessels.AsNoTracking().Where(v => v.Id == vessel).Select(v => v.Name).SingleAsync(ct), ct));
    }
    // Stale: a cited copy is no longer what the review saw (it cannot change once sealed, so this only flags a copy that became unreadable).
    private static VdrReviewDto ReviewDto(VdrReview r, Dictionary<Guid, string?> hashes)
    {
        var ids = JsonSerializer.Deserialize<Guid[]>(r.SourcesJson, RiskCommands.Json) ?? [];
        return new(r.Id, r.Revision, r.PreviousId, r.State, ids, JsonSerializer.Deserialize<VdrTimeRule[]>(r.TimeRuleJson, RiskCommands.Json) ?? [],
            JsonSerializer.Deserialize<string[]>(r.GapsJson, RiskCommands.Json) ?? [], r.Observations, r.Limitations, r.Hash, r.Version, r.AuthorId, r.CreatedAt, r.SubmittedAt, r.ReviewerId, r.DecidedAt,
            r.DecisionReason, ids.Any(id => !hashes.ContainsKey(id)));
    }

    private static async Task<IResult> CaseRead(HttpContext h, PoseidonDbContext db, Guid caseId)
    {
        var (a, failure) = await Reader(h, db, true, AnyCaseRight); if (failure != null) return failure;
        var view = await CaseView(h, db, a!, VesselOf(h), caseId, h.RequestAborted);
        if (view == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", caseId);
        await RiskCommands.Audit(h, Read, "Success", caseId);
        return Results.Json(view, RiskCommands.Json);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshCase(HttpContext h, Guid caseId) => async (db, a, vessel, _, ct) =>
        await CaseView(h, db, a, vessel!.Value, caseId, ct);
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshTaskCase(HttpContext h, Guid taskId) => async (db, a, vessel, _, ct) =>
        await db.VdrPreservationTasks.AsNoTracking().Where(t => t.VesselId == vessel && t.Id == taskId).Select(t => (Guid?)t.CaseId).SingleOrDefaultAsync(ct) is { } c ? await CaseView(h, db, a, vessel!.Value, c, ct) : null;
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> FreshReviewCase(HttpContext h, Guid reviewId) => async (db, a, vessel, _, ct) =>
        await db.VdrReviews.AsNoTracking().Where(r => r.VesselId == vessel && r.Id == reviewId).Select(r => (Guid?)r.CaseId).SingleOrDefaultAsync(ct) is { } c ? await CaseView(h, db, a, vessel!.Value, c, ct) : null;
    private static async Task<object?> FreshCopy(PoseidonDbContext db, TrustedActor a, Guid? vessel, Guid id, CancellationToken ct)
    {
        var k = await db.VdrDerivedCopies.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (k == null || !await PackageVisible(db, a, vessel!.Value, k.PackageId, ct)) return null;
        var chunks = await db.VdrCopyChunks.AsNoTracking().Where(x => x.CopyId == id).OrderBy(x => x.ChunkNo).Select(x => x.ChunkNo).ToArrayAsync(ct);
        return new VdrCopyDto(k.Id, k.PackageId, k.MappingRevision, JsonSerializer.Deserialize<string[]>(k.ChannelsJson, RiskCommands.Json) ?? [], k.State, k.ChunkCount, chunks, k.SampleCount,
            k.UnmappedCount, k.ContentHash, k.Version, k.CreatedAt, k.SealedAt);
    }

    // ---- E04 timeline ------------------------------------------------------------------------------------------------------
    // GET /timeline?vesselId&caseId&fromUtc&toUtc[&cursor][&limit]. Start included, end excluded. Rows: samples of sealed copies of the case's packages
    // and the case entries, by UTC. Times without a zone and job summaries come in their own lists, never placed on the axis.
    private static async Task<IResult> Timeline(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Reader(h, db, true, x => Has(x, VdrPolicy.TimelineRead), ["caseId", "fromUtc", "toUtc", "cursor", "limit"]); if (failure != null) return failure;
        var q = h.Request.Query; var ct = h.RequestAborted; var vessel = VesselOf(h); var limit = DefaultPage; var offset = 0;
        if (!Guid.TryParseExact(q["caseId"], "D", out var caseId) || !DateTimeOffset.TryParse(q["fromUtc"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var from) ||
            !DateTimeOffset.TryParse(q["toUtc"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var to) || to <= from || to - from > TimeSpan.FromDays(7) ||
            q.ContainsKey("limit") && (!int.TryParse(q["limit"], NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > MaxPage) ||
            q.ContainsKey("cursor") && !TryCursor(q["cursor"].ToString(), out offset)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        if (await CaseOf(db, a!, vessel, caseId, ct) == null) return await RiskCommands.Fail(h, Read, 404, "resource_not_found", caseId);
        var packageIds = db.VdrCaseLinks.Where(l => l.CaseId == caseId && l.Kind == "PACKAGE").Select(l => l.TargetId);
        var sealedIds = await db.VdrDerivedCopies.AsNoTracking().Where(k => k.VesselId == vessel && packageIds.Contains(k.PackageId) && k.State == "SEALED").Select(k => k.Id).ToArrayAsync(ct);
        // Phase 2: a rejected automatic intake is out of the timeline; an unreviewed one is in it with its mark.
        var intakes = await IntakeStates(db, sealedIds, ct);
        var copyIds = sealedIds.Where(id => intakes.GetValueOrDefault(id) != VdrPolicy.IntakeRejected).ToArray();
        var samples = db.VdrTimelineSamples.AsNoTracking().Where(s => copyIds.Contains(s.CopyId) && s.Utc != null && s.Utc >= from && s.Utc < to);
        var entries = await db.VdrTimelineEntries.AsNoTracking().Where(x => x.CaseId == caseId).ToArrayAsync(ct);
        var onAxis = entries.Where(x => x.Utc != null && x.Utc >= from && x.Utc < to).Select(EntryRow).ToArray();
        // Samples are paged in the database; the few case entries are merged in memory.
        var sampleCount = await samples.CountAsync(ct);
        // One total order in the database (UTC, channel, copy, sequence); the merge keeps that order (its position) so a page boundary never
        // drops or repeats a sample of the same second.
        var taken = await samples.OrderBy(s => s.Utc).ThenBy(s => s.Channel).ThenBy(s => s.CopyId).ThenBy(s => s.Seq).Take(offset + limit + onAxis.Length).ToArrayAsync(ct);
        var merged = taken.Select((s, i) => (Row: new VdrTimelineRowDto("SAMPLE", s.CopyId, "VDR", s.Channel, s.Utc, s.SourceTime, s.OffsetMinutes, VdrPolicy.Exact, s.ValueNumber, s.ValueText, s.Unit, s.Quality, null, null, intakes.GetValueOrDefault(s.CopyId)), Order: i))
            .Concat(onAxis.Select((r, i) => (Row: r, Order: i))).OrderBy(x => x.Row.Utc).ThenBy(x => x.Row.Kind == "SAMPLE" ? 1 : 0).ThenBy(x => x.Order).Select(x => x.Row).ToArray();
        var page = merged.Skip(offset).Take(limit).ToArray();
        var total = sampleCount + onAxis.Length; var next = offset + page.Length < total ? Cursor(offset + page.Length) : null;
        var unresolved = (await db.VdrTimelineSamples.AsNoTracking().Where(s => copyIds.Contains(s.CopyId) && s.Utc == null).OrderBy(s => s.CopyId).ThenBy(s => s.Seq).Take(MaxPage).ToArrayAsync(ct))
            .Select(s => new VdrTimelineRowDto("SAMPLE", s.CopyId, "VDR", s.Channel, null, s.SourceTime, null, VdrPolicy.TimeUnknown, s.ValueNumber, s.ValueText, s.Unit, s.Quality, null, null, intakes.GetValueOrDefault(s.CopyId))).ToArray();
        var gaps = await Gaps(db, copyIds, from, to, ct);
        await RiskCommands.Audit(h, Read, "Success", caseId);
        return Results.Json(new VdrTimelineDto(caseId, from, to, page, next,
            [.. unresolved, .. entries.Where(x => x.Utc == null && x.Source != VdrPolicy.JobSummary).Select(EntryRow)],
            [.. entries.Where(x => x.Source == VdrPolicy.JobSummary).Select(EntryRow)],
            VdrPolicy.ExactOrdering(onAxis.Select(r => r.TimeQuality)) && unresolved.Length == 0, gaps), RiskCommands.Json);
        static VdrTimelineRowDto EntryRow(VdrTimelineEntry x) => new("ENTRY", x.Id, x.Source, null, x.Utc, x.SourceTime, x.OffsetMinutes, x.TimeQuality, x.ValueNumber, null, x.Unit, VdrPolicy.Measured, x.TugJobId, x.EvidenceRef);
    }
    // Channels of the cited copies that have no measurement in the asked range: shown as an empty range, never filled with the last value (G08).
    private static async Task<string[]> Gaps(PoseidonDbContext db, Guid[] copyIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var declared = (await db.VdrDerivedCopies.AsNoTracking().Where(k => copyIds.Contains(k.Id)).Select(k => k.ChannelsJson).ToArrayAsync(ct))
            .SelectMany(j => JsonSerializer.Deserialize<string[]>(j, RiskCommands.Json) ?? []).Distinct().ToArray();
        var measured = await db.VdrTimelineSamples.AsNoTracking().Where(s => copyIds.Contains(s.CopyId) && s.Utc >= from && s.Utc < to && s.Quality == VdrPolicy.Measured).Select(s => s.Channel).Distinct().ToArrayAsync(ct);
        return [.. declared.Except(measured).Order(StringComparer.Ordinal)];
    }
    private static string Cursor(int offset) => Convert.ToBase64String(Encoding.UTF8.GetBytes("o:" + offset.ToString(CultureInfo.InvariantCulture)));
    private static bool TryCursor(string text, out int offset)
    {
        offset = 0;
        try { var s = Encoding.UTF8.GetString(Convert.FromBase64String(text)); return s.StartsWith("o:", StringComparison.Ordinal) && int.TryParse(s[2..], NumberStyles.None, CultureInfo.InvariantCulture, out offset) && offset <= 100000; }
        catch (FormatException) { return false; }
    }

    // ---- E07 dashboard -----------------------------------------------------------------------------------------------------
    private static async Task<IResult> Dashboard(HttpContext h, PoseidonDbContext db)
    {
        var (a, failure) = await Reader(h, db, false, x => Has(x, VdrPolicy.DashboardRead)); if (failure != null) return failure;
        var ct = h.RequestAborted; var now = RiskCommands.Now(h); var today = Today(now);
        var vessels = await a!.Scope(db.Vessels.AsNoTracking()).Select(v => new { v.Id, v.Name }).ToDictionaryAsync(v => v.Id, v => v.Name, ct);
        var ids = vessels.Keys.ToArray();
        // The authorisation filter runs before counting: a task counts only if its case is visible to this actor (G15).
        var all = await db.VdrPreservationTasks.AsNoTracking().Where(t => ids.Contains(t.VesselId)).ToArrayAsync(ct);
        var caseIds = all.Select(t => t.CaseId).Distinct().ToArray();
        var events = await db.SafetyEvents.AsNoTracking().Where(e => caseIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
        var visibleCases = new HashSet<Guid>();
        foreach (var e in events.Values) if (await CaseOf(db, a, e.VesselId, e.Id, ct) != null) visibleCases.Add(e.Id);
        var tasks = all.Where(t => visibleCases.Contains(t.CaseId)).ToArray();
        var waiting = tasks.Where(t => VdrPolicy.IsOpen(t.State)).ToArray(); var exceptions = tasks.Where(t => t.State == VdrPolicy.NotPreserved).ToArray();
        var verified = tasks.Count(t => t.State == VdrPolicy.Verified); var needed = tasks.Count(t => t.State != VdrPolicy.NotApplicable);
        var devices = await db.VdrDevices.AsNoTracking().Where(d => ids.Contains(d.VesselId) && (d.DeviceStatus == VdrPolicy.Vdr || d.DeviceStatus == VdrPolicy.SVdr)).Select(d => d.Id).ToArrayAsync(ct);
        var testTasks = await db.VdrTestTasks.AsNoTracking().Where(t => devices.Contains(t.DeviceId) && t.State == "OPEN").ToArrayAsync(ct);
        var withTask = testTasks.Select(t => t.DeviceId).ToHashSet();
        // Package problems count only packages linked to a case this reader may see (G15).
        var packageLinks = await db.VdrCaseLinks.AsNoTracking().Where(l => ids.Contains(l.VesselId) && l.Kind == "PACKAGE").Select(l => new { l.VesselId, l.CaseId, l.TargetId }).ToArrayAsync(ct);
        var linkSeen = await VisibleCases(db, a, packageLinks.Select(l => (l.VesselId, l.CaseId)), ct);
        var seenPackages = packageLinks.Where(l => linkSeen.Contains(l.CaseId)).Select(l => l.TargetId).ToHashSet();
        var transfer = (await db.VdrSourcePackages.AsNoTracking().Where(p => ids.Contains(p.VesselId) && (p.State == VdrPolicy.Quarantined || p.State == VdrPolicy.Queued || p.State == VdrPolicy.Verifying))
                .Select(p => p.Id).ToArrayAsync(ct)).Count(seenPackages.Contains)
            + (await db.VdrDerivedCopies.AsNoTracking().Where(k => ids.Contains(k.VesselId) && k.State == "OPEN").Select(k => k.PackageId).ToArrayAsync(ct)).Count(seenPackages.Contains);
        // A vessel without a declared device, or with UNKNOWN, has no known test date either (UNKNOWN is never "not applicable").
        var undeclared = ids.Length - await db.VdrDevices.AsNoTracking().CountAsync(d => ids.Contains(d.VesselId) && d.DeviceStatus != VdrPolicy.Unknown, ct);
        var failedTests = (await db.VdrAnnualTests.AsNoTracking().Where(t => devices.Contains(t.DeviceId)).ToArrayAsync(ct)).GroupBy(t => t.DeviceId)
            .Count(g => g.OrderByDescending(t => t.TestedOn).ThenByDescending(t => t.SavedAt).First().Result == VdrPolicy.TestFailed);
        VdrDashboardTaskDto Row(VdrPreservationTask t) => new(t.Id, t.CaseId, t.VesselId, vessels[t.VesselId], events[t.CaseId].EventNo, t.State, t.OpenedAt, t.AssigneeId);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new VdrDashboardDto(waiting.Length, exceptions.Length, verified, needed, VdrPolicy.VerifiedRatio(verified, needed),
            testTasks.Count(t => t.DueOn is { } d && d <= today.AddDays(30)), devices.Count(d => !withTask.Contains(d)) + testTasks.Count(t => t.DueOn == null) + undeclared, transfer, failedTests, now,
            [.. waiting.OrderBy(t => t.OpenedAt).Take(MaxPage).Select(Row)], [.. exceptions.OrderBy(t => t.OpenedAt).Take(MaxPage).Select(Row)]), RiskCommands.Json);
    }
}
