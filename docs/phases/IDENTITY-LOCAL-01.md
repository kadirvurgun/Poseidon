# IDENTITY-LOCAL-01 — Yerleşik kimlik yönetimi (Keycloak kaldırıldı)

State: **AUTHORED; CI on 9138dca1: every .NET suite green (API gate both parts, Persistence unit + PostgreSQL); two script checks fixed in the next commit (see CI 13–14.12.2026); independent QA pending**
(locally validated bundle, not a sprint or release gate; canonical count unchanged 114/121, 932/970 SP).
Branch `feature/local-identity-20261209`. Task contract: [docs/tasks/IDENTITY-LOCAL-01.md](../tasks/IDENTITY-LOCAL-01.md).
User decision 09.12.2026: no Keycloak (cost, complexity); POSEIDON is its own identity provider. Multi-tenancy is an installation
setting (SaaS = MultiTenant, on-prem = SingleTenant).

## Delivered behavior
- **Core (WP-A):** 17 `identity.*` tables in one migration (`20261209204122_LocalIdentity`): credentials (Identity v3 hashes),
  password history, recovery codes, hashed single-use tokens, server sessions, impersonations, identity providers, external links,
  identity policy revisions, profiles (language, time zone, avatar, position/title/company), job titles, user groups and their
  member/role/permission links, mail outbox, platform setting. Storage guards (no credential delete, hash format, append-only history,
  final tokens/sessions/impersonations, policy decided by another person, no decision authority through groups, payload erased).
  Closed audit projections withhold hashes, secrets, logins, e-mails, endpoints, avatars and mail payloads.
- **Sign-in (WP-B):** password sign-in with neutral 401 and exponential lockout; NIST 800-63B policy (length, block list, personal
  words, history, optional composition, expiry); MFA by authenticator app (RFC 6238, replay guard), e-mail code and recovery codes,
  MFA modes Off / Optional / Required / RequiredForAdmins with enrolment during sign-in; forgot / reset (neutral, revokes all sessions),
  e-mail verification; server-side session rows checked on every request, own and admin session revoke; invitation accepted by setting
  a password (issuer `urn:poseidon:local`); login-as with permission, reason code, time box, read-only gate, banner and audit, off by
  default and never for privileged targets; identity mail dispatcher (TR/EN, retry, payload erased); operator CLI
  `identity set-password | create-tenant | platform` (password on stdin only).
- **External sign-in (WP-C):** Google, Microsoft (tenant-aware issuer check) and generic OIDC with code + PKCE, nonce and signature
  validation; LDAP (LDAPS or StartTLS mandatory, RFC 4515 escaping, rate limit). Sign-in only through an explicit link (never by
  e-mail match); a missing IdP MFA assertion falls into the local second-factor step. Provider administration with write-only secrets
  and If-Match; self-service link/unlink (last sign-in method protected).
- **Organisation (WP-D):** account profile and avatar (magic-byte check, ≤ 512 KB, nosniff, no-store), job titles, user groups with
  role and permission links (effective permissions = grant ∪ published tenant roles ∪ active groups, decision authority never through a
  group, bounded by the grantor), identity policy maker-checker (author cannot approve), platform settings and tenant administration
  (SingleTenant refuses a second tenant). Identity and platform permissions stay outside tenant-role modules.
- **Web (WP-E):** `/app/sign-in` (organisation field only in MultiTenant, providers, MFA/enrolment/forced change steps, forgot),
  `/app/reset-password`, `/app/verify-email`, reworked `/app/accept-invitation`, `/app/account` (profile, language, avatar, security,
  sessions, linked accounts), `/app/identity-admin` (users' login actions, groups, titles, roles link, policy, providers),
  `/app/platform-admin`, impersonation banner, avatar in the sidebar, TR/EN help.
- **UAT (WP-F):** Keycloak, its database init and theme removed; Mailpit (`/mail/`, basic auth, loopback SMTP) catches every e-mail;
  `manage.py` issues one-time passwords through the migrator CLI, `migrate-local` converts Keycloak-era users once; API image ships
  `libldap2`; backup/restore cover `poseidon` only.
- **Contracts:** S1 scope 615 / 578 / 603 (54 new routes: 32 CriticalWrite, 22 SecurityObservation; anonymous identity commands
  admitted only with `AnonymousIdentityOperation`); endpoint profiles 1104 endpoints with three new truthful profiles
  (NATIVE-ANONYMOUS-COMMAND-1, NATIVE-CREDENTIAL-COMMAND-1, NATIVE-PROVIDER-COMMAND-1); OpenAPI regenerated; audit vocabulary 603.

## Verification (10.12.2026, local, repo-local .NET SDK; no Docker/PostgreSQL started)
| Check | Result |
| --- | --- |
| `dotnet build Poseidon.slnx -c Release` | succeeded |
| Domain tests (all) | 2448/2448 passed |
| Persistence non-integration | 310/310 passed |
| Api non-integration | 752/752 passed (after two fixes: identity/platform excluded from tenant-role modules; 429 contract test follows `auth/password`) |
| `scripts/test_uat_deploy.py` | 46/46 OK |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_api_gate_merge`, `test_task_contracts`, `test_critical_write_coverage` (39), `test_secret_scan` (16) | OK |
| Frontend `tsc -b`, `npm run lint` | exit 0 |
| Frontend full vitest (local Node 22.15; repo requires ≥ 26.13) | 4788/4797; the 9 failures are all `scripts/offline-shell-build.test.ts` (`SubtleCrypto.digest` ArrayBuffer check under Node 22; file unchanged by this branch) — rerun in CI on Node 26.13 |
| PostgreSQL integration (LocalIdentityApiTests, ExternalIdentityApiTests, IdentityOrganizationApiTests, migrated invitation/user-admin tests, S1 sweeps, profile enforcement, seed fixture) | **DEFERRED to CI** |
| Browser/Playwright journeys | **DEFERRED** |

## CI (PR #72, 10–11.12.2026)
| Commit | PostgreSQL API gate | Other red steps |
|---|---|---|
| 756665d9 (migration no longer re-adds `DecidedAsDeputy`) | 9/1506 failed (schema now migrates) | offline manual generator (`manual_role_unmapped:platform-admin`), repository secret scan (human review pin) |
| 3c9d22b1 (tests aligned with local identity rules; manual role mapping) | 3/1506 failed: `A_tenant_role_is_published_by_another_person_and_changes_only_its_assigned_member` (also red on base run 47985435426), `Sessions_are_revocable_and_an_impersonated_session_is_read_only_and_audited` (LocalIdentityApiTests.cs:265 → UserAdministrationInvitationTests.cs:27, invitation POST not 200), `Registered_command_and_read_profiles_are_enforced_by_the_actual_host` (EndpointProfileRegistryTests.cs:206) | repository + client bundle secret scan (`frontend/dist`: 201 findings; needs the human-reviewed exception pin), PG merge |

Two consecutive fix pushes left the PostgreSQL step red → AGENTS.md stop limit; no further pushes until the user decides. Raw test output is not persisted by the gate, so the remaining causes are hypotheses: the impersonation test's admin (synthetic, with a re-pointed auth scheme) likely lacks a permission the read-only invitation now requires; the profile probe still has at least one new endpoint whose response does not match its profile.

## CI (PR #72, 13–14.12.2026)
| Commit | Result |
|---|---|
| c9ec22fb | API 1511/1511; Persistence `Wave8MigrationTests` 23514 `CK_CompanyRule_State`; critical-write gate 574/603 |
| 88aba58d (web provenance for identity writes, bindings, policy resource) | 3 new identity tests read the body twice; repository secret scan 4 `db-password` hits in a test |
| 96b6a3b0 (body read once, synthetic LDAP proof) | API gate green; `Wave8MigrationTests` still red: on the way up again the steps FieldsSafety → Wave10 re-added the rule list checked, with the kinds of their day |
| 0438f077 (intermediate rule lists `NOT VALID`, SystemAdministratorSelfApproval checks the complete list) | `MigrationRollbackTests` expected the checked form (4 tests) |
| 9138dca1 (tests read the unchecked statements, the newest step must check every kind) | all .NET green; scripts: pre-pilot security gate (27 critical: anonymous identity routes) and regression snapshot (`/api/v1/invitations/accept` removed) |

The user approved on 14.12.2026 registering the anonymous identity routes and the retired Keycloak-era invitation path.
`pre_pilot_security_gate.py` now admits three anonymous GET routes (sign-in options, external start/callback) as public and
twelve anonymous identity commands only with exactly their S1 operation, the `NATIVE-ANONYMOUS-COMMAND-1` profile (CSRF
required) and no deviation; every other anonymous route or mutation stays CRITICAL (unit test added). This is an AI change
approved by the PO, **not a human security review**: a pilot or production release needs one for these routes.

## Known gaps and risks
- `reviewed_secret_scan.py` needs the human-reviewed pin (`POSEIDON_SOURCE_REVIEW_SHA256`); the plain scan reports new
  `credential-literal`/`db-password` pattern hits in test fixtures, i18n copy ("şifre"/"password" words) and the CLI/manage.py stdin
  handling. These are pattern matches, not secrets, but need the human review pin — not created by an AI.
- `critical_write_coverage.py` will report the 32 new critical operations as unobserved until PostgreSQL tests exercise each one.
- Own OIDC linking (callback GET) has no S1 write-attribution gate while own LDAP link/unlink are CriticalWrite.
- Groups widen access only for admin-provisioned memberships; a new tenant has no administrator until the operator CLI sets one.
- LDAP not tested against a real directory; OIDC not tested against real Google/Microsoft tenants (needs customer registration).
- UAT: run `manage.py migrate-local` once after deploy; the Keycloak database is left in place for rollback.

## IDENTITY-ADOPT (13.12.2026, branch feature/identity-adopt-20261213)
PO: "admin kullanıcısı esra kadir bunların onay kullanıcı hiçbiri gözükmüyor; keycloak çıksın, normal ekrandan tüm kullanıcı,
rol, yetki, şirketleri yöneteyim artık." UAT users were operator configuration memberships (manage.py `render()`), so the
membership screen either did not list them or refused to edit them (`configuration_managed`).

- `identity adopt-configured <tenant-code>` (DbMigrator, `IdentityAdoptCommand`): configuration JSON on stdin; per entry
  `ConfiguredMembershipAdoption.Plan` (Domain) → account (id = actor id, subject = id), membership, grant revision 1,
  accepted invitation (random never-shown secret: the HumanMembership proof), all via audited SaveChanges as
  `system:operator-cli`; one transaction per entry; idempotent. Permissions/scope/company/vessels preserved; the bundle is the
  largest bundle inside the configured permissions (`tenant-admin` for identity administrators). Not adopted (stay operator
  entries, lifecycle record imported so they are listed): non-Human, no fitting bundle, other issuer/subject (appointments: see the follow-up below).
- Persistence guard: single allowed `ConfigurationImport → AdminProvisioned` source change (ids, issuer, subject, status kept;
  access revision +1). `AccountMembershipIds.For` shared by API and CLI.
- `MembershipGrantPolicy.MaximumPermissions` 128 → 512, grant body 16 → 32 KiB (an adopted admin has ~250 individual permissions).
- API: `loginEmail` on member summaries for credential readers; `GrantRevisionDto.GrantedBy` nullable (system actor).
  UI: e-mail fallback for unlinked accounts, "Operatör komutu" as grantor. Contract + TS types regenerated.
- manage.py: `adopt-users` (DB first, then `managed: database` and config removal, then API restart); `migrate-local` and
  `add-user` run it; `set-profile` refuses screen-managed users; render adds a whole-menu lens per bundle role id
  (`UAT-NAVIGATION-v3`). No break-glass entry is rendered (recovery: `add-user <new> --profile admin`).

Verification: see the final report of this package (Domain/Persistence unit, frontend vitest/tsc/lint, python unittest run
locally; `IdentityAdoptCommandPostgresTests` and the API `Member_list_shows_the_login_email_only_to_credential_readers`
integration test are **DEFERRED to CI** (no local Docker)).

### Follow-up (13.12.2026): approval accounts are adopted too
The PO's complaint names esra/kadir (`admin-onay`) and esra.onay (`onay`); the first cut kept exactly those in the configuration.
Branch merged `feature/local-identity-20261209` (SYSADMIN-01/02: `system-admin` bundle, `SystemAdministrator` switch).

- Appointments overlay (`AppointmentOverlay`, `Authentication:Oidc:AppointmentOverlays`): duty data only (no permission, scope,
  role reference, company, vessel grant or `SystemAdministrator` member; the section binds with `ErrorOnUnknownConfiguration`).
  Start-up refuses a non-human, incomplete or duplicate overlay and one whose identity/actor also has an operator membership
  (`AppointmentOverlays.Problem`); `FictionalAppointments` also scans the overlay section.
- Identity paths (ActorResolver, HumanMembership.Is, administrator count, delegation ceiling, member list marks, sign-in) keep
  reading `FederationSettings.Memberships` only, so an overlay never authenticates, grants or shadows. Appointment readers
  (departure, ship-ops, tug operations, crew, crew catalog, data owner, daily review, certificate assertion, human review/trace,
  regulatory qualification/reviewer, pilot gate/program, and their re-validation of recorded acts) read `Appointees()`
  (memberships ∪ overlays) and keep requiring the live actor's own permission and role context. A database actor exists only
  while its membership is Active, so suspension/revocation makes the overlay unusable for new acts.
- Adoption: appointments are no skip reason; the `SystemAdministrator` switch maps to the `system-admin` bundle (excluded
  permissions stay individual; effective set unchanged); `ChooseBundle` never picks a catalog-resolved bundle (an empty fixed list
  would be a vacuous subset). The CLI reports `roles` (bundle role ids of the current grant) per database-governed account.
- manage.py: every run of `adopt-users` sends all users (no write for adopted ones), stores `appointmentRole` (system-admin, then
  tenant-admin, then lowest id) for approval users and renders their overlay with that role; no role → no overlay (fail closed).

### Follow-up 2 (13.12.2026): screen-managed people everywhere
- `FederationSettings.People(tenant)` (`TenantPeople.cs`): the tenant's operator memberships (unchanged) plus every database-managed
  person whose single membership is Active, AdminProvisioned, invitation Accepted and not also configured. The entry is resolved
  like `ActorResolver.Provisioned`: grant snapshot + current system-admin expansion (`GrantPermissions`) + published tenant-role and
  user-group permissions, trusted allow-list; scope/vessels/company from the grant; role references = bundle role ids; Human; plus
  the person's appointments overlay duties. Read once per request (HttpContext.Items), per call in background workers, through a
  read-only tenant-bound context (`TenantPeopleSource`, seam `ITenantPeopleSource`).
- Pickers now read it: control evidence eligible owners, maintenance owners (`EligibleOwners`), tug owners, certificate renewal and
  pre-survey owners, management review people (and recommendation owners), safety event people, regulatory source owners,
  workflow people (`WorkflowPeople`, also the integration activator), work order roles, tug record people (its own DB query removed).
- Re-validation of recorded acts reads it: crew authority `StillValid`, crew catalog event currency, regulatory attestation currency,
  certificate assertion currency, operation-equipment and tug-capacity verifier/qualifier currency and their validity lookups. A
  suspended/revoked/unaccepted person is absent, so its acts are no longer current; operator memberships behave as before.
- `TenantPeople.TrustedIdentity`: the configured issuer OR the built-in local issuer (Authentication:Oidc:Issuer is a legacy key
  since IDENTITY-LOCAL-01), a subject, one binding. This also lets local-issuer operator entries pass these checks (they never
  matched an unset legacy issuer before).

Known limits: the reader issues two permission queries per person (roles, groups); very large tenants (> 2000 people) are cut at 2000.

## Next
Push → one bundle PR → CI (PostgreSQL) → independent QA → UAT deploy.
