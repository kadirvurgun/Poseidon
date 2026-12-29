import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { App } from './App'
import { PilotTelemetryHost } from './product/PilotTelemetryHost'
import { SessionExpiredNotice } from './product/SessionExpiredNotice'
import { LanguageFallbackNotice } from './components/LanguageFallbackNotice'
import { installSessionKeeper } from './product/session-keeper'
import './i18n/presentation'
// QA-049: the one UI family (Geist, with Turkish glyphs) and Geist Mono for technical codes, served with the app.
import '@fontsource-variable/geist/wght.css'
import '@fontsource-variable/geist-mono/wght.css'
import './styles.css'
import './design-system.css'
import './theme/theme-builder.css'
import './components/data-table.css'
import { initializeAppLanguage } from './i18n'
import { initializeAppearance } from './theme/appearance-store'
import { loadTenantBranding } from './product/tenant-branding'
import { captureInstallPrompt } from './product/pwa'

const disposeAppearance = initializeAppearance()
// NP-07: the browser's install banner is held back; My account > Devices offers installing when the person looks for it.
captureInstallPrompt()
// U-03: keep the server session alive during active work and handle a 401 once for the whole application.
const disposeSessionKeeper = installSessionKeeper()
if (import.meta.hot) import.meta.hot.dispose(disposeSessionKeeper)
if (import.meta.hot) import.meta.hot.dispose(disposeAppearance)
// v6 system-branding: the tenant default palette/mode and text mark, once per page; without a session it stays on the product defaults.
if (window.location.pathname.startsWith('/app')) loadTenantBranding()

// Product modules register their local catalog loaders while App is imported.
// Resolve a stored locale before first paint; a catalog that cannot load (offline, not cached) shows English with a notice.
void initializeAppLanguage().then(() => {
  createRoot(document.getElementById('root')!).render(<StrictMode><App /><PilotTelemetryHost /><SessionExpiredNotice /><LanguageFallbackNotice /></StrictMode>)
})
