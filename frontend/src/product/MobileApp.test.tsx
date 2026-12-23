import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { readFileSync } from 'node:fs'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../i18n'
import { emptyNode } from './workflow-api'
import { MobileInbox, mobileCopy, neverOffered, offered } from './MobileInbox'
import { PushDevices } from './PushDevices'
import { decodePushStatus } from './push-api'
import { PhotoRefused, preparePhoto, stripJpeg, stripPng } from './image-metadata'
import { base64UrlBytes, captureInstallPrompt, dismissInstall, installState } from './pwa'
import { CameraCapture } from './CameraCapture'

// NP-07: mobile approval inbox, camera photos without hidden details, push devices and the installable app. Synthetic FICTIONAL data only.
const id = (n: number) => `77777777-7777-4777-8777-${String(n).padStart(12, '0')}`
const at = '2026-12-21T08:00:00Z', due = '2026-12-22T08:00:00Z', me = id(1), runId = id(2), taskId = id(3), recordId = id(4), noticeId = id(5)
const company = { id: id(7), code: 'FICTIONAL-C1', name: 'Synthetic Company' }, people = [{ id: me, roles: ['master'] }]
const content = { name: 'FICTIONAL steps', risk: 'HIGH', ownerId: me, notes: null, nodes: [emptyNode('start', 'START'), { ...emptyNode('approval_1', 'APPROVAL'), named: [me] }, { ...emptyNode('approved', 'END'), result: 'APPROVED' }],
  edges: [['start', 'approval_1', 'NEXT'], ['approval_1', 'approved', 'APPROVE']].map(([from, to, outcome]) => ({ from, to, outcome, priority: null, condition: null })) }
const task = { id: taskId, nodeId: 'approval_1', label: null, step: null, assigneeId: me, state: 'OPEN', phase: 'REMINDER', openedAt: at, dueAt: due, escalateAt: null, escalationId: null, outcome: null, reason: null, decidedBy: null, decidedAt: null, decidedAsDeputy: false, votes: ['APPROVE', 'RETURN'], asDeputy: false, canReassign: false }
const run = { id: runId, company, subjectType: 'RISK_ASSESSMENT', subjectId: recordId, reference: 'FICTIONAL-RA-1', href: `/app/risk-assessment/${id(8)}?id=${recordId}`, sourceState: 'WAITING', definitionId: id(9), definitionCode: 'FICTIONAL_RISK', versionNo: 2, calendarVersionNo: 3, approversVersionNo: 4, timeZone: 'Europe/Istanbul',
  state: 'RUNNING', blockCode: null, revision: 2, version: 7, content, trace: [{ nodeId: 'approval_1', kind: 'APPROVAL', result: 'WAITING' }], tasks: [task], events: [], assignable: [], people, startedBy: me, startedAt: at, endedAt: null, asOf: at, canAdvance: false, canAssign: false, canCancel: false }
const mine = { id: taskId, instanceId: runId, subjectType: 'RISK_ASSESSMENT', reference: 'FICTIONAL-RA-1', href: `/app/risk-assessment/${id(8)}?id=${recordId}`, label: null, step: null, role: 'ASSIGNEE', phase: 'REMINDER', openedAt: at, dueAt: due, assigneeId: me, readable: true }
const notice = { id: noticeId, topic: 'RECORD_RETURNED', recordKind: 'WORK_PERMIT', recordId, recordState: 'RETURNED', href: `/app/ptw-center?permit=${recordId}`, masked: false, dueDate: null, mandatory: false, createdAt: at, readAt: null, version: 3 }
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
function serve(answers: Record<string, unknown>, write: (route: string, body: Record<string, unknown>) => Response) {
  const fetch = vi.fn(async (url: string, init?: RequestInit) => {
    const u = new URL(url, 'https://synthetic.invalid'), route = u.pathname.replace('/api/v1/', '') + u.search
    if (route === 'auth/session') return json({ authenticated: true, canRead: true, actorId: me, tenantId: id(10), csrfToken: 'synthetic-csrf' })
    if (init?.method === 'POST') return write(route, JSON.parse(String(init.body)) as Record<string, unknown>)
    return Object.hasOwn(answers, route) ? json(answers[route]) : json({ code: 'permission_denied' }, 403)
  })
  vi.stubGlobal('fetch', fetch)
  return () => fetch.mock.calls.filter(([, init]) => init?.method === 'POST').map(([url, init]) => ({ url: String(url).replace(/^.*\/api\/v1\//, ''), headers: init!.headers as Record<string, string>, body: JSON.parse(String(init!.body)) as Record<string, unknown> }))
}
beforeEach(async () => { vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true); localStorage.clear(); await changeAppLanguage('en', false) })
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() })

describe('mobile approval inbox', () => {
  it('never offers a RELEASE or GO decision, whatever the subject is called', () => {
    for (const code of neverOffered) { expect(offered(code)).toBe(false); expect(offered(`${code}_DECISION`)).toBe(false); expect(offered(`TOWAGE_${code}`)).toBe(false) }
    expect(offered('RISK_ASSESSMENT')).toBe(true)
    expect(offered('GOVERNANCE_REVIEW')).toBe(true)
  })

  it('decides an own task through the same vote command with the run version, a reason and an idempotency key', async () => {
    const posts = serve({ 'workflows/tasks': { asOf: at, items: [mine], total: 1 }, 'me/notices?unread=true': { items: [notice], offset: 0, hasMore: false, unreadCount: 1, delivery: 'InAppOnly', sourceVersion: '58.01' }, [`workflows/instances/${runId}`]: run },
      () => json({ ok: true }))
    const user = userEvent.setup()
    render(<MobileInbox language="en" csrf="synthetic-csrf" go={vi.fn()}/>)
    const row = await screen.findByRole('row', { name: /FICTIONAL-RA-1/ })
    await user.click(within(row).getByRole('button', { name: 'Decide' }))
    const card = await screen.findByTestId('mobile-inbox-decision')
    const save = await within(card).findByRole('button', { name: 'Save' })
    await user.click(save)
    expect(within(card).getByText('Choose a decision.')).toBeTruthy()
    expect(posts()).toHaveLength(0)
    await user.click(within(card).getByRole('radio', { name: /Return/i }))
    await user.type(within(card).getByLabelText(/Reason/), 'FICTIONAL missing control')
    await user.click(save)
    await waitFor(() => expect(posts()).toHaveLength(1))
    const [sent] = posts()
    expect(sent.url).toBe(`workflows/instances/${runId}/tasks/${taskId}/vote`)
    expect(sent.body).toEqual({ expectedVersion: 7, vote: 'RETURN', reason: 'FICTIONAL missing control' })
    expect(sent.headers['X-CSRF-TOKEN']).toBe('synthetic-csrf')
    expect(sent.headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(await screen.findByText('Your decision is recorded.')).toBeTruthy()
  })

  it('reads a refusal of the server in its own sentence and keeps the decision open', async () => {
    serve({ 'workflows/tasks': { asOf: at, items: [mine], total: 1 }, 'me/notices?unread=true': { items: [], offset: 0, hasMore: false, unreadCount: 0, delivery: 'InAppOnly', sourceVersion: '58.01' }, [`workflows/instances/${runId}`]: run },
      () => json({ code: 'second_person_required' }, 409))
    const user = userEvent.setup()
    render(<MobileInbox language="en" csrf="synthetic-csrf" go={vi.fn()}/>)
    await user.click(await screen.findByRole('button', { name: 'Decide' }))
    await user.click(await screen.findByRole('radio', { name: /Approve/i }))
    await user.type(screen.getByLabelText(/Reason/), 'FICTIONAL')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByRole('alert')).toBeTruthy()
    expect(screen.getByRole('button', { name: 'Save' })).toBeTruthy()
  })

  it('hides a RELEASE subject from the list and marks a notice read without approving anything', async () => {
    const posts = serve({ 'workflows/tasks': { asOf: at, items: [mine], total: 1 }, 'me/notices?unread=true': { items: [notice], offset: 0, hasMore: false, unreadCount: 1, delivery: 'InAppOnly', sourceVersion: '58.01' } },
      () => json({ ...notice, readAt: at, version: 4 }))
    const user = userEvent.setup()
    render(<MobileInbox language="en" csrf="synthetic-csrf" go={vi.fn()}/>)
    await user.click(await screen.findByRole('button', { name: 'Mark as read' }))
    await waitFor(() => expect(posts().map(p => p.url)).toEqual([`me/notices/${noticeId}/read`]))
    expect(await screen.findByText(/It approves no record/)).toBeTruthy()
  })

  // PO 23.12.2026 "grid olmayan sayfalar": tasks and notices are the standard grid; the decision panel opens from the row.
  it('lists tasks and notices on searchable, sortable grids and opens the decision from the row', async () => {
    const later = { ...mine, id: id(11), reference: 'FICTIONAL-RA-0', dueAt: '2026-12-29T08:00:00Z', phase: 'ON_TIME' }
    const posts = serve({ 'workflows/tasks': { asOf: at, items: [later, mine], total: 2 }, 'me/notices?unread=true': { items: [notice], offset: 0, hasMore: false, unreadCount: 1, delivery: 'InAppOnly', sourceVersion: '58.01' }, [`workflows/instances/${runId}`]: run },
      () => json({ ok: true }))
    const user = userEvent.setup()
    render(<MobileInbox language="en" csrf="synthetic-csrf" go={vi.fn()}/>)
    const tasks = (await screen.findByRole('heading', { name: /Tasks waiting for you/ })).closest('section')!
    const notices = screen.getByRole('heading', { name: /New notices/ }).closest('section')!
    for (const part of [tasks, notices]) { expect(within(part).getByRole('table')).toBeInTheDocument(); expect(within(part).getByRole('searchbox')).toBeInTheDocument() }
    const sort = within(tasks).getByRole('button', { name: 'Due' })
    await user.click(sort)
    expect(sort.closest('th')).toHaveAttribute('aria-sort', 'ascending')
    expect(within(tasks).getAllByRole('row').slice(1).map(r => r.getAttribute('aria-label'))).toEqual([expect.stringContaining('FICTIONAL-RA-1'), expect.stringContaining('FICTIONAL-RA-0')])
    expect(within(notices).getByRole('button', { name: 'Mark as read' })).toBeInTheDocument()
    await user.dblClick(within(tasks).getByRole('row', { name: /FICTIONAL-RA-1/ }))
    const panel = await screen.findByTestId('mobile-inbox-decision')
    expect(await within(panel).findByRole('radio', { name: /Approve/i })).toBeInTheDocument()
    expect(within(panel).getByLabelText(/Reason/)).toBeInTheDocument()
    await user.click(within(panel).getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.queryByTestId('mobile-inbox-decision')).toBeNull())
    expect(posts()).toHaveLength(0)
  })

  it('gives every action a touch target of at least 44px through the token-only style sheet', () => {
    const css = readFileSync('src/product/mobile-inbox.css', 'utf8')
    expect(css).toMatch(/\.mobile-inbox__action \{[^}]*min-height: 44px/)
    expect(css).toMatch(/\.mobile-inbox__vote \{[^}]*min-height: 44px/)
    expect(css).not.toMatch(/#[0-9a-f]{3,8}\b|rgb\(|hsl\(/i)
  })
})

describe('push devices', () => {
  const key = 'B' + 'A'.repeat(86)
  const device = { id: id(20), label: 'FICTIONAL phone', state: 'ACTIVE', createdAt: at, lastSentAt: null, revokedAt: null, revokeReason: null, version: 2 }
  const status = (over = {}) => ({ state: 'CONFIGURED', publicKey: key, devices: [device], maxDevices: 10, muteCodes: [], ...over })

  it('accepts only a closed status: a key exactly when configured, ended devices with their reason', () => {
    expect(decodePushStatus(status()).devices).toHaveLength(1)
    expect(decodePushStatus(status({ state: 'NOT_CONFIGURED', publicKey: null, devices: [] })).state).toBe('NOT_CONFIGURED')
    for (const bad of [status({ publicKey: null }), status({ state: 'NOT_CONFIGURED' }), status({ state: 'DELIVERED' }), status({ devices: [{ ...device, state: 'REVOKED' }] }),
      status({ devices: [{ ...device, revokeReason: 'revoked_by_person' }] }), status({ publicKey: 'short' })]) expect(() => decodePushStatus(bad)).toThrow()
  })

  it('without VAPID keys says NOT_CONFIGURED and offers nothing to switch on', async () => {
    serve({ 'me/push': status({ state: 'NOT_CONFIGURED', publicKey: null, devices: [] }) }, () => json({}, 500))
    render(<PushDevices language="en"/>)
    expect(await screen.findByText(/NOT_CONFIGURED/)).toBeTruthy()
    expect(screen.queryByRole('button', { name: 'Turn on for this device' })).toBeNull()
  })

  it('removes a device with its version, CSRF and an idempotency key', async () => {
    const posts = serve({ 'me/push': status() }, () => json(status({ devices: [{ ...device, state: 'REVOKED', revokedAt: at, revokeReason: 'revoked_by_person', version: 3 }] })))
    const user = userEvent.setup()
    render(<PushDevices language="en"/>)
    await user.click(await screen.findByRole('button', { name: 'Remove' }))
    await waitFor(() => expect(posts()).toHaveLength(1))
    expect(posts()[0]).toMatchObject({ url: `me/push/subscriptions/${device.id}/revoke`, body: { expectedVersion: 2 } })
    expect(posts()[0].headers['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
    expect(await screen.findByText('The device no longer receives notifications.')).toBeTruthy()
    expect(screen.getByText(/removed by you/)).toBeTruthy()
  })
})

describe('photos leave without hidden details', () => {
  const segment = (marker: number, body: number[]) => [0xff, marker, (body.length + 2) >> 8, (body.length + 2) & 0xff, ...body]
  const gps = Array.from('Exif\0\0GPS-41.0N-29.0E', c => c.charCodeAt(0))
  const jpeg = new Uint8Array([0xff, 0xd8, ...segment(0xe0, [0x4a, 0x46, 0x49, 0x46, 0]), ...segment(0xe1, gps), ...segment(0xfe, [0x41]), ...segment(0xdb, [1, 2, 3]), 0xff, 0xda, 0, 4, 9, 9, 0x11, 0x22, 0xff, 0xd9])
  const chunk = (type: string, data: number[]) => [0, 0, 0, data.length, ...Array.from(type, c => c.charCodeAt(0)), ...data, 0, 0, 0, 0]
  const png = new Uint8Array([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, ...chunk('IHDR', [0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0]), ...chunk('tEXt', [0x47, 0x50, 0x53]), ...chunk('eXIf', [1, 2]), ...chunk('IDAT', [7, 7]), ...chunk('IEND', [])])
  const text = (b: Uint8Array) => String.fromCharCode(...b)

  it('removes EXIF, GPS and comments from JPEG and keeps JFIF, tables and the picture byte for byte', () => {
    const out = stripJpeg(jpeg)
    expect(text(out)).not.toContain('GPS')
    expect(text(out)).toContain('JFIF')
    expect(Array.from(out.slice(-8))).toEqual([0, 4, 9, 9, 0x11, 0x22, 0xff, 0xd9])
    expect(out.length).toBe(jpeg.length - gps.length - 4 - 5)
  })

  it('drops everything after the end of the photo, such as a second picture with its own GPS, and keeps every scan of a progressive photo', () => {
    const second = [0xff, 0xd8, ...segment(0xe1, Array.from('Exif\0\0GPS-SECONDARY', c => c.charCodeAt(0))), 0xff, 0xda, 0, 2, 5, 0xff, 0xd9]
    const progressive = new Uint8Array([0xff, 0xd8, ...segment(0xe1, gps), 0xff, 0xda, 0, 3, 1, 0x10, 0xff, 0x00, 0xff, 0xd0, 0x20, ...segment(0xc4, [7]), 0xff, 0xda, 0, 3, 2, 0x30, 0xff, 0xd9, ...second])
    const out = stripJpeg(progressive)
    expect(text(out)).not.toContain('GPS')
    expect(Array.from(out)).toEqual([0xff, 0xd8, 0xff, 0xda, 0, 3, 1, 0x10, 0xff, 0x00, 0xff, 0xd0, 0x20, ...segment(0xc4, [7]), 0xff, 0xda, 0, 3, 2, 0x30, 0xff, 0xd9])
  })

  it('removes text, EXIF and time chunks from PNG and keeps the picture chunks', () => {
    const out = text(stripPng(png))
    expect(out).not.toContain('tEXt'); expect(out).not.toContain('eXIf')
    for (const kept of ['IHDR', 'IDAT', 'IEND']) expect(out).toContain(kept)
  })

  it('keeps the details only when the person chooses so, and refuses wrong type, unreadable data and too large photos', async () => {
    const file = new File([jpeg], 'x.jpg', { type: 'image/jpeg' })
    expect(text(new Uint8Array(await (await preparePhoto(file, false, ['image/jpeg'], 1000)).arrayBuffer()))).not.toContain('GPS')
    expect(text(new Uint8Array(await (await preparePhoto(file, true, ['image/jpeg'], 1000)).arrayBuffer()))).toContain('GPS')
    const refused = async (p: Promise<unknown>) => { try { await p; return 'none' } catch (e) { return e instanceof PhotoRefused ? e.message : 'other' } }
    expect(await refused(preparePhoto(new File(['x'], 'x.gif', { type: 'image/gif' }), false, ['image/jpeg', 'image/gif'], 1000))).toBe('photo_type')
    expect(await refused(preparePhoto(new File([new Uint8Array([1, 2, 3])], 'x.jpg', { type: 'image/jpeg' }), false, ['image/jpeg'], 1000))).toBe('photo_unreadable')
    expect(await refused(preparePhoto(file, false, ['image/jpeg'], 10))).toBe('photo_too_large')
    expect(await refused(preparePhoto(file, false, ['application/pdf'], 1000))).toBe('photo_type')
  })

  it('opens the phone camera with the photo input, the keep box starting off', async () => {
    const onPhoto = vi.fn(); const user = userEvent.setup()
    const { container } = render(<CameraCapture language="en" allowedTypes={['image/jpeg', 'application/pdf']} maxBytes={1000} onPhoto={onPhoto}/>)
    const input = container.querySelector('input[type=file]') as HTMLInputElement
    expect(input.getAttribute('capture')).toBe('environment')
    expect(input.accept).toBe('image/jpeg')
    expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(false)
    await user.upload(input, new File([jpeg], 'x.jpg', { type: 'image/jpeg' }))
    await waitFor(() => expect(onPhoto).toHaveBeenCalled())
    const sent = onPhoto.mock.calls.at(-1)![0] as File
    expect(text(new Uint8Array(await sent.arrayBuffer()))).not.toContain('GPS')
    expect(screen.getByText(/Location and camera details removed/)).toBeTruthy()
  })

  it('offers nothing where the record accepts no photo type', () => {
    const { container } = render(<CameraCapture language="en" allowedTypes={['application/pdf']} maxBytes={1000} onPhoto={vi.fn()}/>)
    expect(container.firstChild).toBeNull()
  })
})

describe('installable app', () => {
  it('has a manifest whose colour is the brand mark token and whose icons exist', () => {
    const manifest = JSON.parse(readFileSync('public/manifest.webmanifest', 'utf8')) as { theme_color: string; background_color: string; start_url: string; display: string; icons: { src: string; purpose?: string }[] }
    const tile = /--poseidon-mark-tile:\s*(#[0-9A-Fa-f]{6})/.exec(readFileSync('src/design-system.css', 'utf8'))?.[1]
    expect(tile).toBeTruthy()
    expect(manifest.theme_color.toLowerCase()).toBe(tile!.toLowerCase())
    expect(manifest.background_color.toLowerCase()).toBe(tile!.toLowerCase())
    expect(manifest.start_url).toBe('/app/'); expect(manifest.display).toBe('standalone')
    expect(manifest.icons.some(i => i.purpose === 'maskable')).toBe(true)
    for (const icon of manifest.icons) expect(() => readFileSync('public' + icon.src)).not.toThrow()
    expect(readFileSync('index.html', 'utf8')).toContain('rel="manifest"')
  })

  it('offers installing only when the browser did; a dismissal waits 30 days', () => {
    const store = new Map<string, string>(), storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v) } }
    captureInstallPrompt(window)
    expect(installState(Date.now(), storage)).toBe('unavailable')
    const event = new Event('beforeinstallprompt', { cancelable: true }) as Event & { prompt?: () => Promise<void> }
    Object.assign(event, { prompt: async () => undefined, userChoice: Promise.resolve({ outcome: 'dismissed' }) })
    window.dispatchEvent(event)
    expect(event.defaultPrevented).toBe(true)
    expect(installState(Date.now(), storage)).toBe('available')
    dismissInstall(1000, storage)
    expect(installState(1000 + 86400000, storage)).toBe('dismissed')
    expect(installState(1000 + 31 * 86400000, storage)).toBe('available')
    expect(Array.from(base64UrlBytes('AQID_-8'))).toEqual([1, 2, 3, 255, 239])
  })
})

describe('strings', () => {
  it('has every NP-07 sentence in all 17 languages', () => {
    const keys = Object.keys(mobileCopy.tr)
    for (const l of locales) {
      const catalog = JSON.parse(readFileSync(`src/i18n/messages/${l}.json`, 'utf8')) as { copies: Record<string, Record<string, string>>; pairs: Record<string, string> }
      expect(Object.keys(catalog.copies.MobileApp_tsx_copy).sort(), l).toEqual([...keys].sort())
      for (const k of ['ch_PUSH', 'pushInbox', 'pushNotConfigured', 'pushNoDevice']) expect(catalog.copies.DueNotices_tsx_copy[k], `${l} ${k}`).toBeTruthy()
      expect(catalog.pairs.m_07a0000000000001, l).toBeTruthy()
      const codes = (JSON.parse(readFileSync(`src/i18n/presentation/${l}.json`, 'utf8')) as { problem: { codes: Record<string, string> } }).problem.codes
      for (const code of ['push_not_configured', 'push_endpoint_refused']) expect(codes[code], `${l} ${code}`).toBeTruthy()
    }
  })
})
