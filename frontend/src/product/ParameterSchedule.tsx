import { useState } from 'react'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { DetailDrawer, DrawerLayout } from '../components/manage'
import type { GridColumn, GridCommand } from '../components/patterns'
import { ListGrid } from './ListGrid'
import { personLabel } from '../lib/person-label'
import type { AdminCommand } from './user-admin-api'
import { EnterpriseField, EnterprisePagination } from './EnterprisePatterns'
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
  // PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Takvim"): the calendar is the standard grid. Search, sort and column filters act on
  // the planned changes of this page; the server pages them. View, Edit (own open proposal), Plan again (approved plan) and Delete (withdraw
  // an own open proposal) are row commands; an approved plan is never withdrawn, so its Delete stays visible but off with the reason.
  const offReason = () => disabled ? t.offline : null
  const stateText = (row: Row) => row.state === 'SCHEDULED' ? u.planState_SCHEDULED : u.planState_PENDING
  const columns: GridColumn<Row>[] = [
    { key: 'parameter', header: t.parameter, keep: true, value: row => parameterName(row.summary.key, lang), sortable: true, filter: { kind: 'text' },
      cell: row => <>{parameterName(row.summary.key, lang)}<span className="definition-grid__meta"><bdi dir="ltr">{row.summary.key}</bdi></span></> },
    { key: 'scope', header: t.scope, value: row => row.summary.scopeLabel ?? row.summary.scopeKind, cell: row => <ScopeView t={t} root={row.summary} label={row.summary.scopeLabel}/>, sortable: true },
    { key: 'value', header: u.newValueCol, value: row => row.revision.valueMode === 'INHERIT' ? t.mode_INHERIT : row.revision.value === null ? t.noValue : typeof row.revision.value === 'object' ? JSON.stringify(row.revision.value) : String(row.revision.value),
      cell: row => <ValueView t={t} value={row.revision.value} unit={unitOf(row.summary.key)} inherit={row.revision.valueMode === 'INHERIT'}/> },
    { key: 'starts', header: u.starts, value: row => row.revision.decision?.selectedFrom ?? row.revision.effectiveFrom, sortable: true, cell: row => <When lang={lang} value={row.revision.decision?.selectedFrom ?? row.revision.effectiveFrom}/> },
    { key: 'ends', header: u.ends, value: row => row.revision.effectiveTo ?? '', sortable: true, cell: row => row.revision.effectiveTo ? <When lang={lang} value={row.revision.effectiveTo}/> : u.openEnded },
    { key: 'state', header: t.status, value: row => row.state, text: stateText, sortable: true,
      filter: { kind: 'select', options: [{ value: 'PENDING', label: u.planState_PENDING }, { value: 'SCHEDULED', label: u.planState_SCHEDULED }] },
      cell: row => <Badge tone={row.state === 'SCHEDULED' ? 'info' : 'warning'} data-plan={row.revision.id} data-state={row.state}>{stateText(row)}</Badge> },
    { key: 'author', header: u.preparedBy, value: row => personLabel(row.revision.authorId, { self: actorId, locale: lang }), sortable: true },
  ]
  const editable = (row: Row) => inventory.canDraft && !!inventory.items.find(i => i.key === row.summary.key)?.writable
  const commands: GridCommand<Row>[] = [
    { key: 'edit', kind: 'edit', label: u.edit, hidden: row => row.state !== 'PENDING' || !editable(row),
      disabledReason: ([row]) => offReason() ?? (row && !own(row.revision, actorId) ? u.onlyAuthor : null), run: ([row]) => move(`${base}/new/${row.summary.key}?change=${row.summary.id}&revision=${row.revision.id}`) },
    { key: 'plan-again', kind: 'custom', label: u.planAgain, selection: 'one', hidden: row => row.state !== 'SCHEDULED' || !editable(row),
      disabledReason: ([row]) => offReason() ?? (row?.summary.pending ? t.code_pending_change_exists : null), run: ([row]) => move(`${base}/new/${row.summary.key}?change=${row.summary.id}&revision=${row.revision.id}`) },
    { key: 'withdraw', kind: 'custom', label: u.delete, selection: 'one', hidden: () => !inventory.canDraft,
      disabledReason: ([row]) => row?.state === 'SCHEDULED' ? u.approvedLocked : offReason() ?? (row && !own(row.revision, actorId) ? u.onlyAuthor : null), run: ([row]) => setPanel({ kind: 'withdraw', row }) },
  ]
  const list = <section aria-label={u.scheduleTitle} data-testid="parameter-schedule">
    <div className="parameter-heading"><h2>{u.scheduleTitle}</h2></div>
    <p>{u.scheduleIntro}</p>
    {!inventory.canDraft && <p data-state="cannot-draft">{t.cannotDraft}</p>}
    <ListGrid id="parameter-schedule" label={u.scheduleTitle} language={lang} rows={rows} columns={columns} rowKey={row => row.revision.id} rowLabel={row => parameterName(row.summary.key, lang)}
      onOpen={row => move(`${base}/changes/${row.summary.id}`)} commands={commands} exportName="parameter-schedule"
      create={inventory.canDraft ? { label: u.newPlan, run: () => setPanel({ kind: 'new', key: '' }), blocked: offReason() ?? (writable.length === 0 ? t.cannotDraft : null) } : null}
      emptyText={<div data-state="empty" className="parameter-empty"><p><strong>{u.planEmpty}</strong></p><p>{u.planEmptyHint}</p></div>}
      footer={<EnterprisePagination label={u.scheduleTitle} previous={t.previous} next={t.next} previousDisabled={page.offset === 0} nextDisabled={!page.hasMore}
        onPrevious={() => move(href(Math.max(0, page.offset - page.limit)))} onNext={() => move(href(page.offset + page.limit))}/>}/>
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
