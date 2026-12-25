# UXF-08 — TR/EN karşılıkları: tanım metinlerinin İngilizce karşılığı ve "AI ile çevir"

Status: AUTHORED_UNVERIFIED (locally validated subpackage of the UX feedback bundle 21.12.2026; not a canonical sprint or release gate).
Branch: `feature/uxf-08-bilingual`. Source: user feedback 21.12.2026 ("özet metin tanımlama alanlarının tr/en dil karşılığı tanımlanmalı,
tanımlanırken yanına ai ile çevir gelmeli, direk en çevirmeli, bu parametreye bağlı olmalı"), `docs/tasks/ux-feedback-agent-preamble.md`.
Builds on UXF-02 (`BilingualTextField`, `ai.translation.enabled`, `POST /api/v1/translations`, `BilingualText`).

## Delivered behaviour

Every field below shows the Turkish text and its optional English wording side by side; "AI ile çevir" next to the English field proposes the
English text from the Turkish one while the company switch "Yapay zekâ ile çeviri" (`ai.translation.enabled`) is on (otherwise no button; the
English wording can always be typed by hand). Grids and record pages show the wording of the screen language: Turkish screens the Turkish text,
other screens the English text when recorded, else the Turkish text (`frontend/src/product/bilingual-display.ts`). The server never derives one
wording from the other; an empty English wording stays "not recorded".

| Definition | Covered fields (new) | Storage |
|---|---|---|
| Filo grupları | description → `descriptionEn` (name was UXF-02) | column `core.FleetGroups.DescriptionEn` (500) |
| Ekipman tipleri | description → `descriptionEn` | `core.EquipmentTypes.DescriptionEn` (1000) |
| Eğitim tipleri | notes → `notesEn` | `core.TrainingTypes.NotesEn` (1000) |
| Parça kataloğu | name → `nameEn`, notes → `notesEn` (grid search also finds the English name) | `core.PartCatalogItems.NameEn` (200), `NotesEn` (1000) |
| İzin türleri (İK) | name → `nameEn` (fixed at creation like the name) | `hr.LeaveTypes.NameEn` (200) |
| Sözleşme türleri (İK) | name → `nameEn` (fixed at creation) | `hr.ContractTypes.NameEn` (200) |
| Limanlar, İş izni iş türleri, Zorunlu sertifikalar, Tedarikçiler (company lists) | entry name → `textEn` | `RuleItem.TextEn` in the rule JSON, list kinds only |
| Kod listeleri (system lookups) | list name → `nameEn`, value label → `labelEn` | `TenantDefinitionContent.NameEn`, `LookupItem.LabelEn` |
| Ek alanlar (dynamic fields) | label → `labelEn`, help → `helpEn`; host forms show them in the screen language | `DynamicFieldDefinition.LabelEn/HelpEn` |

- One migration `20261221202505_BilingualDefinitionTexts`: nullable columns only (7 columns, no data change).
- JSON content members (`textEn`, `labelEn`, `helpEn`, `nameEn`) are `JsonIgnore(WhenWritingNull)`: stored content without them reads and writes
  byte-identically (content hashes of existing revisions unchanged). Validation: same bounds as the Turkish text (`RiskPolicy.TextShort`,
  `TenantDefinitionPolicy.Label`); `textEn` is refused on non-list rule kinds.
- API: optional request members (`descriptionEn`, `notesEn`, `nameEn`) validated by `BilingualText.Validate` (`too_long` / `invalid_text`) and part
  of the idempotency fingerprint; DTOs carry the English wording; dynamic field DTOs carry `labelEn`/`helpEn` and option `labelEn`.
- UI: `BilingualTextField` refactored into a shared translation hook; new compact `EnglishWordingInput` for table rows (code list values, added
  field label/help) and an optional lazy CSRF token (HR forms and company list panels read the session at click time). `HrForm` fields take
  `en: { name }` for a bilingual text. HR decoders accept answers with or without `nameEn` (`optionalMember`).
- Changing only the English wording of a company list entry counts as a draft change (four-eyes approval as before).

## Not covered (remaining)

- HR position definitions (title lives in revisions), competence catalogue (revisioned titles/statements), reward definitions, workflow and
  integration definitions, report definitions, risk templates, management review texts, metric labels: not changed here.
- Severity policy, cyber/arrival/MOC rule questions and other non-list company rules: their item texts have no English wording (`textEn` is list-only).
- Vessel types have no description; nothing to add.
- Sorting of server grids stays on the Turkish name (the English name is shown, not sorted on).

## Verification (21.12.2026, local)

| Command | Result |
|---|---|
| `dotnet ef migrations add BilingualDefinitionTexts …` | migration generated (nullable columns only) |
| `dotnet build backend/Poseidon.Api` | succeeded, 0 warnings, 0 errors |
| `dotnet test tests/Poseidon.Domain.Tests --filter "…BilingualDefinitionTextTests\|…AiTranslationPolicyTests\|…CompanyRulePolicyTests\|…TenantDefinition"` | 27/27, exit 0 |
| `npx vitest run` BilingualDefinitionTexts, BilingualTextField, Classification, CompanyList, CompanyRulesPanel, ConfigReports, EquipmentType, HrContract, HrLeave, PartCatalog, TrainingType workspaces | 11 files; first run 141/145 (4 tests used label queries that now match the English field too; queries made specific), re-run of the 4 affected files 60/60, exit 0 |
| `npx tsc -p tsconfig.json --noEmit` | exit 0 |
| `dotnet build backend/Poseidon.Api -c Release` + `py scripts/export_openapi.py` | build succeeded; export `{"status":"failed","stage":"actual_api_export"}` in this worktree (lab environment). `contracts/openapi.v1.json` and `api.d.ts` NOT regenerated: DEFERRED to the bundle gate |

DEFERRED (Docker/PostgreSQL not started by policy): migration apply, API integration tests against real PostgreSQL. Full CI and independent QA
are required before merge.

## Merge-careful items

- Migration `20261221202505_BilingualDefinitionTexts` + `PoseidonDbContextModelSnapshot.cs`: if UXF-03 (or another branch) adds a migration,
  regenerate the snapshot instead of hand-merging; columns are self-contained.
- `contracts/openapi.v1.json` / `frontend/src/generated/api.d.ts`: DTO members added; regenerate at the bundle gate after all branches merge.
- `BilingualTextField.tsx` (refactor, same behaviour and API plus `EnglishWordingInput` and lazy `csrf`), `hr-shared.tsx` (`HrForm` `en`/`language`),
  `hr-api.ts` (`optionalMember`).
- UXF-07 overlap: `CompanyListWorkspace.tsx`, `CompanyRulesPanel.tsx` (Entries name field only), `TenantDefinitionsWorkspace.tsx` (list name,
  value label, field label/help inputs and the grid/list name only), `DynamicFieldsSection.tsx` (display only).
