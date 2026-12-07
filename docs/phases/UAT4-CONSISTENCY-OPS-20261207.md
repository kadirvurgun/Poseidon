# UAT4-CONSISTENCY-OPS-20261207 — business 409 messages, context bar, shell badges, menu v2 specs, UAT crew policies

Branch `feature/uat4-ops-config-20261207` (from `origin/deploy/uat-20261207`). A locally validated subpackage, not a canonical
sprint or release gate; independent QA and CI are still required before merge. Follows the open items of
`docs/phases/UAT3-POLISH-20261207.md` (B-08, B-13) and `docs/phases/UAT2-MENU-V2-20261207.md`.

## Delivered

### 1. Business 409 messages on every screen (B-08 follow-up)
- `request-problem.ts`: `isVersionConflict` also treats `*_not_current`, `*sequence_conflict`, `lineage_conflict` and
  `*revision_conflict` as "the record changed, reload" (someone else moved the record forward). All other 409 codes are business rules.
- About 50 screens and hooks no longer map every 409 to their own conflict text. Only a version conflict shows the reload
  text, the reload button or the lock. Every other 409 shows `businessProblemMessage(code)`, which is the code's own sentence or else the general
  "not possible in the current state" sentence. Raw codes are no longer printed next to 409 messages (`data-code` stays for diagnostics).
  Batch A covers the Certificate*, ConfidentialReporting, ControlEvidence (+ recovery hook), Crew*, CriticalSpares, Daily*, DataReconciliation, Defect,
  DepartureReadiness, Downtime, FieldOps (a business 409 marks the queued item FAILED, not CONFLICT), hr-shared, Import, IndustryAssurance,
  LifecycleApplicability, MaintenanceJobForm, RegulatoryProfile and the human-review, qualification and profile recovery hooks.
  Batch B covers Notification, Pms, PreSurveyChecklist, ProfileFieldProvenance, RegulatoryQualification, RegulatoryRegister, RegulatoryReview,
  SafetyEvents, SafetyRecords (`invalid_state` is now a refusal, not a conflict), ShipOperations, ShipRecords, Technical, Towage,
  TugPlanning, TugOperations, Uat (shared `CommandNotice`), UserAdmin, WorkOrderExecution and WorkOrder, plus the classifiers in
  `risk-api.ts`, `s9-wpc-api.ts` and `technical-records-api.ts`.
- 131 business 409 codes found in the backend now have TR/EN sentences, with English in the other 15 locales (`presentation:problem.codes.*`).
- The registry test `lib/code-label-backend.test.ts` scans every backend `.cs` file. It covers `Fail(…409, "code")`, `E(409,"code")` and
  `Results.Problem(statusCode: 409, title: "code")`, and fails when a non-version 409 code lacks a sentence in any of the 17 locales
  (about 166 codes today).

### 2. Session read separated from the data read (B-13 risk)
`IdeasWorkspace`, `RecognitionWorkspace`, `RewardWorkspace`, `RiskReviewWorkspace` and `ActionRegisterWorkspace` now read the session on
their own, the same way as `HrTalentWorkspace`. A failed data read keeps the top context bar (fleet, company, role, sign out).

### 3. Shell badges
- `GET /api/v1/workspace/badges` (`WorkspaceBadgeEndpoints.cs`, policy DirectoryRead, `no-store`, audited as `WorkspaceRead`,
  endpoint profile `NATIVE-READ-1`). It is a read, not a mutation. It returns `{ asOf, badges: [{ key, state: KNOWN|UNKNOWN, count|null }] }`,
  only for pages the caller's own menu grants. Query parameters return 400 and a tenant mismatch returns 403.
  - `offline-conflict-center`: the caller's own open offline conflicts in scope. The sources are crew, tug plan, tug operations, daily records,
    work-order evidence and certificate renewal.
  - `workflow-engine`: open workflow tasks assigned or escalated to the caller.
  - Each source is read on its own. A failure makes that badge UNKNOWN (`count: null`), never 0. Counts are capped at 100 and shown as "99+".
- Frontend (`workspace-badges.ts`, `EnterpriseSidebarNav`, `EnterpriseChrome`): the badges are read apart from the session and the menu. A rail
  icon shows its section total and a panel entry shows its page count. UNKNOWN is a neutral dashed "?" with an accessible label.
- The PO sheet (`docs/menu-v2/menu-tree-20261207.txt`, lines 55 and 122: "yalnız çakışma olduğunda rozetle görünür") says sync
  conflicts appear only while conflicts exist. The page is therefore hidden only when its count is a confirmed 0. It stays visible while the count is UNKNOWN or unread,
  or while it is the open page.

### 4. Lab register specs on menu v2
- `navigation-role-lens-cases.ts` and `enterprise-shell-cases.ts` no longer count a flat `.enterprise-nav-item` list. They open each rail section and
  compare the panel's `[data-page]` entries per role lens with `menu-v2.ts`.
- The "Work view" / menu-lens disclosure is now read from the top bar.
- `cases.ts` opens Requirements through the rail.
- `s2-shell.spec.ts` checks for no digits only on the rail labels and asserts there are no badges when the badge endpoint is not mocked.

### 5. UAT crew policies and the crew identity key
- `infra/uat/manage.py`:
  - `crew_settings()` renders `CrewAssignmentPolicy`, `CrewPositionPolicy`, `CrewIdentityPolicy` and
    `CrewProfilePolicy` into `config/appsettings.Staging.json`.
  - Every value is FICTIONAL. Versions are `UAT-FICTIONAL-crew-*-v1` and source references carry `KURGUSAL`.
  - The positions match the seeded fictional crew slots.
- `manage.py crew-secrets` (run by `deploy.sh` after `files-secrets`) writes `secrets/crew.env` with
  `POSEIDON_CREW_PROFILE_KEY_UAT_K1` (a 32-byte base64 AES-256-GCM key).
  - The file is created once with mode 0600 and kept across deploys.
  - The key is never printed. A damaged file is not overwritten (`crew_key_invalid`).
  - `compose.uat.yaml` gives the api service this file as an `env_file`.
- `backup.sh` and `restore.sh` back up PostgreSQL only, not `secrets/`. The runbook now says to keep an off-host copy of `crew.env` with the
  database backups; without it, restored names read as Unavailable.
- The real values need a company, privacy or IT-security decision and are listed in `docs/operations/uat-deployment.md`
  ("Mürettebat politikaları (KURGUSAL)"): status names, reference time zone, manning catalog, lawful purpose, natural-key mode,
  field list, retention, and key custody and rotation. `docs/uat/po-uat2-setup.md` updated.

## Verification (07.12.2026, local, no Docker)
- `dotnet build Poseidon.slnx -c Release`: 0 warnings, 0 errors.
- Non-DB tests (`-trait- Category=Integration -trait- Category=Performance`): Api 713/713, Domain 2314/2314, Persistence 289/289.
- The new Integration badge test (`DirectoryWorkspaceTests` partial) needs PostgreSQL and is DEFERRED to CI.
- `py -m unittest scripts.test_uat_deploy scripts.test_s1_audit_contract`: 39 tests OK. `scripts/test_endpoint_profiles` (run from `scripts/`): 6 OK.
- Frontend: `npx tsc -b` exit 0; `npm run -s lint` exit 0; full vitest: see the delivery report.
- `node --experimental-strip-types --test tests/Poseidon.Browser.Tests/manual/manual.test.ts`: 14/14.
- Browser register specs and lab journeys were not run (no lab): DEFERRED.

## Open
- `RiskBanner`/`TechnicalBanner` screens (RiskAssessment, MoC, ManagementReview, ServiceReport, Workflow, …) show a business 409 as the
  generic "no longer applies to the current state, reload" text (not the version-conflict text). Their own sentence needs a `code` prop passed by each screen.
- No notification badge: there is no per-user unread model, because notices are role-routed and acknowledged per vessel. A product decision is needed.
- Workflow-task badge sits on `workflow-engine` ("My tasks"). "Gelen kutum" does not list workflow tasks yet.
- Every badge read writes a `WorkspaceRead` audit row, and the shell reads on each page change, so audit volume goes up.
- The crew status select shows the raw values `Onboard` and `Planned` from the fictional policy, which needs a label.
- 409 codes produced through code→status mappers (`_ => 409` defaults) are outside the registry scan.
- `tug-cases.ts` clicks "Job board" links that may now also match the page-bar link. This needs a browser run.
