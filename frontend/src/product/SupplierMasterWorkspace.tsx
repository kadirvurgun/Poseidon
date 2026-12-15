import { useMemo, useState } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { supplyApi, type Supplier, type SupplierContent, type Suppliers } from './purchasing-api'
import { CommandNote, currencyOptions, editText, Facts, forbiddenText, failureText, FormActions, Missing, PageTop, ReadGate, Section, SelectField, StateBadge, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList } from './purchasing-view'

// NP-12 supplier master: the companies material is bought from. The approved company list (SUPPLIER_LIST) stays as it is; its entries are taken over
// by a person. A supplier is made inactive, never deleted, because orders name it.
const base = '/app/supplier-master'
type Ctx = { data: Suppliers; session: Session | null; go: (href: string) => void; reload: () => void; setDirty: (dirty: boolean) => void }

export function SupplierMasterWorkspace() {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.suppliers)
  return <EntityWorkspace base={base} title={c.t_suppliers} testId="supplier-master" notFound={c.notFound}>{({ route, session, go, setDirty }) =>
    route.view === 'list' && list.error && !list.data ? <><PageTop title={c.t_suppliers} c={c} go={go}/><ReadGate data={null} error={list.error} onRetry={list.retry} language={language}>{() => null}</ReadGate></>
    : <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
      const ctx = { data, session, go, reload: list.retry, setDirty }, row = route.view === 'record' ? data.items.find(s => s.id === route.id) : undefined
      if (route.view === 'list') return <SupplierList {...ctx} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
      if (route.view === 'record' && !row) return <Missing c={c} loading={list.loading} language={language}/>
      if (route.view === 'new' || route.edit) return <SupplierForm key={row?.version ?? 0} {...ctx} row={row ?? null}/>
      return <SupplierRecord key={row!.version} {...ctx} row={row!}/>
    }}</ReadGate>}</EntityWorkspace>
}

function SupplierList({ data, session, go, reload, loading, error }: Ctx & { loading: boolean; error: string | null }) {
  const { language, c } = usePurchasingLanguage(), [query, setQuery] = useGridQueryState({ initial: { sort: 'code' } }), command = useSupplyCommand(session)
  const columns = useMemo<GridColumn<Supplier>[]>(() => [
    { key: 'code', header: c.code, value: s => s.content.code, sortable: true }, { key: 'name', header: c.name, value: s => s.content.name, sortable: true },
    { key: 'currency', header: c.currency, value: s => s.content.currency, cell: s => s.content.currency ?? '—', sortable: true },
    { key: 'categories', header: c.categories, value: s => s.content.categories.join(', ') || null, cell: s => s.content.categories.join(', ') || '—' },
    { key: 'contacts', header: c.contacts, value: s => s.content.contacts.map(x => x.name).join(', ') || null, cell: s => s.content.contacts.map(x => x.name).join(', ') || '—' },
    { key: 'status', header: c.status, value: s => s.status, cell: s => <StateBadge c={c} code={s.status}/>, filter: { kind: 'select', options: [{ value: 'Active', label: c.active }, { value: 'Inactive', label: c.inactive }] } },
  ], [c])
  const commands: GridCommand<Supplier>[] = [
    ...(data.canWrite ? [{ key: 'new', kind: 'new' as const, run: () => go(`${base}/new`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(`${base}/${rows[0].id}`) },
    ...(data.canWrite ? [{ key: 'edit', kind: 'edit' as const, run: (rows: readonly Supplier[]) => go(`${base}/${rows[0].id}/edit`) },
      { key: 'retire', kind: 'retire' as const, label: c.deactivate, selection: 'one' as const, disabledReason: (rows: readonly Supplier[]) => rows[0]?.status === 'Inactive' ? c.inactive : null, run: (rows: readonly Supplier[]) => go(`${base}/${rows[0].id}`) }] : []),
  ]
  const pending = data.list?.pending ?? 0
  return <><PageTop title={c.t_suppliers} intro={c.i_suppliers} c={c} go={go}/>
    {pending > 0 && <p role="note">{c.listPending.replace('{{count}}', String(pending))} {data.canWrite && <Button size="sm" variant="outline" disabled={command.busy}
      onClick={() => void command.send('POST', 'purchasing/suppliers/import', { listId: data.list!.listId }, reload)}>{c.takeOver}</Button>}</p>}
    <CommandNote command={command} c={c} language={language}/>
    {data.more && <p role="note">{c.more}</p>}
    <EntityGrid id="supplier-master" label={c.t_suppliers} mode="client" columns={columns} rows={data.items} rowKey={s => s.id} rowLabel={s => `${s.content.code} ${s.content.name}`} query={query} onQueryChange={setQuery}
      commands={commands} selection="single" onOpen={s => go(`${base}/${s.id}`)} exportName="supplier-master" loading={loading} error={error} onRetry={reload} language={language}/></>
}

function SupplierForm({ data, session, go, reload, setDirty, row }: Ctx & { row: Supplier | null }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const [draft, setDraft] = useState<SupplierContent>(() => row?.content ?? { code: '', name: '', currency: null, categories: [], contacts: [], notes: null }), [categories, setCategories] = useState(() => draft.categories.join('\n'))
  const set = (change: Partial<SupplierContent>) => { setDraft(d => ({ ...d, ...change })); setDirty(true) }, back = row ? `${base}/${row.id}` : base
  const contact = (index: number, change: Partial<SupplierContent['contacts'][number]>) => set({ contacts: draft.contacts.map((x, i) => i === index ? { ...x, ...change } : x) })
  if (!data.canWrite) return <p role="alert">{forbiddenText(language)}</p>
  return <><PageTop title={row ? row.content.name : c.t_suppliers} back={back} c={c} go={go}/>
    <form className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send<Supplier>('PUT', `purchasing/suppliers/${id}`, { expectedVersion: row?.version ?? 0, content: { ...draft, code: draft.code.trim(), name: draft.name.trim(),
      categories: categories.split('\n').map(x => x.trim()).filter(Boolean), contacts: draft.contacts.map(x => ({ name: x.name.trim(), role: textOrNull(x.role ?? ''), email: textOrNull(x.email ?? ''), phone: textOrNull(x.phone ?? '') })), notes: textOrNull(draft.notes ?? '') } },
      () => { setDirty(false); reload(); go(`${base}/${id}`) }) }}>
      <CommandNote command={command} c={c} language={language}/>
      <div className="purchasing-form__row"><TextField id="su-code" label={c.code} value={draft.code} max={40} required onChange={code => set({ code: code.toUpperCase() })}/><TextField id="su-name" label={c.name} value={draft.name} required onChange={name => set({ name })}/>
        <SelectField id="su-currency" label={c.currency} value={draft.currency ?? ''} empty={c.none} options={currencyOptions(data.currencies, language)} onChange={v => set({ currency: v || null })}/></div>
      <TextField id="su-categories" label={c.categories} hint={c.onePerLine} value={categories} max={1500} multiline onChange={v => { setCategories(v); setDirty(true) }}/>
      <fieldset className="purchasing-form__line"><legend>{c.contacts}</legend>{draft.contacts.map((x, i) => <div className="purchasing-form__row" key={i}>
        <TextField id={`su-cn-${i}`} label={c.name} value={x.name} required onChange={name => contact(i, { name })}/><TextField id={`su-cr-${i}`} label={c.role} value={x.role ?? ''} max={120} onChange={role => contact(i, { role })}/>
        <TextField id={`su-ce-${i}`} label={c.email} value={x.email ?? ''} type="email" onChange={email => contact(i, { email })}/><TextField id={`su-cp-${i}`} label={c.phone} value={x.phone ?? ''} max={60} onChange={phone => contact(i, { phone })}/>
        <Button type="button" variant="outline" size="sm" onClick={() => set({ contacts: draft.contacts.filter((_, n) => n !== i) })}>{c.remove}</Button></div>)}
        <Button type="button" variant="outline" size="sm" onClick={() => set({ contacts: [...draft.contacts, { name: '', role: null, email: null, phone: null }] })}>{c.addLine}</Button></fieldset>
      <TextField id="su-notes" label={c.notes} value={draft.notes ?? ''} max={1000} multiline onChange={notes => set({ notes })}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/>
    </form></>
}

function SupplierRecord({ data, session, go, reload, row }: Ctx & { row: Supplier }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [reason, setReason] = useState(''), active = row.status === 'Active', s = row.content
  return <><PageTop title={`${s.code} · ${s.name}`} badge={<StateBadge c={c} code={row.status}/>} intro={row.statusReason} back={base} c={c} go={go} actions={data.canWrite ? <Button variant="outline" onClick={() => go(`${base}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="su-details" title={c.details}><Facts rows={[[c.currency, s.currency], [c.categories, s.categories.join(', ') || null], [c.source, row.fromList ? c.fromList : null], [c.notes, s.notes]]}/></Section>
    <Section id="su-contacts" title={c.contacts}>{s.contacts.length === 0 ? <p>{c.none}</p> : <Table label={c.contacts} head={[c.name, c.role, c.email, c.phone]}>{s.contacts.map((x, i) => <tr key={i}><td>{x.name}</td><td>{x.role ?? '—'}</td><td><bdi>{x.email ?? '—'}</bdi></td><td><bdi dir="ltr">{x.phone ?? '—'}</bdi></td></tr>)}</Table>}</Section>
    {data.canWrite && <Section id="su-status" title={active ? c.deactivate : c.reactivate}><TextField id="su-reason" label={c.reason} value={reason} max={500} multiline onChange={setReason}/>
      <Button variant="outline" disabled={command.busy} onClick={() => void command.send('POST', `purchasing/suppliers/${row.id}/status`, { expectedVersion: row.version, status: active ? 'Inactive' : 'Active', reason: textOrNull(reason) }, reload)}>{active ? c.deactivate : c.reactivate}</Button></Section>}</>
}
