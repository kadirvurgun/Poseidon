import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { BilingualTextField } from './BilingualTextField'
import { AiTranslationSettingCard } from './AiTranslationSettingCard'
import { decodeAiSettings, resetAiSettingsCache, type AiSettings } from './ai-translation-api'

// UXF-02 "AI ile çevir": mocked API only; synthetic texts, no credential exists.
const settings = (patch: Partial<AiSettings> = {}): AiSettings => ({ key: 'ai.translation.enabled', translationEnabled: true, providerReady: true, tenantChoice: null,
  source: 'DEFAULT', canManage: true, canTranslate: true, version: null, maxText: 2000, chatEnabled: true, chatChoice: null, chatSource: 'DEFAULT', ...patch })
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
const fetcher = vi.fn()
let calls: { url: string; method: string; body: unknown; headers: Record<string, string> }[] = []
beforeEach(() => {
  calls = []; fetcher.mockReset(); resetAiSettingsCache()
  vi.stubGlobal('fetch', fetcher)
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks() })

function Form({ given, initialEn = '', tr = 'Liman römorkörü' }: { given?: AiSettings | null; initialEn?: string; tr?: string }) {
  const [name, setName] = useState(tr), [nameEn, setNameEn] = useState(initialEn)
  return <form><BilingualTextField label="Ad" csrf="synthetic-only" language="tr" settings={given}
    tr={{ id: 'x-name', value: name, onChange: setName, maxLength: 120, required: true }}
    en={{ id: 'x-nameEn', value: nameEn, onChange: setNameEn, maxLength: 120 }}/></form>
}
const record = (status: number, body: unknown) => fetcher.mockImplementation(async (url: string, init?: RequestInit) => {
  calls.push({ url, method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null, headers: init?.headers as Record<string, string> })
  return json(body, status)
})

describe('BilingualTextField', () => {
  it('shows the Turkish and the English field and the button only while the switch is on', async () => {
    const { unmount } = render(<Form given={settings()}/>)
    expect(screen.getByLabelText(/^Ad \(zorunlu\)/)).toHaveValue('Liman römorkörü')
    expect(screen.getByLabelText('Ad – İngilizce karşılığı')).toHaveValue('')
    expect(screen.getByRole('button', { name: 'AI ile çevir' })).toBeEnabled()
    unmount()
    const off = render(<Form given={settings({ translationEnabled: false })}/>)
    expect(screen.queryByRole('button', { name: 'AI ile çevir' })).toBeNull()
    expect(screen.getByLabelText('Ad – İngilizce karşılığı')).toBeInTheDocument()
    off.unmount()
    // A person without a write right, or a server without an AI service, gets no button either.
    render(<Form given={settings({ canTranslate: false })}/>)
    expect(screen.queryByRole('button', { name: 'AI ile çevir' })).toBeNull()
  })

  it('reads the switch from the server when the screen does not pass it; a failed read hides the button', async () => {
    record(200, settings())
    const { unmount } = render(<Form/>)
    expect(await screen.findByRole('button', { name: 'AI ile çevir' })).toBeInTheDocument()
    expect(calls[0].url).toBe('/api/v1/ai-settings')
    unmount(); resetAiSettingsCache(); fetcher.mockReset(); fetcher.mockResolvedValue(json({ code: 'permission_denied' }, 403))
    render(<Form/>)
    await waitFor(() => expect(fetcher).toHaveBeenCalled())
    expect(screen.queryByRole('button', { name: 'AI ile çevir' })).toBeNull()
  })

  it('fills the English field from the Turkish text and shows the AI icon while waiting', async () => {
    let answer: (r: Response) => void = () => {}
    fetcher.mockImplementation((url: string, init?: RequestInit) => {
      calls.push({ url, method: init?.method ?? 'GET', body: init?.body ? JSON.parse(String(init.body)) : null, headers: init?.headers as Record<string, string> })
      return new Promise<Response>(resolve => { answer = resolve })
    })
    const user = userEvent.setup()
    render(<Form given={settings()}/>)
    await user.click(screen.getByRole('button', { name: 'AI ile çevir' }))
    const waiting = screen.getByRole('button', { name: 'Çevriliyor…' })
    expect(waiting).toBeDisabled(); expect(waiting).toHaveAttribute('aria-busy', 'true')
    expect(screen.getByTestId('ai-icon')).toHaveClass('bilingual-text-field__spin')
    expect(screen.getByLabelText('Ad – İngilizce karşılığı')).toHaveAttribute('readonly')
    expect(calls[0]).toMatchObject({ url: '/api/v1/translations', method: 'POST', body: { text: 'Liman römorkörü', from: 'tr', to: 'en' } })
    expect(calls[0].headers['X-CSRF-TOKEN']).toBe('synthetic-only')
    await act(async () => answer(json({ text: 'Harbour tug', from: 'tr', to: 'en', provider: 'ANTHROPIC' })))
    expect(await screen.findByDisplayValue('Harbour tug')).toHaveAttribute('id', 'x-nameEn')
    expect(screen.getByRole('status')).toHaveTextContent('yapay zekâ ile dolduruldu')
    expect(screen.getByRole('button', { name: 'AI ile çevir' })).toBeEnabled()
    expect(screen.getByLabelText('Ad – İngilizce karşılığı')).not.toHaveAttribute('readonly')
  })

  it('replaces an earlier English text and can bring it back', async () => {
    record(200, { text: 'Harbour tug', from: 'tr', to: 'en', provider: 'ANTHROPIC' })
    const user = userEvent.setup()
    render(<Form given={settings()} initialEn="Port tug"/>)
    await user.click(screen.getByRole('button', { name: 'AI ile çevir' }))
    expect(await screen.findByDisplayValue('Harbour tug')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Geri al' }))
    expect(screen.getByLabelText('Ad – İngilizce karşılığı')).toHaveValue('Port tug')
  })

  it('says in Turkish why there is no translation and keeps the English field as it was', async () => {
    const user = userEvent.setup()
    record(503, { code: 'translation_unavailable' })
    const { unmount } = render(<Form given={settings()} initialEn="Port tug"/>)
    await user.click(screen.getByRole('button', { name: 'AI ile çevir' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Çeviri şu anda yapılamadı')
    expect(screen.getByLabelText('Ad – İngilizce karşılığı')).toHaveValue('Port tug')
    unmount(); record(422, { code: 'translation_disabled' })
    const second = render(<Form given={settings()}/>)
    await user.click(screen.getByRole('button', { name: 'AI ile çevir' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('şirket ayarlarında kapalı')
    second.unmount(); record(429, { code: 'request_limit' })
    render(<Form given={settings()}/>)
    await user.click(screen.getByRole('button', { name: 'AI ile çevir' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('çok fazla çeviri')
  })

  it('asks for the Turkish text first and sends nothing without it', async () => {
    render(<Form given={settings()} tr=""/>)
    expect(screen.getByRole('button', { name: 'AI ile çevir' })).toBeDisabled()
    expect(fetcher).not.toHaveBeenCalled()
  })
})

describe('ai settings contract and switch', () => {
  it('decodes strictly', () => {
    expect(decodeAiSettings(settings()).translationEnabled).toBe(true)
    expect(() => decodeAiSettings({ ...settings(), key: 'other' })).toThrow()
    expect(() => decodeAiSettings({ ...settings(), source: 'GUESS' })).toThrow()
  })

  it('shows the default, lets a manager turn it off and sends the version', async () => {
    record(200, settings({ translationEnabled: false, tenantChoice: false, source: 'TENANT', version: 7 }))
    const user = userEvent.setup()
    render(<AiTranslationSettingCard language="tr" csrf="synthetic-only" initial={settings({ version: null })}/>)
    expect(screen.getByText('Yapay zekâ ile çeviri')).toBeInTheDocument()
    expect(screen.getAllByText(/Varsayılan değer/)).toHaveLength(2)
    const toggle = screen.getByRole('switch', { name: 'Yapay zekâ ile çeviri' }); expect(toggle).toBeChecked()
    await user.click(toggle)
    await waitFor(() => expect(screen.getByRole('switch', { name: 'Yapay zekâ ile çeviri' })).not.toBeChecked())
    expect(calls[0]).toMatchObject({ url: '/api/v1/ai-settings', method: 'PUT', body: { translationEnabled: false, expectedVersion: null } })
    expect(screen.getByText(/Şirketin seçimi/)).toBeInTheDocument()
    expect(screen.getByRole('status')).toHaveTextContent('Ayar kaydedildi.')
  })

  it('stays locked without an AI service or without the approval right', () => {
    const { unmount } = render(<AiTranslationSettingCard language="tr" csrf="synthetic-only" initial={settings({ providerReady: false, translationEnabled: false })}/>)
    expect(screen.getByRole('switch', { name: 'Yapay zekâ ile çeviri' })).toBeDisabled(); expect(screen.getByRole('note')).toHaveTextContent('yapay zekâ hizmeti tanımlı değil')
    unmount()
    render(<AiTranslationSettingCard language="tr" csrf="synthetic-only" initial={settings({ canManage: false })}/>)
    expect(screen.getByRole('switch', { name: 'Yapay zekâ ile çeviri' })).toBeDisabled(); expect(screen.getByRole('note')).toHaveTextContent('onaylama yetkisi')
    expect(screen.getByRole('switch', { name: 'Yapay zekâ asistanı (sohbet)' })).toBeDisabled()
  })

  // QA PR #82: the company's consent to send record texts to the AI service in the assistant conversation.
  it('lets a manager turn the assistant chat off without touching the translation switch', async () => {
    record(200, settings({ chatEnabled: false, chatChoice: false, chatSource: 'TENANT', version: 8 }))
    const user = userEvent.setup()
    render(<AiTranslationSettingCard language="tr" csrf="synthetic-only" initial={settings({ version: 7 })}/>)
    expect(screen.getByText(/yapay zekâ hizmetine gönderir/)).toBeInTheDocument()
    const chat = screen.getByRole('switch', { name: 'Yapay zekâ asistanı (sohbet)' }); expect(chat).toBeChecked()
    await user.click(chat)
    await waitFor(() => expect(screen.getByRole('switch', { name: 'Yapay zekâ asistanı (sohbet)' })).not.toBeChecked())
    expect(calls[0]).toMatchObject({ method: 'PUT', body: { translationEnabled: true, expectedVersion: 7, chatEnabled: false } })
    expect(screen.getByRole('switch', { name: 'Yapay zekâ ile çeviri' })).toBeChecked()
    expect(() => decodeAiSettings({ ...settings(), chatEnabled: 'yes' })).toThrow()
  })
})
