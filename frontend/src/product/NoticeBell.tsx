import { useCallback, useEffect, useRef, useState } from 'react'
import { formatInstant } from '../lib/datetime'
import { Bell } from 'lucide-react'
import { Button } from '../components/ui/button'
import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import type { Session } from './directory-contract'
import { noticeApi, type InboxNotice, type InboxNoticePage } from './notice-api'
import { day, dueNoticeCopy, fill, word } from './due-notice-shared'
import './notice-bell.css'
import { AboutNote } from '../components/patterns/AboutNote'

// UAT4-NOTIFY (58.01 Rev3 PL-S08, PL-037, PL-045): top-bar bell with the unread count and the caller's own notices. Opening a
// notice marks it read and follows its in-app link; the target page re-checks access. Reading approves or completes nothing.
const copy = localizedCopy('NoticeInbox_tsx_copy')
const REFRESH_MS = 60_000

type Load = { owner: string; page?: InboxNoticePage; failed?: boolean }

// NP-03: the reminder words come with the reminder pages; everything else is the bell's own.
export const topicName = (language: Locale, topic: string) => copy[language].topics[topic as keyof typeof copy['tr']['topics']] ?? word(dueNoticeCopy(language), 'topic_' + topic)
export const kindName = (language: Locale, kind: string) => copy[language].kinds[kind as keyof typeof copy['tr']['kinds']] ?? word(dueNoticeCopy(language), 'src_' + kind)

export function NoticeBell({ session, language, onNavigate }: { session: Session | null; language: Locale; onNavigate: (href: string) => void }) {
  const t = copy[language]
  const owner = session?.authenticated && session.canRead ? `${session.tenantId}:${session.actorId}` : null
  const [load, setLoad] = useState<Load | null>(null)
  const [open, setOpen] = useState(false)
  const [attempt, setAttempt] = useState(0)
  const [markFailed, setMarkFailed] = useState(false)
  const root = useRef<HTMLDivElement>(null)
  const button = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    if (!owner) return
    const controller = new AbortController()
    const fetchPage = () => noticeApi.list(controller.signal)
      .then(page => setLoad({ owner, page }))
      .catch(() => { if (!controller.signal.aborted) setLoad(previous => ({ owner, page: previous?.owner === owner ? previous.page : undefined, failed: true })) })
    void fetchPage()
    const timer = window.setInterval(() => { if (document.visibilityState === 'visible') void fetchPage() }, REFRESH_MS)
    return () => { controller.abort(); window.clearInterval(timer) }
  }, [owner, attempt])

  useEffect(() => {
    if (!open) return
    const key = (event: KeyboardEvent) => { if (event.key === 'Escape') { setOpen(false); button.current?.focus() } }
    const outside = (event: MouseEvent) => { if (root.current && !root.current.contains(event.target as Node)) setOpen(false) }
    document.addEventListener('keydown', key); document.addEventListener('mousedown', outside)
    return () => { document.removeEventListener('keydown', key); document.removeEventListener('mousedown', outside) }
  }, [open])

  const choose = useCallback(async (notice: InboxNotice) => {
    if (!session) return
    setMarkFailed(false)
    if (notice.readAt === null) {
      try {
        const saved = await noticeApi.markRead(notice.id, session.csrfToken, new AbortController().signal)
        setLoad(current => current?.page ? { ...current, page: { ...current.page, unreadCount: Math.max(0, current.page.unreadCount - 1),
          items: current.page.items.map(item => item.id === saved.id ? saved : item) } } : current)
      } catch { setMarkFailed(true); return }
    }
    if (notice.href) { setOpen(false); onNavigate(notice.href) }
  }, [session, onNavigate])

  if (!owner) return null
  const current = load?.owner === owner ? load : null
  const unread = current?.page?.unreadCount ?? 0
  const label = unread > 0 ? t.open.replace('{{count}}', String(unread)) : t.openNone
  const when = (value: string) => formatInstant(new Date(value), { locale: language })

  return <div className="notice-bell" ref={root}>
    <Button ref={button} variant="ghost" size="icon-sm" className="notice-bell-trigger" aria-label={label} title={label} aria-haspopup="dialog" aria-expanded={open}
      onClick={() => { if (!open) setAttempt(n => n + 1); setOpen(!open) }}>
      <Bell aria-hidden="true"/>
      {unread > 0 && <span className="notice-bell-count" aria-hidden="true" data-count={unread}>{unread > 99 ? '99+' : unread}</span>}
    </Button>
    {open && <div className="notice-bell-panel" role="dialog" aria-label={t.title}>
      <div className="notice-bell-head"><strong>{t.title}</strong>
        <Button variant="ghost" size="sm" onClick={() => { setOpen(false); button.current?.focus() }}>{t.close}</Button></div>
      {!current && <p role="status">{t.loading}</p>}
      {current?.failed && <p role="alert">{t.failed} <Button variant="link" onClick={() => setAttempt(n => n + 1)}>{t.retry}</Button></p>}
      {markFailed && <p role="alert">{t.markFailed}</p>}
      {current?.page && current.page.items.length === 0 && <p role="status">{t.empty}</p>}
      {current?.page && current.page.items.length > 0 && <ul className="notice-bell-list">
        {current.page.items.map(n => <li key={n.id} data-notice={n.id} data-read={n.readAt !== null} data-masked={n.masked}>
          <button type="button" className="notice-bell-item" disabled={n.masked && n.readAt !== null} onClick={() => void choose(n)}>
            <span className="notice-bell-topic">{topicName(language, n.topic)}</span>
            <span className="notice-bell-kind">{kindName(language, n.recordKind)}</span>
            {n.dueDate && <span className="notice-bell-kind" data-due={n.dueDate}>{fill(dueNoticeCopy(language).due, { date: day(n.dueDate, language) })}</span>}
            {n.masked ? <span className="notice-bell-masked">{t.masked}</span> : null}
            <span className="notice-bell-meta"><time dateTime={n.createdAt}>{when(n.createdAt)}</time> · {n.readAt === null ? t.unread : t.read}</span>
          </button>
        </li>)}
      </ul>}
      <AboutNote><p>{t.inAppOnly}</p></AboutNote>
      <p className="notice-bell-note"><a href="/app/account?tab=notices" onClick={e => { e.preventDefault(); setOpen(false); onNavigate('/app/account?tab=notices') }}>{dueNoticeCopy(language).choosePreferences}</a></p>
    </div>}
  </div>
}
