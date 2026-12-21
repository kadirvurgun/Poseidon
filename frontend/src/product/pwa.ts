import { prepareOfflineShell } from './offline-application'

// NP-07: the installable app and web push in the browser. The install offer is polite: the browser's own banner is held back, the app offers
// installing only where the person looks for it (My account > Devices), and "Not now" is remembered for 30 days. Nothing here changes what the
// offline shell caches or how offline records synchronise.
type InstallEvent = Event & { prompt: () => Promise<void>; userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }> }
const dismissKey = 'poseidon.install.dismissedAt'
const dismissDays = 30
let deferred: InstallEvent | null = null
let installed = false
const listeners = new Set<() => void>()
const notify = () => listeners.forEach(f => f())

export function captureInstallPrompt(target: Window = window) {
  target.addEventListener('beforeinstallprompt', event => { event.preventDefault(); deferred = event as InstallEvent; notify() })
  target.addEventListener('appinstalled', () => { deferred = null; installed = true; notify() })
}
export function installState(now = Date.now(), storage: Pick<Storage, 'getItem'> = localStorage): 'installed' | 'available' | 'dismissed' | 'unavailable' {
  if (installed || typeof matchMedia === 'function' && matchMedia('(display-mode: standalone)').matches) return 'installed'
  if (!deferred) return 'unavailable'
  const at = Number(storage.getItem(dismissKey))
  return Number.isFinite(at) && at > 0 && now - at < dismissDays * 86400000 ? 'dismissed' : 'available'
}
export const onInstallChange = (listener: () => void) => { listeners.add(listener); return () => { listeners.delete(listener) } }
export async function install(): Promise<'accepted' | 'dismissed' | 'unavailable'> {
  const event = deferred; if (!event) return 'unavailable'
  deferred = null; notify()
  await event.prompt()
  return (await event.userChoice).outcome
}
export function dismissInstall(now = Date.now(), storage: Pick<Storage, 'setItem'> = localStorage) { storage.setItem(dismissKey, String(now)); notify() }

// ---- Web push ----------------------------------------------------------------------------------------------
export const pushSupported = () => typeof window !== 'undefined' && 'serviceWorker' in navigator && 'PushManager' in window && 'Notification' in window
export function base64UrlBytes(value: string): Uint8Array<ArrayBuffer> {
  if (!/^[A-Za-z0-9_-]+$/.test(value)) throw new Error('invalid_key')
  const text = atob(value.replace(/-/g, '+').replace(/_/g, '/') + '='.repeat((4 - value.length % 4) % 4))
  return Uint8Array.from(text, c => c.charCodeAt(0))
}
export type BrowserSubscription = { endpoint: string; p256dh: string; auth: string }
const deviceKey = 'poseidon.push.device'
export const thisDevice = (storage: Pick<Storage, 'getItem'> = localStorage) => storage.getItem(deviceKey)
export const rememberDevice = (id: string | null, storage: Pick<Storage, 'setItem' | 'removeItem'> = localStorage) => { if (id) storage.setItem(deviceKey, id); else storage.removeItem(deviceKey) }

// The person asked for it: permission, the one service worker of the app (scope /app/) and a subscription for this server's public key.
export async function subscribeBrowser(publicKey: string, signal: AbortSignal): Promise<BrowserSubscription> {
  if (!pushSupported()) throw new Error('push_unsupported')
  if (await Notification.requestPermission() !== 'granted') throw new Error('push_permission_denied')
  await prepareOfflineShell(signal)
  const registration = await navigator.serviceWorker.getRegistration('/app/')
  if (!registration) throw new Error('push_unsupported')
  const existing = await registration.pushManager.getSubscription()
  const subscription = existing ?? await registration.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: base64UrlBytes(publicKey) })
  const json = subscription.toJSON()
  if (!json.endpoint || !json.keys?.p256dh || !json.keys.auth) throw new Error('push_unsupported')
  return { endpoint: json.endpoint, p256dh: json.keys.p256dh, auth: json.keys.auth }
}
export async function unsubscribeBrowser() {
  if (!pushSupported()) return
  const registration = await navigator.serviceWorker.getRegistration('/app/')
  await (await registration?.pushManager.getSubscription())?.unsubscribe()
}
