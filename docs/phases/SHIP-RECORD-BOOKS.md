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

## Open

- Not stored: the stability solver result, the permit number and the wage amount.
- SIGN_PAGE and the export have no API test.
- `onboard_complaints` is not configured.
- The `Wave8CompanyRuleKinds` migration Up was changed to a NOT VALID check, so that a down and up round-trip keeps `RECORD_BOOK_CODES` rows.
