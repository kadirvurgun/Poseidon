import type { ReactNode } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import './list-header.css'

// UX-LIST-ROWS (PO 16.12.2026): at most three rows stand above a grid: the title with its actions and Refresh, one context line, and chips if any.
// The full explanation is behind the info button of the title; the short safety statement of the page always stays visible in the context line.
const copy = localizedCopy('ListHeader_tsx_copy')
export type ListNote = Exclude<keyof typeof copy['en'], 'refresh'>
export const listNote = (language: Locale, note: ListNote) => copy[language][note]

export function ListHeader({ title, description, language, note, context, actions, onRefresh, refreshDisabled }: {
  title: ReactNode; language: Locale
  /** The full explanation, behind the info button. */
  description?: ReactNode
  /** The short statement that stays visible. */
  note?: ListNote
  /** The rest of the one context line: a way back to every vessel, a state badge. */
  context?: ReactNode
  actions?: ReactNode; onRefresh?: () => void; refreshDisabled?: boolean
}) {
  const t = copy[language]
  return <div className="list-header">
    <EnterprisePageHeader title={title} description={description} actions={actions || onRefresh ? <>{actions}{onRefresh && <RefreshButton label={t.refresh} disabled={refreshDisabled} onClick={onRefresh}/>}</> : undefined}/>
    {(note || context) && <div className="list-header__context">{note && <span role="note">{t[note]}</span>}{context}</div>}
  </div>
}
