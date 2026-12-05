import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { App } from './App'
import { PilotTelemetryHost } from './product/PilotTelemetryHost'
import './styles.css'
import './design-system.css'
import './theme/theme-builder.css'
import { initializeAppLanguage } from './i18n'
import { initializeAppearance } from './theme/appearance-store'
import { loadTenantBranding } from './product/tenant-branding'

const disposeAppearance = initializeAppearance()
if (import.meta.hot) import.meta.hot.dispose(disposeAppearance)
// v6 system-branding: the tenant default palette/mode and text mark, once per page; without a session it stays on the product defaults.
if (window.location.pathname.startsWith('/app')) loadTenantBranding()

// Product modules register their local catalog loaders while App is imported.
// Resolve a stored locale before first paint; a failed catalog keeps Turkish.
void initializeAppLanguage().then(() => {
  createRoot(document.getElementById('root')!).render(<StrictMode><App /><PilotTelemetryHost /></StrictMode>)
})
