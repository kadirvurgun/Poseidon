import { ApiError, session as readSession, type Session } from '../product/api'

// IDENTITY-LOCAL-01 WP-E: one thin transport for the built-in identity routes (sign-in, account, identity and platform
// administration). The server owns every decision; this layer only sends JSON with the CSRF token (also for anonymous
// sign-in calls: GET auth/session hands it out), an Idempotency-Key for administration commands and the row version
// for edits. Field names live in the per-area *-api.ts files so they can be adjusted at integration in one place.

/** SessionDto plus the identity members added by WP-B (the generated type is regenerated at integration). */
export type ImpersonationInfo = { impersonatorId: string; expiresAt: string; targetDisplayName?: string | null }
export type TenancyMode = 'SingleTenant' | 'MultiTenant'
export type IdentitySession = Session & {
  displayName?: string | null
  language?: string | null
  signInMethod?: string | null
  impersonation?: ImpersonationInfo | null
  mustChangePassword?: boolean
  tenancyMode?: TenancyMode
  organizationRequired?: boolean
  avatar?: boolean
}

export const readIdentitySession = (signal: AbortSignal) => readSession(signal) as Promise<IdentitySession>

type CallOptions = {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  body?: unknown
  /** Raw body (avatar upload); sent as is with its own content type. */
  raw?: Blob
  /** Administration commands carry an Idempotency-Key (a fresh uuid unless the caller retries with its own). */
  idempotencyKey?: string | true
  /** Row version for edits that use If-Match (identity providers). */
  ifMatch?: number | string
  /** A CSRF token the caller already holds; otherwise one GET auth/session supplies it. */
  csrf?: string
  signal: AbortSignal
}

const json = async (response: Response): Promise<unknown> => {
  if (response.status === 204 || response.status === 202 && response.headers.get('content-length') === '0') return null
  const text = await response.text()
  if (!text) return null
  try { return JSON.parse(text) } catch { return null }
}

function problem(status: number, body: unknown): ApiError {
  const f = body && typeof body === 'object' && !Array.isArray(body) ? body as Record<string, unknown> : {}
  const errors: Record<string, string[]> = {}
  // Password policy refusals arrive as {code:"password_policy", errors:[codes]}; field refusals as {errors:{field:[codes]}}.
  if (Array.isArray(f.errors)) errors[''] = f.errors.filter((x): x is string => typeof x === 'string')
  else if (f.errors && typeof f.errors === 'object') for (const [k, v] of Object.entries(f.errors)) if (Array.isArray(v)) errors[k] = v.filter((x): x is string => typeof x === 'string')
  return new ApiError(status, typeof f.code === 'string' ? f.code : 'request_failed', errors, typeof f.correlationId === 'string' ? f.correlationId : undefined)
}

/** GET (no CSRF) or a state-changing call with X-CSRF-TOKEN. Errors become ApiError {status, code, errors}. */
export async function identityCall<T = unknown>(path: string, options: CallOptions): Promise<T> {
  const method = options.method ?? (options.body !== undefined || options.raw ? 'POST' : 'GET')
  const headers: Record<string, string> = { Accept: 'application/json' }
  if (method !== 'GET') {
    const csrf = options.csrf ?? (await readSession(options.signal)).csrfToken
    if (csrf) headers['X-CSRF-TOKEN'] = csrf
    if (options.idempotencyKey) headers['Idempotency-Key'] = options.idempotencyKey === true ? crypto.randomUUID() : options.idempotencyKey
    if (options.ifMatch !== undefined) headers['If-Match'] = `"${options.ifMatch}"`
  }
  let body: BodyInit | undefined
  if (options.raw) { body = options.raw; headers['Content-Type'] = options.raw.type || 'application/octet-stream' }
  else if (options.body !== undefined) { body = JSON.stringify(options.body); headers['Content-Type'] = 'application/json' }
  let response: Response
  try {
    response = await fetch(`/api/v1/${path}`, { method, credentials: 'same-origin', signal: options.signal, headers, body })
  } catch (e) {
    if (options.signal.aborted) throw e
    throw new ApiError(0, 'network')
  }
  const parsed = await json(response)
  if (!response.ok) throw problem(response.status, parsed)
  return parsed as T
}

export const isApiError = (e: unknown, status?: number, code?: string): e is ApiError =>
  e instanceof ApiError && (status === undefined || e.status === status) && (code === undefined || e.code === code)

/** Same-origin /app address only (open-redirect guard for ?returnUrl=). */
export function safeReturnUrl(value: string | null | undefined): string {
  if (!value || value.length > 500 || !value.startsWith('/app') || value.startsWith('//') || value.includes('\\') || /[\r\n]/.test(value)) return '/app'
  if (value !== '/app' && !value.startsWith('/app/') && !value.startsWith('/app?')) return '/app'
  if (/^\/app\/sign-in(?:[/?#]|$)/.test(value)) return '/app'
  return value
}

/** The in-app sign-in page (replaces the former identity-provider redirect /api/v1/auth/login). */
export function signInPath(returnUrl: string = window.location.pathname + window.location.search): string {
  const target = safeReturnUrl(returnUrl)
  return target === '/app' ? '/app/sign-in' : `/app/sign-in?returnUrl=${encodeURIComponent(target)}`
}

/**
 * Reads `#token=` from the address once and clears the fragment with history.replaceState BEFORE any request, so the
 * token never reaches history, bookmarks, a Referer or a server log. Returns null without a usable token.
 */
export function takeFragmentToken(page: string): string | null {
  const url = new URL(window.location.href)
  const value = new URLSearchParams(url.hash.replace(/^#/, '')).get('token')
  if (url.hash !== '' || url.searchParams.has('token')) history.replaceState(null, '', page)
  return value && value.length <= 512 && /^[A-Za-z0-9._~-]+$/.test(value) ? value : null
}

/** Password policy codes of LocalIdentityPolicy.ValidatePassword (closed list; unknown codes fall back to a generic line). */
export const passwordCodes = ['password_required', 'password_too_short', 'password_too_long', 'password_control_character', 'password_uppercase_required',
  'password_lowercase_required', 'password_digit_required', 'password_symbol_required', 'password_common', 'password_contains_personal', 'password_reused'] as const
export type PasswordCode = typeof passwordCodes[number]
export type PasswordRules = { minLength: number; maxLength?: number; requireUppercase: boolean; requireLowercase: boolean; requireDigit: boolean; requireSymbol: boolean }
export const defaultPasswordRules: PasswordRules = { minLength: 12, maxLength: 128, requireUppercase: false, requireLowercase: false, requireDigit: false, requireSymbol: false }

/** Client-side preview of the rules the server checks (the server stays authoritative: block list, personal words, history). */
export function passwordChecks(value: string, rules: PasswordRules): { code: PasswordCode; met: boolean }[] {
  const checks: { code: PasswordCode; met: boolean }[] = [{ code: 'password_too_short', met: [...value].length >= rules.minLength }]
  if (rules.maxLength) checks.push({ code: 'password_too_long', met: [...value].length <= rules.maxLength })
  if (rules.requireUppercase) checks.push({ code: 'password_uppercase_required', met: /\p{Lu}/u.test(value) })
  if (rules.requireLowercase) checks.push({ code: 'password_lowercase_required', met: /\p{Ll}/u.test(value) })
  if (rules.requireDigit) checks.push({ code: 'password_digit_required', met: /\p{Nd}/u.test(value) })
  if (rules.requireSymbol) checks.push({ code: 'password_symbol_required', met: /[^\p{L}\p{Nd}\s]/u.test(value) })
  checks.push({ code: 'password_control_character', met: !/\p{Cc}/u.test(value) })
  return checks
}

/** The 403 code every write returns while a read-only impersonation session is active. */
export const IMPERSONATION_READ_ONLY = 'impersonation_read_only'
