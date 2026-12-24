import { act, cleanup, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, i18n, preferredLocale, registerLocaleLoader, useLanguageStatus } from './index'
import { rememberOfflineLocale } from './offline-locale'
import { LanguageFallbackNotice } from '../components/LanguageFallbackNotice'

// REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): the page tells the worker which language to cache; a language that cannot load
// while offline shows English with a visible notice (no blank strings) and is retried when the device is online again.
const disposers: (() => void)[] = []
beforeEach(async () => { localStorage.clear(); await changeAppLanguage('tr', false) })
afterEach(() => { cleanup(); vi.restoreAllMocks(); for (const dispose of disposers.splice(0)) dispose() })
const unavailable = () => registerLocaleLoader(async locale => { if (locale === 'de') throw new Error('Failed to fetch dynamically imported module') })
function Status() { const s = useLanguageStatus(); return <output data-testid="status">{s.locale}|{s.fallbackFrom ?? '-'}|{String(s.failed)}</output> }

describe('selected language for the offline shell', () => {
  it('posts only the locale code to the controlling worker, or to the /app/ registration, and is silent without a worker', async () => {
    const controller = { postMessage: vi.fn() }
    rememberOfflineLocale('de', { controller, getRegistration: vi.fn(async () => ({ active: controller })) } as never)
    await new Promise(resolve => setTimeout(resolve, 0))
    expect(controller.postMessage).toHaveBeenCalledExactlyOnceWith({ type: 'poseidon.offline.locale', locale: 'de' })
    // A new build's worker that is installing or waiting hears it too, so the update keeps the language.
    const waiting = { postMessage: vi.fn() }, installing = { postMessage: vi.fn() }
    rememberOfflineLocale('it', { controller: null, getRegistration: vi.fn(async () => ({ active: null, waiting, installing })) } as never)
    await vi.waitFor(() => expect(installing.postMessage).toHaveBeenCalledExactlyOnceWith({ type: 'poseidon.offline.locale', locale: 'it' }))
    expect(waiting.postMessage).toHaveBeenCalledExactlyOnceWith({ type: 'poseidon.offline.locale', locale: 'it' })
    const active = { postMessage: vi.fn() }, getRegistration = vi.fn(async () => ({ active }))
    rememberOfflineLocale('fr', { controller: null, getRegistration } as never)
    await vi.waitFor(() => expect(active.postMessage).toHaveBeenCalledExactlyOnceWith({ type: 'poseidon.offline.locale', locale: 'fr' }))
    expect(getRegistration).toHaveBeenCalledWith('/app/')
    expect(() => rememberOfflineLocale('fr', { controller: null, getRegistration: vi.fn(async () => undefined) } as never)).not.toThrow()
    expect(() => rememberOfflineLocale('fr', null)).not.toThrow()
    // A worker container without getRegistration (older browser, test double) still reaches the controller and never throws.
    const only = { postMessage: vi.fn() }
    expect(() => rememberOfflineLocale('fr', { controller: only } as never)).not.toThrow()
    expect(only.postMessage).toHaveBeenCalledOnce()
    expect(() => rememberOfflineLocale('fr', { controller: null, getRegistration: () => { throw new Error('denied') } } as never)).not.toThrow()
  })
  it('falls back to English with a visible notice when the selected language is not cached offline, saving the choice', async () => {
    localStorage.setItem('poseidon.locale', 'tr')
    disposers.push(unavailable())
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    render(<><Status /><LanguageFallbackNotice /></>)
    await act(async () => { await changeAppLanguage('de') })
    expect(i18n.language).toBe('en')
    expect(document.documentElement.lang).toBe('en')
    expect(screen.getByTestId('status')).toHaveTextContent('en|de|false')
    const notice = screen.getByTestId('language-fallback-notice')
    expect(notice).toHaveAttribute('role', 'status')
    expect(notice).toHaveTextContent('Deutsch is not yet available offline on this device. English is shown until the device is online again.')
    expect(localStorage.getItem('poseidon.locale')).toBe('de')
    expect(preferredLocale()).toBe('de')
  })
  it('retries the latest language chosen offline once the device is online again', async () => {
    let reachable = false
    disposers.push(registerLocaleLoader(async locale => { if ((locale === 'de' || locale === 'fr') && !reachable) throw new Error('offline') }))
    vi.spyOn(navigator, 'onLine', 'get').mockImplementation(() => reachable)
    render(<Status />)
    await act(async () => { await changeAppLanguage('de') })
    await act(async () => { await changeAppLanguage('fr') })
    expect(screen.getByTestId('status')).toHaveTextContent('en|fr|false')
    reachable = true
    await act(async () => { window.dispatchEvent(new Event('online')); await vi.waitFor(() => expect(i18n.language).toBe('fr')) })
    expect(localStorage.getItem('poseidon.locale')).toBe('fr')
  })
  it('falls back to English for a saved language that cannot load at start-up and retries it once online', async () => {
    let reachable = false
    disposers.push(registerLocaleLoader(async locale => { if (locale === 'de' && !reachable) throw new Error('offline') }))
    render(<><Status /><LanguageFallbackNotice /></>)
    await act(async () => { await changeAppLanguage('de', false) })
    expect(screen.getByTestId('status')).toHaveTextContent('en|de|false')
    reachable = true
    await act(async () => { window.dispatchEvent(new Event('online')); await vi.waitFor(() => expect(i18n.language).toBe('de')) })
    expect(screen.getByTestId('status')).toHaveTextContent('de|-|false')
    expect(screen.queryByTestId('language-fallback-notice')).toBeNull()
  })
  it('keeps the previous selection (no English fallback) when an online change fails', async () => {
    disposers.push(unavailable())
    render(<><Status /><LanguageFallbackNotice /></>)
    await act(async () => { await changeAppLanguage('de') })
    expect(screen.getByTestId('status')).toHaveTextContent('tr|-|true')
    expect(screen.queryByTestId('language-fallback-notice')).toBeNull()
  })
})
