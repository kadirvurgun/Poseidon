import { useState } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DataTable } from '../components/patterns/DataTable'
import { EnterpriseField, EnterprisePagination, EnterpriseSearchField, EnterpriseToolbar } from './EnterprisePatterns'
import { inventoryStatuses, ownerScreenHref, type Inventory, type InventoryItem } from './parameter-api'
import { defaultApplicable, formatDefault, formatValue, groupLabel, groupOf, groupOptions, parameterDescription, parameterName, unitLabel } from './parameter-catalog'
import { RiskBadge, word, type Copy } from './parameter-view'
import { formatInstant } from '../lib/datetime'
import { TechnicalDetails } from '../components/TechnicalDetails'

// UXF-03 (PO UAT 21.12.2026): the parameter list is a grid. The module group is chosen in a combobox at the top; every row
// shows the business name (technical key small), a plain description, the current value, the default, the unit and the last
// change, with View / Edit / Reset to default. Edit and reset open the audited maker-checker proposal (nothing changes here).
export const uxCopy = localizedCopy('ParameterUx_tsx_copy')
export type UxCopy = (typeof uxCopy)[AppLocale]
export type GridQuery = { q: string; owner: string; risk: string; kind: string; status: string; offset: number }
const base = '/app/tenant-configuration'
export const gridPageSize = 25
type Move = (href: string) => void

export function gridHref(q: GridQuery) {
  const p = new URLSearchParams()
  for (const k of ['q', 'owner', 'risk', 'kind', 'status'] as const) if (q[k].trim()) p.set(k, q[k].trim())
  if (q.offset) p.set('offset', String(q.offset))
  const s = p.toString()
  return s ? `${base}?${s}` : base
}

/** Group (`owner` keeps its old meaning too: an exact owner domain still matches), status and a search over name, description and key. */
export function filterGrid(items: InventoryItem[], q: GridQuery, lang: AppLocale = 'en') {
  const needle = q.q.trim().toLocaleLowerCase(lang)
  const text = (i: InventoryItem) => [i.key, parameterName(i.key, lang), parameterDescription(i.key, lang)].join('\n').toLocaleLowerCase(lang)
  return items.filter(i => (!needle || text(i).includes(needle)) && (!q.owner || groupOf(i) === q.owner || i.ownerDomain === q.owner) &&
    (!q.risk || i.risk === q.risk) && (!q.kind || i.classification === q.kind) && (!q.status || i.status === q.status))
}

const words = (u: UxCopy) => ({ on: u.switchOn, off: u.switchOff })
// QA-037: the one date format of the interface (lib/datetime).
const when = (value: string, lang: AppLocale) => formatInstant(value, { locale: lang })
/** The writable proposal path is open for this person and row. */
export const editable = (item: InventoryItem, inventory: Pick<Inventory, 'canDraft'>) => item.writable && inventory.canDraft
/** "Reset to default" makes sense when a default exists, the form can carry it and the company value differs or is missing. */
export function resettable(item: InventoryItem, inventory: Pick<Inventory, 'canDraft'>) {
  if (!editable(item, inventory) || !defaultApplicable(item) || item.pendingChangeId) return false
  const e = item.effective
  return !(e?.status === 'RESOLVED' && e.fallbackUsed)
}

/** The current value of a row in words; never a number for an unconfigured or unimplemented definition (except its labelled default). */
export function CurrentValue({ item, u, t, lang, move }: { item: InventoryItem; u: UxCopy; t: Copy; lang: AppLocale; move: Move }) {
  const e = item.effective, unit = item.unit, def = formatDefault(item.sourceDefault, unit, lang, words(u))
  const pending = item.pendingChangeId && <> <Badge tone="warning" data-pending="true">{u.pendingBadge}</Badge></>
  if (e?.status === 'RESOLVED') return <span data-effective="RESOLVED"><bdi data-value={JSON.stringify(e.value)}>{formatValue(e.value, unit, lang, words(u))}</bdi>{' '}
    <Badge tone={e.fallbackUsed ? 'neutral' : 'info'} data-source={e.fallbackUsed ? 'default' : 'company'}>{e.fallbackUsed ? u.usesDefault : u.companyValue}</Badge>{pending}</span>
  // QA PR #82: only an unset value is "not set"; AMBIGUOUS, BLOCKED and UNKNOWN keep their own words, also for a safety row with a default.
  if (e) return <span data-effective={e.status}>{e.status !== 'UNCONFIGURED' ? word(t, 'effective_' + e.status) : item.risk === 'SAFETY' && item.sourceDefault !== null ? u.safetyNotSet : u.notSet}
    {item.sourceDefault !== null && <><br/><small>{u.suggested}: {def}</small></>}{pending}</span>
  if (item.status === 'OWNER_SCREEN') return item.managedAt
    ? <Button type="button" variant="link" onClick={() => move(ownerScreenHref(item)!)}>{u.managedElsewhere}</Button> : <span>{u.managedElsewhere}</span>
  if (item.effectiveState === 'SELECTOR_REQUIRED' || item.effectiveState === 'SCOPE_REQUIRED') return <span data-effective-state={item.effectiveState}>{u.perContext}</span>
  if (item.status === 'NOT_IMPLEMENTED') return <span data-effective-state="NOT_IMPLEMENTED">{item.sourceDefault !== null ? <>{def}<br/><small>{u.notConnected}</small></> : '—'}</span>
  return <span data-effective-state={item.effectiveState}>{word(t, 'state_' + item.effectiveState)}</span>
}

export function ParameterGrid({ t, lang, inventory, query, move, selected, compact = false }: { t: Copy; lang: AppLocale; inventory: Inventory; query: GridQuery; move: Move
  selected?: string; compact?: boolean }) {
  const u = uxCopy[lang]
  const [form, setForm] = useState(query)
  const groups = groupOptions(inventory.items, lang)
  const matches = filterGrid(inventory.items, query, lang), shown = matches.slice(query.offset, query.offset + gridPageSize)
  const apply = (patch: Partial<GridQuery>) => move(gridHref({ ...form, ...patch, offset: 0 }))
  const open = (key: string) => (event: { target: EventTarget }) => { if (!(event.target instanceof Element && event.target.closest('a, button, summary, details, select, input'))) move(`${base}/definitions/${key}`) }
  return <>
    {!compact && <form role="search" aria-label={t.search} onSubmit={e => { e.preventDefault(); apply({}) }}>
      <EnterpriseToolbar>
        <EnterpriseField size="medium" label={u.group} htmlFor="pm-group">
          {/* The group is chosen at once: a combobox change moves to that group's first page. */}
          <select id="pm-group" value={form.owner} aria-describedby="pm-group-hint" onChange={e => { setForm(f => ({ ...f, owner: e.target.value })); apply({ owner: e.target.value }) }}>
            <option value="">{u.allGroups} ({inventory.items.length})</option>
            {!groups.some(g => g.id === form.owner) && form.owner && <option value={form.owner}>{form.owner}</option>}
            {groups.map(g => <option key={g.id} value={g.id}>{g.label} ({g.count})</option>)}
          </select><small id="pm-group-hint">{u.groupHint}</small></EnterpriseField>
        <EnterpriseField size="medium" label={u.show} htmlFor="pm-status">
          <select id="pm-status" value={form.status} onChange={e => { setForm(f => ({ ...f, status: e.target.value })); apply({ status: e.target.value }) }}>
            <option value="">{u.show_all}</option>
            {inventoryStatuses.map(s => <option key={s} value={s}>{word(u as unknown as Copy, 'show_' + s)}</option>)}</select></EnterpriseField>
        <EnterpriseSearchField id="pm-q" label={t.search} maxLength={128} aria-describedby="pm-q-hint" value={form.q} onChange={e => setForm(f => ({ ...f, q: e.target.value }))}/>
        <small id="pm-q-hint" className="sr-only">{u.searchHint}</small>
        <Button type="submit">{t.apply}</Button>
      </EnterpriseToolbar>
    </form>}
    <section aria-label={t.tab_inventory} data-testid="parameter-grid">
      <h2>{query.owner ? groupLabel(query.owner, lang) : u.allGroups} <small>· {t.total}: <span data-count="matches">{matches.length}</span> / {inventory.items.length}</small></h2>
      {!inventory.canResolve && <p data-state="cannot-resolve">{t.cannotResolve}</p>}
      {!compact && inventory.unreadable.length > 0 && <div role="alert" data-state="unreadable"><p>{t.unreadable} <span data-count="unreadable">{inventory.unreadable.length}</span></p></div>}
      {shown.length === 0 ? <p data-state="empty">{t.empty}</p> : <DataTable id="parameter-inventory" label={t.tab_inventory} language={lang}><div className="parameter-table"><table data-compact={compact || undefined}>
        <thead><tr><th scope="col">{u.name}</th>{!compact && <><th scope="col">{u.description}</th><th scope="col">{u.current}</th><th scope="col">{u.default}</th>
          <th scope="col">{u.unit}</th><th scope="col">{u.lastChange}</th><th scope="col">{u.actions}</th></>}</tr></thead>
        <tbody>{shown.map(i => {
          const name = parameterName(i.key, lang)
          return <tr key={i.key} data-parameter={i.key} aria-selected={selected !== undefined ? i.key === selected : undefined} className="parameter-row" onClick={open(i.key)}>
            <th scope="row"><Button type="button" variant="link" aria-current={i.key === selected ? 'true' : undefined} onClick={() => move(`${base}/definitions/${i.key}`)}>{name}</Button>
              {i.risk === 'SAFETY' && <> <RiskBadge t={t} risk={i.risk}/></>}
              <span className="definition-grid__meta" title={u.technicalKey}><bdi dir="ltr">{i.key}</bdi></span></th>
            {!compact && <>
              <td data-label={u.description} className="parameter-description">{parameterDescription(i.key, lang) || <span>{groupLabel(groupOf(i), lang)}</span>}</td>
              <td data-label={u.current}><CurrentValue item={i} u={u} t={t} lang={lang} move={move}/></td>
              <td data-label={u.default} data-default={i.sourceDefault ?? 'none'}>{i.sourceDefault !== null ? formatDefault(i.sourceDefault, i.unit, lang, words(u)) : <span className="muted">{u.noDefault}</span>}</td>
              <td data-label={u.unit}>{unitLabel(i.unit, lang) || '—'}</td>
              <td data-label={u.lastChange}>{i.lastChangedAt ? <time dateTime={i.lastChangedAt}>{when(i.lastChangedAt, lang)}</time> : <span className="muted">{u.never}</span>}</td>
              <td data-label={u.actions}><span className="parameter-row-actions">
                <Button type="button" size="sm" variant="outline" aria-label={`${u.view}: ${name}`} onClick={() => move(`${base}/definitions/${i.key}`)}>{u.view}</Button>
                {editable(i, inventory) && (i.pendingChangeId
                  ? <Button type="button" size="sm" variant="outline" aria-label={`${u.openPending}: ${name}`} onClick={() => move(`${base}/changes/${i.pendingChangeId}`)}>{u.pendingBadge}</Button>
                  : <Button type="button" size="sm" aria-label={`${u.edit}: ${name}`} onClick={() => move(`${base}/new/${i.key}`)}>{u.edit}</Button>)}
                {resettable(i, inventory) && <Button type="button" size="sm" variant="ghost" aria-label={`${i.effective?.status === 'RESOLVED' ? u.resetDefault : u.applyDefault}: ${name}`}
                  onClick={() => move(`${base}/new/${i.key}?reset=1`)}>{i.effective?.status === 'RESOLVED' ? u.resetDefault : u.applyDefault}</Button>}
              </span></td></>}
          </tr> })}</tbody></table></div></DataTable>}
      <EnterprisePagination label={t.tab_inventory} previous={t.previous} next={t.next} previousDisabled={query.offset === 0} nextDisabled={query.offset + gridPageSize >= matches.length}
        onPrevious={() => move(gridHref({ ...query, offset: Math.max(0, query.offset - gridPageSize) }))} onNext={() => move(gridHref({ ...query, offset: query.offset + gridPageSize }))}/>
    </section>
  </>
}

/** Plain-language header of the detail panel: name, description, group, current and default value; the key is secondary. */
export function ParameterSummary({ item, t, lang, move, heading = true }: { item: InventoryItem; t: Copy; lang: AppLocale; move: Move; heading?: boolean }) {
  const u = uxCopy[lang], description = parameterDescription(item.key, lang)
  const typeWord = item.valueType === 'INTEGER' || item.valueType === 'BOOLEAN' || item.valueType === 'REVISION_REF' || item.valueType === 'ENUM' ? word(u as unknown as Copy, 'type_' + item.valueType) : u.type_other
  const why = item.status === 'OWNER_SCREEN' ? u.whyNotEditable_OWNER_SCREEN : item.status === 'NOT_IMPLEMENTED' ? u.whyNotEditable_NOT_IMPLEMENTED : !item.writable ? u.whyNotEditable_READ_ONLY : null
  return <section aria-label={u.summary} className="parameter-summary" data-summary={item.key}>
    {/* PO6-B: the drawer already carries the name; the key is support detail under "Technical details". */}
    {heading ? <h2>{parameterName(item.key, lang)} {item.risk && <RiskBadge t={t} risk={item.risk}/>}</h2> : item.risk && <p><RiskBadge t={t} risk={item.risk}/></p>}
    {description && <p data-description="true">{description}</p>}
    <dl className="parameter-facts">
      <div><dt>{u.group}</dt><dd>{groupLabel(groupOf(item), lang)}</dd></div>
      <div><dt>{u.current}</dt><dd><CurrentValue item={item} u={u} t={t} lang={lang} move={move}/></dd></div>
      <div><dt>{u.default}</dt><dd>{item.sourceDefault !== null ? formatDefault(item.sourceDefault, item.unit, lang, words(u)) : u.noDefault}</dd></div>
      <div><dt>{t.valueType}</dt><dd>{typeWord}{item.unit && <> · {unitLabel(item.unit, lang)}</>}</dd></div>
      {(item.minimum !== null || item.maximum !== null) && <div><dt>{t.range}</dt><dd>{u.rangeText.replace('{{min}}', item.minimum ?? '…').replace('{{max}}', item.maximum ?? '…')}</dd></div>}
      <div><dt>{u.lastChange}</dt><dd>{item.lastChangedAt ? <time dateTime={item.lastChangedAt}>{when(item.lastChangedAt, lang)}</time> : u.never}</dd></div>
    </dl>
    {item.risk === 'SAFETY' && item.sourceDefault !== null && item.writable && <p role="note" data-state="safety-default">{u.safetyDefaultNote}</p>}
    {why && <p role="note" data-state="why-not-editable">{u.readOnlyNote} {why}</p>}
    <TechnicalDetails language={lang}>{u.technicalKey}: <bdi dir="ltr"><code>{item.key}</code></bdi></TechnicalDetails>
  </section>
}
