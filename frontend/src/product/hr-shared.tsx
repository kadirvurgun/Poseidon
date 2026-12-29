import { createContext, useCallback, useContext, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { localizedCopy } from '../i18n/messages'
import type { Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ApiError, session as readSession, type Session } from './api'
import { EnterpriseActions, EnterpriseField } from './EnterprisePatterns'
import { FormActionBar, patternText, RecordFacts, RecordForm, RecordFormActions, RecordFormSection, type FieldSize } from '../components/patterns'
import { releaseLeaveGuards } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { zoneLabel, formatInstant } from '../lib/datetime'
import { isoToZoned, sendHr, sourceKinds, validZone, zonedToIso, type FieldRevision, type HrCommand, type HrWorkspace, type PersonLabel, type StateChange } from './hr-api'
import './hr.css'
import { problemText, businessProblemMessage, isVersionConflict } from './request-problem'
import { PersonRef } from './person-directory'
import { formWanted, showForm } from './form-target'
import { BilingualTextField } from './BilingualTextField'

// SCREENS-HR: parts shared by /app/people-workspace and /app/crew-assignments.
export const hrCopy = localizedCopy('Hr_tsx_copy')
export type HrCopy = (typeof hrCopy)[AppLocale]
export const word = (t: HrCopy, key: string) => (t as Record<string, string>)[key] ?? key
export const value = (t: HrCopy, v: string) => word(t, 'v_' + v)

export const companyName = (ws: HrWorkspace, id: string) => { const c = ws.legalEntities.find(x => x.id === id); return c ? `${c.code} · ${c.name}` : id.slice(0, 8) }
export const companyZone = (ws: HrWorkspace, id: string) => ws.legalEntities.find(x => x.id === id)?.hrTimeZone ?? 'UTC'
export const vesselName = (ws: HrWorkspace, t: HrCopy, id: string | null) => { if (!id) return t.none; const v = ws.vessels.find(x => x.id === id); return v ? `${v.code} · ${v.name}` : id.slice(0, 8) }
export const positionName = (ws: HrWorkspace, t: HrCopy, id: string | null) => {
  if (!id) return t.notRecorded
  const p = ws.positions.find(x => x.id === id)
  return p ? [p.code, p.rank].filter(Boolean).join(' · ') : id.slice(0, 8)
}

// Data belongs to exactly one key (view, record and refresh count): a late answer of an older key is never shown.
/** `key` null: nothing is read yet. */
export function useHrData<T>(key: string | null, load: (signal: AbortSignal) => Promise<T>) {
  const [state, setState] = useState<{ key: string; data: T | null; error: ApiError | null }>({ key: '', data: null, error: null })
  const latest = useRef(load)
  useEffect(() => { latest.current = load })
  useEffect(() => {
    if (key === null) return
    const c = new AbortController()
    latest.current(c.signal).then(data => { if (!c.signal.aborted) setState({ key, data, error: null }) })
      .catch(e => { if (!c.signal.aborted) setState({ key, data: null, error: e instanceof ApiError ? e : new ApiError(0, 'network') }) })
    return () => c.abort()
  }, [key])
  if (key === null) return { data: null, error: null, loading: false }
  return state.key === key ? { data: state.data, error: state.error, loading: false } : { data: null, error: null, loading: true }
}

type NoticeKind = '' | 'done' | 'conflict' | 'business' | 'refused' | 'denied' | 'failed' | 'uncertain'
export function useHrCommand(user: Session | null, offline: boolean, onDone: (id: string, to?: (id: string) => string) => void, post = sendHr) {
  const [busy, setBusy] = useState(false), [notice, setNotice] = useState<NoticeKind>(''), [code, setCode] = useState('')
  const [errors, setErrors] = useState<Record<string, string[]>>({})
  const [retained, setRetained] = useState<{ command: HrCommand; to?: (id: string) => string } | null>(null)
  const lock = useRef(false), mounted = useRef(true), uncertain = useRef<HrCommand | null>(null)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  const run = useCallback(async (command: HrCommand, to?: (id: string) => string) => {
    if (lock.current || offline || !navigator.onLine) return
    const replay = uncertain.current === command
    lock.current = true; setBusy(true); setNotice(''); setCode(''); setErrors({}); setRetained({ command, to })
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000)
    let sent = false
    try {
      const s = await readSession(c.signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      sent = true
      const done = await post(command, s.csrfToken, c.signal)
      if (!mounted.current) return
      uncertain.current = null; setRetained(null); setNotice('done')
      if (to) releaseLeaveGuards() // The screen moves on to the saved record: nothing typed is lost.
      onDone(done.id, to)
    } catch (e) {
      if (!mounted.current) return
      // A refusal is definite. A 429 or a failure before sending on the retry of an uncertain command settles nothing:
      // the same command and its idempotency key stay retained.
      const definite = e instanceof ApiError && [400, 401, 403, 404, 409, 422, 429].includes(e.status) && sent && !(replay && e.status === 429) || !sent && !replay
      uncertain.current = definite ? null : command
      if (definite) setRetained(null)
      setCode(e instanceof ApiError ? e.code : ''); setErrors(e instanceof ApiError ? e.errors : {})
      setNotice(!definite ? 'uncertain' : !(e instanceof ApiError) ? 'failed' : e.status === 409 && isVersionConflict(e.status, e.code) ? 'conflict' : e.status === 409 ? 'business'
        : [400, 422, 429].includes(e.status) ? 'refused' : [401, 403, 404].includes(e.status) ? 'denied' : 'failed')
    } finally { clearTimeout(timeout); lock.current = false; if (mounted.current) setBusy(false) }
  }, [offline, user, onDone, post])
  return { run, busy, notice, code, errors, retained, clear: useCallback(() => { uncertain.current = null; setRetained(null); setNotice(''); setCode(''); setErrors({}) }, []) }
}
export type HrCmd = ReturnType<typeof useHrCommand>
export type Run = HrCmd['run']

/** `focus`: a refused or uncertain save takes the focus, for a page whose Save button stands far below this notice. */
export function HrNotice({ t, cmd, offline, reload, focus = false }: { t: HrCopy; cmd: HrCmd; offline: boolean; reload: () => void; focus?: boolean }) {
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => { if (focus && cmd.notice && cmd.notice !== 'done' && !cmd.busy) box.current?.focus() }, [focus, cmd.notice, cmd.busy])
  if (!cmd.notice) return null
  const reason = (t as Record<string, string>)['code_' + cmd.code], fields = Object.keys(cmd.errors)
  return <div ref={box} tabIndex={focus ? -1 : undefined} role={cmd.notice === 'done' ? 'status' : 'alert'} data-notice={cmd.notice} data-code={cmd.code || undefined}>
    {/* UAT4: a business 409 is its own sentence (the screen's reason, else the shared one), never "refresh". */}
    <p>{cmd.notice === 'business' ? reason ?? businessProblemMessage(cmd.code) : <>{word(t, 'notice_' + cmd.notice)}{reason && cmd.notice !== 'done' && <> {reason}</>}</>}</p>
    {fields.length > 0 && <ul aria-label={t.checkFields}>{fields.map(f => <li key={f} data-field={f}>{word(t, 'f_' + f)}</li>)}</ul>}
    {cmd.errors.lines?.length > 0 && <ul aria-label={t.wrongLines} data-state="wrong-lines">{cmd.errors.lines.map(x => <li key={x}>{t.line} {x.slice(0, x.indexOf(':'))}: {word(t, 'line_' + x.slice(x.indexOf(':') + 1))}</li>)}</ul>}
    {cmd.notice === 'uncertain' && cmd.retained && <Button type="button" disabled={cmd.busy || offline} onClick={() => void cmd.run(cmd.retained!.command, cmd.retained!.to)}>{t.retry}</Button>}
    {cmd.notice === 'conflict' && <Button type="button" variant="outline" onClick={reload}>{t.refresh}</Button>}
  </div>
}

export function HrState({ t, loading, error, retry }: { t: HrCopy; loading: boolean; error: ApiError | null; retry: () => void }) {
  if (loading) return <p role="status">{t.loading}</p>
  if (!error) return null
  return <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
    {/* A 502 is an answer the page cannot read: retrying gives the same answer, so it says so instead of a plain "could not load". */}
    <p data-error-kind={error.status === 502 ? 'contract' : undefined}>{error.status === 403 ? t.forbidden : error.status === 404 ? t.notFound : error.status === 0 ? t.offline : error.status === 502 ? t.contractError : problemText(error, t.error)}</p>
    {error.status !== 403 && <Button type="button" variant="outline" onClick={retry}>{t.retry}</Button>}
  </div>
}

// Draft, planned and pending values are warnings and nothing here is ever a "ready" colour.
export function StateBadge({ t, state }: { t: HrCopy; state: string }) {
  return <Badge tone={['Active', 'Approved', 'Verified', 'Recorded', 'Accepted', 'Valid', 'Completed', 'InProgress'].includes(state) ? 'info'
    : ['Draft', 'Planned', 'Suspect', 'PendingReconciliation', 'Unknown', 'Unverified'].includes(state) ? 'warning' : 'neutral'} data-status={state}>{value(t, state)}</Badge>
}
export function PersonName({ t, person }: { t: HrCopy; person: PersonLabel | null }) {
  if (person?.displayName) return <bdi>{person.displayName}</bdi>
  return <span data-name-state={person?.nameState ?? 'Restricted'}>{value(t, 'Name' + (person?.nameState ?? 'Restricted'))}</span>
}
export const showTime = (language: string, iso: string | null, zone: string | null, t: HrCopy) => iso === null ? t.notRecorded
  // QA-037: the one date format of the interface; the zone label follows it.
  : formatInstant(new Date(iso), { locale: language, timeZone: zone && validZone(zone) ? zone : 'UTC' })

/** `page` (DESIGN-06): the facts stand in the column grid of the page form, so that view and edit line up. */
export function Facts({ items, page }: { items: [string, ReactNode, FieldSize?, boolean?][]; page?: boolean }) {
  if (page) return <RecordFacts groups={[{ items: items.map(([label, value, size, rowStart]) => ({ key: label, label, value, size, rowStart })) }]}/>
  return <dl className="hr-facts">{items.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
}

// A text/date/zone form. `zone` is the zone the wall-clock fields are written in; an impossible or repeated hour is refused.
export type Field = {
  // Stored instant behind `initial`: an untouched time field is sent back exactly, without losing its seconds.
  iso?: string | null; size?: FieldSize; rowStart?: boolean; name: string; label?: string; kind?: 'text' | 'time' | 'zone' | 'select' | 'date' | 'number' | 'area'; options?: readonly (readonly [string, string])[]; required?: boolean; max?: number; min?: number; initial?: string; hint?: string
  // UXF-08: a definition text with its optional English wording next to it (BilingualTextField with "AI ile çevir"); the English value is sent as `en.name`.
  en?: Readonly<{ name: string; initial?: string; max?: number }> }
const kindSize = (f: Field): FieldSize => f.size ?? (f.kind === 'area' ? 'full' : f.kind === 'time' || f.kind === 'date' || f.kind === 'number' || f.kind === 'zone' ? 'short' : 'medium')
/** UAT QA-023 (29.12.2026): the fields the server refused on the last save (ValidationProblem errors), marked on the form that sent
 *  them; a screen provides its command's errors around its forms. */
export const HrFieldErrors = createContext<Readonly<Record<string, readonly string[]>>>({})
export function HrForm({ t, id, label, submit, fields, zone: fixedZone, disabled, onSubmit, children, after, open, page = false, onCancel, cancellable = false, sections, language = 'tr' }: {
  t: HrCopy; id: string; label: string; submit: string; fields: Field[]; zone?: string; disabled: boolean; children?: ReactNode; after?: ReactNode; open?: boolean
  /** UXF-08: the screen language of a bilingual field (Field.en). */
  language?: AppLocale
  /** DESIGN-06: the form is the page: the shared column layout, the action bar with Cancel and Save, the error summary and the question before unsaved values are left. */
  page?: boolean; onCancel?: () => void
  /** PO6-D: an inline record form (not a step with a reason): the standard bar "Cancel · Save" at the bottom right. Cancel drops what was typed and closes the form. */
  cancellable?: boolean
  /** Titled groups of a page form by field name; fields that no group names follow under the last one. */
  sections?: readonly Readonly<{ title?: string; fields: readonly string[] }>[]
  // Empty optional values arrive as null; time values arrive as UTC instants.
  onSubmit: (values: Record<string, string | null>) => void }) {
  const initialValues = (): Record<string, string> => Object.fromEntries(fields.flatMap(f => [[f.name, f.initial ?? ''], ...(f.en ? [[f.en.name, f.en.initial ?? '']] : [])]))
  const [values, setValues] = useState<Record<string, string>>(initialValues)
  const [invalid, setInvalid] = useState<string[]>([]), [attempt, setAttempt] = useState(0), refused = useContext(HrFieldErrors)
  const refusedHere = (f: Field) => !invalid.includes(f.name) && (refused[f.name]?.length ?? 0) > 0
  const zoneField = fields.find(f => f.kind === 'zone'), zone = fixedZone ?? (zoneField ? values[zoneField.name] : 'UTC')
  const send = (e: FormEvent) => {
    e.preventDefault()
    if (disabled) return
    const out: Record<string, string | null> = {}, bad: string[] = []
    for (const f of fields) {
      const raw = (values[f.name] ?? '').trim()
      if (f.kind === 'time' && raw) { const iso = f.iso && raw === f.initial ? f.iso : zonedToIso(raw, zone); if (iso) out[f.name] = iso; else bad.push(f.name) }
      else if (f.kind === 'zone' && raw && !validZone(raw) || f.required && !raw) bad.push(f.name)
      else out[f.name] = raw || null
      if (f.en) out[f.en.name] = (values[f.en.name] ?? '').trim() || null
    }
    setInvalid(bad); if (bad.length) setAttempt(n => n + 1)
    if (bad.length === 0) onSubmit(out)
  }
  const hasTime = fields.some(f => f.kind === 'time')
  // Opened from a row menu of a list: this form is open and has the focus.
  const [wanted] = useState(() => formWanted(id)), box = useRef<HTMLDetailsElement>(null)
  useEffect(() => { if (wanted) showForm(box.current) }, [wanted])
  // What was typed and not saved: the page form asks before it is left.
  const leaving = useLeaveGuard(page && fields.some(f => (values[f.name] ?? '') !== (f.initial ?? '') || !!f.en && (values[f.en.name] ?? '') !== (f.en.initial ?? '')))
  const badText = (f: Field) => refusedHere(f) ? (t as Record<string, string>).fieldRefused ?? (hrCopy[language] as Record<string, string>).fieldRefused
    : f.kind === 'time' ? t.badTime : f.kind === 'zone' ? t.badZone : t.required
  const control = (f: Field) => { const fid = `${id}-${f.name}`, bad = invalid.includes(f.name) || refusedHere(f), set = (v: string) => setValues(x => ({ ...x, [f.name]: v }))
        if (f.en) { const en = f.en
          return <BilingualTextField key={f.name} label={f.label ?? word(t, 'f_' + f.name)} language={language} disabled={disabled} multiline={f.kind === 'area'} size={f.size ?? (f.kind === 'area' ? 'full' : 'medium')}
            csrf={async () => (await readSession(new AbortController().signal)).csrfToken ?? ''}
            tr={{ id: fid, value: values[f.name] ?? '', onChange: set, maxLength: f.max ?? 200, required: f.required, error: bad ? badText(f) : undefined, describedBy: f.hint ? fid + '-hint' : undefined }}
            en={{ id: `${id}-${en.name}`, value: values[en.name] ?? '', onChange: v => setValues(x => ({ ...x, [en.name]: v })), maxLength: en.max ?? f.max ?? 200 }}
            renderError={(eid, message) => <>{eid === fid + '-error' && f.hint && <small id={fid + '-hint'}>{f.hint}</small>}{message && <small id={eid} data-invalid>{message}</small>}</>}/> }
        const aria = { id: fid, 'aria-invalid': bad, 'aria-describedby': f.hint || bad ? fid + '-hint' : undefined, required: f.required }
        return <EnterpriseField key={f.name} size={kindSize(f)} rowStart={f.rowStart} required={f.required} label={<>{f.label ?? word(t, 'f_' + f.name)}{f.kind === 'time' && <small> ({zone && validZone(zone) ? zoneLabel(zone) : zone || '?'})</small>}</>} htmlFor={fid}>
          {f.kind === 'select' ? <select {...aria} value={values[f.name] ?? ''} onChange={e => set(e.target.value)}><option value="">{f.required ? t.choose : t.none}</option>
            {f.options?.map(([k, text]) => <option key={k} value={k}>{text}</option>)}</select>
            : f.kind === 'area' ? <textarea {...aria} maxLength={f.max ?? 200} value={values[f.name] ?? ''} onChange={e => set(e.target.value)}/>
            : <input {...aria} type={f.kind === 'time' ? 'datetime-local' : f.kind === 'date' ? 'date' : f.kind === 'number' ? 'number' : 'text'}
              min={f.kind === 'number' ? f.min ?? 0 : undefined} max={f.kind === 'number' ? f.max : undefined}
              maxLength={f.kind === 'time' || f.kind === 'date' || f.kind === 'number' ? undefined : f.max ?? 200} autoComplete="off"
              value={values[f.name] ?? ''} onChange={e => set(e.target.value)}/>}
          {(f.hint || bad) && <small id={fid + '-hint'} data-invalid={bad || undefined}>{bad ? badText(f) : f.hint}</small>}
        </EnterpriseField> }
  if (page) {
    const named = sections ?? [{ fields: [] }], listed = new Set(named.flatMap(s => s.fields))
    return <RecordForm columns label={label} errorAttempt={attempt} errors={fields.filter(f => invalid.includes(f.name) || refusedHere(f)).map(f => ({ fieldId: `${id}-${f.name}`, label: f.label ?? word(t, 'f_' + f.name), message: badText(f) }))}>
      <form className="form-sheet" aria-label={label} noValidate onSubmit={send}>
        {children}
        {named.map((s, n) => <RecordFormSection key={n} columns title={s.title}>{fields.filter(f => s.fields.includes(f.name) || n === named.length - 1 && !listed.has(f.name)).map(control)}</RecordFormSection>)}
        {after}
        {hasTime && <p className="form-section__description">{t.zoneHint}</p>}
        <RecordFormActions sticky label={label} start={onCancel && <Button type="button" variant="outline" onClick={onCancel}>{patternText('entity.cancel')}</Button>} submit={<Button type="submit" disabled={disabled}>{submit}</Button>}/>
      </form>{leaving}
    </RecordForm>
  }
  return <details ref={box} className="hr-form" open={open || wanted}><summary>{label}</summary>
    <form className="form-sheet" aria-label={label} noValidate onSubmit={send}>
      {children}
      {fields.length > 0 && <div className="form-grid">{fields.map(control)}</div>}
      {after}
      {hasTime && <p className="form-section__description">{t.zoneHint}</p>}
      {cancellable ? <FormActionBar label={label} saveDisabled={disabled} onCancel={() => { setValues(initialValues()); setInvalid([]); if (box.current) box.current.open = false; onCancel?.() }}/>
        : <EnterpriseActions layout="form" aria-label={label}><Button type="submit" disabled={disabled}>{submit}</Button></EnterpriseActions>}
    </form>
  </details>
}
/** Why New is off on a list: no connection, or an earlier command whose outcome is not known yet. */
export const blockedText = (t: HrCopy, disabled: boolean) => !disabled ? null : navigator.onLine ? t.notice_uncertain : t.offline
export const options = (t: HrCopy, list: readonly string[]): [string, string][] => list.map(x => [x, value(t, x)])
export const reasonField = (t: HrCopy): Field => ({ name: 'reason', required: true, max: 500, hint: t.reasonHint })
export const sourceFields = (t: HrCopy): Field[] => [{ name: 'sourceKind', kind: 'select', required: true, options: options(t, sourceKinds) }, { name: 'sourceRef', hint: t.sourceHint }]
export const wall = (iso: string | null, zone: string | null) => isoToZoned(iso, zone ?? 'UTC')

export function Changes({ t, language, changes }: { t: HrCopy; language: string; changes: StateChange[] | null }) {
  return <section aria-label={t.stateHistory}><h3>{t.stateHistory}</h3>
    {!changes || changes.length === 0 ? <p data-state="empty">{t.noHistory}</p> : <ol className="hr-list">{changes.map((c, i) => <li key={`${c.recordedAt}-${i}`}>
      {value(t, c.fromState)} → {value(t, c.toState)} · {showTime(language, c.recordedAt, null, t)} · {t.by} <PersonRef id={c.actorId}/><br/><bdi>{c.reason}</bdi></li>)}</ol>}
  </section>
}
export function Revisions({ t, language, rows }: { t: HrCopy; language: string; rows: FieldRevision[] }) {
  const camel = (f: string) => 'f_' + f[0].toLowerCase() + f.slice(1)
  return <section aria-label={t.fieldHistory}><h3>{t.fieldHistory}</h3>
    {rows.length === 0 ? <p data-state="empty">{t.noHistory}</p> : <ol className="hr-list">{rows.map(r => <li key={`${r.revision}-${r.field}`}>
      {word(t, camel(r.field))}: <bdi>{r.value === null ? t.notRecorded : (t as Record<string, string>)['v_' + r.value] ?? r.value}</bdi> · {value(t, r.sourceKind)}{r.sourceRef && <> (<bdi>{r.sourceRef}</bdi>)</>}
      {' · '}{showTime(language, r.recordedAt, null, t)} · {t.by} <PersonRef id={r.actorId}/>{r.reason && <><br/><bdi>{r.reason}</bdi></>}</li>)}</ol>}
  </section>
}
