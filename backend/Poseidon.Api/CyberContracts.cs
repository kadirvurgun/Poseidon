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
// RAD-005: InventoryReview is REVIEW_REQUIRED while any field of InventoryGaps is open, otherwise DECLARED_COMPLETE (filled by a person, never "secure" or "ready").
public sealed record CyberAssetDto(Guid Id, Guid? CompanyId, string State, long Revision, uint Version, CyberAssetContent Content, string EquipmentState, string? EquipmentLabel, DateTimeOffset SavedAt,
    string InventoryReview, string[] InventoryGaps);
// RAD-005 / OP-01: one row of the fleet inventory with its vessel.
public sealed record CyberFleetAssetDto(Guid VesselId, string VesselCode, string VesselName, CyberAssetDto Asset);
// Vessels: the reader's vessels (filter and New). Coverage: VesselScopeLimitExceeded when the vessel list was cut. CanWrite: New is possible on some vessel.
// QA RAD-005 m1/m2: InventoryRule is the approved CYBER_INVENTORY_RULE (null: the company set none). VerificationMaxAgeDays null: no age limit, a last
// check is never "old". DottedVersionsAllowed: a four-part dotted version may be recorded in the software version field.
public sealed record CyberFleetAssetPage(CyberFleetAssetDto[] Items, bool Truncated, string EquipmentState, OperationVesselDto[] Vessels, string[] Coverage, bool CanWrite,
    string[] DeviceClasses, string[] ConnectionStates, string[] Criticalities, CompanyRuleRefDto? InventoryRule = null, int? VerificationMaxAgeDays = null, bool DottedVersionsAllowed = false);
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
    CyberRequiredListDto? Required);
public sealed record CyberControlRevisionDto(long Revision, string State, string Action, string? Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, CyberControlContent Content);
public sealed record CyberControlView(CyberControlDto Control, CyberControlRevisionDto[] History, bool HistoryTruncated, bool CanWrite, bool CanReview);

// SafetyEventId is used only when the case is opened or has no link yet.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberIncidentCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, Guid? SafetyEventId, string? Reason, [property: JsonRequired] CyberIncidentContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberIncidentDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Severity, string? SafetyImpact, string? PrivacyImpact,
    [property: JsonRequired] string Reason, Guid? RuleId = null, RuleAnswer[]? Answers = null, string? Cause = null);
// A prepared step: the answers about the restoration, or about the monitoring, the personal data and the keeping of the records.
// EvidenceIds: all evidence of the case that the author can open, with that of the restoration; only for the restoration.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberIncidentStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, [property: JsonRequired] Guid RuleId, [property: JsonRequired] RuleAnswer[] Answers, string? PrivacyImpact,
    [property: JsonRequired] string Reason, Guid[]? EvidenceIds = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberContainmentCommand([property: JsonRequired] Guid Id, [property: JsonRequired] uint ExpectedVersion, Guid? AssetId, [property: JsonRequired] string TargetKind, [property: JsonRequired] string Effect,
    [property: JsonRequired] string Rationale);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberContainmentReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, [property: JsonRequired] string Reason, Guid? RuleId = null, RuleAnswer[]? Answers = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberOtAuthorizationCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid RuleId, [property: JsonRequired] RuleAnswer[] Answers, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CyberContainmentEffectCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] DateTimeOffset PerformedAt, [property: JsonRequired] string EffectState, [property: JsonRequired] string Note);
// A step that the state allows. Refusal: why it is not possible now for this reader; null: it is possible.
public sealed record CyberStepDto(string Action, string? Refusal);
// The assessment after a step of the case.
public sealed record CyberCaseDetail(string Severity, string SafetyImpact, string PrivacyImpact, string? Cause);
// State: NOT_LINKED, LINKED or WITHHELD. A reader without the safety event right always gets WITHHELD, linked or not.
public sealed record CyberSafetyEventLink(string State, Guid? Id, string? EventNo, string? EventState);
public sealed record CyberIncidentDto(Guid Id, string CaseNo, string State, string Severity, string SafetyImpact, string PrivacyImpact, long Revision, uint Version, CyberIncidentContent Content, bool PreparedByYou,
    CyberSafetyEventLink SafetyEvent, CyberEvidenceDto[] Evidence, bool EvidenceWithheld, DateTimeOffset SavedAt, CompanyRuleRefDto? SeverityRule);
public sealed record CyberIncidentList(Guid VesselId, CyberIncidentDto[] Items, bool Truncated, CyberAssetOption[] Assets, string EvidenceState, CyberOption[] Evidence, string SafetyEventState, CyberOption[] SafetyEvents,
    bool CanWrite, bool CanDecide, CompanyRuleRefDto? SeverityScale, CompanyRuleRefDto? ResponseMethod, CompanyRuleRefDto? ClosureRule);
public sealed record CyberIncidentRevisionDto(long Revision, string State, string Action, string? Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, CyberIncidentContent Content,
    CompanyRuleRefDto? Rule, RuleAnswer[]? Answers, CyberCaseDetail? Detail);
// Request, delivery and effect are separate facts (CYP-011). Delivery never changes: no owning system is connected. EffectState is the word of the person who carried it out.
public sealed record CyberContainmentDto(Guid Id, Guid? AssetId, string TargetKind, string Effect, string Rationale, string State, string Delivery, string EffectState, bool NeedsOt, bool ProposedByYou,
    DateTimeOffset ProposedAt, string? DecisionReason, DateTimeOffset? DecidedAt, uint Version, CyberStepDto[] Steps, bool CaseCorrected, CompanyRuleRefDto? Rule, RuleAnswer[]? Answers, DateTimeOffset? ValidUntil, bool Expired,
    DateTimeOffset? OtAuthorizedAt, string? OtReason, CompanyRuleRefDto? OtRule, RuleAnswer[]? OtAnswers, DateTimeOffset? PerformedAt, string? EffectNote, DateTimeOffset? EndedAt, string? EndReason);
public sealed record CyberIncidentView(CyberIncidentDto Incident, CyberContainmentDto[] Containments, CyberIncidentRevisionDto[] History, bool HistoryTruncated, bool CanWrite, bool CanDecide, CyberStepDto[] Steps);
