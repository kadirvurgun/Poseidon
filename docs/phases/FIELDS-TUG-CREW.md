# FIELDS-TUG-CREW — Tug jobs, towage, field operations and crew competence

State: **AUTHORED_UNVERIFIED.** Independent QA of `73fa22c0`: ACCEPT-WITH-NOTES; re-review of `4c7402ec`: REJECT (H1). The notes of both are fixed below and wait for a recheck. Local checks are listed below; PostgreSQL tests are DEFERRED to CI; browser journeys were not run; independent QA is open.
Branch `feature/fields-tug-crew`, from `0ad0127e`. This is a package, not a sprint or a release gate.

## Delivered
- **Tug job:** job record (lead tug, Tug Master, plan, briefing, channel, weather, wind, sea state, risk assessment, actual times, operations, evidence)
  calculated from the records. Closing with a request, a return or withdrawal, and a close by a second person (60.02 paragraph 95-102).
- **Company rule** `TUG_JOB_CLOSURE_RULE`: versioned and approved by another person, like the other company rules. Without it the page says so and links to
  the place where it is entered. Every step keeps the rule version. Meaning: defined by the company, never a safety statement.
- **Assignment:** tug names, owner (an eligible role), reason, distance, ETA in minutes and their source, the person who proposed.
- **Tug workspace and readiness:** facts of one tug (open and next job, fuel of the last daily log, crew, last record received), names behind decisions and checks,
  fender and navigation/communication equipment, equipment and certificate chosen by name.
- **Towage plan, briefing, history:** towline, emergency release equipment, risk assessment and participants chosen by name; wind, sea state, traffic, communication check, notes;
  route, issued by and tug filter by name in the history.
- **Field operations:** defects of the daily log and the links of a drydock package chosen by name; record number, evidence count and fuel facts. Refused links name the field.
- **Crew:** certificate list with person (identity right), position, rank, issue date, type scope, verification and sync state; matrix with level, renewal rule, references, owner, dates, notes;
  competence record with level, method, objective evidence, development action, evidence document and assessor; knowledge and criteria in the competency pool;
  safe manning with position names, document number and watch pattern; role in the safe manning table and medical requirement state in the overview.

## Data, rights and endpoints
- Migration `20261205010000_FieldsTugCrew`: table `tug.JobClosures` (append-only, guarded by triggers, also against TRUNCATE), columns on `tug.Jobs`, `tug.JobRevisions`,
  `tug.AssignmentProposals`, `crew.CompetenceRequirements`, `crew.CompetenceRecords`, `crew.CompetenceDefinitionRevisions`, rule kind constraint. Down keeps the rules.
- New permission `tug.job.closure.verify`. One more FICTIONAL example draft of a company rule; no seeded decision.
- GET `tug-directory`, `tug-facts`, `tug-choices`, `drydock-choices`, `tug-jobs/{id}/record`; POST `tug-jobs/{id}/closure`, `/closure/decision`, `/closure/withdrawal`.
- S1 counts 481/467/492 became 484/470/495.

## Test steps with two accounts
Account A: `mode.tug`, `tug.read`, `tug.write`, `tug.plan.write`. Account B: the same and `tug.job.closure.verify`.
In UAT the administrator opens **Users and permissions**, opens account B (or invites it with **Add member**), adds `tug.job.closure.verify` under
**Individual permissions** with the tug vessel in the scope, and saves. The administrator who grants `tug.job.closure.verify` must hold `tug.job.closure.verify` themselves; otherwise the grant is refused. One of two further people enters the rule, the other approves it.
1. Parameters and system definitions, Company rules: enter **Rule for closing a tug job** from the fictional example; the second person approves it.
2. A: open a submitted job whose towage operation has ended and has an evidence entry (the Tug Master adds it on the operation record while its check is pending). If a person already checked the operation without evidence, or rejected its record, the request needs an answer for that operation in the field shown for it. Open **Job record**. Choose the result, write the text, answer the checks, press **Ask to close**.
   Expected: A sees that another person decides and can only withdraw.
3. B, who did not write the job and did not start or end the work: press **Return** with a reason. A asks again. B presses **Close**.
   Expected: the job is **Closed**, the record names the rule version, and no button is left.
4. Ask with an operation still running, or with an ended operation whose check is pending and that has no evidence entry. Expected: the open point is named and the request is refused. An ended operation needs an end (Complete or Abort) and an evidence entry before its check; after its check it needs nothing more, but a rejection or a missing evidence entry must be answered in the request.
5. Withdraw the rule after a request. Expected: **Close** is refused; **Return** and **Withdraw the request** still work.
6. Crew certificates with and without `crew.identity.read`. Expected: names only with the right.

## Open, with the reason
- A closed job cannot be opened again. The source names no such step.
- Distance and ETA are stated by a person; there is no position source for a calculation.
- Fitness for duty stays UNKNOWN. An approved OCIMF matrix and class or flag catalogues are not configured.
- Participants must be accounts of the company that can read the job; people without an account cannot be chosen.
- Help texts are updated in Turkish and English only; screen texts in all languages.
- Not run: PostgreSQL tests, migration rollback test, OpenAPI export, `api.d.ts`, route snapshot, browser journeys.

## Verification (05.12.2026, local)
| Check | Result |
| --- | --- |
| Release build (solution with test projects) | 0 errors, 0 warnings |
| EF pending model changes | none |
| Non-Integration tests Domain / Persistence / Api (at e881e067) | 2155 / 268 / 681 passed, 0 failed |
| Frontend typecheck and lint (whole project) | clean |
| Vitest: tug, towage, field operations, crew compliance and planning, company rules, hr, help | 33 files, 1266 tests passed |
| Secret scan (repository) | not run again for the re-review; the earlier full scan had no finding in a changed file |

Deferred to CI: the PostgreSQL tests in `TugReadinessApiTests`, `TowageApiTests`, `FieldOperationsApiTests` (closing a tug job end to end) and `CrewComplianceTests`,
`MigrationRollbackTests`, model parity and the S1 probes. The full vitest run was not completed locally.

## QA notes of 73fa22c0 and what they became
| Note | Change | Test |
| --- | --- | --- |
| M1 | The safe manning table returns `CrewManningMemberDto` (assignment, name by the identity policy, position, rank, presence), no person record number. The client refuses a `personId` there. | `CrewPrivacyRegressionTests` walks nested records, arrays and nullable values; `CrewComplianceWorkspace.test.tsx` |
| M3 | Down of `20261205010000_FieldsTugCrew` stops at its first statement (`tug_job_closure_rollback_refused`) while closing steps or closed jobs exist; nothing is half done. | `MigrationRollbackTests`; PostgreSQL `TugJobClosureRollbackTests` (refused with a row, Down and Up without) |
| M2 | Replaced by H1 of the re-review below: what can still be corrected blocks, what cannot is answered in the request. | see H1 |
| M4 | Briefing participants and the tug directory also take invited people: one active persisted membership, accepted invitation, not configured otherwise, with the right to read the tug. | PostgreSQL `TowageApiTests` (accepted listed, pending not) |
| M5 | The record says why a reader does not decide (`PERMISSION_REQUIRED`, `PERSON_REQUIRED`, `TOOK_PART`) in plain words. Granting the right in UAT: see the test steps. | `FieldOperationsApiTests` (`CloseJob`), `TugRecordPanel.test.tsx` |
| L1 | Only the person who asked withdraws a request (`separation_of_duties` otherwise). | `CloseJob` |
| L5 | The assignment shows when distance and ETA were stated; the job record labels the weather as the weather in the briefing with its time. | `TugRecordPanel.test.tsx` |
| L6 | Actual end: a time, "open" while an operation runs, the hidden-tug note, or "not recorded". | screen |
| L8 | A matrix row whose end date has passed shows a note to its owner; eligibility is unchanged. | `CrewComplianceWorkspace.test.tsx` |
| Other | The database refuses a CLOSE written by the author past the application (42501); an AI principal with the right cannot decide. | `CloseJob` |

Remaining deviation (M2): the request does not pin a list of evidence references (60.02 paragraph 95, T4R8 "evidence manifest"); it requires an evidence
entry while one can still be added and pins the answers to deviations. A pending verification does not block closing.

## Re-review of 4c7402ec (REJECT) and what it became
| Note | Change | Test |
| --- | --- | --- |
| H1 | A rejected check is final and a checked operation takes no evidence, so neither blocks any more. `execution_verification_rejected` is gone. `execution_evidence_missing` blocks only while the check is pending. A REJECTED check and an operation VERIFIED without evidence are listed as deviations (`Deviations` on the record); the request must carry one answer of 10 to 2000 characters per deviation (`deviations: [{executionId, text}]`, otherwise 422 `tug_closure_open_points` with `deviation:<id>`; an answer to an operation without a deviation is 400). The answers are pinned in the request and shown to the decider with each step. Screen and help texts name only steps that exist (the Tug Master adds evidence on the operation record while the check is pending). | `TugJobClosurePolicyTests`; PostgreSQL `FieldOperationsApiTests.CloseJob` (no evidence blocks; VERIFIED without evidence answered and shown to the decider; REJECTED after the request stops CLOSE, RETURN, then answered); `TugRecordPanel.test.tsx` |
| M6 | CLOSE compares id, lifecycle state and verification of each operation, not the revision. A check, a note or evidence after the request do not stop closing. A new REJECTED after the request refuses CLOSE (`tug_closure_execution_changed`) until a new request answers it; every deviation present at CLOSE must have been answered in the request. | `TugJobClosurePolicyTests`; `CloseJob` (request, a third person verifies, CLOSE succeeds) |
| L9 | Test steps 2 and 4 say what an ended operation needs; the administrator who grants the closing right must hold it; "Stated at" is a localized time. | this report; screen |
| L1 | The trigger `tug.guard_job_closure` refuses a WITHDRAW by anyone but the actor of the latest REQUEST (42501). If the requester has lost `tug.write` or left, a person with the closing right uses **Return**; the help says so. | `MigrationRollbackTests` (trigger text); `CloseJob` |
| Test setup | `TowageApiTests.InvitedTugReader` creates the invited membership the way the storage guard allows: invited at access revision zero with a pending invitation, then a second save that binds the subject, activates the membership one revision later and closes the invitation. Effective rights include `directory.read` from the read-only bundle. | PostgreSQL `TowageApiTests` (CI) |

## Final check of 2f5cc752 and PostgreSQL runs 47516713423 / 47519335019, what they became
| Note | Change | Test |
| --- | --- | --- |
| M7 | Asking to close and deciding (CLOSE, RETURN) need a person who sees every tug of the job (operations and assignments); otherwise 403 `tug_not_visible`. The record flags it without naming a tug: `CannotRequest` / `CannotDecide` = `TUG_NOT_VISIBLE`, shown as a sentence. Withdrawing stays with the requester. An unanswered deviation is refused with its own code `tug_closure_deviation_unanswered`; refused points on the page are words (blocker text, tug and deviation, rule item) or left out, never a raw code. | `TugRecordPanel.test.tsx`; the API fixture has one tug, so a blind person is not built there |
| L10 | The record shows the reason of the person who rejected the check next to the deviation and its answer (readable because the decider sees every tug). | `CloseJob` (job 1) |
| PG run | `CloseJob` no longer writes execution rows directly (the storage guard refused it, correctly). Every state comes from the product, one operation per case on its own job: job 1 gets evidence through the product, a request, then a REJECTED check through the verification command (CLOSE refused `tug_closure_execution_changed`, RETURN, unanswered request refused, answered request, decider reads answer and rejection, CLOSE); job 2 gets evidence, a request, then a VERIFIED check by a third person, CLOSE succeeds (M6); job 3 is VERIFIED without evidence through the product, evidence is then refused, the answered request is closed. Jobs 2 and 3 come from `EndedOperation` (plan, risk assessment, briefing and acknowledgement through the product; the GO is the same stand-in as before). | PostgreSQL `FieldOperationsApiTests` (CI) |
| Invited reader | (from run 47516713423) fixed in `3693e09c`. | PostgreSQL `TowageApiTests` (CI) |

## Open decisions (product owner)
- L2: the source has three steps: request-closure with `tug.job.request.closure` (60.02 p95, T4R8), verify-closure VERIFY or RETURN with findings (60.02 p97-98), and close from VERIFIED with `tug.job.close` (60.02 p99-100); keys in 54.02 p2762/2765 and p15437/15439. This package merges verify and close and gates the request with `tug.write`.
- L3: 60.02 p98 (also 54.02 p22025) asks for an independent person. Plan and briefing authors and issuers, assignment proposers, Tug Masters and operation checkers are not excluded.
- L4: 60.02 p99-100 ends at CLOSED with no reopen step (unlike 59.02 p434 and 62.03 p261). A wrongly closed job cannot be corrected; this needs a product decision.
- L7: the competence free text (53.02 p667) is visible to every competence reader without the identity right; privacy baseline 23.06 p39 and 50.01 p725. Open: hide it without the identity right, or warn against personal and health data.
