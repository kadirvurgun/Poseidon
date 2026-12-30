using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Linq.Expressions;

namespace Poseidon.Persistence;

public sealed class PoseidonDbContext(
    DbContextOptions<PoseidonDbContext> options,
    Guid tenantId,
    ActorContext actor,
    bool administrativeImport = false, IQualifiedInputRuntime? qualifiedInputs = null, TimeProvider? timeProvider = null) : DbContext(options)
{
    // Single clock seam for persistence timestamps; hosts pass the DI TimeProvider, offline tools default to the system clock.
    public TimeProvider Clock { get; } = timeProvider ?? TimeProvider.System;
    // Audit rows record the physical write instant, never the injectable business clock: a shifted
    // test/business clock must not forward- or back-date the audit trail (CriticalWriteCoverageCapture).
    public static TimeProvider AuditRecordingClock { get; } = TimeProvider.System;
    public IQualifiedInputRuntime? QualifiedInputs { get; } = qualifiedInputs;
    public Guid TenantId { get; } = tenantId;
    public bool IsAdministrativeImport { get; } = administrativeImport;
    internal string AuditActorId => actor.Id;
    public DbSet<FleetCatalogDraft> FleetCatalogDrafts => Set<FleetCatalogDraft>();
    public DbSet<ParameterRoot> ParameterRoots => Set<ParameterRoot>();
    public DbSet<ParameterRevision> ParameterRevisions => Set<ParameterRevision>();
    public DbSet<ParameterDecision> ParameterDecisions => Set<ParameterDecision>();
    public DbSet<ParameterCommandReceipt> ParameterCommandReceipts => Set<ParameterCommandReceipt>();
    public DbSet<FleetCatalogDraftRevision> FleetCatalogDraftRevisions => Set<FleetCatalogDraftRevision>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();
    public DbSet<AccountMembership> AccountMemberships => Set<AccountMembership>();
    public DbSet<AccountMembershipVesselGrant> AccountMembershipVesselGrants => Set<AccountMembershipVesselGrant>();
    public DbSet<MembershipDelegation> MembershipDelegations => Set<MembershipDelegation>();
    public DbSet<DelegationVesselScope> DelegationVesselScopes => Set<DelegationVesselScope>();
    public DbSet<TenantAccessRecovery> TenantAccessRecoveries => Set<TenantAccessRecovery>();
    public DbSet<MembershipCommandReceipt> MembershipCommandReceipts => Set<MembershipCommandReceipt>();
    public DbSet<MembershipGrantRevision> MembershipGrantRevisions => Set<MembershipGrantRevision>();
    public DbSet<MembershipGrantVessel> MembershipGrantVessels => Set<MembershipGrantVessel>();
    public DbSet<MembershipInvitation> MembershipInvitations => Set<MembershipInvitation>();
    public DbSet<InvitationDelivery> InvitationDeliveries => Set<InvitationDelivery>();
    public DbSet<TenantInvitationSettings> TenantInvitationSettings => Set<TenantInvitationSettings>();
    public DbSet<TenantRole> TenantRoles => Set<TenantRole>();
    public DbSet<TenantRoleRevision> TenantRoleRevisions => Set<TenantRoleRevision>();
    public DbSet<TenantRoleAssignment> TenantRoleAssignments => Set<TenantRoleAssignment>();
    // IDENTITY-LOCAL-01 built-in identity provider.
    public DbSet<LocalCredential> LocalCredentials => Set<LocalCredential>();
    public DbSet<PasswordHistoryEntry> PasswordHistory => Set<PasswordHistoryEntry>();
    public DbSet<RecoveryCode> RecoveryCodes => Set<RecoveryCode>();
    public DbSet<IdentityToken> IdentityTokens => Set<IdentityToken>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<ImpersonationRecord> Impersonations => Set<ImpersonationRecord>();
    public DbSet<IdentityProvider> IdentityProviders => Set<IdentityProvider>();
    public DbSet<ExternalLogin> ExternalLogins => Set<ExternalLogin>();
    public DbSet<IdentityPolicyRevision> IdentityPolicyRevisions => Set<IdentityPolicyRevision>();
    public DbSet<AccountProfile> AccountProfiles => Set<AccountProfile>();
    public DbSet<JobTitle> JobTitles => Set<JobTitle>();
    public DbSet<UserGroup> UserGroups => Set<UserGroup>();
    public DbSet<UserGroupMember> UserGroupMembers => Set<UserGroupMember>();
    public DbSet<UserGroupRole> UserGroupRoles => Set<UserGroupRole>();
    public DbSet<UserGroupPermission> UserGroupPermissions => Set<UserGroupPermission>();
    public DbSet<IdentityMail> IdentityMails => Set<IdentityMail>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();
    public DbSet<VesselCertificate> VesselCertificates => Set<VesselCertificate>();
    public DbSet<VesselCertificateRevision> VesselCertificateRevisions => Set<VesselCertificateRevision>();
    public DbSet<CertificateRenewal> CertificateRenewals => Set<CertificateRenewal>();
    public DbSet<CertificateRenewalRevision> CertificateRenewalRevisions => Set<CertificateRenewalRevision>();
    public DbSet<CertificateAssertionHead> CertificateAssertionHeads => Set<CertificateAssertionHead>();
    public DbSet<CertificateAssertionEvent> CertificateAssertionEvents => Set<CertificateAssertionEvent>();
    public DbSet<CertificateCommandReceipt> CertificateCommandReceipts => Set<CertificateCommandReceipt>();
    public DbSet<CertificateSupersession> CertificateSupersessions => Set<CertificateSupersession>();
    public DbSet<PreSurveyChecklist> PreSurveyChecklists => Set<PreSurveyChecklist>();
    public DbSet<PreSurveyChecklistRevision> PreSurveyChecklistRevisions => Set<PreSurveyChecklistRevision>();
    public DbSet<PreSurveyReceipt> PreSurveyReceipts => Set<PreSurveyReceipt>();
    public DbSet<ShipOperation> ShipOperations => Set<ShipOperation>();
    public DbSet<ShipOperationRevision> ShipOperationRevisions => Set<ShipOperationRevision>();
    public DbSet<ShipOperationReceipt> ShipOperationReceipts => Set<ShipOperationReceipt>();
    public DbSet<Downtime> Downtimes => Set<Downtime>();
    public DbSet<DowntimeRevision> DowntimeRevisions => Set<DowntimeRevision>();
    public DbSet<DowntimeReceipt> DowntimeReceipts => Set<DowntimeReceipt>();
    public DbSet<RiskAssessment> RiskAssessments => Set<RiskAssessment>();
    public DbSet<RiskAssessmentRevision> RiskAssessmentRevisions => Set<RiskAssessmentRevision>();
    public DbSet<RiskAssessmentDecision> RiskAssessmentDecisions => Set<RiskAssessmentDecision>();
    public DbSet<RiskAssessmentAcknowledgement> RiskAssessmentAcknowledgements => Set<RiskAssessmentAcknowledgement>();
    public DbSet<RiskTemplate> RiskTemplates => Set<RiskTemplate>();
    public DbSet<RiskTemplateRevision> RiskTemplateRevisions => Set<RiskTemplateRevision>();
    public DbSet<RiskTemplateDecision> RiskTemplateDecisions => Set<RiskTemplateDecision>();
    public DbSet<RiskTemplateSuggestion> RiskTemplateSuggestions => Set<RiskTemplateSuggestion>();
    public DbSet<RiskMethod> RiskMethods => Set<RiskMethod>();
    public DbSet<RiskCommandReceipt> RiskCommandReceipts => Set<RiskCommandReceipt>();
    public DbSet<MocRecord> MocRecords => Set<MocRecord>();
    public DbSet<WorkPermit> WorkPermits => Set<WorkPermit>();
    public DbSet<WorkPermitEvent> WorkPermitEvents => Set<WorkPermitEvent>();
    public DbSet<WorkPermitIsolation> WorkPermitIsolations => Set<WorkPermitIsolation>();
    public DbSet<WorkPermitGasReading> WorkPermitGasReadings => Set<WorkPermitGasReading>();
    public DbSet<SimopsReview> SimopsReviews => Set<SimopsReview>();
    public DbSet<SimopsReviewEvent> SimopsReviewEvents => Set<SimopsReviewEvent>();
    public DbSet<MocVessel> MocVessels => Set<MocVessel>();
    public DbSet<MocImpactAssessment> MocImpactAssessments => Set<MocImpactAssessment>();
    public DbSet<MocStep> MocSteps => Set<MocStep>();
    public DbSet<CompanyRule> CompanyRules => Set<CompanyRule>();
    // NP-03 reminders of due dates.
    public DbSet<DueNoticeRule> DueNoticeRules => Set<DueNoticeRule>();
    public DbSet<DueNoticeEmission> DueNoticeEmissions => Set<DueNoticeEmission>();
    public DbSet<NoticeDelivery> NoticeDeliveries => Set<NoticeDelivery>();
    public DbSet<NoticeChannelPreference> NoticeChannelPreferences => Set<NoticeChannelPreference>();
    // NP-07 web push devices and the push outbox of inbox items.
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();
    public DbSet<PushDelivery> PushDeliveries => Set<PushDelivery>();
    public DbSet<TenantDefinition> TenantDefinitions => Set<TenantDefinition>();
    public DbSet<DynamicFieldValueSet> DynamicFieldValues => Set<DynamicFieldValueSet>();
    public DbSet<DynamicFieldUse> DynamicFieldUses => Set<DynamicFieldUse>();
    public DbSet<ReportDefinition> ReportDefinitions => Set<ReportDefinition>();
    public DbSet<ReportSchedule> ReportSchedules => Set<ReportSchedule>();
    public DbSet<ReportRun> ReportRuns => Set<ReportRun>();
    public DbSet<ReportRunDelivery> ReportRunDeliveries => Set<ReportRunDelivery>();
    public DbSet<TenantBranding> TenantBrandings => Set<TenantBranding>();
    public DbSet<ValueMeasurement> ValueMeasurements => Set<ValueMeasurement>();
    public DbSet<LearningCard> LearningCards => Set<LearningCard>();
    public DbSet<LearningCardStep> LearningCardSteps => Set<LearningCardStep>();
    public DbSet<SafetyCultureSnapshot> SafetyCultureSnapshots => Set<SafetyCultureSnapshot>();
    public DbSet<ManagementReviewStep> ManagementReviewSteps => Set<ManagementReviewStep>();
    public DbSet<VoyageClosure> VoyageClosures => Set<VoyageClosure>();
    public DbSet<VoyagePortCall> VoyagePortCalls => Set<VoyagePortCall>();
    public DbSet<VoyagePortCallRevision> VoyagePortCallRevisions => Set<VoyagePortCallRevision>();
    public DbSet<ManagementReview> ManagementReviews => Set<ManagementReview>();
    public DbSet<ManagementReviewItem> ManagementReviewItems => Set<ManagementReviewItem>();
    public DbSet<ManagementReviewFact> ManagementReviewFacts => Set<ManagementReviewFact>();
    public DbSet<ManagementReviewEvent> ManagementReviewEvents => Set<ManagementReviewEvent>();
    public DbSet<RecommendationReview> RecommendationReviews => Set<RecommendationReview>();
    public DbSet<RecommendationEvent> RecommendationEvents => Set<RecommendationEvent>();
    public DbSet<RecognitionRecord> RecognitionRecords => Set<RecognitionRecord>();
    public DbSet<RecognitionEvent> RecognitionEvents => Set<RecognitionEvent>();
    public DbSet<RecognitionDecision> RecognitionDecisions => Set<RecognitionDecision>();
    public DbSet<RewardDefinition> RewardDefinitions => Set<RewardDefinition>();
    public DbSet<RewardProgramSetting> RewardProgramSettings => Set<RewardProgramSetting>();
    public DbSet<RewardReview> RewardReviews => Set<RewardReview>();
    public DbSet<RewardLedgerEntry> RewardLedgerEntries => Set<RewardLedgerEntry>();
    public DbSet<RewardBudget> RewardBudgets => Set<RewardBudget>();
    public DbSet<RewardStock> RewardStocks => Set<RewardStock>();
    public DbSet<RewardAward> RewardAwards => Set<RewardAward>();
    public DbSet<RewardAppeal> RewardAppeals => Set<RewardAppeal>();
    public DbSet<RewardEvent> RewardEvents => Set<RewardEvent>();
    public DbSet<IdeaRecord> Ideas => Set<IdeaRecord>();
    public DbSet<IdeaEvent> IdeaEvents => Set<IdeaEvent>();
    public DbSet<IdeaEvaluation> IdeaEvaluations => Set<IdeaEvaluation>();
    // NP-12 purchasing and stock.
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<StockLocation> StockLocations => Set<StockLocation>();
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<CriticalSpareStockLink> CriticalSpareStockLinks => Set<CriticalSpareStockLink>();
    public DbSet<PurchaseRequisition> PurchaseRequisitions => Set<PurchaseRequisition>();
    public DbSet<PurchaseRequisitionLine> PurchaseRequisitionLines => Set<PurchaseRequisitionLine>();
    public DbSet<PurchaseRfq> PurchaseRfqs => Set<PurchaseRfq>();
    public DbSet<PurchaseRfqLine> PurchaseRfqLines => Set<PurchaseRfqLine>();
    public DbSet<PurchaseRfqSupplier> PurchaseRfqSuppliers => Set<PurchaseRfqSupplier>();
    public DbSet<SupplierQuotation> SupplierQuotations => Set<SupplierQuotation>();
    public DbSet<SupplierQuotationLine> SupplierQuotationLines => Set<SupplierQuotationLine>();
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<PurchaseAward> PurchaseAwards => Set<PurchaseAward>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<PurchaseEvent> PurchaseEvents => Set<PurchaseEvent>();
    public DbSet<PurchaseLimitSet> PurchaseLimitSets => Set<PurchaseLimitSet>();
    // NP-13 finance and supplier portal.
    public DbSet<Budget> Budgets => Set<Budget>();
    public DbSet<BudgetLine> BudgetLines => Set<BudgetLine>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<FinanceEvent> FinanceEvents => Set<FinanceEvent>();
    public DbSet<FinanceSettingSet> FinanceSettingSets => Set<FinanceSettingSet>();
    public DbSet<SupplierPortalLink> SupplierPortalLinks => Set<SupplierPortalLink>();
    public DbSet<SupplierPortalSubmission> SupplierPortalSubmissions => Set<SupplierPortalSubmission>();
    // NP-14 payroll and crew expenses.
    public DbSet<WageScale> WageScales => Set<WageScale>();
    public DbSet<WageScaleLine> WageScaleLines => Set<WageScaleLine>();
    public DbSet<PayrollStatement> PayrollStatements => Set<PayrollStatement>();
    public DbSet<PayrollStatementLine> PayrollStatementLines => Set<PayrollStatementLine>();
    public DbSet<ExpenseClaim> ExpenseClaims => Set<ExpenseClaim>();
    public DbSet<Allotment> Allotments => Set<Allotment>();
    public DbSet<PayrollEvent> PayrollEvents => Set<PayrollEvent>();
    public DbSet<RiskPeriodicReview> RiskPeriodicReviews => Set<RiskPeriodicReview>();
    public DbSet<IntegrationDefinition> IntegrationDefinitions => Set<IntegrationDefinition>();
    public DbSet<IntegrationDefinitionRevision> IntegrationDefinitionRevisions => Set<IntegrationDefinitionRevision>();
    public DbSet<IntegrationDefinitionDecision> IntegrationDefinitionDecisions => Set<IntegrationDefinitionDecision>();
    // UXF-05 integration profiles and their event deliveries.
    public DbSet<IntegrationProfile> IntegrationProfiles => Set<IntegrationProfile>();
    public DbSet<IntegrationProfileDelivery> IntegrationProfileDeliveries => Set<IntegrationProfileDelivery>();
    // UXF-10 notification escalation rules (tenant definitions; not read by the notification engine).
    public DbSet<NotificationEscalationRule> NotificationEscalationRules => Set<NotificationEscalationRule>();
    // NP-08 public read API keys.
    public DbSet<PublicApiKey> PublicApiKeys => Set<PublicApiKey>();
    public DbSet<WorkflowDefinition> WorkflowDefinitions => Set<WorkflowDefinition>();
    public DbSet<WorkflowDefinitionRevision> WorkflowDefinitionRevisions => Set<WorkflowDefinitionRevision>();
    public DbSet<WorkflowDefinitionDecision> WorkflowDefinitionDecisions => Set<WorkflowDefinitionDecision>();
    public DbSet<IntegrationActivation> IntegrationActivations => Set<IntegrationActivation>();
    public DbSet<IntegrationRun> IntegrationRuns => Set<IntegrationRun>();
    public DbSet<IntegrationRunEvent> IntegrationRunEvents => Set<IntegrationRunEvent>();
    public DbSet<WorkflowSetting> WorkflowSettings => Set<WorkflowSetting>();
    public DbSet<WorkflowSettingRevision> WorkflowSettingRevisions => Set<WorkflowSettingRevision>();
    public DbSet<WorkflowSettingDecision> WorkflowSettingDecisions => Set<WorkflowSettingDecision>();
    public DbSet<WorkflowPublication> WorkflowPublications => Set<WorkflowPublication>();
    public DbSet<WorkflowInstance> WorkflowInstances => Set<WorkflowInstance>();
    public DbSet<WorkflowTask> WorkflowTasks => Set<WorkflowTask>();
    public DbSet<WorkflowInstanceEvent> WorkflowInstanceEvents => Set<WorkflowInstanceEvent>();
    public DbSet<MocRevision> MocRevisions => Set<MocRevision>();
    public DbSet<MocDecision> MocDecisions => Set<MocDecision>();
    public DbSet<ShipOpsLifecycleEvent> ShipOpsLifecycleEvents => Set<ShipOpsLifecycleEvent>();
    public DbSet<RecordCancellation> RecordCancellations => Set<RecordCancellation>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<WorkOrderRevision> WorkOrderRevisions => Set<WorkOrderRevision>();
    public DbSet<WorkOrderReceipt> WorkOrderReceipts => Set<WorkOrderReceipt>();
    public DbSet<WorkOrderExecution> WorkOrderExecutions => Set<WorkOrderExecution>();
    public DbSet<WorkOrderExecutionRevision> WorkOrderExecutionRevisions => Set<WorkOrderExecutionRevision>();
    public DbSet<WorkOrderExecutionReceipt> WorkOrderExecutionReceipts => Set<WorkOrderExecutionReceipt>();
    public DbSet<WorkOrderOfflineEnrollment> WorkOrderOfflineEnrollments => Set<WorkOrderOfflineEnrollment>();
    public DbSet<WorkOrderOfflineLifecycle> WorkOrderOfflineLifecycles => Set<WorkOrderOfflineLifecycle>();
    public DbSet<WorkOrderOfflineOutcome> WorkOrderOfflineOutcomes => Set<WorkOrderOfflineOutcome>();
    public DbSet<WorkOrderCompletionRequest> WorkOrderCompletionRequests => Set<WorkOrderCompletionRequest>();
    public DbSet<CriticalSpare> CriticalSpares => Set<CriticalSpare>();
    public DbSet<CriticalSpareRevision> CriticalSpareRevisions => Set<CriticalSpareRevision>();
    public DbSet<TechnicalRequisition> TechnicalRequisitions => Set<TechnicalRequisition>();
    public DbSet<TechnicalRequisitionRevision> TechnicalRequisitionRevisions => Set<TechnicalRequisitionRevision>();
    public DbSet<TechnicalSupplyReceipt> TechnicalSupplyReceipts => Set<TechnicalSupplyReceipt>();
    public DbSet<Defect> Defects => Set<Defect>();
    public DbSet<DefectRevision> DefectRevisions => Set<DefectRevision>();
    public DbSet<DefectReceipt> DefectReceipts => Set<DefectReceipt>();
    public DbSet<DefectLifecycle> DefectLifecycles => Set<DefectLifecycle>();
    public DbSet<DefectLifecycleRecord> DefectLifecycleRecords => Set<DefectLifecycleRecord>();
    public DbSet<ServiceReport> ServiceReports => Set<ServiceReport>();
    public DbSet<ServiceReportRevision> ServiceReportRevisions => Set<ServiceReportRevision>();
    public DbSet<ServiceReportVerification> ServiceReportVerifications => Set<ServiceReportVerification>();
    public DbSet<TechnicalRecordReceipt> TechnicalRecordReceipts => Set<TechnicalRecordReceipt>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Vessel> Vessels => Set<Vessel>();
    public DbSet<FleetGroup> FleetGroups => Set<FleetGroup>();
    public DbSet<VesselType> VesselTypes => Set<VesselType>();
    public DbSet<PartCatalogItem> PartCatalogItems => Set<PartCatalogItem>();
    public DbSet<TrainingType> TrainingTypes => Set<TrainingType>();
    public DbSet<EquipmentType> EquipmentTypes => Set<EquipmentType>();
    // RAD-006: append-only declared vessel identity history (name, flag, owner, operator, MMSI, call sign).
    public DbSet<VesselIdentityEntry> VesselIdentityEntries => Set<VesselIdentityEntry>();
    public DbSet<VesselProfile> VesselProfiles => Set<VesselProfile>();
    public DbSet<TugProfile> TugProfiles => Set<TugProfile>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<CommandReceipt> CommandReceipts => Set<CommandReceipt>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationEvent> NotificationEvents => Set<NotificationEvent>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<NotificationReceipt> NotificationReceipts => Set<NotificationReceipt>();
    public DbSet<NotificationDispatchState> NotificationDispatchStates => Set<NotificationDispatchState>();
    public DbSet<NotificationEpisode> NotificationEpisodes => Set<NotificationEpisode>();
    public DbSet<InboxNotice> InboxNotices => Set<InboxNotice>();
    public DbSet<DailyOfflineEnrollment> DailyOfflineEnrollments => Set<DailyOfflineEnrollment>();
    public DbSet<DailyOfflineLifecycle> DailyOfflineLifecycles => Set<DailyOfflineLifecycle>();
    public DbSet<DailyOfflineOutcome> DailyOfflineOutcomes => Set<DailyOfflineOutcome>();
    public DbSet<DailyOperation> DailyOperations => Set<DailyOperation>();
    public DbSet<DailyOperationRevision> DailyOperationRevisions => Set<DailyOperationRevision>();
    public DbSet<DailyOperationReceipt> DailyOperationReceipts => Set<DailyOperationReceipt>();
    public DbSet<DailyReviewHead> DailyReviewHeads => Set<DailyReviewHead>();
    public DbSet<DailyReviewEvent> DailyReviewEvents => Set<DailyReviewEvent>();
    public DbSet<DailyReviewReceipt> DailyReviewReceipts => Set<DailyReviewReceipt>();
    public DbSet<DailyEngineReferenceHead> DailyEngineReferenceHeads => Set<DailyEngineReferenceHead>();
    public DbSet<DailyEngineReferenceEvent> DailyEngineReferenceEvents => Set<DailyEngineReferenceEvent>();
    public DbSet<DailyEngineReferenceReceipt> DailyEngineReferenceReceipts => Set<DailyEngineReferenceReceipt>();
    public DbSet<OfflineEnrollment> OfflineEnrollments => Set<OfflineEnrollment>();
    public DbSet<OfflineLifecycle> OfflineLifecycles => Set<OfflineLifecycle>();
    public DbSet<OfflineLeaseWindowRecord> OfflineLeaseWindows => Set<OfflineLeaseWindowRecord>();
    public DbSet<OfflinePolicySetting> OfflinePolicySettings => Set<OfflinePolicySetting>();
    public DbSet<TenantAiSetting> TenantAiSettings => Set<TenantAiSetting>();
    public DbSet<OfflineOutcome> OfflineOutcomes => Set<OfflineOutcome>();
    public DbSet<RegulatoryDraft> RegulatoryDrafts => Set<RegulatoryDraft>();
    public DbSet<RegulatoryDraftRevision> RegulatoryDraftRevisions => Set<RegulatoryDraftRevision>();
    public DbSet<VesselProfileFieldSource> VesselProfileFieldSources => Set<VesselProfileFieldSource>();
    public DbSet<VesselProfileFieldSourceReceipt> VesselProfileFieldSourceReceipts => Set<VesselProfileFieldSourceReceipt>();
    public DbSet<RegisterDraft> RegisterDrafts => Set<RegisterDraft>();
    public DbSet<RegisterRevision> RegisterRevisions => Set<RegisterRevision>();
    public DbSet<RuleDraft> RuleDrafts => Set<RuleDraft>();
    public DbSet<RuleRevision> RuleRevisions => Set<RuleRevision>();
    public DbSet<ApplicabilityEvaluation> ApplicabilityEvaluations => Set<ApplicabilityEvaluation>();
    public DbSet<EvaluationRule> EvaluationRules => Set<EvaluationRule>();
    public DbSet<ApplicabilityReceipt> ApplicabilityReceipts => Set<ApplicabilityReceipt>();

    public DbSet<FileStage> FileStages => Set<FileStage>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();
    public DbSet<ControlledDocument> ControlledDocuments => Set<ControlledDocument>();
    public DbSet<ControlledDocumentRevision> ControlledDocumentRevisions => Set<ControlledDocumentRevision>();
    public DbSet<ControlledDocumentCustodyEvent> ControlledDocumentCustodyEvents => Set<ControlledDocumentCustodyEvent>();
    public DbSet<ControlledDocumentVerification> ControlledDocumentVerifications => Set<ControlledDocumentVerification>();
    public DbSet<ControlledDocumentReceipt> ControlledDocumentReceipts => Set<ControlledDocumentReceipt>();
    // S9 WP-C DEV-114 / DEV-062.
    public DbSet<ControlledDocumentAcknowledgement> ControlledDocumentAcknowledgements => Set<ControlledDocumentAcknowledgement>();
    public DbSet<ControlledDocumentAccessRecord> ControlledDocumentAccessRecords => Set<ControlledDocumentAccessRecord>();
    public DbSet<VoiceEventDraft> VoiceEventDrafts => Set<VoiceEventDraft>();
    public DbSet<VoiceEventDraftRevision> VoiceEventDraftRevisions => Set<VoiceEventDraftRevision>();
    public DbSet<VoiceEventDraftReceipt> VoiceEventDraftReceipts => Set<VoiceEventDraftReceipt>();
    public DbSet<ControlledDocumentCertificateLink> ControlledDocumentCertificateLinks => Set<ControlledDocumentCertificateLink>();
    public DbSet<ControlledDocumentEvidenceLink> ControlledDocumentEvidenceLinks => Set<ControlledDocumentEvidenceLink>();
    public DbSet<ControlledDocumentCredentialLink> ControlledDocumentCredentialLinks => Set<ControlledDocumentCredentialLink>();
    // S11 WP-B DEV-072.
    public DbSet<PilotMetricBatch> PilotMetricBatches => Set<PilotMetricBatch>();
    public DbSet<PilotMetricTenantSalt> PilotMetricTenantSalts => Set<PilotMetricTenantSalt>();
    public DbSet<PilotMetricReceipt> PilotMetricReceipts => Set<PilotMetricReceipt>();

    public DbSet<Credential> Credentials => Set<Credential>();
    public DbSet<CredentialRevision> CredentialRevisions => Set<CredentialRevision>();
    public DbSet<CrewCredentialAssertion> CrewCredentialAssertions => Set<CrewCredentialAssertion>();
    public DbSet<CrewCompetenceRequirement> CrewCompetenceRequirements => Set<CrewCompetenceRequirement>();
    public DbSet<CrewCompetenceRecord> CrewCompetenceRecords => Set<CrewCompetenceRecord>();
    public DbSet<CrewCompetenceSignOff> CrewCompetenceSignOffs => Set<CrewCompetenceSignOff>();
    public DbSet<CrewSafeManningDecision> CrewSafeManningDecisions => Set<CrewSafeManningDecision>();
    public DbSet<CompetenceDefinition> CompetenceDefinitions => Set<CompetenceDefinition>();
    public DbSet<CompetenceDefinitionRevision> CompetenceDefinitionRevisions => Set<CompetenceDefinitionRevision>();
    public DbSet<CrewDutyLedger> CrewDutyLedgers => Set<CrewDutyLedger>();
    public DbSet<CrewDutyLedgerRevision> CrewDutyLedgerRevisions => Set<CrewDutyLedgerRevision>();
    public DbSet<CrewRestSignature> CrewRestSignatures => Set<CrewRestSignature>();
    public DbSet<CrewRestSigningAuthorization> CrewRestSigningAuthorizations => Set<CrewRestSigningAuthorization>();
    public DbSet<CrewRestException> CrewRestExceptions => Set<CrewRestException>();
    public DbSet<CrewEmergencyDuty> CrewEmergencyDuties => Set<CrewEmergencyDuty>();
    public DbSet<CrewRotationPlan> CrewRotationPlans => Set<CrewRotationPlan>();
    public DbSet<CrewRotationPlanRevision> CrewRotationPlanRevisions => Set<CrewRotationPlanRevision>();
    public DbSet<WatchHandover> WatchHandovers => Set<WatchHandover>();
    public DbSet<WatchHandoverRevision> WatchHandoverRevisions => Set<WatchHandoverRevision>();
    public DbSet<Voyage> Voyages => Set<Voyage>();
    public DbSet<VoyageRevision> VoyageRevisions => Set<VoyageRevision>();
    public DbSet<ShipRecord> ShipRecords => Set<ShipRecord>();
    public DbSet<ShipRecordRevision> ShipRecordRevisions => Set<ShipRecordRevision>();
    public DbSet<ShipRecordEntry> ShipRecordEntries => Set<ShipRecordEntry>();
    public DbSet<ShipRecordPage> ShipRecordPages => Set<ShipRecordPage>();
    public DbSet<ArrivalAssessment> ArrivalAssessments => Set<ArrivalAssessment>();
    public DbSet<CyberAsset> CyberAssets => Set<CyberAsset>();
    public DbSet<CyberControl> CyberControls => Set<CyberControl>();
    public DbSet<CyberIncident> CyberIncidents => Set<CyberIncident>();
    public DbSet<CyberContainment> CyberContainments => Set<CyberContainment>();
    public DbSet<CyberRevision> CyberRevisions => Set<CyberRevision>();
    public DbSet<CyberRestoreTest> CyberRestoreTests => Set<CyberRestoreTest>();
    public DbSet<CargoCase> CargoCases => Set<CargoCase>();
    public DbSet<CargoCaseRevision> CargoCaseRevisions => Set<CargoCaseRevision>();
    public DbSet<CargoObservation> CargoObservations => Set<CargoObservation>();
    public DbSet<CargoReview> CargoReviews => Set<CargoReview>();
    public DbSet<ArrivalDecision> ArrivalDecisions => Set<ArrivalDecision>();
    public DbSet<ImportBatch> ImportBatches => Set<ImportBatch>();
    public DbSet<ImportPreview> ImportPreviews => Set<ImportPreview>();
    public DbSet<ImportRowResult> ImportRowResults => Set<ImportRowResult>();
    public DbSet<CrewPersonalProfile> CrewPersonalProfiles => Set<CrewPersonalProfile>();
    public DbSet<CrewIdentityRevision> CrewIdentityRevisions => Set<CrewIdentityRevision>();
    public DbSet<CrewPersonalProfileRevision> CrewPersonalProfileRevisions => Set<CrewPersonalProfileRevision>();
    public DbSet<MaintenanceObservation> MaintenanceObservations => Set<MaintenanceObservation>();
    public DbSet<MaintenanceObservationRevocation> MaintenanceObservationRevocations => Set<MaintenanceObservationRevocation>();
    public DbSet<Person> Persons => Set<Person>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<AssetRevision> AssetRevisions => Set<AssetRevision>();
    public DbSet<TechnicalOwner> TechnicalOwners => Set<TechnicalOwner>();
    public DbSet<MaintenanceJob> MaintenanceJobs => Set<MaintenanceJob>();
    public DbSet<MaintenanceJobRevision> MaintenanceJobRevisions => Set<MaintenanceJobRevision>();
    public DbSet<MaintenancePlan> MaintenancePlans => Set<MaintenancePlan>();
    public DbSet<MaintenancePlanRevision> MaintenancePlanRevisions => Set<MaintenancePlanRevision>();
    public DbSet<MeasurementPoint> MeasurementPoints => Set<MeasurementPoint>();
    public DbSet<MeasurementPointRevision> MeasurementPointRevisions => Set<MeasurementPointRevision>();
    public DbSet<MeasurementReading> MeasurementReadings => Set<MeasurementReading>();
    public DbSet<PhotoReadingDraft> PhotoReadingDrafts => Set<PhotoReadingDraft>();
    public DbSet<PhotoDefectDraft> PhotoDefectDrafts => Set<PhotoDefectDraft>();
    public DbSet<PhotoNameplateDraft> PhotoNameplateDrafts => Set<PhotoNameplateDraft>();
    // RAD-008-S1 remote / semi-autonomous operations.
    public DbSet<RemoteOperationProfile> RemoteOperationProfiles => Set<RemoteOperationProfile>();
    public DbSet<RemoteOperationEvent> RemoteOperationEvents => Set<RemoteOperationEvent>();
    public DbSet<InterventionRequest> InterventionRequests => Set<InterventionRequest>();
    public DbSet<RemoteInterventionNotice> RemoteInterventionNotices => Set<RemoteInterventionNotice>();
    public DbSet<ReadinessChange> ReadinessChanges => Set<ReadinessChange>();
    public DbSet<ReadinessConfirmation> ReadinessConfirmations => Set<ReadinessConfirmation>();
    public DbSet<MaintenancePostponement> MaintenancePostponements => Set<MaintenancePostponement>();
    public DbSet<PmsCommandReceipt> PmsCommandReceipts => Set<PmsCommandReceipt>();
    public DbSet<CrewPosition> CrewPositions => Set<CrewPosition>();
    public DbSet<CrewAssignment> CrewAssignments => Set<CrewAssignment>();
    public DbSet<CrewAssignmentRevision> CrewAssignmentRevisions => Set<CrewAssignmentRevision>();

    public DbSet<TugDraftPlan> TugDraftPlans => Set<TugDraftPlan>();
    public DbSet<TugDraftPlanRevision> TugDraftPlanRevisions => Set<TugDraftPlanRevision>();
    public DbSet<TugDraftPlanTug> TugDraftPlanTugs => Set<TugDraftPlanTug>();
    public DbSet<TugJob> TugJobs => Set<TugJob>();
    public DbSet<TugJobRevision> TugJobRevisions => Set<TugJobRevision>();
    public DbSet<TugJobClosure> TugJobClosures => Set<TugJobClosure>();
    public DbSet<TugOwner> TugOwners => Set<TugOwner>();
    public DbSet<TugAssignment> TugAssignments => Set<TugAssignment>();
    public DbSet<TugAssignmentProposal> TugAssignmentProposals => Set<TugAssignmentProposal>();
    public DbSet<TugAssignmentResponse> TugAssignmentResponses => Set<TugAssignmentResponse>();
    public DbSet<TowEquipmentItem> TowEquipmentItems => Set<TowEquipmentItem>();
    public DbSet<TowEquipmentRevision> TowEquipmentRevisions => Set<TowEquipmentRevision>();
    public DbSet<TowEquipmentVerification> TowEquipmentVerifications => Set<TowEquipmentVerification>();
    public DbSet<TugReadinessDecision> TugReadinessDecisions => Set<TugReadinessDecision>();
    public DbSet<TugReadinessReceipt> TugReadinessReceipts => Set<TugReadinessReceipt>();
    // S9 WP-A (DEV-059): Master departure decisions and their receipts (append-only).
    public DbSet<DepartureDecision> DepartureDecisions => Set<DepartureDecision>();
    public DbSet<DepartureReceipt> DepartureReceipts => Set<DepartureReceipt>();
    public DbSet<TowagePlan> TowagePlans => Set<TowagePlan>();
    public DbSet<TowagePlanRevision> TowagePlanRevisions => Set<TowagePlanRevision>();
    public DbSet<TowagePlanDecision> TowagePlanDecisions => Set<TowagePlanDecision>();
    public DbSet<TowageBriefing> TowageBriefings => Set<TowageBriefing>();
    public DbSet<TowageBriefingRevision> TowageBriefingRevisions => Set<TowageBriefingRevision>();
    public DbSet<TowageBriefingAcknowledgement> TowageBriefingAcknowledgements => Set<TowageBriefingAcknowledgement>();
    public DbSet<TowageReceipt> TowageReceipts => Set<TowageReceipt>();
    // S9 WP-B (DEV-060/061): safety events, identity vault, investigation, actions and offline capture.
    public DbSet<SafetyEvent> SafetyEvents => Set<SafetyEvent>();
    // PS-VDR-AN-01 VDR integration and manoeuvre review.
    public DbSet<VdrDevice> VdrDevices => Set<VdrDevice>();
    public DbSet<VdrDeviceRevision> VdrDeviceRevisions => Set<VdrDeviceRevision>();
    public DbSet<VdrTestTask> VdrTestTasks => Set<VdrTestTask>();
    public DbSet<VdrAnnualTest> VdrAnnualTests => Set<VdrAnnualTest>();
    public DbSet<VdrPreservationTask> VdrPreservationTasks => Set<VdrPreservationTask>();
    public DbSet<VdrTaskStatement> VdrTaskStatements => Set<VdrTaskStatement>();
    public DbSet<VdrSourcePackage> VdrSourcePackages => Set<VdrSourcePackage>();
    public DbSet<VdrCaseLink> VdrCaseLinks => Set<VdrCaseLink>();
    public DbSet<VdrDerivedCopy> VdrDerivedCopies => Set<VdrDerivedCopy>();
    public DbSet<VdrCopyChunk> VdrCopyChunks => Set<VdrCopyChunk>();
    public DbSet<VdrTimelineSample> VdrTimelineSamples => Set<VdrTimelineSample>();
    public DbSet<VdrTimelineEntry> VdrTimelineEntries => Set<VdrTimelineEntry>();
    public DbSet<VdrReview> VdrReviews => Set<VdrReview>();
    public DbSet<VdrSetting> VdrSettings => Set<VdrSetting>();
    public DbSet<VdrIntake> VdrIntakes => Set<VdrIntake>();
    public DbSet<SafetyEventRevision> SafetyEventRevisions => Set<SafetyEventRevision>();
    public DbSet<SafetyEventIdentity> SafetyEventIdentities => Set<SafetyEventIdentity>();
    public DbSet<SafetyEventIdentityAccess> SafetyEventIdentityAccesses => Set<SafetyEventIdentityAccess>();
    public DbSet<SafetyEventMessage> SafetyEventMessages => Set<SafetyEventMessage>();
    public DbSet<SafetyEventTriage> SafetyEventTriages => Set<SafetyEventTriage>();
    public DbSet<SafetyInvestigation> SafetyInvestigations => Set<SafetyInvestigation>();
    public DbSet<SafetyInvestigationRevision> SafetyInvestigationRevisions => Set<SafetyInvestigationRevision>();
    public DbSet<SafetyInvestigationDecision> SafetyInvestigationDecisions => Set<SafetyInvestigationDecision>();
    public DbSet<SafetyAction> SafetyActions => Set<SafetyAction>();
    public DbSet<SafetyActionStep> SafetyActionSteps => Set<SafetyActionStep>();
    public DbSet<SafetyEventReceipt> SafetyEventReceipts => Set<SafetyEventReceipt>();
    public DbSet<SafetyEventFile> SafetyEventFiles => Set<SafetyEventFile>();
    public DbSet<SafetyRecord> SafetyRecords => Set<SafetyRecord>();
    public DbSet<SafetyRecordRevision> SafetyRecordRevisions => Set<SafetyRecordRevision>();
    public DbSet<TugWeatherRecord> TugWeatherRecords => Set<TugWeatherRecord>();
    public DbSet<TugWeatherRevision> TugWeatherRevisions => Set<TugWeatherRevision>();
    public DbSet<SmsReview> SmsReviews => Set<SmsReview>();
    public DbSet<EmissionFactorSet> EmissionFactorSets => Set<EmissionFactorSet>();
    public DbSet<EmissionFactorSetRevision> EmissionFactorSetRevisions => Set<EmissionFactorSetRevision>();
    public DbSet<EmissionReport> EmissionReports => Set<EmissionReport>();
    public DbSet<EmissionReportRevision> EmissionReportRevisions => Set<EmissionReportRevision>();
    public DbSet<SmsReviewRevision> SmsReviewRevisions => Set<SmsReviewRevision>();
    public DbSet<SmsReviewAction> SmsReviewActions => Set<SmsReviewAction>();
    public DbSet<SmsReviewActionStep> SmsReviewActionSteps => Set<SmsReviewActionStep>();
    public DbSet<AppraisalTemplate> AppraisalTemplates => Set<AppraisalTemplate>();
    public DbSet<AppraisalTemplateRevision> AppraisalTemplateRevisions => Set<AppraisalTemplateRevision>();
    public DbSet<CrewAppraisal> CrewAppraisals => Set<CrewAppraisal>();
    public DbSet<CrewAppraisalRevision> CrewAppraisalRevisions => Set<CrewAppraisalRevision>();
    public DbSet<CrewAppraisalTraining> CrewAppraisalTrainings => Set<CrewAppraisalTraining>();
    // NP-06 crew self-service and NP-09 starter copies.
    public DbSet<CrewCredentialDraft> CrewCredentialDrafts => Set<CrewCredentialDraft>();
    public DbSet<CrewCredentialDraftFile> CrewCredentialDraftFiles => Set<CrewCredentialDraftFile>();
    public DbSet<CrewCorrectionRequest> CrewCorrectionRequests => Set<CrewCorrectionRequest>();
    public DbSet<RiskStarterCopy> RiskStarterCopies => Set<RiskStarterCopy>();
    public DbSet<SafetyEventOfflineEnrollment> SafetyEventOfflineEnrollments => Set<SafetyEventOfflineEnrollment>();
    public DbSet<SafetyEventOfflineLifecycle> SafetyEventOfflineLifecycles => Set<SafetyEventOfflineLifecycle>();
    public DbSet<SafetyEventOfflineOutcome> SafetyEventOfflineOutcomes => Set<SafetyEventOfflineOutcome>();
    // S9 WP-D (DEV-089/090/111): towage execution, tug daily log, drydock package.
    public DbSet<TowageExecution> TowageExecutions => Set<TowageExecution>();
    public DbSet<TowageExecutionEvent> TowageExecutionEvents => Set<TowageExecutionEvent>();
    public DbSet<TugDailyLog> TugDailyLogs => Set<TugDailyLog>();
    public DbSet<TugDailyLogRevision> TugDailyLogRevisions => Set<TugDailyLogRevision>();
    public DbSet<TugDailyLogReview> TugDailyLogReviews => Set<TugDailyLogReview>();
    public DbSet<DrydockPackage> DrydockPackages => Set<DrydockPackage>();
    public DbSet<DrydockPackageRevision> DrydockPackageRevisions => Set<DrydockPackageRevision>();
    public DbSet<FieldOperationReceipt> FieldOperationReceipts => Set<FieldOperationReceipt>();
    // S10 WP-A (DEV-064/113): audit packs and industry assurance (SIRE 2.0 synthetic schema).
    public DbSet<AuditPackManifest> AuditPackManifests => Set<AuditPackManifest>();
    public DbSet<AuditPackItem> AuditPackItems => Set<AuditPackItem>();
    public DbSet<AssuranceImportMapping> AssuranceImportMappings => Set<AssuranceImportMapping>();
    public DbSet<AssuranceInspection> AssuranceInspections => Set<AssuranceInspection>();
    public DbSet<AssuranceImport> AssuranceImports => Set<AssuranceImport>();
    public DbSet<AssuranceInspectionItem> AssuranceInspectionItems => Set<AssuranceInspectionItem>();
    public DbSet<AssuranceFinding> AssuranceFindings => Set<AssuranceFinding>();
    public DbSet<AssuranceEvidence> AssuranceEvidence => Set<AssuranceEvidence>();
    public DbSet<AssuranceReceipt> AssuranceReceipts => Set<AssuranceReceipt>();
    // S10 WP-B DEV-092.
    public DbSet<TugOperationOfflineSnapshot> TugOperationOfflineSnapshots => Set<TugOperationOfflineSnapshot>();
    public DbSet<TugOperationOfflineOutcome> TugOperationOfflineOutcomes => Set<TugOperationOfflineOutcome>();
    // S11 WP-A (DEV-069/070): import provenance, reconciliation report, data owner sign-off, receipts.
    public DbSet<ImportProvenance> ImportProvenance => Set<ImportProvenance>();
    public DbSet<ReconciliationReport> ReconciliationReports => Set<ReconciliationReport>();
    public DbSet<ReconciliationSignOff> ReconciliationSignOffs => Set<ReconciliationSignOff>();
    public DbSet<ImportReconciliationReceipt> ImportReconciliationReceipts => Set<ImportReconciliationReceipt>();
    // S11 WP-C (DEV-073/093): regulatory SME review campaigns, items, append-only verdicts and receipts.
    public DbSet<RegulatoryReviewCampaign> RegulatoryReviewCampaigns => Set<RegulatoryReviewCampaign>();
    public DbSet<RegulatoryReviewItem> RegulatoryReviewItems => Set<RegulatoryReviewItem>();
    public DbSet<RegulatoryReviewVerdict> RegulatoryReviewVerdicts => Set<RegulatoryReviewVerdict>();
    public DbSet<RegulatoryReviewReceipt> RegulatoryReviewReceipts => Set<RegulatoryReviewReceipt>();
    public DbSet<TugOfflineEnrollment> TugOfflineEnrollments => Set<TugOfflineEnrollment>();
    public DbSet<TugOfflineOutcome> TugOfflineOutcomes => Set<TugOfflineOutcome>();
    public DbSet<TugOfflineLifecycle> TugOfflineLifecycles => Set<TugOfflineLifecycle>();
    // S11 WP-D (DEV-074/094/075): UAT records and pilot go/no-go human records.
    public DbSet<UatThreshold> UatThresholds => Set<UatThreshold>();
    public DbSet<UatRun> UatRuns => Set<UatRun>();
    public DbSet<UatStepResult> UatStepResults => Set<UatStepResult>();
    public DbSet<UatFinding> UatFindings => Set<UatFinding>();
    public DbSet<PilotSupportCheck> PilotSupportChecks => Set<PilotSupportCheck>();
    public DbSet<PilotGateDecision> PilotGateDecisions => Set<PilotGateDecision>();
    public DbSet<PilotReceipt> PilotReceipts => Set<PilotReceipt>();
    // Pilot program kit (DEV-076/077/078/079/095/096/121).
    public DbSet<PilotProgram> PilotPrograms => Set<PilotProgram>();
    public DbSet<PilotChecklistLink> PilotChecklistLinks => Set<PilotChecklistLink>();
    public DbSet<PilotFeedback> PilotFeedback => Set<PilotFeedback>();
    public DbSet<PilotIssue> PilotIssues => Set<PilotIssue>();
    public DbSet<PilotMeasurement> PilotMeasurements => Set<PilotMeasurement>();
    public DbSet<PilotWeekClose> PilotWeekCloses => Set<PilotWeekClose>();
    public DbSet<PilotProgramDecision> PilotProgramDecisions => Set<PilotProgramDecision>();
    public DbSet<PilotProgramReceipt> PilotProgramReceipts => Set<PilotProgramReceipt>();
    public DbSet<TugCapabilityBinding> TugCapabilityBindings => Set<TugCapabilityBinding>();
    public DbSet<OperationEquipmentBinding> OperationEquipmentBindings => Set<OperationEquipmentBinding>();
    public DbSet<MsmdRoleBinding> MsmdRoleBindings => Set<MsmdRoleBinding>();
    // S10 WP-C (DEV-066): certificate renewal offline draft capture.
    public DbSet<CertificateRenewalOfflineEnrollment> CertificateRenewalOfflineEnrollments => Set<CertificateRenewalOfflineEnrollment>();
    public DbSet<CertificateRenewalOfflineLifecycle> CertificateRenewalOfflineLifecycles => Set<CertificateRenewalOfflineLifecycle>();
    public DbSet<CertificateRenewalOfflineOutcome> CertificateRenewalOfflineOutcomes => Set<CertificateRenewalOfflineOutcome>();
    // OFF-05 (RAD-001-AC2): permit-to-work offline draft / measurement capture.
    public DbSet<PermitToWorkOfflineEnrollment> PermitToWorkOfflineEnrollments => Set<PermitToWorkOfflineEnrollment>();
    public DbSet<PermitToWorkOfflineLifecycle> PermitToWorkOfflineLifecycles => Set<PermitToWorkOfflineLifecycle>();
    public DbSet<PermitToWorkOfflineOutcome> PermitToWorkOfflineOutcomes => Set<PermitToWorkOfflineOutcome>();
    // OFF-06 (RAD-001-AC3): risk assessment offline draft capture.
    public DbSet<RiskAssessmentOfflineEnrollment> RiskAssessmentOfflineEnrollments => Set<RiskAssessmentOfflineEnrollment>();
    public DbSet<RiskAssessmentOfflineLifecycle> RiskAssessmentOfflineLifecycles => Set<RiskAssessmentOfflineLifecycle>();
    public DbSet<RiskAssessmentOfflineOutcome> RiskAssessmentOfflineOutcomes => Set<RiskAssessmentOfflineOutcome>();
    public DbSet<EvaluationUpstreamReference> EvaluationUpstreamReferences => Set<EvaluationUpstreamReference>();
    public DbSet<EvaluationOwningReference> EvaluationOwningReferences => Set<EvaluationOwningReference>();

    public DbSet<HumanReviewHead> HumanReviewHeads => Set<HumanReviewHead>();
    public DbSet<HumanReviewEvent> HumanReviewEvents => Set<HumanReviewEvent>();
    public DbSet<HumanReviewReceipt> HumanReviewReceipts => Set<HumanReviewReceipt>();
    public DbSet<RegulatoryQualificationHead> RegulatoryQualificationHeads => Set<RegulatoryQualificationHead>();
    public DbSet<RegulatoryQualificationEvent> RegulatoryQualificationEvents => Set<RegulatoryQualificationEvent>();
    public DbSet<RegulatoryFactAttestation> RegulatoryFactAttestations => Set<RegulatoryFactAttestation>();
    public DbSet<EvaluationQualification> EvaluationQualifications => Set<EvaluationQualification>();
    public DbSet<RegulatoryQualificationReceipt> RegulatoryQualificationReceipts => Set<RegulatoryQualificationReceipt>();
    public DbSet<ControlEvidenceHead> ControlEvidenceHeads => Set<ControlEvidenceHead>();
    public DbSet<ControlEvidenceRevision> ControlEvidenceRevisions => Set<ControlEvidenceRevision>();
    public DbSet<ControlEvidenceRequirement> ControlEvidenceRequirements => Set<ControlEvidenceRequirement>();
    public DbSet<ControlEvidenceEdge> ControlEvidenceEdges => Set<ControlEvidenceEdge>();
    public DbSet<ControlEvidenceReceipt> ControlEvidenceReceipts => Set<ControlEvidenceReceipt>();
    public DbSet<ControlStateEvent> ControlStateEvents => Set<ControlStateEvent>();
    public DbSet<ApplicabilityOverride> ApplicabilityOverrides => Set<ApplicabilityOverride>();
    public DbSet<ApplicabilityOverrideEvent> ApplicabilityOverrideEvents => Set<ApplicabilityOverrideEvent>();
    public DbSet<ComplianceCommandReceipt> ComplianceCommandReceipts => Set<ComplianceCommandReceipt>();

    public DbSet<CrewCatalogHead> CrewCatalogHeads => Set<CrewCatalogHead>();
    public DbSet<CrewCatalogEvent> CrewCatalogEvents => Set<CrewCatalogEvent>();

    public DbSet<LegalEntityFieldRevision> LegalEntityFieldRevisions => Set<LegalEntityFieldRevision>();
    public DbSet<PersonFieldRevision> PersonFieldRevisions => Set<PersonFieldRevision>();
    public DbSet<LegalEntityIdentifier> LegalEntityIdentifiers => Set<LegalEntityIdentifier>();
    public DbSet<LegalEntityRole> LegalEntityRoles => Set<LegalEntityRole>();
    public DbSet<Employment> Employments => Set<Employment>();
    public DbSet<HrAssignment> HrAssignments => Set<HrAssignment>();
    public DbSet<HrActualEvent> HrActualEvents => Set<HrActualEvent>();
    public DbSet<HrStateChange> HrStateChanges => Set<HrStateChange>();
    public DbSet<HrDepartment> HrDepartments => Set<HrDepartment>();
    public DbSet<HrLeaveType> HrLeaveTypes => Set<HrLeaveType>();
    public DbSet<HrLeaveRequest> HrLeaveRequests => Set<HrLeaveRequest>();
    public DbSet<HrLeaveBalanceEntry> HrLeaveBalanceEntries => Set<HrLeaveBalanceEntry>();
    public DbSet<HrAbsence> HrAbsences => Set<HrAbsence>();
    public DbSet<HrContractType> HrContractTypes => Set<HrContractType>();
    public DbSet<HrContract> HrContracts => Set<HrContract>();
    public DbSet<HrContractFile> HrContractFiles => Set<HrContractFile>();
    public DbSet<HrExitPlan> HrExitPlans => Set<HrExitPlan>();
    public DbSet<HrTransfer> HrTransfers => Set<HrTransfer>();
    public DbSet<HrShiftTemplate> HrShiftTemplates => Set<HrShiftTemplate>();
    public DbSet<HrShiftRoster> HrShiftRosters => Set<HrShiftRoster>();
    public DbSet<HrShift> HrShifts => Set<HrShift>();
    public DbSet<HrShiftAssignment> HrShiftAssignments => Set<HrShiftAssignment>();
    public DbSet<HrShiftAttendance> HrShiftAttendances => Set<HrShiftAttendance>();
    public DbSet<HrShiftCase> HrShiftCases => Set<HrShiftCase>();
    public DbSet<HrPersonAccount> HrPersonAccounts => Set<HrPersonAccount>();
    public DbSet<HrPlacement> HrPlacements => Set<HrPlacement>();
    public DbSet<HrChecklist> HrChecklists => Set<HrChecklist>();
    public DbSet<HrRuleSet> HrRuleSets => Set<HrRuleSet>();
    public DbSet<HrPositionDefinition> HrPositionDefinitions => Set<HrPositionDefinition>();
    public DbSet<HrPositionDefinitionRevision> HrPositionDefinitionRevisions => Set<HrPositionDefinitionRevision>();
    public DbSet<HrPositionLink> HrPositionLinks => Set<HrPositionLink>();
    public DbSet<HrTrainingPlanItem> HrTrainingPlanItems => Set<HrTrainingPlanItem>();
    // STCW-01: person-rooted personnel documents (53.01 §11).
    public DbSet<PersonCredential> PersonCredentials => Set<PersonCredential>();
    public DbSet<PersonCredentialRevision> PersonCredentialRevisions => Set<PersonCredentialRevision>();
    public DbSet<PersonCredentialVerification> PersonCredentialVerifications => Set<PersonCredentialVerification>();
    public DbSet<PersonCredentialFile> PersonCredentialFiles => Set<PersonCredentialFile>();
    public DbSet<CredentialType> CredentialTypes => Set<CredentialType>();
    public DbSet<CredentialTypeRevision> CredentialTypeRevisions => Set<CredentialTypeRevision>();
    public DbSet<HrTrainingPlanEvent> HrTrainingPlanEvents => Set<HrTrainingPlanEvent>();
    public DbSet<HrQualificationReview> HrQualificationReviews => Set<HrQualificationReview>();
    public DbSet<HrQualificationDecision> HrQualificationDecisions => Set<HrQualificationDecision>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        AccountMembershipStorage.Configure(model);
        InvitationDeliveryStorage.Configure(model);
        model.Entity<UserAccount>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AccountMembership>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AccountMembershipVesselGrant>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MembershipDelegation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DelegationVesselScope>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TenantAccessRecovery>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MembershipCommandReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MembershipGrantRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MembershipGrantVessel>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MembershipInvitation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<InvitationDelivery>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TenantInvitationSettings>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        TenantRoleStorage.Configure(model);
        LocalIdentityStorage.Configure(model);
        model.Entity<LocalCredential>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PasswordHistoryEntry>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RecoveryCode>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<IdentityToken>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UserSession>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ImpersonationRecord>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<IdentityProvider>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ExternalLogin>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<IdentityPolicyRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AccountProfile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<JobTitle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UserGroup>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UserGroupMember>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UserGroupRole>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UserGroupPermission>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<IdentityMail>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PlatformSetting>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TenantRole>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TenantRoleRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TenantRoleAssignment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        FleetCatalogDraftStorage.Configure(model);
        ParameterStorage.Configure(model);
        model.Entity<ParameterRoot>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ParameterRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ParameterDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ParameterCommandReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<FleetCatalogDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<FleetCatalogDraftRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CrewCatalogStorage.Configure(model);
        model.Entity<CrewCatalogHead>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewCatalogEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.HasDefaultSchema("core");
        HrStorage.Configure(model);
        HrLeaveStorage.Configure(model);
        HrContractStorage.Configure(model);
        HrContractFileStorage.Configure(model);
        HrShiftStorage.Configure(model);
        HrShiftCaseStorage.Configure(model);
        HrPlacementStorage.Configure(model);
        HrRuleStorage.Configure(model);
        HrTalentStorage.Configure(model);
        model.Entity<LegalEntityFieldRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PersonFieldRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<LegalEntityIdentifier>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<LegalEntityRole>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<Employment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrAssignment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrActualEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrStateChange>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrDepartment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrLeaveType>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrLeaveRequest>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrLeaveBalanceEntry>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrAbsence>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrContractType>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrContract>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrContractFile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrExitPlan>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrTransfer>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrShiftTemplate>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrShiftRoster>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrShift>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrShiftAssignment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrShiftAttendance>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrShiftCase>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrPersonAccount>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrPlacement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrChecklist>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrRuleSet>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrPositionDefinition>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrPositionDefinitionRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrPositionLink>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrTrainingPlanItem>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        PersonCredentialStorage.Configure(model);
        model.Entity<PersonCredential>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PersonCredentialRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PersonCredentialVerification>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PersonCredentialFile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CredentialTypeStorage.Configure(model);
        model.Entity<CredentialType>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CredentialTypeRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrTrainingPlanEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrQualificationReview>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HrQualificationDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        VesselCertificateStorage.Configure(model);
        ShipOperationsStorage.Configure(model);
        model.Entity<ShipOperation>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ShipOperationRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ShipOperationReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        CertificateAssertionStorage.Configure(model);
        model.Entity<CertificateAssertionHead>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CertificateAssertionEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<VesselCertificate>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<VesselCertificateRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CertificateRenewal>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CertificateRenewalRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CertificateCommandReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CertificateSupersession>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        PreSurveyStorage.Configure(model);
        model.Entity<PreSurveyChecklist>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PreSurveyChecklistRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PreSurveyReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        DailyOperationsStorage.Configure(model);
        DailyOfflineStorage.Configure(model);
        model.Entity<DailyOfflineEnrollment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyOfflineLifecycle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyOfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        DailyReviewStorage.Configure(model);
        model.Entity<DailyReviewHead>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyReviewEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyReviewReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        DailyEngineReferenceStorage.Configure(model);
        model.Entity<DailyEngineReferenceHead>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyEngineReferenceEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyEngineReferenceReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyOperation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyOperationRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DailyOperationReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        NotificationStorage.Configure(model);
        model.Entity<Notification>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<NotificationEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<NotificationPreference>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<NotificationReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<NotificationDispatchState>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<NotificationEpisode>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        InboxNoticeStorage.Configure(model);
        model.Entity<InboxNotice>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        DueNoticeStorage.Configure(model);
        model.Entity<DueNoticeRule>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DueNoticeEmission>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<NoticeDelivery>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<NoticeChannelPreference>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        WebPushStorage.Configure(model);
        model.Entity<PushSubscription>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PushDelivery>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        ControlEvidenceStorage.Configure(model);
        ApplicabilityOverrideStorage.Configure(model);
        HumanReviewStorage.Configure(model);
        RegulatoryQualificationStorage.Configure(model);
        model.Entity<RegulatoryQualificationHead>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegulatoryQualificationEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegulatoryFactAttestation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<EvaluationQualification>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegulatoryQualificationReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HumanReviewHead>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HumanReviewEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<HumanReviewReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlEvidenceHead>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlEvidenceRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlEvidenceRequirement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlEvidenceEdge>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlEvidenceReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlStateEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ApplicabilityOverride>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ApplicabilityOverrideEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ComplianceCommandReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        ApplicabilityStorage.Configure(model);
        model.Entity<RuleDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RuleRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ApplicabilityEvaluation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<EvaluationRule>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ApplicabilityReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        OfflineApplicationStorage.Configure(model);
        model.Entity<OfflineEnrollment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<OfflineLifecycle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<OfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        OfflineLeaseWindowStorage.Configure(model);
        model.Entity<OfflineLeaseWindowRecord>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // OFF-09: tenant offline policy setting revisions (maker-checker).
        OfflinePolicySettingStorage.Configure(model);
        model.Entity<OfflinePolicySetting>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // UXF-02: tenant AI feature switches.
        TenantAiSettingStorage.Configure(model);
        model.Entity<TenantAiSetting>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        ImportStorage.Configure(model);
        model.Entity<Credential>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CredentialRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CrewCompetenceStorage.Configure(model);
        CrewPlanningStorage.Configure(model);
        model.Entity<CrewCredentialAssertion>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewCompetenceRequirement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewCompetenceRecord>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewCompetenceSignOff>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewSafeManningDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CompetenceDefinition>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CompetenceDefinitionRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewDutyLedger>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewDutyLedgerRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewRestSignature>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewRestSigningAuthorization>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewRestException>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewEmergencyDuty>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewRotationPlan>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewRotationPlanRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        VoyageStorage.Configure(model);
        ShipRecordStorage.Configure(model);
        model.Entity<ShipRecord>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ShipRecordRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ShipRecordEntry>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ShipRecordPage>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<WatchHandover>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<WatchHandoverRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<Voyage>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VoyageRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ArrivalAssessment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ArrivalDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CyberStorage.Configure(model);
        model.Entity<CyberAsset>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CyberControl>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CyberIncident>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CyberContainment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CyberRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CyberRestoreTest>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CargoStorage.Configure(model);
        model.Entity<CargoCase>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CargoCaseRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CargoObservation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CargoReview>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ImportBatch>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ImportPreview>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ImportRowResult>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        TugDraftPlanStorage.Configure(model);
        model.Entity<TugDraftPlan>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugDraftPlanRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugDraftPlanTug>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        TugStorage.Configure(model);
        TugOfflineStorage.Configure(model);
        model.Entity<TugOfflineEnrollment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugOfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugOfflineLifecycle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        TugCapabilityBinding.Configure(model);
        OperationEquipmentBinding.Configure(model);
        model.Entity<EvaluationUpstreamReference>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        EvaluationUpstreamReference.Configure(model);
        MsmdRoleBinding.Configure(model);
        model.Entity<MsmdRoleBinding>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<EvaluationOwningReference>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<OperationEquipmentBinding>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugCapabilityBinding>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugJob>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugJobRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugJobClosure>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugOwner>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugAssignment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S7 WP-B (DEV-083..086): tug assignment, tow equipment and readiness decision records.
        TugReadinessStorage.Configure(model);
        model.Entity<TugAssignmentProposal>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugAssignmentResponse>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowEquipmentItem>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowEquipmentRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowEquipmentVerification>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugReadinessDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugReadinessReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S9 WP-A (DEV-059): Master departure decisions.
        DepartureStorage.Configure(model);
        model.Entity<DepartureDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DepartureReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S8 WP-D (DEV-087/088): towage plan, risk & briefing records.
        TowageStorage.Configure(model);
        model.Entity<TowagePlan>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowagePlanRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowagePlanDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowageBriefing>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowageBriefingRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowageBriefingAcknowledgement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowageReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S9 WP-B (DEV-060/061): safety events.
        SafetyEventStorage.Configure(model);
        VdrStorage.Configure(model);
        model.Entity<VdrDevice>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrDeviceRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrTestTask>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrAnnualTest>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrPreservationTask>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrTaskStatement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrSourcePackage>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrCaseLink>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrDerivedCopy>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrCopyChunk>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrTimelineSample>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrTimelineEntry>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrReview>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        VdrAutomationStorage.Configure(model);
        model.Entity<VdrSetting>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VdrIntake>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        SafetyEventFileStorage.Configure(model);
        SafetyRecordStorage.Configure(model);
        SmsReviewStorage.Configure(model);
        EmissionStorage.Configure(model);
        model.Entity<EmissionFactorSet>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<EmissionFactorSetRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<EmissionReport>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<EmissionReportRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SmsReview>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SmsReviewRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SmsReviewAction>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SmsReviewActionStep>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CrewAppraisalStorage.Configure(model);
        model.Entity<AppraisalTemplate>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AppraisalTemplateRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewAppraisal>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewAppraisalRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewAppraisalTraining>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CrewSelfServiceStorage.Configure(model);
        model.Entity<CrewCredentialDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewCredentialDraftFile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewCorrectionRequest>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RiskStarterCopy>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventFile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyRecord>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyRecordRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        TugWeatherStorage.Configure(model);
        model.Entity<TugWeatherRecord>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugWeatherRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventIdentity>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventIdentityAccess>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventMessage>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventTriage>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyInvestigation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyInvestigationRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyInvestigationDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyAction>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyActionStep>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventOfflineEnrollment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventOfflineLifecycle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<SafetyEventOfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S9 WP-D (DEV-089/090/111).
        FieldOperationsStorage.Configure(model);
        model.Entity<TowageExecution>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TowageExecutionEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugDailyLog>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugDailyLogRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugDailyLogReview>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DrydockPackage>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DrydockPackageRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<FieldOperationReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S10 WP-A (DEV-064/113).
        AssuranceStorage.Configure(model);
        model.Entity<AuditPackManifest>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AuditPackItem>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssuranceImportMapping>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssuranceInspection>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssuranceImport>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssuranceInspectionItem>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssuranceFinding>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssuranceEvidence>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssuranceReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S10 WP-B (DEV-092).
        TugOperationsOfflineStorage.Configure(model);
        model.Entity<TugOperationOfflineSnapshot>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TugOperationOfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S10 WP-C (DEV-066): certificate renewal offline draft capture.
        CertificateRenewalOfflineStorage.Configure(model);
        model.Entity<CertificateRenewalOfflineEnrollment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CertificateRenewalOfflineLifecycle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CertificateRenewalOfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // OFF-05 (RAD-001-AC2): permit-to-work offline capture.
        PermitToWorkOfflineStorage.Configure(model);
        model.Entity<PermitToWorkOfflineEnrollment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PermitToWorkOfflineLifecycle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PermitToWorkOfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // OFF-06 (RAD-001-AC3): risk assessment offline capture.
        RiskAssessmentOfflineStorage.Configure(model);
        model.Entity<RiskAssessmentOfflineEnrollment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RiskAssessmentOfflineLifecycle>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RiskAssessmentOfflineOutcome>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // OFF-08 QA (RAD-002-AC2): the reviewer conflict list, the landing scope and the reviewer badge read every actor's
        // outcomes of a vessel by result; the per-actor indexes above do not serve that access path.
        model.Entity<OfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_OfflineOutcome_VesselResult");
        model.Entity<TugOfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_TugOfflineOutcome_VesselResult");
        model.Entity<DailyOfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_DailyOfflineOutcome_VesselResult");
        model.Entity<WorkOrderOfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_WorkOrderOfflineOutcome_VesselResult");
        model.Entity<TugOperationOfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_TugOperationOfflineOutcome_VesselResult");
        model.Entity<CertificateRenewalOfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_CertificateRenewalOfflineOutcome_VesselResult");
        model.Entity<PermitToWorkOfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_PermitToWorkOfflineOutcome_VesselResult");
        model.Entity<RiskAssessmentOfflineOutcome>().HasIndex(x => new { x.TenantId, x.VesselId, x.Result }).HasDatabaseName("IX_RiskAssessmentOfflineOutcome_VesselResult");
        // S11 WP-A (DEV-069/070).
        ImportReconciliationStorage.Configure(model);
        model.Entity<ImportProvenance>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ReconciliationReport>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ReconciliationSignOff>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ImportReconciliationReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S11 WP-C (DEV-073/093).
        RegulatoryReviewStorage.Configure(model);
        model.Entity<RegulatoryReviewCampaign>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegulatoryReviewItem>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegulatoryReviewVerdict>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegulatoryReviewReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S11 WP-D (DEV-074/094/075).
        PilotGateStorage.Configure(model);
        model.Entity<UatThreshold>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UatRun>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UatStepResult>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<UatFinding>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotSupportCheck>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotGateDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // Pilot program kit (DEV-076/077/078/079/095/096/121).
        PilotProgramStorage.Configure(model);
        model.Entity<PilotProgram>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotChecklistLink>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotFeedback>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotIssue>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotMeasurement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotWeekClose>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotProgramDecision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotProgramReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        MaintenanceObservationStorage.Configure(model);
        model.Entity<MaintenanceObservation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MaintenanceObservationRevocation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        TechnicalStorage.Configure(model);
        PmsStorage.Configure(model);
        PhotoDefectStorage.Configure(model); // RAD-007-S2
        PhotoNameplateStorage.Configure(model); // RAD-007-S3
        RemoteOperationStorage.Configure(model); // RAD-008-S1
        ReadinessChangeStorage.Configure(model);
        model.Entity<MeasurementPoint>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MeasurementPointRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MeasurementReading>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PhotoReadingDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PhotoDefectDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PhotoNameplateDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RemoteOperationProfile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RemoteOperationEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<InterventionRequest>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RemoteInterventionNotice>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ReadinessChange>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ReadinessConfirmation>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MaintenancePostponement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PmsCommandReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        DefectStorage.Configure(model);
        model.Entity<Defect>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<DefectRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<DefectReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        TechnicalRecordStorage.Configure(model);
        model.Entity<DefectLifecycle>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<DefectLifecycleRecord>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ServiceReport>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ServiceReportRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ServiceReportVerification>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<TechnicalRecordReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        DowntimeStorage.Configure(model);
        model.Entity<Downtime>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<DowntimeRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<DowntimeReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        RiskStorage.Configure(model);
        model.Entity<RiskAssessment>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskAssessmentRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskAssessmentDecision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskAssessmentAcknowledgement>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskTemplate>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskTemplateRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskTemplateDecision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskTemplateSuggestion>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskMethod>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskCommandReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        MocStorage.Configure(model);
        PermitToWorkStorage.Configure(model);
        model.Entity<WorkPermit>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkPermitEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkPermitIsolation>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkPermitGasReading>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<SimopsReview>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<SimopsReviewEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        CompanyRuleStorage.Configure(model);
        model.Entity<CompanyRule>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        TenantConfigurationStorage.Configure(model);
        model.Entity<TenantDefinition>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<DynamicFieldValueSet>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<DynamicFieldUse>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ReportDefinition>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ReportSchedule>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ReportRun>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ReportRunDelivery>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<TenantBranding>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        ValueMeasurementStorage.Configure(model);
        model.Entity<ValueMeasurement>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        SafetyCultureStorage.Configure(model);
        model.Entity<LearningCard>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<LearningCardStep>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<SafetyCultureSnapshot>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<MocImpactAssessment>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<MocStep>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ManagementReviewStep>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<VoyageClosure>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<VoyagePortCall>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<VoyagePortCallRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        ManagementReviewStorage.Configure(model);
        IntegrationStorage.Configure(model);
        RecommendationStorage.Configure(model);
        RecognitionStorage.Configure(model);
        RewardStorage.Configure(model);
        IdeaStorage.Configure(model);
        SupplyStorage.Configure(model);
        PurchaseStorage.Configure(model);
        FinanceStorage.Configure(model);
        PayrollStorage.Configure(model);
        RiskReviewStorage.Configure(model);
        WorkflowStorage.Configure(model);
        WorkflowRunStorage.Configure(model);
        IntegrationRunStorage.Configure(model);
        model.Entity<IntegrationActivation>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IntegrationRun>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IntegrationRunEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<MocRecord>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<MocVessel>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ManagementReview>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ManagementReviewItem>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ManagementReviewFact>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ManagementReviewEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RecommendationReview>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RecommendationEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RecognitionRecord>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RecognitionEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RecognitionDecision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardDefinition>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardProgramSetting>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardReview>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardLedgerEntry>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardBudget>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardStock>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardAward>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardAppeal>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RewardEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IdeaRecord>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IdeaEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IdeaEvaluation>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<Supplier>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<StockLocation>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<StockLevel>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<StockMovement>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CriticalSpareStockLink>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseRequisition>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseRequisitionLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseRfq>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseRfqLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseRfqSupplier>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<SupplierQuotation>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<SupplierQuotationLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ExchangeRate>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseAward>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseOrder>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseOrderLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<GoodsReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<GoodsReceiptLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PurchaseLimitSet>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<Budget>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<BudgetLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<Invoice>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<InvoiceLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<Payment>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<FinanceEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<FinanceSettingSet>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<SupplierPortalLink>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<SupplierPortalSubmission>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WageScale>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WageScaleLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PayrollStatement>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PayrollStatementLine>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<ExpenseClaim>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<Allotment>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<PayrollEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<RiskPeriodicReview>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IntegrationDefinition>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IntegrationDefinitionRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<IntegrationDefinitionDecision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowDefinition>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowDefinitionRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowDefinitionDecision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowSetting>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowSettingRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowSettingDecision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowPublication>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowInstance>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowTask>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkflowInstanceEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<MocRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<MocDecision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        RecordCancellationStorage.Configure(model);
        model.Entity<RecordCancellation>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        ShipOpsLifecycleStorage.Configure(model);
        model.Entity<ShipOpsLifecycleEvent>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        WorkOrderStorage.Configure(model);
        model.Entity<WorkOrder>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        WorkOrderExecutionStorage.Configure(model);
        TechnicalSupplyStorage.Configure(model);
        model.Entity<WorkOrderExecution>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderExecutionRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderExecutionReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderOfflineEnrollment>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderOfflineLifecycle>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderOfflineOutcome>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<WorkOrderCompletionRequest>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CriticalSpare>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<CriticalSpareRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<TechnicalRequisition>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<TechnicalRequisitionRevision>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<TechnicalSupplyReceipt>().HasQueryFilter(x=>IsAdministrativeImport || x.TenantId==TenantId);
        model.Entity<Asset>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<AssetRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<TechnicalOwner>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MaintenanceJob>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MaintenanceJobRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MaintenancePlan>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<MaintenancePlanRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CrewPersonalProfileStorage.Configure(model);
        model.Entity<CrewPersonalProfile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewIdentityRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewPersonalProfileRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        CrewStorage.Configure(model);
        model.Entity<Person>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewPosition>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewAssignment>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CrewAssignmentRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        SecureFileStorage.Configure(model);
        DocumentStorage.Configure(model);
        model.Entity<Document>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<DocumentVersion>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<FileStage>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<StoredFile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        ControlledDocumentStorage.Configure(model);
        model.Entity<ControlledDocument>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentCustodyEvent>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentVerification>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S9 WP-C DEV-114 / DEV-062.
        ControlledDocumentSecurityStorage.Configure(model);
        model.Entity<ControlledDocumentAcknowledgement>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentAccessRecord>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        VoiceEventDraftStorage.Configure(model);
        model.Entity<VoiceEventDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VoiceEventDraftRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VoiceEventDraftReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentCertificateLink>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentEvidenceLink>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<ControlledDocumentCredentialLink>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // S11 WP-B DEV-072.
        PilotMetricsStorage.Configure(model);
        model.Entity<PilotMetricBatch>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotMetricTenantSalt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<PilotMetricReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        RegisterStorage.Configure(model);
        model.Entity<RegisterDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegisterRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        RegulatoryDraftStorage.Configure(model);
        model.Entity<RegulatoryDraft>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<RegulatoryDraftRevision>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        VesselProfileFieldStorage.Configure(model);
        model.Entity<VesselProfileFieldSource>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VesselProfileFieldSourceReceipt>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<CommandReceipt>(b =>
        {
            b.HasKey(x => new { x.TenantId, x.ActorId, x.Key });
            b.Property(x => x.Key).HasMaxLength(80);
            b.Property(x => x.Action).HasMaxLength(32);
            b.Property(x => x.Fingerprint).HasMaxLength(64);
            b.ToTable("CommandReceipts", t => t.HasCheckConstraint("CK_CommandReceipts_ProfileOutcome", RegulatoryDraftStorage.ReceiptConstraint));
            b.HasIndex(x => new { x.TenantId, x.ProfileVesselId, x.RegisterRevision }).HasDatabaseName("IX_CommandReceipts_ProfileOutcome");
            b.HasOne<RegulatoryDraftRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProfileVesselId, x.RegisterRevision })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Revision }).HasConstraintName("FK_CommandReceipts_ProfileOutcome").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        });
        SecurityEvent.Configure(model);
        model.Entity<SecurityEvent>().HasQueryFilter(x => x.TenantId == TenantId);
        // RATE-LIMIT-01: schema only; counters are written by PostgresRateLimitStore, never through this context.
        RateLimitCounter.Configure(model);
        model.Entity<Tenant>(b =>
        {
            b.HasKey(x => x.Id);
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasQueryFilter(x => IsAdministrativeImport || x.Id == TenantId);
        });
        model.Entity<Company>(b =>
        {
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            HrStorage.ConfigureCompany(b);
            b.HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        });
        model.Entity<Vessel>(b =>
        {
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("Active");
            b.Property(x => x.StatusReason).HasMaxLength(500);
            // MD-01 registry particulars (VesselRegistryParticularsPolicy); all optional, null = unknown.
            b.Property(x => x.ImoNumber).HasMaxLength(7);
            b.Property(x => x.Mmsi).HasMaxLength(9);
            b.Property(x => x.CallSign).HasMaxLength(12);
            b.Property(x => x.PortOfRegistry).HasMaxLength(100);
            b.Property(x => x.GrossTonnage).HasPrecision(12, 2);
            b.Property(x => x.NetTonnage).HasPrecision(12, 2);
            b.Property(x => x.Deadweight).HasPrecision(12, 2);
            b.Property(x => x.BollardPullTonnes).HasPrecision(8, 2);
            // One IMO number identifies one ship: unique per tenant when recorded (vessels without one are not constrained).
            b.HasIndex(x => new { x.TenantId, x.ImoNumber }).IsUnique().HasFilter("\"ImoNumber\" IS NOT NULL").HasDatabaseName("IX_Vessels_TenantId_ImoNumber");
            b.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Vessels_Status", "\"Status\" IN ('Active', 'Retired')");
                // A retirement always records when and why; reactivation keeps the time and may carry a reason.
                t.HasCheckConstraint("CK_Vessels_Retirement", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                // Structural backstops of the domain format rules (the IMO check digit is enforced by the domain policy).
                t.HasCheckConstraint("CK_Vessels_ImoNumber", "\"ImoNumber\" IS NULL OR \"ImoNumber\" ~ '^[0-9]{7}$'");
                t.HasCheckConstraint("CK_Vessels_Mmsi", "\"Mmsi\" IS NULL OR \"Mmsi\" ~ '^[0-9]{9}$'");
                t.HasCheckConstraint("CK_Vessels_CallSign", "\"CallSign\" IS NULL OR \"CallSign\" ~ '^[A-Z0-9]{2,12}$'");
                t.HasCheckConstraint("CK_Vessels_Tonnage", "(\"GrossTonnage\" IS NULL OR \"GrossTonnage\" > 0) AND (\"NetTonnage\" IS NULL OR \"NetTonnage\" > 0) AND " +
                    "(\"Deadweight\" IS NULL OR \"Deadweight\" > 0) AND (\"NetTonnage\" IS NULL OR \"GrossTonnage\" IS NULL OR \"NetTonnage\" <= \"GrossTonnage\")");
                t.HasCheckConstraint("CK_Vessels_BuildYear", "\"BuildYear\" IS NULL OR \"BuildYear\" >= 1850");
                t.HasCheckConstraint("CK_Vessels_BollardPull", "\"BollardPullTonnes\" IS NULL OR (\"BollardPullTonnes\" > 0 AND \"Kind\" = 'Tug')");
            });
            b.Property(x => x.Version).IsRowVersion();
            b.HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        });
        FleetClassificationStorage.Configure(model);
        model.Entity<FleetGroup>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VesselType>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // MD-04 tenant part catalog.
        PartCatalogStorage.Configure(model);
        model.Entity<PartCatalogItem>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // MD-03 tenant training type catalog.
        TrainingTypeStorage.Configure(model);
        model.Entity<TrainingType>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // MD-03 tenant equipment type catalog and the equipment record reference.
        EquipmentTypeStorage.Configure(model);
        model.Entity<EquipmentType>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // UXF-05 integration profiles (company records of one tenant) and their deliveries.
        IntegrationProfileStorage.Configure(model);
        model.Entity<IntegrationProfile>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<IntegrationProfileDelivery>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // UXF-10 notification escalation rules (tenant definitions).
        NotificationEscalationRuleStorage.Configure(model);
        model.Entity<NotificationEscalationRule>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        // NP-08 public read API keys (tenant records; the presented key names its tenant, the lookup runs in that tenant's context).
        PublicApiStorage.Configure(model);
        model.Entity<PublicApiKey>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        VesselIdentityHistoryStorage.Configure(model);
        model.Entity<VesselIdentityEntry>().HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        model.Entity<VesselProfile>(b =>
        {
            b.HasKey(x => new { x.TenantId, x.VesselId });
            b.HasOne<Vessel>().WithOne().HasForeignKey<VesselProfile>(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.GrossTonnage).HasPrecision(14, 2);
            b.Property(x => x.Version).IsRowVersion();
            b.HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        });
        model.Entity<TugProfile>(b =>
        {
            b.HasKey(x => new { x.TenantId, x.VesselId });
            b.HasOne<Vessel>().WithOne().HasForeignKey<TugProfile>(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.BollardPullTonnes).HasPrecision(10, 2);
            b.Property(x => x.Version).IsRowVersion();
            b.HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        });
        model.Entity<AuditEvent>(b =>
        {
            b.ToTable("AuditEvents", "audit");
            b.HasKey(x => x.Id);
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.ActorId).HasMaxLength(200);
            b.Property(x => x.ActorType).HasMaxLength(32);
            b.Property(x => x.Action).HasMaxLength(32);
            b.Property(x => x.EntityType).HasMaxLength(128);
            b.Property(x => x.EntityId).HasMaxLength(512);
            b.Property(x => x.CorrelationId).HasMaxLength(128);
            b.Property(x => x.RoleContext).HasMaxLength(600);
            // U-02: the joined permission list grows with the permission catalogue (300+ codes). A bounded varchar
            // rejected every write of a broad role with 22001. RoleContext stays bounded: at most 16 role GUIDs (591 chars).
            b.Property(x => x.CapabilityContext).HasColumnType("text");
            b.Property(x => x.ChangeSummary).HasMaxLength(2048);
            b.Property(x => x.ResourceKind).HasMaxLength(64);
            b.Property(x => x.ReasonStatus).HasMaxLength(32);
            b.Property(x => x.Source).HasMaxLength(32);
            b.HasIndex(x => new { x.TenantId, x.ResourceId, x.CorrelationId });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.OccurredAt, x.Id });
            b.HasIndex(x => new { x.TenantId, x.OccurredAt });
            b.HasQueryFilter(x => IsAdministrativeImport || x.TenantId == TenantId);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var generated = PrepareAudit(false, CancellationToken.None).GetAwaiter().GetResult();
        try { return base.SaveChanges(acceptAllChangesOnSuccess); }
        catch
        {
            foreach (var entry in generated) Entry(entry).State = EntityState.Detached;
            DetachNotices();
            throw;
        }
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var generated = await PrepareAudit(true, cancellationToken);
        try { return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken); }
        catch
        {
            foreach (var entry in generated) Entry(entry).State = EntityState.Detached;
            DetachNotices();
            throw;
        }
    }

    // UAT4-NOTIFY: notices added by the last PrepareAudit; a failed save drops them so a retry derives them again.
    private List<InboxNotice> emittedNotices = [];
    private void DetachNotices()
    {
        foreach (var notice in emittedNotices) Entry(notice).State = EntityState.Detached;
        emittedNotices = [];
    }

    private uint? CommittedVersion(CommandReceipt receipt)
    {
        var resource = ChangeTracker.Entries().FirstOrDefault(e => e.Entity switch {
            CrewCatalogHead c => receipt.Action == "CrewCatalogSave" && c.VesselId == receipt.ResourceId && c.TenantId == receipt.TenantId,
            ImportBatch b => receipt.Action is "CrewImportLegacyConvert" or "ImportCommit" && b.Id == receipt.ResourceId && b.TenantId == receipt.TenantId,
            Credential c => receipt.Action == "CredentialSave" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            CrewCompetenceRequirement r => receipt.Action == "CrewCompetenceRequirementSave" && r.Id == receipt.ResourceId && r.TenantId == receipt.TenantId,
            CrewCompetenceRecord r => receipt.Action == "CrewCompetenceRecordSave" && r.Id == receipt.ResourceId && r.TenantId == receipt.TenantId,
            CompetenceDefinition d => receipt.Action is "CompetenceDefinitionSave" or "CompetenceDefinitionState" && d.Id == receipt.ResourceId && d.TenantId == receipt.TenantId,
            CrewDutyLedger l => receipt.Action is "CrewDutyLedgerSave" or "CrewDutyLedgerState" && l.Id == receipt.ResourceId && l.TenantId == receipt.TenantId,
            CrewEmergencyDuty d => receipt.Action == "CrewEmergencyDutySave" && d.Id == receipt.ResourceId && d.TenantId == receipt.TenantId,
            CrewRestException x => receipt.Action is "CrewRestExceptionSave" or "CrewRestExceptionDecide" && x.Id == receipt.ResourceId && x.TenantId == receipt.TenantId,
            CrewRestSigningAuthorization x => receipt.Action is "CrewRestAuthorizationGrant" or "CrewRestAuthorizationRevoke" && x.Id == receipt.ResourceId && x.TenantId == receipt.TenantId,
            CrewRotationPlan p => receipt.Action is "CrewRotationPlanSave" or "CrewRotationPlanState" or "CrewRotationPlanApprove" or "CrewRotationPlanApply" && p.Id == receipt.ResourceId && p.TenantId == receipt.TenantId,
            WatchHandover w => receipt.Action is "WatchHandoverSave" or "WatchHandoverState" && w.Id == receipt.ResourceId && w.TenantId == receipt.TenantId,
            VoyagePortCall v => receipt.Action == "VoyagePortCallSave" && v.Id == receipt.ResourceId && v.TenantId == receipt.TenantId,
            Voyage v => receipt.Action is "VoyageSave" or "VoyageState" or "VoyageActualRecord" or "VoyageClose" && v.Id == receipt.ResourceId && v.TenantId == receipt.TenantId,
            CyberAsset c => receipt.Action is "CyberAssetSave" or "CyberAssetState" or "CyberCompanyAssetSave" or "CyberCompanyAssetState" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            CyberControl c => receipt.Action is "CyberControlSave" or "CyberControlState" or "CyberControlReview" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            CyberIncident c => receipt.Action is "CyberIncidentSave" or "CyberIncidentDecision" or "CyberIncidentStep" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            CyberContainment c => receipt.Action is "CyberContainmentPropose" or "CyberContainmentReview" or "CyberOtAuthorize" or "CyberContainmentEffect" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            CyberRestoreTest c => receipt.Action is "CyberRestoreTestRecord" or "CyberRestoreTestReview" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            CargoCase c => receipt.Action is "CargoCaseSave" or "CargoCaseState" or "CargoRetractionReview" or "CargoClassificationReview" or "CargoObservationRecord" or "CargoObservationReview" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            TugDraftPlan p => receipt.Action == "TugPlanSave" && p.JobId == receipt.ResourceId && p.TenantId == receipt.TenantId,
            TugJob j => receipt.Action is "TugSave" or "TugSubmit" or "TugCancel" && j.Id == receipt.ResourceId && j.TenantId == receipt.TenantId,
            Asset a => receipt.Action is "EquipmentSave" or "EquipmentStatusChange" && a.Id == receipt.ResourceId && a.TenantId == receipt.TenantId,
            MaintenancePlan p => receipt.Action == "MaintenanceSave" && p.Id == receipt.ResourceId && p.TenantId == receipt.TenantId,
            CrewPersonalProfile p => receipt.Action is "CrewProfileSave" or "CrewPhotoSave" && p.PersonId == receipt.ResourceId && p.TenantId == receipt.TenantId,
            Person p => receipt.Action is "CrewPersonSave" or "CrewIdentityConvert" or "HrPersonCreate" or "HrPersonUpdate" or "HrPersonVerify" && p.Id == receipt.ResourceId && p.TenantId == receipt.TenantId,
            CrewAssignment c => receipt.Action == "CrewSave" && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            Document d => receipt.Action == "DocumentDraftSave" && d.Id == receipt.ResourceId && d.TenantId == receipt.TenantId && d.Revision == receipt.RegisterRevision,
            StoredFile f => receipt.Action == "FileFinalize" && f.Id == receipt.ResourceId && f.TenantId == receipt.TenantId,
            Company c => (receipt.Action.StartsWith("Company", StringComparison.Ordinal) || receipt.Action.StartsWith("HrLegalEntity", StringComparison.Ordinal)) && c.Id == receipt.ResourceId && c.TenantId == receipt.TenantId,
            LegalEntityIdentifier i => receipt.Action.StartsWith("HrIdentifier", StringComparison.Ordinal) && i.Id == receipt.ResourceId && i.TenantId == receipt.TenantId,
            LegalEntityRole r => receipt.Action.StartsWith("HrRole", StringComparison.Ordinal) && r.Id == receipt.ResourceId && r.TenantId == receipt.TenantId,
            Employment em => receipt.Action.StartsWith("HrEmployment", StringComparison.Ordinal) && em.Id == receipt.ResourceId && em.TenantId == receipt.TenantId,
            HrDepartment dept => receipt.Action.StartsWith("HrDepartment", StringComparison.Ordinal) && dept.Id == receipt.ResourceId && dept.TenantId == receipt.TenantId,
            HrLeaveType lt => receipt.Action.StartsWith("HrLeaveType", StringComparison.Ordinal) && lt.Id == receipt.ResourceId && lt.TenantId == receipt.TenantId,
            HrLeaveRequest lr => receipt.Action.StartsWith("HrLeaveRequest", StringComparison.Ordinal) && lr.Id == receipt.ResourceId && lr.TenantId == receipt.TenantId,
            HrLeaveBalanceEntry le => receipt.Action.StartsWith("HrLeaveBalance", StringComparison.Ordinal) && le.Id == receipt.ResourceId && le.TenantId == receipt.TenantId,
            HrAbsence ab => receipt.Action.StartsWith("HrAbsence", StringComparison.Ordinal) && ab.Id == receipt.ResourceId && ab.TenantId == receipt.TenantId,
            HrContractType ct => receipt.Action.StartsWith("HrContractType", StringComparison.Ordinal) && ct.Id == receipt.ResourceId && ct.TenantId == receipt.TenantId,
            CredentialType cty => receipt.Action.StartsWith("CredentialType", StringComparison.Ordinal) && cty.Id == receipt.ResourceId && cty.TenantId == receipt.TenantId,
            PersonCredentialFile pf => receipt.Action.StartsWith("PersonCredentialFile", StringComparison.Ordinal) && pf.Id == receipt.ResourceId && pf.TenantId == receipt.TenantId,
            PersonCredential pc => receipt.Action.StartsWith("PersonCredential", StringComparison.Ordinal) && !receipt.Action.StartsWith("PersonCredentialFile", StringComparison.Ordinal) && pc.Id == receipt.ResourceId && pc.TenantId == receipt.TenantId,
            HrContractFile cf => receipt.Action.StartsWith("HrContractFile", StringComparison.Ordinal) && cf.Id == receipt.ResourceId && cf.TenantId == receipt.TenantId,
            HrContract hc => receipt.Action.StartsWith("HrContract", StringComparison.Ordinal) && hc.Id == receipt.ResourceId && hc.TenantId == receipt.TenantId,
            HrExitPlan xp => receipt.Action.StartsWith("HrExitPlan", StringComparison.Ordinal) && xp.Id == receipt.ResourceId && xp.TenantId == receipt.TenantId,
            HrTransfer ht => receipt.Action.StartsWith("HrTransfer", StringComparison.Ordinal) && ht.Id == receipt.ResourceId && ht.TenantId == receipt.TenantId,
            HrShiftTemplate st => receipt.Action.StartsWith("HrShiftTemplate", StringComparison.Ordinal) && st.Id == receipt.ResourceId && st.TenantId == receipt.TenantId,
            HrShiftRoster sr => receipt.Action.StartsWith("HrShiftRoster", StringComparison.Ordinal) && sr.Id == receipt.ResourceId && sr.TenantId == receipt.TenantId,
            HrShiftAttendance sa => receipt.Action.StartsWith("HrShiftAttendance", StringComparison.Ordinal) && sa.Id == receipt.ResourceId && sa.TenantId == receipt.TenantId,
            HrShiftCase sc => receipt.Action.StartsWith("HrShiftCase", StringComparison.Ordinal) && sc.Id == receipt.ResourceId && sc.TenantId == receipt.TenantId,
            HrPersonAccount pa => receipt.Action.StartsWith("HrAccountLink", StringComparison.Ordinal) && pa.Id == receipt.ResourceId && pa.TenantId == receipt.TenantId,
            HrPlacement pl => receipt.Action.StartsWith("HrPlacement", StringComparison.Ordinal) && pl.Id == receipt.ResourceId && pl.TenantId == receipt.TenantId,
            HrChecklist cl => receipt.Action.StartsWith("HrChecklist", StringComparison.Ordinal) && cl.Id == receipt.ResourceId && cl.TenantId == receipt.TenantId,
            HrRuleSet rs => receipt.Action.StartsWith("HrRuleSet", StringComparison.Ordinal) && rs.Id == receipt.ResourceId && rs.TenantId == receipt.TenantId,
            HrPositionDefinition pd => receipt.Action.StartsWith("HrPositionDefinition", StringComparison.Ordinal) && pd.Id == receipt.ResourceId && pd.TenantId == receipt.TenantId,
            HrPositionLink pk => receipt.Action == "HrPositionLinkSave" && pk.CrewPositionId == receipt.ResourceId && pk.TenantId == receipt.TenantId,
            HrTrainingPlanItem ti => receipt.Action.StartsWith("HrTrainingPlan", StringComparison.Ordinal) && ti.Id == receipt.ResourceId && ti.TenantId == receipt.TenantId,
            HrQualificationReview qr => receipt.Action.StartsWith("HrQualificationReview", StringComparison.Ordinal) && qr.Id == receipt.ResourceId && qr.TenantId == receipt.TenantId,
            HrAssignment a => receipt.Action.StartsWith("HrAssignment", StringComparison.Ordinal) && a.Id == receipt.ResourceId && a.TenantId == receipt.TenantId,
            Vessel v => receipt.Action.StartsWith("Vessel", StringComparison.Ordinal) && v.Id == receipt.ResourceId && v.TenantId == receipt.TenantId,
            FleetGroup g => receipt.Action is "FleetGroupCreate" or "FleetGroupUpdate" or "FleetGroupStatusChange" && g.Id == receipt.ResourceId && g.TenantId == receipt.TenantId,
            VesselType t => receipt.Action is "VesselTypeCreate" or "VesselTypeUpdate" or "VesselTypeStatusChange" && t.Id == receipt.ResourceId && t.TenantId == receipt.TenantId,
            PartCatalogItem p => receipt.Action is "PartCatalogCreate" or "PartCatalogUpdate" or "PartCatalogStatusChange" && p.Id == receipt.ResourceId && p.TenantId == receipt.TenantId,
            TrainingType tt => receipt.Action is "TrainingTypeCreate" or "TrainingTypeUpdate" or "TrainingTypeStatusChange" && tt.Id == receipt.ResourceId && tt.TenantId == receipt.TenantId,
            EquipmentType et => receipt.Action is "EquipmentTypeCreate" or "EquipmentTypeUpdate" or "EquipmentTypeStatusChange" && et.Id == receipt.ResourceId && et.TenantId == receipt.TenantId,
            RegulatoryDraft d => receipt.Action == "ProfileSave" && d.VesselId == receipt.ResourceId && d.TenantId == receipt.TenantId,
            RegisterDraft d => receipt.Action == d.Kind + "DraftSave" && d.Id == receipt.ResourceId && d.TenantId == receipt.TenantId && d.Revision == receipt.RegisterRevision,
            _ => false
        });
        return resource is { State: EntityState.Unchanged } && resource.Metadata.FindProperty("Version") != null &&
            resource.Property("Version").CurrentValue is uint version && version > 0 ? version : null;
    }

    private uint? CommittedVersion(ApplicabilityReceipt receipt)
    {
        var head = ChangeTracker.Entries<RuleDraft>().SingleOrDefault(e => e.Entity.Id == receipt.ResourceId && e.Entity.TenantId == receipt.TenantId && e.State == EntityState.Unchanged);
        return receipt.Action is "author" or "review" ? head?.Entity.Version : null;
    }

    private async ValueTask<Guid?> OwnedVessel<T>(DbSet<T> set, Expression<Func<T, bool>> owner,
        Expression<Func<T, Guid>> vessel, bool asynchronous, CancellationToken cancellationToken) where T : class
    {
        // A newly added or already loaded parent is authoritative in this same audited unit of work.
        // Every predicate includes the actual child tenant; database fallback retains the context query filter.
        var tracked = set.Local.SingleOrDefault(owner.Compile());
        Guid? id = tracked != null ? vessel.Compile()(tracked) : asynchronous
            ? await set.AsNoTracking().Where(owner).Select(vessel).Select(x => (Guid?)x).SingleOrDefaultAsync(cancellationToken)
            : set.AsNoTracking().Where(owner).Select(vessel).Select(x => (Guid?)x).SingleOrDefault();
        return id is { } value && value != Guid.Empty ? value
            : throw new InvalidOperationException("Audit parent ownership is unavailable.");
    }

    private ValueTask<Guid?> ReceiptVessel(CommandReceipt r, bool asynchronous, CancellationToken ct) => r.Action switch
    {
        "CompanyCreate" or "CompanyUpdate" => TenantResource(Companies, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrLegalEntityUpdate" or "HrLegalEntityStatus" => TenantResource(Companies, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrIdentifierAdd" or "HrIdentifierRetire" => TenantResource(LegalEntityIdentifiers, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrRoleAdd" or "HrRoleEnd" or "HrRoleCancel" => TenantResource(LegalEntityRoles, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrDepartmentCreate" or "HrDepartmentUpdate" or "HrDepartmentStatus" => TenantResource(HrDepartments, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrLeaveTypeCreate" or "HrLeaveTypeStatus" => TenantResource(HrLeaveTypes, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrLeaveRequestCreate" or "HrLeaveRequestUpdate" or "HrLeaveRequestStatus" or "HrLeaveRequestDecision" or "HrLeaveRequestCancellation" =>
            TenantResource(HrLeaveRequests, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrLeaveBalanceCreate" or "HrLeaveBalanceAccrue" or "HrLeaveBalanceDecision" => TenantResource(HrLeaveBalanceEntries, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrAbsenceCreate" or "HrAbsenceStatus" or "HrAbsenceDecision" => TenantResource(HrAbsences, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "CredentialTypeSave" or "CredentialTypeStatus" or "CredentialTypeCandidates" => TenantResource(CredentialTypes, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "PersonCredentialFileStage" or "PersonCredentialFileAccept" => TenantResource(PersonCredentialFiles, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "PersonCredentialSave" or "PersonCredentialSubmit" or "PersonCredentialRenew" or "PersonCredentialCancel" or "PersonCredentialVerify" =>
            TenantResource(PersonCredentials, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrContractFileStage" or "HrContractFileAccept" => TenantResource(HrContractFiles, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrContractTypeCreate" or "HrContractTypeStatus" => TenantResource(HrContractTypes, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrContractCreate" or "HrContractUpdate" or "HrContractStatus" or "HrContractEvidence" or "HrContractDecision" or "HrContractEnd" =>
            TenantResource(HrContracts, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrExitPlanCreate" or "HrExitPlanUpdate" or "HrExitPlanStatus" or "HrExitPlanDecision" => TenantResource(HrExitPlans, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrTransferCreate" or "HrTransferUpdate" or "HrTransferStatus" or "HrTransferDecision" => TenantResource(HrTransfers, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrShiftTemplateCreate" or "HrShiftTemplateUpdate" or "HrShiftTemplateStatus" or "HrShiftTemplateDecision" => TenantResource(HrShiftTemplates, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrShiftRosterCreate" or "HrShiftRosterRevise" or "HrShiftRosterAmend" or "HrShiftRosterStatus" or "HrShiftRosterDecision" or "HrShiftRosterImport" => TenantResource(HrShiftRosters, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrShiftAttendanceCreate" or "HrShiftAttendanceUpdate" or "HrShiftAttendanceDecision" or "HrShiftAttendanceStatement" => TenantResource(HrShiftAttendances, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrShiftAssignmentAcknowledge" => TenantResource(HrShiftAssignments, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrShiftCaseRequest" or "HrShiftCaseReport" or "HrShiftCaseResponse" or "HrShiftCaseDecision" => TenantResource(HrShiftCases, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrAccountLinkCreate" or "HrAccountLinkStatus" or "HrAccountLinkDecision" => TenantResource(HrPersonAccounts, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrPlacementCreate" or "HrPlacementUpdate" or "HrPlacementStatus" or "HrPlacementDecision" => TenantResource(HrPlacements, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrChecklistStart" or "HrChecklistStep" => TenantResource(HrChecklists, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrRuleSetCreate" or "HrRuleSetUpdate" or "HrRuleSetStatus" or "HrRuleSetDecision" => TenantResource(HrRuleSets, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrPositionDefinitionCreate" or "HrPositionDefinitionUpdate" or "HrPositionDefinitionStatus" => TenantResource(HrPositionDefinitions, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrPositionLinkSave" => TenantResource(HrPositionLinks, x => x.TenantId == r.TenantId && x.CrewPositionId == r.ResourceId, asynchronous, ct),
        "HrTrainingPlanCreate" or "HrTrainingPlanUpdate" or "HrTrainingPlanStatus" or "HrTrainingPlanCompletion" or "HrTrainingPlanVerification" => TenantResource(HrTrainingPlanItems, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrQualificationReviewOpen" or "HrQualificationReviewDecision" => TenantResource(HrQualificationReviews, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrPersonCreate" or "HrPersonUpdate" or "HrPersonVerify" => TenantResource(Persons, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrEmploymentCreate" or "HrEmploymentStatus" => TenantResource(Employments, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrAssignmentCreate" or "HrAssignmentStatus" => TenantResource(HrAssignments, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "HrActualEventRecord" => TenantResource(HrActualEvents, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "CrewPersonSave" or "CrewIdentityConvert" => TenantResource(Persons, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "CrewProfileSave" or "CrewPhotoSave" => TenantResource(CrewPersonalProfiles, x => x.TenantId == r.TenantId && x.PersonId == r.ResourceId, asynchronous, ct),
        "SourceDraftSave" => TenantResource(RegisterDrafts, x => x.TenantId == r.TenantId && x.Kind == "Source" && x.Id == r.ResourceId, asynchronous, ct),
        "RequirementDraftSave" => TenantResource(RegisterDrafts, x => x.TenantId == r.TenantId && x.Kind == "Requirement" && x.Id == r.ResourceId, asynchronous, ct),
        // MD-02: a deleted definition is gone when its receipt is written; ownership was checked under the tenant filter before delete.
        "FleetGroupCreate" or "FleetGroupUpdate" or "FleetGroupStatusChange" => TenantResource(FleetGroups, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "VesselTypeCreate" or "VesselTypeUpdate" or "VesselTypeStatusChange" => TenantResource(VesselTypes, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        // MD-04: a deleted catalog part is gone when its receipt is written; ownership was checked under the tenant filter before delete.
        "PartCatalogCreate" or "PartCatalogUpdate" or "PartCatalogStatusChange" => TenantResource(PartCatalogItems, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        // MD-03: a deleted training type is gone when its receipt is written; ownership was checked under the tenant filter before delete.
        "TrainingTypeCreate" or "TrainingTypeUpdate" or "TrainingTypeStatusChange" => TenantResource(TrainingTypes, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        // MD-03: a deleted equipment type is gone when its receipt is written; ownership was checked under the tenant filter before delete.
        "EquipmentTypeCreate" or "EquipmentTypeUpdate" or "EquipmentTypeStatusChange" => TenantResource(EquipmentTypes, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "VesselCreate" or "VesselUpdate" or "VesselStatusChange" or "VesselClassificationChange" or "VesselParticularsChange" or "VesselIdentityRecord" => OwnedVessel(Vessels, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.Id, asynchronous, ct),
        "ProfileSave" => OwnedVessel(RegulatoryDrafts, x => x.TenantId == r.TenantId && x.VesselId == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewCatalogSave" => OwnedVessel(CrewCatalogHeads, x => x.TenantId == r.TenantId && x.VesselId == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewSave" => OwnedVessel(CrewAssignments, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CredentialSave" => OwnedVessel(Credentials, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewCredentialAssertionRecord" => OwnedVessel(CrewCredentialAssertions, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewCompetenceRequirementSave" => OwnedVessel(CrewCompetenceRequirements, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewCompetenceRecordSave" => OwnedVessel(CrewCompetenceRecords, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewCompetenceSignOff" => OwnedVessel(CrewCompetenceSignOffs, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "SafeManningDecisionRecord" => OwnedVessel(CrewSafeManningDecisions, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CompetenceDefinitionSave" or "CompetenceDefinitionState" => TenantResource(CompetenceDefinitions, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "CrewDutyLedgerSave" or "CrewDutyLedgerState" => OwnedVessel(CrewDutyLedgers, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewRestSignature" => OwnedVessel(CrewRestSignatures, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewRestExceptionSave" or "CrewRestExceptionDecide" => OwnedVessel(CrewRestExceptions, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewRestAuthorizationGrant" or "CrewRestAuthorizationRevoke" => OwnedVessel(CrewRestSigningAuthorizations, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewEmergencyDutySave" => OwnedVessel(CrewEmergencyDuties, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CrewRotationPlanSave" or "CrewRotationPlanState" or "CrewRotationPlanApprove" or "CrewRotationPlanApply" => OwnedVessel(CrewRotationPlans, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "WatchHandoverSave" or "WatchHandoverState" => OwnedVessel(WatchHandovers, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        // UX-OPS-REMOVE: the receipt names the cancelled record; its vessel is the one of the cancellation row of the same write.
        "RecordCancellation" => OwnedVessel(RecordCancellations, x => x.TenantId == r.TenantId && x.RecordId == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "VoyagePortCallSave" => OwnedVessel(VoyagePortCalls, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "VoyageSave" or "VoyageState" or "VoyageActualRecord" or "VoyageClose" => OwnedVessel(Voyages, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CyberAssetSave" or "CyberAssetState" => OwnedVessel(CyberAssets, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId ?? Guid.Empty, asynchronous, ct),
        "CyberCompanyAssetSave" or "CyberCompanyAssetState" => TenantResource(CyberAssets, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, asynchronous, ct),
        "CyberControlSave" or "CyberControlState" or "CyberControlReview" => OwnedVessel(CyberControls, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CyberIncidentSave" or "CyberIncidentDecision" or "CyberIncidentStep" => OwnedVessel(CyberIncidents, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CyberContainmentPropose" or "CyberContainmentReview" or "CyberOtAuthorize" or "CyberContainmentEffect" => OwnedVessel(CyberContainments, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CyberRestoreTestRecord" or "CyberRestoreTestReview" => OwnedVessel(CyberRestoreTests, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "CargoCaseSave" or "CargoCaseState" or "CargoRetractionReview" or "CargoClassificationReview" or "CargoObservationRecord" or "CargoObservationReview" =>
            OwnedVessel(CargoCases, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "ArrivalAssessmentRecord" => OwnedVessel(ArrivalAssessments, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "ArrivalDecisionRecord" => OwnedVessel(ArrivalDecisions, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "ImportCommit" or "CrewImportLegacyConvert" => OwnedVessel(ImportBatches, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "EquipmentSave" or "EquipmentStatusChange" => OwnedVessel(Assets, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "MaintenanceSave" => OwnedVessel(MaintenancePlans, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "TugSave" or "TugSubmit" or "TugCancel" => OwnedVessel(TugJobs, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "TugPlanSave" => OwnedVessel(TugDraftPlans, x => x.TenantId == r.TenantId && x.JobId == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "DocumentDraftSave" => OwnedVessel(Documents, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        "FileFinalize" => OwnedVessel(StoredFiles, x => x.TenantId == r.TenantId && x.Id == r.ResourceId, x => x.VesselId, asynchronous, ct),
        _ => new ValueTask<Guid?>((Guid?)null)
    };

    private async ValueTask<Guid?> TenantResource<T>(DbSet<T> set, Expression<Func<T, bool>> owner,
        bool asynchronous, CancellationToken cancellationToken) where T : class
    {
        if (!set.Local.Any(owner.Compile()) && !(asynchronous
            ? await set.AsNoTracking().AnyAsync(owner, cancellationToken) : set.AsNoTracking().Any(owner)))
            throw new InvalidOperationException("Audit parent ownership is unavailable.");
        // Actual tenant/person/catalog ownership is confirmed; it does not imply a vessel assignment.
        return null;
    }

    private ValueTask<Guid?> ParentVessel(EntityEntry entry, bool asynchronous, CancellationToken ct) => entry.Entity switch
    {
        MaintenanceObservationRevocation r => OwnedVessel(MaintenanceObservations,
            x => x.TenantId == r.TenantId && x.Id == r.ObservationId, x => x.VesselId, asynchronous, ct),
        EvaluationRule r => OwnedVessel(ApplicabilityEvaluations,
            x => x.TenantId == r.TenantId && x.Id == r.EvaluationId, x => x.VesselId, asynchronous, ct),
        EvaluationQualification r => OwnedVessel(ApplicabilityEvaluations,
            x => x.TenantId == r.TenantId && x.Id == r.EvaluationId, x => x.VesselId, asynchronous, ct),
        CommandReceipt r => ReceiptVessel(r, asynchronous, ct),
        _ => new ValueTask<Guid?>((Guid?)null)
    };

    private static bool TrustedRoleSnapshot(string? value)
    {
        if (value is not { Length: > 0 and <= 600 }) return false;
        var roles = value.Split(',');
        return roles.Length is > 0 and <= 16 && roles.All(x => x.Length == 36 && Guid.TryParseExact(x, "D", out var id) && id != Guid.Empty) &&
            roles.Distinct(StringComparer.OrdinalIgnoreCase).Count() == roles.Length;
    }

    private async ValueTask<List<AuditEvent>> PrepareAudit(bool asynchronous, CancellationToken cancellationToken)
    {
        ChangeTracker.DetectChanges();
        var changes = ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();
        if (changes.Count == 0) return [];
        FleetCatalogDraftStorage.Guard(this, changes);
        ParameterStorage.Guard(changes);
        AccountMembershipStorage.Guard(changes);
        TenantRoleStorage.Guard(changes);
        LocalIdentityStorage.Guard(changes);
        InvitationDeliveryStorage.Guard(changes);
        ControlledDocumentStorage.Guard(this, changes);
        await RetiredVesselGuard.Guard(this, changes, asynchronous, cancellationToken);
        if (string.IsNullOrWhiteSpace(actor.Id) || string.IsNullOrWhiteSpace(actor.Type) || string.IsNullOrWhiteSpace(actor.CorrelationId))
            throw new InvalidOperationException("An authenticated or explicit system actor and correlation ID are required.");
        if (actor.Command != null && !actor.Command.IsValid)
            throw new InvalidOperationException("Invalid audit command context.");
        var currentWebCommand = actor.Source == "WebCommand";
        if (currentWebCommand && (actor.Type != "User" || actor.Command == null || !TrustedRoleSnapshot(actor.RoleContext)))
            throw new InvalidOperationException("Current web writes require trusted role and command provenance.");
        if (changes.Any(e => e.Entity is AuditEvent or SecurityEvent))
            throw new InvalidOperationException("Audit events are generated by the context and cannot be directly changed.");
        InboxNoticeStorage.Guard(changes);
        DueNoticeStorage.Guard(changes);
        WebPushStorage.Guard(changes);
        VdrStorage.Guard(changes);
        VdrAutomationStorage.Guard(changes);
        if (changes.Any(e => e.Entity is RateLimitCounter))
            throw new InvalidOperationException("Rate-limit counters are technical state outside the audited business write path.");
        if(changes.Any(e=>e.Entity is VesselCertificateRevision or CertificateRenewalRevision or CertificateAssertionEvent or CertificateCommandReceipt or CertificateSupersession && e.State!=EntityState.Added))
            throw new InvalidOperationException("Certificate and renewal history/receipts are immutable.");
        if(changes.Any(e=>e.Entity is VesselCertificate or CertificateRenewal or CertificateAssertionHead && (e.State==EntityState.Deleted || e.State==EntityState.Modified &&
            (e.Properties.Any(p=>p.IsModified && p.Metadata.Name!="Revision") || (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue!+1))))
            throw new InvalidOperationException("Certificate and renewal ownership are immutable; append one revision.");
        // DEV-104: checklist history and receipts are append-only; the head only advances its revision.
        if(changes.Any(e=>e.Entity is PreSurveyChecklistRevision or PreSurveyReceipt && e.State!=EntityState.Added))
            throw new InvalidOperationException("Pre-survey checklist history and receipts are immutable.");
        if(changes.Any(e=>e.Entity is PreSurveyChecklist && (e.State==EntityState.Deleted || e.State==EntityState.Modified &&
            (e.Properties.Any(p=>p.IsModified && p.Metadata.Name!="Revision") || (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue!+1))))
            throw new InvalidOperationException("Pre-survey checklist ownership is immutable; append one revision.");
        if (changes.Any(e => e.Entity is DailyOfflineLifecycle or DailyOfflineOutcome && e.State != EntityState.Added))
            throw new InvalidOperationException("Daily offline lineage is immutable.");
        if (changes.Any(e => e.Entity is DailyOfflineEnrollment && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("ExpiresAt" or "RevokedAt" or "PublicKey")) ||
             e.Property("RevokedAt").OriginalValue != null ||
             (DateTimeOffset)e.Property("ExpiresAt").CurrentValue! < (DateTimeOffset)e.Property("ExpiresAt").OriginalValue! ||
             e.Property("PublicKey").OriginalValue != null && !Equals(e.Property("PublicKey").OriginalValue,e.Property("PublicKey").CurrentValue)))))
            throw new InvalidOperationException("Daily offline ownership and key identity are immutable.");
        if(changes.Any(e=>e.Entity is DefectRevision or DefectReceipt && e.State!=EntityState.Added))
            throw new InvalidOperationException("Defect history and outcomes are immutable.");
        if(changes.Any(e=>e.Entity is Defect && (e.State==EntityState.Deleted || e.State==EntityState.Modified &&
            (e.Properties.Any(p=>p.IsModified && p.Metadata.Name is not("FieldsJson" or "AssetId" or "AssetRevision" or "AssetVersion" or "AssetHash" or "SourceVersion" or "Hash" or "Provenance" or "ActorId" or "SavedAt" or "Revision")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue!+1))))
            throw new InvalidOperationException("Defect ownership is immutable; append one revision.");
        if(changes.Any(e=>e.Entity is WorkOrderRevision or WorkOrderReceipt && e.State!=EntityState.Added))
            throw new InvalidOperationException("WorkOrder history and outcomes are immutable.");
        if(changes.Any(e=>e.Entity is WorkOrder && (e.State==EntityState.Deleted || e.State==EntityState.Modified &&
            (e.Properties.Any(p=>p.IsModified && p.Metadata.Name is not("FieldsJson" or "PlanId" or "PlanRevision" or "PlanVersion" or "PlanHash" or "PlanSourceVersion" or "SourceVersion" or "Hash" or "Provenance" or "ActorId" or "SavedAt" or "Revision")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue!+1))))
            throw new InvalidOperationException("WorkOrder ownership is immutable; append one revision.");
        RiskStorage.Guard(changes);
        MocStorage.Guard(changes);
        PermitToWorkStorage.Guard(changes);
        CompanyRuleStorage.Guard(changes);
        TenantConfigurationStorage.Guard(changes);
        OfflinePolicySettingStorage.Guard(changes);
        ShipRecordStorage.Guard(changes);
        ValueMeasurementStorage.Guard(changes);
        SafetyCultureStorage.Guard(changes);
        ManagementReviewStorage.Guard(changes);
        HrShiftStorage.Guard(changes);
        HrShiftCaseStorage.Guard(changes);
        HrPlacementStorage.Guard(changes);
        HrRuleStorage.Guard(changes);
        HrTalentStorage.Guard(changes);
        HrContractFileStorage.Guard(changes);
        PersonCredentialStorage.Guard(changes);
        CredentialTypeStorage.Guard(changes);
        IntegrationStorage.Guard(changes);
        RecommendationStorage.Guard(changes);
        RecognitionStorage.Guard(changes);
        RewardStorage.Guard(changes);
        IdeaStorage.Guard(changes);
        SupplyStorage.Guard(changes);
        FinanceStorage.Guard(changes);
        PayrollStorage.Guard(changes);
        RiskReviewStorage.Guard(changes);
        WorkflowStorage.Guard(changes);
        WorkflowRunStorage.Guard(changes);
        IntegrationRunStorage.Guard(changes);
        PmsStorage.Guard(changes);
        PhotoDefectStorage.Guard(changes);
        PhotoNameplateStorage.Guard(changes);
        RemoteOperationStorage.Guard(changes);
        ReadinessChangeStorage.Guard(changes);
        WorkOrderExecutionStorage.Guard(changes);
        TechnicalRecordStorage.Guard(changes);
        ControlledDocumentSecurityStorage.Guard(changes);
        VoiceEventDraftStorage.Guard(changes);
        PilotMetricsStorage.Guard(changes, Clock.GetUtcNow());
        TowageStorage.Guard(changes);
        SafetyEventStorage.Guard(changes);
        SafetyEventFileStorage.Guard(changes);
        SafetyRecordStorage.Guard(changes);
        TugWeatherStorage.Guard(changes);
        SmsReviewStorage.Guard(changes);
        EmissionStorage.Guard(changes);
        CrewAppraisalStorage.Guard(changes);
        CrewSelfServiceStorage.Guard(changes);
        FieldOperationsStorage.Guard(changes);
        if(changes.Any(e=>e.Entity is ShipOpsLifecycleEvent && e.State!=EntityState.Added))
            throw new InvalidOperationException("Ship operations lifecycle events are immutable.");
        AssuranceStorage.Guard(changes);
        TugOperationsOfflineStorage.Guard(changes);
        CertificateRenewalOfflineStorage.Guard(changes);
        PermitToWorkOfflineStorage.Guard(changes);
        RiskAssessmentOfflineStorage.Guard(changes);
        ImportReconciliationStorage.Guard(changes);
        PilotGateStorage.Guard(changes);
        PilotProgramStorage.Guard(changes);
        if(changes.Any(e=>e.Entity is DowntimeRevision or DowntimeReceipt && e.State!=EntityState.Added))
            throw new InvalidOperationException("Downtime history and outcomes are immutable.");
        if(changes.Any(e=>e.Entity is Downtime && (e.State==EntityState.Deleted || e.State==EntityState.Modified &&
            (e.Properties.Any(p=>p.IsModified && p.Metadata.Name is not("FieldsJson" or "OriginJson" or "StartedAt" or "SourceVersion" or "Hash" or "Provenance" or "ActorId" or "SavedAt" or "Revision" or "ClosureState" or "ClaimEvidenceJson")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue!+1))))
            throw new InvalidOperationException("Downtime ownership is immutable; append one revision.");
        if(changes.Any(e=>e.Entity is ShipOperationRevision or ShipOperationReceipt && e.State!=EntityState.Added))
            throw new InvalidOperationException("Ship operation history and outcomes are immutable.");
        if(changes.Any(e=>e.Entity is ShipOperation && (e.State==EntityState.Deleted || e.State==EntityState.Modified &&
            (e.Properties.Any(p=>p.IsModified && p.Metadata.Name is not("FieldsJson" or "OriginJson" or "SourceVersion" or "Hash" or "Provenance" or "ActorId" or "SavedAt" or "OccurredAt" or "EndedAt" or "Revision" or "SofState" or "FinalRevision")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue!+1))))
            throw new InvalidOperationException("Ship operation ownership is immutable; append one revision.");
        if (changes.Any(e => e.Entity is DailyOperationRevision or DailyOperationReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Daily operation history and command outcomes are immutable.");
        if (changes.Any(e => e.Entity is DailyReviewEvent or DailyReviewReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Recorded daily human review provenance is immutable.");
        if (changes.Any(e => e.Entity is DailyEngineReferenceEvent or DailyEngineReferenceReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Engine log reference links and outcomes are immutable.");
        if (changes.Any(e => e.Entity is DailyEngineReferenceHead && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name != "Sequence") ||
                (long)e.Property("Sequence").CurrentValue! != (long)e.Property("Sequence").OriginalValue! + 1))))
            throw new InvalidOperationException("Engine log reference ownership is immutable; append one event.");
        if (changes.Any(e => e.Entity is DailyReviewHead && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name != "Sequence") ||
                (long)e.Property("Sequence").CurrentValue! != (long)e.Property("Sequence").OriginalValue! + 1))))
            throw new InvalidOperationException("Daily review ownership is immutable; append one event.");
        if (changes.Any(e => e.Entity is DailyOperation && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("FieldsJson" or "Hash" or "Provenance" or "ActorId" or "SavedAt" or "Revision")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Daily operation identity is immutable; edits append one revision.");
        if (changes.Any(e => e.Entity is NotificationEvent or NotificationReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Notification lifecycle and receipts are immutable.");
        if (changes.Any(e => e.Entity is NotificationDispatchState && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("LeaseOwner" or "LeaseUntil" or "NextRunAt" or "LastCompletedAt" or "SourceOffset" or "Revision")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Notification dispatch ownership is immutable.");
        if (changes.Any(e => e.Entity is NotificationEpisode && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("Active" or "LastKnownActive" or "Episode" or "SourceContextHash" or "Revision")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Notification episode ownership is immutable.");
        if (changes.Any(e => e.Entity is Notification && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not "State" and not "Revision" and not nameof(Notification.EscalationRoleId) and
                not nameof(Notification.EscalationRuleId) and not nameof(Notification.EscalationMembershipId) and not nameof(Notification.EscalationIssue)) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1 || !NotificationEscalationChangeAllowed(e)))))
            throw new InvalidOperationException("Notification source and routing are immutable.");
        if (changes.Any(e => e.Entity is NotificationPreference && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("MutedAdvisory" or "QuietStart" or "QuietEnd" or "QuietZoneId" or "Revision")) ||
                (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Notification preference ownership is immutable.");
        if (changes.Any(e => e.Entity is RegulatoryQualificationEvent or RegulatoryFactAttestation or EvaluationQualification or RegulatoryQualificationReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Regulatory qualification lineage is immutable.");
        if (changes.Any(e => e.Entity is RegulatoryQualificationHead && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && p.Metadata.Name != "Revision"))))
            throw new InvalidOperationException("Regulatory qualification scope is immutable.");
        if (changes.Any(e => e.Entity is HumanReviewEvent or HumanReviewReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Human review history is immutable.");
        if (changes.Any(e => e.Entity is HumanReviewHead && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && p.Metadata.Name != "Revision"))))
            throw new InvalidOperationException("Human review scope is immutable.");
        if (changes.Any(e => e.Entity is ControlEvidenceRevision or ControlEvidenceRequirement or ControlEvidenceEdge or ControlEvidenceReceipt or ControlStateEvent or TugCapabilityBinding or OperationEquipmentBinding or EvaluationOwningReference or EvaluationUpstreamReference or MsmdRoleBinding && e.State != EntityState.Added))
            throw new InvalidOperationException("Control/evidence lineage is immutable.");
        if (changes.Any(e => e.Entity is ControlEvidenceHead head && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified &&
            !(p.Metadata.Name == "Revision" || p.Metadata.Name is "ControlState" or "PublishedRevision" && head.Kind == "Control" || p.Metadata.Name is "WithdrawnAt" or "WithdrawnBy" or "WithdrawalReason" && head.Kind == "Evidence" && p.OriginalValue == null)))))
            throw new InvalidOperationException("Control/evidence ownership is immutable.");
        // A withdrawal closes the record: it changes nothing else, and no revision follows it.
        if (changes.Any(e => e.Entity is ControlEvidenceHead { WithdrawnAt: not null } head && (e.State == EntityState.Added || e.State == EntityState.Modified && (e.Property(nameof(ControlEvidenceHead.WithdrawnAt)).OriginalValue != null || head.WithdrawnBy == null || head.WithdrawalReason == null ||
            changes.Any(x => x.State == EntityState.Added && x.Entity is ControlEvidenceRevision r && r.TenantId == head.TenantId && r.VesselId == head.VesselId && r.Kind == head.Kind && r.Id == head.Id)))))
            throw new InvalidOperationException("A withdrawn evidence record is closed.");
        // DEV-040: override events and compliance receipts are append-only; the override head only
        // changes state/approver/grant/sequence, never its pinned evaluation, scope, reason or validity,
        // and each state change carries its exact next event.
        if (changes.Any(e => e.Entity is ApplicabilityOverrideEvent or ComplianceCommandReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Applicability override history is immutable.");
        if (changes.Any(e => e.Entity is ApplicabilityOverride && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "ApproverId" or "AuthorityGrantId" or "Sequence")))))
            throw new InvalidOperationException("Applicability override scope is immutable.");
        if (changes.Any(e => e.Entity is ApplicabilityOverride head && e.State is EntityState.Added or EntityState.Modified &&
            !changes.Any(x => x.State == EntityState.Added && x.Entity is ApplicabilityOverrideEvent ev && ev.TenantId == head.TenantId &&
                ev.VesselId == head.VesselId && ev.OverrideId == head.Id && ev.Sequence == head.Sequence && ev.ToState == head.State &&
                (e.State == EntityState.Added ? ev.FromState == null && head.Sequence == 1 :
                    ev.FromState == (string?)e.Property(nameof(ApplicabilityOverride.State)).OriginalValue &&
                    head.Sequence == (long)e.Property(nameof(ApplicabilityOverride.Sequence)).OriginalValue! + 1))))
            throw new InvalidOperationException("Applicability override change requires its event.");
        // DEV-028: a control lifecycle change is never silent; it carries its exact append-only event
        // (a stored NULL state is the derived DRAFT of a control with no lifecycle event yet).
        if (changes.Any(e => e.Entity is ControlEvidenceHead head && e.State == EntityState.Modified && e.Property(nameof(ControlEvidenceHead.ControlState)).IsModified &&
            !changes.Any(x => x.State == EntityState.Added && x.Entity is ControlStateEvent ev && ev.TenantId == head.TenantId && ev.VesselId == head.VesselId && ev.ControlId == head.Id &&
                ev.ToState == head.ControlState && ev.FromState == ((string?)e.Property(nameof(ControlEvidenceHead.ControlState)).OriginalValue ?? "DRAFT"))))
            throw new InvalidOperationException("Control lifecycle change requires its event.");
        // 62.01 §6 current pointer: it moves only with the exact PUBLISH (recording what it
        // supersedes) or RETIRE event; a successor draft/review/approval never moves it.
        if (changes.Any(e => e.Entity is ControlEvidenceHead head && e.State == EntityState.Modified && e.Property(nameof(ControlEvidenceHead.PublishedRevision)).IsModified &&
            !changes.Any(x => x.State == EntityState.Added && x.Entity is ControlStateEvent ev && ev.TenantId == head.TenantId && ev.VesselId == head.VesselId && ev.ControlId == head.Id &&
                (ev.ReasonCode == "PUBLISH" && head.PublishedRevision == ev.ControlRevision && ev.SupersedesRevision == (long?)e.Property(nameof(ControlEvidenceHead.PublishedRevision)).OriginalValue ||
                 ev.ReasonCode == "RETIRE" && head.PublishedRevision == null && ev.ControlRevision == (long?)e.Property(nameof(ControlEvidenceHead.PublishedRevision)).OriginalValue))))
            throw new InvalidOperationException("Control publication pointer change requires its event.");
        if (changes.Any(e => e.Entity is ControlEvidenceHead head && e.State == EntityState.Added && (head.ControlState != null || head.PublishedRevision != null)))
            throw new InvalidOperationException("A new control starts without a lifecycle state.");
        if (changes.Any(e => e.Entity is RuleRevision or ApplicabilityEvaluation or EvaluationRule or ApplicabilityReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Applicability lineage is immutable.");
        if (changes.Any(e => e.Entity is RuleDraft && e.State == EntityState.Deleted))
            throw new InvalidOperationException("Rule history cannot be removed.");
        if (changes.Any(e => e.Entity is TugOfflineOutcome or TugOfflineLifecycle && e.State != EntityState.Added))
            throw new InvalidOperationException("Tug offline lineage is immutable.");
        if (changes.Any(e => e.Entity is TugOfflineEnrollment && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name is not "ExpiresAt" and not "RevokedAt" and not "PublicKey") ||
            e.State == EntityState.Modified && e.Property("PublicKey").IsModified && e.Property("PublicKey").OriginalValue != null)))
            throw new InvalidOperationException("Tug offline enrollment identity is immutable.");
        if (changes.Any(e => e.Entity is OfflineLeaseWindowRecord && e.State != EntityState.Added))
            throw new InvalidOperationException("Offline lease window history is immutable.");
        if (changes.Any(e => e.Entity is VesselIdentityEntry && e.State != EntityState.Added))
            throw new InvalidOperationException("Vessel identity history is append-only.");
        if (changes.Any(e => e.Entity is OfflineOutcome or OfflineLifecycle && e.State != EntityState.Added))
            throw new InvalidOperationException("Offline lineage is immutable.");
        if (changes.Any(e => e.Entity is OfflineEnrollment && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name is not "ExpiresAt" and not "RevokedAt" and not "PublicSigningKey") ||
            e.State == EntityState.Modified && e.Property("PublicSigningKey").IsModified && e.Property("PublicSigningKey").OriginalValue != null)))
            throw new InvalidOperationException("Offline capture context is immutable.");
        if (changes.Any(e => e.Entity is TugJobRevision or TugJobClosure or TugOwner or TugAssignment or TugDraftPlanRevision or TugDraftPlanTug && e.State != EntityState.Added))
            throw new InvalidOperationException("Tug lineage is immutable.");
        // DEV-083..085: human acknowledgements, verifications, GO/NO_GO decisions, equipment revisions and
        // receipts are append-only. The proposal head changes only its lifecycle fields; the equipment head
        // keeps its tug and kind.
        if (changes.Any(e => e.Entity is TugAssignmentResponse or TowEquipmentRevision or TowEquipmentVerification or TugReadinessDecision or TugReadinessReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Tug readiness human records are immutable.");
        // DEV-059: the Master departure decision lineage and its receipts are append-only.
        if (changes.Any(e => e.Entity is DepartureDecision or DepartureReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Departure decisions are immutable.");
        // DEV-073/093: verdicts and receipts are append-only; an item changes only its current verdict columns, a campaign only
        // its lifecycle columns, and a closed campaign never changes again. Nothing is deleted.
        if (changes.Any(e => e.Entity is RegulatoryReviewVerdict or RegulatoryReviewReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Regulatory review verdicts are immutable.");
        if (changes.Any(e => e.Entity is RegulatoryReviewItem && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && !RegulatoryReviewStorage.ItemVerdictColumns.Contains(p.Metadata.Name)))))
            throw new InvalidOperationException("Regulatory review item pins are immutable.");
        if (changes.Any(e => e.Entity is RegulatoryReviewCampaign && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && !RegulatoryReviewStorage.CampaignMutableColumns.Contains(p.Metadata.Name)) ||
             Poseidon.Domain.RegulatoryReviewPolicy.Terminal((string)e.Property("State").OriginalValue!)))))
            throw new InvalidOperationException("Regulatory review campaign scope is immutable.");
        if (changes.Any(e => e.Entity is TugAssignmentProposal && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "MasterAck" or "CancelledAt" or "CancelledBy" or "CancelReason" or "Revision")))))
            throw new InvalidOperationException("Tug assignment scope is immutable.");
        if (changes.Any(e => e.Entity is TowEquipmentItem && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Property("VesselId").IsModified || e.Property("Kind").IsModified))))
            throw new InvalidOperationException("Tow equipment identity is immutable.");
        if (changes.Any(e => e.Entity is TugDraftPlan && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Property("VesselId").IsModified || e.Property("JobId").IsModified))))
            throw new InvalidOperationException("Draft plan ownership is immutable.");
        if (changes.Any(e => e.Entity is TugJob && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Property("VesselId").IsModified || e.Property("JobNumber").IsModified || Equals(e.Property("Status").OriginalValue, Poseidon.Domain.TugJobLifecycle.Closed)))))
            throw new InvalidOperationException("Tug request identity is immutable and a closed job stays as it was closed.");
        if (changes.Any(e => e.Entity is MaintenanceObservation or MaintenanceObservationRevocation && e.State != EntityState.Added))
            throw new InvalidOperationException("Observation lineage is immutable.");
        if (changes.Any(e => e.Entity is AssetRevision or MaintenancePlanRevision or TechnicalOwner or MaintenanceJob or MaintenanceJobRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Technical history and references are immutable.");
        if (changes.Any(e => e.Entity is Asset or MaintenancePlan && (e.State == EntityState.Deleted ||
            e.State == EntityState.Modified && e.Property("VesselId").IsModified)))
            throw new InvalidOperationException("Technical ownership is immutable.");
        if (changes.Any(e => e.Entity is CrewIdentityRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Crew identity lineage is immutable.");
        if (changes.Any(e => e.Entity is CrewCatalogEvent && e.State != EntityState.Added))
            throw new InvalidOperationException("Crew catalog lineage is immutable.");
        if (changes.Any(e => e.Entity is CrewCatalogHead && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Property("VesselId").IsModified)))
            throw new InvalidOperationException("Crew catalog ownership is immutable.");
        if (changes.Any(e => e.Entity is CrewPosition && e.State != EntityState.Added))
            throw new InvalidOperationException("Crew position references are immutable; use a distinct configured reference.");
        if (changes.Any(e => e.Entity is CrewPersonalProfileRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Crew profile lineage is immutable.");
        if (changes.Any(e => e.Entity is CrewPersonalProfile && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Property("PersonId").IsModified)))
            throw new InvalidOperationException("Crew profile ownership is immutable.");
        if (changes.Any(e => e.Entity is CrewAssignmentRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Crew revisions are immutable.");
        if (changes.Any(e => e.Entity is CrewAssignment && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Property(nameof(CrewAssignment.PersonId)).IsModified || e.Property(nameof(CrewAssignment.VesselId)).IsModified))))
            throw new InvalidOperationException("Crew ownership is immutable.");
        if (changes.Any(e => e.Entity is StoredFile && e.State != EntityState.Added))
            throw new InvalidOperationException("Stored file revisions are immutable.");
        if (changes.Any(e => e.Entity is DocumentVersion && e.State != EntityState.Added))
            throw new InvalidOperationException("Document draft snapshots are immutable; append a revision.");
        if (changes.Any(e => e.Entity is Document && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(Document.Revision)))))
            throw new InvalidOperationException("Document ownership is immutable.");
        if (changes.Any(e => e.Entity is FileStage && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(FileStage.State)))))
            throw new InvalidOperationException("File intent and ownership are immutable.");
        if (changes.Any(e => e.Entity is CommandReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Command receipts are immutable.");
        if (changes.Any(e => e.Entity is RegulatoryDraftRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Draft revisions are immutable.");
        if (changes.Any(e => e.Entity is VesselProfileFieldSource or VesselProfileFieldSourceReceipt && e.State != EntityState.Added))
            throw new InvalidOperationException("Profile field provenance and outcomes are immutable.");
        if (changes.Any(e => e.Entity is RegisterRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Register revisions are immutable.");
        if (changes.Any(e => e.Entity is RegisterDraft && (e.State == EntityState.Deleted ||
            e.State == EntityState.Modified && e.Property(nameof(RegisterDraft.Kind)).IsModified)))
            throw new InvalidOperationException("Register kind and history cannot be removed or reassigned.");
        if (changes.Any(e => e.Entity is ImportPreview or ImportRowResult or CredentialRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Import observations and credential history are immutable.");
        if (changes.Any(e => e.Entity is CrewCredentialAssertion or CrewCompetenceSignOff or CrewSafeManningDecision && e.State != EntityState.Added))
            throw new InvalidOperationException("Crew human assertions, sign-offs and Safe Manning decisions are immutable.");
        if (changes.Any(e => e.Entity is CrewCompetenceRequirement && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            new[] { "VesselId", "PositionId", "RequirementType" }.Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("Competence requirement ownership is immutable; retire instead of deleting.");
        if (changes.Any(e => e.Entity is CrewCompetenceRecord && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            new[] { "VesselId", "AssignmentId", "PersonId", "RequirementId", "Kind" }.Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("Competence record ownership and kind are immutable.");
        if (changes.Any(e => e.Entity is CrewRestSignature && e.State != EntityState.Added))
            throw new InvalidOperationException("Rest record signatures are append-only.");
        // REST-BACKEND-20261224: an authorization to sign on behalf of the master is kept; its only change is one revocation.
        if (changes.Any(e => e.Entity is CrewRestSigningAuthorization && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Property(nameof(CrewRestSigningAuthorization.RevokedAt)).OriginalValue != null || e.Properties.Any(p => p.IsModified &&
                p.Metadata.Name is not (nameof(CrewRestSigningAuthorization.RevokedAt) or nameof(CrewRestSigningAuthorization.RevokedBy) or nameof(CrewRestSigningAuthorization.RevokeReason) or nameof(CrewRestSigningAuthorization.Revision)))))))
            throw new InvalidOperationException("An authorization to sign rest records keeps its grant; only one revocation is recorded.");
        if (changes.Any(e => e.Entity is CrewRestException && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            new[] { "VesselId", "AssignmentId", "PersonId", "PeriodStart", "PeriodEnd", "Basis", "Reason", "RequestedBy", "RequestedAt" }.Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("A rest exception keeps its request; only its decision is recorded.");
        if (changes.Any(e => e.Entity is CrewRestException && e.State == EntityState.Modified && !Equals(e.Property("State").OriginalValue, "REQUESTED")))
            throw new InvalidOperationException("A decided rest exception is final.");
        if (changes.Any(e => e.Entity is CompetenceDefinitionRevision or CrewDutyLedgerRevision or CrewRotationPlanRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Competence definition, duty ledger and rotation plan revisions are append-only.");
        if (changes.Any(e => e.Entity is CompetenceDefinition or CrewDutyLedger or CrewEmergencyDuty or CrewRotationPlan && (e.State == EntityState.Deleted ||
            e.State == EntityState.Modified && (e.Entity switch {
                CompetenceDefinition => new[] { "Code" },
                CrewDutyLedger => ["VesselId", "AssignmentId", "PersonId"],
                CrewEmergencyDuty => ["VesselId", "Scenario", "DutyCode"],
                _ => ["VesselId", "PersonId"]
            }).Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("Crew planning ownership is immutable; withdraw, retire or cancel instead of deleting.");
        if (changes.Any(e => e.Entity is WatchHandoverRevision or VoyageRevision or VoyagePortCallRevision or VoyageClosure or ArrivalAssessment or ArrivalDecision && e.State != EntityState.Added))
            throw new InvalidOperationException("Handover and voyage revisions, arrival assessments and arrival decisions are append-only.");
        if (changes.Any(e => e.Entity is VoyagePortCall && (e.State == EntityState.Deleted || e.State == EntityState.Modified && (e.Property("VesselId").IsModified || e.Property("VoyageId").IsModified))))
            throw new InvalidOperationException("Port calls stay with their voyage; withdraw instead of deleting.");
        if (changes.Any(e => e.Entity is WatchHandover or Voyage && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Property("VesselId").IsModified)))
            throw new InvalidOperationException("Handover and voyage ownership is immutable; correct or cancel instead of deleting.");
        if (changes.Any(e => e.Entity is CyberRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Cyber record revisions are append-only.");
        if (changes.Any(e => e.Entity is CyberAsset or CyberControl or CyberIncident or CyberContainment or CyberRestoreTest && (e.State == EntityState.Deleted || e.State == EntityState.Modified && (e.Entity switch {
                CyberAsset => new[] { "VesselId", "CompanyId" },
                CyberControl => ["VesselId"],
                CyberRestoreTest => ["VesselId", "AssetId", "CompletedAt", "ContentJson", "ActorId", "RecordedAt"],
                CyberIncident i => e.Property("SafetyEventId").OriginalValue == null ? ["VesselId", "CaseNo"] : ["VesselId", "CaseNo", "SafetyEventId"],
                _ => ["VesselId", "IncidentId", "AssetId", "TargetKind", "Effect", "Rationale", "ProposedBy", "ProposedAt", "CaseRevision"]
            }).Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("Cyber record ownership and proposals are immutable; retire, correct or propose again instead.");
        if (changes.Any(e => e.Entity is CargoCaseRevision or CargoObservation or CargoReview && e.State != EntityState.Added))
            throw new InvalidOperationException("Cargo declaration revisions, observations and reviews are append-only.");
        if (changes.Any(e => e.Entity is CargoCase && (e.State == EntityState.Deleted || e.State == EntityState.Modified && e.Property("VesselId").IsModified)))
            throw new InvalidOperationException("Cargo declaration ownership is immutable; correct or retract instead of deleting.");
        if (changes.Any(e => e.Entity is Credential && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            new[] { "VesselId", "AssignmentId", "PersonId" }.Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("Credential ownership is immutable.");
        if (changes.Any(e => e.Entity is ImportBatch && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !LegacyImportStorage.IsConversion(e) &&
            (LegacyImportStorage.Protected(e) || new[] { "VesselId", "ActorId", "SessionHash", "AssignmentId", "Category", "TemplateVersion", "TemplateFingerprint", "CrewIdentityPolicyVersion", "SourceHash", "TableJson", "SourceName", "SourceLocator", "LegacyProtectedAt", "LegacyProtectionPolicyVersion", "LegacyProtectionIdentityVersion", "LegacyProtectionPurpose" }.Any(n => e.Property(n).IsModified)))))
            throw new InvalidOperationException("Import source and ownership are immutable.");
        if (changes.Any(e => e.Entity is LegalEntityFieldRevision or PersonFieldRevision or HrActualEvent or HrStateChange && e.State != EntityState.Added))
            throw new InvalidOperationException("HR field/source revisions and actual facts are append-only.");
        if (changes.Any(e => e.State == EntityState.Deleted && e.Entity is LegalEntityIdentifier or LegalEntityRole or Employment or HrAssignment or HrDepartment or
            HrLeaveType or HrLeaveRequest or HrLeaveBalanceEntry or HrAbsence or HrContractType or HrContract or HrExitPlan or HrTransfer))
            throw new InvalidOperationException("HR history is retained; retire, end or cancel instead of deleting.");
        if (changes.Any(e => e.State == EntityState.Modified && (
            e.Entity is LegalEntityIdentifier && new[] { "LegalEntityId", "Type", "Issuer", "Value", "CreatedBy", "CreatedAt", "SourceKind", "SourceRef" }.Any(n => e.Property(n).IsModified) ||
            e.Entity is LegalEntityRole && new[] { "LegalEntityId", "Role", "VesselId", "EffectiveFrom", "CreatedBy", "CreatedAt", "SourceKind", "SourceRef", "CancelledBy", "CancelledAt" }.Where(n => n is not ("CancelledBy" or "CancelledAt") || e.Property(n).OriginalValue != null).Any(n => e.Property(n).IsModified) ||
            e.Entity is LegalEntityRole && (string?)e.Property("State").OriginalValue == "Cancelled" ||
            e.Entity is HrDepartment && (new[] { "LegalEntityId", "Code", "CreatedBy", "CreatedAt" }.Any(n => e.Property(n).IsModified) ||
                (string?)e.Property("State").OriginalValue is "Retired" or "Cancelled" ||
                (string?)e.Property("State").OriginalValue != "Draft" && new[] { "Name", "ParentId", "EffectiveFrom", "PreparedBy", "Authors", "ApprovedBy", "ApprovedAt" }.Any(n => e.Property(n).IsModified)) ||
            e.Entity is HrLeaveType && (HrLeaveStorage.TypeFixed.Any(n => e.Property(n).IsModified) || (string?)e.Property("State").OriginalValue is "Retired" or "Cancelled") ||
            e.Entity is HrLeaveRequest && (HrLeaveStorage.RequestFixed.Any(n => e.Property(n).IsModified) || (string?)e.Property("State").OriginalValue is "Rejected" or "Cancelled" ||
                (string?)e.Property("State").OriginalValue != "Draft" && HrLeaveStorage.RequestPlan.Any(n => e.Property(n).IsModified)) ||
            e.Entity is HrLeaveBalanceEntry && (HrLeaveStorage.BalanceFixed.Any(n => e.Property(n).IsModified) || (string?)e.Property("State").OriginalValue != "Proposed") ||
            e.Entity is HrDepartment or HrLeaveRequest && !Poseidon.Domain.HrAuthorship.Kept((string[])e.Property("Authors").OriginalValue!, (string[])e.Property("Authors").CurrentValue!) ||
            // An end is written once; a recorded fact is annulled, never rewritten.
            e.Entity is HrAbsence && (HrLeaveStorage.AbsenceFixed.Any(n => e.Property(n).IsModified) || (string?)e.Property("State").OriginalValue == "Cancelled" ||
                e.Property("ActualTo").IsModified && e.Property("ActualTo").OriginalValue != null) ||
            HrContractStorage.Violates(e) ||
            e.Entity is Employment && new[] { "PersonId", "LegalEntityId", "EmployeeNo", "StartAt", "CreatedBy", "CreatedAt" }.Any(n => e.Property(n).IsModified) ||
            e.Entity is HrAssignment && new[] { "EmploymentId", "PersonId", "LegalEntityId", "Kind", "VesselId", "PositionId", "PlannedFrom", "PlannedTo", "PlannedZoneId", "PlannedBy", "PlannedAt" }.Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("HR identity, ownership and plan values are immutable; append a new record.");
        // UX-OPS-REMOVE: no step on a cancelled record, whichever path it came.
        await RecordCancellationStorage.Guard(this, changes, asynchronous, cancellationToken);
        // UAT4-NOTIFY: the shared decision hook. Notices are derived from the tracked state changes and audited below with them.
        emittedNotices = IsAdministrativeImport ? [] : await InboxNoticeEmitter.Emit(this, changes, actor.Id, asynchronous, cancellationToken);
        foreach (var notice in emittedNotices) changes.Add(Entry(notice));
        var events = new List<AuditEvent>();
        foreach (var entry in changes)
        {
            var scope = entry.Entity is Tenant tenant ? tenant.Id : ((ITenantEntity)entry.Entity).TenantId;
            if (scope == Guid.Empty || (!IsAdministrativeImport && scope != TenantId))
                throw new UnauthorizedAccessException("The write is outside the current tenant scope.");
            if (entry.State == EntityState.Modified && entry.Entity is ITenantEntity && entry.Property(nameof(ITenantEntity.TenantId)).IsModified)
                throw new UnauthorizedAccessException("Tenant ownership cannot be changed.");
            var key = entry.Metadata.FindPrimaryKey()!.Properties;
            var metadata = AuditMetadata.From(entry, await ParentVessel(entry, asynchronous, cancellationToken), actor.Command, currentWebCommand);
            events.Add(new AuditEvent
            {
                Id = Guid.NewGuid(), TenantId = scope, ActorId = actor.Id, ActorType = actor.Type,
                Action = entry.State.ToString(), EntityType = entry.Metadata.ClrType.Name,
                EntityId = entry.Entity is CommandReceipt receipt ? receipt.ResourceId.ToString() :
                    entry.Entity is CertificateCommandReceipt certificateReceipt ? certificateReceipt.ResourceId.ToString() :
                    entry.Entity is PreSurveyReceipt preSurveyReceipt ? preSurveyReceipt.ChecklistId.ToString() :
                    entry.Entity is WorkOrderExecutionReceipt executionReceipt ? executionReceipt.WorkOrderId.ToString() :
                    entry.Entity is TechnicalSupplyReceipt supplyReceipt ? supplyReceipt.ResourceId.ToString() :
                    entry.Entity is DailyOperationReceipt dailyReceipt ? dailyReceipt.RecordId.ToString() :
                    entry.Entity is DailyReviewReceipt reviewReceipt ? reviewReceipt.RecordId.ToString() :
                    entry.Entity is ApplicabilityReceipt applicabilityReceipt ? applicabilityReceipt.ResourceId.ToString() :
                    entry.Entity is HumanReviewReceipt humanReceipt ? humanReceipt.ResourceId.ToString() :
                    entry.Entity is RegulatoryQualificationReceipt regulatoryReceipt ? regulatoryReceipt.RuleId.ToString() :
                    entry.Entity is ControlEvidenceReceipt controlReceipt ? controlReceipt.ResourceId.ToString() :
                    entry.Entity is VesselProfileFieldSourceReceipt fieldReceipt ? fieldReceipt.VesselId + "/" + fieldReceipt.FieldPath + "/" + fieldReceipt.Sequence :
                    string.Join('/', key.Select(p => entry.Property(p.Name).CurrentValue)),
                CorrelationId = actor.CorrelationId, OccurredAt = AuditRecordingClock.GetUtcNow(),
                VesselId = metadata.VesselId, ResourceId = metadata.ResourceId,
                BeforeVersion = entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") != null ? (uint?)entry.Property("Version").OriginalValue : null,
                // Receipt save happens after PostgreSQL returned the business xmin, inside the same transaction.
                AfterVersion = entry.Entity is CommandReceipt command ? CommittedVersion(command) : entry.Entity is ApplicabilityReceipt applicability ? CommittedVersion(applicability) : entry.Entity is RegulatoryQualificationReceipt qr ? ChangeTracker.Entries<RegulatoryQualificationHead>().SingleOrDefault(e => e.Entity.TenantId == qr.TenantId && e.Entity.RuleId == qr.RuleId)?.Entity.Version : entry.Entity is HumanReviewReceipt hr ? ChangeTracker.Entries<HumanReviewHead>().SingleOrDefault(e => e.Entity.TenantId == hr.TenantId && e.Entity.VesselId == hr.VesselId && e.Entity.Id == hr.ResourceId)?.Entity.Version : entry.Entity is ControlEvidenceReceipt ce ? ChangeTracker.Entries<ControlEvidenceHead>().SingleOrDefault(e => e.Entity.TenantId == ce.TenantId && e.Entity.VesselId == ce.VesselId && e.Entity.Kind == ce.Kind && e.Entity.Id == ce.ResourceId)?.Entity.Version : null,
                RoleContext = actor.RoleContext, CapabilityContext = actor.CapabilityContext, ChangeSummary = metadata.Summary,
                BeforeRevision = metadata.BeforeRevision, AfterRevision = entry.Entity switch
                {
                    RegulatoryQualificationReceipt r => ChangeTracker.Entries<RegulatoryQualificationHead>().SingleOrDefault(e => e.Entity.TenantId == r.TenantId && e.Entity.RuleId == r.RuleId)?.Entity.Revision,
                    HumanReviewReceipt r => ChangeTracker.Entries<HumanReviewHead>().SingleOrDefault(e => e.Entity.TenantId == r.TenantId && e.Entity.VesselId == r.VesselId && e.Entity.Id == r.ResourceId)?.Entity.Revision,
                    ControlEvidenceReceipt r => ChangeTracker.Entries<ControlEvidenceHead>().SingleOrDefault(e => e.Entity.TenantId == r.TenantId && e.Entity.VesselId == r.VesselId && e.Entity.Kind == r.Kind && e.Entity.Id == r.ResourceId)?.Entity.Revision,
                    _ => metadata.AfterRevision
                },
                ResourceKind = metadata.Kind, ReasonStatus = actor.Type == "System" ? "SystemOperation" :
                    entry.Entity is RuleRevision or ControlEvidenceRevision or HumanReviewEvent or TugOfflineOutcome { ParentCommandId: not null } ? "RecordedControlledCode" : entry.Entity is OfflineOutcome { ParentCommandId: not null }
                    ? "RecordedProtected" : currentWebCommand ? "RecordedControlledCode" : "HistoricalUnavailable", Source = actor.Source
            });
            if(entry.Entity is CertificateCommandReceipt certificateOutcome) {
                if(certificateOutcome.Action=="CertificateAssertion") {
                    var saved=ChangeTracker.Entries<CertificateAssertionHead>().SingleOrDefault(e=>e.State==EntityState.Unchanged && e.Entity.TenantId==certificateOutcome.TenantId &&
                        e.Entity.VesselId==certificateOutcome.VesselId && e.Entity.CertificateId==certificateOutcome.CertificateId)?.Entity;
                    events[^1].AfterVersion=saved?.Version;events[^1].AfterRevision=saved?.Revision;
                }else if(certificateOutcome.RenewalId==null) {
                    var saved=ChangeTracker.Entries<VesselCertificate>().SingleOrDefault(e=>e.State==EntityState.Unchanged && e.Entity.TenantId==certificateOutcome.TenantId &&
                        e.Entity.VesselId==certificateOutcome.VesselId && e.Entity.Id==certificateOutcome.CertificateId)?.Entity;
                    events[^1].AfterVersion=saved?.Version;events[^1].AfterRevision=saved?.Revision;
                }else {
                    var saved=ChangeTracker.Entries<CertificateRenewal>().SingleOrDefault(e=>e.State==EntityState.Unchanged && e.Entity.TenantId==certificateOutcome.TenantId &&
                        e.Entity.VesselId==certificateOutcome.VesselId && e.Entity.Id==certificateOutcome.RenewalId)?.Entity;
                    events[^1].AfterVersion=saved?.Version;events[^1].AfterRevision=saved?.Revision;
                }
            }
            if(entry.Entity is PreSurveyReceipt preSurveyOutcome) {
                var saved=ChangeTracker.Entries<PreSurveyChecklist>().SingleOrDefault(e=>e.State==EntityState.Unchanged && e.Entity.TenantId==preSurveyOutcome.TenantId &&
                    e.Entity.VesselId==preSurveyOutcome.VesselId && e.Entity.Id==preSurveyOutcome.ChecklistId)?.Entity;
                events[^1].AfterVersion=saved?.Version;events[^1].AfterRevision=saved?.Revision;
            }
            if(entry.Entity is DefectReceipt defectOutcome) {
                events[^1].AfterVersion=checked((uint)defectOutcome.RecordVersion);events[^1].AfterRevision=defectOutcome.Revision;
            }
            // DEV-054/DEV-057/DEV-110 receipts carry the committed revision/xmin of the owning head.
            if(entry.Entity is WorkOrderExecutionReceipt executionOutcome) {
                events[^1].AfterVersion=checked((uint)executionOutcome.RecordVersion);events[^1].AfterRevision=executionOutcome.Revision;
            }
            if(entry.Entity is TechnicalSupplyReceipt supplyOutcome) {
                events[^1].AfterVersion=checked((uint)supplyOutcome.RecordVersion);events[^1].AfterRevision=supplyOutcome.Revision;
            }
            if(entry.Entity is WorkOrderReceipt work_orderOutcome) {
                events[^1].AfterVersion=checked((uint)work_orderOutcome.RecordVersion);events[^1].AfterRevision=work_orderOutcome.Revision;
            }
            if(entry.Entity is DowntimeReceipt downtimeOutcome) {
                events[^1].AfterVersion=checked((uint)downtimeOutcome.RecordVersion);events[^1].AfterRevision=downtimeOutcome.Revision;
            }
            if(entry.Entity is ShipOperationReceipt shipOutcome) {
                var saved=ChangeTracker.Entries<ShipOperation>().SingleOrDefault(e=>e.State==EntityState.Unchanged && e.Entity.TenantId==shipOutcome.TenantId &&
                    e.Entity.VesselId==shipOutcome.VesselId && e.Entity.Kind==shipOutcome.Kind && e.Entity.Id==shipOutcome.RecordId)?.Entity;
                events[^1].AfterVersion=saved?.Version;events[^1].AfterRevision=saved?.Revision;
            }
            if (entry.Entity is DailyOperationReceipt dailyOutcome) {
                var saved = ChangeTracker.Entries<DailyOperation>().SingleOrDefault(e => e.State == EntityState.Unchanged &&
                    e.Entity.TenantId == dailyOutcome.TenantId && e.Entity.VesselId == dailyOutcome.VesselId &&
                    e.Entity.Kind == dailyOutcome.Kind && e.Entity.Id == dailyOutcome.RecordId)?.Entity;
                events[^1].AfterVersion = saved?.Version;
                events[^1].AfterRevision = saved?.Revision;
            }
            if (entry.Entity is DailyEngineReferenceReceipt referenceOutcome) {
                var saved = ChangeTracker.Entries<DailyEngineReferenceHead>().SingleOrDefault(e => e.State == EntityState.Unchanged &&
                    e.Entity.TenantId == referenceOutcome.TenantId && e.Entity.VesselId == referenceOutcome.VesselId && e.Entity.RecordId == referenceOutcome.RecordId)?.Entity;
                events[^1].AfterVersion = saved?.Version;
                events[^1].AfterRevision = saved?.Sequence;
            }
            if (entry.Entity is DailyReviewReceipt reviewOutcome) {
                var saved = ChangeTracker.Entries<DailyReviewHead>().SingleOrDefault(e => e.State == EntityState.Unchanged &&
                    e.Entity.TenantId == reviewOutcome.TenantId && e.Entity.VesselId == reviewOutcome.VesselId &&
                    e.Entity.Kind == reviewOutcome.Kind && e.Entity.RecordId == reviewOutcome.RecordId)?.Entity;
                events[^1].AfterVersion = saved?.Version;
                events[^1].AfterRevision = saved?.Sequence;
            }
        }
        AuditEvents.AddRange(events);
        return events;
    }

    // FINAL-CLEANUP-20261223 (mirrors engagement.guard_notification): the escalation target of a notice changes only when a tenant rule escalates
    // an Open notice that had no route (Open -> Escalated, rule id set, no operator EscalateAt); the rule id and the visible issue change only on
    // an Open notice. Every other routing column stays immutable.
    private static bool NotificationEscalationChangeAllowed(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry e)
    {
        bool Changed(string name) => !Equals(e.Property(name).OriginalValue, e.Property(name).CurrentValue);
        var before = (string)e.Property(nameof(Notification.State)).OriginalValue!; var after = (string)e.Property(nameof(Notification.State)).CurrentValue!;
        if ((Changed(nameof(Notification.EscalationRoleId)) || Changed(nameof(Notification.EscalationMembershipId))) &&
            !(before == "Open" && after == "Escalated" && e.Property(nameof(Notification.EscalationRuleId)).CurrentValue != null &&
              e.Property(nameof(Notification.EscalationRoleId)).OriginalValue == null && e.Property(nameof(Notification.EscalationMembershipId)).OriginalValue == null &&
              e.Property(nameof(Notification.EscalateAt)).OriginalValue == null)) return false;
        return !(Changed(nameof(Notification.EscalationRuleId)) || Changed(nameof(Notification.EscalationIssue))) || before == "Open";
    }
}
