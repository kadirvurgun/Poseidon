import { identityCall, type TenancyMode } from './identity-http'

// IDENTITY-LOCAL-01 WP-E: anonymous sign-in calls (WP-B password/MFA/reset/verify, WP-C providers). Shapes per
// docs/tasks/IDENTITY-LOCAL-01-web-contract.md; decoding is tolerant of extra members so the integration can add fields.
export type ProviderKind = 'Google' | 'Microsoft' | 'Oidc' | 'Ldap'
export type SignInProvider = { id: string; kind: ProviderKind; displayName: string }
export type SignInOptions = { tenancyMode: TenancyMode; organizationRequired: boolean; organizationName: string | null; passwordEnabled: boolean; providers: SignInProvider[] }
export type MfaMethod = 'Totp' | 'EmailOtp' | 'RecoveryCode'
export type SignInNext = { next: 'done' | 'mfa' | 'mfa_enroll' | 'change_password'; methods: MfaMethod[] }

const kinds: readonly ProviderKind[] = ['Google', 'Microsoft', 'Oidc', 'Ldap']
const methods: readonly MfaMethod[] = ['Totp', 'EmailOtp', 'RecoveryCode']
const record = (v: unknown): Record<string, unknown> => v && typeof v === 'object' && !Array.isArray(v) ? v as Record<string, unknown> : {}

export function decodeSignInOptions(value: unknown): SignInOptions {
  const v = record(value)
  const providers = Array.isArray(v.providers) ? v.providers.flatMap(p => {
    const r = record(p)
    return typeof r.id === 'string' && kinds.includes(r.kind as ProviderKind) && typeof r.displayName === 'string'
      ? [{ id: r.id, kind: r.kind as ProviderKind, displayName: r.displayName }] : []
  }) : []
  return { tenancyMode: v.tenancyMode === 'MultiTenant' ? 'MultiTenant' : 'SingleTenant', organizationRequired: v.organizationRequired === true,
    organizationName: typeof v.organizationName === 'string' ? v.organizationName : null, passwordEnabled: v.passwordEnabled !== false, providers }
}
export function decodeNext(value: unknown): SignInNext {
  const v = record(value)
  const next = v.next === 'mfa' || v.next === 'mfa_enroll' || v.next === 'change_password' ? v.next : 'done'
  const list = Array.isArray(v.methods) ? v.methods.filter((m): m is MfaMethod => methods.includes(m as MfaMethod)) : []
  return { next, methods: list }
}

const org = (value: string) => value.trim() ? { org: value.trim() } : {}
export const signInApi = {
  options: async (organization: string, signal: AbortSignal) =>
    decodeSignInOptions(await identityCall(`auth/sign-in-options${organization.trim() ? `?org=${encodeURIComponent(organization.trim())}` : ''}`, { signal })),
  password: async (login: string, password: string, organization: string, signal: AbortSignal) =>
    decodeNext(await identityCall('auth/password', { body: { login, password, ...org(organization) }, signal })),
  ldap: async (providerId: string, username: string, password: string, signal: AbortSignal) =>
    decodeNext(await identityCall('auth/ldap', { body: { providerId, username, password }, signal })),
  emailCode: (signal: AbortSignal) => identityCall('auth/mfa/email-code', { method: 'POST', signal }),
  verify: async (method: MfaMethod, code: string, signal: AbortSignal) => decodeNext(await identityCall('auth/mfa/verify', { body: { method, code }, signal })),
  changePassword: (current: string, next: string, signal: AbortSignal) => identityCall('auth/password/change', { body: { current, new: next }, signal }),
  forgot: (login: string, organization: string, signal: AbortSignal) => identityCall('auth/password/forgot', { body: { login, ...org(organization) }, signal }),
  reset: (token: string, newPassword: string, signal: AbortSignal) => identityCall('auth/password/reset', { body: { token, newPassword }, signal }),
  verifyEmail: (token: string, signal: AbortSignal) => identityCall('auth/email/verify', { body: { token }, signal }),
  invitationPreview: (token: string, signal: AbortSignal) => identityCall('invitations/preview', { body: { token }, signal }),
  invitationAccept: (body: { token: string; email: string; password: string; displayName?: string }, signal: AbortSignal) =>
    identityCall('auth/invitation/accept', { body, signal }),
  endImpersonation: (signal: AbortSignal) => identityCall('auth/impersonation/end', { method: 'POST', signal }),
}

/** Full-page start of an OIDC sign-in (Google, Microsoft, generic OIDC); the provider returns to the API callback. */
export const externalStartHref = (providerId: string, returnUrl: string) =>
  `/api/v1/auth/external/${encodeURIComponent(providerId)}/start?returnUrl=${encodeURIComponent(returnUrl)}`
