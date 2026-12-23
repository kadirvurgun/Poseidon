import { useEffect, useRef, useState } from 'react'
import { ApiError, session } from './api'
import * as pms from './pms-api'
import { isVersionConflict } from './request-problem'

export type Issue = 'offline' | 'forbidden' | 'error' | 'conflict' | 'unknown' | null

// Shared single-attempt command runner: the key and body of an unknown outcome are retained
// and resent unchanged on retry; a known refusal clears them.
export function useAttempt(onDone: () => void) {
  const attempt = useRef<pms.PmsAttempt | null>(null)
  const [busy, setBusy] = useState(false), [issue, setIssue] = useState<Issue>(null), [code, setCode] = useState<string | undefined>()
  const [notice, setNotice] = useState<string | null>(null)
  const run = async <T,>(next: pms.PmsAttempt | null, onOk?: (value: T) => void) => {
    const command = attempt.current ?? next
    if (!command || busy) return
    if (!navigator.onLine) { setIssue('offline'); return }
    attempt.current = command; setBusy(true); setIssue(null); setCode(undefined); setNotice(null)
    const c = new AbortController(), timer = setTimeout(() => c.abort(), 15000)
    let sent = false
    try {
      const user = await session(c.signal)
      sent = true
      const value = await pms.sendPms<T>(command, user.csrfToken, c.signal)
      attempt.current = null; onOk?.(value); setNotice('saved'); onDone()
    } catch (problem) {
      const status = problem instanceof ApiError ? problem.status : 0
      if (sent && (status === 0 || status >= 500)) { setIssue('unknown'); return }
      attempt.current = null
      setCode(problem instanceof ApiError ? problem.code : undefined)
      const refusedCode = problem instanceof ApiError ? problem.code : undefined
      setIssue(status === 409 && isVersionConflict(status, refusedCode) ? 'conflict' : status === 401 || status === 403 && refusedCode !== 'separation_of_duties' ? 'forbidden' : 'error')
    } finally { clearTimeout(timer); setBusy(false) }
  }
  return { run, busy, issue, code, notice, pending: () => attempt.current != null, clear: () => { attempt.current = null; setIssue(null); setCode(undefined) } }
}

export function useLoad<T>(load: (signal: AbortSignal) => Promise<T>, key: string) {
  const [state, setState] = useState<{ scope: string; value: T | null; issue: Issue }>({ scope: '', value: null, issue: null })
  const [tick, setTick] = useState(0)
  const scope = `${key}#${tick}`
  useEffect(() => {
    if (!navigator.onLine) return
    const c = new AbortController(); let active = true
    load(c.signal).then(v => { if (active) setState({ scope, value: v, issue: null }) }).catch(problem => {
      if (!active) return
      const status = problem instanceof ApiError ? problem.status : 0
      setState({ scope, value: null, issue: [401, 403, 404].includes(status) ? 'forbidden' : 'error' })
    })
    return () => { active = false; c.abort() }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [scope])
  // A reload of the same resource keeps the previous projection visible; another resource never does.
  const sameResource = state.scope.startsWith(key + '#')
  const issue: Issue = !navigator.onLine ? 'offline' : state.scope === scope ? state.issue : null
  return { value: sameResource ? state.value : null, issue, reload: () => setTick(n => n + 1) }
}
