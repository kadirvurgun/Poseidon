import { ApiError } from '../product/api'
import { identityCall } from './identity-http'

// IDENTITY-LOCAL-01 WP-E: client of the identity administration routes (WP-B accounts/impersonation, WP-C providers,
// WP-D groups/titles/policy/profile/access). Shapes follow the DTOs on the WP branches (09-10.12.2026); every reader
// checks only what the screen relies on, so a renamed field fails loudly here (502 invalid_identity_contract) instead of
// rendering a wrong state. Server stays authoritative for every decision.

function fail(): never { throw new ApiError(502, 'invalid_identity_contract') }
const obj = (v: unknown): Record<string, unknown> => { if (!v || typeof v !== 'object' || Array.isArray(v)) fail(); return v as Record<string, unknown> }
const arr = (v: unknown): unknown[] => { if (!Array.isArray(v)) fail(); return v }
const str = (v: unknown): string => { if (typeof v !== 'string') fail(); return v }
const optStr = (v: unknown): string | null => v === null || v === undefined ? null : str(v)
const num = (v: unknown): number => { if (typeof v !== 'number' || !Number.isFinite(v)) fail(); return v }
const optNum = (v: unknown): number | null => v === null || v === undefined ? null : num(v)
const bool = (v: unknown): boolean => { if (typeof v !== 'boolean') fail(); return v }
const strings = (v: unknown): string[] => v === undefined || v === null ? [] : arr(v).map(str)

// ---- Policy ---------------------------------------------------------------------------------------------------------
export const mfaModes = ['Off', 'Optional', 'Required', 'RequiredForAdmins'] as const
export type MfaMode = typeof mfaModes[number]
export type PolicySettings = {
  passwordMinLength: number; passwordMaxLength: number; requireUppercase: boolean; requireLowercase: boolean; requireDigit: boolean; requireSymbol: boolean
  passwordHistory: number; passwordMaxAgeDays: number; lockoutThreshold: number; lockoutMinutes: number; resetTokenMinutes: number; verificationTokenHours: number
  requireVerifiedEmail: boolean; mfaMode: MfaMode; allowTotp: boolean; allowEmailOtp: boolean; sessionMinutes: number; impersonationEnabled: boolean
  impersonationMaxMinutes: number; allowPasswordSignIn: boolean
  // SYSADMIN-02: the tenant lets its system administrator approve its own administrative configuration (default off).
  systemAdministratorSelfApproval: boolean
}
export const numberSettings = ['passwordMinLength', 'passwordMaxLength', 'passwordHistory', 'passwordMaxAgeDays', 'lockoutThreshold', 'lockoutMinutes',
  'resetTokenMinutes', 'verificationTokenHours', 'sessionMinutes', 'impersonationMaxMinutes'] as const
export const booleanSettings = ['requireUppercase', 'requireLowercase', 'requireDigit', 'requireSymbol', 'requireVerifiedEmail', 'allowTotp', 'allowEmailOtp',
  'impersonationEnabled', 'allowPasswordSignIn', 'systemAdministratorSelfApproval'] as const
/** Closed floors of LocalIdentityPolicy.ValidateSettings (the server repeats them). */
export const settingRanges: Record<typeof numberSettings[number], [number, number]> = {
  passwordMinLength: [8, 64], passwordMaxLength: [64, 256], passwordHistory: [0, 24], passwordMaxAgeDays: [0, 730], lockoutThreshold: [3, 20],
  lockoutMinutes: [1, 1440], resetTokenMinutes: [5, 1440], verificationTokenHours: [1, 168], sessionMinutes: [5, 720], impersonationMaxMinutes: [5, 240],
}
export const defaultPolicy: PolicySettings = { passwordMinLength: 12, passwordMaxLength: 128, requireUppercase: false, requireLowercase: false, requireDigit: false,
  requireSymbol: false, passwordHistory: 5, passwordMaxAgeDays: 0, lockoutThreshold: 5, lockoutMinutes: 15, resetTokenMinutes: 30, verificationTokenHours: 48,
  requireVerifiedEmail: true, mfaMode: 'Optional', allowTotp: true, allowEmailOtp: true, sessionMinutes: 30, impersonationEnabled: false, impersonationMaxMinutes: 30,
  allowPasswordSignIn: true, systemAdministratorSelfApproval: false }

/** Client copy of the server floors: the list of closed codes the server would return for these settings. */
export function validatePolicy(s: PolicySettings): string[] {
  const errors: string[] = []
  const out = (k: typeof numberSettings[number]) => !Number.isInteger(s[k]) || s[k] < settingRanges[k][0] || s[k] > settingRanges[k][1]
  if (out('passwordMinLength')) errors.push('password_min_length_range')
  if (out('passwordMaxLength') || s.passwordMaxLength < s.passwordMinLength) errors.push('password_max_length_range')
  if (out('passwordHistory')) errors.push('password_history_range')
  if (out('passwordMaxAgeDays')) errors.push('password_max_age_range')
  if (out('lockoutThreshold')) errors.push('lockout_threshold_range')
  if (out('lockoutMinutes')) errors.push('lockout_minutes_range')
  if (out('resetTokenMinutes')) errors.push('reset_token_minutes_range')
  if (out('verificationTokenHours')) errors.push('verification_token_hours_range')
  if (s.mfaMode !== 'Off' && !s.allowTotp && !s.allowEmailOtp) errors.push('mfa_method_required')
  if (out('sessionMinutes')) errors.push('session_minutes_range')
  if (out('impersonationMaxMinutes')) errors.push('impersonation_minutes_range')
  return errors
}

function settings(v: unknown): PolicySettings {
  const o = obj(v), result = { ...defaultPolicy } as Record<string, unknown>
  for (const k of numberSettings) result[k] = num(o[k])
  for (const k of booleanSettings) result[k] = bool(o[k])
  const mode = str(o.mfaMode)
  if (!(mfaModes as readonly string[]).includes(mode)) fail()
  result.mfaMode = mode
  return result as PolicySettings
}
export type PolicyRevision = { revision: number; state: string; settings: PolicySettings; reason: string; authorId: string; createdAt: string
  decidedBy: string | null; decidedAt: string | null; version: number }
export type PolicyView = { source: 'default' | 'approved'; effectiveRevision: number | null; effective: PolicySettings; draft: PolicyRevision | null
  history: PolicyRevision[]; canDraft: boolean; canEditDraft: boolean; canDecide: boolean; decisionBlockedReason: string | null }
function revision(v: unknown): PolicyRevision {
  const o = obj(v)
  return { revision: num(o.revision), state: str(o.state), settings: settings(o.settings), reason: str(o.reason), authorId: str(o.authorId), createdAt: str(o.createdAt),
    decidedBy: optStr(o.decidedBy), decidedAt: optStr(o.decidedAt), version: num(o.version) }
}
export function decodePolicy(v: unknown): PolicyView {
  const o = obj(v), source = str(o.source)
  if (source !== 'default' && source !== 'approved') fail()
  return { source, effectiveRevision: optNum(o.effectiveRevision), effective: settings(o.effective), draft: o.draft ? revision(o.draft) : null,
    history: arr(o.history ?? []).map(revision), canDraft: o.canDraft === true, canEditDraft: o.canEditDraft === true, canDecide: o.canDecide === true,
    decisionBlockedReason: optStr(o.decisionBlockedReason) }
}

// ---- Job titles -----------------------------------------------------------------------------------------------------
export type JobTitle = { id: string; code: string; name: string; status: 'Active' | 'Retired'; version: number }
export type JobTitleList = { items: JobTitle[]; canManage: boolean }
export function decodeJobTitles(v: unknown): JobTitleList {
  const o = obj(v)
  return { canManage: o.canManage === true, items: arr(o.items).map(x => { const t = obj(x), status = str(t.status)
    if (status !== 'Active' && status !== 'Retired') fail()
    return { id: str(t.id), code: str(t.code), name: str(t.name), status, version: num(t.version) } }) }
}

// ---- Groups ---------------------------------------------------------------------------------------------------------
export type GroupSummary = { id: string; code: string; name: string; description: string | null; status: string; memberCount: number; roleCount: number
  permissionCount: number; version: number }
export type GroupList = { items: GroupSummary[]; canManage: boolean; groupablePermissions: string[] }
export type AccessRole = { roleId: string; code: string; name: string; permissions: string[] }
export type GroupMember = { membershipId: string; accountId: string; displayName: string | null; status: string; addedAt: string }
export type GroupDetail = { group: GroupSummary; members: GroupMember[]; roles: AccessRole[]; permissions: string[]; grants: string[]; canManage: boolean
  editorMissing: string[] }
function groupSummary(v: unknown): GroupSummary {
  const o = obj(v)
  return { id: str(o.id), code: str(o.code), name: str(o.name), description: optStr(o.description), status: str(o.status), memberCount: num(o.memberCount),
    roleCount: num(o.roleCount), permissionCount: num(o.permissionCount), version: num(o.version) }
}
const accessRole = (v: unknown): AccessRole => { const o = obj(v); return { roleId: str(o.roleId), code: str(o.code), name: str(o.name), permissions: strings(o.permissions) } }
export function decodeGroups(v: unknown): GroupList {
  const o = obj(v)
  return { items: arr(o.items).map(groupSummary), canManage: o.canManage === true, groupablePermissions: strings(o.groupablePermissions) }
}
export function decodeGroup(v: unknown): GroupDetail {
  const o = obj(v)
  return { group: groupSummary(o.group), members: arr(o.members).map(x => { const m = obj(x)
    return { membershipId: str(m.membershipId), accountId: str(m.accountId), displayName: optStr(m.displayName), status: str(m.status), addedAt: str(m.addedAt) } }),
  roles: arr(o.roles).map(accessRole), permissions: strings(o.permissions), grants: strings(o.grants), canManage: o.canManage === true, editorMissing: strings(o.editorMissing) }
}

// ---- Providers ------------------------------------------------------------------------------------------------------
export const providerKinds = ['Google', 'Microsoft', 'Oidc', 'Ldap'] as const
export type ProviderKind = typeof providerKinds[number]
export type Provider = { id: string; kind: ProviderKind; code: string; displayName: string; enabled: boolean; authority: string | null; clientId: string | null
  secretSet: boolean; scopes: string | null; allowedDomains: string | null; ldapHost: string | null; ldapPort: number | null; ldapUseSsl: boolean
  ldapBaseDn: string | null; ldapBindDn: string | null; ldapUserFilter: string | null; ldapEmailAttribute: string | null; linkCount: number
  callbackUrl: string | null; version: number }
export function decodeProviders(v: unknown): Provider[] {
  return arr(v).map(x => { const o = obj(x), kind = str(o.kind)
    if (!(providerKinds as readonly string[]).includes(kind)) fail()
    // A provider answer never carries a secret; one that does is a contract breach, not something to render.
    if ('clientSecret' in o || 'ldapBindPassword' in o || 'protectedSecret' in o) fail()
    return { id: str(o.id), kind: kind as ProviderKind, code: str(o.code), displayName: str(o.displayName), enabled: bool(o.enabled), authority: optStr(o.authority),
      clientId: optStr(o.clientId), secretSet: bool(o.secretSet), scopes: optStr(o.scopes), allowedDomains: optStr(o.allowedDomains), ldapHost: optStr(o.ldapHost),
      ldapPort: optNum(o.ldapPort), ldapUseSsl: o.ldapUseSsl !== false, ldapBaseDn: optStr(o.ldapBaseDn), ldapBindDn: optStr(o.ldapBindDn),
      ldapUserFilter: optStr(o.ldapUserFilter), ldapEmailAttribute: optStr(o.ldapEmailAttribute), linkCount: optNum(o.linkCount) ?? 0,
      callbackUrl: optStr(o.callbackUrl), version: num(o.version) } })
}
/** Command body (IdentityProviderCommand). Secrets are write-only: sent only when typed, never read back. */
export type ProviderCommand = { kind?: ProviderKind; code?: string; displayName: string; enabled: boolean; authority: string | null; directoryTenant: string | null
  clientId: string | null; clientSecret?: string; clearSecret?: boolean; scopes: string | null; allowedDomains: string | null; ldapHost: string | null
  ldapPort: number | null; ldapUseSsl: boolean; ldapBaseDn: string | null; ldapBindDn: string | null; ldapBindPassword?: string; ldapUserFilter: string | null
  ldapEmailAttribute: string | null }
export const defaultAuthority = (kind: ProviderKind, tenant = '') =>
  kind === 'Google' ? 'https://accounts.google.com' : kind === 'Microsoft' ? `https://login.microsoftonline.com/${tenant.trim() || 'common'}/v2.0` : ''

// ---- Accounts -------------------------------------------------------------------------------------------------------
export type Credential = { accountId: string; exists: boolean; email: string | null; status: string | null; emailVerified: boolean; passwordSet: boolean
  locked: boolean; lockoutEndsAt: string | null; failedAttempts: number; totpEnabled: boolean; emailOtpEnabled: boolean; recoveryCodesRemaining: number
  mustChangePassword: boolean; passwordChangedAt: string | null; lastSignInAt: string | null }
export function decodeCredential(v: unknown): Credential {
  const o = obj(v)
  return { accountId: str(o.accountId), exists: bool(o.exists), email: optStr(o.email), status: optStr(o.status), emailVerified: o.emailVerified === true,
    passwordSet: o.passwordSet === true, locked: o.locked === true, lockoutEndsAt: optStr(o.lockoutEndsAt), failedAttempts: optNum(o.failedAttempts) ?? 0,
    totpEnabled: o.totpEnabled === true, emailOtpEnabled: o.emailOtpEnabled === true, recoveryCodesRemaining: optNum(o.recoveryCodesRemaining) ?? 0,
    mustChangePassword: o.mustChangePassword === true, passwordChangedAt: optStr(o.passwordChangedAt), lastSignInAt: optStr(o.lastSignInAt) }
}
export type SessionRow = { id: string; method: string; mfaMethod: string | null; clientLabel: string | null; createdAt: string; lastSeenAt: string; expiresAt: string
  current: boolean; impersonation: boolean }
export function decodeSessions(v: unknown): SessionRow[] {
  return arr(v).map(x => { const o = obj(x)
    return { id: str(o.id), method: str(o.method), mfaMethod: optStr(o.mfaMethod), clientLabel: optStr(o.clientLabel), createdAt: str(o.createdAt),
      lastSeenAt: str(o.lastSeenAt), expiresAt: str(o.expiresAt), current: o.current === true, impersonation: o.impersonation === true || o.impersonated === true } })
}
export type Ref = { id: string; name: string }
export type AdminProfile = { accountId: string; displayName: string | null; hasAvatar: boolean; avatarUrl: string | null; position: Ref | null; jobTitle: Ref | null
  company: Ref | null; loginEmailMasked: string | null; version: number | null }
const ref = (v: unknown): Ref | null => { if (v === null || v === undefined) return null; const o = obj(v); return { id: str(o.id), name: str(o.name) } }
export function decodeProfile(v: unknown): AdminProfile {
  const o = obj(v)
  return { accountId: str(o.accountId), displayName: optStr(o.displayName), hasAvatar: o.hasAvatar === true || o.avatar === true, avatarUrl: optStr(o.avatarUrl),
    position: ref(o.position), jobTitle: ref(o.jobTitle), company: ref(o.company), loginEmailMasked: optStr(o.loginEmailMasked), version: optNum(o.version) }
}
export type AccountAccess = { source: string; status: string | null; bundles: { code: string; permissions: string[] }[]; individualPermissions: string[]
  grantPermissions: string[]; roles: AccessRole[]; groups: { groupId: string; code: string; name: string; status: string; roles: AccessRole[]; permissions: string[]; grants: string[] }[]
  effective: string[]; decisionAuthorities: string[] }
export function decodeAccess(v: unknown): AccountAccess {
  const o = obj(v)
  return { source: str(o.source), status: optStr(o.status), bundles: arr(o.bundles ?? []).map(x => { const b = obj(x); return { code: str(b.code), permissions: strings(b.permissions) } }),
    individualPermissions: strings(o.individualPermissions), grantPermissions: strings(o.grantPermissions), roles: arr(o.roles ?? []).map(accessRole),
    groups: arr(o.groups ?? []).map(x => { const g = obj(x)
      return { groupId: str(g.groupId), code: str(g.code), name: str(g.name), status: str(g.status), roles: arr(g.roles ?? []).map(accessRole),
        permissions: strings(g.permissions), grants: strings(g.grants) } }),
    effective: strings(o.effective), decisionAuthorities: strings(o.decisionAuthorities) }
}
export type ExternalLogin = { id: string; providerId: string; providerKind: string; providerDisplayName: string; linkedAt: string; lastUsedAt: string | null }
export function decodeExternalLogins(v: unknown): ExternalLogin[] {
  return arr(v).map(x => { const o = obj(x)
    return { id: str(o.id), providerId: str(o.providerId), providerKind: str(o.providerKind ?? o.kind), providerDisplayName: str(o.providerDisplayName ?? o.displayName),
      linkedAt: str(o.linkedAt), lastUsedAt: optStr(o.lastUsedAt) } })
}
export const impersonationReasons = ['SupportRequest', 'Troubleshooting', 'AccessReview', 'Training'] as const
export type ImpersonationReason = typeof impersonationReasons[number]

// ---- Calls ----------------------------------------------------------------------------------------------------------
const admin = { idempotencyKey: true as const }
const acc = (id: string) => `identity/accounts/${encodeURIComponent(id)}`
export const identityAdminApi = {
  policy: async (signal: AbortSignal) => decodePolicy(await identityCall('identity/policy', { signal })),
  saveDraft: (body: { settings: PolicySettings; reason: string; expectedVersion?: number }, signal: AbortSignal) =>
    identityCall('identity/policy/draft', { ...admin, body, signal }),
  decideDraft: (approve: boolean, body: { revision: number; expectedVersion: number }, signal: AbortSignal) =>
    identityCall(`identity/policy/draft/${approve ? 'approve' : 'reject'}`, { ...admin, body, signal }),

  jobTitles: async (signal: AbortSignal) => decodeJobTitles(await identityCall('identity/job-titles', { signal })),
  createJobTitle: (body: { code: string; name: string }, signal: AbortSignal) => identityCall('identity/job-titles', { ...admin, body, signal }),
  updateJobTitle: (id: string, body: { name: string; status: 'Active' | 'Retired'; expectedVersion: number }, signal: AbortSignal) =>
    identityCall(`identity/job-titles/${encodeURIComponent(id)}`, { ...admin, method: 'PUT', body, signal }),
  /** Only an unused record is deleted; 409 resource_in_use otherwise. */
  deleteJobTitle: (id: string, expectedVersion: number, signal: AbortSignal) =>
    identityCall(`identity/job-titles/${encodeURIComponent(id)}`, { ...admin, method: 'DELETE', body: { expectedVersion }, signal }),

  groups: async (signal: AbortSignal) => decodeGroups(await identityCall('identity/groups', { signal })),
  group: async (id: string, signal: AbortSignal) => decodeGroup(await identityCall(`identity/groups/${encodeURIComponent(id)}`, { signal })),
  createGroup: (body: { code: string; name: string; description: string | null }, signal: AbortSignal) => identityCall('identity/groups', { ...admin, body, signal }),
  updateGroup: (id: string, body: { name: string; description: string | null; status: string; expectedVersion: number }, signal: AbortSignal) =>
    identityCall(`identity/groups/${encodeURIComponent(id)}`, { ...admin, method: 'PUT', body, signal }),
  deleteGroup: (id: string, expectedVersion: number, signal: AbortSignal) =>
    identityCall(`identity/groups/${encodeURIComponent(id)}`, { ...admin, method: 'DELETE', body: { expectedVersion }, signal }),
  groupLink: (id: string, kind: 'members' | 'roles' | 'permissions', value: string, add: boolean, signal: AbortSignal) => {
    const base = `identity/groups/${encodeURIComponent(id)}/${kind}`
    const body = kind === 'members' ? { membershipId: value } : kind === 'roles' ? { roleId: value } : { permission: value }
    return add ? identityCall(base, { ...admin, body, signal }) : identityCall(`${base}/${encodeURIComponent(value)}/remove`, { ...admin, body: {}, signal })
  },

  providers: async (signal: AbortSignal) => decodeProviders(await identityCall('identity/providers', { signal })),
  createProvider: (body: ProviderCommand, signal: AbortSignal) => identityCall('identity/providers', { ...admin, body, signal }),
  updateProvider: (id: string, version: number, body: ProviderCommand, signal: AbortSignal) =>
    identityCall(`identity/providers/${encodeURIComponent(id)}`, { ...admin, method: 'PUT', ifMatch: version, body, signal }),
  deleteProvider: (id: string, expectedVersion: number, signal: AbortSignal) =>
    identityCall(`identity/providers/${encodeURIComponent(id)}`, { ...admin, method: 'DELETE', body: { expectedVersion }, signal }),
  testProvider: async (id: string, signal: AbortSignal) => {
    const o = obj(await identityCall(`identity/providers/${encodeURIComponent(id)}/test`, { ...admin, body: {}, signal }))
    return str(o.result)
  },

  credential: async (id: string, signal: AbortSignal) => decodeCredential(await identityCall(`${acc(id)}/credential`, { signal })),
  createCredential: (id: string, email: string, signal: AbortSignal) => identityCall(`${acc(id)}/credential`, { ...admin, body: { email }, signal }),
  /** WP-B route: POST …/credential/status {status} (the brief said PUT …/credential). */
  setCredentialStatus: (id: string, status: 'Active' | 'Disabled', signal: AbortSignal) =>
    identityCall(`${acc(id)}/credential/status`, { ...admin, body: { status }, signal }),
  accountAction: (id: string, action: 'unlock' | 'reset-mfa' | 'send-password-reset' | 'sessions/revoke-all', signal: AbortSignal) =>
    identityCall(`${acc(id)}/${action}`, { ...admin, body: {}, signal }),
  sessions: async (id: string, signal: AbortSignal) => decodeSessions(await identityCall(`${acc(id)}/sessions`, { signal })),
  profile: async (id: string, signal: AbortSignal) => decodeProfile(await identityCall(`${acc(id)}/profile`, { signal })),
  saveProfile: (id: string, body: { displayName: string | null; positionId: string | null; jobTitleId: string | null; companyId: string | null; expectedVersion: number | null }, signal: AbortSignal) =>
    identityCall(`${acc(id)}/profile`, { ...admin, method: 'PUT', body, signal }),
  access: async (id: string, signal: AbortSignal) => decodeAccess(await identityCall(`${acc(id)}/access`, { signal })),
  externalLogins: async (id: string, signal: AbortSignal) => decodeExternalLogins(await identityCall(`${acc(id)}/external-logins`, { signal })),
  unlinkExternal: (id: string, linkId: string, signal: AbortSignal) =>
    identityCall(`${acc(id)}/external-logins/${encodeURIComponent(linkId)}/unlink`, { ...admin, body: {}, signal }),
  avatarUrl: (id: string) => `/api/v1/${acc(id)}/avatar`,
  impersonate: (body: { targetAccountId: string; reasonCode: ImpersonationReason; reference: string | null; minutes: number }, signal: AbortSignal) =>
    identityCall('identity/impersonation', { ...admin, body, signal }),
}
