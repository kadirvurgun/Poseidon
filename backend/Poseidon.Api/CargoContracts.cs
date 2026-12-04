using System.Text.Json.Serialization;
using Poseidon.Domain;

namespace Poseidon.Api;

// SCREENS-CARGO DTOs (62.03; 61.02 §17). Every value is a declaration of the account that saved it, never a confirmed classification.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CargoCaseCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] CargoContent Content);
// Cause only with REQUEST_RETRACTION.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CargoStateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Cause, string? Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CargoReviewCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Result, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CargoObservationCommand([property: JsonRequired] Guid Id, [property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Kind, [property: JsonRequired] string Outcome,
    [property: JsonRequired] string Description, [property: JsonRequired] DateTimeOffset ObservedAt, Guid? Supersedes);

public sealed record CargoOption(Guid Id, string Label);
// Details and Logistics are null for a reader without that right. A null part is withheld, it is not empty.
public sealed record CargoContentDto(string Code, string CargoName, string Form, string DeclaredBy, DateTimeOffset? DeclaredAt, CargoDetails? Details, CargoLogistics? Logistics);
// Result: NOT_READY or UNKNOWN. Applicability: always UNRESOLVED. Classification: the review of the submitted version, null while there is none.
// LinksWithheld: voyages or documents may be linked that this reader cannot open. AuthoredByYou/ObservedByYou: this account can never decide here.
public sealed record CargoCaseDto(Guid Id, string State, string? RetractionCause, long VersionNo, long Revision, uint Version, CargoContentDto Content, string[] MissingFields, string Result, string[] Reasons,
    string Applicability, string? Classification, bool LinksWithheld, bool AuthoredByYou, bool ObservedByYou, bool CanEdit, DateTimeOffset SavedAt);
public sealed record CargoRights(bool Details, bool Logistics, bool Write, bool Submit, bool Observe, bool VerifyClassification, bool ReviewObservation, bool VerifyRetraction);
public sealed record CargoCaseList(Guid VesselId, CargoCaseDto[] Items, bool Truncated, CargoOption[] Voyages, CargoOption[] Documents, CargoRights Rights, string[] MissingSources);

public sealed record CargoCaseRevisionDto(long Revision, long VersionNo, string State, string Action, string? Cause, string? Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt, CargoContentDto? Content);
public sealed record CargoReviewDto(long VersionNo, string Result, string Reason, Guid ActorId, bool ActorIsYou, DateTimeOffset SavedAt);
public sealed record CargoObservationDto(Guid Id, long VersionNo, string Kind, string Outcome, string Description, DateTimeOffset ObservedAt, Guid? Supersedes, Guid? CorrectedBy, Guid ActorId, bool ActorIsYou,
    DateTimeOffset SavedAt, CargoReviewDto? Review);
// Observations and ClassificationReviews are null for a reader without the detail right.
public sealed record CargoCaseView(CargoCaseDto Case, CargoCaseRevisionDto[] History, bool HistoryTruncated, CargoObservationDto[]? Observations, CargoReviewDto[]? ClassificationReviews, CargoRights Rights);

// 61.02 §17: what is recorded on the ship. The screen gives no emergency, medical or chemical advice and records nothing.
public sealed record CargoLinkedDocument(Guid Id, string Code, string Title, long? CurrentRevision, string Href);
public sealed record DangerousGoodsResponseView(Guid VesselId, CargoCaseDto[] Items, bool Truncated, CargoLinkedDocument[] Documents, bool DetailAccess, bool LogisticsAccess, bool DocumentAccess, string[] MissingSources,
    bool HumanCoordinationRequired);
