import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, render, screen } from '@testing-library/react'
import { installSessionKeeper, preserveVisibleDraft, resetSessionKeeperForTests, restorePreservedDraft, SESSION_EXPIRED_EVENT } from './session-keeper'
import { SessionExpiredNotice } from './SessionExpiredNotice'

// U-03 (PO UAT 05.12.2026, B-02/B-18): one recovery attempt on 401, a clear "session ended" notice, and the draft kept.
const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
describe('session keeper', () => {
  let dispose: () => void = () => undefined
  beforeEach(() => resetSessionKeeperForTests())
  afterEach(() => dispose())

  it('resends a request once when the session is still valid', async () => {
    const calls: string[] = []
    let first = true
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
      const url = String(input); calls.push(url)
      if (url.endsWith('/auth/session')) return json(200, { authenticated: true })
      if (first) { first = false; return json(401, {}) }
      return json(200, { ok: true })
    }))
    dispose = installSessionKeeper()
    const response = await window.fetch('/api/v1/defects?vessel=x')
    expect(response.status).toBe(200)
    expect(calls).toEqual(['/api/v1/defects?vessel=x', '/api/v1/auth/session', '/api/v1/defects?vessel=x'])
  })

  it('never tells an anonymous visitor that a session ended', async () => {
    sessionStorage.removeItem('poseidon.signin-gate.session')
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => String(input).endsWith('/auth/session') ? json(200, { authenticated: false, setupRequired: true }) : json(401, {})))
    dispose = installSessionKeeper()
    const heard = vi.fn(); window.addEventListener(SESSION_EXPIRED_EVENT, heard)
    expect((await window.fetch('/api/v1/tenant-branding')).status).toBe(401)
    expect(heard).not.toHaveBeenCalled()
    window.removeEventListener(SESSION_EXPIRED_EVENT, heard)
  })

  it('announces the end of the session once and keeps the visible fields', async () => {
    sessionStorage.setItem('poseidon.signin-gate.session', '1')
    vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => String(input).endsWith('/auth/session') ? json(200, { authenticated: false }) : json(401, {})))
    dispose = installSessionKeeper()
    render(<main><form><input id="defect-title" defaultValue="Ana makine sızıntısı"/><input type="password" id="secret" defaultValue="x"/></form></main>)
    const heard = vi.fn(); window.addEventListener(SESSION_EXPIRED_EVENT, heard)
    const response = await window.fetch('/api/v1/defects?vessel=x', { method: 'PUT', body: '{}' })
    expect(response.status).toBe(401)
    await window.fetch('/api/v1/defects?vessel=x')
    expect(heard).toHaveBeenCalledOnce()
    const kept = JSON.parse(sessionStorage.getItem('poseidon.session-draft.v1')!)
    expect(kept.fields).toEqual([{ k: '#defect-title', v: 'Ana makine sızıntısı' }])
    window.removeEventListener(SESSION_EXPIRED_EVENT, heard)
  })

  it('restores the kept fields on the same address after sign-in', async () => {
    render(<main><input id="note" defaultValue="taslak"/></main>)
    preserveVisibleDraft()
    ;(document.getElementById('note') as HTMLInputElement).value = ''
    await expect(restorePreservedDraft(200)).resolves.toBe(true)
    expect((document.getElementById('note') as HTMLInputElement).value).toBe('taslak')
    expect(sessionStorage.getItem('poseidon.session-draft.v1')).toBeNull()
  })

  it('shows the session-ended dialog with a sign-in link back to the page', async () => {
    window.history.replaceState(null, '', '/app/defects/abc')
    render(<SessionExpiredNotice/>)
    act(() => { window.dispatchEvent(new CustomEvent(SESSION_EXPIRED_EVENT)) })
    expect(await screen.findByText('Oturum sona erdi')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Yeniden giriş yap' })).toHaveAttribute('href', '/api/v1/auth/login?returnUrl=%2Fapp%2Fdefects%2Fabc')
  })
})
