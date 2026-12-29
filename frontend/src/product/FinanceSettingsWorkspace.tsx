import { useMemo, useState } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { PersonRef } from './person-directory'
import { financeApi, type FinanceSettings, type FinanceSettingSet } from './finance-api'
import { NotConfigured, useFinanceLanguage } from './finance-view'
import { endCommand } from './purchasing-list'
import { CommandNote, currencyOptions, decimalText, editText, Facts, failureText, forbiddenText, FormActions, Missing, PageTop, ReadGate, refusalText, Section, SelectField, StateBadge, StepPanel, TextField, textOrNull, useSupplyCommand, useSupplyList, word } from './purchasing-view'
import { CheckedForm } from './checked-form'

// NP-13 finance settings: a versioned company setting like the order approval limits. The base currency, the price and quantity tolerances of the
// three-way match and the lifetime of a supplier portal link have no default: until another person approves a version they are not configured, and
// what depends on them is refused, never assumed.
const base = '/app/finance-settings'
type Go = (href: string) => void

export function FinanceSettingsWorkspace() {
  const { language, c } = useFinanceLanguage(), list = useSupplyList(financeApi.settings)
  return <EntityWorkspace base={base} title={c.t_settings} testId="finance-settings" notFound={c.notFound}>{({ route, session, go, setDirty }) => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
    const row = route.view === 'record' ? data.items.find(r => r.id === route.id) : undefined
    if (route.view === 'list') return <SettingList data={data} go={go} retry={list.retry} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
    if (route.view === 'record' && !row) return <Missing c={c} loading={list.loading} language={language}/>
    if (route.view === 'new' || route.edit) return <SettingForm key={row?.version ?? 0} data={data} row={row ?? null} session={session} go={go} reload={list.retry} setDirty={setDirty}/>
    return <SettingRecord key={row!.version} row={row!} withdraw={route.view === 'record' && route.action === 'withdraw'} session={session} go={go} reload={list.retry}/>
  }}</ReadGate>}</EntityWorkspace>
}
function SettingList({ data, go, retry, loading, error }: { data: FinanceSettings; go: Go; retry: () => void; loading: boolean; error: string | null }) {
  const { language, c } = useFinanceLanguage(), [query, setQuery] = useGridQueryState(), draft = data.items.some(r => r.state === 'DRAFT')
  const columns = useMemo<GridColumn<FinanceSettingSet>[]>(() => [{ key: 'title', header: c.title, value: r => r.content.title, sortable: true }, { key: 'savedAt', header: c.date, value: r => r.savedAt, sortable: true, cell: r => <DateTimeText value={r.savedAt}/> },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: ['DRAFT', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'].map(value => ({ value, label: word(c, value) })) } }], [c])
  const commands: GridCommand<FinanceSettingSet>[] = [...(data.canDraft ? [{ key: 'new', kind: 'new' as const, disabledReason: () => draft ? refusalText('settings_draft_exists', language) : null, run: () => go(`${base}/new`) }] : []), { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(data.canDraft ? [{ key: 'edit', kind: 'edit' as const, disabledReason: (rows: readonly FinanceSettingSet[]) => rows[0]?.canEdit ? null : word(c, rows[0]?.state), run: (rows: readonly FinanceSettingSet[]) => go(`${base}/${rows[0].id}/edit`) }] : []),
    ...(data.canDraft || data.canApprove ? [endCommand<FinanceSettingSet>(c, language, 'WITHDRAW', r => ({ refusal: r.withdrawRefusal }), r => r.state, (r, query) => go(`${base}/${r.id}${query}`))] : [])]
  return <><PageTop title={c.t_settings} intro={c.i_settings} c={c} go={go}/>{!data.items.some(r => r.state === 'APPROVED') && <p role="note" data-state="settings-not-configured">{c.noSettings}</p>}
    <EntityGrid id="finance-settings" label={c.t_settings} mode="client" columns={columns} rows={data.items} rowKey={r => r.id} rowLabel={r => r.content.title} query={query} onQueryChange={setQuery} commands={commands} selection="single" onOpen={r => go(`${base}/${r.id}`)}
      exportName="finance-settings" loading={loading} error={error} onRetry={retry} language={language}/></>
}
function SettingForm({ data, row, session, go, reload, setDirty }: { data: FinanceSettings; row: FinanceSettingSet | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), content = row?.content
  const [title, setTitle] = useState(content?.title ?? ''), [basis, setBasis] = useState(content?.basis ?? ''), [currency, setCurrency] = useState(content?.baseCurrency ?? '')
  const [price, setPrice] = useState(content?.priceTolerancePercent ?? ''), [quantity, setQuantity] = useState(content?.quantityTolerancePercent ?? ''), [days, setDays] = useState(content?.portalLinkDays?.toString() ?? '')
  if (row ? !row.canEdit : !data.canDraft) return <p role="alert">{forbiddenText(language)}</p>
  const back = row ? `${base}/${row.id}` : base, change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }
  return <><PageTop title={c.t_settings} back={back} c={c} go={go}/><CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => {
    e.preventDefault()
    void command.send('PUT', `finance/settings/${id}`, { expectedVersion: row?.version ?? 0, content: { title: title.trim(), basis: basis.trim(), baseCurrency: currency || null, priceTolerancePercent: textOrNull(price), quantityTolerancePercent: textOrNull(quantity), portalLinkDays: days.trim() === '' ? null : Number(days) } },
      () => { setDirty(false); reload(); go(`${base}/${id}`) })
  }}>
    <CommandNote command={command} c={c} language={language}/><p className="vessel-registry__hint">{c.noDefaults}</p>
    <TextField id="fs-title" label={c.title} value={title} required onChange={change(setTitle)}/><TextField id="fs-basis" label={c.settingBasis} value={basis} max={2000} multiline required onChange={change(setBasis)}/>
    <div className="purchasing-form__row"><SelectField id="fs-currency" label={c.baseCurrency} hint={c.baseCurrencyHint} value={currency} empty={c.notConfigured} options={currencyOptions(data.currencies, language)} onChange={change(setCurrency)}/>
      <TextField id="fs-price" label={c.priceTolerance} hint={c.toleranceEmpty} value={price} max={6} decimal onChange={change(setPrice)}/><TextField id="fs-quantity" label={c.quantityTolerance} hint={c.toleranceEmpty} value={quantity} max={6} decimal onChange={change(setQuantity)}/>
      <TextField id="fs-days" label={c.portalDays} hint={c.portalDaysHint.replace('{{max}}', String(data.maxPortalDays))} value={days} type="number" onChange={change(setDays)}/></div>
    <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}
function SettingRecord({ row, withdraw, session, go, reload }: { row: FinanceSettingSet; withdraw: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = useFinanceLanguage(), command = useSupplyCommand(session), s = row.content, percent = (value: string | null) => value === null ? <NotConfigured c={c}/> : `${decimalText(value, language)} %`
  return <><PageTop title={s.title} badge={<StateBadge c={c} code={row.state}/>} back={base} c={c} go={go} actions={row.canEdit ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>{row.provenance === 'SyntheticUnverified' && <p role="note" data-state="synthetic">{c.synthetic}</p>}
    <Section id="fs-details" title={c.details}><Facts rows={[[c.settingBasis, s.basis], [c.baseCurrency, s.baseCurrency ?? <NotConfigured c={c}/>], [c.priceTolerance, percent(s.priceTolerancePercent)], [c.quantityTolerance, percent(s.quantityTolerancePercent)],
      [c.portalDays, s.portalLinkDays === null ? <NotConfigured c={c}/> : String(s.portalLinkDays)], [c.APPROVED, row.approvedBy && <span key="a"><PersonRef id={row.approvedBy}/> · <DateTimeText value={row.approvedAt}/></span>], [c.reason, row.approvalReason ?? row.endReason]]}/></Section>
    <StepPanel c={c} language={language} steps={[{ action: 'APPROVE', refusal: row.approveRefusal }, { action: 'WITHDRAW', refusal: row.withdrawRefusal }]} busy={command.busy} focus={withdraw}
      onStep={(decision, reason) => void command.send('POST', `finance/settings/${row.id}/decision`, { expectedVersion: row.version, decision, reason: reason ?? '' }, reload)}/></>
}
