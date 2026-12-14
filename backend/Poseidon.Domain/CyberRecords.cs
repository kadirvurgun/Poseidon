using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// SCREENS-CYBER: pure rules of the cyber records (63.06 Rev3, CYP-001..012). Every value is a declaration of a named account.
// Nothing here scans, isolates, changes or releases a system, and no rule can say that a vessel is ready or secure.

// RAD-005 (docs/requirements/po-rad-20261210.md, PO source L43-L46): the digital infrastructure fields of the same declared system: device class,
// maker, model, software/firmware version, type approval or certificate reference, connection state and the day a person last checked the
// entry. All are optional; a field not given stays null (UNKNOWN) and is never filled with a default. Older versions without them read as null.
public sealed record CyberAssetContent(string Code, string Name, string? Function, string? ItOt, string Criticality, string? ZoneName, string? ResponsibleRole, Guid? EquipmentId, string? Notes,
    string? DeviceClass = null, string? Manufacturer = null, string? Model = null, string? SoftwareVersion = null, string? TypeApproval = null, string? ConnectionState = null, DateOnly? LastVerifiedOn = null);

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

    // QA RAD-005 m1: a company whose approved CYBER_INVENTORY_RULE allows DOTTED_SOFTWARE_VERSION may record a four-part version ("2.1.0.4") in the
    // software version field. QA (14.12) major: only a whole value of the closed form "[v|V|r|R]a.b.c.d" with at most one build/revision suffix
    // ("v2.1.0.4 build 7") passes, ASCII digits only. Anything else - a port ("10.0.0.1:8080"), a second address, "host"/"mask" words, a prefix
    // ("/24", "\\24"), Unicode digits - falls back to the full check and is refused as before. Every other field keeps the full network check.
    public static string? VersionRefusal(string? version, bool dottedAllowed) => dottedAllowed && version != null && DottedVersion().IsMatch(version) ? null : Refusal(version);

    [GeneratedRegex(@"^[vVrR]?(?:[0-9]{1,3}\.){3}[0-9]{1,3}(?: (?:build|rev|r|b) ?[0-9A-Za-z_-]{1,20})?$", RegexOptions.CultureInvariant, 250)]
    private static partial Regex DottedVersion();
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

    // RAD-005: the kind of device (chosen by a person; not chosen stays null) and its declared connection state (null: not declared, UNKNOWN).
    public static readonly string[] DeviceClasses = ["NETWORK_DEVICE", "SERVER", "WORKSTATION", "OT_CONTROLLER", "NAVIGATION", "COMMUNICATION", "SATELLITE_TERMINAL", "OTHER"];
    public static readonly string[] ConnectionStates = ["CONNECTED", "DISCONNECTED", "STANDALONE"];
    // RAD-005 inventory review. An entry with any of these open is REVIEW_REQUIRED; a fully declared one is DECLARED_COMPLETE, which only says
    // that a person filled every field. Neither value says that the system is secure, approved, compliant or ready.
    public const string ReviewRequired = "REVIEW_REQUIRED", DeclaredComplete = "DECLARED_COMPLETE";
    public static readonly string[] Reviews = [ReviewRequired, DeclaredComplete];
    // QA RAD-005 M1: the source (L45) names type approvals and the maker/model of each device; an undeclared one is UNKNOWN, not "complete".
    public static readonly string[] InventoryFields = ["deviceClass", "itOt", "criticality", "manufacturer", "model", "softwareVersion", "typeApproval", "connectionState", "lastVerifiedOn"];
    // QA RAD-005 m2: the last check is older than the company's approved limit (CYBER_INVENTORY_RULE). Without an approved limit no check is old.
    public const string LastVerifiedStale = "lastVerifiedStale";
    public static readonly string[] InventoryGapCodes = [.. InventoryFields, LastVerifiedStale];
    // The company's inventory rule as the inventory reads it. Null content: no approved rule, so no age limit and no dotted versions.
    public sealed record InventoryRule(int? MaxAgeDays, bool DottedVersions);
    public static InventoryRule Rule(CompanyRuleContent? approved) => approved == null ? new(null, false) :
        new(approved.Items.FirstOrDefault(i => i.Area == CompanyRulePolicy.VerificationMaxAge)?.IntervalDays, approved.AcceptableAreas.Contains(CompanyRulePolicy.DottedVersions));
    // Older than the limit: more than maxAgeDays whole days before today. A day exactly maxAgeDays ago still counts.
    public static bool Stale(DateOnly? lastVerifiedOn, int? maxAgeDays, DateOnly today) => lastVerifiedOn is { } day && maxAgeDays is { } days && day.AddDays(days) < today;
    public static string[] InventoryGaps(CyberAssetContent c, int? maxAgeDays = null, DateOnly? today = null)
    {
        var gaps = new List<string>();
        if (c.DeviceClass == null) gaps.Add("deviceClass");
        if (c.ItOt == null) gaps.Add("itOt");
        if (c.Criticality == Unknown) gaps.Add("criticality");
        if (string.IsNullOrWhiteSpace(c.Manufacturer)) gaps.Add("manufacturer");
        if (string.IsNullOrWhiteSpace(c.Model)) gaps.Add("model");
        if (string.IsNullOrWhiteSpace(c.SoftwareVersion)) gaps.Add("softwareVersion");
        if (string.IsNullOrWhiteSpace(c.TypeApproval)) gaps.Add("typeApproval");
        if (c.ConnectionState == null) gaps.Add("connectionState");
        if (c.LastVerifiedOn == null) gaps.Add("lastVerifiedOn");
        else if (today is { } now && Stale(c.LastVerifiedOn, maxAgeDays, now)) gaps.Add(LastVerifiedStale);
        return [.. gaps];
    }
    public static string InventoryReview(CyberAssetContent c, int? maxAgeDays = null, DateOnly? today = null) => InventoryGaps(c, maxAgeDays, today).Length == 0 ? DeclaredComplete : ReviewRequired;
    // The RAD-005 fields are valid: closed choices, a day that is not after today and no future check.
    public static bool ValidInventory(CyberAssetContent c, DateOnly today) => (c.DeviceClass == null || DeviceClasses.Contains(c.DeviceClass)) &&
        (c.ConnectionState == null || ConnectionStates.Contains(c.ConnectionState)) && (c.LastVerifiedOn == null || c.LastVerifiedOn <= today && c.LastVerifiedOn >= new DateOnly(1990, 1, 1));

    public static string? Next(string state, string action) => (state, action) switch { (Declared, Retire) => Retired, (Retired, Restore) => Declared, _ => null };
    public static bool Classified(string? itOt, string criticality) => itOt != null && criticality != Unknown;
    // Versions in order. The version that was in use at the moment and every later one say IT.
    public static bool AlwaysIt((string? ItOt, DateTimeOffset SavedAt)[] versions, DateTimeOffset since) => versions.Length > 0 && versions[Math.Max(0, Array.FindLastIndex(versions, v => v.SavedAt <= since))..].All(v => v.ItOt == It);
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
    public const string Reported = "REPORTED", Triaged = "TRIAGED", Coordination = "CONTAINMENT_COORDINATION", Recovery = "RECOVERY_REVIEW", Monitoring = "MONITORING", ClosureReview = "CLOSURE_REVIEW", Closed = "CLOSED";
    public static readonly string[] States = [Reported, Triaged, Coordination, Recovery, Monitoring, ClosureReview, Closed];
    public const string Save = "SAVE", Correct = "CORRECT", Triage = "TRIAGE", NoContainment = "NO_CONTAINMENT", Close = "REQUEST_CLOSURE", Propose = "PROPOSE_CONTAINMENT",
        Restoration = "RECORD_RESTORATION", AcceptRestoration = "ACCEPT_RESTORATION", Return = "RETURN", Confirm = "CLOSE", Reopen = "REOPEN";
    // Steps prepare; decisions belong to a person who prepared nothing in this case.
    public static readonly string[] Steps = [Restoration, Close], Decisions = [Triage, NoContainment, AcceptRestoration, Return, Confirm, Reopen];
    public static readonly string[] Prepares = [Save, Correct, Propose, Restoration, Close];
    public static readonly string[] Causes = ["NEW_EVIDENCE", "SOURCE_INVALIDATED", "RESTORE_REGRESSION", "WRONG_CLOSURE"];
    public const string Exact = "EXACT", Unknown = "UNKNOWN", Unassessed = "UNASSESSED";
    public static readonly string[] Precisions = [Unknown, Exact], Severities = [Unassessed, "LOW", "MEDIUM", "HIGH", "CRITICAL"], PrivacyImpacts = [Unknown, "POSSIBLE", "CONFIRMED", "NONE_IDENTIFIED"];
    // A case never closes while the question about personal data is open.
    public const string PrivacyConfirmed = "CONFIRMED";
    public static readonly string[] PrivacyDecisions = [PrivacyConfirmed, "NONE_IDENTIFIED"];

    public static bool Time(string precision, DateTimeOffset? at, string? uncertainty) => precision == Exact ? at != null && uncertainty == null : precision == Unknown && uncertainty is { Length: >= 10 };
    public static string? Next(string state, string action) => (state, action) switch {
        (Closed, Reopen) => Triaged,
        (Closed, _) => null,
        (_, Triage) => Triaged,
        (Triaged or Coordination, NoContainment or Propose) => Coordination,
        (Triaged or Coordination, Restoration) => Recovery,
        (Recovery, AcceptRestoration) => Monitoring,
        (Monitoring, Close) => ClosureReview,
        (ClosureReview, Confirm) => Closed,
        (Recovery or Monitoring, Return) => Coordination,
        (ClosureReview, Return) => Monitoring,
        _ => null
    };
    // The answers a step asks for; a decision about recorded answers asks for none.
    public static string[] Areas(string action) => action switch { NoContainment => [CompanyRulePolicy.NoContainment], Restoration => CompanyRulePolicy.RestorationAreas, Close => CompanyRulePolicy.ClosingAreas, _ => [] };
    public static string? RuleKind(string action) => action switch { NoContainment => CompanyRulePolicy.CyberResponse, Restoration or AcceptRestoration or Close or Confirm => CompanyRulePolicy.CyberClosure, _ => null };
    public static string? Approval(string action) => action switch { NoContainment => CompanyRulePolicy.ApproveNoContainment, AcceptRestoration => CompanyRulePolicy.ApproveRestoration, Confirm => CompanyRulePolicy.ApproveClosure, _ => null };

    public sealed record Step(long Revision, string Action, Guid? RuleId, DateTimeOffset At);
    public sealed record Proposal(string State, long? CaseRevision, Guid? AssetId = null, string Effect = "");
    // Who: a system of the case. NeedsOt: it is, or was during the case, not clearly IT.
    public sealed record Subject(Guid? AssetId, bool NeedsOt);
    // Everything a step depends on, read again in the transaction of the step.
    public sealed record Facts(string State, string Severity, Guid? SeverityRuleId, string SafetyImpact, Step[] Steps, Proposal[] Proposals, Subject[] Systems)
    {
        private long Last(params string[] actions) => Steps.Where(s => actions.Contains(s.Action)).Select(s => s.Revision).DefaultIfEmpty().Max();
        // A correction or a reopening starts again: older containments and answers belong to older facts.
        public long Since => Last(Save, Correct, Reopen);
        public bool Open => Proposals.Any(p => CyberContainmentPolicy.Open(p.State));
        private static bool Restores(Proposal p) => p.Effect == CyberContainmentPolicy.Restore;
        // Restoring a system is not a containment.
        public bool Contained => Proposals.Any(p => p.State == CyberContainmentPolicy.Verified && p.CaseRevision >= Since && !Restores(p));
        // A measure without effect stays open, also after a correction, until a later one worked on the same system or a person decided again that none is needed.
        public bool Failed => Proposals.Any(f => f.State == CyberContainmentPolicy.NotEffective && Last(NoContainment) <= (f.CaseRevision ?? 0) &&
            !Proposals.Any(p => p.State == CyberContainmentPolicy.Verified && p.AssetId == f.AssetId && Restores(p) == Restores(f) && p.CaseRevision > f.CaseRevision));
        // Every system that is not clearly IT was restored by a measure with the authorisation on board and a confirmed effect.
        public bool RestorationAuthorized => Systems.Where(s => s.NeedsOt).All(s => Proposals.Any(p => p.State == CyberContainmentPolicy.Verified && p.CaseRevision >= Since && Restores(p) && p.AssetId == s.AssetId));
        public Step? Latest(string action) => Steps.Where(s => s.Action == action && s.Revision > Since).MaxBy(s => s.Revision);
        // A new assessment or a later proposal ends the decision that no containment is needed.
        public Step? NotNeeded => Latest(NoContainment) is { } s && s.Revision > Last(Triage) && !Proposals.Any(p => p.CaseRevision > s.Revision && !Restores(p)) ? s : null;
    }
    // Rule: the approved company rule of today. Null: the company has not approved one.
    public sealed record Rules(Guid? Severity, Guid? Response, Guid? Closure, int? MonitoringMinutes);

    // The one place that says why a step of a case is not possible yet. The screen and the command both ask here.
    public static string? Refusal(string action, Facts c, Rules rules, DateTimeOffset now)
    {
        if (action == NoContainment && rules.Response == null) return "containment_runbook_missing";
        if (RuleKind(action) == CompanyRulePolicy.CyberClosure && rules.Closure == null) return "closure_sources_missing";
        if (Next(c.State, action) == null) return "invalid_transition";
        // The level is checked again at every later step; a new triage is the way out.
        if (RuleKind(action) == CompanyRulePolicy.CyberClosure) {
            if (c.Severity == Unassessed) return "severity_not_assessed";
            if (c.SeverityRuleId != rules.Severity) return "severity_rule_changed";
            if (c.SafetyImpact == Unknown) return "safety_impact_unknown";
            if (action != Restoration && !c.RestorationAuthorized) return "restoration_authorization_missing";
        }
        switch (action) {
            case NoContainment: return c.Open ? "containment_open" : c.SafetyImpact == Unknown ? "safety_impact_unknown" : null;
            case Restoration:
                if (c.Open) return "containment_open";
                if (c.Failed) return "containment_not_effective";
                if (!c.Contained && !(c.NotNeeded is { } n && n.RuleId == rules.Response)) return "containment_missing";
                return c.RestorationAuthorized ? null : "restoration_authorization_missing";
            case AcceptRestoration: return c.Latest(Restoration)?.RuleId == rules.Closure ? null : "rule_changed";
            case Close: return c.Latest(AcceptRestoration) is not { } accepted || accepted.RuleId != rules.Closure ? "rule_changed" :
                rules.MonitoringMinutes is not { } minutes || accepted.At.AddMinutes(minutes) > now ? "monitoring_period_open" : null;
            case Confirm: return c.Latest(Close)?.RuleId == rules.Closure ? null : "rule_changed";
            default: return null;
        }
    }
}

// CYP-011. Request, delivery and effect are three separate facts. The product sends nothing to a system; a person carries the measure out,
// declares what was seen, and another person checks it.
public static class CyberContainmentPolicy
{
    public const string OtPermission = "cyber.ot.authorize";
    public const string Submitted = "SUBMITTED", Returned = "RETURNED", Rejected = "REJECTED", Authorized = "AUTHORIZED", CarriedOut = "CARRIED_OUT", Verified = "VERIFIED", NotEffective = "NOT_EFFECTIVE", Cancelled = "CANCELLED";
    public static readonly string[] States = [Submitted, Returned, Rejected, Authorized, CarriedOut, Verified, NotEffective, Cancelled];
    public const string Authorize = "AUTHORIZE", Return = "RETURN", Reject = "REJECT", Confirm = "CONFIRM_EFFECT", Deny = "DENY_EFFECT", Cancel = "CANCEL", AuthorizeOt = "AUTHORIZE_OT", CarryOut = "CARRY_OUT";
    public static readonly string[] Decisions = [Authorize, Return, Reject, Confirm, Deny, Cancel];
    public const string Manual = "MANUAL_OT_TASK", Isolate = "ISOLATE_MANUALLY", Restore = "RESTORE_MANUALLY";
    public static readonly string[] Targets = ["ACCOUNT_REQUEST", "GRANT_REQUEST", "AI_KILL_REQUEST", Manual];
    public static readonly string[] Effects = ["RESTRICT_ACCESS", "REVOKE_ACCESS", "DISABLE_AI_ROUTE", Isolate, Restore];
    public const string NotSent = "NOT_SENT", NotObserved = "NOT_OBSERVED", Observed = "OBSERVED", Unknown = "UNKNOWN";
    // What the person saw after the measure. Unknown stays unknown and can never be confirmed as an effect.
    public static readonly string[] Observations = [Observed, NotObserved, Unknown];

    public static bool Open(string state) => state is Submitted or Authorized or CarriedOut;
    public static string? Next(string state, string action) => (state, action) switch {
        (Submitted, AuthorizeOt) => Submitted,
        (Submitted, Authorize) => Authorized,
        (Submitted, Return) => Returned,
        (Submitted, Reject) => Rejected,
        (Authorized, CarryOut) => CarriedOut,
        (Authorized, Cancel) => Cancelled,
        (CarriedOut, Confirm) => Verified,
        (CarriedOut, Deny) => NotEffective,
        _ => null
    };
    // Every system that is not clearly IT, and everything done by hand on a system, needs the authorisation of the responsible person on board.
    public static bool NeedsOt(string target, string effect, bool it) => target == Manual || effect is Isolate or Restore || !it;

    public sealed record Facts(string State, string EffectState, bool NeedsOt, long? CaseRevision, long CaseSince, Guid ProposedBy, Guid? OtBy, Guid? OtRuleId, Guid? PerformedBy);
    // Rule: the approved response method of today. Prepared: this person wrote or prepared something in the case or carried out one of its measures.
    public static string? Refusal(string action, Facts p, Guid? rule, Guid actor, bool prepared)
    {
        if (action == Authorize && rule == null) return p.NeedsOt ? "operational_authorization_missing" : "containment_runbook_missing";
        if (action == AuthorizeOt && rule == null) return "containment_runbook_missing";
        if (Next(p.State, action) == null || action == AuthorizeOt && (!p.NeedsOt || p.OtBy != null)) return "invalid_transition";
        if (action is not (CarryOut or Cancel) && (prepared || p.ProposedBy == actor) || action is Confirm or Deny && p.PerformedBy == actor || action == Authorize && p.OtBy == actor) return "separation_of_duties";
        // After a correction of the case only the cancellation is left for an authorisation.
        if (action is Authorize or AuthorizeOt or CarryOut && !(p.CaseRevision >= p.CaseSince)) return "containment_case_corrected";
        // A system that was classified as OT after the authorisation is not touched with the old one.
        if (action is Authorize or CarryOut && p.NeedsOt && p.OtBy == null) return "operational_authorization_missing";
        if (action == Authorize && p.NeedsOt && p.OtRuleId != rule) return "rule_changed";
        return action == Confirm && p.EffectState != Observed ? "containment_effect_not_observed" : null;
    }
    // A measure counts only inside the time it was authorised for, and only while the method it was authorised with was in use. People enter full minutes.
    public static bool InTime(DateTimeOffset performed, DateTimeOffset authorized, DateTimeOffset validUntil, DateTimeOffset? ruleEnded, DateTimeOffset now) =>
        performed >= authorized.AddTicks(-(authorized.Ticks % TimeSpan.TicksPerMinute)) && performed <= now && performed <= validUntil && (ruleEnded == null || performed <= ruleEnded);
}

// CYP-006. One restore test of one system, declared by a person and checked by another one. The times are facts; the targets belong to the
// company rule, so the same test is judged again when the rule changes. Unknown data loss stays unknown and is never zero.
public sealed record CyberRestoreContent(string Summary, DateTimeOffset BackupCapturedAt, DateTimeOffset FailureAt, DateTimeOffset StartedAt, DateTimeOffset CompletedAt, DateTimeOffset? DataRestoredThrough, string? DataUnknownReason,
    string Integrity, string Coverage);

public static class CyberRestorePolicy
{
    public const string Recorded = "RECORDED", Verified = "VERIFIED", Returned = "RETURNED";
    public static readonly string[] States = [Recorded, Verified, Returned];
    public const string Verify = "VERIFY", Return = "RETURN";
    public static readonly string[] Decisions = [Verify, Return];
    public const string Pass = "PASS", Fail = "FAIL", Unknown = "UNKNOWN", Complete = "COMPLETE";
    public static readonly string[] Integrities = [Unknown, Pass, Fail], Coverages = [Unknown, Complete, "PARTIAL"];

    public static string? Next(string state, string action) => (state, action) switch { (Recorded, Verify) => Verified, (Recorded, Return) => Returned, _ => null };
    // The order of events: data until, failure, start, end, now; and the backup is older than the restore.
    public static bool Times(CyberRestoreContent c, DateTimeOffset now) => c.FailureAt <= c.StartedAt && c.StartedAt <= c.CompletedAt && c.CompletedAt <= now && c.BackupCapturedAt <= c.StartedAt &&
        (c.DataRestoredThrough == null ? c.DataUnknownReason is { Length: >= 10 } : c.DataUnknownReason == null && c.DataRestoredThrough <= c.FailureAt);
    public static double RecoveryMinutes(CyberRestoreContent c) => (c.CompletedAt - c.FailureAt).TotalMinutes;
    public static double? DataLossMinutes(CyberRestoreContent c) => c.DataRestoredThrough is { } until ? (c.FailureAt - until).TotalMinutes : null;

    public sealed record Targets(int RecoveryMinutes, int DataLossMinutes, int MaxAgeMonths);
    // A known failure stays a failure, also before the check by another person. Without targets nothing can pass.
    public static string Outcome(string state, CyberRestoreContent c, Targets? targets, DateTimeOffset now)
    {
        if (state == Returned) return Unknown;
        if (c.Integrity == Fail || targets != null && (RecoveryMinutes(c) > targets.RecoveryMinutes || DataLossMinutes(c) > targets.DataLossMinutes)) return Fail;
        return targets != null && state == Verified && c.Integrity == Pass && c.Coverage == Complete && DataLossMinutes(c) != null && c.CompletedAt.AddMonths(targets.MaxAgeMonths) >= now ? Pass : Unknown;
    }
}

// CYP-008 and CYP-009. FAIL > UNKNOWN > PASS. PASS needs the approved company list of required controls with its recovery targets, and a
// current answer for every point of it. There is no percentage, and a company list is no class or flag approval.
public static class CyberReadinessPolicy
{
    public const string ReadPermission = "cyber.readiness.read";
    public const string Pass = "PASS", Fail = "FAIL", Unknown = "UNKNOWN";
    public static readonly string[] Results = [Fail, Unknown, Pass];
    // Without an approved list these sources do not exist, and the result cannot be positive.
    public static readonly string[] ListMissing = ["REQUIRED_CONTROLS_NOT_DEFINED", "RECOVERY_OBJECTIVE_MISSING"];

    // Code: the code of the control record, which the company list names.
    public sealed record Asset(Guid Id, string? ItOt, string Criticality);
    // Reviewed: the approved version. null: no version of this control was approved yet. Evidence: why its evidence does not count; null: verified and current.
    public sealed record Control(string Code, CyberControlContent? Reviewed, bool NewerVersionOpen, string? Evidence);
    public const string EvidenceWithheld = "EVIDENCE_WITHHELD", EvidenceNotVerified = "EVIDENCE_NOT_VERIFIED", EvidenceNotCurrent = "EVIDENCE_NOT_CURRENT";
    public sealed record Incident(string State, string SafetyImpact);
    public sealed record Test(Guid AssetId, string State, CyberRestoreContent Content, DateTimeOffset RecordedAt, Guid Id);
    public sealed record AssetVersion(Guid AssetId, long Revision, string State, string Criticality, DateTimeOffset SavedAt);
    public sealed record Required(string Code, string Area);
    public sealed record List(Required[] Controls, string[] Criticalities, CyberRestorePolicy.Targets Targets, DateTimeOffset ApprovedAt);
    public sealed record Outcome(string Result, string[] Reasons);

    public static List? From(CompanyRuleContent? c, DateTimeOffset? approvedAt) => approvedAt is not { } approved || c is not { RecoveryMinutes: { } recovery, DataLossMinutes: { } loss, PeriodMonths: { } months } ? null :
        new([.. c.Items.Select(i => new Required(i.Key, i.Area!))], c.AcceptableAreas, new(recovery, loss, months), approved);

    // One person can lower or retire a system. While the list is approved, a system that needed a restore test after the approval and needs none now
    // leaves the result open until another person approves a newer version of the list. Versions: the whole history of the systems.
    public static bool Dropped(IEnumerable<AssetVersion> versions, List? list) => list != null && versions.GroupBy(v => v.AssetId).Any(g => {
        bool Covered(AssetVersion v) => v.State == CyberAssetPolicy.Declared && list.Criticalities.Contains(v.Criticality);
        var rows = g.OrderBy(v => v.Revision).ToArray(); var first = Math.Max(0, Array.FindLastIndex(rows, v => v.SavedAt <= list.ApprovedAt));
        return !Covered(rows[^1]) && rows[first..].Any(Covered); });

    // The newest test of a system. A returned one counts until the test was recorded again; equal times keep a fixed order.
    public static Test? Newest(IReadOnlyCollection<Test> tests) => tests.Where(t => t.State != CyberRestorePolicy.Returned || !tests.Any(n => n.RecordedAt > t.RecordedAt))
        .OrderByDescending(t => t.Content.CompletedAt).ThenByDescending(t => t.RecordedAt).ThenByDescending(t => t.Id).FirstOrDefault();

    // Why one point of the list is not covered by its control record; null when it is. An access review is a control with its own code, and the
    // age of its observation counts like the age of every other one. A control that is not linked to evidence proves nothing.
    public static string? Open(Required r, IReadOnlyCollection<Control> controls, List list, DateTimeOffset now)
    {
        var access = r.Area == CompanyRulePolicy.AccessReview;
        if (controls.FirstOrDefault(c => c.Code == r.Code && c.Reviewed != null) is not { Reviewed: { } content } found) return controls.Any(c => c.Code == r.Code) ? "CONTROL_REVIEW_OPEN" : access ? "ACCESS_REVIEW_MISSING" : "REQUIRED_CONTROL_MISSING";
        if (content.ImplementationState != CyberControlPolicy.Implemented) return content.ImplementationState == CyberControlPolicy.NotImplemented ? "CONTROL_NOT_IMPLEMENTED" : "IMPLEMENTATION_UNKNOWN";
        if (content.EvidenceIds.Length == 0) return "REQUIRED_EVIDENCE_MISSING";
        if (found.Evidence != null) return found.Evidence;
        if (content.ObservedAt is not { } at || at.AddMonths(list.Targets.MaxAgeMonths) < now) return access ? "ACCESS_REVIEW_OLD" : "CONTROL_OBSERVATION_OLD";
        return found.NewerVersionOpen ? "CONTROL_REVIEW_OPEN" : null;
    }

    // A null collection is a source this reader may not open. It can only make the result less certain, never better.
    public static Outcome Assess(IReadOnlyCollection<Asset>? assets, IReadOnlyCollection<Control>? controls, IReadOnlyCollection<Incident>? incidents, IReadOnlyCollection<Test>? tests, List? list, DateTimeOffset now, bool dropped = false)
    {
        var fail = new List<string>(); var unknown = new List<string>();
        void Add(List<string> codes, bool when, string code) { if (when) codes.Add(code); }
        if (assets == null) unknown.Add("ASSETS_WITHHELD");
        else {
            Add(unknown, assets.Count == 0, "NO_ASSETS_RECORDED");
            Add(unknown, dropped, "SYSTEM_LOWERED_AFTER_LIST");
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
            unknown.AddRange(reviewed.Select(c => c.Evidence).OfType<string>().Distinct());
        }
        if (incidents == null) unknown.Add("INCIDENTS_WITHHELD");
        else {
            var open = incidents.Where(i => i.State != CyberIncidentPolicy.Closed).ToArray();
            Add(fail, open.Any(i => i.State != CyberIncidentPolicy.Reported && i.SafetyImpact == CyberControlPolicy.Actual), "INCIDENT_SAFETY_IMPACT_ACTUAL");
            Add(unknown, open.Length > 0, "INCIDENT_OPEN");
        }
        if (list == null) unknown.AddRange(ListMissing);
        else if (controls != null) {
            foreach (var code in list.Controls.Select(r => Open(r, controls, list, now)).OfType<string>().Distinct()) if (!fail.Contains(code) && !unknown.Contains(code)) unknown.Add(code);
        }
        if (tests == null) unknown.Add("RESTORE_TESTS_WITHHELD");
        else if (assets != null) {
            // The newest test of a system counts, also when an older one was better.
            string? Latest(Guid asset) => Newest([.. tests.Where(t => t.AssetId == asset)]) is { } t ? CyberRestorePolicy.Outcome(t.State, t.Content, list?.Targets, now) : null;
            var results = assets.Where(a => list == null || list.Criticalities.Contains(a.Criticality)).Select(a => Latest(a.Id)).ToArray();
            Add(fail, results.Contains(CyberRestorePolicy.Fail), "RESTORE_TEST_FAILED");
            Add(unknown, list == null ? results.All(r => r == null) : results.Contains(null), "RESTORE_TEST_MISSING");
            Add(unknown, list != null && results.Contains(CyberRestorePolicy.Unknown), "RESTORE_TEST_NOT_CONFIRMED");
        }
        return new(fail.Count > 0 ? Fail : unknown.Count > 0 ? Unknown : Pass, [.. fail, .. unknown]);
    }
}
