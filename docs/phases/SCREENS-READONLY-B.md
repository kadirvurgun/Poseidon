# SCREENS-READONLY-B: read-only document, platform, management and system screens

- Branch: `feature/screens-readonly-b` (base `f028210f`, the tip of `feature/screens-readonly-a`)
- The task named the base `f0282102`. No object has that name; `f028210f` is the only commit that starts with `f028210` and matches the description.
- State: `AUTHORED_UNVERIFIED`. No build, typecheck, test or browser run was executed (user cadence 01.11.2026).
- Sources: 13.05 screens 26, 42, 54, 64, 65, 96, 122, 137 and 166; 17.01, 58.02, 63.02-63.06 and 65.01;
  `docs/reports/screen-inventory-20261203.md`.
- Limit of the package: read only. No new endpoint, write, migration, permission or dependency. The S1 scope files are unchanged.

## Delivered

| 13.05 | Screen | Route | Scope | Opens with |
| --- | --- | --- | --- | --- |
| 96 | `controlled-knowledge` (PARTIAL) | `/app/controlled-knowledge[?vessel=]` | vessel optional | `file.read` |
| 42 | `evidence-quality` (PARTIAL) | `/app/evidence-quality?vessel=` | vessel required | the data trust read rule |
| 65 | `integration-hub` (PARTIAL) | `/app/integration-hub[?vessel=]` | vessel optional | reconciliation, inspection or system health read |
| 166 | `decision-center` (PARTIAL) | `/app/decision-center[?vessel=]` | vessel optional | one main list |
| 64 | `mobile-operations` (PARTIAL) | `/app/mobile-operations` | own records | the sync conflict screen rule |
| 137 | `management-review` (PARTIAL) | `/app/management-review[?vessel=]` | vessel optional | inspection read or safety team |
| 54 | `pilot-mode` | `/app/pilot-mode` | company | `pilot.program.read` and company-wide access |
| 26 | `production-readiness` (PARTIAL) | `/app/production-readiness` | company | `uat.read` or `pilot.gate.read`, and company-wide access |
| 122 | `cyber-incident` (PARTIAL) | `/app/cyber-incident[?vessel=]` | vessel optional | `hse.safety_event.read` |

- All 9 screens use the existing registry, page and read: `GET /api/v1/command-dashboards/{screen}?vesselId=`
  (`GetCommandDashboard`, `NATIVE-READ-1`, `DirectoryRead`). The response shape does not change.
- Every list uses the read rule of the module that owns the record (`CommandDashboardReader.CanRead`). The only access change in
  code is that `CrewComplianceEndpoints.ManningRead` is now `internal`, so the same rule can be reused.
- `evidence-quality` reads the data trust snapshot of one vessel. It adds which controls have no link from a current evidence
  revision. There is no score and no ratio.
- `decision-center` approves nothing. Recorded decisions never enter the work queue.
- `mobile-operations` shows only rows of the signed-in person. Device ids, keys, challenges and field values are not read into the rows.
- `production-readiness` computes no result. The support list is a lower bound while an item was never marked.
- Pilot feedback, test participants, e-mail addresses and tokens are not shown.
- TR and EN guides for 9 screens; text in 17 languages. The languages other than TR and EN are machine drafts.

## Not done: records and endpoints that are missing

| Screen | Missing source |
| --- | --- |
| `controlled-knowledge` (rest) | review plan, distribution list and knowledge binding of a document |
| `evidence-quality` (rest) | required evidence list per control; without it no coverage ratio is possible |
| `integration-hub` (rest), `connector-catalog`, `integration-mapping`, `integration-events` | connector, credential reference, mapping version and event ledger records, and their endpoints (63.02) |
| `decision-center` (rest), `workflow-engine` | workflow definition, instance and task records (54.03) |
| `poseidon-copilot`, `recommendation-inbox` | AI gateway, recommendation record and human answer record (17.01) |
| `mobile-operations` (rest) | a signed device report of the local queue; the server cannot see it |
| `mobile-task-center` | one task assignment record for all modules; today it would copy `crew-dashboard` |
| `qr-asset-scan` | QR label record, its binding to an asset and a scan endpoint (63.03) |
| `management-review` (rest), `management-governance` | management review record: agenda, minutes, decisions and commitments (63.04). Both screens are views of that one record |
| `customer-value` | published metric run and its binding to a customer result (63.05) |
| `commercial-packages` | package and entitlement catalog (63.05) |
| `seven-minute-demo` | demo scenario and session record (63.05) |
| `production-readiness` (rest) | release, backup, restore test and monitoring records (65.01) |
| `cyber-incident` (rest), `cyber-control`, `cyber-readiness` | cyber incident, control, OT/IT inventory and assessment records (63.06) |
| `evidence-graph` | nothing new: 58.02 binds it to the trace of 60.03. That screen is `regulatory-trace` in `feature/screens-compliance-1`. Connect it at integration instead of a second engine |
| `tenant-configuration` | already delivered in wave 1 |

Also open:

- An offline permission of a safety report is listed only when the person can open the sync conflict screen for another module.
- Support items are shown with their codes, as on the pilot gate screen.

## Integration notes

- `feature/screens-safety` and `feature/screens-compliance-1` change the same registry and menu files. Keep the entries of all branches.
- The exact registry count (38) and the list of screens without a vessel address are in `CommandDashboardsTests`. Update them after the merge.
- New title keys: `pairs.m_5c0a1d3e7b9f2601` to `2609`.
- No path, operation, schema or S1 count changes. An OpenAPI export is expected to show no difference.

## Checks

| Check | State |
| --- | --- |
| `CommandDashboardsTests` (domain) | DEFERRED |
| `ReadOnlyPlatformScreensApiTests` (PostgreSQL, trait `SCREENS-READONLY-B`, 6 tests) | DEFERRED |
| `CommandDashboardWorkspace.test.tsx`, navigation, help, manual and locale guards | DEFERRED |
| `scripts/i18n_untranslated.py --prefix copies.CommandDashboard_tsx_copy` | run: 0 missing, 0 extra; the new text has no untranslated value (2 older words are equal in FR and IT) |
| Build, typecheck, OpenAPI export, `api.d.ts`, S1 counts | DEFERRED to the bundle gate |
| Visual check (light, dark, narrow, RTL) | DEFERRED |
