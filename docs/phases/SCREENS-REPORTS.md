# SCREENS-REPORTS: reports, management dashboard and metric catalog

- Branch: `feature/screens-reports` (base `integration/full-screens-20261203`)
- State: `AUTHORED_UNVERIFIED`. No build, typecheck, test or browser run was executed (user cadence 01.11.2026).
- Sources: 55.01 paragraph:263, 543-562, 652, 990, 997, 1184-1185; 13.05 screen 4; `docs/reports/screen-inventory-20261203.md`.

## Delivered

| Screen | Route | Source screen |
| --- | --- | --- |
| Management dashboard | `/app/executive-dashboard[?vessel=]` | 13.05 no. 4 `executive-dashboard` |
| Reports and report table | `/app/analytics-reports[/std-NN]` | 55.01 RPT 01 and RPT 04 |
| Metric catalog | `/app/metric-catalog` | 55.01 RPT 09 (read part) |

- Eight operational metrics in the 55.01 registry: open defects, open work orders, low spare stock, expired certificates,
  certificates due in 30 days, open safety events, overdue safety actions, open tug jobs. One reader serves the metric
  scalar, the dashboard and the reports.
- A vessel without a record in the module is `SOURCE_NOT_COLLECTED` (Unknown). A partial count is shown as "at least".
  There is no target, threshold, traffic light, ranking or person metric.
- Standard reports: STD-01 fleet inventory, STD-02 certificate dates, STD-05 open safety actions, with vessel and period
  filters, 50 rows per page, and CSV (10,000 rows, formula injection protection, separate permission).

## Endpoints

All `GET`, profile `NATIVE-READ-1`, policy `DirectoryRead`, no migration.

| Path | Operation | Extra permission |
| --- | --- | --- |
| `/api/v1/executive-dashboard` | `GetExecutiveDashboard` | read permissions of at least one operational metric |
| `/api/v1/reporting/standard-reports` | `ListStandardReports` | none |
| `/api/v1/reporting/standard-reports/{reportId}` | `RunStandardReport` | dataset read permissions |
| `/api/v1/reporting/standard-reports/{reportId}/export` | `ExportStandardReport` | dataset read permissions and `reporting.run.export` (new) |

## Not done

- STD-03, 04, 06, 07, 08, 09 and 10 are listed as "dataset not active".
- 55.01 designer, stored runs, schedules, XLSX/PDF, personal dashboards and dataset administration.
- STD-01 administrative state: no field exists in the vessel record, so the column is Unknown.

## Checks

| Check | State |
| --- | --- |
| `StandardReportsTests`, `MetricContractTests` (domain) | DEFERRED |
| `ExecutiveReportingApiTests`, `MetricScalarTests` (PostgreSQL) | DEFERRED |
| `AnalyticsWorkspaces.test.tsx`, navigation, help and locale guards | DEFERRED |
| OpenAPI export, `api.d.ts`, S1 counts | DEFERRED to the bundle gate |
| Visual check (light, dark, narrow, RTL) | DEFERRED |
