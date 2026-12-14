import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { EnterpriseChrome } from '../product/EnterpriseChrome'
import type { Session } from '../product/directory-contract'
import { changeAppLanguage } from '../i18n'

// USER-GUIDE-01 UG-1: UG-HELP-01 (open/close/keyboard/focus), UG-HELP-02 (no request on open),
// UG-HELP-04 (related pages limited to the caller's navigation), draft label, missing content, mobile.
vi.mock('../product/WorkspaceContextBar', () => ({ WorkspaceContextBar: () => <div>Scoped context</div> }))
vi.mock('../product/WorkspaceRoleNavigation', () => ({ WorkspaceRoleNavigation: () => <div>Scoped work view</div> }))
// Every locale now has every guide; drop one German page so the per-page EN fallback (D6) stays covered.
vi.mock('./content/de/help-de.ts', async importOriginal => {
  const actual = await importOriginal<{ default: Record<string, string> }>()
  return { default: Object.fromEntries(Object.entries(actual.default).filter(([path]) => path !== './fleet.md')) }
})
const session = { authenticated: true, canRead: true, canReadCompanies: true, canCreate: false, canSearch: false, setupRequired: false,
  tenantId: '10000000-0000-0000-0000-000000000001', actorId: '20000000-0000-0000-0000-000000000001', tenantName: 'FICTIONAL workspace', csrfToken: 'synthetic' } as Session
const restricted = { destinations: [{ key: 'today', href: '/app/today' }, { key: 'fleet', href: '/app/fleet' }], canSearch: false, canWriteRegulatory: false }
const response = (value: unknown) => new Response(JSON.stringify(value), { headers: { 'Content-Type': 'application/json' } })

function mount(path: string, menu = restricted, language: 'en' | 'tr' | 'de' = 'en') {
  history.replaceState(null, '', path)
  const fetcher = vi.fn(async () => response(menu))
  vi.stubGlobal('fetch', fetcher)
  const onNavigate = vi.fn()
  render(<div className="product-shell enterprise-shell"><EnterpriseChrome session={session} language={language} onLanguageChange={vi.fn()} onNavigate={onNavigate} title="Page title" mainId="test-main"/>
    <main id="test-main"><label>Notes<input aria-label="Notes"/></label><button>Work action</button></main></div>)
  return { fetcher, onNavigate }
}
// The locale chunk bundles every guide (54 pages); its first import can exceed the default 1 s wait.
const guideLoad = { timeout: 10000 }
const trigger = (name = 'Open page guide') => screen.getByRole('button', { name })
async function openedGuide() {
  const dialog = await screen.findByRole('dialog', { name: /Help/ })
  await within(dialog).findByRole('heading', { name: 'What this page is for' }, guideLoad)
  return dialog
}
afterEach(() => { vi.restoreAllMocks(); history.replaceState(null, '', '/') })

describe('page help panel', () => {
  it('opens beside the page title without any request, shows the draft label and returns focus on Escape', async () => {
    const { fetcher } = mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    const before = fetcher.mock.calls.length
    const button = trigger()
    // DESIGN-01: the page help trigger sits with the top-bar actions (notices · help · language · user menu).
    expect(button.closest('.enterprise-topbar-actions')).not.toBeNull()
    expect(button).toHaveAttribute('aria-keyshortcuts', 'Shift+?')
    await userEvent.click(button)
    const dialog = await openedGuide()
    expect(dialog).toHaveAttribute('aria-modal', 'true')
    expect(within(dialog).getByRole('note')).toHaveTextContent('Draft guide — awaiting expert review')
    expect(within(dialog).getByRole('tab', { name: 'Guide' })).toHaveAttribute('aria-selected', 'true')
    expect(within(dialog).getByRole('button', { name: 'Close help' })).toHaveFocus()
    // D2: opening and reading the guide starts no API request, command or AI call.
    expect(fetcher.mock.calls.length).toBe(before)
    await userEvent.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    await waitFor(() => expect(button).toHaveFocus())
    expect(fetcher.mock.calls.length).toBe(before)
  })

  it('opens with Shift+? but never while the user types in a field', async () => {
    mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    const field = screen.getByRole('textbox', { name: 'Notes' })
    field.focus()
    fireEvent.keyDown(field, { key: '?', shiftKey: true })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    fireEvent.keyDown(document.body, { key: '?', shiftKey: true })
    await openedGuide()
  })

  it('ignores Shift+? in a contentEditable region and while another modal is open', async () => {
    mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    const editor = document.createElement('div')
    editor.contentEditable = 'true'
    // jsdom does not derive isContentEditable from the attribute; a browser does.
    Object.defineProperty(editor, 'isContentEditable', { value: true })
    document.getElementById('test-main')!.append(editor)
    fireEvent.keyDown(editor, { key: '?', shiftKey: true })
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    const other = document.createElement('div')
    other.setAttribute('role', 'dialog'); other.setAttribute('aria-modal', 'true'); other.setAttribute('aria-label', 'Other modal')
    document.body.append(other)
    try {
      fireEvent.keyDown(document.body, { key: '?', shiftKey: true })
      expect(screen.queryByRole('dialog', { name: /Help/ })).not.toBeInTheDocument()
    } finally { other.remove() }
    fireEvent.keyDown(document.body, { key: '?', shiftKey: true, ctrlKey: true })
    expect(screen.queryByRole('dialog', { name: /Help/ })).not.toBeInTheDocument()
    fireEvent.keyDown(document.body, { key: '?', shiftKey: true })
    await openedGuide()
  })

  it('starts no XHR or beacon either when the guide opens and renders (D2)', async () => {
    const xhrOpen = vi.spyOn(XMLHttpRequest.prototype, 'open')
    const beacon = vi.fn(() => true)
    Object.defineProperty(navigator, 'sendBeacon', { value: beacon, configurable: true })
    try {
      const { fetcher } = mount('/app/today')
      await screen.findByRole('button', { name: 'Today area' })
      const before = fetcher.mock.calls.length
      await userEvent.click(trigger())
      const dialog = await openedGuide()
      await userEvent.click(within(dialog).getByRole('tab', { name: 'Why' }))
      await userEvent.click(within(dialog).getByRole('tab', { name: 'AI' }))
      expect(fetcher.mock.calls.length).toBe(before)
      expect(xhrOpen).not.toHaveBeenCalled()
      expect(beacon).not.toHaveBeenCalled()
    } finally { Reflect.deleteProperty(navigator, 'sendBeacon') }
  })

  it('traps Tab inside the panel and keeps the background inert', async () => {
    mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    expect(screen.getByRole('button', { name: 'Work action', hidden: true }).closest('[inert]')).not.toBeNull()
    const close = within(dialog).getByRole('button', { name: 'Close help' })
    await userEvent.tab({ shift: true })
    expect(dialog.contains(document.activeElement)).toBe(true)
    for (let i = 0; i < 20; i++) { await userEvent.tab(); expect(dialog.contains(document.activeElement)).toBe(true) }
    close.focus()
    await userEvent.click(close)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Work action' }).closest('[inert]')).toBeNull()
  })

  it('lists only related pages the caller can open, never naming or counting hidden ones (D3)', async () => {
    const { onNavigate } = mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    const related = within(dialog).getByRole('heading', { name: 'Related pages' }).closest('section')!
    expect(within(related).getAllByRole('link').map(link => link.textContent)).toEqual(['Fleet'])
    expect(related).not.toHaveTextContent(/Job board|Sources|Conflict|\d/)
    await userEvent.click(within(related).getByRole('link', { name: 'Fleet' }))
    expect(onNavigate).toHaveBeenCalledWith('/app/fleet', expect.any(Function))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('shows every granted related destination when the navigation contains them', async () => {
    mount('/app/today', { destinations: [{ key: 'today', href: '/app/today' }, { key: 'fleet', href: '/app/fleet' }, { key: 'tug-job-board', href: '/app/tug-job-board' }, { key: 'sources', href: '/app/sources' }], canSearch: false, canWriteRegulatory: false })
    await screen.findByRole('button', { name: 'Today area' })
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    const related = within(dialog).getByRole('heading', { name: 'Related pages' }).closest('section')!
    expect(within(related).getAllByRole('link')).toHaveLength(3)
  })

  it('shows a neutral pending state for a page without a guide and the Why/AI tabs make no call', async () => {
    // A real page outside the navigation contract has no guide key; every destination key now has (or will have) a guide.
    const { fetcher } = mount('/app/data-reconciliation')
    await screen.findByRole('button', { name: 'Today area' })
    const before = fetcher.mock.calls.length
    await userEvent.click(trigger())
    const dialog = await screen.findByRole('dialog', { name: /Help/ })
    expect(await within(dialog).findByText('The guide for this page is being prepared.')).toBeVisible()
    await userEvent.click(within(dialog).getByRole('tab', { name: 'Why' }))
    expect(within(dialog).getByText('This page has no separate Why view.')).toBeVisible()
    await userEvent.keyboard('{ArrowRight}')
    expect(within(dialog).getByRole('tab', { name: 'AI' })).toHaveAttribute('aria-selected', 'true')
    expect(within(dialog).getByRole('tab', { name: 'AI' })).toHaveFocus()
    expect(within(dialog).getByText(/makes no AI call/)).toBeVisible()
    expect(fetcher.mock.calls.length).toBe(before)
  })

  it('points the Why tab to the page own Why view on a page that has one', async () => {
    mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    await userEvent.click(within(dialog).getByRole('tab', { name: 'Why' }))
    expect(within(dialog).getByText(/never starts that read itself/)).toBeVisible()
  })

  it('uses the full-page layout at phone width', async () => {
    vi.stubGlobal('matchMedia', vi.fn((query: string) => ({ matches: query === '(max-width: 767px)', media: query, addEventListener: vi.fn(), removeEventListener: vi.fn() })))
    mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    expect(dialog).toHaveClass('help-panel--page')
    expect(dialog).not.toHaveClass('help-panel--side')
  })

  it('uses the side layout on desktop and renders the Turkish guide', async () => {
    mount('/app/today', restricted, 'tr')
    await screen.findByRole('button', { name: 'Bugün alanı' })
    await userEvent.click(trigger('Sayfa kılavuzunu aç'))
    const dialog = await screen.findByRole('dialog', { name: /Yardım/ })
    expect(await within(dialog).findByRole('heading', { name: 'Bu sayfa ne işe yarar' }, guideLoad)).toBeVisible()
    expect(dialog).toHaveClass('help-panel--side')
    expect(within(dialog).getByRole('note')).toHaveTextContent('Taslak kılavuz — uzman onayı bekliyor')
  })

  it('falls back, per page, to the English guide when the locale has no translation of it and says so (D6)', async () => {
    await act(async () => { await changeAppLanguage('de', false) })
    mount('/app/fleet', restricted, 'de')
    await userEvent.click(await screen.findByRole('button', { name: 'Seitenanleitung öffnen' }))
    const dialog = await screen.findByRole('dialog', { name: /Hilfe/ })
    expect(await within(dialog).findByRole('heading', { name: 'What this page is for' }, guideLoad)).toBeVisible()
    expect(within(dialog).getByText(/die englische Fassung wird angezeigt/)).toBeVisible()
    expect(within(dialog).getByRole('article')).toHaveAttribute('lang', 'en')
    // The EN original is the authored guide, not a machine draft.
    expect(within(dialog).queryByTestId('help-translation-unreviewed')).toBeNull()
  })

  it('renders a machine-drafted translation with the not-reviewed notice and EN screenshots (UG-5, D6)', async () => {
    await act(async () => { await changeAppLanguage('de', false) })
    mount('/app/today', restricted, 'de')
    await userEvent.click(await screen.findByRole('button', { name: 'Seitenanleitung öffnen' }))
    const dialog = await screen.findByRole('dialog', { name: /Hilfe/ })
    expect(await within(dialog).findByRole('heading', { name: 'Wofür diese Seite dient' }, guideLoad)).toBeVisible()
    expect(within(dialog).queryByText(/die englische Fassung wird angezeigt/)).toBeNull()
    expect(within(dialog).getByRole('article')).not.toHaveAttribute('lang')
    const notes = within(dialog).getAllByRole('note').map(note => note.textContent)
    expect(notes).toContain('Maschinelle Übersetzung — nicht geprüft. Wenn etwas unklar ist, sehen Sie in der englischen Anleitung nach.')
    expect(within(dialog).getByTestId('help-translation-unreviewed')).toBeVisible()
    // reviewed:false still shows the draft label as well.
    expect(notes).toContain('Anleitungsentwurf — Expertenprüfung ausstehend')
    // Section anchors stay the stable EN ids in every locale.
    expect(within(dialog).getByRole('heading', { name: 'Schritt für Schritt' })).toHaveAttribute('id', 'help-step-by-step')
    const step = within(dialog).getByRole('heading', { name: 'Schritt für Schritt' }).closest('section')!
    expect(within(step).getAllByRole('img')).toHaveLength(6)
  })

  it('shows the generated screenshot under each captured step, lazily and without an API request (UG-2)', async () => {
    const { fetcher } = mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    const before = fetcher.mock.calls.length
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    const step = within(dialog).getByRole('heading', { name: 'Step by step' }).closest('section')!
    const images = within(step).getAllByRole('img')
    expect(images.map(image => image.getAttribute('alt'))).toEqual([1, 2, 3, 4, 5, 6].map(n => `Screenshot, step ${n}`))
    for (const image of images) {
      expect(image).toHaveAttribute('loading', 'lazy')
      expect(image.closest('li')).not.toBeNull()
    }
    // D2: an <img> is a same-origin static asset fetched by the browser, never an API fetch().
    expect(fetcher.mock.calls.length).toBe(before)
  })

  it('offers the mobile capture for the full-page mobile panel and the desktop capture otherwise (UG-2, 65.03 p57-59)', async () => {
    mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    const step = within(dialog).getByRole('heading', { name: 'Step by step' }).closest('section')!
    const images = within(step).getAllByRole('img')
    expect(images).toHaveLength(6)
    for (const [index, image] of images.entries()) {
      const picture = image.parentElement!
      expect(picture.tagName).toBe('PICTURE')
      const sources = picture.querySelectorAll('source')
      expect(sources).toHaveLength(1)
      expect(sources[0]).toHaveAttribute('media', '(max-width: 767px)')
      expect(sources[0].getAttribute('srcset')).toMatch(new RegExp(`${index + 1}-mobile\\.png`))
      expect(image.getAttribute('src')).toMatch(new RegExp(`${index + 1}-desktop\\.png`))
    }
  })

  it('shows a neutral placeholder instead of the screenshot while offline (UG-2 / UG-DOC-04)', async () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    mount('/app/today')
    await screen.findByRole('button', { name: 'Today area' })
    await userEvent.click(trigger())
    const dialog = await openedGuide()
    const step = within(dialog).getByRole('heading', { name: 'Step by step' }).closest('section')!
    expect(within(step).queryAllByRole('img')).toHaveLength(0)
    expect(within(step).getAllByText('Screenshot available when online.')).toHaveLength(6)
  })
})
