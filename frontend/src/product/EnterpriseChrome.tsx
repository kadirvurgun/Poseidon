import { useTenantBranding } from './tenant-branding';
import { LanguageSelector } from "../components/LanguageSelector";
import { presentationLabel } from '../i18n/labels';
import { localizedLabel, localizedText, sourceText } from "../i18n/messages";
import { type Locale as AppLocale } from "../i18n";
import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { createPortal } from 'react-dom';
import { PoseidonMark } from './PoseidonMark';
import { MessageCircleQuestion, Anchor, ArrowLeft, BookOpen, Building2, CircleHelp, Bell, ClipboardList, FileCheck2, FolderCheck, Gauge, LayoutDashboard, Menu, Search, ShieldCheck, Ship, SlidersHorizontal, UserCog, Users, Wrench, Upload, Waves, X } from 'lucide-react';
import type { LucideIcon } from 'lucide-react';
import { Button } from '../components/ui/button';
import type { Session } from './directory-contract';
import { WorkspaceContextBar } from './WorkspaceContextBar';
import { forgetVessel, setVesselOwner, useRememberedVessel } from './vessel-context-store';
import { vesselContextHref } from './WorkspaceVesselSwitcher';
import { replaceTo } from './app-navigation';
import { WorkspaceRoleNavigation } from './WorkspaceRoleNavigation';
import type { RoleLensProjection } from './WorkspaceRoleNavigation';
import { WorkspaceSearch } from './WorkspaceSearch';
import { NoticeBell } from './NoticeBell';
import { takeRootEntry, useEnterpriseNavigation } from './enterprise-navigation';
import { enterpriseFocusTargets } from './enterprise-focus';
import { useNarrowScreen, EnterpriseSidebarNav, MenuPageBar, type LocalView } from './EnterpriseSidebarNav';
import { menuGroup, menuPlace, menuViews, screenMenuKey, visibleMenu, type MenuPlacement, type VesselKind } from './menu-v2';
import { menuOwner, readFavorites, rememberRecentPage, toggleFavorite } from './menu-prefs';
import { dashboardKeys, dashboardRedirect, roleHome, withoutOtherDashboards } from './role-home';
import { commandScopes } from './command-dashboard-api';
import { PageViews } from './PageViews';
import { menuBadges, useInboxBadge, useWorkspaceBadges } from './workspace-badges';
import { menuSynonyms } from './route-aliases';
import type { PaletteScreen } from './WorkspaceSearch';
import { rememberRecentScreen } from './recent-screens';
import { AppearanceControls } from '../theme/AppearanceControls';
import { UserMenu } from './UserMenu';
import '../identity/identity.css';
import './sign-in.css';
import { HelpPanel } from '../help/HelpPanel';
import { CopilotChatDrawer, CopilotChatToggle } from './CopilotChat';
import { copilotChat, forgetCopilotChats, setActiveChatOwner, useCopilotChat } from './copilot-chat-store';
import { loadAiSettingsOnce } from './ai-translation-api';
import { preloadHelp } from '../help/help-content';
import { localizedCopy } from '../i18n/messages';
import './enterprise.css';
import './design-shell.css';
import './enterprise-rail.css';
import './app-shell.css';
import './control-alignment.css';
const labels: Record<string, {
    tr: string;
    en: string;
    icon: LucideIcon;
    group: string;
}> = {
    'operational-downtime': { tr: sourceText("tr", "pairs.m_0208af14c2c3282e"), en: sourceText("en", "pairs.m_0208af14c2c3282e"), icon: Gauge, group: 'operations' },
    'risk-assessment': { tr: sourceText("tr", "pairs.m_2ba46e791f65fb5f"), en: sourceText("en", "pairs.m_2ba46e791f65fb5f"), icon: ShieldCheck, group: 'operations' },
    'risk-template-library': { tr: sourceText("tr", "pairs.m_c086860d120fa851"), en: sourceText("en", "pairs.m_c086860d120fa851"), icon: FolderCheck, group: 'assurance' },
    'departure-signoff': { tr: sourceText("tr", "pairs.m_9d2a4c6e8f0b1d35"), en: sourceText("en", "pairs.m_9d2a4c6e8f0b1d35"), icon: ShieldCheck, group: 'operations' },
    'regulatory-review': { tr: sourceText("tr", "pairs.m_3c8e1f5a7b2d9e40"), en: sourceText("en", "pairs.m_3c8e1f5a7b2d9e40"), icon: FolderCheck, group: 'assurance' },
    'safety-inbox': { tr: sourceText("tr", "pairs.m_1305000000000101"), en: sourceText("en", "pairs.m_1305000000000101"), icon: ShieldCheck, group: 'assurance' },
    'safety-workspace': { tr: sourceText("tr", "pairs.m_1305000000000102"), en: sourceText("en", "pairs.m_1305000000000102"), icon: ShieldCheck, group: 'assurance' },
    'safety-command': { tr: sourceText("tr", "pairs.m_1305000000000103"), en: sourceText("en", "pairs.m_1305000000000103"), icon: ShieldCheck, group: 'assurance' },
    'dpa-bridge': { tr: sourceText("tr", "pairs.m_1305000000000104"), en: sourceText("en", "pairs.m_1305000000000104"), icon: ShieldCheck, group: 'assurance' },
    'masters-command': { tr: sourceText("tr", "pairs.m_1305000000000105"), en: sourceText("en", "pairs.m_1305000000000105"), icon: ShieldCheck, group: 'assurance' },
    'management-of-change': { tr: sourceText("tr", "pairs.m_1305000000000106"), en: sourceText("en", "pairs.m_1305000000000106"), icon: ShieldCheck, group: 'assurance' },
    'emergency-readiness': { tr: sourceText("tr", "pairs.m_1305000000000107"), en: sourceText("en", "pairs.m_1305000000000107"), icon: ShieldCheck, group: 'assurance' },
    'safety-barrier-health': { tr: sourceText("tr", "pairs.m_1305000000000108"), en: sourceText("en", "pairs.m_1305000000000108"), icon: ShieldCheck, group: 'assurance' },
    'safety-intelligence': { tr: sourceText("tr", "pairs.m_1305000000000109"), en: sourceText("en", "pairs.m_1305000000000109"), icon: ShieldCheck, group: 'assurance' },
    'safety-performance': { tr: sourceText("tr", "pairs.m_130500000000010a"), en: sourceText("en", "pairs.m_130500000000010a"), icon: ShieldCheck, group: 'assurance' },
    'fleet-control-tower': { tr: sourceText("tr", "pairs.m_130500000000010b"), en: sourceText("en", "pairs.m_130500000000010b"), icon: ShieldCheck, group: 'assurance' },
    'fleet-risk-clusters': { tr: sourceText("tr", "pairs.m_130500000000010c"), en: sourceText("en", "pairs.m_130500000000010c"), icon: ShieldCheck, group: 'assurance' },
    'fleet-learning': { tr: sourceText("tr", "pairs.m_130500000000010d"), en: sourceText("en", "pairs.m_130500000000010d"), icon: ShieldCheck, group: 'assurance' },
    'my-safety-impact': { tr: sourceText("tr", "pairs.m_130500000000010e"), en: sourceText("en", "pairs.m_130500000000010e"), icon: ShieldCheck, group: 'assurance' },
    'technical-workspace': { tr: sourceText("tr", "pairs.m_1305000000000001"), en: sourceText("en", "pairs.m_1305000000000001"), icon: Wrench, group: 'operations' },
    'asset-reliability': { tr: sourceText("tr", "pairs.m_130500000000000a"), en: sourceText("en", "pairs.m_130500000000000a"), icon: Gauge, group: 'operations' },
    'job-pool': { tr: sourceText("tr", "pairs.m_1305000000000002"), en: sourceText("en", "pairs.m_1305000000000002"), icon: ClipboardList, group: 'operations' },
    'maintenance-history': { tr: sourceText("tr", "pairs.m_1305000000000003"), en: sourceText("en", "pairs.m_1305000000000003"), icon: FolderCheck, group: 'operations' },
    'running-hours-meter': { tr: sourceText("tr", "pairs.m_1305000000000005"), en: sourceText("en", "pairs.m_1305000000000005"), icon: Gauge, group: 'operations' },
    'condition-monitoring': { tr: sourceText("tr", "pairs.m_1305000000000008"), en: sourceText("en", "pairs.m_1305000000000008"), icon: Gauge, group: 'operations' },
    'reliability-analytics': { tr: sourceText("tr", "pairs.m_130500000000000b"), en: sourceText("en", "pairs.m_130500000000000b"), icon: Gauge, group: 'operations' },
    'spare-parts-catalog': { tr: sourceText("tr", "pairs.m_1305000000000006"), en: sourceText("en", "pairs.m_1305000000000006"), icon: ClipboardList, group: 'operations' },
    'inventory-stock': { tr: sourceText("tr", "pairs.m_1305000000000007"), en: sourceText("en", "pairs.m_1305000000000007"), icon: ClipboardList, group: 'operations' },
    'supplier-order-tracking': { tr: sourceText("tr", "pairs.m_1305000000000009"), en: sourceText("en", "pairs.m_1305000000000009"), icon: ClipboardList, group: 'operations' },
    'pms-command-center': { tr: sourceText("tr", "pairs.m_8c3e1f0a5d2b7c41"), en: sourceText("en", "pairs.m_8c3e1f0a5d2b7c41"), icon: Gauge, group: 'operations' },
    'service-engineer-report': { tr: sourceText("tr", "pairs.m_8c3e1f0a5d2b7c42"), en: sourceText("en", "pairs.m_8c3e1f0a5d2b7c42"), icon: FileCheck2, group: 'operations' },
    'safety-events': { tr: sourceText("tr", "pairs.m_8a32195b2423b0ae"), en: sourceText("en", "pairs.m_8a32195b2423b0ae"), icon: ShieldCheck, group: 'assurance' },
    'command-center': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2401"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2401"), icon: Gauge, group: 'operations' },
    'production-home': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2402"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2402"), icon: LayoutDashboard, group: 'operations' },
    'command-bridge': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2403"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2403"), icon: Anchor, group: 'operations' },
    'fleet-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2404"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2404"), icon: Ship, group: 'operations' },
    'vessel-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2405"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2405"), icon: Ship, group: 'operations' },
    'master-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2406"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2406"), icon: Anchor, group: 'operations' },
    'dpa-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2407"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2407"), icon: ShieldCheck, group: 'operations' },
    'chief-engineer-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2408"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2408"), icon: Wrench, group: 'operations' },
    'chief-officer-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2409"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2409"), icon: ClipboardList, group: 'operations' },
    'crew-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f240a"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f240a"), icon: Users, group: 'operations' },
    'auditor-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f240b"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f240b"), icon: FileCheck2, group: 'assurance' },
    'admin-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f240c"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f240c"), icon: SlidersHorizontal, group: 'workspace' },
    'regulatory-library': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3001"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3001"), icon: ShieldCheck, group: 'assurance' },
    'compliance-workspace': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3002"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3002"), icon: ShieldCheck, group: 'assurance' },
    'regulatory-control': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3003"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3003"), icon: ShieldCheck, group: 'assurance' },
    'unified-regulatory': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3004"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3004"), icon: ShieldCheck, group: 'assurance' },
    'regulatory-coverage-matrix': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3005"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3005"), icon: ShieldCheck, group: 'assurance' },
    'requirement-master': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3006"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3006"), icon: ShieldCheck, group: 'assurance' },
    'regulatory-trace': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3007"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3007"), icon: ShieldCheck, group: 'assurance' },
    'applicability': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3008"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3008"), icon: ShieldCheck, group: 'assurance' },
    // RAD-012: emission regulation applicability (candidate regimes on the shared engine).
    'emission-applicability': { tr: sourceText("tr", "pairs.m_e1a5000000000001"), en: sourceText("en", "pairs.m_e1a5000000000001"), icon: ShieldCheck, group: 'assurance' },
    // NP-05: energy and emissions, and the factor sets of the company.
    'emissions': { tr: sourceText("tr", "pairs.m_e505000000000001"), en: sourceText("en", "pairs.m_e505000000000001"), icon: Gauge, group: 'operations' },
    'emission-factors': { tr: sourceText("tr", "pairs.m_e505000000000002"), en: sourceText("en", "pairs.m_e505000000000002"), icon: ClipboardList, group: 'workspace' },
    'master-sms-review': { tr: sourceText("tr", "pairs.m_11a0000000000001"), en: sourceText("en", "pairs.m_11a0000000000001"), icon: ShieldCheck, group: 'assurance' },
    'crew-appraisals': { tr: sourceText("tr", "pairs.m_11b0000000000001"), en: sourceText("en", "pairs.m_11b0000000000001"), icon: Users, group: 'operations' },
    // NP-06 / NP-09.
    'my-profile': { tr: sourceText("tr", "pairs.m_06a0000000000001"), en: sourceText("en", "pairs.m_06a0000000000001"), icon: Users, group: 'operations' },
    'self-service-reviews': { tr: sourceText("tr", "pairs.m_06a0000000000002"), en: sourceText("en", "pairs.m_06a0000000000002"), icon: Users, group: 'operations' },
    'risk-starters': { tr: sourceText("tr", "pairs.m_09a0000000000001"), en: sourceText("en", "pairs.m_09a0000000000001"), icon: ClipboardList, group: 'operations' },
    'appraisal-templates': { tr: sourceText("tr", "pairs.m_11b0000000000002"), en: sourceText("en", "pairs.m_11b0000000000002"), icon: ClipboardList, group: 'operations' },
    'regulatory-source-governance': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3009"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3009"), icon: ShieldCheck, group: 'assurance' },
    'ism-requirements': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f300a"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f300a"), icon: BookOpen, group: 'assurance' },
    'ism-atomic': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f300b"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f300b"), icon: BookOpen, group: 'assurance' },
    'ism-complete-map': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f300c"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f300c"), icon: BookOpen, group: 'assurance' },
    'solas-control': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f300d"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f300d"), icon: BookOpen, group: 'assurance' },
    'solas-chapters': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f300e"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f300e"), icon: BookOpen, group: 'assurance' },
    'stcw-control': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f300f"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f300f"), icon: BookOpen, group: 'assurance' },
    'mlc-control': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3010"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3010"), icon: BookOpen, group: 'assurance' },
    'marpol-control': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3011"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3011"), icon: BookOpen, group: 'assurance' },
    'regulatory-corpus': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3012"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3012"), icon: FileCheck2, group: 'assurance' },
    'regulatory-schema': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3013"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3013"), icon: FileCheck2, group: 'assurance' },
    'regulatory-change-register': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3014"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3014"), icon: FileCheck2, group: 'assurance' },
    'regulatory-versioning': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3015"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3015"), icon: FileCheck2, group: 'assurance' },
    'regulatory-impact': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3016"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3016"), icon: FileCheck2, group: 'assurance' },
    'regulatory-change-radar': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3017"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3017"), icon: FileCheck2, group: 'assurance' },
    'why-engine': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3101"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3101"), icon: FileCheck2, group: 'assurance' },
    'operational-control-library': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3102"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3102"), icon: FileCheck2, group: 'assurance' },
    'verification-gates': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3103"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3103"), icon: FileCheck2, group: 'assurance' },
    'applicability-rule-builder': { tr: sourceText("tr", "pairs.m_7c1d2e9a4b6f3104"), en: sourceText("en", "pairs.m_7c1d2e9a4b6f3104"), icon: FileCheck2, group: 'assurance' },
    'my-vessel': { tr: sourceText("tr", "pairs.m_a2e0002000000005"), en: sourceText("en", "pairs.m_a2e0002000000005"), icon: Ship, group: 'operations' },
    'tug-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2502"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2502"), icon: Anchor, group: 'operations' },
    'operations-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2503"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2503"), icon: LayoutDashboard, group: 'operations' },
    'ship-operations': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2504"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2504"), icon: ClipboardList, group: 'operations' },
    'vessel-type-hub': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2505"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2505"), icon: Ship, group: 'operations' },
    'tanker-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2506"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2506"), icon: Ship, group: 'operations' },
    'oil-tanker-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2507"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2507"), icon: Ship, group: 'operations' },
    'chemical-tanker-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2508"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2508"), icon: Ship, group: 'operations' },
    'gas-tanker-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2509"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2509"), icon: Ship, group: 'operations' },
    'bulk-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f250a"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f250a"), icon: Ship, group: 'operations' },
    'container-workspace': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f250b"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f250b"), icon: Ship, group: 'operations' },
    'special-ship-profile': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f250c"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f250c"), icon: Ship, group: 'operations' },
    'voyage-live': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f250d"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f250d"), icon: Waves, group: 'operations' },
    'arrival-readiness': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f250e"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f250e"), icon: Anchor, group: 'operations' },
    'environmental-ops': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f250f"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f250f"), icon: Waves, group: 'operations' },
    'cargo-applicability': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2801"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2801"), icon: Ship, group: 'operations' },
    'imdg-control': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2802"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2802"), icon: Ship, group: 'operations' },
    'bulk-cargo-readiness': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2803"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2803"), icon: Ship, group: 'operations' },
    'dangerous-goods-response': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2804"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2804"), icon: Ship, group: 'operations' },
    'colreg-navigation': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2510"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2510"), icon: Gauge, group: 'operations' },
    'watch-handover': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2511"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2511"), icon: Users, group: 'operations' },
    'controlled-knowledge': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2601"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2601"), icon: BookOpen, group: 'assurance' },
    'evidence-quality': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2602"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2602"), icon: FileCheck2, group: 'assurance' },
    'integration-hub': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2603"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2603"), icon: Upload, group: 'workspace' },
    'connector-catalog': { tr: sourceText("tr", "pairs.m_1305000000000161"), en: sourceText("en", "pairs.m_1305000000000161"), icon: Upload, group: 'workspace' },
    'integration-mapping': { tr: sourceText("tr", "pairs.m_1305000000000162"), en: sourceText("en", "pairs.m_1305000000000162"), icon: Upload, group: 'workspace' },
    'workflow-engine': { tr: sourceText("tr", "pairs.m_1305000000000171"), en: sourceText("en", "pairs.m_1305000000000171"), icon: ClipboardList, group: 'workspace' },
    'integration-events': { tr: sourceText("tr", "pairs.m_1305000000000163"), en: sourceText("en", "pairs.m_1305000000000163"), icon: Upload, group: 'workspace' },
    'decision-center': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2604"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2604"), icon: ClipboardList, group: 'operations' },
    'mobile-operations': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2605"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2605"), icon: ClipboardList, group: 'workspace' },
    'recommendation-inbox': { tr: sourceText("tr", "pairs.m_13b0000000000001"), en: sourceText("en", "pairs.m_13b0000000000001"), icon: ClipboardList, group: 'assurance' },
    'safety-digital-twin': { tr: sourceText("tr", "pairs.m_13b0000000000002"), en: sourceText("en", "pairs.m_13b0000000000002"), icon: ShieldCheck, group: 'assurance' },
    'future-regulation-sandbox': { tr: sourceText("tr", "pairs.m_13b0000000000003"), en: sourceText("en", "pairs.m_13b0000000000003"), icon: FileCheck2, group: 'assurance' },
    'regulatory-ai-governance': { tr: sourceText("tr", "pairs.m_13b0000000000004"), en: sourceText("en", "pairs.m_13b0000000000004"), icon: FileCheck2, group: 'assurance' },
    'recognition-review': { tr: sourceText("tr", "pairs.m_13b0000000000005"), en: sourceText("en", "pairs.m_13b0000000000005"), icon: Users, group: 'assurance' },
    'reward-and-incentive': { tr: sourceText("tr", "pairs.m_7a1e000000000005"), en: sourceText("en", "pairs.m_7a1e000000000005"), icon: Users, group: 'assurance' },
    'idea-inbox': { tr: sourceText("tr", "pairs.m_1de0000000000001"), en: sourceText("en", "pairs.m_1de0000000000001"), icon: ClipboardList, group: 'assurance' },
    'idea-new': { tr: sourceText("tr", "pairs.m_1de0000000000002"), en: sourceText("en", "pairs.m_1de0000000000002"), icon: ClipboardList, group: 'assurance' },
    'idea-evaluation': { tr: sourceText("tr", "pairs.m_1de0000000000003"), en: sourceText("en", "pairs.m_1de0000000000003"), icon: ClipboardList, group: 'assurance' },
    'idea-benefit': { tr: sourceText("tr", "pairs.m_1de0000000000004"), en: sourceText("en", "pairs.m_1de0000000000004"), icon: Gauge, group: 'assurance' },
    'idea-history': { tr: sourceText("tr", "pairs.m_1de0000000000005"), en: sourceText("en", "pairs.m_1de0000000000005"), icon: ClipboardList, group: 'assurance' },
    'risk-register': { tr: sourceText("tr", "pairs.m_1de0000000000006"), en: sourceText("en", "pairs.m_1de0000000000006"), icon: ShieldCheck, group: 'assurance' },
    'risk-periodic-review': { tr: sourceText("tr", "pairs.m_1de0000000000007"), en: sourceText("en", "pairs.m_1de0000000000007"), icon: ShieldCheck, group: 'assurance' },
    'risk-control-matrix': { tr: sourceText("tr", "pairs.m_1de0000000000008"), en: sourceText("en", "pairs.m_1de0000000000008"), icon: ShieldCheck, group: 'assurance' },
    'action-plan': { tr: sourceText("tr", "pairs.m_1de0000000000009"), en: sourceText("en", "pairs.m_1de0000000000009"), icon: ClipboardList, group: 'assurance' },
    'safety-register': { tr: sourceText("tr", "pairs.m_5a1e000000000001"), en: sourceText("en", "pairs.m_5a1e000000000001"), icon: ShieldCheck, group: 'assurance' },
    'safety-culture-pulse': { tr: sourceText("tr", "pairs.m_13b0000000000006"), en: sourceText("en", "pairs.m_13b0000000000006"), icon: ShieldCheck, group: 'assurance' },
    'customer-value': { tr: sourceText("tr", "pairs.m_13b0000000000007"), en: sourceText("en", "pairs.m_13b0000000000007"), icon: Gauge, group: 'workspace' },
    'poseidon-copilot': { tr: sourceText("tr", "pairs.m_13b0000000000008"), en: sourceText("en", "pairs.m_13b0000000000008"), icon: BookOpen, group: 'assurance' },
    'mobile-task-center': { tr: sourceText("tr", "pairs.m_a2e0002000000002"), en: sourceText("en", "pairs.m_a2e0002000000002"), icon: ClipboardList, group: 'workspace' },
    'seafarer-welfare': { tr: sourceText("tr", "pairs.m_13a0000000000002"), en: sourceText("en", "pairs.m_13a0000000000002"), icon: Users, group: 'operations' },
    'confidential-reporting': { tr: sourceText("tr", "pairs.m_13a0000000000003"), en: sourceText("en", "pairs.m_13a0000000000003"), icon: ShieldCheck, group: 'assurance' },
    'qr-asset-scan': { tr: sourceText("tr", "pairs.m_13a0000000000004"), en: sourceText("en", "pairs.m_13a0000000000004"), icon: Wrench, group: 'operations' },
    'crew-competence': { tr: sourceText("tr", "pairs.m_13a0000000000005"), en: sourceText("en", "pairs.m_13a0000000000005"), icon: FileCheck2, group: 'operations' },
    'management-governance': { tr: sourceText("tr", "pairs.m_1305000000000151"), en: sourceText("en", "pairs.m_1305000000000151"), icon: FolderCheck, group: 'assurance' },
    'management-review': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2606"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2606"), icon: FolderCheck, group: 'assurance' },
    'pilot-mode': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2607"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2607"), icon: FolderCheck, group: 'workspace' },
    'production-readiness': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2608"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2608"), icon: ShieldCheck, group: 'workspace' },
    'cyber-incident': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2609"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2609"), icon: ShieldCheck, group: 'assurance' },
    'cyber-control': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f260a"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f260a"), icon: ShieldCheck, group: 'assurance' },
    'cyber-readiness': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f260b"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f260b"), icon: ShieldCheck, group: 'assurance' },
    'cyber-readiness-dashboard': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f260c"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f260c"), icon: ShieldCheck, group: 'assurance' },
    'digital-assets': { tr: sourceText("tr", "pairs.m_4ad0050000000001"), en: sourceText("en", "pairs.m_4ad0050000000001"), icon: ShieldCheck, group: 'assurance' },
    vdr: { tr: sourceText("tr", "pairs.m_7d4c000000000001"), en: sourceText("en", "pairs.m_7d4c000000000001"), icon: ShieldCheck, group: 'assurance' },
    'cyber-resilience': { tr: sourceText("tr", "pairs.m_4ad0030000000001"), en: sourceText("en", "pairs.m_4ad0030000000001"), icon: ShieldCheck, group: 'assurance' },
    'psc-readiness-2026': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2701"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2701"), icon: ShieldCheck, group: 'assurance' },
    'statutory-readiness': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2702"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2702"), icon: FileCheck2, group: 'assurance' },
    'cert-document-register': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2703"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2703"), icon: FileCheck2, group: 'assurance' },
    'inspection-memory': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2704"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2704"), icon: FileCheck2, group: 'assurance' },
    'assurance-review': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2705"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2705"), icon: FileCheck2, group: 'assurance' },
    'auditor-mode': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2706"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2706"), icon: ShieldCheck, group: 'assurance' },
    'ism-certification': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2707"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2707"), icon: FileCheck2, group: 'assurance' },
    'mlc-certification': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2708"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2708"), icon: FileCheck2, group: 'assurance' },
    'isps-security': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f2709"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f2709"), icon: FileCheck2, group: 'assurance' },
    'bwm-compliance': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f270a"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f270a"), icon: FileCheck2, group: 'assurance' },
    'loadline-control': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f270b"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f270b"), icon: FileCheck2, group: 'assurance' },
    'environmental-records': { tr: sourceText("tr", "pairs.m_5c0a1d3e7b9f270c"), en: sourceText("en", "pairs.m_5c0a1d3e7b9f270c"), icon: FileCheck2, group: 'assurance' },
    'executive-dashboard': { tr: sourceText("tr", "pairs.m_7e51a0c3d9b84f10"), en: sourceText("en", "pairs.m_7e51a0c3d9b84f10"), icon: LayoutDashboard, group: 'operations' },
    'analytics-reports': { tr: sourceText("tr", "pairs.m_7e51a0c3d9b84f11"), en: sourceText("en", "pairs.m_7e51a0c3d9b84f11"), icon: ClipboardList, group: 'assurance' },
    'metric-catalog': { tr: sourceText("tr", "pairs.m_7e51a0c3d9b84f12"), en: sourceText("en", "pairs.m_7e51a0c3d9b84f12"), icon: Gauge, group: 'assurance' },
    'data-trust-center': { tr: sourceText("tr", "pairs.m_a51d0c7e3f9b2481"), en: sourceText("en", "pairs.m_a51d0c7e3f9b2481"), icon: Gauge, group: 'assurance' },
    'industry-assurance': { tr: sourceText("tr", "pairs.m_b62e1f8d4a0c3592"), en: sourceText("en", "pairs.m_b62e1f8d4a0c3592"), icon: FileCheck2, group: 'assurance' },
    'voice-event-draft': { tr: sourceText("tr", "pairs.m_9a7c51e0d3b2f461"), en: sourceText("en", "pairs.m_9a7c51e0d3b2f461"), icon: ClipboardList, group: 'assurance' },
    'document-compare': { tr: sourceText("tr", "pairs.m_9a7c51e0d3b2f462"), en: sourceText("en", "pairs.m_9a7c51e0d3b2f462"), icon: FolderCheck, group: 'assurance' },
    'role-uat': { tr: sourceText("tr", "pairs.m_5b1e7c9d3a2f4e60"), en: sourceText("en", "pairs.m_5b1e7c9d3a2f4e60"), icon: FolderCheck, group: 'assurance' },
    'pilot-gate': { tr: sourceText("tr", "pairs.m_5b1e7c9d3a2f4e61"), en: sourceText("en", "pairs.m_5b1e7c9d3a2f4e61"), icon: FolderCheck, group: 'assurance' },
    'pilot-program': { tr: sourceText("tr", "pairs.m_5b1e7c9d3a2f4e62"), en: sourceText("en", "pairs.m_5b1e7c9d3a2f4e62"), icon: FolderCheck, group: 'assurance' },
    'account': { tr: sourceText("tr", "pairs.m_1d0c1a0000000001"), en: sourceText("en", "pairs.m_1d0c1a0000000001"), icon: UserCog, group: 'workspace' },
    'identity-admin': { tr: sourceText("tr", "pairs.m_1d0c1a0000000002"), en: sourceText("en", "pairs.m_1d0c1a0000000002"), icon: ShieldCheck, group: 'workspace' },
    'platform-admin': { tr: sourceText("tr", "pairs.m_1d0c1a0000000003"), en: sourceText("en", "pairs.m_1d0c1a0000000003"), icon: Building2, group: 'workspace' },
    'user-admin': { tr: sourceText("tr", "pairs.m_7c3d9a1e5b2f4a68"), en: sourceText("en", "pairs.m_7c3d9a1e5b2f4a68"), icon: UserCog, group: 'workspace' },
    'tenant-configuration': { tr: sourceText("tr", "pairs.m_54010c24e7a1b301"), en: sourceText("en", "pairs.m_54010c24e7a1b301"), icon: SlidersHorizontal, group: 'workspace' },
    'system-lookups': { tr: sourceText("tr", "pairs.m_c0f1a2b3c4d5e601"), en: sourceText("en", "pairs.m_c0f1a2b3c4d5e601"), icon: SlidersHorizontal, group: 'workspace' },
    'system-branding': { tr: sourceText("tr", "pairs.m_c0f1a2b3c4d5e602"), en: sourceText("en", "pairs.m_c0f1a2b3c4d5e602"), icon: SlidersHorizontal, group: 'workspace' },
    'report-builder': { tr: sourceText("tr", "pairs.m_c0f1a2b3c4d5e603"), en: sourceText("en", "pairs.m_c0f1a2b3c4d5e603"), icon: ClipboardList, group: 'assurance' },
    'permission-matrix': { tr: sourceText("tr", "pairs.m_c0f1a2b3c4d5e604"), en: sourceText("en", "pairs.m_c0f1a2b3c4d5e604"), icon: UserCog, group: 'workspace' },
    'high-risk-work': { tr: sourceText("tr", "pairs.m_04076d4cdaa5ec7d"), en: sourceText("en", "pairs.m_04076d4cdaa5ec7d"), icon: ShieldCheck, group: 'assurance' },
    'ptw-center': { tr: sourceText("tr", "pairs.m_9a0c1205b0000001"), en: sourceText("en", "pairs.m_9a0c1205b0000001"), icon: ShieldCheck, group: 'assurance' },
    'work-order-center': { tr: sourceText("tr", "pairs.m_8b20599d8e3aae73"), en: sourceText("en", "pairs.m_8b20599d8e3aae73"), icon: ClipboardList, group: 'operations' },
    'critical-spares': { tr: sourceText("tr", "pairs.m_5e7a1c0d2b4f9b10"), en: sourceText("en", "pairs.m_5e7a1c0d2b4f9b10"), icon: ClipboardList, group: 'operations' },
    defects: { tr: sourceText("tr", "pairs.m_e3d6ff22743649dc"), en: sourceText("en", "pairs.m_e3d6ff22743649dc"), icon: Wrench, group: 'operations' },
    'fuel-bunker-log': { tr: sourceText("tr", "pairs.m_4409cb4e233ec268"), en: sourceText("en", "pairs.m_4409cb4e233ec268"), icon: Gauge, group: 'operations' },
    'port-activity-sof': { tr: sourceText("tr", "pairs.m_13875df296e09add"), en: sourceText("en", "pairs.m_13875df296e09add"), icon: Anchor, group: 'operations' },
    'certificate-command-center': { tr: sourceText("tr", "pairs.m_49dd4df69d1c0e57"), en: sourceText("en", "pairs.m_49dd4df69d1c0e57"), icon: FileCheck2, group: 'assurance' },
    'renewal-workflow': { tr: sourceText("tr", "pairs.m_0e4b1a01b223bd75"), en: sourceText("en", "pairs.m_0e4b1a01b223bd75"), icon: ClipboardList, group: 'assurance' },
    'pre-survey-checklist': { tr: sourceText("tr", "pairs.m_5e7a1c0d2b4f9a01"), en: sourceText("en", "pairs.m_5e7a1c0d2b4f9a01"), icon: ClipboardList, group: 'assurance' },
    'survey-planner': { tr: sourceText("tr", "pairs.m_5e7a1c0d2b4f9a02"), en: sourceText("en", "pairs.m_5e7a1c0d2b4f9a02"), icon: FileCheck2, group: 'assurance' },
    'noon-report': { tr: sourceText("tr", "pairs.m_ff485806c57476ca"), en: sourceText("en", "pairs.m_ff485806c57476ca"), icon: ClipboardList, group: 'operations' },
    'deck-daily-log': { tr: sourceText("tr", "pairs.m_75d4c27ced71efda"), en: sourceText("en", "pairs.m_75d4c27ced71efda"), icon: Ship, group: 'operations' },
    'engine-daily-log': { tr: sourceText("tr", "pairs.m_21eb6ede9f2b37f9"), en: sourceText("en", "pairs.m_21eb6ede9f2b37f9"), icon: Wrench, group: 'operations' },
    today: { tr: sourceText("tr", "pairs.m_14d5741b2e6e2585"), en: sourceText("en", "pairs.m_14d5741b2e6e2585"), icon: LayoutDashboard, group: 'operations' },
    fleet: { tr: sourceText("tr", "pairs.m_624c9bbf6ccfa3dd"), en: sourceText("en", "pairs.m_624c9bbf6ccfa3dd"), icon: Ship, group: 'operations' },
    'tug-command': { tr: sourceText("tr", "pairs.m_e0ddb8ababbc1e0a"), en: sourceText("en", "pairs.m_e0ddb8ababbc1e0a"), icon: Anchor, group: 'operations' },
    'tug-job-board': { tr: sourceText("tr", "pairs.m_6127b9cab2d01064"), en: sourceText("en", "pairs.m_6127b9cab2d01064"), icon: ClipboardList, group: 'operations' },
    'tug-job-intake': { tr: sourceText("tr", "pairs.m_763373faffa2b6f9"), en: sourceText("en", "pairs.m_763373faffa2b6f9"), icon: FileCheck2, group: 'operations' },
    'tug-assignment': { tr: sourceText("tr", "pairs.m_e933a2eb7a19d5c1"), en: sourceText("en", "pairs.m_e933a2eb7a19d5c1"), icon: ClipboardList, group: 'operations' },
    'tug-readiness': { tr: sourceText("tr", "pairs.m_ea1a685b360fc1b6"), en: sourceText("en", "pairs.m_ea1a685b360fc1b6"), icon: ShieldCheck, group: 'operations' },
    'tug-equipment-readiness': { tr: sourceText("tr", "pairs.m_5151864934be8fa1"), en: sourceText("en", "pairs.m_5151864934be8fa1"), icon: Wrench, group: 'operations' },
    'tug-crew-readiness': { tr: sourceText("tr", "pairs.m_13bb4091a158976a"), en: sourceText("en", "pairs.m_13bb4091a158976a"), icon: Users, group: 'operations' },
    'tug-weather': { tr: sourceText("tr", "pairs.m_a7e2000000000001"), en: sourceText("en", "pairs.m_a7e2000000000001"), icon: Waves, group: 'operations' },
    'towage-plan': { tr: sourceText("tr", "pairs.m_378130a9c426194c"), en: sourceText("en", "pairs.m_378130a9c426194c"), icon: ClipboardList, group: 'operations' },
    'towage-execution': { tr: sourceText("tr", "pairs.m_a7ff6a594ad31c81"), en: sourceText("en", "pairs.m_a7ff6a594ad31c81"), icon: Anchor, group: 'operations' },
    'tug-daily-log': { tr: sourceText("tr", "pairs.m_073dee70df0d133e"), en: sourceText("en", "pairs.m_073dee70df0d133e"), icon: ClipboardList, group: 'operations' },
    'tug-operation-history': { tr: sourceText("tr", "pairs.m_8c8392446918f0da"), en: sourceText("en", "pairs.m_8c8392446918f0da"), icon: ClipboardList, group: 'operations' },
    'tug-operations-offline': { tr: sourceText("tr", "pairs.m_6045fea6f2dedb7c"), en: sourceText("en", "pairs.m_6045fea6f2dedb7c"), icon: ClipboardList, group: 'operations' },
    'tug-demo-journey': { tr: sourceText("tr", "pairs.m_c358e78b32f41ae3"), en: sourceText("en", "pairs.m_c358e78b32f41ae3"), icon: ClipboardList, group: 'operations' },
    'drydock-planning': { tr: sourceText("tr", "pairs.m_7a31428311abb402"), en: sourceText("en", "pairs.m_7a31428311abb402"), icon: Wrench, group: 'operations' },
    'towage-risk-briefing': { tr: sourceText("tr", "pairs.m_b75bd8b78f08cd52"), en: sourceText("en", "pairs.m_b75bd8b78f08cd52"), icon: ShieldCheck, group: 'operations' },
    sources: { tr: sourceText("tr", "pairs.m_dfd9b78b64686784"), en: sourceText("en", "pairs.m_dfd9b78b64686784"), icon: FolderCheck, group: 'assurance' },
    requirements: { tr: sourceText("tr", "pairs.m_397eb5dca109db14"), en: sourceText("en", "pairs.m_397eb5dca109db14"), icon: ShieldCheck, group: 'assurance' },
    audit: { tr: sourceText("tr", "pairs.m_9f8662ba28b5b4fc"), en: sourceText("en", "pairs.m_9f8662ba28b5b4fc"), icon: Gauge, group: 'assurance' },
    'audit-ready': { tr: sourceText("tr", "pairs.m_372c48ba7e84c124"), en: sourceText("en", "pairs.m_372c48ba7e84c124"), icon: ShieldCheck, group: 'assurance' },
    companies: { tr: sourceText("tr", "pairs.m_3ff4996c5348b429"), en: sourceText("en", "pairs.m_3ff4996c5348b429"), icon: Building2, group: 'workspace' },
    // MD-01: Tanımlamalar › Gemiler ve römorkörler.
    'vessel-registry': { tr: sourceText("tr", "pairs.m_d3f1000000000001"), en: sourceText("en", "pairs.m_d3f1000000000001"), icon: Ship, group: 'workspace' },
    'fleet-groups': { tr: sourceText("tr", "pairs.m_d3f1000000000004"), en: sourceText("en", "pairs.m_d3f1000000000004"), icon: Ship, group: 'workspace' },
    'vessel-types': { tr: sourceText("tr", "pairs.m_d3f1000000000005"), en: sourceText("en", "pairs.m_d3f1000000000005"), icon: Ship, group: 'workspace' },
    'part-catalog': { tr: sourceText("tr", "pairs.m_d3f100000000000a"), en: sourceText("en", "pairs.m_d3f100000000000a"), icon: ClipboardList, group: 'workspace' },
    'credential-types': { tr: sourceText("tr", "pairs.m_c7ed000000000001"), en: sourceText("en", "pairs.m_c7ed000000000001"), icon: ClipboardList, group: 'workspace' },
    'training-types': { tr: sourceText("tr", "pairs.m_d3f100000000000c"), en: sourceText("en", "pairs.m_d3f100000000000c"), icon: ClipboardList, group: 'workspace' },
    'due-notices': { tr: sourceText("tr", "pairs.m_d3f10000000000f3"), en: sourceText("en", "pairs.m_d3f10000000000f3"), icon: Bell, group: 'workspace' },
    'approval-inbox': { tr: sourceText("tr", "pairs.m_07a0000000000001"), en: sourceText("en", "pairs.m_07a0000000000001"), icon: Bell, group: 'workspace' },
    'equipment-types': { tr: sourceText("tr", "pairs.m_d3f10000000000e7"), en: sourceText("en", "pairs.m_d3f10000000000e7"), icon: ClipboardList, group: 'workspace' },
    'setup-checklist': { tr: sourceText("tr", "pairs.m_d3f100000000000b"), en: sourceText("en", "pairs.m_d3f100000000000b"), icon: ClipboardList, group: 'workspace' },
    // NP-12: suppliers, stock and purchasing.
    'supplier-master': { tr: sourceText("tr", "pairs.m_a120000000000001"), en: sourceText("en", "pairs.m_a120000000000001"), icon: ClipboardList, group: 'workspace' },
    'stock-ledger': { tr: sourceText("tr", "pairs.m_a120000000000002"), en: sourceText("en", "pairs.m_a120000000000002"), icon: ClipboardList, group: 'operations' },
    'stock-locations': { tr: sourceText("tr", "pairs.m_a120000000000003"), en: sourceText("en", "pairs.m_a120000000000003"), icon: ClipboardList, group: 'workspace' },
    'purchase-requisitions': { tr: sourceText("tr", "pairs.m_a120000000000004"), en: sourceText("en", "pairs.m_a120000000000004"), icon: ClipboardList, group: 'operations' },
    'purchase-rfqs': { tr: sourceText("tr", "pairs.m_a120000000000005"), en: sourceText("en", "pairs.m_a120000000000005"), icon: ClipboardList, group: 'operations' },
    'purchase-orders': { tr: sourceText("tr", "pairs.m_a120000000000006"), en: sourceText("en", "pairs.m_a120000000000006"), icon: ClipboardList, group: 'operations' },
    'purchase-approval-limits': { tr: sourceText("tr", "pairs.m_a120000000000007"), en: sourceText("en", "pairs.m_a120000000000007"), icon: ClipboardList, group: 'workspace' },
    // NP-13: finance and supplier portal.
    'finance-budgets': { tr: sourceText("tr", "pairs.m_a130000000000001"), en: sourceText("en", "pairs.m_a130000000000001"), icon: ClipboardList, group: 'operations' },
    'finance-invoices': { tr: sourceText("tr", "pairs.m_a130000000000002"), en: sourceText("en", "pairs.m_a130000000000002"), icon: ClipboardList, group: 'operations' },
    'supplier-portal-links': { tr: sourceText("tr", "pairs.m_a130000000000003"), en: sourceText("en", "pairs.m_a130000000000003"), icon: ClipboardList, group: 'operations' },
    'finance-settings': { tr: sourceText("tr", "pairs.m_a130000000000004"), en: sourceText("en", "pairs.m_a130000000000004"), icon: ClipboardList, group: 'workspace' },
    // NP-14: payroll and wage scales.
    'payroll': { tr: sourceText("tr", "pairs.m_a140000000000001"), en: sourceText("en", "pairs.m_a140000000000001"), icon: ClipboardList, group: 'operations' },
    'payroll-expenses': { tr: sourceText("tr", "pairs.m_a140000000000002"), en: sourceText("en", "pairs.m_a140000000000002"), icon: ClipboardList, group: 'operations' },
    'payroll-allotments': { tr: sourceText("tr", "pairs.m_a140000000000003"), en: sourceText("en", "pairs.m_a140000000000003"), icon: ClipboardList, group: 'operations' },
    'wage-scales': { tr: sourceText("tr", "pairs.m_a140000000000004"), en: sourceText("en", "pairs.m_a140000000000004"), icon: ClipboardList, group: 'workspace' },
    // NP-08 API keys; NP-15 AIS positions and map.
    'api-keys': { tr: sourceText("tr", "pairs.m_a080000000000001"), en: sourceText("en", "pairs.m_a080000000000001"), icon: Upload, group: 'workspace' },
    'ais-map': { tr: sourceText("tr", "pairs.m_a150000000000001"), en: sourceText("en", "pairs.m_a150000000000001"), icon: Ship, group: 'operations' },
    // MD-03: company lists.
    'ports': { tr: sourceText("tr", "pairs.m_d3f1000000000006"), en: sourceText("en", "pairs.m_d3f1000000000006"), icon: Anchor, group: 'workspace' },
    'suppliers': { tr: sourceText("tr", "pairs.m_d3f1000000000007"), en: sourceText("en", "pairs.m_d3f1000000000007"), icon: Building2, group: 'workspace' },
    'ptw-work-types': { tr: sourceText("tr", "pairs.m_d3f1000000000008"), en: sourceText("en", "pairs.m_d3f1000000000008"), icon: ClipboardList, group: 'workspace' },
    'required-certificates': { tr: sourceText("tr", "pairs.m_d3f1000000000009"), en: sourceText("en", "pairs.m_d3f1000000000009"), icon: ClipboardList, group: 'workspace' },
    'system-health': { tr: sourceText("tr", "pairs.m_4e40e458d82d0a06"), en: sourceText("en", "pairs.m_4e40e458d82d0a06"), icon: Gauge, group: 'workspace' },
    'notification-escalation': { tr: sourceText("tr", "pairs.m_11fcfe7e5ea66ca5"), en: sourceText("en", "pairs.m_11fcfe7e5ea66ca5"), icon: ClipboardList, group: 'workspace' },
    'offline-conflict-center': { tr: sourceText("tr", "pairs.m_494839deca172186"), en: sourceText("en", "pairs.m_494839deca172186"), icon: ClipboardList, group: 'workspace' },
    'offline-policy-settings': { tr: sourceText("tr", "pairs.m_0ff0900000000001"), en: sourceText("en", "pairs.m_0ff0900000000001"), icon: ClipboardList, group: 'workspace' },
    'position-definitions': { tr: sourceText("tr", "pairs.m_7a1e000000000001"), en: sourceText("en", "pairs.m_7a1e000000000001"), icon: ClipboardList, group: 'operations' },
    'training-plan': { tr: sourceText("tr", "pairs.m_7a1e000000000002"), en: sourceText("en", "pairs.m_7a1e000000000002"), icon: BookOpen, group: 'operations' },
    'crew-qualification-review': { tr: sourceText("tr", "pairs.m_7a1e000000000003"), en: sourceText("en", "pairs.m_7a1e000000000003"), icon: FileCheck2, group: 'operations' },
    'crew-hr-dashboard': { tr: sourceText("tr", "pairs.m_7a1e000000000004"), en: sourceText("en", "pairs.m_7a1e000000000004"), icon: LayoutDashboard, group: 'operations' },
    'people-workspace': { tr: sourceText("tr", "pairs.m_5201a0b000000001"), en: sourceText("en", "pairs.m_5201a0b000000001"), icon: Users, group: 'operations' },
    'crew-assignments': { tr: sourceText("tr", "pairs.m_5201a0b000000002"), en: sourceText("en", "pairs.m_5201a0b000000002"), icon: ClipboardList, group: 'operations' },
    'competency-pool': { tr: sourceText("tr", "pairs.m_5300a0b000000001"), en: sourceText("en", "pairs.m_5300a0b000000001"), icon: BookOpen, group: 'operations' },
    'competency-management': { tr: sourceText("tr", "pairs.m_5300a0b000000002"), en: sourceText("en", "pairs.m_5300a0b000000002"), icon: ClipboardList, group: 'operations' },
    'watchkeeping': { tr: sourceText("tr", "pairs.m_5300a0b000000003"), en: sourceText("en", "pairs.m_5300a0b000000003"), icon: Waves, group: 'operations' },
    'emergency-role-readiness': { tr: sourceText("tr", "pairs.m_5300a0b000000004"), en: sourceText("en", "pairs.m_5300a0b000000004"), icon: ShieldCheck, group: 'operations' },
    'crew-eligibility': { tr: sourceText("tr", "pairs.m_5300a0b000000005"), en: sourceText("en", "pairs.m_5300a0b000000005"), icon: FileCheck2, group: 'operations' },
    'crew-rotation-planner': { tr: sourceText("tr", "pairs.m_5300a0b000000006"), en: sourceText("en", "pairs.m_5300a0b000000006"), icon: Users, group: 'operations' },
    'ocimf-crew-matrix': { tr: sourceText("tr", "pairs.m_5300a0b000000007"), en: sourceText("en", "pairs.m_5300a0b000000007"), icon: ClipboardList, group: 'operations' },
    'fatigue-intelligence': { tr: sourceText("tr", "pairs.m_5300a0b000000008"), en: sourceText("en", "pairs.m_5300a0b000000008"), icon: Gauge, group: 'operations' },
    'crew-certificates': { tr: sourceText("tr", "pairs.m_57a1c0ce00000001"), en: sourceText("en", "pairs.m_57a1c0ce00000001"), icon: FileCheck2, group: 'operations' },
    'training-position-matrix': { tr: sourceText("tr", "pairs.m_57a1c0ce00000002"), en: sourceText("en", "pairs.m_57a1c0ce00000002"), icon: ClipboardList, group: 'operations' },
    'safe-manning': { tr: sourceText("tr", "pairs.m_57a1c0ce00000003"), en: sourceText("en", "pairs.m_57a1c0ce00000003"), icon: ShieldCheck, group: 'operations' },
    crew: { tr: sourceText("tr", "pairs.m_9c7ff80bf1b60400"), en: sourceText("en", "pairs.m_9c7ff80bf1b60400"), icon: Users, group: 'operations' },
    equipment: { tr: sourceText("tr", "pairs.m_77e9d3d4c2e4b44f"), en: sourceText("en", "pairs.m_77e9d3d4c2e4b44f"), icon: Wrench, group: 'operations' },
    maintenance: { tr: sourceText("tr", "pairs.m_21f68c2e5c640595"), en: sourceText("en", "pairs.m_21f68c2e5c640595"), icon: ClipboardList, group: 'operations' },
    import: { tr: sourceText("tr", "pairs.m_f1779f35acec39d7"), en: sourceText("en", "pairs.m_f1779f35acec39d7"), icon: Upload, group: 'assurance' },
    'data-reconciliation': { tr: sourceText("tr", "pairs.m_e5831d38d264db25"), en: sourceText("en", "pairs.m_e5831d38d264db25"), icon: FolderCheck, group: 'assurance' }
};
const helpCopy = localizedCopy('HelpPanel_tsx_copy');
const helpCenterCopy = localizedCopy('HelpCenter_tsx_copy');
/** Shift+? opens the page guide, except while typing or while another modal surface is open. */
function isHelpShortcut(event: KeyboardEvent): boolean {
    if (event.key !== '?' || event.ctrlKey || event.metaKey || event.altKey || event.defaultPrevented)
        return false;
    const target = event.target;
    if (target instanceof HTMLElement && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName)))
        return false;
    return !document.querySelector('[aria-modal="true"], dialog[open]');
}
const v2Copy = localizedCopy('MenuV2_tsx_copy');
// UAT2 menu v2: "Tüm menüler" is offered only to callers the server already gave an administration or project page.
const allMenuKeys = ['user-admin', 'identity-admin', 'platform-admin', 'permission-matrix', 'tenant-configuration', 'role-uat', 'pilot-gate', 'pilot-program', 'pilot-mode'];
const kindWords: Record<MenuPlacement, 'kindPage' | 'kindTab' | 'kindFilter' | 'kindAction' | 'kindRole' | 'topBar' | 'mobileOnly'> = { page: 'kindPage', tab: 'kindTab', filter: 'kindFilter', action: 'kindAction', role: 'kindRole', topbar: 'topBar', mobile: 'mobileOnly' };
/**
 * Ctrl+K entries of menu v2 over the caller's authorized views only: the 59 pages, every tab, filter, role view and action,
 * and the former screen names (an old name shows the new place). Search terms never widen the menu.
 */
export function menuPaletteScreens(items: ReadonlyArray<{ key: string; href: string }>, language: AppLocale, kind: VesselKind = null): PaletteScreen[] {
    const v2 = v2Copy[language], labelOf = (key: string) => screenLabel(key, language);
    const screens: PaletteScreen[] = [];
    for (const { section, pages } of visibleMenu(items, kind)) for (const page of pages) {
        const group = menuGroup(page.page.group), pageLabel = localizedText(language, page.page.label);
        const path = [localizedText(language, section.label), group ? localizedText(language, group.label) : null, pageLabel].filter(Boolean).join(' › ');
        screens.push({ key: `page:${page.page.id}`, label: pageLabel, href: page.href, hint: path });
        for (const view of page.views) {
            const label = labelOf(view.view.key);
            if (label) screens.push({ key: view.view.key, label, href: view.href, hint: v2.movedTo.replace('{{place}}', `${path} · ${v2[kindWords[view.view.placement]]}`),
                terms: [...(view.view.formerName ? [view.view.formerName] : []), ...(menuSynonyms[view.view.key] ?? [])] });
        }
    }
    // Top-bar and mobile-only keys are not menu pages; an old name still finds them and says where they went.
    for (const view of menuViews.filter(entry => entry.placement === 'topbar' || entry.placement === 'mobile')) {
        const item = items.find(entry => entry.key === view.key), label = labelOf(view.key);
        if (item && label) screens.push({ key: view.key, label, href: item.href, hint: v2[kindWords[view.placement]], terms: view.formerName ? [view.formerName] : [] });
    }
    return screens;
}
// PO-UAT U-10/U-17: localized page name of a screen ID (picker title, document title). Pages delivered under a menu key
// of another name (crew roster = 'crew', ...) use that key's label.
const labelKeys: Record<string, string> = { 'crew-roster': 'crew', 'equipment-hierarchy': 'equipment', 'maintenance-plan': 'maintenance', 'excel-migration': 'import', 'crew-profile': 'crew', 'vessel-compliance-passport': 'fleet' };
export function screenLabel(key: string, language: AppLocale): string | null {
    const label = labels[labelKeys[key] ?? key];
    return label ? localizedLabel(label, language) : null;
}
/** DESIGN-03: icon of a screen key (the sidebar shows one on every page row). */
function screenIcon(key: string): LucideIcon | null {
    return labels[labelKeys[key] ?? key]?.icon ?? null;
}
type Props = {
    session: Session | null;
    vessel?: string | null;
    language: AppLocale;
    onLanguageChange: (value: AppLocale) => void;
    onNavigate: (href: string, committed?: () => void) => void;
    title: string;
    mainId: string;
    drawer?: boolean;
    onDrawerChange?: (open: boolean) => void;
    parentManagesFocus?: boolean;
    /** Runs sign-out through the page's unsaved-draft guard (DESIGN-01: sign-out moved into the user menu). */
    guardSignOut?: (signOut: () => void) => void;
    /** DESIGN-02: title of the record open on the page (breadcrumb: page › record). */
    record?: string | null;
    /** DESIGN-02: sub-pages of this screen (its former in-page tabs), listed under it in the sidebar. */
    localViews?: readonly LocalView[];
};
let rememberedNavScroll = 0;
/** When a page was last opened from the drawer (0: the last one was not); see the focus effect of EnterpriseChrome. */
let leftDrawerAt = 0;
// QA-009 (UAT 29.12.2026): the overview and readiness pages of one vessel that open on the working vessel of the top bar.
const opensOnWorkingVessel = new Set(['today', 'my-vessel', 'vessel-dashboard', 'tug-command', 'tug-equipment-readiness', 'tug-operations-offline', 'tug-demo-journey',
    'safety-workspace', 'safety-digital-twin', 'emergency-readiness', 'dangerous-goods-response', 'emergency-role-readiness', 'technical-workspace', 'pms-command-center',
    'qr-asset-scan', 'reliability-analytics', 'crew-rotation-planner', 'competency-management', 'crew-competence', 'ocimf-crew-matrix', 'crew-eligibility', 'watchkeeping',
    'seafarer-welfare', 'psc-readiness-2026', 'evidence-quality', 'auditor-mode', 'cyber-readiness', 'document-compare', 'why-engine', 'verification-gates',
    'operational-control-library', 'audit-ready', 'data-trust-center', 'notification-escalation']);
// QA-048: a role home page that needs a vessel (Kaptan panosu, Başmühendis panosu, ...) opens on the working vessel like Bugün did.
const vesselHome = (screen: string) => dashboardKeys.has(screen) && Object.hasOwn(commandScopes, screen) && commandScopes[screen as keyof typeof commandScopes] === 'VESSEL_REQUIRED';
export function EnterpriseChrome({ session, vessel = null, language, onLanguageChange, onNavigate, title, mainId, drawer: controlledDrawer, onDrawerChange, parentManagesFocus = false, guardSignOut, record = null, localViews }: Props) {
    const en = language === 'en';
    const navigation = useEnterpriseNavigation(session);
    const owner = menuOwner(session?.authenticated ? session : null);
    // QA-048 (UAT 29.12.2026): one home page per person (role-home.ts): the server's role default page when it is a dashboard of
    // Bugün, else Bugün. /app opens it once; the other dashboards are not in the menu and their old addresses move to it. Only the
    // live menu answer moves anybody; a remembered menu only shapes the rail until it answers.
    const settled = !navigation.loading && !navigation.failed && navigation.destinations.length > 0;
    const liveHome = settled ? roleHome(navigation.destinations, navigation.landing) : null, shownHome = roleHome(navigation.destinations, navigation.roleHome);
    const home = liveHome && liveHome.key !== 'today' ? liveHome.href : null;
    useEffect(() => { if (settled && takeRootEntry() && home) onNavigate(home); }, [settled, home, onNavigate]);
    const moveFrom = dashboardRedirect(window.location.pathname, window.location.search, liveHome);
    useEffect(() => { if (moveFrom) replaceTo(moveFrom); }, [moveFrom]);
    // UAT2 menu v2: kind of the verified selected vehicle (reported by the context bar) and the user's favorite pages.
    // QA-006: without a vessel in the address the top bar keeps the working vessel of this tab (vessel-context-store.ts); the bar
    // checks it with the server like any other and forgets it when it is refused.
    const signedIn = session?.authenticated === true;
    const remembered = useRememberedVessel(signedIn ? session?.tenantId : null, signedIn ? session?.actorId : null);
    const contextVessel = vessel ?? remembered?.vessel ?? null;
    useEffect(() => { if (session?.authenticated === false) forgetVessel(); else if (signedIn) setVesselOwner(session?.tenantId, session?.actorId); }, [session, signedIn]);
    const [vehicle, setVehicle] = useState<{ vessel: string | null; kind: VesselKind }>({ vessel: null, kind: null });
    const vesselKind: VesselKind = contextVessel && vehicle.vessel === contextVessel ? vehicle.kind : null;
    const reportKind = useCallback((kind: VesselKind) => setVehicle({ vessel: contextVessel, kind }), [contextVessel]);
    // QA-009: an overview or readiness page opened without a vessel opens on the verified working vessel instead of a vessel list.
    useEffect(() => {
        if (vessel || !remembered || !vesselKind || vehicle.vessel !== remembered.vessel) return;
        const path = window.location.pathname, screen = /^\/app\/([a-z0-9-]+)\/?$/.exec(path)?.[1];
        if (!screen || !opensOnWorkingVessel.has(screen) && !vesselHome(screen)) return;
        let href: string;
        try { href = vesselContextHref(path, remembered.vessel, vesselKind); } catch { return; }
        if (href.startsWith(`/app/${screen}`) && href !== path + window.location.search) replaceTo(href);
    }, [vessel, remembered, vesselKind, vehicle.vessel]);
    const [favoriteState, setFavoriteState] = useState<{ owner: string | null; pages: string[] } | null>(null);
    const favorites = favoriteState && favoriteState.owner === owner ? favoriteState.pages : readFavorites(owner);
    // PO-UAT U-10: every page under the chrome has its own localized tab title (index.html only says "POSEIDON").
    // A page that sets a more specific title in its own effect runs after this one and keeps it.
    useEffect(() => { if (title) document.title = `POSEIDON · ${title}`; }, [title]);
    // PO 06.12: a page opened in place keeps the menu where the reader left it (scroll position of the rail panel).
    const navigationReady = navigation.destinations.length > 0;
    useLayoutEffect(() => {
        const scroller = document.querySelector<HTMLElement>('#workspace-navigation .enterprise-nav-scroll');
        if (!scroller) return;
        scroller.scrollTop = rememberedNavScroll;
        const keep = () => { rememberedNavScroll = scroller.scrollTop; };
        scroller.addEventListener('scroll', keep, { passive: true });
        return () => scroller.removeEventListener('scroll', keep);
    }, [navigationReady]);
    const [localDrawer, setLocalDrawer] = useState(false);
    const [searchOwner, setSearchOwner] = useState<{
        owner: Session;
    } | null>(null);
    const [roleLens, setRoleLens] = useState<RoleLensProjection | null>(null);
    const projectLens = useCallback((value: RoleLensProjection | null) => setRoleLens(value), []);
    const currentLens = roleLens?.owner === session && roleLens.vessel === vessel && roleLens.epoch === navigation.epoch ? roleLens : null;
    // A service-observation utility remains separately granted by the server;
    // selecting a role lens never grants it or hides it from an assigned operator.
    // QA-045 / QA-046 (UAT 29.12.2026): with a role lens the Settings area is still the whole Settings tree the server granted (every
    // destination placed under Settings, e.g. "İlk kurulum" and "Belge türü kataloğu"), and the page that is open always has its own row, so
    // opening a settings page neither reorders nor drops rows and the open page is highlighted with its full breadcrumb.
    const openPath = window.location.pathname;
    const keepBeside = (item: { key: string; href: string }) => ['system-health', 'notification-escalation', 'offline-conflict-center', 'offline-policy-settings', 'user-admin', 'identity-admin', 'platform-admin', 'permission-matrix', 'tenant-configuration', 'system-lookups', 'system-branding', 'role-uat', 'pilot-gate', 'pilot-program'].includes(item.key)
        || menuPlace(item.key)?.section.key === 'settings' || openPath === item.href.split('?')[0] || openPath.startsWith(item.href.split('?')[0] + '/');
    const allItems = currentLens ? [...currentLens.items, ...navigation.destinations.filter(item => keepBeside(item) && !currentLens.items.some(lens => lens.key === item.key))] : navigation.destinations;
    // QA-048: the rail, the page views and the search show the home page as the only dashboard.
    const menuItems = withoutOtherDashboards(allItems, shownHome);
    const menuButton = useRef<HTMLButtonElement>(null);
    // A phone has one 48-56 px bar: language, page guide and Copilot are then entries of the signed-in person's menu. Each exists
    // once per width; without a signed-in person they stay in the bar.
    const inUserMenu = useNarrowScreen(640) && session?.authenticated === true;
    // USER-GUIDE-01 UG-1: page guide panel. Opening it issues no API request, command or AI call.
    const helpButton = useRef<HTMLButtonElement>(null);
    const [helpOpen, setHelpOpen] = useState(false);
    const helpWasOpen = useRef(false);
    useEffect(() => { preloadHelp(language); }, [language]);
    // v6 system-branding: tenant name and text mark, read once per page by main.tsx (tenant-branding.ts).
    const branding = useTenantBranding(session?.authenticated === true);
    useEffect(() => {
        if (helpOpen) { helpWasOpen.current = true; return; }
        if (helpWasOpen.current) { helpWasOpen.current = false;
            // On a phone the guide opens from the user menu, which is closed by now: its button takes the focus.
            const opener = helpButton.current;
            (opener?.closest('[hidden]') ? document.querySelector<HTMLElement>('.app-topbar .user-menu__trigger') : opener)?.focus(); }
    }, [helpOpen]);
    useEffect(() => {
        const key = (event: KeyboardEvent) => {
            if (!isHelpShortcut(event))
                return;
            event.preventDefault();
            setHelpOpen(true);
        };
        window.addEventListener('keydown', key);
        return () => window.removeEventListener('keydown', key);
    }, []);
    const header = useRef<HTMLElement>(null);
    // DEV-025 / 65.03 paragraph 90 + UX-013: scroll padding equals the real sticky bar height, so a
    // focused field is never hidden under it; a non-sticky bar (short viewport / zoom) needs none.
    useLayoutEffect(() => {
        const node = header.current, root = document.documentElement;
        if (!node)
            return;
        const update = () => {
            const sticky = getComputedStyle(node).position === 'sticky';
            root.style.setProperty('--shell-sticky-offset', sticky ? `${Math.ceil(node.getBoundingClientRect().height)}px` : '0px');
        };
        update();
        const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(update) : null;
        observer?.observe(node);
        window.addEventListener('resize', update);
        return () => { observer?.disconnect(); window.removeEventListener('resize', update); root.style.removeProperty('--shell-sticky-offset'); };
    }, []);
    const drawer = controlledDrawer ?? localDrawer;
    const setDrawer = (open: boolean) => { setLocalDrawer(open); onDrawerChange?.(open); };
    const searchOpen = searchOwner !== null && searchOwner.owner === session && !!session?.authenticated && session.canRead;
    // Many screens bring their own instance of this shell: a page opened from the drawer then mounts a new menu button. It takes
    // the focus the closed drawer would have returned, unless the new page already placed the focus itself.
    useEffect(() => {
        if (Date.now() - leftDrawerAt < 10_000 && (document.activeElement === null || document.activeElement === document.body)) menuButton.current?.focus();
    }, []);
    const move = (href: string, committed?: () => void) => { leftDrawerAt = drawer ? Date.now() : 0; setDrawer(false); onNavigate(href, () => { setSearchOwner(null); committed?.(); }); };
    useEffect(() => {
        if (!drawer)
            return;
        const previous = document.body.style.overflow;
        document.body.style.overflow = 'hidden';
        return () => { document.body.style.overflow = previous; };
    }, [drawer]);
    useEffect(() => {
        if (typeof window.matchMedia !== 'function')
            return;
        const desktop = window.matchMedia('(min-width: 901px)');
        const closeOnDesktop = () => { if (desktop.matches) {
            setLocalDrawer(false);
            onDrawerChange?.(false);
        } };
        desktop.addEventListener('change', closeOnDesktop);
        return () => desktop.removeEventListener('change', closeOnDesktop);
    }, [onDrawerChange]);
    useEffect(() => {
        if (!drawer || parentManagesFocus)
            return;
        const trigger = menuButton.current;
        const nav = document.getElementById('workspace-navigation');
        const main = document.getElementById(mainId);
        if (main)
            main.inert = true;
        const targets = () => enterpriseFocusTargets(nav);
        targets()[0]?.focus();
        const key = (event: KeyboardEvent) => {
            if (event.key === 'Escape') {
                event.preventDefault();
                setLocalDrawer(false);
                onDrawerChange?.(false);
            }
            if (event.key === 'Tab') {
                const items = targets();
                const first = items[0];
                const last = items.at(-1);
                if (event.shiftKey && document.activeElement === first) {
                    event.preventDefault();
                    last?.focus();
                }
                else if (!event.shiftKey && document.activeElement === last) {
                    event.preventDefault();
                    first?.focus();
                }
            }
        };
        document.addEventListener('keydown', key);
        return () => { if (main)
            main.inert = false; document.removeEventListener('keydown', key); trigger?.focus(); };
    }, [drawer, mainId, onDrawerChange, parentManagesFocus]);
    useEffect(() => {
        const key = (event: KeyboardEvent) => {
            if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k' && navigation.canSearch && session) {
                event.preventDefault();
                setLocalDrawer(false);
                onDrawerChange?.(false);
                setSearchOwner({ owner: session });
            }
        };
        window.addEventListener('keydown', key);
        return () => window.removeEventListener('keydown', key);
    }, [navigation.canSearch, navigation.epoch, session, onDrawerChange]);
    const path = window.location.pathname;
    const currentKey = path === '/app' || path === '/app/' ? 'today' : path.startsWith('/app/tug-job-detail') ? 'tug-job-board' : menuItems
        .find(item => { const target = item.href.split('?')[0]; return path === target || path.startsWith(target + '/'); })?.key
        ?? screenMenuKey(/^\/app\/([a-z0-9-]+)/.exec(path)?.[1] ?? '') ?? undefined;
    const authorizedKey = currentKey && menuItems.some(item => item.key === currentKey) ? currentKey : undefined;
    // UAT4: pending-work badges, read apart from the session and the menu; a failed read leaves the menu unchanged.
    // QA-032: a badge counts only what the list it opens shows (workspace-badges.ts menuBadges).
    const serverBadges = useWorkspaceBadges(session, currentKey), inboxBadge = useInboxBadge(menuItems.some(item => item.key === 'mobile-task-center') ? session : null, currentKey);
    const badges = menuBadges(serverBadges, inboxBadge);
    // Only an authorized page is remembered as recently opened.
    const currentPage = authorizedKey ? menuPlace(authorizedKey)?.page.id : undefined;
    // DESIGN-D4 (Arama "Son kullanılanlar"): remember only the menu screen key of an opened page, on this device.
    useEffect(() => { if (authorizedKey && session?.authenticated) rememberRecentScreen(authorizedKey); }, [authorizedKey, session?.authenticated]);
    // UAT2 menu v2: recently opened pages for the signed-in user (page IDs only, this device).
    useEffect(() => { if (currentPage) rememberRecentPage(owner, currentPage); }, [currentPage, owner]);
    const labelOf = (key: string) => screenLabel(key, language);
    const copilot = navigation.destinations.find(item => item.key === 'poseidon-copilot');
    // UXF-01: the assistant is a side panel of every page for whoever may open /app/poseidon-copilot; that page shows the same conversation full width.
    const chatOwner = copilot && session?.authenticated ? owner : null;
    const chat = useCopilotChat(chatOwner);
    const onCopilotPage = currentKey === 'poseidon-copilot';
    useEffect(() => { setActiveChatOwner(chatOwner); }, [chatOwner]);
    // QA PR #82: a signed-out session (expired, ended in another tab) leaves no conversation behind; another person in this tab sees only their own.
    const signedOut = session?.authenticated === false;
    useEffect(() => { if (signedOut) forgetCopilotChats(); else if (owner) forgetCopilotChats(owner); }, [signedOut, owner]);
    // QA PR #82: the company switch ai.chat.enabled (Ayarlar › Yapay zekâ asistanı) hides the panel; the server refuses the chat as well.
    const chatPossible = !!copilot && session?.authenticated === true;
    const [chatOff, setChatOff] = useState(false);
    useEffect(() => { if (!chatPossible) return; let live = true; void loadAiSettingsOnce().then(s => { if (live) setChatOff(s?.chatEnabled === false); }); return () => { live = false; }; }, [chatPossible]);
    const chatShown = chatOwner && !chatOff ? chatOwner : null;
    // QA-028 (UAT 29.12.2026): the panel belongs to the page it was opened on; every page mounts its own shell, so a new page closes it.
    useEffect(() => { if (chatShown) copilotChat.closeAfterNavigation(chatShown, path); }, [chatShown, path]);
    const allowAll = navigation.destinations.some(item => allMenuKeys.includes(item.key));
    const openSearch = navigation.canSearch && session ? () => { setDrawer(false); setSearchOwner({ owner: session }); } : undefined;
    const v2 = v2Copy[language];
    const helpTrigger = <Button ref={helpButton} variant="ghost" size="icon-sm" className="help-trigger" aria-label={helpCopy[language].open} aria-keyshortcuts="Shift+?" aria-haspopup="dialog" aria-expanded={helpOpen} onClick={() => setHelpOpen(true)}><CircleHelp aria-hidden="true"/></Button>;
    const brand = <a className="enterprise-brand app-topbar__brand" href="/app" onClick={event => { event.preventDefault(); move(home ?? '/app'); }}><span className="enterprise-brand-mark"><PoseidonMark/></span><span className="app-topbar__brand-text">POSEIDON{' '}<small data-tenant-name={branding?.configured ? '' : undefined}>{branding?.configured && branding.displayName ? branding.displayName : presentationLabel(language, 'maritimeOperations')}</small></span>{branding?.configured && (branding.logo ? <img className="enterprise-tenant-logo" src={branding.logo.url} alt="" height={32} data-testid="tenant-logo"/> : <span className="enterprise-tenant-mark" title={branding.displayName ?? undefined} data-palette={branding.palette}>{branding.shortName}</span>)}</a>;
    // DESIGN-02 (PO 14.12.2026): one 48 px top bar over the full width (brand · search · scope · notices · help · user menu),
    // the sidebar beneath it holds ALL navigation (pages and the views of the open page), and a single breadcrumb line opens
    // the content. There is no page-tab bar any more.
    return <>
    <a className="skip-link" href={`#${mainId}`}>{localizedText(en, "pairs.m_c5380d7bc08b74cb")}</a>
    <header ref={header} className="product-header enterprise-topbar app-topbar" inert={drawer}>
      <div className="app-topbar__row">
      <Button ref={menuButton} variant="ghost" size="icon" className="workspace-menu" aria-expanded={drawer} aria-controls="workspace-navigation" aria-label={localizedText(en, "pairs.m_489a9d5d52c1f266")} onClick={() => setDrawer(!drawer)}><Menu /></Button>
      {brand}
      {navigation.canSearch && <Button variant="outline" className="enterprise-search-trigger" aria-keyshortcuts="Control+K Meta+K" aria-label={localizedText(en, "pairs.m_a959c1a640f4b9b6")} title={v2.search} onClick={() => { if (session)
        setSearchOwner({ owner: session }); }}><Search /><span>{localizedText(en, "pairs.m_a959c1a640f4b9b6")}</span><kbd aria-hidden="true" data-shortcut="Ctrl K" /></Button>}
      <span className="app-topbar__spacer" aria-hidden="true"/>
      <div className="enterprise-topbar-actions">
        {contextVessel && <Button variant="ghost" size="icon-sm" className="menu-v2-back" asChild><a href={`/app/fleet/${contextVessel}`} aria-label={localizedText(en, "pairs.m_09d51047be4de855")} onClick={event => { event.preventDefault(); move(`/app/fleet/${contextVessel}`); }}><ArrowLeft aria-hidden="true"/></a></Button>}
        <WorkspaceContextBar session={session} vessel={contextVessel} remembered={!vessel && !!contextVessel} language={language} onNavigate={move} onVesselKind={reportKind}/>
        {chatShown && !onCopilotPage && !inUserMenu && <CopilotChatToggle owner={chatShown} language={language} open={chat.open} onToggle={() => copilotChat.setOpen(chatShown, !chat.open)}/>}
        <NoticeBell session={session} language={language} onNavigate={href => move(href)}/>
        {!inUserMenu && helpTrigger}
        {!inUserMenu && <LanguageSelector locale={language} onChange={onLanguageChange} className="app-topbar__language" />}
        {session?.authenticated ? <UserMenu session={session} language={language} onNavigate={href => move(href)} helpHref={session.canRead ? '/app/help' : undefined} guardSignOut={guardSignOut}
          tools={inUserMenu ? close => <>
            <button ref={helpButton} type="button" className="user-menu__item" aria-keyshortcuts="Shift+?" aria-haspopup="dialog" aria-expanded={helpOpen} onClick={() => { close(); setHelpOpen(true); }}><CircleHelp aria-hidden="true"/>{helpCopy[language].open}</button>
            {chatShown && !onCopilotPage && <button type="button" className="user-menu__item" aria-expanded={chat.open} aria-controls="copilot-drawer" onClick={() => { close(); copilotChat.setOpen(chatShown, !chat.open); }}><MessageCircleQuestion aria-hidden="true"/>{v2.copilot}</button>}
            <div className="user-menu__section user-menu__language"><LanguageSelector locale={language} onChange={onLanguageChange}/></div>
          </> : undefined}
          // DESIGN-04: the role view (menu lens) selector; it chooses which menu the sidebar shows and is absent for a single choice.
          workView={<WorkspaceRoleNavigation session={session} vessel={vessel} language={language} onNavigate={move} embedded primary title={localizedText(en, "pairs.m_10b48db6980a8159")} scopeEpoch={navigation.epoch} onProjection={projectLens} allowAll={allowAll} choiceOwner={owner}/>}/> : <AppearanceControls language={language} />}
      </div>
      </div>
    </header>
    <div className="app-location">
      <MenuPageBar items={menuItems} currentKey={currentKey} language={language} onNavigate={href => move(href)} labelOf={labelOf} title={title} record={record}
        favorite={!!currentPage && favorites.includes(currentPage)} onToggleFavorite={owner ? page => setFavoriteState({ owner, pages: toggleFavorite(owner, page) }) : undefined}/>
      <PageViews items={menuItems} currentKey={currentKey} language={language} onNavigate={href => move(href)} labelOf={labelOf} roleHome={navigation.roleHome} owner={owner} badges={badges}/>
    </div>
    {drawer && <button type="button" className="enterprise-nav-overlay" aria-label={localizedText(en, "pairs.m_7cf3ab76311a388d")} onClick={() => setDrawer(false)}/>}
    <nav id="workspace-navigation" className={`product-nav enterprise-sidebar ${drawer ? 'is-open' : ''}`} aria-label="POSEIDON" role={drawer ? 'dialog' : undefined} aria-modal={drawer ? true : undefined}>
      {drawer && <div className="enterprise-brand-row">{brand}<Button variant="ghost" size="icon" aria-label={localizedText(en, "pairs.m_99627faa6a096fa8")} onClick={() => setDrawer(false)}><X /></Button></div>}
      <div className="enterprise-nav-scroll">
        <EnterpriseSidebarNav key={`${session?.tenantId}:${session?.actorId}:${vessel}`} items={menuItems} currentKey={currentKey} language={language} onNavigate={href => move(href)}
          vesselKind={vesselKind} favorites={favorites} owner={owner} onSearch={openSearch} badges={badges} labelOf={labelOf} localViews={localViews} localTitle={title}
          iconOf={screenIcon} searchLabel={localizedText(en, "pairs.m_a959c1a640f4b9b6")}
          // HELP-CENTER-01: the help center is not a server navigation destination; it grants nothing and lists only granted pages' guides; shown to a signed-in reader.
          railEnd={session?.authenticated && session.canRead ? <a className="enterprise-rail-item enterprise-help-center-link" href="/app/help" aria-current={/^\/app\/help\/?$/.test(path) ? 'page' : undefined} onClick={event => { event.preventDefault(); move('/app/help'); }}><BookOpen aria-hidden="true"/><span className="enterprise-rail-label">{helpCenterCopy[language].title}</span></a> : undefined}
          panelEnd={<>
        {navigation.loading && !navigation.stale && <div className="enterprise-nav-loading" role="status">{localizedText(en, "pairs.m_e6da24e466eb33e9")}</div>}
        {navigation.failed && <div className="enterprise-nav-loading" role="status"><p>{localizedText(en, "pairs.m_5f4cc449dea3b70e")}</p><Button variant="ghost" onClick={navigation.retry}>{localizedText(en, "pairs.m_80a0813ed59604de")}</Button></div>}
        {currentLens && menuItems.length === 0 && <p className="enterprise-nav-loading" role="status">{localizedText(en, "pairs.m_aa0ed8645844937f")}</p>}
        </>}/>
      </div>
    </nav>
    {helpOpen && createPortal(<HelpPanel pageKey={currentKey} title={title} language={language} destinations={navigation.destinations.flatMap(item => { const label = labels[item.key]; return label ? [{ ...item, label: localizedLabel(label, en) }] : []; })} onNavigate={href => { setHelpOpen(false); move(href); }} onClose={() => setHelpOpen(false)}/>, document.querySelector('.product-shell') ?? document.body)}
    {chatShown && chat.open && !onCopilotPage && createPortal(<CopilotChatDrawer owner={chatShown} language={language} vessel={vessel} onNavigate={href => move(href)} onClose={() => { copilotChat.setOpen(chatShown, false); document.querySelector<HTMLElement>('.copilot-chat__toggle, .app-topbar .user-menu__trigger')?.focus(); }} onExpand={() => move(copilot!.href)}/>, document.querySelector('.product-shell') ?? document.body)}
    {searchOpen && createPortal(<WorkspaceSearch language={language} screens={menuPaletteScreens(menuItems, language, vesselKind)} authorization={navigation.loading ? 'pending' : navigation.failed ? 'unavailable' : navigation.canSearch ? 'allowed' : 'denied'} grant={navigation.searchGrant} onRetryAuthorization={navigation.retry} onClose={() => setSearchOwner(null)} onNavigate={href => move(href, () => setSearchOwner(null))}/>, document.querySelector('.product-shell') ?? document.body)}
  </>;
}
