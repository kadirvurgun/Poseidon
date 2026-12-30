import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { EntityGrid, FormField, gridCsv, useGridQueryState, type GridColumn, type GridCommand, type GridQuery } from '../components/patterns'
import type { Locale } from '../i18n'
import * as api from './api'
import { defaultNewVessel, newRecordVessels, operationCopy, operationVesselLabel, type OperationVessel } from './OperationGrid'
import { openNewRecord } from './new-record-vessel'
import { NewRecordStart } from './NewRecordVessel'
import { supplyApi, type Choice, type ChoiceKind, type SupplyStep } from './purchasing-api'
import { ashore, failureText, refusalText, usePurchasingLanguage, word, type PurchasingCopy } from './purchasing-view'

// NP-12: the lists and the choices of purchasing and stock. The server searches, filters, sorts and pages, so every record can be reached; what is not
// shown is counted and said.
type Page<R> = { items: readonly R[]; total: number }
type Loader<D> = (params: string, signal: AbortSignal) => Promise<D>
/** The grid query as the server reads it. The vessel filter can also ask for the records ashore. */
function serverQuery(query: GridQuery): string {
  const params = new URLSearchParams({ page: String(query.page), pageSize: String(query.pageSize) })
  if (query.q.trim()) params.set('q', query.q.trim())
  if (query.sort) { params.set('sort', query.sort); params.set('dir', query.dir) }
  for (const [key, value] of Object.entries(query.filters)) if (value) { if (key !== 'vessel') params.set(key, value); else if (value === ashore) params.set('shore', 'true'); else params.set('vesselId', value) }
  return params.toString()
}
type Source<D> = { load: Loader<D>; query: GridQuery; setQuery: (query: GridQuery) => void; data: D | null; error: unknown; loading: boolean; retry: () => void }
export function useSupplyPage<D extends Page<unknown>>(load: Loader<D>): Source<D> {
  const [query, setQuery] = useGridQueryState(), params = serverQuery(query), [attempt, setAttempt] = useState(0), key = `${attempt}:${params}`, started = useRef(false)
  const [answer, setAnswer] = useState<{ key: string; data: D } | null>(null), [failure, setFailure] = useState<{ key: string; error: unknown } | null>(null)
  useEffect(() => {
    const controller = new AbortController(), timer = setTimeout(() => {
      load(params, controller.signal).then(data => {
        if (controller.signal.aborted) return
        // The last page became shorter: show the page that is the last one now.
        const last = Math.max(1, Math.ceil(data.total / query.pageSize)); if (data.items.length === 0 && query.page > last) { setQuery({ ...query, page: last }); return }
        setAnswer({ key, data }); setFailure(null)
      }).catch(error => { if (!controller.signal.aborted) setFailure({ key, error: error ?? new api.ApiError(0, 'network') }) })
    }, started.current ? 200 : 0)
    started.current = true
    return () => { clearTimeout(timer); controller.abort() }
  }, [load, key]) // eslint-disable-line react-hooks/exhaustive-deps
  const error = failure?.key === key ? failure.error : null, retry = useCallback(() => setAttempt(n => n + 1), [])
  return { load, query, setQuery, data: answer?.data ?? null, error, loading: answer?.key !== key && !error, retry }
}

async function exportAll<R>(name: string, load: Loader<Page<R>>, query: GridQuery, columns: readonly GridColumn<R>[]) {
  const all: R[] = []
  for (let page = 1; ; page++) { const next = await load(serverQuery({ ...query, page, pageSize: 100 }), new AbortController().signal); all.push(...next.items); if (next.items.length === 0 || all.length >= next.total) break }
  const url = URL.createObjectURL(new Blob([gridCsv(all, columns)], { type: 'text/csv;charset=utf-8' })), link = document.createElement('a')
  link.href = url; link.download = name + '.csv'; link.click(); setTimeout(() => URL.revokeObjectURL(url), 0)
}

/** The grid of one server list. With vessels it has a vessel column and filter, and New asks for the vessel first. */
export function SupplyGrid<R>({ id, label, source, columns, rowKey, rowLabel, vessels, vesselOf, onOpen, onNew, commands = [] }: {
  id: string; label: string; source: Source<Page<R>>; columns: readonly GridColumn<R>[]; rowKey: (row: R) => string; rowLabel: (row: R) => string
  vessels?: readonly OperationVessel[]; vesselOf?: (row: R) => { vesselId: string; vesselCode: string; vesselName: string }; onOpen: (row: R) => void; onNew: ((vessel: string) => void) | null; commands?: readonly GridCommand<R>[]
}) {
  const { language, c } = usePurchasingLanguage(), words = operationCopy(language), [choosing, setChoosing] = useState(false), [exportError, setExportError] = useState<unknown>(null), writable = newRecordVessels(vessels ?? [])
  const all = useMemo<GridColumn<R>[]>(() => !vessels || !vesselOf ? [...columns] : [{ key: 'vessel', header: words.vessel, value: r => { const v = vesselOf(r); return `${v.vesselCode} · ${v.vesselName}` }, sortable: true,
    cell: r => { const v = vesselOf(r); return `${v.vesselCode} · ${v.vesselName}${vessels.find(x => x.id === v.vesselId)?.status === 'Retired' ? ` (${words.retired})` : ''}` },
    filter: { kind: 'select', options: vessels.map(v => ({ value: v.id, label: operationVesselLabel(v, language) })) } }, ...columns], [vessels, vesselOf, columns, words, language])
  const own: GridCommand<R>[] = [...(onNew ? [{ key: 'new', kind: 'new' as const, disabledReason: () => vessels && writable.length === 0 ? words.noWritable : null,
    run: () => { const vessel = vessels ? defaultNewVessel(writable) : ''; if (vessel === null) setChoosing(true); else if (vessel) openNewRecord(writable, vessel, onNew); else onNew(vessel) } }] : []), { key: 'view', kind: 'view', run: picked => onOpen(picked[0]) }, ...commands]
  const error = source.error ?? exportError
  return <>
    {/* QA-007 (UAT 30.12.2026): without a vessel to take, the new record form opens with an empty, required vessel field. */}
    {choosing && onNew ? <NewRecordStart language={language} vessels={writable} onCancel={() => setChoosing(false)} onPick={v => { setChoosing(false); openNewRecord(writable, v, onNew) }}/> :
    <EntityGrid id={id} label={label} mode="server" columns={all} rows={source.data?.items ?? []} total={source.data?.total ?? 0} rowKey={rowKey} rowLabel={rowLabel} query={source.query} onQueryChange={source.setQuery} commands={own} selection="single" onOpen={onOpen}
      onExport={query => { setExportError(null); exportAll(id, source.load, query, all).catch(failure => setExportError(failure ?? new api.ApiError(0, 'network'))) }} emptyText={c.none}
      loading={source.loading} error={error ? failureText(error, language) : null} onRetry={() => { setExportError(null); source.retry() }} language={language}/>}
  </>
}
/** Cancel or Withdraw in the toolbar: the server decides for each record, and the reason is written on the record itself. */
export const endCommand = <R,>(c: PurchasingCopy, language: Locale, action: 'CANCEL' | 'WITHDRAW', step: (row: R) => Pick<SupplyStep, 'refusal'> | undefined, state: (row: R) => string, open: (row: R, query: string) => void): GridCommand<R> => ({
  key: 'end', kind: 'retire', label: word(c, action, 'a_'), selection: 'one', run: rows => open(rows[0], '?action=' + action.toLowerCase()),
  disabledReason: rows => { const refusal = step(rows[0])?.refusal; return refusal == null ? null : refusal === 'invalid_state' ? word(c, state(rows[0])) : refusalText(refusal, language) } })

// ---- Choices -----------------------------------------------------------------------------
export const choiceText = (x: Pick<Choice, 'code' | 'name' | 'vesselCode'>) => [x.vesselCode, x.code, x.name].filter(Boolean).join(' · ')
export const choice = (id: string, code: string, name: string, more: Partial<Choice> = {}): Choice => ({ id, code, name, vesselId: null, vesselCode: null, unit: null, quantity: null, itemId: null, supplierId: null, ...more })
const choiceKey = (x: Choice) => `${x.id}:${x.supplierId ?? ''}`
/** Finds the record a link names, once. */
export function useLinkedChoice(kind: ChoiceKind, id: string | null, params: string, found: (items: Choice[]) => void) {
  const take = useRef(found); useEffect(() => { take.current = found })
  useEffect(() => {
    if (!id) return
    const controller = new AbortController()
    supplyApi.choices(kind, [params, 'id=' + id].filter(Boolean).join('&'), controller.signal).then(page => { if (!controller.signal.aborted) take.current(page.items) }).catch(() => { /* The form stays open without a choice; the search says why. */ })
    return () => controller.abort()
  }, [kind, id, params])
}

/**
 * One choice out of any number of records: typing searches on the server, the list says how many more there are. Up and Down move, Enter
 * chooses, Escape closes; clearing the text clears the choice. `single` takes the only record there is.
 */
export function Picker({ id, label, kind, params = '', value, onChange, required, disabled, hint, exclude, single }: {
  id: string; label: string; kind: ChoiceKind; params?: string; value: Choice | null; onChange: (value: Choice | null) => void; required?: boolean; disabled?: boolean; hint?: string; exclude?: readonly string[]; single?: boolean
}) {
  const { language, c } = usePurchasingLanguage(), [text, setText] = useState(''), [open, setOpen] = useState(false), [active, setActive] = useState(0), input = useRef<HTMLInputElement>(null)
  const search = [params, text.trim() && 'q=' + encodeURIComponent(text.trim().slice(0, 100))].filter(Boolean).join('&'), key = `${kind}?${search}`, [answer, setAnswer] = useState<{ key: string; items: Choice[]; total: number; error: unknown } | null>(null)
  useEffect(() => {
    if (!open) return
    const controller = new AbortController(), timer = setTimeout(() => {
      supplyApi.choices(kind, search, controller.signal).then(page => { if (!controller.signal.aborted) { setAnswer({ key, items: page.items, total: page.total, error: null }); setActive(0) } })
        .catch(error => { if (!controller.signal.aborted) setAnswer({ key, items: [], total: 0, error: error ?? new api.ApiError(0, 'network') }) })
    }, text ? 200 : 0)
    return () => { clearTimeout(timer); controller.abort() }
  }, [open, kind, search, key, text])
  const take = useRef(onChange); useEffect(() => { take.current = onChange })
  useEffect(() => {
    if (!single) return
    const controller = new AbortController()
    supplyApi.choices(kind, params, controller.signal).then(page => { if (!controller.signal.aborted && page.total === 1) take.current(page.items[0]) }).catch(() => { /* Nothing is taken over. */ })
    return () => controller.abort()
  }, [single, kind, params])
  // Text that was typed but not chosen is not an answer.
  useEffect(() => { input.current?.setCustomValidity(!value && (required || text.trim()) ? c.choose : '') }, [value, required, text, c])
  const current = answer?.key === key ? answer : null, items = (current?.items ?? []).filter(x => !exclude?.includes(x.id)), at = Math.min(active, items.length - 1), list = `${id}-list`
  useEffect(() => { if (open) document.getElementById(`${list}-${at}`)?.scrollIntoView?.({ block: 'nearest' }) }, [open, list, at])
  const pick = (x: Choice) => { onChange(x); setText(''); setOpen(false) }
  return <FormField id={id} label={label} hint={hint} required={required}><div className="purchasing-picker" onBlur={e => { if (!e.currentTarget.contains(e.relatedTarget)) setOpen(false) }}>
    <input ref={input} id={id} type="text" role="combobox" autoComplete="off" aria-autocomplete="list" aria-expanded={open} aria-controls={list} aria-activedescendant={open && at >= 0 ? `${list}-${at}` : undefined} aria-describedby={[hint && `${id}-hint`, open && `${id}-count`].filter(Boolean).join(' ') || undefined}
      placeholder={c.searchChoice} maxLength={200} disabled={disabled} required={required} value={value ? choiceText(value) : text} onFocus={() => setOpen(true)} onClick={() => setOpen(true)}
      onChange={e => { const typed = e.target.value, inserted = e.nativeEvent instanceof InputEvent && e.nativeEvent.data; setText(value ? inserted || '' : typed); if (value) onChange(null); setOpen(true) }}
      onKeyDown={e => {
        if (e.key === 'Escape' && open) { e.preventDefault(); e.stopPropagation(); setOpen(false) }
        else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); if (!open) setOpen(true); else setActive(Math.min(Math.max(at + (e.key === 'ArrowDown' ? 1 : -1), 0), Math.max(items.length - 1, 0))) }
        else if (e.key === 'Enter' && open && items[at]) { e.preventDefault(); pick(items[at]) }
      }}/>
    {open && <div className="purchasing-picker__panel">
      <ul id={list} role="listbox" aria-label={label}>{items.map((x, i) => <li key={choiceKey(x)} id={`${list}-${i}`} role="option" aria-selected={i === at} onMouseDown={e => e.preventDefault()} onClick={() => pick(x)}>{choiceText(x)}</li>)}</ul>
      <p id={`${id}-count`} role="status">{!current ? c.searching : current.error ? failureText(current.error, language) : current.total === 0 ? c.nothingFound : c.shownOf.replace('{{shown}}', String(current.items.length)).replace('{{count}}', String(current.total))}</p>
    </div>}
  </div></FormField>
}
