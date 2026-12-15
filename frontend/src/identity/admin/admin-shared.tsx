import { useCallback, useEffect, useRef, useState } from 'react'
import { ApiError } from '../../product/api'
import { Button } from '../../components/ui/button'
import { localizedCopy } from '../../i18n/messages'
import { patternText } from '../../components/patterns/text'
import type { Locale } from '../../i18n'
import { identitySharedCopy, problemMessage, word } from '../identity-ui'

// IDENTITY-LOCAL-01 WP-E: command runner and refusal display shared by the identity administration tabs.
export const identityAdminCopy = localizedCopy('IdentityAdmin_tsx_copy')
export type AdminCopy = (typeof identityAdminCopy)[Locale]

export type CommandState = { busy: boolean; error: unknown; done: string; sentence?: string }
/** Runs one command at a time; keeps the refusal for display and reports success through `done`. Offline never sends. */
export function useCommand() {
  const [state, setState] = useState<CommandState>({ busy: false, error: null, done: '' })
  const lock = useRef(false), mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  const run = useCallback(async <T,>(command: (signal: AbortSignal) => Promise<T>, done = 'saved', sentence?: string): Promise<T | undefined> => {
    if (lock.current) return undefined
    if (!navigator.onLine) { setState({ busy: false, error: new ApiError(0, 'offline'), done: '' }); return undefined }
    lock.current = true; setState({ busy: true, error: null, done: '' })
    const c = new AbortController(), timer = setTimeout(() => c.abort(), 15000)
    try {
      const result = await command(c.signal)
      if (mounted.current) setState({ busy: false, error: null, done, sentence })
      return result
    } catch (e) {
      if (mounted.current) setState({ busy: false, error: e, done: '' })
      return undefined
    } finally { clearTimeout(timer); lock.current = false }
  }, [])
  const clear = useCallback(() => setState(s => ({ ...s, error: null, done: '', sentence: undefined })), [])
  return { ...state, run, clear }
}

/** Refusal or success line of a command (aria-live). Known codes use the screen's own `code_<code>` sentence. */
export function CommandNotice({ state, language, t, onReload }: { state: CommandState; language: Locale; t: AdminCopy | object; onReload?: () => void }) {
  const shared = identitySharedCopy[language]
  if (state.error) {
    const e = state.error, conflict = e instanceof ApiError && (e.status === 409 || e.status === 412) && /version|conflict|changed|stale/.test(e.code)
    const fields = e instanceof ApiError ? Object.entries(e.errors).flatMap(([, codes]) => codes) : []
    const offline = e instanceof ApiError && e.code === 'offline'
    return <div role="alert" className="identity-alert" data-code={e instanceof ApiError ? e.code : 'network'}>
      <p>{offline ? shared.offline : conflict ? shared.conflict : e instanceof ApiError && e.code === 'resource_in_use' ? patternText('entity.inUse', undefined, language) : problemMessage(e, shared, t)}</p>
      {fields.length > 0 && <ul>{[...new Set(fields)].map(code => <li key={code} data-code={code}>{word(t, 'err_' + code) ?? word(t, 'code_' + code) ?? shared.error}</li>)}</ul>}
      {conflict && onReload && <Button type="button" variant="outline" size="sm" onClick={onReload}>{shared.reload}</Button>}
    </div>
  }
  // A delete hands over its whole sentence, because it names the record.
  if (state.sentence || state.done) return <p role="status" className="identity-success">{state.sentence ?? word(t, 'done_' + state.done) ?? shared.saved}</p>
  return null
}

/** Loading / forbidden / error state of a tab read. */
export function ReadState({ error, loading, language, onRetry }: { error: unknown; loading: boolean; language: Locale; onRetry: () => void }) {
  const shared = identitySharedCopy[language]
  if (loading) return <p role="status" data-state="loading">{shared.loading}</p>
  if (!error) return null
  const forbidden = error instanceof ApiError && (error.status === 403 || error.status === 401)
  return <div role="alert" data-state={forbidden ? 'forbidden' : 'error'} className={forbidden ? 'identity-note' : 'identity-alert'}>
    <p>{forbidden ? shared.forbidden : problemMessage(error, shared)}</p>
    {!forbidden && <Button type="button" variant="outline" size="sm" onClick={onRetry}>{shared.retry}</Button>}
  </div>
}

/** Read helper: runs `load` on mount and whenever `reload` changes; aborts the stale one. */
export function useRead<T>(load: (signal: AbortSignal) => Promise<T>, deps: readonly unknown[]) {
  const [state, setState] = useState<{ value: T | null; error: unknown; loading: boolean }>({ value: null, error: null, loading: true })
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setState(s => ({ ...s, loading: true, error: null }))
      const value = await load(c.signal)
      if (!c.signal.aborted) setState({ value, error: null, loading: false })
    })().catch(error => { if (!c.signal.aborted) setState({ value: null, error, loading: false }) })
    return () => c.abort()
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [attempt, ...deps])
  return { ...state, reload: useCallback(() => setAttempt(x => x + 1), []) }
}

export const sameId = (a: string | null | undefined, b: string | null | undefined) => !!a && !!b && a.toLowerCase() === b.toLowerCase()
