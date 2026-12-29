import { useState } from 'react'
import type { Locale } from '../i18n'
import type { IdentitySession } from './identity-http'

/** Initials of a person's name (two letters; a one-word sign-in name like "deniz.kaptan" splits at . _ -), or "PO". */
export function initialsOf(name: string | null | undefined, language: Locale): string {
  const words = (name ?? '').trim().split(/[\s._-]+/).filter(Boolean)
  if (words.length === 0) return 'PO'
  const letters = words.length === 1 ? [...words[0]].slice(0, 2).join('') : [...words[0]][0] + [...words[words.length - 1]][0]
  return letters.toLocaleUpperCase(language)
}

/** The signed-in person's picture (own avatar route), asked for only when the session says one is saved (UAT QA-047: no 404 on
 *  every page without a picture); a failed load still shows the initials. */
// DESIGN-03: the initials are the PERSON's (display name, else the own sign-in name the caller passes), never the tenant's.
export function AccountAvatar({ session, language, name }: { session: IdentitySession; language: Locale; name?: string | null }) {
  const [failed, setFailed] = useState(false)
  const initials = initialsOf(name ?? session.displayName, language)
  if (session.avatar === true && !failed)
    return <img className="enterprise-workspace-avatar enterprise-account-avatar" src="/api/v1/account/avatar" alt="" onError={() => setFailed(true)}/>
  return <span className="enterprise-workspace-avatar" aria-hidden="true">{initials}</span>
}
