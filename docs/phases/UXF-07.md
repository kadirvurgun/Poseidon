# UXF-07 — Grid gaps: suppliers, lists and fields, companies, identity admin, users MFA

Status: AUTHORED_UNVERIFIED (locally validated subpackage of the UX feedback bundle 21.12.2026; not a canonical sprint or release gate).
Branch: `feature/uxf-07-grid-gaps`. Source: user feedback 21.12.2026 ("tüm ekranlarda grid detay işlem butonları istiyorum"),
`docs/analysis/uxf-grid-survey-20261221.md` ranks 1–8, `docs/tasks/ux-feedback-agent-preamble.md`.

## Delivered behaviour

- **Suppliers** (`/app/suppliers`, survey rank 1): the same per-entry grid as ports and permit work types. A row opens a read-only View; New and
  Edit open a form for one supplier in the side panel; Delete asks first; "Sürümler ve onay" opens the list versions in their own panel. Every
  change is still a draft list version that another person approves. No EN name column was added (UXF-08 owns bilingual names).
- **Code lists and added fields** (`/app/system-lookups`, `/app/dynamic-fields`, ranks 2–3): "Pasife al" / "Etkinleştir" on the row save one
  new draft revision with every value (or every added field of the form) inactive / active, after a confirmation that says another authorised
  person publishes it. Disabled with a reason while a draft is open, when the list was never published, offline, or for someone else's draft.
  A passive list shows "Pasif". "Yeni alan" on dynamic fields opens the form draft with one empty field (a form chooser when there is more
  than one record type). Backend: `TenantDefinitionPolicy.Deactivated` / `Missing(kind, content, publishedBefore)` — a list published before
  may be published passive (values kept, none active); a never published list still needs an active value; while an active field of a
  published form uses the list, the passive draft lists `field:<FORM>.<key>` as missing (shown as "… alanı bu listeyi kullanıyor").
- **Companies** (`/app/companies`, rank 4): "Yeni" (directory manager, `session.canCreate`) opens the company form on `/app/companies/new`;
  `POST /api/v1/companies` (existing audited CompanyCreate) creates a draft company, which opens next.
- **Identity admin** (`/app/identity-admin`, rank 5): opens on the groups grid (New / View / Edit / Retire); the users note moved to `?tab=users`.
- **Users MFA** (`/app/users-mfa`, rank 7): grid of the active users (all pages, at most 2000) with sign-in method, second factor
  (app / e-mail code / both / not set up / managed by the provider), account state (active / disabled / locked) and last sign-in; select filter
  on the factor, View panel with a link to the user's record (reset and unlock stay there). New read endpoint
  `GET /api/v1/identity/accounts/sign-in-security` (`ListIdentityAccountSignInSecurity`, NATIVE-READ-1): identity.account.read or .manage
  with tenant-wide scope, tenant query filter, attributed `IdentityAdministration` audit (Success / permission_denied), no e-mail or secret.
  A member without a local credential is "Sağlayıcıda yönetilir", never "off" (UNKNOWN is not converted). Registered in
  `contracts/endpoint-profiles.v1.json` and `contracts/openapi.v1.json` (reads are not in the S1 write scope). `frontend/src/generated/api.d.ts`
  was not regenerated (the client decodes the closed shape itself).
- Copy: new sections `TenantDefinitionsGrid_copy`, `CompaniesWorkspaceNew_copy`, `UsersMfaGrid_copy` (TR primary; the other 15 catalogs carry EN).

Not done (deferred, with reason): **custom role retire** (rank 6) needs a new audited membership command (receipt action check constraint
migration, audit vocabulary, S1 scope, OpenAPI); **notification escalation rules** (rank 8) have no stored entity yet (new model, migration,
seed, endpoints).

## Verification (21.12.2026, local)

See the final section of the delivery report for exact commands and exit codes. PostgreSQL/Docker integration tests (including the new
assertions in `IdentityCriticalWriteApiTests`) are DEFERRED; nothing here is PASS or accepted.
