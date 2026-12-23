# SCREENS-COMPLIANCE-2: second wave of the read-only compliance screens

- Branch: `feature/screens-compliance-2` (base `6a3110de`, the tip of `integration/full-screens-2-20261204`)
- State: `AUTHORED_UNVERIFIED`. No build, typecheck, test or browser run was executed (user cadence 01.11.2026).
- Sources: 13.05 screens 2, 3, 32-34, 48, 49, 70, 71, 73, 75, 97, 98, 116, 119 and 124; 17.01, 59.03, 60.03 §15, 60.04 §13,
  62.01-62.04; `docs/reports/screen-inventory-20261203.md`.
- Limit of the package: read only. No new endpoint, write, migration, permission, audit code or dependency. The S1 scope files are unchanged.

## Delivered

Certificate, audit and environmental screens use `GET /api/v1/command-dashboards/{screen}`:

| 13.05 | Screen | Route | Scope | Opens with |
| --- | --- | --- | --- | --- |
| 49 | `psc-readiness-2026` (PARTIAL) | `/app/psc-readiness-2026?vessel=` | vessel required | `certificate.read` |
| 75 | `statutory-readiness` (PARTIAL) | `/app/statutory-readiness?vessel=` | vessel required | `certificate.read` |
| 48 | `cert-document-register` (PARTIAL) | `/app/cert-document-register[?vessel=]` | vessel optional | `certificate.read` |
| 3 | `inspection-memory` (PARTIAL) | `/app/inspection-memory[?vessel=]` | vessel optional | inspection read |
| 97 | `assurance-review` (PARTIAL) | `/app/assurance-review[?vessel=]` | vessel optional | inspection read or safety event read |
| 124 | `auditor-mode` (PARTIAL) | `/app/auditor-mode?vessel=` | vessel required | `audit.read` and `human.trace.read` |
| 98 | `ism-certification` (PARTIAL) | `/app/ism-certification[?vessel=]` | vessel optional | `certificate.read` |
| 119 | `mlc-certification` (PARTIAL) | `/app/mlc-certification[?vessel=]` | vessel optional | `certificate.read` |
| 70 | `isps-security` (PARTIAL) | `/app/isps-security[?vessel=]` | vessel optional | `certificate.read` |
| 71 | `bwm-compliance` (PARTIAL) | `/app/bwm-compliance?vessel=` | vessel required | `certificate.read` |
| 73 | `loadline-control` (PARTIAL) | `/app/loadline-control?vessel=` | vessel required | `certificate.read` |
| 116 | `environmental-records` (PARTIAL) | `/app/environmental-records?vessel=` | vessel required | `certificate.read` or safety event read |

Reason, control, step and rule screens use `GET /api/v1/regulatory-screens/{screen}` and open with `regulatory.draft.read`:

| 13.05 | Screen | Route | Content |
| --- | --- | --- | --- |
| 2 | `why-engine` | `/app/why-engine?vessel=` | the saved reason tree of the recorded evaluation |
| 33 | `operational-control-library` | `/app/operational-control-library?vessel=` | all controls in use on the vessel |
| 34 | `verification-gates` (PARTIAL) | `/app/verification-gates?vessel=` | steps without a record for each requirement and control |
| 32 | `applicability-rule-builder` (PARTIAL) | `/app/applicability-rule-builder` | saved rules; criteria also need `applicability.read` |

- Each list keeps the read rule of the module that owns the record.
- A code screen finds a certificate only by whole words of its declared name, type and basis (`CertificateFamilies`, EN and TR).
  "Document of Compliance" names several instruments, so it places a certificate in no code screen.
- `auditor-mode` shows pack metadata only to a person with a current trace appointment for the vessel. It gives no new access.
- `isps-security` reads no controlled document. It shows no security plan content and no security level.
- `loadline-control` does not compare a draught with a load line.
- `why-engine` evaluates nothing again. It shows field names and recorded answers, not vessel values. A stale evaluation is always `REVIEW_REQUIRED`.
- `verification-gates` leaves out only a requirement that a current evaluation recorded as not applicable. Unknown stays in the list.
- `applicability-rule-builder` only reads. A rule is authored and reviewed on the applicability screen of a vessel.
- TR and EN guides for 16 screens; text in 17 languages. The languages other than TR and EN are machine drafts.

## Not done: records and endpoints that are missing

| Screen | Missing source |
| --- | --- |
| `psc-readiness-2026`, `statutory-readiness`, `cert-document-register` (rest) | required certificate list per vessel, approved by a qualified person |
| `psc-readiness-2026`, `inspection-memory` (rest) | port state and flag inspection, deficiency and detention records |
| `inspection-memory` (rest) | approved lesson record with its source finding |
| `assurance-review` (rest) | audit programme, plan, checklist and report records |
| `auditor-mode` (rest) | audit assignment with scope and period, and its write endpoints |
| `ism-certification` (rest) | company Document of Compliance and SMS audit records |
| `mlc-certification` (rest) | DMLC Part I and II and labour inspection records |
| `isps-security` (rest) | security level, drill and declaration records with their own confidential access rule |
| `bwm-compliance` (rest) | ballast water record book, treatment system and sampling records |
| `loadline-control` (rest) | load line mark, freeboard and closing appliance records |
| `environmental-records` (rest) | statutory record books (oil, garbage, cargo) with their signature rules |
| `verification-gates` (rest) | a gate definition record and a human gate decision; today only missing records can be listed |
| `applicability-rule-builder` (rest) | editing on this page; it needs the existing rule write flow and is a write |
| `seafarer-welfare` (118) | welfare check, complaint, DMLC and source check records. The data is personal, so it needs its own access and retention rule first |
| `bulk-cargo-readiness` (37), `imdg-control` (74) | cargo compliance case, cargo declaration, stowage and dangerous goods manifest records |
| `cargo-applicability` (88) | a cargo family on the requirement and a cargo case record. The readable part is already on `applicability` |
| `future-regulation-sandbox` (44) | a saved simulation and its explicit command. The readable part is already on `regulatory-change-radar` |
| `regulatory-ai-governance` (45) | AI use case, model, evaluation and human decision records (17.01) |

## Integration notes

- `RegulatoryScreenDto` has four new nullable members (`reasons`, `controls`, `gates`, `rules`) and new schemas. Export OpenAPI and generate `api.d.ts` again.
- No path or operation changes, so no S1 count changes.
- The exact registry counts are now 50 (`CommandDashboardsTests`) and 27 (`RegulatoryScreensTests`). Update them if another branch adds screens.
- Menu: new section `statutory`; three screens are in `assurance` and four in `compliance`.
- `readCommandRoute` now accepts digits because of `psc-readiness-2026`.
- New title keys: `pairs.m_5c0a1d3e7b9f2701` to `270d` and `pairs.m_7c1d2e9a4b6f3101` to `3104`.
- A role lens that is configured with a fixed list of screens does not show the new screens until it names them.

## Checks

| Check | State |
| --- | --- |
| `CommandDashboardsTests`, `RegulatoryScreensTests` (domain) | DEFERRED |
| `ComplianceScreens2ApiTests` (PostgreSQL, trait `SCREENS-COMPLIANCE-2`, 6 tests) | DEFERRED |
| `CommandDashboardWorkspace.test.tsx`, `RegulatoryScreensWorkspace.test.tsx`, navigation, help, manual and locale guards | DEFERRED |
| `scripts/i18n_untranslated.py` for `copies.CommandDashboard_tsx_copy` and `copies.RegulatoryScreens_tsx_copy` | run: 0 missing, 0 extra; the new text has no untranslated value (2 older words are equal in FR and IT) |
| Build, typecheck, OpenAPI export, `api.d.ts`, S1 counts | DEFERRED to the bundle gate |
| Visual check (light, dark, narrow, RTL) | DEFERRED |
