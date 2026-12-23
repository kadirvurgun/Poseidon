// U-03 (PO UAT 05.12.2026, B-02/B-18): the session no longer ends in the middle of active work, and when it does end the
// user is told so instead of seeing "Record could not be loaded / Retry".
//
// The web session is a server cookie (BFF; no token reaches the browser). The server keeps it alive with a sliding
// idle window (FoundationIdentity). Here, in the page:
// 1. keep-alive: while the user is actually working (keys, pointer) and no API call happened for a while, one light
//    session read renews the sliding window; an idle tab is left to expire.
// 2. 401 handling: one session probe; if the session is still valid the same request is sent once more (a GET or a
//    request whose body can be resent unchanged — commands keep their Idempotency-Key header, so a replay cannot
//    create a second record). If the session is gone, every subscriber is told once ("session ended").
// 3. draft keeping: before sign-in, the visible form fields of this page are copied to sessionStorage (this tab only,
//    30 minutes, never passwords, files or hidden fields) and written back after the user returns to the same address.
import { signInPath } from '../identity/identity-http'

export const SESSION_EXPIRED_EVENT = 'poseidon:session-expired'
const draftKey = 'poseidon.session-draft.v1'
const draftLifetimeMs = 30 * 60 * 1000
const keepAliveGapMs = 10 * 60 * 1000
const activityWindowMs = 5 * 60 * 1000

let expired = false
let lastApiAt = Date.now()
let lastActivityAt = Date.now()
let originalFetch: typeof fetch | null = null
let probe: Promise<boolean> | null = null

export function isSessionExpired(): boolean { return expired }
export function resetSessionKeeperForTests(): void { expired = false; probe = null; lastApiAt = Date.now(); lastActivityAt = Date.now() }

function apiPath(input: RequestInfo | URL): string | null {
  try {
    const raw = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url
    const url = new URL(raw, window.location.origin)
    return url.origin === window.location.origin && url.pathname.startsWith('/api/v1/') ? url.pathname : null
  } catch { return null }
}
// IDENTITY-LOCAL-01: every auth/* route (sign-in steps answer 401 sign_in_failed/mfa_failed by design) and the anonymous invitation routes.
const exempt = (path: string) => /^\/api\/v1\/auth\//.test(path) || path.startsWith('/api/v1/invitations/')

function resendable(input: RequestInfo | URL, init?: RequestInit): boolean {
  const method = (init?.method ?? (input instanceof Request ? input.method : 'GET')).toUpperCase()
  if (method === 'GET' || method === 'HEAD') return true
  // A string/absent body can be sent again byte for byte; streams and forms cannot.
  return !(input instanceof Request) && (init?.body === undefined || init.body === null || typeof init.body === 'string')
}

async function sessionStillValid(base: typeof fetch): Promise<boolean> {
  probe ??= base('/api/v1/auth/session', { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' } })
    .then(async response => {
      if (!response.ok) return false
      const body = await response.json() as { authenticated?: unknown; setupRequired?: unknown }
      return body.authenticated === true || body.setupRequired === true
    })
    .catch(() => true) // Unknown (offline, proxy error) is not proof that the session ended.
    .finally(() => { setTimeout(() => { probe = null }, 0) })
  return probe
}

export function announceSessionExpired(): void {
  if (expired) return
  expired = true
  preserveVisibleDraft()
  window.dispatchEvent(new CustomEvent(SESSION_EXPIRED_EVENT))
}

/** Wraps window.fetch once. Pages keep their own fetch calls; tests stub fetch without this wrapper. */
export function installSessionKeeper(): () => void {
  if (originalFetch) return () => undefined
  const base = window.fetch.bind(window)
  originalFetch = window.fetch
  const wrapped: typeof fetch = async (input, init) => {
    const path = apiPath(input)
    if (!path) return base(input, init)
    lastApiAt = Date.now()
    const response = await base(input, init)
    if (response.status !== 401 || exempt(path)) return response
    if (await sessionStillValid(base)) {
      if (!resendable(input, init)) return response
      const again = await base(input, init)
      if (again.status !== 401) return again
    }
    // Only a person who signed in in this tab can lose a session. An anonymous visitor (sign-in page, federation not
    // configured, a shell read before sign-in) gets the 401 as an answer, never the "session ended" dialog.
    if (wasSignedIn()) announceSessionExpired()
    return response
  }
  window.fetch = wrapped
  const active = () => { lastActivityAt = Date.now() }
  const events = ['keydown', 'pointerdown', 'input', 'wheel'] as const
  for (const name of events) window.addEventListener(name, active, { passive: true, capture: true })
  const timer = window.setInterval(() => {
    const now = Date.now()
    if (expired || document.visibilityState === 'hidden' || navigator.onLine === false) return
    if (now - lastActivityAt > activityWindowMs || now - lastApiAt < keepAliveGapMs) return
    lastApiAt = now
    void base('/api/v1/auth/session', { credentials: 'same-origin', cache: 'no-store', headers: { Accept: 'application/json' } })
      .then(async response => {
        if (!response.ok) return
        const body = await response.json() as { authenticated?: unknown; setupRequired?: unknown }
        if (body.authenticated === false && body.setupRequired !== true && wasSignedIn()) announceSessionExpired()
      }).catch(() => undefined)
  }, 60 * 1000)
  return () => {
    window.clearInterval(timer)
    for (const name of events) window.removeEventListener(name, active, { capture: true })
    if (originalFetch) window.fetch = originalFetch
    originalFetch = null
  }
}
function wasSignedIn() { try { return sessionStorage.getItem('poseidon.signin-gate.session') === '1' } catch { return false } }

/** The sign-in address that brings the user back to this page. */
export function reauthenticateHref(): string {
  const here = window.location.pathname + window.location.search
  const target = here === '/app' || here.startsWith('/app/') || here.startsWith('/app?') ? here : '/app'
  return signInPath(target.length <= 500 && !target.includes('%') ? target : window.location.pathname)
}

// ---- draft keeping
type FieldValue = { k: string; v: string | boolean }
type DraftEnvelope = { path: string; savedAt: number; fields: FieldValue[] }
const skipped = new Set(['password', 'file', 'hidden', 'submit', 'button', 'reset', 'image'])

function fieldKey(element: HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement, index: number): string {
  const form = element.form, formIndex = form ? Array.from(document.forms).indexOf(form) : -1
  return element.id ? '#' + element.id : `${formIndex}/${element.name || element.getAttribute('aria-label') || ''}/${index}`
}
function editableFields(): (HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement)[] {
  return Array.from(document.querySelectorAll<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>('main input, main select, main textarea'))
    .filter(element => !element.disabled && !(element instanceof HTMLInputElement && skipped.has(element.type)) && element.getAttribute('autocomplete') !== 'off-draft')
}
/** Copies the current page's editable field values to this tab's sessionStorage. */
export function preserveVisibleDraft(): void {
  try {
    const fields = editableFields().map((element, index): FieldValue | null => {
      const value = element instanceof HTMLInputElement && (element.type === 'checkbox' || element.type === 'radio') ? element.checked : element.value
      return value === '' || value === false ? null : { k: fieldKey(element, index), v: value }
    }).filter((field): field is FieldValue => field !== null)
    if (!fields.length) return
    const envelope: DraftEnvelope = { path: window.location.pathname + window.location.search, savedAt: Date.now(), fields }
    sessionStorage.setItem(draftKey, JSON.stringify(envelope))
  } catch { /* storage full or blocked: the notice still tells the user to sign in */ }
}
export function discardPreservedDraft(): void { try { sessionStorage.removeItem(draftKey) } catch { /* nothing kept */ } }
function readDraft(): DraftEnvelope | null {
  try {
    const raw = sessionStorage.getItem(draftKey)
    if (!raw) return null
    const value = JSON.parse(raw) as DraftEnvelope
    if (!value || typeof value.path !== 'string' || !Array.isArray(value.fields) || Date.now() - value.savedAt > draftLifetimeMs) { discardPreservedDraft(); return null }
    return value
  } catch { discardPreservedDraft(); return null }
}
const setters = {
  input: Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')?.set,
  select: Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'value')?.set,
  textarea: Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype, 'value')?.set,
}
function apply(draft: DraftEnvelope): number {
  const byKey = new Map(draft.fields.map(field => [field.k, field.v]))
  let applied = 0
  editableFields().forEach((element, index) => {
    const value = byKey.get(fieldKey(element, index))
    if (value === undefined) return
    if (element instanceof HTMLInputElement && (element.type === 'checkbox' || element.type === 'radio')) {
      if (element.checked !== value) element.click()
    } else if (typeof value === 'string' && element.value !== value) {
      // React-controlled fields listen to the native input event after the prototype setter.
      const set = element instanceof HTMLSelectElement ? setters.select : element instanceof HTMLTextAreaElement ? setters.textarea : setters.input
      set?.call(element, value)
      element.dispatchEvent(new Event(element instanceof HTMLSelectElement ? 'change' : 'input', { bubbles: true }))
    }
    applied++
  })
  return applied
}
/**
 * After sign-in on the same address: waits (up to 20 s) for the page's fields to render and writes the kept values back.
 * Resolves true when at least one field was restored; the kept draft is removed either way once applied or expired.
 */
export function restorePreservedDraft(timeoutMs = 20000): Promise<boolean> {
  const draft = readDraft()
  if (!draft || draft.path !== window.location.pathname + window.location.search) return Promise.resolve(false)
  return new Promise(resolve => {
    let done = false
    const finish = (restored: boolean) => { if (done) return; done = true; observer.disconnect(); clearTimeout(timer); if (restored) discardPreservedDraft(); resolve(restored) }
    const attempt = () => { const wanted = draft.fields.length, matched = apply(draft); if (matched > 0 && matched >= Math.min(wanted, editableFields().length)) finish(true) }
    const observer = new MutationObserver(attempt)
    const timer = setTimeout(() => finish(apply(draft) > 0), timeoutMs)
    observer.observe(document.body, { childList: true, subtree: true })
    attempt()
  })
}
