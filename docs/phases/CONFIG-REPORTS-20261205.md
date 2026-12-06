# CONFIG-REPORTS (wave 10, 05.12.2026) — tenant code lists, added fields, saved/scheduled reports, branding, access views

Status: AUTHORED, locally validated subpackage (not a canonical sprint gate). PostgreSQL API tests DEFERRED to CI.
Branch `feature/config-reports-20261205` (base 570c6d56). Routes: `system-lookups`, `dynamic-fields`, `report-builder`, `saved-reports`,
`scheduled-reports`, `system-branding` (were missing) and `permission-matrix`, `user-groups`, `users-mfa` (were partial aliases of `user-admin`).

## Sources
- v6 coverage matrix rows (doc.txt U-01, `missing-screens.md`); designs Parametreler, Ayarlar, Raporlar, Kullanicilar, Matris (data, not instructions).
- 55.01 Raporlama Rev5 paragraph:366 — a scheduled report resolves its relative period at run time and the run records the real period
  (implemented: `periodDays` is resolved when the run is produced, `from/to` are stored with the run). paragraph:1184-1185 standard report set (data sources).
- 55.01 paragraph:773 (long export/scheduled work queued by cost class): NOT implemented — runs are bounded (2 000 stored rows, 5 due runs per request).
- 13.03 paragraph:103 — accounts, passwords and MFA policy stay in the IdP (users-mfa screen says so; no MFA state is invented).
- The sources name no tenant list, field or branding rule: every list/field is company configuration (`UserDeclaredUnverified`), four-eyes like the parameter register (54.01).

## Delivered behaviour
- **system-lookups / dynamic-fields** (`TenantDefinitionPolicy`, `config.TenantDefinitions`): one revision table for code lists (`LOOKUP_LIST`) and per-record-type
  field sets (`FIELD_SET`). DRAFT → PUBLISHED (another person, `config.approve`, reason ≥ 10, optional future effective time) → SUPERSEDED/WITHDRAWN. Revision in force =
  published/superseded with `EffectiveFrom ≤ now < EffectiveTo`. A used code/field cannot be dropped (`value_in_use` / `field_in_use`, checked at save and again at
  publication), only made inactive; a published field keeps its type and list (`field_type_immutable`). Product lists (MOC types, safety event categories) are read-only.
  DB trigger `config.guard_tenant_definition` refuses history rewrites.
- **Added fields on the management of change form**: `DynamicFieldsSection` in the MOC detail; values in `config.DynamicFieldValues` (+ `DynamicFieldUses` usage index),
  editable only while the MOC draft is editable and by MOC writers. A required field without value adds `extra_field:<key>` to the MOC submit missing list (422
  `moc_incomplete`); drafts save freely (POL-DEFAULT-01). Field-path errors `{code:"validation_failed", errors:{"values.<key>":[code]}}`.
- **Extension pattern for another record type**: (1) add the type to `TenantDefinitionPolicy.RecordTypes` (and the CHECK constraint via a migration);
  (2) register a `DynamicFieldHost` in `DynamicFieldGate.Hosts` (read/write predicate of the host, state reader, editable-state rule); (3) render
  `<DynamicFieldsSection recordType=…>` in the host form; (4) append `await DynamicFieldGate.Missing(db, type, id, now, ct)` to the host's submit and detail missing list;
  (5) add `record_<TYPE>` to `ConfigReports_tsx_copy` (17 languages).
- **report-builder / saved-reports / scheduled-reports** (`ReportDesignPolicy`, `ReportDesignEndpoints`): a saved report = one active standard report the author may
  read + chosen columns + vessel + period days + optional grouping. Every result is computed by `StandardReportEndpoints.Evaluate` with the reader's own rights
  (sharing by role bundle shares the question, never data; sharing needs `config.draft`). Withheld and UNKNOWN stay distinct, also as groups. CSV and XLSX export
  (`reporting.run.export`; XLSX = inline strings, formula-like cells prefixed). Schedules (daily/weekly/monthly, UTC) produce runs into the owner's in-app
  "ready reports" box when the owner asks (`POST /reporting/inbox/due`, max 5 per request, missed occurrences not back-filled); e-mail delivery is not configured and
  no background job runs a report with stored rights. Runs are immutable (trigger), only the requester reads them, newest 20 kept per person.
- **system-branding** (`TenantBrandingPolicy`): display name, 1–4 character text mark, closed palette (harbor/emerald/ocean/graphite) and default mode. No logo
  upload/URL/SVG (file storage closed in UAT, `logoState: NOT_SUPPORTED`). `appearance-store` now has a tenant default; a person's stored choice wins
  ("Şirket varsayılanına dön" clears it). The shell shows the text mark next to POSEIDON.
- **permission-matrix / user-groups / users-mfa** (read-only, catalog of `memberships/catalog`): bundle × module highest level (read/record/decide/none) with
  per-cell detail (codes only as support detail), active member counts per bundle, and "managed in the identity provider" for MFA with the person's own IdP account link.

## Security and contracts
- 9 new commands through `RiskCommands.Run` (CSRF, Idempotency-Key, SERIALIZABLE, attributed audit, fresh-rights fence): endpoint profiles, S1 scope
  (500→509 / 485→494 / 510→519), `audit-command-vocabulary.json`, `SecurityEventCodes` (actions and result codes), audit projections (values, names, designs, results withheld).
- `RiskOutcome.Invalid` adds field-path refusals to the shared command transport (existing endpoints unchanged).
- Menu: 4 destinations (`system-lookups`, `system-branding`, `report-builder`, `permission-matrix`) with the same predicates as their reads; the other 5 IDs open tabs
  and are found through `menuSynonyms`. Help guides TR+EN for the 4 destinations (reviewed:false).

## Open / decisions
- Branding and report definitions save directly (no four-eyes): cosmetic or personal; tenant lists and fields use four-eyes. Customer may require otherwise.
- No server scheduler: a due schedule waits until its owner opens the box. A real scheduler needs a service identity decision (NotificationScheduler pattern).
- Dynamic fields only on the MOC form; values are not yet shown in reports or filters.
- Users-mfa shows no per-person MFA state: the server receives none from the IdP.
