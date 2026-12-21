# UXF bundle 21–22.12.2026 — PO UAT feedback (UXF-01..08)

Source: the user's chat message of 21.12.2026 (PO testing UAT). Brief: `docs/tasks/ux-feedback-20261221.md`. Branch `feature/ux-feedback-20261221`.
Status: AUTHORED_UNVERIFIED until CI and independent QA pass. This is not a canonical sprint or release gate.

## Delivered
- **UXF-01 Copilot chat** (`docs/phases/UXF-01.md`): diagnosis — UAT calls Anthropic with HTTP 200, but the citation-only policy hid every answer and a missing company rule refused questions. New `POST /api/v1/copilot/chat` (multi-turn, same permission/ISPS/limit/audit rules, no company rule needed, nothing stored); right-side drawer on every page with an AI waiting indicator, cancel, session history; `/app/poseidon-copilot` is the full-width chat.
- **UXF-02 AI translation**: `ai.translation.enabled` switch (`core.TenantAiSettings`, default on when an AI service is configured), `GET/PUT /api/v1/ai-settings`, `POST /api/v1/translations` (tr⇄en, rate limited, closed audit codes); `BilingualTextField` with "AI ile çevir"; `NameEn` on fleet groups, vessel types, training types, equipment types.
- **UXF-08 bilingual coverage** (`docs/phases/UXF-08.md`): EN description/notes, part catalogue, HR leave/contract types, company-list items (ports, suppliers, PTW work types, required certificates), system lookups, dynamic fields; grids show the screen language.
- **UXF-03 parameters**: group combobox grid, Turkish/English names and descriptions for all 354 parameters, 76 tenant-setting defaults in the registry (non-safety defaults count as accepted; safety defaults stay suggestions until approved — product decision to confirm with the PO), edit/reset through maker-checker; `/tenant-configuration/schedule` change calendar grid with New/View/Edit/Withdraw.
- **UXF-04** company rules grid with New/View/Edit/Delete(draft discard)/Withdraw; branding name fix (read after sign-in, name in top bar), folded logo upload with formats and sizes, logo storage and serving.
- **UXF-05** integration profiles (`docs/phases/UXF-05.md`): grid CRUD, SSRF-guarded real connection test, signed webhook delivery of `INTEGRATION_RUN_FINISHED`, synthetic draft seed.
- **UXF-06** usage health from recorded sign-ins and audited changes; workflow page grid-first (pending approvals, definitions); grid survey `docs/analysis/uxf-grid-survey-20261221.md`.
- **UXF-07** (`docs/phases/UXF-07.md`): suppliers per-record grid, lookup/field deactivate and new field, companies New, identity admin grid, users MFA grid.

## Coordinator integration fixes
- S1 scope: entries for `AiSettingsSave`/`AiTranslate`, totals recounted to 662/622/657 (file and `S1ScopeCoverageTests`); audit vocabulary entry for `AiSettingsSave`.
- 409 sentences for `duplicate_name`, `profile_enabled`, `test_not_supported`, `branding_not_configured`, `profile_incomplete`, `profile_test_required` in 17 locales.
- OpenAPI and `api.d.ts` regenerated after all merges; workflow help updated; integration branch (PR #81) merged in.

## Verification (local, 22.12.2026)
- Backend Release build of Api, Api.Tests, Domain.Tests: 0 errors.
- Backend unit classes (Copilot, AI translation, usage health, logo, integration transport/policy, endpoint registry, migration ordering, audit literals): 88/88 and 44/44.
- Frontend `tsc --noEmit` clean; changed test files 175/175 and per-package files passed; `code-label-backend` 6/6; help 1005/1005.
- Full vitest could not run reliably on this loaded machine (first run 5495/5518, failures were timeouts plus the 409 sentences fixed above; a later run could not start worker processes). The full result is taken from CI.
- DEFERRED: PostgreSQL integration tests (migrations `BilingualNamesAndAiSettings`, `TenantBrandingLogo`, `IntegrationProfiles`, `ParameterWithdrawal`, `BilingualDefinitionTexts`), Playwright, UAT browser check, independent QA.

## Open
- Custom role retire and notification escalation rules (need new model); EN for HR positions, competence catalogue, report/risk templates.
- Confirm with the PO: non-safety source defaults treated as accepted.
