# SHIP-RECORD-BOOKS: ship record books and records

**Status:** AUTHORED_UNVERIFIED. Nothing here is accepted. The canonical count does not change.

Branch `feature/ship-record-books` (base `8c212dc7`). Sources: 62.01 (load line component result, paragraph 341), 62.02 (record books, paragraphs 182 and 240-271), 13.03 §10.

## What was added

- One record model for 14 kinds:
  - Books: oil Part I, oil Part II, NLS cargo, garbage, ballast water and other environmental books (Annex III, IV or VI).
  - Other records: ballast water plan, electronic book acceptance, security (ISPS), load line, navigation observation, operation plan, welfare and DMLC.
- Each record has a draft, a submission, a decision by another person, and a correction as a new version with the old text kept. A retraction is requested by one person and decided by another. Book lines are signed by a person who did not write them.
- Separation of duties: nobody who wrote, changed or submitted any version decides or signs. This is enforced in the command, in the screen flags and in a database trigger.
- An unknown fact never becomes zero, ready or not applicable:
  - A book entry with unknown facts cannot be verified, only closed as not conclusive.
  - A total exists only when every amount is known.
  - The load line result reads READY only when all of its facts are known.
- An electronic book shows "Company record. Flag acceptance not recorded." The company can record an acceptance as its own document, verified by another person. The page never claims a flag State approval.
- Security records need `document.isps.read` as well as the record rights. Without it, they do not appear in lists, details, saves, dashboard sections, counts or the export, and Copilot does not read them.
- The record code list is a new company rule kind, `RECORD_BOOK_CODES`, approved by another person. Seeds write no decisions.

Tables: `ship.ShipRecords`, `ship.ShipRecordRevisions`, `ship.ShipRecordEntries` and `ship.ShipRecordPages`. These are append-only and guarded against UPDATE, DELETE and TRUNCATE. Migration `20261204232536_ShipRecordBooks`.

Endpoints, under `/api/v1/ship-records/{kind}`:
- list
- `/{id}`
- `/export`
- save (POST)
- `/{id}/steps` (POST)

Two critical operations: ShipRecordSave and ShipRecordStep. The S1 totals are now 483 mutation routes, 469 critical routes and 494 critical operations.

Permissions:
- `operations.record.read`, `operations.record.write` and `operations.record.verify`
- `crew.welfare.read`, `crew.welfare.write` and `crew.welfare.verify`, for welfare and DMLC records
- `env.book.acceptance.verify`, for the acceptance of an electronic book (in no role bundle)

Screens: environmental-ops, environmental-records, bwm-compliance, isps-security, loadline-control, colreg-navigation, ship-operations, seafarer-welfare and mlc-certification. Only `onboard_complaints` stays not configured.

## Test steps (two accounts)

Account A is the writer and has `operations.record.read` and `operations.record.write`. Account B is the checker and has `operations.record.read` and `operations.record.verify`. Use only FICTIONAL values.

1. As A, open `/app/environmental-ops` and choose a vessel. In **Ship records**, open **Garbage record book**. The book reads "Company record. Flag acceptance not recorded."
2. As A, save a draft with only the operation. Then press **Submit**. The submission is refused, and the missing fields are named.
3. As A, fill the start time. Mark **Method** as unknown and give a reason. Add one amount without a quantity, then submit. The total reads unknown.
4. As A, try to verify. The page offers no verification to A, and the server refuses with `separation_of_duties`.
5. As B, open the record. B cannot verify it because facts are unknown. B returns it with a reason of at least 10 characters.
6. As A, correct the record so that every fact is known, and submit it.
7. As B, verify the record, then sign the open lines. The history shows every version with its text.
8. As B without `document.isps.read`, open `/app/isps-security`. No security record, count or panel appears. Grant the right, and the panel appears.
9. As A, record a load line check with all facts known. B verifies it. `/app/loadline-control` shows the result READY. Any unknown fact keeps the result Unknown.

## Verification

The local results are recorded in the final report of this package. PostgreSQL tests are DEFERRED to CI. OpenAPI, `api.d.ts` and the route snapshot were not regenerated.

## Independent QA of ed634161 (REJECT) and the fixes

PostgreSQL diagnostic run 47516602822 of ed634161: 145/145 persistence tests and 13/15 API tests passed. The two failures were in the tests:
- The checker was expected to see VERIFY over an unknown fact. The product correctly offers only RETURN and INCONCLUSIVE, so the test now asserts that.
- The ISPS reader had no right on any section of `isps-security`, so the screen correctly answered 403. The reader now has `certificate.read` and gets the screen without the security section.

| Finding | Fix |
|---|---|
| H1 load line READY without a comparison | Drafts are compared directly with the draught of the recorded mark: `seasonal_draft` when it is recorded, otherwise `summer_draft`. A draught above it is NO_GO. READY also needs `comparison_method`, a pinned entry of the new company list `LOADLINE_METHODS` (approved by another person, re-checked at VERIFY). Without it the result is UNKNOWN (62.01 paragraph:340-341, 2461-2467). No mean draught, density or stability is computed. The assigned summer freeboard is no observation, so it is not compared. |
| M1 result on drafts | `ComponentResult` comes only from the verified version in force (the head when VERIFIED or RETRACTION_REQUESTED, the older verified version while a correction is open). It is null otherwise. The decoder refuses any other result. |
| M2 disputed quantity | A DISPUTED quantity counts as unknown, so VERIFY is refused with `record_facts_unknown`. |
| M3 acceptance status in the export | Each line pins the acceptance in force when it was posted (`AcceptanceId`, `AcceptanceRevision`). A trigger checks that it is a VERIFY revision of a BOOK_ACCEPTANCE record of the same vessel. The export reads the pin (62.02 paragraph:291). |
| M4 AI and service accounts | Every author step (save, submit, recall, correct, withdraw, retract) needs one human membership. |
| M5 head forgery | A deferred constraint trigger checks at commit that the head equals its newest revision (revision, state, hash, content) and that `AcceptedRevision` names a VERIFY revision of the record. |
| M6 acceptance right | A BOOK_ACCEPTANCE record is verified only with `env.book.acceptance.verify` (in no role bundle) and only for a vessel the person may change. |
| L1 export period | The panel has from/to dates. A refusal is shown as a message, not downloaded. |
| L2 idempotency | The book is part of the command fingerprint. The same key sent to another book is refused with `idempotency_key_reused`. |
| L3 recall of a retraction request | Only the requester may recall it. |
| L4 Down | The rollback refuses at its start while ship records exist. |
| L5 CSV numbers and total | A negative number keeps its sign in the CSV. A missing total states why: NO_AMOUNTS, OPERATION_UNKNOWN, CIRCULATION, MISSING_PART, DISPUTED_PART or MIXED_UNITS. |
| L6 special area | For a discharge or release, `special_area` must be answered. If it is UNKNOWN, VERIFY is blocked (62.02 paragraph:689-691). |
| L9 named officer | A person whose approved HR account link matches a crew assignment named in the record (officer, OOW, lookout, master called, PIC, SSO, seafarer) cannot decide on the record. |

## Re-review of eefba95e (REJECT, three load line READY leaks) and the fixes

| Finding | Fix |
|---|---|
| 1 Correction or retraction open | 62.02 paragraph:264: current use is on hold. `ShipRecordPolicy.CurrentLoadLineResult` gives UNKNOWN in DRAFT, SUBMITTED, RETURNED and INCONCLUSIVE with an accepted revision, and in RETRACTION_REQUESTED. It gives nothing for a record never verified, retracted or withdrawn. The record screen, the command screen (`CommandDashboardShipRecordSections`) and the decoder use the same rule. The verified version stays readable under "Verified version in force", and the panel shows a hold note. The API test now expects UNKNOWN for the correction with drafts 10.2 and 10.4, before and after submit, and for the requested retraction, on both screens. |
| 2 Withdrawn or replaced method | READY needs the pinned comparison method to be in the valid `LOADLINE_METHODS` list, with the same text, both at the VERIFY revision (the version approved and not yet ended at that time) and at read time (`ShipRecordEndpoints.MethodCurrent`). Otherwise the result is UNKNOWN. VERIFY is still allowed and gives UNKNOWN. A NO-GO still stands when the method is not current. |
| 3 Seasonal mark | A summer mark (`S` or `SUMMER`) is compared with the summer draft only; a recorded seasonal draft does not raise it. Any other mark is compared with its own `seasonal_draft`; without it the result is UNKNOWN, never READY against the summer draft. With no mark recorded the old conservative comparison stays for NO-GO only. |
| Low method note | The method note and the help (TR, EN) use the badge words (Not ready, Ready, Unknown; Hazır değil, Hazır, Bilinmiyor) in all 17 languages. They also name the seasonal rule, the current method rule and the hold. |

Tests: domain `The_load_line_result_is_ready_only_when_every_fact_is_known` (W without seasonal draft, summer mark with a higher seasonal draft, method not current) and `An_open_correction_or_retraction_holds_the_load_line_result`; API `A_load_line_record_is_verified_by_another_person_and_shown_on_its_command_screen` (winter mark, correction, retraction, replaced method on both screens, VERIFY after the method was replaced); Vitest decoder cases and a panel test for the hold note and the badge words.

Local verification of the re-review fixes:

- Domain and API test projects build in Release: 0 warnings, 0 errors.
- Domain tests (non-Integration): 2179/2179. API tests (non-Integration): 682/682.
- The API ship record tests carry the Integration trait and need PostgreSQL. They were not run locally (no Docker); they are DEFERRED to CI.
- `tsc -b`: clean. ESLint on the changed files: clean. Vitest `ShipRecordsPanel.test.tsx` 6/6, `messages.test.ts` 12/12.
- No model or migration change in this round.

## Open

- Not stored: the stability solver result, the permit number and the wage amount.
- `onboard_complaints` is not configured.
- The `Wave8CompanyRuleKinds` migration Up was changed to a NOT VALID check, so that a down and up round-trip keeps `RECORD_BOOK_CODES` rows.
- L7: how operation codes are split over the books. 62.02 paragraph:154 lists one MarpolOperationKind set. The per-book split in `ShipRecordPolicy.Operations` is the product's reading, not a source table. The record codes are already company lists (`RECORD_BOOK_CODES`). Making the split a company rule is open.
- L8: `toolbox_id` stays text until a toolbox talk record exists. Then it becomes a pinned link.
- L10: ISPS content is stored in the shared ship tables behind the read wall, not in restricted storage (62.01 paragraph:336). Separate restricted storage is open.
- L9 has no API test, because it needs an approved HR account link fixture.
