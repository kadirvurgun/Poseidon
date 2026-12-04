using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// SCREENS-CYBER: pure rules of the cyber records (63.06 Rev3, CYP-001..012). Every value is a declaration of a named account.
// Nothing here scans, isolates, changes or releases a system, and no rule can say that a vessel is ready or secure.

public sealed record CyberAssetContent(string Code, string Name, string? Function, string? ItOt, string Criticality, string? ZoneName, string? ResponsibleRole, Guid? EquipmentId, string? Notes);

public sealed record CyberControlContent(string Code, string Title, string? Scope, string? ResponsibleRole, string? ProcedureRef, string BackupRequired,
    string? ThreatCategory, string? ThreatStatement, string Likelihood, string Exposure, string SafetyImpact, string? Consequence, string ProposedRestriction,
    string ImplementationState, string? Observation, DateTimeOffset? ObservedAt, string? Notes, Guid[] AssetIds, Guid[] EvidenceIds);

public sealed record CyberIncidentContent(string Summary, string InitialObservation, string TimePrecision, DateTimeOffset? ObservedAt, string? UncertaintyReason, string? ThreatCategory, string? Notes,
    Guid[] AssetIds, Guid[] EvidenceIds);

// The exact evidence revision a saved version points to.
public sealed record CyberEvidencePin(Guid Id, long Revision);

// CYP-002 and CYP-003: no secret, network address or exploit text is stored. Only the refusal code leaves this check, never the text.
// It recognises obvious forms only; it is not a data loss prevention product and does not prove that a text is harmless.
public static partial class CyberTextPolicy
{
    public const string Secret = "secret_material_not_allowed", Network = "network_detail_not_allowed", Exploit = "exploit_detail_not_allowed";

    public static string? Refusal(params IEnumerable<string?> texts)
    {
        foreach (var text in texts) {
            if (string.IsNullOrEmpty(text)) continue;
            if (SecretForm().IsMatch(text) || TokenForm().IsMatch(text)) return Secret;
            if (NetworkForm().IsMatch(text)) return Network;
            if (ExploitForm().IsMatch(text)) return Exploit;
        }
        return null;
    }

    [GeneratedRegex(@"(?:\b(?:passwords?|passwd|pwd|passphrase|pin ?code|api[ _-]?key|access[ _-]?key|client[ _-]?secret|secret|token)\b|\b(?:parola|şifre|sifre|gizli anahtar)(?:sı|si|mız|miz)?\b)\s*(?:[:=]|is\b|->)\s*\S|\bbearer\s+\S{12,}|://[^/\s:@]+:[^/\s@]+@",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex SecretForm();
    [GeneratedRegex(@"-----BEGIN [A-Z ]*(?:PRIVATE KEY|CERTIFICATE)-----|\b(?:AKIA|ASIA)[A-Z0-9]{16}\b|\bgh[pousr]_[A-Za-z0-9]{20,}|\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}", RegexOptions.CultureInvariant, 250)]
    private static partial Regex TokenForm();
    // IPv4 with an optional prefix, IPv6, MAC and "tcp/502". A clock time has only two colons and stays allowed.
    [GeneratedRegex(@"(?<![\d.])(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?:/\d{1,2})?(?![\d.]*\d)|\b(?:[0-9a-f]{1,4}:){3,7}[0-9a-f]{1,4}\b|\b[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*::(?:[0-9a-f]{1,4})?|\b(?:[0-9a-f]{2}-){5}[0-9a-f]{2}\b|\b(?:tcp|udp)\s*[:/ ]\s*\d{1,5}\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex NetworkForm();
    [GeneratedRegex(@"exploit-db\.com|\bmetasploit\b|\bmsfconsole\b|\bmeterpreter\b|<script\b|\bshellcode\b|\b(?:exploit|payload|proof of concept|poc)\s*(?:code|kodu)?\s*[:=]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 250)]
    private static partial Regex ExploitForm();
}

// CYP-004. One declared system of a vessel or of a company. Serial number and service status stay with the equipment record.
public static class CyberAssetPolicy
{
    public const string Kind = "ASSET", ReadPermission = "cyber.asset.read", WritePermission = "cyber.asset.write";
    public const string Declared = "DECLARED", Retired = "RETIRED";
    public static readonly string[] States = [Declared, Retired];
    public const string Save = "SAVE", Retire = "RETIRE", Restore = "RESTORE";
    public static readonly string[] Actions = [Retire, Restore];
    // Chosen by a person, never derived from the equipment. Not chosen stays null.
    public const string It = "IT", Ot = "OT", Integrated = "INTEGRATED";
    public static readonly string[] Classes = [It, Ot, Integrated];
    public const string Unknown = "UNKNOWN";
    public static readonly string[] Criticalities = [Unknown, "LOW", "MEDIUM", "HIGH", "CRITICAL"];

    public static string? Next(string state, string action) => (state, action) switch { (Declared, Retire) => Retired, (Retired, Restore) => Declared, _ => null };
    public static bool Classified(string? itOt, string criticality) => itOt != null && criticality != Unknown;
}

// CYP-005 and CYP-008. A control assessment with linked evidence and one independent review. Publication stays closed: the product
// has no approved requirement set, recovery objective or source fence (CYP-009), so APPROVED means "reviewed" and nothing more.
public static class CyberControlPolicy
{
    public const string Kind = "CONTROL", ReadPermission = "cyber.control.read", WritePermission = "cyber.control.write", ApprovePermission = "cyber.control.approve";
    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Returned = "RETURNED", Approved = "APPROVED", Rejected = "REJECTED", Retired = "RETIRED";
    public static readonly string[] States = [Draft, InReview, Returned, Approved, Rejected, Retired];
    public const string Save = "SAVE", Submit = "SUBMIT", Revise = "REVISE", Retire = "RETIRE", Approve = "APPROVE", Return = "RETURN", Reject = "REJECT";
    public static readonly string[] Actions = [Submit, Revise, Retire], Decisions = [Approve, Return, Reject];
    public const string Unknown = "UNKNOWN", Implemented = "IMPLEMENTED", NotImplemented = "NOT_IMPLEMENTED", Actual = "ACTUAL", NoneIdentified = "NONE_IDENTIFIED", NoRestriction = "NONE", Hold = "HOLD";
    public static readonly string[] ImplementationStates = [Unknown, Implemented, NotImplemented], Likelihoods = [Unknown, "LOW", "MEDIUM", "HIGH"], Exposures = [Unknown, "SUSPECTED", "CONFIRMED"],
        Impacts = [Unknown, NoneIdentified, "POTENTIAL", Actual], Restrictions = [NoRestriction, "MONITOR", Hold], BackupChoices = [Unknown, "YES", "NO"],
        Threats = ["MALWARE", "UNAUTHORIZED_ACCESS", "SUPPLY_CHAIN", "CONFIGURATION", "AVAILABILITY", "DATA_EXPOSURE", "OTHER"];

    public static string? Next(string state, string action) => (state, action) switch {
        (Draft or Returned, Submit) => InReview,
        (InReview, Approve) => Approved,
        (InReview, Return) => Returned,
        (InReview, Reject) => Rejected,
        // Reviewed content is never edited; a new version starts as a draft and needs a new review.
        (Approved or Rejected, Revise) => Draft,
        (Draft or Returned or Approved or Rejected, Retire) => Retired,
        _ => null
    };
    public static bool Editable(string state) => state is Draft or Returned;
    public static bool NeedsReason(string action) => action != Submit;
    public static bool Decision(string action) => Decisions.Contains(action);

    // classes: the IT/OT class of every linked asset (null: not classified).
    public static string[] Missing(CyberControlContent c, IReadOnlyCollection<string?> classes)
    {
        var missing = new List<string>();
        void Need(bool present, string field) { if (!present) missing.Add(field); }
        Need(!string.IsNullOrWhiteSpace(c.Scope), "scope"); Need(!string.IsNullOrWhiteSpace(c.ResponsibleRole), "responsibleRole"); Need(c.AssetIds.Length > 0, "assetIds");
        Need(c.ThreatCategory != null, "threatCategory"); Need(!string.IsNullOrWhiteSpace(c.ThreatStatement), "threatStatement"); Need(!string.IsNullOrWhiteSpace(c.Consequence), "consequence");
        Need(!string.IsNullOrWhiteSpace(c.Observation), "observation"); Need(c.ObservedAt != null, "observedAt");
        // "Implemented" and "no impact identified" are claims and need evidence; "unknown" does not.
        Need(c.EvidenceIds.Length > 0 || c.ImplementationState != Implemented && c.SafetyImpact != NoneIdentified, "evidenceIds");
        // With an unknown safety impact on an OT, integrated or unclassified system the restriction may not be "none".
        Need(c.SafetyImpact != Unknown || c.ProposedRestriction != NoRestriction || classes.All(x => x == CyberAssetPolicy.It), "proposedRestriction");
        return missing.ToArray();
    }
}

// CYP-010..012. The cyber case coordinates; the safety event stays the owner of the narrative, its actions and its own closure.
public static class CyberIncidentPolicy
{
    public const string Kind = "INCIDENT", ReadPermission = "cyber.incident.read", WritePermission = "cyber.incident.write", DecidePermission = "cyber.incident.decide";
    public const string Reported = "REPORTED", Triaged = "TRIAGED", Coordination = "CONTAINMENT_COORDINATION";
    // RECOVERY_REVIEW, MONITORING, CLOSURE_REVIEW and CLOSED need a verified effect, a published runbook, monitoring evidence, a privacy
    // decision and a retention binding. The product has none of these sources, so these states cannot be stored.
    public static readonly string[] States = [Reported, Triaged, Coordination];
    public const string Save = "SAVE", Correct = "CORRECT", Triage = "TRIAGE", NoContainment = "NO_CONTAINMENT", Close = "REQUEST_CLOSURE", Propose = "PROPOSE_CONTAINMENT";
    public static readonly string[] Decisions = [Triage, NoContainment, Close];
    public const string Exact = "EXACT", Unknown = "UNKNOWN", Unassessed = "UNASSESSED";
    public static readonly string[] Precisions = [Unknown, Exact], Severities = [Unassessed, "LOW", "MEDIUM", "HIGH", "CRITICAL"], PrivacyImpacts = [Unknown, "POSSIBLE", "CONFIRMED", "NONE_IDENTIFIED"];
    public static readonly string[] ClosureMissing = ["CONTAINMENT_EFFECT_NOT_VERIFIED", "RESTORATION_NOT_VERIFIED", "MONITORING_PLAN_MISSING", "PRIVACY_DECISION_MISSING", "RETENTION_BINDING_MISSING"];

    public static bool Time(string precision, DateTimeOffset? at, string? uncertainty) => precision == Exact ? at != null && uncertainty == null : precision == Unknown && uncertainty is { Length: >= 10 };
    // CYP-010 asks for a published severity policy and none exists: every value except UNASSESSED would be an invented scale.
    public static bool SeverityAvailable(string severity) => severity == Unassessed;
    public static string? Refusal(string decision) => decision switch { NoContainment => "containment_runbook_missing", Close => "closure_sources_missing", _ => null };
}

// CYP-011. A proposal is paper: request, delivery and effect are three separate facts and this product records only the request.
public static class CyberContainmentPolicy
{
    public const string Submitted = "SUBMITTED", Returned = "RETURNED", Rejected = "REJECTED";
    // AUTHORIZED is not a storable value: it needs a published runbook and, for OT, an operational authorization (60.01).
    public static readonly string[] States = [Submitted, Returned, Rejected];
    public const string Authorize = "AUTHORIZE", Return = "RETURN", Reject = "REJECT";
    public static readonly string[] Decisions = [Authorize, Return, Reject];
    public static readonly string[] Targets = ["ACCOUNT_REQUEST", "GRANT_REQUEST", "AI_KILL_REQUEST", "MANUAL_OT_TASK"];
    public static readonly string[] Effects = ["RESTRICT_ACCESS", "REVOKE_ACCESS", "DISABLE_AI_ROUTE", "ISOLATE_MANUALLY", "RESTORE_MANUALLY"];
    public const string NotSent = "NOT_SENT", NotObserved = "NOT_OBSERVED", Blocked = "BLOCKED_ADAPTER";

    public static string? Next(string state, string decision) => (state, decision) switch { (Submitted, Return) => Returned, (Submitted, Reject) => Rejected, _ => null };
    public static string AuthorizationRefusal(string target, string? itOt) => target == "MANUAL_OT_TASK" || itOt != CyberAssetPolicy.It ? "operational_authorization_missing" : "containment_runbook_missing";
}

// CYP-008 and CYP-009. FAIL > UNKNOWN > PASS. PASS needs the authoritative set of required controls, an approved recovery objective, a
// restore test and a source fence. None exists in the product, so the result type has no PASS and there is no percentage.
public static class CyberReadinessPolicy
{
    public const string ReadPermission = "cyber.readiness.read";
    public const string Fail = "FAIL", Unknown = "UNKNOWN";
    public static readonly string[] Results = [Fail, Unknown];
    public static readonly string[] AlwaysMissing = ["REQUIRED_CONTROLS_NOT_DEFINED", "RECOVERY_OBJECTIVE_MISSING", "RESTORE_TEST_MISSING", "ACCESS_REVIEW_MISSING"];

    public sealed record Asset(string? ItOt, string Criticality);
    // Reviewed: the approved version. null: no version of this control was approved yet.
    public sealed record Control(CyberControlContent? Reviewed, bool NewerVersionOpen, bool? EvidenceVerified);
    public sealed record Incident(string State, string SafetyImpact);
    public sealed record Outcome(string Result, string[] Reasons);

    // A null list is a source this reader may not open. It can only make the result less certain, never better.
    public static Outcome Assess(IReadOnlyCollection<Asset>? assets, IReadOnlyCollection<Control>? controls, IReadOnlyCollection<Incident>? incidents)
    {
        var fail = new List<string>(); var unknown = new List<string>();
        void Add(List<string> list, bool when, string code) { if (when) list.Add(code); }
        if (assets == null) unknown.Add("ASSETS_WITHHELD");
        else {
            Add(unknown, assets.Count == 0, "NO_ASSETS_RECORDED");
            Add(unknown, assets.Any(a => !CyberAssetPolicy.Classified(a.ItOt, a.Criticality)), "ASSET_NOT_CLASSIFIED");
        }
        if (controls == null) unknown.Add("CONTROLS_WITHHELD");
        else {
            var reviewed = controls.Where(c => c.Reviewed != null).ToArray();
            Add(fail, reviewed.Any(c => c.Reviewed!.ImplementationState == CyberControlPolicy.NotImplemented), "CONTROL_NOT_IMPLEMENTED");
            Add(fail, reviewed.Any(c => c.Reviewed!.SafetyImpact == CyberControlPolicy.Actual), "CONTROL_SAFETY_IMPACT_ACTUAL");
            Add(unknown, reviewed.Length == 0, "NO_REVIEWED_CONTROL");
            Add(unknown, reviewed.Any(c => c.Reviewed!.ImplementationState == CyberControlPolicy.Unknown), "IMPLEMENTATION_UNKNOWN");
            Add(unknown, controls.Any(c => c.Reviewed == null || c.NewerVersionOpen), "CONTROL_REVIEW_OPEN");
            Add(unknown, reviewed.Any(c => c.EvidenceVerified == false), "EVIDENCE_NOT_VERIFIED");
            Add(unknown, reviewed.Any(c => c.EvidenceVerified == null), "EVIDENCE_WITHHELD");
        }
        if (incidents == null) unknown.Add("INCIDENTS_WITHHELD");
        else {
            Add(fail, incidents.Any(i => i.State != CyberIncidentPolicy.Reported && i.SafetyImpact == CyberControlPolicy.Actual), "INCIDENT_SAFETY_IMPACT_ACTUAL");
            Add(unknown, incidents.Count > 0, "INCIDENT_OPEN");
        }
        return new(fail.Count > 0 ? Fail : Unknown, [.. fail, .. unknown, .. AlwaysMissing]);
    }
}
