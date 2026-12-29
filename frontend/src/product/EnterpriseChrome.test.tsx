import { act, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, expect, it, vi } from 'vitest'
import { EnterpriseChrome } from './EnterpriseChrome'
import type { Session } from './directory-contract'
import { changeAppLanguage } from '../i18n'
import { resetAiSettingsCache } from './ai-translation-api'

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
  // DESIGN-03 (PO 15.12.2026): the menu button names the signed-in PERSON, never the workspace; the workspace (tenant) is the
  // secondary line inside the panel. This session carries no name, so the button says "Signed-in user" in the chosen language.
  const trigger = document.querySelector<HTMLElement>('.user-menu__trigger')!
  expect(within(trigger).queryByText('FICTIONAL workspace')).toBeNull()
  expect(within(trigger).getByText('Utente connesso')).toBeVisible()
  expect(document.querySelector('.user-menu__tenant')!.textContent).toBe('FICTIONAL workspace')
  // One menu read; the UAT4 badge counts (workspace/badges) and the notice bell (/me/notices) are separate reads.
  // UXF-04: the tenant branding is its own read once a person is signed in.
  expect((fetcher.mock.calls as unknown[][]).filter(([url]) => !String(url).endsWith('workspace/badges') && !String(url).includes('/me/notices') && !String(url).includes('tenant-branding'))).toHaveLength(1)
  expect(props.onNavigate).not.toHaveBeenCalled()
  await userEvent.click(brand)
  expect(props.onNavigate).toHaveBeenCalledWith('/app', expect.any(Function))
  expect(session.tenantId).toBe(tenant)
  expect(session.actorId).toBe(actor)
})

it('renders grouped server-authorized navigation with a current-page marker and no invented module entries', async () => {
  history.replaceState(null, '', '/app/fleet'); vi.stubGlobal('fetch', vi.fn(async () => response(menu)))
  const user = userEvent.setup(); render(view())
  const nav = screen.getByRole('navigation', { name: 'POSEIDON' })
  // UAT2 menu v2: the section panel opens over the content on demand; the fleet list is the "Fleet overview" page.
  const area = await within(nav).findByRole('button', { name: 'Fleet area' })
  expect(area).toHaveAttribute('data-current', 'true')
  // DESIGN-01: the area of the open page starts expanded in the single sidebar.
  expect(area).toHaveAttribute('aria-expanded', 'true')
  await user.click(area); expect(area).toHaveAttribute('aria-expanded', 'false')
  await user.click(area)
  expect(within(nav).getByRole('button', { name: 'Fleet overview' })).toHaveAttribute('aria-current', 'page')
  expect(within(nav).queryByRole('button', { name: 'Settings area' })).not.toBeInTheDocument()
  expect(within(nav).queryByRole('button', { name: 'Tug area' })).not.toBeInTheDocument()
  // The location row names section and page.
  expect(within(screen.getByRole('navigation', { name: 'Location' })).getAllByRole('listitem').map(item => item.textContent)).toEqual(['Fleet', 'Fleet overview'])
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
  expect(brand).toHaveFocus()
  // DESIGN-04: the role view (menu lens) selector is in the user menu, never in the sidebar or its drawer.
  expect(within(dialog).queryByText(/Scoped work view/)).not.toBeInTheDocument()
  const hiddenAction = screen.getByText('Hidden work-view action').closest('button')!
  brand.focus()
  // HELP-CENTER-01: the help center link is the drawer's last stop, after the granted destinations.
  // DESIGN-01: My account moved to the top bar's user menu; the menu's collapse toggle closes the sidebar foot (hidden by CSS
  // on narrow screens, where this drawer is used).
  await user.tab({ shift: true }); expect(within(dialog).getByRole('button', { name: 'Collapse menu' })).toHaveFocus()
  await user.tab({ shift: true }); expect(within(dialog).getByRole('link', { name: 'Help center' })).toHaveFocus()
  await user.tab()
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
  expect(trigger.querySelector('kbd[data-shortcut="Ctrl K"]')).not.toBeVisible()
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

it.each([[true, true], [true, false], [false, true]])('keeps one language, page guide and Copilot control (phone %s, signed in %s): in the user menu only on a signed-in phone', async (phone, signedIn) => {
  history.replaceState(null, '', '/app/fleet')
  vi.stubGlobal('matchMedia', (query: string) => ({ matches: phone && /max-width/.test(query), media: query, addEventListener: vi.fn(), removeEventListener: vi.fn() }))
  vi.stubGlobal('fetch', vi.fn(async () => response({ ...menu, destinations: [...menu.destinations, { key: 'poseidon-copilot', href: '/app/poseidon-copilot' }] })))
  const user = userEvent.setup(), onLanguageChange = vi.fn()
  render(view({ ...props, onLanguageChange, session: signedIn ? session : null as unknown as Session }))
  const inMenu = phone && signedIn, guide = { name: 'Open page guide' }
  if (signedIn) await screen.findByRole('button', { name: 'Fleet area' })
  if (inMenu) {
    expect(screen.queryByRole('combobox', { name: 'Choose language' })).not.toBeInTheDocument(); expect(screen.queryByRole('button', { name: /^Assistant$|Open assistant/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', guide)).not.toBeInTheDocument()
    await user.click(document.querySelector('.user-menu__trigger')!)
  }
  const language = screen.getByRole('combobox', { name: 'Choose language' })
  expect(!!language.closest('.user-menu__panel')).toBe(inMenu)
  await user.selectOptions(language, 'tr'); expect(onLanguageChange).toHaveBeenCalledWith('tr')
  // UXF-01: the control opens the assistant side panel instead of leaving the page.
  if (signedIn) { const chat = screen.getByRole('button', { name: inMenu ? 'Assistant' : 'Open assistant' }); expect(!!chat.closest('.user-menu__panel')).toBe(inMenu); expect(chat.getAttribute('aria-controls')).toBe('copilot-drawer') }
  const help = screen.getByRole('button', guide)
  expect(!!help.closest('.user-menu__panel')).toBe(inMenu)
  if (inMenu) {
    await user.click(help)
    expect(document.querySelector('.user-menu__panel')).not.toBeVisible()
    await screen.findByRole('dialog'); await user.keyboard('{Escape}')
    await waitFor(() => expect(document.querySelector('.user-menu__trigger')).toHaveFocus())
  }
})

it('gives the focus of a closed drawer to the menu button of the page it opened, when that page brings its own shell', async () => {
  history.replaceState(null, '', '/app/fleet'); vi.stubGlobal('fetch', vi.fn(async () => response(menu)))
  const user = userEvent.setup(), first = render(view())
  await user.click(screen.getByRole('button', { name: 'Menu' }))
  await user.click(await within(screen.getByRole('dialog', { name: 'POSEIDON' })).findByRole('button', { name: 'Today' }))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  first.unmount(); const second = render(view())
  expect(screen.getByRole('button', { name: 'Menu' })).toHaveFocus()
  // A navigation that did not come from the drawer moves no focus.
  await user.click(await screen.findByRole('button', { name: 'Today' }))
  second.unmount(); render(view())
  expect(screen.getByRole('button', { name: 'Menu' })).not.toHaveFocus()
})

// UXF-04 (PO 21.12.2026): the saved company name stands in the top bar instead of the product subtitle, and an uploaded logo replaces the short mark.
it('shows the saved company name and logo of the tenant in the top bar after sign-in', async () => {
  const { resetTenantBranding } = await import('./tenant-branding'); resetTenantBranding()
  const branding = { configured: true, displayName: 'FICTIONAL Liman A.Ş.', shortName: 'FL', palette: 'ocean', mode: 'system', revision: 3, version: 9, savedAt: '2026-12-05T08:00:00Z',
    palettes: ['harbor', 'emerald', 'ocean', 'graphite'], modes: ['system', 'light', 'dark'], canEdit: false, logoState: 'PRESENT',
    logo: { url: '/api/v1/tenant-branding/logo?v=3', type: 'image/png', width: 240, height: 64, bytes: 2048 },
    logoLimits: { types: ['image/png', 'image/jpeg'], maxBytes: 131072, minPixels: 16, maxWidth: 1024, maxHeight: 512, wideWidth: 240, wideHeight: 64, square: 64 } }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(String(url).includes('tenant-branding') ? branding : menu)))
  // main.tsx reads the branding once per page; the shell itself only retries a refused read.
  const { loadTenantBranding } = await import('./tenant-branding'); loadTenantBranding()
  render(view())
  const brand = await screen.findByRole('link', { name: /^POSEIDON\b/ })
  await waitFor(() => expect(within(brand).getByText('FICTIONAL Liman A.Ş.')).toBeInTheDocument())
  expect(within(brand).getByTestId('tenant-logo')).toHaveAttribute('src', '/api/v1/tenant-branding/logo?v=3')
  resetTenantBranding()
})
// QA PR #82: the company switch ai.chat.enabled hides the assistant control and panel (the server refuses the chat as well).
it('hides the assistant control while the company switched the AI assistant off', async () => {
  history.replaceState(null, '', '/app/fleet'); resetAiSettingsCache()
  const ai = { key: 'ai.translation.enabled', translationEnabled: true, providerReady: true, tenantChoice: null, source: 'DEFAULT', canManage: false, canTranslate: false, version: 3, maxText: 2000,
    chatEnabled: false, chatChoice: false, chatSource: 'TENANT' }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => response(String(url).endsWith('/ai-settings') ? ai : { ...menu, destinations: [...menu.destinations, { key: 'poseidon-copilot', href: '/app/poseidon-copilot' }] })))
  render(view())
  await screen.findByRole('button', { name: 'Fleet area' })
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Open assistant' })).not.toBeInTheDocument())
  resetAiSettingsCache()
})