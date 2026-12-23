import type { ReactNode } from 'react'
import { usePatternText } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'
import { presentationText } from '../i18n/presentation'
import { EntityBackLink } from './EntityWorkspace'
import type { RecordNav } from './operation-record-route'
import './operation-record.css'

// UX-OPS-GRID: the head of one operation record: back to its list, the name with its state, and the actions the server offers for it.
export function RecordHead({ language, nav, title, badges, edit, remove, actions }: {
  language: Locale; nav: Pick<RecordNav, 'back' | 'go'>; title: ReactNode; badges?: ReactNode
  /** Opens the form of an open record; null when the record or the reader allows no edit. */
  edit?: (() => void) | null
  /** The cancel, withdraw or retraction step of this record, in its own words. */
  remove?: { label: string; run: () => void } | null; actions?: ReactNode
}) {
  const pt = usePatternText(language)
  return <header className="operation-record__head">
    <EntityBackLink href={nav.back} label={presentationText('address.backToList', undefined, language)} go={nav.go}/>
    <div className="operation-record__title"><h2>{title}</h2>{badges && <span className="operation-record__badges">{badges}</span>}
      <div className="operation-record__actions" role="group" aria-label={pt('entity.commands')}>{edit && <Button type="button" size="sm" onClick={edit}>{pt('entity.command.edit')}</Button>}{actions}
        {remove && <Button type="button" size="sm" variant="outline" onClick={remove.run}>{remove.label}</Button>}</div></div>
  </header>
}
