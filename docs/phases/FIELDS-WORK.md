# FIELDS-WORK — Linked fields of the daily records, work orders and technical records

State: **AUTHORED, local checks PASS; PostgreSQL tests DEFERRED to CI; browser journeys not run; independent QA pending.**
Branch `feature/fields-work`, from `7787b9c4`. This is a package, not a sprint or a release gate.

## Package A — daily records (commit `865a58b7`)
- Voyage, port, port call, supplier, delivery port, tank, defect, work order, safety event, evidence, letter of protest, claim
  evidence and watch engineer are chosen by name in the daily records. Loss of hire is stated as YES or NO.
- Voyage center: port calls can be added, edited and withdrawn with a reason. Company rules: port list and supplier list,
  approved by a second person, labelled as defined by the company.
- Statement of facts: finalization now needs voyage, port call and port. Drafts may be incomplete.
- Migration `20261204171939_RecordReferences`.

## Package B — work orders and technical records
- Work order: equipment, job, work order type, priority, criticality, assigned person, photo and document evidence are chosen and
  stored. The lists are the closed lists of 59.04 Rev2. The equipment must be the equipment of the linked plan. Naming a person
  grants no right.
- Execution view: who did and who verified the work (by role), linked risk assessments and the permit as UNKNOWN.
- Maintenance jobs: job content with intervals, duration, requirements, scope, positions, competences, spares, checklist and tools.
  Append-only revisions. A person who did not write a job publishes or retires it (`maintenance.job.approve`). Publication releases no
  work and gives no permit.
- Equipment: status, part number, failure consequence, redundancy, strategy, warranty, spare group, drawing and manual.
- Spares: part code, manufacturer, reorder point, hazard, shelf life, compatible equipment, preferred supplier, risk if missing,
  responsible role, status; batch and expiry on a count; expected quantity, shortage and variance computed by the server.
- Asset reliability: condition, redundancy, verifier, return-to-service decision, requirement and evidence from their own records.
- Migration `20261204175618_TechnicalFields` (one table, one column). No seed rows.

## Not done, with the reason
- Order number, shipment, delivery, receipt, backorder, reserved and available quantity, price, expected delivery: ERP data
  (63.01 paragraph 121). They stay UNKNOWN.
- Permit status: the product has no permit record. It stays UNKNOWN.
- One assigned person per work order; the source allows several.
- Accounts hold no name: executors and verifiers are shown by role.
- `qr-asset-scan`: scan time, scan place, open actions and sync state are not recorded. Inventory `sync_state` has no source.

## Verification (04.12.2026, local)
| Check | Result |
| --- | --- |
| Release build (Api, DbMigrator, three test projects) | 0 errors, 0 warnings |
| EF pending model changes | none |
| Non-Integration tests Domain / Persistence / Api | 2037 / 254 / 637 passed |
| Frontend typecheck and lint | clean |
| Frontend vitest (all) | 3605 passed, 9 failed: only `scripts/offline-shell-build.test.ts`, WebCrypto error on local Node 22; the repository needs Node 26.13 |
| Secret scan | no hit in a changed file |

Deferred to CI: `RecordReferenceApiTests` and `TechnicalFieldsApiTests` (PostgreSQL), model parity and the S1 probes. Not run: OpenAPI
export, `api.d.ts`, browser journeys. S1 counts: 427/415/440 became 430/418/443.
