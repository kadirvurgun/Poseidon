import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { timestamp } from './date-validation'
import { userAdminApi, type MemberSummary } from './user-admin-api'

// UXF-07 users-mfa grid: GET /api/v1/identity/accounts/sign-in-security (one row per local credential of the tenant, no e-mail or secret).
// Closed shape: an unknown member or value is a contract failure (502), never coerced. A member without a row signs in through an
// external provider, whose second factor POSEIDON does not see: that is shown as "managed by the provider", never as "off".
export type SignInSecurity = { accountId: string; status: string; locked: boolean; totpEnabled: boolean; emailOtpEnabled: boolean; lastSignInAt: string | null }
export type SecondFactor = 'APP_AND_EMAIL' | 'APP' | 'EMAIL' | 'NONE' | 'EXTERNAL'
export type MfaRow = { member: MemberSummary; security: SignInSecurity | null; factor: SecondFactor }

function fail(): never { throw new ApiError(502, 'invalid_sign_in_security_contract') }
const keys = ['accountId', 'status', 'locked', 'totpEnabled', 'emailOtpEnabled', 'lastSignInAt'] as const

export function decodeSignInSecurity(v: unknown): SignInSecurity[] {
  if (!Array.isArray(v) || v.length > 2000) fail()
  return v.map(x => {
    if (!x || typeof x !== 'object' || Array.isArray(x)) fail()
    const r = x as Record<string, unknown>
    if (Object.keys(r).length !== keys.length || !keys.every(k => Object.hasOwn(r, k)) || !isGuid(r.accountId) || typeof r.status !== 'string' || !/^[A-Za-z]{1,40}$/.test(r.status) ||
      typeof r.locked !== 'boolean' || typeof r.totpEnabled !== 'boolean' || typeof r.emailOtpEnabled !== 'boolean' || !(r.lastSignInAt === null || typeof r.lastSignInAt === 'string' && timestamp(r.lastSignInAt))) fail()
    return { accountId: r.accountId as string, status: r.status, locked: r.locked, totpEnabled: r.totpEnabled, emailOtpEnabled: r.emailOtpEnabled, lastSignInAt: r.lastSignInAt as string | null }
  })
}

export const secondFactor = (s: SignInSecurity | null): SecondFactor => !s ? 'EXTERNAL' : s.totpEnabled && s.emailOtpEnabled ? 'APP_AND_EMAIL' : s.totpEnabled ? 'APP' : s.emailOtpEnabled ? 'EMAIL' : 'NONE'

/** Active members (all pages, at most 2000) joined with their local credential state. */
export async function loadMfaRows(signal: AbortSignal): Promise<MfaRow[]> {
  const members: MemberSummary[] = []
  for (let offset = 0; members.length < 2000;) {
    const page = await userAdminApi.list({ status: 'Active', bundle: '', q: '', offset }, signal)
    members.push(...page.items)
    if (!page.hasMore || !page.items.length) break
    offset += page.items.length
  }
  const security = new Map(decodeSignInSecurity(await request<unknown>('identity/accounts/sign-in-security', signal)).map(s => [s.accountId, s]))
  return members.map(member => { const s = security.get(member.accountId) ?? null; return { member, security: s, factor: secondFactor(s) } })
}
