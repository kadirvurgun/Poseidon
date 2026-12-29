# IDENTITY-LOCAL-01 — API contract summary for the web package (WP-E)

All routes under `/api/v1`. State-changing calls send `X-CSRF-TOKEN` (token from `GET auth/session`, also for anonymous
callers) and JSON. Admin commands (identity/*, platform/*) also send `Idempotency-Key` (uuid) and, for edits, the row version
(`expectedVersion` in body or `If-Match: "<version>"` for providers). Errors: `{code, errors?}` closed codes — map each to TR/EN
copy; never show raw codes. WP-B routes are being finished in parallel: shapes below are the brief; keep the client layer
thin (one `*-api.ts` per area) so field names can be adjusted at integration.

## Session (WP-B) — `GET auth/session`
Existing SessionDto + `displayName?`, `language?`, `signInMethod?`, `impersonation? {impersonatorId, expiresAt}`,
`mustChangePassword`, `tenancyMode` ("SingleTenant"|"MultiTenant"), `organizationRequired`.

## Sign-in (anonymous)
- `GET auth/sign-in-options?org=` → `{tenancyMode, organizationRequired, organizationName?, passwordEnabled, providers:[{id, kind: Google|Microsoft|Oidc|Ldap, displayName}]}` (WP-C)
- `POST auth/password` `{login, password, org?}` → `200 {next: "done"|"mfa"|"mfa_enroll"|"change_password", methods?: ["Totp","EmailOtp","RecoveryCode"]}`; `401 {code:"sign_in_failed"}`; `429 request_limit`.
- `POST auth/mfa/email-code` → 202 (sends OTP to the pending account's e-mail)
- `POST auth/mfa/verify` `{method, code}` → `{next:"done"}` | 401 `mfa_failed`
- MFA enrolment during sign-in (`next:"mfa_enroll"`): same endpoints as account TOTP setup/confirm below, authorized by the pending cookie.
- Change password during sign-in (`next:"change_password"`): `POST account/password {current, new}` with the pending cookie.
- `GET auth/external/{providerId}/start?returnUrl=` — full-page navigation (OIDC: Google/Microsoft/Oidc). Errors come back as `/app/sign-in?error=external_unlinked|external_failed|provider_disabled|provider_unavailable|mfa_required|external_domain_not_allowed`.
- `POST auth/ldap {providerId, username, password}` → same results as password sign-in.
- `POST auth/password/forgot {login, org?}` → always 202.
- `POST auth/password/reset {token, newPassword}` → 204 | 400 `token_invalid` | 400 `password_policy {errors:[codes]}` | 400 `password_reused`.
- `POST auth/email/verify {token}` → 204 | 400 `token_invalid`.
- `POST auth/invitation/preview {token}` (existing) and `POST auth/invitation/accept {token, email, password, displayName?}` → signs in.
- `POST auth/logout` (fetch with the CSRF header; answers `{ next }`, the SPA navigates there; SEC-HARDENING-20261225 QA M1), `POST auth/impersonation/end`.
Links in e-mails: `/app/reset-password#token=…`, `/app/verify-email#token=…`, `/app/accept-invitation#token=…` (read the fragment, clear it with history.replaceState before any request).

Password policy error codes (LocalIdentityPolicy.ValidatePassword): password_required, password_too_short, password_too_long,
password_control_character, password_uppercase_required, password_lowercase_required, password_digit_required,
password_symbol_required, password_common, password_contains_personal, password_reused.

## Account (signed in) — menu key `account`, page `/app/account`
- Profile (WP-D): `GET account/profile` → `{displayName, language, timeZone, avatar: bool, position?: {id,title}, jobTitle?: {id,name}, company?: {id,name}, loginEmailMasked?, version}`; `PUT account/profile {displayName, language, timeZone, expectedVersion}`; `PUT account/avatar` (raw image body, ≤512 KB, png/jpeg/webp), `DELETE account/avatar`, `GET account/avatar` (img src). Language change must also switch the UI locale (frontend/src/i18n/locales.ts persistLocale).
- Security (WP-B): `GET account/security` → `{passwordSet, passwordChangedAt?, emailVerified, totpEnabled, emailOtpEnabled, recoveryCodesRemaining, policy:{minLength, requireUppercase, requireLowercase, requireDigit, requireSymbol, mfaMode, allowTotp, allowEmailOtp}}`; `POST account/password {current, new}`; `POST account/email/verification` (resend); `POST account/mfa/totp/setup` → `{otpauthUri, secret}` (render QR from otpauthUri — add `qrcode-generator@2.0.4` pinned, show the secret for manual entry); `POST account/mfa/totp/confirm {code}` → `{recoveryCodes:[...]}` shown once with copy/download; `POST account/mfa/totp/disable {password}`; `POST account/mfa/email {enabled}`; `POST account/mfa/recovery-codes {password}` → new codes.
- Sessions (WP-B): `GET account/sessions` → `[{id, current, method, mfaMethod?, clientLabel?, createdAt, lastSeenAt, expiresAt, impersonated}]`; `POST account/sessions/{id}/revoke`; `POST account/sessions/revoke-others`.
- External logins (WP-C): `GET account/external-logins` → `[{id, providerId, kind, displayName, linkedAt, lastUsedAt?}]`; `POST account/external-logins/{providerId}/start {returnUrl?}` → `{redirectUrl}` then navigate; `POST account/external-logins/{providerId}/ldap {username, password}`; `POST account/external-logins/{linkId}/unlink`. Return from linking: `/app/account?external=linked` or `?error=external_already_linked|external_link_exists|...`.

## Identity administration — menu key `identity-admin`, page `/app/identity-admin` (tabs)
Existing user administration lives at `/app/user-admin` (UserAdminWorkspace.tsx: memberships, invitations, grants, delegations?) and role governance at AccessRoleEditor/AccessMatrixWorkspace — reuse/link them, do not duplicate.
- Users tab additions per account (WP-B/WP-D): `GET identity/accounts/{id}/credential` → `{exists, status, emailVerified, lockedUntil?, failedAttempts, totpEnabled, emailOtpEnabled, lastSignInAt?}`; `POST identity/accounts/{id}/credential {email}` (create login + send invitation/verification); `/unlock`, `/reset-mfa`, `/send-password-reset`, `PUT …/credential {status: Active|Disabled}`; `GET/POST identity/accounts/{id}/sessions[/revoke-all]`; `GET identity/accounts/{id}/profile`, `PUT identity/accounts/{id}/profile {displayName, positionId?, jobTitleId?, companyId?, expectedVersion}`; `GET identity/accounts/{id}/access` (effective permissions by source: bundles, individual, tenant roles, groups→roles, groups→permissions, configuration); `GET identity/accounts/{id}/external-logins`, `POST …/external-logins/{linkId}/unlink`; avatar `GET identity/accounts/{id}/avatar`.
- Login-as (WP-B): `POST identity/impersonation {targetAccountId, reasonCode: SupportRequest|Troubleshooting|AccessReview|Training, reference?, minutes}` → signs in as target; refusals impersonation_disabled, impersonation_target_privileged, impersonation_exceeds_authority, reason_required, impersonation_duration. App-wide banner when `session.impersonation` is set: "X olarak görüntülüyorsunuz — salt okunur — bitiş HH:MM — [Sonlandır]" → `POST auth/impersonation/end`. Writes return 403 `impersonation_read_only`: show a clear toast.
- Delegation (vekalet, existing backend MembershipEndpoints): `GET memberships/{id}/delegations`, `POST memberships/{id}/delegations`, `POST delegations/{id}/revoke` — make sure the admin UI exposes it (check whether UserAdminWorkspace already does).
- Job titles (WP-D): `GET/POST identity/job-titles`, `PUT identity/job-titles/{id} {name, status, expectedVersion}`.
- Groups (WP-D): `GET/POST identity/groups`, `GET/PUT identity/groups/{id}`, members `POST …/members {membershipId}`, `POST …/members/{membershipId}/remove`, roles `POST …/roles {roleId}`, `POST …/roles/{roleId}/remove`, permissions `POST …/permissions {permission}`, `POST …/permissions/{permission}/remove`. Refusals: decision_authority_not_groupable, exceeds_grantor_authority, self_elevation, configuration_managed, role_not_published.
- Policy (WP-D): `GET identity/policy` → `{effective, source: default|approved, draft?, history[]}`; `POST identity/policy/draft {settings..., reason}`; `POST identity/policy/draft/approve|reject`. Show maker-checker clearly (author cannot approve).
- Providers (WP-C): `GET/POST identity/providers`, `PUT identity/providers/{id}` (If-Match), `POST identity/providers/{id}/test`. Fields: kind, code, displayName, enabled, authority, directoryTenant (Microsoft), clientId, clientSecret (write-only; `secretSet`), clearSecret, scopes, allowedDomains, ldapHost, ldapPort, ldapUseSsl, ldapBaseDn, ldapBindDn, ldapUserFilter, ldapEmailAttribute. Show the redirect URI to register: `<origin>/api/v1/auth/external/callback`.

## Platform — menu key `platform-admin`, page `/app/platform-admin`
`GET/PUT platform/settings {tenancyMode, defaultTenantId}`; `GET/POST platform/tenants`, `PUT platform/tenants/{id} {name}`. Explain SaaS (MultiTenant) vs on-prem (SingleTenant); refusals single_tenant_mode, tenancy_multiple_tenants.

## Menu labels
Add `account`, `identity-admin`, `platform-admin` to workspace-lens-api.ts, WorkspaceSearch.tsx, EnterpriseChrome.tsx (server labels: "Hesabım"/"My account", "Kimlik yönetimi"/"Identity administration", "Kiracı ve platform yönetimi"/"Tenant and platform administration") — WorkspaceMenuLabelTests checks TR/EN parity.
