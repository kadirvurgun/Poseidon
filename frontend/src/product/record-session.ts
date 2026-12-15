import { useEffect, useState } from 'react'
import { session as readSession, type Session } from './api'

/** The signed-in person of a page; null until it is read. The page shows its own read failures. */
export function useSession(): Session | null {
  const [user, setUser] = useState<Session | null>(null)
  useEffect(() => {
    const c = new AbortController()
    readSession(c.signal).then(who => { if (!c.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed out. */ })
    return () => c.abort()
  }, [])
  return user
}
