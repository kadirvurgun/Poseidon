namespace Poseidon.Domain;

// RAD-008-S1 (po-rad-20261210.md:16; design note docs/analysis/rad-008-remote-operations-20261230.md §2, §3, §6): records the operation events of a
// remotely operated / semi-autonomous vessel, receives them from a connected system and queues the situations that need a person. POSEIDON never
// steers, commands or decides for the vessel or the remote operation centre (ROC): nothing is ever sent to a ship or ROC, no alarm or automation
// closes an intervention, and an unknown state is never shown as normal (POL-DEFAULT-01).
public static class RemoteOperationPolicy
{
    public const string ReadPermission = "remoteops.read", WritePermission = "remoteops.write", ConfigurePermission = "remoteops.configure", IngestPermission = "remoteops.ingest";

    // Profile revisions: one DRAFT and one ACTIVE per vessel at most. A new approved revision supersedes the active one; a newer draft discards the open one.
    // QA S1 m6: a RETIREMENT draft, approved by a second person, supersedes the active revision and is kept as RETIRED: the feature is off again.
    public const string Draft = "DRAFT", Active = "ACTIVE", Superseded = "SUPERSEDED", Discarded = "DISCARDED", Retired = "RETIRED";
    public static readonly string[] ProfileStates = [Draft, Active, Superseded, Discarded, Retired];
    public const string ConfigurationKind = "CONFIGURATION", RetirementKind = "RETIREMENT";
    public static readonly string[] ProfileKinds = [ConfigurationKind, RetirementKind];
    // The state an approved draft of this kind takes.
    public static string Approved(string kind) => kind == RetirementKind ? Retired : Active;

    // What the vessel screen shows: without an ACTIVE profile the feature is off (also while a draft waits for approval).
    public const string NotConfigured = "NOT_CONFIGURED", PendingApproval = "PENDING_APPROVAL", Configured = "ACTIVE";
    public static readonly string[] OverviewStates = [NotConfigured, PendingApproval, Configured];

    public const string ModeChange = "MODE_CHANGE", ControlHandover = "CONTROL_HANDOVER", LinkLost = "LINK_LOST", LinkRestored = "LINK_RESTORED",
        AlarmRaised = "ALARM_RAISED", AlarmCleared = "ALARM_CLEARED_BY_SOURCE", OperatorNote = "OPERATOR_NOTE";
    public static readonly string[] EventTypes = [ModeChange, ControlHandover, LinkLost, LinkRestored, AlarmRaised, AlarmCleared, OperatorNote];
    // A person records a note, or declares a mode change or a control handover; a connected system sends everything except a person's note.
    public static readonly string[] PersonTypes = [OperatorNote, ModeChange, ControlHandover];
    public static readonly string[] IntegrationTypes = [ModeChange, ControlHandover, LinkLost, LinkRestored, AlarmRaised, AlarmCleared];
    // The closed subset of event types a customer rule may let open an intervention automatically.
    public static readonly string[] OpeningTypes = [LinkLost, AlarmRaised];
    // Event types that carry a subject code: the new mode, the new controlling station, the alarm class.
    public static readonly string[] SubjectRequired = [ModeChange, ControlHandover, AlarmRaised];

    public const string Integration = "INTEGRATION", Person = "PERSON";
    public static readonly string[] Origins = [Integration, Person];

    public const string Open = "OPEN", Claimed = "CLAIMED", Resolved = "RESOLVED", HandedOver = "HANDED_OVER";
    public static readonly string[] InterventionStates = [Open, Claimed, Resolved, HandedOver];
    public static readonly string[] Live = [Open, Claimed];
    public const string RuleTrigger = "RULE", PersonTrigger = "PERSON";
    public static readonly string[] Triggers = [RuleTrigger, PersonTrigger];

    public const string Provenance = "UserDeclaredUnverified";

    public const int MaxCode = 64, MaxText = 120, MaxContact = 200, MaxExternalId = 128, MaxAlarmClasses = 20, MinResponseMinutes = 1, MaxResponseMinutes = 1440,
        MaxNote = 1000, MaxSummary = 200, MaxReason = 1000, MaxActionTaken = 2000, MaxRecipient = 200, MaxTake = 50, MaxInterventionEvents = 200, MaxOpenDelayMinutes = 1440, MaxPending = 200;
    // A source clock may run ahead of the server a little; an event further in the future is refused.
    public static readonly TimeSpan FutureSkew = TimeSpan.FromMinutes(5);

    // Closed refusal codes (SecurityEventCodes lists them; never a note, a name or a source text).
    public const string NotConfiguredCode = "remote_operations_not_configured", ProfileNotDraft = "remote_profile_not_draft", EventConflict = "remote_event_conflict",
        InterventionNotOpen = "intervention_not_open", InterventionNotClaimed = "intervention_not_claimed", ClaimantRequired = "intervention_claimant_required",
        SeparationOfDuties = "separation_of_duties", IntegrationActorRequired = "integration_actor_required";
    public static readonly string[] Codes = [NotConfiguredCode, ProfileNotDraft, EventConflict, InterventionNotOpen, InterventionNotClaimed, ClaimantRequired, IntegrationActorRequired];

    // A code chosen by the customer or the source: letters, digits and _ . : - only, 1..64 characters, never starting with a separator.
    public static bool Code(string? value) => value is { Length: > 0 and <= MaxCode } && char.IsAsciiLetterOrDigit(value[0]) &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-');

    // A free text without control characters (line breaks and tabs allowed), at most max characters after trimming. Null for blank or invalid.
    public static string? Text(string? value, int max)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v) || v.Length > max) return null;
        return v.Any(c => char.IsControl(c) && c is not '\r' and not '\n' and not '\t') ? null : v;
    }

    // The automatic opening rule in its stored form: the chosen opening types in the fixed order, comma separated ("" = never automatic). Null when invalid.
    public static string? OpenOn(IReadOnlyCollection<string>? types)
    {
        if (types == null) return null;
        if (types.Any(t => !OpeningTypes.Contains(t, StringComparer.Ordinal)) || types.Distinct(StringComparer.Ordinal).Count() != types.Count) return null;
        return string.Join(',', OpeningTypes.Where(t => types.Contains(t, StringComparer.Ordinal)));
    }
    // Alarm classes that open an intervention for ALARM_RAISED ("" = every alarm class): distinct codes, ordinal order, at most 20. Null when invalid.
    public static string? AlarmClasses(IReadOnlyCollection<string>? classes)
    {
        if (classes == null || classes.Count == 0) return "";
        if (classes.Count > MaxAlarmClasses || classes.Any(c => !Code(c)) || classes.Distinct(StringComparer.Ordinal).Count() != classes.Count) return null;
        return string.Join(',', classes.Order(StringComparer.Ordinal));
    }
    public static string[] Split(string? stored) => string.IsNullOrEmpty(stored) ? [] : stored.Split(',');
    public static bool ValidOpenOn(string? stored) => stored != null && OpenOn(Split(stored)) == stored;
    public static bool ValidAlarmClasses(string? stored) => stored != null && AlarmClasses(Split(stored)) == stored;

    // Field errors of a profile draft (empty = valid). The class and the ROC texts are the customer's words, stored as declared and never verified.
    public static Dictionary<string, string[]> ValidateProfile(string? autonomyClass, string? rocName, string? rocIdentifier, string? rocContact,
        IReadOnlyCollection<string>? openOn, IReadOnlyCollection<string>? alarmClasses, int responseMinutes, int openDelayMinutes = 0, Guid? overdueTargetRoleId = null)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (Text(autonomyClass, MaxCode) == null) errors["autonomyClass"] = [string.IsNullOrWhiteSpace(autonomyClass) ? "required" : "invalid"];
        foreach (var (name, value, max) in new[] { ("rocName", rocName, MaxText), ("rocIdentifier", rocIdentifier, MaxText), ("rocContact", rocContact, MaxContact) })
            if (!string.IsNullOrWhiteSpace(value) && Text(value, max) == null) errors[name] = ["invalid"];
        if (OpenOn(openOn) == null) errors["openOn"] = ["invalid"];
        if (AlarmClasses(alarmClasses) == null) errors["alarmClasses"] = ["invalid"];
        else if (alarmClasses is { Count: > 0 } && openOn != null && !openOn.Contains(AlarmRaised, StringComparer.Ordinal)) errors["alarmClasses"] = ["requires_alarm_rule"];
        if (responseMinutes is < MinResponseMinutes or > MaxResponseMinutes) errors["responseMinutes"] = ["out_of_range"];
        // RAD-008-S2: the delay belongs to the LINK_LOST rule only; without that rule it would wait for nothing.
        if (openDelayMinutes is < 0 or > MaxOpenDelayMinutes) errors["openDelayMinutes"] = ["out_of_range"];
        else if (openDelayMinutes > 0 && openOn != null && !openOn.Contains(LinkLost, StringComparer.Ordinal)) errors["openDelayMinutes"] = ["requires_link_rule"];
        // RAD-008-S3: null = the people who may act on the vessel; a role is checked against the tenant's live roles by the server.
        if (overdueTargetRoleId == Guid.Empty) errors["overdueTargetRoleId"] = ["invalid"];
        return errors;
    }

    // Four eyes: a draft becomes ACTIVE only by another person than its author.
    public static string? CanApprove(string state, Guid draftedBy, Guid approver) =>
        state != Draft ? ProfileNotDraft : draftedBy == approver ? SeparationOfDuties : null;

    // Field errors of one event (empty = valid). origin decides the allowed types; sourceTime null = now (a person only).
    public static Dictionary<string, string[]> ValidateEvent(string origin, string? type, string? subjectCode, string? note, string? source, string? externalId,
        DateTimeOffset? sourceTime, DateTimeOffset now)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var allowed = origin == Integration ? IntegrationTypes : PersonTypes;
        if (type == null || !allowed.Contains(type, StringComparer.Ordinal)) errors["type"] = ["not_allowed"];
        else if (SubjectRequired.Contains(type, StringComparer.Ordinal) ? !Code(subjectCode) : type == AlarmCleared ? subjectCode != null && !Code(subjectCode) : subjectCode != null)
            errors["subjectCode"] = [subjectCode == null ? "required" : "invalid"];
        if (note != null && Text(note, MaxNote) == null && note.Trim().Length > 0) errors["note"] = ["invalid"];
        else if (type == OperatorNote && Text(note, MaxNote) == null) errors["note"] = ["required"];
        if (origin == Integration)
        {
            if (!Code(source)) errors["source"] = [source == null ? "required" : "invalid"];
            if (externalId == null || externalId.Length is 0 or > MaxExternalId || externalId.Any(char.IsControl) || externalId.Trim() != externalId) errors["externalId"] = [externalId == null ? "required" : "invalid"];
            if (sourceTime == null) errors["sourceTime"] = ["required"];
        }
        if (sourceTime is { } at && at > now + FutureSkew) errors["sourceTime"] = ["future"];
        return errors;
    }

    // QA S1 M2: source clocks send any offset; the stored time is the same instant in UTC (PostgreSQL timestamptz takes UTC only).
    public static DateTimeOffset Utc(DateTimeOffset value) => value.ToUniversalTime();
    // The same external event: equal content, times compared at the stored (microsecond) precision.
    public static bool SameTime(DateTimeOffset a, DateTimeOffset b) => Math.Abs((a.UtcDateTime - b.UtcDateTime).Ticks) < 10;

    // Whether an event of the active rule opens an intervention automatically: its type is chosen, and for an alarm the class is listed (or no class is listed).
    public static bool Opens(string openOn, string alarmClasses, string type, string? subjectCode) =>
        Split(openOn).Contains(type, StringComparer.Ordinal) &&
        (type != AlarmRaised || alarmClasses.Length == 0 || subjectCode != null && Split(alarmClasses).Contains(subjectCode, StringComparer.Ordinal));

    // The event type whose live intervention an event from the source becomes visible on. It never closes it.
    public static string? Counterpart(string type) => type switch { LinkRestored => LinkLost, AlarmCleared => AlarmRaised, _ => null };

    public static DateTimeOffset Due(DateTimeOffset openedAt, int responseMinutes) => openedAt.AddMinutes(responseMinutes);
    public static bool Overdue(string state, DateTimeOffset dueAt, DateTimeOffset now) => Live.Contains(state, StringComparer.Ordinal) && now > dueAt;

    public static string? CanClaim(string state) => state == Open ? null : InterventionNotOpen;
    // Only the person who claimed the intervention resolves it or hands it over.
    public static string? CanClose(string state, Guid? claimedBy, Guid actor) => state != Claimed ? InterventionNotClaimed : claimedBy != actor ? ClaimantRequired : null;

    public static string OverviewState(bool active, bool draft) => active ? Configured : draft ? PendingApproval : NotConfigured;

    // RAD-008-S2 delayed opening ("LINK_LOST longer than N minutes", design note §3). With a delay the ingest only records the loss; the monitor opens the
    // intervention once the link has been lost for the delay by the source's clock and the same source sent no LINK_RESTORED since. The delay never
    // drops a loss: an unopened loss stays pending until it is restored or covered by an intervention of the same source.
    public static bool OpensLater(int openDelayMinutes, string type) => type == LinkLost && openDelayMinutes > 0;
    public static DateTimeOffset OpensAt(DateTimeOffset lostAt, int openDelayMinutes) => lostAt.AddMinutes(openDelayMinutes);
    // A restore of the same source at or after the loss (by the source's clock) ends the wait; an older restore does not.
    public static bool Restored(DateTimeOffset lostAt, IEnumerable<DateTimeOffset> restoredAt) => restoredAt.Any(r => r >= lostAt);
    // A rule's intervention of the same source covers a pending loss when it was live, or was opened or closed, at or after the moment the loss was
    // received (RemoteOperationEndpoints.PendingLosses applies the same condition in SQL). A person's intervention covers only the loss it was opened from.
    public static bool Covered(DateTimeOffset receivedAt, string state, DateTimeOffset openedAt, DateTimeOffset? closedAt) =>
        Live.Contains(state, StringComparer.Ordinal) || openedAt >= receivedAt || closedAt >= receivedAt;

    // RAD-008-S2 reminders (UXF-10 bridge). OVERDUE: the people who may act on the vessel are told once that the response time passed. ESCALATION: an
    // in-force company escalation rule (NotificationEscalationRulePolicy.DecideIntervention) passes an unclaimed intervention on to its target once
    // (RAD-008-S3: every due rule is a step of its own, NotificationEscalationRulePolicy.DueInterventionSteps; one notice row per rule).
    // The overdue notice goes to the people who may act on the vessel, or, when the ACTIVE profile names one (OverdueTargetRoleId, four eyes), to the
    // holders of that role who may read the vessel (TargetKind ROLE); a role nobody can be reached through is NO_RECIPIENT, never a silent fallback.
    // Nobody to tell is recorded as NO_RECIPIENT and shown on the intervention; it is told as soon as somebody can be. Telling changes nothing of the intervention.
    public const string InterventionKind = "REMOTE_INTERVENTION";
    public const string OverdueNotice = "OVERDUE", EscalationNotice = "ESCALATION";
    public static readonly string[] NoticeKinds = [OverdueNotice, EscalationNotice];
    public const string NoticeRaised = "RAISED", NoticeNoRecipient = "NO_RECIPIENT";
    public static readonly string[] NoticeStates = [NoticeRaised, NoticeNoRecipient];
    public const string OverdueTopic = "INTERVENTION_OVERDUE", EscalatedTopic = "INTERVENTION_ESCALATED";
    public static readonly string[] Topics = [OverdueTopic, EscalatedTopic];
    public static string TopicOf(string noticeKind) => noticeKind == EscalationNotice ? EscalatedTopic : OverdueTopic;
    public static bool NeedsOverdueNotice(string state, DateTimeOffset dueAt, DateTimeOffset now) => Overdue(state, dueAt, now);
    // A notice row moves only from NO_RECIPIENT to RAISED (somebody can be told now) or stays NO_RECIPIENT; its rule never changes (one row per step).
    public static bool NoticeStep(string from, string to) => from == NoticeNoRecipient && to is NoticeRaised or NoticeNoRecipient;
    // RAD-008-S3: the target kind of an overdue notice: null = the people who may act, ROLE = the role of the profile.
    public static string? OverdueTargetKind(Guid? roleId) => roleId == null ? null : NotificationEscalationRulePolicy.RoleTarget;
    // The web route of the intervention page (RemoteOperationsWorkspace).
    public static string InterventionRoute(Guid vessel, Guid intervention) => $"/app/remote-operations/{intervention:D}?vessel={vessel:D}";
}
