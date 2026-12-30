import { LanguageSelector } from "./components/LanguageSelector";
import { localizedCopy, localizedText } from "./i18n/messages";
import { useAppLanguage } from "./i18n";
import { presentationLabel } from './i18n/labels';
import { Button } from './components/ui/button';
import { ImportWorkspace } from './product/ImportWorkspace';
import { DailyReportWorkspace } from './product/DailyReportWorkspace';
import { TugWorkspace } from './product/TugWorkspace';
import { TugReadinessWorkspace } from './product/TugReadinessWorkspace';
import { TowageWorkspace } from './product/TowageWorkspace';
import { FieldOpsWorkspace } from './product/FieldOpsWorkspace';
import { TugOperationsWorkspace } from './product/TugOperationsWorkspace';
import { HighRiskWorkWorkspace } from './product/HighRiskWorkWorkspace';
import { SafetyEventsWorkspace } from './product/SafetyEventsWorkspace';
import { DataTrustCenterWorkspace } from './product/DataTrustCenterWorkspace';
import { IndustryAssuranceWorkspace } from './product/IndustryAssuranceWorkspace';
import { TechnicalWorkspace } from './product/TechnicalWorkspace';
import { CrewWorkspace } from './product/CrewWorkspace';
import { CrewFleetWorkspace } from './product/CrewFleetWorkspace';
import { CrewComplianceWorkspace } from './product/CrewComplianceWorkspace';
import { Fragment, useEffect, useState } from 'react';
import { useAppLocation } from './product/app-navigation';
import { getSystemStatus } from './api';
import { AgentsDashboard } from './agents/AgentsDashboard';
import { ProductApp } from './product/ProductApp';
import { SignInGate } from './product/SignInGate';
import { canonicalizeLocation } from './product/route-registry';
import { RouteNotFound, RouteVesselPicker } from './product/RouteStates';
import { ConfidentialReportingWorkspace } from './product/ConfidentialReportingWorkspace';
import { SystemHealthWorkspace } from './product/SystemHealthWorkspace';
import { NotificationWorkspace } from './product/NotificationWorkspace';
import { ConflictCenterWorkspace } from './product/ConflictCenterWorkspace';
import { OfflinePolicySettingsWorkspace } from './product/OfflinePolicySettingsWorkspace';
import { ShipOperationsWorkspace } from './product/ShipOperationsWorkspace';
import { CertificateWorkspace } from './product/CertificateWorkspace';
import { DefectWorkspace } from './product/DefectWorkspace';
import { WorkOrderWorkspace } from './product/WorkOrderWorkspace';
import { DowntimeWorkspace } from './product/DowntimeWorkspace';
import { RiskAssessmentWorkspace } from './product/RiskAssessmentWorkspace';
import { SafetyScreensWorkspace } from './product/SafetyScreensWorkspace';
import { ManagementOfChangeWorkspace } from './product/ManagementOfChangeWorkspace';
import { PermitToWorkWorkspace } from './product/PermitToWorkWorkspace';
import { ManagementReviewWorkspace } from './product/ManagementReviewWorkspace';
import { RecommendationInboxWorkspace } from './product/RecommendationInboxWorkspace';
import { RecognitionWorkspace } from './product/RecognitionWorkspace';
import { IdeasWorkspace } from './product/IdeasWorkspace';
import { HrTalentWorkspace } from './product/HrTalentWorkspace';
import { RewardWorkspace } from './product/RewardWorkspace';
import { RiskReviewWorkspace } from './product/RiskReviewWorkspace';
import { ActionRegisterWorkspace } from './product/ActionRegisterWorkspace';
import { SafetyRegisterWorkspace } from './product/SafetyRegisterWorkspace';
import { RuleTrialWorkspace } from './product/RuleTrialWorkspace';
import { IntegrationDefinitionWorkspace } from './product/IntegrationDefinitionWorkspace';
import { WorkflowWorkspace } from './product/WorkflowWorkspace';
import { TechnicalScreensWorkspace } from './product/TechnicalScreensWorkspace';
import { PmsCommandCenterWorkspace } from './product/PmsCommandCenterWorkspace';
import { DepartureReadinessWorkspace } from './product/DepartureReadinessWorkspace';
import { RegulatoryReviewWorkspace } from './product/RegulatoryReviewWorkspace';
import { ServiceReportWorkspace } from './product/ServiceReportWorkspace';
import { VoiceEventDraftWorkspace } from './product/VoiceEventDraftWorkspace';
import { DocumentCompareWorkspace } from './product/DocumentCompareWorkspace';
import { UatWorkspace } from './product/UatWorkspace';
import { PilotGateWorkspace } from './product/PilotGateWorkspace';
import { PilotProgramWorkspace } from './product/PilotProgramWorkspace';
import { UserAdminWorkspace } from './product/UserAdminWorkspace';
import { ParameterWorkspace } from './product/ParameterWorkspace';
import { TenantDefinitionsWorkspace } from './product/TenantDefinitionsWorkspace';
import { ReportCenterWorkspace } from './product/ReportCenterWorkspace';
import { BrandingWorkspace } from './product/BrandingWorkspace';
import { AccessMatrixWorkspace } from './product/AccessMatrixWorkspace';
import { PeopleWorkspace } from './product/PeopleWorkspace';
import { CrewAssignmentsWorkspace } from './product/CrewAssignmentsWorkspace';
import { CrewPlanningWorkspace } from './product/CrewPlanningWorkspace';
import { crewPlanningKeys } from './product/crew-planning-api';
import type { JSX } from 'react';
import { AcceptInvitationPage } from './product/AcceptInvitationPage';
import { RiskTemplateLibraryWorkspace } from './product/RiskTemplateLibraryWorkspace';
import { CriticalSparesWorkspace } from './product/CriticalSparesWorkspace';
import { AuditReadyWorkspace } from './product/AuditReadyWorkspace';
import { SurveyWorkspace } from './product/SurveyWorkspace';
import { ShipDemoJourney } from './product/ShipDemoJourney';
import { CommandDashboardWorkspace } from './product/CommandDashboardWorkspace';
import { RegulatoryScreensWorkspace } from './product/RegulatoryScreensWorkspace';
import { readRegulatoryRoute } from './product/regulatory-screens-api';
import { readCommandRoute } from './product/command-dashboard-api';
import { ExecutiveDashboardWorkspace } from './product/ExecutiveDashboardWorkspace';
import { AnalyticsReportsWorkspace } from './product/AnalyticsReportsWorkspace';
import { MetricCatalogWorkspace } from './product/MetricCatalogWorkspace';
import { DataReconciliationWorkspace } from './product/DataReconciliationWorkspace';
import { AppearanceControls } from './theme/AppearanceControls';
import { HelpCenterWorkspace } from './help/HelpCenterWorkspace';
import { SignInPage } from './identity/SignInPage';
import { ResetPasswordPage, VerifyEmailPage } from './identity/TokenPages';
import { AccountWorkspace } from './identity/AccountWorkspace';
import { IdentityAdminWorkspace } from './identity/IdentityAdminWorkspace';
import { VesselRegistryWorkspace } from './product/VesselRegistryWorkspace';
import { ClassificationWorkspace } from './product/ClassificationWorkspace';
import { PartCatalogWorkspace } from './product/PartCatalogWorkspace';
import { SupplierMasterWorkspace } from './product/SupplierMasterWorkspace';
import { PurchaseRequisitionWorkspace } from './product/PurchaseRequisitionWorkspace';
import { PurchaseRfqWorkspace } from './product/PurchaseRfqWorkspace';
import { PurchaseOrderWorkspace } from './product/PurchaseOrderWorkspace';
import { PurchaseLimitWorkspace } from './product/PurchaseLimitWorkspace';
import { StockLedgerWorkspace, StockLocationsWorkspace } from './product/StockWorkspace';
import { FinanceBudgetWorkspace } from './product/FinanceBudgetWorkspace';
import { FinanceInvoiceWorkspace } from './product/FinanceInvoiceWorkspace';
import { FinanceSettingsWorkspace } from './product/FinanceSettingsWorkspace';
import { SupplierPortalLinksWorkspace } from './product/SupplierPortalLinksWorkspace';
import { ApiKeysWorkspace } from './product/ApiKeysWorkspace';
import { AisMapWorkspace } from './product/AisMapWorkspace';
import { SupplierPortalPage } from './product/SupplierPortalPage';
import { PayrollAllotmentsWorkspace, PayrollExpensesWorkspace, PayrollWorkspace } from './product/PayrollWorkspace';
import { WageScalesWorkspace } from './product/WageScalesWorkspace';
import { TrainingTypeWorkspace } from './product/TrainingTypeWorkspace';
import { IntegrationProfileWorkspace } from './product/IntegrationProfileWorkspace';
import { TugWeatherWorkspace } from './product/TugWeatherWorkspace';
import { DueNoticeWorkspace } from './product/DueNoticeWorkspace';
import { DueNoticeDeliveries } from './product/DueNoticeDeliveries';
import { CredentialTypeWorkspace } from './product/CredentialTypeWorkspace';
import { EquipmentTypeWorkspace } from './product/EquipmentTypeWorkspace';
import { DigitalAssetsWorkspace } from './product/DigitalAssetsWorkspace';
import { VdrWorkspace } from './product/VdrWorkspace';
import { RemoteOperationsWorkspace } from './product/RemoteOperationsWorkspace';
import { CyberResilienceWorkspace } from './product/CyberResilienceWorkspace';
import { EmissionApplicabilityWorkspace } from './product/EmissionApplicabilityWorkspace';
import { AppraisalTemplatesWorkspace } from './product/AppraisalTemplatesWorkspace';
import { CrewAppraisalsWorkspace } from './product/CrewAppraisalsWorkspace';
import { MobileInboxWorkspace } from './product/MobileInbox';
import { MyProfileWorkspace, SelfServiceReviewsWorkspace } from './product/CrewSelfServiceWorkspace';
import { RiskStartersWorkspace } from './product/RiskStartersWorkspace';
import { MasterSmsReviewWorkspace } from './product/MasterSmsReviewWorkspace';
import { EmissionsWorkspace } from './product/EmissionsWorkspace';
import { EmissionFactorsWorkspace } from './product/EmissionFactorsWorkspace';
import { SetupChecklistWorkspace } from './product/SetupChecklistWorkspace';
import { CompanyListWorkspace } from './product/CompanyListWorkspace';
import { CompaniesWorkspace } from './product/CompaniesWorkspace';
import { PlatformAdminWorkspace } from './identity/PlatformAdminWorkspace';
type Connection = 'loading' | 'available' | 'error';
const content = localizedCopy("App_tsx_content");
export function App() {
    // UAT-DEPLOY-01: a signed-out visitor gets one full-page sign-in screen on every /app page.
    const path = window.location.pathname;
    // PO-UAT U-16/U-11: renamed Screen IDs, U-01 equivalents and the other vessel address form are rewritten (replaceState)
    // before sign-in, so the return address after sign-in is already the canonical one (route-registry.ts).
    if (path === '/app' || path.startsWith('/app/'))
        canonicalizeLocation();
    if (path === '/app' || path.startsWith('/app/'))
        return <SignInGate><AppRoutes /></SignInGate>;
    return <AppRoutes />;
}
type AppRouteRule = readonly [name: string, matches: (path: string) => boolean, render: (path: string) => JSX.Element];
const planningKey = (path: string) => crewPlanningKeys.find(key => path === `/app/${key}` || path.startsWith(`/app/${key}/`));
const crewPattern = /^\/app\/crew-roster\/([0-9a-fA-F-]{36})(?:\/crew-profile\/([0-9a-fA-F-]{36}))?\/?$/;
const crewFleetPattern = /^\/app\/(crew-roster|crew-certificates)\/?$/;
const compliancePattern = /^\/app\/(crew-certificates|training-position-matrix|safe-manning)\/([0-9a-fA-F-]{36})\/?$/;
// PO-UAT U-16/U-09: one ordered table of /app pages (first match wins). An address no rule matches is "not found",
// never "no access"; route-registry.ts rewrites other address forms to the one these rules and the pages read.
const appRoutes: readonly AppRouteRule[] = [
    // S10 WP-C DEV-120 ship buyer demo journey (read-only guide over existing screens).
    ['ShipDemoJourney', path => /^\/app\/ship-demo(?:\/|$)/.test(path), () => <ShipDemoJourney />],
    ['ShipOperationsWorkspace', path => /^\/app\/(fuel-bunker-log|port-activity-sof)(?:\/|$)/.test(path), () => <ShipOperationsWorkspace />],
    ['CertificateWorkspace', path => /^\/app\/(certificate-command-center|renewal-workflow)(?:\/|$)/.test(path), () => <CertificateWorkspace />],
    ['SurveyWorkspace', path => /^\/app\/(pre-survey-checklist|survey-planner)(?:\/|$)/.test(path), () => <SurveyWorkspace />],
    ['DailyReportWorkspace', path => /^\/app\/(noon-report|deck-daily-log|engine-daily-log)(?:\/|$)/.test(path), () => <DailyReportWorkspace />],
    ['AuditReadyWorkspace', path => /^\/app\/audit-ready(?:\/|$)/.test(path), () => <AuditReadyWorkspace />],
    // HELP-CENTER-01: page guide index; lists only guides of the caller's own granted pages.
    ['HelpCenterWorkspace', path => /^\/app\/help\/?$/.test(path), () => <HelpCenterWorkspace />],
    ['SystemHealthWorkspace', path => !!(path === '/app/system-health'), () => <SystemHealthWorkspace />],
    ['NotificationWorkspace', path => !!(path === '/app/notification-escalation'), () => <NotificationWorkspace />],
    ['ConflictCenterWorkspace', path => !!(path === '/app/offline-conflict-center'), () => <ConflictCenterWorkspace />],
    // OFF-09: offline policies as a customer setting (Altyapı).
    ['OfflinePolicySettingsWorkspace', path => /^\/app\/offline-policy-settings(?:\/new)?\/?$/.test(path), () => <OfflinePolicySettingsWorkspace />],
    // S11 WP-A DEV-070 pilot data reconciliation report and data owner sign-off.
    ['DataReconciliationWorkspace', path => /^\/app\/data-reconciliation\/[0-9a-fA-F-]{36}\/?$/.test(path), () => <DataReconciliationWorkspace />],
    ['TugReadinessWorkspace', path => /^\/app\/tug-(assignment|readiness|equipment-readiness|crew-readiness)(?:\/|$)/.test(path), () => <TugReadinessWorkspace />],
    // S8 WP-D DEV-087/088 towage plan and risk & briefing; DEV-107 fleet high-risk work.
    // S9 WP-D DEV-089/090/111 towage execution console, tug daily log and drydock planning.
    ['FieldOpsWorkspace', path => /^\/app\/(towage-execution|tug-daily-log|drydock-planning)(?:\/|$)/.test(path), () => <FieldOpsWorkspace />],
    // S10 WP-B DEV-091/092/119 tug operation history, offline tug operations and tug demo journey.
    ['TugOperationsWorkspace', path => /^\/app\/(tug-operation-history|tug-operations-offline|tug-demo-journey)(?:\/|$)/.test(path), () => <TugOperationsWorkspace />],
    ['TowageWorkspace', path => /^\/app\/towage-(plan|risk-briefing)(?:\/|$)/.test(path), () => <TowageWorkspace />],
    ['HighRiskWorkWorkspace', path => /^\/app\/high-risk-work(?:\/|$)/.test(path), () => <HighRiskWorkWorkspace />],
    // S9 WP-B DEV-060/061 safety events, investigation and action tracking.
    ['SafetyEventsWorkspace', path => /^\/app\/safety-events(?:\/|$)/.test(path), () => <SafetyEventsWorkspace />],
    // SCREENS-REMAINING-A: 61.01 confidential channel over the safety event flow and its identity vault.
    ['ConfidentialReportingWorkspace', path => /^\/app\/confidential-reporting(?:\/|$)/.test(path), () => <ConfidentialReportingWorkspace />],
    // SCREENS-REPORTS: 13.05 executive-dashboard, 55.01 report library/run and metric catalog (read-only).
    // SCREENS-COMPLIANCE-1: 13.05 compliance, code library and change screens over one server read.
    ['RegulatoryScreensWorkspace', path => !!(readRegulatoryRoute(path).screen), () => <RegulatoryScreensWorkspace />],
    // SCREENS-COMMAND: 13.05 screens 5-14, 68 and 126 (read-only command and role screens over one server read).
    // UXF-05: the integration hub opens on the integration profile grid (before the command dashboard that owned it).
    ['IntegrationProfileWorkspace', path => /^\/app\/integration-hub(?:\/|$)/.test(path), () => <IntegrationProfileWorkspace />],
    ['CommandDashboardWorkspace', path => !!(readCommandRoute(path).screen), () => <CommandDashboardWorkspace />],
    ['ExecutiveDashboardWorkspace', path => /^\/app\/executive-dashboard(?:\/|$)/.test(path), () => <ExecutiveDashboardWorkspace />],
    ['AnalyticsReportsWorkspace', path => /^\/app\/analytics-reports(?:\/|$)/.test(path), () => <AnalyticsReportsWorkspace />],
    ['MetricCatalogWorkspace', path => /^\/app\/metric-catalog(?:\/|$)/.test(path), () => <MetricCatalogWorkspace />],
    // S10 WP-A DEV-065 data trust center and DEV-113 industry assurance (SIRE 2.0 synthetic schema).
    ['DataTrustCenterWorkspace', path => /^\/app\/data-trust-center(?:\/|$)/.test(path), () => <DataTrustCenterWorkspace />],
    ['IndustryAssuranceWorkspace', path => /^\/app\/industry-assurance(?:\/|$)/.test(path), () => <IndustryAssuranceWorkspace />],
    ['TugWorkspace', path => /^\/app\/tug-(command|job-board|job-intake|job-detail)(?:\/|$)/.test(path), () => <TugWorkspace />],
    ['TechnicalWorkspace', path => /^\/app\/(equipment-hierarchy|maintenance-plan)\//.test(path), () => <TechnicalWorkspace />],
    ['DefectWorkspace', path => /^\/app\/defects(?:\/|$)/.test(path), () => <DefectWorkspace />],
    ['DepartureReadinessWorkspace', path => /^\/app\/departure-signoff(?:\/|$)/.test(path), () => <DepartureReadinessWorkspace />],
    ['RegulatoryReviewWorkspace', path => /^\/app\/regulatory-review(?:\/|$)/.test(path), () => <RegulatoryReviewWorkspace />],
    ['SafetyScreensWorkspace', path => /^\/app\/(safety-inbox|safety-workspace|safety-command|dpa-bridge|masters-command|emergency-readiness|safety-barrier-health|safety-intelligence|safety-performance|fleet-control-tower|fleet-risk-clusters|fleet-learning|my-safety-impact|control-effectiveness)(?:\/|$)/.test(path), () => <SafetyScreensWorkspace />],
    ['ManagementReviewWorkspace', path => /^\/app\/management-(review|governance)(?:\/|$)/.test(path), () => <ManagementReviewWorkspace />],
    ['IntegrationDefinitionWorkspace', path => /^\/app\/(connector-catalog|integration-mapping)(?:\/|$)/.test(path), () => <IntegrationDefinitionWorkspace />],
    // SCREENS-REMAINING-B
    ['RecommendationInboxWorkspace', path => /^\/app\/recommendation-inbox(?:\/|$)/.test(path), () => <RecommendationInboxWorkspace />],
    ['RuleTrialWorkspace', path => /^\/app\/future-regulation-sandbox(?:\/|$)/.test(path), () => <RuleTrialWorkspace />],
    // RAD-012: emission regulation applicability (Uyum › Mevzuat).
    ['EmissionApplicabilityWorkspace', path => /^\/app\/emission-applicability(?:\/|$)/.test(path), () => <EmissionApplicabilityWorkspace />],
    ['MasterSmsReviewWorkspace', path => /^\/app\/master-sms-review(?:\/|$)/.test(path), () => <MasterSmsReviewWorkspace />],
    ['EmissionsWorkspace', path => /^\/app\/emissions(?:\/|$)/.test(path), () => <EmissionsWorkspace />],
    ['EmissionFactorsWorkspace', path => /^\/app\/emission-factors(?:\/|$)/.test(path), () => <EmissionFactorsWorkspace />],
    ['CrewAppraisalsWorkspace', path => /^\/app\/crew-appraisals(?:\/|$)/.test(path), () => <CrewAppraisalsWorkspace />],
    ['MyProfileWorkspace', path => /^\/app\/my-profile\/?$/.test(path), () => <MyProfileWorkspace />],
    ['SelfServiceReviewsWorkspace', path => /^\/app\/self-service-reviews\/?$/.test(path), () => <SelfServiceReviewsWorkspace />],
    ['RiskStartersWorkspace', path => /^\/app\/risk-starters\/?$/.test(path), () => <RiskStartersWorkspace />],
    ['AppraisalTemplatesWorkspace', path => /^\/app\/appraisal-templates(?:\/|$)/.test(path), () => <AppraisalTemplatesWorkspace />],
    ['RecognitionWorkspace', path => /^\/app\/recognition-review(?:\/|$)/.test(path), () => <RecognitionWorkspace />],
    // IDEAS-RISK (PO UAT 05.12.2026 U-01)
    ['IdeasWorkspace', path => /^\/app\/idea-(inbox|new|evaluation|benefit|history)(?:\/|$)/.test(path), () => <IdeasWorkspace />],
    ['HrTalentWorkspace', path => /^\/app\/(position-definitions|training-plan|crew-qualification-review|crew-hr-dashboard)(?:\/|$)/.test(path), () => <HrTalentWorkspace />],
    ['RewardWorkspace', path => /^\/app\/reward-and-incentive(?:\/|$)/.test(path), () => <RewardWorkspace />],
    ['RiskReviewWorkspace', path => /^\/app\/risk-(register|periodic-review|control-matrix)(?:\/|$)/.test(path), () => <RiskReviewWorkspace />],
    ['ActionRegisterWorkspace', path => /^\/app\/action-plan(?:\/|$)/.test(path), () => <ActionRegisterWorkspace />],
    // UAT5 design 004: the cross-type safety record list.
    ['SafetyRegisterWorkspace', path => /^\/app\/safety-register(?:\/|$)/.test(path), () => <SafetyRegisterWorkspace />],
    ['WorkflowWorkspace', path => /^\/app\/workflow-engine(?:\/|$)/.test(path), () => <WorkflowWorkspace />],
    ['ManagementOfChangeWorkspace', path => /^\/app\/management-of-change(?:\/|$)/.test(path), () => <ManagementOfChangeWorkspace />],
    ['PermitToWorkWorkspace', path => /^\/app\/ptw-(?:center|application|hazard-controls|isolation|gas-check|approval|closeout)\/?$/.test(path), () => <PermitToWorkWorkspace />],
    ['TechnicalScreensWorkspace', path => /^\/app\/(technical-workspace|asset-reliability|job-pool|maintenance-history|running-hours-meter|condition-monitoring|reliability-analytics|spare-parts-catalog|inventory-stock|supplier-order-tracking|equipment-component-profile|qr-asset-scan)(?:\/|$)|^\/app\/(equipment-hierarchy|maintenance-plan)\/?$/.test(path), () => <TechnicalScreensWorkspace />],
    ['PmsCommandCenterWorkspace', path => /^\/app\/pms-command-center(?:\/|$)/.test(path), () => <PmsCommandCenterWorkspace />],
    ['ServiceReportWorkspace', path => /^\/app\/service-engineer-report(?:\/|$)/.test(path), () => <ServiceReportWorkspace />],
    ['VoiceEventDraftWorkspace', path => /^\/app\/voice-event-draft(?:\/|$)/.test(path), () => <VoiceEventDraftWorkspace />],
    ['UatWorkspace', path => /^\/app\/role-uat(?:\/|$)/.test(path), () => <UatWorkspace />],
    ['PilotGateWorkspace', path => /^\/app\/pilot-gate(?:\/|$)/.test(path), () => <PilotGateWorkspace />],
    ['PilotProgramWorkspace', path => /^\/app\/pilot-program(?:\/|$)/.test(path), () => <PilotProgramWorkspace />],
    // IDENTITY-LOCAL-01: built-in sign-in and the pages opened from e-mailed links (token in the fragment).
    ['SignInPage', path => /^\/app\/sign-in\/?$/.test(path), () => <SignInPage />],
    ['ResetPasswordPage', path => /^\/app\/reset-password\/?$/.test(path), () => <ResetPasswordPage />],
    ['VerifyEmailPage', path => /^\/app\/verify-email\/?$/.test(path), () => <VerifyEmailPage />],
    ['AccountWorkspace', path => /^\/app\/account(?:\/|$)/.test(path), () => <AccountWorkspace />],
    ['IdentityAdminWorkspace', path => /^\/app\/identity-admin(?:\/|$)/.test(path), () => <IdentityAdminWorkspace />],
    // MD-01: vessel and tug definitions (list, new, record, edit).
    ['VesselRegistryWorkspace', path => /^\/app\/vessel-registry(?:\/|$)/.test(path), () => <VesselRegistryWorkspace />],
    // MD-02: fleet groups and the vessel type catalog (Tanımlamalar).
    ['FleetGroupsWorkspace', path => /^\/app\/fleet-groups(?:\/|$)/.test(path), () => <ClassificationWorkspace resource="fleet-groups" />],
    ['VesselTypesWorkspace', path => /^\/app\/vessel-types(?:\/|$)/.test(path), () => <ClassificationWorkspace resource="vessel-types" />],
    // MD-04: the tenant part catalog (Tanımlamalar).
    ['PartCatalogWorkspace', path => /^\/app\/part-catalog(?:\/|$)/.test(path), () => <PartCatalogWorkspace />],
    // NP-12: suppliers, stock and purchasing.
    ['SupplierMasterWorkspace', path => /^\/app\/supplier-master(?:\/|$)/.test(path), () => <SupplierMasterWorkspace />],
    ['StockLedgerWorkspace', path => /^\/app\/stock-ledger(?:\/|$)/.test(path), () => <StockLedgerWorkspace />],
    ['StockLocationsWorkspace', path => /^\/app\/stock-locations(?:\/|$)/.test(path), () => <StockLocationsWorkspace />],
    ['PurchaseRequisitionWorkspace', path => /^\/app\/purchase-requisitions(?:\/|$)/.test(path), () => <PurchaseRequisitionWorkspace />],
    ['PurchaseRfqWorkspace', path => /^\/app\/purchase-rfqs(?:\/|$)/.test(path), () => <PurchaseRfqWorkspace />],
    ['PurchaseOrderWorkspace', path => /^\/app\/purchase-orders(?:\/|$)/.test(path), () => <PurchaseOrderWorkspace />],
    ['PurchaseLimitWorkspace', path => /^\/app\/purchase-approval-limits(?:\/|$)/.test(path), () => <PurchaseLimitWorkspace />],
    // NP-13: finance (budgets, invoices with payments, settings) and the supplier portal.
    ['FinanceBudgetWorkspace', path => /^\/app\/finance-budgets(?:\/|$)/.test(path), () => <FinanceBudgetWorkspace />],
    ['FinanceInvoiceWorkspace', path => /^\/app\/finance-invoices(?:\/|$)/.test(path), () => <FinanceInvoiceWorkspace />],
    ['FinanceSettingsWorkspace', path => /^\/app\/finance-settings(?:\/|$)/.test(path), () => <FinanceSettingsWorkspace />],
    ['SupplierPortalLinksWorkspace', path => /^\/app\/supplier-portal-links(?:\/|$)/.test(path), () => <SupplierPortalLinksWorkspace />],
    // NP-08 read-only API keys; NP-15 AIS positions and map.
    ['ApiKeysWorkspace', path => /^\/app\/api-keys(?:\/|$)/.test(path), () => <ApiKeysWorkspace />],
    ['AisMapWorkspace', path => /^\/app\/ais-map(?:\/|$)/.test(path), () => <AisMapWorkspace />],
    // NP-13: the public supplier portal (no sign-in; the link secret is in the address fragment).
    ['SupplierPortalPage', path => /^\/app\/supplier-portal\/?$/.test(path), () => <SupplierPortalPage />],
    // NP-14: payroll (monthly pay accounts, crew expenses, allotments) and wage scales.
    ['PayrollWorkspace', path => /^\/app\/payroll(?:\/|$)/.test(path), () => <PayrollWorkspace />],
    ['PayrollExpensesWorkspace', path => /^\/app\/payroll-expenses(?:\/|$)/.test(path), () => <PayrollExpensesWorkspace />],
    ['PayrollAllotmentsWorkspace', path => /^\/app\/payroll-allotments(?:\/|$)/.test(path), () => <PayrollAllotmentsWorkspace />],
    ['WageScalesWorkspace', path => /^\/app\/wage-scales(?:\/|$)/.test(path), () => <WageScalesWorkspace />],
    // MD-03: the tenant training type catalog (Tanımlamalar).
    ['TugWeatherWorkspace', path => /^\/app\/tug-weather(?:\/|$)/.test(path), () => <TugWeatherWorkspace />],
    ['CredentialTypeWorkspace', path => /^\/app\/credential-types(?:\/|$)/.test(path), () => <CredentialTypeWorkspace />],
    ['TrainingTypeWorkspace', path => /^\/app\/training-types(?:\/|$)/.test(path), () => <TrainingTypeWorkspace />],
    // NP-03: due date reminder rules and what became of every reminder.
    ['DueNoticeDeliveries', path => /^\/app\/due-notices\/deliveries\/?$/.test(path), () => <DueNoticeDeliveries />],
    ['DueNoticeWorkspace', path => /^\/app\/due-notices(?:\/|$)/.test(path), () => <DueNoticeWorkspace />],
    // NP-07: the mobile approval inbox.
    ['MobileInboxWorkspace', path => /^\/app\/approval-inbox\/?$/.test(path), () => <MobileInboxWorkspace />],
    // MD-03: the tenant equipment type catalog (Tanımlamalar).
    ['EquipmentTypeWorkspace', path => /^\/app\/equipment-types(?:\/|$)/.test(path), () => <EquipmentTypeWorkspace />],
    // RAD-005: the fleet digital infrastructure inventory (list, new, record, edit).
    ['DigitalAssetsWorkspace', path => /^\/app\/digital-assets(?:\/|$)/.test(path), () => <DigitalAssetsWorkspace />],
    ['VdrWorkspace', path => /^\/app\/vdr(?:\/|$)/.test(path), () => <VdrWorkspace />],
    // RAD-008-S1: a vessel's remote operation profile, event log and intervention queue (?vessel=, /<intervention>?vessel=).
    ['RemoteOperationsWorkspace', path => /^\/app\/remote-operations(?:\/|$)/.test(path), () => <RemoteOperationsWorkspace />],
    // RAD-003-B: the fleet cyber resilience center (overview, restore tests).
    ['CyberResilienceWorkspace', path => /^\/app\/cyber-resilience(?:\/|$)/.test(path), () => <CyberResilienceWorkspace />],
    // SET-01: first-time setup checklist (Altyapı).
    ['SetupChecklistWorkspace', path => /^\/app\/setup-checklist\/?$/.test(path), () => <SetupChecklistWorkspace />],
    ['CompanyList:ports', path => /^\/app\/ports(?:\/|$)/.test(path), () => <CompanyListWorkspace page="ports" />],
    ['CompanyList:suppliers', path => /^\/app\/suppliers(?:\/|$)/.test(path), () => <CompanyListWorkspace page="suppliers" />],
    ['CompanyList:ptw-work-types', path => /^\/app\/ptw-work-types(?:\/|$)/.test(path), () => <CompanyListWorkspace page="ptw-work-types" />],
    ['CompanyList:required-certificates', path => /^\/app\/required-certificates(?:\/|$)/.test(path), () => <CompanyListWorkspace page="required-certificates" />],
    ['PlatformAdminWorkspace', path => /^\/app\/platform-admin(?:\/|$)/.test(path), () => <PlatformAdminWorkspace />],
    // USER-ADMIN-02: invitation acceptance; reached only through an invitation link, never a navigation destination.
    ['AcceptInvitationPage', path => /^\/app\/accept-invitation\/?$/.test(path), () => <AcceptInvitationPage />],
    ['PeopleWorkspace', path => /^\/app\/people-workspace(?:\/|$)/.test(path), () => <PeopleWorkspace />],
    ['CrewAssignmentsWorkspace', path => /^\/app\/crew-assignments(?:\/|$)/.test(path), () => <CrewAssignmentsWorkspace />],
    ['UserAdminWorkspace', path => /^\/app\/user-admin(?:\/|$)/.test(path), () => <UserAdminWorkspace />],
    ['ParameterWorkspace', path => /^\/app\/tenant-configuration(?:\/|$)/.test(path), () => <ParameterWorkspace />],
    ['TenantDefinitionsWorkspace', path => /^\/app\/(?:system-lookups|dynamic-fields)(?:\/|$)/.test(path), () => <TenantDefinitionsWorkspace />],
    ['ReportCenterWorkspace', path => /^\/app\/(?:report-builder|saved-reports|scheduled-reports)(?:\/|$)/.test(path), () => <ReportCenterWorkspace />],
    ['BrandingWorkspace', path => /^\/app\/system-branding(?:\/|$)/.test(path), () => <BrandingWorkspace />],
    ['AccessMatrixWorkspace', path => /^\/app\/(?:permission-matrix|user-groups|users-mfa)(?:\/|$)/.test(path), () => <AccessMatrixWorkspace />],
    ['DocumentCompareWorkspace', path => /^\/app\/document-compare(?:\/|$)/.test(path), () => <DocumentCompareWorkspace />],
    ['WorkOrderWorkspace', path => /^\/app\/work-order-center(?:\/|$)/.test(path), () => <WorkOrderWorkspace />],
    ['DowntimeWorkspace', path => /^\/app\/operational-downtime(?:\/|$)/.test(path), () => <DowntimeWorkspace />],
    ['RiskAssessmentWorkspace', path => /^\/app\/risk-assessment(?:\/|$)/.test(path), () => <RiskAssessmentWorkspace />],
    ['RiskTemplateLibraryWorkspace', path => /^\/app\/risk-template-library(?:\/|$)/.test(path), () => <RiskTemplateLibraryWorkspace />],
    ['CriticalSparesWorkspace', path => /^\/app\/critical-spares(?:\/|$)/.test(path), () => <CriticalSparesWorkspace />],
    ['ImportWorkspace', path => /^\/app\/excel-migration\/([0-9a-fA-F-]{36})\/?$/.test(path), path => { const vessel = /^\/app\/excel-migration\/([0-9a-fA-F-]{36})/.exec(path)![1]; return <ImportWorkspace key={vessel} vessel={vessel}/>; }],
    // SCREENS-CREW: the crew and competence screens of 13.05 at their own Screen ID routes.
    ['CrewPlanningWorkspace', path => !!planningKey(path), path => <CrewPlanningWorkspace screen={planningKey(path)!} />],
    // UX-PEOPLE-GRID: without a vessel these two pages list the records of every vessel the reader may see.
    ['CrewFleetWorkspace', path => crewFleetPattern.test(path), path => <CrewFleetWorkspace view={crewFleetPattern.exec(path)![1] === 'crew-roster' ? 'roster' : 'certificates'}/>],
    ['CrewWorkspace', path => crewPattern.test(path), path => { const crew = crewPattern.exec(path)!; return <CrewWorkspace key={`${crew[1]}:${crew[2] ?? ''}`} vessel={crew[1]} assignment={crew[2]}/>; }],
    // S7 WP-A: crew certificates (DEV-048), training-position matrix (DEV-049), Safe Manning (DEV-050).
    ['CrewComplianceWorkspace', path => compliancePattern.test(path), path => { const compliance = compliancePattern.exec(path)!; return <CrewComplianceWorkspace key={`${compliance[1]}:${compliance[2]}`} view={compliance[1] === 'crew-certificates' ? 'certificates' : compliance[1] === 'training-position-matrix' ? 'matrix' : 'safe-manning'} vessel={compliance[2]}/>; }],
    // ProductApp tabs: /app, companies, fleet, today, sources, requirements, audit.
    // MD-03: Tanımlamalar › Şirketler is a grid-first page of its own (list, /new, /<id>, /<id>/edit).
    ['CompaniesWorkspace', path => /^\/app\/companies(?:\/|$)/.test(path), () => <CompaniesWorkspace />],
    ['ProductApp', path => /^\/app(?:\/(?:companies|fleet|today|sources|requirements|audit)(?:\/.*)?)?\/?$/.test(path), () => <ProductApp />],
];
/** Name of the page an /app address opens, or null when no page matches (exported for the route tests). */
export function matchAppRoute(path: string): string | null {
    return appRoutes.find(([, matches]) => matches(path))?.[0] ?? null;
}
/** The page element an /app address renders, or null when no page matches (exported for the shell coverage test). */
export function appRouteElement(path: string): JSX.Element | null {
    const rule = appRoutes.find(([, matches]) => matches(path));
    return rule ? rule[2](path) : null;
}
function AppRoutes() {
    const path = window.location.pathname;
    if (path !== '/app' && !path.startsWith('/app/'))
        return path.replace(/\/$/, '') === '/agents' ? <AgentsDashboard /> : <ExistingApp />;
    return <InPlaceAppRoutes />;
}
// PO 06.12: /app pages open in place (app-navigation.ts); each in-place navigation mounts the page fresh.
function InPlaceAppRoutes() {
    const { generation } = useAppLocation(matchAppRoute);
    const resolution = canonicalizeLocation();
    if (resolution.kind === 'pick-vessel')
        return <RouteVesselPicker key={`${generation}:${window.location.pathname}`} screen={resolution.id} target={resolution.target} />;
    const current = window.location.pathname;
    const rule = resolution.kind === 'screen' ? appRoutes.find(([, matches]) => matches(current)) : undefined;
    return <Fragment key={`${generation}:${rule?.[0] ?? 'none'}`}>{rule ? rule[2](current) : <RouteNotFound />}</Fragment>;
}
export function ExistingApp() {
    const [language, setLanguage] = useAppLanguage();
    const [connection, setConnection] = useState<Connection>('loading');
    const [attempt, setAttempt] = useState(0);
    const t = content[language];
    useEffect(() => {
        document.title = `POSEIDON · ${content[language].page}`;
    }, [language]);
    useEffect(() => {
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 10000);
        let current = true;
        getSystemStatus(controller.signal)
            .then(() => { if (current)
            setConnection('available'); })
            .catch(() => { if (current)
            setConnection('error'); })
            .finally(() => clearTimeout(timeout));
        return () => { current = false; clearTimeout(timeout); controller.abort(); };
    }, [attempt]);
    const retry = () => { setConnection('loading'); setAttempt(value => value + 1); };
    return (<div className="app-shell">
      <a className="skip-link" href="#main">{t.skip}</a>
      <aside className="sidebar" aria-label="POSEIDON">
        <a className="brand" href="#main" aria-label="POSEIDON"><span className="brand-mark" aria-hidden="true">P<span /></span><span>POSEIDON<small>{presentationLabel(language, 'maritimePlatform')}</small></span></a>
        <div className="sidebar-rule"/>
        <div className="sidebar-section">{presentationLabel(language, 'workspaceCaption')}</div>
        <a className="nav-item" href="#main" aria-current="page"><span aria-hidden="true">◈</span>{t.page}</a>
        <a className="nav-item" href="/app">{localizedText(language, "pairs.m_dcf657183d7745b8")}</a>
        <a className="nav-item" href="/agents">{localizedText(language, "pairs.m_7c98a73bc97d1a74")}</a>
        <div className="sidebar-bottom"><span className="compass" aria-hidden="true">✧</span><p>{t.phase}</p><small><bdi dir="ltr">v0.1</bdi> · {presentationLabel(language, 'developmentCaption')}</small></div>
      </aside>
      <div className="workspace">
        <header className="topbar"><span className="breadcrumb">POSEIDON <span aria-hidden="true">/</span> {t.page}</span><div className="topbar-actions"><AppearanceControls language={language} /><span className="environment"><span />{t.environment}</span><LanguageSelector locale={language} onChange={setLanguage} /></div></header>
        <main id="main" tabIndex={-1}>
          <div className="page-heading"><p className="eyebrow">{t.eyebrow}</p><h1>{t.heading}</h1><p className="intro">{t.intro}</p></div>
          <section className={`connection-card connection-${connection}`} aria-labelledby="connection-title" data-testid="connection-card" data-state={connection}>
            <div className="connection-top"><span className={`connection-icon ${connection === 'loading' ? 'spinning' : ''}`} aria-hidden="true">{connection === 'loading' ? '◌' : connection === 'available' ? '↗' : '!'}</span><span className="card-tag">API / HTTP</span></div>
            <div role="status" aria-live="polite" aria-atomic="true"><h2 id="connection-title">{t[connection]}</h2><p className="connection-detail">{connection === 'loading' ? t.loadingDetail : connection === 'available' ? t.availableDetail : t.errorDetail}</p></div>
            <div className="endpoint"><span>{t.endpoint}</span><code>/api/v1/system/status</code></div>
            <Button className="primary-button" type="button" onClick={retry} disabled={connection === 'loading'} data-testid="connection-retry">{connection === 'loading' ? t.loading : connection === 'error' ? t.retry : t.check}<span aria-hidden="true">↻</span></Button>
          </section>
          <div className="context-grid"><section className="scope-note" aria-labelledby="scope-title"><span className="info-mark" aria-hidden="true">i</span><div><h2 id="scope-title">{t.technical}</h2><p>{t.scope}</p></div></section><section className="contract" aria-labelledby="contract-title"><h2 id="contract-title">{t.protocol}</h2><p>{t.expected}</p><code>poseidon <span>/</span> available</code></section></div>
          <div className="phase-note"><span aria-hidden="true">↳</span><p><strong>{t.phase}.</strong> {t.phaseDetail}</p></div>
        </main>
        <footer><span>{t.footer}</span><span className="footer-marker" aria-hidden="true"><bdi dir="ltr">01</bdi> / {presentationLabel(language, 'foundationCaption')}</span></footer>
      </div>
    </div>);
}
