import { useId, type ReactNode } from 'react'
import { useAppLanguage } from '../../i18n'
import { Badge, type BadgeTone } from '../ui/badge'
import { StateMessage } from '../ui/state-message'
import { cardsCopy } from './cards-copy'
import './cards.css'

// DESIGN-WAVE3-20261206 (Bugun.dc.html "Filom"): the vessels the caller may open. A state chip appears only when the server
// gave one; the list never invents a position or a readiness.
export type FleetItem = { id: string; name: ReactNode; kind: 'Ship' | 'Tug'; meta?: ReactNode; state?: { label: ReactNode; tone: BadgeTone }; onOpen?: () => void; openLabel?: string }
type Props = { title: ReactNode; items: readonly FleetItem[]; summary?: ReactNode; headingLevel?: 2 | 3; empty?: ReactNode; 'data-testid'?: string }

export function FleetList({ title, items, summary, headingLevel = 2, empty, ...rest }: Props) {
  const [language] = useAppLanguage(), c = cardsCopy[language], id = useId(), Heading = headingLevel === 2 ? 'h2' : 'h3'
  const ships = items.filter(i => i.kind === 'Ship').length, tugs = items.length - ships
  return <section className="fleet-list" aria-labelledby={`${id}-title`} {...rest}>
    <div className="fleet-list-head"><Heading id={`${id}-title`}>{title}</Heading>
      <span className="fleet-list-summary">{summary ?? c.fleetSummary.replace('{{ships}}', String(ships)).replace('{{tugs}}', String(tugs))}</span></div>
    {items.length === 0 ? <StateMessage kind="empty" title={empty ?? c.fleetEmpty}/> : <ul>{items.map(item => <li key={item.id} data-kind={item.kind}>
      <span className="fleet-list-dot" aria-hidden="true" data-tone={item.state?.tone ?? 'neutral'}/>
      <span className="fleet-list-name">{item.onOpen
        ? <button type="button" className="fleet-list-open" onClick={item.onOpen} aria-label={item.openLabel}>{item.name}</button>
        : <strong dir="auto">{item.name}</strong>}{item.meta && <span className="fleet-list-meta" dir="auto"> · {item.meta}</span>}</span>
      <span className="sr-only">{item.kind === 'Tug' ? c.tug : c.ship}</span>
      {item.state && <Badge tone={item.state.tone}>{item.state.label}</Badge>}
    </li>)}</ul>}
  </section>
}
