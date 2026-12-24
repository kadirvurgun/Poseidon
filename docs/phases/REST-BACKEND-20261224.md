# REST-BACKEND-20261224 — Company escalation rules for every notice kind; master authorization to sign rest records (NP-04)

Branch `feature/rest-backend-20261224` (from `origin/main` 33ac042f). Locally validated subpackage; not accepted, no PR.

## 1. Notification escalation for the remaining notice kinds (UXF-10 / FINAL-CLEANUP follow-up)
Source: FINAL-CLEANUP-20261223 open item ("certificate/drill/training/MoC rules are definitions only"), UXF-10 escalation rule screen.
- `DueNoticeEngine.CompanyRulesAsync` (end of every tenant check, same run budget) reads in-force, non-synthetic `NotificationEscalationRule` rows of the
  due-notice families (`VESSEL_CERTIFICATE`, `CREW_CERTIFICATE`, `DRILL`, `TRAINING_PLAN_ITEM`, `TEMPORARY_MOC`, `ANY`).
  Decision `NotificationEscalationRulePolicy.DecideDue`: only for reminders whose own approved rule has **no** escalation role (that route wins); an opened
  reminder escalates only at OVERDUE/REVIEW; shortest wait, then name, then id. Severity: mandatory or overdue → CRITICAL, otherwise WARNING.
- Once per occurrence: emission level `RULE` with key `ESC:<subject>:RULE` (unique per tenant); SERIALIZABLE re-check of the reminder rule and the
  escalation rule (same revision); write conflicts are classified only through `PostgresFailure`.
- Recipients: only people the rule names (role reference or membership) **and** who may read that record in that vessel scope and module
  (`DueNoticeReader.MayRead`). Nobody → visible `NO_RECIPIENT` (delivery grid shows "company rule found no target that may read the record"); it becomes
  `RAISED` once a target may read it. The dispatcher re-checks rule, target and read right before every delivery (`RuleEnded`, `NoAccess`).
- Storage: `DueNoticeEmission.EscalationRuleId` + check `Level='RULE' ⇔ EscalationRuleId`; EF guard allows only NO_RECIPIENT → RAISED (or a rule change
  while nobody is reached). Audit: Level/Role/State before/after, no rule id, no person. Migration `20261224061411_RestBackendDueRuleEscalation`
  (Down refuses while RULE rows exist). Inactive and foreign-tenant rules are never read.
- UI: the "definition only" note is gone from the rule page (17 languages); delivery grid labels RULE rows; help TR/EN.

## 2. NP-04 — master authorization to sign monthly rest records
Source: MLC 2006 Standard A2.3 paragraph 12 ("the master, or a person authorized by the master"); `py scripts/query_sources.py` returns no local passage
(see NP-04.md, follow-up 23.12.2026), so the external text is the basis.
- The currently appointed Master of the vessel (server-provisioned SafeManningDecision Master appointment) authorizes a named person **on board** (crew
  assignment on the vessel covering the whole window) with a reason and a window (≤ 184 days, not in the past). Human actor, `crew.work_rest.verify`,
  exactly one approved HR link. Never the master themself: domain rule, check constraint and trigger (`self_authorization`, also any person linked to the
  grantor's account). A second person is not required.
- A delegate signs MASTER only while: authorization not revoked, inside its window, delegate's assignment still covers today, and the granting master still
  holds the same Master appointment (`StillValidDuty`). Never the own record and never the granting master's own record. The signature stores the delegate
  (ActorId/SignerPersonId), `DelegationId` and the granting appointment (AuthorityId/RoleId/Hash copied from the grant). The DB trigger checks delegate,
  window, revocation time, grantor ≠ signer, grantor ≠ record subject and the exact appointment columns.
- Revocation: by any person with a current Master appointment for the vessel (not the delegate), once, with the expected version; the grant itself is
  immutable and never deleted (EF guard + trigger). Signatures given before stay valid; month view/PDF/CSV say "authorization no longer current;
  signature remains valid".
- Export: PDF/CSV "on behalf of the master: <position code>" — no further person data. Audit: State before/after and the appointment id; delegate,
  window and reason withheld. Reason shown only to masters, the grantor and the delegate.
- Endpoints: `GET/POST /api/v1/vessels/{vessel}/crew/work-rest/authorizations`, `POST …/authorizations/{id}/revoke` (`CrewRestAuthorizationGrant`,
  `CrewRestAuthorizationRevoke`, critical writes, HUMAN_REVIEW_WORKFLOW); S1 scope 790/743/778, endpoint profiles, audit vocabulary, OpenAPI (1189 paths).
- UI: "Grant authorization" (Yetki ver) and the list under the month for the master; "Sign on behalf of the master" (Kaptan adına imzala) for the delegate;
  17 languages; help TR/EN (watchkeeping).
- Migration `20261224065334_RestBackendMasterSigningAuthorization`; Down refuses while authorizations exist.
- Seed: none on purpose. An authorization is a master's decision; seeding one would fabricate a signed safety act (AGENTS.md).

## Verification (local, real PostgreSQL via Testcontainers, Docker 28.3.2; not restarted)
- Domain `REST-BACKEND-20261224` + `FINAL-CLEANUP-20261223` traits: 27/27 PASS.
- API `REST-BACKEND-20261224` trait (8 tests: 5 notice families, unreadable person target, foreign/inactive rules, master authorization journey): 8/8 PASS.
- Earlier run of NP-03 + FINAL-CLEANUP API traits with this change: all existing tests PASS.
- Regression: `Monthly_rest_record…` + S1 scope tests (4): 7/7 PASS; CommandReceiptScopeGuard, EndpointProfileRegistry, EndpointProfileSourceReview,
  SerializableTransactionGuard: 10/10 PASS; `MigrationRollbackTests` 9/9 PASS; `ef has-pending-model-changes`: none.
- Python: critical_write_coverage, endpoint_profiles, s1_audit_contract 46/46 PASS.
- Frontend: `tsc -b` 0, eslint (changed files) 0, vitest CrewRestMonth 8/8, NotificationEscalationRules + DueNotices + i18n 105/105.
- Full suites: DEFERRED to CI.

## Independent QA (separate reviewer agent, read-only, safety focus)
Verdict **PASS** with two medium findings, both fixed before the push:
1. Authorization outliving the delegate's time on board → the window must lie inside the assignment (±1 day) and signing requires the assignment to cover today.
2. Delegate endorsing the granting master's own record → refused in the app (`separation_of_duties`) and in the trigger; test added.
Low, documented not fixed: `SignedAt` is the application clock (a direct DB writer could backdate it; the API path cannot); a sign ordered just before a
revocation may carry a SignedAt a few ms after RevokedAt; the grantor's appointment is checked by the application only (appointments are provisioned
outside the database); due-rule recipient loop is people × rules per record (performance, not safety).

## CI
- Run 51539629908 (`0f87dc4f`): all API integration parts, frontend-and-browser and windows-automation green; persistence-and-security red: unit gate
  966 cases, 1 failure `SecondPersonGuardTests.Every_raw_account_comparison_in_a_release_or_go_feed_file_is_listed_with_its_reason`
  (SecondPersonGuardTests.cs:200): two new display/visibility comparisons in `CrewRestRecordEndpoints.cs` (`GrantedByYou`, reason visibility) were not on
  the allow-list. Fix: allow-list entry 3 → 5 with its reason; reproduced and passing locally (`SecondPersonGuardTests` 5/5).

## Open items
- Assignment status (configurable presence policy) is not used for the delegate check; dates only, like the exception flow.
- CI: see the push report.
