# IDEAS-RISK-20261205 — employee ideas, unsafe acts, periodic risk review and the U-01 partial routes

State: AUTHORED_LOCALLY_VALIDATED (unit, vitest, contract scripts); PostgreSQL API integration tests DEFERRED to CI. Not a release gate.
Branch: `feature/ideas-risk-20261205` (base 570c6d56). Source: PO UAT 05.12.2026 U-01 (v6 coverage matrix IDEA-01..07, RISK-01..07, INC-01..08).

## Delivered
- Employee ideas (`ideas` schema: Ideas, IdeaEvents, IdeaEvaluations; migration `20261205204404_IdeasRiskReviews`): draft with gaps, send with every field
  (POL-DEFAULT-01), evaluation by a person who neither wrote nor sent it with one 1-5 score per criterion of the approved company rule
  `IDEA_EVALUATION_METHOD`, accept/reject/defer, estimated and realised benefit in one unit (unmeasured is never zero), carried-out step,
  withdraw, anonymous sending only when the company rule allows it (name hidden from everyone else; separation of duties still enforced).
  Screens idea-inbox, idea-new (tablet layout), idea-evaluation, idea-benefit, idea-history; an accepted idea opens a recognition
  nomination draft (57.01 IMPROVEMENT) through `idea-recognition`.
- Unsafe act / unsafe condition: two new categories of the existing safety event (same blame-free and confidential channel, triage by a person);
  server-side register groups `?group=NEAR_MISS|INCIDENT|UNSAFE|OBSERVATION`; `unsafe-act` opens a new report with the UNSAFE_ACT preset.
- Periodic risk review (`hse.RiskPeriodicReviews`, append-only): due date from the approved company rule `RISK_REVIEW_INTERVAL` per work type;
  CONFIRM / REVISE by a person with `hse.risk.approve` who did not write the revision; no interval = "No interval" (unknown), never current.
- Fleet risk register, hazard x control matrix, action register across events (`GET /api/v1/safety-events/actions`).

## Sources
05.01 paragraph:318 (crew improvement suggestion is a controlled input); 57.01 paragraph:94 (IMPROVEMENT contribution); 50.01 Rev3 §5-6 (assessment approval);
61.01 Rev3 (actions, confidential channel); 54.01 paragraph:828 (review due days are a controlled parameter). The sources name no idea criteria,
scoring scale, anonymity rule or risk review interval: these are company rules, entered by one person and approved by another.

## Verification (see `.runtime/po-uat-20261205/ideas-risk.result.md` for exact commands)
Release build 0 errors; domain and non-database API tests pass; endpoint profile / S1 contract scripts pass; OpenAPI and api.d.ts regenerated;
vitest suites of the changed screens pass; PostgreSQL integration tests DEFERRED (CI).
