import { useMemo, useState } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { supplyApi, type Limit, type Limits, type LimitSet } from './purchasing-api'
import { endCommand } from './purchasing-list'
import { Amount, CommandNote, decimalText, currencyOptions, editText, Facts, failureText, forbiddenText, FormActions, Missing, PageTop, ReadGate, refusalText, Section, SelectField, StateBadge, StepPanel, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { CheckedForm } from './checked-form'

// NP-12 approval limits: a versioned company setting. One person writes a set, another one approves it; only then can anybody approve an order.
const base = '/app/purchase-approval-limits', members = localizedCopy('UserAdmin_tsx_copy')
type Go = (href: string) => void
const roleName = (role: string, language: Locale) => (members[language] as unknown as Record<string, string | undefined>)['bundle_' + role] ?? role
const emptyLimit = (): Limit => ({ role: '', vesselId: null, currency: '', maximumAmount: '' })

export function PurchaseLimitWorkspace() {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.limits)
  return <EntityWorkspace base={base} title={c.t_limits} testId="purchase-approval-limits" notFound={c.notFound}>{({ route, session, go, setDirty }) => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
    const row = route.view === 'record' ? data.items.find(r => r.id === route.id) : undefined
    if (route.view === 'list') return <LimitList data={data} go={go} retry={list.retry} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
    if (route.view === 'record' && !row) return <Missing c={c} loading={list.loading} language={language}/>
    if (route.view === 'new' || route.edit) return <LimitForm key={row?.version ?? 0} data={data} row={row ?? null} session={session} go={go} reload={list.retry} setDirty={setDirty}/>
    return <LimitRecord key={row!.version} data={data} withdraw={route.view === 'record' && route.action === 'withdraw'} row={row!} session={session} go={go} reload={list.retry}/>
  }}</ReadGate>}</EntityWorkspace>
}
function LimitList({ data, go, retry, loading, error }: { data: Limits; go: Go; retry: () => void; loading: boolean; error: string | null }) {
  const { language, c } = usePurchasingLanguage(), [query, setQuery] = useGridQueryState(), draft = data.items.some(r => r.state === 'DRAFT')
  const columns = useMemo<GridColumn<LimitSet>[]>(() => [{ key: 'title', header: c.title, value: r => r.content.title, sortable: true }, { key: 'lines', header: c.lines, value: r => r.content.limits.length, align: 'end' }, { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: ['DRAFT', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'].map(value => ({ value, label: word(c, value) })) } }], [c])
  const commands: GridCommand<LimitSet>[] = [...(data.canDraft ? [{ key: 'new', kind: 'new' as const, disabledReason: () => draft ? refusalText('limits_draft_exists', language) : null, run: () => go(`${base}/new`) }] : []), { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(data.canDraft ? [{ key: 'edit', kind: 'edit' as const, disabledReason: (rows: readonly LimitSet[]) => rows[0]?.canEdit ? null : word(c, rows[0]?.state), run: (rows: readonly LimitSet[]) => go(`${base}/${rows[0].id}/edit`) }] : []),
    ...(data.canDraft || data.canApprove ? [endCommand<LimitSet>(c, language, 'WITHDRAW', r => ({ refusal: r.withdrawRefusal }), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : [])]
  return <><PageTop title={c.t_limits} intro={c.i_limits} c={c} go={go}/>{!data.items.some(r => r.state === 'APPROVED') && <p role="note" data-state="limits-not-configured">{c.noLimits}</p>}
    <EntityGrid id="purchase-approval-limits" label={c.t_limits} mode="client" columns={columns} rows={data.items} rowKey={r => r.id} rowLabel={r => r.content.title} query={query} onQueryChange={setQuery} commands={commands} selection="single" onOpen={r => go(`${base}/${r.id}`)}
      exportName="purchase-approval-limits" loading={loading} error={error} onRetry={retry} language={language}/></>
}
function LimitForm({ data, row, session, go, reload, setDirty }: { data: Limits; row: LimitSet | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), [title, setTitle] = useState(row?.content.title ?? ''), [basis, setBasis] = useState(row?.content.basis ?? ''), [limits, setLimits] = useState<Limit[]>(() => row?.content.limits ?? [emptyLimit()]), [tolerance, setTolerance] = useState(row?.content.receiptTolerancePercent ?? '')
  if (row ? !row.canEdit : !data.canDraft) return <p role="alert">{forbiddenText(language)}</p>
  const line = (index: number, change: Partial<Limit>) => { setLimits(all => all.map((l, i) => i === index ? { ...l, ...change } : l)); setDirty(true) }, back = row ? `${base}/${row.id}` : base
  return <><PageTop title={c.t_limits} back={back} c={c} go={go}/><CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', `purchasing/approval-limits/${id}`, { expectedVersion: row?.version ?? 0, content: { title: title.trim(), basis: basis.trim(), limits: limits.map(l => ({ ...l, maximumAmount: l.maximumAmount.trim() })), receiptTolerancePercent: textOrNull(tolerance) } }, () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
    <CommandNote command={command} c={c} language={language}/><TextField id="li-title" label={c.title} value={title} required onChange={v => { setTitle(v); setDirty(true) }}/><TextField id="li-basis" label={c.basis} value={basis} max={2000} multiline required onChange={v => { setBasis(v); setDirty(true) }}/>
    <TextField id="li-tolerance" label={c.tolerance} hint={c.toleranceHint} value={tolerance} max={6} decimal onChange={v => { setTolerance(v); setDirty(true) }}/>
    {limits.map((l, i) => <fieldset key={i} className="purchasing-form__line"><legend>{c.line} {i + 1}</legend><div className="purchasing-form__row"><SelectField id={`li-role-${i}`} label={c.role} value={l.role} empty={c.choose} required options={data.roles.map(r => [r, roleName(r, language)])} onChange={role => line(i, { role })}/>
      <SelectField id={`li-vessel-${i}`} label={c.vessel} value={l.vesselId ?? ''} empty={c.allVessels} options={data.vessels.map(v => [v.id, `${v.code} · ${v.name}`])} onChange={v => line(i, { vesselId: v || null })}/><SelectField id={`li-currency-${i}`} label={c.currency} value={l.currency} empty={c.choose} required options={currencyOptions(data.currencies, language)} onChange={currency => line(i, { currency })}/>
      <TextField id={`li-max-${i}`} label={c.highest} value={l.maximumAmount} max={24} decimal required hint={i === 0 ? c.decimalHint : undefined} onChange={maximumAmount => line(i, { maximumAmount })}/></div>
      {limits.length > 1 && <div><Button type="button" size="sm" variant="outline" aria-label={`${c.remove}: ${c.line} ${i + 1}`} onClick={() => { setLimits(all => all.filter((_, n) => n !== i)); setDirty(true) }}>{c.remove}</Button></div>}</fieldset>)}
    <div><Button type="button" size="sm" variant="outline" onClick={() => { setLimits(all => [...all, emptyLimit()]); setDirty(true) }}>{c.addLine}</Button></div>
    <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}
function LimitRecord({ data, row, withdraw, session, go, reload }: { data: Limits; row: LimitSet; withdraw: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session)
  return <><PageTop title={row.content.title} badge={<StateBadge c={c} code={row.state}/>} back={base} c={c} go={go} actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>{row.provenance === 'SyntheticUnverified' && <p role="note" data-state="synthetic">{c.synthetic}</p>}
    <Section id="li-details" title={c.details}><Facts rows={[[c.basis, row.content.basis], [c.tolerance, `${decimalText(row.content.receiptTolerancePercent ?? '0', language)} %`], [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.reason, row.approvalReason]]}/></Section>
    <Section id="li-lines" title={c.t_limits}><Table label={c.t_limits} head={[c.role, c.vessel, c.highest]}>{row.content.limits.map((l, i) => { const v = data.vessels.find(x => x.id === l.vesselId); return <tr key={i}><td>{roleName(l.role, language)}</td><td>{l.vesselId === null ? c.allVessels : v ? `${v.code} · ${v.name}` : c.unknown}</td><td><Amount value={l.maximumAmount} currency={l.currency} language={language}/></td></tr> })}</Table></Section>
    <StepPanel c={c} language={language} steps={[{ action: 'APPROVE', refusal: row.approveRefusal }, { action: 'WITHDRAW', refusal: row.withdrawRefusal }]} busy={command.busy} focus={withdraw} onStep={(decision, reason) => void command.send('POST', `purchasing/approval-limits/${row.id}/decision`, { expectedVersion: row.version, decision, reason: reason ?? '' }, reload)}/></>
}
