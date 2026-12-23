import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { runInNewContext } from 'node:vm'
import { describe, expect, it, vi } from 'vitest'

// NP-07: the push handlers of the one service worker. The notification names only the kind and opens the person's inbox; the fetch
// and cache rules of the offline shell are untouched (offline-shell-build.test.ts).
type Listener = (event: Record<string, unknown>) => void
function worker(language = 'tr-TR', windows: { url: string; focus: () => Promise<void>; navigate: (u: string) => Promise<void> }[] = []) {
  const listeners = new Map<string, Listener>()
  const showNotification = vi.fn(async () => undefined), openWindow = vi.fn(async () => undefined), matchAll = vi.fn(async () => windows)
  runInNewContext(readFileSync(resolve(__dirname, '../public/offline-shell.js'), 'utf8'), {
    self: { location: { origin: 'https://poseidon.test' }, navigator: { language }, registration: { showNotification }, clients: { matchAll, openWindow },
      addEventListener: (name: string, callback: Listener) => listeners.set(name, callback) },
    caches: {}, fetch: () => undefined, URL, crypto: {}, Response,
  })
  async function fire(name: string, event: Record<string, unknown>) {
    let pending: Promise<unknown> | undefined
    listeners.get(name)!({ ...event, waitUntil: (p: Promise<unknown>) => { pending = p } })
    await pending
  }
  return { listeners, fire, showNotification, openWindow }
}
const data = (value: unknown) => ({ data: { json: () => value } })

describe('web push in the offline shell worker', () => {
  it('shows only "open POSEIDON" and the kind, in Turkish or English', async () => {
    const w = worker()
    await w.fire('push', data({ v: 1, kind: 'DUE_NOTICE', vessel: 'FICTIONAL', record: 'x' }))
    expect(w.showNotification).toHaveBeenCalledWith('POSEIDON', expect.objectContaining({ body: expect.stringContaining("POSEIDON'u açın"), tag: 'poseidon-due_notice', data: { url: '/app/approval-inbox' } }))
    const shown = JSON.stringify(w.showNotification.mock.calls)
    expect(shown).not.toContain('FICTIONAL')
    const en = worker('en-GB'); await en.fire('push', data({ v: 1, kind: 'INBOX' }))
    expect(en.showNotification).toHaveBeenCalledWith('POSEIDON', expect.objectContaining({ body: 'There is something new in your inbox. Open POSEIDON to see it.' }))
  })
  it('treats an unknown or unreadable message as an inbox item, never as anything more', async () => {
    const w = worker('en')
    await w.fire('push', data({ v: 1, kind: 'RELEASE' }))
    await w.fire('push', { data: { json: () => { throw new Error('bad') } } })
    await w.fire('push', { data: null })
    expect(w.showNotification.mock.calls.map(c => (c as unknown as [string, { tag: string }])[1].tag)).toEqual(['poseidon-inbox', 'poseidon-inbox', 'poseidon-inbox'])
  })
  it('opens the inbox in an open window of the app or in a new one', async () => {
    const focus = vi.fn(async () => undefined), navigate = vi.fn(async () => undefined), close = vi.fn()
    const open = worker('tr', [{ url: 'https://elsewhere.test/', focus, navigate }, { url: 'https://poseidon.test/app/today', focus, navigate }])
    await open.fire('notificationclick', { notification: { close } })
    expect(close).toHaveBeenCalled(); expect(focus).toHaveBeenCalledTimes(1); expect(navigate).toHaveBeenCalledWith('/app/approval-inbox'); expect(open.openWindow).not.toHaveBeenCalled()
    const none = worker(); await none.fire('notificationclick', { notification: { close } })
    expect(none.openWindow).toHaveBeenCalledWith('/app/approval-inbox')
  })
})
