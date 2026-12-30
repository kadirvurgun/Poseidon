import { sourceText } from "../i18n/messages";
import { ApiError, request } from './api';
import { isGuid } from './identifiers';
export type LensItem = {
    key: string;
    href: string;
    group: 'daily' | 'review';
};
export type Lens = {
    reference: string;
    tr: string;
    en: string;
    items: LensItem[];
};
export type Lenses = {
    tenantId: string;
    actorId: string;
    vesselId: string | null;
    mode: 'Fleet' | 'Ship' | 'Tug';
    state: 'Configured' | 'Missing' | 'Unavailable';
    version: string | null;
    lenses: Lens[];
    canSearch: boolean;
};
export const lensLabels: Record<string, readonly [
    string,
    string
]> = {
    'operational-downtime': [sourceText("tr", "pairs.m_0208af14c2c3282e"), sourceText("en", "pairs.m_0208af14c2c3282e")],
    'risk-assessment': [sourceText("tr", "pairs.m_2ba46e791f65fb5f"), sourceText("en", "pairs.m_2ba46e791f65fb5f")],
    'risk-template-library': [sourceText("tr", "pairs.m_c086860d120fa851"), sourceText("en", "pairs.m_c086860d120fa851")],
    'departure-signoff': [sourceText("tr", "pairs.m_9d2a4c6e8f0b1d35"), sourceText("en", "pairs.m_9d2a4c6e8f0b1d35")],
    'regulatory-review': [sourceText("tr", "pairs.m_3c8e1f5a7b2d9e40"), sourceText("en", "pairs.m_3c8e1f5a7b2d9e40")],
    'safety-inbox': [sourceText("tr", "pairs.m_1305000000000101"), sourceText("en", "pairs.m_1305000000000101")],
    'safety-workspace': [sourceText("tr", "pairs.m_1305000000000102"), sourceText("en", "pairs.m_1305000000000102")],
    'safety-command': [sourceText("tr", "pairs.m_1305000000000103"), sourceText("en", "pairs.m_1305000000000103")],
    'dpa-bridge': [sourceText("tr", "pairs.m_1305000000000104"), sourceText("en", "pairs.m_1305000000000104")],
    'masters-command': [sourceText("tr", "pairs.m_1305000000000105"), sourceText("en", "pairs.m_1305000000000105")],
    'management-of-change': [sourceText("tr", "pairs.m_1305000000000106"), sourceText("en", "pairs.m_1305000000000106")],
    'emergency-readiness': [sourceText("tr", "pairs.m_1305000000000107"), sourceText("en", "pairs.m_1305000000000107")],
    'safety-barrier-health': [sourceText("tr", "pairs.m_1305000000000108"), sourceText("en", "pairs.m_1305000000000108")],
    'safety-intelligence': [sourceText("tr", "pairs.m_1305000000000109"), sourceText("en", "pairs.m_1305000000000109")],
    'safety-performance': [sourceText("tr", "pairs.m_130500000000010a"), sourceText("en", "pairs.m_130500000000010a")],
    'fleet-control-tower': [sourceText("tr", "pairs.m_130500000000010b"), sourceText("en", "pairs.m_130500000000010b")],
    'fleet-risk-clusters': [sourceText("tr", "pairs.m_130500000000010c"), sourceText("en", "pairs.m_130500000000010c")],
    'fleet-learning': [sourceText("tr", "pairs.m_130500000000010d"), sourceText("en", "pairs.m_130500000000010d")],
    'my-safety-impact': [sourceText("tr", "pairs.m_130500000000010e"), sourceText("en", "pairs.m_130500000000010e")],
    'technical-workspace': [sourceText("tr", "pairs.m_1305000000000001"), sourceText("en", "pairs.m_1305000000000001")],
    'asset-reliability': [sourceText("tr", "pairs.m_130500000000000a"), sourceText("en", "pairs.m_130500000000000a")],
    'job-pool': [sourceText("tr", "pairs.m_1305000000000002"), sourceText("en", "pairs.m_1305000000000002")],
    'maintenance-history': [sourceText("tr", "pairs.m_1305000000000003"), sourceText("en", "pairs.m_1305000000000003")],
    'running-hours-meter': [sourceText("tr", "pairs.m_1305000000000005"), sourceText("en", "pairs.m_1305000000000005")],
    'condition-monitoring': [sourceText("tr", "pairs.m_1305000000000008"), sourceText("en", "pairs.m_1305000000000008")],
    'reliability-analytics': [sourceText("tr", "pairs.m_130500000000000b"), sourceText("en", "pairs.m_130500000000000b")],
    'spare-parts-catalog': [sourceText("tr", "pairs.m_1305000000000006"), sourceText("en", "pairs.m_1305000000000006")],
    'inventory-stock': [sourceText("tr", "pairs.m_1305000000000007"), sourceText("en", "pairs.m_1305000000000007")],
    'supplier-order-tracking': [sourceText("tr", "pairs.m_1305000000000009"), sourceText("en", "pairs.m_1305000000000009")],
    'pms-command-center': [sourceText("tr", "pairs.m_8c3e1f0a5d2b7c41"), sourceText("en", "pairs.m_8c3e1f0a5d2b7c41")],
    'service-engineer-report': [sourceText("tr", "pairs.m_8c3e1f0a5d2b7c42"), sourceText("en", "pairs.m_8c3e1f0a5d2b7c42")],
    'safety-events': [sourceText("tr", "pairs.m_8a32195b2423b0ae"), sourceText("en", "pairs.m_8a32195b2423b0ae")],
    'command-center': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2401"), sourceText("en", "pairs.m_5c0a1d3e7b9f2401")],
    'production-home': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2402"), sourceText("en", "pairs.m_5c0a1d3e7b9f2402")],
    'command-bridge': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2403"), sourceText("en", "pairs.m_5c0a1d3e7b9f2403")],
    'fleet-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2404"), sourceText("en", "pairs.m_5c0a1d3e7b9f2404")],
    'vessel-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2405"), sourceText("en", "pairs.m_5c0a1d3e7b9f2405")],
    'master-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2406"), sourceText("en", "pairs.m_5c0a1d3e7b9f2406")],
    'dpa-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2407"), sourceText("en", "pairs.m_5c0a1d3e7b9f2407")],
    'chief-engineer-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2408"), sourceText("en", "pairs.m_5c0a1d3e7b9f2408")],
    'chief-officer-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2409"), sourceText("en", "pairs.m_5c0a1d3e7b9f2409")],
    'crew-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f240a"), sourceText("en", "pairs.m_5c0a1d3e7b9f240a")],
    'auditor-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f240b"), sourceText("en", "pairs.m_5c0a1d3e7b9f240b")],
    'admin-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f240c"), sourceText("en", "pairs.m_5c0a1d3e7b9f240c")],
    'regulatory-library': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3001"), sourceText("en", "pairs.m_7c1d2e9a4b6f3001")],
    'compliance-workspace': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3002"), sourceText("en", "pairs.m_7c1d2e9a4b6f3002")],
    'regulatory-control': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3003"), sourceText("en", "pairs.m_7c1d2e9a4b6f3003")],
    'unified-regulatory': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3004"), sourceText("en", "pairs.m_7c1d2e9a4b6f3004")],
    'regulatory-coverage-matrix': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3005"), sourceText("en", "pairs.m_7c1d2e9a4b6f3005")],
    'requirement-master': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3006"), sourceText("en", "pairs.m_7c1d2e9a4b6f3006")],
    'regulatory-trace': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3007"), sourceText("en", "pairs.m_7c1d2e9a4b6f3007")],
    'applicability': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3008"), sourceText("en", "pairs.m_7c1d2e9a4b6f3008")],
    'emission-applicability': [sourceText("tr", "pairs.m_e1a5000000000001"), sourceText("en", "pairs.m_e1a5000000000001")],
    'emissions': [sourceText("tr", "pairs.m_e505000000000001"), sourceText("en", "pairs.m_e505000000000001")],
    'emission-factors': [sourceText("tr", "pairs.m_e505000000000002"), sourceText("en", "pairs.m_e505000000000002")],
    'master-sms-review': [sourceText("tr", "pairs.m_11a0000000000001"), sourceText("en", "pairs.m_11a0000000000001")],
    'crew-appraisals': [sourceText("tr", "pairs.m_11b0000000000001"), sourceText("en", "pairs.m_11b0000000000001")],
    'my-profile': [sourceText("tr", "pairs.m_06a0000000000001"), sourceText("en", "pairs.m_06a0000000000001")],
    'self-service-reviews': [sourceText("tr", "pairs.m_06a0000000000002"), sourceText("en", "pairs.m_06a0000000000002")],
    'risk-starters': [sourceText("tr", "pairs.m_09a0000000000001"), sourceText("en", "pairs.m_09a0000000000001")],
    'appraisal-templates': [sourceText("tr", "pairs.m_11b0000000000002"), sourceText("en", "pairs.m_11b0000000000002")],
    'regulatory-source-governance': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3009"), sourceText("en", "pairs.m_7c1d2e9a4b6f3009")],
    'ism-requirements': [sourceText("tr", "pairs.m_7c1d2e9a4b6f300a"), sourceText("en", "pairs.m_7c1d2e9a4b6f300a")],
    'ism-atomic': [sourceText("tr", "pairs.m_7c1d2e9a4b6f300b"), sourceText("en", "pairs.m_7c1d2e9a4b6f300b")],
    'ism-complete-map': [sourceText("tr", "pairs.m_7c1d2e9a4b6f300c"), sourceText("en", "pairs.m_7c1d2e9a4b6f300c")],
    'solas-control': [sourceText("tr", "pairs.m_7c1d2e9a4b6f300d"), sourceText("en", "pairs.m_7c1d2e9a4b6f300d")],
    'solas-chapters': [sourceText("tr", "pairs.m_7c1d2e9a4b6f300e"), sourceText("en", "pairs.m_7c1d2e9a4b6f300e")],
    'stcw-control': [sourceText("tr", "pairs.m_7c1d2e9a4b6f300f"), sourceText("en", "pairs.m_7c1d2e9a4b6f300f")],
    'mlc-control': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3010"), sourceText("en", "pairs.m_7c1d2e9a4b6f3010")],
    'marpol-control': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3011"), sourceText("en", "pairs.m_7c1d2e9a4b6f3011")],
    'regulatory-corpus': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3012"), sourceText("en", "pairs.m_7c1d2e9a4b6f3012")],
    'regulatory-schema': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3013"), sourceText("en", "pairs.m_7c1d2e9a4b6f3013")],
    'regulatory-change-register': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3014"), sourceText("en", "pairs.m_7c1d2e9a4b6f3014")],
    'regulatory-versioning': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3015"), sourceText("en", "pairs.m_7c1d2e9a4b6f3015")],
    'regulatory-impact': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3016"), sourceText("en", "pairs.m_7c1d2e9a4b6f3016")],
    'regulatory-change-radar': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3017"), sourceText("en", "pairs.m_7c1d2e9a4b6f3017")],
    'why-engine': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3101"), sourceText("en", "pairs.m_7c1d2e9a4b6f3101")],
    'operational-control-library': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3102"), sourceText("en", "pairs.m_7c1d2e9a4b6f3102")],
    'verification-gates': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3103"), sourceText("en", "pairs.m_7c1d2e9a4b6f3103")],
    'applicability-rule-builder': [sourceText("tr", "pairs.m_7c1d2e9a4b6f3104"), sourceText("en", "pairs.m_7c1d2e9a4b6f3104")],
    'my-vessel': [sourceText("tr", "pairs.m_a2e0002000000005"), sourceText("en", "pairs.m_a2e0002000000005")],
    'tug-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2502"), sourceText("en", "pairs.m_5c0a1d3e7b9f2502")],
    'operations-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2503"), sourceText("en", "pairs.m_5c0a1d3e7b9f2503")],
    'ship-operations': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2504"), sourceText("en", "pairs.m_5c0a1d3e7b9f2504")],
    'vessel-type-hub': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2505"), sourceText("en", "pairs.m_5c0a1d3e7b9f2505")],
    'tanker-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2506"), sourceText("en", "pairs.m_5c0a1d3e7b9f2506")],
    'oil-tanker-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2507"), sourceText("en", "pairs.m_5c0a1d3e7b9f2507")],
    'chemical-tanker-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2508"), sourceText("en", "pairs.m_5c0a1d3e7b9f2508")],
    'gas-tanker-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2509"), sourceText("en", "pairs.m_5c0a1d3e7b9f2509")],
    'cargo-applicability': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2801"), sourceText("en", "pairs.m_5c0a1d3e7b9f2801")],
    'imdg-control': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2802"), sourceText("en", "pairs.m_5c0a1d3e7b9f2802")],
    'bulk-cargo-readiness': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2803"), sourceText("en", "pairs.m_5c0a1d3e7b9f2803")],
    'dangerous-goods-response': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2804"), sourceText("en", "pairs.m_5c0a1d3e7b9f2804")],
    'bulk-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f250a"), sourceText("en", "pairs.m_5c0a1d3e7b9f250a")],
    'container-workspace': [sourceText("tr", "pairs.m_5c0a1d3e7b9f250b"), sourceText("en", "pairs.m_5c0a1d3e7b9f250b")],
    'special-ship-profile': [sourceText("tr", "pairs.m_5c0a1d3e7b9f250c"), sourceText("en", "pairs.m_5c0a1d3e7b9f250c")],
    'voyage-live': [sourceText("tr", "pairs.m_5c0a1d3e7b9f250d"), sourceText("en", "pairs.m_5c0a1d3e7b9f250d")],
    'arrival-readiness': [sourceText("tr", "pairs.m_5c0a1d3e7b9f250e"), sourceText("en", "pairs.m_5c0a1d3e7b9f250e")],
    'environmental-ops': [sourceText("tr", "pairs.m_5c0a1d3e7b9f250f"), sourceText("en", "pairs.m_5c0a1d3e7b9f250f")],
    'colreg-navigation': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2510"), sourceText("en", "pairs.m_5c0a1d3e7b9f2510")],
    'watch-handover': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2511"), sourceText("en", "pairs.m_5c0a1d3e7b9f2511")],
    'controlled-knowledge': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2601"), sourceText("en", "pairs.m_5c0a1d3e7b9f2601")],
    'evidence-quality': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2602"), sourceText("en", "pairs.m_5c0a1d3e7b9f2602")],
    'integration-hub': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2603"), sourceText("en", "pairs.m_5c0a1d3e7b9f2603")],
    'connector-catalog': [sourceText("tr", "pairs.m_1305000000000161"), sourceText("en", "pairs.m_1305000000000161")],
    'integration-mapping': [sourceText("tr", "pairs.m_1305000000000162"), sourceText("en", "pairs.m_1305000000000162")],
    'workflow-engine': [sourceText("tr", "pairs.m_1305000000000171"), sourceText("en", "pairs.m_1305000000000171")],
    'integration-events': [sourceText("tr", "pairs.m_1305000000000163"), sourceText("en", "pairs.m_1305000000000163")],
    'decision-center': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2604"), sourceText("en", "pairs.m_5c0a1d3e7b9f2604")],
    'mobile-operations': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2605"), sourceText("en", "pairs.m_5c0a1d3e7b9f2605")],
    'recommendation-inbox': [sourceText("tr", "pairs.m_13b0000000000001"), sourceText("en", "pairs.m_13b0000000000001")],
    'safety-digital-twin': [sourceText("tr", "pairs.m_13b0000000000002"), sourceText("en", "pairs.m_13b0000000000002")],
    'future-regulation-sandbox': [sourceText("tr", "pairs.m_13b0000000000003"), sourceText("en", "pairs.m_13b0000000000003")],
    'regulatory-ai-governance': [sourceText("tr", "pairs.m_13b0000000000004"), sourceText("en", "pairs.m_13b0000000000004")],
    'recognition-review': [sourceText("tr", "pairs.m_13b0000000000005"), sourceText("en", "pairs.m_13b0000000000005")],
    'reward-and-incentive': [sourceText("tr", "pairs.m_7a1e000000000005"), sourceText("en", "pairs.m_7a1e000000000005")],
    'idea-inbox': [sourceText("tr", "pairs.m_1de0000000000001"), sourceText("en", "pairs.m_1de0000000000001")],
    'idea-new': [sourceText("tr", "pairs.m_1de0000000000002"), sourceText("en", "pairs.m_1de0000000000002")],
    'idea-evaluation': [sourceText("tr", "pairs.m_1de0000000000003"), sourceText("en", "pairs.m_1de0000000000003")],
    'idea-benefit': [sourceText("tr", "pairs.m_1de0000000000004"), sourceText("en", "pairs.m_1de0000000000004")],
    'idea-history': [sourceText("tr", "pairs.m_1de0000000000005"), sourceText("en", "pairs.m_1de0000000000005")],
    'risk-register': [sourceText("tr", "pairs.m_1de0000000000006"), sourceText("en", "pairs.m_1de0000000000006")],
    'risk-periodic-review': [sourceText("tr", "pairs.m_1de0000000000007"), sourceText("en", "pairs.m_1de0000000000007")],
    'risk-control-matrix': [sourceText("tr", "pairs.m_1de0000000000008"), sourceText("en", "pairs.m_1de0000000000008")],
    'action-plan': [sourceText("tr", "pairs.m_1de0000000000009"), sourceText("en", "pairs.m_1de0000000000009")],
    'safety-register': [sourceText("tr", "pairs.m_5a1e000000000001"), sourceText("en", "pairs.m_5a1e000000000001")],
    'safety-culture-pulse': [sourceText("tr", "pairs.m_13b0000000000006"), sourceText("en", "pairs.m_13b0000000000006")],
    'customer-value': [sourceText("tr", "pairs.m_13b0000000000007"), sourceText("en", "pairs.m_13b0000000000007")],
    'poseidon-copilot': [sourceText("tr", "pairs.m_13b0000000000008"), sourceText("en", "pairs.m_13b0000000000008")],
    'mobile-task-center': [sourceText("tr", "pairs.m_a2e0002000000002"), sourceText("en", "pairs.m_a2e0002000000002")],
    'seafarer-welfare': [sourceText("tr", "pairs.m_13a0000000000002"), sourceText("en", "pairs.m_13a0000000000002")],
    'confidential-reporting': [sourceText("tr", "pairs.m_13a0000000000003"), sourceText("en", "pairs.m_13a0000000000003")],
    'qr-asset-scan': [sourceText("tr", "pairs.m_13a0000000000004"), sourceText("en", "pairs.m_13a0000000000004")],
    'crew-competence': [sourceText("tr", "pairs.m_13a0000000000005"), sourceText("en", "pairs.m_13a0000000000005")],
    'management-governance': [sourceText("tr", "pairs.m_1305000000000151"), sourceText("en", "pairs.m_1305000000000151")],
    'management-review': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2606"), sourceText("en", "pairs.m_5c0a1d3e7b9f2606")],
    'pilot-mode': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2607"), sourceText("en", "pairs.m_5c0a1d3e7b9f2607")],
    'production-readiness': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2608"), sourceText("en", "pairs.m_5c0a1d3e7b9f2608")],
    'cyber-incident': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2609"), sourceText("en", "pairs.m_5c0a1d3e7b9f2609")],
    'cyber-control': [sourceText("tr", "pairs.m_5c0a1d3e7b9f260a"), sourceText("en", "pairs.m_5c0a1d3e7b9f260a")],
    'cyber-readiness': [sourceText("tr", "pairs.m_5c0a1d3e7b9f260b"), sourceText("en", "pairs.m_5c0a1d3e7b9f260b")],
    'cyber-readiness-dashboard': [sourceText("tr", "pairs.m_5c0a1d3e7b9f260c"), sourceText("en", "pairs.m_5c0a1d3e7b9f260c")],
    'digital-assets': [sourceText("tr", "pairs.m_4ad0050000000001"), sourceText("en", "pairs.m_4ad0050000000001")],
    vdr: [sourceText("tr", "pairs.m_7d4c000000000001"), sourceText("en", "pairs.m_7d4c000000000001")],
    'api-keys': [sourceText("tr", "pairs.m_a080000000000001"), sourceText("en", "pairs.m_a080000000000001")],
    'ais-map': [sourceText("tr", "pairs.m_a150000000000001"), sourceText("en", "pairs.m_a150000000000001")],
    'remote-operations': [sourceText("tr", "pairs.m_a2d8000000000001"), sourceText("en", "pairs.m_a2d8000000000001")],
    'cyber-resilience': [sourceText("tr", "pairs.m_4ad0030000000001"), sourceText("en", "pairs.m_4ad0030000000001")],
    'psc-readiness-2026': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2701"), sourceText("en", "pairs.m_5c0a1d3e7b9f2701")],
    'statutory-readiness': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2702"), sourceText("en", "pairs.m_5c0a1d3e7b9f2702")],
    'cert-document-register': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2703"), sourceText("en", "pairs.m_5c0a1d3e7b9f2703")],
    'inspection-memory': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2704"), sourceText("en", "pairs.m_5c0a1d3e7b9f2704")],
    'assurance-review': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2705"), sourceText("en", "pairs.m_5c0a1d3e7b9f2705")],
    'auditor-mode': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2706"), sourceText("en", "pairs.m_5c0a1d3e7b9f2706")],
    'ism-certification': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2707"), sourceText("en", "pairs.m_5c0a1d3e7b9f2707")],
    'mlc-certification': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2708"), sourceText("en", "pairs.m_5c0a1d3e7b9f2708")],
    'isps-security': [sourceText("tr", "pairs.m_5c0a1d3e7b9f2709"), sourceText("en", "pairs.m_5c0a1d3e7b9f2709")],
    'bwm-compliance': [sourceText("tr", "pairs.m_5c0a1d3e7b9f270a"), sourceText("en", "pairs.m_5c0a1d3e7b9f270a")],
    'loadline-control': [sourceText("tr", "pairs.m_5c0a1d3e7b9f270b"), sourceText("en", "pairs.m_5c0a1d3e7b9f270b")],
    'environmental-records': [sourceText("tr", "pairs.m_5c0a1d3e7b9f270c"), sourceText("en", "pairs.m_5c0a1d3e7b9f270c")],
    'executive-dashboard': [sourceText("tr", "pairs.m_7e51a0c3d9b84f10"), sourceText("en", "pairs.m_7e51a0c3d9b84f10")],
    'analytics-reports': [sourceText("tr", "pairs.m_7e51a0c3d9b84f11"), sourceText("en", "pairs.m_7e51a0c3d9b84f11")],
    'metric-catalog': [sourceText("tr", "pairs.m_7e51a0c3d9b84f12"), sourceText("en", "pairs.m_7e51a0c3d9b84f12")],
    'data-trust-center': [sourceText("tr", "pairs.m_a51d0c7e3f9b2481"), sourceText("en", "pairs.m_a51d0c7e3f9b2481")],
    'industry-assurance': [sourceText("tr", "pairs.m_b62e1f8d4a0c3592"), sourceText("en", "pairs.m_b62e1f8d4a0c3592")],
    'voice-event-draft': [sourceText("tr", "pairs.m_9a7c51e0d3b2f461"), sourceText("en", "pairs.m_9a7c51e0d3b2f461")],
    'document-compare': [sourceText("tr", "pairs.m_9a7c51e0d3b2f462"), sourceText("en", "pairs.m_9a7c51e0d3b2f462")],
    'role-uat': [sourceText("tr", "pairs.m_5b1e7c9d3a2f4e60"), sourceText("en", "pairs.m_5b1e7c9d3a2f4e60")],
    'pilot-gate': [sourceText("tr", "pairs.m_5b1e7c9d3a2f4e61"), sourceText("en", "pairs.m_5b1e7c9d3a2f4e61")],
    'pilot-program': [sourceText("tr", "pairs.m_5b1e7c9d3a2f4e62"), sourceText("en", "pairs.m_5b1e7c9d3a2f4e62")],
    'position-definitions': [sourceText("tr", "pairs.m_7a1e000000000001"), sourceText("en", "pairs.m_7a1e000000000001")], 'training-plan': [sourceText("tr", "pairs.m_7a1e000000000002"), sourceText("en", "pairs.m_7a1e000000000002")],
    'crew-qualification-review': [sourceText("tr", "pairs.m_7a1e000000000003"), sourceText("en", "pairs.m_7a1e000000000003")], 'crew-hr-dashboard': [sourceText("tr", "pairs.m_7a1e000000000004"), sourceText("en", "pairs.m_7a1e000000000004")],
    'people-workspace': [sourceText("tr", "pairs.m_5201a0b000000001"), sourceText("en", "pairs.m_5201a0b000000001")], 'crew-assignments': [sourceText("tr", "pairs.m_5201a0b000000002"), sourceText("en", "pairs.m_5201a0b000000002")],
    'account': [sourceText("tr", "pairs.m_1d0c1a0000000001"), sourceText("en", "pairs.m_1d0c1a0000000001")],
    'identity-admin': [sourceText("tr", "pairs.m_1d0c1a0000000002"), sourceText("en", "pairs.m_1d0c1a0000000002")],
    'platform-admin': [sourceText("tr", "pairs.m_1d0c1a0000000003"), sourceText("en", "pairs.m_1d0c1a0000000003")],
    'user-admin': [sourceText("tr", "pairs.m_7c3d9a1e5b2f4a68"), sourceText("en", "pairs.m_7c3d9a1e5b2f4a68")],
    'tenant-configuration': [sourceText("tr", "pairs.m_54010c24e7a1b301"), sourceText("en", "pairs.m_54010c24e7a1b301")],
    'system-lookups': [sourceText("tr", "pairs.m_c0f1a2b3c4d5e601"), sourceText("en", "pairs.m_c0f1a2b3c4d5e601")],
    'system-branding': [sourceText("tr", "pairs.m_c0f1a2b3c4d5e602"), sourceText("en", "pairs.m_c0f1a2b3c4d5e602")],
    'report-builder': [sourceText("tr", "pairs.m_c0f1a2b3c4d5e603"), sourceText("en", "pairs.m_c0f1a2b3c4d5e603")],
    'permission-matrix': [sourceText("tr", "pairs.m_c0f1a2b3c4d5e604"), sourceText("en", "pairs.m_c0f1a2b3c4d5e604")],
    'high-risk-work': [sourceText("tr", "pairs.m_04076d4cdaa5ec7d"), sourceText("en", "pairs.m_04076d4cdaa5ec7d")],
    'ptw-center': [sourceText("tr", "pairs.m_9a0c1205b0000001"), sourceText("en", "pairs.m_9a0c1205b0000001")],
    'work-order-center': [sourceText("tr", "pairs.m_8b20599d8e3aae73"), sourceText("en", "pairs.m_8b20599d8e3aae73")],
    'critical-spares': [sourceText("tr", "pairs.m_5e7a1c0d2b4f9b10"), sourceText("en", "pairs.m_5e7a1c0d2b4f9b10")],
    defects: [sourceText("tr", "pairs.m_e3d6ff22743649dc"), sourceText("en", "pairs.m_e3d6ff22743649dc")],
    'fuel-bunker-log': [sourceText("tr", "pairs.m_4409cb4e233ec268"), sourceText("en", "pairs.m_4409cb4e233ec268")], 'port-activity-sof': [sourceText("tr", "pairs.m_13875df296e09add"), sourceText("en", "pairs.m_13875df296e09add")],
    'certificate-command-center': [sourceText("tr", "pairs.m_49dd4df69d1c0e57"), sourceText("en", "pairs.m_49dd4df69d1c0e57")], 'renewal-workflow': [sourceText("tr", "pairs.m_0e4b1a01b223bd75"), sourceText("en", "pairs.m_0e4b1a01b223bd75")],
    'pre-survey-checklist': [sourceText("tr", "pairs.m_5e7a1c0d2b4f9a01"), sourceText("en", "pairs.m_5e7a1c0d2b4f9a01")], 'survey-planner': [sourceText("tr", "pairs.m_5e7a1c0d2b4f9a02"), sourceText("en", "pairs.m_5e7a1c0d2b4f9a02")],
    'noon-report': [sourceText("tr", "pairs.m_ff485806c57476ca"), sourceText("en", "pairs.m_ff485806c57476ca")], 'deck-daily-log': [sourceText("tr", "pairs.m_75d4c27ced71efda"), sourceText("en", "pairs.m_75d4c27ced71efda")], 'engine-daily-log': [sourceText("tr", "pairs.m_21eb6ede9f2b37f9"), sourceText("en", "pairs.m_21eb6ede9f2b37f9")],
    'approval-inbox': [sourceText("tr", "pairs.m_07a0000000000001"), sourceText("en", "pairs.m_07a0000000000001")], today: [sourceText("tr", "pairs.m_14d5741b2e6e2585"), sourceText("en", "pairs.m_14d5741b2e6e2585")], fleet: [sourceText("tr", "pairs.m_624c9bbf6ccfa3dd"), sourceText("en", "pairs.m_624c9bbf6ccfa3dd")], companies: [sourceText("tr", "pairs.m_3ff4996c5348b429"), sourceText("en", "pairs.m_3ff4996c5348b429")], 'vessel-registry': [sourceText("tr", "pairs.m_d3f1000000000001"), sourceText("en", "pairs.m_d3f1000000000001")], 'fleet-groups': [sourceText("tr", "pairs.m_d3f1000000000004"), sourceText("en", "pairs.m_d3f1000000000004")], 'vessel-types': [sourceText("tr", "pairs.m_d3f1000000000005"), sourceText("en", "pairs.m_d3f1000000000005")], 'part-catalog': [sourceText("tr", "pairs.m_d3f100000000000a"), sourceText("en", "pairs.m_d3f100000000000a")], 'training-types': [sourceText("tr", "pairs.m_d3f100000000000c"), sourceText("en", "pairs.m_d3f100000000000c")], 'due-notices': [sourceText("tr", "pairs.m_d3f10000000000f3"), sourceText("en", "pairs.m_d3f10000000000f3")], 'equipment-types': [sourceText("tr", "pairs.m_d3f10000000000e7"), sourceText("en", "pairs.m_d3f10000000000e7")], 'supplier-master': [sourceText("tr", "pairs.m_a120000000000001"), sourceText("en", "pairs.m_a120000000000001")], 'stock-ledger': [sourceText("tr", "pairs.m_a120000000000002"), sourceText("en", "pairs.m_a120000000000002")], 'stock-locations': [sourceText("tr", "pairs.m_a120000000000003"), sourceText("en", "pairs.m_a120000000000003")], 'purchase-requisitions': [sourceText("tr", "pairs.m_a120000000000004"), sourceText("en", "pairs.m_a120000000000004")], 'purchase-rfqs': [sourceText("tr", "pairs.m_a120000000000005"), sourceText("en", "pairs.m_a120000000000005")], 'purchase-orders': [sourceText("tr", "pairs.m_a120000000000006"), sourceText("en", "pairs.m_a120000000000006")], 'purchase-approval-limits': [sourceText("tr", "pairs.m_a120000000000007"), sourceText("en", "pairs.m_a120000000000007")], 'finance-budgets': [sourceText("tr", "pairs.m_a130000000000001"), sourceText("en", "pairs.m_a130000000000001")], 'finance-invoices': [sourceText("tr", "pairs.m_a130000000000002"), sourceText("en", "pairs.m_a130000000000002")], 'supplier-portal-links': [sourceText("tr", "pairs.m_a130000000000003"), sourceText("en", "pairs.m_a130000000000003")], 'finance-settings': [sourceText("tr", "pairs.m_a130000000000004"), sourceText("en", "pairs.m_a130000000000004")], 'payroll': [sourceText("tr", "pairs.m_a140000000000001"), sourceText("en", "pairs.m_a140000000000001")], 'payroll-expenses': [sourceText("tr", "pairs.m_a140000000000002"), sourceText("en", "pairs.m_a140000000000002")], 'payroll-allotments': [sourceText("tr", "pairs.m_a140000000000003"), sourceText("en", "pairs.m_a140000000000003")], 'wage-scales': [sourceText("tr", "pairs.m_a140000000000004"), sourceText("en", "pairs.m_a140000000000004")], 'setup-checklist': [sourceText("tr", "pairs.m_d3f100000000000b"), sourceText("en", "pairs.m_d3f100000000000b")], 'ports': [sourceText("tr", "pairs.m_d3f1000000000006"), sourceText("en", "pairs.m_d3f1000000000006")], 'suppliers': [sourceText("tr", "pairs.m_d3f1000000000007"), sourceText("en", "pairs.m_d3f1000000000007")], 'ptw-work-types': [sourceText("tr", "pairs.m_d3f1000000000008"), sourceText("en", "pairs.m_d3f1000000000008")], 'required-certificates': [sourceText("tr", "pairs.m_d3f1000000000009"), sourceText("en", "pairs.m_d3f1000000000009")], 'credential-types': [sourceText("tr", "pairs.m_c7ed000000000001"), sourceText("en", "pairs.m_c7ed000000000001")], crew: [sourceText("tr", "pairs.m_9c7ff80bf1b60400"), sourceText("en", "pairs.m_9c7ff80bf1b60400")],
    equipment: [sourceText("tr", "pairs.m_77e9d3d4c2e4b44f"), sourceText("en", "pairs.m_77e9d3d4c2e4b44f")], maintenance: [sourceText("tr", "pairs.m_21f68c2e5c640595"), sourceText("en", "pairs.m_21f68c2e5c640595")], import: [sourceText("tr", "pairs.m_f1779f35acec39d7"), sourceText("en", "pairs.m_f1779f35acec39d7")],
    'data-reconciliation': [sourceText("tr", "pairs.m_e5831d38d264db25"), sourceText("en", "pairs.m_e5831d38d264db25")],
    audit: [sourceText("tr", "pairs.m_9f8662ba28b5b4fc"), sourceText("en", "pairs.m_9f8662ba28b5b4fc")],
    'audit-ready': [sourceText("tr", "pairs.m_372c48ba7e84c124"), sourceText("en", "pairs.m_372c48ba7e84c124")], sources: [sourceText("tr", "pairs.m_d52797a6e362de20"), sourceText("en", "pairs.m_d52797a6e362de20")], requirements: [sourceText("tr", "pairs.m_d6ad4bb19c60b2b2"), sourceText("en", "pairs.m_d6ad4bb19c60b2b2")],
    'competency-pool': [sourceText("tr", "pairs.m_5300a0b000000001"), sourceText("en", "pairs.m_5300a0b000000001")],
    'competency-management': [sourceText("tr", "pairs.m_5300a0b000000002"), sourceText("en", "pairs.m_5300a0b000000002")],
    'watchkeeping': [sourceText("tr", "pairs.m_5300a0b000000003"), sourceText("en", "pairs.m_5300a0b000000003")],
    'emergency-role-readiness': [sourceText("tr", "pairs.m_5300a0b000000004"), sourceText("en", "pairs.m_5300a0b000000004")],
    'crew-eligibility': [sourceText("tr", "pairs.m_5300a0b000000005"), sourceText("en", "pairs.m_5300a0b000000005")],
    'crew-rotation-planner': [sourceText("tr", "pairs.m_5300a0b000000006"), sourceText("en", "pairs.m_5300a0b000000006")],
    'ocimf-crew-matrix': [sourceText("tr", "pairs.m_5300a0b000000007"), sourceText("en", "pairs.m_5300a0b000000007")],
    'fatigue-intelligence': [sourceText("tr", "pairs.m_5300a0b000000008"), sourceText("en", "pairs.m_5300a0b000000008")],
    'crew-certificates': [sourceText("tr", "pairs.m_57a1c0ce00000001"), sourceText("en", "pairs.m_57a1c0ce00000001")], 'training-position-matrix': [sourceText("tr", "pairs.m_57a1c0ce00000002"), sourceText("en", "pairs.m_57a1c0ce00000002")], 'safe-manning': [sourceText("tr", "pairs.m_57a1c0ce00000003"), sourceText("en", "pairs.m_57a1c0ce00000003")],
    'tug-command': [sourceText("tr", "pairs.m_21739423fc15322f"), sourceText("en", "pairs.m_21739423fc15322f")], 'tug-job-board': [sourceText("tr", "pairs.m_326009e7c4fb72c6"), sourceText("en", "pairs.m_326009e7c4fb72c6")], 'tug-job-intake': [sourceText("tr", "pairs.m_967bfbc16e73959c"), sourceText("en", "pairs.m_967bfbc16e73959c")],
    'tug-assignment': [sourceText("tr", "pairs.m_e933a2eb7a19d5c1"), sourceText("en", "pairs.m_e933a2eb7a19d5c1")],
    'tug-readiness': [sourceText("tr", "pairs.m_ea1a685b360fc1b6"), sourceText("en", "pairs.m_ea1a685b360fc1b6")],
    'tug-equipment-readiness': [sourceText("tr", "pairs.m_5151864934be8fa1"), sourceText("en", "pairs.m_5151864934be8fa1")],
    'tug-weather': [sourceText("tr", "pairs.m_a7e2000000000001"), sourceText("en", "pairs.m_a7e2000000000001")],
    'tug-crew-readiness': [sourceText("tr", "pairs.m_13bb4091a158976a"), sourceText("en", "pairs.m_13bb4091a158976a")],
    'towage-plan': [sourceText("tr", "pairs.m_378130a9c426194c"), sourceText("en", "pairs.m_378130a9c426194c")],
    'towage-execution': [sourceText("tr", "pairs.m_a7ff6a594ad31c81"), sourceText("en", "pairs.m_a7ff6a594ad31c81")],
    'tug-daily-log': [sourceText("tr", "pairs.m_073dee70df0d133e"), sourceText("en", "pairs.m_073dee70df0d133e")],
    'tug-operation-history': [sourceText("tr", "pairs.m_8c8392446918f0da"), sourceText("en", "pairs.m_8c8392446918f0da")],
    'tug-operations-offline': [sourceText("tr", "pairs.m_6045fea6f2dedb7c"), sourceText("en", "pairs.m_6045fea6f2dedb7c")],
    'tug-demo-journey': [sourceText("tr", "pairs.m_c358e78b32f41ae3"), sourceText("en", "pairs.m_c358e78b32f41ae3")],
    'drydock-planning': [sourceText("tr", "pairs.m_7a31428311abb402"), sourceText("en", "pairs.m_7a31428311abb402")],
    'towage-risk-briefing': [sourceText("tr", "pairs.m_b75bd8b78f08cd52"), sourceText("en", "pairs.m_b75bd8b78f08cd52")],
};
const root: Record<string, string> = { crew: 'crew-roster', 'crew-certificates': 'crew-certificates', 'training-position-matrix': 'training-position-matrix', 'safe-manning': 'safe-manning', equipment: 'equipment-hierarchy', maintenance: 'maintenance-plan', import: 'excel-migration', 'data-reconciliation': 'data-reconciliation' };
// Same set as RegulatoryScreens.Screens on the server; every one takes an optional vessel.
export const regulatoryScreenKeys = ['regulatory-library', 'compliance-workspace', 'regulatory-control', 'unified-regulatory', 'regulatory-coverage-matrix', 'requirement-master', 'regulatory-trace', 'applicability', 'regulatory-source-governance', 'ism-requirements', 'ism-atomic', 'ism-complete-map', 'solas-control', 'solas-chapters', 'stcw-control', 'mlc-control', 'marpol-control', 'regulatory-corpus', 'regulatory-schema', 'regulatory-change-register', 'regulatory-versioning', 'regulatory-impact', 'regulatory-change-radar',
    'why-engine', 'operational-control-library', 'verification-gates', 'applicability-rule-builder'] as const;
// Same set as CommandDashboards.VesselHref on the server, plus the regulatory screens.
const vesselQueryKeys: readonly string[] = [...regulatoryScreenKeys, 'command-center', 'production-home', 'command-bridge', 'vessel-dashboard', 'master-dashboard', 'dpa-dashboard', 'chief-engineer-dashboard', 'chief-officer-dashboard', 'auditor-dashboard',
    'my-vessel', 'operations-workspace', 'ship-operations', 'vessel-type-hub', 'tanker-workspace', 'oil-tanker-workspace', 'chemical-tanker-workspace', 'gas-tanker-workspace', 'bulk-workspace', 'container-workspace', 'special-ship-profile', 'cargo-applicability', 'imdg-control', 'bulk-cargo-readiness', 'dangerous-goods-response', 'voyage-live', 'arrival-readiness', 'environmental-ops', 'colreg-navigation', 'watch-handover',
    'controlled-knowledge', 'evidence-quality', 'integration-hub', 'integration-events', 'decision-center', 'cyber-incident', 'cyber-control', 'cyber-readiness', 'cyber-readiness-dashboard',
    'psc-readiness-2026', 'statutory-readiness', 'cert-document-register', 'inspection-memory', 'assurance-review', 'auditor-mode', 'ism-certification', 'mlc-certification', 'isps-security', 'bwm-compliance', 'loadline-control', 'environmental-records', 'seafarer-welfare', 'safety-digital-twin', 'regulatory-ai-governance', 'poseidon-copilot'];
export function lensHref(key: string, vessel: string | null) {
    if (!Object.hasOwn(lensLabels, key))
        return null;
    if (['safety-inbox', 'safety-workspace', 'safety-command', 'dpa-bridge', 'masters-command', 'management-of-change', 'emergency-readiness', 'safety-barrier-health', 'safety-intelligence',
        'recommendation-inbox', 'future-regulation-sandbox', 'competency-management', 'crew-competence', 'qr-asset-scan', 'watchkeeping', 'emergency-role-readiness', 'crew-eligibility', 'crew-rotation-planner', 'ocimf-crew-matrix', 'fatigue-intelligence', 'audit-ready', 'operational-downtime', 'risk-assessment', 'pms-command-center', 'technical-workspace', 'asset-reliability', 'job-pool', 'maintenance-history', 'running-hours-meter', 'condition-monitoring', 'reliability-analytics', 'spare-parts-catalog', 'inventory-stock', 'supplier-order-tracking', 'departure-signoff', 'regulatory-review', 'service-engineer-report', 'voice-event-draft', 'document-compare', 'work-order-center', 'defects', 'fuel-bunker-log', 'port-activity-sof', 'noon-report', 'deck-daily-log', 'engine-daily-log', 'certificate-command-center', 'renewal-workflow', 'pre-survey-checklist'].includes(key))
        return vessel ? `/app/${key}/${vessel}` : `/app/${key}`;
    if (Object.hasOwn(root, key))
        return vessel ? `/app/${root[key]}/${vessel}` : null;
    return `/app/${key}${vessel && (key.startsWith('tug-') || key.startsWith('towage-') || key === 'drydock-planning' || key === 'ptw-center' || vesselQueryKeys.includes(key)) ? `?vessel=${vessel}` : vessel && key === 'today' ? `/${vessel}` : ''}`;
}
const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v);
const text = (v: unknown, max: number): v is string => typeof v === 'string' && v.length > 0 && v.length <= max && v.trim() === v && !/\p{Cc}/u.test(v);
function invalid(): never { throw new ApiError(502, 'invalid_navigation'); }
const lensesKeys = ['tenantId', 'actorId', 'vesselId', 'mode', 'state', 'version', 'lenses', 'canSearch'];
// Must equal the server's "review" set (WorkspaceLensPolicy.Available plus the vessel-scoped review
// items). A key missing here made every lens response invalid ("Menü kullanılamıyor") once a role
// mapped data-trust-center, industry-assurance or regulatory-review.
export const reviewKeys: readonly string[] = ['management-of-change', 'safety-barrier-health', 'safety-intelligence', 'safety-performance', 'fleet-control-tower', 'fleet-risk-clusters', 'fleet-learning',
    'audit', 'audit-ready', 'sources', 'requirements', 'import', 'data-reconciliation', 'certificate-command-center', 'renewal-workflow',
    'risk-template-library', 'high-risk-work', 'ptw-center', 'crew-certificates', 'pre-survey-checklist', 'crew-competence', 'training-position-matrix', 'survey-planner', 'safe-manning', 'data-trust-center',
    'industry-assurance', 'regulatory-review', 'analytics-reports', 'metric-catalog', 'management-review', 'management-governance', 'connector-catalog', 'integration-mapping', 'recommendation-inbox', 'recognition-review', 'reward-and-incentive', 'future-regulation-sandbox', 'workflow-engine', 'auditor-dashboard', 'competency-pool', 'competency-management', 'crew-eligibility',
    'ocimf-crew-matrix', 'fatigue-intelligence', ...regulatoryScreenKeys];
const closed = (v: Record<string, unknown>, keys: string[]) => Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k));
export function decodeLenses(value: unknown, tenant: string, actor: string, vessel: string | null): Lenses {
    // DEV-022: closed shapes at every level; a hidden count or denied-item list is rejected, never ignored.
    if (!isGuid(tenant) || !isGuid(actor) || vessel !== null && !isGuid(vessel) || !object(value) || !closed(value, lensesKeys) ||
        value.tenantId !== tenant || value.actorId !== actor || value.vesselId !== vessel ||
        typeof value.mode !== 'string' || !['Fleet', 'Ship', 'Tug'].includes(value.mode) || (vessel === null) !== (value.mode === 'Fleet') ||
        typeof value.state !== 'string' || !['Configured', 'Missing', 'Unavailable'].includes(value.state) || typeof value.canSearch !== 'boolean' ||
        !Array.isArray(value.lenses) || value.lenses.length > 16 ||
        (value.state === 'Configured' ? !text(value.version, 64) : value.version !== null || value.lenses.length !== 0))
        invalid();
    const lenses: Lens[] = [];
    for (const row of value.lenses) {
        if (!object(row) || !closed(row, ['reference', 'tr', 'en', 'items']) || !isGuid(row.reference) || lenses.some(x => x.reference === String(row.reference).toLowerCase()) ||
            !text(row.tr, 200) || !text(row.en, 200) || !Array.isArray(row.items) || row.items.length > Object.keys(lensLabels).length)
            invalid();
        const items: LensItem[] = [];
        for (const item of row.items) {
            if (!object(item) || !closed(item, ['key', 'href', 'group']) || typeof item.key !== 'string' || !Object.hasOwn(lensLabels, item.key) || typeof item.href !== 'string' || items.some(x => x.key === item.key) ||
                item.href !== lensHref(item.key, vessel) || (item.group !== 'daily' && item.group !== 'review') ||
                item.group !== (reviewKeys.includes(item.key) ? 'review' : 'daily') ||
                (value.mode === 'Ship' && (item.key.startsWith('tug-') || item.key.startsWith('towage-'))) || (value.mode === 'Tug' && ['fuel-bunker-log', 'port-activity-sof', 'operational-downtime'].includes(item.key)))
                invalid();
            items.push({ key: item.key, href: item.href as string, group: item.group });
        }
        lenses.push({ reference: row.reference.toLowerCase(), tr: row.tr, en: row.en, items });
    }
    return { tenantId: tenant, actorId: actor, vesselId: vessel, mode: value.mode as Lenses['mode'], state: value.state as Lenses['state'], version: value.version as string | null, canSearch: value.canSearch, lenses };
}
export async function loadLenses(tenant: string, actor: string, vessel: string | null, signal: AbortSignal) {
    return decodeLenses(await request<unknown>('workspace/lenses' + (vessel ? '/' + encodeURIComponent(vessel) : ''), signal), tenant, actor, vessel);
}
