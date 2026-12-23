using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// FIELDS-SAFETY. The records only the emergency module and the departure context link to. A link never says that a ship is ready.
internal sealed class MusterListReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "APPROVED_LIST_NO_READINESS_DECISION";
    public string Source => "muster-list";
    public bool Supports(string kind, string field) => (kind, field) is (RecordReferences.SafetyRecord, "muster_list");
    public bool Available(TrustedActor actor) => SafetyRecordEndpoints.Reads(actor, SafetyRecordPolicy.Muster);
    private static string Text(SafetyRecord r) => ReferenceText.Join(r.Scenario, r.VersionNo == null ? null : "v" + r.VersionNo, SafetyRecordEndpoints.Content(r).Muster?.EffectiveFrom?.ToString("yyyy-MM-dd"));
    private static IQueryable<SafetyRecord> Lists(DailyReferenceContext c) => c.Db.SafetyRecords.AsNoTracking().Where(r => r.VesselId == c.VesselId && r.Kind == SafetyRecordPolicy.Muster && r.VersionNo != null);
    // A drill keeps the list that was valid when it was held: a list that was replaced later stays a good link, a withdrawn one does not.
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var head = await Lists(c).Where(r => r.Id == pin.Id).Select(r => new { r.Revision, r.State }).SingleOrDefaultAsync(ct);
        return head is { State: "SUPERSEDED" } && pin.Revision <= head.Revision ? new("Superseded", head.Revision, "OWNING_REVISION_SUPERSEDED") :
            ReferenceText.Check(head?.Revision, pin.Revision, Qualification, head is { State: "WITHDRAWN" } ? "MUSTER_LIST_WITHDRAWN" : null);
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        Lists(c).Where(r => r.State == "APPROVED").OrderBy(r => r.Scenario).ThenBy(r => r.Id), r => ReferenceText.Option(Source, r.Id, r.Revision, Text(r), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Lists(c).SingleOrDefaultAsync(r => r.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

// An assessment can be chosen in every state; the departure screen and an operation plan show the state next to the link. It is no permit.
internal sealed class RiskAssessmentReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "RISK_ASSESSMENT_NO_PERMIT";
    public string Source => "risk-assessment";
    public bool Supports(string kind, string field) => (kind, field) is (RecordReferences.SafetyRecord, "risk_assessment") or (ShipRecordPolicy.Operation, "risk_assessment_id");
    public bool Available(TrustedActor actor) => RiskAssessmentEndpoints.CanRead(actor);
    private static string Text(RiskAssessment r) => ReferenceText.Join(r.AssessmentNo, ReferenceText.Short(JsonSerializer.Deserialize<RiskAssessmentContent>(r.ContentJson, RiskCommands.Json)?.Title), r.State);
    private static IQueryable<RiskAssessment> Rows(DailyReferenceContext c) => c.Db.RiskAssessments.AsNoTracking().Where(r => r.VesselId == c.VesselId);
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        ReferenceText.Check(await Rows(c).Where(r => r.Id == pin.Id).Select(r => (long?)r.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification);
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        Rows(c).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id), r => ReferenceText.Option(Source, r.Id, r.Revision, Text(r), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Rows(c).SingleOrDefaultAsync(r => r.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

// The weather a person wrote into a noon report or a deck log. It is no forecast and no limit check.
internal sealed class WeatherLogReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_LOG_NO_FORECAST";
    public string Source => "weather-log";
    public bool Supports(string kind, string field) => (kind, field) is (RecordReferences.SafetyRecord, "weather_log");
    private static string[] Kinds(TrustedActor a) => [.. new[] { "Noon", "Deck" }.Where(k => DailyOperationsEndpoints.CanRead(a, k))];
    public bool Available(TrustedActor actor) => Kinds(actor).Length > 0;
    private static string Text(DailyOperation r)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, DailyValue>>(r.FieldsJson, RiskCommands.Json);
        return ReferenceText.Join(r.Kind, fields?.GetValueOrDefault("log_date")?.Value ?? ReferenceText.Day(r.SavedAt), "r" + r.Revision);
    }
    private static IQueryable<DailyOperation> Rows(DailyReferenceContext c) { var kinds = Kinds(c.Actor); return c.Db.DailyOperations.AsNoTracking().Where(r => r.VesselId == c.VesselId && kinds.Contains(r.Kind)); }
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        ReferenceText.Check(await c.Db.DailyOperations.AsNoTracking().Where(r => r.VesselId == c.VesselId && (r.Kind == "Noon" || r.Kind == "Deck") && r.Id == pin.Id).Select(r => (long?)r.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification,
            await ReferenceText.Cancelled(c, RecordCancellationPolicy.Noon, pin.Id, ct) ?? await ReferenceText.Cancelled(c, RecordCancellationPolicy.Deck, pin.Id, ct));
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        Rows(c).Kept(c.Db).OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id), r => ReferenceText.Option(Source, r.Id, r.Revision, Text(r), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Rows(c).SingleOrDefaultAsync(r => r.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

internal sealed class TugJobReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_TUG_JOB_NO_RELEASE";
    public string Source => "tug-job";
    public bool Supports(string kind, string field) => (kind, field) is (RecordReferences.Risk, "tug_job");
    public bool Available(TrustedActor actor) => actor.CanReadTug;
    private static IQueryable<TugJob> Rows(DailyReferenceContext c) => c.Db.TugJobs.AsNoTracking().Where(j => j.VesselId == c.VesselId);
    private static string Text(TugJob j) => ReferenceText.Join(j.JobNumber, ReferenceText.Short(j.JobType), ReferenceText.Short(j.OperationArea), ReferenceText.Day(j.RequestedStart));
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct)
    {
        var row = await Rows(c).Where(j => j.Id == pin.Id).Select(j => new { j.Revision, j.Status }).SingleOrDefaultAsync(ct);
        return ReferenceText.Check(row?.Revision, pin.Revision, Qualification, row?.Status == TugJobLifecycle.Cancelled ? "TUG_JOB_CANCELLED" : null);
    }
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        Rows(c).Where(j => j.Status != TugJobLifecycle.Cancelled).OrderByDescending(j => j.SavedAt).ThenBy(j => j.Id), j => ReferenceText.Option(Source, j.Id, j.Revision, Text(j), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Rows(c).SingleOrDefaultAsync(j => j.Id == pin.Id, ct) is { } row ? Text(row) : null;
}

internal sealed class DowntimeReferenceReader : IDailyReferenceReader
{
    private const string Qualification = "DECLARED_DOWNTIME_UNVERIFIED";
    public string Source => "downtime";
    public bool Supports(string kind, string field) => (kind, field) is (RecordReferences.Risk, "operational_event");
    public bool Available(TrustedActor actor) => OperationalDowntimeEndpoints.CanRead(actor);
    private static IQueryable<Downtime> Rows(DailyReferenceContext c) => c.Db.Downtimes.AsNoTracking().Where(d => d.VesselId == c.VesselId);
    private static string Text(Downtime d)
    {
        var f = JsonSerializer.Deserialize<Dictionary<string, DowntimeFact>>(d.FieldsJson, RiskCommands.Json);
        return ReferenceText.Join(f?.GetValueOrDefault("downtime_type")?.Value, ReferenceText.Short(f?.GetValueOrDefault("cause")?.Value), ReferenceText.Day(d.StartedAt ?? d.SavedAt));
    }
    public async Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) =>
        ReferenceText.Check(await Rows(c).Where(d => d.Id == pin.Id).Select(d => (long?)d.Revision).SingleOrDefaultAsync(ct), pin.Revision, Qualification, await ReferenceText.Cancelled(c, RecordCancellationPolicy.Downtime, pin.Id, ct));
    public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string field, int take, CancellationToken ct) => ReferenceText.Pick(
        Rows(c).Kept(c.Db).OrderByDescending(d => d.SavedAt).ThenBy(d => d.Id), d => ReferenceText.Option(Source, d.Id, d.Revision, Text(d), Qualification), c.Search, take, ct);
    public async Task<string?> Label(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => await Rows(c).SingleOrDefaultAsync(d => d.Id == pin.Id, ct) is { } row ? Text(row) : null;
}
