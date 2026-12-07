# UAT5-FOUR-EYES-UX-20261207 — four-eyes gaps and UX fixes from the PO E2E report

Branch `feature/uat5-fourEyes-20261207` (from `integration/po-uat2-20261207` @89a26e04). Input: PO E2E test report of 07.12.2026
(`.runtime/po-uat-20261207/e2e-test-report.txt`, findings T08, T13, T18, T25, T26, T36, T39, T41 and the time display note).
Status: locally validated subpackage, not a sprint or release gate. PostgreSQL integration tests are authored and run in CI only (no Docker here).

## Source locators

| Topic | Locator |
|---|---|
| Maker ≠ checker; the maker's own approval is 403 even with the grant | 63.01 Teknik Tedarik paragraph:2059; 59.01 paragraph:374, 637; 57.01 paragraph:204 |
| Work order state machine PLANNED→RELEASED | 59.04 Varlık/Ekipman/Planlı Bakım paragraph:116 (and :1259) |
| Publisher is not the author | 53.01 paragraph:5592 |
| Nobody widens their own authority | 52.02 Hesap Ayarları paragraph:152 ("Kullanıcı kendi yetkisini genişletemez; başka yetkili onayı ve sürüm kontrolü gerekir"), paragraph:88 |
| No self-granted authority from the defining screen; no self approval even with another account | 60.03 paragraph:546, :1571; 64.01 paragraph:981 |
| Returning keeps the earlier review trace | 53.01 paragraph:249 ("iade eski inceleme izini silmez") |
| HR independent approval | 52.01 paragraph:277, 327, 404-407, 1014-1016 |
| One date/time formatter (local zone, labelled) | U-04 PO UAT 05.12.2026, `frontend/src/lib/datetime.ts` |

## Delivered behaviour

- **T18 (HR approve shown then refused).** `HrEmploymentDto`, `HrDepartmentDto` and `HrAssignmentDto` carry a server-computed `canApprove`:
  draft/planned state AND write + approval right AND human (the same `Decides` check) AND not the preparer (employment `CreatedBy`, department
  `HrAuthorship.Independent(Authors)`, assignment `PlannedBy`) — the same rules `EmploymentStatus`, `DepartmentStatus` and `AssignmentStatus`
  enforce. Contracts and placements already expose server `allowedActions` with the author rule and were not changed. The people, department and
  crew-assignment screens show the approve form only on `canApprove`; a holder of the right who prepared the record sees the independence note.
- **T13 (preparer released a work order).** RELEASE is refused with 403 `separation_of_duties` when the releaser wrote any `WorkOrderRevision`
  of the work order. `WorkOrderExecutionViewDto.preparedByCurrentActor` lets the panel replace the release action with a note.
- **T26 (self-authorisation).** New domain rule `SelfAuthorizationPolicy`: a person named in the text under decision (approver list: every step
  person and the escalation contact; workflow definition: owner and named approval-step people) never APPROVEs it — 403 `self_authorization`
  (registered in `SecurityEventCodes`). Return/reject stay possible. `WorkflowCompanySettingDto` and `WorkflowDefinitionDto` gain `canApprove`;
  the screens hide the approve action and explain why. Conservative reading: being named at all counts, also when an earlier approved version
  already named the person (approving would renew the person's own authority). Membership/role grants already refuse `self_modification`.
- **T25 (returning reviewer sees Edit).** A person who decided (returned/rejected) the current version of an integration definition gets
  `canEdit=false`/`canSubmit=false`, and the draft-save and submit commands refuse them with 403 `separation_of_duties`.
- **T36.** `ReturnedNotice` shows "Returned · edited, not yet resubmitted" when the history holds an entry after the return (frontend only).
- **T08/T41.** Shared `CopyButton` next to the one-time tracking code (safety events and confidential reporting). The follow-up code field
  (already a password field) is cleared as soon as the report opens; the code of the open report stays in component memory for its messages
  only and is dropped by "Close the report".
- **T39.** Shared `BackToList` on invalid / not-found addresses of safety events, confidential reporting and integration definitions.
  Record-id parameter normalisation: the safety-event page used `event=` while risk, change, defect, workflow and integration pages use `id=`.
  The safety-event route now accepts `id=` as the same record parameter (never together with `event=`) and rewrites the address to the
  canonical `event=` form with `history.replaceState`; links that the product writes are unchanged.
- **Times.** Raw UTC displays replaced by `formatInstant` (local zone, labelled): company rule panels (`…Z` strings), conflict centre,
  crew planning `showInstant`, tug readiness ETA statement time, document compare acknowledgement. Note: `utc()` in
  `safety-screens-view.tsx` (used by WorkflowWorkspace:186 etc.) already delegates to `formatInstant` since U-04; only its name is historical,
  so those call sites already show TSİ/local time and were left as they are to avoid churn in files owned by parallel work.
- i18n: new `presentation` keys (`fourEyes.*`, `returned.*`, `copy.*`, `address.*`, `followUp.*`, `problem.codes.self_authorization`) in TR and EN,
  English fallback in the other 15 locales.
- Contracts: `contracts/openapi.v1.json` re-exported, `frontend/src/generated/api.d.ts` regenerated. No route changed, so endpoint profiles and
  S1 counters are unchanged.

## Tests

- API (PostgreSQL, CI): `FourEyesUat5ApiTests` (approver list named person 403 `self_authorization` and `canApprove`; workflow owner; reviewer
  who returned cannot edit/submit), `WorkOrderExecutionApiTests.The_author_of_a_work_order_never_releases_it` (+ `ReleasedWorkOrder` helper now
  creates the order as a different person), canApprove assertions in `HrFoundationApiTests` and `HrWorkspaceApiTests`.
- Domain: `SelfAuthorizationPolicyTests`. Persistence: `RefusalCodeTests` covers the new code.
- Frontend: `FourEyesUat5.test.tsx` (route alias, back to list, copy, follow-up clearing), `ReturnedNotice.test.tsx`, `CrewAssignmentsWorkspace`,
  `WorkOrderExecutionPanel`, `WorkflowWorkspace` additions; fixtures updated for the new fields.

Verification results are in the delivery report of this branch. Integration (PostgreSQL) tests: DEFERRED to CI.
