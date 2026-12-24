import type { Locale } from './locales'

// REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): tell the offline shell worker which language this person uses, so it caches that
// language's catalog and help chunks next to the precached TR/EN shell. Only the locale code is sent; without a worker nothing happens.
export const offlineLocaleMessage = 'poseidon.offline.locale'
type WorkerContainer = Pick<ServiceWorkerContainer, 'controller' | 'getRegistration'>
export function rememberOfflineLocale(locale: Locale, container?: WorkerContainer | null): void {
  const workers = container ?? (typeof navigator !== 'undefined' && 'serviceWorker' in navigator ? navigator.serviceWorker : null)
  if (!workers) return
  const send = (worker: ServiceWorker | null | undefined) => { try { worker?.postMessage({ type: offlineLocaleMessage, locale }) } catch { /* best effort */ } }
  if (workers.controller) { send(workers.controller); return }
  // A page outside the worker scope (for example the sign-in page) still reaches the registered /app/ worker.
  void workers.getRegistration('/app/').then(registration => send(registration?.active), () => undefined)
}
