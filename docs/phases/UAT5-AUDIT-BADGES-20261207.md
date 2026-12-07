# UAT5-AUDIT-BADGES-20261207 — central audit coverage, approval/safety badges, role landing

Status: AUTHORED, LOCALLY PARTLY VALIDATED SUBPACKAGE (branch `feature/uat5-audit-20261207`, base `integration/po-uat2-20261207`
89a26e04). PostgreSQL integration tests were written but not run locally (no Docker); they are DEFERRED to CI. Independent QA has
not run. This is not a canonical sprint or release gate.

Traceability: `UAT5-AUDIT-B02` (PO UAT B-02, T37, UAT-SEC-05), `UAT5-BADGES`, `UAT5-ROLE-LANDING`, `UAT5-DOC-NOTICES`.

## Source locators

| Item | Source |
|---|---|
| Central audit history must cover every business record family, scoped like the module | PO UAT findings B-02 / T37 / UAT-SEC-05 (07.12.2026); docs/security-baseline.md lines 19-21, AUDIT-TRACE-01 |
| Shell count badges ("Şerit ikonlarında bekleyen iş sayısı") | docs/menu-v2/menu-tree-20261207.txt line 18; docs/phases/UAT4-CONSISTENCY-OPS-20261207.md §3 |
| Role landing ("Rol panoları … Bugün ekranının rol görünümü; kişi kendi panosuna doğrudan iner") | docs/menu-v2/menu-tree-20261207.txt lines 11, 44, 115 |
| Read audit of list/detail reads | docs/security-baseline.md line 20 |

## 1. Central audit history (`backend/Poseidon.Api/AuditHistoryEndpoints.cs`)

Added 51 entity types (82 in total), each with a stable snake-case code:

| Family | Types | Read gate (same predicate as the module) | Record scope |
|---|---|---|---|
| Work permits, SIMOPS | WorkPermit, WorkPermitEvent, WorkPermitIsolation, WorkPermitGasReading, SimopsReview, SimopsReviewEvent | `PermitToWorkEndpoints.CanRead` | vessel scope |
| Risk | RiskAssessment, RiskAssessmentRevision, RiskAssessmentDecision, RiskAssessmentAcknowledgement, RiskPeriodicReview | `RiskAssessmentEndpoints.CanRead` | vessel scope |
| Risk templates / method | RiskTemplate, RiskTemplateRevision, RiskTemplateDecision, RiskTemplateSuggestion; RiskMethod | `RiskTemplateEndpoints.CanRead`; `CanReadMethods` | tenant rows: tenant-wide readers only |
| Safety event | SafetyEvent, SafetyEventRevision | `SafetyEventAccess.Reader` | vessel scope + the event is not DRAFT/WITHDRAWN (`SafetyEventReader.Visible`) |
| MOC | MocRecord, MocRevision, MocDecision, MocVessel, MocImpactAssessment, MocStep | `MocEndpoints.CanRead` | lead vessel scope |
| Work orders | WorkOrder, WorkOrderRevision, WorkOrderExecution, WorkOrderExecutionRevision | `WorkOrderEndpoints.CanRead` | vessel scope |
| Tug readiness (STOP/GO decisions) | TugReadinessDecision | `CanReadTug` | vessel scope |
| Ideas | IdeaRecord, IdeaEvent, IdeaEvaluation | `IdeaEndpoints.CanRead` | `IdeaEndpoints.Visible` (own ideas; sent ideas of own companies for evaluators) |
| Saved reports | ReportDefinition, ReportSchedule, ReportRun | `ReportDesignEndpoints.CanUse` | `ReportDesignEndpoints.Visible` (owner or active + shared with a role) |
| Tenant definitions (code list, added field set, severity policy) | TenantDefinition | `TenantDefinitionEndpoints.CanRead` (config.read, tenant-wide) | tenant |
| HR | Person, PersonFieldRevision, Employment, HrExitPlan, HrPlacement, HrAssignment, HrLeaveRequest, HrLeaveBalanceEntry, HrAbsence, HrContract, HrTransfer, HrDepartment, HrRuleSet, HrShiftTemplate, HrShiftRoster | `HrEndpoints.Allowed(actor, <per-type hr.*.read>)` (tenant-wide) | assignment rows also need their vessel in scope |

- All restrictions are applied before count, paging and detail (unchanged pattern). `Scoped` is now async only to load the
  reader's visible saved-report ids (at most 500, as the report centre).
- Privacy: summaries are the existing closed `AuditMetadata` projections (texts/reasons/values withheld). Rows of a safety event
  (`SafetyEvent`, `SafetyEventRevision`) and of an anonymous idea (`IdeaRecord`, `IdeaEvent`) withhold the actor: actor reference,
  role context, capability context and correlation id are null and `actorDisplay` is `Withheld`, unless the reader is that actor.
  The identity vault, reporter follow-up messages, command receipts and `HrStateChange` (its subject kind is not on the audit row)
  stay out.
- `IdeaEndpoints.Visible` and `ReportDesignEndpoints.Visible` became `internal` (no behaviour change).

Frontend (`frontend/src/product/audit-api.ts`, `AuditWorkspace.tsx`): the 51 types and codes; the new types' change fields are
checked by shape (field name `^[A-Z][A-Za-z]{1,47}$`; Allowlisted values must be a code without spaces, a number, a GUID or a
timestamp; withheld/revision-reference values must be null). Older types keep the exact per-field vocabulary. `Withheld` actor is
accepted only for the new types and only with null actor/role/capability/correlation. The detail panel has an "Open record"
link (`auditRecordHref`) to the module page (same routes as the notice bell). Labels TR + EN; the other 15 locales use English.

## 2. Shell badges (`backend/Poseidon.Api/WorkspaceBadgeEndpoints.cs`)

- `decision-center` (Today › Decisions): records waiting for a decision the caller may give — risk assessments and MOC in
  `IN_REVIEW`, work permits and safety investigations in `SUBMITTED`, risk template revisions in `IN_REVIEW`; vessels of the
  caller's scope only; only with the module's decision predicate (`RiskAssessmentEndpoints.CanApprove`, `PermitToWorkEndpoints.CanApprove`,
  `MocEndpoints.CanReview/CanApprove`, `SafetyEventAccess.Reviewer`, `RiskTemplateEndpoints.CanPublish`); never a record whose
  author list holds the caller; for MOC not a cycle the caller already decided. Offered only when `decision-center` is in the
  caller's own menu projection.
- `safety-events`: submitted safety events not yet triaged on vessels in scope, for a triager.
- One failing source makes the badge UNKNOWN (never 0); counts capped at 100.
- Read audit: kept as one `WorkspaceRead` row per badge read. docs/security-baseline.md line 20 lists list/detail reads as
  audited actions; no lighter/sampled read audit exists, so none was introduced.
- Not counted yet: HR decisions (four-eyes rules are being changed in parallel), SIMOPS reviews, tenant-definition drafts.

## 3. Role landing (`WorkspaceEndpoints.cs`, `enterprise-navigation.ts`, `EnterpriseChrome.tsx`)

- `GET /api/v1/workspace` now returns `landing`: the route key of the caller's role default page or null.
- Mapping (role bundle, catalog order → menu v2 role view, first one the caller's projection grants): master → master-dashboard /
  masters-command; tug-master → tug-job-board / tug-command; dpa-hseq → dpa-dashboard / safety-command / safety-events;
  chief-engineer → chief-engineer-dashboard / technical-workspace; crew-oow → crew-dashboard; shore-ops → fleet-dashboard /
  production-home; regulatory-assurance → auditor-dashboard / compliance-workspace; tenant-admin → admin-dashboard; read-only → none.
- A role context that is no bundle (for example a custom UAT role reference) gets no landing.
- Client: `landing` is optional in the closed navigation shape; it must be one of the same answer's destinations. A page load at
  `/app` (also after its default companies/fleet redirect) opens the landing once, unless the user saved a role-view choice
  (`readLensChoice`). Any other address is never redirected. Presentation only; the page still authorizes.

## 4. Docs
`docs/uat/po-uat2-setup.md` §4: the notice bell (UAT4-NOTIFY), SIMOPS review records, the severity policy, crew policies and the
new audit coverage.

## Contracts
- `contracts/openapi.v1.json`: `WorkspaceDto.landing` (exported with `scripts/export_openapi.py`); `frontend/src/generated/api.d.ts` regenerated.
- No route added or changed → endpoint profiles unchanged; no mutation route changed → S1 counters unchanged.

## Verification (07.12.2026, local)

| Check | Result |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 errors, 0 warnings |
| Non-DB API tests (`--filter-not-trait Category=Integration --filter-not-trait Category=Performance`) | 719 total, 704 passed, 15 failed — all 15 are `CopilotProviderTests`, failing with `FormatException: header 'Authorization' does not support multiple values` raised inside the Anthropic SDK from this machine's process environment; unrelated to this package |
| `npx tsc -b` | pass |
| `npm run -s lint` | pass (0 warnings) |
| vitest: audit-api, AuditWorkspace, audit-uat2, audit-command-context, enterprise-navigation, src/i18n, src/theme, ProductApp, EnterpriseChrome* | 22 files, 256 tests passed |
| vitest: EnterpriseChromeLanding (new), workspace-badges, SettingsNav, defect/downtime-navigation, Safety/TechnicalScreensWorkspace | 7 files, 99 tests passed |
| `py -m unittest scripts.test_s1_audit_contract` | OK (1 test) |
| PostgreSQL integration (`AuditUat5ModuleTests.cs`: 16 module cases, 5 out-of-scope cases, vessel scope; badge host test unchanged) | DEFERRED to CI (no Docker) |

## Open items
- HR decision badge and SIMOPS review badge.
- Tenant-level audit rows (risk templates, ideas, reports, HR, tenant definitions) are shown to tenant-wide readers only; a
  vessel-scoped reader who can read some of them in the module does not see their history (conservative).
- Independent QA and CI.
