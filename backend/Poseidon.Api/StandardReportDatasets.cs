using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-10 (55.01 paragraph:1185): the remaining standard datasets over their owning modules. Every dataset reads with the reader's own scope and
// the module's own reading gate (Readable). A value the module has not recorded is null (UNKNOWN), never 0, empty or a success word; a column
// the reader may not see is named in Withheld. Above StandardReports.MaxRows the report is refused (422), never truncated.
public static partial class StandardReportEndpoints
{
    internal sealed record DatasetInput(HttpContext H, PoseidonDbContext Db, TrustedActor Actor, MetricVessel[] Vessels, Guid? Vessel, DateOnly? From, DateOnly? To,
        DateOnly Today, DateTimeOffset AsOf, CancellationToken Ct);

    // The dataset read right plus the owning module's own gate (tenant-wide HR and governance readers, ship mode for downtime, tug mode for towage).
    internal static bool Readable(StandardReport report, TrustedActor a) => a.CanRead && StandardReports.Permits(report, a.Permissions) && report.Id switch
    {
        StandardReports.PmsDue => MaintenanceCurrentReader.Permitted(a),
        StandardReports.CrewCredentials => CredentialEndpoints.Permitted(a, Guid.Empty, false),
        StandardReports.TrainingObligations => HrEndpoints.ShowsTrainingPlan(a),
        StandardReports.TugUtilization => a.CanReadTug,
        StandardReports.Downtime => OperationalDowntimeEndpoints.CanRead(a),
        StandardReports.ManagementReview => ManagementReviewEndpoints.CanRead(a),
        _ => true
    };

    private static Task<Loaded> Dataset(string id, DatasetInput input) => id switch
    {
        StandardReports.PmsDue => Pms(input),
        StandardReports.CrewCredentials => Crew(input),
        StandardReports.TrainingObligations => Training(input),
        StandardReports.TugUtilization => Towage(input),
        StandardReports.Downtime => Downtimes(input),
        StandardReports.ManagementReview => Reviews(input),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    private static StandardReportCoverageDto Coverage(int population, int read, int unreadable, bool partial = false) =>
        new(population, read, population - read - unreadable, unreadable, partial);
    private static Loaded Bounded(List<StandardReportRowDto> rows, StandardReportCoverageDto coverage) =>
        rows.Count > StandardReports.MaxRows ? new([], coverage, true) : new([.. rows], coverage);

    // STD-04. Current PMS plans with the due calculation of the owning module. No work order verification is shown here: the plan due state is
    // the module's own projection, and a postponement or meter observation is named as the module records it.
    private static async Task<Loaded> Pms(DatasetInput x)
    {
        var people = x.H.RequestServices.GetRequiredService<FederationSettings>();
        var observations = x.H.RequestServices.GetRequiredService<MaintenanceObservationSettings>();
        var rows = new List<StandardReportRowDto>(); int read = 0, unreadable = 0;
        foreach (var v in x.Vessels)
        {
            MaintenanceCurrentProjection[] plans;
            try { plans = await MaintenanceCurrentReader.ReadOwned(v.Id, x.Db, TechnicalEndpoints.EligibleOwners(people, x.Actor.TenantId, v.Id), observations, x.AsOf, x.Ct); }
            catch (Exception e) when (e is InvalidDataException or JsonException or FormatException) { unreadable++; continue; }
            if (plans.Length == 0) continue;
            read++;
            var jobs = await x.Db.MaintenanceJobs.AsNoTracking().Where(j => j.VesselId == v.Id).ToDictionaryAsync(j => j.Id, j => j.Code, x.Ct);
            foreach (var p in plans.Where(p => StandardReports.InPeriod(p.Row.Due.NextDueDate, x.From, x.To)))
            {
                var due = p.Row.Due;
                rows.Add(new(v.Id, p.Row.Id, [v.Code, v.Name, p.Row.JobId is { } job ? jobs.GetValueOrDefault(job) : null, StandardReports.Code(due.State),
                    due.NextDueDate is { } d ? StandardReports.Date(d) : null, due.NextDueMeter, p.Row.AssetCriticality == "UNKNOWN" ? null : StandardReports.Code(p.Row.AssetCriticality),
                    // No postponement on the plan is a recorded fact (NONE), not an unknown.
                    p.Row.Postponement is { } pp ? StandardReports.Code(pp.EffectiveState) : "NONE", StandardReports.Code(p.Row.ObservationState)], []));
            }
            if (rows.Count > StandardReports.MaxRows) return new([], Coverage(x.Vessels.Length, read, unreadable), true);
        }
        rows.Sort((l, r) => (l.Cells[4] == null).CompareTo(r.Cells[4] == null) is var n and not 0 ? n : string.CompareOrdinal(l.Cells[4], r.Cells[4]) is var d and not 0 ? d
            : string.CompareOrdinal(l.Cells[0], r.Cells[0]) is var c and not 0 ? c : l.SourceId.CompareTo(r.SourceId));
        return Bounded(rows, Coverage(x.Vessels.Length, read, unreadable));
    }

    // STD-06. Credentials of current assignments (not ended before today). No person name, number or issuer: the report names the certificate type,
    // the dates and the module's own verification state. A missing expiry is REVIEW_REQUIRED and stays listed whatever the period.
    // QA NP-10 (low finding 3): the row limit applies to the rows of the chosen period. The database narrows to a superset (the due date is the expiry
    // or the endorsement expiry, so one of them is in the period, or the due date is unknown); the exact period check runs on the streamed rows.
    private static async Task<Loaded> Crew(DatasetInput x)
    {
        var byId = x.Vessels.ToDictionary(v => v.Id); Guid[] ids = [.. byId.Keys]; var today = x.Today; DateOnly? from = x.From, to = x.To;
        var current = x.Db.Credentials.AsNoTracking().Where(c => ids.Contains(c.VesselId))
            .Join(x.Db.CrewAssignments.AsNoTracking(), c => new { Id = c.AssignmentId, c.VesselId, c.PersonId }, a => new { a.Id, a.VesselId, a.PersonId },
                (c, a) => new { c.Id, c.VesselId, a.From, a.To, c.CertificateTypeReference, c.ExpiryDate, c.EndorsementRequired, c.EndorsementExpiry, c.VerificationState })
            .Where(r => r.To == null || r.To >= today);
        var present = await current.Select(r => r.VesselId).Distinct().CountAsync(x.Ct);
        var coverage = Coverage(x.Vessels.Length, present, 0);
        var period = from == null && to == null ? current : current.Where(r => r.ExpiryDate == null || (from == null || r.ExpiryDate >= from) && (to == null || r.ExpiryDate <= to) ||
            r.EndorsementRequired == true && (r.EndorsementExpiry == null || (from == null || r.EndorsementExpiry >= from) && (to == null || r.EndorsementExpiry <= to)));
        var rows = new List<StandardReportRowDto>();
        await foreach (var r in period.OrderBy(r => r.ExpiryDate == null).ThenBy(r => r.ExpiryDate).ThenBy(r => r.Id).AsAsyncEnumerable().WithCancellation(x.Ct))
        {
            var due = DueNoticePolicy.CrewDue(r.ExpiryDate, r.EndorsementRequired, r.EndorsementExpiry).Due;
            if (!StandardReports.InPeriod(due, x.From, x.To)) continue;
            var v = byId[r.VesselId];
            rows.Add(new StandardReportRowDto(v.Id, r.Id, [v.Code, v.Name, r.From is { } f ? StandardReports.Date(f) : null, r.To is { } t ? StandardReports.Date(t) : null,
                string.IsNullOrWhiteSpace(r.CertificateTypeReference) ? null : r.CertificateTypeReference, r.ExpiryDate is { } e ? StandardReports.Date(e) : null,
                r.EndorsementRequired == true ? r.EndorsementExpiry is { } ee ? StandardReports.Date(ee) : null : r.EndorsementRequired == false ? "NOT_REQUIRED" : null,
                StandardReports.DateBand(due, today), StandardReports.Code(r.VerificationState)], []));
            if (rows.Count > StandardReports.MaxRows) return new([], coverage, true);
        }
        return Bounded(rows, coverage);
    }

    // STD-07. Training plan items of the company (tenant-wide HR readers only, like the training plan screen). An office item has no vessel: it is
    // listed as SHORE when no vessel is chosen. No person is named; completion and verification are separate columns.
    // QA NP-10 (low finding 2): the training column is the name of the company's training type catalog entry, never the free-text title of the
    // plan item (a title can name a person). An item without a catalog type shows UNKNOWN (null); its requirement code stays in its own column.
    private static async Task<Loaded> Training(DatasetInput x)
    {
        var byId = x.Vessels.ToDictionary(v => v.Id); Guid[] ids = [.. byId.Keys]; var office = x.Vessel == null; DateOnly? from = x.From, to = x.To;
        var kept = x.Db.HrTrainingPlanItems.AsNoTracking().Where(i => i.State != HrTrainingPlanPolicy.Cancelled && (i.VesselId == null ? office : ids.Contains(i.VesselId.Value)));
        var present = await kept.Where(i => i.VesselId != null).Select(i => i.VesselId).Distinct().CountAsync(x.Ct);
        // The period is applied before the row limit (an item without a due date stays listed, as StandardReports.InPeriod).
        var items = await kept.Where(i => i.DueDate == null || (from == null || i.DueDate >= from) && (to == null || i.DueDate <= to))
            .OrderBy(i => i.DueDate == null).ThenBy(i => i.DueDate).ThenBy(i => i.Id).Take(StandardReports.MaxRows + 1)
            .Select(i => new { i.Id, i.VesselId, Training = x.Db.TrainingTypes.Where(t => t.Id == i.TrainingTypeId).Select(t => t.Name).FirstOrDefault(), i.RequirementCode, i.DueDate, i.PlannedDate, i.State,
                i.CompletedOn, i.VerificationState }).ToArrayAsync(x.Ct);
        var coverage = Coverage(x.Vessels.Length, present, 0);
        if (items.Length > StandardReports.MaxRows) return new([], coverage, true);
        var rows = items.Select(i =>
        {
            var v = i.VesselId is { } id ? byId[id] : null;
            return new StandardReportRowDto(v?.Id, i.Id, [v?.Code ?? StandardReports.Shore, v?.Name, i.Training, i.RequirementCode, i.DueDate is { } d ? StandardReports.Date(d) : null,
                i.PlannedDate is { } p ? StandardReports.Date(p) : null, StandardReports.Code(i.State), i.CompletedOn is { } c ? StandardReports.Date(c) : null,
                StandardReports.Code(i.VerificationState), StandardReports.Code(HrTrainingPlanPolicy.TimelinessOf(i.State, i.DueDate, x.Today))], []);
        }).ToList();
        return Bounded(rows, coverage);
    }

    // STD-08. Towage executions of the tugs in scope. The job number and type belong to the job's request context: a reader outside that vessel
    // sees that the execution exists, not the job (Withheld). An execution that has not ended has no duration (UNKNOWN), never 0.
    private static async Task<Loaded> Towage(DatasetInput x)
    {
        var tugs = x.Vessels.Where(v => v.Kind == VesselKind.Tug).ToDictionary(v => v.Id); Guid[] ids = [.. tugs.Keys];
        var scope = (await x.Actor.Scope(x.Db.Vessels.AsNoTracking()).Select(v => v.Id).ToArrayAsync(x.Ct)).ToHashSet();
        DateTimeOffset? from = x.From is { } f ? new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
        DateTimeOffset? to = x.To is { } t ? new DateTimeOffset(t.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null;
        var present = await x.Db.TowageExecutions.AsNoTracking().Where(e => ids.Contains(e.TugId)).Select(e => e.TugId).Distinct().CountAsync(x.Ct);
        var found = await x.Db.TowageExecutions.AsNoTracking().Where(e => ids.Contains(e.TugId) && (from == null || e.StartedAt >= from) && (to == null || e.StartedAt < to))
            .Join(x.Db.TugJobs.AsNoTracking(), e => new { Id = e.JobId, e.VesselId }, j => new { j.Id, j.VesselId }, (e, j) => new { e.Id, e.TugId, e.VesselId, j.JobNumber, j.JobType, e.State, e.StartedAt, e.EndedAt, e.VerificationState })
            .OrderByDescending(e => e.StartedAt).ThenBy(e => e.Id).Take(StandardReports.MaxRows + 1).ToArrayAsync(x.Ct);
        var coverage = Coverage(tugs.Count, present, 0, found.Any(e => !scope.Contains(e.VesselId)));
        if (found.Length > StandardReports.MaxRows) return new([], coverage, true);
        return new([.. found.Select(e =>
        {
            var v = tugs[e.TugId]; var job = scope.Contains(e.VesselId);
            return new StandardReportRowDto(v.Id, e.Id, [v.Code, v.Name, job ? e.JobNumber : null, job ? StandardReports.Code(e.JobType) : null, StandardReports.Code(e.State),
                StandardReports.Instant(e.StartedAt), e.EndedAt is { } end ? StandardReports.Instant(end) : null,
                StandardReports.Minutes(e.StartedAt, e.EndedAt) is { } m ? StandardReports.Number(m) : null, StandardReports.Code(e.VerificationState)], job ? [] : ["jobNumber", "jobType"]);
        })], coverage);
    }

    // STD-09. Operational downtime records that were not cancelled, with the declared facts as their owner stated them. The duration is the
    // recorded interval (start to end); the declared minutes stay a separate column. A record whose text cannot be read makes its vessel unreadable.
    // QA NP-10 (low finding 3): the start time lives in the declared facts, so the records are streamed and the row limit counts only the rows of the period.
    private static async Task<Loaded> Downtimes(DatasetInput x)
    {
        var byId = x.Vessels.ToDictionary(v => v.Id); Guid[] ids = [.. byId.Keys];
        var bad = new HashSet<Guid>(); var seen = new HashSet<Guid>(); var rows = new List<StandardReportRowDto>();
        static string? Known(IReadOnlyDictionary<string, DowntimeFact> f, string key) => f.TryGetValue(key, out var v) && v is { State: "Known", Value: { } s } ? s : null;
        static DateTimeOffset? At(string? text) => text != null && DowntimePolicy.TryInstant(text, out var at) ? at : null;
        await foreach (var d in x.Db.Downtimes.AsNoTracking().Kept(x.Db).Where(d => ids.Contains(d.VesselId)).OrderBy(d => d.Id)
            .Select(d => new { d.Id, d.VesselId, d.FieldsJson, d.ClosureState }).AsAsyncEnumerable().WithCancellation(x.Ct))
        {
            seen.Add(d.VesselId);
            SortedDictionary<string, DowntimeFact> fields;
            try { fields = DowntimePolicy.ReadFields(d.VesselId, d.FieldsJson); }
            catch (InvalidDataException) { bad.Add(d.VesselId); continue; }
            var start = At(Known(fields, "start_at")); var end = At(Known(fields, "end_at"));
            if (!StandardReports.InPeriod(start is { } s ? DateOnly.FromDateTime(s.UtcDateTime) : null, x.From, x.To)) continue;
            var v = byId[d.VesselId]; var interval = DowntimePolicy.ObserveInterval(fields);
            rows.Add(new(v.Id, d.Id, [v.Code, v.Name, StandardReports.Code(Known(fields, "downtime_type")), start is { } a ? StandardReports.Instant(a) : null, end is { } b ? StandardReports.Instant(b) : null,
                Known(fields, "duration_minutes"), interval.State == "KNOWN" ? StandardReports.Number(long.Parse(interval.ElapsedTicks!, System.Globalization.CultureInfo.InvariantCulture) / TimeSpan.TicksPerMinute) : null,
                Known(fields, "loss_of_hire_flag"), d.ClosureState is ShipOperationsLifecycle.Open or ShipOperationsLifecycle.Verified or ShipOperationsLifecycle.Closed ? d.ClosureState : null], []));
            if (rows.Count > StandardReports.MaxRows) return new([], Coverage(x.Vessels.Length, seen.Count(v => !bad.Contains(v)), bad.Count), true);
        }
        var readVessels = seen.Count(v => !bad.Contains(v));
        rows.Sort((l, r) => (l.Cells[3] == null).CompareTo(r.Cells[3] == null) is var n and not 0 ? n : string.CompareOrdinal(r.Cells[3], l.Cells[3]) is var c and not 0 ? c : l.SourceId.CompareTo(r.SourceId));
        return Bounded(rows, Coverage(x.Vessels.Length, readVessels, bad.Count));
    }

    // STD-10. Management reviews of the companies the reader may read (tenant-wide governance readers; the active company when one is chosen).
    // No title, person or decision text: number, period, state and the counts of meetings, decisions and commitments. Coverage counts companies.
    private static async Task<Loaded> Reviews(DatasetInput x)
    {
        var companies = await ManagementReviewEndpoints.Companies(x.Db, x.Actor).Select(c => new { c.Id, c.Name }).ToDictionaryAsync(c => c.Id, c => c.Name, x.Ct);
        var reviews = await ManagementReviewEndpoints.Visible(x.Db, x.Actor).AsNoTracking().Where(r => (x.From == null || r.PeriodTo >= x.From) && (x.To == null || r.PeriodTo <= x.To))
            .OrderByDescending(r => r.PeriodTo).ThenBy(r => r.Id).Take(StandardReports.MaxRows + 1).ToArrayAsync(x.Ct);
        var present = await ManagementReviewEndpoints.Visible(x.Db, x.Actor).AsNoTracking().Select(r => r.CompanyId).Distinct().CountAsync(x.Ct);
        if (reviews.Length > StandardReports.MaxRows) return new([], Coverage(companies.Count, present, 0), true);
        Guid[] ids = [.. reviews.Select(r => r.Id)];
        var decisions = (await ManagementReviewEndpoints.Latest(x.Db).Where(i => ids.Contains(i.ReviewId) && i.Kind == ManagementReviewPolicy.Decision).Select(i => new { i.ReviewId, i.ContentJson }).ToArrayAsync(x.Ct))
            .ToLookup(i => i.ReviewId, i => i.ContentJson);
        var meetings = (await x.Db.ManagementReviewFacts.AsNoTracking().Where(f => ids.Contains(f.ReviewId) && f.Kind == ManagementReviewPolicy.SessionStart).Select(f => new { f.ReviewId, f.SessionId }).Distinct().ToArrayAsync(x.Ct))
            .ToLookup(f => f.ReviewId);
        var bad = new HashSet<Guid>();
        var rows = reviews.Select(r =>
        {
            int? commitments;
            try { commitments = decisions[r.Id].Sum(json => ManagementReviewEndpoints.Content<ReviewDecisionContent>(json).Commitments.Length); }
            catch (Exception e) when (e is JsonException or InvalidDataException) { commitments = null; bad.Add(r.CompanyId); }
            return new StandardReportRowDto(null, r.Id, [companies.GetValueOrDefault(r.CompanyId), r.ReviewNo, StandardReports.Code(r.Kind), StandardReports.Date(r.PeriodFrom),
                StandardReports.Date(r.PeriodTo), StandardReports.Code(r.State), StandardReports.Number(meetings[r.Id].Count()), StandardReports.Number(decisions[r.Id].Count()),
                commitments is { } n ? StandardReports.Number(n) : null], []);
        }).ToList();
        return Bounded(rows, Coverage(companies.Count, Math.Max(0, present - bad.Count), bad.Count));
    }
}
