using Poseidon.Domain;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Poseidon.Persistence;

// A deliberately closed projection. Never serialize an entity, command, identity claim or ContentJson.
internal sealed partial record AuditMetadata(Guid? VesselId, Guid? ResourceId, string? Kind,
    long? BeforeRevision, long? AfterRevision, string Summary)
{
    internal static AuditMetadata From(EntityEntry entry, Guid? parentVessel, AuditCommandContext? command, bool requireResolvedScope)
    {
        var metadata = Project(entry, parentVessel);
        var scopeKind = metadata.VesselId is { } vessel && vessel != Guid.Empty ? "Vessel" : entry.Entity switch
        {
            Person or CrewIdentityRevision or CrewPersonalProfile or CrewPersonalProfileRevision => "TenantPerson",
            PersonFieldRevision or Employment or HrAssignment or HrActualEvent or HrLeaveRequest or HrLeaveBalanceEntry or HrAbsence or HrContract or HrContractFile or HrExitPlan or HrTransfer => "TenantPerson",
            LegalEntityFieldRevision or LegalEntityIdentifier or LegalEntityRole or HrDepartment or HrLeaveType or HrContractType => "Tenant",
            HrStateChange s when s.SubjectKind is "Employment" or "PlannedAssignment" or "LeaveRequest" or "LeaveBalanceEntry" or "Absence" or "Contract" or "ContractEvidence" or "ExitPlan" or "Transfer" => "TenantPerson",
            HrShiftAssignment or HrShiftAttendance or HrShiftCase or HrPersonAccount or HrPlacement or HrChecklist or HrStateChange { SubjectKind: "ShiftAttendance" or "ShiftCase" or "AccountLink" or "Placement" } => "TenantPerson",
            HrShiftTemplate or HrShiftRoster or HrShift or HrRuleSet => "Tenant",
            // HR-PARTIAL-SCREENS-20261207: the position catalog is tenant data; plans and reviews are about one person.
            HrPositionDefinition or HrPositionDefinitionRevision or HrPositionLink => "Tenant",
            HrTrainingPlanItem or HrTrainingPlanEvent or HrQualificationReview or HrQualificationDecision => "TenantPerson",
            // NP-11: a template is a company setting; an appraisal itself belongs to its vessel.
            AppraisalTemplate or AppraisalTemplateRevision => "Tenant",
            // NP-06: a self-service draft or request is about one person; NP-09: a starter copy record is company data.
            CrewCredentialDraft or CrewCredentialDraftFile or CrewCorrectionRequest => "TenantPerson",
            RiskStarterCopy => "Tenant",
            // NP-05: emission factor sets are company settings; a fuel report belongs to its vessel.
            EmissionFactorSet or EmissionFactorSetRevision => "Tenant",
            PersonCredential or PersonCredentialRevision or PersonCredentialVerification or PersonCredentialFile => "TenantPerson",
            // STCW-02: the document type catalog is tenant master data.
            CredentialType or CredentialTypeRevision => "Tenant",
            CommandReceipt { Action: "CredentialTypeSave" or "CredentialTypeStatus" or "CredentialTypeCandidates" } => "Tenant",
            CommandReceipt { Action: "PersonCredentialSave" or "PersonCredentialSubmit" or "PersonCredentialRenew" or "PersonCredentialCancel" or "PersonCredentialVerify" or
                "PersonCredentialFileStage" or "PersonCredentialFileAccept" } => "TenantPerson",
            CommandReceipt { Action: "HrPositionDefinitionCreate" or "HrPositionDefinitionUpdate" or "HrPositionDefinitionStatus" or "HrPositionLinkSave" } => "Tenant",
            CommandReceipt { Action: "HrTrainingPlanCreate" or "HrTrainingPlanUpdate" or "HrTrainingPlanStatus" or "HrTrainingPlanCompletion" or "HrTrainingPlanVerification" or
                "HrQualificationReviewOpen" or "HrQualificationReviewDecision" } => "TenantPerson",
            CommandReceipt { Action: "HrRuleSetCreate" or "HrRuleSetUpdate" or "HrRuleSetStatus" or "HrRuleSetDecision" } => "Tenant",
            HrStateChange => "Tenant",
            CommandReceipt { Action: "HrShiftAttendanceCreate" or "HrShiftAttendanceUpdate" or "HrShiftAttendanceDecision" or "HrShiftAttendanceStatement" or "HrShiftAssignmentAcknowledge" or
                "HrShiftCaseRequest" or "HrShiftCaseReport" or "HrShiftCaseResponse" or "HrShiftCaseDecision" or "HrAccountLinkCreate" or "HrAccountLinkStatus" or "HrAccountLinkDecision" or "HrShiftRosterImport" or
                "HrPlacementCreate" or "HrPlacementUpdate" or "HrPlacementStatus" or "HrPlacementDecision" or "HrChecklistStart" or "HrChecklistStep" } => "TenantPerson",
            CommandReceipt { Action: "HrShiftTemplateCreate" or "HrShiftTemplateUpdate" or "HrShiftTemplateStatus" or "HrShiftTemplateDecision" or
                "HrShiftRosterCreate" or "HrShiftRosterRevise" or "HrShiftRosterAmend" or "HrShiftRosterStatus" or "HrShiftRosterDecision" } => "Tenant",
            CommandReceipt r when r.Action is "HrPersonCreate" or "HrPersonUpdate" or "HrPersonVerify" or "HrEmploymentCreate" or "HrEmploymentStatus" or "HrAssignmentCreate" or "HrAssignmentStatus" or "HrActualEventRecord" or
                "HrLeaveRequestCreate" or "HrLeaveRequestUpdate" or "HrLeaveRequestStatus" or "HrLeaveRequestDecision" or "HrLeaveRequestCancellation" or
                "HrLeaveBalanceCreate" or "HrLeaveBalanceAccrue" or "HrLeaveBalanceDecision" or "HrAbsenceCreate" or "HrAbsenceStatus" or "HrAbsenceDecision" or
                "HrContractFileStage" or "HrContractFileAccept" or "HrContractCreate" or "HrContractUpdate" or "HrContractStatus" or "HrContractEvidence" or "HrContractDecision" or "HrContractEnd" or
                "HrExitPlanCreate" or "HrExitPlanUpdate" or "HrExitPlanStatus" or "HrExitPlanDecision" or
                "HrTransferCreate" or "HrTransferUpdate" or "HrTransferStatus" or "HrTransferDecision" => "TenantPerson",
            CommandReceipt r when r.Action is "HrLegalEntityUpdate" or "HrLegalEntityStatus" or "HrIdentifierAdd" or "HrIdentifierRetire" or "HrRoleAdd" or "HrRoleEnd" or "HrRoleCancel" or
                "HrDepartmentCreate" or "HrDepartmentUpdate" or "HrDepartmentStatus" or "HrLeaveTypeCreate" or "HrLeaveTypeStatus" or
                "HrContractTypeCreate" or "HrContractTypeStatus" => "Tenant",
            CommandReceipt r when r.Action is "CrewPersonSave" or "CrewIdentityConvert" or "CrewProfileSave" or "CrewPhotoSave" => "TenantPerson",
            UserAccount or AccountMembership or AccountMembershipVesselGrant or MembershipDelegation or DelegationVesselScope or TenantAccessRecovery or MembershipCommandReceipt => "Tenant",
            MembershipGrantRevision or MembershipGrantVessel or MembershipInvitation or InvitationDelivery or TenantInvitationSettings => "Tenant",
            TenantRole or TenantRoleRevision or TenantRoleAssignment => "Tenant",
            // IDENTITY-LOCAL-01 built-in identity provider state.
            LocalCredential or PasswordHistoryEntry or RecoveryCode or IdentityToken or UserSession or ImpersonationRecord or IdentityProvider or ExternalLogin or
                IdentityPolicyRevision or AccountProfile or JobTitle or UserGroup or UserGroupMember or UserGroupRole or UserGroupPermission or IdentityMail or PlatformSetting => "Tenant",
            Tenant or Company or RegisterDraft or RegisterRevision or RuleDraft or RuleRevision or FleetCatalogDraft or FleetCatalogDraftRevision or
                RegulatoryQualificationHead or RegulatoryQualificationEvent or RegulatoryQualificationReceipt or
                ParameterRoot or ParameterRevision or ParameterDecision or ParameterCommandReceipt => "Tenant",
            CommandReceipt r when r.Action is "CompanyCreate" or "CompanyUpdate" or "SourceDraftSave" or "RequirementDraftSave" => "Tenant",
            // MD-02 tenant classification catalogs and their receipts (a delete receipt outlives its row).
            FleetGroup or VesselType => "Tenant",
            CommandReceipt r when FleetClassificationReceiptActions.Contains(r.Action) => "Tenant",
            // DEF-GRID-20261215: the receipt of a deleted vessel outlives its row, so it is bound to the tenant, not to a vessel.
            CommandReceipt { Action: "VesselDelete" } => "Tenant",
            // MD-04 tenant part catalog and its receipts (a delete receipt outlives its row).
            PartCatalogItem => "Tenant",
            CommandReceipt r when PartCatalogReceiptActions.Contains(r.Action) => "Tenant",
            // MD-03 tenant training type catalog and its receipts (a delete receipt outlives its row).
            TrainingType => "Tenant",
            CommandReceipt r when TrainingTypeReceiptActions.Contains(r.Action) => "Tenant",
            // MD-03 tenant equipment type catalog and its receipts (a delete receipt outlives its row).
            EquipmentType => "Tenant",
            CommandReceipt r when EquipmentTypeReceiptActions.Contains(r.Action) => "Tenant",
            // UXF-05 integration profiles, their deliveries and their receipts (a delete receipt outlives its row).
            IntegrationProfile or IntegrationProfileDelivery => "Tenant",
            // NP-08 public read API keys.
            PublicApiKey => "Tenant",
            CommandReceipt r when IntegrationProfileReceiptActions.Contains(r.Action) => "Tenant",
            // UXF-10 notification escalation rules and their receipts (a delete receipt outlives its row).
            NotificationEscalationRule => "Tenant",
            CommandReceipt r when EscalationRuleReceiptActions.Contains(r.Action) => "Tenant",
            // IDENTITY-LOCAL-01 WP-D: identity administration receipts (job titles, account profiles, user groups, identity policy, tenancy).
            CommandReceipt r when IdentityReceiptActions.Contains(r.Action) => "Tenant",
            CompetenceDefinition or CompetenceDefinitionRevision => "Tenant",
            CyberAsset { VesselId: null } or CyberRevision { VesselId: null } => "Tenant",
            CommandReceipt r when r.Action is "CyberCompanyAssetSave" or "CyberCompanyAssetState" => "Tenant",
            CommandReceipt r when r.Action is "CompetenceDefinitionSave" or "CompetenceDefinitionState" => "Tenant",
            TenantDefinition or ReportDefinition or ReportSchedule or ReportRun or ReportRunDelivery or TenantBranding => "Tenant",
            // OFF-09: tenant offline policy setting revisions.
            OfflinePolicySetting => "Tenant",
            // UXF-02: tenant AI feature switches.
            TenantAiSetting => "Tenant",
            // PS-VDR-AN-01 G22: the company's VDR automation setting (phases 2-3).
            VdrSetting => "Tenant",
            InboxNotice { VesselId: null } => "Tenant",
            DueNoticeRule or DueNoticeEmission { VesselId: null } or NoticeDelivery or NoticeChannelPreference => "Tenant",
            // NP-07: a push device belongs to one person; its outbox row is a company delivery record like NoticeDelivery.
            PushSubscription => "TenantPerson",
            PushDelivery => "Tenant",
            RiskTemplate or RiskTemplateRevision or RiskTemplateDecision or RiskTemplateSuggestion or RiskMethod or CompanyRule or LearningCard or LearningCardStep or SafetyCultureSnapshot or ValueMeasurement or ManagementReviewStep => "Tenant",
            ManagementReview or ManagementReviewItem or ManagementReviewFact or ManagementReviewEvent or IntegrationDefinition or IntegrationDefinitionRevision or IntegrationDefinitionDecision or WorkflowDefinition or WorkflowDefinitionRevision or WorkflowDefinitionDecision or WorkflowSetting or WorkflowSettingRevision or WorkflowSettingDecision or WorkflowPublication or WorkflowInstance or WorkflowTask or WorkflowInstanceEvent or IntegrationActivation or IntegrationRun or IntegrationRunEvent or RecognitionRecord or RecognitionEvent or RecognitionDecision or RewardDefinition or RewardProgramSetting or RewardReview or RewardLedgerEntry or RewardBudget or RewardStock or RewardAward or RewardAppeal or RewardEvent or IdeaRecord or IdeaEvent or IdeaEvaluation or Supplier or ExchangeRate or PurchaseLimitSet or StockLocation { VesselId: null } or StockLevel { VesselId: null } or StockMovement { VesselId: null } => "Tenant",
            // NP-13: office budgets and invoices, payments of office invoices, finance settings and the supplier portal belong to the company.
            Budget or BudgetLine or Invoice or InvoiceLine or Payment or FinanceEvent or FinanceSettingSet or SupplierPortalLink => "Tenant",
            // NP-14: company wage scales and their history; an allotment instruction and its history are about one person.
            WageScale or WageScaleLine or PayrollEvent { VesselId: null, AllotmentId: null } => "Tenant",
            Allotment or PayrollEvent { AllotmentId: not null } => "TenantPerson",
            RiskCommandReceipt { VesselId: null } => "Tenant",
            // S10 WP-A DEV-113: an import mapping is tenant configuration (no vessel); its receipt carries no vessel either.
            AssuranceImportMapping or AssuranceReceipt { VesselId: null } => "Tenant",
            PilotMetricBatch or PilotMetricTenantSalt or PilotMetricReceipt => "Tenant",
            ApplicabilityReceipt r when r.Action is "author" or "review" => "Tenant",
            UatThreshold or UatRun or UatStepResult or UatFinding or PilotSupportCheck or PilotGateDecision or PilotReceipt => "Tenant",
            PilotProgram or PilotChecklistLink or PilotFeedback or PilotIssue or PilotMeasurement or PilotWeekClose or PilotProgramDecision or PilotProgramReceipt => "Tenant",
            _ => "Unresolved"
        };
        if (requireResolvedScope && scopeKind == "Unresolved")
            throw new InvalidOperationException("Current command audit scope is unavailable.");
        var fields = JsonSerializer.Deserialize<List<JsonElement>>(metadata.Summary) ?? [];
        if (entry.Entity is CommandReceipt or ApplicabilityReceipt or HumanReviewReceipt or ControlEvidenceReceipt or RegulatoryQualificationReceipt or ControlledDocumentReceipt or ComplianceCommandReceipt)
            fields.Add(JsonSerializer.SerializeToElement(Field("Binding", null, "CommittedResource")));
        fields.Add(JsonSerializer.SerializeToElement(Field("ScopeKind", null, scopeKind)));
        if (command != null)
        {
            if (!command.IsValid) throw new InvalidOperationException("Invalid audit command context.");
            fields.Add(JsonSerializer.SerializeToElement(Field("CommandName", null, command.EndpointName)));
            fields.Add(JsonSerializer.SerializeToElement(Field("TechnicalReasonCode", null, command.ReasonCode)));
        }
        var summary = JsonSerializer.Serialize(fields);
        if (fields.Count > 20 || summary.Length > 2048)
            throw new InvalidOperationException("Audit summary exceeds its controlled bounds.");
        return metadata with { Summary = summary };
    }

    internal static readonly string[] IdentityReceiptActions = ["IdentityJobTitleCreate", "IdentityJobTitleUpdate", "IdentityJobTitleDelete", "IdentityAccountProfile",
        "UserGroupCreate", "UserGroupUpdate", "UserGroupDelete", "IdentityProviderDelete", "UserGroupMemberAdd", "UserGroupMemberRemove", "UserGroupRoleAdd", "UserGroupRoleRemove",
        "UserGroupPermissionAdd", "UserGroupPermissionRemove", "IdentityPolicyDraft", "IdentityPolicyApprove", "IdentityPolicyReject",
        "PlatformSettingSave", "PlatformTenantCreate", "PlatformTenantUpdate"];

    internal static readonly string[] PartCatalogReceiptActions = ["PartCatalogCreate", "PartCatalogUpdate", "PartCatalogStatusChange", "PartCatalogDelete"];

    internal static readonly string[] TrainingTypeReceiptActions = ["TrainingTypeCreate", "TrainingTypeUpdate", "TrainingTypeStatusChange", "TrainingTypeDelete"];

    internal static readonly string[] EscalationRuleReceiptActions = ["EscalationRuleCreate", "EscalationRuleUpdate", "EscalationRuleDelete"];

    internal static readonly string[] IntegrationProfileReceiptActions = ["IntegrationProfileCreate", "IntegrationProfileUpdate", "IntegrationProfileStatusChange", "IntegrationProfileDelete", "IntegrationProfileTest"];

    internal static readonly string[] EquipmentTypeReceiptActions = ["EquipmentTypeCreate", "EquipmentTypeUpdate", "EquipmentTypeStatusChange", "EquipmentTypeDelete"];

    internal static readonly string[] FleetClassificationReceiptActions = ["FleetGroupCreate", "FleetGroupUpdate", "FleetGroupStatusChange", "FleetGroupDelete",
        "VesselTypeCreate", "VesselTypeUpdate", "VesselTypeStatusChange", "VesselTypeDelete"];

    // MD-01 registry particulars of a vessel (audited by field name only).
    internal static readonly string[] VesselParticularFields = [nameof(Vessel.ImoNumber), nameof(Vessel.Mmsi), nameof(Vessel.CallSign),
        nameof(Vessel.GrossTonnage), nameof(Vessel.NetTonnage), nameof(Vessel.Deadweight), nameof(Vessel.BuildYear), nameof(Vessel.PortOfRegistry),
        nameof(Vessel.BollardPullTonnes)];

    private static object Field(string field, string? before, string? after, string evidence = "Allowlisted") =>
        new { field, before, after, evidence };
    private static string Fields(params object[] fields) => JsonSerializer.Serialize(fields);
    // MD-03: the catalog training type id a matrix requirement or plan item references (an id, never the training text).
    private static string? TrainingTypeRef(object? value) => value is Guid id ? id.ToString("D") : null;
    private static string? EquipmentTypeRef(object? value) => value is Guid id ? id.ToString("D") : null;
    private static string Number(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static string? Switch(bool? value) => value switch { true => "true", false => "false", null => null };

    // IDENTITY-LOCAL-01: identity rows expose closed states, counts and owner ids only. Password hashes, TOTP secrets, token and
    // recovery hashes, login names, e-mail addresses, provider secrets/endpoints, avatars and mail payloads are always withheld.
    private static AuditMetadata? LocalIdentityProjection(EntityEntry entry)
    {
        string? Before(string name) => entry.State == EntityState.Added ? null : entry.Property(name).OriginalValue?.ToString();
        static string Flag(bool value) => value ? "true" : "false";
        return entry.Entity switch
        {
            LocalCredential c => new(null, c.AccountId, "LocalCredential", null, null, Fields(
                Field("Status", Before(nameof(LocalCredential.Status)), Closed(c.Status, LocalIdentityStorage.CredentialStatuses)),
                Field("LoginName", null, null, "ValuesWithheld"), Field("Email", null, null, "ValuesWithheld"),
                Field("PasswordHash", null, null, "ValuesWithheld"), Field("TotpSecret", null, null, "ValuesWithheld"),
                Field("PasswordSet", null, Flag(c.PasswordHash != null)),
                Field("PasswordChanged", null, entry.State == EntityState.Modified && entry.Property(nameof(LocalCredential.PasswordHash)).IsModified ? "true" : null),
                Field("EmailVerified", null, Flag(c.EmailVerifiedAt != null)), Field("MustChangePassword", null, Flag(c.MustChangePassword)),
                Field("FailedAttempts", Before(nameof(LocalCredential.FailedAttempts)), Number(c.FailedAttempts)),
                Field("LockedOut", null, Flag(c.LockoutEndsAt != null)), Field("TotpEnabled", null, Flag(c.TotpEnabledAt != null)),
                Field("EmailOtpEnabled", null, Flag(c.EmailOtpEnabled)), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            PasswordHistoryEntry h => new(null, h.AccountId, "PasswordHistory", null, null, Fields(Field("PasswordHash", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            RecoveryCode r => new(null, r.AccountId, "RecoveryCode", null, null, Fields(Field("CodeHash", null, null, "ValuesWithheld"), Field("Used", null, Flag(r.UsedAt != null)), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            IdentityToken t => new(null, t.AccountId, "IdentityToken", null, null, Fields(Field("Purpose", null, Closed(t.Purpose, LocalIdentityPolicy.TokenPurposes)),
                Field("TokenHash", null, null, "ValuesWithheld"), Field("Consumed", null, Flag(t.ConsumedAt != null)), Field("Attempts", null, Number(t.Attempts)), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            UserSession s => new(null, s.AccountId, "UserSession", null, null, Fields(Field("SessionId", null, s.Id.ToString("D")),
                Field("Method", null, Closed(s.Method, LocalIdentityPolicy.SignInMethods)), Field("MfaMethod", null, s.MfaMethod is { } m ? Closed(m, LocalIdentityPolicy.MfaMethods) : null),
                Field("Revoked", null, Flag(s.RevokedAt != null)), Field("RevocationReason", null, s.RevocationReason is { } rr ? Closed(rr, LocalIdentityPolicy.SessionRevocationReasons) : null),
                Field("ImpersonationId", null, s.ImpersonationId?.ToString("D")), Field("ClientLabel", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            ImpersonationRecord i => new(null, i.TargetAccountId, "Impersonation", null, null, Fields(Field("ImpersonationId", null, i.Id.ToString("D")),
                Field("ImpersonatorAccountId", null, i.ImpersonatorAccountId.ToString("D")), Field("TargetAccountId", null, i.TargetAccountId.ToString("D")),
                Field("ReasonCode", null, Closed(i.ReasonCode, LocalIdentityPolicy.ImpersonationReasons)), Field("Reference", null, null, "ValuesWithheld"),
                Field("Ended", null, Flag(i.EndedAt != null)), Field("EndReason", null, i.EndReason is { } er ? Closed(er, LocalIdentityStorage.ImpersonationEndReasons) : null), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            IdentityProvider p => new(null, p.Id, "IdentityProvider", null, null, Fields(Field("Kind", null, Closed(p.Kind, LocalIdentityPolicy.ProviderKinds)),
                Field("Enabled", Before(nameof(IdentityProvider.Enabled)), Flag(p.Enabled)), Field("Endpoint", null, null, "ValuesWithheld"),
                Field("ClientId", null, null, "ValuesWithheld"), Field("Secret", null, null, "ValuesWithheld"), Field("SecretSet", null, Flag(p.ProtectedSecret != null)), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            ExternalLogin l => new(null, l.AccountId, "ExternalLogin", null, null, Fields(Field("ProviderId", null, l.ProviderId.ToString("D")),
                Field("Subject", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            // The tenant identity policy has one revision chain per tenant: the tenant is its resource.
            IdentityPolicyRevision r => new(null, r.TenantId, "IdentityPolicy", entry.State == EntityState.Added ? null : r.Revision, r.Revision, Fields(Field("Revision", null, Number(r.Revision)),
                Field("State", Before(nameof(IdentityPolicyRevision.State)), Closed(r.State, LocalIdentityStorage.PolicyStates)),
                Field("MfaMode", null, Closed(r.MfaMode, LocalIdentityPolicy.MfaModes)), Field("PasswordMinLength", null, Number(r.PasswordMinLength)),
                Field("LockoutThreshold", null, Number(r.LockoutThreshold)), Field("ImpersonationEnabled", null, Flag(r.ImpersonationEnabled)),
                Field("SystemAdministratorSelfApproval", null, Flag(r.SystemAdministratorSelfApproval)), Field("SelfApproved", null, Flag(r.SelfApproved)),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            AccountProfile a => new(null, a.AccountId, "AccountProfile", null, null, Fields(Field("DisplayName", null, null, "ValuesWithheld"),
                Field("Language", null, a.Language is { } lang ? Closed(lang, LocalIdentityPolicy.Languages) : null), Field("TimeZone", null, null, "ValuesWithheld"),
                Field("PositionId", null, a.PositionId?.ToString("D")), Field("JobTitleId", null, a.JobTitleId?.ToString("D")), Field("CompanyId", null, a.CompanyId?.ToString("D")),
                Field("Avatar", null, null, "ValuesWithheld"), Field("AvatarSet", null, Flag(a.Avatar != null)), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            JobTitle j => new(null, j.Id, "JobTitle", null, null, Fields(Field("Status", Before(nameof(JobTitle.Status)), Closed(j.Status, LocalIdentityStorage.CatalogStatuses)), Field("Name", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            UserGroup g => new(null, g.Id, "UserGroup", null, null, Fields(Field("Status", Before(nameof(UserGroup.Status)), Closed(g.Status, LocalIdentityStorage.CatalogStatuses)),
                Field("Name", null, null, "ValuesWithheld"), Field("Description", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            UserGroupMember m => new(null, m.GroupId, "UserGroupMember", null, null, Fields(Field("MembershipId", null, m.MembershipId.ToString("D")), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            UserGroupRole gr => new(null, gr.GroupId, "UserGroupRole", null, null, Fields(Field("RoleId", null, gr.RoleId.ToString("D")), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            UserGroupPermission gp => new(null, gp.GroupId, "UserGroupPermission", null, null, Fields(Field("Permission", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            IdentityMail mail => new(null, mail.AccountId, "IdentityMail", null, null, Fields(Field("Kind", null, Closed(mail.Kind, LocalIdentityStorage.MailKinds)),
                Field("State", Before(nameof(IdentityMail.State)), Closed(mail.State, LocalIdentityStorage.MailStates)), Field("Attempts", null, Number(mail.Attempts)),
                Field("Payload", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            PlatformSetting ps => new(null, ps.DefaultTenantId, "PlatformSetting", null, null, Fields(
                Field("TenancyMode", Before(nameof(PlatformSetting.TenancyMode)), Closed(ps.TenancyMode, LocalIdentityStorage.TenancyModes)),
                Field("DefaultTenantId", Before(nameof(PlatformSetting.DefaultTenantId)), ps.DefaultTenantId.ToString("D")), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            _ => null
        };
    }

    private static AuditMetadata Project(EntityEntry entry, Guid? parentVessel)
    {
        if (LocalIdentityProjection(entry) is { } localIdentity) return localIdentity;
        if (TenantConfigurationProjection(entry) is { } tenantConfiguration) return tenantConfiguration;
        if (RiskProjection(entry) is { } risk) return risk;
        if (PmsProjection(entry) is { } pms) return pms;
        if (TechnicalRecordProjection(entry) is { } technical) return technical;
        if (S9WpcProjection(entry) is { } s9wpc) return s9wpc;
        if (PilotMetricsProjection(entry) is { } pilot) return pilot;
        if (TowageProjection(entry) is { } towage) return towage;
        if (SafetyEventProjection(entry) is { } safety) return safety;
        if (VdrProjection(entry) is { } vdr) return vdr;
        if (AssuranceProjection(entry) is { } assurance) return assurance;
        if (FieldOperationsProjection(entry) is { } field) return field;
        if (TugOperationsOfflineProjection(entry) is { } tugOffline) return tugOffline;
        if (ImportReconciliationProjection(entry) is { } reconciliation) return reconciliation;
        if (PilotGateProjection(entry) is { } pilotGate) return pilotGate;
        if (PilotProgramProjection(entry) is { } pilotProgram) return pilotProgram;
        // RAD-006: closed attribute and correction marker only; the declared value, source and note are withheld.
        if (entry.Entity is VesselIdentityEntry identityEntry)
            return new(identityEntry.VesselId, identityEntry.Id, "VesselIdentityEntry", null, null, Fields(
                Field("Attribute", null, Closed(identityEntry.Attribute, Poseidon.Domain.VesselIdentityHistoryPolicy.Attributes)),
                Field("Value", null, null, "ValuesWithheld"), Field("Correction", null, identityEntry.SupersedesId == null ? "None" : "Supersedes"),
                Field("Provenance", null, "Declared"), Field("Binding", null, "OwnerReference")));
        if(entry.Entity is Defect defect)
            return new(defect.VesselId,defect.Id,"Defect",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,defect.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(defect.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is DefectRevision defectRevision)
            return new(defectRevision.VesselId,defectRevision.DefectId,"DefectRevision",null,defectRevision.Revision,Fields(Field("Revision",null,Number(defectRevision.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is DefectReceipt defectReceipt)
            return new(defectReceipt.VesselId,defectReceipt.DefectId,"DefectReceipt",null,defectReceipt.Revision,Fields(Field("Binding",null,"CommittedResource")));
        if(entry.Entity is WorkOrder work_order)
            return new(work_order.VesselId,work_order.Id,"WorkOrder",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,work_order.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(work_order.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is WorkOrderRevision work_orderRevision)
            return new(work_orderRevision.VesselId,work_orderRevision.WorkOrderId,"WorkOrderRevision",null,work_orderRevision.Revision,Fields(Field("Revision",null,Number(work_orderRevision.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is WorkOrderReceipt work_orderReceipt)
            return new(work_orderReceipt.VesselId,work_orderReceipt.WorkOrderId,"WorkOrderReceipt",null,work_orderReceipt.Revision,Fields(Field("Binding",null,"CommittedResource")));
        if(entry.Entity is Downtime downtime)
            return new(downtime.VesselId,downtime.Id,"Downtime",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,downtime.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(downtime.Revision)),Field("Binding",null,"OwnerReference"),
                    Field("ClosureState",LifecycleState(entry,nameof(Downtime.ClosureState),true),LifecycleState(entry,nameof(Downtime.ClosureState),false)),Field("ClaimEvidence",null,null,"ValuesWithheld")));
        if(entry.Entity is DowntimeRevision downtimeRevision)
            return new(downtimeRevision.VesselId,downtimeRevision.DowntimeId,"DowntimeRevision",null,downtimeRevision.Revision,Fields(Field("Revision",null,Number(downtimeRevision.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is DowntimeReceipt downtimeReceipt)
            return new(downtimeReceipt.VesselId,downtimeReceipt.DowntimeId,"DowntimeReceipt",null,downtimeReceipt.Revision,Fields(Field("Binding",null,"CommittedResource")));
        if(entry.Entity is ShipOperation shipOperation)
            return new(shipOperation.VesselId,shipOperation.Id,"ShipOperation",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,shipOperation.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(shipOperation.Revision)),Field("Binding",null,"OwnerReference"),
                    Field("SofState",LifecycleState(entry,nameof(ShipOperation.SofState),true),LifecycleState(entry,nameof(ShipOperation.SofState),false))));
        if(entry.Entity is ShipOperationRevision shipRevision)
            return new(shipRevision.VesselId,shipRevision.RecordId,"ShipOperationRevision",null,shipRevision.Revision,Fields(Field("Revision",null,Number(shipRevision.Revision)),Field("Binding",null,"OwnerReference")));
        // DEV-101/102 lifecycle: closed action/state/duty codes only; detail JSON withheld.
        // The event row is append-only (Added): it has no prior revision of its own. The
        // record's from/to revision stays in the summary field, never in BeforeRevision.
        // UX-OPS-REMOVE: the cancelled record is the resource; the reason is never copied.
        if (entry.Entity is RecordCancellation cancelled)
            return new(cancelled.VesselId, cancelled.RecordId, "RecordCancellation", null, cancelled.RecordRevision, Fields(
                Field("Module", null, Closed(cancelled.Module, Poseidon.Domain.RecordCancellationPolicy.Modules)), Field("State", "OPEN", "CANCELLED"),
                Field("Revision", null, Number(cancelled.RecordRevision)), Field("Reason", null, null, "ValuesWithheld")));
        if(entry.Entity is ShipOpsLifecycleEvent opsLifecycle)
            return new(opsLifecycle.VesselId,opsLifecycle.RecordId,"ShipOpsLifecycleEvent",null,opsLifecycle.ToRevision,Fields(
                Field("Action",null,Closed(opsLifecycle.Action,["FINALIZE",..Poseidon.Domain.ShipOperationsLifecycle.DowntimeActions])),
                Field("State",opsLifecycle.FromState==null?null:Closed(opsLifecycle.FromState,LifecycleStates),opsLifecycle.ToState==null?null:Closed(opsLifecycle.ToState,LifecycleStates)),
                Field("Duty",null,opsLifecycle.Duty==null?null:Closed(opsLifecycle.Duty,Poseidon.Domain.ShipOperationsLifecycle.DowntimeDuties)),
                Field("Detail",null,null,"ValuesWithheld"),Field("Revision",Number(opsLifecycle.FromRevision),Number(opsLifecycle.ToRevision))));
        if(entry.Entity is ShipOperationReceipt shipReceipt)
            return new(shipReceipt.VesselId,shipReceipt.RecordId,"ShipOperationReceipt",null,null,Fields(Field("Binding",null,"CommittedResource")));
        if(entry.Entity is VesselCertificate certificate)
            return new(certificate.VesselId,certificate.Id,"VesselCertificate",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,certificate.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(certificate.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is VesselCertificateRevision certificateRevision)
            return new(certificateRevision.VesselId,certificateRevision.CertificateId,"VesselCertificateRevision",null,certificateRevision.Revision,
                Fields(Field("Revision",null,Number(certificateRevision.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CertificateRenewal renewal)
            return new(renewal.VesselId,renewal.Id,"CertificateRenewal",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,renewal.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(renewal.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CertificateRenewalRevision renewalRevision) {
            // DEV-044: closed workflow state/transition codes only; DecisionJson (authority reference,
            // match decisions, evidence pins) is never copied into the audit summary.
            if(!CertificateRenewalWorkflow.Known(renewalRevision.State) || renewalRevision.Transition!=null && !CertificateRenewalWorkflow.Transitions.ContainsKey(renewalRevision.Transition))
                throw new InvalidOperationException("Invalid renewal workflow metadata.");
            var renewalFields=new List<object>{Field("Revision",null,Number(renewalRevision.Revision)),Field("RenewalState",null,renewalRevision.State),Field("Binding",null,"OwnerReference")};
            if(renewalRevision.Transition!=null)renewalFields.Add(Field("Transition",null,renewalRevision.Transition));
            if(renewalRevision.DecisionJson!=null)renewalFields.Add(Field("Decision",null,null,"ValuesWithheld"));
            return new(renewalRevision.VesselId,renewalRevision.RenewalId,"CertificateRenewalRevision",null,renewalRevision.Revision,Fields([..renewalFields]));
        }
        if(entry.Entity is CertificateSupersession supersession) {
            if(supersession.CertificateRevision<=0 || supersession.ReplacementRevision<=0 || supersession.RenewalRevision<=0 || supersession.CertificateId==supersession.ReplacementCertificateId)
                throw new InvalidOperationException("Invalid certificate supersession metadata.");
            return new(supersession.VesselId,supersession.CertificateId,"CertificateSupersession",null,supersession.CertificateRevision,
                Fields(Field("CertificateRevision",null,Number(supersession.CertificateRevision)),Field("ReplacementRevision",null,Number(supersession.ReplacementRevision)),
                    Field("RenewalRevision",null,Number(supersession.RenewalRevision)),Field("SupersessionState",null,"SUPERSEDED_BY_COMPLETED_RENEWAL"),Field("Binding",null,"OwnerReference")));
        }
        if(entry.Entity is CertificateAssertionHead assertionHead)
            return new(assertionHead.VesselId,assertionHead.CertificateId,"CertificateAssertionHead",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,assertionHead.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(assertionHead.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CertificateAssertionEvent assertion)
            return new(assertion.VesselId,assertion.CertificateId,"CertificateAssertion",null,assertion.Revision,
                Fields(Field("Revision",null,Number(assertion.Revision)),Field("Binding",null,"RecordedUnassessedAssertion")));
        // DEV-054/DEV-057/DEV-110: closed state/transition codes only. Readings, spares, quantities,
        // captions, file pins, part numbers and actor identities are never copied into audit.
        if(entry.Entity is WorkOrderExecution execution) {
            string? executionBefore=entry.State==EntityState.Added?null:Closed((string)entry.Property("State").OriginalValue!,WorkOrderExecutionPolicy.States);
            return new(execution.VesselId,execution.WorkOrderId,"WorkOrderExecution",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,execution.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(execution.Revision)),
                    Field("ExecutionState",executionBefore,Closed(execution.State,WorkOrderExecutionPolicy.States)),Field("Binding",null,"OwnerReference")));
        }
        if(entry.Entity is WorkOrderExecutionRevision executionRevision)
            return new(executionRevision.VesselId,executionRevision.WorkOrderId,"WorkOrderExecutionRevision",null,executionRevision.Revision,
                Fields(Field("Revision",null,Number(executionRevision.Revision)),Field("Transition",null,Closed(executionRevision.Transition,WorkOrderExecutionPolicy.Transitions)),
                    Field("ExecutionState",null,Closed(executionRevision.State,WorkOrderExecutionPolicy.States)),Field("EvidenceGate",null,Closed(executionRevision.EvidenceGate,WorkOrderExecutionPolicy.GateStates)),
                    Field("Content",null,null,"ValuesWithheld"),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is WorkOrderExecutionReceipt executionReceipt)
            return new(executionReceipt.VesselId,executionReceipt.WorkOrderId,"WorkOrderExecutionReceipt",null,executionReceipt.Revision,
                Fields(Field("Operation",null,Closed(executionReceipt.Action,"WorkOrderExecutionTransition","WorkOrderExecutionEvidence")),Field("Binding",null,"CommittedResource")));
        if(entry.Entity is WorkOrderOfflineEnrollment workOrderEnrollment)
            return new(workOrderEnrollment.VesselId,workOrderEnrollment.WorkOrderId,"WorkOrderOfflineEnrollment",null,null,
                Fields(Field("Binding",entry.State==EntityState.Added?null:"OwnerReference","OwnerReference")));
        if(entry.Entity is WorkOrderOfflineLifecycle workOrderLifecycle)
            return new(workOrderLifecycle.VesselId,workOrderLifecycle.WorkOrderId,"WorkOrderOfflineLifecycle",null,null,
                Fields(Field("Binding",null,"OwnerReference"),Field("Lifecycle",null,Closed(workOrderLifecycle.Action,"Enrolled","Renewed","KeyEnrolled","Revoked","KeyLost","CleanupAllowed"))));
        if(entry.Entity is WorkOrderOfflineOutcome workOrderOutcome)
            return new(workOrderOutcome.VesselId,workOrderOutcome.WorkOrderId,"WorkOrderOfflineOutcome",null,workOrderOutcome.Revision,
                Fields(Field("Binding",null,"OwnerReference"),Field("Outcome",null,Closed(workOrderOutcome.Result,"Committed","MaterialConflict","ServerRetained","CompletionRequested")),
                    Field("Operation",null,Closed(workOrderOutcome.Operation,"work-order.execution-evidence.v1","work-order.completion-request.v1")),
                    Field("ReasonCode",null,workOrderOutcome.ParentCommandId==null?null:workOrderOutcome.Result=="ServerRetained"?"CURRENT_SERVER_RETAINED":"INPUT_CORRECTED")));
        // OFF-07: completion request pending review; closed codes only, never a completion/verification statement.
        if(entry.Entity is WorkOrderCompletionRequest completionRequest)
            return new(completionRequest.VesselId,completionRequest.WorkOrderId,"WorkOrderCompletionRequest",null,completionRequest.ExecutionRevision,
                Fields(Field("Binding",null,"OwnerReference"),Field("State",null,Closed(completionRequest.State,"PENDING_REVIEW")),
                    Field("Evaluation",null,Closed(completionRequest.Evaluation,"NO_EVIDENCE_RECORDED","REQUIRED_EVIDENCE_MISSING","REQUIRED_EVIDENCE_POLICY_UNCONFIGURED","EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW"))));
        // S10 WP-C DEV-066: certificate renewal offline lineage; closed codes only, protected values withheld.
        if(entry.Entity is CertificateRenewalOfflineEnrollment renewalEnrollment)
            return new(renewalEnrollment.VesselId,renewalEnrollment.RenewalId,"CertificateRenewalOfflineEnrollment",null,null,
                Fields(Field("Binding",entry.State==EntityState.Added?null:"OwnerReference","OwnerReference")));
        if(entry.Entity is CertificateRenewalOfflineLifecycle renewalLifecycle)
            return new(renewalLifecycle.VesselId,renewalLifecycle.RenewalId,"CertificateRenewalOfflineLifecycle",null,null,
                Fields(Field("Binding",null,"OwnerReference"),Field("Lifecycle",null,Closed(renewalLifecycle.Action,CertificateRenewalOfflineStorage.LifecycleActions))));
        if(entry.Entity is CertificateRenewalOfflineOutcome renewalOutcome)
            return new(renewalOutcome.VesselId,renewalOutcome.RenewalId,"CertificateRenewalOfflineOutcome",null,renewalOutcome.Revision,
                Fields(Field("Binding",null,"OwnerReference"),Field("Outcome",null,Closed(renewalOutcome.Result,CertificateRenewalOfflineStorage.Results)),
                    Field("ReasonCode",null,renewalOutcome.ParentCommandId==null?null:renewalOutcome.Result=="ServerRetained"?"CURRENT_SERVER_RETAINED":"INPUT_CORRECTED")));
        // OFF-05: permit-to-work offline lineage; closed codes only, protected draft/measurement values withheld.
        if(entry.Entity is PermitToWorkOfflineEnrollment ptwEnrollment)
            return new(ptwEnrollment.VesselId,ptwEnrollment.Id,"PermitToWorkOfflineEnrollment",null,null,
                Fields(Field("Binding",entry.State==EntityState.Added?null:"OwnerReference","OwnerReference")));
        if(entry.Entity is PermitToWorkOfflineLifecycle ptwLifecycle)
            return new(ptwLifecycle.VesselId,ptwLifecycle.EnrollmentId,"PermitToWorkOfflineLifecycle",null,null,
                Fields(Field("Binding",null,"OwnerReference"),Field("Lifecycle",null,Closed(ptwLifecycle.Action,PermitToWorkOfflineStorage.LifecycleActions))));
        if(entry.Entity is PermitToWorkOfflineOutcome ptwOutcome)
            return new(ptwOutcome.VesselId,ptwOutcome.PermitId,"PermitToWorkOfflineOutcome",null,ptwOutcome.Revision,
                Fields(Field("Binding",null,"OwnerReference"),Field("Operation",null,Closed(ptwOutcome.Operation,Poseidon.Domain.PermitToWorkOfflineRules.Operations)),
                    Field("Outcome",null,Closed(ptwOutcome.Result,Poseidon.Domain.PermitToWorkOfflineRules.Results)),
                    Field("ReasonCode",null,ptwOutcome.ParentCommandId==null?null:ptwOutcome.Result=="ServerRetained"?"CURRENT_SERVER_RETAINED":"INPUT_CORRECTED")));
        // OFF-06: risk assessment offline lineage; closed codes only, protected draft values withheld.
        if(entry.Entity is RiskAssessmentOfflineEnrollment raEnrollment)
            return new(raEnrollment.VesselId,raEnrollment.Id,"RiskAssessmentOfflineEnrollment",null,null,
                Fields(Field("Binding",entry.State==EntityState.Added?null:"OwnerReference","OwnerReference")));
        if(entry.Entity is RiskAssessmentOfflineLifecycle raLifecycle)
            return new(raLifecycle.VesselId,raLifecycle.EnrollmentId,"RiskAssessmentOfflineLifecycle",null,null,
                Fields(Field("Binding",null,"OwnerReference"),Field("Lifecycle",null,Closed(raLifecycle.Action,RiskAssessmentOfflineStorage.LifecycleActions))));
        if(entry.Entity is RiskAssessmentOfflineOutcome raOutcome)
            return new(raOutcome.VesselId,raOutcome.AssessmentId,"RiskAssessmentOfflineOutcome",null,raOutcome.Revision,
                Fields(Field("Binding",null,"OwnerReference"),Field("Operation",null,Closed(raOutcome.Operation,Poseidon.Domain.RiskAssessmentOfflineRules.Operations)),
                    Field("Outcome",null,Closed(raOutcome.Result,Poseidon.Domain.RiskAssessmentOfflineRules.Results)),
                    Field("ReasonCode",null,raOutcome.ParentCommandId==null?null:raOutcome.Result=="ServerRetained"?"CURRENT_SERVER_RETAINED":"INPUT_CORRECTED")));
        if(entry.Entity is CriticalSpare spare)
            return new(spare.VesselId,spare.Id,"CriticalSpare",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,spare.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(spare.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CriticalSpareRevision spareRevision)
            return new(spareRevision.VesselId,spareRevision.SpareId,"CriticalSpareRevision",null,spareRevision.Revision,
                Fields(Field("Revision",null,Number(spareRevision.Revision)),Field("Transition",null,Closed(spareRevision.Transition,CriticalSparePolicy.SpareTransitions)),
                    Field("Content",null,null,"ValuesWithheld"),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is TechnicalRequisition requisition) {
            string? requisitionBefore=entry.State==EntityState.Added?null:Closed((string)entry.Property("State").OriginalValue!,CriticalSparePolicy.RequisitionStates);
            return new(requisition.VesselId,requisition.Id,"TechnicalRequisition",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,requisition.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(requisition.Revision)),
                    Field("RequisitionState",requisitionBefore,Closed(requisition.State,CriticalSparePolicy.RequisitionStates)),Field("Binding",null,"OwnerReference")));
        }
        if(entry.Entity is TechnicalRequisitionRevision requisitionRevision)
            return new(requisitionRevision.VesselId,requisitionRevision.RequisitionId,"TechnicalRequisitionRevision",null,requisitionRevision.Revision,
                Fields(Field("Revision",null,Number(requisitionRevision.Revision)),Field("Transition",null,Closed(requisitionRevision.Transition,CriticalSparePolicy.RequisitionTransitions)),
                    Field("RequisitionState",null,Closed(requisitionRevision.State,CriticalSparePolicy.RequisitionStates)),Field("Content",null,null,"ValuesWithheld"),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is TechnicalSupplyReceipt supplyReceipt)
            return new(supplyReceipt.VesselId,supplyReceipt.ResourceId,"TechnicalSupplyReceipt",null,supplyReceipt.Revision,
                Fields(Field("Operation",null,Closed(supplyReceipt.Action,"CriticalSpareCreate","CriticalSpareUpdate","TechnicalRequisitionPropose","TechnicalRequisitionDecide")),Field("Binding",null,"CommittedResource")));
        if(entry.Entity is PreSurveyChecklist preSurvey)
            return new(preSurvey.VesselId,preSurvey.Id,"PreSurveyChecklist",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,preSurvey.Revision,
                Fields(Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(preSurvey.Revision)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is PreSurveyChecklistRevision preSurveyRevision) {
            // DEV-104: closed transition/readiness codes only. Item answers, findings, comments,
            // evidence pins, planned dates and verifier identities are never copied into audit.
            if(!PreSurveyChecklistPolicy.Transitions.Contains(preSurveyRevision.Transition) || !PreSurveyChecklistPolicy.ReadinessStates.Contains(preSurveyRevision.Readiness))
                throw new InvalidOperationException("Invalid pre-survey checklist metadata.");
            return new(preSurveyRevision.VesselId,preSurveyRevision.ChecklistId,"PreSurveyChecklistRevision",null,preSurveyRevision.Revision,
                Fields(Field("Revision",null,Number(preSurveyRevision.Revision)),Field("Transition",null,preSurveyRevision.Transition),Field("Readiness",null,preSurveyRevision.Readiness),
                    Field("Content",null,null,"ValuesWithheld"),Field("Binding",null,"OwnerReference")));
        }
        if(entry.Entity is PreSurveyReceipt preSurveyReceipt)
            return new(preSurveyReceipt.VesselId,preSurveyReceipt.ChecklistId,"PreSurveyReceipt",null,null,Fields(Field("Binding",null,"CommittedResource")));
        // S7 WP-A crew human acts and matrix: closed codes and revisions only; rationale,
        // references and certificate data are withheld (crew PII never enters audit text).
        if(entry.Entity is CrewCredentialAssertion crewAssertion)
            return new(crewAssertion.VesselId,crewAssertion.CredentialId,"CrewCredentialAssertion",null,crewAssertion.Sequence,Fields(
                Field("State",null,Closed(crewAssertion.State,CrewCompetenceStorage.AssertionStates)),Field("Duty",null,Closed(crewAssertion.Duty,CrewCompetenceStorage.CredentialDuties)),
                Field("CredentialRevision",null,Number(crewAssertion.CredentialRevision)),Field("Rationale",null,null,"ValuesWithheld"),Field("Binding",null,"RecordedHumanAssertion")));
        if(entry.Entity is CrewCompetenceRequirement crewRequirement)
            return new(crewRequirement.VesselId,crewRequirement.Id,"CrewCompetenceRequirement",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,crewRequirement.Revision,Fields(
                Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(crewRequirement.Revision)),
                Field("RequirementType",null,Closed(crewRequirement.RequirementType,Poseidon.Domain.CrewRequirementTypes.All)),
                Field("Status",entry.State==EntityState.Added?null:Closed((string)entry.Property("Status").OriginalValue!,CrewCompetenceStorage.RequirementStatuses),Closed(crewRequirement.Status,CrewCompetenceStorage.RequirementStatuses)),
                Field("Mandatory",null,crewRequirement.Mandatory?"true":"false"),Field("Reference",null,null,"ValuesWithheld"),
                Field("TrainingTypeId",entry.State==EntityState.Added?null:TrainingTypeRef(entry.Property("TrainingTypeId").OriginalValue),TrainingTypeRef(crewRequirement.TrainingTypeId)),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CrewCompetenceRecord crewRecord)
            return new(crewRecord.VesselId,crewRecord.AssignmentId,"CrewCompetenceRecord",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,crewRecord.Revision,Fields(
                Field("Revision",entry.State==EntityState.Added?null:Number((long)entry.Property("Revision").OriginalValue!),Number(crewRecord.Revision)),
                Field("Kind",null,Closed(crewRecord.Kind,Poseidon.Domain.CrewCompetenceKinds.All)),Field("Dates",null,null,"ValuesWithheld"),Field("Reference",null,null,"ValuesWithheld"),Field("Binding",null,"DeclaredUnverified")));
        if(entry.Entity is CrewCompetenceSignOff crewSignOff)
            return new(crewSignOff.VesselId,crewSignOff.RecordId,"CrewCompetenceSignOff",null,crewSignOff.Sequence,Fields(
                Field("Outcome",null,Closed(crewSignOff.Outcome,CrewCompetenceStorage.SignOffOutcomes)),Field("Duty",null,Closed(crewSignOff.Duty,CrewCompetenceStorage.AssessmentDuties)),
                Field("RecordRevision",null,Number(crewSignOff.RecordRevision)),Field("Rationale",null,null,"ValuesWithheld"),Field("Binding",null,"RecordedHumanSignOff")));
        if(entry.Entity is CompetenceDefinition competence)
            return new(null,competence.Id,"CompetenceDefinition",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,competence.Revision,Fields(
                Field("State",entry.State==EntityState.Added?null:Closed((string)entry.Property("State").OriginalValue!,Poseidon.Domain.CompetenceDefinitionPolicy.States),Closed(competence.State,Poseidon.Domain.CompetenceDefinitionPolicy.States)),
                Field("PublishedRevision",null,competence.PublishedRevision is { } published?Number(published):null),Field("Code",null,null,"ValuesWithheld")));
        if(entry.Entity is CompetenceDefinitionRevision competenceRevision)
            return new(null,competenceRevision.DefinitionId,"CompetenceDefinitionRevision",null,competenceRevision.Revision,Fields(
                Field("State",null,Closed(competenceRevision.State,Poseidon.Domain.CompetenceDefinitionPolicy.States)),Field("Content",null,null,"ValuesWithheld"),
                Field("Reason",null,null,"ValuesWithheld"),Field("Binding",null,"DeclaredUnverified")));
        if(entry.Entity is CrewDutyLedger dutyLedger)
            return new(dutyLedger.VesselId,dutyLedger.Id,"CrewDutyLedger",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,dutyLedger.Revision,Fields(
                Field("State",entry.State==EntityState.Added?null:Closed((string)entry.Property("State").OriginalValue!,Poseidon.Domain.CrewWorkRestPolicy.States),Closed(dutyLedger.State,Poseidon.Domain.CrewWorkRestPolicy.States)),
                Field("Coverage",null,null,"ValuesWithheld"),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CrewDutyLedgerRevision dutyRevision)
            return new(dutyRevision.VesselId,dutyRevision.LedgerId,"CrewDutyLedgerRevision",null,dutyRevision.Revision,Fields(
                Field("State",null,Closed(dutyRevision.State,Poseidon.Domain.CrewWorkRestPolicy.States)),Field("Segments",null,null,"ValuesWithheld"),
                Field("Reason",null,null,"ValuesWithheld"),Field("Binding",null,"DeclaredUnverified")));
        if(entry.Entity is CrewRestSignature restSignature)
            return new(restSignature.VesselId,restSignature.LedgerId,"CrewRestSignature",null,restSignature.ContentRevision,Fields(
                Field("Role",null,Closed(restSignature.Role,Poseidon.Domain.CrewRestRecordPolicy.SignatureRoles)),Field("Signer",null,null,"ValuesWithheld"),
                // NP-04: which Master appointment signed (a reference, no person data), so the audit shows the appointment even after it ended.
                Field("Authority",null,restSignature.AuthorityId is {} authority?authority.ToString("D"):"None"),
                // REST-BACKEND-20261224: a signature on behalf of the master names the authorization (a reference, no person data).
                Field("OnBehalfOf",null,restSignature.DelegationId is {} onBehalf?onBehalf.ToString("D"):"None"),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CrewRestSigningAuthorization restAuthorization)
            return new(restAuthorization.VesselId,restAuthorization.Id,"CrewRestSigningAuthorization",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,restAuthorization.Revision,Fields(
                Field("State",entry.State==EntityState.Added?null:entry.Property(nameof(CrewRestSigningAuthorization.RevokedAt)).OriginalValue==null?"ACTIVE":"REVOKED",restAuthorization.RevokedAt==null?"ACTIVE":"REVOKED"),
                Field("Authority",null,restAuthorization.GrantorAuthorityId.ToString("D")),Field("Delegate",null,null,"ValuesWithheld"),Field("Window",null,null,"ValuesWithheld"),
                Field("Reason",null,null,"ValuesWithheld"),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CrewRestException restException)
            return new(restException.VesselId,restException.Id,"CrewRestException",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,restException.Revision,Fields(
                Field("State",entry.State==EntityState.Added?null:Closed((string)entry.Property("State").OriginalValue!,Poseidon.Domain.CrewRestRecordPolicy.ExceptionStates),Closed(restException.State,Poseidon.Domain.CrewRestRecordPolicy.ExceptionStates)),
                Field("Basis",null,Closed(restException.Basis,Poseidon.Domain.CrewRestRecordPolicy.ExceptionBases)),Field("Period",null,null,"ValuesWithheld"),
                Field("Reason",null,null,"ValuesWithheld"),Field("Binding",null,"OwnerReference")));
        if(entry.Entity is CrewEmergencyDuty emergencyDuty)
            return new(emergencyDuty.VesselId,emergencyDuty.Id,"CrewEmergencyDuty",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,emergencyDuty.Revision,Fields(
                Field("Status",entry.State==EntityState.Added?null:Closed((string)entry.Property("Status").OriginalValue!,Poseidon.Domain.EmergencyRolePolicy.Statuses),Closed(emergencyDuty.Status,Poseidon.Domain.EmergencyRolePolicy.Statuses)),
                Field("PrimaryAssigned",null,emergencyDuty.PrimaryAssignmentId!=null?"true":"false"),Field("SubstituteAssigned",null,emergencyDuty.SubstituteAssignmentId!=null?"true":"false"),
                Field("Duty",null,null,"ValuesWithheld"),Field("Binding",null,"DeclaredUnverified")));
        if (entry.Entity is WatchHandover handover)
            return new(handover.VesselId, handover.Id, "WatchHandover", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, handover.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, WatchHandoverPolicy.States), Closed(handover.State, WatchHandoverPolicy.States)),
                Field("Department", null, Closed(handover.Department, WatchHandoverPolicy.Departments)), Field("AcceptedRevision", null, handover.AcceptedRevision is { } accepted ? Number(accepted) : null)));
        if (entry.Entity is WatchHandoverRevision handoverRevision)
            return new(handoverRevision.VesselId, handoverRevision.HandoverId, "WatchHandoverRevision", null, handoverRevision.Revision, Fields(
                Field("State", null, Closed(handoverRevision.State, WatchHandoverPolicy.States)), Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"),
                Field("Binding", null, "DeclaredUnverified")));
        // The audit names the book and the state only. A security record is shown without its kind, its time and its content.
        if (entry.Entity is ShipRecord shipRecord)
            return new(shipRecord.VesselId, shipRecord.Id, "ShipRecord", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, shipRecord.Revision, Fields(
                Field("Kind", null, shipRecord.Kind == ShipRecordPolicy.Security ? "RESTRICTED" : Closed(shipRecord.Kind, ShipRecordPolicy.Kinds)),
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, ShipRecordPolicy.States), Closed(shipRecord.State, ShipRecordPolicy.States)),
                Field("AcceptedRevision", null, shipRecord.AcceptedRevision is { } acceptedRecord ? Number(acceptedRecord) : null), Field("Content", null, null, "ValuesWithheld")));
        if (entry.Entity is ShipRecordRevision shipRecordRevision)
            return new(shipRecordRevision.VesselId, shipRecordRevision.RecordId, "ShipRecordRevision", null, shipRecordRevision.Revision, Fields(
                Field("State", null, Closed(shipRecordRevision.State, ShipRecordPolicy.States)), Field("Operation", null, Closed(shipRecordRevision.Action, ShipRecordPolicy.Actions)),
                Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "DeclaredUnverified")));
        if (entry.Entity is ShipRecordEntry shipRecordEntry)
            return new(shipRecordEntry.VesselId, shipRecordEntry.RecordId, "ShipRecordEntry", null, shipRecordEntry.Revision, Fields(
                Field("Kind", null, Closed(shipRecordEntry.Kind, ShipRecordPolicy.Books)), Field("EntryKind", null, Closed(shipRecordEntry.EntryKind, ShipRecordPolicy.EntryKinds)),
                Field("Sequence", null, Number(shipRecordEntry.Sequence)), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is ShipRecordPage shipRecordPage)
            return new(shipRecordPage.VesselId, shipRecordPage.VesselId, "ShipRecordPage", null, null, Fields(
                Field("Kind", null, Closed(shipRecordPage.Kind, ShipRecordPolicy.Books)), Field("FromSequence", null, Number(shipRecordPage.FromSequence)), Field("ToSequence", null, Number(shipRecordPage.ToSequence)),
                Field("Binding", null, "OwnerReference")));
        if (entry.Entity is Voyage voyage)
            return new(voyage.VesselId, voyage.Id, "Voyage", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, voyage.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, VoyagePolicy.States), Closed(voyage.State, VoyagePolicy.States)),
                Field("DepartureRecorded", null, voyage.ActualDepartureAt != null ? "true" : "false"), Field("ArrivalRecorded", null, voyage.ActualArrivalAt != null ? "true" : "false"),
                Field("Content", null, null, "ValuesWithheld")));
        if (entry.Entity is VoyageRevision voyageRevision)
            return new(voyageRevision.VesselId, voyageRevision.VoyageId, "VoyageRevision", null, voyageRevision.Revision, Fields(
                Field("State", null, Closed(voyageRevision.State, VoyagePolicy.States)), Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"),
                Field("Binding", null, "DeclaredUnverified")));
        if (entry.Entity is VoyagePortCall portCall)
            return new(portCall.VesselId, portCall.Id, "VoyagePortCall", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, portCall.Revision, Fields(
                Field("State", null, portCall.Withdrawn ? "WITHDRAWN" : "ACTIVE"), Field("Sequence", null, Number(portCall.Sequence)), Field("Content", null, null, "ValuesWithheld")));
        if (entry.Entity is VoyagePortCallRevision portCallRevision)
            return new(portCallRevision.VesselId, portCallRevision.PortCallId, "VoyagePortCallRevision", null, portCallRevision.Revision, Fields(
                Field("State", null, portCallRevision.Withdrawn ? "WITHDRAWN" : "ACTIVE"), Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"),
                Field("Binding", null, "DeclaredUnverified")));
        if (entry.Entity is TugJobClosure tugClosure)
            return new(tugClosure.VesselId, tugClosure.JobId, "TugJobClosure", null, tugClosure.Sequence, Fields(
                Field("Action", null, Closed(tugClosure.Action, Poseidon.Domain.TugJobClosurePolicy.Actions)), Field("Outcome", null, tugClosure.Outcome == null ? null : Closed(tugClosure.Outcome, Poseidon.Domain.TugJobClosurePolicy.Outcomes)),
                Field("JobRevision", null, Number(tugClosure.JobRevision)), Field("RuleRevision", null, Number(tugClosure.RuleRevision)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is VoyageClosure voyageClosure)
            return new(voyageClosure.VesselId, voyageClosure.VoyageId, "VoyageClosure", null, voyageClosure.Revision, Fields(
                Field("RuleRevision", null, Number(voyageClosure.RuleRevision)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is ArrivalAssessment arrivalAssessment)
            return new(arrivalAssessment.VesselId, arrivalAssessment.Id, "ArrivalAssessment", null, arrivalAssessment.Sequence, Fields(
                Field("AssessedState", null, Closed(arrivalAssessment.State, ArrivalAssessmentPolicy.States)), Field("AssessmentMode", null, Closed(arrivalAssessment.Mode, ArrivalAssessmentPolicy.Modes)),
                Field("VoyageRevision", null, Number(arrivalAssessment.VoyageRevision)), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is ArrivalDecision arrivalDecision)
            return new(arrivalDecision.VesselId, arrivalDecision.Id, "ArrivalDecision", null, arrivalDecision.Sequence, Fields(
                Field("Decision", null, Closed(arrivalDecision.Decision, ArrivalAssessmentPolicy.Decisions)), Field("Duty", null, Closed(arrivalDecision.Duty, ArrivalAssessmentPolicy.Duties)),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is CyberAsset cyberAsset)
            return new(cyberAsset.VesselId, cyberAsset.Id, "CyberAsset", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, cyberAsset.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, CyberAssetPolicy.States), Closed(cyberAsset.State, CyberAssetPolicy.States)),
                Field("ItOt", null, cyberAsset.ItOt == null ? null : Closed(cyberAsset.ItOt, CyberAssetPolicy.Classes)), Field("Criticality", null, Closed(cyberAsset.Criticality, CyberAssetPolicy.Criticalities)),
                Field("DeviceClass", null, cyberAsset.DeviceClass == null ? null : Closed(cyberAsset.DeviceClass, CyberAssetPolicy.DeviceClasses)),
                Field("ConnectionState", null, cyberAsset.ConnectionState == null ? null : Closed(cyberAsset.ConnectionState, CyberAssetPolicy.ConnectionStates)),
                Field("EquipmentLinked", null, cyberAsset.EquipmentId != null ? "true" : "false"), Field("Content", null, null, "ValuesWithheld")));
        if (entry.Entity is CyberControl cyberControl)
            return new(cyberControl.VesselId, cyberControl.Id, "CyberControl", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, cyberControl.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, CyberControlPolicy.States), Closed(cyberControl.State, CyberControlPolicy.States)),
                Field("ReviewedRevision", null, cyberControl.ReviewedRevision is { } reviewed ? Number(reviewed) : null), Field("Content", null, null, "ValuesWithheld")));
        if (entry.Entity is CyberIncident cyberIncident)
            return new(cyberIncident.VesselId, cyberIncident.Id, "CyberIncident", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, cyberIncident.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, CyberIncidentPolicy.States), Closed(cyberIncident.State, CyberIncidentPolicy.States)),
                Field("SafetyImpact", null, Closed(cyberIncident.SafetyImpact, CyberControlPolicy.Impacts)), Field("PrivacyImpact", null, Closed(cyberIncident.PrivacyImpact, CyberIncidentPolicy.PrivacyImpacts)),
                Field("Severity", null, Closed(cyberIncident.Severity, CyberIncidentPolicy.Severities)), Field("SafetyEventLinked", null, cyberIncident.SafetyEventId != null ? "true" : "false")));
        if (entry.Entity is CyberContainment cyberContainment)
            return new(cyberContainment.VesselId, cyberContainment.Id, "CyberContainment", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, cyberContainment.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, CyberContainmentPolicy.States), Closed(cyberContainment.State, CyberContainmentPolicy.States)),
                Field("EffectState", null, Closed(cyberContainment.EffectState, CyberContainmentPolicy.Observations)), Field("OtAuthorized", null, cyberContainment.OtAuthorizedBy != null ? "true" : "false"),
                Field("RuleRevision", null, cyberContainment.RuleRevision is { } methodRevision ? Number(methodRevision) : null), Field("TargetKind", null, Closed(cyberContainment.TargetKind, CyberContainmentPolicy.Targets)), Field("Effect", null, Closed(cyberContainment.Effect, CyberContainmentPolicy.Effects)),
                Field("Rationale", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld")));
        if (entry.Entity is CyberRestoreTest restoreTest)
            return new(restoreTest.VesselId, restoreTest.Id, "CyberRestoreTest", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, restoreTest.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, CyberRestorePolicy.States), Closed(restoreTest.State, CyberRestorePolicy.States)),
                Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld")));
        if (entry.Entity is CyberRevision cyberRevision)
            return new(cyberRevision.VesselId, cyberRevision.RecordId, "CyberRevision", null, cyberRevision.Revision, Fields(
                Field("RecordKind", null, Closed(cyberRevision.Kind, CyberStorage.Kinds)), Field("State", null, Closed(cyberRevision.State, CyberStorage.RevisionStates)),
                Field("RecordedAction", null, Closed(cyberRevision.Action, CyberStorage.RevisionActions)), Field("RuleRevision", null, cyberRevision.RuleRevision is { } stepRule ? Number(stepRule) : null), Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"),
                Field("Binding", null, "DeclaredUnverified")));
        if (entry.Entity is CargoCase cargoCase)
            return new(cargoCase.VesselId, cargoCase.Id, "CargoCase", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, cargoCase.Revision, Fields(
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, CargoCasePolicy.States), Closed(cargoCase.State, CargoCasePolicy.States)),
                Field("Form", null, Closed(cargoCase.Form, CargoCasePolicy.Forms)), Field("SubmittedVersion", null, Number(cargoCase.VersionNo)), Field("Name", null, null, "ValuesWithheld")));
        if (entry.Entity is CargoCaseRevision cargoRevision)
            return new(cargoRevision.VesselId, cargoRevision.CaseId, "CargoCaseRevision", null, cargoRevision.Revision, Fields(
                Field("State", null, Closed(cargoRevision.State, CargoCasePolicy.States)), Field("RecordedAction", null, Closed(cargoRevision.Action, CargoCasePolicy.RevisionActions)),
                Field("Cause", null, cargoRevision.Cause == null ? null : Closed(cargoRevision.Cause, CargoCasePolicy.Causes)), Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"),
                Field("Binding", null, "DeclaredUnverified")));
        if (entry.Entity is CargoObservation cargoObservation)
            return new(cargoObservation.VesselId, cargoObservation.CaseId, "CargoObservation", null, cargoObservation.Revision, Fields(
                Field("ControlKind", null, Closed(cargoObservation.Kind, CargoObservationPolicy.Kinds)), Field("ReportedOutcome", null, Closed(cargoObservation.Outcome, CargoObservationPolicy.AllOutcomes)),
                Field("Correction", null, cargoObservation.Supersedes != null ? "true" : "false"), Field("Description", null, null, "ValuesWithheld"), Field("Binding", null, "DeclaredUnverified")));
        if (entry.Entity is CargoReview cargoReview)
            return new(cargoReview.VesselId, cargoReview.CaseId, "CargoReview", null, cargoReview.Revision, Fields(
                Field("ReviewResult", null, Closed(cargoReview.Result, cargoReview.ObservationId == null ? CargoClassificationPolicy.Results : CargoObservationPolicy.Reviews)),
                Field("RuleRevision", null, cargoReview.RuleRevision == null ? null : Number(cargoReview.RuleRevision.Value)), Field("Answers", null, null, "ValuesWithheld"),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "DeclaredUnverified")));
        if (entry.Entity is CrewRotationPlanRevision rotationStep)
            return new(rotationStep.VesselId, rotationStep.PlanId, "CrewRotationPlanRevision", null, rotationStep.Revision, Fields(
                Field("RecordedAction", null, Closed(rotationStep.Action, Poseidon.Domain.CrewRotationPolicy.HistoryActions)), Field("State", null, Closed(rotationStep.State, Poseidon.Domain.CrewRotationPolicy.States)),
                Field("RuleRevision", null, rotationStep.RuleRevision is { } handoverRule ? Number(handoverRule) : null), Field("AssignmentLinked", null, rotationStep.AssignmentId != null ? "true" : "false"),
                Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if(entry.Entity is CrewRotationPlan rotationPlan)
            return new(rotationPlan.VesselId,rotationPlan.Id,"CrewRotationPlan",entry.State==EntityState.Added?null:(long?)entry.Property("Revision").OriginalValue,rotationPlan.Revision,Fields(
                Field("State",entry.State==EntityState.Added?null:Closed((string)entry.Property("State").OriginalValue!,Poseidon.Domain.CrewRotationPolicy.States),Closed(rotationPlan.State,Poseidon.Domain.CrewRotationPolicy.States)),
                Field("PlanningReason",null,Closed(rotationPlan.PlanningReason,Poseidon.Domain.CrewRotationPolicy.Reasons)),Field("Dates",null,null,"ValuesWithheld"),
                Field("Notes",null,null,"ValuesWithheld"),Field("Binding",null,"DeclaredUnverified")));
        if(entry.Entity is CrewSafeManningDecision manningDecision)
            return new(manningDecision.VesselId,manningDecision.Id,"CrewSafeManningDecision",null,manningDecision.Sequence,Fields(
                Field("Decision",null,Closed(manningDecision.Decision,CrewCompetenceStorage.Decisions)),Field("Duty",null,Closed(manningDecision.Duty,CrewCompetenceStorage.DecisionDuties)),
                Field("EvaluationState",null,Closed(manningDecision.EvaluationState,Poseidon.Domain.CrewEligibilityStates.All)),Field("Rationale",null,null,"ValuesWithheld"),
                Field("Acknowledgements",null,Number(manningDecision.AcknowledgementCount)),Field("Dispensations",null,Number(manningDecision.DispensationCount)),
                Field("AcknowledgementText",null,null,"ValuesWithheld"),Field("Binding",null,"RecordedHumanDecision")));
        if(entry.Entity is CertificateCommandReceipt certificateReceipt)
            return new(certificateReceipt.VesselId,certificateReceipt.ResourceId,"CertificateReceipt",null,null,Fields(Field("Binding",null,"CommittedResource")));
        if (entry.Entity is DailyOfflineEnrollment dailyEnrollment)
            return new(dailyEnrollment.VesselId,dailyEnrollment.RecordId,"DailyOfflineEnrollment",null,null,
                Fields(Field("Binding",entry.State==EntityState.Added?null:"OwnerReference","OwnerReference")));
        if (entry.Entity is DailyOfflineLifecycle dailyLifecycle)
            return new(dailyLifecycle.VesselId,dailyLifecycle.RecordId,"DailyOfflineLifecycle",null,null,
                Fields(Field("Binding",null,"OwnerReference"),Field("Lifecycle",null,Closed(dailyLifecycle.Action,"Enrolled","Renewed","KeyEnrolled","Revoked","KeyLost","CleanupAllowed"))));
        if (entry.Entity is DailyOfflineOutcome dailyOutcome)
            return new(dailyOutcome.VesselId,dailyOutcome.RecordId,"DailyOfflineOutcome",null,dailyOutcome.Revision,
                Fields(Field("Binding",null,"OwnerReference"),Field("Outcome",null,Closed(dailyOutcome.Result,"Committed","MaterialConflict","ServerRetained")),
                    Field("ReasonCode",null,dailyOutcome.ParentCommandId==null?null:dailyOutcome.Result=="ServerRetained"?"CURRENT_SERVER_RETAINED":"INPUT_CORRECTED")));
        if (entry.Entity is DailyReviewHead reviewHead)
            return new(reviewHead.VesselId, reviewHead.RecordId, "DailyReviewHead", entry.State == EntityState.Added ? null : (long?)entry.Property("Sequence").OriginalValue,
                reviewHead.Sequence, Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Sequence").OriginalValue!), Number(reviewHead.Sequence)),Field("Binding",null,"OwnerReference")));
        if (entry.Entity is DailyReviewEvent reviewEvent)
            return new(reviewEvent.VesselId,reviewEvent.RecordId,"DailyReviewEvent",null,reviewEvent.Sequence,
                Fields(Field("Revision",null,Number(reviewEvent.Sequence)),Field("Binding",null,"OwnerReference")));
        if (entry.Entity is DailyEngineReferenceHead referenceHead)
            return new(referenceHead.VesselId, referenceHead.RecordId, "DailyEngineReferenceHead", entry.State == EntityState.Added ? null : (long?)entry.Property("Sequence").OriginalValue,
                referenceHead.Sequence, Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Sequence").OriginalValue!), Number(referenceHead.Sequence)),Field("Binding",null,"OwnerReference")));
        if (entry.Entity is DailyEngineReferenceEvent referenceEvent)
            return new(referenceEvent.VesselId,referenceEvent.RecordId,"DailyEngineReferenceEvent",null,referenceEvent.Sequence,
                Fields(Field("Revision",null,Number(referenceEvent.Sequence)),Field("Binding",null,"OwnerReference"),
                    Field("Operation",null,Closed(referenceEvent.Operation,"LINK","UNLINK")),Field("TargetKind",null,Closed(referenceEvent.TargetKind,"WorkOrder","Defect"))));
        if (entry.Entity is DailyEngineReferenceReceipt referenceReceipt)
            return new(referenceReceipt.VesselId,referenceReceipt.RecordId,"DailyEngineReferenceReceipt",null,null,Fields(Field("Binding",null,"CommittedResource")));
        if (entry.Entity is DailyReviewReceipt reviewReceipt)
            return new(reviewReceipt.VesselId,reviewReceipt.RecordId,"DailyReviewReceipt",null,null,Fields(Field("Binding",null,"CommittedResource")));
        if (entry.Entity is DailyOperation daily)
            return new(daily.VesselId, daily.Id, "DailyOperation", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue,
                daily.Revision, Fields(Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"),
                    Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Revision").OriginalValue!), Number(daily.Revision))));
        if (entry.Entity is DailyOperationRevision dailyRevision)
            return new(dailyRevision.VesselId, dailyRevision.RecordId, "DailyOperationRevision", null, dailyRevision.Revision,
                Fields(Field("Revision", null, Number(dailyRevision.Revision)), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is DailyOperationReceipt dailyReceipt)
            return new(dailyReceipt.VesselId, dailyReceipt.RecordId, "DailyOperationReceipt", null, null, Fields(Field("Binding", null, "CommittedResource")));
        if (entry.Entity is NotificationDispatchState dispatch)
            return new(dispatch.VesselId, dispatch.VesselId, "NotificationDispatch", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue,
                dispatch.Revision, Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Revision").OriginalValue!), Number(dispatch.Revision)),
                    Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference")));
        if (entry.Entity is NotificationEpisode episode)
            return new(episode.VesselId, episode.PlanId, "NotificationEpisode", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue,
                episode.Revision, Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Revision").OriginalValue!), Number(episode.Revision)),
                    Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference")));
        if (entry.Entity is Notification notice)
        {
            var added = entry.State == EntityState.Added;
            // FINAL-CLEANUP-20261223: the state, the escalation target kind and the visible escalation issue before/after (closed codes, no ids).
            static string? TargetKind(Guid? membership, Guid? role, Guid? rule) => rule == null ? null : membership != null ? "PERSON" : role != null ? "ROLE" : null;
            string? Issue(string? value) => value == null ? null : Closed(value, Poseidon.Domain.NotificationEscalationRulePolicy.EscalationIssues);
            return new(notice.VesselId, notice.Id, "Notification", added ? null : (long?)entry.Property("Revision").OriginalValue,
                notice.Revision, Fields(Field("Binding", added ? null : "OwnerReference", "OwnerReference"),
                    Field("Revision", added ? null : Number((long)entry.Property("Revision").OriginalValue!), Number(notice.Revision)),
                    Field("State", added ? null : Closed((string)entry.Property("State").OriginalValue!, NotificationStorage.States), Closed(notice.State, NotificationStorage.States)),
                    Field("EscalationTarget", added ? null : TargetKind((Guid?)entry.Property(nameof(Notification.EscalationMembershipId)).OriginalValue,
                        (Guid?)entry.Property(nameof(Notification.EscalationRoleId)).OriginalValue, (Guid?)entry.Property(nameof(Notification.EscalationRuleId)).OriginalValue),
                        TargetKind(notice.EscalationMembershipId, notice.EscalationRoleId, notice.EscalationRuleId)),
                    Field("EscalationIssue", added ? null : Issue((string?)entry.Property(nameof(Notification.EscalationIssue)).OriginalValue), Issue(notice.EscalationIssue))));
        }
        if (entry.Entity is NotificationEvent notificationEvent)
            return new(notificationEvent.VesselId, notificationEvent.NotificationId, "NotificationEvent", null, notificationEvent.Sequence,
                Fields(Field("Revision", null, Number(notificationEvent.Sequence)), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is NotificationPreference preference)
            return new(preference.VesselId, preference.ActorId, "NotificationPreference", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue,
                preference.Revision, Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Revision").OriginalValue!), Number(preference.Revision)),
                    Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference")));
        if (entry.Entity is NotificationReceipt notificationReceipt)
            return new(notificationReceipt.VesselId, notificationReceipt.ResourceId, "NotificationReceipt", null, null,
                Fields(Field("Binding", null, "CommittedResource")));
        // PLAN-1511-5401: catalog key and closed states only; values, selectors and reasons are withheld.
        if (entry.Entity is ParameterRoot parameterRoot)
            return new(null, parameterRoot.Id, "ParameterRoot", entry.State == EntityState.Added ? null : (long?)entry.Property(nameof(parameterRoot.Revision)).OriginalValue,
                parameterRoot.Revision, Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property(nameof(parameterRoot.Revision)).OriginalValue!), Number(parameterRoot.Revision)),
                    Field("Key", null, Closed(parameterRoot.Key, ParameterRegistry.Definitions.Select(d => d.Key).ToArray())),
                    Field("SecurityScope", null, Closed(parameterRoot.ScopeKind, "TENANT", "COMPANY", "VESSEL")),
                    Field("PendingChange", entry.State == EntityState.Added ? null : entry.Property(nameof(parameterRoot.PendingRevisionId)).OriginalValue == null ? "None" : "Present",
                        parameterRoot.PendingRevisionId == null ? "None" : "Present"),
                    Field("Selector", null, null, "ValuesWithheld")));
        if (entry.Entity is ParameterRevision parameterRevision)
            return new(null, parameterRevision.RootId, "ParameterRevision", null, parameterRevision.Sequence,
                Fields(Field("State", null, "IN_REVIEW"), Field("Key", null, Closed(parameterRevision.Key, ParameterRegistry.Definitions.Select(d => d.Key).ToArray())),
                    Field("ValueMode", null, Closed(parameterRevision.ValueMode, "VALUE", "INHERIT")),
                    Field("Provenance", null, Closed(parameterRevision.Provenance, "DeclaredUnverified", "SyntheticUnverified")),
                    Field("Value", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld")));
        if (entry.Entity is ParameterDecision parameterDecision)
            return new(null, parameterDecision.RootId, "ParameterDecision", null, parameterDecision.Sequence,
                Fields(Field("Decision", null, Closed(parameterDecision.Outcome, "APPROVED", "REJECTED", Poseidon.Domain.ParameterGovernance.Withdrawn)),
                    Field("RevisionId", null, parameterDecision.RevisionId.ToString("D")), Field("Reason", null, null, "ValuesWithheld")));
        if (entry.Entity is ParameterCommandReceipt parameterReceipt)
            return new(null, parameterReceipt.RootId, "ParameterCommandReceipt", null, parameterReceipt.RootRevision,
                Fields(Field("Binding", null, "CommittedResource")));
        if (HrProjection(entry) is { } hr) return hr;
        // PLAN-1511-5202: identity values (issuer/subject), permission lists and actor-supplied
        // text never enter audit summaries; only closed lifecycle codes and revisions do.
        // Immutable owner-bound rows (account, grant/scope snapshots) and the zero-revision membership/delegation/recovery
        // creations carry the closed Binding=OwnerReference marker; a later lifecycle change keeps it as its before value.
        string? OwnerBinding() => entry.State == EntityState.Added ? null : "OwnerReference";
        // USER-ADMIN-02: an invitation account is Pending (no subject) until the identity holder accepts; the one allowed
        // change records Pending -> Bound. The subject itself is never copied (IdentityLink withheld).
        if (entry.Entity is UserAccount account)
            return new(null, account.Id, "Account", null, null, Fields(Field("IdentityLink", null, null, "ValuesWithheld"),
                Field("Source", null, Closed(account.Source, "ConfigurationImport", "SyntheticUnverified", "AdminProvisioned")),
                Field("BindingState", entry.State == EntityState.Added ? null : "Pending", account.Subject == null ? "Pending" : "Bound"),
                Field("Binding", OwnerBinding(), "OwnerReference")));
        if (entry.Entity is AccountMembership membership)
        {
            string? Prior(string name) => entry.State == EntityState.Added ? null : entry.Property(name).OriginalValue?.ToString();
            return new(null, membership.Id, "Membership", entry.State == EntityState.Added ? null : (long?)entry.Property(nameof(membership.AccessRevision)).OriginalValue,
                membership.AccessRevision, Fields(
                    Field("Status", Prior(nameof(membership.Status)) is { } s ? Closed(s, "Active", "Suspended", "Revoked", "Invited") : null, Closed(membership.Status, "Active", "Suspended", "Revoked", "Invited")),
                    Field("StatusReason", null, Closed(membership.StatusReason, "ConfigurationImport", "SyntheticFixture", "AdministrativeSuspension", "AdministrativeResume", "AdministrativeRevocation", "SecuritySuspension", "SecurityResume", "AdminProvisioning",
                        "AdminInvitation", "InvitationAccepted", "InvitationRevoked")),
                    Field("AccessRevision", Prior(nameof(membership.AccessRevision)), Number(membership.AccessRevision)),
                    Field("AccountId", null, membership.AccountId.ToString("D")), Field("Binding", OwnerBinding(), "OwnerReference")));
        }
        // USER-ADMIN-01: closed bundle codes, counts and flags only; the permission list itself is withheld.
        if (entry.Entity is MembershipGrantRevision grantRevision)
            // Always an Added row: the prior revision is recorded in the Revision field, never as a before revision.
            return new(null, grantRevision.MembershipId, "MembershipGrant", null, grantRevision.Revision, Fields(
                Field("Revision", grantRevision.Revision > 1 ? Number(grantRevision.Revision - 1) : null, Number(grantRevision.Revision)),
                Field("Bundles", null, string.Join(',', Poseidon.Domain.MembershipGrantPolicy.Split(grantRevision.Bundles).Select(b => Closed(b, [.. Poseidon.Domain.MembershipRoleBundles.Codes])))),
                Field("Permissions", null, null, "ValuesWithheld"),
                Field("PermissionCount", null, Number(Poseidon.Domain.MembershipGrantPolicy.Split(grantRevision.Permissions).Length)),
                // SYSADMIN-01: high-risk grant classification (closed values): the system administrator profile, otherwise any decision authority.
                Field("HighRiskGrant", null, Poseidon.Domain.MembershipRoleBundles.IsSystemAdministrator(Poseidon.Domain.MembershipGrantPolicy.Split(grantRevision.Bundles))
                    ? "SystemAdministrator" : Poseidon.Domain.MembershipGrantPolicy.Split(grantRevision.Permissions).Any(Poseidon.Domain.MembershipRoleBundles.IsDecisionAuthority)
                    ? "DecisionAuthority" : "None"),
                Field("TenantWideRead", null, grantRevision.TenantWideRead ? "true" : "false"),
                Field("TenantWideManage", null, grantRevision.TenantWideManage ? "true" : "false"),
                Field("CompanyId", null, grantRevision.ActiveCompanyId?.ToString("D")),
                Field("Binding", null, "OwnerReference")));
        if (entry.Entity is MembershipGrantVessel grantVessel)
            return new(grantVessel.VesselId, grantVessel.MembershipId, "MembershipGrantVessel", null, grantVessel.Revision,
                Fields(Field("CanEdit", null, grantVessel.CanEdit ? "true" : "false"), Field("Binding", null, "OwnerReference")));
        // USER-ADMIN-02: token hash and expected subject are withheld; status, expiry and the creating actor only.
        if (entry.Entity is MembershipInvitation invitation)
            return new(null, invitation.MembershipId, "MembershipInvitation", null, null, Fields(
                Field("InvitationId", null, invitation.Id.ToString("D")),
                Field("InvitationStatus", entry.State == EntityState.Added ? null : "Pending", Closed(invitation.Status, "Pending", "Accepted", "Revoked", "Superseded")),
                Field("TokenHash", null, null, "ValuesWithheld"),
                Field("ExpectedSubject", null, null, "ValuesWithheld"),
                Field("SubjectExpected", null, invitation.ExpectedSubject == null ? "false" : "true"),
                Field("ExpiresAt", null, invitation.ExpiresAt.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture)),
                Field("Binding", OwnerBinding(), "OwnerReference")));
        if (entry.Entity is AccountMembershipVesselGrant grant)
            return new(grant.VesselId, grant.MembershipId, "MembershipVesselGrant", null, null,
                Fields(Field("CanEdit", null, grant.CanEdit ? "true" : "false"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is MembershipDelegation delegation)
            return new(null, delegation.Id, "Delegation", null, null, Fields(
                Field("Status", entry.State == EntityState.Added ? null : "Active", Closed(delegation.Status, "Active", "Revoked")),
                Field("DelegatorMembershipId", null, delegation.DelegatorMembershipId.ToString("D")),
                Field("DelegateMembershipId", null, delegation.DelegateMembershipId.ToString("D")),
                Field("Permissions", null, null, "ValuesWithheld"),
                Field("ReasonCode", null, Closed(delegation.ReasonCode, "PlannedAbsence", "UnplannedAbsence", "WorkloadCover", "Handover", "LegacyUnscoped")),
                Field("CompanyId", null, delegation.CompanyId?.ToString("D")),
                Field("RevocationReason", null, delegation.RevocationReason is { } r ? Closed(r, "AdministrativeRevocation", "MembershipSuspended", "MembershipRevoked") : null),
                Field("Binding", OwnerBinding(), "OwnerReference")));
        if (entry.Entity is DelegationVesselScope scope)
            return new(scope.VesselId, scope.DelegationId, "DelegationVesselScope", null, null,
                Fields(Field("CanEdit", null, scope.CanEdit ? "true" : "false"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is TenantAccessRecovery recovery)
            return new(null, recovery.MembershipId, "AccessRecovery", null, null,
                Fields(Field("State", entry.State == EntityState.Added ? null : "RECOVERY_REQUIRED", recovery.ResolvedAt == null ? "RECOVERY_REQUIRED" : "RESOLVED"),
                    Field("Cause", null, Closed(recovery.Cause, "SecuritySuspension")),
                    Field("Resolution", null, recovery.Resolution is { } resolution ? Closed(resolution, "SecuritySuspensionResumed") : null),
                    Field("Binding", OwnerBinding(), "OwnerReference")));
        // UAT5-ACCESS tenant roles: closed module=level grants (before/after), revision numbers and closed states only. The derived permission
        // list, the change reason and the content hash are withheld (counts and references only).
        if (entry.Entity is TenantRole tenantRole)
        {
            var priorRevision = entry.State == EntityState.Added ? null : (int?)entry.Property(nameof(TenantRole.PublishedRevision)).OriginalValue;
            // UXF-10: a retired role reads Withdrawn (retire reason withheld; the retire moment and actor are in the audit row itself).
            var priorRetired = entry.State != EntityState.Added && entry.Property(nameof(TenantRole.RetiredAt)).OriginalValue != null;
            static string RoleLifecycle(int? revision, bool retired) => retired ? "Withdrawn" : revision == null ? "DRAFT" : "IN_FORCE";
            return new(null, tenantRole.Id, "TenantRole", entry.State == EntityState.Added ? null : priorRevision ?? 0, tenantRole.PublishedRevision ?? 0, Fields(
                Field("State", entry.State == EntityState.Added ? null : RoleLifecycle(priorRevision, priorRetired), RoleLifecycle(tenantRole.PublishedRevision, tenantRole.RetiredAt != null)),
                Field("RetireReason", null, null, "ValuesWithheld"),
                Field("PublishedRevision", priorRevision is { } b ? Number(b) : null, tenantRole.PublishedRevision is { } a ? Number(a) : null),
                Field("Code", null, null, "ValuesWithheld"), Field("Automated", null, tenantRole.Automated ? "true" : "false"),
                Field("Provenance", null, Closed(tenantRole.Provenance, "Operator", "SyntheticUnverified")), Field("Binding", OwnerBinding(), "OwnerReference")));
        }
        if (entry.Entity is TenantRoleRevision roleRevision)
        {
            static string RoleState(string state) => state switch
            {
                Poseidon.Domain.TenantRolePolicy.Draft => "DRAFT", Poseidon.Domain.TenantRolePolicy.Published => "IN_FORCE",
                Poseidon.Domain.TenantRolePolicy.Superseded => "SUPERSEDED", Poseidon.Domain.TenantRolePolicy.Discarded => "Withdrawn",
                _ => throw new InvalidOperationException("Tenant role revision state is outside its closed contract.")
            };
            static string Grants(string text) => Poseidon.Domain.TenantRolePolicy.Canonical(Poseidon.Domain.TenantRolePolicy.Parse(text));
            var added = entry.State == EntityState.Added;
            return new(null, roleRevision.RoleId, "TenantRoleRevision", added ? null : roleRevision.Revision, roleRevision.Revision, Fields(
                Field("Revision", added ? null : Number(roleRevision.Revision), Number(roleRevision.Revision)),
                Field("State", added ? null : RoleState((string)entry.Property(nameof(TenantRoleRevision.State)).OriginalValue!), RoleState(roleRevision.State)),
                Field("Grants", added ? null : Grants((string)entry.Property(nameof(TenantRoleRevision.Grants)).OriginalValue!), Grants(roleRevision.Grants)),
                Field("PermissionCount", added ? null : Number(Poseidon.Domain.MembershipGrantPolicy.Split((string)entry.Property(nameof(TenantRoleRevision.Permissions)).OriginalValue!).Length),
                    Number(Poseidon.Domain.MembershipGrantPolicy.Split(roleRevision.Permissions).Length)),
                Field("SourceRevision", null, roleRevision.SourceRevision is { } source ? Number(source) : null),
                Field("SelfApproved", null, roleRevision.SelfApproved ? "true" : "false"),
                Field("ContentHash", null, null, "RevisionReference"), Field("Reason", null, null, "ValuesWithheld"),
                Field("Binding", OwnerBinding(), "OwnerReference")));
        }
        if (entry.Entity is TenantRoleAssignment roleAssignment)
        {
            static string AssignmentState(string state) => state == Poseidon.Domain.TenantRolePolicy.AssignmentActive ? "IN_FORCE" : "Withdrawn";
            return new(null, roleAssignment.MembershipId, "TenantRoleAssignment", null, null, Fields(
                Field("State", entry.State == EntityState.Added ? null : AssignmentState((string)entry.Property(nameof(TenantRoleAssignment.Status)).OriginalValue!),
                    AssignmentState(roleAssignment.Status)),
                Field("RoleId", null, roleAssignment.RoleId.ToString("D")), Field("AssignmentId", null, roleAssignment.Id.ToString("D")),
                Field("Binding", OwnerBinding(), "OwnerReference")));
        }
        if (entry.Entity is MembershipCommandReceipt membershipReceipt)
            return new(null, membershipReceipt.ResourceId, "MembershipCommandReceipt", null, null,
                Fields(Field("Action", null, Closed(membershipReceipt.Action, "MembershipImport", "MembershipSuspend", "MembershipResume", "MembershipRevoke",
                    "MembershipSecuritySuspend", "DelegationCreate", "DelegationRevoke", "MembershipCreate", "MembershipGrantUpdate",
                    "MembershipInvitationReissue", "MembershipInvitationAccept", "InvitationLifetimeUpdate", "TenantRoleCreate", "TenantRoleDraftSave", "TenantRoleRevise",
                    "TenantRolePublish", "TenantRoleDiscard", "TenantRoleAssign", "TenantRoleUnassign", "TenantRoleRetire")), Field("Binding", null, "CommittedResource")));
        // USER-ADMIN-03: the recipient address and token (ProtectedPayload) are never copied; closed state, attempt count and
        // closed error code only. A dispatcher change is a System actor write (ReasonStatus SystemOperation).
        if (entry.Entity is InvitationDelivery delivery)
            return new(null, delivery.MembershipId, "InvitationDelivery", null, null, Fields(
                Field("InvitationId", null, delivery.InvitationId.ToString("D")),
                Field("DeliveryState", entry.State == EntityState.Added ? null : Closed((string)entry.Property(nameof(InvitationDelivery.State)).OriginalValue!, Poseidon.Domain.InvitationDeliveryPolicy.States),
                    Closed(delivery.State, Poseidon.Domain.InvitationDeliveryPolicy.States)),
                Field("Attempts", entry.State == EntityState.Added ? null : Number((int)entry.Property(nameof(InvitationDelivery.Attempts)).OriginalValue!), Number(delivery.Attempts)),
                Field("ErrorCode", null, delivery.LastErrorCode is { } code ? Closed(code, Poseidon.Domain.InvitationDeliveryPolicy.ErrorCodes) : null),
                Field("Recipient", null, null, "ValuesWithheld"),
                Field("Binding", OwnerBinding(), "OwnerReference")));
        if (entry.Entity is TenantInvitationSettings lifetime)
            return new(null, lifetime.TenantId, "TenantInvitationSettings", null, null, Fields(
                Field("LifetimeHours", entry.State == EntityState.Added ? null : Number((int)entry.Property(nameof(TenantInvitationSettings.LifetimeHours)).OriginalValue!), Number(lifetime.LifetimeHours)),
                Field("Binding", OwnerBinding(), "OwnerReference")));
        // Never copy the declared reference text, value or observation time into audit.
        if (entry.Entity is VesselProfileFieldSource fieldSource)
            return new(fieldSource.VesselId, fieldSource.VesselId, "VesselProfileFieldSource", null, fieldSource.Sequence,
                Fields(Field("FieldPath", null, Closed(fieldSource.FieldPath, [.. VesselProfileFieldPolicy.Paths])),
                    Field("SourceKind", null, Closed(fieldSource.SourceKind, [.. VesselProfileFieldPolicy.SourceKinds])),
                    Field("ValueRevision", null, Number(fieldSource.ValueRevision)), Field("Sequence", null, Number(fieldSource.Sequence)),
                    Field("Provenance", null, Closed(fieldSource.Provenance, "DeclaredUnverified", "SyntheticUnverified")),
                    Field("Binding", null, "OwnerReference")));
        if (entry.Entity is VesselProfileFieldSourceReceipt fieldReceipt)
            return new(fieldReceipt.VesselId, fieldReceipt.VesselId, "VesselProfileFieldSourceReceipt", null, fieldReceipt.Sequence,
                Fields(Field("Binding", null, "CommittedResource")));
        if (entry.Entity is FleetCatalogDraft fleetCatalogHead)
            return new(null, fleetCatalogHead.Id, "FleetCatalogDraft", entry.State == EntityState.Added ? null : (long?)entry.Property(nameof(fleetCatalogHead.Revision)).OriginalValue,
                fleetCatalogHead.Revision, Fields(Field("DraftState", null, "DRAFT")));
        if (entry.Entity is FleetCatalogDraftRevision fleetCatalogRevision)
            return new(null, fleetCatalogRevision.CatalogId, "FleetCatalogDraftRevision", null, fleetCatalogRevision.Revision,
                Fields(Field("DraftState", null, "DRAFT")));
        if (entry.Entity is CommandReceipt { Action: "CrewCatalogSave" } catalogReceipt)
            return new(catalogReceipt.ResourceId, catalogReceipt.ResourceId, "CrewCatalogReceipt", null, catalogReceipt.RegisterRevision, "[]");
        if (entry.Entity is CrewCatalogEvent catalog)
            return new(catalog.VesselId, catalog.VesselId, "CrewCatalog", null, catalog.Revision,
                Fields(Field("State", null, Closed(catalog.State, "Draft", "Reviewed", "Adopted", "Withdrawn")),
                    Field("Revision", null, Number(catalog.Revision)), Field("AuthorityId", null, catalog.AuthorityId.ToString("D")),
                    Field("Reason", null, null, "ValuesWithheld")));
        if (entry.Entity is CrewCatalogHead catalogHead)
            return new(catalogHead.VesselId, catalogHead.VesselId, "CrewCatalogHead", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue,
                catalogHead.Revision, Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Revision").OriginalValue!), Number(catalogHead.Revision)),
                    Field("ActiveRevision", entry.State == EntityState.Added ? null : entry.Property("ActiveRevision").OriginalValue is long prior ? Number(prior) : null,
                        catalogHead.ActiveRevision is long active ? Number(active) : null)));
        // Do not put exact source bytes, validation rationale or actor-provided text in audit summaries.
        if (entry.Entity is RegulatoryQualificationEvent qualification)
            return new(null, qualification.RuleId, "RegulatoryQualification", null, qualification.Revision,
                Fields(Field("State", null, Closed(qualification.State, "DRAFT", "IN_REVIEW", "IN_PRINCIPLE", "ADOPTED", "AWAITING", "FUTURE_EFFECTIVE", "IN_FORCE", "SUPERSEDED")),
                    Field("RuleRevision", null, Number(qualification.RuleRevision)), Field("Revision", null, Number(qualification.Revision)),
                    Field("AuthorityId", null, qualification.AuthorityId.ToString("D"))));
        if (entry.Entity is RegulatoryFactAttestation fact)
            return new(fact.VesselId, fact.Id, "RegulatoryFactAttestation", null, fact.ProfileRevision,
                Fields(Field("RuleId", null, fact.RuleId.ToString("D")), Field("QualificationRevision", null, Number(fact.QualificationRevision)),
                    Field("AuthorityId", null, fact.AuthorityId.ToString("D"))));
        if (entry.Entity is RegulatoryQualificationHead head)
            return new(null, head.RuleId, "RegulatoryQualificationHead", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, head.Revision,
                Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("Revision").OriginalValue!), Number(head.Revision))));
        if (entry.Entity is RegulatoryQualificationReceipt receipt)
            return new(null, receipt.RuleId, "RegulatoryQualificationReceipt", null, null, "[]");
        if (entry.Entity is EvaluationQualification binding)
            return new(parentVessel, binding.EvaluationId, "EvaluationQualification", null, binding.QualificationRevision,
                Fields(Field("RuleId", null, binding.RuleId.ToString("D")), Field("QualificationRevision", null, Number(binding.QualificationRevision)),
                    Field("AttestationId", null, binding.AttestationId?.ToString("D"))));
        // PLAN-1511-5802: closed state fields only. Titles, codes, authority refs, reasons,
        // verification basis, hashes and object generations are never copied.
        if (entry.Entity is ControlledDocument controlled)
        {
            long? beforeSequence = entry.State == EntityState.Added ? null : (long?)entry.Property(nameof(controlled.Sequence)).OriginalValue;
            string? Prior(string name) => entry.State == EntityState.Added ? null : entry.Property(name).OriginalValue?.ToString();
            return new(controlled.VesselId, controlled.Id, "ControlledDocument", beforeSequence, controlled.Sequence,
                Fields(Field("Sequence", beforeSequence is long b ? Number(b) : null, Number(controlled.Sequence)),
                    Field("DisposalState", Prior(nameof(controlled.DisposalState)), Closed(controlled.DisposalState, ControlledDocumentPolicy.DisposalStates)),
                    Field("HoldActive", Prior(nameof(controlled.HoldActive)) is { } h ? (h == bool.TrueString ? "true" : "false") : null, controlled.HoldActive ? "true" : "false"),
                    Field("CurrentRevision", entry.State == EntityState.Added ? null : entry.Property(nameof(controlled.CurrentRevision)).OriginalValue is long cr ? Number(cr) : null,
                        controlled.CurrentRevision is long current ? Number(current) : null),
                    Field("Retention", null, null, "ValuesWithheld")));
        }
        if (entry.Entity is ControlledDocumentRevision controlledRevision)
            // Intake release and publication modify the revision row in place: its immutable revision number is the honest
            // before/after reference (the row has no xmin and its receipt carries none), never a content value.
            return new(controlledRevision.VesselId, controlledRevision.DocumentId, "ControlledDocumentRevision",
                entry.State == EntityState.Added ? null : (long?)entry.Property(nameof(controlledRevision.Revision)).OriginalValue, controlledRevision.Revision,
                Fields(Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property(nameof(controlledRevision.Revision)).OriginalValue!), Number(controlledRevision.Revision)),
                    Field("IntakeState", entry.State == EntityState.Added ? null : (string?)entry.Property(nameof(controlledRevision.IntakeState)).OriginalValue,
                        Closed(controlledRevision.IntakeState, ControlledDocumentPolicy.IntakeStates)),
                    Field("PublicationState", entry.State == EntityState.Added ? null : (string?)entry.Property(nameof(controlledRevision.PublicationState)).OriginalValue,
                        Closed(controlledRevision.PublicationState, ControlledDocumentPolicy.PublicationStates)),
                    Field("Binding", null, "FileReference")));
        if (entry.Entity is ControlledDocumentCustodyEvent custody)
            return new(custody.VesselId, custody.DocumentId, "ControlledDocumentCustody", null, custody.Sequence,
                Fields(Field("EventType", null, Closed(custody.EventType, ControlledDocumentPolicy.EventTypes)),
                    Field("Source", null, Closed(custody.Source, "COMMAND", "SECURE_FILE_PIPELINE", "SYNTHETIC_SEED")), Field("Basis", null, null, "ValuesWithheld")));
        if (entry.Entity is ControlledDocumentVerification controlledVerification)
            return new(controlledVerification.VesselId, controlledVerification.DocumentId, "ControlledDocumentVerification", null, controlledVerification.Revision,
                Fields(Field("Method", null, Closed(controlledVerification.Method, ControlledDocumentPolicy.VerificationMethods)),
                    Field("Result", null, Closed(controlledVerification.Result, ControlledDocumentPolicy.VerificationResults)), Field("Basis", null, null, "ValuesWithheld")));
        if (entry.Entity is ControlledDocumentReceipt controlledReceipt)
            return new(controlledReceipt.VesselId, controlledReceipt.DocumentId, "ControlledDocumentReceipt", null, null, "[]");
        // Append-only link rows carry no revision or xmin: the closed owner binding proves them, like other immutable owner-bound rows.
        if (entry.Entity is ControlledDocumentCertificateLink certificateLink)
            return new(certificateLink.VesselId, certificateLink.DocumentId, "ControlledDocumentLink", null, null, Fields(Field("TargetKind", null, "VesselCertificate"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is ControlledDocumentEvidenceLink evidenceLink)
            return new(evidenceLink.VesselId, evidenceLink.DocumentId, "ControlledDocumentLink", null, null, Fields(Field("TargetKind", null, "ControlEvidence"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is ControlledDocumentCredentialLink credentialLink)
            return new(credentialLink.VesselId, credentialLink.DocumentId, "ControlledDocumentLink", null, null, Fields(Field("TargetKind", null, "Credential"), Field("Binding", null, "OwnerReference")));
        // DEV-040 override decisions: closed action/reason/state codes and exact pinned revisions only. The
        // private rationale, evidence ids and validity instants are never copied into the audit summary.
        if (entry.Entity is ApplicabilityOverride ov) {
            static string OverrideState(object? value) => value is "DRAFT" or "IN_REVIEW" or "ACTIVE" or "REVOKED" or "EXPIRED" or "SUPERSEDED"
                ? (string)value : throw new InvalidOperationException("Invalid applicability override metadata.");
            if (ov.Action is not ("ACCEPT_INTERPRETATION" or "REQUIRE_ADDITIONAL_CONTROL") || !ApplicabilityOverridePolicy.Reasons[ov.Action].Contains(ov.ReasonCode) ||
                ov.Purpose != "COMPLIANCE_REVIEW" || ov.Sequence <= 0 || ov.RuleRevision <= 0)
                throw new InvalidOperationException("Invalid applicability override metadata.");
            long? priorSequence = entry.State == EntityState.Added ? null : (long)entry.Property(nameof(ApplicabilityOverride.Sequence)).OriginalValue!;
            var overrideFields = new List<object> {
                Field("Sequence", priorSequence is { } p ? Number(p) : null, Number(ov.Sequence)),
                Field("OverrideState", entry.State == EntityState.Added ? null : OverrideState(entry.Property(nameof(ApplicabilityOverride.State)).OriginalValue), OverrideState(ov.State)),
                Field("Action", null, ov.Action), Field("ReasonCode", null, ov.ReasonCode),
                Field("RuleRevision", null, Number(ov.RuleRevision)), Field("Rationale", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference") };
            if (ov.ApproverId != null) overrideFields.Add(Field("Approver", null, "Recorded"));
            return new(ov.VesselId, ov.Id, "ApplicabilityOverride", priorSequence, ov.Sequence, Fields([.. overrideFields]));
        }
        if (entry.Entity is ApplicabilityOverrideEvent oe) {
            if (!ApplicabilityOverridePolicy.EventCodes.Contains(oe.EventCode) || oe.Sequence <= 0 ||
                oe.ToState is not ("IN_REVIEW" or "ACTIVE" or "REVOKED") || oe.FromState is not (null or "DRAFT" or "IN_REVIEW" or "ACTIVE"))
                throw new InvalidOperationException("Invalid applicability override metadata.");
            return new(oe.VesselId, oe.OverrideId, "ApplicabilityOverrideEvent", null, oe.Sequence, Fields(Field("EventCode", null, oe.EventCode),
                Field("FromState", null, oe.FromState), Field("ToState", null, oe.ToState), Field("Rationale", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        }
        if (entry.Entity is ComplianceCommandReceipt complianceReceipt) {
            if (complianceReceipt.Operation is not ("ApplicabilityOverridePropose" or "ApplicabilityOverrideDecision" or "ComplianceControlCandidates"))
                throw new InvalidOperationException("Invalid compliance receipt metadata.");
            return new(complianceReceipt.VesselId, complianceReceipt.ResourceId, "ComplianceCommandReceipt", null, null, Fields(Field("Operation", null, complianceReceipt.Operation)));
        }
        Guid? vessel = entry.Entity switch {
            OperationEquipmentBinding e => e.VesselId, EvaluationOwningReference e => e.VesselId,
            EvaluationUpstreamReference e => e.VesselId, MsmdRoleBinding e => e.VesselId,
            TugCapabilityBinding e => e.VesselId,
            TugOfflineEnrollment e => e.VesselId, TugOfflineOutcome e => e.VesselId, TugOfflineLifecycle e => e.VesselId,
            HumanReviewHead e => e.VesselId, HumanReviewEvent e => e.VesselId, HumanReviewReceipt e => e.VesselId,
            ControlEvidenceHead e => e.VesselId, ControlEvidenceRevision e => e.VesselId, ControlEvidenceRequirement e => e.VesselId, ControlEvidenceEdge e => e.VesselId, ControlEvidenceReceipt e => e.VesselId,
            ApplicabilityEvaluation e => e.VesselId, ApplicabilityReceipt r => r.VesselId,
            OfflineEnrollment o => o.VesselId, OfflineOutcome o => o.VesselId, OfflineLifecycle o => o.VesselId,
            OfflineLeaseWindowRecord w => w.VesselId,
            Credential c => c.VesselId, CredentialRevision c => c.VesselId, ImportBatch b => b.VesselId, ImportPreview p => p.VesselId, ImportRowResult r => r.VesselId,
            TugDraftPlan p => p.VesselId, TugDraftPlanRevision p => p.VesselId, TugDraftPlanTug p => p.VesselId,
            TugJob j => j.VesselId, TugJobRevision j => j.VesselId, TugOwner o => o.VesselId, TugAssignment a => a.VesselId,
            MaintenanceObservation o => o.VesselId,
            Asset a => a.VesselId, AssetRevision r => r.VesselId, MaintenancePlan p => p.VesselId,
            MaintenancePlanRevision r => r.VesselId, MaintenanceJob j => j.VesselId, TechnicalOwner o => o.VesselId,
            CrewAssignment c => c.VesselId, CrewAssignmentRevision c => c.VesselId, CrewPosition c => c.VesselId,
            Document d => d.VesselId, DocumentVersion d => d.VesselId,
            FileStage f => f.VesselId, StoredFile f => f.VesselId,
            Vessel v => v.Id, VesselProfile p => p.VesselId, TugProfile p => p.VesselId, VesselIdentityEntry e => e.VesselId,
            RegulatoryDraft d => d.VesselId, RegulatoryDraftRevision r => r.VesselId,
            CommandReceipt r when r.Action is "ProfileSave" or "VesselCreate" or "VesselUpdate" or "VesselStatusChange" or "VesselClassificationChange" or "VesselParticularsChange" or "VesselIdentityRecord" => r.ResourceId,
            _ => parentVessel
        };
        Guid? resource = entry.Entity switch {
            OperationEquipmentBinding e => e.Id, EvaluationOwningReference e => e.EvaluationId,
            EvaluationUpstreamReference e => e.EvaluationId, MsmdRoleBinding e => e.Id,
            TugCapabilityBinding e => e.Id,
            TugOfflineEnrollment e => e.JobId, TugOfflineOutcome e => e.JobId, TugOfflineLifecycle e => e.JobId,
            HumanReviewHead e => e.Id, HumanReviewEvent e => e.Id, HumanReviewReceipt e => e.ResourceId,
            ControlEvidenceHead e => e.Id, ControlEvidenceRevision e => e.Id, ControlEvidenceRequirement e => e.Id, ControlEvidenceEdge e => e.Id, ControlEvidenceReceipt e => e.ResourceId,
            RuleDraft d => d.Id, RuleRevision r => r.Id, ApplicabilityEvaluation e => e.Id,
            EvaluationRule r => r.EvaluationId, ApplicabilityReceipt r => r.ResourceId,
            OfflineEnrollment o => o.AssignmentId, OfflineOutcome o => o.AssignmentId, OfflineLifecycle o => o.AssignmentId,
            OfflineLeaseWindowRecord w => w.EnrollmentId,
            Credential c => c.Id, CredentialRevision c => c.CredentialId, ImportBatch b => b.Id, ImportPreview p => p.BatchId, ImportRowResult r => r.PreviewId,
            TugDraftPlan p => p.JobId, TugDraftPlanRevision p => p.JobId, TugDraftPlanTug p => p.JobId,
            TugJob j => j.Id, TugJobRevision j => j.JobId, TugOwner o => o.Id, TugAssignment a => a.JobId,
            MaintenanceObservation o => o.Id, MaintenanceObservationRevocation r => r.ObservationId,
            Asset a => a.Id, AssetRevision r => r.AssetId, MaintenancePlan p => p.Id,
            MaintenancePlanRevision r => r.PlanId, MaintenanceJob j => j.Id, TechnicalOwner o => o.Id,
            CrewPersonalProfile p => p.PersonId, CrewPersonalProfileRevision p => p.PersonId,
            CrewIdentityRevision r => r.PersonId,
            Person p => p.Id, CrewPosition c => c.Id, CrewAssignment c => c.Id, CrewAssignmentRevision c => c.AssignmentId,
            Document d => d.Id, DocumentVersion d => d.DocumentId,
            FileStage f => f.Id, StoredFile f => f.Id,
            Tenant t => t.Id, Company c => c.Id, Vessel v => v.Id,
            RegisterDraft d => d.Id, RegisterRevision r => r.Id, CommandReceipt r => r.ResourceId,
            _ => vessel
        };
        if (entry.Entity is TugOfflineEnrollment) return new(vessel, resource, "TugOfflineEnrollment", null, null,
            Fields(Field("Binding", entry.State == EntityState.Added ? null : "ServerOwnedContext", "ServerOwnedContext")));
        // DEV-081 lifecycle (60.02 §5): closed state codes and revisions only; the cancel reason is withheld.
        if (entry.Entity is TugJob lifecycleJob && entry.State == EntityState.Modified && entry.Property(nameof(TugJob.Status)).IsModified) {
            var priorRevision = (long)entry.Property(nameof(TugJob.Revision)).OriginalValue!;
            var jobFields = new List<object> { Field("Revision", Number(priorRevision), Number(lifecycleJob.Revision)),
                Field("JobState", Closed((string)entry.Property(nameof(TugJob.Status)).OriginalValue!, Poseidon.Domain.TugJobLifecycle.States),
                    Closed(lifecycleJob.Status, Poseidon.Domain.TugJobLifecycle.States)) };
            if (lifecycleJob.Status == Poseidon.Domain.TugJobLifecycle.Cancelled) jobFields.Add(Field("CancelReason", null, null, "ValuesWithheld"));
            return new(lifecycleJob.VesselId, lifecycleJob.Id, "TugJob", priorRevision, lifecycleJob.Revision, Fields([.. jobFields]));
        }
        if (entry.Entity is TugJobRevision lifecycleRevision && entry.State == EntityState.Added && lifecycleRevision.JobState != Poseidon.Domain.TugJobLifecycle.Draft)
            return new(lifecycleRevision.VesselId, lifecycleRevision.JobId, "TugJobRevision", null, lifecycleRevision.Revision, Fields([
                Field("ContentJson", null, null, "RevisionReference"), Field("JobState", null, Closed(lifecycleRevision.JobState, Poseidon.Domain.TugJobLifecycle.States)),
                Field("Revision", null, Number(lifecycleRevision.Revision)),
                .. (lifecycleRevision.CancelReason == null ? Array.Empty<object>() : [Field("CancelReason", null, null, "ValuesWithheld")])]));
        // S7 WP-B (DEV-083..085): closed state/decision codes, revisions and duty only. Reasons, labels, notes,
        // scope/assessment hashes and receipt keys are withheld; no actor identity is copied into summaries.
        if (entry.Entity is TugAssignmentProposal proposal) {
            var added = entry.State == EntityState.Added;
            var proposalFields = new List<object> { Field("Revision", added ? null : Number((long)entry.Property(nameof(TugAssignmentProposal.Revision)).OriginalValue!), Number(proposal.Revision)),
                Field("AssignmentState", added ? null : Closed((string)entry.Property(nameof(TugAssignmentProposal.State)).OriginalValue!, TugAssignmentWorkflow.States), Closed(proposal.State, TugAssignmentWorkflow.States)),
                Field("MasterAck", added ? null : Closed((string)entry.Property(nameof(TugAssignmentProposal.MasterAck)).OriginalValue!, TugAssignmentWorkflow.Acks), Closed(proposal.MasterAck, TugAssignmentWorkflow.Acks)),
                Field("Role", null, Closed(proposal.Role, TugAssignmentWorkflow.Roles)), Field("ScopeHash", null, null, "ValuesWithheld") };
            if (proposal.State == TugAssignmentWorkflow.Cancelled) proposalFields.Add(Field("CancelReason", null, null, "ValuesWithheld"));
            return new(proposal.VesselId, proposal.Id, "TugAssignmentProposal", added ? null : (long?)entry.Property(nameof(TugAssignmentProposal.Revision)).OriginalValue, proposal.Revision, Fields([.. proposalFields]));
        }
        if (entry.Entity is TugAssignmentResponse response)
            return new(response.VesselId, response.AssignmentId, "TugAssignmentResponse", null, null, Fields(
                Field("Decision", null, Closed(response.Decision, TugAssignmentWorkflow.Decisions)), Field("Duty", null, Closed(response.Duty, "TugMaster", "Master")),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is TowEquipmentItem towItem) {
            var added = entry.State == EntityState.Added;
            return new(towItem.VesselId, towItem.Id, "TowEquipment", added ? null : (long?)entry.Property(nameof(TowEquipmentItem.Revision)).OriginalValue, towItem.Revision, Fields(
                Field("Revision", added ? null : Number((long)entry.Property(nameof(TowEquipmentItem.Revision)).OriginalValue!), Number(towItem.Revision)),
                Field("Kind", null, Closed(towItem.Kind, TowEquipmentPolicy.Recordable)),
                Field("Condition", added ? null : Closed((string)entry.Property(nameof(TowEquipmentItem.Condition)).OriginalValue!, TowEquipmentPolicy.Conditions), Closed(towItem.Condition, TowEquipmentPolicy.Conditions)),
                Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        }
        if (entry.Entity is TowEquipmentRevision towRevision)
            return new(towRevision.VesselId, towRevision.ItemId, "TowEquipmentRevision", null, towRevision.Revision, Fields(
                Field("Revision", null, Number(towRevision.Revision)), Field("ContentJson", null, null, "RevisionReference")));
        if (entry.Entity is TowEquipmentVerification towVerification)
            return new(towVerification.VesselId, towVerification.ItemId, "TowEquipmentVerification", null, towVerification.ItemRevision, Fields(
                Field("Outcome", null, Closed(towVerification.Outcome, TowEquipmentPolicy.Verifications)), Field("Duty", null, Closed(towVerification.Duty, "ChiefEngineer")),
                Field("ItemRevision", null, Number(towVerification.ItemRevision)), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is TugReadinessDecision readinessDecision)
            return new(readinessDecision.VesselId, readinessDecision.AssignmentId, "TugReadinessDecision", null, readinessDecision.AssignmentRevision, Fields(
                Field("Decision", null, Closed(readinessDecision.Decision, TugReadinessDecisionPolicy.Decisions)),
                Field("AssessedState", null, Closed(readinessDecision.AssessedState, TugReadinessEngine.States)),
                Field("Duty", null, Closed(readinessDecision.Duty, "TugMaster", "Master")), Field("AssessmentHash", null, null, "ValuesWithheld"),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is TugReadinessReceipt readinessReceipt)
            return new(readinessReceipt.VesselId, readinessReceipt.ResourceId, "TugReadinessReceipt", null, readinessReceipt.Revision, Fields(
                Field("Action", null, Closed(readinessReceipt.Action, TugReadinessStorage.ReceiptActions)), Field("Binding", null, "CommittedResource")));
        // S9 WP-A DEV-059: closed codes only; the reason, hash and snapshot content are withheld.
        if (entry.Entity is DepartureDecision departureDecision)
            return new(departureDecision.VesselId, departureDecision.Id, "DepartureDecision", null, departureDecision.Sequence, Fields(
                Field("Decision", null, Closed(departureDecision.Decision, DepartureDecisionPolicy.Decisions)),
                Field("AssessedState", null, Closed(departureDecision.AssessedState, DepartureReadinessEngine.States)),
                Field("AssessmentMode", null, Closed(departureDecision.AssessmentMode, DepartureReadinessEngine.Modes)),
                Field("Duty", null, Closed(departureDecision.Duty, DepartureDecisionPolicy.MasterDuty)), Field("Sequence", null, Number(departureDecision.Sequence)),
                Field("AssessmentHash", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is DepartureReceipt departureReceipt)
            return new(departureReceipt.VesselId, departureReceipt.RecordId, "DepartureReceipt", null, departureReceipt.Sequence, Fields(
                Field("Action", null, Closed(departureReceipt.Action, DepartureStorage.ReceiptActions)), Field("Binding", null, "CommittedResource")));
        // S11 WP-C DEV-073/093: closed codes only; notes, source references, editions, issue ids and qualification refs are withheld.
        if (entry.Entity is RegulatoryReviewCampaign reviewCampaign)
            return new(reviewCampaign.VesselId, reviewCampaign.Id, "RegulatoryReviewCampaign", null, null, Fields(
                Field("Scope", null, Closed(reviewCampaign.Scope, RegulatoryReviewPolicy.Scopes)),
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, RegulatoryReviewPolicy.States), Closed(reviewCampaign.State, RegulatoryReviewPolicy.States)),
                Field("ItemCount", null, Number(reviewCampaign.ItemCount)), Field("OpenItemsAtClose", null, reviewCampaign.OpenItemsAtClose is { } open ? Number(open) : null),
                Field("Provenance", null, Closed(reviewCampaign.Provenance, "Recorded", "SyntheticUnverified")),
                Field("PinHash", null, null, "ValuesWithheld"), Field("CloseReason", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference")));
        if (entry.Entity is RegulatoryReviewItem reviewItem)
            return new(reviewItem.VesselId, reviewItem.Id, "RegulatoryReviewItem",
                entry.State == EntityState.Added ? null : (int)entry.Property("VerdictCount").OriginalValue!, reviewItem.VerdictCount, Fields(
                Field("Kind", null, Closed(reviewItem.Kind, RegulatoryReviewPolicy.Kinds)),
                Field("Verdict", entry.State == EntityState.Added ? null : Closed((string)entry.Property("Verdict").OriginalValue!, RegulatoryReviewPolicy.Verdicts), Closed(reviewItem.Verdict, RegulatoryReviewPolicy.Verdicts)),
                Field("SourceAuthority", null, reviewItem.SourceAuthority == null ? null : Closed(reviewItem.SourceAuthority, RegulatoryReviewPolicy.Authorities)),
                Field("OwnerRole", null, Closed(reviewItem.OwnerRole, RegulatoryReviewPolicy.OwnerRoles)),
                Field("Provenance", null, Closed(reviewItem.Provenance, "Recorded", "SyntheticUnverified")),
                Field("SourceReference", null, null, "ValuesWithheld"), Field("TrackedIssueId", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference")));
        if (entry.Entity is RegulatoryReviewVerdict reviewVerdict)
            return new(reviewVerdict.VesselId, reviewVerdict.ItemId, "RegulatoryReviewVerdict", null, reviewVerdict.Sequence, Fields(
                Field("Verdict", null, Closed(reviewVerdict.Verdict, RegulatoryReviewPolicy.Verdicts)),
                Field("SourceAuthority", null, reviewVerdict.SourceAuthority == null ? null : Closed(reviewVerdict.SourceAuthority, RegulatoryReviewPolicy.Authorities)),
                Field("OwnerRole", null, Closed(reviewVerdict.OwnerRole, RegulatoryReviewPolicy.OwnerRoles)),
                Field("QualificationState", null, Closed(reviewVerdict.QualificationState, RegulatoryReviewPolicy.QualificationVerified, "UNVERIFIED")),
                Field("Sequence", null, Number(reviewVerdict.Sequence)), Field("Note", null, null, "ValuesWithheld"), Field("QualificationRef", null, null, "ValuesWithheld"),
                Field("SourceReference", null, null, "ValuesWithheld"), Field("TrackedIssueId", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is RegulatoryReviewReceipt regulatoryReviewReceipt)
            return new(regulatoryReviewReceipt.VesselId, regulatoryReviewReceipt.RecordId, "RegulatoryReviewReceipt", null, null, Fields(
                Field("Action", null, Closed(regulatoryReviewReceipt.Action, RegulatoryReviewStorage.ReceiptActions)), Field("Binding", null, "CommittedResource")));
        if (entry.Entity is TechnicalOwner or TugOwner)
            return new(vessel, resource, "OwnerReference", null, null, Fields(Field("Binding", null, "OwnerReference")));
        if (entry.Entity is CrewPosition)
            return new(vessel, resource, "CrewPosition", null, null, Fields(Field("Binding", null, "PositionReference")));
        if (entry.Entity is MaintenanceJobRevision jobRevision)
            return new(jobRevision.VesselId, jobRevision.JobId, "MaintenanceJobRevision", null, jobRevision.Revision, Fields(Field("Action", null, Closed(jobRevision.Action, MaintenanceJobDetails.Actions)),
                Field("State", null, Closed(jobRevision.State, MaintenanceJobDetails.States)), Field("Content", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is MaintenanceJob)
            return new(vessel, resource, "MaintenanceJob", null, null, Fields(Field("Binding", null, "JobReference")));
        if (entry.Entity is MaintenanceObservation observation && entry.State == EntityState.Added)
            // The immutable row itself is the anchor, with tenant/vessel/asset ownership
            // enforced by its composite FK. SourceRevision is not an aggregate revision.
            // Do not copy declared Value/Source/Unit/PolicyVersion or imply verification.
            return new(observation.VesselId, observation.Id, "MaintenanceObservation", null, null,
                Fields(Field("Kind", null, AuditValuePolicy.Value("Kind", observation.Kind)), Field("Binding", null, "OwnerReference")));
        // MD-04 tenant part catalog: closed status and revision only; code, name, maker, part number, unit, type, notes and reason are withheld.
        if (entry.Entity is PartCatalogItem part)
        {
            long? priorRevision = entry.State == EntityState.Added ? null : (long)entry.Property(nameof(PartCatalogItem.Revision)).OriginalValue!;
            var partFields = new List<object> {
                Field("PartStatus", entry.State == EntityState.Added ? null : Closed((string)entry.Property(nameof(PartCatalogItem.Status)).OriginalValue!, PartCatalogStorage.Statuses),
                    entry.State == EntityState.Deleted ? null : Closed(part.Status, PartCatalogStorage.Statuses)),
                Field("Revision", priorRevision == null ? null : Number(priorRevision.Value), entry.State == EntityState.Deleted ? null : Number(part.Revision)),
                Field("Content", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference") };
            if (part.StatusReason != null || entry.State == EntityState.Modified && entry.Property(nameof(PartCatalogItem.StatusReason)).IsModified)
                partFields.Add(Field("StatusReason", null, null, "ValuesWithheld"));
            // MD-03/MD-04 equipment type link (part save or the DbMigrator backfill): the catalog type id before/after only.
            if (entry.State == EntityState.Added ? part.EquipmentTypeId != null : entry.State == EntityState.Modified && entry.Property(nameof(PartCatalogItem.EquipmentTypeId)).IsModified)
                partFields.Add(Field("EquipmentTypeId", entry.State == EntityState.Added ? null : EquipmentTypeRef(entry.Property(nameof(PartCatalogItem.EquipmentTypeId)).OriginalValue),
                    EquipmentTypeRef(part.EquipmentTypeId)));
            return new(null, part.Id, "PartCatalogItem", priorRevision, entry.State == EntityState.Deleted ? null : part.Revision, Fields([.. partFields]));
        }
        // MD-03 tenant training type catalog: closed status, closed category and revision only; code, name, validity, notes and reason are withheld.
        if (entry.Entity is TrainingType training)
        {
            long? priorRevision = entry.State == EntityState.Added ? null : (long)entry.Property(nameof(TrainingType.Revision)).OriginalValue!;
            var trainingFields = new List<object> {
                Field("TrainingTypeStatus", entry.State == EntityState.Added ? null : Closed((string)entry.Property(nameof(TrainingType.Status)).OriginalValue!, TrainingTypeStorage.Statuses),
                    entry.State == EntityState.Deleted ? null : Closed(training.Status, TrainingTypeStorage.Statuses)),
                Field("TrainingCategory", entry.State == EntityState.Added ? null : Closed((string)entry.Property(nameof(TrainingType.Category)).OriginalValue!, TrainingTypeStorage.Categories),
                    entry.State == EntityState.Deleted ? null : Closed(training.Category, TrainingTypeStorage.Categories)),
                Field("Revision", priorRevision == null ? null : Number(priorRevision.Value), entry.State == EntityState.Deleted ? null : Number(training.Revision)),
                Field("Content", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference") };
            if (training.StatusReason != null || entry.State == EntityState.Modified && entry.Property(nameof(TrainingType.StatusReason)).IsModified)
                trainingFields.Add(Field("StatusReason", null, null, "ValuesWithheld"));
            return new(null, training.Id, "TrainingType", priorRevision, entry.State == EntityState.Deleted ? null : training.Revision, Fields([.. trainingFields]));
        }
        // MD-02 tenant catalogs: closed status/kind and owner ids only; code, name, description and reason texts are withheld.
        if (entry.Entity is FleetGroup or VesselType)
        {
            var definition = (IFleetClassification)entry.Entity;
            string? BeforeStatus() => entry.State == EntityState.Added ? null : Closed((string)entry.Property(nameof(IFleetClassification.Status)).OriginalValue!, FleetClassificationStorage.Statuses);
            var definitionFields = new List<object> {
                Field("DefinitionStatus", BeforeStatus(), entry.State == EntityState.Deleted ? null : Closed(definition.Status, FleetClassificationStorage.Statuses)),
                Field("Code", null, null, "ValuesWithheld"), Field("Name", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference") };
            if (definition is VesselType typed) definitionFields.Add(Field("Kind", null, typed.Kind == VesselKind.Ship ? "Ship" : "Tug"));
            if (definition.StatusReason != null || entry.State == EntityState.Modified && entry.Property(nameof(IFleetClassification.StatusReason)).IsModified)
                definitionFields.Add(Field("StatusReason", null, null, "ValuesWithheld"));
            return new(null, definition.Id, entry.Entity is FleetGroup ? "FleetGroup" : "VesselType", null, null, Fields([.. definitionFields]));
        }
        if (entry.Entity is Vessel classifiedVessel && entry.State == EntityState.Modified &&
            (entry.Property(nameof(Vessel.FleetGroupId)).IsModified || entry.Property(nameof(Vessel.VesselTypeId)).IsModified))
        {
            static string? Id(object? value) => value is Guid id ? id.ToString("D") : null;
            return new(classifiedVessel.Id, classifiedVessel.Id, "Vessel", null, null, Fields(
                Field("FleetGroupId", Id(entry.Property(nameof(Vessel.FleetGroupId)).OriginalValue), Id(classifiedVessel.FleetGroupId)),
                Field("VesselTypeId", Id(entry.Property(nameof(Vessel.VesselTypeId)).OriginalValue), Id(classifiedVessel.VesselTypeId)),
                Field("Binding", "OwnerReference", "OwnerReference")));
        }
        // MD-01 registry particulars: which fields changed, never their values (identifiers and tonnages are withheld).
        if (entry.Entity is Vessel particularVessel && entry.State == EntityState.Modified &&
            VesselParticularFields.Any(name => entry.Property(name).IsModified))
            return new(particularVessel.Id, particularVessel.Id, "Vessel", null, null, Fields([
                .. VesselParticularFields.Where(name => entry.Property(name).IsModified && !Equals(entry.Property(name).OriginalValue, entry.Property(name).CurrentValue)).Select(name => Field(name, null, null, "ValuesWithheld")),
                Field("Binding", "OwnerReference", "OwnerReference")]));
        // MD-03 equipment type catalog: closed status and revision only; code, name, category, description and reason are withheld.
        if (entry.Entity is EquipmentType equipmentType)
        {
            long? priorRevision = entry.State == EntityState.Added ? null : (long)entry.Property(nameof(EquipmentType.Revision)).OriginalValue!;
            var typeFields = new List<object> {
                Field("EquipmentTypeStatus", entry.State == EntityState.Added ? null : Closed((string)entry.Property(nameof(EquipmentType.Status)).OriginalValue!, EquipmentTypeStorage.Statuses),
                    entry.State == EntityState.Deleted ? null : Closed(equipmentType.Status, EquipmentTypeStorage.Statuses)),
                Field("Revision", priorRevision == null ? null : Number(priorRevision.Value), entry.State == EntityState.Deleted ? null : Number(equipmentType.Revision)),
                Field("Content", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference") };
            if (equipmentType.StatusReason != null || entry.State == EntityState.Modified && entry.Property(nameof(EquipmentType.StatusReason)).IsModified)
                typeFields.Add(Field("StatusReason", null, null, "ValuesWithheld"));
            return new(null, equipmentType.Id, "EquipmentType", priorRevision, entry.State == EntityState.Deleted ? null : equipmentType.Revision, Fields([.. typeFields]));
        }
        // MD-03 equipment type link (equipment save or the DbMigrator backfill): the catalog type id before/after and the revision; the
        // equipment texts stay withheld. The lifecycle command never changes the link.
        if (entry.Entity is Asset typedAsset && entry.State is EntityState.Added or EntityState.Modified && !(entry.State == EntityState.Modified && entry.Property(nameof(Asset.Status)).IsModified) &&
            (entry.State == EntityState.Added ? typedAsset.EquipmentTypeId != null : entry.Property(nameof(Asset.EquipmentTypeId)).IsModified))
        {
            long? priorRevision = entry.State == EntityState.Added ? null : (long)entry.Property(nameof(Asset.Revision)).OriginalValue!;
            return new(typedAsset.VesselId, typedAsset.Id, "Asset", priorRevision, typedAsset.Revision, Fields(
                Field("Revision", priorRevision == null ? null : Number(priorRevision.Value), Number(typedAsset.Revision)),
                Field("EquipmentTypeId", entry.State == EntityState.Added ? null : EquipmentTypeRef(entry.Property(nameof(Asset.EquipmentTypeId)).OriginalValue), EquipmentTypeRef(typedAsset.EquipmentTypeId)),
                Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference")));
        }
        // MD-04 equipment lifecycle: the closed state and revision before/after; the reason text is never copied.
        if (entry.Entity is Asset lifecycleAsset && entry.State == EntityState.Modified && entry.Property(nameof(Asset.Status)).IsModified)
        {
            var priorRevision = (long)entry.Property(nameof(Asset.Revision)).OriginalValue!;
            return new(lifecycleAsset.VesselId, lifecycleAsset.Id, "Asset", priorRevision, lifecycleAsset.Revision, Fields(
                Field("Revision", Number(priorRevision), Number(lifecycleAsset.Revision)),
                Field("EquipmentStatus", Closed((string)entry.Property(nameof(Asset.Status)).OriginalValue!, Poseidon.Domain.EquipmentLifecyclePolicy.States),
                    Closed(lifecycleAsset.Status, Poseidon.Domain.EquipmentLifecyclePolicy.States)),
                Field("StatusReason", null, null, "ValuesWithheld"), Field("Binding", "OwnerReference", "OwnerReference")));
        }
        // DEF-GRID-20261215 removal of an unused vessel: the closed status it had and the owner reference; code, name and particulars are withheld.
        if (entry.Entity is Vessel deletedVessel && entry.State == EntityState.Deleted)
            return new(deletedVessel.Id, deletedVessel.Id, "Vessel", null, null, Fields(
                Field("RegistryStatus", Closed((string)entry.Property(nameof(Vessel.Status)).OriginalValue!, Poseidon.Domain.VesselRegistryPolicy.Statuses), null),
                Field("Content", null, null, "ValuesWithheld"), Field("Binding", "OwnerReference", "OwnerReference")));
        // MD-01 registry lifecycle: the closed status before/after only; the reason text is never copied.
        if (entry.Entity is Vessel statusVessel && entry.State == EntityState.Modified && entry.Property(nameof(Vessel.Status)).IsModified)
            return new(statusVessel.Id, statusVessel.Id, "Vessel", null, null, Fields(
                Field("RegistryStatus", Closed((string)entry.Property(nameof(Vessel.Status)).OriginalValue!, Poseidon.Domain.VesselRegistryPolicy.Statuses),
                    Closed(statusVessel.Status, Poseidon.Domain.VesselRegistryPolicy.Statuses)),
                Field("StatusReason", null, null, "ValuesWithheld"), Field("Binding", "OwnerReference", "OwnerReference")));
        if (entry.Entity is Vessel fencedVessel && entry.State == EntityState.Modified &&
            entry.Property(nameof(Vessel.Name)).IsModified && entry.Properties.Count(p => p.IsModified) == 1 &&
            Equals(entry.Property(nameof(Vessel.Name)).OriginalValue, entry.Property(nameof(Vessel.Name)).CurrentValue))
            // Qualified workflows perform a real SQL/xmin fence on an unchanged vessel
            // name. Record the retained owner reference, not a semantic vessel edit or
            // an invented revision/post-save xmin; actual original xmin is audited separately.
            return new(fencedVessel.Id, fencedVessel.Id, "Vessel", null, null,
                Fields(Field("Name", null, null, "ValuesWithheld"), Field("Binding", "OwnerReference", "OwnerReference")));
        if (entry.Entity is Person person)
            return new(vessel, resource, "Person", entry.State == EntityState.Added ? null : (long?)entry.Property("IdentityRevision").OriginalValue,
                person.IdentityRevision, Fields(Field("Binding", entry.State == EntityState.Added ? null : "TenantPersonRecord", "TenantPersonRecord"),
                    Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property("IdentityRevision").OriginalValue!), Number(person.IdentityRevision))));
        if (entry.Entity is ApplicabilityEvaluation)
            return new(vessel, resource, "ApplicabilityEvaluation", null, null, Fields(Field("Outcome", null, "EvaluationRecorded")));
        if (entry.Entity is ImportPreview)
            return new(vessel, resource, "ImportPreview", null, null, Fields(Field("Outcome", null, "PreviewRecorded")));
        if (entry.Entity is ImportRowResult rowResult)
            return new(vessel, resource, "ImportRowResult", null, null,
                Fields(Field("Outcome", null, Closed(rowResult.Outcome, "valid", "rejected"))));
        if (entry.Entity is ImportBatch && entry.State == EntityState.Modified && LegacyImportStorage.IsConversion(entry))
            return new(vessel, resource, "ImportBatch", (long?)entry.Property("Revision").OriginalValue, (long?)entry.Property("Revision").CurrentValue,
                Fields(Field("Binding", "LegacyStorage", "ProtectedStorage")));
        if (entry.Entity is MaintenanceObservationRevocation)
            return new(vessel, resource, "MaintenanceObservationRevocation", null, null,
                Fields(Field("Lifecycle", null, "Revoked")));
        if (entry.Entity is EvaluationRule evaluatedRule)
            return new(vessel, resource, "EvaluationRule", null, evaluatedRule.RuleRevision,
                Fields(Field("RuleId", null, evaluatedRule.RuleId.ToString("D")), Field("RuleRevision", null, Number(evaluatedRule.RuleRevision))));
        if (entry.Entity is EvaluationUpstreamReference upstream)
            return new(vessel, resource, "EvaluationUpstreamReference", null, upstream.RuleRevision,
                Fields(Field("RuleId", null, upstream.RuleId.ToString("D")), Field("RuleRevision", null, Number(upstream.RuleRevision)),
                    Field("UpstreamId", null, upstream.UpstreamId.ToString("D"))));
        if (entry.Entity is TugOfflineLifecycle tl) {
            if (tl.Action is not ("Enrolled" or "KeyEnrolled" or "Renewed" or "Revoked" or "KeyLost" or "CleanupAllowed")) throw new InvalidOperationException("Unsupported tug lifecycle event.");
            return new(vessel, resource, "TugOfflineLifecycle", null, null, Fields(Field("Lifecycle", null, tl.Action)));
        }
        if (entry.Entity is TugOfflineOutcome to) {
            if (to.Result is not ("Committed" or "MaterialConflict")) throw new InvalidOperationException("Unsupported tug replay outcome.");
            return new(vessel, resource, "TugOfflineOutcome", null, to.Revision,
                Fields(Field("Outcome", null, to.Result), Field("ServerVersion", null, Number(to.ServerVersion))));
        }
        if (entry.Entity is OfflineLeaseWindowRecord window) {
            if (!OfflineLeaseWindowStorage.Modules.Contains(window.Module, StringComparer.Ordinal))
                throw new InvalidOperationException("Unsupported offline lease window module.");
            // The window is append-only, server-issued lease context bound to its enrollment
            // (resource = EnrollmentId); the closed Binding records that ownership.
            return new(vessel, resource, "OfflineLeaseWindow", null, null, Fields(Field("LeaseWindow", null, window.Module),
                Field("Provenance", null, window.LegacyDerived ? "LegacyDerived" : "Issued"), Field("Binding", null, "ServerOwnedContext")));
        }
        if (entry.Entity is OfflineLifecycle lifecycle) {
            if (lifecycle.Action is not ("Enrolled" or "KeyEnrolled" or "Renewed" or "Revoked" or "KeyLost" or "CleanupAllowed"))
                throw new InvalidOperationException("Unsupported offline lifecycle event.");
            return new(vessel, resource, "OfflineLifecycle", null, null, JsonSerializer.Serialize(new[] {
                new { field = "Lifecycle", before = (string?)null, after = lifecycle.Action, evidence = "Allowlisted" } }));
        }
        if (entry.Entity is OfflineEnrollment) return new(vessel, resource, "OfflineEnrollment", null, null,
            Fields(Field("Binding", entry.State == EntityState.Added ? null : "ServerOwnedContext", "ServerOwnedContext")));
        if (entry.Entity is OfflineOutcome outcome) {
            if (outcome.Result is not ("Committed" or "MaterialConflict")) throw new InvalidOperationException("Unsupported offline outcome.");
            return new(vessel, resource, "OfflineOutcome", null, outcome.Revision, JsonSerializer.Serialize(new[] {
                new { field = "Outcome", before = (string?)null, after = outcome.Result, evidence = "Allowlisted" } }));
        }
        if (entry.Entity is HumanReviewEvent review) {
            if (review.ReasonCode is not ("REQUEST_REVIEW" or "HUMAN_VERIFIED" or "HUMAN_REJECTED" or "VALIDITY_ELAPSED" or "INPUT_SUPERSEDED" or "HUMAN_DECIDED"))
                throw new InvalidOperationException("Invalid review metadata.");
            return new(vessel, resource, "HumanReview", null, review.Revision, JsonSerializer.Serialize(new[] {
                new { field = "ReasonCode", before = (string?)null, after = review.ReasonCode, evidence = "Allowlisted" },
                new { field = "State", before = (string?)null, after = review.State, evidence = "Allowlisted" }
            }));
        }
        // DEV-028: closed lifecycle codes and revisions only; the private rationale is never copied.
        if (entry.Entity is ControlStateEvent cs) {
            if (cs.ReasonCode is not ("SUBMIT_FOR_REVIEW" or "RETURN_FOR_CORRECTION" or "APPROVE" or "PUBLISH" or "RETIRE" or "CONTENT_REVISED") ||
                cs.FromState is not ("DRAFT" or "IN_REVIEW" or "APPROVED" or "PUBLISHED") || cs.ToState is not ("DRAFT" or "IN_REVIEW" or "APPROVED" or "PUBLISHED" or "RETIRED"))
                throw new InvalidOperationException("Invalid control lifecycle metadata.");
            if (cs.SupersedesRevision != null && (cs.ReasonCode != "PUBLISH" || cs.SupersedesRevision <= 0 || cs.SupersedesRevision >= cs.ControlRevision))
                throw new InvalidOperationException("Invalid control lifecycle metadata.");
            var lifecycleFields = new List<object> { Field("ReasonCode", null, cs.ReasonCode), Field("FromState", null, cs.FromState), Field("ToState", null, cs.ToState),
                Field("ControlRevision", null, Number(cs.ControlRevision)), Field("Binding", null, "OwnerReference") };
            // 62.01 §6: publishing a successor supersedes the previously effective published revision.
            if (cs.SupersedesRevision is { } superseded) lifecycleFields.Add(Field("SupersedesRevision", null, Number(superseded)));
            return new(cs.VesselId, cs.ControlId, "ControlState", null, cs.Revision, Fields([.. lifecycleFields]));
        }
        if (entry.Entity is ControlEvidenceHead { Kind: "Evidence" } taken && entry.State == EntityState.Modified && entry.Property(nameof(ControlEvidenceHead.WithdrawnAt)).IsModified)
            return new(taken.VesselId, taken.Id, "Evidence", taken.Revision, taken.Revision, Fields(Field("State", "Draft", "Withdrawn"), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference")));
        if (entry.Entity is ControlEvidenceHead stateHead && entry.State == EntityState.Modified && entry.Property(nameof(ControlEvidenceHead.ControlState)).IsModified) {
            // A stored NULL is the derived DRAFT of a control that has no lifecycle event yet.
            static string LifecycleState(object? value) => value is null ? "DRAFT" : value is "DRAFT" or "IN_REVIEW" or "APPROVED" or "PUBLISHED" or "RETIRED" ? (string)value : throw new InvalidOperationException("Invalid control lifecycle metadata.");
            static string? Pointer(object? value) => value is long revision ? Number(revision) : null;
            var priorRevision = (long)entry.Property(nameof(ControlEvidenceHead.Revision)).OriginalValue!;
            var headFields = new List<object> { Field("Revision", Number(priorRevision), Number(stateHead.Revision)),
                Field("ControlState", LifecycleState(entry.Property(nameof(ControlEvidenceHead.ControlState)).OriginalValue), LifecycleState(stateHead.ControlState)) };
            if (entry.Property(nameof(ControlEvidenceHead.PublishedRevision)).IsModified)
                headFields.Add(Field("PublishedRevision", Pointer(entry.Property(nameof(ControlEvidenceHead.PublishedRevision)).OriginalValue), Pointer(stateHead.PublishedRevision)));
            return new(stateHead.VesselId, stateHead.Id, "Control", priorRevision, stateHead.Revision, Fields([.. headFields]));
        }
        if (entry.Entity is ControlEvidenceRevision ce) {
            if (ce.Lifecycle is not ("DRAFT" or "SUBMITTED" or "COMPLETED") || ce.ReasonCode is not ("INITIAL_AUTHORING" or "AUTHORING_CORRECTION" or "SYNTHETIC_INCOMPLETE_DRAFT" or "SUBMIT" or "COMPLETE" or "REQUIREMENT_CANDIDATE")) throw new InvalidOperationException("Invalid control/evidence change metadata.");
            return new(vessel, resource, ce.Kind, null, ce.Revision, JsonSerializer.Serialize(new[] {
                new { field = "ReasonCode", before = (string?)null, after = ce.ReasonCode, evidence = "Allowlisted" },
                new { field = "Lifecycle", before = (string?)null, after = ce.Lifecycle, evidence = "Allowlisted" }
            }));
        }
        if (entry.Entity is RuleRevision rule) {
            if (rule.ReasonCode is not ("INITIAL_AUTHORING" or "AUTHORING_CORRECTION" or "REQUEST_REVIEW" or "SYNTHETIC_INCOMPLETE_DRAFT") ||
                rule.Lifecycle != "DRAFT" || rule.ReviewStatus is not ("NOT_REQUESTED" or "BLOCKED_SOURCE_ADMISSION")) throw new InvalidOperationException("Invalid rule change metadata.");
            return new(vessel, resource, "RuleRevision", null, rule.Revision, JsonSerializer.Serialize(new[] {
                new { field = "ReasonCode", before = (string?)null, after = rule.ReasonCode, evidence = "Allowlisted" },
                new { field = "ReviewStatus", before = (string?)null, after = rule.ReviewStatus, evidence = "Allowlisted" }
            }));
        }
        var kind = entry.Entity switch { RuleDraft => "RuleDraft", ApplicabilityEvaluation => "ApplicabilityEvaluation", EvaluationRule => "EvaluationRule", RegisterDraft d => d.Kind, RegisterRevision r => r.Kind, _ => null };
        var revisionProperty = entry.Entity is Person ? "IdentityRevision" : entry.Entity is CommandReceipt ? "RegisterRevision" : "Revision";
        var revision = entry.Metadata.FindProperty(revisionProperty) == null ? null : entry.Property(revisionProperty);
        long? before = revision != null && entry.State != EntityState.Added ? (long?)revision.OriginalValue : null;
        long? after = revision != null && entry.State != EntityState.Deleted ? (long?)revision.CurrentValue : null;
        var fields = new List<object>();
        foreach (var property in entry.Properties.OrderBy(p => p.Metadata.Name, StringComparer.Ordinal))
        {
            var name = property.Metadata.Name;
            // Text values, bodies, fingerprints, receipt keys and personal details are never copied.
            if (!AuditValuePolicy.Includes(name)) continue;
            if (entry.State == EntityState.Modified && !property.IsModified) continue;
            string? Value(object? value) {
                try { return AuditValuePolicy.Value(name, value); }
                catch (InvalidOperationException) {
                    // Fixed model/allowlist metadata only, never the rejected value.
                    throw new InvalidOperationException($"Unsupported audit field type: {entry.Metadata.ClrType.Name}.{name} ({value?.GetType().Name}).");
                }
            }
            fields.Add(new { field = name, before = entry.State == EntityState.Added ? null : Value(property.OriginalValue),
                after = entry.State == EntityState.Deleted ? null : Value(property.CurrentValue),
                evidence = AuditValuePolicy.Evidence(name) });
        }
        return new(vessel, resource, kind, before, after, JsonSerializer.Serialize(fields));
    }

    // DEV-105/DEV-106: closed state/decision codes and revisions only. Hazard, control,
    // reason, suggestion and matrix text is never copied (ValuesWithheld/RevisionReference).
    // v6 tenant configuration and saved reports: closed kinds, codes, states and revisions only. List and field texts, values, report
    // names, designs, shared roles and stored results are never copied.
    private static AuditMetadata? TenantConfigurationProjection(EntityEntry entry)
    {
        long? Before() => entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue;
        string? BeforeState(params string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, allowed);
        return entry.Entity switch
        {
            // UAT4-NOTIFY: closed topic/kind and read state only; recipient, record state, link and key are withheld.
            InboxNotice n => new(n.VesselId, n.Id, "InboxNotice", null, null, Fields(
                Field("Topic", null, Closed(n.Topic, Poseidon.Domain.WorkflowNoticePolicy.Topics)), Field("RecordKind", null, Closed(n.RecordKind, Poseidon.Domain.WorkflowNoticePolicy.Kinds)),
                Field("ReadState", entry.State == EntityState.Added ? null : "Unread", n.ReadAt == null ? "Unread" : "Read"), Field("Recipient", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            // NP-03: closed codes and counts only. Rule text, thresholds, record, due date, person, address and what a person switched off are withheld.
            DueNoticeRule x => new(null, x.Id, "DueNoticeRule", entry.State == EntityState.Added ? null : x.Revision, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", BeforeState(Poseidon.Domain.CompanyRulePolicy.States), Closed(x.State, Poseidon.Domain.CompanyRulePolicy.States)),
                Field("ContentJson", null, null, "RevisionReference"))),
            DueNoticeEmission x => new(x.VesselId, x.Id, "DueNoticeEmission", null, null, Fields(
                Field("Source", null, Closed(x.Source, Poseidon.Domain.DueNoticePolicy.Sources)), Field("Level", null, Closed(x.Level, Poseidon.Domain.DueNoticePolicy.AllLevels)),
                // REST-BACKEND-20261224: a company-rule escalation names its target kind (ROLE / PERSON) only; the rule id and the person are not written.
                Field("Role", entry.State == EntityState.Modified ? Closed((string)entry.Property(nameof(DueNoticeEmission.Role)).OriginalValue!, [.. Poseidon.Domain.DueNoticePolicy.Roles, .. Poseidon.Domain.NotificationEscalationRulePolicy.TargetKinds]) : null,
                    Closed(x.Role, [.. Poseidon.Domain.DueNoticePolicy.Roles, .. Poseidon.Domain.NotificationEscalationRulePolicy.TargetKinds])),
                Field("State", BeforeState(Poseidon.Domain.DueNoticePolicy.EmissionStates), Closed(x.State, Poseidon.Domain.DueNoticePolicy.EmissionStates)),
                Field("RecipientCount", null, Number(x.RecipientCount)), Field("DueDate", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            NoticeDelivery x => new(null, x.Id, "NoticeDelivery", null, null, Fields(
                Field("Channel", null, Closed(x.Channel, Poseidon.Domain.DueNoticePolicy.Channels)),
                Field("State", BeforeState(Poseidon.Domain.NoticeDeliveryPolicy.States), Closed(x.State, Poseidon.Domain.NoticeDeliveryPolicy.States)), Field("Attempts", null, Number(x.Attempts)),
                Field("ErrorCode", null, x.LastErrorCode == null ? null : Closed(x.LastErrorCode, Poseidon.Domain.NoticeDeliveryPolicy.ErrorCodes)),
                Field("Recipient", null, null, "ValuesWithheld"), Field("ProtectedPayload", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            NoticeChannelPreference x => new(null, x.ActorId, "NoticeChannelPreference", Before(), x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("MutedInApp", null, null, "ValuesWithheld"), Field("MutedEmail", null, null, "ValuesWithheld"), Field("MutedPush", null, null, "ValuesWithheld"))),
            // NP-07: closed state, reason and revision only. Endpoint, keys, the device name and the person are never an audit value.
            PushSubscription x => new(null, x.Id, "PushSubscription", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", BeforeState(Poseidon.Domain.WebPushPolicy.States), Closed(x.State, Poseidon.Domain.WebPushPolicy.States)),
                Field("RevokeReason", null, x.RevokeReason == null ? null : Closed(x.RevokeReason, Poseidon.Domain.WebPushPolicy.RevokeReasons)),
                Field("ProtectedSubscription", null, null, "ValuesWithheld"), Field("Label", null, null, "ValuesWithheld"), Field("Person", null, null, "ValuesWithheld"))),
            PushDelivery x => new(null, x.Id, "PushDelivery", null, null, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.WebPushPolicy.Kinds)),
                Field("State", BeforeState(Poseidon.Domain.NoticeDeliveryPolicy.States), Closed(x.State, Poseidon.Domain.NoticeDeliveryPolicy.States)), Field("Attempts", null, Number(x.Attempts)),
                Field("ErrorCode", null, x.LastErrorCode == null ? null : Closed(x.LastErrorCode, Poseidon.Domain.NoticeDeliveryPolicy.ErrorCodes)),
                Field("Recipient", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            // OFF-09: closed state and revision only; the module values and the reasons are a revision reference, never copied.
            OfflinePolicySetting o => new(null, o.Id, "OfflinePolicySetting", entry.State == EntityState.Added ? null : o.Revision, o.Revision, Fields(
                Field("Revision", null, Number(o.Revision)),
                Field("State", BeforeState(Poseidon.Domain.OfflinePolicySettingsPolicy.States), Closed(o.State, Poseidon.Domain.OfflinePolicySettingsPolicy.States)),
                Field("ContentJson", null, null, "RevisionReference"))),
            // UXF-02: the closed switch value only.
            TenantAiSetting s => new(null, s.TenantId, "TenantAiSetting", entry.State == EntityState.Added ? null : (long?)entry.Property(nameof(TenantAiSetting.Revision)).OriginalValue, s.Revision, Fields(
                Field("Revision", entry.State == EntityState.Added ? null : Number((long)entry.Property(nameof(TenantAiSetting.Revision)).OriginalValue!), Number(s.Revision)),
                Field("TranslationEnabled", entry.State == EntityState.Added ? null : (bool)entry.Property(nameof(TenantAiSetting.TranslationEnabled)).OriginalValue! ? "true" : "false",
                    s.TranslationEnabled ? "true" : "false"),
                // QA PR #82: the assistant consent switch (null = product default).
                Field("ChatEnabled", entry.State == EntityState.Added ? null : Switch((bool?)entry.Property(nameof(TenantAiSetting.ChatEnabled)).OriginalValue), Switch(s.ChatEnabled)),
                // RAD-007-S1: the photo reading switch (null = product default, off).
                Field("VisionEnabled", entry.State == EntityState.Added ? null : Switch((bool?)entry.Property(nameof(TenantAiSetting.VisionEnabled)).OriginalValue), Switch(s.VisionEnabled)))),
            TenantDefinition d => new(null, d.Id, "TenantDefinition", entry.State == EntityState.Added ? null : d.Revision, d.Revision, Fields(
                Field("Kind", null, Closed(d.Kind, Poseidon.Domain.TenantDefinitionPolicy.Kinds)), Field("Revision", null, Number(d.Revision)),
                Field("State", BeforeState(Poseidon.Domain.TenantDefinitionPolicy.States), Closed(d.State, Poseidon.Domain.TenantDefinitionPolicy.States)), Field("ContentJson", null, null, "RevisionReference"),
                Field("SelfApproved", null, d.SelfApproved ? "true" : "false"))),
            DynamicFieldValueSet v => new(v.VesselId, v.RecordId, "DynamicFieldValues", Before(), v.Revision, Fields(
                Field("RecordType", null, Closed(v.RecordType, Poseidon.Domain.TenantDefinitionPolicy.RecordTypes)), Field("Revision", Before() is { } b ? Number(b) : null, Number(v.Revision)),
                Field("FieldSetRevision", null, Number(v.FieldSetRevision)), Field("Values", null, null, "ValuesWithheld"))),
            // A use row is never edited, only removed and re-added on a later save: the removal keeps the owner binding as its before value.
            DynamicFieldUse u => new(u.VesselId, u.RecordId, "DynamicFieldUse", null, null, Fields(
                Field("RecordType", null, Closed(u.RecordType, Poseidon.Domain.TenantDefinitionPolicy.RecordTypes)),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            ReportDefinition r => new(null, r.Id, "ReportDefinition", Before(), r.Revision, Fields(
                Field("Revision", Before() is { } b ? Number(b) : null, Number(r.Revision)), Field("State", BeforeState(Poseidon.Domain.ReportDesignPolicy.States), Closed(r.State, Poseidon.Domain.ReportDesignPolicy.States)),
                Field("Design", null, null, "ValuesWithheld"))),
            ReportSchedule r => new(null, r.DefinitionId, "ReportSchedule", Before(), r.Revision, Fields(
                Field("Revision", Before() is { } b ? Number(b) : null, Number(r.Revision)), Field("Cadence", null, Closed(r.Cadence, Poseidon.Domain.ReportDesignPolicy.Cadences)),
                Field("Active", null, r.Active ? "True" : "False"), Field("EmailDelivery", null, r.EmailDelivery ? "True" : "False"),
                // NP-10: a pause by the server (or its end) is audited with its closed reason and the failure count.
                Field("PausedReason", null, r.PausedReason == null ? "None" : Closed(r.PausedReason, Poseidon.Domain.ReportDesignPolicy.PauseReasons)), Field("ConsecutiveFailures", null, Number(r.ConsecutiveFailures)))),
            // NP-10: the e-mail delivery of a run; the closed state and attempt count only. No address is stored, so none is copied.
            ReportRunDelivery d => new(null, d.RunId, "ReportRunDelivery", Before(), d.Revision, Fields(
                Field("Revision", Before() is { } b ? Number(b) : null, Number(d.Revision)), Field("State", BeforeState(Poseidon.Domain.ReportDesignPolicy.DeliveryStates), Closed(d.State, Poseidon.Domain.ReportDesignPolicy.DeliveryStates)),
                Field("Attempts", null, Number(d.Attempts)), Field("Recipient", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            // A stored run is append-only and bound to its definition (the resource); a retention removal keeps that binding as its before side.
            ReportRun r => new(null, r.DefinitionId, "ReportRun", null, null, Fields(
                Field("Trigger", null, Closed(r.Trigger, Poseidon.Domain.ReportDesignPolicy.Triggers)), Field("State", null, Closed(r.State, Poseidon.Domain.ReportDesignPolicy.RunStates)),
                Field("Result", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            TenantBranding t => new(null, t.TenantId, "TenantBranding", Before(), t.Revision, Fields(
                Field("Revision", Before() is { } b ? Number(b) : null, Number(t.Revision)), Field("Palette", null, Closed(t.Palette, Poseidon.Domain.TenantBrandingPolicy.Palettes)),
                Field("Mode", null, Closed(t.Mode, Poseidon.Domain.TenantBrandingPolicy.Modes)), Field("Names", null, null, "ValuesWithheld"))),
            _ => null
        };
    }

    private static AuditMetadata? RiskProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        // NP-12: a purchasing line is saved together with its head, which names the vessel.
        Guid? VesselOf<T>(Guid id) where T : class, IPurchaseHead => entry.Context.ChangeTracker.Entries<T>().SingleOrDefault(e => e.Entity.Id == id)?.Entity.VesselId;
        Guid? FinanceVesselOf<T>(Guid id) where T : class, IFinanceHead => entry.Context.ChangeTracker.Entries<T>().SingleOrDefault(e => e.Entity.Id == id)?.Entity.VesselId;
        Guid? ScaleVesselOf(Guid id) => entry.Context.ChangeTracker.Entries<WageScale>().SingleOrDefault(e => e.Entity.Id == id)?.Entity.VesselId;
        Guid? StatementVesselOf(Guid id) => entry.Context.ChangeTracker.Entries<PayrollStatement>().SingleOrDefault(e => e.Entity.Id == id)?.Entity.VesselId;
        // The tracked permit head saved in the same unit of work; without a revision step there is no lineage to claim.
        (long Before, long After)? PermitRevision(WorkPermitIsolation point)
        {
            var head = entry.Context.ChangeTracker.Entries<WorkPermit>().FirstOrDefault(p => p.State == EntityState.Modified &&
                p.Entity.TenantId == point.TenantId && p.Entity.VesselId == point.VesselId && p.Entity.Id == point.PermitId);
            if (head == null) return null;
            var before = (long)head.Property(nameof(WorkPermit.Revision)).OriginalValue!;
            return head.Entity.Revision > before && before >= 0 ? (before, head.Entity.Revision) : null;
        }
        var states = Poseidon.Domain.RiskPolicy.AssessmentStates; var templates = Poseidon.Domain.RiskPolicy.TemplateStates;
        return entry.Entity switch
        {
            RiskAssessment a => new(a.VesselId, a.Id, "RiskAssessment", Before("Revision"), a.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(a.Revision)),
                Field("State", BeforeState("State", states), Closed(a.State, states)), Field("ContentJson", null, null, "RevisionReference"),
                Field("Binding", null, "OwnerReference"))),
            RiskAssessmentRevision r => new(r.VesselId, r.AssessmentId, "RiskAssessmentRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, states)),
                Field("ReasonCode", null, Closed(r.ReasonCode, "CREATE", "TEMPLATE_COPY", "EDIT", "SUBMIT", "APPROVE", "RETURN", "AMEND", "SYNTHETIC_INCOMPLETE_DRAFT")),
                Field("ContentJson", null, null, "RevisionReference"))),
            RiskAssessmentDecision d => new(d.VesselId, d.AssessmentId, "RiskAssessmentDecision", null, d.ResultRevision, Fields(
                Field("Decision", null, Closed(d.Decision, Poseidon.Domain.RiskPolicy.AssessmentDecisions)), Field("Revision", null, Number(d.ResultRevision)),
                Field("Reason", null, null, "ValuesWithheld"))),
            RiskAssessmentAcknowledgement k => new(k.VesselId, k.AssessmentId, "RiskAssessmentAcknowledgement", null, k.Revision, Fields(
                Field("Choice", null, Closed(k.Choice, Poseidon.Domain.RiskPolicy.AckChoices)), Field("Revision", null, Number(k.Revision)),
                Field("Reason", null, null, "ValuesWithheld"))),
            RiskTemplate t => new(null, t.Id, "RiskTemplate", Before("LatestRevision"), t.LatestRevision, Fields(
                Field("Revision", Before("LatestRevision") is { } r ? Number(r) : null, Number(t.LatestRevision)), Field("Binding", null, "OwnerReference"))),
            RiskTemplateRevision t => new(null, t.TemplateId, "RiskTemplateRevision", entry.State == EntityState.Added ? null : t.Revision, t.Revision, Fields(
                Field("Revision", entry.State == EntityState.Added ? null : Number(t.Revision), Number(t.Revision)),
                Field("Status", BeforeState("Status", templates), Closed(t.Status, templates)), Field("ContentJson", null, null, "RevisionReference"))),
            RiskTemplateDecision d => new(null, d.TemplateId, "RiskTemplateDecision", null, d.Revision, Fields(
                Field("Decision", null, Closed(d.Decision, Poseidon.Domain.RiskPolicy.TemplateDecisions)), Field("Revision", null, Number(d.Revision)),
                Field("Reason", null, null, "ValuesWithheld"))),
            RiskTemplateSuggestion g => new(null, g.Id, "RiskTemplateSuggestion", entry.State == EntityState.Added ? null : g.Revision, g.Revision, Fields(
                Field("Status", BeforeState("Status", Poseidon.Domain.RiskPolicy.SuggestionStates), Closed(g.Status, Poseidon.Domain.RiskPolicy.SuggestionStates)),
                Field("Revision", entry.State == EntityState.Added ? null : Number(g.Revision), Number(g.Revision)), Field("Text", null, null, "ValuesWithheld"))),
            RiskMethod m => new(null, m.Id, "RiskMethod", entry.State == EntityState.Added ? null : m.Revision, m.Revision, Fields(
                Field("Status", BeforeState("Status", Poseidon.Domain.RiskPolicy.MethodStates), Closed(m.Status, Poseidon.Domain.RiskPolicy.MethodStates)),
                Field("Revision", entry.State == EntityState.Added ? null : Number(m.Revision), Number(m.Revision)), Field("ContentJson", null, null, "RevisionReference"))),
            // 50.01 Rev3 §14-15: closed state/decision codes and revisions only; change text, plans and reasons are never copied.
            MocRecord m => new(m.VesselId, m.Id, "MocRecord", Before("Revision"), m.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(m.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.MocPolicy.States), Closed(m.State, Poseidon.Domain.MocPolicy.States)), Field("ContentJson", null, null, "RevisionReference"))),
            MocRevision r => new(r.VesselId, r.MocId, "MocRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, Poseidon.Domain.MocPolicy.States)),
                Field("ReasonCode", null, Closed(r.ReasonCode, Poseidon.Domain.MocPolicy.ReasonCodes)), Field("ContentJson", null, null, "RevisionReference"))),
            MocDecision d => new(d.VesselId, d.MocId, "MocDecision", null, d.SubmittedRevision, Fields(
                Field("ReviewType", null, Closed(d.ReviewType, "TECHNICAL", "SAFETY", "OPERATIONS", "APPROVAL")), Field("Decision", null, Closed(d.Decision, Poseidon.Domain.MocPolicy.ReviewDecisions)),
                Field("Revision", null, Number(d.SubmittedRevision)), Field("Reason", null, null, "ValuesWithheld"))),
            MocVessel v => new(v.LeadVesselId, v.MocId, "MocVessel", null, null, Fields(
                Field("VesselId", entry.State == EntityState.Deleted ? v.VesselId.ToString("D") : null, entry.State == EntityState.Deleted ? null : v.VesselId.ToString("D")), Field("Binding", entry.State == EntityState.Deleted ? "OwnerReference" : null, "OwnerReference"))),
            MocImpactAssessment i => new(i.VesselId, i.MocId, "MocImpactAssessment", null, null, Fields(
                Field("Purpose", null, Closed(i.Purpose, "CHANGE", "ROLLBACK")), Field("State", null, Closed(i.State, "COMPLETE", "INCOMPLETE")), Field("RuleRevision", null, Number(i.RuleRevision)), Field("AnswersJson", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            MocStep p => new(p.VesselId, p.MocId, "MocStep", null, p.Revision, Fields(
                Field("Revision", null, Number(p.Revision)), Field("Action", null, Closed(p.Action, Poseidon.Domain.MocPolicy.Actions)), Field("DetailJson", null, null, "ValuesWithheld"))),
            // PTW (50.01 Rev3 N19-N39): closed codes and revisions only. Job text, places, people, values and reasons are never copied.
            WorkPermit x => new(x.VesselId, x.Id, "WorkPermit", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.PermitToWorkPolicy.States), Closed(x.State, Poseidon.Domain.PermitToWorkPolicy.States)), Field("ContentJson", null, null, "RevisionReference"),
                Field("SimopsReviewHash", null, null, "RevisionReference"))),
            WorkPermitEvent x => new(x.VesselId, x.PermitId, "WorkPermitEvent", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("Action", null, Closed(x.Action, Poseidon.Domain.PermitToWorkPolicy.EventActions)),
                Field("State", null, Closed(x.State, Poseidon.Domain.PermitToWorkPolicy.States)), Field("Reason", null, null, "ValuesWithheld"), Field("ContentJson", null, null, "RevisionReference"))),
            // An isolation point changes only together with its permit head (one permit revision per command), so the row carries that
            // revision lineage: an added point has no before side, a changed point moves the permit from its original to its new revision.
            WorkPermitIsolation x => new(x.VesselId, x.PermitId, "WorkPermitIsolation",
                entry.State == EntityState.Added ? null : PermitRevision(x)?.Before, PermitRevision(x)?.After, Fields(
                Field("State", BeforeState("State", Poseidon.Domain.PermitToWorkPolicy.IsolationStates), Closed(x.State, Poseidon.Domain.PermitToWorkPolicy.IsolationStates)),
                Field("Description", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"),
                Field("Provenance", null, x.CapturedOffline ? "CapturedOfflineUnverified" : "Online"))),
            WorkPermitGasReading x => new(x.VesselId, x.PermitId, "WorkPermitGasReading", null, null, Fields(
                Field("Result", null, Closed(x.Result, Poseidon.Domain.PermitToWorkPolicy.GasResults)), Field("Values", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"),
                Field("Provenance", null, x.CapturedOffline ? "CapturedOfflineUnverified" : "Online"))),
            // SIMOPS review record (50.01 Rev3 paragraphs 176-177, 831-838): closed state/decision codes, revisions and the frozen membership hash
            // only. Coordination text, measures and reasons are never copied.
            SimopsReview x => new(x.VesselId, x.Id, "SimopsReview", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.SimopsReviewPolicy.States), Closed(x.State, Poseidon.Domain.SimopsReviewPolicy.States)),
                Field("Decision", null, x.Decision == null ? null : Closed(x.Decision, Poseidon.Domain.SimopsReviewPolicy.Decisions)),
                Field("ContentJson", null, null, "RevisionReference"), Field("MembershipHash", null, null, "RevisionReference"), Field("DecisionReason", null, null, "ValuesWithheld"),
                Field("Binding", null, "OwnerReference"))),
            SimopsReviewEvent x => new(x.VesselId, x.ReviewId, "SimopsReviewEvent", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("Action", null, Closed(x.Action, Poseidon.Domain.SimopsReviewPolicy.Actions)),
                Field("State", null, Closed(x.State, Poseidon.Domain.SimopsReviewPolicy.States)), Field("Reason", null, null, "ValuesWithheld"),
                Field("ContentJson", null, null, "RevisionReference"))),
            // Company rules: kind, revision and state only; the text stays in the revision itself.
            CompanyRule x => new(null, x.Id, "CompanyRule", entry.State == EntityState.Added ? null : x.Revision, x.Revision, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.CompanyRulePolicy.Kinds)), Field("Revision", null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.CompanyRulePolicy.States), Closed(x.State, Poseidon.Domain.CompanyRulePolicy.States)), Field("ContentJson", null, null, "RevisionReference"),
                Field("SelfApproved", null, x.SelfApproved ? "true" : "false"))),
            // Learning cards: closed codes only. Lesson, reasons and people are never copied, and a snapshot never shows its values here.
            LearningCard x => new(null, x.Id, "LearningCard", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.LearningCardPolicy.States), Closed(x.State, Poseidon.Domain.LearningCardPolicy.States)),
                Field("Lesson", null, null, "ValuesWithheld"))),
            LearningCardStep x => new(null, x.CardId, "LearningCardStep", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("Action", null, Closed(x.Action, Poseidon.Domain.LearningCardPolicy.Actions)), Field("State", null, Closed(x.State, Poseidon.Domain.LearningCardPolicy.States)),
                Field("Result", null, x.Result == null ? null : Closed(x.Result, Poseidon.Domain.LearningCardPolicy.Results)), Field("Reason", null, null, "ValuesWithheld"))),
            SafetyCultureSnapshot x => new(null, x.Id, "SafetyCultureSnapshot", null, null, Fields(
                Field("State", null, Closed(x.State, Poseidon.Domain.SafetyCulturePolicy.States)), Field("RuleRevision", null, Number(x.RuleRevision)), Field("Values", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            // Customer value: closed codes only; numbers, references and notes are never copied.
            // Recorded, reviewed, replaced: three steps at most.
            ValueMeasurement x => new(null, x.Id, "ValueMeasurement", entry.State == EntityState.Added ? null : x.State == Poseidon.Domain.CustomerValuePolicy.Replaced ? 2 : 1, entry.State == EntityState.Added ? 1 : x.State == Poseidon.Domain.CustomerValuePolicy.Replaced ? 3 : 2, Fields(
                Field("Revision", entry.State == EntityState.Added ? null : Number(x.State == Poseidon.Domain.CustomerValuePolicy.Replaced ? 2 : 1), Number(entry.State == EntityState.Added ? 1 : x.State == Poseidon.Domain.CustomerValuePolicy.Replaced ? 3 : 2)), Field("Measure", null, Closed(x.Measure, Poseidon.Domain.CustomerValuePolicy.Measures)),
                Field("Phase", null, Closed(x.Phase, Poseidon.Domain.CustomerValuePolicy.Phases)), Field("State", BeforeState("State", Poseidon.Domain.CustomerValuePolicy.States), Closed(x.State, Poseidon.Domain.CustomerValuePolicy.States)), Field("Value", null, null, "ValuesWithheld"))),
            ManagementReviewStep x => new(null, x.ReviewId, "ManagementReviewStep", null, x.Revision, Fields(
                Field("Target", null, Closed(x.Target, Poseidon.Domain.ManagementReviewPolicy.Targets)), Field("Action", null, Closed(x.Action, Poseidon.Domain.ManagementReviewPolicy.Actions)),
                Field("Outcome", null, x.Outcome == null ? null : Closed(x.Outcome, Poseidon.Domain.ManagementReviewPolicy.Outcomes)), Field("Revision", null, Number(x.Revision)), Field("Evidence", null, null, "ValuesWithheld"))),
            // 63.04: closed codes and revisions only; names, meeting text, minutes, decisions and reasons are never copied.
            ManagementReview m => new(null, m.Id, "ManagementReview", Before("Revision"), m.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(m.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.ManagementReviewPolicy.States), Closed(m.State, Poseidon.Domain.ManagementReviewPolicy.States)), Field("Kind", null, Closed(m.Kind, Poseidon.Domain.ManagementReviewPolicy.Kinds)))),
            ManagementReviewItem i => new(null, i.ReviewId, "ManagementReviewItem", null, i.ItemRevision, Fields(
                Field("Kind", null, Closed(i.Kind, Poseidon.Domain.ManagementReviewPolicy.ItemKinds)), Field("Revision", null, Number(i.ItemRevision)), Field("ContentJson", null, null, "RevisionReference"))),
            ManagementReviewFact f => new(null, f.ReviewId, "ManagementReviewFact", null, null, Fields(
                Field("Kind", null, Closed(f.Kind, Poseidon.Domain.ManagementReviewPolicy.FactKinds)), Field("Text", null, null, "ValuesWithheld"), Field("Person", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            ManagementReviewEvent v => new(null, v.ReviewId, "ManagementReviewEvent", null, v.Revision, Fields(
                Field("Revision", null, Number(v.Revision)), Field("State", null, Closed(v.State, Poseidon.Domain.ManagementReviewPolicy.States)), Field("ReasonCode", null, Closed(v.ReasonCode, Poseidon.Domain.ManagementReviewPolicy.ReasonCodes)))),
            // 17.01 s34: closed codes and revisions only. Title, text, reasons and the owner are never copied.
            RecommendationReview x => new(x.VesselId, x.Id, "RecommendationReview", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.RecommendationPolicy.States), Closed(x.State, Poseidon.Domain.RecommendationPolicy.States)),
                Field("Origin", null, Closed(x.Origin, Poseidon.Domain.RecommendationPolicy.Origins)), Field("Text", null, null, "ValuesWithheld"))),
            RecommendationEvent x => new(x.VesselId, x.ReviewId, "RecommendationEvent", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.RecommendationPolicy.States)), Field("ReasonCode", null, Closed(x.ReasonCode, Poseidon.Domain.RecommendationPolicy.ReasonCodes)), Field("Reason", null, null, "ValuesWithheld"))),
            // 57.01: neither the nominee nor any text of a nomination is copied into the audit list.
            // NP-12: revisions, closed states and kinds only. Names, contacts, quantities, prices, currencies, remarks and reasons are withheld.
            Supplier x => new(null, x.Id, "Supplier", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("Status", BeforeState("Status", Poseidon.Domain.SupplierPolicy.Statuses), Closed(x.Status, Poseidon.Domain.SupplierPolicy.Statuses)), Field("Content", null, null, "ValuesWithheld"))),
            StockLocation x => new(x.VesselId, x.Id, "StockLocation", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("Status", BeforeState("Status", Poseidon.Domain.SupplierPolicy.Statuses), Closed(x.Status, Poseidon.Domain.SupplierPolicy.Statuses)), Field("Content", null, null, "ValuesWithheld"))),
            StockLevel x => new(x.VesselId, x.LocationId, "StockLevel", null, x.Revision, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            StockMovement x => new(x.VesselId, x.Id, "StockMovement", null, null, Fields(Field("Kind", null, Closed(x.Kind, Poseidon.Domain.StockPolicy.MovementKinds)), Field("Sequence", null, Number(x.Sequence)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            CriticalSpareStockLink x => new(x.VesselId, x.SpareId, "CriticalSpareStockLink", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PurchaseRequisition x => new(x.VesselId, x.Id, "PurchaseRequisition", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.PurchasePolicy.RequisitionStates), Closed(x.State, Poseidon.Domain.PurchasePolicy.RequisitionStates)), Field("Content", null, null, "ValuesWithheld"))),
            PurchaseRfq x => new(x.VesselId, x.Id, "PurchaseRfq", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.PurchasePolicy.RfqStates), Closed(x.State, Poseidon.Domain.PurchasePolicy.RfqStates)), Field("Content", null, null, "ValuesWithheld"))),
            PurchaseOrder x => new(x.VesselId, x.Id, "PurchaseOrder", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.PurchasePolicy.OrderStates), Closed(x.State, Poseidon.Domain.PurchasePolicy.OrderStates)), Field("Content", null, null, "ValuesWithheld"))),
            PurchaseRequisitionLine x => new(VesselOf<PurchaseRequisition>(x.RequisitionId), x.RequisitionId, "PurchaseRequisitionLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            PurchaseRfqLine x => new(VesselOf<PurchaseRfq>(x.RfqId), x.RfqId, "PurchaseRfqLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            PurchaseRfqSupplier x => new(VesselOf<PurchaseRfq>(x.RfqId), x.RfqId, "PurchaseRfqSupplier", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PurchaseOrderLine x => new(VesselOf<PurchaseOrder>(x.OrderId), x.OrderId, "PurchaseOrderLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            SupplierQuotation x => new(x.VesselId, x.Id, "SupplierQuotation", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            SupplierQuotationLine x => new(VesselOf<PurchaseRfq>(x.RfqId), x.QuotationId, "SupplierQuotationLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            ExchangeRate x => new(null, x.Id, "ExchangeRate", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PurchaseAward x => new(x.VesselId, x.RfqId, "PurchaseAward", null, null, Fields(Field("Basis", null, Closed(x.Basis, Poseidon.Domain.PurchasePolicy.AwardBases)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            GoodsReceipt x => new(x.VesselId, x.Id, "GoodsReceipt", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            GoodsReceiptLine x => new(VesselOf<PurchaseOrder>(x.OrderId), x.ReceiptId, "GoodsReceiptLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            PurchaseEvent x => new(x.VesselId, x.Id, "PurchaseEvent", null, x.Revision, Fields(Field("Action", null, Closed(x.Action, PurchaseStorage.EventActions)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PurchaseLimitSet x => new(null, x.Id, "PurchaseLimitSet", Before("Revision"), x.Revision, Fields(
                Field("Revision", entry.State == EntityState.Added ? null : Number(x.Revision), Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.CompanyRulePolicy.States), Closed(x.State, Poseidon.Domain.CompanyRulePolicy.States)), Field("Content", null, null, "ValuesWithheld"))),
            // NP-13: revisions, closed states and kinds only. Amounts, currencies, parties, numbers, texts, reasons and token hashes are withheld.
            Budget x => new(x.VesselId, x.Id, "Budget", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasBudget ? Number(wasBudget) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.FinancePolicy.BudgetStates), Closed(x.State, Poseidon.Domain.FinancePolicy.BudgetStates)), Field("Content", null, null, "ValuesWithheld"))),
            Invoice x => new(x.VesselId, x.Id, "Invoice", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasInvoice ? Number(wasInvoice) : null, Number(x.Revision)), Field("Kind", null, Closed(x.Kind, Poseidon.Domain.FinancePolicy.InvoiceKinds)), Field("State", BeforeState("State", Poseidon.Domain.FinancePolicy.InvoiceStates), Closed(x.State, Poseidon.Domain.FinancePolicy.InvoiceStates)), Field("Content", null, null, "ValuesWithheld"))),
            BudgetLine x => new(FinanceVesselOf<Budget>(x.BudgetId), x.BudgetId, "BudgetLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            InvoiceLine x => new(FinanceVesselOf<Invoice>(x.InvoiceId), x.InvoiceId, "InvoiceLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            Payment x => new(x.VesselId, x.Id, "Payment", null, null, Fields(Field("Method", null, Closed(x.Method, Poseidon.Domain.FinancePolicy.PaymentMethods)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            FinanceEvent x => new(x.VesselId, x.Id, "FinanceEvent", null, x.Revision, Fields(Field("Action", null, Closed(x.Action, FinanceStorage.EventActions)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            FinanceSettingSet x => new(null, x.Id, "FinanceSettingSet", Before("Revision"), x.Revision, Fields(
                Field("Revision", entry.State == EntityState.Added ? null : Number(x.Revision), Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.CompanyRulePolicy.States), Closed(x.State, Poseidon.Domain.CompanyRulePolicy.States)), Field("Content", null, null, "ValuesWithheld"))),
            // NP-08: revision, state and scopes (closed codes) only; name, hash, hint and reason are withheld.
            PublicApiKey x => new(null, x.Id, "PublicApiKey", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasKey ? Number(wasKey) : null, Number(x.Revision)), Field("State", entry.State == EntityState.Added ? null : "ACTIVE", x.RevokedAt == null ? "ACTIVE" : "REVOKED"),
                Field("Scopes", null, string.Join(",", System.Text.Json.JsonSerializer.Deserialize<string[]>(x.ScopesJson)!.Select(s => Closed(s, Poseidon.Domain.PublicApiPolicy.Scopes)))), Field("Content", null, null, "ValuesWithheld"))),
            SupplierPortalLink x => new(null, x.Id, "SupplierPortalLink", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasLink ? Number(wasLink) : null, Number(x.Revision)), Field("State", null, x.RevokedAt == null ? "ACTIVE" : "REVOKED"), Field("Content", null, null, "ValuesWithheld"))),
            SupplierPortalSubmission x => new(x.VesselId, x.Id, "SupplierPortalSubmission", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasSubmission ? Number(wasSubmission) : null, Number(x.Revision)), Field("Kind", null, Closed(x.Kind, Poseidon.Domain.FinancePolicy.SubmissionKinds)), Field("State", BeforeState("State", Poseidon.Domain.FinancePolicy.SubmissionStates), Closed(x.State, Poseidon.Domain.FinancePolicy.SubmissionStates)), Field("Content", null, null, "ValuesWithheld"))),
            // NP-14: revisions, closed states and kinds only. Wages, amounts, currencies, persons, payees, texts and reasons are withheld.
            WageScale x => new(x.VesselId, x.Id, "WageScale", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasScale ? Number(wasScale) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.PayrollPolicy.ScaleStates), Closed(x.State, Poseidon.Domain.PayrollPolicy.ScaleStates)), Field("Content", null, null, "ValuesWithheld"))),
            WageScaleLine x => new(ScaleVesselOf(x.ScaleId), x.ScaleId, "WageScaleLine", null, null, Fields(Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            PayrollStatement x => new(x.VesselId, x.Id, "PayrollStatement", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasStatement ? Number(wasStatement) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.PayrollPolicy.StatementStates), Closed(x.State, Poseidon.Domain.PayrollPolicy.StatementStates)), Field("Content", null, null, "ValuesWithheld"))),
            PayrollStatementLine x => new(StatementVesselOf(x.StatementId), x.StatementId, "PayrollStatementLine", null, null, Fields(Field("Kind", null, Closed(x.Kind, Poseidon.Domain.PayrollPolicy.LineKinds)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            ExpenseClaim x => new(x.VesselId, x.Id, "ExpenseClaim", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasClaim ? Number(wasClaim) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.PayrollPolicy.ExpenseStates), Closed(x.State, Poseidon.Domain.PayrollPolicy.ExpenseStates)), Field("Content", null, null, "ValuesWithheld"))),
            Allotment x => new(null, x.Id, "Allotment", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasAllotment ? Number(wasAllotment) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.PayrollPolicy.AllotmentStates), Closed(x.State, Poseidon.Domain.PayrollPolicy.AllotmentStates)), Field("Content", null, null, "ValuesWithheld"))),
            PayrollEvent x => new(x.VesselId, x.Id, "PayrollEvent", null, x.Revision, Fields(Field("Action", null, Closed(x.Action, PayrollStorage.EventActions)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            // Ideas: the text, the reason and the scores are withheld; an anonymous submitter is never named in an audit summary either.
            IdeaRecord x => new(null, x.Id, "IdeaRecord", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } wasIdea ? Number(wasIdea) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.IdeaPolicy.States), Closed(x.State, Poseidon.Domain.IdeaPolicy.States)),
                Field("ContentJson", null, null, "ValuesWithheld"), Field("BenefitJson", null, null, "ValuesWithheld"))),
            IdeaEvent x => new(null, x.IdeaId, "IdeaEvent", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.IdeaPolicy.States)), Field("ReasonCode", null, Closed(x.ReasonCode, Poseidon.Domain.IdeaPolicy.ReasonCodes)), Field("ContentJson", null, null, "ValuesWithheld"))),
            IdeaEvaluation x => new(null, x.IdeaId, "IdeaEvaluation", null, x.Revision, Fields(
                Field("Decision", null, Closed(x.Decision, Poseidon.Domain.IdeaPolicy.Decisions)), Field("Revision", null, Number(x.Revision)), Field("Reason", null, null, "ValuesWithheld"), Field("ScoresJson", null, null, "ValuesWithheld"))),
            RiskPeriodicReview x => new(x.VesselId, x.AssessmentId, "RiskPeriodicReview", null, x.AssessmentRevision, Fields(
                Field("Decision", null, Closed(x.Decision, Poseidon.Domain.RiskReviewPolicy.Decisions)), Field("Revision", null, Number(x.AssessmentRevision)), Field("Reason", null, null, "ValuesWithheld"))),
            RecognitionRecord x => new(null, x.Id, "RecognitionRecord", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.RecognitionPolicy.States), Closed(x.State, Poseidon.Domain.RecognitionPolicy.States)),
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.RecognitionPolicy.Kinds)), Field("ContentJson", null, null, "ValuesWithheld"))),
            RecognitionEvent x => new(null, x.RecordId, "RecognitionEvent", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.RecognitionPolicy.States)), Field("ReasonCode", null, Closed(x.ReasonCode, Poseidon.Domain.RecognitionPolicy.ReasonCodes)), Field("ContentJson", null, null, "ValuesWithheld"))),
            RecognitionDecision x => new(null, x.RecordId, "RecognitionDecision", null, x.Revision, Fields(
                Field("Decision", null, Closed(x.Decision, Poseidon.Domain.RecognitionPolicy.Decisions)), Field("Revision", null, Number(x.Revision)), Field("Reason", null, null, "ValuesWithheld"))),
            // REWARD-INCENTIVE-20261207: closed states, kinds and revisions only; content, reasons, scores, evidence and proof references are withheld.
            RewardDefinition x => new(null, x.Id, "RewardDefinition", Before("Revision"), x.Revision, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.RewardPolicy.DefinitionKinds)), Field("State", BeforeState("State", Poseidon.Domain.RewardPolicy.DefinitionStates), Closed(x.State, Poseidon.Domain.RewardPolicy.DefinitionStates)),
                Field("RevisionNo", null, Number(x.RevisionNo)), Field("ContentJson", null, null, "ValuesWithheld"))),
            RewardProgramSetting x => new(null, x.ProgramId, "RewardProgramSetting", Before("Revision"), x.Revision, Fields(
                Field("Mode", null, Closed(x.Mode, Poseidon.Domain.RewardPolicy.Modes)), Field("PrivacyMode", null, Closed(x.PrivacyMode, Poseidon.Domain.RewardPolicy.PrivacyModes)), Field("Budget", null, null, "ValuesWithheld"))),
            RewardReview x => new(null, x.Id, "RewardReview", Before("Revision"), x.Revision, Fields(
                Field("State", BeforeState("State", Poseidon.Domain.RewardPolicy.ReviewStates), Closed(x.State, Poseidon.Domain.RewardPolicy.ReviewStates)),
                Field("AssignmentState", BeforeState("AssignmentState", Poseidon.Domain.RewardPolicy.AssignmentStates), Closed(x.AssignmentState, Poseidon.Domain.RewardPolicy.AssignmentStates)),
                Field("EvidenceState", null, Closed(x.EvidenceState, Poseidon.Domain.RewardPolicy.EvidenceStates)), Field("Scores", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"))),
            RewardLedgerEntry x => new(null, x.ReviewId, "RewardLedgerEntry", null, 1, Fields(
                Field("EntryType", null, Closed(x.EntryType, Poseidon.Domain.RewardPolicy.EntryTypes)), Field("Points", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            // Budget and stock counters carry no revision of their own (the row version guards them): a reservation, approval or return keeps
            // the closed owner binding (program / catalog revision) as its before value; the amounts and quantities stay withheld.
            RewardBudget x => new(null, x.ProgramId, "RewardBudget", null, 1, Fields(Field("Amounts", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            RewardStock x => new(null, x.CatalogRevisionId, "RewardStock", null, 1, Fields(Field("Quantities", null, null, "ValuesWithheld"),
                Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            RewardAward x => new(null, x.Id, "RewardAward", Before("Revision"), x.Revision, Fields(
                Field("State", BeforeState("State", Poseidon.Domain.RewardPolicy.AwardStates), Closed(x.State, Poseidon.Domain.RewardPolicy.AwardStates)),
                Field("DeliveryState", null, Closed(x.DeliveryState, Poseidon.Domain.RewardPolicy.DeliveryStates)), Field("Value", null, null, "ValuesWithheld"), Field("Proof", null, null, "ValuesWithheld"))),
            RewardAppeal x => new(null, x.Id, "RewardAppeal", Before("Revision"), x.Revision, Fields(
                Field("State", BeforeState("State", Poseidon.Domain.RewardPolicy.AppealStates), Closed(x.State, Poseidon.Domain.RewardPolicy.AppealStates)), Field("Reason", null, null, "ValuesWithheld"))),
            RewardEvent x => new(null, x.SubjectId, "RewardEvent", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("SubjectKind", null, Closed(x.SubjectKind, RewardStorage.SubjectKinds)), Field("Action", null, null, "ValuesWithheld"), Field("Reason", null, null, "ValuesWithheld"))),
            // 54.03: closed codes and revisions only; names, people, conditions, notes and reasons are never copied.
            WorkflowDefinition x => new(null, x.Id, "WorkflowDefinition", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.IntegrationPolicy.States), Closed(x.State, Poseidon.Domain.IntegrationPolicy.States)),
                Field("SubjectType", null, Closed(x.SubjectType, Poseidon.Domain.WorkflowCatalog.DefinableCodes)), Field("VersionNo", null, Number(x.VersionNo)))),
            WorkflowDefinitionRevision x => new(null, x.DefinitionId, "WorkflowDefinitionRevision", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.IntegrationPolicy.States)), Field("ReasonCode", null, Closed(x.ReasonCode, Poseidon.Domain.IntegrationPolicy.ReasonCodes)), Field("ContentJson", null, null, "RevisionReference"))),
            WorkflowDefinitionDecision x => new(null, x.DefinitionId, "WorkflowDefinitionDecision", null, x.Revision, Fields(
                Field("Decision", null, Closed(x.Decision, Poseidon.Domain.IntegrationPolicy.Decisions)), Field("Revision", null, Number(x.Revision)), Field("Reason", null, null, "ValuesWithheld"))),
            WorkflowSetting x => new(null, x.Id, "WorkflowSetting", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.IntegrationPolicy.States), Closed(x.State, Poseidon.Domain.IntegrationPolicy.States)),
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.WorkflowSettingPolicy.Kinds)), Field("VersionNo", null, Number(x.VersionNo)))),
            WorkflowSettingRevision x => new(null, x.SettingId, "WorkflowSettingRevision", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.IntegrationPolicy.States)), Field("ReasonCode", null, Closed(x.ReasonCode, Poseidon.Domain.IntegrationPolicy.ReasonCodes)), Field("ContentJson", null, null, "RevisionReference"))),
            WorkflowSettingDecision x => new(null, x.SettingId, "WorkflowSettingDecision", null, x.Revision, Fields(
                Field("Decision", null, Closed(x.Decision, Poseidon.Domain.IntegrationPolicy.Decisions)), Field("Revision", null, Number(x.Revision)), Field("Reason", null, null, "ValuesWithheld"))),
            WorkflowPublication x => new(null, x.Id, "WorkflowPublication", Before("DefinitionRevision"), x.DefinitionRevision, Fields(
                Field("SubjectType", null, Closed(x.SubjectType, Poseidon.Domain.WorkflowCatalog.DefinableCodes)), Field("VersionNo", null, Number(x.VersionNo)), Field("State", null, x.EndedAt == null ? "PUBLISHED" : "ENDED"), Field("Reason", null, null, "ValuesWithheld"))),
            WorkflowInstance x => new(null, x.Id, "WorkflowInstance", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.WorkflowRuntime.States), Closed(x.State, Poseidon.Domain.WorkflowRuntime.States)),
                Field("SubjectType", null, Closed(x.SubjectType, Poseidon.Domain.WorkflowCatalog.DefinableCodes)), Field("VersionNo", null, Number(x.VersionNo)))),
            // A task has two steps and no revision of its own: 1 open, 2 ended.
            WorkflowTask x => new(null, x.Id, "WorkflowTask", entry.State == EntityState.Added ? null : (string)entry.Property("State").OriginalValue! == Poseidon.Domain.WorkflowRuntime.Open ? 1 : 2, x.State == Poseidon.Domain.WorkflowRuntime.Open ? 1 : 2, Fields(
                Field("State", BeforeState("State", Poseidon.Domain.WorkflowRuntime.TaskStates), Closed(x.State, Poseidon.Domain.WorkflowRuntime.TaskStates)), Field("Outcome", null, x.Outcome == null ? null : Closed(x.Outcome, Poseidon.Domain.WorkflowRuntime.Votes)), Field("DecidedAsDeputy", null, x.DecidedAsDeputy ? "true" : "false"), Field("Reason", null, null, "ValuesWithheld"))),
            WorkflowInstanceEvent x => new(null, x.InstanceId, "WorkflowInstanceEvent", null, x.Revision, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.WorkflowRuntime.EventKinds)), Field("Revision", null, Number(x.Revision)), Field("Reason", null, null, "ValuesWithheld"))),
            // 63.02: closed codes and revisions only; addresses, secret references, field names, notes and reasons are never copied.
            IntegrationDefinition x => new(null, x.Id, "IntegrationDefinition", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.IntegrationPolicy.States), Closed(x.State, Poseidon.Domain.IntegrationPolicy.States)),
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.IntegrationPolicy.Kinds)), Field("VersionNo", null, Number(x.VersionNo)))),
            IntegrationDefinitionRevision x => new(null, x.DefinitionId, "IntegrationDefinitionRevision", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.IntegrationPolicy.States)), Field("ReasonCode", null, Closed(x.ReasonCode, Poseidon.Domain.IntegrationPolicy.ReasonCodes)), Field("ContentJson", null, null, "RevisionReference"))),
            IntegrationDefinitionDecision x => new(null, x.DefinitionId, "IntegrationDefinitionDecision", null, x.Revision, Fields(
                Field("Decision", null, Closed(x.Decision, Poseidon.Domain.IntegrationPolicy.Decisions)), Field("Revision", null, Number(x.Revision)), Field("Reason", null, null, "ValuesWithheld"))),
            // 63.02 s9-14: states and counts only; no source value, staged content, address, reason or person is copied.
            IntegrationActivation x => new(null, x.Id, "IntegrationActivation", Before("ConnectorRevision"), x.ConnectorRevision, Fields(
                Field("State", BeforeState("State", Poseidon.Domain.IntegrationRuntime.ActivationStates), Closed(x.State, Poseidon.Domain.IntegrationRuntime.ActivationStates)),
                Field("Category", null, Closed(x.Category, Poseidon.Domain.IntegrationPolicy.TargetSchemas)), Field("VersionNo", null, Number(x.ConnectorVersionNo)), Field("Reason", null, null, "ValuesWithheld"))),
            IntegrationRun x => new(null, x.Id, "IntegrationRun", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.IntegrationRuntime.RunStates), Closed(x.State, Poseidon.Domain.IntegrationRuntime.RunStates)),
                Field("Trigger", null, Closed(x.Trigger, Poseidon.Domain.IntegrationRuntime.Triggers)), Field("TotalRows", null, Number(x.TotalRows)), Field("MappedRows", null, Number(x.MappedRows)), Field("Binding", null, null, "ValuesWithheld"))),
            IntegrationRunEvent x => new(null, x.RunId, "IntegrationRunEvent", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.IntegrationRuntime.RunStates)), Field("Reason", null, null, "ValuesWithheld"))),
            // UXF-05: closed codes, revision and test outcome only; name, address, secret entry name, events and notes are never copied.
            // CI gate (DeleteIntegrationProfile, AUDIT_BEFORE_AFTER_UNPROVEN): a deleted profile carries its last revision on both sides, like PilotMetricBatch.
            IntegrationProfile x => new(null, x.Id, "IntegrationProfile", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, entry.State == EntityState.Deleted ? null : Number(x.Revision)),
                Field("Status", BeforeState("Status", Poseidon.Domain.IntegrationProfilePolicy.Statuses), entry.State == EntityState.Deleted ? null : Closed(x.Status, Poseidon.Domain.IntegrationProfilePolicy.Statuses)),
                Field("ConnectorType", null, Closed(x.ConnectorType, Poseidon.Domain.IntegrationProfilePolicy.ConnectorTypes)), Field("ErpSystem", null, x.ErpSystem == null ? null : Closed(x.ErpSystem, Poseidon.Domain.ErpMappingTemplates.Codes)), Field("AuthType", null, Closed(x.AuthType, Poseidon.Domain.IntegrationProfilePolicy.AuthTypes)),
                Field("LastTestOutcome", null, x.LastTestOutcome == null ? null : Closed(x.LastTestOutcome, Poseidon.Domain.IntegrationProfilePolicy.TestOk, Poseidon.Domain.IntegrationProfilePolicy.TestFailed)),
                Field("Content", null, null, "ValuesWithheld"))),
            // UXF-10: closed codes, wait minutes, target kind and the in-force flag; name, notes and the target identifiers are never copied.
            // A deleted rule carries its last revision on both sides (as IntegrationProfile).
            NotificationEscalationRule x => new(null, x.Id, "NotificationEscalationRule", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } was ? Number(was) : null, entry.State == EntityState.Deleted ? null : Number(x.Revision)),
                Field("Active", entry.State == EntityState.Added ? null : (bool)entry.Property(nameof(NotificationEscalationRule.Active)).OriginalValue! ? "true" : "false",
                    entry.State == EntityState.Deleted ? null : x.Active ? "true" : "false"),
                Field("SourceKind", BeforeState("SourceKind", Poseidon.Domain.NotificationEscalationRulePolicy.SourceKinds), entry.State == EntityState.Deleted ? null : Closed(x.SourceKind, Poseidon.Domain.NotificationEscalationRulePolicy.SourceKinds)),
                Field("MinSeverity", BeforeState("MinSeverity", Poseidon.Domain.NotificationEscalationRulePolicy.Severities), entry.State == EntityState.Deleted ? null : Closed(x.MinSeverity, Poseidon.Domain.NotificationEscalationRulePolicy.Severities)),
                Field("WaitMinutes", entry.State == EntityState.Added ? null : Number((int)entry.Property(nameof(NotificationEscalationRule.WaitMinutes)).OriginalValue!), entry.State == EntityState.Deleted ? null : Number(x.WaitMinutes)),
                Field("TargetKind", BeforeState("TargetKind", Poseidon.Domain.NotificationEscalationRulePolicy.TargetKinds), entry.State == EntityState.Deleted ? null : Closed(x.TargetKind, Poseidon.Domain.NotificationEscalationRulePolicy.TargetKinds)),
                Field("Content", null, null, "ValuesWithheld"))),
            IntegrationProfileDelivery x => new(null, x.ProfileId, "IntegrationProfileDelivery", null, null, Fields(
                Field("State", BeforeState("State", Poseidon.Domain.IntegrationProfilePolicy.DeliveryStates), Closed(x.State, Poseidon.Domain.IntegrationProfilePolicy.DeliveryStates)),
                Field("EventType", null, Closed(x.EventType, [.. Poseidon.Domain.IntegrationProfilePolicy.Events.Select(e => e.Code)])), Field("Attempts", null, Number(x.Attempts)),
                Field("ErrorCode", null, x.ErrorCode == null ? null : Closed(x.ErrorCode, Poseidon.Domain.IntegrationProfilePolicy.ResultCodes)))),
            RiskCommandReceipt c => new(c.VesselId, c.ResourceId, "RiskCommandReceipt", null, c.Revision, Fields(
                Field("Operation", null, Closed(c.Action, RiskOperations)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }
    // DEV-108/DEV-109: closed kinds/states/decisions and revisions only. Measured values, codes,
    // source references, reasons, requirement references and dates are never copied.
    private static AuditMetadata? PmsProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        var kinds = Poseidon.Domain.PmsMeasurementPolicy.Kinds; var states = Poseidon.Domain.MaintenancePostponementPolicy.States;
        return entry.Entity switch
        {
            MeasurementPoint p => new(p.VesselId, p.Id, "MeasurementPoint", Before("Revision"), p.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(p.Revision)), Field("Kind", null, Closed(p.Kind, kinds)),
                Field("Source", null, Closed(p.Source, Poseidon.Domain.PmsMeasurementPolicy.PointSources)), Field("Definition", null, null, "RevisionReference"),
                Field("Binding", null, "OwnerReference"))),
            MeasurementPointRevision r => new(r.VesselId, r.PointId, "MeasurementPointRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("ContentJson", null, null, "RevisionReference"))),
            MeasurementReading m => new(m.VesselId, m.PointId, "MeasurementReading", null, null, Fields(
                Field("SourceType", null, Closed(m.SourceType, Poseidon.Domain.PmsMeasurementPolicy.ReadingSources)), Field("Value", null, null, "ValuesWithheld"),
                Field("Evidence", null, m.EvidenceFileId == null ? "None" : "Referenced"), Field("Binding", null, "OwnerReference"))),
            ReadinessChange x => new(x.VesselId, x.RecordId, "ReadinessChange", null, x.Sequence, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.ReadinessEasingPolicy.Kinds)), Field("Sequence", null, Number(x.Sequence)), Field("BeforeJson", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            ReadinessConfirmation x => new(x.VesselId, x.RecordId, "ReadinessConfirmation", null, x.Sequence, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.ReadinessEasingPolicy.Kinds)), Field("Sequence", null, Number(x.Sequence)), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            MaintenancePostponement x => new(x.VesselId, x.PlanId, "MaintenancePostponement", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", states), Closed(x.State, states)),
                Field("Criticality", null, Closed(x.Criticality, Poseidon.Domain.EquipmentCriticality.All)),
                Field("PlanRevision", null, Number(x.PlanRevision)), Field("ExtensionDays", null, Number(x.ExtensionDays)),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            // RAD-007-S1: closed state, read status and revision only; the suggested value, unit, confidence, reason and the photo are never copied.
            PhotoReadingDraft x => new(x.VesselId, x.PointId, "PhotoReadingDraft", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.PhotoReadingPolicy.StoredStates), Closed(x.State, Poseidon.Domain.PhotoReadingPolicy.StoredStates)),
                Field("ReadStatus", null, x.ReadStatus == null ? null : Closed(x.ReadStatus, Poseidon.Domain.PhotoReadingPolicy.ReadStatuses)),
                Field("Task", null, Closed(x.Task, Poseidon.Domain.PhotoReadingPolicy.Tasks)), Field("Suggestion", null, null, "ValuesWithheld"),
                Field("Evidence", null, "Referenced"), Field("Reading", null, x.ReadingId == null ? "None" : "Referenced"), Field("Binding", null, "OwnerReference"))),
            // RAD-007-S2: closed state, answer status, kind and revision only; the suggested text, confidence, reason and the photo are never copied.
            PhotoDefectDraft x => new(x.VesselId, x.Id, "PhotoDefectDraft", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.PhotoDefectPolicy.StoredStates), Closed(x.State, Poseidon.Domain.PhotoDefectPolicy.StoredStates)),
                Field("ObservationStatus", null, x.ObservationStatus == null ? null : Closed(x.ObservationStatus, Poseidon.Domain.PhotoDefectPolicy.Statuses)),
                Field("SuggestedKind", null, x.SuggestedKind == null ? null : Closed(x.SuggestedKind, Poseidon.Domain.PhotoDefectPolicy.Kinds)),
                Field("Task", null, Closed(x.Task, Poseidon.Domain.PhotoDefectPolicy.Tasks)), Field("Suggestion", null, null, "ValuesWithheld"),
                Field("Evidence", null, "Referenced"), Field("Defect", null, x.DefectId == null ? "None" : "Referenced"), Field("Binding", null, "OwnerReference"))),
            // RAD-007-S3: closed state, read status, applied plate fields and revision only; plate values, confidence, reason and the photo are never copied.
            PhotoNameplateDraft x => new(x.VesselId, x.Id, "PhotoNameplateDraft", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.PhotoNameplatePolicy.StoredStates), Closed(x.State, Poseidon.Domain.PhotoNameplatePolicy.StoredStates)),
                Field("ReadStatus", null, x.ReadStatus == null ? null : Closed(x.ReadStatus, Poseidon.Domain.PhotoNameplatePolicy.Statuses)),
                Field("AppliedFields", null, x.AppliedFields == null ? null : Poseidon.Domain.PhotoNameplatePolicy.ValidApplied(x.AppliedFields) ? (x.AppliedFields.Length == 0 ? "None" : x.AppliedFields) : "Unrecognized"),
                Field("Task", null, Closed(x.Task, Poseidon.Domain.PhotoNameplatePolicy.Tasks)), Field("Suggestion", null, null, "ValuesWithheld"),
                Field("Evidence", null, "Referenced"), Field("Equipment", null, x.AssetId == null ? "None" : "Referenced"), Field("Binding", null, "OwnerReference"))),
            // RAD-008-S1: closed states, types, origins, rule and revisions only. The class, ROC texts, alarm classes, source, subject, note,
            // reason, action taken and recipient are never copied.
            RemoteOperationProfile x => new(x.VesselId, x.Id, "RemoteOperationProfile", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.RemoteOperationPolicy.ProfileStates), Closed(x.State, Poseidon.Domain.RemoteOperationPolicy.ProfileStates)),
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.RemoteOperationPolicy.ProfileKinds)),
                Field("OpenOn", null, Poseidon.Domain.RemoteOperationPolicy.ValidOpenOn(x.OpenOn) ? (x.OpenOn.Length == 0 ? "None" : x.OpenOn) : "Unrecognized"),
                Field("AlarmClasses", null, x.AlarmClasses.Length == 0 ? "None" : "Listed"), Field("ResponseMinutes", null, Number(x.ResponseMinutes)),
                Field("OpenDelayMinutes", null, Number(x.OpenDelayMinutes)),
                Field("OverdueTarget", null, x.OverdueTargetRoleId == null ? "ActingPeople" : "Role"),
                Field("Declaration", null, null, "ValuesWithheld"), Field("Approval", null, x.ApprovedBy == null ? "None" : "Recorded"), Field("Binding", null, "OwnerReference"))),
            RemoteOperationEvent x => new(x.VesselId, x.Id, "RemoteOperationEvent", null, null, Fields(
                Field("Type", null, Closed(x.Type, Poseidon.Domain.RemoteOperationPolicy.EventTypes)),
                Field("Origin", null, Closed(x.Origin, Poseidon.Domain.RemoteOperationPolicy.Origins)),
                Field("Content", null, null, "ValuesWithheld"), Field("Intervention", null, x.InterventionId == null ? "None" : "Referenced"), Field("Binding", null, "OwnerReference"))),
            InterventionRequest x => new(x.VesselId, x.Id, "InterventionRequest", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.RemoteOperationPolicy.InterventionStates), Closed(x.State, Poseidon.Domain.RemoteOperationPolicy.InterventionStates)),
                Field("Trigger", null, Closed(x.Trigger, Poseidon.Domain.RemoteOperationPolicy.Triggers)),
                Field("OpeningType", null, x.OpeningType == null ? "None" : Closed(x.OpeningType, Poseidon.Domain.RemoteOperationPolicy.EventTypes)),
                Field("Decision", null, null, "ValuesWithheld"), Field("Profile", null, "Referenced"), Field("Binding", null, "OwnerReference"))),
            // RAD-008-S2: closed kind, state and target kind and a count; never a person, a rule name or a role (S3: the rule of a step is only "Referenced").
            RemoteInterventionNotice x => new(x.VesselId, x.Id, "RemoteInterventionNotice", null, null, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.RemoteOperationPolicy.NoticeKinds)),
                Field("State", BeforeState("State", Poseidon.Domain.RemoteOperationPolicy.NoticeStates), Closed(x.State, Poseidon.Domain.RemoteOperationPolicy.NoticeStates)),
                Field("TargetKind", null, x.TargetKind == null ? "None" : Closed(x.TargetKind, Poseidon.Domain.NotificationEscalationRulePolicy.TargetKinds)),
                Field("RecipientCount", null, Number(x.RecipientCount)), Field("Rule", null, x.EscalationRuleId == null ? "None" : "Referenced"),
                Field("Intervention", null, "Referenced"), Field("Binding", null, "OwnerReference"))),
            PmsCommandReceipt c => new(c.VesselId, c.ResourceId, "PmsCommandReceipt", null, c.Revision, Fields(
                Field("Operation", null, Closed(c.Action, PmsStorage.Operations)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }
    // DEV-055 / DEV-103: closed stage, kind, outcome and state codes and revisions only. Assessment,
    // safeguard, action, verification and return-to-service statements, report content, engineer
    // names and reasons are never copied (ValuesWithheld / RevisionReference).
    private static AuditMetadata? TechnicalRecordProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        var stages = Poseidon.Domain.DefectLifecyclePolicy.Stages; var states = Poseidon.Domain.ServiceReportPolicy.States;
        return entry.Entity switch
        {
            DefectLifecycle l => new(l.VesselId, l.DefectId, "DefectLifecycle", Before("Revision"), l.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(l.Revision)),
                Field("Stage", BeforeState("Stage", stages), Closed(l.Stage, stages)), Field("Binding", null, "OwnerReference"))),
            DefectLifecycleRecord r => new(r.VesselId, r.DefectId, "DefectLifecycleRecord", null, r.Sequence, Fields(
                Field("Kind", null, Closed(r.Kind, Poseidon.Domain.DefectLifecyclePolicy.Kinds)), Field("StageAfter", null, Closed(r.StageAfter, stages)),
                Field("Revision", null, Number(r.Sequence)), Field("DefectRevision", null, Number(r.DefectRevision)),
                Field("Outcome", null, r.Outcome == null ? null : Closed(r.Outcome, [.. Poseidon.Domain.DefectLifecyclePolicy.VerifyOutcomes,
                    .. Poseidon.Domain.DefectLifecyclePolicy.EffectivenessOutcomes, Poseidon.Domain.DefectLifecyclePolicy.ClosureOutcome])),
                Field("Text", null, null, "ValuesWithheld"))),
            ServiceReport s => new(s.VesselId, s.Id, "ServiceReport", Before("Revision"), s.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(s.Revision)),
                Field("State", BeforeState("State", states), Closed(s.State, states)), Field("ContentJson", null, null, "RevisionReference"),
                Field("Binding", null, "OwnerReference"))),
            ServiceReportRevision v => new(v.VesselId, v.ReportId, "ServiceReportRevision", null, v.Revision, Fields(
                Field("Revision", null, Number(v.Revision)), Field("State", null, Closed(v.State, states)),
                Field("ReasonCode", null, Closed(v.ReasonCode, Poseidon.Domain.ServiceReportPolicy.ReasonCodes)), Field("ContentJson", null, null, "RevisionReference"))),
            ServiceReportVerification d => new(d.VesselId, d.ReportId, "ServiceReportVerification", null, d.ResultRevision, Fields(
                Field("Decision", null, Closed(d.Decision, Poseidon.Domain.ServiceReportPolicy.Decisions)), Field("Revision", null, Number(d.ResultRevision)),
                Field("Reason", null, null, "ValuesWithheld"))),
            TechnicalRecordReceipt c => new(c.VesselId, c.ResourceId, "TechnicalRecordReceipt", null, c.Revision, Fields(
                Field("Operation", null, Closed(c.Action, TechnicalRecordOperations)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }
    // S9 WP-C DEV-062 / DEV-114: closed state, origin, reason, purpose and basis codes plus revisions
    // only. Transcript, field values, notes, attribution text and content hashes are never copied.
    private static AuditMetadata? S9WpcProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        var states = Poseidon.Domain.VoiceEventDraftPolicy.States;
        return entry.Entity switch
        {
            VoiceEventDraft d => new(d.VesselId, d.Id, "VoiceEventDraft", Before("Revision"), d.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(d.Revision)),
                Field("State", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, states), Closed(d.State, states)),
                Field("TranscriptOrigin", null, Closed(d.TranscriptOrigin, Poseidon.Domain.VoiceEventDraftPolicy.Origins)),
                Field("ExtractorVersion", null, Closed(d.ExtractorVersion, Poseidon.Domain.VoiceEventDraftPolicy.ExtractorVersion)),
                Field("RejectionReason", null, d.RejectionReason == null ? null : Closed(d.RejectionReason, Poseidon.Domain.VoiceEventDraftPolicy.RejectionReasons)),
                Field("Handoff", null, Closed(Poseidon.Domain.VoiceSafetyEventHandoff.State(d.State, d.SafetyEventId), Poseidon.Domain.VoiceSafetyEventHandoff.States)),
                Field("HandoffReason", null, d.HandoffReason == null ? null : Closed(d.HandoffReason, Poseidon.Domain.VoiceSafetyEventHandoff.PendingReasons)),
                Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            VoiceEventDraftRevision v => new(v.VesselId, v.DraftId, "VoiceEventDraftRevision", null, v.Revision, Fields(
                Field("Revision", null, Number(v.Revision)), Field("State", null, Closed(v.State, states)),
                Field("ReasonCode", null, Closed(v.ReasonCode, Poseidon.Domain.VoiceEventDraftPolicy.ReasonCodes)), Field("FieldsJson", null, null, "RevisionReference"))),
            VoiceEventDraftReceipt c => new(c.VesselId, c.ResourceId, "VoiceEventDraftReceipt", null, c.Revision, Fields(
                Field("Operation", null, Closed(c.Action, VoiceEventDraftStorage.Operations)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            ControlledDocumentAcknowledgement a => new(a.VesselId, a.DocumentId, "ControlledDocumentAcknowledgement", null, a.Revision, Fields(
                Field("Revision", null, Number(a.Revision)), Field("Statement", null, Closed(a.Statement, Poseidon.Domain.ControlledDocumentSecurityPolicy.AcknowledgementStatement)),
                Field("ContentSha256", null, null, "ValuesWithheld"))),
            ControlledDocumentAccessRecord x => new(x.VesselId, x.DocumentId, "ControlledDocumentAccess", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("Purpose", null, Closed(x.Purpose, Poseidon.Domain.ControlledDocumentSecurityPolicy.Purposes)),
                Field("Classification", null, Closed(x.Classification, Poseidon.Domain.ControlledDocumentPolicy.Classifications)),
                Field("PolicyBasis", null, Closed(x.PolicyBasis, Poseidon.Domain.ControlledDocumentSecurityPolicy.Bases)), Field("Attribution", null, null, "ValuesWithheld"))),
            _ => null
        };
    }

    // S11 WP-B DEV-072: schema version, event count and a fixed operation only. Event codes, buckets,
    // timestamps, the retention reference and the tenant salt are never copied. A purge (Deleted) row
    // carries the same single revision as its insert, so before/after stay provable.
    private static AuditMetadata? PilotMetricsProjection(EntityEntry entry)
    {
        long? Before() => entry.State == EntityState.Added ? null : 1;
        return entry.Entity switch
        {
            PilotMetricBatch b => new(null, b.Id, "PilotMetricBatch", Before(), 1, Fields(
                Field("SchemaVersion", null, Closed(b.SchemaVersion, Poseidon.Domain.PilotMetricsPolicy.SchemaVersion)),
                Field("EventCount", null, Number(b.EventCount)), Field("Events", null, null, "ValuesWithheld"), Field("Buckets", null, null, "ValuesWithheld"))),
            PilotMetricTenantSalt t => new(null, t.TenantId, "PilotMetricTenantSalt", null, 1, Fields(Field("Salt", null, null, "ValuesWithheld"))),
            PilotMetricReceipt r => new(null, r.BatchId, "PilotMetricReceipt", Before(), 1, Fields(
                Field("Operation", null, "PilotMetricsSubmit"), Field("Accepted", null, Number(r.Accepted)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }

    internal static readonly string[] TechnicalRecordOperations = ["DefectLifecycleStart", "DefectLifecycleAssess", "DefectLifecycleSafeguard", "DefectLifecycleLift",
        "DefectLifecycleAction", "DefectLifecycleVerify", "DefectLifecycleEffectiveness", "DefectLifecycleClose",
        "ServiceReportCreate", "ServiceReportUpdate", "ServiceReportSubmit", "ServiceReportVerify", "ServiceReportAmend", "MaintenanceJobContentSave", "MaintenanceJobDecision"];

    // S8 WP-D (DEV-087/088): closed state/decision/choice codes, revisions and duty only. Plan/briefing content,
    // limits, channels, hazards, barriers, reasons and hashes are withheld; no actor identity is copied.
    private static AuditMetadata? TowageProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        var plan = Poseidon.Domain.TowagePlanPolicy.States; var briefing = Poseidon.Domain.TowageBriefingPolicy.States;
        return entry.Entity switch
        {
            TowagePlan p => new(p.VesselId, p.Id, "TowagePlan", Before("Revision"), p.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(p.Revision)),
                Field("State", BeforeState("State", plan), Closed(p.State, plan)), Field("ContentJson", null, null, "RevisionReference"),
                Field("Binding", null, "OwnerReference"))),
            TowagePlanRevision r => new(r.VesselId, r.PlanId, "TowagePlanRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, plan)),
                Field("ReasonCode", null, Closed(r.ReasonCode, TowageStorage.PlanReasons)), Field("ContentJson", null, null, "RevisionReference"))),
            TowagePlanDecision d => new(d.VesselId, d.PlanId, "TowagePlanDecision", null, d.ResultRevision, Fields(
                Field("Decision", null, Closed(d.Decision, Poseidon.Domain.TowagePlanPolicy.Decisions)), Field("Revision", null, Number(d.ResultRevision)),
                Field("Duty", null, Closed(d.Duty, "TugMaster", "Master")), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            TowageBriefing b => new(b.VesselId, b.Id, "TowageBriefing", Before("Revision"), b.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(b.Revision)),
                Field("State", BeforeState("State", briefing), Closed(b.State, briefing)), Field("ContentJson", null, null, "RevisionReference"),
                Field("Binding", null, "OwnerReference"))),
            TowageBriefingRevision r => new(r.VesselId, r.BriefingId, "TowageBriefingRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, briefing)),
                Field("ReasonCode", null, Closed(r.ReasonCode, TowageStorage.BriefingReasons)), Field("ContentJson", null, null, "RevisionReference"))),
            TowageBriefingAcknowledgement k => new(k.VesselId, k.BriefingId, "TowageBriefingAcknowledgement", null, k.Revision, Fields(
                Field("Choice", null, Closed(k.Choice, Poseidon.Domain.TowageBriefingPolicy.AckChoices)), Field("Revision", null, Number(k.Revision)),
                Field("Reason", null, null, "ValuesWithheld"))),
            TowageReceipt c => new(c.VesselId, c.ResourceId, "TowageReceipt", null, c.Revision, Fields(
                Field("Action", null, Closed(c.Action, TowageStorage.ReceiptActions)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }
    // S9 WP-B (DEV-060/061): closed state/decision/outcome codes and revisions only. Narrative, summary, location,
    // reasons, message bodies, factor/root-cause/barrier text, follow-up handles/hashes and the vault reporter binding
    // are never copied; no actor identity is copied into the summary.
    private static AuditMetadata? SafetyEventProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        var states = Poseidon.Domain.SafetyEventPolicy.States; var investigation = Poseidon.Domain.SafetyEventPolicy.InvestigationStates;
        string[] outcomes = [.. Poseidon.Domain.SafetyEventPolicy.VerifyOutcomes, .. Poseidon.Domain.SafetyEventPolicy.EffectivenessOutcomes];
        return entry.Entity switch
        {
            SafetyEvent e => new(e.VesselId, e.Id, "SafetyEvent", Before("Revision"), e.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(e.Revision)),
                Field("State", BeforeState("State", states), Closed(e.State, states)),
                Field("ReportingMode", null, Closed(e.ReportingMode, Poseidon.Domain.SafetyEventPolicy.ReportingModes)),
                Field("ContentJson", null, null, "RevisionReference"), Field("Binding", null, "OwnerReference"))),
            SafetyEventRevision r => new(r.VesselId, r.EventId, "SafetyEventRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, states)),
                Field("ReasonCode", null, Closed(r.ReasonCode, SafetyEventStorage.EventReasons)), Field("ContentJson", null, null, "RevisionReference"))),
            SafetyEventIdentity i => new(i.VesselId, i.Id, "SafetyEventIdentity", null, null, Fields(
                Field("Binding", entry.State == EntityState.Added ? null : "ProtectedStorage", "ProtectedStorage"),
                Field("ContactPreference", null, Closed(i.ContactPreference, "NONE", "IN_APP_FOLLOW_UP")), Field("Identity", null, null, "ValuesWithheld"))),
            SafetyEventIdentityAccess x => new(x.VesselId, x.Id, "SafetyEventIdentityAccess", null, x.EventRevision, Fields(
                Field("Purpose", null, Closed(x.Purpose, Poseidon.Domain.SafetyEventPolicy.IdentityPurposes)), Field("Revision", null, Number(x.EventRevision)),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "ProtectedStorage"))),
            // A reporter follow-up message is audited against its own id, never the event id.
            SafetyEventMessage m => new(m.VesselId, m.AuthorKind == "REPORTER" ? m.Id : m.EventId, "SafetyEventMessage", null, m.EventRevision, Fields(
                Field("Visibility", null, Closed(m.Visibility, Poseidon.Domain.SafetyEventPolicy.MessageVisibilities)),
                Field("AuthorKind", null, Closed(m.AuthorKind, "TEAM", "REPORTER")), Field("Body", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            SafetyEventTriage t => new(t.VesselId, t.EventId, "SafetyEventTriage", null, t.ResultRevision, Fields(
                Field("Decision", null, Closed(t.Decision, Poseidon.Domain.SafetyEventPolicy.TriageDecisions)), Field("Revision", null, Number(t.ResultRevision)),
                Field("Severity", null, t.Severity == null ? null : Closed(t.Severity, Poseidon.Domain.SafetyEventPolicy.Severities)),
                Field("Reason", null, null, "ValuesWithheld"))),
            SafetyInvestigation v => new(v.VesselId, v.EventId, "SafetyInvestigation", Before("Revision"), v.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(v.Revision)),
                Field("State", BeforeState("State", investigation), Closed(v.State, investigation)), Field("ContentJson", null, null, "RevisionReference"),
                Field("Binding", null, "OwnerReference"))),
            SafetyInvestigationRevision r => new(r.VesselId, r.EventId, "SafetyInvestigationRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, investigation)),
                Field("ReasonCode", null, Closed(r.ReasonCode, SafetyEventStorage.InvestigationReasons)), Field("ContentJson", null, null, "RevisionReference"))),
            SafetyInvestigationDecision d => new(d.VesselId, d.EventId, "SafetyInvestigationDecision", null, d.Revision, Fields(
                Field("Decision", null, Closed(d.Decision, Poseidon.Domain.SafetyEventPolicy.ReviewDecisions)), Field("Revision", null, Number(d.Revision)),
                Field("Reason", null, null, "ValuesWithheld"))),
            SafetyAction a => new(a.VesselId, a.Id, "SafetyAction", Before("Revision"), a.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(a.Revision)),
                Field("ActionState", BeforeState("State", Poseidon.Domain.SafetyEventPolicy.ActionStates), Closed(a.State, Poseidon.Domain.SafetyEventPolicy.ActionStates)),
                Field("Effectiveness", BeforeState("Effectiveness", Poseidon.Domain.SafetyEventPolicy.EffectivenessStates), Closed(a.Effectiveness, Poseidon.Domain.SafetyEventPolicy.EffectivenessStates)),
                Field("Kind", null, Closed(a.Kind, Poseidon.Domain.SafetyEventPolicy.ActionKinds)), Field("Definition", null, null, "ValuesWithheld"),
                Field("Binding", null, "OwnerReference"))),
            SafetyActionStep s => new(s.VesselId, s.ActionId, "SafetyActionStep", null, s.ActionRevision, Fields(
                Field("Step", null, Closed(s.Kind, Poseidon.Domain.SafetyEventPolicy.StepKinds)), Field("Revision", null, Number(s.ActionRevision)),
                Field("StepOutcome", null, s.Outcome == null ? null : Closed(s.Outcome, outcomes)), Field("Text", null, null, "ValuesWithheld"))),
            // Only closed kinds, states, actions and revisions. Duties, findings, notes and reasons stay in the record.
            SafetyRecord r => new(r.VesselId, r.Id, "SafetyRecord", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, r.Revision, Fields(
                Field("Kind", null, Closed(r.Kind, Poseidon.Domain.SafetyRecordPolicy.Kinds)), Field("Revision", null, Number(r.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.SafetyRecordPolicy.States), Closed(r.State, Poseidon.Domain.SafetyRecordPolicy.States)), Field("ContentJson", null, null, "RevisionReference"))),
            SafetyRecordRevision r => new(r.VesselId, r.RecordId, "SafetyRecordRevision", null, r.Revision, Fields(
                Field("Action", null, Closed(r.Action, Poseidon.Domain.SafetyRecordPolicy.Actions)), Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, Poseidon.Domain.SafetyRecordPolicy.States)),
                Field("Reason", null, null, "ValuesWithheld"), Field("ContentJson", null, null, "RevisionReference"))),
            // NP-06: closed states and revisions only. Certificate fields, the requested correction, notes and reasons are never an audit value.
            CrewCredentialDraft d => new(null, d.Id, "CrewCredentialDraft", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, d.Revision, Fields(
                Field("Revision", null, Number(d.Revision)), Field("State", BeforeState("State", Poseidon.Domain.CrewSelfServicePolicy.DraftStates), Closed(d.State, Poseidon.Domain.CrewSelfServicePolicy.DraftStates)), Field("Personal", null, null, "ValuesWithheld"))),
            CrewCredentialDraftFile f => new(null, f.Id, "CrewCredentialDraftFile", null, null, Fields(
                Field("State", BeforeState("State", ["Pending", "Receiving", "CleanTransport", "Abandoned"]), Closed(f.State, ["Pending", "Receiving", "CleanTransport", "Abandoned"])), Field("DraftId", null, f.DraftId.ToString("D")))),
            CrewCorrectionRequest q => new(null, q.Id, "CrewCorrectionRequest", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, q.Revision, Fields(
                Field("Revision", null, Number(q.Revision)), Field("Field", null, Closed(q.Field, Poseidon.Domain.CrewSelfServicePolicy.CorrectionFields)),
                Field("State", BeforeState("State", Poseidon.Domain.CrewSelfServicePolicy.RequestStates), Closed(q.State, Poseidon.Domain.CrewSelfServicePolicy.RequestStates)), Field("Personal", null, null, "ValuesWithheld"))),
            RiskStarterCopy c => new(null, c.TargetId, "RiskStarterCopy", null, null, Fields(
                Field("Starter", null, Closed(c.StarterCode, [.. Poseidon.Domain.RiskStarterCatalog.All.Select(x => x.Code)])), Field("TargetKind", null, Closed(c.TargetKind, Poseidon.Domain.RiskStarterCatalog.Method, Poseidon.Domain.RiskStarterCatalog.Template)), Field("Binding", null, "OwnerReference"))),
            // NP-02 weather records: closed kinds, states, actions and revisions; source, place, values, notes and reasons stay in the record.
            TugWeatherRecord r => new(r.VesselId, r.Id, "TugWeatherRecord", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, r.Revision, Fields(
                Field("Kind", null, Closed(r.Kind, Poseidon.Domain.TugWeatherPolicy.Kinds)), Field("Revision", null, Number(r.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.TugWeatherPolicy.States), Closed(r.State, Poseidon.Domain.TugWeatherPolicy.States)), Field("Content", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            TugWeatherRevision r => new(r.VesselId, r.RecordId, "TugWeatherRevision", null, r.Revision, Fields(
                Field("Action", null, Closed(r.Action, Poseidon.Domain.TugWeatherPolicy.Actions)), Field("RemovesAdverse", null, r.RemovesAdverse ? "true" : "false"), Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, Poseidon.Domain.TugWeatherPolicy.States)),
                Field("Reason", null, null, "ValuesWithheld"), Field("Content", null, null, "ValuesWithheld"))),
            // NP-11 B: closed states and revisions only. A rating, a remark, a comment, a reason and the appraised person are never an audit value.
            AppraisalTemplate t => new(null, t.Id, "AppraisalTemplate", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, t.Revision, Fields(
                Field("Revision", null, Number(t.Revision)), Field("VersionNo", null, Number(t.VersionNo)), Field("State", BeforeState("State", Poseidon.Domain.CrewAppraisalPolicy.TemplateStates), Closed(t.State, Poseidon.Domain.CrewAppraisalPolicy.TemplateStates)), Field("ContentJson", null, null, "RevisionReference"))),
            AppraisalTemplateRevision t => new(null, t.TemplateId, "AppraisalTemplateRevision", null, t.Revision, Fields(
                Field("Action", null, Closed(t.Action, Poseidon.Domain.CrewAppraisalPolicy.TemplateActions)), Field("Revision", null, Number(t.Revision)), Field("State", null, Closed(t.State, Poseidon.Domain.CrewAppraisalPolicy.TemplateStates)), Field("Reason", null, null, "ValuesWithheld"), Field("ContentJson", null, null, "RevisionReference"))),
            CrewAppraisal r => new(r.VesselId, r.Id, "CrewAppraisal", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", BeforeState("State", Poseidon.Domain.CrewAppraisalPolicy.States), Closed(r.State, Poseidon.Domain.CrewAppraisalPolicy.States)), Field("Personal", null, null, "ValuesWithheld"))),
            CrewAppraisalRevision r => new(r.VesselId, r.AppraisalId, "CrewAppraisalRevision", null, r.Revision, Fields(
                Field("Action", null, Closed(r.Action, Poseidon.Domain.CrewAppraisalPolicy.Actions)), Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, Poseidon.Domain.CrewAppraisalPolicy.States)), Field("Personal", null, null, "ValuesWithheld"))),
            CrewAppraisalTraining r => new(r.VesselId, r.AppraisalId, "CrewAppraisalTraining", null, null, Fields(Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"), Field("Plan", null, null, "ValuesWithheld"))),
            // NP-05: closed states, kinds and revisions only. Factor values, fuel quantities and reasons stay in the records.
            EmissionFactorSet x => new(null, x.Id, "EmissionFactorSet", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, x.Revision, Fields(
                Field("Kind", null, Closed(x.Kind, Poseidon.Domain.EmissionFactorPolicy.Kinds)), Field("Number", null, Number(x.Number)), Field("Revision", null, Number(x.Revision)),
                Field("State", BeforeState("State", Poseidon.Domain.EmissionFactorPolicy.States), Closed(x.State, Poseidon.Domain.EmissionFactorPolicy.States)), Field("ContentJson", null, null, "RevisionReference"))),
            EmissionFactorSetRevision x => new(null, x.SetId, "EmissionFactorSetRevision", null, x.Revision, Fields(
                Field("Action", null, Closed(x.Action, EmissionStorage.SetActions)), Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.EmissionFactorPolicy.States)),
                Field("Reason", null, null, "ValuesWithheld"), Field("ContentJson", null, null, "RevisionReference"))),
            EmissionReport x => new(x.VesselId, x.Id, "EmissionReport", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("State", BeforeState("State", Poseidon.Domain.EmissionReportPolicy.States), Closed(x.State, Poseidon.Domain.EmissionReportPolicy.States)),
                Field("ContentJson", null, null, "RevisionReference"))),
            EmissionReportRevision x => new(x.VesselId, x.ReportId, "EmissionReportRevision", null, x.Revision, Fields(
                Field("Action", null, Closed(x.Action, Poseidon.Domain.EmissionReportPolicy.Actions)), Field("Revision", null, Number(x.Revision)), Field("State", null, Closed(x.State, Poseidon.Domain.EmissionReportPolicy.States)),
                Field("Reason", null, null, "ValuesWithheld"), Field("ContentJson", null, null, "RevisionReference"))),
            // NP-11: closed states, steps, editions and revisions only. The words of the Master and every reason stay in the review.
            SmsReview r => new(r.VesselId, r.Id, "SmsReview", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("Edition", null, Number(r.Edition)), Field("State", BeforeState("State", Poseidon.Domain.SmsReviewPolicy.States), Closed(r.State, Poseidon.Domain.SmsReviewPolicy.States)),
                Field("ContentJson", null, null, "RevisionReference"))),
            SmsReviewRevision r => new(r.VesselId, r.ReviewId, "SmsReviewRevision", null, r.Revision, Fields(
                Field("Action", null, Closed(r.Action, Poseidon.Domain.SmsReviewPolicy.Actions)), Field("Revision", null, Number(r.Revision)), Field("Edition", null, Number(r.Edition)), Field("State", null, Closed(r.State, Poseidon.Domain.SmsReviewPolicy.States)),
                Field("Reason", null, null, "ValuesWithheld"), Field("ContentJson", null, null, "RevisionReference"))),
            SmsReviewAction r => new(r.VesselId, r.Id, "SmsReviewAction", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", BeforeState("State", Poseidon.Domain.SmsReviewPolicy.ActionStates), Closed(r.State, Poseidon.Domain.SmsReviewPolicy.ActionStates)), Field("Binding", null, "OwnerReference"))),
            SmsReviewActionStep s => new(s.VesselId, s.ActionId, "SmsReviewActionStep", null, s.Revision, Fields(
                Field("Action", null, Closed(s.Action, Poseidon.Domain.SmsReviewPolicy.ActionSteps)), Field("Revision", null, Number(s.Revision)), Field("State", null, Closed(s.State, Poseidon.Domain.SmsReviewPolicy.ActionStates)), Field("Reason", null, null, "ValuesWithheld"))),
            // A report file is audited against its own id, never the event id.
            SafetyEventFile f => new(f.VesselId, f.Purpose == SafetyEventFile.Report ? f.Id : f.EventId, "SafetyEventFile", null, null, Fields(
                Field("State", BeforeState("State", SafetyEventFile.States), Closed(f.State, SafetyEventFile.States)), Field("Purpose", null, Closed(f.Purpose, SafetyEventFile.Purposes)),
                Field("Caption", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            SafetyEventReceipt c => new(c.VesselId, c.ResourceId, "SafetyEventReceipt", null, c.Revision, Fields(
                Field("Action", null, Closed(c.Action, SafetyEventStorage.ReceiptActions)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            SafetyEventOfflineEnrollment o => new(o.VesselId, o.Id, "SafetyEventOfflineEnrollment", null, null,
                Fields(Field("Binding", entry.State == EntityState.Added ? null : "OwnerReference", "OwnerReference"))),
            SafetyEventOfflineLifecycle l => new(l.VesselId, l.EnrollmentId, "SafetyEventOfflineLifecycle", null, null,
                Fields(Field("Binding", null, "OwnerReference"), Field("Lifecycle", null, Closed(l.Action, SafetyEventStorage.LifecycleActions)))),
            SafetyEventOfflineOutcome o => new(o.VesselId, o.EventId, "SafetyEventOfflineOutcome", null, o.Revision,
                Fields(Field("Binding", null, "OwnerReference"), Field("Outcome", null, Closed(o.Result, "Committed")))),
            _ => null
        };
    }

    // S9 WP-D (DEV-089/090/111): closed state/kind/decision codes and revisions only. Ledger payloads (loads,
    // weather, positions, evidence references), log content, meter values, scope items, reasons and verification
    // texts are withheld; no actor identity is copied into the summary.
    // S11 WP-D DEV-074/094/075: closed codes only; rationale, notes, titles, statements, references, pseudonyms and
    // build identities are withheld.
    // Pilot program kit (DEV-076/077/078/079/095/096/121): closed codes, sequences and record-type references only;
    // names, notes, summaries, titles, rationales, evidence references, methods, pseudonyms and values are withheld.
    private static AuditMetadata? PilotProgramProjection(EntityEntry entry)
    {
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        static string Flag(bool value) => value ? "True" : "False";
        var items = PilotProgramCatalog.Items.Select(i => i.Code).ToArray();
        long IssueStep(string state) => state switch { PilotIssuePolicy.Triaged => 2, PilotIssuePolicy.Resolved => 3, _ => 1 };
        return entry.Entity switch
        {
            PilotProgram p => new(null, p.Id, "PilotProgram", null, 1, Fields(
                Field("CatalogVersion", null, Closed(p.CatalogVersion, PilotProgramCatalog.Version)), Field("HasTug", null, Flag(p.TugVesselId != null)),
                Field("Provenance", null, Closed(p.Provenance, PilotProgramStorage.Provenances)), Field("Name", null, null, "ValuesWithheld"),
                Field("Binding", null, "OwnerReference"))),
            PilotChecklistLink l => new(null, l.ProgramId, "PilotChecklistLink", entry.State == EntityState.Added ? null : 1, l.WithdrawnAt == null ? 1 : 2, Fields(
                Field("Week", null, Closed(l.Week, PilotProgramCatalog.Weeks)), Field("ItemCode", null, Closed(l.ItemCode, items)),
                Field("RecordType", null, Closed(l.RecordType, PilotProgramCatalog.RecordTypes)), Field("AuditTraced", null, Flag(l.AuditTracedAtLink)),
                Field("Withdrawn", entry.State == EntityState.Added ? null : Flag(entry.Property("WithdrawnAt").OriginalValue != null), Flag(l.WithdrawnAt != null)),
                Field("Note", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PilotFeedback f => new(null, f.ProgramId, "PilotFeedback", null, null, Fields(
                Field("Week", null, Closed(f.Week, PilotProgramCatalog.Weeks)), Field("Area", null, Closed(f.Area, PilotProgramCatalog.Areas)),
                Field("Category", null, Closed(f.Category, PilotFeedbackPolicy.Categories)), Field("Sentiment", null, Closed(f.Sentiment, PilotFeedbackPolicy.Sentiments)),
                Field("Role", null, Closed(f.Role, PilotFeedbackPolicy.Roles)), Field("Summary", null, null, "ValuesWithheld"),
                Field("ParticipantPseudonym", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PilotIssue i => new(null, i.Id, "PilotIssue", entry.State == EntityState.Added ? null : IssueStep((string)entry.Property("State").OriginalValue!), IssueStep(i.State), Fields(
                Field("Week", null, Closed(i.Week, PilotProgramCatalog.Weeks)), Field("Severity", null, Closed(i.Severity, PilotIssuePolicy.Severities)),
                Field("Category", null, Closed(i.Category, PilotIssuePolicy.Categories)), Field("State", BeforeState("State", PilotIssuePolicy.States), Closed(i.State, PilotIssuePolicy.States)),
                Field("Title", null, null, "ValuesWithheld"), Field("TriageNote", null, null, "ValuesWithheld"), Field("Resolution", null, null, "ValuesWithheld"),
                Field("Binding", null, "OwnerReference"))),
            PilotMeasurement m => new(null, m.Id, "PilotMeasurement", null, m.Sequence, Fields(
                Field("MetricId", null, Closed(m.MetricId, PilotProgramCatalog.ValueMetrics.Select(x => x.Id).ToArray())), Field("Mode", null, Closed(m.Mode, PilotProgramCatalog.Modes)),
                Field("Phase", null, Closed(m.Phase, PilotMeasurementPolicy.Phases)), Field("Sequence", null, Number(m.Sequence)),
                Field("Value", null, null, "ValuesWithheld"), Field("EvidenceReference", null, null, "ValuesWithheld"), Field("Method", null, null, "ValuesWithheld"),
                Field("Binding", null, "OwnerReference"))),
            PilotWeekClose c => new(null, c.Id, "PilotWeekClose", null, c.Sequence, Fields(
                Field("Week", null, Closed(c.Week, PilotProgramCatalog.Weeks)), Field("Outcome", null, Closed(c.Outcome, PilotProgramPolicy.CloseOutcomes)),
                Field("Recommendation", null, Closed(c.Recommendation, PilotProgramPolicy.WeekRecommendations)), Field("Duty", null, Closed(c.Duty, PilotProgramPolicy.ProductOwnerDuty)),
                Field("Sequence", null, Number(c.Sequence)), Field("WeekHash", null, null, "ValuesWithheld"), Field("Rationale", null, null, "ValuesWithheld"),
                Field("Binding", null, "OwnerReference"))),
            PilotProgramDecision d => new(null, d.Id, "PilotProgramDecision", null, d.Sequence, Fields(
                Field("Decision", null, Closed(d.Decision, PilotProgramPolicy.Decisions)), Field("Recommendation", null, Closed(d.Recommendation, PilotProgramPolicy.ProgramRecommendations)),
                Field("Duty", null, Closed(d.Duty, PilotProgramPolicy.ProductOwnerDuty)), Field("Sequence", null, Number(d.Sequence)),
                Field("ProgramHash", null, null, "ValuesWithheld"), Field("Rationale", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PilotProgramReceipt r => new(null, r.RecordId, "PilotProgramReceipt", null, null, Fields(
                Field("Action", null, Closed(r.Action, PilotProgramStorage.ReceiptActions)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }

    private static AuditMetadata? PilotGateProjection(EntityEntry entry)
    {
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        static string Flag(bool value) => value ? "True" : "False";
        var scenarios = UatScenarioCatalog.Scenarios.Select(x => x.Id).ToArray();
        // Lifecycle step as the audited revision (run OPEN=1, SUBMITTED=2, ATTESTED=3; finding OPEN=1, resolved=2) so
        // before/after is provable for these xmin-versioned aggregates.
        long Step(string state) => state switch { UatPolicy.RunSubmitted => 2, UatPolicy.RunAttested => 3, UatPolicy.Resolved or UatPolicy.AcceptedRisk => 2, _ => 1 };
        long? BeforeStep() => entry.State == EntityState.Added ? null : Step((string)entry.Property("State").OriginalValue!);
        return entry.Entity switch
        {
            UatThreshold t => new(null, t.Id, "UatThreshold", null, t.Sequence, Fields(
                Field("Scope", null, Closed(t.Scope, UatScenarioCatalog.Scopes)), Field("Sequence", null, Number(t.Sequence)),
                Field("MinScenarioPassPercent", null, Number(t.MinScenarioPassPercent)), Field("MaxOpenMajorFindings", null, Number(t.MaxOpenMajorFindings)),
                Field("RequireDesignConformance", null, Flag(t.RequireDesignConformance)),
                Field("AgreementReference", null, null, "ValuesWithheld"), Field("Rationale", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            UatRun r => new(null, r.Id, "UatRun", BeforeStep(), Step(r.State), Fields(
                Field("Scope", null, Closed(r.Scope, UatScenarioCatalog.Scopes)), Field("Role", null, Closed(r.Role, [.. UatScenarioCatalog.ShipRoles, .. UatScenarioCatalog.TugRoles])),
                Field("Environment", null, Closed(r.Environment, UatPolicy.Environments)), Field("State", BeforeState("State", UatPolicy.RunStates), Closed(r.State, UatPolicy.RunStates)),
                Field("Provenance", null, Closed(r.Provenance, PilotGateStorage.Provenances)),
                Field("ParticipantPseudonym", null, null, "ValuesWithheld"), Field("BuildCommit", null, null, "ValuesWithheld"),
                Field("AttestationStatement", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            UatStepResult x => new(null, x.RunId, "UatStepResult", null, x.Attempt, Fields(
                Field("ScenarioId", null, Closed(x.ScenarioId, scenarios)), Field("Outcome", null, Closed(x.Outcome, UatPolicy.Outcomes)),
                Field("Attempt", null, Number(x.Attempt)), Field("Assisted", null, Flag(x.Assisted)),
                Field("AutomatedEvidence", null, Flag(x.AutomatedEvidenceReference != null)), Field("Note", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            UatFinding f => new(null, f.Id, "UatFinding", BeforeStep(), Step(f.State), Fields(
                Field("ScenarioId", null, Closed(f.ScenarioId, scenarios)), Field("Severity", null, Closed(f.Severity, UatPolicy.Severities)),
                Field("IsUx", null, Flag(f.IsUx)), Field("DesignConformance", null, Flag(f.DesignConformance)),
                Field("State", BeforeState("State", UatPolicy.FindingStates), Closed(f.State, UatPolicy.FindingStates)),
                Field("Title", null, null, "ValuesWithheld"), Field("Resolution", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PilotSupportCheck c => new(null, c.Id, "PilotSupportCheck", null, c.Sequence, Fields(
                Field("Item", null, Closed(c.Item, PilotGatePolicy.SupportItems)), Field("State", null, Closed(c.State, PilotGatePolicy.SupportStates)),
                Field("Sequence", null, Number(c.Sequence)), Field("Note", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PilotGateDecision d => new(null, d.Id, "PilotGateDecision", null, d.Sequence, Fields(
                Field("Decision", null, Closed(d.Decision, PilotGatePolicy.Decisions)), Field("Recommendation", null, Closed(d.Recommendation, PilotGatePolicy.Recommendations)),
                Field("Duty", null, Closed(d.Duty, PilotGatePolicy.ProductOwnerDuty)), Field("Sequence", null, Number(d.Sequence)),
                Field("ReviewHash", null, null, "ValuesWithheld"), Field("Rationale", null, null, "ValuesWithheld"), Field("Conditions", null, null, "ValuesWithheld"),
                Field("Binding", null, "OwnerReference"))),
            PilotReceipt r => new(null, r.RecordId, "PilotReceipt", null, null, Fields(
                Field("Action", null, Closed(r.Action, PilotGateStorage.ReceiptActions)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }

    private static AuditMetadata? FieldOperationsProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        string? Rev(string property) => Before(property) is { } r ? Number(r) : null;
        var execution = Poseidon.Domain.TowageExecutionPolicy.States; var daily = Poseidon.Domain.TugDailyLogPolicy.States; var dock = Poseidon.Domain.DrydockPolicy.States;
        return entry.Entity switch
        {
            TowageExecution x => new(x.VesselId, x.Id, "TowageExecution", Before("Revision"), x.Revision, Fields(
                Field("Revision", Rev("Revision"), Number(x.Revision)), Field("State", BeforeState("State", execution), Closed(x.State, execution)),
                Field("VerificationState", BeforeState("VerificationState", Poseidon.Domain.TowageExecutionPolicy.VerificationStates), Closed(x.VerificationState, Poseidon.Domain.TowageExecutionPolicy.VerificationStates)),
                Field("Sequence", Rev("Sequence"), Number(x.Sequence)), Field("Binding", null, "OwnerReference"))),
            TowageExecutionEvent e => new(e.VesselId, e.ExecutionId, "TowageExecutionEvent", null, e.Sequence, Fields(
                Field("Kind", null, Closed(e.Kind, Poseidon.Domain.TowageExecutionPolicy.Kinds)), Field("Sequence", null, Number(e.Sequence)),
                Field("PayloadJson", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            TugDailyLog l => new(l.VesselId, l.Id, "TugDailyLog", Before("Revision"), l.Revision, Fields(
                Field("Revision", Rev("Revision"), Number(l.Revision)), Field("State", BeforeState("State", daily), Closed(l.State, daily)),
                Field("ContentJson", null, null, "RevisionReference"), Field("Binding", null, "OwnerReference"))),
            TugDailyLogRevision r => new(r.VesselId, r.LogId, "TugDailyLogRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, daily)),
                Field("ReasonCode", null, Closed(r.ReasonCode, FieldOperationsStorage.DailyReasons)), Field("ContentJson", null, null, "RevisionReference"))),
            TugDailyLogReview v => new(v.VesselId, v.LogId, "TugDailyLogReview", null, v.ResultRevision, Fields(
                Field("Decision", null, Closed(v.Decision, Poseidon.Domain.TugDailyLogPolicy.Decisions)), Field("Revision", null, Number(v.ResultRevision)),
                Field("Duty", null, Closed(v.Duty, "TugMaster", "Master")), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            DrydockPackage d => new(d.VesselId, d.Id, "DrydockPackage", Before("Revision"), d.Revision, Fields(
                Field("Revision", Rev("Revision"), Number(d.Revision)), Field("State", BeforeState("State", dock), Closed(d.State, dock)),
                Field("ContentJson", null, null, "RevisionReference"), Field("Binding", null, "OwnerReference"))),
            DrydockPackageRevision r => new(r.VesselId, r.PackageId, "DrydockPackageRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, dock)),
                Field("ReasonCode", null, Closed(r.ReasonCode, FieldOperationsStorage.DrydockReasons)), Field("Note", null, null, "ValuesWithheld"))),
            FieldOperationReceipt c => new(c.VesselId, c.ResourceId, "FieldOperationReceipt", null, c.Revision, Fields(
                Field("Action", null, Closed(c.Action, FieldOperationsStorage.ReceiptActions)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }
    // S10 WP-A (DEV-064/065/113): pack/item kinds, states, revisions and hashes-as-references only. Observation text,
    // inspector comments, column headers, reasons and file checksums are never copied; no actor identity in the summary.
    private static AuditMetadata? AssuranceProjection(EntityEntry entry)
    {
        long? Before(string property) => entry.State == EntityState.Added ? null : (long?)entry.Property(property).OriginalValue;
        string? BeforeState(string property, string[] allowed) => entry.State == EntityState.Added ? null : Closed((string)entry.Property(property).OriginalValue!, allowed);
        return entry.Entity switch
        {
            AuditPackManifest m => new(m.VesselId, m.Id, "AuditPackManifest", null, 1, Fields(
                Field("Label", null, Closed(m.Label, Poseidon.Domain.AuditPackPolicy.Label)), Field("ItemCount", null, Number(m.ItemCount)),
                Field("ManifestHash", null, null, "RevisionReference"), Field("Binding", null, "OwnerReference"))),
            AuditPackItem i => new(i.VesselId, i.PackId, "AuditPackItem", null, i.Revision, Fields(
                Field("Kind", null, Closed(i.Kind, Poseidon.Domain.AuditPackPolicy.Kinds)), Field("State", null, Closed(i.State, Poseidon.Domain.AuditPackPolicy.States)),
                Field("Revision", null, Number(i.Revision)), Field("Hash", null, null, "RevisionReference"))),
            AssuranceImportMapping m => new(null, m.Id, "AssuranceImportMapping", null, m.Version, Fields(
                Field("Version", null, Number(m.Version)), Field("Bindings", null, null, "ValuesWithheld"), Field("Hash", null, null, "RevisionReference"))),
            AssuranceInspection x => new(x.VesselId, x.Id, "AssuranceInspection", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("State", null, Closed(x.State, Poseidon.Domain.AssurancePolicy.InspectionStates)),
                Field("Applicability", null, Closed(x.Applicability, Poseidon.Domain.AssurancePolicy.Applicable, Poseidon.Domain.AssurancePolicy.ReviewRequired)),
                Field("Reference", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            // A staged import has exactly two record revisions: 1 = PENDING_REVIEW (Added), 2 = decided once (Modified,
            // AssuranceStorage.Guard). The decision row therefore proves before/after as 1 -> 2; the mapping version stays a summary field.
            AssuranceImport x => new(x.VesselId, x.InspectionId, "AssuranceImport", entry.State == EntityState.Added ? null : 1, x.State == "PENDING_REVIEW" ? 1 : 2, Fields(
                Field("ImportState", BeforeState("State", Poseidon.Domain.AssurancePolicy.ImportStates), Closed(x.State, Poseidon.Domain.AssurancePolicy.ImportStates)),
                Field("MappingVersion", null, Number(x.MappingVersion)), Field("Content", null, null, "RevisionReference"), Field("Reason", null, null, "ValuesWithheld"))),
            AssuranceInspectionItem x => new(x.VesselId, x.InspectionId, "AssuranceInspectionItem", null, x.Revision, Fields(
                Field("Revision", null, Number(x.Revision)), Field("Change", null, Closed(x.ChangeKind, Poseidon.Domain.AssurancePolicy.New, Poseidon.Domain.AssurancePolicy.Changed)),
                Field("ContentJson", null, null, "RevisionReference"))),
            AssuranceFinding x => new(x.VesselId, x.Id, "AssuranceFinding", Before("Revision"), x.Revision, Fields(
                Field("Revision", Before("Revision") is { } r ? Number(r) : null, Number(x.Revision)),
                Field("FindingState", null, Closed(x.State, Poseidon.Domain.AssurancePolicy.FindingStates)),
                Field("ActionLinkState", BeforeState("ActionLinkState", Poseidon.Domain.AssurancePolicy.LinkStates), Closed(x.ActionLinkState, Poseidon.Domain.AssurancePolicy.LinkStates)),
                Field("Binding", null, "OwnerReference"))),
            AssuranceEvidence x => new(x.VesselId, x.InspectionId, "AssuranceEvidence", null, x.FileRevision, Fields(
                Field("MediaKind", null, Closed(x.MediaKind, Poseidon.Domain.AssurancePolicy.MediaKinds)), Field("Origin", null, Closed(x.Origin, Poseidon.Domain.AssurancePolicy.Origins)),
                Field("Verification", null, Closed(x.Verification, "UNVERIFIED")), Field("File", null, null, "RevisionReference"))),
            AssuranceReceipt c => new(c.VesselId, c.ResourceId, "AssuranceReceipt", null, c.Revision, Fields(
                Field("Action", null, Closed(c.Action, AssuranceStorage.ReceiptActions)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }
    // S10 WP-B (DEV-092): snapshot leases and offline outcomes. Captured values, conflict context, outcome bodies,
    // snapshot hashes and actor identities are withheld; only closed operation/result codes and revisions are kept.
    private static AuditMetadata? TugOperationsOfflineProjection(EntityEntry entry) => entry.Entity switch
    {
        TugOperationOfflineSnapshot s => new(s.VesselId, s.JobId, "TugOperationOfflineSnapshot", null, null,
            Fields(Field("Binding", null, "OwnerReference"), Field("Lease", null, null, "ValuesWithheld"))),
        TugOperationOfflineOutcome o => new(o.VesselId, o.ResourceId, "TugOperationOfflineOutcome", null, o.ServerVersion,
            Fields(Field("Operation", null, Closed(o.Operation, Poseidon.Domain.TugOperationsOfflineRules.CaptureOperations)),
                Field("Outcome", null, Closed(o.Result, Poseidon.Domain.TugOperationsOfflineRules.Results)),
                Field("ProtectedContext", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
        _ => null
    };
    // S11 WP-A (DEV-069/070): closed kind/state/decision codes, counts and revisions only. Source hashes, batch pins,
    // missing-critical lists, samples, reasons, exception dispositions and actor identities are withheld.
    private static AuditMetadata? ImportReconciliationProjection(EntityEntry entry)
    {
        var states = Poseidon.Domain.ImportReconciliationPolicy.States;
        string? BeforeState() => entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, states);
        long? Before() => entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue;
        return entry.Entity switch
        {
            ImportProvenance p => new(p.VesselId, p.BatchId, "ImportProvenance", null, p.TargetRevision, Fields(
                Field("TargetKind", null, Closed(p.TargetKind, Poseidon.Domain.ImportReconciliationPolicy.TargetKinds)),
                Field("Operation", null, Closed(p.Operation, ImportReconciliationStorage.Operations)), Field("RowNumber", null, Number(p.RowNumber)),
                Field("SourceHash", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            ReconciliationReport r => new(r.VesselId, r.Id, "ReconciliationReport", Before(), r.Revision, Fields(
                Field("Revision", Before() is { } b ? Number(b) : null, Number(r.Revision)), Field("State", BeforeState(), Closed(r.State, states)),
                Field("SourceCount", null, Number(r.SourceCount)), Field("MissingCriticalCount", null, Number(r.MissingCriticalCount)),
                Field("SnapshotJson", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            ReconciliationSignOff o => new(o.VesselId, o.ReportId, "ReconciliationSignOff", null, null, Fields(
                Field("Decision", null, Closed(o.Decision, Poseidon.Domain.ImportReconciliationPolicy.Decisions)), Field("Duty", null, Closed(o.Duty, "DataOwner")),
                Field("Reason", null, null, "ValuesWithheld"), Field("Exceptions", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            ImportReconciliationReceipt c => new(c.VesselId, c.ResourceId, "ImportReconciliationReceipt", null, c.Revision, Fields(
                Field("Action", null, Closed(c.Action, ImportReconciliationStorage.ReceiptActions)), Field("Revision", null, Number(c.Revision)), Field("Binding", null, "CommittedResource"))),
            _ => null
        };
    }
    internal static readonly string[] RiskOperations = ["RiskAssessmentCreate", "RiskAssessmentUpdate", "RiskAssessmentSubmit", "RiskAssessmentReview",
        "RiskAssessmentAmend", "RiskAssessmentAcknowledge", "RiskTemplateCreate", "RiskTemplateUpdate", "RiskTemplateSubmit", "RiskTemplateReview",
        "RiskTemplateRevise", "RiskTemplateSuggest", "RiskTemplateSuggestionReview", "RiskMethodCreate", "RiskMethodUpdate", "RiskMethodPublish", "RiskStarterCopy", "CrewCredentialDraftCreate", "CrewCredentialDraftWithdraw", "CrewCredentialDraftReview", "CrewCorrectionRequestCreate", "CrewCorrectionRequestDecide", "InboxNoticeMarkRead", "DueNoticeRuleSave", "DueNoticeRuleDecide", "NoticePreferenceSave", "PushSubscriptionSave", "PushSubscriptionRevoke",
        "MocCreate", "MocUpdate", "MocSubmit", "MocReview", "MocApprove", "MocCancel", "MocRevise", "MocImpactRecord", "MocStepRecord", "TugClosureRequest", "TugClosureDecide", "TugClosureWithdraw", "CompanyRuleSave", "CompanyRuleDecide", "CompanyRuleDiscard", "TenantDefinitionSave", "OfflinePolicyPropose", "OfflinePolicyDecide", "TenantDefinitionDecide", "DynamicFieldValuesSave", "ReportDefinitionSave", "ReportDefinitionArchive", "ReportScheduleSave", "ReportScheduleResume", "ReportRunCreate", "ReportDueRunsProduce", "TenantBrandingSave", "TenantLogoSave", "PermitCreate", "PermitUpdate", "PermitStep", "PermitIsolationRecord", "PermitGasRecord", "PermitSimopsReview", "SimopsReviewCreate", "SimopsReviewUpdate", "SimopsReviewSubmit", "SimopsReviewDecide", "SimopsReviewRevise", "SimopsReviewWithdraw", "ShipRecordSave", "ShipRecordStep", "ValueMeasurementRecord", "ValueMeasurementReview", "SafetyCultureRefresh", "LearningCardSave", "LearningCardStepRecord",
        "ManagementReviewCreate", "ManagementReviewDraftSave", "ManagementReviewFactRecord", "ManagementReviewCancel", "ManagementReviewStepRecord",
        "ConnectorCreate", "ConnectorDraftSave", "ConnectorSubmit", "ConnectorDecide", "ConnectorRevise", "ConnectorRetire", "IntegrationMappingCreate", "IntegrationMappingDraftSave", "IntegrationMappingSubmit", "IntegrationMappingDecide", "IntegrationMappingRevise", "IntegrationMappingRetire",
        "RecommendationCreate", "RecommendationPlan", "RecommendationStep", "RecognitionProgramSave", "RecognitionProgramSubmit", "RecognitionProgramDecide", "RecognitionProgramClose", "RecognitionNominationSave", "RecognitionNominationSubmit", "RecognitionNominationDecide", "RecognitionNominationWithdraw", "RewardRubricCreate", "RewardRubricDraftSave", "RewardRubricCommand", "RewardCatalogCreate", "RewardCatalogDraftSave", "RewardCatalogCommand", "RewardProgramSettingsSave", "RewardReviewOpen", "RewardReviewCommand", "RewardLedgerReverse", "RewardAwardCreate", "RewardAwardCommand", "RewardAppealCreate", "RewardAppealCommand", "IdeaSave", "IdeaSubmit", "IdeaEvaluate", "IdeaBenefitRecord", "IdeaImplement", "IdeaWithdraw", "RiskReviewDecide",
        "SupplierSave", "SupplierStatus", "SupplierImport", "StockLocationSave", "StockLocationStatus", "StockLevelSave", "StockMovementPost", "SpareStockLink", "PurchaseRequisitionSave", "PurchaseRequisitionStep", "PurchaseRfqSave", "PurchaseRfqStep",
        "FinanceSettingSave", "FinanceSettingDecide", "BudgetSave", "BudgetStep", "InvoiceSave", "InvoiceStep", "PaymentRecord", "SupplierPortalLinkIssue", "SupplierPortalLinkRevoke", "SupplierPortalSubmissionDecide", "ApiKeyIssue", "ApiKeyRevoke",
        "WageScaleSave", "WageScaleStep", "PayrollStatementSave", "PayrollStatementStep", "ExpenseClaimSave", "ExpenseClaimStep", "AllotmentRequest", "AllotmentEnd", "AllotmentDecide",
        "PurchaseQuotationRecord", "PurchaseAwardRecord", "ExchangeRateRecord", "PurchaseOrderSave", "PurchaseOrderStep", "PurchaseOrderReceive", "PurchaseOrderTakeOver", "PurchaseLimitSave", "PurchaseLimitDecide",
        "WorkflowDefinitionCreate", "WorkflowDefinitionDraftSave", "WorkflowDefinitionSubmit", "WorkflowDefinitionDecide", "WorkflowDefinitionRevise", "WorkflowDefinitionRetire",
        "WorkflowDefinitionPublish", "WorkflowDefinitionUnpublish", "WorkflowSettingCreate", "WorkflowSettingDraftSave", "WorkflowSettingSubmit", "WorkflowSettingDecide", "WorkflowSettingRevise", "WorkflowSettingRetire",
        "WorkflowInstanceStart", "WorkflowInstanceAdvance", "WorkflowInstanceCancel", "WorkflowInstanceAssign", "WorkflowTaskVote", "IntegrationActivationCreate", "IntegrationActivationState", "IntegrationRunStart", "IntegrationRunFile", "IntegrationRunReview", "IntegrationRunCancel", "IntegrationRunReplay", "WorkflowTaskReassign", "AppraisalTemplateCreate", "AppraisalTemplateSave", "AppraisalTemplateStep", "CrewAppraisalCreate", "CrewAppraisalSave", "CrewAppraisalStep", "CrewAppraisalTrainingPlan", "SmsReviewCreate", "SmsReviewSave", "SmsReviewStep", "EmissionFactorSetCreate", "EmissionFactorSetSave", "EmissionFactorSetStep", "EmissionReportCreate", "EmissionReportSave", "EmissionReportStep", "SmsReviewRecommendationStep", "SafetyRecordCreate", "SafetyRecordSave", "SafetyRecordStep", "TugWeatherCreate", "TugWeatherCorrect", "TugWeatherReview", "TugWeatherWithdraw", "TugWeatherWithdrawDecide",
        // PS-VDR-AN-01 phase 1 commands (VdrEndpoints).
        "VdrApplicabilityAssess", "VdrCopyChunk", "VdrCopyCreate", "VdrCopySeal", "VdrDeviceSave", "VdrEntryRecord", "VdrPackageCheck", "VdrPackageRegister", "VdrReviewDecide", "VdrReviewSave", "VdrTaskOpen", "VdrTaskStatement", "VdrTestRecord", "VdrTestTaskOpen", "VdrTugLink",
        // PS-VDR-AN-01 phases 2-3 (23.12.2026): company setting, automatic intake and its human decision.
        "VdrSettingPropose", "VdrSettingDecide", "VdrIntake", "VdrIntakeDecide"];

    // PLAN-1511-5201: closed HR audit summaries. Names, legal names, registration values, employee numbers,
    // source references and reasons are never copied into audit summaries.
    // HR-owned legal-entity columns on the single company master (LEAD-5601-D01); values are never copied.
    private static readonly string[] HrCompanyValueFields = [nameof(Company.LegalName), nameof(Company.CountryCode), nameof(Company.HrTimeZone),
        nameof(Company.BaseLocale), nameof(Company.EffectiveFrom), nameof(Company.EffectiveTo)];
    private static readonly string[] HrCompanyFields = [.. HrCompanyValueFields, nameof(Company.LegalEntityStatus), nameof(Company.LegalEntityRevision)];

    private static AuditMetadata? HrProjection(EntityEntry entry)
    {
        static object State(EntityEntry e, string property, params string[] allowed) => Field(property,
            e.State == EntityState.Added ? null : Closed((string)e.Property(property).OriginalValue!, allowed), Closed((string)e.Property(property).CurrentValue!, allowed));
        static string Flag(bool value) => value ? "True" : "False";
        static long? ShiftStep(string state) => Array.IndexOf(Poseidon.Domain.HrShiftPolicy.AssignmentStates, state) + 1;
        return entry.Entity switch
        {
            LegalEntityFieldRevision r => new(null, r.LegalEntityId, "LegalEntityFieldRevision", null, r.Revision, Fields(
                Field("Field", null, Closed(r.Field, "LegalName", "CountryCode", "HrTimeZone", "BaseLocale", "EffectiveFrom", "EffectiveTo", "LegalEntityStatus")),
                Field("SourceKind", null, Closed(r.SourceKind, Poseidon.Domain.HrSourcePolicy.SourceKinds)), Field("Value", null, null, "ValuesWithheld"),
                Field("Reason", null, null, "ValuesWithheld"))),
            PersonFieldRevision r => new(null, r.PersonId, "PersonFieldRevision", null, r.Revision, Fields(
                Field("Field", null, Closed(r.Field, "PersonType", "MasterState")),
                Field("SourceKind", null, Closed(r.SourceKind, Poseidon.Domain.HrSourcePolicy.SourceKinds)), Field("Value", null, null, "ValuesWithheld"),
                Field("Reason", null, null, "ValuesWithheld"))),
            // An HR legal-entity edit proves itself by its LegalEntityRevision and the original/committed company xmin.
            Company c when entry.State == EntityState.Modified && HrCompanyFields.Any(f => entry.Property(f).IsModified) => new(null, c.Id, "LegalEntity",
                (long?)entry.Property(nameof(Company.LegalEntityRevision)).OriginalValue, c.LegalEntityRevision, Fields([
                    Field("Revision", Number((long)entry.Property(nameof(Company.LegalEntityRevision)).OriginalValue!), Number(c.LegalEntityRevision)),
                    State(entry, nameof(Company.LegalEntityStatus), Poseidon.Domain.HrLegalEntityPolicy.Statuses),
                    .. HrCompanyValueFields.Where(f => entry.Property(f).IsModified).Select(f => Field(f, null, null, "ValuesWithheld"))])),
            // Identifier and role rows are their own command resource: the committed receipt carries their post-save xmin
            // and a status change carries the original xmin as BeforeVersion; the owning legal entity stays a closed scope.
            LegalEntityIdentifier i => new(null, i.Id, "LegalEntityIdentifier", null, null, Fields(
                Field("Type", null, Closed(i.Type, Poseidon.Domain.HrIdentifierPolicy.Types)), Field("Value", null, null, "ValuesWithheld"),
                Field("Retired", entry.State == EntityState.Added ? null : Flag(entry.Property("RetiredAt").OriginalValue != null), Flag(i.RetiredAt != null)))),
            LegalEntityRole r => new(null, r.Id, "LegalEntityRole", null, null, Fields(
                Field("Role", null, Closed(r.Role, Poseidon.Domain.HrRolePolicy.Roles)), Field("VesselId", null, r.VesselId?.ToString("D")),
                Field("Ended", entry.State == EntityState.Added ? null : Flag(entry.Property("EffectiveTo").OriginalValue != null), Flag(r.EffectiveTo != null)),
                State(entry, "State", Poseidon.Domain.HrRolePolicy.States))),
            HrStateChange s => new(null, s.LegalEntityId, "HrStateChange", null, null, Fields(
                Field("SubjectKind", null, Closed(s.SubjectKind, Poseidon.Domain.HrStateChangePolicy.SubjectKinds)), Field("SubjectId", null, s.SubjectId.ToString("D")),
                Field("State", Closed(s.FromState, Poseidon.Domain.HrStateChangePolicy.States), Closed(s.ToState, Poseidon.Domain.HrStateChangePolicy.States)),
                Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            Employment e => new(null, e.Id, "Employment", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, e.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrEmploymentPolicy.States), Field("LegalEntityId", null, e.LegalEntityId.ToString("D")),
                Field("EmployeeNo", null, null, "ValuesWithheld"))),
            HrDepartment d => new(null, d.Id, "HrDepartment", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, d.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrDepartmentPolicy.States), Field("LegalEntityId", null, d.LegalEntityId.ToString("D")),
                Field("ParentId", entry.State == EntityState.Added ? null : ((Guid?)entry.Property("ParentId").OriginalValue)?.ToString("D"), d.ParentId?.ToString("D")),
                Field("Name", null, null, "ValuesWithheld"))),
            // A leave type, a period or a category can reveal health or family circumstances: only the lifecycle is audited here.
            HrLeaveType l => new(null, l.Id, "HrLeaveType", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, l.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrLeavePolicy.TypeStates), Field("BalanceMode", null, Closed(l.BalanceMode, Poseidon.Domain.HrLeavePolicy.BalanceModes)),
                Field("LegalEntityId", null, l.LegalEntityId.ToString("D")), Field("Name", null, null, "ValuesWithheld"))),
            HrLeaveRequest l => new(null, l.Id, "HrLeaveRequest", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, l.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrLeavePolicy.RequestStates), Field("PersonInformed", null, Flag(l.PersonInformed)),
                Field("LeaveTypeId", null, null, "ValuesWithheld"), Field("Period", null, null, "ValuesWithheld"), Field("Plan", null, "PlannedOnly"))),
            HrLeaveBalanceEntry l => new(null, l.Id, "HrLeaveBalanceEntry", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, l.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrLeaveBalancePolicy.States), Field("Kind", null, Closed(l.Kind, Poseidon.Domain.HrLeaveBalancePolicy.Kinds)),
                Field("SourceKind", null, Closed(l.SourceKind, Poseidon.Domain.HrSourcePolicy.SourceKinds)), Field("Minutes", null, null, "ValuesWithheld"))),
            HrAbsence a => new(null, a.Id, "HrAbsence", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, a.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrAbsencePolicy.States), Field("SourceKind", null, Closed(a.SourceKind, Poseidon.Domain.HrSourcePolicy.SourceKinds)),
                Field("ReasonCategory", null, null, "ValuesWithheld"), Field("Period", null, null, "ValuesWithheld"))),
            HrContractType c => new(null, c.Id, "HrContractType", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, c.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrContractPolicy.TypeStates), Field("LegalEntityId", null, c.LegalEntityId.ToString("D")), Field("Name", null, null, "ValuesWithheld"))),
            CredentialType cty => new(null, cty.Id, "CredentialType", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, cty.Revision, Fields(
                State(entry, "State", Poseidon.Domain.CredentialTypePolicy.States), Field("Code", null, cty.Code), Field("Group", null, Closed(cty.Group, Poseidon.Domain.CredentialTypePolicy.Groups)),
                Field("Provenance", null, cty.Provenance), Field("Name", null, null, "ValuesWithheld"))),
            CredentialTypeRevision ctr => new(null, ctr.TypeId, "CredentialTypeRevision", null, ctr.Revision, Fields(
                Field("Action", null, ctr.Action), Field("State", null, Closed(ctr.State, Poseidon.Domain.CredentialTypePolicy.States)))),
            // STCW-01: numbers, notes, dates and the person stay out of the audit body; only the lifecycle is recorded.
            PersonCredential pc => new(null, pc.Id, "PersonCredential", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, pc.Revision, Fields(
                State(entry, "State", Poseidon.Domain.PersonCredentialStates.All), Field("TypeCode", null, null, "ValuesWithheld"), Field("Number", null, null, "ValuesWithheld"),
                Field("Dates", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            PersonCredentialRevision pr => new(null, pr.CredentialId, "PersonCredentialRevision", null, pr.Revision, Fields(
                Field("Action", null, pr.Action), Field("State", null, Closed(pr.State, Poseidon.Domain.PersonCredentialStates.All)), Field("Reason", null, null, "ValuesWithheld"))),
            PersonCredentialVerification pv => new(null, pv.CredentialId, "PersonCredentialVerification", null, pv.Sequence, Fields(
                Field("Decision", null, Closed(pv.Decision, Poseidon.Domain.PersonCredentialDecisions.All)), Field("CredentialRevision", null, Number(pv.CredentialRevision)),
                Field("Rationale", null, null, "ValuesWithheld"), Field("Binding", null, "RecordedHumanDecision"))),
            PersonCredentialFile pf => new(null, pf.Id, "PersonCredentialFile", null, null, Fields(State(entry, "State", ["Pending", "Receiving", "CleanTransport", "Abandoned"]),
                Field("CredentialId", null, pf.CredentialId.ToString("D")), Field("Binding", null, "OwnerReference"))),
            HrContractFile f => new(null, f.Id, "HrContractFile", null, null, Fields(State(entry, "State", ["Pending", "Receiving", "CleanTransport", "Abandoned"]), Field("ContractId", null, f.ContractId.ToString("D")), Field("Binding", null, "OwnerReference"))),
            HrContract c => new(null, c.Id, "HrContract", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, c.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrContractPolicy.States), State(entry, "EvidenceState", Poseidon.Domain.HrContractPolicy.EvidenceStates),
                Field("Kind", null, Closed(c.Kind, Poseidon.Domain.HrContractPolicy.Kinds)), Field("Code", null, null, "ValuesWithheld"), Field("Period", null, null, "ValuesWithheld"))),
            HrExitPlan x => new(null, x.Id, "HrExitPlan", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, x.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrMovementPolicy.ExitStates), Field("ReasonCode", null, null, "ValuesWithheld"), Field("EndAt", null, null, "ValuesWithheld"))),
            HrTransfer x => new(null, x.Id, "HrTransfer", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, x.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrMovementPolicy.TransferStates), Field("SourceLegalEntityId", null, x.SourceLegalEntityId.ToString("D")),
                Field("TargetLegalEntityId", null, x.TargetLegalEntityId.ToString("D")), Field("ReasonCode", null, null, "ValuesWithheld"))),
            HrRuleSet r => new(null, r.Id, "HrRuleSet", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, r.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrRulePolicy.States), Field("Kind", null, Closed(r.Kind, Poseidon.Domain.HrRulePolicy.Kinds)), Field("LegalEntityId", null, r.LegalEntityId.ToString("D")),
                Field("Content", null, null, "ValuesWithheld"))),
            // HR-PARTIAL-SCREENS-20261207: titles, departments, references, providers, reasons and evidence references are withheld.
            HrPositionDefinition d => new(null, d.Id, "HrPositionDefinition", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, d.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrPositionCatalogPolicy.States), Field("Title", null, null, "ValuesWithheld"), Field("References", null, null, "ValuesWithheld"))),
            HrPositionDefinitionRevision r => new(null, r.DefinitionId, "HrPositionDefinitionRevision", null, r.Revision, Fields(
                Field("Revision", null, Number(r.Revision)), Field("State", null, Closed(r.State, Poseidon.Domain.HrPositionCatalogPolicy.States)),
                Field("Change", null, Closed(r.Change, "Create", "Edit", "Retire", "Reactivate")), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            HrPositionLink l => new(null, l.CrewPositionId, "HrPositionLink", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, l.Revision, Fields(
                Field("DefinitionId", null, l.DefinitionId?.ToString("D")), Field("Binding", null, "OwnerReference"))),
            HrTrainingPlanItem t => new(null, t.Id, "HrTrainingPlanItem", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, t.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrTrainingPlanPolicy.States), State(entry, "VerificationState", Poseidon.Domain.HrTrainingPlanPolicy.VerificationStates),
                Field("Source", null, Closed(t.Source, Poseidon.Domain.HrTrainingPlanPolicy.Sources)), Field("Title", null, null, "ValuesWithheld"), Field("Dates", null, null, "ValuesWithheld"),
                Field("TrainingTypeId", entry.State == EntityState.Added ? null : TrainingTypeRef(entry.Property("TrainingTypeId").OriginalValue), TrainingTypeRef(t.TrainingTypeId)))),
            HrTrainingPlanEvent e => new(null, e.ItemId, "HrTrainingPlanEvent", null, e.Revision, Fields(
                Field("Revision", null, Number(e.Revision)), Field("Action", null, Closed(e.Action, "Create", "Edit", "Schedule", "Complete", "Cancel", "Verify")),
                Field("State", null, Closed(e.State, Poseidon.Domain.HrTrainingPlanPolicy.States)), Field("Reason", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            HrQualificationReview q => new(null, q.Id, "HrQualificationReview", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, q.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrQualificationReviewPolicy.States), Field("Subject", null, null, "ValuesWithheld"))),
            HrQualificationDecision q => new(null, q.ReviewId, "HrQualificationDecision", null, q.Sequence, Fields(
                Field("Sequence", null, Number(q.Sequence)), Field("Decision", null, Closed(q.Decision, Poseidon.Domain.HrQualificationReviewPolicy.Decisions)),
                Field("Reason", null, null, "ValuesWithheld"), Field("EvidenceRefs", null, null, "ValuesWithheld"), Field("Binding", null, "OwnerReference"))),
            HrShiftTemplate s => new(null, s.Id, "HrShiftTemplate", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, s.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrShiftPolicy.TemplateStates), Field("LegalEntityId", null, s.LegalEntityId.ToString("D")), Field("Name", null, null, "ValuesWithheld"),
                Field("Times", null, null, "ValuesWithheld"))),
            HrShiftRoster s => new(null, s.Id, "HrShiftRoster", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, s.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrShiftPolicy.RosterStates), State(entry, "ClosingState", Poseidon.Domain.HrShiftClosingPolicy.States), Field("LegalEntityId", null, s.LegalEntityId.ToString("D")), Field("Plan", null, "PlannedOnly"))),
            // Lines of one roster version: the roster is the audited resource and carries the revision of the content.
            HrShift s => new(null, s.RosterId, "HrShift", null, null, Fields(Field("Binding", null, "OwnerReference"), Field("ShiftId", null, s.Id.ToString("D")), Field("Period", null, null, "ValuesWithheld"))),
            // The lifecycle step (Proposed 1, Confirmed 2, Superseded 3, Swapped 4) is the audited revision of an assignment.
            HrShiftAssignment s => new(null, s.RosterId, "HrShiftAssignment", entry.State == EntityState.Added ? null : ShiftStep((string)entry.Property("State").OriginalValue!),
                entry.State == EntityState.Deleted ? null : ShiftStep(s.State), Fields(Field("AssignmentState", entry.State == EntityState.Added ? null : Closed((string)entry.Property("State").OriginalValue!, Poseidon.Domain.HrShiftPolicy.AssignmentStates),
                    entry.State == EntityState.Deleted ? null : Closed(s.State, Poseidon.Domain.HrShiftPolicy.AssignmentStates)),
                Field("Acknowledged", null, Flag(s.Acknowledgement != null)), Field("Binding", null, "OwnerReference"), Field("ShiftId", null, s.ShiftId.ToString("D")), Field("Plan", null, "PlannedOnly"))),
            HrShiftAttendance s => new(null, s.Id, "HrShiftAttendance", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, s.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrShiftAttendancePolicy.States), Field("SourceKind", null, Closed(s.SourceKind, Poseidon.Domain.HrSourcePolicy.SourceKinds)),
                Field("Period", null, null, "ValuesWithheld"), Field("SourceRef", null, null, "ValuesWithheld"))),
            // Why somebody did not come is personal: only the lifecycle is audited here.
            HrShiftCase s => new(null, s.Id, "HrShiftCase", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, s.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrShiftCasePolicy.States), Field("RosterId", null, s.RosterId.ToString("D")), Field("Kind", null, null, "ValuesWithheld"), Field("ReasonCode", null, null, "ValuesWithheld"))),
            HrPlacement p => new(null, p.Id, "HrPlacement", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, p.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrPlacementPolicy.States), Field("EmploymentId", null, p.EmploymentId.ToString("D")), Field("Place", null, null, "ValuesWithheld"), Field("Manager", null, null, "ValuesWithheld"))),
            HrChecklist l => new(null, l.Id, "HrChecklist", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, l.Revision, Fields(
                Field("Process", null, Closed(l.Process, Poseidon.Domain.HrChecklistPolicy.Processes)), Field("SubjectId", null, l.SubjectId.ToString("D")), Field("RuleSetId", null, l.RuleSetId.ToString("D")), Field("Steps", null, null, "ValuesWithheld"))),
            HrPersonAccount p => new(null, p.Id, "HrPersonAccount", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, p.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrAccountLinkPolicy.States), Field("EmploymentId", null, p.EmploymentId.ToString("D")), Field("AccountId", null, null, "ValuesWithheld"))),
            HrAssignment a => new(a.VesselId, a.Id, "HrAssignment", entry.State == EntityState.Added ? null : (long?)entry.Property("Revision").OriginalValue, a.Revision, Fields(
                State(entry, "State", Poseidon.Domain.HrAssignmentPolicy.States), Field("Kind", null, Closed(a.Kind, Poseidon.Domain.HrAssignmentPolicy.Kinds)),
                Field("Plan", null, "PlannedOnly"))),
            HrActualEvent v => new(null, v.AssignmentId, "HrActualEvent", null, null, Fields(
                Field("Kind", null, Closed(v.Kind, Poseidon.Domain.HrActualTimeline.Kinds)), Field("Disposition", null, Closed(v.Disposition, "Accepted", "PendingReconciliation")),
                Field("Quality", null, Closed(v.Quality, "Valid", "Suspect")), Field("Binding", null, "OwnerReference"))),
            _ => null
        };
    }

    private static readonly string[] LifecycleStates = ["DRAFT", "FINAL", "NOT_SUBMITTED", "OPEN", "IN_REVIEW", "VERIFIED", "CLOSED"];
    private static string? LifecycleState(EntityEntry e, string property, bool before) {
        var value = before ? (e.State == EntityState.Added ? null : e.Property(property).OriginalValue) : e.Property(property).CurrentValue;
        return value is string text ? Closed(text, LifecycleStates) : null;
    }
    private static string Closed(string value, params string[] allowed) => allowed.Contains(value, StringComparer.Ordinal)
        ? value : throw new InvalidOperationException("Invalid controlled audit state.");
}
