namespace Poseidon.Domain;

// RAD-003-B (docs/requirements/po-rad-20261210.md RAD-003; PO source L27-L38 "Yedekten geri dönüş ve felaket kurtarma testleri"): the fleet
// view of restore tests (CYP-006). Every target and the test period come from the approved company list of required controls
// (CYBER_REQUIRED_CONTROLS, CyberReadinessPolicy.List); without that list nothing is computed against an invented period and the vessel
// is NOT_CONFIGURED, never OK. The view reuses CyberReadinessPolicy.Newest and CyberRestorePolicy.Outcome, so a vessel row and the
// readiness result never judge the same test differently.
public static class CyberResiliencePolicy
{
    // Vessel status. Only TARGETS_MET and NO_REQUIRED_SYSTEMS need no review, and neither is a class, flag or safety approval.
    public const string NotConfigured = "NOT_CONFIGURED", Failed = "FAILED", ReviewRequired = "REVIEW_REQUIRED", TargetsMet = "TARGETS_MET", NoRequiredSystems = "NO_REQUIRED_SYSTEMS";
    public static readonly string[] Statuses = [NotConfigured, Failed, ReviewRequired, TargetsMet, NoRequiredSystems];
    // State of one system that needs a restore test: the newest test decides, in this order of severity.
    public const string Fail = "FAILED", Overdue = "OVERDUE", Missing = "MISSING", NotConfirmed = "NOT_CONFIRMED", Unknown = "UNKNOWN", Pass = "PASSING";
    public static readonly string[] AssetStates = [Fail, Overdue, Missing, NotConfirmed, Unknown, Pass];

    public sealed record Asset(Guid Id, string Criticality);
    public sealed record Summary(string Status, int Required, int Passing, int Failed, int Overdue, int Missing, int NotConfirmed, int Unknown, int Unclassified,
        DateTimeOffset? NewestTestAt, DateTimeOffset? NextDueAt)
    {
        public bool ReviewRequired => Status is not (TargetsMet or NoRequiredSystems);
    }

    // A system needs a restore test while it is in service and its criticality is one the approved list names.
    public static bool Required(Asset a, CyberReadinessPolicy.List list) => list.Criticalities.Contains(a.Criticality);

    // The date the next test of a system is due: the period of the approved list after the completion of its newest test.
    public static DateTimeOffset Due(CyberReadinessPolicy.Test newest, CyberReadinessPolicy.List list) => newest.Content.CompletedAt.AddMonths(list.Targets.MaxAgeMonths);

    // The state of one required system. A known failure stays a failure; an old test is overdue before anything else is said about it;
    // a test nobody checked yet (or one sent back) is not confirmed; a checked test without known data loss, complete coverage or a
    // passed integrity check stays unknown. Only a checked test inside every target and the period passes.
    public static string AssetState(CyberReadinessPolicy.Test? newest, CyberReadinessPolicy.List list, DateTimeOffset now)
    {
        if (newest == null) return Missing;
        var outcome = CyberRestorePolicy.Outcome(newest.State, newest.Content, list.Targets, now);
        if (outcome == CyberRestorePolicy.Fail) return Fail;
        if (Due(newest, list) < now) return Overdue;
        if (outcome == CyberRestorePolicy.Pass) return Pass;
        return newest.State != CyberRestorePolicy.Verified ? NotConfirmed : Unknown;
    }

    // assets: the systems of one vessel in service (state DECLARED). tests: every restore test of the vessel (all states).
    public static Summary Assess(IReadOnlyCollection<Asset> assets, IReadOnlyCollection<CyberReadinessPolicy.Test> tests, CyberReadinessPolicy.List? list, DateTimeOffset now)
    {
        var newestAt = tests.Count == 0 ? (DateTimeOffset?)null : tests.Max(t => t.Content.CompletedAt);
        // A system whose criticality nobody chose may or may not need a test; it is never silently left out.
        var unclassified = assets.Count(a => a.Criticality == CyberAssetPolicy.Unknown && (list == null || !list.Criticalities.Contains(a.Criticality)));
        if (list == null) return new(NotConfigured, 0, 0, 0, 0, 0, 0, 0, unclassified, newestAt, null);
        var states = new List<string>(); DateTimeOffset? next = null;
        foreach (var asset in assets.Where(a => Required(a, list)))
        {
            var newest = CyberReadinessPolicy.Newest([.. tests.Where(t => t.AssetId == asset.Id)]);
            states.Add(AssetState(newest, list, now));
            if (newest != null && (next == null || Due(newest, list) < next)) next = Due(newest, list);
        }
        int Count(string s) => states.Count(x => x == s);
        var status = Count(Fail) > 0 ? Failed
            : assets.Count == 0 || unclassified > 0 || states.Any(s => s != Pass) ? ReviewRequired
            : states.Count == 0 ? NoRequiredSystems : TargetsMet;
        return new(status, states.Count, Count(Pass), Count(Fail), Count(Overdue), Count(Missing), Count(NotConfirmed), Count(Unknown), unclassified, newestAt, next);
    }
}
