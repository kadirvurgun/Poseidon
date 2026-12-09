# IDENTITY-LOCAL-01 — Built-in identity (Keycloak removal)

State: IN_PROGRESS (09.12.2026). Branch `feature/local-identity-20261209` from `integration/po-uat2-20261207` (eb03c7b6).

## User decision (09.12.2026, product owner)
"Keycloak kullanmak istemiyoruz, boşa maliyet ve karmaşık." POSEIDON gets its own user, role, permission, company, tenant,
position, title, user group, group-permission link, user-permission link, password strength settings, Google / Microsoft /
LDAP / OAuth sign-in, password reset settings, account lockout, e-mail verification, two-factor sign-in (e-mail code and
authenticator app), account management (language, profile picture), login-as and delegation.

## Source reconciliation (52.02 Rev3)
- paragraph "Parola ve MFA": "IdP politikası olmadan yerel parola motoru eklenmez." → satisfied by a tenant identity policy
  (`IdentityPolicy`) with secure defaults and a maker-checker change (author ≠ approver). POSEIDON becomes the IdP; passwords are
  only ever hashed with ASP.NET Core Identity `PasswordHasher` (PBKDF2, versioned) — never logged, never shown, never in audit.
- §9 "Acil erişim ve impersonation varsayılan kapalıdır; ayrı onay, süre, kayıt ve denetim politikası olmadan uygulanmaz."
  and 62.01 paragraph:692 "humanapproval/effectiveness impersonation yok" → login-as is OFF by default (policy flag), requires
  `identity.impersonate`, a reason code, a time box (≤ policy max, default 30 min), is fully audited, and the impersonated
  session is READ-ONLY (every mutating API route is refused except ending the impersonation and logout). A target whose
  permissions are not a subset of the impersonator's, or an identity administrator, cannot be impersonated.
- §7 sessions: user sees / closes own sessions; admin revokes in scope. Server session rows (`UserSessions`) back this.
- §7 preferences: language, time zone, avatar (type/size checked) are user-editable; security policy is not a preference.
- ACC01: same e-mail with a different issuer+subject never claims an account; external identities are linked explicitly
  (by the signed-in user from the account page, or accepted through an invitation), never by e-mail match.
- NIST SP 800-63B rev4 (web research): minimum length (default 12, min 8), block-list and context words, no forced
  composition by default (composition flags available as tenant settings), no periodic expiry by default, rate limiting /
  lockout, TOTP (RFC 6238) and e-mail OTP as second factor, recovery codes.

## Architecture
- Keep the BFF cookie session (`__Host-poseidon-session`, CSRF, membership gate, access-revision fence). Every sign-in method
  ends in the same `SessionIssuer` which stamps `iss = urn:poseidon:local`, `sub = account id`, actor id, tenant, access
  revision and a server session id (`poseidon:sid`). Existing operator-config memberships keep working: a UAT profile is an
  operator membership with `Issuer = urn:poseidon:local`, `Subject = actorId` plus a `LocalCredential` row for that actor.
- `LocalCredential` (one per account, global unique normalized login name = e-mail) — the only cross-tenant read at sign-in,
  same as `ProvisionedIdentityLocator`. Unknown login and wrong password return the same neutral `401 sign_in_failed` after a
  dummy hash verification.
- MFA: TOTP secret protected with ASP.NET Data Protection; e-mail OTP (6 digits, 10 min, hashed, 5 tries); 10 recovery codes
  (SHA-256 of 80-bit codes, single use). Two-step sign-in uses a short protected `__Host-poseidon-mfa` cookie (5 min).
- External: generic OIDC code+PKCE (presets Google, Microsoft Entra, generic OAuth2/OIDC) implemented with
  `Microsoft.IdentityModel` discovery + JWKS validation; LDAP bind with `System.DirectoryServices.Protocols`. Providers are
  tenant-scoped rows (`IdentityProviders`); client secret / bind password protected with Data Protection; sign-in page selects
  a tenant via `?org=<tenant code>` (default from `Identity:DefaultTenantCode`). No just-in-time account creation.
- Mail: generic `IdentityMails` outbox (verification, reset, OTP, invitation notice) dispatched by the existing SMTP transport
  (`InvitationDelivery` settings). Payload protected with Data Protection; recipient and token never logged.
- Effective permissions of an admin-provisioned membership = grant revision ∪ published tenant roles (existing) ∪ user-group
  roles ∪ user-group permissions (new). Group/role edits are bounded by the editor's own authority; decision-authority
  permissions never come from roles or groups (appointments only).

## Work packages
| WP | Scope | Owner |
| --- | --- | --- |
| A core | entities, one migration, policies (password, lockout, TOTP, tokens), permission + audit codes | coordinator |
| B auth | login/logout/MFA/forgot/reset/verify/change-password/sessions/impersonation/mail outbox endpoints, Keycloak OIDC handler removed | agent |
| C external | OIDC (Google/Microsoft/generic) + LDAP providers, admin CRUD, account linking | agent |
| D org | user groups + links, job titles, account profile (language, avatar, position, title), tenant admin, identity-policy maker-checker, effective permissions | agent |
| E web | sign-in page (password, providers, MFA, forgot/reset/verify), account page, admin screens | agent |
| F infra | UAT compose without Keycloak, `manage.py` local credentials, bootstrap admin CLI, docs | agent |

## Acceptance (IDN-*)
- IDN-01 wrong password / unknown login → identical 401, failed counter, lockout after policy threshold, unlock by time or admin.
- IDN-02 password policy enforced on set/reset/change (length, block list, login-name, history, optional composition).
- IDN-03 MFA required by policy → no session without second factor; TOTP, e-mail OTP and recovery code each work once.
- IDN-04 reset/verify tokens single-use, hashed, expiring; forgot-password response is neutral; reset revokes all sessions.
- IDN-05 session list and revoke; revoked session rejected on next request.
- IDN-06 impersonation off by default; when on: permission, reason, time box, read-only, audited, banner, end returns.
- IDN-07 external login only for an explicitly linked identity; no e-mail match; disabled provider refuses.
- IDN-08 group/role-derived permissions are effective, bounded by grantor authority, never decision authority.
- IDN-09 avatar: PNG/JPEG/WebP magic check, ≤ 512 KB, served `nosniff`, own or tenant-read only.
- IDN-10 UAT runs without Keycloak; no credential is seeded or committed.

## Tenancy mode (user decision 09.12.2026, "SaaS bir yerde, on-prem bir yerde")
`identity.PlatformSettings` (single row, owned by the platform operator tenant): `TenancyMode = MultiTenant | SingleTenant`,
`DefaultTenantId`. Initial value from `Platform:TenancyMode` / `Platform:DefaultTenantCode` configuration; changed on screen by
`platform.tenant.manage` with audit. SingleTenant (on-prem): no organisation selector at sign-in, tenant administration hidden,
creating a second tenant refused, switching to SingleTenant only with exactly one active tenant. MultiTenant (SaaS): sign-in with
`?org=<tenant code>`, tenant administration available. Tenant isolation is enforced by the server in both modes.
- IDN-11 SingleTenant refuses tenant creation and hides the organisation selector; MultiTenant resolves `?org=` server-side only.
