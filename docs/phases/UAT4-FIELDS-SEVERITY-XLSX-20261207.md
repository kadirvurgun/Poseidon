# UAT4-FIELDS-SEVERITY-XLSX-20261207: record-attribute conditions, tenant severity policy, localized XLSX headers

Status: AUTHORED, locally verified on branch `feature/uat4-fields-attr-20261207` (see Verification). Not an accepted gate: the PostgreSQL
integration tests are authored for CI (Docker not used locally); CI and independent QA are still open.

Traceability: `UAT4-FIELDS-ATTR` (A), `UAT4-SEVERITY-POLICY` (B), `UAT4-XLSX-HEADERS` (C). Follows the open decision of
`docs/phases/UAT3-DYNFIELD-CONDITIONS-20261207.md` ("a condition on a native host attribute needs a per-host attribute registry").

## Source

| Locator | What it fixes |
|---|---|
| `09.01_POSEIDON_Dynamic_Applicability_Engine_Specification_TR.docx` paragraphs 42–58, 183–207 | TRUE / FALSE / UNKNOWN; a comparison with a missing input is UNKNOWN; critical UNKNOWN = REVIEW_REQUIRED |
| `54.04_POSEIDON_Kullanici_Tanimli_Ozel_Alan_Analizi_TR_Rev3` paragraph 592 | closed declarative predicate only, no formula or executable code |
| `50.01_POSEIDON_HSE_Risk_Bariyer_MOC_PTW_Tam_Analiz_TR_Rev3` §14 (MocDraft) | MOC `type` and `temporary` have no default; unanswered stays unanswered |
| `50.01 … Rev3` paragraphs 1691, 1695, 1719 (`query_sources.py "şiddet"`) | a missing severity is NOT_ASSESSED, never filled with 0 / a default |
| `query_sources.py "severity"`, `"olay şiddeti"`, `"severity policy"` | no approved severity → blocking table exists in the analysis: the mapping is tenant configuration (four eyes, 54.01 parameter register) |
| `18.01 Development Backlog` sheet Backlog row 61 (DEV-060) | safety event capture; blocker read contract for readiness/high-risk work |
| `55.01_POSEIDON_Raporlama…Rev5` paragraph 990 | export cells that a spreadsheet would evaluate are neutralised |
| AGENTS.md POL-DEFAULT-01 | UNKNOWN never becomes No / Ready / NotApplicable |

## Delivered

### A. Conditions on built-in record attributes (UAT4-FIELDS-ATTR)

- **Registry** `backend/Poseidon.Domain/DynamicFieldConditions.cs` → `DynamicFieldHostAttributes.ByRecordType`. Only hosts that render added fields
  today (`TenantDefinitionPolicy.RecordTypes` = `MOC`): `type` (LOOKUP, product list `SYS_MOC_TYPES`) and `temporary` (BOOLEAN). Permit, safety event
  and vessel hosts do not render added fields yet, so they are not registered (extension: add the host, then its attributes).
- **Reference** `record.<key>` in a clause `field` (field keys are `^[a-z][a-z0-9_]{1,39}$`, no dot, so no collision).
- **Validation** (draft save, `TenantDefinitionPolicy.DraftErrors(kind, content, code)`): an attribute not registered for the record type →
  `fields[i].<rule>.clauses[j].field` = `unknown_attribute`; value count/type as for fields; a list attribute's codes must be in the product list
  (`unknown_code`, checked at draft time because product lists are always known).
- **Evaluation** (`DynamicFieldConditions.Evaluate(defs, values, attributes)`; client twin `frontend/src/product/dynamic-field-conditions.ts`):
  EQUALS/NOT_EQUALS/IN on an unanswered attribute → UNKNOWN; an attribute the host did not supply → UNKNOWN; FILLED/EMPTY are decided by the
  record (authoritative). UNKNOWN keeps the field visible + required + review, as before.
- **Server** `backend/Poseidon.Api/TenantDefinitionEndpoints.cs`: `DynamicFieldHost.Attributes` reads the stored MOC content; used by the values
  read/save and by `DynamicFieldGate.Missing` (the MOC submission gate). `DynamicFieldValuesDto.Attributes` returns the values the server used;
  `TenantDefinitionListDto.RecordAttributes` returns the registry.
- **UI**: the condition builder offers "Record attributes" (e.g. "Change type") next to "Added fields"; `DynamicFieldsSection` takes the host form's
  live values (`attributes` prop; MOC detail passes `type`/`temporary`), falling back to the server values.
- **Shared cases**: `contracts/dynamic-field-conditions.cases.v1.json` A01–A08 (`recordType`, `attributes`), run by both sides (29 cases).
- **Seed**: `TenantDefinitionFixtures.MocFields` adds `kurgusal_yazilim_surumu`, shown and required only when `record.type = SOFTWARE` (FICTIONAL, draft).

### B. Tenant-configurable safety-event severity policy (UAT4-SEVERITY-POLICY)

- Before: `SafetyEventPolicy.BlockerReason` hard-coded HIGH/CRITICAL → blocking, LOW/MEDIUM → nothing (silently harmless), and the blocker source
  always reported `SeverityPolicyUnconfigured` (`backend/Poseidon.Api/SafetyEventReader.cs`, blocker source).
- Now a tenant definition kind **`SEVERITY_POLICY`**, code `SAFETY_EVENT` (`backend/Poseidon.Domain/SafetyEventSeverityPolicy.cs`), stored in
  `config.TenantDefinitions` and going through the existing draft → four-eyes publish → supersede flow (same endpoints, same audit, same immutability
  trigger). Content `severities: [{severity: LOW|MEDIUM|HIGH|CRITICAL, outcome: NOT_BLOCKING|REVIEW_REQUIRED|BLOCKING}]`.
  - Draft: closed codes, no duplicates, monotonic (a higher severity never gets a weaker outcome: `not_monotonic`). Incomplete drafts are stored.
  - Publication blocked until every severity has an outcome (`severity:<CODE>` in `missing`, `definition_incomplete`).
  - UNASSESSED is not configurable (always `SEVERITY_UNASSESSED`, review).
- Reader: `SafetyEventSeverityPolicyReader.InForce` loads the policy in force. With a policy: `SEVERITY_POLICY_BLOCKING` (blocking) /
  `SEVERITY_POLICY_REVIEW` (review) / no item; coverage no longer carries `SeverityPolicyUnconfigured`, so departure readiness can reach PASS only
  through a human-published company policy. Without one: HIGH/CRITICAL stay `HIGH_SEVERITY_OPEN` (blocking, unchanged) and **LOW/MEDIUM become
  `SEVERITY_POLICY_UNCONFIGURED` review items** (behaviour change: no silent default to low); coverage keeps `SeverityPolicyUnconfigured`.
  `SafetyEventDto.SeverityPolicy` is `CONFIGURED` / `UNCONFIGURED`. An incomplete stored revision is treated as no policy (fail closed).
- **Migration** `20261207152047_SeverityPolicyDefinition`: re-creates `CK_TenantDefinition_State` with the new kind (no column change).
- **UI**: "Safety event severity policy" panel on the code-list screen (`/app/system-lookups`, `SeverityPolicyPanel.tsx`): state in force or
  "no policy published", per-severity outcome, missing list, publish/withdraw with reason, four-eyes note. Reason codes have TR/EN labels in the
  safety-event screen.
- **Seed**: `TenantDefinitionFixtures.SeverityPolicy()` — a FICTIONAL complete mapping as a DRAFT only (`SyntheticUnverified`); never published.

### C. Localized XLSX headers (UAT4-XLSX-HEADERS)

- The only server-built report workbook is the saved-report export (`ReportDesignEndpoints.ExportFile` → `ImportWorkbook.Workbook`). Its header row now
  uses `ReportColumnLabels` (TR/EN, same text as the client copy `Analytics_tsx_copy.col_*` and `rowCount`; a domain test compares them with
  `frontend/src/i18n/messages/{en,tr}.json`). Language: `?lang=` first, then the first `Accept-Language` tag; Turkish → TR, everything else → EN.
  The client link sends `lang` from the screen language.
- Header and data cells go through `ImportWorkbook.SafeCell` (`= + - @` or a leading control character → apostrophe prefix); cells stay inline strings.
- The CSV export keeps its technical header (the client relabels it, UAT3 B-12). The import **template** workbook keeps technical keys on purpose:
  the importer binds columns by key.

## Contracts and security

- `contracts/openapi.v1.json` re-exported (836 paths, 1704 schemas); `frontend/src/generated/api.d.ts` regenerated.
- No new route, no new mutation route: endpoint profiles and S1 counters unchanged. New validation codes (`unknown_attribute`, `not_monotonic`) are
  field-path errors inside `validation_failed`; no new refusal code, so `SecurityEventCodes` is unchanged. Audit: the policy revision is a
  `TenantDefinition` row (existing audit projection; `Kind` closed list now includes `SEVERITY_POLICY`).

## Verification (07.12.2026, local)

- `dotnet build Poseidon.slnx -c Release`: 0 warnings, 0 errors.
- Domain tests (all): 2334/2334 passed.
- API non-DB (`-trait- Category=Integration -trait- Category=Performance`): 710 total, 695 passed, 15 failed — all 15 in `CopilotProviderTests`
  ("header 'Authorization' does not support multiple values" inside the Anthropic SDK). The same class fails 15/18 on the unchanged base commit
  `a2a2c792` in this environment, so it is pre-existing and unrelated to this package; not fixed here.
- Persistence non-integration: 289/289 passed.
- Frontend: `npx tsc -b` clean; `npm run -s lint` clean; vitest `ConfigReports.test.tsx`, `dynamic-field-conditions.test.ts`, `ManagementOfChangeWorkspace.test.tsx`,
  `SafetyEventsWorkspace.test.tsx`, `src/lib/csv-header*`, `src/lib/person-label.test.ts`, `src/i18n`: 11 files, 178 tests passed.
- `py -m unittest scripts.test_s1_audit_contract`: OK.
- PostgreSQL integration tests (`tests/Poseidon.Api.Tests/FieldAttributesSeverityPolicyApiTests.cs`, traits `Requirement=UAT4-FIELDS-ATTR` and
  `Requirement=UAT4-SEVERITY-POLICY`; XLSX header assertions in `ConfigReportsApiTests`): AUTHORED, execution DEFERRED to CI.

## Open decisions

- Severity outcomes are tenant choices; the product only enforces monotonic order and that UNASSESSED is always review. Whether CRITICAL may ever be
  NOT_BLOCKING (allowed today when every severity is NOT_BLOCKING) is a company/expert decision, not made here.
- Severity policy is tenant-wide (no company/vessel scope).
- Record attributes for permit, safety event and vessel type wait until those hosts render added fields.
- `project-status.md/json` left to the integration coordinator.
