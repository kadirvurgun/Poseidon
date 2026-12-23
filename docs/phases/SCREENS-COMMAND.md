# SCREENS-COMMAND: command screens and role dashboards

- Branch: `feature/screens-command` (base `integration/full-screens-20261203`)
- State: `AUTHORED_UNVERIFIED`. No build, typecheck, test or browser run was executed (user cadence 01.11.2026).
- Sources: 13.05 screens 5-14, 68 and 126; 61.03 sections 14-27; `docs/reports/screen-inventory-20261203.md`.

## Delivered

| Screen | Route | Vessel |
| --- | --- | --- |
| `command-center` | `/app/command-center[?vessel=]` | optional |
| `production-home` | `/app/production-home?vessel=` | required |
| `command-bridge` (read-only, PARTIAL) | `/app/command-bridge?vessel=` | required |
| `fleet-dashboard` | `/app/fleet-dashboard[?vessel=]` | optional |
| `vessel-dashboard` | `/app/vessel-dashboard?vessel=` | required |
| `master-dashboard` | `/app/master-dashboard?vessel=` | required |
| `dpa-dashboard` | `/app/dpa-dashboard[?vessel=]` | optional |
| `chief-engineer-dashboard` | `/app/chief-engineer-dashboard?vessel=` | required |
| `chief-officer-dashboard` | `/app/chief-officer-dashboard?vessel=` | required |
| `crew-dashboard` | `/app/crew-dashboard` | own records |
| `auditor-dashboard` | `/app/auditor-dashboard[?vessel=]` | optional |
| `admin-dashboard` | `/app/admin-dashboard` | tenant |

- One registry (`CommandDashboards`) and one read serve all screens. Each role has its own work lists and links.
- The server leaves out a list that the caller may not read. A screen opens only when one of its main lists is readable.
- A source without a record is `NOT_COLLECTED`. A source that the product does not have is `NOT_CONFIGURED`. Neither has a count.
- No readiness, safety or fitness verdict, no total score and no person ranking. A recorded release has a neutral colour.
- The work queue is ordered by due date, then by age. Severity is shown but does not change the order.
- TR and EN guides for 12 screens; text in 17 languages. The other 15 languages are machine drafts.

## Endpoint

| Method and path | Operation | Profile | Policy | Extra permission |
| --- | --- | --- | --- | --- |
| `GET /api/v1/command-dashboards/{screen}?vesselId=` | `GetCommandDashboard` | `NATIVE-READ-1` | `DirectoryRead` | read permission of at least one main list of the screen |

No migration, no new permission, no new dependency. The audit action is `CommandDashboardRead`.

## Not done

- `cyber-readiness-dashboard`: the product has no cyber assessment record, so the screen is not offered.
- `command-bridge` has no message, support request or approval. These sources do not exist: coordination case, shore
  support, DPA receipt, vessel position.
- Voyage and handover have no record source. Crew duty and training cannot be shown, because an account is not linked to a
  crew person. These sections say "not configured".
- `crew-dashboard` lists effective documents without the caller's acknowledgement. A distribution list does not exist, so
  the screen cannot say which documents are mandatory for the person.

## Checks

| Check | State |
| --- | --- |
| `CommandDashboardsTests` (domain) | DEFERRED |
| `CommandDashboardApiTests` (PostgreSQL, trait `SCREENS-COMMAND`) | DEFERRED |
| `CommandDashboardWorkspace.test.tsx`, navigation, help and locale guards | DEFERRED |
| OpenAPI export, `api.d.ts`, S1 counts | DEFERRED to the bundle gate |
| Visual check (light, dark, narrow, RTL) | DEFERRED |

## Independent QA follow-up (2026-12-04, `5f1b4864`: ACCEPT-WITH-NOTES)

- Fixed: a tug now sees assignments and readiness decisions for jobs owned by another visible vessel; vessels without any record make the open-task total a lower bound.
