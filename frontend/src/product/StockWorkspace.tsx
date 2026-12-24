import { useCallback, useEffect, useMemo, useState } from 'react'
import { type GridColumn, type GridCommand } from '../components/patterns'
import { Button } from '../components/ui/button'
import { DateTimeInput } from '../components/DateTimeInput'
import { DateTimeText } from '../components/DateTimeText'
import type { Session } from './api'
import { EntityWorkspace } from './EntityWorkspace'
import { usePersonLabels } from './person-directory'
import { frame, supplyApi, supplyPath, type Choice, type StockBalance, type StockBalances, type StockLocation, type StockLocations, type SupplyItem } from './purchasing-api'
import { choice, Picker, SupplyGrid, useLinkedChoice, useSupplyPage } from './purchasing-list'
import { ashore, CommandNote, decimalText, editText, Facts, forbiddenText, FormActions, PageTop, Quantity, ReadGate, refusalText, routeVessel, Section, SelectField, StateBadge, Table, TextField, textOrNull, usePurchasingLanguage, useReasonFocus, useSupplyCommand, useSupplyList, vesselOrShore, withShore, word, type PurchasingCopy } from './purchasing-view'
import { CheckedForm } from './checked-form'

// NP-12: stock locations (nested, per vessel or ashore) and the stock that the movements of the ledger add up to. A movement is never changed; a person
// corrects it with another movement. Without a movement the balance is unknown.
const locationBase = '/app/stock-locations', ledgerBase = '/app/stock-ledger'
type Go = (href: string) => void
const param = (name: string) => new URLSearchParams(window.location.search).get(name)
const itemName = (item: SupplyItem) => `${item.code} · ${item.name}`
const vesselName = (c: PurchasingCopy, l: { vesselId: string | null; vesselCode: string | null; vesselName: string | null }) => l.vesselId === null ? c.shore : `${l.vesselCode} · ${l.vesselName}`

// ---- Locations ---------------------------------------------------------------------------
const aroundLocations = (signal: AbortSignal) => supplyApi.locations(frame, signal)
export function StockLocationsWorkspace() {
  const { c } = usePurchasingLanguage()
  return <EntityWorkspace base={locationBase} title={c.t_locations} testId="stock-locations" notFound={c.notFound}>{({ route, session, go, setDirty }) => route.view === 'list' ? <LocationList go={go}/> : route.view === 'new' ? <NewLocation session={session} go={go} setDirty={setDirty}/>
    : <LocationOne key={route.id} id={route.id} edit={route.edit} retire={route.action === 'retire'} session={session} go={go} setDirty={setDirty}/>}</EntityWorkspace>
}
function LocationList({ go }: { go: Go }) {
  const { language, c } = usePurchasingLanguage(), list = useSupplyPage(supplyApi.locations), data = list.data
  const columns = useMemo<GridColumn<StockLocation>[]>(() => [
    { key: 'code', header: c.code, value: r => r.code, sortable: true }, { key: 'name', header: c.name, value: r => r.name, sortable: true }, { key: 'parent', header: c.parent, value: r => r.parent, cell: r => r.parent ?? '—' },
    { key: 'state', header: c.status, value: r => r.status, cell: r => <StateBadge c={c} code={r.status}/>, filter: { kind: 'select', options: [{ value: 'Active', label: c.active }, { value: 'Inactive', label: c.inactive }] } },
  ], [c])
  const vesselOf = useCallback((r: StockLocation) => vesselOrShore(c, r.vesselId, r.vesselCode, r.vesselName), [c]), vessels = useMemo(() => data ? withShore(c, data.vessels, data.showsShore, data.canWriteShore) : [], [c, data])
  const writes = vessels.some(v => v.canWrite), refused = (r: StockLocation | undefined) => r?.canWrite ? null : forbiddenText(language)
  const commands: GridCommand<StockLocation>[] = writes ? [
    { key: 'edit', kind: 'edit', disabledReason: picked => refused(picked[0]), run: picked => go(`${locationBase}/${picked[0].id}/edit`) },
    { key: 'retire', kind: 'retire', label: c.deactivate, selection: 'one', disabledReason: picked => refused(picked[0]) ?? (picked[0].status === 'Inactive' ? c.inactive : picked[0].deactivateRefusal ? refusalText(picked[0].deactivateRefusal, language) : null), run: picked => go(`${locationBase}/${picked[0].id}?action=retire`) },
  ] : []
  return <><PageTop title={c.t_locations} intro={c.i_locations} c={c} go={go}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{() =>
    <SupplyGrid id="stock-locations" label={c.t_locations} source={list} vessels={vessels} vesselOf={vesselOf} columns={columns} rowKey={r => r.id} rowLabel={r => `${r.code} ${r.name}`} onOpen={r => go(`${locationBase}/${r.id}`)} onNew={writes ? v => go(`${locationBase}/new?vessel=${v}`) : null} commands={commands}/>}</ReadGate></>
}
type FormProps = { session: Session | null; go: Go; setDirty: (dirty: boolean) => void }
function NewLocation(props: FormProps) {
  const { language } = usePurchasingLanguage(), list = useSupplyList(aroundLocations), vessel = routeVessel(param('vessel'))
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{(data: StockLocations) => { const ship = data.vessels.find(v => v.id === vessel)
    return (vessel === null ? param('vessel') === ashore && data.canWriteShore : ship?.canWrite) ? <LocationForm row={null} vessel={vessel} intro={ship && `${ship.code} · ${ship.name}`} reload={() => undefined} {...props}/> : <p role="alert">{forbiddenText(language)}</p> }}</ReadGate>
}
function LocationOne({ id, edit, retire, ...props }: FormProps & { id: string; edit: boolean; retire: boolean }) {
  const { language, c } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.location(id, signal), [id]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{row => !edit ? <LocationRecord key={row.version} row={row} retire={retire} session={props.session} go={props.go} reload={one.retry}/>
    : row.canWrite ? <LocationForm key={row.version} row={row} vessel={row.vesselId} intro={vesselName(c, row)} reload={one.retry} {...props}/> : <p role="alert">{forbiddenText(language)}</p>}</ReadGate>
}
function LocationForm({ row, vessel, intro, session, go, reload, setDirty }: FormProps & { row: StockLocation | null; vessel: string | null; intro?: string; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const [code, setCode] = useState(row?.code ?? ''), [name, setName] = useState(row?.name ?? ''), [parent, setParent] = useState<Choice | null>(() => row?.parentId ? choice(row.parentId, '', row.parent ?? '') : null), back = row ? `${locationBase}/${row.id}` : locationBase
  const change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }
  return <><PageTop title={row ? `${row.code} · ${row.name}` : c.t_locations} intro={intro ?? c.shore} back={back} c={c} go={go}/>
    <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void command.send('PUT', supplyPath(`stock/locations/${id}`, vessel), { expectedVersion: row?.version ?? 0, code: code.trim(), name: name.trim(), parentId: parent?.id ?? null }, () => { setDirty(false); reload(); go(`${locationBase}/${id}`) }) }}>
      <CommandNote command={command} c={c} language={language}/>
      <TextField id="sl-code" label={c.code} value={code} max={40} required onChange={change(v => setCode(v.toUpperCase()))}/><TextField id="sl-name" label={c.name} value={name} required onChange={change(setName)}/>
      <Picker id="sl-parent" label={c.parent} kind="locations" params={vessel === null ? 'shore=true' : 'vesselId=' + vessel} value={parent} exclude={[id]} onChange={v => { setParent(v); setDirty(true) }}/>
      <FormActions c={c} language={language} busy={command.busy} onCancel={() => { setDirty(false); go(back) }}/></CheckedForm></>
}
function LocationRecord({ row, retire, session, go, reload }: { row: StockLocation; retire: boolean; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [reason, setReason] = useState(''), active = row.status === 'Active', blocked = active ? row.deactivateRefusal : null
  useReasonFocus('sl-reason', retire && active)
  return <><PageTop title={`${row.code} · ${row.name}`} badge={<StateBadge c={c} code={row.status}/>} back={locationBase} c={c} go={go} actions={row.canWrite ? <Button variant="outline" onClick={() => go(`${locationBase}/${row.id}/edit`)}>{editText(language)}</Button> : undefined}/>
    <CommandNote command={command} c={c} language={language}/>
    <Section id="sl-details" title={c.details}><Facts rows={[[c.vessel, vesselName(c, row)], [c.parent, row.parent ?? '—']]}/></Section>
    {row.canWrite && <Section id="sl-status" title={active ? c.deactivate : c.reactivate}>{blocked && <p id="sl-blocked" role="note">{refusalText(blocked, language)}</p>}
      <TextField id="sl-reason" label={c.reason} value={reason} max={500} multiline onChange={setReason}/><Button variant="outline" disabled={command.busy || blocked !== null} aria-describedby={blocked ? 'sl-blocked' : undefined}
        onClick={() => void command.send('POST', supplyPath(`stock/locations/${row.id}/status`, row.vesselId), { expectedVersion: row.version, status: active ? 'Inactive' : 'Active', reason: textOrNull(reason) }, reload)}>{active ? c.deactivate : c.reactivate}</Button></Section>}</>
}

// ---- Balances and movements --------------------------------------------------------------
const states = ['NO_MOVEMENT', 'NOT_CONFIGURED', 'BELOW_MINIMUM', 'WITHIN_LIMITS', 'ABOVE_MAXIMUM']
const balanceHref = (location: string, item: string) => `${ledgerBase}/${location}?item=${item}`
const aroundBalances = (signal: AbortSignal) => supplyApi.balances(frame, signal)
export function StockLedgerWorkspace() {
  const { c } = usePurchasingLanguage()
  return <EntityWorkspace base={ledgerBase} title={c.t_ledger} testId="stock-ledger" notFound={c.notFound}>{({ route, session, go, setDirty }) => { const item = param('item')
    return route.view === 'list' ? <BalanceList go={go}/> : route.view === 'new' ? <NewMovement session={session} go={go} setDirty={setDirty}/> : item ? <BalanceOne key={`${route.id}:${item}`} location={route.id} item={item} session={session} go={go}/> : <p role="alert">{c.notFound}</p> }}</EntityWorkspace>
}
function BalanceList({ go }: { go: Go }) {
  const { language, c } = usePurchasingLanguage(), list = useSupplyPage(supplyApi.balances), data = list.data
  const columns = useMemo<GridColumn<StockBalance>[]>(() => [
    { key: 'item', header: c.item, value: r => itemName(r.item), sortable: true }, { key: 'location', header: c.location, value: r => `${r.locationCode} · ${r.locationName}`, sortable: true },
    { key: 'balance', header: c.balance, value: r => r.balance, align: 'end', cell: r => <Quantity value={r.balance} unit={r.item.unit} language={language} c={c}/> },
    { key: 'limits', header: c.stockLimits, value: r => `${r.minimum ?? ''} / ${r.maximum ?? ''}`, align: 'end', cell: r => `${decimalText(r.minimum, language) ?? '—'} / ${decimalText(r.maximum, language) ?? '—'}` },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <StateBadge c={c} code={r.state}/>, filter: { kind: 'select', options: states.map(value => ({ value, label: word(c, value) })) } },
  ], [c, language])
  const vesselOf = useCallback((r: StockBalance) => vesselOrShore(c, r.vesselId, r.vesselCode, r.vesselName), [c]), vessels = useMemo(() => data ? withShore(c, data.vessels, data.showsShore, data.canWriteShore) : [], [c, data])
  return <><PageTop title={c.t_ledger} intro={c.i_ledger} c={c} go={go} actions={<Button variant="outline" onClick={() => go(locationBase)}>{c.t_locations}</Button>}/><ReadGate data={data} error={list.error} onRetry={list.retry} language={language}>{() =>
    <SupplyGrid id="stock-ledger" label={c.t_ledger} source={list} vessels={vessels} vesselOf={vesselOf} columns={columns} rowKey={r => `${r.locationId}:${r.itemId}`} rowLabel={r => `${itemName(r.item)} ${r.locationCode}`} onOpen={r => go(balanceHref(r.locationId, r.itemId))} onNew={vessels.some(v => v.canWrite) ? v => go(`${ledgerBase}/new?vessel=${v}`) : null}/>}</ReadGate></>
}
const kinds = ['STOCKTAKE', 'ISSUE', 'TRANSFER', 'ADJUSTMENT'] as const
// The form starts on a vessel (or ashore), or on one item at one location.
function NewMovement(props: FormProps) {
  const { language } = usePurchasingLanguage(), [start] = useState(() => ({ location: param('location'), item: param('item'), vessel: param('vessel') }))
  const one = useSupplyList(useCallback((signal: AbortSignal): Promise<StockBalance | 'none'> => start.location && start.item ? supplyApi.balance(start.location, start.item, signal) : Promise.resolve('none'), [start])), list = useSupplyList(aroundBalances)
  return <ReadGate data={list.data} error={list.error} onRetry={list.retry} language={language}>{(data: StockBalances) => <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{found => {
    const from = found === 'none' ? null : found, vessel = from ? from.vesselId : routeVessel(start.vessel), writes = from ? from.canWrite && from.locationActive : vessel === null ? start.vessel === ashore && data.canWriteShore : data.vessels.some(v => v.id === vessel && v.canWrite)
    const ship = data.vessels.find(v => v.id === vessel)
    return writes ? <MovementForm from={from} vessel={vessel} ship={ship && `${ship.code} · ${ship.name}`} {...props}/> : <p role="alert">{forbiddenText(language)}</p>
  }}</ReadGate>}</ReadGate>
}
function MovementForm({ from, vessel, ship, session, go, setDirty }: FormProps & { from: StockBalance | null; vessel: string | null; ship?: string }) {
  const { language, c } = usePurchasingLanguage(), command = useSupplyCommand(session), [id] = useState(() => crypto.randomUUID()), here = vessel === null ? 'shore=true' : 'vesselId=' + vessel
  const [kind, setKind] = useState<string>(kinds[0]), [location, setLocation] = useState<Choice | null>(() => from && choice(from.locationId, from.locationCode, from.locationName)), [item, setItem] = useState<Choice | null>(() => from && choice(from.itemId, from.item.code, from.item.name, { unit: from.item.unit })), [quantity, setQuantity] = useState('')
  const [to, setTo] = useState<Choice | null>(null), [reason, setReason] = useState(''), [order, setOrder] = useState<Choice | null>(null), [at, setAt] = useState(() => new Date(Math.floor(Date.now() / 60000) * 60000).toISOString())
  useLinkedChoice('work-orders', vessel && param('order'), here, items => { if (items[0]) { setKind('ISSUE'); setOrder(items[0]) } })
  const place = location?.id, part = item?.id, read = useSupplyList(useCallback((signal: AbortSignal) => place && part ? supplyApi.balance(place, part, signal) : Promise.resolve(null), [place, part]))
  // What is held is read for exactly this item and location; until then nothing is said about it and nothing can be saved (Save waits while it is
  // read, like while sending). Without a location or an item, Save names them instead (UXF-10).
  const held = read.data && read.data.locationId === place && read.data.itemId === part ? read.data : null, { retry } = read
  useEffect(() => { if (command.error) retry() }, [command.error, retry])
  const change = (set: (v: string) => void) => (v: string) => { set(v); setDirty(true) }, choose = (set: (v: Choice | null) => void) => (v: Choice | null) => { set(v); setDirty(true) }
  return <><PageTop title={c.newMovement} intro={vessel === null ? c.shore : ship ?? (from ? vesselName(c, from) : undefined)} back={ledgerBase} c={c} go={go}/>
    <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); if (held) void command.send('POST', supplyPath('stock/movements', vessel), { id, kind, locationId: place, itemId: part, quantity: quantity.trim(), expectedSequence: held.sequence, occurredAt: at,
      toLocationId: kind === 'TRANSFER' ? to?.id ?? null : null, reason: textOrNull(reason), workOrderId: kind === 'ISSUE' ? order?.id ?? null : null }, () => { setDirty(false); go(balanceHref(place!, part!)) }) }}>
      <CommandNote command={command} c={c} language={language}/>
      <div className="purchasing-form__row"><SelectField id="sm-kind" label={c.movement} value={kind} options={kinds.map(k => [k, word(c, k, 'm_')])} onChange={change(setKind)}/>
        <Picker id="sm-location" label={c.location} kind="locations" params={here} value={location} required single={!from} onChange={choose(setLocation)}/><Picker id="sm-item" label={c.item} kind="parts" value={item} required onChange={choose(setItem)}/></div>
      {place && part && (held ? <p role="status">{c.currentBalance}: {held.balance === null ? <StateBadge c={c} code="NO_MOVEMENT"/> : <Quantity value={held.balance} unit={held.item.unit} language={language} c={c}/>}</p> : <ReadGate data={null} error={read.error} onRetry={retry} language={language}>{() => null}</ReadGate>)}
      <div className="purchasing-form__row"><TextField id="sm-quantity" label={`${kind === 'STOCKTAKE' ? c.counted : kind === 'ADJUSTMENT' ? c.adjustBy : c.quantity}${item?.unit ? ` (${item.unit})` : ''}`} value={quantity} max={24} hint={c.decimalHint} decimal required onChange={change(setQuantity)}/>
        {kind === 'TRANSFER' && <Picker id="sm-to" label={c.toLocation} kind="locations" value={to} required exclude={place ? [place] : []} onChange={choose(setTo)}/>}
        {kind === 'ISSUE' && vessel !== null && <Picker id="sm-order" label={c.workOrder} kind="work-orders" params={here} value={order} onChange={choose(setOrder)}/>}
        <div className="form-field"><label htmlFor="sm-at">{c.date}</label><DateTimeInput id="sm-at" value={at} required onChange={v => { setAt(v); setDirty(true) }}/></div></div>
      <TextField id="sm-reason" label={c.reason} value={reason} max={500} multiline required={kind === 'ADJUSTMENT'} onChange={change(setReason)}/>
      <FormActions c={c} language={language} busy={command.busy || !!place && !!part && !held} onCancel={() => { setDirty(false); go(from ? balanceHref(from.locationId, from.itemId) : ledgerBase) }}/></CheckedForm></>
}
function BalanceOne({ location, item, session, go }: { location: string; item: string; session: Session | null; go: Go }) {
  const { language } = usePurchasingLanguage(), one = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.balance(location, item, signal), [location, item]))
  return <ReadGate data={one.data} error={one.error} onRetry={one.retry} language={language}>{b => <BalanceRecord key={b.levelVersion} b={b} session={session} go={go} reload={one.retry}/>}</ReadGate>
}
function BalanceRecord({ b, session, go, reload }: { b: StockBalance; session: Session | null; go: Go; reload: () => void }) {
  const { language, c } = usePurchasingLanguage(), [minimum, setMinimum] = useState(b.minimum ?? ''), [maximum, setMaximum] = useState(b.maximum ?? ''), levels = useSupplyCommand(session), link = useSupplyCommand(session), [spare, setSpare] = useState<Choice | null>(null), [page, setPage] = useState(1), { vesselId, locationId, itemId } = b
  const history = useSupplyList(useCallback((signal: AbortSignal) => supplyApi.movements(locationId, itemId, page, signal), [locationId, itemId, page]))
  // Critical spares need their own read right; without it this part is left out.
  const links = useSupplyList(useCallback((signal: AbortSignal) => vesselId === null ? Promise.resolve(null) : supplyApi.spareLinks(vesselId, itemId, signal).catch(() => null), [vesselId, itemId]))
  const person = usePersonLabels((history.data?.items ?? []).map(m => m.actorId)), linked = links.data?.items ?? []
  return <><PageTop title={itemName(b.item)} badge={<StateBadge c={c} code={b.state}/>} intro={`${vesselName(c, b)} · ${b.locationCode} · ${b.locationName}`} back={ledgerBase} c={c} go={go}
    actions={b.canWrite && b.locationActive ? <Button onClick={() => go(`${ledgerBase}/new?location=${locationId}&item=${itemId}`)}>{c.newMovement}</Button> : undefined}/>
    <Section id="sb-details" title={c.details}><Facts rows={[[c.balance, <Quantity key="b" value={b.balance} unit={b.item.unit} language={language} c={c}/>], [c.minimum, decimalText(b.minimum, language)], [c.maximum, decimalText(b.maximum, language)]]}/></Section>
    {b.canWrite && <CheckedForm language={language} className="vessel-registry__section purchasing-form" onSubmit={e => { e.preventDefault(); void levels.send('PUT', supplyPath(`stock/locations/${locationId}/levels`, vesselId), { expectedVersion: b.levelVersion, itemId, minimum: textOrNull(minimum), maximum: textOrNull(maximum) }, reload) }}>
      <h2>{c.stockLimits}</h2><CommandNote command={levels} c={c} language={language}/>
      <div className="purchasing-form__row"><TextField id="sb-min" label={c.minimum} value={minimum} max={24} hint={c.decimalHint} decimal onChange={setMinimum}/><TextField id="sb-max" label={c.maximum} value={maximum} max={24} decimal onChange={setMaximum}/></div>
      <FormActions c={c} language={language} busy={levels.busy}/></CheckedForm>}
    {links.data && (linked.length > 0 || b.canWrite) && <Section id="sb-spares" title={c.linkedSpares}><CommandNote command={link} c={c} language={language}/>
      {linked.length > 0 ? <ul>{linked.map(s => <li key={s.spareId}><bdi>{s.partNumber}</bdi> · {s.name}</li>)}</ul> : <p>{c.none}</p>}
      {b.canWrite && <CheckedForm language={language} className="purchasing-form" onSubmit={e => { e.preventDefault(); if (spare) void link.send('POST', supplyPath(`stock/spare-links/${spare.id}`, vesselId), { itemId }, () => { setSpare(null); links.retry() }) }}>
        <Picker id="sb-spare" label={c.linkSpare} hint={c.linkHint} kind="spares" params={`vesselId=${vesselId}&itemId=${itemId}`} value={spare} required onChange={setSpare}/><FormActions c={c} language={language} busy={link.busy} label={c.linkSpare}/></CheckedForm>}</Section>}
    <Section id="sb-movements" title={c.movements}><ReadGate data={history.data} error={history.error} onRetry={history.retry} language={language}>{data => data.total === 0 ? <p>{c.none}</p> : <>
      <Table label={c.movements} head={[c.date, c.movement, c.quantity, c.balance, c.reason, c.person]}>{data.items.map(m => <tr key={m.id}><td><DateTimeText value={m.occurredAt}/></td><td>{word(c, m.kind, 'm_')}</td>
        <td><Quantity value={m.quantity} unit={m.unit} language={language} c={c}/></td><td><Quantity value={m.balanceAfter} unit={m.unit} language={language} c={c}/></td><td>{m.reason ?? '—'}</td><td>{person(m.actorId)}</td></tr>)}</Table>
      {data.total > data.pageSize && <div className="vessel-registry__actions"><Button size="sm" variant="outline" disabled={page <= 1} onClick={() => setPage(page - 1)}>{c.newer}</Button><Button size="sm" variant="outline" disabled={page * data.pageSize >= data.total} onClick={() => setPage(page + 1)}>{c.older}</Button>
        <span role="status">{c.rangeOf.replace('{{from}}', String((data.page - 1) * data.pageSize + 1)).replace('{{to}}', String((data.page - 1) * data.pageSize + data.items.length)).replace('{{count}}', String(data.total))}</span></div>}</>}</ReadGate></Section></>
}
