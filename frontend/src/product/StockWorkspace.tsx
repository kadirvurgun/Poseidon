import { useCallback, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeInput } from '../components/DateTimeInput'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { OperationGrid, type OperationRow } from './OperationGrid'
import { usePersonLabels } from './person-directory'
import { supplyApi, supplyPath, type StockBalance, type StockBalances, type StockLocation, type StockLocations, type SupplyItem } from './purchasing-api'
import { useWorkOrderChoices } from './purchasing-sources'
import { ashore, CommandNote, decimalText, editText, Facts, failureText, forbiddenText, FormActions, Missing, PageTop, Quantity, ReadGate, refusalText, routeVessel, Section, SelectField, StateBadge, Table, TextField, textOrNull, usePurchasingLanguage, useSupplyCommand, useSupplyList, vesselOrShore, withShore, word, type PurchasingCopy } from './purchasing-view'

// NP-12: stock locations (nested, per vessel or ashore) and the stock that the movements of the ledger add up to. A movement is never changed; a person
// corrects it with another movement. Without a movement the balance is unknown.
const locationBase = '/app/stock-locations', ledgerBase = '/app/stock-ledger'
type Go = (href: string) => void
const param = (name: string) => new URLSearchParams(window.location.search).get(name)
const locationName = (locations: readonly StockLocation[], id: string | null): string => { const l = locations.find(x => x.id === id); return l ? `${l.code} · ${l.name}` : '—' }
const itemName = (item: SupplyItem | undefined) => item ? `${item.code} · ${item.name}` : '—'
const vesselName = (c: PurchasingCopy, l: StockLocation) => l.vesselId === null ? c.shore : `${l.vesselCode} · ${l.vesselName}`

// ---- Locations ---------------------------------------------------------------------------
type LocationRow = OperationRow & { row: StockLocation }
export function StockLocationsWorkspace() {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.locations)
  return <EntityWorkspace base={locationBase} title={c.t_locations} testId="stock-locations" notFound={c.notFound}>{({ route, session, go, setDirty }) => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
    const row = route.view === 'record' ? data.items.find(l => l.id === route.id) : undefined
    if (route.view === 'record' && !row) return <Missing c={c} loading={list.loading} language={language}/>
    if (route.view === 'list') return <LocationList data={data} go={go} retry={list.retry} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
    if (route.view === 'new' || route.edit) return <LocationForm key={row?.version ?? 0} data={data} row={row ?? null} session={session} go={go} reload={list.retry} setDirty={setDirty}/>
    return <LocationRecord key={row!.version} data={data} row={row!} session={session} go={go} reload={list.retry}/>
  }}</ReadGate>}</EntityWorkspace>
}
function LocationList({ data, go, retry, loading, error }: { data: StockLocations; go: Go; retry: () => void; loading: boolean; error: string | null }) {
  const { language, c } = usePurchasingLanguage()
  const rows = useMemo<LocationRow[]>(() => data.items.map(l => ({ id: l.id, ...vesselOrShore(c, l.vesselId, l.vesselCode, l.vesselName), row: l })), [data, c])
  const columns = useMemo<GridColumn<LocationRow>[]>(() => [
    { key: 'code', header: c.code, value: r => r.row.code, sortable: true }, { key: 'name', header: c.name, value: r => r.row.name, sortable: true },
    { key: 'parent', header: c.parent, value: r => r.row.parentId && locationName(data.items, r.row.parentId), cell: r => locationName(data.items, r.row.parentId) },
    { key: 'status', header: c.status, value: r => r.row.status, cell: r => <StateBadge c={c} code={r.row.status}/>, filter: { kind: 'select', options: [{ value: 'Active', label: c.active }, { value: 'Inactive', label: c.inactive }] } },
  ], [c, data])
  const vessels = withShore(c, data.vessels, data.showsShore, data.canWriteShore), writes = vessels.some(v => v.canWrite)
  const refused = (r: LocationRow | undefined) => r?.row.canWrite ? null : forbiddenText(language)
  const extra: GridCommand<LocationRow>[] = writes ? [
    { key: 'edit', kind: 'edit', disabledReason: picked => refused(picked[0]), run: picked => go(`${locationBase}/${picked[0].id}/edit`) },
    { key: 'retire', kind: 'retire', label: c.deactivate, selection: 'one', disabledReason: picked => refused(picked[0]) ?? (picked[0].row.status === 'Inactive' ? c.inactive : picked[0].row.deactivateRefusal ? refusalText(picked[0].row.deactivateRefusal, language) : null), run: picked => go(`${locationBase}/${picked[0].id}`) },
  ] : []
  return <><PageTop title={c.t_locations} intro={c.i_locations} c={c} go={go}/>
    <OperationGrid id="stock-locations" label={c.t_locations} language={language} rows={rows} vessels={vessels} columns={columns} rowLabel={r => `${r.row.code} ${r.row.name}`} truncated={data.coverage.includes('LocationLimitExceeded')}
      onOpen={r => go(`${locationBase}/${r.id}`)} onNew={writes ? v => go(`${locationBase}/new?vessel=${v}`) : null} extraCommands={extra} loading={loading} error={error} onRetry={retry}/></>
}
function LocationForm({ data, row, session, go, reload, setDirty }: { data: StockLocations; row: StockLocation | null; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID()), [vessel] = useState(() => row ? row.vesselId : routeVessel(param('vessel')))
  const [code, setCode] = useState(row?.code ?? ''), [name, setName] = useState(row?.name ?? ''), [parent, setParent] = useState(row?.parentId ?? ''), back = row ? `${locationBase}/${row.id}` : locationBase
  const allowed = row ? row.canWrite : vessel === null ? param('vessel') === ashore && data.canWriteShore : data.vessels.some(v => v.id === vessel && v.canWrite); if (!allowed) return <p role="alert">{forbiddenText(language)}</p>
  const parents = data.items.filter(l => l.vesselId === vessel && l.id !== id && (l.status === 'Active' || l.id === parent)), change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }
  const ship = data.vessels.find(v => v.id === vessel)
  return <><PageTop title={row ? `${row.code} · ${row.name}` : c.t_locations} intro={ship ? `${ship.code} · ${ship.name}` : c.shore} back={back} c={c} go={go}/>
    <form className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`stock/locations/${id}`, vessel), { expectedVersion: row?.version ?? 0, code: code.trim(), name: name.trim(), parentId: parent || null }, () => { setDirty(false); reload(); go(`${locationBase}/${id}`) }) }}>
      <CommandNote command={command} c={c} language={language}/>
      <TextField id="sl-code" label={c.code} value={code} max={40} required onChange={change(v => setCode(v.toUpperCase()))}/><TextField id="sl-name" label={c.name} value={name} required onChange={change(setName)}/>
      <SelectField id="sl-parent" label={c.parent} value={parent} empty={c.none} options={parents.map(l => [l.id, `${l.code} · ${l.name}`])} onChange={change(setParent)}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></form></>
}
function LocationRecord({ data, row, session, go, reload }: { data: StockLocations; row: StockLocation; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [reason, setReason] = useState(''), active = row.status === 'Active', blocked = active ? row.deactivateRefusal : null
  return <><PageTop title={`${row.code} · ${row.name}`} badge={<StateBadge c={c} code={row.status}/>} back={locationBase} c={c} go={go} actions={row.canWrite ? <Button variant="outline" onClick={() => go(`${locationBase}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="sl-details" title={c.details}><Facts rows={[[c.vessel, vesselName(c, row)], [c.parent, locationName(data.items, row.parentId)]]}/></Section>
    {row.canWrite && <Section id="sl-status" title={active ? c.deactivate : c.reactivate}>{blocked && <p id="sl-blocked" role="note">{refusalText(blocked, language)}</p>}
      <TextField id="sl-reason" label={c.reason} value={reason} max={500} multiline onChange={setReason}/><Button variant="outline" disabled={command.busy || blocked !== null} aria-describedby={blocked ? 'sl-blocked' : undefined}
        onClick={() => void command.send('POST', supplyPath(`stock/locations/${row.id}/status`, row.vesselId), { expectedVersion: row.version, status: active ? 'Inactive' : 'Active', reason: textOrNull(reason) }, reload)}>{active ? c.deactivate : c.reactivate}</Button></Section>}</>
}

// ---- Balances and movements --------------------------------------------------------------
type BalanceRow = OperationRow & { row: StockBalance; item: SupplyItem | undefined; location: StockLocation }
const states = ['NO_MOVEMENT', 'NOT_CONFIGURED', 'BELOW_MINIMUM', 'WITHIN_LIMITS', 'ABOVE_MAXIMUM']
const balanceHref = (location: string, item: string) => `${ledgerBase}/${location}?item=${item}`
export function StockLedgerWorkspace() {
  const { language, c } = usePurchasingLanguage(), list = useSupplyList(supplyApi.balances)
  return <EntityWorkspace base={ledgerBase} title={c.t_ledger} testId="stock-ledger" notFound={c.notFound}>{({ route, session, go, setDirty }) => <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{data => {
    if (route.view === 'list') return <BalanceList data={data} go={go} retry={list.retry} loading={list.loading} error={list.error ? failureText(list.error, language) : null}/>
    if (route.view === 'new') return <MovementForm data={data} session={session} go={go} reload={list.retry} setDirty={setDirty}/>
    const location = data.locations.find(l => l.id === route.id), item = data.catalog.find(i => i.id === param('item'))
    return location && item ? <BalanceRecord key={`${location.id}:${item.id}`} data={data} location={location} item={item} session={session} go={go} reload={list.retry}/> : <Missing c={c} loading={list.loading} language={language}/>
  }}</ReadGate>}</EntityWorkspace>
}
function BalanceList({ data, go, retry, loading, error }: { data: StockBalances; go: Go; retry: () => void; loading: boolean; error: string | null }) {
  const { language, c } = usePurchasingLanguage()
  const rows = useMemo<BalanceRow[]>(() => data.items.flatMap(b => { const location = data.locations.find(l => l.id === b.locationId); return location ? [{ id: `${b.locationId}:${b.itemId}`, ...vesselOrShore(c, location.vesselId, location.vesselCode, location.vesselName), row: b, location, item: data.catalog.find(i => i.id === b.itemId) }] : [] }), [data, c])
  const columns = useMemo<GridColumn<BalanceRow>[]>(() => [
    { key: 'item', header: c.item, value: r => itemName(r.item), sortable: true }, { key: 'location', header: c.location, value: r => `${r.location.code} · ${r.location.name}`, sortable: true },
    { key: 'balance', header: c.balance, value: r => r.row.balance === null ? null : Number(r.row.balance), sortable: true, align: 'end', cell: r => <Quantity value={r.row.balance} unit={r.item?.unit ?? null} language={language} c={c}/> },
    { key: 'limits', header: c.stockLimits, value: r => r.row.minimum, align: 'end', cell: r => `${decimalText(r.row.minimum, language) ?? '—'} / ${decimalText(r.row.maximum, language) ?? '—'}` },
    { key: 'state', header: c.status, value: r => r.row.state, cell: r => <StateBadge c={c} code={r.row.state}/>, filter: { kind: 'select', options: states.map(value => ({ value, label: word(c, value) })) } },
  ], [c, language])
  const places = new Set(data.locations.filter(l => l.status === 'Active' && l.canWrite).map(l => l.vesselId ?? ashore)), shore = data.canWriteShore && places.has(ashore)
  const vessels = withShore(c, data.vessels.map(v => ({ ...v, canWrite: v.canWrite && places.has(v.id) })), data.locations.some(l => l.vesselId === null), shore), writes = data.canWriteShore || data.vessels.some(v => v.canWrite)
  return <><PageTop title={c.t_ledger} intro={c.i_ledger} c={c} go={go} actions={<Button variant="outline" onClick={() => go(locationBase)}>{c.t_locations}</Button>}/>
    {data.more && <p role="note">{c.more}</p>}
    <OperationGrid id="stock-ledger" label={c.t_ledger} language={language} rows={rows} vessels={vessels} columns={columns} rowLabel={r => `${itemName(r.item)} ${r.location.code}`} truncated={false}
      onOpen={r => go(balanceHref(r.row.locationId, r.row.itemId))} onNew={writes ? v => go(`${ledgerBase}/new?vessel=${v}`) : null} loading={loading} error={error} onRetry={retry}/></>
}
const kinds = ['STOCKTAKE', 'ISSUE', 'TRANSFER', 'ADJUSTMENT'] as const
function MovementForm({ data, session, go, reload, setDirty }: { data: StockBalances; session: Session | null; go: Go; reload: () => void; setDirty: (dirty: boolean) => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => crypto.randomUUID()), [start] = useState(() => ({ location: param('location') ?? '', item: param('item') ?? '', vessel: param('vessel') }))
  const named = data.locations.find(l => l.id === start.location), vessel = named ? named.vesselId : routeVessel(start.vessel), places = data.locations.filter(l => l.vesselId === vessel && l.canWrite && l.status === 'Active')
  const [kind, setKind] = useState<string>(kinds[0]), [location, setLocation] = useState(start.location || (places.length === 1 ? places[0].id : '')), [item, setItem] = useState(start.item), [quantity, setQuantity] = useState('')
  const [to, setTo] = useState(''), [reason, setReason] = useState(''), [order, setOrder] = useState(''), [at, setAt] = useState(() => new Date(Math.floor(Date.now() / 60000) * 60000).toISOString()), orders = useWorkOrderChoices(kind === 'ISSUE' ? vessel : null)
  if (places.length === 0 || vessel === null && !data.canWriteShore) return <p role="alert">{forbiddenText(language)}</p>
  const part = data.catalog.find(i => i.id === item), held = data.items.find(b => b.locationId === location && b.itemId === item), change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }, back = named && part ? balanceHref(named.id, part.id) : ledgerBase
  const targets = data.locations.filter(l => l.id !== location && l.canWrite && l.status === 'Active')
  return <><PageTop title={c.newMovement} intro={vessel === null ? c.shore : vesselName(c, places[0])} back={ledgerBase} c={c} go={go}/>
    <form className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('POST', supplyPath('stock/movements', vessel), { id, kind, locationId: location, itemId: item, quantity: quantity.trim(), expectedSequence: held?.sequence ?? 0, occurredAt: at,
      toLocationId: kind === 'TRANSFER' ? to || null : null, reason: textOrNull(reason), workOrderId: kind === 'ISSUE' ? order || null : null }, () => { setDirty(false); reload(); go(balanceHref(location, item)) }) }}>
      <CommandNote command={command} c={c} language={language}/>
      <div className="purchasing-form__row"><SelectField id="sm-kind" label={c.movement} value={kind} options={kinds.map(k => [k, word(c, k, 'm_')])} onChange={change(setKind)}/>
        <SelectField id="sm-location" label={c.location} value={location} empty={c.choose} required options={places.map(l => [l.id, `${l.code} · ${l.name}`])} onChange={change(setLocation)}/>
        <SelectField id="sm-item" label={c.item} value={item} empty={c.choose} required options={data.catalog.filter(i => i.active || i.id === item).map(i => [i.id, itemName(i)])} onChange={change(setItem)}/></div>
      {part && location && <p role="status">{c.currentBalance}: <Quantity value={held?.balance} unit={part.unit} language={language} c={c}/></p>}
      <div className="purchasing-form__row"><TextField id="sm-quantity" label={`${kind === 'STOCKTAKE' ? c.counted : kind === 'ADJUSTMENT' ? c.adjustBy : c.quantity}${part ? ` (${part.unit})` : ''}`} value={quantity} max={24} hint={c.decimalHint} decimal required onChange={change(setQuantity)}/>
        {kind === 'TRANSFER' && <SelectField id="sm-to" label={c.toLocation} value={to} empty={c.choose} required options={targets.map(l => [l.id, `${vesselName(c, l)} · ${l.code} · ${l.name}`])} onChange={change(setTo)}/>}
        {kind === 'ISSUE' && orders.length > 0 && <SelectField id="sm-order" label={c.workOrder} value={order} empty={c.none} options={orders} onChange={change(setOrder)}/>}
        <div className="form-field"><label htmlFor="sm-at">{c.date}</label><DateTimeInput id="sm-at" value={at} required onChange={v => { setAt(v); setDirty(true) }}/></div></div>
      <TextField id="sm-reason" label={c.reason} value={reason} max={500} multiline required={kind === 'ADJUSTMENT'} onChange={change(setReason)}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></form></>
}
function BalanceRecord({ data, location, item, session, go, reload }: { data: StockBalances; location: StockLocation; item: SupplyItem; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), b = data.items.find(x => x.locationId === location.id && x.itemId === item.id), [minimum, setMinimum] = useState(b?.minimum ?? ''), [maximum, setMaximum] = useState(b?.maximum ?? '')
  const levels = useSupplyCommand(session), link = useSupplyCommand(session), [spare, setSpare] = useState('')
  const history = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.movements(location.id, item.id, signal), [location.id, item.id]))
  // Critical spares need their own read right; without it this part is left out.
  const links = useSupplyList(useCallback((signal: AbortSignal) => location.vesselId === null ? Promise.resolve(null) : supplyApi.spareLinks(location.vesselId, signal).catch(() => null), [location.vesselId]))
  const person = usePersonLabels((history.data?.items ?? []).map(m => m.actorId)), linked = links.data?.items.filter(s => s.linkedItemId === item.id) ?? [], open = links.data?.items.filter(s => s.canLink && s.unit.toLowerCase() === item.unit.toLowerCase()) ?? []
  return <><PageTop title={itemName(item)} badge={<StateBadge c={c} code={b?.state ?? 'NO_MOVEMENT'}/>} intro={`${vesselName(c, location)} · ${location.code} · ${location.name}`} back={ledgerBase} c={c} go={go}
    actions={location.canWrite && location.status === 'Active' ? <Button onClick={() => go(`${ledgerBase}/new?location=${location.id}&item=${item.id}`)}>{c.newMovement}</Button> : undefined}/>
    <Section id="sb-details" title={c.details}><Facts rows={[[c.balance, <Quantity key="b" value={b?.balance} unit={item.unit} language={language} c={c}/>], [c.minimum, decimalText(b?.minimum, language)], [c.maximum, decimalText(b?.maximum, language)]]}/></Section>
    {location.canWrite && <form className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void levels.send('PUT', supplyPath(`stock/locations/${location.id}/levels`, location.vesselId), { expectedVersion: b?.levelVersion ?? 0, itemId: item.id, minimum: textOrNull(minimum), maximum: textOrNull(maximum) }, reload) }}>
      <h2>{c.stockLimits}</h2><CommandNote command={levels} c={c} language={language}/>
      <div className="purchasing-form__row"><TextField id="sb-min" label={c.minimum} value={minimum} max={24} hint={c.decimalHint} decimal onChange={setMinimum}/><TextField id="sb-max" label={c.maximum} value={maximum} max={24} decimal onChange={setMaximum}/></div>
      <FormActions c={c} language={language} busy={levels.busy}/></form>}
    {(linked.length > 0 || open.length > 0 && location.canWrite) && <Section id="sb-spares" title={c.linkedSpares}><CommandNote command={link} c={c} language={language}/>
      {linked.length > 0 ? <ul>{linked.map(s => <li key={s.spareId}><bdi>{s.partNumber}</bdi> · {s.name}</li>)}</ul> : <p>{c.none}</p>}
      {open.length > 0 && location.canWrite && <form className="purchasing-form" onSubmit={e => { e.preventDefault(); void link.send('POST', supplyPath(`stock/spare-links/${spare}`, location.vesselId), { itemId: item.id }, () => { setSpare(''); links.retry() }) }}>
        <SelectField id="sb-spare" label={c.linkSpare} hint={c.linkHint} value={spare} empty={c.choose} required options={open.map(s => [s.spareId, `${s.partNumber} · ${s.name}`])} onChange={setSpare}/><FormActions c={c} language={language} busy={link.busy} label={c.linkSpare}/></form>}</Section>}
    <Section id="sb-movements" title={c.movements}><ReadGate data={history.data} error={history.error} onRetry={history.retry} language={language}>{page => page.items.length === 0 ? <p>{c.none}</p> : <>
      {page.more && <p role="note">{c.more}</p>}<Table label={c.movements} head={[c.date, c.movement, c.quantity, c.balance, c.reason, c.person]}>{page.items.map(m => <tr key={m.id}><td><DateTimeText value={m.occurredAt}/></td><td>{word(c, m.kind, 'm_')}</td>
        <td><Quantity value={m.quantity} unit={m.unit} language={language} c={c}/></td><td><Quantity value={m.balanceAfter} unit={m.unit} language={language} c={c}/></td><td>{m.reason ?? '—'}</td><td>{person(m.actorId)}</td></tr>)}</Table></>}</ReadGate></Section></>
}
