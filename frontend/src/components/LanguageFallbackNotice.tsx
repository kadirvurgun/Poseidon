import { nativeLocaleNames, text, useLanguageStatus } from '../i18n'
import './LanguageSelector.css'

// REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): one visible notice for the whole application when the selected language is not cached
// on this device and the device is offline. The page is shown in English (never blank strings) until the language loads again.
export function LanguageFallbackNotice() {
  const status = useLanguageStatus()
  if (!status.fallbackFrom) return null
  return <div className="language-fallback-notice" role="status" data-testid="language-fallback-notice" lang={status.locale}>
    {text(status.locale, 'common:languageOfflineFallback', { language: nativeLocaleNames[status.fallbackFrom] })}
  </div>
}
