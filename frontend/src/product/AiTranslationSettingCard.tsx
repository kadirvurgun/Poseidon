import { useEffect, useState } from 'react'
import { Sparkles } from 'lucide-react'
import type { Locale } from '../i18n'
import { ApiError } from './api'
import { readAiSettings, resetAiSettingsCache, saveAiSettings, type AiSettings } from './ai-translation-api'
import './bilingual-text-field.css'

// UXF-02: the company switch "Yapay zekâ ile çeviri" (ai.translation.enabled) in the settings centre. The default is on while an AI
// service is configured on the server; a person with the approval right of the company settings turns it off or on. Without a
// configured service the switch stays off and says why. The server checks the switch on every translation.
const copy = {
  tr: {
    title: 'Yapay zekâ ile çeviri', key: 'Parametre: ai.translation.enabled',
    description: 'Tanım ekranlarında Türkçe metnin yanında "AI ile çevir" düğmesini gösterir. Düğme İngilizce karşılığı yapay zekâ ile önerir; öneri kaydetmeden önce düzeltilebilir.',
    on: 'Açık', off: 'Kapalı', defaultSource: 'Varsayılan değer (yapay zekâ hizmeti tanımlıysa açık)', tenantSource: 'Şirketin seçimi',
    noProvider: 'Sunucuda bir yapay zekâ hizmeti tanımlı değil; çeviri kullanılamaz. Sistem yöneticiniz Copilot hizmetini tanımladığında açılır.',
    readOnly: 'Bu ayarı değiştirmek için şirket ayarlarını onaylama yetkisi gerekir.', saved: 'Ayar kaydedildi.', conflict: 'Ayar bu arada değişti; güncel hâli gösteriliyor.',
    failed: 'Ayar kaydedilemedi. Lütfen tekrar deneyin.', loadFailed: 'Ayar okunamadı.', loading: 'Ayar okunuyor…',
    chatTitle: 'Yapay zekâ asistanı (sohbet)', chatKey: 'Parametre: ai.chat.enabled',
    chatDescription: 'Her ekranın sağındaki asistan panelini açar. Asistan, sorunuzu yanıtlamak için okuma yetkiniz olan kayıtlardan kısa metinleri sunucuda tanımlı yapay zekâ hizmetine gönderir; hizmet bunları saklamaz. Kapalıyken panel gizlenir ve sohbet kullanılamaz.',
  },
  en: {
    title: 'AI translation', key: 'Parameter: ai.translation.enabled',
    description: 'Shows the "Translate with AI" button next to the Turkish text on definition screens. The button proposes the English wording; the proposal can be edited before saving.',
    on: 'On', off: 'Off', defaultSource: 'Default value (on while an AI service is configured)', tenantSource: 'Company choice',
    noProvider: 'No AI service is configured on the server, so translation is unavailable. It becomes available when your administrator configures the Copilot service.',
    readOnly: 'Changing this setting needs the approval right of the company settings.', saved: 'Setting saved.', conflict: 'The setting changed meanwhile; the current value is shown.',
    failed: 'The setting could not be saved. Please try again.', loadFailed: 'The setting could not be read.', loading: 'Reading the setting…',
    chatTitle: 'AI assistant (chat)', chatKey: 'Parameter: ai.chat.enabled',
    chatDescription: 'Opens the assistant panel at the right of every screen. To answer, the assistant sends short texts of records you may read to the AI service configured on the server; the service does not keep them. While off, the panel is hidden and the chat cannot be used.',
  },
} as const

export function AiTranslationSettingCard({ language, csrf, initial }: { language: Locale; csrf: string | null; initial?: AiSettings | null }) {
  const t = copy[language === 'tr' ? 'tr' : 'en']
  const [settings, setSettings] = useState<AiSettings | null>(initial ?? null)
  const [state, setState] = useState<'loading' | 'ready' | 'failed'>(initial ? 'ready' : 'loading')
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState<{ tone: 'status' | 'alert'; text: string } | null>(null)
  useEffect(() => {
    if (initial) return
    const controller = new AbortController()
    readAiSettings(controller.signal).then(s => { setSettings(s); setState('ready') }, () => { if (!controller.signal.aborted) setState('failed') })
    return () => controller.abort()
  }, [initial])

  if (state === 'loading') return <p className="settings-hub__intro" role="status">{t.loading}</p>
  if (state === 'failed' || !settings) return <p className="settings-hub__intro" role="status">{t.loadFailed}</p>
  const locked = !settings.canManage || !settings.providerReady || !csrf

  // chat: the assistant switch; otherwise the translation switch (the other switch is sent unchanged).
  async function toggle(next: boolean, chat = false) {
    if (!settings || !csrf) return
    setBusy(true); setNotice(null)
    try {
      const saved = chat ? await saveAiSettings(settings.translationEnabled, settings.version, csrf, new AbortController().signal, next)
        : await saveAiSettings(next, settings.version, csrf, new AbortController().signal)
      setSettings(saved); resetAiSettingsCache(saved); setNotice({ tone: 'status', text: t.saved })
    } catch (error) {
      if (error instanceof ApiError && error.status === 409) {
        try { const fresh = await readAiSettings(new AbortController().signal); setSettings(fresh); resetAiSettingsCache(fresh) } catch { /* the old value stays shown */ }
        setNotice({ tone: 'alert', text: t.conflict })
      } else setNotice({ tone: 'alert', text: t.failed })
    } finally { setBusy(false) }
  }

  return <section className="settings-card ai-translation-setting" aria-labelledby="ai-translation-setting-title" data-testid="ai-translation-setting">
    <span className="settings-card__icon" aria-hidden="true"><Sparkles size={20}/></span>
    <h3 id="ai-translation-setting-title" className="settings-card__title">{t.title}</h3>
    <p className="settings-card__description">{t.description}</p>
    <label className="ai-translation-setting__switch">
      <input type="checkbox" role="switch" aria-label={t.title} checked={settings.translationEnabled} disabled={locked || busy} aria-describedby="ai-translation-setting-state"
        onChange={e => void toggle(e.target.checked)}/>
      <span>{settings.translationEnabled ? t.on : t.off}</span>
    </label>
    <p id="ai-translation-setting-state" className="settings-card__count">{settings.source === 'TENANT' ? t.tenantSource : t.defaultSource} · {t.key}</p>
    <h3 id="ai-chat-setting-title" className="settings-card__title">{t.chatTitle}</h3>
    <p className="settings-card__description">{t.chatDescription}</p>
    <label className="ai-translation-setting__switch">
      <input type="checkbox" role="switch" aria-label={t.chatTitle} checked={settings.chatEnabled} disabled={locked || busy} aria-describedby="ai-chat-setting-state"
        onChange={e => void toggle(e.target.checked, true)}/>
      <span>{settings.chatEnabled ? t.on : t.off}</span>
    </label>
    <p id="ai-chat-setting-state" className="settings-card__count">{settings.chatSource === 'TENANT' ? t.tenantSource : t.defaultSource} · {t.chatKey}</p>
    {!settings.providerReady ? <p role="note">{t.noProvider}</p> : !settings.canManage ? <p role="note">{t.readOnly}</p> : null}
    {notice && <p role={notice.tone}>{notice.text}</p>}
  </section>
}
