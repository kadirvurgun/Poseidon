import { useState } from 'react'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DetailDrawer, DrawerLayout } from '../components/manage'
import { DataTable } from '../components/patterns/DataTable'
import { personLabel } from '../lib/person-label'
import type { AdminCommand } from './user-admin-api'
import { EnterpriseActions, EnterpriseField, EnterprisePagination } from './EnterprisePatterns'
import { DraftForm, WithdrawForm } from './ParameterPanels'
import { uxCopy } from './ParameterGrid'
import { groupLabel, groupOf, parameterName } from './parameter-catalog'
import type { ChangePage, ChangeSummary, Definition, Inventory, Revision } from './parameter-api'
import { ScopeView, ValueView, When, type Copy } from './parameter-view'

// UXF-03 (PO UAT 21.12.2026): "/app/tenant-configuration/schedule ekranında admin bir şey tanımlayamıyor, boş bir ekran".
// The change calendar was a read-only list of approved future values with no way to create one. It is now a grid of every
// planned change (open proposals and approved changes that start later) with New / View / Edit / Delete:
//  - New: choose a writable parameter, enter the value and a start date; it goes through the same maker-checker proposal.
//  - Edit: the author replaces an own open proposal (server: replacesRevisionId, one transaction); an approved plan gets a new value.
//  - Delete: the author withdraws an own open proposal (WITHDRAWN, kept in the history). An approved plan is never withdrawn.
const base = '/app/tenant-configuration'
type Move = (href: string) => void
type Run = (command: AdminCommand) => Promise<void>
type Row = { summary: ChangeSummary; revision: Revision; state: 'PENDING' | 'SCHEDULED' }
type Panel = { kind: 'new'; key: string } | { kind: 'withdraw'; row: Row } | null

export function planRows(page: ChangePage): Row[] {
  return page.items.flatMap(summary => [
    ...summary.pending ? [{ summary, revision: summary.pending, state: 'PENDING' as const }] : [],
    ...summary.scheduled.map(revision => ({ summary, revision, state: 'SCHEDULED' as const }))])
}
const own = (revision: Revision, actorId: string | null) => actorId !== null && revision.authorId.toLowerCase() === actorId.toLowerCase()

export function ParameterSchedule({ t, lang, page, inventory, definitions, actorId, disabled, run, move, href }: { t: Copy; lang: AppLocale; page: ChangePage; inventory: Inventory
  definitions: Definition[]; actorId: string | null; disabled: boolean; run: Run; move: Move; href: (offset: number) => string }) {
  const u = uxCopy[lang]
  const [panel, setPanel] = useState<Panel>(null)
  const rows = planRows(page)
  const writable = inventory.items.filter(i => i.writable && definitions.some(d => d.key === i.key))
  const unitOf = (key: string) => inventory.items.find(i => i.key === key)?.unit ?? null
  const list = <section aria-label={u.scheduleTitle} data-testid="parameter-schedule">
    <div className="parameter-heading"><h2>{u.scheduleTitle}</h2>
      {inventory.canDraft && <Button type="button" disabled={disabled || writable.length === 0} onClick={() => setPanel({ kind: 'new', key: '' })}>{u.newPlan}</Button>}</div>
    <p>{u.scheduleIntro}</p>
    {!inventory.canDraft && <p data-state="cannot-draft">{t.cannotDraft}</p>}
    {rows.length === 0 ? <div data-state="empty" className="parameter-empty"><p><strong>{u.planEmpty}</strong></p><p>{u.planEmptyHint}</p>
      {inventory.canDraft && <EnterpriseActions align="start"><Button type="button" variant="outline" disabled={disabled || writable.length === 0} onClick={() => setPanel({ kind: 'new', key: '' })}>{u.newPlan}</Button></EnterpriseActions>}</div>
      : <DataTable id="parameter-schedule" label={u.scheduleTitle} language={lang}><div className="parameter-table"><table>
        <thead><tr><th scope="col">{t.parameter}</th><th scope="col">{t.scope}</th><th scope="col">{u.newValueCol}</th><th scope="col">{u.starts}</th><th scope="col">{u.ends}</th>
          <th scope="col">{t.status}</th><th scope="col">{u.preparedBy}</th><th scope="col">{u.actions}</th></tr></thead>
        <tbody>{rows.map(row => {
          const { summary: s, revision: r } = row, name = parameterName(s.key, lang), mine = own(r, actorId), item = inventory.items.find(i => i.key === s.key)
          const canEdit = inventory.canDraft && !!item?.writable
          return <tr key={r.id} data-plan={r.id} data-state={row.state}>
            <th scope="row">{name}<span className="definition-grid__meta"><bdi dir="ltr">{s.key}</bdi></span></th>
            <td data-label={t.scope}><ScopeView t={t} root={s} label={s.scopeLabel}/></td>
            <td data-label={u.newValueCol}><ValueView t={t} value={r.value} unit={unitOf(s.key)} inherit={r.valueMode === 'INHERIT'}/></td>
            <td data-label={u.starts}><When lang={lang} value={r.decision?.selectedFrom ?? r.effectiveFrom}/></td>
            <td data-label={u.ends}>{r.effectiveTo ? <When lang={lang} value={r.effectiveTo}/> : u.openEnded}</td>
            <td data-label={t.status}><Badge tone={row.state === 'SCHEDULED' ? 'info' : 'warning'}>{row.state === 'SCHEDULED' ? u.planState_SCHEDULED : u.planState_PENDING}</Badge></td>
            <td data-label={u.preparedBy}>{personLabel(r.authorId, { self: actorId, locale: lang })}</td>
            <td data-label={u.actions}><span className="parameter-row-actions">
              <Button type="button" size="sm" variant="outline" aria-label={`${u.view}: ${name}`} onClick={() => move(`${base}/changes/${s.id}`)}>{u.view}</Button>
              {canEdit && (row.state === 'SCHEDULED'
                ? <Button type="button" size="sm" aria-label={`${u.planAgain}: ${name}`} disabled={disabled || !!s.pending} title={s.pending ? t.code_pending_change_exists : undefined}
                    onClick={() => move(`${base}/new/${s.key}?change=${s.id}&revision=${r.id}`)}>{u.planAgain}</Button>
                : <Button type="button" size="sm" aria-label={`${u.edit}: ${name}`} disabled={disabled || !mine} title={mine ? undefined : u.onlyAuthor}
                    onClick={() => move(`${base}/new/${s.key}?change=${s.id}&revision=${r.id}`)}>{u.edit}</Button>)}
              {row.state === 'PENDING'
                ? <Button type="button" size="sm" variant="destructive" aria-label={`${u.delete}: ${name}`} disabled={disabled || !mine || !inventory.canDraft} title={mine ? undefined : u.onlyAuthor}
                    onClick={() => setPanel({ kind: 'withdraw', row })}>{u.delete}</Button>
                : <Button type="button" size="sm" variant="destructive" aria-label={`${u.delete}: ${name}`} disabled title={u.approvedLocked}>{u.delete}</Button>}
            </span>{row.state === 'SCHEDULED' && <small className="sr-only">{u.approvedLocked}</small>}</td>
          </tr> })}</tbody></table></div></DataTable>}
    <EnterprisePagination label={u.scheduleTitle} previous={t.previous} next={t.next} previousDisabled={page.offset === 0} nextDisabled={!page.hasMore}
      onPrevious={() => move(href(Math.max(0, page.offset - page.limit)))} onNext={() => move(href(page.offset + page.limit))}/>
  </section>
  const chosen = panel?.kind === 'new' ? writable.find(i => i.key === panel.key) : undefined
  const definition = chosen && definitions.find(d => d.key === chosen.key)
  const drawer = panel?.kind === 'new' ? <DetailDrawer eyebrow={u.scheduleTitle} title={u.newPlan} onClose={() => setPanel(null)} data-testid="schedule-new">
      <EnterpriseField size="full" required label={u.chooseParameter} htmlFor="pm-plan-key">
        <select id="pm-plan-key" value={panel.key} aria-describedby="pm-plan-key-hint" disabled={disabled} onChange={e => setPanel({ kind: 'new', key: e.target.value })}>
          <option value="">{u.choose}</option>
          {[...new Set(writable.map(i => groupOf(i)))].map(g => <optgroup key={g} label={groupLabel(g, lang)}>
            {writable.filter(i => groupOf(i) === g).map(i => <option key={i.key} value={i.key}>{parameterName(i.key, lang)}</option>)}</optgroup>)}
        </select><small id="pm-plan-key-hint">{u.chooseParameterHint}</small></EnterpriseField>
      {chosen && definition && <DraftForm key={chosen.key} t={t} lang={lang} item={chosen} definitionVersion={definition.definitionVersion} canResolve={inventory.canResolve}
        change={null} revision={null} actorId={actorId} requireFrom disabled={disabled} run={run} move={move}/>}
    </DetailDrawer>
    : panel?.kind === 'withdraw' ? <DetailDrawer eyebrow={u.scheduleTitle} title={u.withdrawTitle} onClose={() => setPanel(null)} data-testid="schedule-withdraw">
      <p><strong>{parameterName(panel.row.summary.key, lang)}</strong> · <ValueView t={t} value={panel.row.revision.value} unit={unitOf(panel.row.summary.key)}
        inherit={panel.row.revision.valueMode === 'INHERIT'}/></p>
      <WithdrawForm u={u} t={t} root={panel.row.summary} revision={panel.row.revision} disabled={disabled} run={run} onCancel={() => setPanel(null)}/>
    </DetailDrawer> : null
  return drawer ? <DrawerLayout list={list} drawer={drawer}/> : list
}
