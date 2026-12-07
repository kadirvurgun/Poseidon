# REWARD-INCENTIVE-20261207 — Ödül, takdir ve teşvik (57.01 Rev3) on its own page

Status: **locally validated subpackage, not accepted.** Branch `feature/reward-incentive-20261207` (from `integration/design-20261206` @7996ecee,
integration branch merged in before push). No PR, merge or deployment. Canonical task/SP counts unchanged. Real-PostgreSQL tests are authored
and DEFERRED to the bundle gate (CI).

Source locators: 57.01 Rev3 "Ödül, Takdir ve Teşvik" (RW-01..RW-33, RW-S08); v6 coverage matrix (doc.txt U-01) route `reward-and-incentive`;
`docs/reports/route-coverage-20261205.md`; `frontend/src/product/route-aliases.ts`.

## Delivered behaviour

| Route | Before | Now |
| --- | --- | --- |
| `reward-and-incentive` | ALIAS-PARTIAL → `/app/recognition-review` | Own page `/app/reward-and-incentive?tab=programs\|catalog\|reviews\|ledger\|awards\|appeals[&id=]` (RewardWorkspace) |

241 routes: **OPENS 217 · ALIAS 24 (rename 4, U-11 5, PARTIAL 0, FULL 15) · MISSING 0.** No ALIAS-PARTIAL route remains.

The page extends the existing recognition module (programs and nominations stay on `/app/recognition-review`); it does not duplicate it.

- **Rubrics and catalog** (`reward.RewardDefinitions`, revisioned): rubric = 1–20 criteria (unique ID, label, description, min/max score,
  weight, required evidence type), weights add up to exactly 1. A forbidden-term check (word-prefix match, TR/EN) refuses zero-accident,
  LTIF/TRIR, report-count, "fewest reports", health, disciplinary and employment criteria (`RewardPolicy`). Catalog item = NON_MONETARY or
  MONETARY, unit value, currency, stock UNLIMITED/FINITE, policy reference. Draft → In review → Published → Retired; the publisher is never an
  author (DB CHECK); one working revision at a time (filtered unique index). MONETARY items can be drafted but never published in this release.
- **Program reward settings** (`reward.RewardProgramSettings`): mode RECOGNITION_ONLY / POINTS / CONTROLLED_AWARD, pinned published rubric,
  privacy (PRIVATE / TEAM_AGGREGATE / CONSENTED_INTERNAL), max points per decision, appeal window, budget reference/amount/currency. Editable only
  while the program is a draft or returned. A points or award program cannot be submitted or approved without a published rubric and with
  free-text criteria (`missing: rubric`, `rw_criteria_from_rubric`). In a reward mode a nomination is decided only through a reward review
  (recognition APPROVE/REJECT returns 422 `reward_review_required`).
- **Independent review** (`reward.RewardReviews`): open → assign (reviewer is not nominee, nominator or a second account of either — person
  identity through approved `HrPersonAccounts`) or BLOCKED (never auto-approved); evidence verification is a separate step; possible
  duplicate (same program, nominee, contribution, day) needs a human "not a duplicate" decision; decision with per-criterion score + evidence
  reference, conflict-of-interest declaration and reason. Approval needs verified evidence and every score; a total above the program
  limit is refused (`rw_score_out_of_range`), never capped. A decided review is immutable except for being superseded.
- **Points ledger** (`reward.RewardLedgerEntries`, append-only): one CREDIT per approved review in a POINTS program; REVERSAL linked to its
  credit, never above the remaining credit, never recorded by the recipient (DB CHECK). Employees see their own balance only; no ranking.
- **Controlled awards** (`reward.RewardAwards`, `RewardBudgets`, `RewardStocks`): request from an approved review with a published catalog
  item → reserve (budget and finite stock held; reserved + committed ≤ amount, DB CHECK) → approve by a budget owner who is neither the
  recipient nor the reserver → internal handover confirmed with a proof reference (non-monetary only) → returned / cancelled. A return keeps
  the committed budget: financial refund is not handled here. External dispatch is `DISABLED_NOT_REGISTERED`.
- **Appeals** (`reward.RewardAppeals`): the recipient files within the appeal window (late needs a reason); one open appeal per review;
  assigned to and decided by someone who took no part in the first decision (and no second account of them); UPHELD / OVERTURNED / REASSESS;
  overturn and reassess reverse the remaining points. Nothing negative is recorded about anyone.
- **Events** (`reward.RewardEvents`, append-only) for every transition; history shown on each record.
- **Plumbing:** `GET /api/v1/reward-incentive` (one tenant-scoped projection, max 200 rows per list, `truncated` flag) + 14 writes through
  `RiskCommands.Run` (antiforgery, Idempotency-Key, closed JSON, SERIALIZABLE, row-version CAS via body `expectedVersion`, receipt, audited
  SaveChanges, fresh-rights fence). 7 new permissions; navigation destination with server grant, TR/EN menu label, lens and search keys.
  15 entries in `contracts/endpoint-profiles.v1.json`; 14 critical writes in `contracts/security/s1-current-scope.v1.json` (546/531/556)
  and the audit command vocabulary; OpenAPI and `api.d.ts` regenerated (15 paths, 29 schemas added; nothing else changed).
- **Migration** `20261207064500_RewardIncentive` (schema `reward`, 9 tables, 14 indexes; no change to existing tables).
- **Seed** `RewardFixtures` (opt-in `--demo-fixtures`): per tenant one FICTIONAL rubric draft `FIC-RUBRIC-STARTER` and one FICTIONAL catalog
  draft `FIC-CATALOG-CERTIFICATE`. No publication, review, decision, verified evidence, ledger entry, award or appeal is seeded.
- **Frontend** `RewardWorkspace.tsx` + `reward-api.ts` (closed decoders that refuse a ranking, an AI suggestion, an approval without verified
  evidence, a wrongly signed ledger entry and a delivered award without proof), `reward.css`, `Reward_tsx_copy` in all 17 locales (TR/EN
  authored, other locales EN text pending translation), menu pair `m_7a1e000000000005`, TR+EN user guides (roles from the manual generator's
  role list), menu section `safety-change`. UNKNOWN score is a grey "Unknown" badge, never zero or green. Loading, empty, denied, read
  failure, offline (commands disabled, nothing queued), stale, conflict, refused and unknown-outcome (retry with the same key) states.

## Explicitly not delivered (disabled and listed on the page)

| Feature | Why |
| --- | --- |
| AI assist (RW AI suggestion) | No approved model/evaluation; the DTO answers `DISABLED_RELEASE_PENDING`, the decoder refuses anything else. |
| External dispatch and reconciliation | No fulfillment adapter or provider contract; `DISABLED_NOT_REGISTERED`. |
| Monetary publication and fulfillment | Needs a verified company payroll/tax policy; MONETARY stays draft-only. |
| Team nominations / SPLIT_FIXED | Recognition nominations are single-nominee today; out of proportion for this package. |
| Ledger ADJUST | Only CREDIT/REVERSAL; an adjustment needs a separate dual-control design. |
| Consent and internal announcements | CONSENTED_INTERNAL privacy is stored, but no consent capture or announcement channel exists. |
| Report export (RW-S08) | Reporting/export pipeline not part of this package. |
| Per-resource cursor lists and history endpoints | One projection capped at 200 rows per list with `truncated`. |
| If-Match / 412 | Concurrency uses body `expectedVersion` (409 `version_conflict`) like the recognition module. |

Mapping notes: program OPEN/ARCHIVED of 57.01 map to recognition PUBLISHED/CLOSED; REASSESS needs a new nomination (the old review stays
decided and its points are reversed).

## Verification (07.12.2026, this worktree, repo-local SDK 10.0.403)

| Check | Result |
| --- | --- |
| `dotnet build Poseidon.slnx -c Release` (after merging `origin/integration/design-20261206` @452ac7cd) | PASS, 0 warnings, 0 errors |
| `dotnet ef migrations add RewardIncentive` | generated; only the 9 new tables, 14 indexes and schema `reward`; snapshot updated |
| `py scripts/export_openapi.py` (built Release API) | exported, 834 paths (+15), 1694 schemas (+29); no existing path changed |
| Domain `RewardPolicyTests` | PASS 23/23 |
| API non-DB: `RewardAccessTests`, `WorkspaceMenuLabelTests`, `EndpointProfileRegistryTests`, `DecisionActorPolicyTests`, `FollowUpAccessTests`, `S1AuditedWriteArchitectureTests`, `ErpBoundaryArchitectureTests` | PASS (after the frontend label: 3/3 for the menu label + reward access re-run; 34/35 before it, the one failure was that label) |
| API real PostgreSQL: `RewardApiTests` (RW-01, RW-09, RW-28, RW-29, RW-30, RW-32, RW-33), `S1ScopeCoverageTests` 546/531/556, `RewardFixtures` | DEFERRED (no Docker in this session; CI bundle gate) |
| `npx tsc --noEmit -p .` | PASS, exit 0 |
| `npm run -s lint` (max-warnings 0) | PASS, exit 0, no findings |
| vitest `RewardWorkspace.test.tsx` + `route-registry.test.ts` + `src/theme` + `src/help` + `src/i18n` + `EnterpriseSidebarNavRouting.test.tsx` | 22 files, 1477 tests: 1470 PASS, 7 timed out at 5 s under machine load (HelpCenterWorkspace, HelpPanel, i18n messages); those 3 files re-run alone with `--testTimeout=60000`: PASS 43/43 |
| `node --experimental-strip-types --test tests/Poseidon.Browser.Tests/manual/manual.test.ts` | PASS 14/14 (after the merge) |

Not run: Playwright/browser journeys and the full backend/frontend regression (bundle gate).
