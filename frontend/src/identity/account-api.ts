import { ApiError } from '../product/api'
import { identityCall } from './identity-http'

// IDENTITY-LOCAL-01 WP-E: the signed-in user's own account (profile WP-D, security and sessions WP-B, linked accounts WP-C).
// Thin decoders: they check the members the page relies on and keep the rest out, so field names can be adjusted at
// integration here without touching the page. Secrets (TOTP secret, recovery codes) are returned to the caller's
// component state only and are never stored.

const bad = (): never => { throw new ApiError(502, 'invalid_identity_contract') }
const obj = (v: unknown): Record<string, unknown> => v && typeof v === 'object' && !Array.isArray(v) ? v as Record<string, unknown> : bad()
const str = (v: unknown): string => typeof v === 'string' ? v : bad()
const optStr = (v: unknown): string | null => v === undefined || v === null ? null : str(v)
const bool = (v: unknown): boolean => typeof v === 'boolean' ? v : bad()
const num = (v: unknown): number => typeof v === 'number' && Number.isFinite(v) ? v : bad()
const arr = (v: unknown): unknown[] => Array.isArray(v) ? v : bad()
const ref = (v: unknown, label: 'title' | 'name'): { id: string; label: string } | null => {
  if (v === undefined || v === null) return null
  const o = obj(v)
  return { id: str(o.id), label: str(o[label] ?? o.name ?? o.title) }
}

export type AccountProfile = { displayName: string; language: string | null; timeZone: string | null; avatar: boolean; position: { id: string; label: string } | null
  jobTitle: { id: string; label: string } | null; company: { id: string; label: string } | null; loginEmailMasked: string | null
  /** Null until the person first saves a profile (the server holds no profile row yet: a new or seeded account). */
  version: number | null }
export function decodeProfile(v: unknown): AccountProfile {
  const o = obj(v)
  return { displayName: typeof o.displayName === 'string' ? o.displayName : '', language: optStr(o.language), timeZone: optStr(o.timeZone), avatar: o.avatar === true,
    position: ref(o.position, 'title'), jobTitle: ref(o.jobTitle, 'name'), company: ref(o.company, 'name'), loginEmailMasked: optStr(o.loginEmailMasked), version: o.version === null || o.version === undefined ? null : num(o.version) }
}

export type MfaMode = string
export type SecurityPolicy = { minLength: number; maxLength?: number; requireUppercase: boolean; requireLowercase: boolean; requireDigit: boolean; requireSymbol: boolean
  mfaMode: MfaMode; allowTotp: boolean; allowEmailOtp: boolean }
export type AccountSecurity = { passwordSet: boolean; passwordChangedAt: string | null; emailVerified: boolean; totpEnabled: boolean; emailOtpEnabled: boolean
  recoveryCodesRemaining: number; policy: SecurityPolicy }
export function decodeSecurity(v: unknown): AccountSecurity {
  const o = obj(v), p = obj(o.policy)
  return { passwordSet: bool(o.passwordSet), passwordChangedAt: optStr(o.passwordChangedAt), emailVerified: bool(o.emailVerified), totpEnabled: bool(o.totpEnabled),
    emailOtpEnabled: bool(o.emailOtpEnabled), recoveryCodesRemaining: num(o.recoveryCodesRemaining),
    policy: { minLength: num(p.minLength), maxLength: typeof p.maxLength === 'number' ? p.maxLength : undefined, requireUppercase: p.requireUppercase === true,
      requireLowercase: p.requireLowercase === true, requireDigit: p.requireDigit === true, requireSymbol: p.requireSymbol === true,
      mfaMode: typeof p.mfaMode === 'string' ? p.mfaMode : 'Unknown', allowTotp: p.allowTotp !== false, allowEmailOtp: p.allowEmailOtp !== false } }
}

export type AccountSession = { id: string; current: boolean; method: string; mfaMethod: string | null; clientLabel: string | null; createdAt: string; lastSeenAt: string | null
  expiresAt: string | null; impersonated: boolean }
export function decodeSessions(v: unknown): AccountSession[] {
  return arr(v).map(x => { const o = obj(x); return { id: str(o.id), current: o.current === true, method: typeof o.method === 'string' ? o.method : 'Unknown',
    mfaMethod: optStr(o.mfaMethod), clientLabel: optStr(o.clientLabel), createdAt: str(o.createdAt), lastSeenAt: optStr(o.lastSeenAt), expiresAt: optStr(o.expiresAt),
    impersonated: o.impersonated === true } })
}

export type ProviderKind = 'Google' | 'Microsoft' | 'Oidc' | 'Ldap'
const kinds: readonly ProviderKind[] = ['Google', 'Microsoft', 'Oidc', 'Ldap']
const kind = (v: unknown): ProviderKind => typeof v === 'string' && (kinds as readonly string[]).includes(v) ? v as ProviderKind : 'Oidc'
export type ExternalLogin = { id: string; providerId: string; kind: ProviderKind; displayName: string; linkedAt: string; lastUsedAt: string | null }
export function decodeExternalLogins(v: unknown): ExternalLogin[] {
  return arr(v).map(x => { const o = obj(x); return { id: str(o.id), providerId: str(o.providerId), kind: kind(o.kind), displayName: str(o.displayName),
    linkedAt: str(o.linkedAt), lastUsedAt: optStr(o.lastUsedAt) } })
}
export type SignInProvider = { id: string; kind: ProviderKind; displayName: string }
export function decodeProviders(v: unknown): SignInProvider[] {
  const o = obj(v)
  return (Array.isArray(o.providers) ? o.providers : []).map(x => { const p = obj(x); return { id: str(p.id), kind: kind(p.kind), displayName: str(p.displayName) } })
}

export type TotpSetup = { otpauthUri: string; secret: string }
export function decodeTotpSetup(v: unknown): TotpSetup {
  const o = obj(v), uri = str(o.otpauthUri)
  if (!uri.startsWith('otpauth://')) bad()
  return { otpauthUri: uri, secret: str(o.secret) }
}
export const decodeRecoveryCodes = (v: unknown): string[] => arr(obj(v).recoveryCodes).map(str)

export const avatarTypes = ['image/png', 'image/jpeg', 'image/webp'] as const
export const avatarMaxBytes = 512 * 1024
/** Client-side check before upload; the server repeats it with a magic-byte check (IDN-09). */
export function avatarProblem(file: File): 'avatar_type' | 'avatar_size' | null {
  if (!(avatarTypes as readonly string[]).includes(file.type)) return 'avatar_type'
  if (file.size > avatarMaxBytes || file.size === 0) return 'avatar_size'
  return null
}

const at = (signal: AbortSignal) => ({ signal })
export const accountApi = {
  profile: async (signal: AbortSignal) => decodeProfile(await identityCall('account/profile', at(signal))),
  saveProfile: async (body: { displayName: string; language: string; timeZone: string; expectedVersion: number | null }, signal: AbortSignal) =>
    decodeProfile(await identityCall('account/profile', { method: 'PUT', body, signal })),
  uploadAvatar: (file: Blob, signal: AbortSignal) => identityCall('account/avatar', { method: 'PUT', raw: file, signal }),
  removeAvatar: (signal: AbortSignal) => identityCall('account/avatar', { method: 'DELETE', signal }),
  avatarSrc: (version: string | number) => `/api/v1/account/avatar?v=${encodeURIComponent(String(version))}`,
  security: async (signal: AbortSignal) => decodeSecurity(await identityCall('account/security', at(signal))),
  changePassword: (current: string, next: string, signal: AbortSignal) => identityCall('account/password', { body: { current, new: next }, signal }),
  resendVerification: (signal: AbortSignal) => identityCall('account/email/verification', { body: {}, signal }),
  totpSetup: async (signal: AbortSignal) => decodeTotpSetup(await identityCall('account/mfa/totp/setup', { body: {}, signal })),
  totpConfirm: async (code: string, signal: AbortSignal) => decodeRecoveryCodes(await identityCall('account/mfa/totp/confirm', { body: { code }, signal })),
  // During sign-in (next: "mfa_enroll") only the pending sign-in cookie authorizes enrolment, on its own routes.
  signInTotpSetup: async (signal: AbortSignal) => decodeTotpSetup(await identityCall('auth/mfa/enroll/totp', { body: {}, signal })),
  signInTotpConfirm: async (code: string, signal: AbortSignal) => decodeRecoveryCodes(await identityCall('auth/mfa/enroll/totp/confirm', { body: { code }, signal })),
  totpDisable: (password: string, signal: AbortSignal) => identityCall('account/mfa/totp/disable', { body: { password }, signal }),
  // Turning the e-mail code off needs the current password when the account has one (server: 403 current_password_invalid).
  emailOtp: (enabled: boolean, signal: AbortSignal, password?: string) =>
    identityCall('account/mfa/email', { body: password === undefined ? { enabled } : { enabled, password }, signal }),
  regenerateRecoveryCodes: async (password: string, signal: AbortSignal) => decodeRecoveryCodes(await identityCall('account/mfa/recovery-codes', { body: { password }, signal })),
  sessions: async (signal: AbortSignal) => decodeSessions(await identityCall('account/sessions', at(signal))),
  revokeSession: (id: string, signal: AbortSignal) => identityCall(`account/sessions/${encodeURIComponent(id)}/revoke`, { body: {}, signal }),
  revokeOtherSessions: (signal: AbortSignal) => identityCall('account/sessions/revoke-others', { body: {}, signal }),
  externalLogins: async (signal: AbortSignal) => decodeExternalLogins(await identityCall('account/external-logins', at(signal))),
  signInProviders: async (signal: AbortSignal) => decodeProviders(await identityCall('auth/sign-in-options', at(signal))),
  /** Linking an external account: POST (CSRF) returns the provider URL; the browser then navigates there. */
  startLink: async (providerId: string, signal: AbortSignal): Promise<string> => {
    const value = await identityCall<{ redirectUrl?: unknown }>(`account/external-logins/${encodeURIComponent(providerId)}/start`,
      { body: { returnUrl: '/app/account?tab=linked' }, signal })
    if (typeof value?.redirectUrl !== 'string' || !/^https:\/\//.test(value.redirectUrl)) throw new Error('invalid_redirect')
    return value.redirectUrl
  },
  linkLdap: (providerId: string, username: string, password: string, signal: AbortSignal) =>
    identityCall(`account/external-logins/${encodeURIComponent(providerId)}/ldap`, { body: { username, password }, signal }),
  unlink: (linkId: string, signal: AbortSignal) => identityCall(`account/external-logins/${encodeURIComponent(linkId)}/unlink`, { body: {}, signal }),
}

/** Browser navigation (a seam for tests). */
export const accountNavigation = { go: (href: string) => window.location.assign(href) }
