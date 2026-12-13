import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { OfflinePolicySettingsWorkspace } from './OfflinePolicySettingsWorkspace'
import { decodeOfflinePolicySettings, offlinePolicyModules, proposalDraft, proposalErrors, type OfflineModuleSetting } from './offline-policy-settings-api'
import { menuPlace } from './menu-v2'
import { visibleSettings } from './SettingsNav'

// OFF-09: Altyapı › Çevrimdışı politikalar. Mocked API only; synthetic ids, no credential exists, nothing is a real approval.
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const hash = 'a'.repeat(64)
const setting = (module: string, enabled = false, patch: Partial<OfflineModuleSetting> = {}) =>
  ({ module, enabled, leaseSeconds: null, quota: null, classificationReference: enabled ? 'KURGUSAL-SINIF' : null, ...patch })
const row = (module: string, patch: Record<string, unknown> = {}) => ({ module, operatorAvailable: module === 'crew-watch' || module === 'work-order',
  operatorLeaseSeconds: module === 'crew-watch' || module === 'work-order' ? 3600 : null, operatorQuota: module === 'crew-watch' ? 8 : null, maxLeaseSeconds: 86400,
  minQuota: ['tug-plan', 'certificate-snapshot', 'document-shelf'].includes(module) ? null : module === 'tug-operations' ? 1 : 2,
  maxQuota: ['tug-plan', 'certificate-snapshot', 'document-shelf'].includes(module) ? null : module === 'tug-operations' ? 16 : 128,
  approved: null, effectiveEnabled: module === 'crew-watch' || module === 'work-order', effectiveLeaseSeconds: module === 'crew-watch' || module === 'work-order' ? 3600 : null,
  effectiveQuota: module === 'crew-watch' ? 8 : null, source: 'OPERATOR', ...patch })
const revision = (patch: Record<string, unknown> = {}) => ({ id: '11111111-1111-4111-8111-111111111111', revision: 1, version: 42, state: 'PROPOSED',
  content: { modules: offlinePolicyModules.map(m => setting(m, m === 'crew-watch', m === 'crew-watch' ? { leaseSeconds: 1800 } : {})) }, hash,
  proposalReason: 'KURGUSAL öneri gerekçesi', proposedAt: '2026-12-13T08:00:00Z', proposedByMe: false, decidedAt: null, decisionReason: null, decidedByMe: false,
  supersededAt: null, provenance: 'UserDeclaredUnverified', canApprove: true, canReject: true, canWithdraw: false, approveBlockedReason: null, ...patch })
const settings = (patch: Record<string, unknown> = {}) => ({ modules: offlinePolicyModules.map(m => row(m)), approved: null, pending: null, history: [],
  canPropose: true, canApprove: true, serverTime: '2026-12-13T09:00:00Z', ...patch })

const fetcher = vi.fn()
let reply: () => Response
const posts: { url: string; body: Record<string, unknown>; headers: Record<string, string> }[] = []
beforeEach(async () => {
  await changeAppLanguage('tr', false)
  reply = () => json(settings())
  posts.length = 0
  fetcher.mockReset()
  fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false,
      actorId: '44444444-4444-4444-8444-444444444444', tenantId: '55555555-5555-4555-8555-555555555555', csrfToken: 'synthetic-only' })
    if (url.endsWith('/workspace')) return json({ destinations: [{ key: 'offline-policy-settings', href: '/app/offline-policy-settings' }], canSearch: false, canWriteRegulatory: false })
    if (init?.method === 'POST') {
      posts.push({ url, body: JSON.parse(String(init.body)), headers: init.headers as Record<string, string> })
      if (url.endsWith('/decision')) {
        const decision = posts.at(-1)!.body.decision
        if (decision === 'APPROVE' && posts.at(-1)!.body.reason === 'KURGUSAL kendi onayım') return json({ code: 'separation_of_duties' }, 403)
        return json(revision({ state: decision === 'APPROVE' ? 'APPROVED' : 'REJECTED', decidedAt: '2026-12-13T09:05:00Z', decisionReason: 'x'.repeat(12), decidedByMe: true,
          canApprove: false, canReject: false }))
      }
      return json(revision({ proposedByMe: true, canApprove: false, canReject: false, canWithdraw: true, approveBlockedReason: 'separation_of_duties' }))
    }
    if (url.endsWith('/offline-policy-settings')) return reply()
    return json({}, 404)
  })
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('offline policy settings contract', () => {
  it('decodes the closed module list and fails closed on an unknown module, an impossible effective state or an open proposal with a decision', () => {
    const decoded = decodeOfflinePolicySettings(settings({ pending: revision() }))
    expect(decoded.modules.map(m => m.module)).toEqual([...offlinePolicyModules])
    expect(decoded.pending?.canApprove).toBe(true)
    expect(() => decodeOfflinePolicySettings(settings({ modules: [...settings().modules].reverse() }))).toThrow()
    expect(() => decodeOfflinePolicySettings(settings({ modules: settings().modules.slice(1) }))).toThrow()
    // Effective "on" while the operator has it off is impossible and never rendered as open.
    expect(() => decodeOfflinePolicySettings(settings({ modules: offlinePolicyModules.map(m => m === 'tug-plan' ? row(m, { effectiveEnabled: true, effectiveLeaseSeconds: 600 }) : row(m)) }))).toThrow()
    expect(() => decodeOfflinePolicySettings(settings({ modules: offlinePolicyModules.map(m => m === 'crew-watch' ? row(m, { effectiveLeaseSeconds: 172800 }) : row(m)) }))).toThrow()
    expect(() => decodeOfflinePolicySettings(settings({ pending: revision({ decidedAt: '2026-12-13T09:00:00Z' }) }))).toThrow()
    expect(() => decodeOfflinePolicySettings(settings({ pending: revision({ state: 'APPROVED', decidedAt: '2026-12-13T09:00:00Z' }) }))).toThrow()
    expect(() => decodeOfflinePolicySettings(settings({ approved: revision() }))).toThrow()
    expect(() => decodeOfflinePolicySettings({ ...settings(), extra: 1 })).toThrow()
    expect(() => decodeOfflinePolicySettings(settings({ pending: revision({ content: { modules: [setting('ship-to-shore')] } }) }))).toThrow()
  })

  it('drafts a proposal from the approved table or every module closed, and mirrors the server rules', () => {
    const empty = decodeOfflinePolicySettings(settings())
    expect(proposalDraft(empty).every(r => !r.enabled && r.leaseSeconds === null)).toBe(true)
    const draft = proposalDraft(empty).map(r => r.module === 'crew-watch' ? { ...r, enabled: true } : r)
    expect(proposalErrors(draft, empty.modules, 'KURGUSAL gerekçe')).toEqual({ 'modules[0].classificationReference': 'required' })
    const filled = draft.map(r => r.module === 'crew-watch' ? { ...r, classificationReference: 'KURGUSAL', leaseSeconds: 86460 } : r.module === 'tug-plan' ? { ...r, quota: 3 } : r)
    expect(proposalErrors(filled, empty.modules, 'kısa')).toEqual({ 'modules[0].leaseSeconds': 'out_of_range', 'modules[1].quota': 'not_allowed', reason: 'invalid_reason' })
  })

  it('places the page in Altyapı under system definitions and in the settings hub', () => {
    const place = menuPlace('offline-policy-settings')!
    expect(place.section.key).toBe('settings'); expect(place.view.placement).toBe('tab')
    expect(visibleSettings(new Set(['offline-policy-settings'])).flatMap(c => c.items).map(i => i.id)).toEqual(['offline-policy-settings'])
  })
})

describe('offline policy settings page', () => {
  it('opens on the module grid with operator, customer and effective columns; open is never the success tone', async () => {
    history.replaceState(null, '', '/app/offline-policy-settings')
    render(<OfflinePolicySettingsWorkspace/>)
    const grid = await screen.findByRole('table')
    expect(within(grid).getByText('Personel vardiya grubu')).toBeInTheDocument()
    expect(screen.getByTestId('offline-policy-approved')).toHaveTextContent('Onaylı müşteri ayarı yok')
    const open = grid.querySelectorAll('[data-effective="open"]')
    expect(open).toHaveLength(2)
    for (const badge of open) expect(badge).toHaveAttribute('data-tone', 'info')
    expect(grid.querySelectorAll('[data-effective="closed"]')).toHaveLength(9)
    expect(screen.getByRole('button', { name: 'Değişiklik öner' })).toBeEnabled()
  }, 20000)

  it('a proposal form needs a reason and a reference for an enabled module, then posts the complete table with its own key', async () => {
    history.replaceState(null, '', '/app/offline-policy-settings/new')
    render(<OfflinePolicySettingsWorkspace/>)
    const form = await screen.findByTestId('offline-policy-proposal')
    await userEvent.click(within(form).getByRole('checkbox', { name: 'Çevrimdışı açık: Personel vardiya grubu' }))
    await userEvent.click(within(form).getByRole('button', { name: 'Öneriyi gönder' }))
    expect(screen.getByTestId('offline-policy-failure')).toHaveTextContent('İşaretli alanları düzeltin.')
    expect(within(form).getByText('Açık modül için referans zorunlu.')).toBeInTheDocument()
    expect(posts).toHaveLength(0)
    await userEvent.type(within(form).getByRole('textbox', { name: 'Alan sınıflandırma referansı: Personel vardiya grubu' }), 'KURGUSAL-SINIF-01')
    await userEvent.type(within(form).getByRole('textbox', { name: 'Kira süresi (dk): Personel vardiya grubu' }), '30')
    await userEvent.type(within(form).getByLabelText('Değişiklik gerekçesi'), 'KURGUSAL vardiya değişikliği')
    await userEvent.click(within(form).getByRole('button', { name: 'Öneriyi gönder' }))
    expect(posts).toHaveLength(1)
    const sent = posts[0]
    expect(sent.url).toMatch(/\/api\/v1\/offline-policy-settings$/)
    expect(sent.headers['X-CSRF-TOKEN']).toBe('synthetic-only'); expect(sent.headers['Idempotency-Key']).toBe(sent.body.id)
    const modules = (sent.body.content as { modules: OfflineModuleSetting[] }).modules
    expect(modules.map(m => m.module)).toEqual([...offlinePolicyModules])
    expect(modules[0]).toEqual({ module: 'crew-watch', enabled: true, leaseSeconds: 1800, quota: null, classificationReference: 'KURGUSAL-SINIF-01' })
    expect(modules.slice(1).every(m => !m.enabled)).toBe(true)
    expect(sent.body.expectedApprovedVersion).toBeNull()
  }, 30000)

  it('shows a pending proposal of the caller with a clear self-approval block and only a withdraw action', async () => {
    reply = () => json(settings({ pending: revision({ proposedByMe: true, canApprove: false, canReject: false, canWithdraw: true, approveBlockedReason: 'separation_of_duties' }) }))
    history.replaceState(null, '', '/app/offline-policy-settings')
    render(<OfflinePolicySettingsWorkspace/>)
    const pending = await screen.findByTestId('offline-policy-pending')
    expect(screen.getByTestId('offline-policy-self-approval')).toHaveTextContent('Kendi önerinizi onaylayamaz veya reddedemezsiniz')
    expect(within(pending).queryByRole('button', { name: 'Onayla' })).toBeNull()
    expect(within(pending).queryByRole('button', { name: 'Reddet' })).toBeNull()
    expect(within(pending).getByRole('button', { name: 'Geri çek' })).toBeEnabled()
    expect(screen.getByRole('button', { name: 'Değişiklik öner' })).toBeDisabled()
  }, 20000)

  it('another person approves with a reason against the reviewed hash; a server self-approval refusal is explained', async () => {
    reply = () => json(settings({ pending: revision() }))
    history.replaceState(null, '', '/app/offline-policy-settings')
    render(<OfflinePolicySettingsWorkspace/>)
    const pending = await screen.findByTestId('offline-policy-pending')
    await userEvent.click(within(pending).getByRole('button', { name: 'Onayla' }))
    expect(within(pending).getByRole('alert')).toHaveTextContent('Gerekçe en az 10 karakter olmalı.')
    expect(posts).toHaveLength(0)
    await userEvent.type(within(pending).getByLabelText('Karar gerekçesi'), 'KURGUSAL kendi onayım')
    await userEvent.click(within(pending).getByRole('button', { name: 'Onayla' }))
    expect(within(pending).getByRole('alert')).toHaveTextContent('Kendi önerinizi onaylayamaz veya reddedemezsiniz')
    expect(posts[0].body).toMatchObject({ expectedVersion: 42, contentHash: hash, decision: 'APPROVE' })
    expect(posts[0].url).toMatch(/offline-policy-settings\/11111111-1111-4111-8111-111111111111\/decision$/)
  }, 30000)

  it('keeps access denial apart from a read failure and offers a retry only for the failure', async () => {
    reply = () => json({ code: 'permission_denied' }, 403)
    history.replaceState(null, '', '/app/offline-policy-settings')
    const { unmount } = render(<OfflinePolicySettingsWorkspace/>)
    expect(await screen.findByText('Bu sayfayı görme yetkiniz yok.')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Yeniden dene' })).toBeNull()
    unmount()
    reply = () => json({ ...settings(), modules: [] })
    render(<OfflinePolicySettingsWorkspace/>)
    expect(await screen.findByText('Çevrimdışı politikalar okunamadı.')).toBeInTheDocument()
    reply = () => json(settings())
    await userEvent.click(screen.getByRole('button', { name: 'Yeniden dene' }))
    expect(await screen.findByRole('table')).toBeInTheDocument()
  }, 20000)
})
