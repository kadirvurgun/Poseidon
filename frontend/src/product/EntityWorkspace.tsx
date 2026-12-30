import { Fragment, useCallback, useEffect, useRef, useState, type ReactNode } from 'react'
import type { GridQuery } from '../components/patterns'
import { useAppLanguage, type Locale } from '../i18n'
import * as api from './api'
import { navigateTo } from './app-navigation'
import { EnterpriseChrome } from './EnterpriseChrome'
import './entity-workspace.css'
import { BackLink } from '../components/BackLink'
import { leaveThen } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { readEntityRoute, type EntityRoute } from './entity-route'

export { entityHref, readEntityRoute, type EntityRoute } from './entity-route'

// UX-02 (docs/analysis/product-ux-gap-20261211.md §2-§3): the one shell every list-first page uses.
// Address rule: `<base>` is the grid, `<base>/new` the create form, `<base>/<id>` the record view,
// `<base>/<id>/edit` the edit form and `<base>/<id>?action=<name>` a record action (retire, cancel …).
// Moving between these stays inside the page (history.pushState); the grid keeps its query in the address, so
// "back to list" returns to the same filter, sort and page. Unsaved work is asked about in the page (useLeaveGuard),
// also for Back and Forward; only closing or reloading the tab brings the browser's own prompt.
export type Load<T> = { state: 'loading' } | { state: 'ready'; data: T } | { state: 'error'; error: api.ApiError | null }

export type EntityContext = Readonly<{
  route: EntityRoute
  session: api.Session | null
  language: Locale
  /** In-page move for addresses under `base`; any other address goes through the app router. */
  go: (href: string) => void
  /** A form reports unsaved work; while true, every move asks first. */
  setDirty: (dirty: boolean) => void
}>

export function useEntityRoute(base: string) {
  const [route, setRoute] = useState<EntityRoute | null>(() => readEntityRoute(base, window.location.pathname, window.location.search))
  const [dirty, setDirtyState] = useState(false)
  // The ref answers "dirty?" synchronously: a form that clears its dirty flag and moves on in the same handler
  // (save → go to the record) must move at once, without the question.
  const dirtyRef = useRef(false)
  const setDirty = useCallback((value: boolean) => { dirtyRef.current = value; setDirtyState(value) }, [])
  const guard = useLeaveGuard(dirty, dirtyRef)
  useEffect(() => {
    // Runs only for a move that was let through: the form that was left has nothing unsaved any more.
    const pop = () => { setDirty(false); setRoute(readEntityRoute(base, window.location.pathname, window.location.search)) }
    addEventListener('popstate', pop); return () => removeEventListener('popstate', pop)
  }, [base, setDirty])
  const go = useCallback((href: string) => {
    const url = new URL(href, window.location.href)
    const next = readEntityRoute(base, url.pathname, url.search)
    if (!next) { navigateTo(href); return }
    leaveThen(() => {
      setDirty(false)
      history.pushState(null, '', url.pathname + url.search)
      setRoute(next)
      window.scrollTo(0, 0)
    })
  }, [base, setDirty])
  return { route, go, dirty, setDirty, guard }
}

export function useSession() {
  const [session, setSession] = useState<api.Session | null>(null)
  useEffect(() => {
    const controller = new AbortController()
    api.session(controller.signal).then(value => { if (!controller.signal.aborted) setSession(value) }).catch(() => { /* Each view shows its own read error. */ })
    return () => controller.abort()
  }, [])
  return session
}

/** Page frame: enterprise chrome + main landmark; `children` renders the current view (null route = not found). */
export function EntityWorkspace({ base, title, testId, className, notFound, children }: {
  base: string; title: string; testId: string; className?: string; notFound: string
  children: (context: EntityContext) => ReactNode
}) {
  const [language, setLanguage] = useAppLanguage()
  const session = useSession()
  const { route, go, setDirty, guard } = useEntityRoute(base)
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  const mainId = `${testId}-main`
  return <div className={`product-shell enterprise-shell entity-workspace${className ? ' ' + className : ''}`}>
    <EnterpriseChrome session={session} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId={mainId}/>
    <main id={mainId} tabIndex={-1} data-testid={testId}>{guard}
      {/* QA-007: the create form of another vessel (`new?vessel=`, the vessel field of New) is a form of its own: nothing typed for the
          vessel that was left, nor the vessel itself, stays in it. */}
      {route === null ? <p role="alert">{notFound}</p> : <Fragment key={route.view === 'new' ? `new${window.location.search}` : route.view}>{children({ route, session, language, go, setDirty })}</Fragment>}
    </main>
  </div>
}

/** QA-039: the shared "Geri" link (components/BackLink.tsx); `label` is the screen's own words for the list and names the link. */
export function EntityBackLink({ href, label, go }: { href: string; label: string; go: (href: string) => void }) {
  return <BackLink href={href} go={go} name={label}/>
}

/**
 * Server-paged grid data: reloads on every query change, keeps the last good page on screen while the next one
 * loads or under a load error, and retries on demand.
 */
export function useServerList<T>(query: GridQuery, load: (query: GridQuery, signal: AbortSignal) => Promise<T>) {
  const [page, setPage] = useState<Load<T>>({ state: 'loading' })
  const [last, setLast] = useState<T | null>(null)
  const [attempt, setAttempt] = useState(0)
  const loader = useRef(load)
  useEffect(() => { loader.current = load }, [load])
  useEffect(() => {
    const controller = new AbortController()
    loader.current(query, controller.signal)
      .then(data => { if (!controller.signal.aborted) { setLast(data); setPage({ state: 'ready', data }) } })
      .catch(error => { if (!controller.signal.aborted) setPage({ state: 'error', error: error instanceof api.ApiError ? error : null }) })
    return () => controller.abort()
  }, [query, attempt])
  const retry = useCallback(() => { setPage({ state: 'loading' }); setAttempt(n => n + 1) }, [])
  return { data: page.state === 'ready' ? page.data : last, loading: page.state === 'loading', error: page.state === 'error' ? page.error : null, failed: page.state === 'error', retry }
}

/** One record read with retry; `reload` re-reads after a conflict or a save elsewhere. */
export function useRecord<T>(id: string, load: (id: string, signal: AbortSignal) => Promise<T>) {
  const [record, setRecord] = useState<Load<T>>({ state: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const loader = useRef(load)
  useEffect(() => { loader.current = load }, [load])
  useEffect(() => {
    const controller = new AbortController()
    loader.current(id, controller.signal).then(data => { if (!controller.signal.aborted) setRecord({ state: 'ready', data }) })
      .catch(error => { if (!controller.signal.aborted) setRecord({ state: 'error', error: error instanceof api.ApiError ? error : null }) })
    return () => controller.abort()
  }, [id, attempt])
  const reload = useCallback(() => { setRecord({ state: 'loading' }); setAttempt(n => n + 1) }, [])
  return { record, setRecord, reload }
}

/**
 * Idempotency-Key per command payload: the same payload keeps its key, so a retry after a lost reply is never
 * applied twice; a changed payload or a finished command gets a new key.
 */
export function useCommandKey() {
  const command = useRef({ key: '', payload: '' })
  return {
    keyFor: (payload: string) => {
      if (command.current.payload !== payload) command.current = { key: crypto.randomUUID(), payload }
      return command.current.key
    },
    done: () => { command.current = { key: '', payload: '' } },
  }
}

export type RecordNotice = Readonly<{ tone: 'status' | 'alert'; text: string }>
let left: RecordNotice | null = null
/** A record view that closes itself (after a delete) leaves its outcome for the list it returns to. */
export const leaveNotice = (notice: RecordNotice) => { left = notice }
/** The list's notice line; it starts with what the record view left. */
export function useListNotice() {
  const [notice, setNotice] = useState<RecordNotice | null>(() => left)
  useEffect(() => { left = null }, [])
  return [notice, setNotice] as const
}

/** Standard read/write failure wording: 409 conflict, 403 forbidden, 404 not found, anything else load error. */
export const failureKind = (error: api.ApiError | null) =>
  error?.status === 409 ? 'conflict' as const : error?.status === 403 ? 'forbidden' as const : error?.status === 404 ? 'notFound' as const : 'error' as const
