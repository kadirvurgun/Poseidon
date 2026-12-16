using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Waiting: the record waits for a decision on the submission named by Cycle. Authors: everyone who wrote or submitted it.
// Facts: the fields a condition may ask for; null means not recorded or unknown. Results: what the module recorded for that submission.
internal sealed record WorkflowSource(Guid Id, Guid? VesselId, Guid? CompanyId, string? Reference, string Cycle, bool Waiting, Guid[] Authors, Dictionary<string, string?> Facts, WorkflowStepResult[] Results, string Href);
internal sealed class WorkflowCandidate { public Guid Id { get; init; } public Guid? VesselId { get; init; } public string? Reference { get; init; } public DateTimeOffset? At { get; init; } }

// 54.03 §7: the only place where a run touches a module. Every method reads; nothing here changes a record of a module. People records give
// no name and no code of a person, only the number of the record type's own screen.
internal static class WorkflowSources
{
    private const string None = "-";
    private static string? Outcome(string value) => value switch
    {
        "APPROVE" or "APPROVED" or "PUBLISH" or "VERIFY" or "VERIFIED" or "REVIEWED" or "EFFECTIVE" or "COMPLETE" or "CLOSE" => WorkflowCatalog.Approve,
        "RETURN" or "RETURNED" or "NOT_EFFECTIVE" => WorkflowCatalog.Return, "REJECT" or "REJECTED" => WorkflowCatalog.Reject, _ => null
    };
    private static WorkflowStepResult[] One(string step, string decision, Guid actor, DateTimeOffset at) => Outcome(decision) is { } o ? [new(step, o, actor, at)] : [];
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static long Parse(string? cycle) => long.TryParse(cycle, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1;
    private static string Ticks(DateTimeOffset? at) => at is { } t ? Number(t.UtcTicks) : None;
    private static Guid[] Ids(string json) => RiskCommands.AuthorIds(json);
    private static Guid[] Ids(params string?[] values) => [.. values.Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).Distinct()];
    private static Guid[] With(Guid[] ids, Guid? extra) => extra is { } e ? [.. ids.Append(e).Distinct()] : ids;
    private static string? Known(string? value) => value is null or "UNKNOWN" ? null : value;
    private static string? Flag(bool? value) => value switch { true => "true", false => "false", null => null };
    private static T? Read<T>(string json, JsonSerializerOptions? options = null) where T : class { try { return JsonSerializer.Deserialize<T>(json, options ?? RiskCommands.Json); } catch (JsonException) { return null; } }

    private static string? Rank(int? rank) => rank is { } n ? Number(n) : null;
    // The residual rank of the risk assessment a change links to; UNKNOWN (null) without a link, a readable assessment or a published method.
    private static async Task<string?> LinkedRank(PoseidonDbContext db, Guid? assessment, CancellationToken ct)
    {
        if (assessment == null || await db.RiskAssessments.AsNoTracking().Where(x => x.Id == assessment).Select(x => new { x.ContentJson, x.MethodId }).SingleOrDefaultAsync(ct) is not { } r) return null;
        return Rank(RiskPolicy.ResidualRank(await RiskAssessmentEndpoints.PublishedMethod(db, r.MethodId, ct), Read<RiskAssessmentContent>(r.ContentJson)));
    }
    // cycle null: the current submission. Otherwise the submission a run was started for.
    internal static async Task<WorkflowSource?> Load(PoseidonDbContext db, string code, Guid id, string? cycle, CancellationToken ct)
    {
        WorkflowSource Build(Guid? vessel, Guid? company, string? reference, string current, bool waits, Guid[] authors, Dictionary<string, string?>? facts, WorkflowStepResult[] results, string href) =>
            new(id, vessel, company, reference, cycle ?? current, waits && current != None && (cycle == null || cycle == current), authors, facts ?? [], results, href);
        switch (code)
        {
            case "RISK_ASSESSMENT":
            {
                if (await db.RiskAssessments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r.State == RiskPolicy.InReview ? Number(r.Revision) : None; var pinned = Parse(cycle ?? current); var c = Read<RiskAssessmentContent>(r.ContentJson);
                var d = await db.RiskAssessmentDecisions.AsNoTracking().SingleOrDefaultAsync(x => x.AssessmentId == id && x.Revision == pinned, ct);
                return Build(r.VesselId, null, r.AssessmentNo, current, r.State == RiskPolicy.InReview, With(Ids(r.AuthorsJson), r.SubmittedBy), new() { ["work_type"] = Known(c?.WorkType), ["stop_work_required"] = Flag(c?.StopWorkRequired),
                    [WorkflowCatalog.ResidualRiskRank] = Rank(RiskPolicy.ResidualRank(await RiskAssessmentEndpoints.PublishedMethod(db, r.MethodId, ct), c)) },
                    d == null ? [] : One("DECISION", d.Decision, d.ActorId, d.DecidedAt), $"/app/risk-assessment/{r.VesselId}?id={id}");
            }
            case "RISK_TEMPLATE":
            {
                if (await db.RiskTemplates.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } t) return null;
                var r = await db.RiskTemplateRevisions.AsNoTracking().Where(x => x.TemplateId == id).OrderByDescending(x => x.Revision).FirstAsync(ct);
                // A returned revision is submitted again under the same number, so the submission is named by number and time.
                var current = r.Status == RiskPolicy.InReview ? Number(r.Revision) + ":" + Ticks(r.SavedAt) : None; var parts = (cycle ?? current).Split(':'); long revision = Parse(parts[0]), since = Parse(parts.ElementAtOrDefault(1));
                var d = (await db.RiskTemplateDecisions.AsNoTracking().Where(x => x.TemplateId == id && x.Revision == revision).ToArrayAsync(ct)).Where(x => x.DecidedAt.UtcTicks >= since).OrderBy(x => x.DecidedAt).FirstOrDefault();
                return Build(null, null, t.TemplateCode, current, r.Status == RiskPolicy.InReview, With(Ids(r.AuthorsJson), r.SubmittedBy), new() { ["work_type"] = Known(Read<RiskTemplateContent>(r.ContentJson)?.WorkType) },
                    d == null ? [] : One("DECISION", d.Decision, d.ActorId, d.DecidedAt), "/app/risk-template-library?id=" + id);
            }
            case "MANAGEMENT_OF_CHANGE":
            {
                if (await db.MocRecords.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r is { State: MocPolicy.InReview, SubmittedRevision: { } s } ? Number(s) : None; var pinned = Parse(cycle ?? current); var c = Read<MocContent>(r.ContentJson);
                var decisions = await db.MocDecisions.AsNoTracking().Where(x => x.MocId == id && x.SubmittedRevision == pinned).ToArrayAsync(ct);
                return Build(r.VesselId, null, r.MocNo, current, r.State == MocPolicy.InReview, With(Ids(r.AuthorsJson), r.SubmittedBy), new() { ["change_type"] = Known(c?.Type), ["temporary"] = Flag(c?.Temporary), [WorkflowCatalog.ResidualRiskRank] = await LinkedRank(db, c?.RiskAssessmentId, ct) },
                    [.. decisions.SelectMany(d => One(d.ReviewType == "APPROVAL" ? "DECISION" : d.ReviewType, d.Decision, d.ActorId, d.DecidedAt))], $"/app/management-of-change/{r.VesselId}?id={id}");
            }
            case "TOWAGE_PLAN":
            {
                if (await db.TowagePlans.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } p) return null;
                var current = p.State == TowagePlanPolicy.InReview ? Number(p.Revision) : None; var pinned = Parse(cycle ?? current); var number = await db.TugJobs.AsNoTracking().Where(j => j.Id == p.JobId).Select(j => j.JobNumber).SingleOrDefaultAsync(ct);
                var d = await db.TowagePlanDecisions.AsNoTracking().SingleOrDefaultAsync(x => x.PlanId == id && x.Revision == pinned, ct);
                return Build(p.VesselId, null, number, current, p.State == TowagePlanPolicy.InReview, With(Ids(p.AuthorsJson), p.SubmittedBy), null, d == null ? [] : One("DECISION", d.Decision, d.ActorId, d.DecidedAt), $"/app/towage-plan?vessel={p.VesselId}&job={p.JobId}");
            }
            case "TUG_DAILY_LOG":
            {
                if (await db.TugDailyLogs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } l) return null;
                var current = l.State == TugDailyLogPolicy.Submitted ? Number(l.Revision) : None; var pinned = Parse(cycle ?? current); var d = await db.TugDailyLogReviews.AsNoTracking().SingleOrDefaultAsync(x => x.LogId == id && x.Revision == pinned, ct);
                return Build(l.VesselId, null, l.LogDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), current, l.State == TugDailyLogPolicy.Submitted, With(Ids(l.AuthorsJson), l.SubmittedBy), null,
                    d == null ? [] : One("DECISION", d.Decision, d.ActorId, d.DecidedAt), $"/app/tug-daily-log?vessel={l.VesselId}&id={id}");
            }
            case "DECK_LOG" or "ENGINE_LOG":
            {
                var kind = code == "DECK_LOG" ? "Deck" : "Engine"; if (await db.DailyOperations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind, ct) is not { } o) return null;
                var current = Number(o.Revision); var pinned = Parse(cycle ?? current); var events = await db.DailyReviewEvents.AsNoTracking().Where(x => x.RecordId == id && x.Kind == kind && x.RecordRevision == pinned).ToArrayAsync(ct);
                var authors = await db.DailyOperationRevisions.AsNoTracking().Where(x => x.RecordId == id && x.Kind == kind && x.Revision <= pinned).Select(x => x.ActorId).Distinct().ToArrayAsync(ct);
                var cancelled = await db.CancelledIds(kind).AnyAsync(x => x == id, ct);
                return Build(o.VesselId, null, null, current, events.Length == 0 && !cancelled, authors, null, events.OrderBy(e => e.Sequence).FirstOrDefault() is { } e1 ? One("DECISION", e1.Decision, e1.ActorId, e1.SavedAt) : [],
                    $"/app/{(kind == "Deck" ? "deck" : "engine")}-daily-log/{o.VesselId}?id={id}");
            }
            case "MAINTENANCE_POSTPONEMENT":
            {
                if (await db.MaintenancePostponements.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } p) return null;
                return Build(p.VesselId, null, null, "1", p.State == MaintenancePostponementPolicy.Requested, [p.RequestedBy], new() { ["criticality"] = Known(p.Criticality), ["extension_days"] = Number(p.ExtensionDays) },
                    p.DecidedBy is { } by ? One("DECISION", p.State, by, p.DecidedAt!.Value) : [], $"/app/maintenance-plan/{p.VesselId}?id={p.PlanId}");
            }
            case "SERVICE_REPORT":
            {
                if (await db.ServiceReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r.State == ServiceReportPolicy.Submitted ? Number(r.Revision) : None; var pinned = Parse(cycle ?? current); var d = await db.ServiceReportVerifications.AsNoTracking().SingleOrDefaultAsync(x => x.ReportId == id && x.Revision == pinned, ct);
                return Build(r.VesselId, null, r.ReportNo, current, r.State == ServiceReportPolicy.Submitted, With(Ids(r.AuthorsJson), r.SubmittedBy), null, d == null ? [] : One("DECISION", d.Decision, d.ActorId, d.DecidedAt), $"/app/service-engineer-report/{r.VesselId}?id={id}");
            }
            case "DEFECT_CLOSURE":
            {
                if (await db.DefectLifecycles.AsNoTracking().SingleOrDefaultAsync(x => x.DefectId == id, ct) is not { } head) return null;
                // The last corrective action opens the closing steps. A new action starts them again.
                var rows = await db.DefectLifecycleRecords.AsNoTracking().Where(x => x.DefectId == id && (x.Kind == "ACTION" || x.Kind == "VERIFY" || x.Kind == "EFFECTIVENESS" || x.Kind == "CLOSE")).OrderBy(x => x.Sequence).ToArrayAsync(ct);
                var action = rows.LastOrDefault(r => r.Kind == "ACTION"); var current = action == null ? None : Number(action.Sequence); var pinned = Parse(cycle ?? current); var end = rows.FirstOrDefault(r => r.Kind == "ACTION" && r.Sequence > pinned)?.Sequence ?? long.MaxValue;
                var after = rows.Where(r => r.Sequence > pinned && r.Sequence < end && r.Kind != "ACTION").ToArray(); var failed = after.Any(r => r.Kind == "VERIFY" && r.Outcome != "VERIFIED" || r.Kind == "EFFECTIVENESS" && r.Outcome != "EFFECTIVE");
                return Build(head.VesselId, null, null, current, head.Stage != DefectLifecyclePolicy.Closed && !failed, [.. rows.Where(r => r.Kind == "ACTION").Select(r => r.ActorId).Distinct()], null,
                    [.. after.Where(r => r.Kind != "VERIFY" || r.Outcome == "VERIFIED").SelectMany(r => One(r.Kind, r.Kind == "CLOSE" ? "CLOSE" : r.Outcome ?? "", r.ActorId, r.RecordedAt))], $"/app/defects/{head.VesselId}?id={id}");
            }
            case "CERTIFICATE_RENEWAL":
            {
                var rows = await db.CertificateRenewalRevisions.AsNoTracking().Where(x => x.RenewalId == id).OrderBy(x => x.Revision).Select(x => new { x.Revision, x.VesselId, x.State, x.Transition, x.ActorId, x.SavedAt }).ToArrayAsync(ct); if (rows.Length == 0) return null;
                var last = rows[^1]; var issued = rows.LastOrDefault(r => r.Transition == "RECORD_ISSUED_CANDIDATE"); var current = issued == null ? None : Number(issued.Revision); var pinned = Parse(cycle ?? current);
                return Build(last.VesselId, null, null, current, last.State is CertificateRenewalWorkflow.IssuedUnverified or CertificateRenewalWorkflow.Verified, [.. rows.Where(r => r.Transition is not ("VERIFY" or "COMPLETE")).Select(r => r.ActorId).Distinct()], null,
                    [.. rows.Where(r => r.Revision > pinned && r.Transition is "VERIFY" or "COMPLETE").SelectMany(r => One(r.Transition!, r.Transition!, r.ActorId, r.SavedAt))], $"/app/renewal-workflow/{last.VesselId}?id={id}");
            }
            case "CYBER_CONTROL":
            {
                if (await db.CyberControls.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r.State == CyberControlPolicy.InReview ? Number(r.Revision) : None; var pinned = Parse(cycle ?? current); var rows = await db.CyberRevisions.AsNoTracking().Where(x => x.Kind == CyberControlPolicy.Kind && x.RecordId == id).OrderBy(x => x.Revision).ToArrayAsync(ct);
                var text = rows.SingleOrDefault(x => x.Revision == pinned) is { } at ? Read<CyberControlContent>(at.ContentJson, RiskCommands.Json) : null; var d = rows.SingleOrDefault(x => x.Revision == pinned + 1 && CyberControlPolicy.Decisions.Contains(x.Action));
                return Build(r.VesselId, null, r.Code, current, r.State == CyberControlPolicy.InReview, [.. rows.Where(x => !CyberControlPolicy.Decisions.Contains(x.Action)).Select(x => x.ActorId).Distinct()],
                    new() { ["likelihood"] = Known(text?.Likelihood), ["exposure"] = Known(text?.Exposure), ["safety_impact"] = Known(text?.SafetyImpact) }, d == null ? [] : One("DECISION", d.Action, d.ActorId, d.SavedAt), $"/app/cyber-control?vessel={r.VesselId}&id={id}");
            }
            case "PARAMETER_CHANGE":
            {
                if (await db.ParameterRoots.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } root) return null;
                var current = root.PendingRevisionId?.ToString("D") ?? None; var pinned = Guid.TryParse(cycle ?? current, out var g) ? g : Guid.Empty; var r = await db.ParameterRevisions.AsNoTracking().SingleOrDefaultAsync(x => x.RootId == id && x.Id == pinned, ct);
                var d = await db.ParameterDecisions.AsNoTracking().SingleOrDefaultAsync(x => x.RootId == id && x.RevisionId == pinned, ct);
                return Build(null, null, root.Key, current, root.PendingRevisionId != null, r == null ? [] : [r.AuthorId], null, d == null ? [] : One("DECISION", d.Outcome, d.DeciderId, d.DecidedAt), "/app/tenant-configuration");
            }
            case "CONNECTOR_DEFINITION" or "MAPPING_DEFINITION":
            {
                var kind = code == "CONNECTOR_DEFINITION" ? IntegrationPolicy.Connector : IntegrationPolicy.Mapping; if (await db.IntegrationDefinitions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.Kind == kind, ct) is not { } r) return null;
                var current = r.State == IntegrationPolicy.InReview ? Number(r.Revision) : None; var pinned = Parse(cycle ?? current); var d = await db.IntegrationDefinitionDecisions.AsNoTracking().SingleOrDefaultAsync(x => x.DefinitionId == id && x.Revision == pinned, ct);
                var connector = kind == IntegrationPolicy.Connector ? Read<ConnectorContent>(r.ContentJson) : null; var mapping = kind == IntegrationPolicy.Mapping ? Read<MappingContent>(r.ContentJson) : null;
                return Build(null, r.CompanyId, r.Code, current, r.State == IntegrationPolicy.InReview, With(Ids(r.AuthorsJson), r.SubmittedBy), kind == IntegrationPolicy.Connector ? new() { ["criticality"] = Known(connector?.Criticality), ["direction"] = Known(connector?.Direction) } : new() { ["target_schema"] = Known(mapping?.TargetSchema) },
                    d == null ? [] : One("DECISION", d.Decision, d.ActorId, d.DecidedAt), $"/app/{(kind == IntegrationPolicy.Connector ? "connector-catalog" : "integration-mapping")}?id={id}");
            }
            default: return await People(db, code, id, cycle, Build, ct);
        }
    }

    // People records: the module writes one state change per decision. A change by the person who wrote or submitted the record is a withdrawal.
    private static async Task<WorkflowSource?> People(PoseidonDbContext db, string code, Guid id, string? cycle,
        Func<Guid?, Guid?, string?, string, bool, Guid[], Dictionary<string, string?>?, WorkflowStepResult[], string, WorkflowSource> build, CancellationToken ct)
    {
        const string href = "/app/people-workspace";
        async Task<HrStateChange[]> Changes(string kind) => await db.HrStateChanges.AsNoTracking().Where(x => x.SubjectKind == kind && x.SubjectId == id).OrderBy(x => x.RecordedAt).ToArrayAsync(ct);
        WorkflowStepResult[] Results(HrStateChange[] changes, string from, long since, Guid[] authors, Func<HrStateChange, (string Step, string? Outcome)> map)
        {
            var found = changes.FirstOrDefault(x => x.FromState == from && x.RecordedAt.UtcTicks > since && Guid.TryParse(x.ActorId, out var by) && !authors.Contains(by)); if (found == null || since < 0) return [];
            var (step, outcome) = map(found); return outcome == null ? [] : [new(step, outcome, Guid.Parse(found.ActorId), found.RecordedAt)];
        }
        switch (code)
        {
            case "LEAVE_REQUEST":
            {
                if (await db.HrLeaveRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r.State == "Submitted" ? Ticks(r.SubmittedAt) : None; var authors = Ids([.. r.Authors, r.CreatedBy, r.PreparedBy, r.SubmittedBy]);
                return build(null, r.LegalEntityId, null, current, r.State == "Submitted", authors, new() { ["declared_minutes"] = r.DeclaredMinutes is { } m ? Number(m) : null },
                    Results(await Changes("LeaveRequest"), "Submitted", Parse(cycle ?? current), authors, x => ("DECISION", x.ToState switch { "Approved" => WorkflowCatalog.Approve, "Rejected" => WorkflowCatalog.Reject, _ => null })), href);
            }
            case "LEAVE_CANCELLATION":
            {
                if (await db.HrLeaveRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var changes = await Changes("LeaveRequest"); var asked = changes.LastOrDefault(x => x.ToState == "CancelRequested"); var current = r.State == "CancelRequested" ? Ticks(asked?.RecordedAt) : None; var since = Parse(cycle ?? current);
                var authors = Ids(r.CancelRequestedBy, changes.FirstOrDefault(x => x.ToState == "CancelRequested" && x.RecordedAt.UtcTicks == since)?.ActorId);
                return build(null, r.LegalEntityId, null, current, r.State == "CancelRequested", authors, null,
                    Results(changes, "CancelRequested", since, authors, x => ("DECISION", x.ToState switch { "Cancelled" => WorkflowCatalog.Approve, "Approved" => WorkflowCatalog.Reject, _ => null })), href);
            }
            case "EMPLOYMENT_CONTRACT":
            {
                if (await db.HrContracts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r.State == "InReview" ? Ticks(r.SubmittedAt) : None; var authors = Ids([.. r.Authors, r.CreatedBy, r.SubmittedBy]);
                var evidence = r.EvidenceState is "Verified" or "Rejected" && Guid.TryParse(r.EvidenceDecidedBy, out var checker) ? new[] { new WorkflowStepResult("EVIDENCE", r.EvidenceState == "Verified" ? WorkflowCatalog.Approve : WorkflowCatalog.Return, checker, r.EvidenceDecidedAt!.Value) } : [];
                return build(null, r.LegalEntityId, r.Code, current, r.State == "InReview", authors, null,
                    [.. evidence, .. Results(await Changes("Contract"), "InReview", Parse(cycle ?? current), authors, x => ("DECISION", x.ToState switch { "Draft" => WorkflowCatalog.Return, "Cancelled" => WorkflowCatalog.Reject, _ => WorkflowCatalog.Approve }))], href);
            }
            case "EMPLOYMENT_TRANSFER":
            {
                if (await db.HrTransfers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var open = r.State is "InReview" or "PartlyApproved"; var current = open ? Ticks(r.SubmittedAt) : None; var since = Parse(cycle ?? current); var authors = Ids([.. r.Authors, r.CreatedBy, r.SubmittedBy]); var results = new List<WorkflowStepResult>();
                var same = r.SubmittedAt is { } s && s.UtcTicks == since;
                if (same && Guid.TryParse(r.SourceApprovedBy, out var source)) results.Add(new("SOURCE_SIDE", WorkflowCatalog.Approve, source, r.SourceApprovedAt!.Value));
                if (same && Guid.TryParse(r.TargetApprovedBy, out var target)) results.Add(new("TARGET_SIDE", WorkflowCatalog.Approve, target, r.TargetApprovedAt!.Value));
                // A refusal ends both sides, so it counts for a side that has not signed.
                var refused = since < 0 ? null : (await Changes("Transfer")).FirstOrDefault(x => x.RecordedAt.UtcTicks > since && x.FromState is "InReview" or "PartlyApproved" && x.ToState is "Draft" or "Cancelled");
                if (refused != null && refused.RecordedAt.UtcTicks > since && Guid.TryParse(refused.ActorId, out var by) && !authors.Contains(by))
                    results.Add(new(results.Any(x => x.Step == "SOURCE_SIDE") ? "TARGET_SIDE" : "SOURCE_SIDE", refused.ToState == "Draft" ? WorkflowCatalog.Return : WorkflowCatalog.Reject, by, refused.RecordedAt));
                return build(null, r.SourceLegalEntityId, null, current, open, authors, null, [.. results], href);
            }
            case "EMPLOYMENT_EXIT":
            {
                if (await db.HrExitPlans.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r.State == "InReview" ? Ticks(r.SubmittedAt) : None; var authors = Ids([.. r.Authors, r.CreatedBy, r.SubmittedBy]);
                return build(null, r.LegalEntityId, null, current, r.State == "InReview", authors, null,
                    Results(await Changes("ExitPlan"), "InReview", Parse(cycle ?? current), authors, x => ("DECISION", x.ToState switch { "Approved" => WorkflowCatalog.Approve, "Draft" => WorkflowCatalog.Return, "Cancelled" => WorkflowCatalog.Reject, _ => null })), href);
            }
            case "SHIFT_ROSTER":
            {
                if (await db.HrShiftRosters.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is not { } r) return null;
                var current = r.State == "InReview" ? Ticks(r.SubmittedAt) : None; var authors = Ids([.. r.Authors, r.CreatedBy, r.SubmittedBy]);
                return build(null, r.LegalEntityId, null, current, r.State == "InReview", authors, null,
                    Results(await Changes("ShiftRoster"), "InReview", Parse(cycle ?? current), authors, x => ("DECISION", x.ToState switch { "Published" => WorkflowCatalog.Approve, "Draft" => WorkflowCatalog.Return, _ => null })), href);
            }
            default: return null;
        }
    }

    // Records that wait for a decision now, oldest first, inside the reader's vessels. The caller has already checked CanReadSubject.
    internal static IQueryable<WorkflowCandidate> Candidates(PoseidonDbContext db, TrustedActor a, string code)
    {
        var scope = a.Scope(db.Vessels.AsNoTracking());
        return code switch
        {
            "RISK_ASSESSMENT" => db.RiskAssessments.Where(r => r.State == RiskPolicy.InReview && scope.Any(v => v.Id == r.VesselId)).Select(r => new WorkflowCandidate { Id = r.Id, VesselId = r.VesselId, Reference = r.AssessmentNo, At = r.SavedAt }),
            "RISK_TEMPLATE" => db.RiskTemplateRevisions.Where(r => r.Status == RiskPolicy.InReview).Join(db.RiskTemplates, r => r.TemplateId, t => t.Id, (r, t) => new WorkflowCandidate { Id = t.Id, Reference = t.TemplateCode, At = r.SavedAt }),
            "MANAGEMENT_OF_CHANGE" => db.MocRecords.Where(r => r.State == MocPolicy.InReview && scope.Any(v => v.Id == r.VesselId)).Select(r => new WorkflowCandidate { Id = r.Id, VesselId = r.VesselId, Reference = r.MocNo, At = r.SavedAt }),
            "TOWAGE_PLAN" => db.TowagePlans.Where(r => r.State == TowagePlanPolicy.InReview && scope.Any(v => v.Id == r.VesselId)).Select(r => new WorkflowCandidate { Id = r.Id, VesselId = r.VesselId, Reference = db.TugJobs.Where(j => j.Id == r.JobId).Select(j => j.JobNumber).FirstOrDefault(), At = r.SavedAt }),
            "TUG_DAILY_LOG" => db.TugDailyLogs.Where(r => r.State == TugDailyLogPolicy.Submitted && scope.Any(v => v.Id == r.VesselId)).Select(r => new WorkflowCandidate { Id = r.Id, VesselId = r.VesselId, At = r.SavedAt }),
            "DECK_LOG" or "ENGINE_LOG" => Logs(code == "DECK_LOG" ? "Deck" : "Engine"),
            "MAINTENANCE_POSTPONEMENT" => db.MaintenancePostponements.Where(r => r.State == MaintenancePostponementPolicy.Requested && scope.Any(v => v.Id == r.VesselId)).Select(r => new WorkflowCandidate { Id = r.Id, VesselId = r.VesselId, At = r.RequestedAt }),
            "SERVICE_REPORT" => db.ServiceReports.Where(r => r.State == ServiceReportPolicy.Submitted && scope.Any(v => v.Id == r.VesselId)).Select(r => new WorkflowCandidate { Id = r.Id, VesselId = r.VesselId, Reference = r.ReportNo, At = r.SavedAt }),
            "DEFECT_CLOSURE" => db.DefectLifecycles.Where(r => r.Stage != DefectLifecyclePolicy.Closed && scope.Any(v => v.Id == r.VesselId) && db.DefectLifecycleRecords.Any(x => x.DefectId == r.DefectId && x.Kind == "ACTION")).Select(r => new WorkflowCandidate { Id = r.DefectId, VesselId = r.VesselId, At = r.SavedAt }),
            "CERTIFICATE_RENEWAL" => db.CertificateRenewalRevisions.Where(r => (r.State == CertificateRenewalWorkflow.IssuedUnverified || r.State == CertificateRenewalWorkflow.Verified) && scope.Any(v => v.Id == r.VesselId) && db.CertificateRenewals.Any(x => x.Id == r.RenewalId && x.Revision == r.Revision))
                .Select(r => new WorkflowCandidate { Id = r.RenewalId, VesselId = r.VesselId, At = r.SavedAt }),
            "CYBER_CONTROL" => db.CyberControls.Where(r => r.State == CyberControlPolicy.InReview && scope.Any(v => v.Id == r.VesselId)).Select(r => new WorkflowCandidate { Id = r.Id, VesselId = r.VesselId, Reference = r.Code, At = r.SavedAt }),
            "LEAVE_REQUEST" => db.HrLeaveRequests.Where(r => r.State == "Submitted").Select(r => new WorkflowCandidate { Id = r.Id, At = r.SubmittedAt }),
            "LEAVE_CANCELLATION" => db.HrLeaveRequests.Where(r => r.State == "CancelRequested").Select(r => new WorkflowCandidate { Id = r.Id, At = r.SubmittedAt }),
            "EMPLOYMENT_CONTRACT" => db.HrContracts.Where(r => r.State == "InReview").Select(r => new WorkflowCandidate { Id = r.Id, Reference = r.Code, At = r.SubmittedAt }),
            "EMPLOYMENT_TRANSFER" => db.HrTransfers.Where(r => r.State == "InReview" || r.State == "PartlyApproved").Select(r => new WorkflowCandidate { Id = r.Id, At = r.SubmittedAt }),
            "EMPLOYMENT_EXIT" => db.HrExitPlans.Where(r => r.State == "InReview").Select(r => new WorkflowCandidate { Id = r.Id, At = r.SubmittedAt }),
            "SHIFT_ROSTER" => db.HrShiftRosters.Where(r => r.State == "InReview").Select(r => new WorkflowCandidate { Id = r.Id, At = r.SubmittedAt }),
            "PARAMETER_CHANGE" => db.ParameterRoots.Where(r => r.PendingRevisionId != null).Join(db.ParameterRevisions, r => r.PendingRevisionId, v => (Guid?)v.Id, (r, v) => new WorkflowCandidate { Id = r.Id, Reference = r.Key, At = v.AuthoredAt }),
            "CONNECTOR_DEFINITION" or "MAPPING_DEFINITION" => IntegrationDefinitionEndpoints.Visible(db, a, code == "CONNECTOR_DEFINITION" ? IntegrationPolicy.Connector : IntegrationPolicy.Mapping).Where(d => d.State == IntegrationPolicy.InReview)
                .Select(d => new WorkflowCandidate { Id = d.Id, Reference = d.Code, At = d.SavedAt }),
            _ => throw new ArgumentOutOfRangeException(nameof(code))
        };
        IQueryable<WorkflowCandidate> Logs(string kind) => db.DailyOperations.Kept(db).Where(o => o.Kind == kind && scope.Any(v => v.Id == o.VesselId) && !db.DailyReviewEvents.Any(e => e.RecordId == o.Id && e.Kind == o.Kind && e.RecordRevision == o.Revision))
            .Select(o => new WorkflowCandidate { Id = o.Id, VesselId = o.VesselId, At = o.SavedAt });
    }
}
