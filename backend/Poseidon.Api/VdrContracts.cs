using System.Text.Json.Serialization;
using Poseidon.Domain;

namespace Poseidon.Api;

// PS-VDR-AN-01 §14 (G20) service contract, Phase 1. Closed, strict JSON: unknown fields are refused (400 UNKNOWN_FIELD behaviour of the shared transport).

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrDeviceCommand(uint? ExpectedVersion, [property: JsonRequired] string DeviceStatus, string? StatusReason, DateOnly? StatusSourceDate, Guid? EquipmentId,
    string? Manufacturer, string? Model, string? SerialNo, DateOnly? InstalledOn, string? FileProfile, string? ProfileVersion,
    [property: JsonRequired] VdrPolicy.ChannelSupportItem[] Channels, string? MaintenancePlanRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrApplicabilityCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string State, string? Basis, string? ExemptionRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrTestTaskCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Period, DateOnly? DueOn);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrTestCommand([property: JsonRequired] Guid Id, [property: JsonRequired] DateOnly TestedOn, [property: JsonRequired] string Result, string? Organisation,
    string? CertificateNo, string? EvidenceRef, string? ValidityBasis);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrTaskOpenCommand([property: JsonRequired] Guid Id, Guid? DeviceId, string? PolicyRef, [property: JsonRequired] string Reason, Guid? AssigneeId, DateTimeOffset? DueAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrStatementCommand([property: JsonRequired] Guid Id, [property: JsonRequired] long ExpectedRevision, [property: JsonRequired] string Kind,
    string? OccurredAt, string? Method, string? EvidenceRef, string? Reason, string? AlternativeSource);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrPackageCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid DeviceId, [property: JsonRequired] string Sha256, string? SourceSha256,
    [property: JsonRequired] long ByteCount, [property: JsonRequired] string ContentClass, [property: JsonRequired] string Format, string? SourceVersion, string? RangeFrom, string? RangeTo,
    [property: JsonRequired] string ScanResult, [property: JsonRequired] string LocalRef, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrCopyCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string MappingRevision, [property: JsonRequired] string[] Channels, [property: JsonRequired] string ConsentRef);
public sealed record VdrSampleInput(string Channel, long Seq, string SourceTime, decimal? Value, string? Text, string? Unit, string Quality);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrChunkCommand([property: JsonRequired] int ChunkNo, [property: JsonRequired] VdrSampleInput[] Samples);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrSealCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] int ChunkCount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrEntryCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Source, Guid? TugJobId, string? SourceTime, [property: JsonRequired] string TimeQuality,
    [property: JsonRequired] string Observation, decimal? Value, string? Unit, string? EvidenceRef);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrPackageCheckCommand([property: JsonRequired] Guid PackageId, string? ScanResult, string? ContentClass);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrLinkCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid TugJobId, [property: JsonRequired] string Reason);

public sealed record VdrTimeRule(Guid CopyId, int CorrectionSeconds, string Basis);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrReviewCommand([property: JsonRequired] Guid Id, uint? ExpectedVersion, [property: JsonRequired] Guid[] CopyIds, [property: JsonRequired] VdrTimeRule[] TimeRules,
    [property: JsonRequired] string[] Gaps, [property: JsonRequired] string Observations, string? Limitations);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrReviewDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, string? Reason);

// ---- read models ----
public sealed record VdrTestDto(Guid Id, DateOnly TestedOn, string Result, string? Organisation, string? CertificateNo, string? EvidenceRef, string? ValidityBasis, string CertificateState,
    bool TechnicalReviewRequired, Guid ActorId, DateTimeOffset SavedAt);
public sealed record VdrTestTaskDto(Guid Id, string Period, DateOnly? DueOn, string State, DateTimeOffset CreatedAt);
public sealed record VdrDeviceDto(Guid Id, long Revision, uint Version, string DeviceStatus, string? StatusReason, DateOnly? StatusSourceDate, Guid? EquipmentId, string? Manufacturer,
    string? Model, string? SerialNo, DateOnly? InstalledOn, string? FileProfile, string? ProfileVersion, VdrPolicy.ChannelSupportItem[] Channels, string? MaintenancePlanRef,
    string Applicability, string? ApplicabilityBasis, string? ExemptionRef, Guid? ApplicabilityBy, DateTimeOffset? ApplicabilityAt, string[] Missing, bool AutomaticReading,
    Guid SavedBy, DateTimeOffset SavedAt, string Provenance);
public sealed record VdrDeviceViewDto(Guid VesselId, string VesselName, VdrDeviceDto? Device, VdrTestDto[] Tests, VdrTestTaskDto? OpenTestTask, string TestDueState,
    bool CanEdit, bool CanAssess, string[] Channels, string[] AudioChannels, string[] Methods);
public sealed record VdrFleetRowDto(Guid VesselId, string VesselName, string Kind, string DeviceStatus, string Applicability, DateOnly? LastTestedOn, string? LastResult,
    DateOnly? NextTestDue, string TestDueState, int OpenTasks, int MissingCount);
public sealed record VdrFleetDto(VdrFleetRowDto[] Items, bool CanEdit);

public sealed record VdrStatementDto(Guid Id, long Seq, string Kind, string FromState, string ToState, string? OccurredAtSource, DateTimeOffset? OccurredAtUtc, string? Method,
    string? EvidenceRef, string? Reason, string? AlternativeSource, Guid ActorId, DateTimeOffset SavedAt);
public sealed record VdrTaskDto(Guid Id, Guid? DeviceId, string State, int AttemptNo, Guid? PreviousTaskId, string? PolicyRef, string OpenReason, Guid OpenedBy, DateTimeOffset OpenedAt,
    Guid? AssigneeId, DateTimeOffset? DueAt, long Revision, bool ExceptionReviewed, VdrStatementDto[] Statements, string[] Allowed);
public sealed record VdrPackageDto(Guid Id, Guid DeviceId, string Sha256, string? SourceSha256, string HashBasis, long ByteCount, string ContentClass, string Format, string? SourceVersion,
    string? RangeFrom, string? RangeTo, string ScanResult, string State, string? ErrorCode, bool OnboardOnly, Guid ReceivedBy, DateTimeOffset ReceivedAt, VdrCopyDto[] Copies, string? Intake = null);
public sealed record VdrCopyDto(Guid Id, Guid PackageId, string MappingRevision, string[] Channels, string State, int ChunkCount, int[] Chunks, int SampleCount, int UnmappedCount,
    string? ContentHash, uint Version, DateTimeOffset CreatedAt, DateTimeOffset? SealedAt);
public sealed record VdrEntryDto(Guid Id, string Source, Guid? TugJobId, string? SourceTime, DateTimeOffset? Utc, string TimeQuality, string Observation, decimal? Value, string? Unit,
    string? EvidenceRef, Guid ActorId, DateTimeOffset SavedAt);
public sealed record VdrTugLinkDto(Guid Id, Guid TugJobId, string? JobNumber, Guid? TugVesselId, string? TugName, string Reason, DateTimeOffset LinkedAt);
public sealed record VdrReviewDto(Guid Id, long Revision, Guid? PreviousId, string State, Guid[] CopyIds, VdrTimeRule[] TimeRules, string[] Gaps, string Observations, string? Limitations,
    string Hash, uint Version, Guid AuthorId, DateTimeOffset CreatedAt, DateTimeOffset? SubmittedAt, Guid? ReviewerId, DateTimeOffset? DecidedAt, string? DecisionReason, bool Stale);
public sealed record VdrCaseDto(Guid CaseId, Guid VesselId, string EventNo, string State, string? Category, bool Restricted, VdrDeviceDto? Device, VdrTaskDto[] Tasks,
    VdrPackageDto[] Packages, VdrEntryDto[] Entries, VdrTugLinkDto[] TugLinks, VdrReviewDto[] Reviews, VdrCaseRights Rights, bool AutomaticIntake, bool AiSummary, VdrIntakeDto[] Intakes);
public sealed record VdrCaseRights(bool OpenTask, bool Report, bool Verify, bool ReviewException, bool Import, bool Draft, bool ReviewDecide, bool ReadTimeline);
public sealed record VdrCaseRowDto(Guid CaseId, Guid VesselId, string VesselName, string EventNo, string State, string? Category, bool Restricted, string? TaskState, int Packages, string? ReviewState);
public sealed record VdrCaseListDto(VdrCaseRowDto[] Items);

public sealed record VdrTimelineRowDto(string Kind, Guid SourceId, string Source, string? Channel, DateTimeOffset? Utc, string? SourceTime, int? OffsetMinutes, string TimeQuality,
    decimal? Value, string? Text, string? Unit, string Quality, Guid? TugJobId, string? EvidenceRef, string? Intake = null);
public sealed record VdrTimelineDto(Guid CaseId, DateTimeOffset FromUtc, DateTimeOffset ToUtc, VdrTimelineRowDto[] Items, string? NextCursor, VdrTimelineRowDto[] Unresolved,
    VdrTimelineRowDto[] Summaries, bool ExactOrdering, string[] Gaps);
public sealed record VdrDashboardDto(int AwaitingPreservation, int NotPreserved, int Verified, int NeedingPreservation, decimal? VerifiedRatio, int TestsDue, int TestsDateUnknown,
    int TransferProblems, int TechnicalReviews, DateTimeOffset AsOf, VdrDashboardTaskDto[] Waiting, VdrDashboardTaskDto[] Exceptions);
public sealed record VdrDashboardTaskDto(Guid TaskId, Guid CaseId, Guid VesselId, string VesselName, string EventNo, string State, DateTimeOffset OpenedAt, Guid? AssigneeId);

// ---- PS-VDR-AN-01 phases 2-3 (G22 setting, automatic intake, AI summary) ----
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrSettingProposeCommand([property: JsonRequired] Guid Id, uint? ExpectedApprovedVersion, [property: JsonRequired] VdrPolicy.SettingContent Content, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(VdrSettingProposeCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrSettingDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string ContentHash, [property: JsonRequired] string Decision, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(VdrSettingDecisionCommand); }
// The proposer and the decider are shown only as "me / another person".
public sealed record VdrSettingRevisionDto(Guid Id, long Revision, uint Version, string State, VdrPolicy.SettingContent? Content, string Hash, string ProposalReason, DateTimeOffset ProposedAt,
    bool ProposedByMe, DateTimeOffset? DecidedAt, string? DecisionReason, bool DecidedByMe, bool CanApprove, bool CanReject, bool CanWithdraw, string? ApproveBlockedReason);
// Effective: what is switched on now (the approved content, or everything off). AiBlocker: the first thing other than this setting that keeps the
// AI summary closed (Copilot not configured, provider not allowed, the company's assistant consent switch), or null.
public sealed record VdrSettingsDto(VdrPolicy.SettingContent Effective, VdrSettingRevisionDto? Approved, VdrSettingRevisionDto? Pending, VdrSettingRevisionDto[] History,
    bool CanPropose, bool CanApprove, string? AiBlocker, int MaxIntakeBytes);

// Phase 2: the export travels as base64 inside the shared strict JSON transport. Sha256 is what the onboard agent computed; SourceSha256 what the
// manufacturer tool reported, if anything. LocalRef: where the original stays on board.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrIntakeCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid DeviceId, [property: JsonRequired] string Sha256, string? SourceSha256,
    [property: JsonRequired] string ContentBase64, [property: JsonRequired] string LocalRef)
{ public override string ToString() => nameof(VdrIntakeCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrIntakeDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, string? Note)
{ public override string ToString() => nameof(VdrIntakeDecisionCommand); }
public sealed record VdrIntakeDto(Guid Id, Guid CaseId, Guid VesselId, string VesselName, string EventNo, string State, string? ErrorCode, Guid? PackageId, Guid? CopyId, int SampleCount,
    int ExcludedCount, long ByteCount, string Sha256, DateTimeOffset ReceivedAt, bool ReceivedByMe, DateTimeOffset? DecidedAt, string? DecisionNote, uint Version, bool CanDecide);
public sealed record VdrIntakeListDto(VdrIntakeDto[] Items, bool AutomaticIntake);

// Phase 3: Language is the reader's interface language; the draft is written in it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VdrAiSummaryCommand([property: JsonRequired] string Language)
{ public override string ToString() => nameof(VdrAiSummaryCommand); }
// A cited source: the derived rows of one channel of one copy, or one timeline entry. Nothing of the draft is stored.
public sealed record VdrAiCitationDto(Guid SourceId, string Kind, string Source, string? Channel, DateTimeOffset? FromUtc, DateTimeOffset? ToUtc, string? Intake);
// Status: CopilotChat.Statuses (INCOMPLETE when the length limit cut the draft). Label is always VdrPolicy.AiLabel. RowsWithheld: rows and texts not sent
// (personal statements, unresolved times, observation text without the setting, rows past the limit).
// Partial: rows of the timeline were left out by the limits, so the draft is not a summary of the whole event (withheld text is counted in
// RowsWithheld only). IncompleteReason: CUT (length limit) or UNCITED (no row cited) when Status is INCOMPLETE.
public sealed record VdrAiSummaryDto(string Status, string Label, string Provider, string? Model, string Text, VdrAiCitationDto[] Citations, int RowsSent, int RowsWithheld,
    bool ObservationTextSent, bool UnreviewedIncluded, bool Partial, string? IncompleteReason, DateTimeOffset AnsweredAt);
