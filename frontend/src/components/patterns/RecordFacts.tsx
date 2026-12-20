import type { ComponentProps, ReactNode } from 'react'
import './form-layout.css'

/** How much room a field or a fact needs: a date, number or code; a name or a choice; a note over the full row. */
export type FieldSize = 'short' | 'medium' | 'full'
export type RecordFact = Readonly<{ key?: string; label: ReactNode; value: ReactNode; size?: FieldSize; rowStart?: boolean }>
export type RecordFactGroup = Readonly<{ key?: string; title?: ReactNode; items: readonly RecordFact[] }>

/** DESIGN-06: a record read only, in the same column grid as its form (RecordForm columns), so that view and edit line up. */
export function RecordFacts({ groups, children, ...props }: Omit<ComponentProps<'div'>, 'title'> & { groups: readonly RecordFactGroup[] }) {
  return <div {...props} className={['record-facts', props.className].filter(Boolean).join(' ')}>
    {groups.map((group, n) => <div key={group.key ?? n} className="record-facts__group">{group.title && <h3 className="record-facts__title">{group.title}</h3>}
      <dl className="record-facts__list">{group.items.map((item, i) => <div key={item.key ?? i} data-size={item.size} data-row-start={item.rowStart || undefined}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}</dl></div>)}
    {children}
  </div>
}
