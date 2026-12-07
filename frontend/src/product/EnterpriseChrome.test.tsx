import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, expect, it, vi } from 'vitest'
import { EnterpriseChrome } from './EnterpriseChrome'
import type { Session } from './directory-contract'
import { changeAppLanguage } from '../i18n'

vi.mock('./WorkspaceContextBar', () => ({ WorkspaceContextBar: () => <div>Scoped context</div> }))
vi.mock('./WorkspaceRoleNavigation', () => ({ WorkspaceRoleNavigation: () => <div>Scoped work view<button>Hidden work-view action</button></div> }))
vi.mock('./WorkspaceSearch', () => ({ WorkspaceSearch: ({ onNavigate, onClose }: { onNavigate: (href: string) => void; onClose: () => void }) =>
  <div role="dialog" aria-label="Workspace search"><button onClick={() => onNavigate('/app/fleet')}>Go to fleet</button><button onClick={onClose}>Close search</button></div> }))
const tenant = '10000000-0000-0000-0000-000000000001', actor = '20000000-0000-0000-0000-000000000001'
const session = { authenticated: true, canRead: true, canReadCompanies: false, canCreate: false, canSearch: true, setupRequired: false,
  tenantId: tenant, actorId: actor, tenantName: 'FICTIONAL workspace', csrfToken: 'synthetic' } as Session
const menu = { destinations: [{ key: 'today', href: '/app/today' }, { key: 'fleet', href: '/app/fleet' }], canSearch: true, canWriteRegulatory: false }
const response = (value: unknown) => new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } })
const props = { session, language: 'en' as const, onLanguageChange: vi.fn(), onNavigate: vi.fn(), title: 'Fleet', mainId: 'test-main' }
const view = (value = props) => <div className="product-shell enterprise-shell"><EnterpriseChrome {...value} /><main id="test-main"><button>Work action</button></main></div>
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals(); history.replaceState(null, '', '/') })

it('translates the brand caption without replacing the tenant, navigation grant or guarded destination', async () => {
  const fetcher = vi.fn(async () => response(menu))
  vi.stubGlobal('fetch', fetcher)
  const { rerender } = render(view())
  await screen.findByRole('button', { name: 'Fleet area' })
  const brand = screen.getByRole('link', { name: /^POSEIDON\b/ })
  await act(async () => { await changeAppLanguage('it', false) })
  rerender(<div className="product-shell enterprise-shell"><EnterpriseChrome {...props} language="it" /><main id="test-main"><button>Work action</button></main></div>)
  expect(brand).toBeInTheDocument()
  expect(within(brand).getByText('OPERAZIONI MARITTIME')).toBeVisible()
  // QA low note (19.11.2026): the visible tagline is part of the announced link name (no aria-hidden, no overriding aria-label).
  expect(brand).toHaveAccessibleName(/^POSEIDON\s+OPERAZIONI MARITTIME$/)
  expect(screen.getByText('FICTIONAL workspace')).toBeVisible()
  expect(fetcher).toHaveBeenCalledTimes(1)
  expect(props.onNavigate).not.toHaveBeenCalled()
  await userEvent.click(brand)
  expect(props.onNavigate).toHaveBeenCalledWith('/app', expect.any(Function))
  expect(session.tenantId).toBe(tenant)
  expect(session.actorId).toBe(actor)
})

it('renders grouped server-authorized navigation with a current-page marker and no invented module entries', async () => {
  history.replaceState(null, '', '/app/fleet'); vi.stubGlobal('fetch', vi.fn(async () => response(menu)))
  render(view())
  const nav = screen.getByRole('navigation', { name: 'POSEIDON' })
  expect(await within(nav).findByRole('button', { name: 'Fleet' })).toHaveAttribute('aria-current', 'page')
  expect(within(nav).queryByRole('button', { name: 'Companies' })).not.toBeInTheDocument()
  expect(within(nav).queryByRole('button', { name: 'Job board' })).not.toBeInTheDocument()
  expect(screen.getByRole('link', { name: 'Skip to main content' })).toHaveAttribute('href', '#test-main')
})

it('withdraws the previous menu during an actor/tenant change and ignores a late old request', async () => {
  let finish!: (r: Response) => void; let signal: AbortSignal | undefined
  vi.stubGlobal('fetch', vi.fn((_url: string, init?: RequestInit) => {
    signal = init?.signal as AbortSignal
    return new Promise<Response>(resolve => { finish = resolve })
  }))
  const rendered = render(view()); await waitFor(() => expect(finish).toBeTypeOf('function'))
  const old = finish, oldSignal = signal
  rendered.rerender(view({ ...props, session: { ...session, actorId: '20000000-0000-0000-0000-000000000002' } }))
  expect(oldSignal?.aborted).toBe(true)
  await act(async () => old(response(menu)))
  expect(screen.queryByRole('button', { name: 'Fleet area' })).not.toBeInTheDocument()
})

it('keeps the search dialog until the owning dirty-navigation guard actually commits the destination', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(menu)))
  const navigate = vi.fn(); const user = userEvent.setup(); render(view({ ...props, onNavigate: navigate }))
  await user.click(await screen.findByRole('button', { name: /Search workspace/ }))
  await user.click(screen.getByRole('button', { name: 'Go to fleet' }))
  expect(screen.getByRole('dialog', { name: 'Workspace search' })).toBeVisible()
  expect(navigate).toHaveBeenCalledWith('/app/fleet', expect.any(Function))
  await act(async () => navigate.mock.calls[0][1]())
  expect(screen.queryByRole('dialog', { name: 'Workspace search' })).not.toBeInTheDocument()
})

it('supports mobile menu focus containment, Escape dismissal and focus restoration', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(menu)))
  const user = userEvent.setup(); render(view())
  await screen.findByRole('button', { name: 'Fleet area' })
  const trigger = screen.getByRole('button', { name: 'Menu' }); await user.click(trigger)
  const dialog = await screen.findByRole('dialog', { name: 'POSEIDON' })
  expect(dialog).toHaveAttribute('aria-modal', 'true')
  expect(document.getElementById('test-main')?.inert).toBe(true)
  expect(document.body.style.overflow).toBe('hidden')
  const brand = within(dialog).getByRole('link', { name: /^POSEIDON\b/ })
  const workView = within(dialog).getByText('Work view', { selector: 'summary' })
  expect(brand).toHaveFocus()
  expect(workView.closest('details')).not.toHaveAttribute('open')
  // Settings start compact. Opening and closing them must not add hidden
  // controls to the drawer's keyboard loop.
  await user.click(workView)
  expect(workView.closest('details')).toHaveAttribute('open')
  await user.click(workView)
  const hiddenAction = within(dialog).getByText('Hidden work-view action').closest('button')!
  expect(hiddenAction.closest('details')).not.toHaveAttribute('open')
  brand.focus()
  // HELP-CENTER-01: the help center link is the drawer's last stop, after the granted destinations.
  await user.tab({ shift: true }); expect(within(dialog).getByRole('link', { name: 'Help center' })).toHaveFocus()
  expect(hiddenAction).not.toHaveFocus()
  await user.tab(); expect(brand).toHaveFocus()
  await user.keyboard('{Escape}')
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'POSEIDON' })).not.toBeInTheDocument())
  expect(trigger).toHaveFocus(); expect(document.getElementById('test-main')?.inert).toBe(false)
  expect(document.body.style.overflow).toBe('')
})


it.each([
  { language: 'en' as const, label: 'Search workspace' },
  { language: 'tr' as const, label: 'Çalışma alanında ara' },
])('keeps the $language icon-only search trigger named and usable by pointer and keyboard', async ({ language, label }) => {
  vi.stubGlobal('fetch', vi.fn(async () => response(menu)))
  const user = userEvent.setup()
  // The actual narrow layout hides both text and shortcut. Force that same
  // visibility rule because jsdom does not evaluate viewport media queries.
  render(<><style>{'.enterprise-search-trigger > span, .enterprise-search-trigger > kbd { display: none; }'}</style>
    <div className="product-shell enterprise-shell"><EnterpriseChrome {...props} language={language} /><main id="test-main" /></div></>)
  const trigger = await screen.findByRole('button', { name: label })
  expect(within(trigger).getByText(label)).not.toBeVisible()
  expect(trigger.querySelector('kbd[data-shortcut="⌘ / Ctrl K"]')).not.toBeVisible()
  expect(trigger).toHaveAccessibleName(label)
  await user.click(trigger)
  expect(screen.getByRole('dialog', { name: 'Workspace search' })).toBeVisible()
  await user.click(screen.getByRole('button', { name: 'Close search' }))
  trigger.focus(); await user.keyboard('{Enter}')
  expect(screen.getByRole('dialog', { name: 'Workspace search' })).toBeVisible()
  await user.click(screen.getByRole('button', { name: 'Close search' }))
  await user.keyboard('{Control>}k{/Control}')
  expect(screen.getByRole('dialog', { name: 'Workspace search' })).toBeVisible()
})

it('keeps icon-only search and its keyboard shortcut unavailable when the server denies search', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response({ ...menu, canSearch: false })))
  const user = userEvent.setup(); render(view())
  await screen.findByRole('button', { name: 'Fleet area' })
  expect(screen.queryByRole('button', { name: 'Search workspace' })).not.toBeInTheDocument()
  await user.keyboard('{Control>}k{/Control}')
  expect(screen.queryByRole('dialog', { name: 'Workspace search' })).not.toBeInTheDocument()
})

it('PO-UAT U-10 gives every page under the chrome its own tab title, never the technical connection title', async () => {
  vi.stubGlobal('fetch', vi.fn(async () => response(menu)))
  document.title = 'POSEIDON'
  const { rerender } = render(view({ ...props, title: 'Applicability' }))
  expect(document.title).toBe('POSEIDON · Applicability')
  rerender(view({ ...props, title: 'Tug operation readiness' }))
  expect(document.title).toBe('POSEIDON · Tug operation readiness')
  expect(document.title).not.toContain('Sistem bağlantısı')
  await screen.findByRole('button', { name: 'Fleet area' })
})
