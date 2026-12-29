import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { EntityGrid, RecordForm, RecordFormActions, useGridQueryState, usePatternText, type GridColumn, type GridCommand } from '../components/patterns'
import { SystemValue } from '../components/CodeLabel'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { fill } from './AnalyticsShell'
import * as api from './api'
import { rulesHref } from './CompanyRuleParts'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { EntityBackLink, EntityWorkspace, failureKind, useCommandKey, useRecord, useServerList } from './EntityWorkspace'
import { isGuid } from './identifiers'
import { businessProblemMessage, isVersionConflict } from './request-problem'
import { tugLabel } from './tug-labels'
import {
  correctWeather, createWeather, emptyWeather, listWeather, readWeather, settleWithdrawal, weatherBase, weatherDraft, weatherErrors, weatherField, reviewWeather, weatherInputs, weatherKinds, weatherRecordHref, weatherStates, weatherValues, withdrawWeather,
  type WeatherDraft, type WeatherInputs, type WeatherJob, type WeatherPage, type WeatherRow, type WeatherValue,
} from './tug-weather-api'

// NP-02 (60.02 Rev2 §9): weather observations and forecasts that a person writes down from a named source for a towage job. Grid, record, form; a
// correction is a new revision and a withdrawn record keeps its history. The page shows the same check that the preparation page uses. A missing
// value is "Unknown", never zero, and nothing here is green: a record inside the limits is information, not a GO.
const own = localizedCopy('TugWeather_tsx_copy'), shared = localizedCopy('DigitalAssetsWorkspace_tsx_copy'), record = localizedCopy('TugRecord_tsx_copy'), readiness = localizedCopy('TugReadiness_tsx_copy'),
  towage = localizedCopy('Towage_tsx_copy'), ship = localizedCopy('ShipRecords_tsx_copy'), policy = localizedCopy('OfflinePolicySettingsWorkspace_tsx_copy'), assurance = localizedCopy('IndustryAssurance_tsx_copy'), departure = localizedCopy('DepartureReadiness_tsx_copy')
// Words that other screens already have keep one translation.
const copyOf = (language: Locale) => {
  const s = shared[language], r = readiness[language], o = own[language]
  return { ...s, ...o, correct: ship[language].a_CORRECT, withdraw: o.askWithdraw, withdrawn: policy[language].state_withdrawn, DRAFT: ship[language].st_DRAFT, VERIFIED: ship[language].st_VERIFIED, RETURNED: ship[language].st_RETURNED, WITHDRAWN: policy[language].state_withdrawn, verify: ship[language].a_VERIFY, giveBack: ship[language].a_RETURN, forecast: departure[language].mode_FORECAST, observation: assurance[language].observation,
    values: { windKnots: `${record[language].wind} (kn)`, gustKnots: `${o.gust} (kn)`, waveMetres: `${o.wave} (m)`, visibilityMiles: `${towage[language].visibility} (NM)`, currentKnots: `${o.waterCurrent} (kn)` } as Record<WeatherValue, string>,
    eyebrow: r.title, weatherError: r.unavailable, emptyWeather: towage[language].empty, PASS: r.PASS, FAIL: r.FAIL, UNKNOWN: r.UNKNOWN, readinessTitle: r.screenReadiness, state: r.state }
}
type Copy = ReturnType<typeof copyOf>
const actionWord = (c: Copy, action: string) => action === 'CREATE' ? c.recorded : action === 'CORRECT' ? c.correct : action === 'VERIFY' ? c.VERIFIED : action === 'RETURN' ? c.RETURNED : action === 'REQUEST_WITHDRAWAL' ? c.requested : action === 'REFUSE_WITHDRAWAL' ? c.refused : c.withdrawn
const kindWord = (c: Copy, kind: string) => kind === 'FORECAST' ? c.forecast : c.observation
const unknown = (c: Copy) => <Badge tone="warning" data-state="UNKNOWN">{c.unknown}</Badge>
const shown = (c: Copy, value: number | null) => value === null ? unknown(c) : <bdi>{value}</bdi>
// Only a verified record for the present request counts, so every other state stands out.
const stateBadge = (c: Copy, r: WeatherRow) => <><Badge tone={r.state === 'VERIFIED' ? 'neutral' : 'warning'} data-state={r.state}>{c[r.state]}</Badge>{!r.currentRequest && r.state !== 'WITHDRAWN' && <> <Badge tone="warning" data-request="other">{c.otherRequest}</Badge></>}{r.withdrawal && <> <Badge tone="warning" data-withdrawal="requested">{c.requested}</Badge></>}</>
const ageText = (c: Copy, r: WeatherRow) => r.state === 'WITHDRAWN' ? '—' : r.fresh === null ? c.noAge : r.fresh ? c.fresh : c.old
const ageBadge = (c: Copy, r: WeatherRow) => r.state === 'WITHDRAWN' ? '—' : <Badge tone={r.fresh ? 'neutral' : 'warning'} data-fresh={String(r.fresh)}>{ageText(c, r)}</Badge>
const jobText = (language: Locale, j: Pick<WeatherJob, 'vesselName' | 'jobType' | 'operationArea'>) => [j.vesselName, j.jobType ? tugLabel(j.jobType, language) : null, j.operationArea].filter(Boolean).join(' · ')

export function weatherFailureText(c: Copy, error: api.ApiError | null, language: Locale) {
  if (error?.status === 0) return c.offline
  if (error?.code === 'weather_record_invalid') return c.validation
  if (error?.status === 400) return c.validation
  if (error?.status === 409 && !isVersionConflict(error.status, error.code)) return businessProblemMessage(error.code, language)
  return ({ conflict: c.versionConflict, forbidden: c.forbidden, notFound: c.notFound, error: c.weatherError })[failureKind(error)]
}
const asError = (error: unknown) => error instanceof api.ApiError ? error : new api.ApiError(0, 'network')

export function TugWeatherWorkspace() {
  const [language] = useAppLanguage(), c = copyOf(language)
  return <EntityWorkspace base={weatherBase} title={c.title} testId="tug-weather" className="classification-workspace" notFound={c.notFound}>
    {({ route, session, go, setDirty }) => route.view === 'list' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.title} description={<span>{c.intro}</span>}/>
        <WeatherList c={c} language={language} go={go}/>
      </>
      : route.view === 'new' ? <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={c.newRecord}/>
        <EntityBackLink href={weatherBase} label={c.backToList} go={go}/>
        {session && <NewWeather c={c} language={language} csrf={session.csrfToken} go={go} onDirty={setDirty}/>}
      </>
      : <WeatherRecord key={route.id + (route.edit ? ':edit' : '')} id={route.id} edit={route.edit} action={route.action} session={session} c={c} language={language} go={go} onDirty={setDirty}/>}
  </EntityWorkspace>
}

function LimitLine({ c, page, go }: { c: Copy; page: WeatherPage; go: (href: string) => void }) {
  return <p role="note" data-state={page.limitRule === null ? 'not-configured' : 'configured'}>{page.limitRule === null ? <SystemValue value="WeatherLimitSettingMissing"/> : <>{fill(c.limits, { n: page.limitRule, m: page.maximumAgeMinutes ?? '—' })} {fill(c.observationLimits, { m: page.observationAgeMinutes ?? '—', s: page.startWithinMinutes ?? '—' })}</>}{' · '}
    <a href={rulesHref} onClick={e => { e.preventDefault(); go(rulesHref) }}>{c.openRules}</a></p>
}

function WeatherList({ c, language, go }: { c: Copy; language: Locale; go: (href: string) => void }) {
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'validFrom', dir: 'desc' } })
  const load = useCallback((q: typeof query, signal: AbortSignal) => listWeather(q, signal), [])
  const list = useServerList(query, load), page = list.data
  // The choices of a filter must not shrink when that filter is used, so every vessel and job seen on this page stays offered.
  const [seen, setSeen] = useState<Readonly<Record<string, WeatherJob>>>({})
  const jobs = page?.jobs
  const known = useMemo(() => ({ ...seen, ...Object.fromEntries((jobs ?? []).map(j => [j.id, j])) }), [seen, jobs])
  const choose = (next: typeof query) => { setSeen(known); setQuery(next) }
  const columns = useMemo<GridColumn<WeatherRow>[]>(() => {
    const all = Object.values(known), vessels = [...new Map(all.map(j => [j.vesselId, j.vesselName]))].sort((a, b) => a[1].localeCompare(b[1], language))
    const inVessel = all.filter(j => !query.filters.vessel || j.vesselId === query.filters.vessel)
    return [
      { key: 'validFrom', header: c.validFrom, value: r => r.inputs.validFrom, sortable: true, cell: r => <a href={weatherRecordHref(r)} onClick={e => { e.preventDefault(); go(weatherRecordHref(r)) }}><DateTimeText value={r.inputs.validFrom}/></a> },
      { key: 'validTo', header: c.validTo, value: r => r.inputs.validTo, cell: r => <DateTimeText value={r.inputs.validTo}/> },
      { key: 'vessel', header: c.vessel, value: r => r.vesselName, filter: { kind: 'select', options: vessels.map(([value, label]) => ({ value, label })) } },
      { key: 'job', header: c.job, value: r => jobText(language, { ...r, vesselName: '' }) || c.unknown, filter: { kind: 'select', options: inVessel.map(j => ({ value: j.id, label: jobText(language, j) })) } },
      { key: 'kind', header: c.kind, value: r => kindWord(c, r.inputs.kind), filter: { kind: 'select', options: weatherKinds.map(value => ({ value, label: kindWord(c, value) })) } },
      { key: 'source', header: c.source, defaultHidden: false, value: r => r.inputs.source, sortable: true, cell: r => <bdi>{r.inputs.source}</bdi> },
      { key: 'location', header: c.location, value: r => r.inputs.location, sortable: true, cell: r => <bdi>{r.inputs.location}</bdi> },
      { key: 'issuedAt', header: c.issuedAt, value: r => r.inputs.issuedAt, sortable: true, cell: r => <DateTimeText value={r.inputs.issuedAt}/> },
      { key: 'fresh', header: c.age, defaultHidden: false, value: r => ageText(c, r), cell: r => ageBadge(c, r) },
      ...weatherValues.map((key): GridColumn<WeatherRow> => ({ key, header: c.values[key], value: r => r.inputs[key] ?? c.unknown, cell: r => shown(c, r.inputs[key]), align: 'end' })),
      { key: 'state', header: c.state, value: r => c[r.state], cell: r => stateBadge(c, r),
        filter: { kind: 'select', options: weatherStates.map(value => ({ value, label: c[value] })) } },
    ]
  }, [c, go, known, language, query.filters.vessel])
  const refuse = (r: WeatherRow | undefined) => r?.state === 'WITHDRAWN' ? c.withdrawn : r?.withdrawal ? c.pendingHint : r?.canWrite ? null : c.forbidden
  // A second person compares the record with its source; the writer never verifies the own record.
  const refuseReview = (r: WeatherRow | undefined) => !r ? null : r.canReview ? null : r.withdrawal ? c.pendingHint : r.state !== 'DRAFT' ? c[r.state] : r.canWrite ? c.secondPerson : c.forbidden
  const refuseSettle = (r: WeatherRow | undefined) => !r ? null : !r.withdrawal ? c[r.state] : r.withdrawal.canConfirm || r.withdrawal.canRefuse ? null : c.forbidden
  const asked = known[query.filters.job ?? '']
  const commands: GridCommand<WeatherRow>[] = [
    ...(jobs?.some(j => j.canWrite) ? [{ key: 'new', kind: 'new' as const, run: () => go(`${weatherBase}/new${asked ? `?job=${asked.id}` : ''}`) }] : []),
    { key: 'view', kind: 'view', run: rows => go(weatherRecordHref(rows[0])) },
    { key: 'edit', kind: 'edit', label: c.correct, disabledReason: rows => refuse(rows[0]), run: rows => go(weatherRecordHref(rows[0], '/edit')) },
    { key: 'verify', kind: 'custom', label: c.verify, selection: 'one', disabledReason: rows => refuseReview(rows[0]), run: rows => go(weatherRecordHref(rows[0], '', 'review')) },
    { key: 'retire', kind: 'retire', label: c.withdraw, selection: 'one', disabledReason: rows => refuse(rows[0]), run: rows => go(weatherRecordHref(rows[0], '', 'withdraw')) },
    { key: 'settle', kind: 'custom', label: c.confirmWithdraw, selection: 'one', disabledReason: rows => refuseSettle(rows[0]), run: rows => go(weatherRecordHref(rows[0], '', 'settle')) },
  ]
  return <>
    {page && <LimitLine c={c} page={page} go={go}/>}
    <EntityGrid id="tug-weather" label={c.records} mode="server" columns={columns} rows={page?.items ?? []} total={page?.total ?? 0} rowKey={r => r.id} rowLabel={r => `${r.inputs.source} ${r.inputs.location}`}
      query={query} onQueryChange={choose} commands={commands} selection="single" onOpen={r => go(weatherRecordHref(r))} loading={list.loading} exportName="tug-weather"
      error={list.failed ? weatherFailureText(c, list.error, language) : null} onRetry={list.retry} emptyText={c.emptyWeather} language={language}/>
    {page && query.filters.job && <section className="vessel-registry__section" aria-labelledby="tw-check">
      <h2 id="tw-check">{c.check}</h2>
      {page.assessments.length === 0 ? <p>{c.noAssignment}</p> : <ul>{page.assessments.map(a => <li key={a.assignmentId} data-result={a.result}>
        <Badge tone={a.result === 'FAIL' ? 'danger' : a.result === 'PASS' ? 'neutral' : 'warning'}>{c[a.result]}</Badge> <DateTimeText value={a.from}/> – <DateTimeText value={a.to}/>{' · '}
        <a href={`/app/tug-readiness?vessel=${a.tugId}&assignment=${a.assignmentId}`} onClick={e => { e.preventDefault(); go(`/app/tug-readiness?vessel=${a.tugId}&assignment=${a.assignmentId}`) }}>{c.readinessTitle}</a>
        <ul>{a.reasons.map(reason => <li key={reason}><SystemValue value={reason}/></li>)}</ul></li>)}</ul>}
    </section>}
  </>
}

function NewWeather({ c, language, csrf, go, onDirty }: { c: Copy; language: Locale; csrf: string; go: (href: string) => void; onDirty: (dirty: boolean) => void }) {
  const asked = new URLSearchParams(window.location.search).get('job')?.toLowerCase() ?? '', pt = usePatternText(language)
  const [jobs, setJobs] = useState<WeatherJob[] | null>(null), [failure, setFailure] = useState<api.ApiError | null>(null), [attempt, setAttempt] = useState(0), [chosen, setChosen] = useState(isGuid(asked) ? asked : '')
  useEffect(() => {
    const controller = new AbortController()
    listWeather({ q: '', sort: null, dir: 'asc', page: 1, pageSize: 10, filters: {} }, controller.signal).then(p => { if (!controller.signal.aborted) { setJobs(p.jobs.filter(j => j.canWrite)); setFailure(null) } })
      .catch(error => { if (!controller.signal.aborted) setFailure(asError(error)) })
    return () => controller.abort()
  }, [attempt])
  if (failure) return <div role="alert"><p>{weatherFailureText(c, failure, language)}</p><Button type="button" variant="outline" size="sm" onClick={() => setAttempt(n => n + 1)}>{pt('entity.retry')}</Button></div>
  if (!jobs) return <p role="status">{c.loading}</p>
  if (jobs.length === 0) return <p role="status">{c.noJobs}</p>
  const job = jobs.find(j => j.id === chosen)
  return <>
    <div className="classification-form__field"><label htmlFor="tw-job">{c.job}</label>
      <select id="tw-job" value={job?.id ?? ''} onChange={e => setChosen(e.target.value)}><option value="">—</option>{jobs.map(j => <option key={j.id} value={j.id}>{jobText(language, j)}</option>)}</select>
      {job?.requestedStart && <p className="vessel-registry__hint"><DateTimeText value={job.requestedStart}/> – <DateTimeText value={job.requestedEnd}/></p>}</div>
    {job && <WeatherForm c={c} language={language} record={null} onDirty={onDirty} onCancel={() => { onDirty(false); go(weatherBase) }} onSaved={row => { onDirty(false); go(weatherRecordHref(row)) }}
      save={(id, inputs, _reason, key) => createWeather(job.vesselId, { id, jobId: job.id, inputs }, csrf, key, new AbortController().signal)}/>}
  </>
}

type Field = keyof WeatherDraft | 'reason'
function WeatherForm({ c, language, record: row, save, onDirty, onCancel, onSaved }: {
  c: Copy; language: Locale; record: WeatherRow | null; save: (id: string, inputs: WeatherInputs, reason: string, key: string) => Promise<WeatherRow>; onDirty: (dirty: boolean) => void; onCancel: () => void; onSaved: (row: WeatherRow) => void
}) {
  const pt = usePatternText(language), [draft, setDraft] = useState<WeatherDraft>(() => row ? weatherDraft(row.inputs) : emptyWeather), [reason, setReason] = useState('')
  const [errors, setErrors] = useState<Partial<Record<Field, string>>>({}), [busy, setBusy] = useState(false), [failure, setFailure] = useState<string | null>(null), [id] = useState(() => row?.id ?? crypto.randomUUID())
  const command = useCommandKey(), [attempt, setAttempt] = useState(0)
  const set = (field: keyof WeatherDraft, value: string) => { setDraft(d => ({ ...d, [field]: value })); setErrors(e => ({ ...e, [field]: undefined })); onDirty(true) }
  const labelOf = (name: Field) => name === 'reason' ? c.reason : name === 'notes' ? c.colNotes : (weatherValues as readonly string[]).includes(name) ? c.values[name as WeatherValue] : c[name as 'kind' | 'source' | 'issuedAt' | 'validFrom' | 'validTo' | 'location']
  const problems = (Object.entries(errors) as [Field, string | undefined][]).flatMap(([name, message]) => message ? [{ fieldId: 'tw-' + name, label: labelOf(name), message }] : [])
  const words = { required: c.required, invalid: c.invalid, time: c.timeRule }
  const submit = async () => {
    const next: typeof errors = Object.fromEntries(Object.entries(weatherErrors(draft, Date.now())).map(([field, kind]) => [field, words[kind]]))
    if (row && reason.trim().length < 10) next.reason = c.reasonRequired
    setErrors(next)
    // UXF-10: the error summary names the open fields and takes the focus (once per attempt); nothing is sent.
    if (Object.keys(next).length) { setAttempt(n => n + 1); return }
    // A time that the person did not change keeps the recorded seconds.
    const changed = weatherInputs(draft), before = row ? weatherDraft(row.inputs) : null
    const inputs = before && row ? { ...changed, ...Object.fromEntries((['issuedAt', 'validFrom', 'validTo'] as const).filter(k => draft[k] === before[k]).map(k => [k, row.inputs[k]])) } : changed
    setBusy(true); setFailure(null)
    try { const saved = await save(id, inputs, reason.trim(), command.keyFor(JSON.stringify([id, row?.version ?? null, inputs, reason.trim()]))); command.done(); onSaved(saved) }
    catch (error) {
      const known = asError(error)
      if (known.code === 'weather_record_invalid') setErrors(Object.fromEntries(Object.keys(known.errors).filter(k => weatherField[k]).map(k => [weatherField[k], k === 'valid_to' ? c.timeRule : c.invalid])))
      setFailure(weatherFailureText(c, known, language))
    } finally { setBusy(false) }
  }
  const described = (name: Field, hint?: string) => [hint ? `tw-${name}-hint` : '', errors[name] ? `tw-${name}-error` : ''].filter(Boolean).join(' ') || undefined
  const field = (name: Field, label: string, input: ReactNode, hint?: string) => <div className="classification-form__field" key={name}><label htmlFor={`tw-${name}`}>{label}</label>{input}
    {hint && <p id={`tw-${name}-hint`} className="vessel-registry__hint">{hint}</p>}{errors[name] && <p id={`tw-${name}-error`} role="alert">{errors[name]}</p>}</div>
  const input = (name: keyof WeatherDraft, type: 'text' | 'datetime-local' | 'decimal', hint?: string, max = 200) => <input id={`tw-${name}`} type={type === 'decimal' ? 'text' : type} inputMode={type === 'decimal' ? 'decimal' : undefined} value={draft[name]}
    maxLength={type === 'datetime-local' ? undefined : type === 'decimal' ? 6 : max} autoComplete="off" aria-invalid={!!errors[name] || undefined} aria-describedby={described(name, hint)} onChange={e => set(name, e.target.value)}/>
  return <RecordForm label={row ? c.correctTitle : c.newRecord} language={language} errors={problems} errorAttempt={attempt}>
  <form className="vessel-registry__section classification-form" noValidate aria-label={row ? c.correctTitle : c.newRecord} onSubmit={e => { e.preventDefault(); if (!busy) void submit() }}>
    {failure && <p role="alert">{failure}</p>}
    {field('kind', c.kind, <select id="tw-kind" value={draft.kind} aria-invalid={!!errors.kind || undefined} aria-describedby={described('kind')} onChange={e => set('kind', e.target.value)}><option value="">—</option>
      {weatherKinds.map(k => <option key={k} value={k}>{kindWord(c, k)}</option>)}</select>)}
    {field('source', c.source, input('source', 'text', c.sourceHint), c.sourceHint)}
    {field('issuedAt', c.issuedAt, input('issuedAt', 'datetime-local'))}
    {field('validFrom', c.validFrom, input('validFrom', 'datetime-local'))}
    {field('validTo', c.validTo, input('validTo', 'datetime-local'))}
    {field('location', c.location, input('location', 'text'))}
    <p className="vessel-registry__hint">{c.valueHint}</p>
    {weatherValues.map(k => field(k, c.values[k], input(k, 'decimal')))}
    {field('notes', c.colNotes, <textarea id="tw-notes" value={draft.notes} maxLength={2000} aria-invalid={!!errors.notes || undefined} aria-describedby={described('notes')} onChange={e => set('notes', e.target.value)}/>)}
    {row && field('reason', c.reason, <textarea id="tw-reason" value={reason} maxLength={1000} aria-invalid={!!errors.reason || undefined} aria-describedby={described('reason')}
      onChange={e => { setReason(e.target.value); setErrors(x => ({ ...x, reason: undefined })); onDirty(true) }}/>)}
    <RecordFormActions sticky label={row ? c.correctTitle : c.newRecord} language={language} problems={attempt > 0 ? problems : undefined}
      start={<Button type="button" variant="outline" disabled={busy} onClick={onCancel}>{pt('entity.cancel')}</Button>} submit={<Button type="submit" disabled={busy}>{c.save}</Button>}/>
  </form></RecordForm>
}

function Facts({ c, inputs }: { c: Copy; inputs: WeatherInputs }) {
  return <dl className="vessel-registry__facts">
    <div><dt>{c.kind}</dt><dd>{kindWord(c, inputs.kind)}</dd></div><div><dt>{c.source}</dt><dd><bdi>{inputs.source}</bdi></dd></div><div><dt>{c.location}</dt><dd><bdi>{inputs.location}</bdi></dd></div>
    <div><dt>{c.issuedAt}</dt><dd><DateTimeText value={inputs.issuedAt}/></dd></div><div><dt>{c.validFrom}</dt><dd><DateTimeText value={inputs.validFrom}/></dd></div><div><dt>{c.validTo}</dt><dd><DateTimeText value={inputs.validTo}/></dd></div>
    {weatherValues.map(k => <div key={k}><dt>{c.values[k]}</dt><dd>{shown(c, inputs[k])}</dd></div>)}
    <div><dt>{c.colNotes}</dt><dd>{inputs.notes ? <bdi>{inputs.notes}</bdi> : '—'}</dd></div></dl>
}

function WeatherRecord({ id, edit, action, session, c, language, go, onDirty }: { id: string; edit: boolean; action: string | null; session: api.Session | null; c: Copy; language: Locale; go: (href: string) => void; onDirty: (dirty: boolean) => void }) {
  const vessel = new URLSearchParams(window.location.search).get('vessel')?.toLowerCase() ?? '', pt = usePatternText(language)
  const load = useCallback(async (recordId: string, signal: AbortSignal) => { if (!isGuid(vessel)) throw new api.ApiError(404, 'resource_not_found'); return readWeather(vessel, recordId, signal) }, [vessel])
  const { record: state, setRecord, reload } = useRecord(id, load)
  const [reason, setReason] = useState(''), [short, setShort] = useState(false), [busy, setBusy] = useState(false), [failure, setFailure] = useState<string | null>(null), command = useCommandKey()
  const back = <EntityBackLink href={weatherBase} label={c.backToList} go={go}/>
  if (state.state === 'loading') return <>{back}<p role="status">{c.loading}</p></>
  if (state.state === 'error') return <>{back}<div role="alert"><p>{weatherFailureText(c, state.error, language)}</p><Button type="button" variant="outline" size="sm" onClick={reload}>{pt('entity.retry')}</Button></div></>
  const r = state.data, title = `${kindWord(c, r.inputs.kind)} · ${r.inputs.source}`, where = jobText(language, r)
  if (edit) return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={c.correctTitle} description={<span>{where}</span>}/>{back}
    {session && r.canWrite ? <WeatherForm c={c} language={language} record={r} onDirty={onDirty} onCancel={() => { onDirty(false); go(weatherRecordHref(r)) }} onSaved={saved => { onDirty(false); go(weatherRecordHref(saved)) }}
      save={(_id, inputs, why, key) => correctWeather(r.vesselId, r.id, { expectedVersion: r.version, inputs, reason: why }, session.csrfToken, key, new AbortController().signal)}/> : <p role="alert">{r.state === 'WITHDRAWN' ? c.withdrawn : r.withdrawal ? c.pendingHint : c.forbidden}</p>}
  </>
  // Withdraw and the two answers of the second person need a reason; the server checks who may give them.
  const decide = async (what: 'WITHDRAW' | 'VERIFY' | 'RETURN' | 'CONFIRM' | 'REFUSE') => {
    if (reason.trim().length < 10) { setShort(true); document.getElementById('tw-withdraw')?.focus(); return }
    if (!session) return
    const body = { expectedVersion: r.version, reason: reason.trim() }, abort = new AbortController().signal, csrf = session.csrfToken, keyed = command.keyFor(JSON.stringify([what, body]))
    setBusy(true); setFailure(null)
    try { const saved = what === 'WITHDRAW' ? await withdrawWeather(r.vesselId, r.id, body, csrf, keyed, abort) : what === 'CONFIRM' || what === 'REFUSE' ? await settleWithdrawal(r.vesselId, r.id, { ...body, decision: what }, csrf, keyed, abort) : await reviewWeather(r.vesselId, r.id, { ...body, decision: what }, csrf, keyed, abort); command.done(); onDirty(false); setReason(''); setRecord({ state: 'ready', data: saved }); history.replaceState(null, '', weatherRecordHref(saved)) }
    catch (error) { setFailure(weatherFailureText(c, asError(error), language)) } finally { setBusy(false) }
  }
  return <>
    <EnterprisePageHeader eyebrow={c.eyebrow} title={title} description={<span>{stateBadge(c, r)} {where}</span>} actions={<>
      {r.canReview && <Button onClick={() => go(weatherRecordHref(r, '', 'review'))}>{c.verify}</Button>}
      {r.withdrawal && (r.withdrawal.canConfirm || r.withdrawal.canRefuse) && <Button onClick={() => go(weatherRecordHref(r, '', 'settle'))}>{c.confirmWithdraw}</Button>}
      {r.canWrite && <><Button variant="outline" onClick={() => go(weatherRecordHref(r, '/edit'))}>{c.correct}</Button>
      <Button variant="outline" onClick={() => go(weatherRecordHref(r, '', 'withdraw'))}>{c.withdraw}</Button></>}</>}/>
    {back}
    {failure && <p role="alert">{failure}</p>}
    {r.withdrawal && <section className="vessel-registry__section" aria-labelledby="tw-pending"><h2 id="tw-pending">{c.requested}</h2><p role="note">{c.pendingHint}</p><p><DateTimeText value={r.withdrawal.requestedAt}/> · {c.reason}: <bdi>{r.withdrawal.reason}</bdi></p>
      {!r.withdrawal.canConfirm && <p>{c.confirmBlocked}</p>}</section>}
    <section className="vessel-registry__section" aria-labelledby="tw-details"><h2 id="tw-details">{c.detailsTitle}</h2><p>{c.age}: {ageBadge(c, r)}</p>
      <p>{c.boundArea}: {r.boundArea ? <bdi>{r.boundArea}</bdi> : unknown(c)}</p>{r.state === 'DRAFT' && <p role="note" data-state="awaiting">{r.canReview ? c.verifyHint : c.secondPerson}</p>}<Facts c={c} inputs={r.inputs}/></section>
    {(action === 'withdraw' && r.canWrite || action === 'review' && r.canReview || action === 'settle' && r.withdrawal && (r.withdrawal.canConfirm || r.withdrawal.canRefuse)) && <section className="vessel-registry__section" aria-labelledby="tw-withdraw-title"><h2 id="tw-withdraw-title">{action === 'review' ? c.verify : action === 'settle' ? c.confirmWithdraw : c.withdraw}</h2><p>{action === 'review' ? c.verifyHint : action === 'settle' ? c.pendingHint : c.withdrawHint}</p>
      <label htmlFor="tw-withdraw">{c.reason}</label><textarea id="tw-withdraw" value={reason} maxLength={1000} aria-invalid={short || undefined} aria-describedby={short ? 'tw-withdraw-error' : undefined} onChange={e => { setReason(e.target.value); setShort(false); onDirty(e.target.value.trim() !== '') }}/>
      {short && <p id="tw-withdraw-error" role="alert">{c.reasonRequired}</p>}
      <div className="vessel-registry__actions">{action === 'review' ? <><Button disabled={busy} onClick={() => void decide('VERIFY')}>{c.verify}</Button><Button variant="outline" disabled={busy} onClick={() => void decide('RETURN')}>{c.giveBack}</Button></>
        : action === 'settle' ? <><Button variant="destructive" disabled={busy || !r.withdrawal?.canConfirm} aria-describedby={r.withdrawal?.canConfirm ? undefined : 'tw-settle-why'} onClick={() => void decide('CONFIRM')}>{c.confirmWithdraw}</Button><Button variant="outline" disabled={busy} onClick={() => void decide('REFUSE')}>{c.refuseWithdraw}</Button>
          {!r.withdrawal?.canConfirm && <small id="tw-settle-why">{c.confirmBlocked}</small>}</>
        : <Button variant="destructive" disabled={busy} onClick={() => void decide('WITHDRAW')}>{c.withdraw}</Button>}<Button variant="outline" disabled={busy} onClick={() => { onDirty(false); go(weatherRecordHref(r)) }}>{pt('entity.cancel')}</Button></div></section>}
    {r.history && <section className="vessel-registry__section" aria-labelledby="tw-history"><h2 id="tw-history">{c.history}</h2>
      <ol>{r.history.map(h => <li key={h.revision} data-revision={h.revision}><details><summary>{h.revision} · {actionWord(c, h.action)} · <DateTimeText value={h.savedAt}/>{h.reason && <> · <bdi>{h.reason}</bdi></>}</summary><Facts c={c} inputs={h.inputs}/></details></li>)}</ol></section>}
  </>
}
