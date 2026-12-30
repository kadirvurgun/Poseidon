import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { NoticeBell, kindName, topicName } from './NoticeBell'
import { decodeNotice, decodeNoticePage, safeHref } from './notice-api'
import type { Session } from './directory-contract'

// UAT4-NOTIFY: own in-app notices in the top bar (58.01 Rev3 PL-S08, PL-045). Mocked API, FICTIONAL ids only.
const id = '10000000-0000-0000-0000-0000000000a1', record = '20000000-0000-0000-0000-0000000000b2', vessel = '30000000-0000-0000-0000-0000000000c3'
const notice = (over: Record<string, unknown> = {}) => ({ id, topic: 'RECORD_RETURNED', recordKind: 'WORK_PERMIT', recordId: record, recordState: 'RETURNED',
  href: `/app/ptw-center?vessel=${vessel}&permit=${record}`, masked: false, dueDate: null, mandatory: false, createdAt: '2026-12-07T10:00:00Z', readAt: null, version: 7, ...over })
const page = (items: unknown[], unreadCount = items.length) => ({ items, offset: 0, hasMore: false, unreadCount, delivery: 'InAppOnly', sourceVersion: '58.01' })
const reply = (body: unknown, status = 200) => ({ ok: status === 200, status, json: async () => body }) as Response
const session = { authenticated: true, canRead: true, tenantId: 't1', actorId: 'a1', csrfToken: 'csrf-token' } as unknown as Session

beforeEach(async () => { await changeAppLanguage('en', false) })

describe('notice wire contract', () => {
  it('accepts an in-app notice and refuses unknown topics, outside links and half-masked notices', () => {
    expect(decodeNotice(notice()).href).toContain('/app/ptw-center')
    expect(decodeNotice(notice({ masked: true, recordId: null, recordState: null, href: null })).masked).toBe(true)
    for (const bad of [notice({ topic: 'APPROVED_BY_AI' }), notice({ recordKind: 'UNKNOWN' }), notice({ href: 'https://evil.example/app/x' }),
      notice({ masked: true }), notice({ href: null }), notice({ id: 'x' })]) expect(() => decodeNotice(bad)).toThrow()
    expect(() => decodeNoticePage({ ...page([]), delivery: 'Email' })).toThrow()
    expect(safeHref('//evil.example/app')).toBe(false)
    expect(safeHref('/app/x\\y')).toBe(false)
  })

  it('RAD-008-S2: names an overdue or passed-on remote operation intervention in its own words', () => {
    const href = `/app/remote-operations/${record}?vessel=${vessel}`
    for (const topic of ['INTERVENTION_OVERDUE', 'INTERVENTION_ESCALATED'])
      expect(decodeNotice(notice({ topic, recordKind: 'REMOTE_INTERVENTION', recordState: 'OPEN', href, mandatory: true })).href).toBe(href)
    expect(topicName('en', 'INTERVENTION_OVERDUE')).toBe('Intervention overdue')
    expect(topicName('tr', 'INTERVENTION_ESCALATED')).toBe('Müdahale size iletildi')
    expect(kindName('en', 'REMOTE_INTERVENTION')).toBe('Remote operation intervention')
  })
})

describe('NoticeBell', () => {
  it('shows the unread count, lists notices without reasons and marks a notice read before following its link', async () => {
    const fetch = vi.fn(async (_url: string, init?: RequestInit) => init?.method === 'POST'
      ? reply(notice({ readAt: '2026-12-07T10:05:00Z' })) : reply(page([notice()], 1)))
    vi.stubGlobal('fetch', fetch)
    const onNavigate = vi.fn(); const user = userEvent.setup()
    render(<NoticeBell session={session} language="en" onNavigate={onNavigate}/>)
    const trigger = await screen.findByRole('button', { name: 'Notifications (1 unread)' })
    await user.click(trigger)
    const dialog = await screen.findByRole('dialog', { name: 'Notifications' })
    expect(within(dialog).getByText('Returned to you')).toBeVisible()
    expect(within(dialog).getByText('Work permit')).toBeVisible()
    expect(within(dialog).getByText(/reading a notice approves or completes nothing/i)).toBeVisible()
    await user.click(within(dialog).getByRole('button', { name: /Returned to you/ }))
    await waitFor(() => expect(onNavigate).toHaveBeenCalledWith(`/app/ptw-center?vessel=${vessel}&permit=${record}`))
    const post = fetch.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect(post[0]).toBe(`/api/v1/me/notices/${id}/read`)
    expect(post[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'csrf-token' })
    expect((post[1]?.headers as Record<string, string>)['Idempotency-Key']).toMatch(/^[0-9a-f-]{36}$/)
  })

  it('shows an empty inbox, a masked notice without a link and a retryable failure', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValueOnce(reply({}, 503)).mockResolvedValue(reply(page([notice({ masked: true, recordId: null, recordState: null, href: null, readAt: '2026-12-07T10:05:00Z' })], 0))))
    const onNavigate = vi.fn(); const user = userEvent.setup()
    render(<NoticeBell session={session} language="en" onNavigate={onNavigate}/>)
    const trigger = await screen.findByRole('button', { name: 'Notifications' })
    await user.click(trigger)
    const dialog = await screen.findByRole('dialog')
    expect(await within(dialog).findByText('You no longer have access to this record.')).toBeVisible()
    expect(within(dialog).getByRole('button', { name: /Returned to you/ })).toBeDisabled()
    expect(onNavigate).not.toHaveBeenCalled()
  })

  it('shows the due date of a reminder, names a missing one, and leads to the own reminder settings', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(reply(page([
      notice({ topic: 'DUE_SOON', recordKind: 'VESSEL_CERTIFICATE', dueDate: '2027-01-10', href: `/app/certificate-command-center/${vessel}` }),
      notice({ id: '10000000-0000-0000-0000-0000000000a2', topic: 'DUE_REVIEW', recordKind: 'DRILL', mandatory: true, href: `/app/emergency-readiness/${vessel}` })]))))
    const onNavigate = vi.fn(); const user = userEvent.setup()
    render(<NoticeBell session={session} language="en" onNavigate={onNavigate}/>)
    await user.click(await screen.findByRole('button', { name: 'Notifications (2 unread)' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByRole('button', { name: /Falls due soon.*Vessel certificate.*Due 10 Jan 2027|Falls due soon.*Vessel certificate.*Due Jan 10, 2027/ })).toBeVisible()
    expect(within(dialog).getByRole('button', { name: /Due date missing: please review.*Drill/ })).toBeVisible()
    expect(() => decodeNotice(notice({ dueDate: '10.01.2027' }))).toThrow()
    await user.click(within(dialog).getByRole('link', { name: 'Choose how you are reminded' }))
    expect(onNavigate).toHaveBeenCalledWith('/app/account?tab=notices')
  })

  it('renders nothing for a signed-out visitor and asks no server', () => {
    const fetch = vi.fn(); vi.stubGlobal('fetch', fetch)
    const { container } = render(<NoticeBell session={{ ...session, authenticated: false } as Session} language="en" onNavigate={vi.fn()}/>)
    expect(container).toBeEmptyDOMElement(); expect(fetch).not.toHaveBeenCalled()
  })

  it('names the bell and its states in Turkish', async () => {
    await changeAppLanguage('tr', false)
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(reply(page([], 0))))
    const user = userEvent.setup()
    render(<NoticeBell session={session} language="tr" onNavigate={vi.fn()}/>)
    await user.click(await screen.findByRole('button', { name: 'Bildirimler' }))
    expect(await screen.findByText('Bildirim yok.')).toBeVisible()
  })
})
