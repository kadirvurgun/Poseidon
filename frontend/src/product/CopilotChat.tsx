import { useEffect, useId, useRef, useState } from 'react'
import type { FormEvent, KeyboardEvent as ReactKeyboardEvent } from 'react'
import { Expand, MessageCircleQuestion, MessageSquarePlus, Send, Square, X } from 'lucide-react'
import { Button } from '../components/ui/button'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { maxQuestion } from './copilot-chat-api'
import { copilotChat, useActiveChatOwner, useCopilotChat, type ChatMessage } from './copilot-chat-store'
import './copilot-chat.css'

// UXF-01 (PO 21.12.2026): the POSEIDON assistant as a conversation. A side panel on every page (opened from the top bar) and the same conversation full width
// on /app/poseidon-copilot. While a reply is awaited the assistant icon moves, the input waits and the question can be stopped.
const copy = localizedCopy('CopilotChat_tsx_copy')
type Copy = typeof copy['en']
const errorText = (t: Copy, code: string) => (t as Record<string, string>)['err_' + code] ?? t.err_failed

type PanelProps = { owner: string; language: Locale; vessel: string | null; variant: 'drawer' | 'page'; onNavigate: (href: string) => void; onClose?: () => void; onExpand?: () => void }

export function CopilotChatPanel({ owner, language, vessel, variant, onNavigate, onClose, onExpand }: PanelProps) {
  const t = copy[language], state = useCopilotChat(owner), [draft, setDraft] = useState(''), input = useRef<HTMLTextAreaElement>(null), log = useRef<HTMLDivElement>(null), titleId = useId()
  useEffect(() => { input.current?.focus() }, [])
  useEffect(() => { if (!state.pending) input.current?.focus() }, [state.pending])
  useEffect(() => { const node = log.current; if (node) node.scrollTop = node.scrollHeight }, [state.messages.length, state.pending])
  const lastQuestion = [...state.messages].reverse().find(m => m.role === 'user')
  const send = (text: string) => { if (!text.trim() || state.pending) return; setDraft(''); void copilotChat.send(owner, text, vessel) }
  const submit = (event: FormEvent) => { event.preventDefault(); send(draft) }
  const keys = (event: ReactKeyboardEvent<HTMLTextAreaElement>) => { if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing) { event.preventDefault(); send(draft) } }
  const last = state.messages.at(-1)
  return <section className={`copilot-chat copilot-chat--${variant}`} aria-labelledby={titleId} data-testid={`copilot-chat-${variant}`}
    onKeyDown={event => { if (event.key === 'Escape' && onClose) { event.preventDefault(); onClose() } }}>
    <header className="copilot-chat__header">
      <h2 id={titleId}>{t.title}</h2>
      <div className="copilot-chat__tools">
        <Button type="button" variant="ghost" size="icon-sm" title={t.newChat} aria-label={t.newChat} disabled={state.messages.length === 0 && !state.pending} onClick={() => copilotChat.clear(owner)}><MessageSquarePlus aria-hidden="true"/></Button>
        {onExpand && <Button type="button" variant="ghost" size="icon-sm" title={t.fullScreen} aria-label={t.fullScreen} onClick={onExpand}><Expand aria-hidden="true"/></Button>}
        {onClose && <Button type="button" variant="ghost" size="icon-sm" title={t.close} aria-label={t.close} onClick={onClose}><X aria-hidden="true"/></Button>}
      </div>
    </header>
    <div ref={log} className="copilot-chat__log" role="log" aria-live="polite" aria-busy={state.pending} tabIndex={0}>
      {variant === 'page' && <p className="copilot-chat__note">{t.pageIntro}</p>}
      <p className="copilot-chat__bubble copilot-chat__bubble--assistant">{t.intro}</p>
      {state.messages.map(m => <Message key={m.id} message={m} t={t} onNavigate={onNavigate}
        retry={m === last && (m.role === 'error' || m.role === 'assistant' && unanswered(m)) && lastQuestion && !state.pending ? () => { setDraft(''); void copilotChat.send(owner, lastQuestion.text, vessel) } : undefined}/>)}
      {state.pending && <div className="copilot-chat__waiting" role="status" data-testid="copilot-waiting">
        <span className="copilot-chat__dots" aria-hidden="true"><i/><i/><i/></span>
        <span className="sr-only">{t.thinking}</span><span className="copilot-chat__thinking-text" aria-hidden="true">{t.thinking}</span>
      </div>}
    </div>
    <form className="copilot-chat__form" onSubmit={submit} aria-label={t.title}>
      {vessel && <p className="copilot-chat__note">{t.vessel}</p>}
      <label className="sr-only" htmlFor={`${titleId}-input`}>{t.placeholder}</label>
      <textarea id={`${titleId}-input`} ref={input} rows={2} maxLength={maxQuestion} value={draft} placeholder={t.placeholder} disabled={state.pending} aria-describedby={`${titleId}-hint`}
        onChange={event => setDraft(event.target.value)} onKeyDown={keys}/>
      <div className="copilot-chat__actions">
        <small id={`${titleId}-hint`}>{t.hint}</small>
        {state.pending
          ? <Button type="button" variant="outline" size="sm" onClick={() => copilotChat.stop(owner)}><Square aria-hidden="true"/>{t.stop}</Button>
          : <Button type="submit" size="sm" disabled={!draft.trim()}><Send aria-hidden="true"/>{t.send}</Button>}
      </div>
    </form>
  </section>
}

function Message({ message: m, t, onNavigate, retry }: { message: ChatMessage; t: Copy; onNavigate: (href: string) => void; retry?: () => void }) {
  if (m.role === 'user') return <div className="copilot-chat__bubble copilot-chat__bubble--user" data-role="user"><span className="sr-only">{t.you}: </span><bdi>{m.text}</bdi></div>
  if (m.role === 'note') return <p className="copilot-chat__note" data-role="note">{t.cancelled}</p>
  if (m.role === 'error') return <div className="copilot-chat__error" role="alert" data-code={m.code}><p>{errorText(t, m.code)}</p>
    {retry && <Button type="button" variant="outline" size="sm" onClick={retry}>{t.retry}</Button>}</div>
  const r = m.reply, status = r.status, ai = r.provider === 'ANTHROPIC'
  // A reply of the AI service without a quoted record is general information, never a fact from the records of the company (UXF-01 policy, 17.01 §32).
  const general = ai && !!m.text && r.sources.length === 0
  return <div className="copilot-chat__bubble copilot-chat__bubble--assistant" data-role="assistant" data-status={status} data-provider={r.provider}>
    <span className="sr-only">{t.assistant}: </span>
    {/* PO6-A: "general information" is a tag of the reply, not a sentence inside it (the server asks the model not to write it). */}
    {general && <span className="copilot-chat__tag" data-testid="copilot-general" title={t.general}>{t.generalTag}<span className="sr-only">: {t.general}</span></span>}
    {m.text && <p className="copilot-chat__text"><bdi>{m.text}</bdi></p>}
    {status === 'BLOCKED' && <p>{t.blocked}</p>}
    {status === 'EMPTY' && <p>{ai ? t.emptyAi : t.empty}</p>}
    {status === 'INCOMPLETE' && <p className="copilot-chat__note">{t.incomplete}</p>}
    {r.sources.length > 0 && <div className="copilot-chat__sources"><strong>{t.sources}</strong><ol>{r.sources.map((s, i) =>
      <li key={i}><a href={s.href} onClick={event => { event.preventDefault(); onNavigate(s.href) }}><bdi>{s.title}</bdi></a></li>)}</ol></div>}
    <small className="copilot-chat__label">{ai ? t.aiLabel : t.testLabel}{r.recordsLimited && ` · ${t.limited}`}</small>
    {retry && <Button type="button" variant="outline" size="sm" onClick={retry}>{t.retry}</Button>}
  </div>
}

// A reply without text (declined, cut before any text, or nothing said) can be asked again with one click.
const unanswered = (m: Extract<ChatMessage, { role: 'assistant' }>) => !m.text.trim() && m.reply.status !== 'ANSWER'

// The side panel of every page. QA-028 (UAT 29.12.2026): it lays over the content (the page keeps its full width; pushing it aside squeezed
// toolbars and badges to ~610 px) and closes when the person moves to another page (EnterpriseChrome calls closeAfterNavigation).
export function CopilotChatDrawer({ owner, language, vessel, onNavigate, onClose, onExpand }: Omit<PanelProps, 'variant'>) {
  useEffect(() => {
    const root = document.documentElement; root.dataset.copilotOpen = 'true'
    return () => { delete root.dataset.copilotOpen }
  }, [])
  return <aside id="copilot-drawer" className="copilot-drawer" aria-label={copy[language].title}>
    <CopilotChatPanel owner={owner} language={language} vessel={vessel} variant="drawer" onNavigate={onNavigate} onClose={onClose} onExpand={onExpand}/>
  </aside>
}

// The top-bar button. QA-029 (UAT 29.12.2026): a plain help-style chat icon, no sparkle/robot "AI" styling. While the panel is closed
// the icon pulses to tell that a reply is awaited.
export function CopilotChatToggle({ owner, language, onToggle, open }: { owner: string; language: Locale; open: boolean; onToggle: () => void }) {
  const t = copy[language], state = useCopilotChat(owner)
  return <Button type="button" variant="ghost" size="icon-sm" className="menu-v2-copilot copilot-chat__toggle" data-pending={state.pending || undefined} title={open ? t.close : t.open}
    aria-label={open ? t.close : t.open} aria-expanded={open} aria-controls="copilot-drawer" onClick={onToggle}><MessageCircleQuestion aria-hidden="true"/></Button>
}

// /app/poseidon-copilot: the same conversation over the full width.
export function CopilotChatPage({ language, vessel, onNavigate }: { language: Locale; vessel: string | null; onNavigate: (href: string) => void }) {
  const owner = useActiveChatOwner()
  useEffect(() => { if (owner) copilotChat.setOpen(owner, false) }, [owner])
  if (!owner) return null
  return <CopilotChatPanel owner={owner} language={language} vessel={vessel} variant="page" onNavigate={onNavigate}/>
}
export const copilotChatCopy = copy
