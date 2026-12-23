# HR-PARTIAL-SCREENS-20261207 — the last partial HR routes of the 241-route PO UAT coverage

Status: **locally validated subpackage, not accepted.** Branch `feature/hr-partial-screens-20261207` (from `integration/design-20261206` @1c8f1bfe).
No PR, merge or deployment. Canonical task/SP counts unchanged. Real-PostgreSQL tests are authored and DEFERRED to the bundle gate (CI).

Source locators: v6 coverage matrix (doc.txt U-01) route IDs; 53.01 paragraph:102 (`training.plan`, `training.record`, `training.verify`) and
paragraph:849; `docs/reports/route-coverage-20261205.md`; `frontend/src/product/route-aliases.ts`.

## Delivered behaviour

| Route | Before | Now |
| --- | --- | --- |
| `position-definitions` | ALIAS-PARTIAL → `/app/people-workspace/positions` | Own page `/app/position-definitions` (HrTalentWorkspace) |
| `training-plan` | ALIAS-PARTIAL → `/app/training-position-matrix/{v}` | Own page `/app/training-plan[?vessel=]` |
| `crew-qualification-review` | ALIAS-PARTIAL → `/app/crew-eligibility/{v}` | Own page `/app/crew-qualification-review` |
| `crew-hr-dashboard` | ALIAS-PARTIAL → `/app/crew-dashboard` | Own page `/app/crew-hr-dashboard` |
| `employment-history` | ALIAS-PARTIAL → `/app/people-workspace` | ALIAS-FULL: person card lists every employment with period and state, the employment card shows placements, contracts, transfers, exit plans and state history; `/app/employment-history/{person}` or `?person=` opens that person's card |
| `reward-and-incentive` | ALIAS-PARTIAL | unchanged (out of scope) |

241 routes: **OPENS 216 · ALIAS 25 (rename 4, U-11 5, PARTIAL 1, FULL 15) · MISSING 0.**

- **Position catalog** (`hr.PositionDefinitions`, append-only `hr.PositionDefinitionRevisions`, `hr.PositionLinks`): tenant-unique immutable
  code (`^[A-Z0-9][A-Z0-9_.-]{0,31}$`), title, department, rank/level, required certificate and competence references (free text, ≤32 each,
  distinct); Active/Retired; every edit and state change needs a reason and the current version and is kept as a revision. Existing vessel
  positions (`crew.CrewPositions`) refer to one active catalog entry or none through a separate link row; the crew position is not changed
  (extends, does not duplicate).
- **Training plan** (`hr.TrainingPlanItems`, append-only `hr.TrainingPlanEvents`): per person (optional vessel and matrix requirement) item with
  requirement code, title, due/planned date, provider; Planned → Scheduled (needs planned date + provider) → Completed (completion date not in
  the future) or Cancelled (reason). Verification is a separate statement by a second person (`training.verify`, human actor, separation of
  duties, DB CHECK verifier ≠ completer). The DTO always answers `fitnessForDuty: NotDecidedHere`. Timeliness NoDueDate/OnTrack/DueSoon
  (30 days)/Overdue/Closed. With `?vessel=` the server lists the vessel's matrix gaps (mandatory requirement without a current record or open
  plan item) that can be put on the plan; without the crew/competence read right or without a configured crew assignment rule the gap state is
  NotPermitted/NotConfigured, never "no gap". One open item per person + requirement (unique index → `hr_training_item_open`).
- **Qualification review** (`hr.QualificationReviews`, append-only `hr.QualificationDecisions`): open with person and subject; decisions
  Accepted/Rejected/NeedsInfo with reason; Accepted needs ≥1 evidence reference; the opener cannot decide; only a human actor decides
  (`hr.qualification.decide` is a human-actor permission); closed reviews are immutable. The page states that the system and AI never decide.
- **HR manager dashboard** (`GET /api/v1/hr/dashboard`, `hr.dashboard.read`): server projection, tenant-scoped. Metrics contracts expiring
  (60 days), leave pending, certificates expiring, certificates without expiry date, training overdue, completions not verified, open
  qualification reviews; company headcount (active employments) and vessel headcount (effective crew assignments). Each metric needs its own
  source read right; without it the state is `NotPermitted` and the value is null ("Veri yok"), never zero. Each metric links to its source screen.
- **Plumbing:** 10 new permissions in `KnownPermissions` (`hr.position.read/write`, `training.read/plan/record/verify`,
  `hr.qualification.read/write/decide`, `hr.dashboard.read`); `training.verify` and `hr.qualification.decide` are human-decision permissions.
  4 navigation destinations with server grants, TR/EN labels and lens keys (UAT capabilities derive from these automatically). 13 routes in
  `contracts/endpoint-profiles.v1.json`; 11 critical writes in `contracts/security/s1-current-scope.v1.json` (532/517/542) and the audit
  command vocabulary; OpenAPI and `api.d.ts` regenerated (13 paths, 24 schemas added; nothing else changed). All writes go through the audited
  HR command pipeline (antiforgery, Idempotency-Key, closed JSON, SERIALIZABLE, row-version CAS, receipt, audited SaveChanges).
- **Migration** `20261206212615_HrTalentScreens` (7 tables, indexes only; no change to existing tables).
- **Seed** `HrTalentFixtures` (opt-in `--demo-fixtures`): one FICTIONAL catalog position per tenant; with a person, one Planned training item and
  one Open review. No completion, verification, decision or evidence is seeded (docs/seed-data.md).
- **Frontend** `HrTalentWorkspace.tsx` + `hr-talent-api.ts` (closed decoders that refuse a verified-but-not-completed item, a fitness claim, gaps
  with a non-Value state, an accepted review without evidence and a count for a not-permitted metric), `HrTalent_tsx_copy` in all 17 locales
  (TR/EN authored, other locales EN text pending translation), 4 menu pairs, TR+EN user guides, menu sections, search destinations.

## Verification (07.12.2026, this worktree, repo-local SDK 10.0.403)

| Check | Result |
| --- | --- |
| `dotnet build Poseidon.slnx -c Release` | PASS, 0 warnings, 0 errors |
| `dotnet ef migrations add HrTalentScreens` | generated; model snapshot updated |
| `py scripts/export_openapi.py` (built Release API) | exported, 819 paths, 1665 schemas |
| Domain `HrTalentPolicyTests` | PASS 9/9 |
| Api `EndpointProfileRegistryTests`, `DecisionActorPolicyTests`, `WorkspaceMenuLabelTests`, `S1AuditedWriteArchitectureTests` (no database) | PASS 31/31 |
| `npx tsc -b --noEmit` | PASS |
| vitest: HrTalent, route-registry, help, i18n, navigation/chrome/sidebar/search/lens, RouteShell, RouteStates, ProductApp, Workspace, DirectoryWorkspace, CommandDashboard (29 files) | PASS 1847/1847 |
| `py -m unittest` s1_audit_contract, endpoint_profiles, critical_write_coverage, regression_inventory, i18n_untranslated, core_schema_inventory, source_contracts, project_status_consistency | PASS |

DEFERRED (not run, Docker/PostgreSQL in use by another session): `HrTalentApiTests` (4 integration tests on the actual host),
`DirectoryWorkspaceTests` S1 route count assertion (532/517/542), the demo fixture on real PostgreSQL, the full backend/frontend/browser
regression and independent QA. These are not PASS.

## Open product decisions (not decided here)

- Certificate and competence references on a catalog position are free text; linking them to an approved certificate/competence catalog needs a
  company/expert decision.
- The dashboard expiry window (60 days) and the training "due soon" window (30 days) are fixed defaults; whether they become company settings is open.
- Qualification review outcome does not feed crew eligibility automatically; any such coupling needs an explicit human-decision design.
- Non-TR/EN locales carry EN text for the new copy until translated.

## Next step

Bundle gate on CI: run the deferred integration tests, then independent QA before any PR into the integration branch.
