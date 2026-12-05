# FIELDS-WORK — Linked fields of the daily records, work orders and technical records

State: **AUTHORED, local checks PASS; PostgreSQL tests DEFERRED to CI; browser journeys not run; QA accepted with notes at `44fa3fb9`; notes closed afterwards, recheck pending.**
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

## QA findings (rejected at `d48fd033`, fixed afterwards)
| Finding | Change | Test |
| --- | --- | --- |
| H1, red test 1 | `equipment_differs_from_plan` is a result code. | `RefusalCodeTests` reads every refusal code of the API source |
| Red test 2 | The path in the test is corrected; the part after it was read against the code and extended. | `TechnicalFieldsApiTests` |
| H2 | A label is never empty (`r1`) and at most 301 characters. The client drops one unreadable row and keeps the rest. | `The_search_reaches_every_record_and_a_record_without_a_name_does_not_break_the_list`, `RecordReferences.test.tsx` |
| M1 | Finalizing a statement of facts, publishing a job and submitting, verifying or closing a downtime check every link in the transaction. Withdrawn, cancelled, retired or missing is refused; a newer revision is not. | `A_statement_of_facts_and_a_downtime_are_not_made_final_with_a_withdrawn_or_cancelled_link`, `A_published_job_stays_in_force_...` |
| M2 | Expected stock uses the consumption up to the time of the count. The same count time keeps its expectation. A count older than the previous one has no expectation and no variance. | `A_stock_count_is_compared_with_the_stock_of_its_own_moment` |
| M3 | The return-to-service decision is shown only for the revision it covers. | `A_return_to_service_is_shown_only_while_its_decision_covers_the_defect` |
| M4 | Refusals carry `errors: { field: [code] }`. Every form names the link and says what to do. Another voyage or port clears the port call and marks it. | tests of the eight forms and panels |
| M5 | The search sees every row; the answer says when there are more than 50 matches. | see H2 |
| M6 | The published job revision stays in force and visible until another person publishes the draft; then it is SUPERSEDED. New history. | `A_published_job_stays_in_force_until_another_person_publishes_the_new_content` |
| L1 | Label state `REVIEW_REQUIRED`; a revision that never existed is `UNAVAILABLE`. | see M1 |
| L3 | Retired equipment and spares are not offered and not accepted as new links. | `A_work_order_links_equipment_job_and_a_person_on_board_today`, `CriticalSparesWorkspace.test.tsx` |
| L5 | `job_differs_from_plan` when the plan names another job. | same work order test |
| L6 | Going back keeps the port and supplier lists (constraint `NOT VALID`). | `The_rollback_of_the_company_lists_keeps_their_rows` |
| L8 | Code and text now say that tanks are not separated. | ledger tests |
| L9 | A job without content can be retired. Its declarer counts as author, from the audit of its creation. | `A_job_that_was_only_declared_is_retired_by_somebody_who_did_not_declare_it` |
| L10 | Above 2000 measurement points the condition is UNKNOWN and the page says why. | `TechnicalScreensWorkspace.test.tsx` |

Other tests the reviewer missed: other vessel and tenant, names without the identity right, more than 300 entries and offline replay with
new links are in `RecordReferenceApiTests`.

M5 is not a search inside SQL: names in JSON text are stored escaped, so `LIKE` misses non-ASCII letters. An opened list reads one page with
`LIMIT` and reads on only when rows of it cannot be chosen. A search reads pages of 200 until enough match; a search without a match reads all
pages of that source on the vessel.

Known limits of this package:
- A link saved before is not checked again when a draft is saved. It is checked at the final step (M1).
- Daily records have no such final check of their links; the review sees the state of each label.
- A changed log date does not clear the officer or engineer of the watch; the server refuses a person who is not on board on that date and
  the form names the field.
- The spare refusals keep status 403.

New endpoint: `GET /api/v1/pms/jobs/{id}/history`. No model change and no new migration; only the `Down` of `20261204171939_RecordReferences`
changed. S1 counts are unchanged.

Verification after the fixes (04.12.2026, local): Release build 0 errors and 0 warnings; EF no pending model changes; non-Integration tests
Domain 2038, Persistence 257, Api 637 passed; script tests 38 passed; frontend: typecheck and lint clean, full vitest 3616 passed and the same 9 failed as before (`scripts/offline-shell-build.test.ts`, local Node 22); `daily-offline` ran again after its last change, 30 passed. The PostgreSQL tests were compiled
and not run (no Docker): they are DEFERRED to CI.

### QA'da belgelenen sınırlar (d48fd033 denetimi)

- L2: eski bir bağın etiketi, bağlanan revizyondaki adı değil bugünkü adı gösterir.
- L4: yeni isteğe bağlı alanlar komut parmak izini değiştirir. Kurulumdan önce gönderilip sonra yinelenen bir komut 409 `idempotency_key_reused` alır; kayıt iki kez oluşmaz.
- L7: iş emrindeki kişi rolleri yalnız yapılandırmadaki üyeliklerden okunur ve bugünkü roldür. Veritabanından açılan hesaplar rolsüz görünebilir (denetçinin varsayımı, denenmedi).

## QA notes (accepted at `44fa3fb9`, closed afterwards)
| Note | Change | Test |
| --- | --- | --- |
| N1 | A verified downtime can be returned for correction (VERIFIED to OPEN) by an appointed person who did not record it. Links are still checked at submission, verification and closure, so no closed record names a cancelled voyage. 60.01 paragraph 1688 names the four states and no way back; this way back is our reading. | `A_verified_downtime_whose_link_breaks_goes_back_for_correction_and_can_then_be_closed`, `ShipOperationsLifecycleTests` |
| N2 | Pickers read pages with `LIMIT`, also for port calls, crew assignments and jobs. | `A_picker_reads_one_page_and_reads_on_only_for_skipped_rows_or_a_search` |
| N3 | "Correct this count" keeps the time of the count, its batch and its expiry; the server keeps the expected quantity. | `CriticalSparesWorkspace.test.tsx`, `Equipment_and_spare_facts_are_stored_and_an_older_client_does_not_clear_them` |
| N4 | The history of a job needs `maintenance.history.read`; the page hides the button without it (`canReadHistory`). | `A_published_job_stays_in_force_until_another_person_publishes_the_new_content`, `TechnicalScreensWorkspace.test.tsx` |
| N5 | New label state `NOT_ASSIGNED_NOW` with its own text. Without an assignment policy the person is not judged. | `A_crew_assignment_is_named_without_the_person_when_the_identity_right_is_missing`, `RecordReferences.test.tsx` |
| N6 | Authorship is read for the listed jobs only. | existing job tests |
| L3 rest | A retired spare gets no requisition proposal (`spare_retired`); the button is hidden. | `WorkOrderExecutionPolicyTests`, `CriticalSparesWorkspace.test.tsx` |
| Two deciders | No change of the code was needed. | `Two_people_who_decide_on_the_same_job_at_the_same_time_leave_one_decision` |

Verification (05.12.2026, local): Release build 0 errors and 0 warnings; EF no pending model changes; non-Integration tests Domain 2044,
Persistence 257, Api 638 passed; typecheck and lint clean; vitest files of the changed screens, help and i18n passed. The PostgreSQL tests were
compiled and not run (no Docker): DEFERRED. OpenAPI, `api.d.ts` and the route snapshot are left to the integration.
