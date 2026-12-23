import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { FormErrorSummary, type FormErrorItem } from '../components/a11y/FormErrorSummary'
import { fixFieldsText, RecordFormActions, useFormAttempt, usePatternText } from '../components/patterns'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import * as api from './api'
import { failureKind, useCommandKey } from './EntityWorkspace'
import { identityAttributes, loadIdentityHistory, readIdentityDraft, recordIdentityEntry,
  type IdentityAttribute, type IdentityDraft, type IdentityEntry, type IdentityField, type IdentityHistory } from './vessel-identity-history-api'

// RAD-006 (PO 10.12.2026 L47–L50): IMO-number based vessel identity history on the vessel definition record. Name, flag,
// registered owner, operator, MMSI and call sign changes are recorded as effective-dated, append-only DECLARED entries; a wrong
// entry is corrected by a new entry that supersedes it (both stay listed). Never shown as verified, and no sanctions screening
// result is shown or implied: no authorized source is connected ("screening not configured").
const copy = localizedCopy('VesselIdentityHistory_tsx_copy')
type Copy = typeof copy['tr']
type Load = { state: 'loading' } | { state: 'error'; error: api.ApiError | null } | { state: 'ready'; data: IdentityHistory }

export const attributeLabel = (c: Copy, attribute: IdentityAttribute) => c[`attr${attribute}`]
const fieldText = (c: Copy, code: string) => (c as Record<string, string>)[`err_${code}`] ?? c.invalid
const offline = () => typeof navigator !== 'undefined' && navigator.onLine === false
const failureText = (c: Copy, error: api.ApiError | null) =>
  offline() ? c.offline : ({ conflict: c.loadError, forbidden: c.forbidden, notFound: c.notFound, error: c.loadError })[failureKind(error)]
// QA RAD-006 #4: a failed save is said as a save failure (never "could not load"); offline is said as offline.
const saveFailureText = (c: Copy, error: api.ApiError | null) =>
  offline() || !error ? c.offline : error.code === 'identity_entry_superseded' ? c.alreadyCorrected : error.code === 'identity_entry_mismatch' ? c.mismatch
    : ({ conflict: c.saveFailed, forbidden: c.forbidden, notFound: c.notFound, error: c.saveFailed })[failureKind(error)]
const emptyDraft = (attribute: IdentityAttribute = 'Name'): IdentityDraft => ({ attribute, value: '', effectiveFrom: '', sourceReference: '', note: '', supersedesId: null })
const todayIso = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }

export function VesselIdentityHistorySection({ vesselId, session, onDirty }: { vesselId: string; session: api.Session | null; onDirty: (dirty: boolean) => void }) {
  const [language] = useAppLanguage(), c = copy[language], pt = usePatternText(language)
  const [load, setLoad] = useState<Load>({ state: 'loading' })
  const [draft, setDraft] = useState<IdentityDraft>(() => emptyDraft())
  const [errors, setErrors] = useState<Partial<Record<IdentityField, string>>>({})
  const [busy, setBusy] = useState(false)
  const [note, setNote] = useState<string | null>(null)
  const [failure, setFailure] = useState<string | null>(null)
  const command = useCommandKey()
  const reload = useCallback(() => {
    const controller = new AbortController()
    loadIdentityHistory(vesselId, controller.signal).then(data => setLoad({ state: 'ready', data }))
      .catch(error => { if (!controller.signal.aborted) setLoad({ state: 'error', error: error instanceof api.ApiError ? error : null }) })
    return () => controller.abort()
  }, [vesselId])
  useEffect(() => reload(), [reload])

  const change = (next: Partial<IdentityDraft>) => { setDraft({ ...draft, ...next }); setNote(null); onDirty(true) }
  const correct = (entry: IdentityEntry) => {
    setDraft({ attribute: entry.attribute, value: entry.value, effectiveFrom: entry.effectiveFrom, sourceReference: entry.sourceReference ?? '', note: '', supersedesId: entry.id })
    setErrors({}); setNamed(false); setNote(null); setFailure(null); onDirty(true)
  }
  // UXF-10: Save stays open; pressing it with open fields names them in the error summary (and at the fields) and sends nothing.
  const fieldLabel = (field: IdentityField) => ({ value: c.colValue, effectiveFrom: c.colEffective, sourceReference: c.colSource, note: draft.supersedesId ? c.correctionReason : c.colNote })[field]
  const problems: FormErrorItem[] = Object.entries(readIdentityDraft(draft, todayIso()).errors).filter(([, code]) => !!code)
    .map(([field, code]) => ({ fieldId: `vih-${field}`, label: fieldLabel(field as IdentityField), message: fieldText(c, code as string) }))
  const attempt = useFormAttempt(problems), [named, setNamed] = useState(true)
  const reset = () => { setDraft(emptyDraft(draft.attribute)); setErrors({}); setNamed(false); onDirty(false) }
  const save = async () => {
    const read = readIdentityDraft(draft, todayIso())
    setErrors(read.errors); setNote(null); setFailure(null)
    setNamed(true)
    if (!attempt.pass() || !read.body || !session) return
    setBusy(true)
    try {
      const data = await recordIdentityEntry(vesselId, read.body, session.csrfToken, command.keyFor(JSON.stringify(read.body)), new AbortController().signal)
      command.done(); setLoad({ state: 'ready', data }); setDraft(emptyDraft(draft.attribute)); onDirty(false); setNote(c.saved)
    } catch (error) {
      const problem = error instanceof api.ApiError ? error : null
      const fields = Object.entries(problem?.errors ?? {}).filter(([key]) => ['value', 'effectiveFrom', 'sourceReference', 'note'].includes(key))
      if (problem?.status === 400 && fields.length > 0) setErrors(Object.fromEntries(fields.map(([key, codes]) => [key, codes[0]])))
      else setFailure(problem?.status === 400 ? c.invalid : saveFailureText(c, problem))
      // The list changed under the user (already corrected): show the fresh history so the current entry can be corrected.
      if (problem?.code === 'identity_entry_superseded') reload()
    } finally { setBusy(false) }
  }

  const date = (iso: string) => new Date(iso + 'T00:00:00Z').toLocaleDateString(language, { timeZone: 'UTC' })
  const input = (field: IdentityField, label: string, control: (id: string, describedBy: string | undefined) => ReactNode) => {
    const id = `vih-${field}`, error = errors[field]
    return <div className="form-field"><label htmlFor={id}>{label}</label>{control(id, error ? id + '-error' : undefined)}
      {error && <p id={id + '-error'} role="alert">{fieldText(c, error)}</p>}</div>
  }
  return <section className="vessel-registry__section" aria-labelledby="vih-title" data-requirement="RAD-006">
    <h2 id="vih-title">{c.title}</h2>
    <p className="vessel-registry__hint">{c.intro}</p>
    <p className="vessel-registry__hint" role="note" data-screening="not-configured">{c.screeningNotConfigured}</p>
    {load.state === 'loading' && <p role="status" aria-busy="true">{c.loading}</p>}
    {load.state === 'error' && <div role="alert"><p>{failureText(c, load.error)}</p><Button variant="outline" size="sm" onClick={() => { setLoad({ state: 'loading' }); reload() }}>{c.retry}</Button></div>}
    {load.state === 'ready' && <>
      <p>{c.imo}: {load.data.imoNumber ?? c.imoMissing}</p>
      {load.data.items.length === 0 ? <p>{c.empty}</p> : <>
        <dl className="vessel-registry__facts" aria-label={c.currentTitle}>
          {identityAttributes.map(attribute => {
            const current = load.data.current.find(x => x.attribute === attribute)
            return current ? <div key={attribute}><dt>{attributeLabel(c, attribute)}</dt><dd>{current.value} <small>({c.since.replace('{{date}}', date(current.effectiveFrom))})</small></dd></div> : null
          })}
        </dl>
        <div className="form-table"><table className="entity-grid__table" aria-label={c.listLabel}>
          <thead><tr><th scope="col">{c.colAttribute}</th><th scope="col">{c.colValue}</th><th scope="col">{c.colEffective}</th><th scope="col">{c.colSource}</th>
            <th scope="col">{c.colNote}</th><th scope="col">{c.colState}</th>{load.data.canRecord && <th scope="col"><span className="sr-only">{c.correct}</span></th>}</tr></thead>
          <tbody>{load.data.items.map(entry => <tr key={entry.id} data-current={entry.current || undefined} data-superseded={entry.supersededById ? true : undefined}>
            <td>{attributeLabel(c, entry.attribute)}</td>
            <td>{entry.supersededById ? <s>{entry.value}</s> : entry.value}</td>
            <td>{date(entry.effectiveFrom)}</td>
            <td>{entry.sourceReference ?? '—'}</td>
            <td>{entry.note ?? '—'}</td>
            <td><span data-slot="badge" data-tone={entry.supersededById ? 'neutral' : entry.current ? 'info' : 'neutral'}>
              {entry.supersededById ? c.stateCorrected : entry.current ? c.stateCurrent : c.statePrevious}</span> <small>{c.declared}</small></td>
            {load.data.canRecord && <td>{!entry.supersededById && <Button size="sm" variant="outline" disabled={busy} onClick={() => correct(entry)}
              aria-label={`${c.correct}: ${attributeLabel(c, entry.attribute)} ${entry.value}`}>{c.correct}</Button>}</td>}
          </tr>)}</tbody>
        </table></div>
        {load.data.total > load.data.items.length && <p className="vessel-registry__hint" role="note">{c.more.replace('{{count}}', String(load.data.items.length)).replace('{{total}}', String(load.data.total))}</p>}
      </>}
      {load.data.canRecord && <form className="form-sheet" noValidate aria-labelledby="vih-form" onSubmit={e => { e.preventDefault(); void save() }}>
        <h3 id="vih-form">{draft.supersedesId ? c.correctTitle : c.addTitle}</h3>
        <FormErrorSummary title={fixFieldsText(pt, named ? attempt.shown.length : 0)} errors={named ? attempt.shown : []} attempt={attempt.attempt}/>
        {draft.supersedesId && <p className="vessel-registry__hint">{c.correctHint}</p>}
        <div className="form-grid">
          <div className="form-field"><label htmlFor="vih-attribute">{c.colAttribute}</label>
            <select id="vih-attribute" value={draft.attribute} disabled={!!draft.supersedesId} onChange={e => change({ attribute: e.target.value as IdentityAttribute })}>
              {identityAttributes.map(a => <option key={a} value={a}>{attributeLabel(c, a)}</option>)}
            </select></div>
          {input('value', c.colValue, (id, d) => <input id={id} value={draft.value} maxLength={200} autoComplete="off" aria-invalid={d ? true : undefined} aria-describedby={d}
            onChange={e => { change({ value: e.target.value }); setErrors({ ...errors, value: undefined }) }}/>)}
          {input('effectiveFrom', c.colEffective, (id, d) => <input id={id} type="date" value={draft.effectiveFrom} min="1850-01-01" max={todayIso()} aria-invalid={d ? true : undefined}
            aria-describedby={d} onChange={e => { change({ effectiveFrom: e.target.value }); setErrors({ ...errors, effectiveFrom: undefined }) }}/>)}
          {input('sourceReference', c.colSource, (id, d) => <input id={id} value={draft.sourceReference} maxLength={300} autoComplete="off" aria-invalid={d ? true : undefined}
            aria-describedby={d} onChange={e => change({ sourceReference: e.target.value })}/>)}
          {input('note', draft.supersedesId ? c.correctionReason : c.colNote, (id, d) => <textarea id={id} value={draft.note} maxLength={1000} aria-invalid={d ? true : undefined}
            aria-describedby={d} onChange={e => { change({ note: e.target.value }); setErrors({ ...errors, note: undefined }) }}/>)}
        </div>
        {!session && <p className="vessel-registry__hint" role="note">{c.sessionRequired}</p>}
        <RecordFormActions label={draft.supersedesId ? c.correctTitle : c.addTitle}
          start={(draft.supersedesId || draft.value) ? <Button type="button" variant="outline" disabled={busy} onClick={reset}>{c.cancel}</Button> : null}
          submit={<Button type="submit" disabled={busy || !session}>{draft.supersedesId ? c.saveCorrection : c.save}</Button>}/>
      </form>}
    </>}
    {note && <p role="status">{note}</p>}
    {failure && <p role="alert">{failure}</p>}
  </section>
}
