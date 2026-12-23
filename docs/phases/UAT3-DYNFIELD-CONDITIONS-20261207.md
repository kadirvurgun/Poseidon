# UAT3-DYNFIELD-CONDITIONS-20261207: conditional visibility and conditional requirement of added fields

Status: AUTHORED, locally verified on branch `feature/uat3-dynfields-20261207` (see Verification). Not an accepted gate: the PostgreSQL integration tests
are authored for CI (Docker not used locally), and CI plus independent QA are still open.

Finding: PO UAT `UAT-DYN-02` / `AUD-04` (P0) "Koşullu görünürlük / koşullu zorunluluk". A dynamic field definition had only code, name, help, type,
list, required, order and active; no field could depend on another one.

## Source

| Locator | What it fixes |
|---|---|
| `09.01_POSEIDON_Dynamic_Applicability_Engine_Specification_TR.docx` paragraphs 42–58 (§3 "Üç Değerli Mantık") | TRUE / FALSE / UNKNOWN; missing input is never FALSE; critical UNKNOWN = REVIEW_REQUIRED |
| same document paragraphs 183–207 (§7 "Rule Operatörleri") and 163–172 (`when.all` example) | EQ / NE / IN with missing input → UNKNOWN; EXISTS may be FALSE when the source is authoritative; `all` / `any` combination |
| `54.04_POSEIDON_Kullanici_Tanimli_Ozel_Alan_Analizi_TR_Rev3` paragraph 48 | revision carries the "required rule" and visibility; label may change, key does not |
| same, paragraph 128 and 1004 | draft → review → approved → active; second approval for required fields; a published predecessor never changes |
| same, paragraph 592 | no formula, computed field or user-defined executable code: closed declarative predicate only |
| same, paragraph 620 | the renderer follows the active schema revision; a hidden value is not reset by the user through PATCH |
| same, paragraph 932 | a newly required field blocks only the defined transition (submission), reading is kept |
| AGENTS.md POL-DEFAULT-01 | drafts may be incomplete, submission is blocked; UNKNOWN never becomes No / NotApplicable |

The analysis has no dedicated "koşullu görünürlük" chapter for added fields (`query_sources.py` for "koşullu görünürlük", "conditional visibility",
"dinamik alan" returns nothing). The operator table and UNKNOWN rule are therefore taken from the 09.01 applicability engine, the lifecycle from 54.04.

## Delivered

- **Domain** `backend/Poseidon.Domain/DynamicFieldConditions.cs`. `DynamicFieldDefinition` gains two optional members, `VisibleWhen` and `RequiredWhen`,
  each a closed `DynamicFieldCondition { match: ALL|ANY, clauses[1..10]: { field, operator: EQUALS|NOT_EQUALS|IN|FILLED|EMPTY, values } }`.
  - Validation (draft save): referenced field exists in the same field set and is active; no self reference; no cycle (through either rule);
    value count per operator (1 / 1..50 distinct / none); values valid for the referenced field's type (number, `yyyy-MM-dd`, `true`/`false`);
    `required: true` together with `requiredWhen` is refused (`conflicting_rule`).
  - Lookup values must be in the referenced list: refused at draft save when the list is a product list or published; at publication an
    unpublished list or an unknown code adds `condition:<fieldKey>` to the missing list (publication blocked, `definition_incomplete`).
  - Evaluation (three-valued): EQUALS / NOT_EQUALS / IN on an unanswered field → UNKNOWN; FILLED / EMPTY are decided by the form;
    a referenced field hidden by its own condition reads as empty (EQUALS/IN FALSE, NOT_EQUALS TRUE); a reference to an inactive field → UNKNOWN;
    ALL/ANY use Kleene logic; numbers compare by value (`+01.50` = `1.5`).
  - Field state: `visible` (condition not FALSE), `required` (visible and the rule not FALSE), `review` (some condition UNKNOWN: the field stays
    visible and keeps its requirement — conservative), `hiddenValue` (hidden but holds a value).
  - `TenantDefinitionPolicy.MissingValues` (the host's submission gate) now uses this evaluation: a conditional field is required only while its
    condition holds or is UNKNOWN.
- **Persistence / versioning.** The predicate lives in the field-set revision content (`config.TenantDefinitions.ContentJson`), so it is drafted,
  four-eyes published, made immutable by the existing trigger and superseded with the revision. No schema change was needed, so **no EF migration**
  (an empty migration would only add noise). Revisions stored before this change deserialize with no condition. The audit row of the revision already
  references `ContentJson` as `RevisionReference` and the revision hash covers it; no new audit field.
- **Rollback (UAT-DYN-04).** The field-set history offers "Start a draft from this version" on a superseded revision when no draft is open: its content,
  conditions included, becomes the editor content; saving makes a new draft that another person publishes (four-eyes). `ChangeErrors` still applies.
- **API.** `TenantDefinitionSave` accepts the conditions and returns field-path errors (`fields[i].visibleWhen.clauses[j].field` → `self_reference`,
  `unknown_field`, `field_inactive`; `fields[i].visibleWhen` → `condition_cycle`; `…values` → `invalid_count` / `invalid_value` / `unknown_code`).
  `DynamicFieldValuesRead/Save` return per field `visibleWhen`, `requiredWhen` and the server `state`. A field hidden by its condition (for the values
  after the save) takes no new value (`field_hidden`); its stored value is kept and flagged, or cleared only explicitly. Hidden stale values do not block.
  No new endpoint: S1 counters unchanged (`py -m unittest scripts.test_s1_audit_contract` OK), endpoint profiles unchanged.
- **Contracts.** `contracts/openapi.v1.json` re-exported (`DynamicFieldCondition`, `DynamicFieldClause`, `DynamicFieldState`), `frontend/src/generated/api.d.ts`
  regenerated. Shared evaluation cases `contracts/dynamic-field-conditions.cases.v1.json` (21 cases) run on both sides.
- **UI.**
  - `frontend/src/product/dynamic-field-conditions.ts`: the client twin of the evaluator.
  - `DynamicFieldConditionEditor.tsx`: per field a "Conditions" button opens a builder row: "Show only when" and "Required only when", all/any,
    field (only active fields that do not already depend on this one), comparison, value (list values as a select / checkboxes, yes/no, date, number,
    comma-separated for "is one of"). Server errors appear next to the clause.
  - `DynamicFieldsSection.tsx`: show/hide and the required mark change live while typing; an UNKNOWN condition shows "Review required" with the
    controlling field; a hidden field that holds a value stays listed read-only as "Hidden by condition".
  - Copy: TR and EN; the other 15 locales carry the English text as fallback.
- **Seed.** `TenantDefinitionFixtures` adds `kurgusal_gerekce`, shown and required only when `kurgusal_oncelik = HIGH` (FICTIONAL, draft, add-missing).

## Verification (07.12.2026, local)

- `dotnet build Poseidon.slnx -c Release`: 0 warnings, 0 errors.
- Domain: `DynamicFieldConditionTests` + `ConfigReportsPolicyTests`: 42/42 passed.
- API non-DB (`--filter-not-trait Category=Integration --filter-not-trait Category=Performance`): 710/710 passed.
- API integration `DynamicFieldConditionsApiTests` (trait `Requirement=UAT3-DYNFIELD-CONDITIONS`, 2 tests): AUTHORED, execution DEFERRED to CI.
- Frontend: `tsc --noEmit` clean; `eslint . --max-warnings 0` clean; vitest `src/i18n`, `ConfigReports.test.tsx`, `dynamic-field-conditions.test.ts`,
  `ManagementOfChange*`: 8 files, 139 tests passed.
- `py -m unittest scripts.test_s1_audit_contract`: OK.

## Open decisions

- Conditions refer only to other added fields of the same form. A condition on a native host attribute (for example the MOC type ∈ {…}) needs a
  per-host attribute registry; not built. Workaround today: an added lookup field on `SYS_MOC_TYPES`.
- 54.04 asks for a second approval for required fields; the existing four-eyes publication applies to the whole revision, conditions included.
- `project-status.md/json` left to the integration coordinator (parallel UAT3 branches).
