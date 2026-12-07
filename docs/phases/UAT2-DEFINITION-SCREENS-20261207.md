# UAT2-DEFINITION-SCREENS-20261207: definition screens as grid + side panel

Status: AUTHORED, locally verified on branch `feature/uat2-defs-20261207`. This is not an accepted gate. CI and independent QA are still open.

Source: PO UAT2 feedback of 07.12.2026, screens 020 (Ayarlar merkezi) and 022 (Parametreler), plus the definition screens. Finding T02: the risk method draft cannot be edited, submitted or published.

## Delivered

- **Reusable pattern** in `frontend/src/components/patterns/DefinitionGrid.tsx`:
  - `DefinitionGrid` gives category chips with counts, search, filters, a compact grid, and opens a record on a row click.
  - `DefinitionPanel` is a side panel with the draft → approval → in-use strip and Escape to close.
  - Also included: `FourEyesNote`, `FormField` (inline field error and hint), `ConfirmAction` (confirmation in place, Escape cancels), `useSuccessToast` and `matchesSearch` (Turkish-aware).
  - Colours come from tokens only.
- **Converted screens:**
  - Code lists and system lists (`TenantDefinitionsWorkspace`).
  - Risk method (`RiskTemplateLibraryWorkspace`).
  - Connection definitions (`IntegrationDefinitionWorkspace`).
  - Workflow definitions and settings: approvers and working calendar (`WorkflowWorkspace`, `WorkflowRuns`).
  - HR contract types (`HrContractScreens`).
  - Parameters list (`ParameterWorkspace`): owner chips, the mono key, and row click. The data loading is unchanged.
  - Settings centre (`SettingsNav` `SettingsHub`): a settings index with search and per-category counts.
- **What the panels show:**
  - Actions render only when the server offers them, through `can*` flags or `allowedActions`. The server still enforces four-eyes.
  - Refusals appear in the panel, next to the actions.
  - Approve, reject, publish, unpublish and retire ask for confirmation before anything is sent.
  - On a parameter change, the proposer gets no decision controls at all, only the four-eyes note.
- **T02 (risk method):**
  - New endpoint `PUT /api/v1/risk-methods/{id}` (`RiskMethodUpdate`). It lets the preparer correct their own DRAFT and checks the version and the content hash. The method code cannot change, and a published method is closed.
  - `RiskMethodDto.CanEdit` is new.
  - The registry entries are updated: the S1 scope contract with counters 547 / 532 / 557, the endpoint profiles, AuditMetadata, the audit vocabulary, the OpenAPI document and the generated `api.d.ts`.
- **Display helpers:**
  - `lib/person-label.ts` shows the name, "Siz", "Adı gizli kişi", or "Adı tanımsız kişi · <ref>" instead of a bare ID.
  - New `codes.*` labels cover raw enums.
  - `ConfigShell` uses the single TSİ formatter, `formatInstant` (`dd.MM.yyyy HH:mm TSİ`).

## Deviations

- **Risk method:** there is no separate "submit" state. The `CK_RiskMethod_Status` constraint allows only DRAFT and PUBLISHED. A saved draft waits for an independent publisher, so the flow is edit → publish by another person. A SUBMITTED state would need a migration and a domain decision.
- **Integration and workflow forms:** create and edit forms still replace the page body. The record view and the decisions are in the side panel.
- **Settings centre:** "Yayın bekleyen" and "Son değişiklikler" are not drawn, because no server read provides them across all settings.
- **Companies list (`ProductApp` companies tab):** not converted. It shares the list, editor and draft-guard flow with the fleet tab, so it needs its own package.
- **User administration:** the server sends no person names, so labels fall back to "Adı tanımsız kişi · <ref>".

## Verification (07.12.2026, local)

- `npx tsc --noEmit -p .`: exit 0.
- `npm run -s lint` (max-warnings 0): clean.
- vitest, patterns, lib, touched workspaces, theme and i18n: 31 files, **345/345** passed.
- vitest, route registry, screen-id routes, App, Workspace and ProductApp: 5 files, **342/342** passed.
- `py -m unittest scripts/test_s1_audit_contract.py`: OK.
- `dotnet build Poseidon.slnx -c Release`: exit 0.
- The OpenAPI export succeeded (835 paths).
- DEFERRED: `RiskAssessmentApiTests.Risk_method_draft_is_corrected_only_by_its_preparer_and_closes_on_publication` (trait UAT2-DEFS-T02). It needs PostgreSQL and Docker, which this package must not use, so CI runs it.
- Playwright screenshots were not taken.

## Open

- CI and independent QA.
- The integration branch may conflict with other packages on the S1 contract counters.
- The companies list conversion.
- Person names in the user-admin API.
