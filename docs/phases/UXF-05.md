# UXF-05 — Entegrasyon profilleri (integration hub)

Status: AUTHORED_UNVERIFIED (locally validated subpackage of the UX feedback bundle 21.12.2026; not a canonical sprint or release gate).
Branch: `feature/uxf-05-integrations`. Source: user feedback 21.12.2026 ("Entegrasyonlar ekranı … profil tanımlanmalı gridde gözükmeli detaylar
güncelle yeni sil görüntüle olmalı gerçek entegrasyon yapılabilmeli diğer nozzle işleri burayı da etkiler"), `docs/tasks/ux-feedback-agent-preamble.md`.

## Delivered behaviour

- New tenant entity **IntegrationProfile** (`integration.Profiles`) and **IntegrationProfileDelivery** (`integration.ProfileDeliveries`), migration
  `20261221165331_IntegrationProfiles`. Fields: company, name, connection type (Webhook out, REST API, SFTP/CSV, E-mail, ERP), direction, address,
  authentication (None, Bearer, Basic, HMAC) with the NAME + version of an operator secret store entry (`Integration:Secrets`), never a value;
  events, schedule, optional connector catalog link, notes, status Taslak/Etkin/Pasif, last connection test (outcome, HTTP status, duration, closed error code, revision).
- API `/api/v1/integration/profiles` (list with search/filters/sort/paging, options, get, deliveries, create, update, status, delete, test).
  Permission: integration connector read/write (integration admin). CSRF + Idempotency-Key + expectedVersion on commands; attributed
  `SecurityAudit` for read/create/update/status/delete/test with closed result codes; all writes go through audited SaveChanges.
- Rules: drafts may be incomplete (POL-DEFAULT-01); enabling needs a complete profile and a successful test of the same revision; an enabled
  profile must be disabled (Pasifleştir) before edit/delete; synthetic seed rows can never be enabled (DB check constraint); pasted secrets in any
  text field are refused (422 `secret_material_not_allowed`) and never echoed.
- **Bağlantıyı test et**: real server-side outbound call (webhook: HMAC-signed `PROFILE_TEST` POST; REST/ERP: HTTPS GET). SSRF guard: https only,
  every resolved address checked at connect time; loopback, link-local and metadata are always refused, private ranges only when the operator sets
  `Integration:Profiles:AllowPrivateAddresses`; no redirects, no proxy, no cookies; 5 s connect / 10 s total. SFTP/E-mail: `test_not_supported`.
- **Outbound webhook delivery**: `IntegrationProfileDeliveryWorker` (system actor `system:integration-profile-delivery`) delivers
  `INTEGRATION_RUN_FINISHED` for enabled webhook profiles (signed envelope, unique per profile+event+source, backoff 1m/5m/30m/2h/6h, FAILED after 5).
  Other catalogued events (certificate expiring, work order completed, safety event, purchase order / invoice approved) are selectable but marked
  "henüz gönderilmiyor" until their producers exist.
- UI: `/app/integration-hub` now opens on the profile grid (New / View / Edit / Test / Pasifleştir / Etkinleştir / Delete) → record with tabs
  Genel, Bağlantı, Eşleştirme, Olaylar → form. Connector catalog, mappings and runs remain the advanced (four-eyes) tools, linked from the hub.
  TR + EN copy; other 15 catalogs carry the EN text.
- Seed: three FICTIONAL profiles per company (draft webhook to `*.invalid`, draft ERP inbound, disabled SFTP), `SyntheticUnverified`, no credentials.

## Verification (21.12.2026, local)

| Command | Result |
|---|---|
| `dotnet build backend/Poseidon.Api -c Release` | succeeded, 0 warnings |
| `dotnet test … Poseidon.Domain.Tests --filter-class …IntegrationProfilePolicyTests` | 14/14, exit 0 |
| `dotnet test … Poseidon.Api.Tests --filter-class …IntegrationProfileTransportTests` | 33/33, exit 0 |
| `dotnet test … Poseidon.Api.Tests --filter-class …EndpointProfileRegistryTests` | 4/4, exit 0 |
| `dotnet test … Poseidon.Persistence.Tests --filter-class …ApiSecurityAuditLiteralCodeTests` | 5/5, exit 0 |
| `… --filter-class …MigrationIdOrderingTests` / `AuditCapabilityCapacityTests` / `CommandReceiptScopeGuardTests` | 7/7, 6/6, 1/1, exit 0 |
| `py -m unittest scripts.test_s1_audit_contract` | OK |
| `py scripts/export_openapi.py`, `npm run generate:api` | exported, exit 0 |
| `npx vitest run src/product/IntegrationProfileWorkspace.test.tsx` | 7/7 |
| `npx vitest run src/i18n … App/menu/route/SettingsNav tests` | 13 files, 676/676 |
| `npx tsc -p tsconfig.json --noEmit` | exit 0 |

DEFERRED (Docker/PostgreSQL not started by policy): migration apply, seed idempotency, tenant isolation and API integration tests against real
PostgreSQL (`SecurityEventTests` etc. fail only with `DockerUnavailableException`). Full CI and independent QA are required before merge.

## Merge-careful items

Shared files: `PoseidonDbContext.cs`, `AuditMetadata.cs`, `SecurityEventCodes` (appended), `Startup.cs`, `DemoFixtureCommand.cs`, model snapshot,
`contracts/endpoint-profiles.v1.json`, `contracts/security/s1-current-scope.v1.json` (counts 656/618/653), `contracts/openapi.v1.json`,
`frontend/src/generated/api.d.ts`, `audit-command-vocabulary.json`, `App.tsx` (route before CommandDashboardWorkspace), 17 i18n catalogs.
Contract files and counts must be regenerated, not hand-merged, when other branches add endpoints.

## Nozzle parity overlap

NP-08 (ERP connector profiles, API keys, public read API) is not implemented on `feature/nozzle-parity-20261215`; it should build on this profile
(type ERP, optional connector catalog link) rather than a second profile model. NP-03 e-mail outbox and NP-07 push outbox can later produce
`CERTIFICATE_EXPIRING` etc.; NP-12/13 can produce purchase order / invoice approval events. No schema conflict with `ErpBoundaryArchitectureTests`.
