using System.Text.Json.Serialization;
using Poseidon.Domain;

namespace Poseidon.Api;

// SCREENS-VOYAGE DTOs (60.01 section 8, 9 and 11). Every text and time is a declaration of the account in ActorId.
public sealed record WatchHandoverContent([property: JsonRequired] string Department, DateTimeOffset? WatchStart, DateTimeOffset? WatchEnd, Guid? OutgoingAssignmentId, Guid? IncomingAssignmentId,
    string? NavigationState, string? Traffic, string? Visibility, string? Machinery, string? OpenOperations, string? StandingOrders, string? Notes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchHandoverCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] WatchHandoverContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WatchHandoverStateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason, bool StandingOrdersAcknowledged, DateTimeOffset? TakenOverAt);
// PreparedByYou: this account wrote, corrected or offered this handover at any time, also before an earlier acceptance, and therefore cannot accept or return it.
// Cancelled: the handover stays readable and takes no further step, whatever the rights of the reader are.
public sealed record WatchHandoverDto(Guid Id, string State, long Revision, long? AcceptedRevision, uint Version, WatchHandoverContent Content, string[] MissingFields, bool PreparedByYou, DateTimeOffset SavedAt, bool Cancelled);
public sealed record WatchHandoverRevisionDto(long Revision, string State, string Action, string? Reason, bool StandingOrdersAcknowledged, DateTimeOffset? TakenOverAt, Guid ActorId, bool ActorIsYou,
    DateTimeOffset SavedAt, WatchHandoverContent Content);
public sealed record WatchHandoverList(Guid VesselId, WatchHandoverDto[] Items, bool Truncated, string CrewState, CrewMemberLabel[] Crew, bool CanPrepare, bool CanSign, bool CanAccept,
    string[] Departments, string[] NavigationStates, string[] UnprovenSources);
public sealed record WatchHandoverView(WatchHandoverDto Handover, WatchHandoverRevisionDto[] History, bool HistoryTruncated, bool CanPrepare, bool CanSign, bool CanAccept);

public sealed record VoyageContent([property: JsonRequired] string Code, string? FromPort, string? ToPort, DateTimeOffset? PlannedDepartureAt, DateTimeOffset? PlannedArrivalAt, string? Notes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VoyageCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] VoyageContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VoyageStateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason);
// A null time removes a wrongly recorded one; the earlier revision keeps it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VoyageActualCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Event, DateTimeOffset? OccurredAt, string? Reason);
// One answer for every item of the named rule version.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VoyageCloseCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid RuleId, [property: JsonRequired] RuleAnswer[] Answers, [property: JsonRequired] string Reason);
public sealed record VoyageClosureDto(long Revision, CompanyRuleRefDto Rule, RuleAnswer[] Answers, Guid ActorId, bool ActorIsYou, DateTimeOffset RecordedAt);
// ClosedRevision lower than Revision: a time was changed after the closing, so the phase is CONFLICT.
public sealed record VoyageDto(Guid Id, string State, string Phase, long Revision, uint Version, VoyageContent Content, DateTimeOffset? ActualDepartureAt, DateTimeOffset? ActualArrivalAt,
    string[] MissingFields, DateTimeOffset SavedAt, long? ClosedRevision);
public sealed record VoyageRevisionDto(long Revision, string State, string Action, string? Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, VoyageContent Content,
    DateTimeOffset? ActualDepartureAt, DateTimeOffset? ActualArrivalAt);
public sealed record VoyageList(Guid VesselId, VoyageDto[] Items, bool Truncated, bool CanWrite, string LivePosition, CompanyRuleRefDto? ClosureRule);
public sealed record VoyageView(VoyageDto Voyage, VoyageRevisionDto[] History, bool HistoryTruncated, bool CanWrite, VoyageClosureDto[] Closures, bool CanClose, VoyagePortCallDto[] PortCalls, CompanyRuleRefDto? PortList);
// PortCode is a code of the approved port list; the list version that was valid when the call was saved stays readable.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VoyagePortCallContent([property: JsonRequired] int Sequence, [property: JsonRequired] string PortCode, string? Terminal, DateTimeOffset? PlannedArrivalAt, DateTimeOffset? PlannedDepartureAt, string? Notes);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VoyagePortCallCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] VoyagePortCallContent Content, bool Withdraw, string? Reason);
public sealed record VoyagePortCallDto(Guid Id, long Revision, uint Version, VoyagePortCallContent Content, string PortName, bool PortInList, bool Withdrawn, DateTimeOffset SavedAt);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
// With an approved company checklist its version and all answers are required; without one both stay empty.
public sealed record ArrivalAssessmentCommand([property: JsonRequired] uint ExpectedVersion, Guid? RuleId, RuleAnswer[]? Answers);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArrivalCondition([property: JsonRequired] string Component, [property: JsonRequired] string Safeguard);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ArrivalDecisionCommand([property: JsonRequired] long ExpectedSequence, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason, [property: JsonRequired] Guid AuthorityId,
    ArrivalCondition[]? Conditions);
// Items: what this reader may read now. The hash covers the facts of every source and is not returned.
// Current: the latest assessment of the voyage and the voyage record has not changed since.
public sealed record ArrivalAssessmentDto(Guid Id, Guid VoyageId, long VoyageRevision, long Sequence, string Mode, string State, ArrivalItemView[] Items, bool Current,
    Guid ActorId, bool ActorIsYou, DateTimeOffset RecordedAt, CompanyRuleRefDto? Rule, RuleAnswer[] Answers, DateTimeOffset? ValidUntil);
// Conditions: the safeguards of a RELEASE. ValidUntil: end of the assessment the release names; afterwards it is no current release.
public sealed record ArrivalDecisionDto(Guid Id, Guid VoyageId, Guid AssessmentId, long Sequence, string Decision, string Reason, string Duty, bool Current, Guid ActorId, bool ActorIsYou, DateTimeOffset RecordedAt,
    ArrivalCondition[] Conditions, DateTimeOffset? ValidUntil);
// ReleaseRefusal: why this reader cannot release the current assessment now, or null. ReleaseConditions: the components that need a safeguard.
public sealed record ArrivalVoyageRow(VoyageDto Voyage, string? Refusal, ArrivalAssessmentDto[] Assessments, ArrivalDecisionDto[] Decisions, long DecisionSequence, string? ReleaseRefusal, string[] ReleaseConditions);
public sealed record ArrivalReadinessView(Guid VesselId, ArrivalVoyageRow[] Voyages, bool Truncated, bool CanAssess, bool CanDecide, ShipOpsAuthorityDto[] Authorities, CompanyRuleRefDto? Checklist);
