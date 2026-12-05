# FIELDS-SAFETY — Fields of the safety and emergency screens

State: **AUTHORED_UNVERIFIED. Local checks below; PostgreSQL tests DEFERRED to CI; browser journeys not run; independent QA pending.**
Branch `feature/fields-safety`, from `0ad0127e`. This is a package, not a sprint or a release gate.

## What was added
**Safety events.** Files on the report, the investigation and an action (existing secure file chain, scanned). Who does not see the event
does not see its files; the uploader of a confidential report is not stored. Owners are chosen from the accounts of the company. Requirement,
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
  (read, write, departure write), tug master (read, write), DPA (read, support, acknowledge). `hse.emergency.approve` and `departure.context.verify`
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
- A participant who left the company is checked when added, not again at submission.
- Blocker codes of a risk assessment other than the links are still shown as codes.
- Tug, towage, voyage and ship record screens belong to packages D and E.

## Verification (05.12.2026, local)
| Check | Result |
| --- | --- |
| Release build (Api, DbMigrator, three test projects) | 0 errors, 0 warnings |
| EF pending model changes | none |
| Non-Integration tests Domain / Persistence / Api | 2154 / 270 / 681 passed |
| Frontend typecheck and lint | clean |
| Frontend vitest (all) | 3722 passed, 9 failed: only `scripts/offline-shell-build.test.ts` (WebCrypto on local Node 22, known) |
| Endpoint profiles, S1 audit contract | OK, OK |
| Secret scan | 172 findings repository-wide, none in a file changed by this package |

Written, DEFERRED to CI (PostgreSQL): `SafetyRecordApiTests` (3), `SafetyEventFileApiTests`, the risk assessment link test in `RiskAssessmentApiTests`, the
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
