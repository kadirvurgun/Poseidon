# UAT5-SAFETY-LIST-GRIDS-20261207 — cross-type safety list, definition grids, settings centre, daily and defect fixes

Status: AUTHORED, locally validated subpackage (see Verification). Not a canonical sprint or release gate. The PostgreSQL
integration test of the new read is authored for CI and was not run locally (no Docker).

Branch `feature/uat5-safety-list-20261207` from `integration/po-uat2-20261207` @89a26e04.

## Source locators

- PO UAT 07.12.2026 design sheets: `.runtime/po-uat-20261207/shots/004` (Emniyet kayıtları), `020` (Ayarlar merkezi:
  Yayın bekleyen, Son değişiklikler), `009` (Günlük kayıtlar week strip); `docs/menu-v2/menu-tree-20261207.txt` (Emniyet section).
- PO findings T10 (daily field state), T31 (measures list), T34 (defect lifecycle UI).
- 61.03 Rev3 §36-38 (shared safety lists: confidential reports never reach a shared list); 50.01 Rev3 §14-15 (MoC list scope).

## Delivered behavior

### 1. Design 004 "Emniyet kayıtları" (route `safety-register`)
- `GET /api/v1/hse/safety-register?vesselId=&from=&to=` (`backend/Poseidon.Api/SafetyRegisterEndpoints.cs`, read-only,
  audit action `SafetyRegisterRead`, profile NATIVE-READ-1). One list over PERMIT, RISK_ASSESSMENT, INCIDENT, NEAR_MISS,
  OBSERVATION, OTHER_EVENT, CAPA, MOC and IDEA, each through its own module rule:
  - permits / risk assessments: module read permission + caller's vessel scope;
  - safety events: own reports (drafts included) and, for a reader, every sent NAMED report; a CONFIDENTIAL report never appears
    (not even for its reporter), the same rule as `SafetyWorkEndpoints.SharedEvents`; category → type (INCIDENT/ACCIDENT → INCIDENT,
    UNSAFE_* / OBSERVATION → OBSERVATION, no or other category → OTHER_EVENT, never guessed);
  - CAPA: actions of shared events, reader permission only, due date and overdue (OPEN and past due);
  - MOC: lead vessel in scope; with a vessel filter, changes that affect that vessel;
  - ideas: `IdeaEndpoints.Visible` (another person's draft is never listed); a company-level idea only without a vessel filter.
- A type the caller cannot read → `ACCESS_REQUIRED` and no row, no count. A module read whose stored content cannot be read →
  `UNKNOWN` for that type (rows of the type are dropped, never shown as empty). Each type is capped at the newest 200 rows and marks
  `truncated`. A foreign vessel is 404, unknown/extra/malformed parameters 400, no module right 403.
- Workspace destination `safety-register` with the same predicate (any one module read). Menu v2: a tab view of
  Emniyet › Emniyet genel bakış ("kayıtlı emniyet durumu"); route registry `q()` (optional `?vessel=`).
- UI `SafetyRegisterWorkspace.tsx`: type chips with counts ("no access" chip disabled, "unknown" chip with a warning banner,
  `200+` when truncated), status (open / closed), vessel and date filters in the address, search over number/title/vessel, the
  shared `DataTable` with removable filter chips and density; a row opens the record's own screen (CAPA → its event).
  TR + EN copy, other locales English fallback.

### 2. Definition screens → DefinitionGrid + side panel
- Position catalogue (`HrTalentWorkspace.tsx`): grid with state chips (server filter via the address), search, department/rank/
  linked positions/state columns; side panel with facts, edit/retire/reactivate, vessel links, history; "New position" in the panel.
- HR leave and working-time rules (`HrRuleScreens.tsx`) and shift templates (`HrShiftScreens.tsx`): one grid with kind chips and
  counts, search, company filter; side panel with facts, edit, approve, new version, cancel/retire, history; four-eyes note on drafts.
- Company rules (`CompanyRulesPanel.tsx`): one row per rule kind (version in use or "no approved version", waiting draft), chips
  All / Not configured / Draft waiting; versions, draft editor, approve/withdraw and history in the panel.
- Severity policy (`SeverityPolicyPanel.tsx`): four levels as rows (outcome in force / in draft); the draft editor in the panel;
  status, missing items and the publish/withdraw decision unchanged.
- Notification rules (`NotificationWorkspace.tsx`): the rules are server configuration with no editor; the escalation notice list
  became a grid (state chips, search) with a side panel (severity, state, rule key/version, source, dates, acknowledge).
- Integration and workflow definitions: create/edit forms open in the side panel; the list stays visible. The workflow settings
  editor still replaces the page body (not a definition form; left unchanged).
- Server rules (versions, four-eyes, allowed actions) unchanged.

### 3. Design 020 Settings centre
- `SettingsPublication.tsx` under the settings cards: "Yayın bekleyen" (parameter changes PENDING that the caller prepared or may
  decide; company-rule drafts the caller wrote or may approve) with the draft → approval → published legend, and "Son değişiklikler"
  (approved parameter revisions and approved/superseded company rules, newest 5). Existing reads only; a failed source reads UNKNOWN,
  a refused source is named; rows open the owning screen; nothing is decided here; no person names.

### 4. T10 daily report fields
- Typing a value sets the field `Known`; clearing it sets `Missing`; `Unknown` is a secondary checkbox and is never set automatically.
- TR/EN labels for `nav_status` (Underway, At Anchor, Moored, Pilotage, Restricted) and the review states.

### 5. T31 measures list
- Defect lifecycle measures show their description and the lift button has its own column; the safety-event investigation action
  list shows each action's description with the remove button at the row end.

### 6. T34 defect UI
- Close step behind a confirm dialog (irreversible), the panel and page headings name the current lifecycle stage, success toasts
  after each step, lifecycle start and declaration save. Person-name rendering unchanged.

### 7. Design 009 daily records week strip
- `DailyWeekStrip.tsx`: seven days ending today from the loaded records: reviewed / pending / none (only when the read is
  complete) / UNKNOWN (read failed, or a day without a record while the list is partial). A review is not shown as approval.

## Persistence / contracts

- No entity or migration. `IdeaEndpoints.Visible` made internal for reuse. OpenAPI exported (`scripts/export_openapi.py`),
  `api.d.ts` regenerated, endpoint profile +1 (`SafetyRegisterRead`, NATIVE-READ-1, a read and not a mutation), security event
  code `SafetyRegisterRead`.

## Tests

- API (no DB): `SafetyRegisterAccessTests` (destination opens with any module read, never with a write right alone; every event
  category maps to one type).
- API PG integration (CI): `DirectoryWorkspaceTests.The_safety_register_keeps_each_type_behind_its_own_read_right_and_never_shows_a_confidential_report`.
- Frontend: `SafetyRegisterWorkspace.test.tsx` (route/menu, closed decoder, record links, chips/no access/unknown, filters, failure
  states) and the fork tests listed under Verification.

## Verification

Run on the final working tree (commit below):
- `dotnet build Poseidon.slnx -c Release` (repo-pinned SDK): 0 warnings, 0 errors.
- `Poseidon.Api.Tests.exe -trait- Category=Integration -trait- Category=Performance`: Total 718, Failed 0, Skipped 0
  (includes `SafetyRegisterAccessTests` 2/2 and the endpoint-profile host check).
- Frontend `npx tsc -b`: exit 0. `npx eslint . --max-warnings 0`: exit 0.
- `npx vitest run` of the 18 touched/new test files + `src/i18n` + `src/theme` + `src/components/patterns` + menu-v2, route
  registry, settings nav, enterprise navigation and lens tests: 39 files, 715 tests passed.
- PostgreSQL integration test (safety register): DEFERRED to CI (no local Docker).

## Open points

1. The UNKNOWN path of the union read is covered by the decoder and UI tests; no API test corrupts stored module content.
2. The design's side detail panel and assistant summary of 004 are not built: a row opens the record's own screen instead.
3. Risk assessment and MoC rows carry no due date (the modules keep none in a list-level field); none is invented.
