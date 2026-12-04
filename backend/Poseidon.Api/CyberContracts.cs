using System.Text.Json.Serialization;
using Poseidon.Domain;

namespace Poseidon.Api;

// SCREENS-CYBER DTOs (63.06 CYP-004, 005, 008, 010, 011). Every text and choice is a declaration of the account in ActorId.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberStateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberAssetCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] CyberAssetContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberCompanyAssetCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid CompanyId, uint? ExpectedVersion, [property: JsonRequired] CyberAssetContent Content);
// EquipmentState: NOT_LINKED, LINKED or WITHHELD (the reader may not open the equipment register).
public sealed record CyberAssetDto(Guid Id, Guid? CompanyId, string State, long Revision, uint Version, CyberAssetContent Content, string EquipmentState, string? EquipmentLabel, DateTimeOffset SavedAt);
public sealed record CyberOption(Guid Id, string Label);
public sealed record CyberAssetList(Guid VesselId, CyberAssetDto[] Items, bool Truncated, string EquipmentState, CyberOption[] Equipment, bool CanWrite);
public sealed record CyberCompanyAssetList(CyberOption[] Companies, CyberAssetDto[] Items, bool Truncated, bool CanWrite);
public sealed record CyberAssetRevisionDto(long Revision, string State, string Action, string? Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, CyberAssetContent Content);
public sealed record CyberAssetHistory(Guid Id, CyberAssetRevisionDto[] History, bool HistoryTruncated);

// EvidenceWithheld says only that links may exist which this reader cannot open. Without the evidence right it is always true, so that it
// tells neither a number nor whether there is a link.
// Verification: the word of the evidence owner. Current: the linked revision is still the latest one.
public sealed record CyberEvidenceDto(Guid Id, long Revision, string? Title, string Verification, bool Current);
public sealed record CyberAssetOption(Guid Id, string Code, string Name, string? ItOt, string State);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberControlCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] CyberControlContent Content);
// PreparedByYou: this account wrote any version of the content and therefore can never decide its review.
public sealed record CyberControlDto(Guid Id, string State, long Revision, long? ReviewedRevision, uint Version, CyberControlContent Content, string[] MissingFields, bool PreparedByYou,
    CyberEvidenceDto[] Evidence, bool EvidenceWithheld, DateTimeOffset SavedAt);
public sealed record CyberControlList(Guid VesselId, CyberControlDto[] Items, bool Truncated, CyberAssetOption[] Assets, string EvidenceState, CyberOption[] Evidence, bool CanWrite, bool CanReview,
    string[] PublicationMissing);
public sealed record CyberControlRevisionDto(long Revision, string State, string Action, string? Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, CyberControlContent Content);
public sealed record CyberControlView(CyberControlDto Control, CyberControlRevisionDto[] History, bool HistoryTruncated, bool CanWrite, bool CanReview);

// SafetyEventId is used only when the case is opened or has no link yet.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberIncidentCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, Guid? SafetyEventId, string? Reason, [property: JsonRequired] CyberIncidentContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberIncidentDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Severity, string? SafetyImpact, string? PrivacyImpact,
    [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberContainmentCommand([property: JsonRequired] Guid Id, [property: JsonRequired] uint ExpectedVersion, Guid? AssetId, [property: JsonRequired] string TargetKind, [property: JsonRequired] string Effect,
    [property: JsonRequired] string Rationale);
// State: NOT_LINKED, LINKED or WITHHELD. A reader without the safety event right always gets WITHHELD, linked or not.
public sealed record CyberSafetyEventLink(string State, Guid? Id, string? EventNo, string? EventState);
public sealed record CyberIncidentDto(Guid Id, string CaseNo, string State, string Severity, string SafetyImpact, string PrivacyImpact, long Revision, uint Version, CyberIncidentContent Content, bool PreparedByYou,
    CyberSafetyEventLink SafetyEvent, CyberEvidenceDto[] Evidence, bool EvidenceWithheld, DateTimeOffset SavedAt);
public sealed record CyberIncidentList(Guid VesselId, CyberIncidentDto[] Items, bool Truncated, CyberAssetOption[] Assets, string EvidenceState, CyberOption[] Evidence, string SafetyEventState, CyberOption[] SafetyEvents,
    bool CanWrite, bool CanDecide, string[] ClosureMissing);
public sealed record CyberIncidentRevisionDto(long Revision, string State, string Action, string? Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, CyberIncidentContent Content);
// Request, delivery and effect are separate facts (CYP-011). Delivery and EffectState never change here: no owning system is connected.
public sealed record CyberContainmentDto(Guid Id, Guid? AssetId, string TargetKind, string Effect, string Rationale, string State, string Delivery, string EffectState, string AuthorizationMissing, bool ProposedByYou,
    DateTimeOffset ProposedAt, string? DecisionReason, DateTimeOffset? DecidedAt, uint Version);
public sealed record CyberIncidentView(CyberIncidentDto Incident, CyberContainmentDto[] Containments, CyberIncidentRevisionDto[] History, bool HistoryTruncated, bool CanWrite, bool CanDecide, string[] ClosureMissing);
