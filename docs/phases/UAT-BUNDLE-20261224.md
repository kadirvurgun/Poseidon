# UAT-BUNDLE-20261224 — integration wave 2 (23.12.2026)

Branch `integration/uat-20261224` from `origin/integration/po-uat2-20261207` (c341c22b). Integration package; not a release gate or acceptance.

## Merged (git merge --no-ff, in order)
1. feature/ui-align-20261223
2. feature/uxf-10-forms-20261223
3. fix/po6-c-language-20261223
4. feature/po6-b-parameters-help-20261223
5. fix/po6-a-blockers-20261223
6. feature/po6-d-grids-actions-20261223
7. feature/np-08-15-20261223
8. feature/np-04-10-20261223
9. feature/vdr-phase23-20261223
10. fix/crew-exclusion-deadlock-20261223 (CI green, run 51406990908)

## Conflict resolutions
- docs/project-status.md/json: both entries kept.
- PersonCredentialVerifierApiTests.cs: base version (PR #86) kept.
- i18n messages/presentation catalogs (17 languages): 3-way key merge, no key lost. One value conflict: VesselRegistry `colType` keeps PO6-C "Registered ship type" (both sides fixed the same duplicate "Ship type" header).
- PO6-D form action standard vs UXF-10 forms: one sticky `FormActionBar` (Cancel · Save, direct child of the form) carrying the UXF-10 behaviour (Save stays open, failed save names the fields, Cancel leaves without the leave question). Purchasing `FormActions` delegates to `FormActionBar` with `useCheckedProblems()`; purchase order, goods receipt and stock keep UXF-10 "Save stays open" (no `saveDisabled`). CrewAppraisals UXF-10 test expects the primary label "Save".
- Audit: PO6-D grid (filters, whole correlation id with copy) plus PO6-C sort note and title; PO6-C ellipsis CSS superseded (po6c-layout-css test updated).
- Regulatory coverage: PO6-D grid; plan topic reads the PO6-D catalogue, then the PO6-C `regPlan` catalogue.
- UserAdmin member sort: PO6-D `usePageSort` replaces the PO6-B inline sort; PO6-B sort note kept.
- ShipRecordsPanel: PO6-D sections and Cancel plus UXF-10 error summary and problems on the bar.
- Backend: Startup, DbContext (tenant query filters), SecurityEventCodes: union of both sides. S1 counts = ours + theirs − base: 788 routes / 741 critical / 776 critical operations / 47 observations.
- OpenAPI exported again from the Release API (1187 paths) and `api.d.ts` generated again.
- Cross-branch gaps fixed: names/descriptions of `vdr.settings.draft|approve` in 17 catalogs; seed text s127 (report schedule pause rule) in 17 catalogs.

## Local verification (worktree, 3f574f7e+fixes)
- dotnet build Release: 0 errors, 0 warnings. Domain tests 3442/3442.
- EF has-pending-model-changes: no changes. CK_CompanyRule_State is changed only by the NP-10 migration chain.
- Frontend tsc -b: exit 0; eslint (232 changed files): exit 0.
- vitest full: 5953/5964 on the first run; 3 real failures fixed (permission texts, seed text, CSS test), the other 8 were 5 s timeouts under load and pass when run again. code-option-labels NONE test is timing sensitive (5.4 s).
- API/Persistence PostgreSQL tests: DEFERRED to CI (Docker not touched).
- Independent QA of the conflict resolutions: ACCEPT_WITH_FIXES; fixes applied (CSS test, plan topic fallback, duplicate import, ship-record bar problems). Open: audit sort note wording vs the PO6-D loaded window; duplicate company-rule overflow CSS (hr.css/parameter.css) and a dead PO6-C amounts fieldset rule.

## Offline shell budget (integration/uat-20261224-final)
- CI of PR #87 (runs 51430220308/51430242996), frontend-and-browser, "Build frontend and real API": `offline_shell_inventory_invalid` (frontend/scripts/offline-shell-build.ts). The merged offline manifest was 33,886,835 bytes (32.3 MiB, 38 entries) and the total limit was 32 MiB; no file was over 8 MiB.
- Decision (coordinator): total budget raised to 40 MiB, per-file limit unchanged at 8 MiB. The 17 offline language catalogs stay precached, so a crew working offline keeps its own language; leaving the non-TR/EN catalogs out would break those users. The one-time install cost is accepted.
- Follow-up: split the precache so that only the catalog of the user's selected language is precached.
- Local: npm run build exit 0; offline-shell-build tests 35/35 (new assertions: 40 MiB passes, over 40 MiB refused); eslint 0.
