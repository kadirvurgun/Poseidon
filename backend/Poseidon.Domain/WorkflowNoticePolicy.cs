namespace Poseidon.Domain;

// UAT4-NOTIFY: in-app notices for the people who prepared a record and for the person a decision task is assigned to
// (58.01 Rev3 PL-033 notification intent, PL-034 audience re-check, PL-037 read is not approval, PL-042 IN_APP is a database
// insert, PL-045 mark-read by the recipient only, PL-S08 own inbox, masked when the source is no longer readable).
// A notice carries the record kind, id, state and in-app link only: no reason text, no actor name, no content copy (PL-033
// "gerekli alanlar dışında payload kopyalanmaz"). It never approves, acknowledges or completes anything.
public static class WorkflowNoticePolicy
{
    public const string SourceVersion = "58.01-Rev3:PL-033,PL-034,PL-037,PL-042,PL-045,PL-046,PL-S08;54.03-Rev4:s8";
    public const string Returned = "RECORD_RETURNED", Approved = "RECORD_APPROVED", Rejected = "RECORD_REJECTED", Assigned = "TASK_ASSIGNED";
    public static readonly string[] Topics = [Returned, Approved, Rejected, Assigned, .. DueNoticePolicy.Topics, .. RemoteOperationPolicy.Topics];

    public const string TenantDefinition = "TENANT_DEFINITION", WorkflowDefinition = "WORKFLOW_DEFINITION", WorkflowSetting = "WORKFLOW_SETTING",
        RiskMethod = "RISK_METHOD", RiskTemplate = "RISK_TEMPLATE", RiskAssessment = "RISK_ASSESSMENT", RewardDefinition = "REWARD_DEFINITION",
        RewardReview = "REWARD_REVIEW", RewardAppeal = "REWARD_APPEAL", WorkPermit = "WORK_PERMIT", SafetyEvent = "SAFETY_EVENT",
        SafetyInvestigation = "SAFETY_INVESTIGATION", Moc = "MOC", IntegrationDefinition = "INTEGRATION_DEFINITION",
        HrLeaveRequest = "HR_LEAVE_REQUEST", HrContract = "HR_CONTRACT", HrPlacement = "HR_PLACEMENT", HrExitPlan = "HR_EXIT_PLAN",
        HrTransfer = "HR_TRANSFER", HrShiftRoster = "HR_SHIFT_ROSTER", WorkflowTask = "WORKFLOW_TASK";
    public static readonly string[] Kinds = [TenantDefinition, WorkflowDefinition, WorkflowSetting, RiskMethod, RiskTemplate, RiskAssessment,
        RewardDefinition, RewardReview, RewardAppeal, WorkPermit, SafetyEvent, SafetyInvestigation, Moc, IntegrationDefinition,
        HrLeaveRequest, HrContract, HrPlacement, HrExitPlan, HrTransfer, HrShiftRoster, WorkflowTask,
        // NP-03: records with a due date; a temporary change uses MOC.
        DueNoticePolicy.VesselCertificate, DueNoticePolicy.CrewCertificate, DueNoticePolicy.Drill, DueNoticePolicy.TrainingItem,
        // RAD-008-S2: an intervention of the remote operation queue that is overdue or passed on.
        RemoteOperationPolicy.InterventionKind];

    public const int PageSize = 25, MaxOffset = 100000, MaxRoute = 300, MaxState = 32, MaxKey = 256;

    // A decision rule of one record family: the states a record waits in for an independent decision and the topic each
    // following state means for its preparers. A state change that does not start in a waiting state tells nobody.
    public sealed record Rule(string Kind, string[] WaitingStates, IReadOnlyDictionary<string, string> Outcomes);

    private static Rule Upper(string kind, params string[] waiting) => new(kind, waiting, new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["RETURNED"] = Returned, ["DRAFT"] = Returned, ["REJECTED"] = Rejected, ["APPROVED"] = Approved, ["ISSUED"] = Approved, ["PUBLISHED"] = Approved
    });
    // HR keeps its states in Pascal case; a return puts the record back to Draft, a rejection cancels it.
    private static Rule Hr(string kind, params string[] waiting) => new(kind, waiting, new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Draft"] = Returned, ["Returned"] = Returned, ["Approved"] = Approved, ["Active"] = Approved, ["Published"] = Approved,
        ["Rejected"] = Rejected, ["Cancelled"] = Rejected
    });

    public static readonly IReadOnlyDictionary<string, Rule> Rules = new Dictionary<string, Rule>(StringComparer.Ordinal)
    {
        // Code lists and added fields have no separate submission: the draft waits for an approver to publish or withdraw it.
        [TenantDefinition] = new(TenantDefinition, ["DRAFT"], new Dictionary<string, string>(StringComparer.Ordinal) { ["PUBLISHED"] = Approved, ["WITHDRAWN"] = Rejected }),
        [RiskMethod] = new(RiskMethod, ["DRAFT"], new Dictionary<string, string>(StringComparer.Ordinal) { ["PUBLISHED"] = Approved }),
        [WorkflowDefinition] = Upper(WorkflowDefinition, "IN_REVIEW"),
        [WorkflowSetting] = Upper(WorkflowSetting, "IN_REVIEW"),
        [RiskTemplate] = Upper(RiskTemplate, "IN_REVIEW"),
        [RiskAssessment] = Upper(RiskAssessment, "IN_REVIEW"),
        [RewardDefinition] = Upper(RewardDefinition, "IN_REVIEW"),
        [WorkPermit] = Upper(WorkPermit, "SUBMITTED"),
        [SafetyInvestigation] = Upper(SafetyInvestigation, "SUBMITTED"),
        [Moc] = Upper(Moc, "IN_REVIEW"),
        [IntegrationDefinition] = Upper(IntegrationDefinition, "IN_REVIEW"),
        // A safety report is only returned to its named reporter; triage is no approval of the report and tells nobody.
        [SafetyEvent] = new(SafetyEvent, ["SUBMITTED"], new Dictionary<string, string>(StringComparer.Ordinal) { ["RETURNED"] = Returned }),
        // Leave: only the decision on a submitted request. A withdrawal or the cancellation steps are not a decision on the request.
        [HrLeaveRequest] = new(HrLeaveRequest, ["Submitted"], new Dictionary<string, string>(StringComparer.Ordinal) { ["Approved"] = Approved, ["Rejected"] = Rejected }),
        [HrContract] = Hr(HrContract, "InReview"),
        [HrPlacement] = Hr(HrPlacement, "InReview"),
        [HrExitPlan] = Hr(HrExitPlan, "InReview"),
        // A transfer needs both sides; the first side alone (PartlyApproved) tells nobody yet.
        [HrTransfer] = Hr(HrTransfer, "InReview", "PartlyApproved"),
        [HrShiftRoster] = Hr(HrShiftRoster, "InReview"),
    };

    // Topic for the preparers of one state change. Null: nobody is told. A preparer who moves their own record (withdraw,
    // resubmit) tells nobody; an independent decision is never taken by a preparer (four-eyes), so this loses no decision.
    public static string? Outcome(Rule rule, string? before, string? after, bool actorPrepared) =>
        before == null || after == null || before == after || actorPrepared || !rule.WaitingStates.Contains(before, StringComparer.Ordinal)
            ? null : rule.Outcomes.GetValueOrDefault(after);

    // Recipients are resolved on the server from the record itself, never from the request; the acting person is never told.
    public static Guid[] Recipients(IEnumerable<Guid> candidates, Guid? actor) =>
        candidates.Where(x => x != Guid.Empty && x != actor).Distinct().Order().ToArray();

    // Same state change of the same record for the same person: one notice. Occurrence binds the record revision and the row
    // version it changed from, so a later return of the same record is a new notice and a replayed save is not.
    public static string DedupeKey(string topic, string kind, Guid record, string occurrence, Guid recipient)
    {
        var key = $"{topic}:{kind}:{record:N}:{occurrence}:{recipient:N}";
        return key.Length <= MaxKey ? key : throw new ArgumentOutOfRangeException(nameof(occurrence));
    }

    // In-app links only: one leading "/app/" path, no scheme, host, protocol-relative or backslash form.
    public static bool SafeRoute(string? route) => route != null && route.Length <= MaxRoute && route.StartsWith("/app/", StringComparison.Ordinal) &&
        !route.StartsWith("//", StringComparison.Ordinal) && !route.Contains('\\') && !route.Contains("://", StringComparison.Ordinal) && route.All(c => c > ' ' && c < 127);
}
