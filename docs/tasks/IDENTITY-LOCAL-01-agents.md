# IDENTITY-LOCAL-01 — agent briefs (shared rules)

Read first: `docs/tasks/IDENTITY-LOCAL-01.md` (design, decisions, acceptance IDN-*), `AGENTS.md`, `CLAUDE.md`.
Core already exists on `feature/local-identity-20261209` (commit 2079f176) — DO NOT change entity shapes or the migration
unless unavoidable (if you must, say so in your report; the coordinator regenerates the migration at integration):
- `backend/Poseidon.Domain/LocalIdentityPolicy.cs` — password/lockout/token/recovery/TOTP/avatar/impersonation rules.
- `backend/Poseidon.Persistence/LocalIdentityStorage.cs` — entities `LocalCredential, PasswordHistoryEntry, RecoveryCode,
  IdentityToken, UserSession, ImpersonationRecord, IdentityProvider, ExternalLogin, IdentityPolicyRevision, AccountProfile,
  JobTitle, UserGroup, UserGroupMember, UserGroupRole, UserGroupPermission, IdentityMail, PlatformSetting`, guards, closed codes.
- `backend/Poseidon.Api/LocalIdentityCore.cs` — `IdentityDatabase` (system contexts), `IdentityPolicyReader`, `IdentitySecrets`
  (Data Protection), `IdentityMailOutbox.Enqueue`, `SessionIssuer.IssueAsync(http, SignInGrant)` (membership admission + session
  row + cookie + audit), `LocalIdentityClaims`.
- Permissions added to `ActorResolver.KnownPermissions` (`identity.*`, `platform.tenant.*`); audit actions/results added to
  `SecurityEventCodes` (PasswordSignIn, ExternalSignIn, MfaChallenge, MfaEnrollment, PasswordChange, PasswordReset,
  EmailVerification, AccountLockout, SessionRevoke, Impersonation, IdentityAdministration, IdentityPolicy,
  IdentityProviderAdministration, AccountProfile, UserGroupAdministration, TenantAdministration; results sign_in_failed,
  account_locked, ..., Started, Ended). Add more codes only if needed.

Rules for every agent:
- Work ONLY in your own worktree/branch given in your prompt. Commit there in logical commits (message ends with
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`). Do NOT push, do NOT merge, do NOT touch other worktrees.
- Build with the repo-local SDK: `export DOTNET_ROOT=/c/Users/avurgun/source/repos/Poseidon/.tools/dotnet PATH="$DOTNET_ROOT:$PATH"`
  then `dotnet build backend/Poseidon.Api` (and the test project you touch). 0 errors required. Run only your NEW unit tests that
  need no Docker (`dotnet test tests/<proj> --filter-class <Class>` or the MTP syntax the repo uses — see docs/development.md).
  Never restart Docker/WSL. PostgreSQL-backed tests: author them, mark DEFERRED.
- Do NOT edit `contracts/openapi.v1.json`, `contracts/endpoint-profiles.v1.json`, `contracts/security/s1-current-scope.v1.json`
  or generated frontend types: the coordinator regenerates them at integration. Instead list every new route in your report
  with: method, route, operationId, anonymous?, proposed S1 kind/scope/reasonCode/denialAction, proposed endpoint profile.
- Endpoints follow repo conventions: `/api/v1/...`, `WithName(operationId)`, `Produces<T>`, CSRF header `X-CSRF-TOKEN` on every
  state-changing call (anonymous sign-in endpoints too — the SPA gets the token from `GET /api/v1/auth/session`), Idempotency-Key
  where existing admin commands use it, `If-Match`/version for edits of mutable rows, neutral error codes, `SecurityAudit` events,
  all writes through `SaveChangesAsync` (no ExecuteUpdate/raw SQL), tenant from the trusted actor or a server-located row — never
  from request input. No password, code, token, secret, e-mail or login name in logs, audit summaries or error bodies.
- Author meaningful xunit tests (domain unit + Api tests with the existing synthetic auth handlers, e.g. `MembershipTestHandler`
  in tests/Poseidon.Api.Tests/MembershipLifecycleTests.cs).
- Finish with a report: files changed, routes table, tests authored and what you actually ran (exact counts), open issues.
