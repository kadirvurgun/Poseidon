# SCREENS-COMPLIANCE-1: compliance, code library and regulatory change screens

- Branch: `feature/screens-compliance-1` (base `integration/full-screens-20261203`)
- State: `AUTHORED_UNVERIFIED`. No build, typecheck, test or browser run was executed (user cadence 01.11.2026).
- Sources: 13.05 screens listed below; 60.03 regulatory read models; 14.02 shared trace fields; 08.01 source register and requirement matrix; `docs/reports/screen-inventory-20261203.md`.

## Delivered

The route of each screen is `/app/<screen>`. Every route takes an optional `?vessel=`.

| 13.05 | Screen | Sections |
| --- | --- | --- |
| 69 | `regulatory-library` | summary, requirements |
| 61 | `compliance-workspace` | vessel profile, summary, requirements |
| 100 | `regulatory-control` | summary, coverage, requirements |
| 123 | `unified-regulatory` | vessel profile, summary, coverage, requirements |
| 39 | `regulatory-coverage-matrix` | coverage |
| 31 | `requirement-master` | summary, requirements; records are written on `/app/requirements` |
| 101 | `regulatory-trace` | requirements with an open trace |
| 102 | `applicability` | vessel profile, summary, requirements; evaluations run in the compliance passport |
| 35 | `regulatory-source-governance` | sources; records are written on `/app/sources` |
| 104 | `ism-requirements` | ISM: summary, requirements |
| 106 | `ism-atomic` | ISM: coverage, requirements |
| 46 | `ism-complete-map` | ISM: summary, coverage |
| 108 | `solas-control` | SOLAS: summary, requirements |
| 109 | `solas-chapters` | SOLAS: coverage |
| 110 | `stcw-control` | STCW: summary, coverage, requirements |
| 117 | `mlc-control` | MLC: summary, coverage, requirements |
| 114 | `marpol-control` | MARPOL: summary, coverage, requirements |
| 47 | `regulatory-corpus` | sources, sources named in the work plan |
| 107 | `regulatory-schema` | 21 shared trace fields, owner and fill counts |
| 50 | `regulatory-change-register` | changes |
| 105 | `regulatory-versioning` | sources, then the timeline of one source (`?source=`) |
| 51 | `regulatory-impact` | records pinned to an older revision |
| 43 | `regulatory-change-radar` | future dates, unfinished qualifications, unused source revisions |

- One registry (`RegulatoryScreens`), one read and one React component serve all 23 screens. A code library is the same view filtered by the instrument that the requirement declares.
- Lifecycle, applicability, control and verification states come from their existing owners. `VERIFIED` repeats a current human verification on every linked control. Effectiveness stays unknown.
- Applicability is `APPLICABLE` or `NOT_APPLICABLE` only from a current qualified evaluation. Without a vessel or without permission there is no count at all, not a zero.
- Family and clause are read only from the declared wording. An unclear wording is shown as "clause not recognised" or "instrument not declared".
- `RegulatoryPlan` copies the topic rows of 08.01 (57 items, 18 sources) with their locators. The screens call them unverified candidates. There is no law text, interpretation or percentage.
- Empty registers show an honest empty state and a link to the register that owns the record.
- TR and EN guides for 23 screens; text in 17 languages. The other 15 languages are machine drafts.

## Endpoint

| Method and path | Operation | Profile | Policy | Extra permission |
| --- | --- | --- | --- | --- |
| `GET /api/v1/regulatory-screens/{screen}?vesselId=&sourceId=&family=&q=&offset=` | `GetRegulatoryScreen` | `NATIVE-READ-1` | `RegulatoryDraftRead` | vessel applicability and controls: the existing control, evidence, file and applicability read permissions; otherwise `WITHHELD` |

No migration, no new permission, no new dependency. The audit action is `RegulatoryScreenRead`.

## Not done

- `marpol-control`, `mlc-control` and `stcw-control` are requirement libraries. The operation logs that 14.02 lists for `marpol-control` (annex operation, tank, quantity, officer) belong to the environmental record screens and are not here. The 14.02 field list of `mlc-control` was not found by the source search and was not checked.
- There is no external regulatory feed, no source freshness policy and no stored law text. The screens say so.
- Change impact and preparation decisions have no record in the product. `regulatory-impact` lists review candidates only.
- The vessel views read one vessel. There is no fleet ratio.
- Limits: 2000 sources, requirements, rules and qualifications, 10000 control links, 25 rows on a page and 5 controls on a requirement. Above a read limit the page says that the counts are lower bounds. Above 5 controls the status is never `VERIFIED`.
- A requirement with several instruments in one text belongs to the first code that is named.
- Applicability rule builder, AI governance, ISM certification and the second compliance package (PSC, ISPS, ballast, cargo) are out of scope.

## Checks

| Check | State |
| --- | --- |
| `RegulatoryScreensTests` (domain) | DEFERRED |
| `RegulatoryScreenApiTests` (PostgreSQL, trait `SCREENS-COMPLIANCE-1`) | DEFERRED |
| `RegulatoryScreensWorkspace.test.tsx`, navigation, help and locale guards | DEFERRED |
| OpenAPI export, `api.d.ts`, S1 counts | DEFERRED to the bundle gate |
| Visual check (light, dark, narrow, RTL) | DEFERRED |
