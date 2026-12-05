# FIELDS-TUG-CREW — Tug jobs, towage, field operations and crew competence

State: **AUTHORED_UNVERIFIED.** Independent QA of `73fa22c0`: ACCEPT-WITH-NOTES; the notes are fixed below and wait for a recheck. Local checks are listed below; PostgreSQL tests are DEFERRED to CI; browser journeys were not run; independent QA is open.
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
**Individual permissions** with the tug vessel in the scope, and saves. The administrator can grant it only when they hold it themselves. One of two further people enters the rule, the other approves it.
1. Parameters and system definitions, Company rules: enter **Rule for closing a tug job** from the fictional example; the second person approves it.
2. A: open a submitted job whose towage operation has ended. Open **Job record**. Choose the result, write the text, answer the checks, press **Ask to close**.
   Expected: A sees that another person decides and can only withdraw.
3. B, who did not write the job and did not start or end the work: press **Return** with a reason. A asks again. B presses **Close**.
   Expected: the job is **Closed**, the record names the rule version, and no button is left.
4. Ask with an operation still running. Expected: the open point is named and the request is refused.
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
| Non-Integration tests Domain / Persistence / Api | 2153 / 268 / 681 passed, 0 failed |
| Frontend typecheck and lint (whole project) | clean |
| Vitest: tug, towage, field operations, crew compliance and planning, company rules, hr, help | 33 files, 1265 tests passed |
| Secret scan (repository) | no finding in a file changed by this package |

Deferred to CI: the PostgreSQL tests in `TugReadinessApiTests`, `TowageApiTests`, `FieldOperationsApiTests` (closing a tug job end to end) and `CrewComplianceTests`,
`MigrationRollbackTests`, model parity and the S1 probes. The full vitest run was not completed locally.

## QA notes of 73fa22c0 and what they became
| Note | Change | Test |
| --- | --- | --- |
| M1 | The safe manning table returns `CrewManningMemberDto` (assignment, name by the identity policy, position, rank, presence), no person record number. The client refuses a `personId` there. | `CrewPrivacyRegressionTests` walks nested records, arrays and nullable values; `CrewComplianceWorkspace.test.tsx` |
| M3 | Down of `20261205010000_FieldsTugCrew` stops at its first statement (`tug_job_closure_rollback_refused`) while closing steps or closed jobs exist; nothing is half done. | `MigrationRollbackTests`; PostgreSQL `TugJobClosureRollbackTests` (refused with a row, Down and Up without) |
| M2 | Closing is refused while an operation record was rejected by another person (`execution_verification_rejected`) or an ended operation has no evidence entry (`execution_evidence_missing`). CLOSE compares id, revision and state of every operation with the request. | `TugJobClosurePolicyTests`, `TugRecordPanel.test.tsx` |
| M4 | Briefing participants and the tug directory also take invited people: one active persisted membership, accepted invitation, not configured otherwise, with the right to read the tug. | PostgreSQL `TowageApiTests` (accepted listed, pending not) |
| M5 | The record says why a reader does not decide (`PERMISSION_REQUIRED`, `PERSON_REQUIRED`, `TOOK_PART`) in plain words. Granting the right in UAT: see the test steps. | `FieldOperationsApiTests` (`CloseJob`), `TugRecordPanel.test.tsx` |
| L1 | Only the person who asked withdraws a request (`separation_of_duties` otherwise). | `CloseJob` |
| L5 | The assignment shows when distance and ETA were stated; the job record labels the weather as the weather in the briefing with its time. | `TugRecordPanel.test.tsx` |
| L6 | Actual end: a time, "open" while an operation runs, the hidden-tug note, or "not recorded". | screen |
| L8 | A matrix row whose end date has passed shows a note to its owner; eligibility is unchanged. | `CrewComplianceWorkspace.test.tsx` |
| Other | The database refuses a CLOSE written by the author past the application (42501); an AI principal with the right cannot decide. | `CloseJob` |

Remaining deviation (M2): the request does not pin a list of evidence references (60.02 paragraph 95, T4R8 "evidence manifest"); it requires at least one evidence
entry per ended operation and re-checks the operations at CLOSE. A pending verification does not block closing; only a rejected one does.
Open decisions L2, L3, L4, L7: recorded as open; their text and source locators are in the QA report of `73fa22c0` and were not part of the note handed to this package.
