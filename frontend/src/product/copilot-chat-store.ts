import { useCallback, useSyncExternalStore } from 'react'
import { ApiError } from './api'
import { copilotChatApi, type ChatReply, type ChatTurn } from './copilot-chat-api'

// UXF-01: one conversation per signed-in person and browser tab. It lives in this module, so that the many shells of the app (every page mounts its own
// top bar) share it and a reply that arrives after a page change is not lost, and in sessionStorage, so that a reload keeps it. Nothing goes to the server
// except the turns of a question.
export type ChatMessage =
  | { id: string; role: 'user'; text: string }
  | { id: string; role: 'assistant'; text: string; reply: Omit<ChatReply, 'text'> }
  | { id: string; role: 'error'; code: string }
  | { id: string; role: 'note'; code: 'cancelled' }
export type ChatState = { open: boolean; messages: ChatMessage[]; pending: boolean }

const maxKept = 80
const empty: ChatState = { open: false, messages: [], pending: false }
const storageKey = (owner: string) => `poseidon.copilot.chat.v1:${owner}`
type Store = { state: ChatState; listeners: Set<() => void>; running: AbortController | null }
const stores = new Map<string, Store>()
let sequence = 0
const nextId = () => `${Date.now().toString(36)}-${(++sequence).toString(36)}`

function load(owner: string): ChatState {
  try {
    const raw = window.sessionStorage.getItem(storageKey(owner)); if (!raw) return empty
    const value = JSON.parse(raw) as Partial<ChatState>
    const messages = Array.isArray(value.messages) ? value.messages.filter((m): m is ChatMessage => !!m && typeof m === 'object' && typeof (m as ChatMessage).id === 'string'
      && ['user', 'assistant', 'error', 'note'].includes((m as ChatMessage).role)) : []
    // QA-028 (UAT 29.12.2026): a reload never reopens the panel; only the conversation is kept for the tab.
    return { open: false, messages: messages.slice(-maxKept), pending: false }
  } catch { return empty }
}
function store(owner: string): Store {
  let s = stores.get(owner)
  if (!s) { s = { state: load(owner), listeners: new Set(), running: null }; stores.set(owner, s) }
  return s
}
function set(owner: string, change: (state: ChatState) => ChatState) {
  const s = store(owner); s.state = change(s.state)
  try { window.sessionStorage.setItem(storageKey(owner), JSON.stringify({ messages: s.state.messages.slice(-maxKept) })) } catch { /* Storage full or blocked: the conversation stays in memory. */ }
  s.listeners.forEach(listener => listener())
}
const append = (message: ChatMessage) => (state: ChatState): ChatState => ({ ...state, messages: [...state.messages, message].slice(-maxKept) })

// The turns of the conversation: questions and answers with text; errors and notes stay in the panel only.
export const turnsOf = (messages: ChatMessage[]): ChatTurn[] => messages.flatMap(m => m.role === 'user' || m.role === 'assistant' && m.text.trim() ? [{ role: m.role, text: m.text }] : [])

export function errorCode(error: unknown): string {
  if (error instanceof ApiError) return error.code === 'request_failed' && error.status >= 500 ? 'copilot_unavailable' : error.code
  if (error instanceof TypeError || typeof navigator !== 'undefined' && navigator.onLine === false) return 'offline'
  return 'failed'
}

// QA-028: the page (pathname) on which the panel was opened; the panel lays over that page only and closes when the person moves to another one.
const openedOn = new Map<string, string>()
const currentPath = () => typeof window === 'undefined' ? '' : window.location.pathname

export const copilotChat = {
  setOpen: (owner: string, open: boolean, path: string = currentPath()) => {
    if (open) openedOn.set(owner, path); else openedOn.delete(owner)
    set(owner, state => state.open === open ? state : { ...state, open })
  },
  // Called by the shell with the page it shows: an open panel that belongs to another page closes (the conversation stays).
  closeAfterNavigation(owner: string, path: string) {
    const s = store(owner); if (!s.state.open || openedOn.get(owner) === path) return
    openedOn.delete(owner); set(owner, state => ({ ...state, open: false }))
  },
  async send(owner: string, text: string, vesselId: string | null) {
    const s = store(owner), question = text.trim(); if (!question || s.state.pending) return
    const controller = new AbortController(); s.running = controller
    set(owner, state => ({ ...append({ id: nextId(), role: 'user', text: question })(state), pending: true }))
    try {
      const { text: answer, ...reply } = await copilotChatApi.send(turnsOf(s.state.messages), vesselId, controller.signal)
      if (!controller.signal.aborted) set(owner, append({ id: nextId(), role: 'assistant', text: answer, reply }))
    } catch (error) {
      if (!controller.signal.aborted) set(owner, append({ id: nextId(), role: 'error', code: navigator.onLine === false ? 'offline' : errorCode(error) }))
    } finally {
      if (s.running === controller) { s.running = null; set(owner, state => ({ ...state, pending: false })) }
    }
  },
  stop(owner: string) {
    const s = store(owner); if (!s.running) return
    s.running.abort(); s.running = null; set(owner, state => ({ ...append({ id: nextId(), role: 'note', code: 'cancelled' })(state), pending: false }))
  },
  clear(owner: string) { const s = store(owner); s.running?.abort(); s.running = null; set(owner, state => ({ ...state, messages: [], pending: false })) },
  // Tests and sign-out: forget the conversation of this tab.
  reset() { forgetCopilotChats() },
}

// QA PR #82: a conversation can quote company records, so it never outlives the session. Sign-out (sign-out.ts) and a signed-out session forget every
// conversation of this tab, in memory and in sessionStorage; another person signed in on the same tab keeps only their own (keep = their owner key).
const storagePrefix = 'poseidon.copilot.chat.v1:'
export function forgetCopilotChats(keep: string | null = null) {
  // Storage first: a page that reads the conversation again after the notice below finds it empty.
  try {
    const keys: string[] = []
    for (let i = 0; i < window.sessionStorage.length; i++) { const key = window.sessionStorage.key(i); if (key?.startsWith(storagePrefix) && (keep === null || key !== storageKey(keep))) keys.push(key) }
    keys.forEach(key => window.sessionStorage.removeItem(key))
  } catch { /* Storage blocked: nothing was kept there. */ }
  const notify: (() => void)[] = []
  stores.forEach((s, owner) => {
    if (owner === keep) return
    s.running?.abort(); s.running = null; notify.push(...s.listeners); stores.delete(owner); openedOn.delete(owner)
  })
  notify.forEach(listener => listener())
  if (active !== null && active !== keep) setActiveChatOwner(null)
}

// The signed-in person whose conversation the pages show: set by the shell, read by the full-page view of /app/poseidon-copilot.
let active: string | null = null
const activeListeners = new Set<() => void>()
export function setActiveChatOwner(owner: string | null) { if (active === owner) return; active = owner; activeListeners.forEach(listener => listener()) }
export function useActiveChatOwner(): string | null {
  return useSyncExternalStore(listener => { activeListeners.add(listener); return () => { activeListeners.delete(listener) } }, () => active, () => active)
}

export function useCopilotChat(owner: string | null): ChatState {
  const subscribe = useCallback((listener: () => void) => { if (!owner) return () => {}; const s = store(owner); s.listeners.add(listener); return () => { s.listeners.delete(listener) } }, [owner])
  const snapshot = useCallback(() => owner ? store(owner).state : empty, [owner])
  return useSyncExternalStore(subscribe, snapshot, snapshot)
}
