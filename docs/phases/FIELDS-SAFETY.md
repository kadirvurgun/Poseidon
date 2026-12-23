# FIELDS-SAFETY — Fields of the safety and emergency screens

State: **AUTHORED_UNVERIFIED. QA rejected `b8af4f1e`; the findings are fixed below and wait for a recheck. Local checks below; PostgreSQL tests DEFERRED to CI; browser journeys not run.**
Branch `feature/fields-safety`, from `0ad0127e`. This is a package, not a sprint or a release gate.

## What was added
**Safety events.** Files on the report, the investigation and an action (existing secure file chain, scanned). Who does not see the event
does not see its files. The file row of a confidential report stores no uploader, so no screen or list names its reporter; the receipt, the EF audit and
the security audit of the upload still hold the account and the file id, as they do for the confidential report itself, and are read only through the
audit log and the database. Owners are chosen from the accounts of the company. Requirement,
fleet change and notes on the investigation. Who put a file into the investigation does not decide about it.

**Emergency readiness.** Own records per ship (`hse.SafetyRecords`, append-only revisions):
- Muster list: scenario, valid from, procedure, assembly points, duties with person and substitutes, contacts by function, equipment, communication
  plan, evidence. Versions per scenario; an approval replaces the earlier list.
- Drill: plan, muster list, leader, participants with attendance and performance, equipment tested, outcome, result, findings, lessons, evidence.
  Only a reviewed and completed drill counts as the last drill.
- Next drill: only from the company rule `DRILL_INTERVAL_RULE`. Without an approved rule the page shows "No interval set" and no date.
- Shore support: request, responsible person, report, acceptance by the ship. DPA acknowledgement of the latest departure decision; it approves nothing.

**Departure readiness and sign-off.** Safety information for the departure: window, operation, voyage, person in charge, risk assessment with its
state and hazards, permit number (unchecked text), toolbox talk, weather from the deck log, evidence. A second person confirms it. It never
changes the readiness assessment, its hash or a decision.

**Risk assessments.** Participants, tug job, work order, defect, event and evidence are chosen by name. Answers are shown per participant. Submit and
approve check the links again in the transaction; a cancelled or missing record is refused with the field name, a newer revision is accepted,
and return and edit stay possible. The stored shape and hashes did not change.

**Safety work, safety command, fleet learning, DPA bridge, safety intelligence.** Owner, verifier and dates of an action, requirement, evidence,
occurrence, immediate action, fleet change and notes. People appear as roles. Confidential events stay excluded.

## Storage, rights, interfaces
- Migration `20261204222949_FieldsSafety`: `hse.SafetyRecords`, `hse.SafetyRecordRevisions`, `hse.SafetyEventFiles`; the two checks of the company
  rules; triggers for immutable history (also TRUNCATE) and for the separation of author and decision.
- New rights: `hse.emergency.read`, `.write`, `.approve`, `.support`, `.dpa.acknowledge`, `departure.context.write`, `.verify`. Role bundles: master
  (read, write, departure write), tug master (read, write), DPA (read, support, acknowledge, and `departure.readiness.read`, which this package adds to
  the DPA bundle so that the DPA sees the decision to acknowledge). `hse.emergency.approve` and `departure.context.verify`
  are in no bundle: the company gives them to the person who decides.
- New paths below `/api/v1`: `safety-records` (list, detail, create, save, steps), `safety-events/people`, `safety-events/{id}/files` (list, add, bytes,
  withdraw, access, download), `hse/risk-assessments/people`.
- Critical scope 481/467/492 became 488/473/498, observations 14 became 15.
- Opt-in seed: one FICTIONAL muster list draft per ship and the drill interval draft of the company rules.

## Not done, with the reason
- Anonymous reports: there is no public intake gateway.
- Permit: the product has no permit record. The number is text and is labelled as not checked.
- IMO number and voyage on safety command: a safety action does not record them. The voyage is in the departure information.
- Barrier register with performance standard and test, port exposure, exposure hours, metric definitions: no source record or approved definition.
- Accounts hold no name, so owners and verifiers are shown by role.
- A participant of a risk assessment who left the company is checked when added, not again at submission.
- Blocker codes of a risk assessment other than the links are still shown as codes.
- Tug, towage, voyage and ship record screens belong to packages D and E.

## QA review of `b8af4f1e` and what each finding became
| Finding | Change | Test |
| --- | --- | --- |
| H1 | The crew assignment reader decides `Usable` itself: at a decision it reads the current head of a pinned assignment that existed and refuses it when it is not in effect on the day of the record (the drill day, otherwise today). Only `BrokenLink` calls `Usable`; of its callers only the safety records link people, so muster approval, drill acceptance and departure confirmation change. Deck, engine and work order links are unchanged: they check the person when the link is saved. | `A_person_who_left_does_not_carry_a_muster_duty_a_drill_or_a_departure_at_the_decision` (PostgreSQL) |
| M1 | Text only: the confidential create path also keeps the actor in its receipt and audits, so it was not widened here. Comment in `SafetyEventFile.cs` and this report say exactly what is stored. | none (text) |
| M2 | Deferred constraint trigger `safety_record_change`: a record row needs a revision with the same revision, state and hash; an update grows by one revision; an approved list needs an APPROVE revision, a counted drill an ACCEPT revision. The authority trigger also refuses the drill leader (approved person link of the account) and covers every reviewer step. Human membership is not stored on the row (it comes from the configured memberships or the membership overlay), so it stays an application check. | `Muster_lists_and_drills_...` raw SQL cases; `MigrationRollbackTests` |
| M3 | Checked every link type. Only a tug job has a cancelled state. Work orders, defects and downtimes have no withdrawn or cancelled state; a finished or closed one is still the record the assessment was made for, so it is not refused. Evidence can not be retired today; a retired evidence head would now be refused. No test for types without such a state. | existing tug job test |
| M4 | WITHDRAW with a reason for a departure draft and an executed drill. The policy test no longer counts "can be edited" as a way out. | `SafetyRecordPolicyTests`, both API tests |
| M5 | (a) a drill names the list of its own emergency at execute, submit and accept (`scenario_mismatch`, field `muster_list`); (b) status `OLDER_LIST` when the last drill was not held on the approved list; (c) only a completed drill with somebody present and an assessed result sets the last drill; (d) a critical finding keeps ATTENTION until its linked safety event is closed. | `SafetyRecordPolicyTests`, `Muster_lists_and_drills_...`, `SafetyRecords.test.tsx` |
| L1 | Link to the company rules when no interval is approved. | `SafetyRecords.test.tsx` |
| L2 | Withdrawing an approved list and reopening a reviewed drill follow the decision rules, in the command, the screen flags and the database. | `SafetyRecordPolicyTests` |
| L3 | A confirmed departure context whose assessment is not approved shows the warning badge in the list. | `SafetyRecords.test.tsx` |
| L4 | `Down` refuses first, with nothing changed, while safety records, event files or drill interval rules exist. | `MigrationRollbackTests` |
| L5 | An account with several memberships is listed once with all its roles; it can own work only when every membership may. | H1 test (two memberships, one entry) |
| L6 | See rights above. | none (text) |
| L7 | The departure list takes `from` and `to` and shows the records of that window and drafts without a window. | `SafetyRecords.test.tsx`, H1 test |
| CI | `SafetyEventFileApiTests` sent a confidential report without its contact preference (test data, 400). Fixed. | same test |

## Verification (05.12.2026, local, after the QA fixes)
| Check | Result |
| --- | --- |
| Release build (Api, DbMigrator, three test projects) | 0 errors, 0 warnings |
| EF pending model changes | none |
| Non-Integration tests Domain / Persistence / Api | 2154 / 270 / 681 passed |
| Frontend typecheck and lint | clean |
| Frontend vitest (all) | 3721 passed, 11 failed: 9 in `scripts/offline-shell-build.test.ts` (WebCrypto on local Node 22, known) and 2 timeouts in `WorkOrderWorkspace.test.tsx` (not changed by this package; 9 of 9 pass alone with a 20 s timeout) |
| Endpoint profiles, S1 audit contract | OK, OK |
| Secret scan | 172 findings repository-wide, none in a file changed by this package |
| PostgreSQL diagnostic run of `b8af4f1e` (CI) | persistence 144/144; 34 of 35 new or changed API tests passed; the failing test is fixed (contact preference) |

Written, DEFERRED to CI (PostgreSQL): `SafetyRecordApiTests` (4, one new for H1 and changed for M2, M4, M5), `SafetyEventFileApiTests`, the risk assessment link test in `RiskAssessmentApiTests`, the
changed `SafetyScreenApiTests` and `DemoFixtureCommandPostgresTests`. Not run: OpenAPI export, `api.d.ts`, route snapshot, browser journeys.

## Test steps with two accounts
Account A: the master bundle and `hse.safety_event.report`. Account B: the DPA bundle, `hse.emergency.approve`, `departure.context.verify`, `config.approve`.
Both need the same ship. Step 6 also needs the right to record a departure decision, step 8 the right to cancel a tug job, for A. Load the examples with `--demo-fixtures`.
1. A opens emergency readiness, opens the FICTIONAL muster list, chooses people, adds the date and submits. A sees no Approve button. B approves with a reason.
2. A records a drill with that list, carries it out and submits. B accepts. The table shows the last drill and "No interval set".
3. B approves the drill interval draft in the company rules. The table now shows the next date.
4. A sends a support request. B assigns it, starts it and reports it done. A accepts.
5. A links a risk assessment and a weather log on the departure screen and submits. B confirms. The readiness result stays as it was.
6. A records a departure decision. B acknowledges it on emergency readiness. A cannot.
7. A reports an event with a photo. A third account without rights on events does not find the event or the file.
8. A cancels a tug job that a risk assessment links, then submits the assessment. The page names the tug job. Choose another one and submit again.
