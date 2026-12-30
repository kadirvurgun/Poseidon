using System.Collections.Frozen;

namespace Poseidon.Persistence;

// Fixed technical metadata only. No request values, clinical facts or decision content.
// Changes require matching endpoint behavior and real database audit coverage.
public static class SecurityEventCodes
{
    public static IReadOnlySet<string> Actions { get; } = new string[]
    {
        "RequestValidation", "AccessDenied", "Applicability", "ApplicabilityCommand", "ApplicabilityCurrentRead", "CertificateRead", "CertificateCommand", "CertificateExtraction", "DowntimeRead", "DowntimeCommand", "DowntimeOriginRead", "WorkOrderRead", "WorkOrderCommand", "WorkOrderPlanOriginRead", "DefectRead", "DefectCommand", "DefectAssetContextRead",
        "ApplicabilityHistory", "ApplicabilityRead", "ApplicabilitySimulation", "AuditDetail",
        "AuditQuery", "AuditRevision", "CompaniesRead", "CompanyCreate",
        "CompanyUpdate", "ControlEvidence", "ControlEvidenceCommand", "ControlEvidenceRead",
        "ControlEvidenceReplay", "ControlOrphans", "ControlOwners", "CredentialRead", "CredentialOfflineSnapshotRead",
        "CredentialSave", "CrewCatalog", "CrewCatalogRead", "CrewCurrentAssignmentRead",
        "CrewHistory", "CrewPositions", "CrewProfile", "CrewProfileHistory",
        "CrewProfileRead", "CrewProfileSave", "CrewRead", "CrewSave",
        "DirectoryWrite", "EquipmentRead", "EquipmentSave", "EquipmentStatusChange", "FileAccessIssue",
        "FileDetail", "FileDownload", "FileList", "FileRequest",
        "HumanReview", "HumanReviewCommand", "HumanReviewReplay", "HumanTraceRead",
        "ImportRead", "ImportReport", "ImportSave", "Login",
        "Logout", "MaintenanceObservation", "MaintenanceObservationCapture", "MaintenanceObservationRead",
        "MaintenanceObservationRevoke", "MaintenanceJobRead", "MaintenanceJobCommand", "MaintenanceRead", "MaintenanceSave", "OfflineConflictRead",
        "OfflineHistory", "OfflineInventory", "OfflineRequest", "ProfileHistory",
        "ProfileRead", "ProfileSave", "RegisterHistory", "RegisterList", "RequirementList", "RequirementRead",
        "RegisterRead", "RegisterSave", "RegulatoryQualification", "RegulatoryQualificationRead",
        "RegulatorySourceBytesRead", "RuleCapabilities", "RulesRead", "Session",
        "TodayRead", "TodayWhyRead", "MetricCatalogRead", "MetricScalarRead", "ExecutiveDashboardRead", "CommandDashboardRead", "RegulatoryScreenRead", "StandardReportRead", "StandardReportExport", "CrewRestRecordExport", "TenantDefinitionRead", "TenantDefinitionCommand", "DynamicFieldValuesRead", "DynamicFieldValuesCommand", "ReportDefinitionRead", "ReportDefinitionCommand", "ReportDefinitionExport", "TenantBrandingRead", "TenantBrandingCommand", "TenantLogoRead", "TugRead", "TugSave",
        "VesselCreate", "VesselUpdate", "VesselsRead", "VesselStatusChange", "VesselDelete", "VesselRegistryRead", "WorkspaceRead",
        // MD-03 company registry grid (read-only; the status change is the HR legal-entity command).
        "CompanyRegistryRead",
        // MD-02 tenant classification catalogs (fleet groups, vessel types) and the vessel assignment.
        "FleetGroupRead", "FleetGroupCreate", "FleetGroupUpdate", "FleetGroupStatusChange", "FleetGroupDelete",
        "VesselTypeRead", "VesselTypeCreate", "VesselTypeUpdate", "VesselTypeStatusChange", "VesselTypeDelete", "VesselClassificationChange",
        // MD-01 registry particulars (IMO, MMSI, call sign, tonnages, build year, port of registry, bollard pull).
        "VesselParticularsChange",
        // RAD-006 vessel identity history (declared, append-only).
        "VesselIdentityRecord", "VesselIdentityRead",
        // MD-04 tenant part catalog.
        "PartCatalogRead", "PartCatalogCreate", "PartCatalogUpdate", "PartCatalogStatusChange", "PartCatalogDelete",
        // MD-03 tenant training type catalog.
        "TrainingTypeRead", "TrainingTypeCreate", "TrainingTypeUpdate", "TrainingTypeStatusChange", "TrainingTypeDelete",
        // MD-03 tenant equipment type catalog.
        "EquipmentTypeRead", "EquipmentTypeCreate", "EquipmentTypeUpdate", "EquipmentTypeStatusChange", "EquipmentTypeDelete",
        // SET-01 first-time setup checklist (read-only).
        "SetupChecklistRead",
        // RAD-012 emission regulation applicability (read-only).
        "EmissionApplicabilityRead",
        // RAD-007-S1 photo reading drafts: list/read, commands, the AI step and which service got which photo task.
        "PhotoReadingRead", "PhotoReadingCommand", "PhotoReadingVision", "PhotoReadingSend",
        // RAD-007-S2 photo defect drafts: the same four steps.
        "PhotoDefectRead", "PhotoDefectCommand", "PhotoDefectVision", "PhotoDefectSend",
        // RAD-007-S3 photo nameplate drafts: the same four steps.
        "PhotoNameplateRead", "PhotoNameplateCommand", "PhotoNameplateVision", "PhotoNameplateSend",
        // RAD-008-S1 remote operations: overview/intervention read, person commands, profile configuration and integration ingestion.
        "RemoteOperationRead", "RemoteOperationCommand", "RemoteOperationConfigure", "RemoteOperationIngest",
        "WorkspaceSearch", "SystemHealthRead", "NotificationRead", "NotificationCommand", "VdrRead", "VdrCommand", "VdrAiSummary", "VdrAiSend", "DueNoticeRead", "DueNoticeCommand", "WebPushRead", "WebPushCommand", "ComplianceWorkspaceRead", "CriticalStateRead", "DailyOfflineRead", "DailyOfflineRequest", "DailyOperationsRead", "DailyOperationsCommand", "DailyReviewRead", "DailyReviewCommand", "ShipOperationsRead", "ShipRecordRead", "ShipRecordCommand", "ShipRecordExport", "ShipOperationsCommand",
        "TugAssignmentRead", "TugAssignmentCommand", "TugReadinessRead", "TugReadinessDecision", "TugEquipmentRead", "TugEquipmentCommand", "TugCrewReadinessRead",
        "TowagePlanRead", "TowagePlanCommand", "TowageBriefingRead", "TowageBriefingCommand", "HighRiskWorkRead", "PermitRead", "PermitCommand",
        "SafetyEventRead", "SafetyEventCommand", "SafetyEventOfflineRead", "SafetyEventOfflineRequest",
        "TowageExecutionRead", "TowageExecutionCommand", "TugDailyLogRead", "TugDailyLogCommand", "DrydockRead", "DrydockCommand",
        "TugOperationHistoryRead", "TugDirectoryRead", "TugJobRecordRead", "TugClosureCommand", "TugOperationsOfflineRead", "TugOperationsOfflineCommand",
        "ParameterRead", "ParameterCommand", "HrRead", "HrCommand", "RewardRead", "RewardCommand", "MembershipRead", "MembershipCommand", "SessionRevalidation", "MembershipInvitation",
        "ControlledDocument", "ControlledDocumentRead", "ControlledDocumentOfflineSnapshotRead", "ControlledDocumentCommand", "ControlledDocumentReplay",
        "SyncOperationRead", "SyncConflictList", "SyncConflictReview", "SyncConflictScope", "OfflinePolicySettingRead", "OfflinePolicySettingCommand",
        "ApplicabilityOverrideRead", "ApplicabilityOverrideCommand", "ApplicabilityOverrideReplay", "ComplianceControlCandidateCommand", "ComplianceControlCandidateReplay",
        "ControlLifecycleRead", "ControlLifecycleCommand", "ControlLifecycleReplay", "ControlSupportingEvidenceRead", "HumanReviewRead",
        "DailyEngineReferenceRead", "DailyEngineReferenceCommand",
        "TugLifecycle",
        "FinanceRead", "FinanceCommand", "FinanceSettingRead", "FinanceSettingCommand", "SupplierPortalLinkRead", "SupplierPortalLinkCommand", "SupplierPortal",
        "PayrollRead", "PayrollCommand", "PayrollSelfRead", "PayrollSelfCommand",
        "RiskAssessmentRead", "RiskAssessmentCommand", "RiskTemplateRead", "RiskTemplateCommand", "SafetyWorkRead", "SafetyRegisterRead", "SafetyRecordRead", "SafetyRecordCommand", "CompanyRuleRead", "CompanyRuleCommand", "CopilotRead", "CopilotAnswer", "CopilotSend", "CopilotModel", "CustomerValueRead", "CustomerValueCommand", "SafetyCultureRead", "SafetyCultureCommand", "LearningCardRead", "LearningCardCommand", "SafetyControlsRead", "FleetSafetyRead", "ControlStatusRead", "SafetyImpactRead", "MocRead", "MocCommand", "ManagementReviewRead", "ManagementReviewCommand", "IntegrationDefinitionRead", "IntegrationDefinitionCommand", "RecommendationRead", "RecommendationCommand", "RecognitionRead", "RecognitionCommand", "IdeaRead", "IdeaCommand", "SupplierRead", "SupplierCommand", "SupplyChoiceRead", "StockRead", "StockCommand", "PurchasingRead", "PurchasingCommand", "PurchaseLimitRead", "PurchaseLimitCommand", "RiskReviewRead", "RiskReviewCommand", "SmsReviewRead", "SmsReviewCommand", "EmissionFactorRead", "EmissionFactorCommand", "EmissionReportRead", "EmissionReportCommand", "CrewAppraisalRead", "CrewAppraisalCommand", "AppraisalTemplateRead", "AppraisalTemplateCommand", "TugWeatherRead", "TugWeatherCommand",
        "WorkflowDefinitionRead", "WorkflowDefinitionCommand", "WorkflowRunRead", "WorkflowRunCommand", "IntegrationRunRead", "IntegrationRunCommand",
        "DefectLifecycleRead", "DefectLifecycleCommand", "ServiceReportRead", "ServiceReportCommand", "PmsCommandCenterRead", "MaintenanceHistoryRead", "AssetReliabilityRead", "ReliabilityAnalyticsRead",
        "PreSurveyRead", "PreSurveyCommand", "SurveyPlannerRead",
        "WorkOrderExecutionRead", "WorkOrderExecutionCommand", "WorkOrderOfflineRead", "WorkOrderOfflineRequest",
        "CriticalSpareRead", "CriticalSpareCommand", "TechnicalRequisitionRead", "TechnicalRequisitionCommand",
        "CredentialVerificationRead", "CredentialVerificationCommand", "CrewCompetenceRead", "CrewCompetenceCommand", "SafeManningRead", "SafeManningCommand",
        "CompetencePoolRead", "CompetencePoolCommand", "CrewEligibilityRead", "CrewWorkRestRead", "CrewWorkRestCommand", "CrewEmergencyRoleRead", "CrewEmergencyRoleCommand",
        "CrewRotationRead", "CrewRotationCommand", "OcimfMatrixRead",
        "MeasurementRead", "MeasurementCommand", "MaintenancePostponementRead", "MaintenancePostponementCommand", "ReadinessChangeRead", "ReadinessChangeCommand",
        "DepartureReadinessRead", "DepartureSignoffCommand",
        // SCREENS-VOYAGE.
        "WatchHandoverRead", "WatchHandoverCommand", "VoyageRead", "VoyageCommand", "RecordReferenceRead", "ArrivalAssessmentRead", "ArrivalAssessmentCommand",
        // UX-OPS-REMOVE.
        "RecordCancellationRead", "RecordCancellationCommand",
        // SCREENS-CYBER.
        "CargoCaseRead", "CargoCaseCommand", "DangerousGoodsResponseRead",
        "CyberAssetRead", "CyberAssetCommand", "CyberControlRead", "CyberControlCommand", "CyberIncidentRead", "CyberIncidentCommand",
        "RegulatoryReviewRead", "RegulatoryReviewCommand",
        // S9 WP-C DEV-062 / DEV-114.
        "VoiceDraftRead", "VoiceDraftCommand", "VoiceDraftTranscription", "ControlledDocumentContentAccess",
        // S10 WP-A DEV-064 / DEV-065 / DEV-113.
        "AuditPackRead", "AuditPackCommand", "DataTrustRead", "AssuranceRead", "AssuranceCommand",
        // S10 WP-C DEV-066 certificate renewal offline draft capture.
        "CertificateRenewalOfflineRead", "CertificateRenewalOfflineRequest",
        // OFF-05 (RAD-001-AC2) permit-to-work offline draft / measurement capture.
        "PermitToWorkOfflineRead", "PermitToWorkOfflineRequest",
        // OFF-06 (RAD-001-AC3) risk assessment offline draft capture.
        "RiskAssessmentOfflineRead", "RiskAssessmentOfflineRequest",
        // S11 WP-A DEV-069 / DEV-070.
        "ImportProvenanceRead", "ImportReconciliationRead", "ImportReconciliationCommand",
        // S11 WP-B DEV-072.
        "PilotMetricsRead", "PilotMetricsCommand",
        // S11 WP-D DEV-074/094/075.
        "UatRead", "UatCommand", "PilotGateRead", "PilotGateCommand",
        // Pilot program kit DEV-076/077/078/079/095/096/121.
        "PilotProgramRead", "PilotProgramCommand",
        // IDENTITY-LOCAL-01 built-in identity provider.
        "PasswordSignIn", "ExternalSignIn", "MfaChallenge", "MfaEnrollment", "PasswordChange", "PasswordReset", "EmailVerification",
        "AccountLockout", "SessionRevoke", "Impersonation", "IdentityAdministration", "IdentityPolicy", "IdentityProviderAdministration",
        "AccountProfile", "UserGroupAdministration", "TenantAdministration",
        // IDENTITY-LOCAL-01 WP-C: the signed-in user links / unlinks an external identity.
        "ExternalLink",
        // UXF-06 usage health (counts of sign-ins and audited changes; no record content).
        "UsageHealthRead",
        // UXF-02: AI translation of definition texts and its tenant switch.
        "AiSettingRead", "AiSettingCommand", "AiTranslation",
        // UXF-05 integration profiles (grid, form, connection test).
        "IntegrationProfileRead", "IntegrationProfileCreate", "IntegrationProfileUpdate", "IntegrationProfileStatusChange", "IntegrationProfileDelete", "IntegrationProfileTest",
        // UXF-10 notification escalation rules (grid, form).
        "EscalationRuleRead", "EscalationRuleCreate", "EscalationRuleUpdate", "EscalationRuleDelete",
        // NP-08 public read API keys (grid, issue, revoke), ERP mapping templates and every public API request; NP-15 AIS reads.
        "ApiKeyRead", "ApiKeyCommand", "PublicApiRead", "ErpTemplateRead", "AisRead",
        // NP-06 crew self-service: the own profile and commands, and the HR review of drafts and correction requests.
        "CrewSelfServiceRead", "CrewSelfServiceCommand", "CrewSelfServiceReviewRead", "CrewSelfServiceReviewCommand",
    }.ToFrozenSet(StringComparer.Ordinal);
    public static IReadOnlySet<string> Results { get; } = ((string[])
    [
        "Attempted", "Authorized", "Denied", "Failed", "equipment_differs_from_plan", "job_differs_from_plan", "asset_context_stale", "plan_context_stale", "origin_context_stale",
        "Invalid", "NotFound", "SetupRequired", "Success", "Unavailable",
        // B1: a new operational record on a retired vessel (AccessDenied; Startup maps VesselRetiredException).
        "vessel_retired",
        // UX-OPS-REMOVE: why an operational record is not cancelled, and a step on a cancelled record (AccessDenied; Startup maps RecordCancelledException).
        .. Poseidon.Domain.RecordCancellationPolicy.Refusals,
        // RAD-004: an onboard declaration whose six assignment factors do not all PASS (CrewSave).
        "crew_assignment_not_eligible",
        // RAD-004: an onboard declaration (or one whose position is cleared) has no position, so it can never be eligible.
        "crew_assignment_position_required",
        // RAD-004 Advisory gate (CrewAssignmentPolicy.SuitabilityGate): the save went on although the result was not ELIGIBLE.
        "crew_assignment_not_eligible_advisory",
        // MD-01 registry particulars: the IMO number is already recorded on another vessel of the tenant.
        "duplicate_imo",
        // RAD-006 identity history: a correction names an entry that is already corrected, or one of another vessel/attribute.
        "identity_entry_superseded", "identity_entry_mismatch",
        // MD-04 equipment lifecycle: a refused state transition (found 13.12.2026 by the local Fail helper scan; was a 503).
        "transition_not_allowed",
        // MD-03 training types: the code of a referenced type cannot change (text references would break).
        "code_in_use",
        // MD-03 remainder: a deactivated training type chosen anew on a matrix requirement or HR training plan item.
        "training_type_inactive",
        // MD-03 equipment types: a deactivated equipment type chosen anew on an equipment record.
        "equipment_type_inactive",
        "Unauthenticated", "acknowledgment_role_required", "assignment_policy_denied", "attestation_authority_changed",
        "attestation_policy_mismatch", "authoritative_evaluation_unavailable", "catalog_authority_changed", "catalog_version_reused",
        "catalog_incomplete", "invalid_transition", "command_outcome_withheld",
        "clean_file_unavailable", "command_reuse_conflict", "conflict_changed", "construction_record_required",
        "construction_record_unavailable", "csrf_invalid", "current_evaluation_requires_server_time", "decision_content_required",
        "decision_type_gate_unavailable", "duplicate_code", "duplicate_lineage", "enrollment_limit",
        "evaluation_lineage_unavailable", "evaluation_unavailable", "example_rule_not_admissible", "field_policy_denied",
        "file_attempt_conflict", "file_attempt_frozen", "file_bytes_unavailable", "file_capability_invalid", "file_limit_reached",
        "file_integrity_unavailable", "ocr_capability_unavailable", "file_quarantined_or_unknown", "file_settings_unavailable", "file_type_or_size_invalid",
        "file_upload_not_accepted",
        "historical_outcome_unavailable", "human_acknowledgment_required", "human_authority_required", "human_catalog_authority_required",
        "idempotency_key_reused", "immutable_context", "immutable_file_reference", "immutable_position_conflict",
        "immutable_review_content", "incomplete_rule", "independent_catalog_authority_required", "input_review_required",
        "input_version_conflict", "invalid_as_of", "invalid_author_contract", "invalid_catalog",
        "invalid_device_proof", "invalid_fact_attestation", "invalid_file_metadata", "invalid_idempotency_key",
        "invalid_key_enrollment", "invalid_lineage", "invalid_offline_command", "invalid_offline_page",
        "invalid_offline_resolution", "invalid_query", "invalid_request", "invalid_review_request",
        "invalid_rule", "invalid_rule_set", "known_profile_value_required", "lineage_conflict",
        "lineage_unavailable", "linked_resource_unavailable", "linked_version_conflict", "observation_policy_denied",
        "offline_command_reused", "offline_conflict_changed", "offline_hash_mismatch", "offline_key_proof_denied",
        "offline_authority_withdrawn", "offline_capture_outside_lease",
        "offline_policy_denied", "offline_recovery_required", "offline_resolution_exists", "offline_retry",
        "owner_unavailable", "owning_context_changed", "owning_document_author_required", "owning_document_verifier_required",
        "owning_verification_requires_independent_evaluation", "permission_denied", "profile_context_conflict", "profile_unavailable",
        "protected_storage_unavailable", "qualified_evaluation_required", "qualified_source_required", "reauthorization_required",
        "request_limit", "resource_not_found", "resource_unavailable", "review_context_changed",
        "rule_identity_immutable", "rule_unavailable", "rule_version_mismatch", "separation_of_duties", "self_authorization", "required_fields_missing", "resource_in_use", "code_already_used", "duty_period_overlap", "period_outside_assignment",
        "service_unavailable", "source_admission_pending", "source_assertion_not_admitted", "source_authority_mismatch",
        "source_contract_changed", "source_integrity_unavailable", "source_owner_authority_required", "source_revision_changed",
        "source_revision_unavailable", "submission_required", "submitted_content_changed", "superseding_rule_unavailable",
        "trace_reader_required", "tug_capability_context_unavailable", "validation_failed", "verification_unavailable",
        "terminal_review", "source_admission_and_signature_unavailable", "pending_required",
        "invalid_reason", "invalid_state", "expiry_not_due", "supersession_not_proven", "freshness_review_required",
        "version_conflict", "invalid_qualification_transition",
        "hierarchy_cycle", "measurement_definition_invalid", "reading_out_of_range", "reading_precision_unsupported", "counter_decreasing",
        "reading_out_of_order", "original_due_unavailable", "postponement_not_allowed", "postponement_deadline_not_after_due",
        "postponement_deadline_not_after_previous", "postponement_extension_exceeds_policy", "postponement_policy_unconfigured",
        "risk_review_required", "postponement_pending", "independent_reviewer_required",
        "sof_finalized", "sof_record_incomplete", "sof_references_not_acknowledged", "downtime_record_incomplete", "downtime_lifecycle_locked",
        "incomplete_qualification", "acceptance_trigger_required", "impact_review_required",
        "second_person_required", "transition_evidence_required", "primary_source_required",
        "hr_position_code_duplicate", "hr_position_definition_inactive", "hr_training_item_open", "training_schedule_incomplete", "hr_account_link_exists", "hr_account_not_linked", "hr_account_unavailable", "hr_attendance_disputed", "hr_attendance_import_invalid", "hr_checklist_exists", "hr_checklist_not_configured", "hr_checklist_not_started", "hr_checklist_open", "hr_checklist_process_fixed", "hr_checklist_rule_ambiguous", "hr_checklist_step_required", "hr_department_head_exists", "hr_department_not_active", "hr_leave_accrual_changed", "hr_leave_accrual_current", "hr_leave_accrual_open", "hr_leave_opening_after_accrual", "hr_leave_opening_required", "hr_leave_rule_ambiguous", "hr_leave_rule_missing", "hr_placement_manager_circular", "hr_placement_manager_unavailable", "hr_placement_open", "hr_placement_start_earlier", "hr_rule_code_duplicate", "hr_rule_inactive", "hr_rule_kind_exists", "hr_rule_period_overlap", "hr_rule_revision_open", "hr_rule_start_not_later", "hr_shift_absence_confirmed", "hr_shift_attendance_missing", "hr_shift_attendance_open", "hr_shift_case_exists", "hr_shift_case_open", "hr_shift_case_stale", "hr_shift_not_started", "hr_shift_pattern_empty", "hr_shift_period_closed", "hr_shift_period_running", "hr_work_time_rule_ambiguous", "hr_work_time_rule_missing", "hr_work_time_violation", "hr_shift_time_invalid", "hr_shift_local_ambiguous", "hr_shift_limit", "hr_shift_unfilled", "hr_shift_roster_empty", "hr_attendance_open", "hr_attendance_outside_shift", "hr_shift_revision_open", "hr_shift_template_code_duplicate", "hr_shift_template_inactive", "hr_shift_department_inactive", "hr_shift_roster_overlap", "hr_shift_duplicate", "hr_shift_started", "hr_shift_overlap", "hr_shift_not_published", "hr_attendance_exists", "hr_shift_person_unavailable", "hr_attendance_conflict", "outside_effective_dates", "superseding_rule_required", "hr_reference_incomplete", "hr_identifier_duplicate", "hr_department_code_duplicate", "hr_department_cycle", "hr_department_has_children", "hr_department_parent_inactive", "hr_effective_in_future", "hr_change_set_required", "hr_role_overlap", "hr_employee_no_overlap", "hr_person_not_verified", "hr_legal_entity_inactive", "hr_employer_role_missing", "hr_employment_not_active", "hr_period_outside_employment", "hr_operator_path_missing", "hr_assignment_overlap", "hr_active_assignment_at_exit", "hr_actual_exists", "hr_event_conflict", "hr_employment_outside_legal_entity", "hr_leave_type_code_duplicate", "hr_leave_type_inactive", "hr_leave_overlap", "hr_leave_started", "hr_leave_not_approved", "hr_leave_minutes_required", "hr_leave_balance_not_configured", "hr_leave_balance_insufficient", "hr_leave_before_opening", "hr_leave_opening_exists", "hr_leave_mode_without_balance", "hr_absence_overlap", "hr_contract_type_code_duplicate", "hr_contract_type_inactive", "hr_contract_code_duplicate", "hr_contract_previous_not_active", "hr_contract_renewal_start", "hr_contract_successor_open", "hr_contract_evidence_missing", "hr_contract_evidence_not_verified", "hr_contract_overlap", "hr_contract_end_outside_period", "hr_impact_changed", "hr_exit_plan_required", "hr_exit_plan_open", "hr_exit_end_reached", "hr_transfer_reserved", "hr_transfer_other_person", "hr_transfer_same_company", "hr_transfer_target_not_draft", "hr_transfer_checklist_missing", "hr_employment_outside_employer_role", "last_admin", "identity_unavailable", "self_modification", "configuration_managed", "publisher_is_author", "self_elevation", "publisher_not_human", "automated_role_level", "role_draft_exists", "role_draft_missing", "role_grants_empty", "role_not_published", "role_content_changed", "role_code_taken", "role_limit_reached", "role_already_assigned", "role_not_assigned", "role_synthetic", "role_retired", "role_in_use", "role_system", "exceeds_grantor_authority", "self_approved_by_system_administrator", "membership_inactive", "invitation_unavailable", "invitation_closed", "invitation_expired", "invitation_subject_mismatch", "invitation_token_invalid",
        "legal_hold_active", "legal_hold_not_active", "retention_not_elapsed", "retention_unconfigured", "intake_not_released",
        "document_disposed", "document_disposal_pending", "precondition_required",
        "active_use_open", "revision_older_than_effective",
        "invalid_metric_query", "invalid_metric_scope", "metric_not_found", "report_dataset_not_active", "report_row_limit_exceeded",
        "owner_field_not_writable", "invariant_not_writable", "alias_read_only", "family_not_writable", "type_mismatch", "out_of_range",
        "unresolved_reference", "scenario_mismatch", "scope_not_allowed", "selector_invalid", "definition_version_mismatch", "effective_from_in_past",
        "pending_change_exists", "offline_policy_setting_unreadable", "ambiguous_selection", "synthetic_not_approvable",
        "tug_assignment_scope_stale", "tug_assignment_active_exists", "tug_go_not_permitted", "tug_authority_required", "assessment_stale",
        "towage_record_incomplete", "towage_plan_not_approved",
        "safety_event_incomplete", "safety_record_incomplete", "sms_review_incomplete", "emission_factor_incomplete", "emission_report_incomplete", "emission_report_overlap", "emission_factor_draft_exists", "person_link_required_to_decide", "writer_person_link_required", "appraisal_template_incomplete", "appraisal_incomplete", "appraisal_exists", "appraisal_appraiser_active", "appraisal_paper_before_share", "appraisal_witness_not_independent", "sms_review_period_exists", "sms_review_evidence_required", "appraisal_person_not_on_vessel", "appraisal_rank_not_covered", "appraisal_training_planned", "person_link_required", "sms_review_recommendation_decided", "sms_review_not_acknowledged", "master_appointment_required", "assignee_unavailable", "decision_not_current", "occurrence_in_future", "anonymous_channel_unavailable", "identity_not_protected", "investigation_incomplete", "weather_record_invalid", "weather_removed_by_decider",
        "safety_event_closure_blocked", "due_date_past", "offline_event_exists",
        "towage_start_blocked", "towage_resume_blocked", "meter_sequence_conflict", "daily_log_incomplete", "drydock_record_incomplete",
        "quiet_hours_incomplete", "tug_request_incomplete", "quiet_hours_invalid", "quiet_hours_zone_unknown",
        "bootstrap_cap_reached", "bootstrap_closed", "human_account_required", "identity_check_reason_required", "invalid_operator", "proposer_required", "evidence_withdrawn", "evidence_not_a_draft", "evidence_author_required", "control_retired", "control_record_incomplete", "control_reviewer_required", "control_revision_conflict",
        "override_reason_not_allowed", "override_evidence_required", "override_evidence_unavailable", "override_unknown_not_acceptable", "override_validity_invalid",
        "override_authority_unavailable", "override_overlap", "override_author_required", "override_rule_unavailable", "evaluation_stale", "human_actor_required",
        "current_applicability_unavailable", "no_control_candidates",
        "renewal_owner_required", "renewal_due_required", "renewal_expiry_unknown", "renewal_requirements_unknown", "renewal_requirements_incomplete",
        "renewal_application_incomplete", "renewal_replacement_required", "renewal_replacement_dates_unknown", "renewal_evidence_required",
        "renewal_verification_not_matched", "renewal_replacement_not_effective", "renewal_cancellation_receipt_required", "renewal_already_open",
        "renewal_state_locked", "certificate_already_superseded",
        "risk_record_incomplete", "method_matrix_incomplete", "template_not_effective", "risk_acknowledgement_exists",
        "defect_lifecycle_exists", "defect_safeguard_required", "defect_closure_blocked", "defect_declaration_changed", "service_report_incomplete",
        "checklist_items_mismatch", "na_not_authorized", "port_call_unavailable", "template_unavailable", "verification_rejected",
        "required_evidence_missing", "required_evidence_unconfigured", "evidence_changed", "stock_not_low", "spare_retired", "requisition_already_open", "quantity_required",
        "credential_document_required", "credential_not_editable", "credential_incomplete", "credential_renewal_open", "authority_not_current", "credential_type_code_duplicate", "credential_type_not_editable", "credential_type_candidates_loaded", "competence_requirement_unavailable", "evaluation_window_invalid", "manning_dispensation_required", "manning_dispensation_not_applicable", "manning_review_acknowledgement_required",
        "departure_release_not_permitted", "departure_release_forecast_only", "departure_window_invalid", "departure_authority_required", "decision_sequence_conflict",
        "review_campaign_open", "review_scope_mismatch", "reviewer_authority_required", "reviewer_qualification_unverified", "item_revision_stale", "source_authority_required",
        "source_owner_required", "source_reference_required", "tracked_issue_required", "unsupported_approval_claim", "campaign_closed", "open_items_remain", "no_open_items", "open_item_untracked",
        // S9 WP-C DEV-062 / DEV-114.
        "speech_capability_unavailable", "speech_input_invalid", "speech_attestation_invalid", "voice_draft_incomplete",
        "document_download_restricted", "controlled_document_download_policy", "acknowledgement_revision_stale", "already_acknowledged", "already_signed",
        "content_access_required", "isps_classification_required",
        // S10 WP-A DEV-064 / DEV-065 / DEV-113.
        "not_applicable_vessel_type", "mapping_invalid", "mapping_unavailable", "import_rows_invalid", "import_pending_exists", "import_decision_incomplete",
        "diff_changed", "media_type_unavailable", "pack_scope_empty",
        // S10 WP-B DEV-092.
        "offline_snapshot_unavailable",
        // OFF-05 (RAD-001-AC2): offline permit create on an existing id; offline capture on a permit state that admits no offline write.
        "offline_permit_exists", "permit_state_locked", "offline_predecessor_pending",
        // OFF-05 QA #4: a broken replay invariant or storage guard refusal (rolled back, nothing applied).
        "offline_replay_invariant",
        // OFF-06 (RAD-001-AC3): offline assessment create on an existing id; a state that admits no offline write; a new control
        // effectiveness PASS (online statement); a replay stopped by its own state guard (nothing written).
        "offline_assessment_exists", "assessment_state_locked", "offline_effectiveness_online", "offline_replay_refused",
        // S11 WP-A DEV-069 / DEV-070.
        "invalid_decision", "invalid_exception", "invalid_sample", "reconciliation_superseded", "reconciliation_stale", "reconciliation_open_items",
        "reconciliation_exceptions_required", "reconciliation_batch_unavailable", "data_owner_authority_required",
        // S11 WP-D DEV-074/094/075.
        "facilitator_required", "uat_run_not_open", "uat_run_not_submitted", "scenario_out_of_scope", "synthetic_record_not_submittable",
        "separation_of_duties_required", "uat_finding_not_open", "blocker_risk_acceptance_not_permitted", "threshold_sequence_conflict",
        "support_sequence_conflict", "review_stale", "pilot_gate_failed", "pilot_gate_p0_open_or_unknown", "pilot_gate_not_passed",
        "pilot_gate_unknown", "pilot_gate_deferred", "conditions_required", "pilot_gate_authority_required",
        // Pilot program kit DEV-076/077/078/079/095/096/121.
        "record_type_not_allowed", "record_not_found", "synthetic_record_not_linkable", "uat_run_not_attested", "record_scope_mismatch", "tug_vessel_unset",
        "record_vessel_mismatch", "audit_trace_missing", "record_not_completed", "link_exists", "link_withdrawn", "pii_suspected", "issue_not_open",
        "issue_not_triaged", "measurement_sequence_conflict", "close_sequence_conflict", "week_stale", "week_not_started", "week_not_ready",
        "program_stale", "expand_not_eligible", "synthetic_program_not_decidable", "invalid_vessel", "invalid_time_zone", "mode_not_visible",
        // 63.04 management review.
        "management_review_incomplete", "fact_clock_invalid", "person_unavailable", "company_unavailable", "record_limit_reached",
        // 17.01 s34 recommendation follow-up and 57.01 recognition.
        "invalid_due_date", "source_changed", "recommendation_exists", "recommendation_owner_only", "recognition_incomplete", "recognition_conflict_declared", "reward_review_required", "rw_forbidden_criterion", "rw_review_conflict", "rw_score_invalid", "rw_score_evidence_missing", "rw_score_unknown", "rw_score_out_of_range", "rw_duplicate_review", "rw_evidence_unverified", "rw_reversal_limit", "rw_budget_exceeded", "rw_stock_exhausted", "rw_currency_mismatch", "rw_mode_not_allowed", "rw_catalog_not_effective", "rw_rubric_not_effective", "rw_monetary_policy_unverified", "rw_fulfillment_adapter_not_registered", "rw_working_revision_exists", "rw_settings_locked", "rw_criteria_from_rubric", "rw_appeal_open", "rw_late_reason_required", "rw_award_exists", "rw_review_exists", "rw_nomination_not_in_review", "idea_incomplete", "idea_method_unconfigured", "idea_unit_changed", "review_interval_unset",
        // 63.02 integration definitions.
        "protocol_unsupported", "endpoint_not_allowed", "secret_material_not_allowed", "target_schema_unsupported", "protected_target_field", "default_not_allowed",
        "source_path_invalid", "identity_source_invalid", "integration_definition_incomplete", "definition_in_use",
        // 54.03 workflow definitions.
        "workflow_incomplete", "workflow_node_unsupported", "workflow_condition_invalid", "workflow_setting_exists", "workflow_source_not_waiting", "workflow_running", "workflow_already_finished",
        "workflow_not_published", "workflow_module_decision", "workflow_task_closed", "workflow_already_assigned", "workflow_due_unresolved", "workflow_cancelled_after_vote", "workflow_person_not_missing", "deputy_self", "deputy_not_effective", "integration_not_ready", "integration_already_active", "integration_run_open", "integration_export_empty", "integration_export_too_large",
        // 50.01 Rev3 §14-15 management of change.
        "moc_incomplete", "moc_reviews_incomplete", "review_exists", "risk_assessment_changed", "temporary_change_expired", "scope_incomplete",
        // QA S9/S10 notes hardening (N7 late voice hand-off).
        "voice_handoff_confirmer_required",
        // SCREENS-VOYAGE.
        "reason_required", "same_person_handover", "watch_not_started", "standing_orders_not_acknowledged", "occurrence_time_invalid", "voyage_already_started",
        "port_not_in_list", "sequence_already_used", "voyage_already_arrived", "voyage_not_planned", "arrival_release_closed", "arrival_authority_required",
        // PS-VDR-AN-01 VDR preservation, package integrity, timeline and review.
        "basis_required", "package_quarantined", "package_not_ready", "certificate_fields_together", "channel_absent_on_device", "channel_not_convertible", "chunk_conflict", "chunks_missing", "content_class_unknown", "copy_exists", "copy_sealed", "device_mismatch", "device_not_present", "device_present", "evidence_required", "exemption_document_required", "occurred_at_invalid", "package_conflict", "package_too_large", "profile_mismatch", "review_open", "share_consent_required", "source_not_citable", "statement_incomplete", "summary_has_no_time", "task_open", "test_date_in_future", "test_task_open", "tug_job_not_linked", "tug_job_required",
        // PS-VDR-AN-01 phases 2-3: automatic intake and AI summary refusals, and what went to the model (closed codes, never content).
        .. Poseidon.Domain.VdrPolicy.AutomationCodes,
        // Company rules and the steps they open.
        "rule_not_approved", "record_facts_unknown", "definition_incomplete", "mandatory_notice", "push_not_configured", "push_endpoint_refused", "value_in_use", "field_in_use", "field_type_immutable", "list_not_published", "report_source_unavailable", "definition_limit_reached", "schedule_limit_reached", "rule_changed", "tug_closure_open_points", "tug_closure_execution_changed", "tug_closure_deviation_unanswered", "tug_not_visible", "assignment_owner_required", "copilot_not_configured", "provider_not_allowed", "copilot_unavailable", "copilot_key_refused", "copilot_request_refused", "copilot_cancelled", "copilot_company_limit", "copilot_busy", "copilot_model_unavailable", "value_already_confirmed", "vessel_required", "measure_not_defined", "period_not_finished", "no_value_to_confirm", "period_already_published", "suspected_personal_data", "rule_incomplete", "change_window_closed", "voyage_not_arrived", "voyage_closure_open_points", "arrival_blocked", "arrival_not_current", "arrival_conditions_open", "arrival_sources_unreadable",
        // PTW (50.01 Rev3 N19-N39).
        "permit_prerequisites_open", "permit_window_closed", "permit_window_not_started", "work_type_not_in_lookup", "simops_scope_unknown", "simops_no_overlap", "simops_changed", "simops_review_exists", "defect_closed", "defect_identity_missing", "defect_no_duplicate", "permit_handback_open", "isolation_in_place", "isolation_needed_by_permit", "gas_reading_time_invalid",
        // SCREENS-CYBER.
        "secret_material_not_allowed", "network_detail_not_allowed", "exploit_detail_not_allowed", "cyber_case_exists", "safety_event_link_immutable", "severity_policy_missing",
        "containment_runbook_missing", "closure_sources_missing", "operational_authorization_missing", "containment_open", "containment_missing", "safety_impact_unknown", "severity_not_assessed", "severity_rule_changed",
        "monitoring_period_open", "cyber_mandate_required", "cyber_questions_open", "containment_case_corrected", "containment_effect_not_observed", "containment_authorization_not_valid",
        "containment_not_effective", "restoration_authorization_missing", "privacy_impact_confirmed",
        // Rotation plans: approval and application.
        "handover_rule_missing", "handover_questions_open", "rotation_source_withheld", "rotation_source_unknown", "rotation_not_suitable", "rotation_period_too_long", "rotation_period_overlap", "rotation_approval_expired",
        // SCREENS-CARGO.
        "cargo_operation_active", "classification_source_unavailable", "control_rule_unavailable", "applicability_source_unavailable",
        "cargo_mandate_required", "cargo_questions_open", "cargo_form_not_covered", "cargo_observation_not_met",
        // CopilotSend: which service got records of which group.
        .. Poseidon.Domain.CopilotPolicy.SentCodes,
        // CopilotModel: which model a question went to.
        .. Poseidon.Domain.CopilotPolicy.ModelCodes,
        // IDENTITY-LOCAL-01 closed refusal codes (never the submitted login, password, code or token).
        "sign_in_failed", "account_locked", "account_disabled", "password_expired", "mfa_required", "mfa_failed", "mfa_enrollment_required",
        "email_unverified", "token_invalid", "password_policy", "password_reused", "provider_disabled", "provider_unavailable", "external_unlinked",
        "impersonation_disabled", "impersonation_read_only", "impersonation_target_privileged", "impersonation_exceeds_authority", "session_revoked",
        "Started", "Ended",
        // IDENTITY-LOCAL-01 WP-B: impersonation refusals (LocalIdentityPolicy.ImpersonationViolation) and account self-service.
        "impersonation_nested", "impersonation_self", "impersonation_target_unavailable", "impersonation_duration", "current_password_invalid",
        "mail_not_configured",
        // IDENTITY-LOCAL-01 WP-C external sign-in and linking refusals.
        "external_already_linked", "external_link_exists", "external_domain_not_allowed", "last_sign_in_method",
        // IDENTITY-LOCAL-01 WP-D: user groups never carry a decision authority; tenancy mode refusals.
        "decision_authority_not_groupable", "single_tenant_mode", "tenancy_multiple_tenants",
        // MD-01 vessel registry: retire/reactivate asked for the status the vessel already has.
        "status_unchanged",
        // UXF-04: a logo is set only on a saved tenant name and mark.
        "branding_not_configured",
        // UXF-03: only the author replaces or withdraws an own open parameter proposal.
        "not_author",
        // UXF-02: AI translation refusals (never the text).
        .. Poseidon.Domain.AiTranslationPolicy.Codes,
        // RAD-007-S1: photo reading refusals and draft results; PhotoReadingSend: which service got a photo for which task (never the photo or a value).
        .. Poseidon.Domain.PhotoReadingPolicy.Codes, .. Poseidon.Domain.PhotoReadingPolicy.SentCodes,
        // RAD-007-S2: photo defect refusals and draft results (never the text).
        .. Poseidon.Domain.PhotoDefectPolicy.Codes, .. Poseidon.Domain.PhotoDefectPolicy.SentCodes,
        // RAD-007-S3: photo nameplate refusals and draft results (never a plate value).
        .. Poseidon.Domain.PhotoNameplatePolicy.Codes, .. Poseidon.Domain.PhotoNameplatePolicy.SentCodes,
        // RAD-008-S1: remote operation refusals (never a note, a name or a source text).
        .. Poseidon.Domain.RemoteOperationPolicy.Codes,
        // UXF-05 integration profile refusals and connection test results (closed codes, never a message of the other side).
        .. Poseidon.Domain.IntegrationProfilePolicy.AuditCodes, .. Poseidon.Domain.IntegrationProfilePolicy.ResultCodes,
        // UXF-10 notification escalation rule refusals.
        .. Poseidon.Domain.NotificationEscalationRulePolicy.AuditCodes,
        // NP-08 public API refusals and NP-15 provider states (closed codes, never a provider message).
        .. Poseidon.Domain.PublicApiPolicy.AuditCodes, .. Poseidon.Domain.AisPolicy.ProviderStates,
        // NP-06: a draft is verified only by a known person and only with a scanned document.
        "reviewer_person_required", "credential_file_missing",
        // NP-12 purchasing and stock.
        "negative_stock", "invalid_quantity", "invalid_movement", "location_parent_unavailable", "location_inactive", "location_cycle", "location_too_deep", "location_has_children",
        "location_not_empty", "location_required", "spare_already_linked", "unit_mismatch", "stock_in_ledger", "part_unit_in_use", "supplier_inactive", "part_inactive",
        "requisition_in_use", "requisition_not_approved", "proposal_unavailable", "rfq_has_orders", "rfq_not_awarded", "quotation_unavailable", "quotation_expired", "award_reason_required", "already_awarded", "rate_exists",
        "quantity_above_requisition", "order_has_receipts", "order_not_issued", "discrepancy_reason_required", "currency_mismatch", "limits_draft_exists", "limits_synthetic",
        // NP-14 payroll and crew expenses.
        "scale_synthetic", "scale_version_open", "statement_unknown", "statement_stale", "net_negative", "statement_exists", "expense_not_approved", "expense_already_settled", "receipt_required", "receipt_unavailable",
        // NP-13 finance and supplier portal.
        "settings_draft_exists", "settings_synthetic", "budget_synthetic", "amount_precision_exceeds_currency", "person_link_required_to_decide", "writer_person_link_required", "budget_version_open", "budget_not_approved", "match_tolerance_not_configured", "match_override_reason_required", "invoice_has_payments", "invoice_not_approved", "payment_date_in_future", "payment_exceeds_outstanding", "payment_already_reversed", "duplicate_invoice", "portal_lifetime_not_configured", "portal_link_unavailable", "order_not_invoiceable", "rfq_closed", "invalid_amount",
        "approval_limits_not_configured", "approval_limit_not_granted", "approval_limit_exceeded", "approval_total_not_comparable", "approval_no_longer_valid", "received_before_issue", "quantity_below_received", "rate_replaced", "rate_pair_changed", "excess_to_take_over",
        // NP-01/02 safety QA4: the second person of a readiness decision is a person: no writer of the certificate, never the holder, and an account with an approved person link.
        "certificate_writer_cannot_verify", "credential_holder_cannot_verify", "person_link_required_to_decide",
        // NP-01/02 safety QA5: every account involved in a second-person step is resolved to a person, the writer as well as the decider.
        "writer_person_link_required",
    ]).ToFrozenSet(StringComparer.Ordinal);
    public static bool Allows(string action, string result) => Actions.Contains(action) && Results.Contains(result);
}
