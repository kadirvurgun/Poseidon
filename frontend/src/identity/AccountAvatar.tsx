import { useState } from 'react'
import type { Locale } from '../i18n'
import type { IdentitySession } from './identity-http'

/** Initials of a display name (two letters), or the first two letters of the tenant name, or "PO". */
export function initialsOf(name: string | null | undefined, language: Locale): string {
  const words = (name ?? '').trim().split(/\s+/).filter(Boolean)
  if (words.length === 0) return 'PO'
  const letters = words.length === 1 ? [...words[0]].slice(0, 2).join('') : [...words[0]][0] + [...words[words.length - 1]][0]
  return letters.toLocaleUpperCase(language)
}

/** The signed-in person's picture (own avatar route; a 404 or `avatar: false` in the session shows the initials instead). */
export function AccountAvatar({ session, language }: { session: IdentitySession; language: Locale }) {
  const [failed, setFailed] = useState(false)
  const initials = initialsOf(session.displayName ?? session.tenantName, language)
  if (session.avatar !== false && !failed)
    return <img className="enterprise-workspace-avatar enterprise-account-avatar" src="/api/v1/account/avatar" alt="" onError={() => setFailed(true)}/>
  return <span className="enterprise-workspace-avatar" aria-hidden="true">{initials}</span>
}
