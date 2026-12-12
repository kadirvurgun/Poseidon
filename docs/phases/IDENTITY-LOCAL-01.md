# IDENTITY-LOCAL-01 — Yerleşik kimlik yönetimi (Keycloak kaldırıldı)

State: **AUTHORED; CI PostgreSQL gate RED (3/1506 failing, 1 pre-existing on base) — CI stop limit reached, awaiting user; independent QA pending**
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

## Known gaps and risks
- `reviewed_secret_scan.py` needs the human-reviewed pin (`POSEIDON_SOURCE_REVIEW_SHA256`); the plain scan reports new
  `credential-literal`/`db-password` pattern hits in test fixtures, i18n copy ("şifre"/"password" words) and the CLI/manage.py stdin
  handling. These are pattern matches, not secrets, but need the human review pin — not created by an AI.
- `critical_write_coverage.py` will report the 32 new critical operations as unobserved until PostgreSQL tests exercise each one.
- Own OIDC linking (callback GET) has no S1 write-attribution gate while own LDAP link/unlink are CriticalWrite.
- Groups widen access only for admin-provisioned memberships; a new tenant has no administrator until the operator CLI sets one.
- LDAP not tested against a real directory; OIDC not tested against real Google/Microsoft tenants (needs customer registration).
- UAT: run `manage.py migrate-local` once after deploy; the Keycloak database is left in place for rollback.

## Next
Push → one bundle PR → CI (PostgreSQL) → independent QA → UAT deploy.
