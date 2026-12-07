# UAT4-SIMOPS-ROLE-20261207 — separate SIMOPS review right and a SIMOPS review record

Status: LOCALLY VALIDATED SUBPACKAGE (branch `feature/uat4-simops-role-20261207`, base `deploy/uat-20261207` a2a2c792). PostgreSQL integration tests were written but not run locally because Docker was not used; they are DEFERRED to CI. Independent QA has not been done. This is not a sprint or release gate.

## Source locators

| Requirement | Source |
|---|---|
| SIMOPS review record fields (participants/permits, coordinator, communication, controls, measures, decision, reason, reviewer, time) | 50.01 Rev3 p175-177 |
| SIMOPS rights `hse.simops.create/update/submit/revise/withdraw`, `hse.simops.review.approve/return/reject`, lifecycle DRAFT → IN_REVIEW → APPROVED/RETURNED/REJECTED, REVISE, WITHDRAW | 50.01 Rev3 p831-838 |
| Overlap set, equipment references (N21 `equipment_ids[]`), isolation points | 50.01 Rev3 p455, p463, p639 |
| Coordinator independence / four-eyes | 50.01 Rev3 p836-838; 59.04 p111 |

`SimopsReviewPolicy.SourceVersion = "50.01-Rev3:…:p175-177,455,463,639,831-838"`.

## What was delivered

### Domain and storage
- `SimopsReviewPolicy`:
  - There are 8 SIMOPS rights. Only the three `hse.simops.review.*` rights are decision rights.
  - The lifecycle is DRAFT → IN_REVIEW → APPROVED, RETURNED or REJECTED. REVISE goes from APPROVED or REJECTED back to a new DRAFT. WITHDRAW is final and works from any live state.
  - Submission is blocked until the coordinator, communication, common controls and one measure per overlapping permit are present (POL-DEFAULT-01: an incomplete draft can still be saved).
  - Independence rule. The decider must not be:
    - anyone who created, edited, submitted or revised the review (`decider_is_author`);
    - an author or team member of the subject permit or of any participant permit (`decider_in_work`).
- Tables `hse.SimopsReviews` (head) and `hse.SimopsReviewEvents` (append-only).
  - The SaveChanges guard enforces:
    - the vessel and permit cannot change;
    - each change raises the revision by exactly 1;
    - nothing is deleted;
    - events are never updated.
  - Database CHECK constraints:
    - decider ≠ submitter;
    - APPROVED requires the decision APPROVE;
    - a synthetic row can only be DRAFT or WITHDRAWN.
  - A filtered unique index `IX_SimopsReviews_LivePermit` allows one live review per permit. Migration `20261207152748_SimopsReviewRecord`.
- Gate semantics are unchanged:
  - The set of overlapping permits is frozen when the review is submitted (membership hash, now `simops.v2`).
  - The PTW `simops` check is OK only when an APPROVED review's frozen hash equals the live hash.
  - Any change makes the approval REVIEW_REQUIRED, which shows as stale.
  - UNKNOWN scope (no location, no period, or an unreadable source) never passes.
- The UAT3 single-step review columns on `WorkPermit` are kept as history only and no longer count toward the gate.

### Equipment references
- `PermitContent.EquipmentIds` holds up to 20 references to `technical.Assets` on the same vessel. `WorkPermitIsolation.AssetId` is optional, can only be set when the point is added, and cannot be changed afterwards.
- New overlap reasons `SAME_EQUIPMENT_REF` and `SAME_ISOLATION_ASSET` are listed first. They are a stronger reason to look, but an independent human review is still required. The system never decides that two jobs may run together.
- Choosing a reference requires `equipment.read`. Without it, the reference is shown without a name.
- **Location gap:** there is no structured vessel-space register, so the location stays free text and is compared after normalisation (`SAME_LOCATION` / `LOCATION_UNKNOWN`). A different spelling of the same place proves nothing about separation.

### API
`/api/v1/hse/simops-reviews`:

| Method and path | Operation |
|---|---|
| `POST` | create |
| `PUT {id}/draft` | update the draft |
| `POST {id}/submit` | submit (with content hash) |
| `POST {id}/review` | decide APPROVE / RETURN / REJECT (content hash, reason) |
| `POST {id}/revise` | revise |
| `POST {id}/withdraw` | withdraw |

- Every route runs through the serializable `RiskCommands.Run` path: idempotency receipt, CSRF, fresh-rights fence, audited SaveChanges and expected version. Each answers with the subject permit.
- Preparing a review needs the right plus vessel edit scope. Deciding needs only the decision right, and the decider must be independent.
- New refusal codes:
  - `simops_review_exists` (added to SecurityEventCodes)
  - `simops_changed`
  - `simops_scope_unknown`
  - `simops_no_overlap`
  - `separation_of_duties`
  - `required_fields_missing`
  - `linked_resource_unavailable`
  - `version_conflict`
- The old route `POST /hse/permits/{id}/simops-reviews` was removed.

### Rights and roles
- The 8 rights were added to `KnownPermissions`.
- The master and dpa-hseq role bundles get the 5 preparation rights. Decision rights are never bundled (`MembershipRoleBundles.IsDecisionAuthority`).
- In UAT `infra/uat/manage.py`, the authority regex now covers `.review.return`. The approval profiles (admin-onay, onay) receive the decision rights; ordinary profiles do not.

### UI
- In `ptw-approval`, the SIMOPS panel shows:
  - the overlap table, with an exact register match marked red;
  - the review record: state, current use, coordinator, communication, controls, a measure per permit, and the frozen participants;
  - the decision with its reason, the decider's roles and the time;
  - the independence message;
  - the record history (events) and earlier withdrawn reviews.
- The panel buttons are exactly the actions the server allows.
- The other permit screens show a compact summary of the review.
- The application form has an equipment register multi-select. The isolation ADD form has an optional equipment select.
- Copy is in TR and EN; the other 15 locales use the English copy. PTW help (en/tr) is updated.

### Contracts
- OpenAPI re-exported and `api.d.ts` regenerated.
- `endpoint-profiles.v1.json`: 1 entry replaced by 6.
- S1 scope counts are 553 / 538 / 563.
- The audit vocabulary and audit metadata projections are updated (the decision reason is withheld from audit projections).

### Seed
One FICTIONAL empty DRAFT review per synthetic permit, added only if missing, with `SyntheticUnverified` provenance. It is never submitted or decided.

## Verification (local, 07.12.2026)

| Check | Result |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 warnings, 0 errors |
| Domain tests | 2321/2321 passed |
| Persistence tests (non-Integration) | 292/292 passed |
| API tests (non-Integration, non-Performance) | 710/710 passed |
| `dotnet ef migrations has-pending-model-changes` | no changes |
| `py -m unittest scripts.test_s1_audit_contract scripts.test_uat_deploy` | 36 tests OK |
| `scripts/test_endpoint_profiles` | OK |
| `npx tsc -b` | exit 0 |
| `npm run -s lint` | exit 0 |
| vitest: PermitToWorkWorkspace, src/i18n, audit tests and related contract tests | 16 files, 744 passed |
| vitest: src/help | 5 files, 1034 passed |
| PG integration (`PermitSimopsApiTests`, seed) | DEFERRED to CI (no Docker) |

## Open decisions
1. Earlier UAT3 SIMOPS approvals no longer count. Affected permits need a new review record.
2. There is no structured location model (see the location gap above).
3. The source's `criterionResults` and `coordinatorAssignmentRef` are simplified to free text (coordinator, controls, measures).
4. Should the SIMOPS decider also have to differ from the permit approver? This is not enforced now.
5. Choosing equipment references needs `equipment.read`. PTW users without it cannot pick references.
