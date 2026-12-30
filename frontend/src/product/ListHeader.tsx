import type { ReactNode } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { AboutNote } from '../components/patterns/AboutNote'
import { EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import './list-header.css'

// UX-LIST-ROWS (PO 16.12.2026): at most three rows stand above a grid: the title with its actions and Refresh, one context line, and chips if any.
// The full explanation is behind the info button of the title.
// UAT-QA-031 (30.12.2026): the short statement of what a list does not decide or prove is a standing explanation, not a warning:
// it sits in the closed "About" note of the page. Only an instruction the user must follow while entering data stays visible.
const copy = localizedCopy('ListHeader_tsx_copy')
export type ListNote = Exclude<keyof typeof copy['en'], 'refresh'>
export const listNote = (language: Locale, note: ListNote) => copy[language][note]
/** An input instruction, or what the counts of the list leave out: these stay in the visible context line. */
const visibleNotes: readonly ListNote[] = ['voice', 'confidential']

export function ListHeader({ title, description, language, note, context, actions, onRefresh, refreshDisabled }: {
  title: ReactNode; language: Locale
  /** The full explanation, behind the info button. */
  description?: ReactNode
  /** The short statement of the page: in the About note, or visible when it is an input instruction. */
  note?: ListNote
  /** The rest of the one context line: a way back to every vessel, a state badge. */
  context?: ReactNode
  actions?: ReactNode; onRefresh?: () => void; refreshDisabled?: boolean
}) {
  const t = copy[language], visible = !!note && visibleNotes.includes(note)
  return <div className="list-header">
    <EnterprisePageHeader title={title} description={description} actions={actions || onRefresh ? <>{actions}{onRefresh && <RefreshButton label={t.refresh} disabled={refreshDisabled} onClick={onRefresh}/>}</> : undefined}/>
    {(note || context) && <div className="list-header__context">{note && visible && <span role="note">{t[note]}</span>}{context}
      {note && !visible && <AboutNote language={language}><p>{t[note]}</p></AboutNote>}</div>}
  </div>
}
