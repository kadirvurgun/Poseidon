using System.Text.Json.Serialization;
using Poseidon.Domain;

namespace Poseidon.Api;

// SCREENS-CREW DTOs of the 13.05 crew and competence screens. Every text field is an operator declaration.
public sealed record CompetenceDefinitionContent([property: JsonRequired] string Title, string? Family, string? Statement, bool? Critical, string? VesselTypeScope,
    string? EvidenceType, string? SourceReference, string? RegulatoryReference, int? ValidityMonths, string? Scale)
{
    // Written as one part of the same definition; left out of the request fingerprint when empty, so earlier commands keep theirs.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Knowledge { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EvaluationCriteria { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompetenceDefinitionCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] string Code,
    [property: JsonRequired] CompetenceDefinitionContent Content);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrewPlanningStateCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason);
public sealed record CompetenceDefinitionDto(Guid Id, string Code, string State, long Revision, long? PublishedRevision, uint Version,
    CompetenceDefinitionContent Content, string[] MissingFields, string Provenance, DateTimeOffset SavedAt);
public sealed record CompetencePool(CompetenceDefinitionDto[] Items, bool Truncated, bool CanEdit, bool CanPublish, string[] EvidenceTypes, string[] Qualifications);
public sealed record CompetenceDefinitionRevisionDto(long Revision, string State, string Action, string? Reason, bool ActorIsYou, DateTimeOffset SavedAt, CompetenceDefinitionContent Content);
public sealed record CompetenceUsageDto(Guid VesselId, string VesselName, int Requirements);
public sealed record CompetenceDefinitionView(CompetenceDefinitionDto Definition, CompetenceDefinitionRevisionDto[] History, CompetenceUsageDto[] Usage,
    bool PreparedByYou, bool CanEdit, bool CanPublish);

public sealed record CrewMemberLabel(Guid AssignmentId, Guid PersonId, string? DisplayName, string NameState, string? PositionCode, string? Rank,
    DateOnly? From, DateOnly? To, string Presence);
public sealed record CompetenceStandingRow(Guid AssignmentId, Guid RequirementId, string RequirementType, string Reference, bool Mandatory, string GapState, string Reason,
    DateOnly? CompletedOn, DateOnly? ValidUntil, string? SignOffOutcome, Guid? DefinitionId, string? DefinitionTitle, bool? Critical, long? PublishedRevision,
    Guid? RecordId, string? RequiredLevel, string? CurrentLevel, string? AssessmentMethod, string? RecordReference, string? ObjectiveEvidence, string? DevelopmentAction, string? Notes,
    string? EvidenceLabel, string? AssessorDuty, string? AssessorName, DateTimeOffset? SignedOffAt, string? RenewalRule, string? RequirementRegulatoryReference, string? CompanyStandardReference);
// The published competence behind a requirement, once per definition.
public sealed record CompetenceStandardDto(Guid Id, string? Statement, string? Knowledge, string? EvaluationCriteria, string? EvidenceType, string? Scale, string? VesselTypeScope, int? ValidityMonths,
    string? SourceReference, string? RegulatoryReference);
public sealed record CompetenceManagementView(Guid VesselId, CrewEligibilityWindow Window, CrewMemberLabel[] Members, CompetenceStandingRow[] Rows, CompetenceStandardDto[] Standards, bool Truncated, string[] Qualifications);

public sealed record DutyLedgerDto(Guid Id, Guid AssignmentId, DateTimeOffset CoverageStart, DateTimeOffset CoverageEnd, string State, long Revision, uint Version);
// Verdict: the answer of the approved company rest rule for the period; null while no rule is approved.
public sealed record WorkRestRow(CrewMemberLabel Member, WorkRestResult Result, string Coverage, CrewWorkRestFact? Verdict);
public sealed record WorkRestView(Guid VesselId, DateTimeOffset PeriodStart, DateTimeOffset PeriodEnd, DateTimeOffset AssessedAt, WorkRestRow[] Rows, DutyLedgerDto[] Ledgers,
    bool Truncated, RestRule[] StatedMinimums, string RuleState, string[] WorkCategories, bool CanWrite, bool CanVerify, string[] Qualifications);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DutyLedgerCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] Guid AssignmentId,
    [property: JsonRequired] DateTimeOffset CoverageStart, [property: JsonRequired] DateTimeOffset CoverageEnd, [property: JsonRequired] DutySegment[] Segments, string? SourceReference);
public sealed record DutyLedgerRevisionDto(long Revision, string State, string Action, string? Reason, string Origin, string? SourceReference, bool ActorIsYou, DateTimeOffset SavedAt);
public sealed record DutyLedgerView(DutyLedgerDto Ledger, DutySegment[] Segments, long UncoveredSeconds, DutyLedgerRevisionDto[] History, bool PreparedByYou, bool CanWrite, bool CanVerify);

public sealed record CrewEligibilityRow(CrewMemberLabel Member, string State, CrewEligibilityReason[] Reasons, CrewRequirementGap[] Gaps);
public sealed record CrewRequirementOption(Guid Id, Guid PositionId, string RequirementType, string Reference);
public sealed record CrewEligibilityView(Guid VesselId, CrewEligibilityWindow Window, CrewEligibilityRow[] Rows, CrewRequirementOption[] Requirements, bool Truncated,
    string Authority, string[] Qualifications);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmergencyDutyCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] string Scenario, [property: JsonRequired] string DutyCode,
    string? Duty, string? AssemblyPoint, Guid? PrimaryAssignmentId, Guid? SubstituteAssignmentId, Guid? RequirementId, string? VacancyReason, [property: JsonRequired] string Status);
public sealed record EmergencyDutyDto(Guid Id, string Scenario, string DutyCode, string? Duty, string? AssemblyPoint, Guid? PrimaryAssignmentId, Guid? SubstituteAssignmentId,
    Guid? RequirementId, string? VacancyReason, string Status, long Revision, uint Version, string Result, EmergencyRoleCheck[] Checks);
public sealed record EmergencyRoleView(Guid VesselId, CrewEligibilityWindow Window, EmergencyDutyDto[] Duties, CrewMemberLabel[] Members, CrewRequirementOption[] Requirements,
    bool Truncated, bool CanWrite, string[] Qualifications);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RotationPlanCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] Guid PersonId, Guid? CurrentAssignmentId,
    Guid? OutgoingAssignmentId, Guid? PositionId, [property: JsonRequired] string PlanningReason, DateOnly? PlannedReliefOn, DateOnly? ProposedFrom, DateOnly? ProposedTo,
    int? TravelLeadDays, string? Notes);
public sealed record RotationPlanDto(Guid Id, Guid PersonId, string? DisplayName, string NameState, Guid? CurrentAssignmentId, Guid? OutgoingAssignmentId, Guid? PositionId,
    string PlanningReason, DateOnly? PlannedReliefOn, DateOnly? ProposedFrom, DateOnly? ProposedTo, int? TravelLeadDays, string? Notes, string State, string? StateReason,
    string[] MissingFields, bool PreparedByYou, long Revision, uint Version, DateTimeOffset SavedAt);
// 52.01 paragraph:1946-1980. The approver answers the handover rule and names every unknown source that is accepted; the reason explains it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RotationApprovalCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid RuleId, [property: JsonRequired] RuleAnswer[] Answers, [property: JsonRequired] string[] AcceptedUnknown,
    [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RotationApplyCommand([property: JsonRequired] uint ExpectedVersion);
// Refusal: why the step is closed now; null when it is open for this person.
public sealed record RotationStepDto(string Action, string? Refusal);
public sealed record RotationRevisionDto(long Revision, string Action, string State, string? Reason, bool ActorIsYou, DateTimeOffset SavedAt, Guid? PositionId, string PlanningReason, DateOnly? PlannedReliefOn, DateOnly? ProposedFrom,
    DateOnly? ProposedTo, int? TravelLeadDays, string? Notes, CompanyRuleRefDto? Rule, RuleAnswer[]? Answers, CrewRotationPolicy.Source[]? Sources);
public sealed record RotationPlanDetail(Guid VesselId, RotationPlanDto Plan, CrewRotationPolicy.Source[] Sources, CompanyRuleRefDto? HandoverRule, DateTimeOffset? ApprovalValidUntil, Guid? AssignmentId, RotationStepDto[] Steps, RotationRevisionDto[] History);
public sealed record RotationAssignmentOption(Guid AssignmentId, Guid PersonId, Guid VesselId, string VesselName, string? DisplayName, string NameState, string? PositionCode,
    DateOnly? From, DateOnly? To, DateOnly? ContractEndDate);
public sealed record CrewPositionOption(Guid Id, string Code, string? Rank);
public sealed record RotationPlanView(Guid VesselId, RotationPlanDto[] Plans, RotationAssignmentOption[] Assignments, CrewPositionOption[] Positions, bool Truncated,
    bool CanWrite, bool CanReview, string[] PlanningReasons, CompanyRuleRefDto? HandoverRule, string[] Qualifications);

public sealed record OcimfCertificateDto(string? TypeReference, string? StcwReference, string? TankerRelevance, DateOnly? ExpiryDate, string Status);
public sealed record OcimfMatrixRow(CrewMemberLabel Member, int? DeclaredDaysOnVessel, int? DeclaredDaysInScope, string ExperienceState, string? DeclaredSeaServiceMonths,
    string? DeclaredTankerMonths, string? DeclaredCompanyMonths, string CertificateState, OcimfCertificateDto[] Certificates);
public sealed record OcimfMatrixView(Guid VesselId, string VesselName, DateOnly MatrixDate, OcimfMatrixRow[] Rows, bool Truncated, string RuleState,
    string[] UnavailableFields, string[] Qualifications);
