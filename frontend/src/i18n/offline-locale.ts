import type { Locale } from './locales'

// REST-FRONTEND-20261224 (OFFLINE-LOCALE-01): tell the offline shell worker which language this person uses, so it caches that
// language's catalog and help chunks next to the precached TR/EN shell. Only the locale code is sent; without a worker nothing happens.
// The active worker, and a new build's worker that is installing or waiting, all hear it, so an update keeps the same language.
export const offlineLocaleMessage = 'poseidon.offline.locale'
type WorkerContainer = Pick<ServiceWorkerContainer, 'controller' | 'getRegistration'>
export function rememberOfflineLocale(locale: Locale, container?: WorkerContainer | null): void {
  const workers = container ?? (typeof navigator !== 'undefined' && 'serviceWorker' in navigator ? navigator.serviceWorker : null)
  if (!workers) return
  const sent = new Set<ServiceWorker>()
  const send = (worker: ServiceWorker | null | undefined) => {
    if (!worker || sent.has(worker)) return
    sent.add(worker)
    try { worker.postMessage({ type: offlineLocaleMessage, locale }) } catch { /* best effort */ }
  }
  send(workers.controller)
  // A page outside the worker scope (for example the sign-in page) still reaches the registered /app/ worker. Best effort: a
  // browser or test double without getRegistration only reaches the controller.
  if (typeof workers.getRegistration !== 'function') return
  try {
    void Promise.resolve(workers.getRegistration('/app/')).then(registration => {
      send(registration?.active); send(registration?.waiting); send(registration?.installing)
    }, () => undefined)
  } catch { /* best effort */ }
}
