import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { CopilotChatDrawer, CopilotChatPage, CopilotChatToggle } from './CopilotChat'
import { copilotChat, forgetCopilotChats, setActiveChatOwner, useCopilotChat } from './copilot-chat-store'
import { signOutNavigation, submitSignOut } from './sign-out'
import { recentTurns } from './copilot-chat-api'

// UXF-01 Copilot conversation. Synthetic values only; no real service is called.
const tenant = '11111111-1111-4111-8111-111111111111', actor = '22222222-2222-4222-8222-222222222222', owner = 'owner-synthetic', at = '2026-12-21T08:00:00+00:00'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const reply = (patch: object = {}) => ({ status: 'ANSWER', provider: 'ANTHROPIC', model: 'claude-haiku-5-5', text: 'FICTIONAL reply line one\nline two', recordsUsed: 2, recordsLimited: false, answeredAt: at,
  sources: [{ group: 'CERTIFICATES', kind: 'Certificate', title: 'FICTIONAL certificate', vesselId: null, recordedAt: at, href: '/app/certificate-register?vessel=x' }], ...patch })

let sent: Record<string, unknown>[], answer: () => Promise<Response>
beforeEach(async () => {
  await changeAppLanguage('tr', false); sent = []; answer = async () => json(reply()); window.sessionStorage.clear(); copilotChat.reset()
  vi.stubGlobal('fetch', vi.fn(async (input: string, init?: RequestInit) => {
    const path = String(input).replace(/^.*\/api\/v1\//, '')
    if (path === 'auth/session') return json({ authenticated: true, canRead: true, actorId: actor, tenantId: tenant, csrfToken: 'synthetic-only' })
    if (path === 'copilot/chat' && init?.method === 'POST') { sent.push(JSON.parse(String(init.body))); return answer() }
    return json({ code: 'permission_denied' }, 403)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); copilotChat.reset() })

const ask = (text: string) => { fireEvent.change(screen.getByPlaceholderText('Bir şey sorun…'), { target: { value: text } }); fireEvent.keyDown(screen.getByPlaceholderText('Bir şey sorun…'), { key: 'Enter' }) }

it('opens and closes from the top-bar button; a reload never reopens it (QA-028)', () => {
  const go = vi.fn()
  function Harness() {
    return <><CopilotChatToggle owner={owner} language="tr" open={false} onToggle={() => copilotChat.setOpen(owner, true)}/></>
  }
  render(<Harness/>)
  const toggle = screen.getByRole('button', { name: 'Asistanı aç' }); expect(toggle.getAttribute('aria-expanded')).toBe('false')
  // QA-029: a plain chat icon, no sparkle or robot.
  expect(toggle.querySelector('svg.lucide-sparkles, svg.lucide-bot')).toBeNull()
  fireEvent.click(toggle); expect(JSON.parse(window.sessionStorage.getItem(`poseidon.copilot.chat.v1:${owner}`)!).open).toBeUndefined()
  const close = vi.fn(() => copilotChat.setOpen(owner, false))
  const drawer = render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={go} onClose={close}/>)
  expect(document.documentElement.dataset.copilotOpen).toBe('true'); expect(screen.getByRole('complementary', { name: 'POSEIDON Asistan' })).toBeTruthy()
  fireEvent.keyDown(screen.getByPlaceholderText('Bir şey sorun…'), { key: 'Escape' }); expect(close).toHaveBeenCalledOnce()
  fireEvent.click(screen.getByRole('button', { name: 'Asistanı kapat' })); expect(close).toHaveBeenCalledTimes(2)
  drawer.unmount(); expect(document.documentElement.dataset.copilotOpen).toBeUndefined()
})

it('shows the moving assistant icon while it waits, keeps the input closed and renders the answer with its sources', async () => {
  let release!: () => void; answer = () => new Promise<Response>(resolve => { release = () => resolve(json(reply())) })
  const go = vi.fn(); render(<CopilotChatDrawer owner={owner} language="tr" vessel={tenant} onNavigate={go} onClose={() => {}}/>)
  ask('Sertifikalar ne zaman bitiyor?')
  expect(await screen.findByTestId('copilot-waiting')).toBeTruthy(); expect(screen.getByRole('status').textContent).toContain('Asistan yanıt hazırlıyor')
  expect((screen.getByPlaceholderText('Bir şey sorun…') as HTMLTextAreaElement).disabled).toBe(true); expect(screen.getByRole('button', { name: 'Durdur' })).toBeTruthy()
  await waitFor(() => expect(sent).toHaveLength(1)); expect(sent[0]).toEqual({ turns: [{ role: 'user', text: 'Sertifikalar ne zaman bitiyor?' }], vesselId: tenant })
  await act(async () => release())
  await waitFor(() => expect(screen.queryByTestId('copilot-waiting')).toBeNull())
  expect(screen.getByText(/FICTIONAL reply line one/).textContent).toContain('line two'); expect(screen.getByText('Yapay zekâ yanıtı · öneridir, karar değildir')).toBeTruthy()
  fireEvent.click(screen.getByRole('link', { name: 'FICTIONAL certificate' })); expect(go).toHaveBeenCalledWith('/app/certificate-register?vessel=x')
  expect((screen.getByPlaceholderText('Bir şey sorun…') as HTMLTextAreaElement).disabled).toBe(false)
})

it('sends the earlier turns with a follow-up question and keeps the conversation after a remount', async () => {
  const first = render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('İlk soru'); await screen.findByText(/FICTIONAL reply line one/); first.unmount()
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  expect(screen.getByText('İlk soru')).toBeTruthy()
  ask('Peki ikincisi?'); await waitFor(() => expect(sent).toHaveLength(2))
  expect(sent[1]).toEqual({ turns: [{ role: 'user', text: 'İlk soru' }, { role: 'assistant', text: 'FICTIONAL reply line one\nline two' }, { role: 'user', text: 'Peki ikincisi?' }], vesselId: null })
})

it.each([
  ['copilot_not_configured', 503, 'Asistan bu kurulumda henüz açılmadı'],
  ['request_limit', 429, 'Saatlik soru sınırınıza ulaştınız'],
  ['copilot_busy', 429, 'Asistan şu anda çok yoğun'],
  ['copilot_unavailable', 503, 'Yapay zekâ hizmetine şu anda ulaşılamıyor'],
])('explains the refusal %s in Turkish and offers a retry', async (code, status, text) => {
  answer = async () => json({ code }, status)
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('Soru'); const alert = await screen.findByRole('alert'); expect(alert.textContent).toContain(text); expect(alert.getAttribute('data-code')).toBe(code)
  answer = async () => json(reply()); fireEvent.click(screen.getByRole('button', { name: 'Yeniden dene' }))
  await screen.findByText(/FICTIONAL reply line one/); expect(sent.at(-1)).toEqual({ turns: [{ role: 'user', text: 'Soru' }], vesselId: null })
})

it('says it is offline when the network fails and can stop a question', async () => {
  answer = async () => { throw new TypeError('Failed to fetch') }
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('Soru'); expect((await screen.findByRole('alert')).getAttribute('data-code')).toBe('offline')
  answer = () => new Promise<Response>(() => {}); ask('Uzun soru'); await screen.findByTestId('copilot-waiting')
  fireEvent.click(screen.getByRole('button', { name: 'Durdur' })); expect(screen.queryByTestId('copilot-waiting')).toBeNull(); expect(screen.getByText('Durduruldu.')).toBeTruthy()
})

it('shows the same conversation full width on the assistant page', async () => {
  setActiveChatOwner(owner); copilotChat.setOpen(owner, true)
  render(<CopilotChatPage language="en" vessel={null} onNavigate={() => {}}/>)
  expect(await screen.findByTestId('copilot-chat-page')).toBeTruthy(); expect(screen.queryByRole('button', { name: /Close assistant|Asistanı kapat/ })).toBeNull()
})

it('keeps only the recent turns that fit the server limits and starts with a question', () => {
  const many = Array.from({ length: 30 }, (_, i) => ({ role: i % 2 === 0 ? 'user' as const : 'assistant' as const, text: `t${i}` }))
  const turns = recentTurns(many); expect(turns.length).toBeLessThanOrEqual(20); expect(turns[0].role).toBe('user'); expect(turns.at(-1)).toEqual({ role: 'assistant', text: 't29' })
  expect(recentTurns([{ role: 'user', text: 'failed' }, { role: 'user', text: 'again' }])).toEqual([{ role: 'user', text: 'again' }])
  expect(recentTurns([{ role: 'user', text: 'x'.repeat(5000) }])[0].text).toHaveLength(2000)
})

// QA PR #82: a conversation can quote company records; it does not outlive the session in this tab.
it('forgets every conversation of the tab, in memory and in sessionStorage, when the person signs out', async () => {
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('Sertifikalar ne zaman bitiyor?')
  expect(await screen.findByText(/FICTIONAL reply line one/)).toBeTruthy()
  window.sessionStorage.setItem('poseidon.copilot.chat.v1:other-owner', JSON.stringify({ open: true, messages: [{ id: 'x', role: 'user', text: 'FICTIONAL earlier' }] }))
  window.sessionStorage.setItem('poseidon.unrelated', 'kept')
  setActiveChatOwner(owner)
  const submit = vi.spyOn(signOutNavigation, 'assign').mockImplementation(() => {})
  const fetchBefore = globalThis.fetch
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ next: '/app' }), { status: 200 })))
  let signedOut: Promise<boolean> = Promise.resolve(false)
  act(() => { signedOut = submitSignOut('synthetic-only') })
  expect(await signedOut).toBe(true)
  vi.stubGlobal('fetch', fetchBefore)
  expect(submit).toHaveBeenCalledOnce()
  expect(Object.keys({ ...window.sessionStorage }).filter(k => k.startsWith('poseidon.copilot.chat.v1:'))).toEqual([])
  expect(window.sessionStorage.getItem('poseidon.unrelated')).toBe('kept')
  await waitFor(() => expect(screen.queryByText(/FICTIONAL reply line one/)).toBeNull())
})

it('keeps only the conversation of the person now signed in on the tab', () => {
  window.sessionStorage.setItem('poseidon.copilot.chat.v1:previous-person', JSON.stringify({ open: false, messages: [{ id: 'a', role: 'user', text: 'FICTIONAL old' }] }))
  window.sessionStorage.setItem(`poseidon.copilot.chat.v1:${owner}`, JSON.stringify({ open: false, messages: [{ id: 'b', role: 'user', text: 'FICTIONAL mine' }] }))
  forgetCopilotChats(owner)
  expect(window.sessionStorage.getItem('poseidon.copilot.chat.v1:previous-person')).toBeNull()
  expect(window.sessionStorage.getItem(`poseidon.copilot.chat.v1:${owner}`)).toContain('FICTIONAL mine')
})
it('says in Turkish that the company switched the assistant off', async () => {
  answer = async () => json({ code: 'copilot_disabled' }, 422)
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('Sertifikalar ne zaman bitiyor?')
  expect((await screen.findByRole('alert')).textContent).toContain('Yapay zekâ asistanı şirketiniz için kapalı')
})


// UAT 22.12.2026: the panel said "no record matches" when the AI service returned no text. An AI reply without a quoted record is shown with its own label.
it('labels an AI reply without a quoted record as general information', async () => {
  answer = async () => json(reply({ sources: [], text: 'FICTIONAL general explanation' }))
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('Genel soru'); await screen.findByText(/FICTIONAL general explanation/)
  // PO6-A: a tag of the reply (before its text), not a sentence after it.
  const tag = screen.getByTestId('copilot-general')
  expect(tag).toHaveClass('copilot-chat__tag'); expect(tag.firstChild?.textContent).toBe('Genel bilgi')
  expect(tag).toHaveAttribute('title', 'Genel bilgi: bu yanıt şirketinizin kayıtlarından hiçbirine dayanmıyor.')
  expect(tag.compareDocumentPosition(screen.getByText(/FICTIONAL general explanation/)) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Yeniden dene' })).toBeNull()
})

it('tells that the AI service returned no text, not that no record matched, and offers a retry', async () => {
  answer = async () => json(reply({ status: 'EMPTY', text: '', sources: [] }))
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('Soru'); expect(await screen.findByText('Asistan bu kez yanıt metni döndürmedi. Yeniden deneyin ya da farklı sözcüklerle sorun.')).toBeTruthy()
  expect(screen.queryByText('Bu soruyla eşleşen bir kayıt bulunamadı.')).toBeNull(); expect(screen.queryByTestId('copilot-general')).toBeNull()
  answer = async () => json(reply()); fireEvent.click(screen.getByRole('button', { name: 'Yeniden dene' }))
  await screen.findByText(/FICTIONAL reply line one/); expect(sent.at(-1)).toEqual({ turns: [{ role: 'user', text: 'Soru' }], vesselId: null })
})

it('keeps the record wording for the test service without a match', async () => {
  answer = async () => json(reply({ status: 'EMPTY', provider: 'TEST_EXTRACT', model: null, text: '', sources: [] }))
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  ask('Soru'); expect(await screen.findByText('Bu soruyla eşleşen bir kayıt bulunamadı.')).toBeTruthy()
})

// QA-028 (UAT 29.12.2026): the panel lays over the page it was opened on and closes when the person moves to another page.
it('closes the panel after a page change and keeps it open on the same page', () => {
  function Probe() { const state = useCopilotChat(owner); return <output data-testid="open">{String(state.open)}</output> }
  render(<Probe/>)
  act(() => copilotChat.setOpen(owner, true, '/app/ptw-center'))
  expect(screen.getByTestId('open').textContent).toBe('true')
  act(() => copilotChat.closeAfterNavigation(owner, '/app/ptw-center'))
  expect(screen.getByTestId('open').textContent).toBe('true')
  act(() => copilotChat.closeAfterNavigation(owner, '/app/today'))
  expect(screen.getByTestId('open').textContent).toBe('false')
})

it('draws the panel title without a robot icon (QA-029)', () => {
  render(<CopilotChatDrawer owner={owner} language="tr" vessel={null} onNavigate={() => {}} onClose={() => {}}/>)
  expect(screen.getByRole('heading', { name: 'POSEIDON Asistan' }).querySelector('svg')).toBeNull()
})
