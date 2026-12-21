import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Sparkles, Undo2 } from 'lucide-react'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { ApiError } from './api'
import { aiTranslationMaxText, loadAiSettingsOnce, translateText, type AiSettings } from './ai-translation-api'
import { EnterpriseField } from './EnterprisePatterns'
import './bilingual-text-field.css'

// UXF-02 (user feedback 21.12.2026): the Turkish and the English wording of one definition text, side by side. "AI ile çevir" next to
// the English field asks the server for a proposal from the Turkish text; while it waits, the AI icon turns and the English field is
// read-only. The proposal replaces the English text and stays editable; "Geri al" brings back what was there before. The button is
// shown only when the company switch "Yapay zekâ ile çeviri" is on and the person may translate (the server checks both again).
type Language = 'tr' | 'en'
// Turkish for Turkish, English for every other screen language (the field pair itself is always Turkish + English).
const pick = (language: Locale): Language => language === 'tr' ? 'tr' : 'en'
const copy = {
  tr: {
    en: 'İngilizce karşılığı', translate: 'AI ile çevir', translating: 'Çevriliyor…', undo: 'Geri al', filled: 'İngilizce karşılık yapay zekâ ile dolduruldu. Kaydetmeden önce kontrol edin.',
    needTr: 'Önce Türkçe metni yazın.', tooLong: `Metin en fazla ${aiTranslationMaxText} karakter olabilir.`,
    failed: 'Çeviri şu anda yapılamadı. İngilizce karşılığı elle yazabilirsiniz.', disabled: 'Yapay zekâ ile çeviri şirket ayarlarında kapalı.',
    limit: 'Kısa sürede çok fazla çeviri istendi. Biraz sonra tekrar deneyin.', refused: 'Bu metin için çeviri önerisi alınamadı. İngilizce karşılığı elle yazın.',
    hint: 'İsteğe bağlı. Boş bırakılırsa İngilizce ekranlarda Türkçe metin gösterilir.',
  },
  en: {
    en: 'English wording', translate: 'Translate with AI', translating: 'Translating…', undo: 'Undo', filled: 'The English wording was filled by AI. Check it before saving.',
    needTr: 'Type the Turkish text first.', tooLong: `The text can have at most ${aiTranslationMaxText} characters.`,
    failed: 'The translation is not available right now. You can type the English wording yourself.', disabled: 'AI translation is switched off in the company settings.',
    limit: 'Too many translations in a short time. Try again a little later.', refused: 'No translation could be proposed for this text. Type the English wording yourself.',
    hint: 'Optional. When empty, English screens show the Turkish text.',
  },
} as const

// The server refusal of an English wording (too_long, invalid_text), for the form that shows field errors.
export const bilingualInvalidText = (language: Locale) => bilingualInvalid[pick(language)]
export const bilingualInvalid = {
  tr: 'İngilizce karşılık çok uzun ya da geçersiz karakter içeriyor.',
  en: 'The English wording is too long or contains invalid characters.',
} as const

export type BilingualPart = Readonly<{ id: string; value: string; onChange: (value: string) => void; maxLength: number; error?: string; describedBy?: string; required?: boolean }>
export type BilingualTextFieldProps = Readonly<{
  label: string; tr: BilingualPart; en: BilingualPart; csrf: string; language: Locale
  multiline?: boolean; size?: 'short' | 'medium' | 'full'; disabled?: boolean
  // The screen's own field error (for example FieldError); by default a small text with the id <field id>-error.
  renderError?: (id: string, message: string | undefined) => ReactNode
  // Tests and screens that already hold the setting can pass it; otherwise it is read once per page load.
  settings?: AiSettings | null
}>

function useAiSettings(given: AiSettings | null | undefined): AiSettings | null {
  const [loaded, setLoaded] = useState<AiSettings | null>(null)
  useEffect(() => {
    if (given !== undefined) return
    let live = true
    void loadAiSettingsOnce().then(s => { if (live) setLoaded(s) })
    return () => { live = false }
  }, [given])
  return given !== undefined ? given : loaded
}

export function BilingualTextField({ label, tr, en, csrf, language, multiline, size = 'medium', disabled, settings, renderError }: BilingualTextFieldProps) {
  const t = copy[pick(language)]
  const ai = useAiSettings(settings)
  const show = !!ai?.translationEnabled && ai.canTranslate
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState<{ tone: 'status' | 'alert'; text: string } | null>(null)
  const [previous, setPrevious] = useState<string | null>(null)
  const abort = useRef<AbortController | null>(null)
  useEffect(() => () => abort.current?.abort(), [])

  async function translate() {
    const source = tr.value.trim()
    if (!source) { setMessage({ tone: 'alert', text: t.needTr }); return }
    if (source.length > aiTranslationMaxText) { setMessage({ tone: 'alert', text: t.tooLong }); return }
    abort.current?.abort(); const controller = new AbortController(); abort.current = controller
    setBusy(true); setMessage(null)
    try {
      const text = await translateText(source, 'tr', 'en', csrf, controller.signal)
      if (controller.signal.aborted) return
      const before = en.value
      en.onChange(text.slice(0, en.maxLength))
      setPrevious(before.trim() ? before : null)
      setMessage({ tone: 'status', text: t.filled })
    } catch (error) {
      if (controller.signal.aborted) return
      const code = error instanceof ApiError ? error.code : ''
      setMessage({ tone: 'alert', text: code === 'translation_disabled' ? t.disabled : code === 'request_limit' ? t.limit : code === 'translation_refused' ? t.refused : t.failed })
    } finally {
      if (!controller.signal.aborted) setBusy(false)
    }
  }
  function undo() { if (previous !== null) { en.onChange(previous); setPrevious(null); setMessage(null) } }

  const describe = (part: BilingualPart, extra?: string) => [part.describedBy, part.error ? `${part.id}-error` : '', extra ?? ''].filter(Boolean).join(' ') || undefined
  const control = (part: BilingualPart, lang: Language, extra?: string, readOnly?: boolean) => {
    const common = { id: part.id, value: part.value, maxLength: part.maxLength, lang, disabled, readOnly, 'aria-invalid': !!part.error || undefined,
      'aria-describedby': describe(part, extra), onChange: (e: { target: { value: string } }) => part.onChange(e.target.value) }
    return multiline ? <textarea {...common}/> : <input {...common} autoComplete="off"/>
  }
  const errorOf = (part: BilingualPart) => renderError ? renderError(`${part.id}-error`, part.error)
    : part.error && <small id={`${part.id}-error`} className="field-error">{part.error}</small>
  const messageId = `${en.id}-ai-message`
  return <div className="bilingual-text-field" data-size={size}>
    <EnterpriseField htmlFor={tr.id} size={size} required={tr.required} label={label}>
      {control(tr, 'tr')}
      {errorOf(tr)}
    </EnterpriseField>
    <EnterpriseField htmlFor={en.id} size={size} required={en.required} label={`${label} – ${t.en}`}>
      <div className="bilingual-text-field__en">
        {control(en, 'en', [`${en.id}-hint`, message ? messageId : ''].filter(Boolean).join(' '), busy)}
        {show && <Button type="button" variant="outline" size="sm" className="bilingual-text-field__ai" disabled={disabled || busy || !tr.value.trim()}
          aria-busy={busy || undefined} aria-controls={en.id} title={t.translate} onClick={() => void translate()}>
          <Sparkles aria-hidden="true" className={busy ? 'bilingual-text-field__spin' : undefined} data-testid="ai-icon"/>
          <span>{busy ? t.translating : t.translate}</span>
        </Button>}
      </div>
      <small id={`${en.id}-hint`}>{t.hint}</small>
      {errorOf(en)}
      {message && <small id={messageId} role={message.tone} className={message.tone === 'alert' ? 'field-error' : 'bilingual-text-field__note'}>
        {message.text}
        {message.tone === 'status' && previous !== null && <button type="button" className="bilingual-text-field__undo" onClick={undo}><Undo2 aria-hidden="true"/>{t.undo}</button>}
      </small>}
    </EnterpriseField>
  </div>
}
