import { useCallback, useEffect, useId, useMemo, useRef, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { DateTimeText } from '../components/DateTimeText'
import { type GridColumn } from '../components/patterns'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { FormActionBar } from '../components/patterns'
import { StateMessage } from '../components/ui/state-message'
import type { Session } from './api'
import {
  appraisalReasoned, appraisalReasons, appraisalStates, crewAppraisalApi,
  type Answer, type Appraisal, type AppraisalContent, type AppraisalOptions, type AppraisalRow, type AppraisalStep, type NewAppraisal, type Paper,
} from './crew-appraisal-api'
import { Mark, Missing } from './crew-appraisal-view'
import { appraisalCopy, refusals, stateWord, wordsOf, type Words } from './crew-appraisal-words'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { useOffline, usePageRoute } from './follow-up-view'
import { openField, useFormRules } from './form-rules'
import { leaveThen } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { Facts, hrCopy, HrNotice, HrState, PersonName, useHrCommand, useHrData, type HrCopy } from './hr-shared'
import { opener, RecordGrid, savedColumn } from './OperationRecordGrids'
import { NewRecordVesselField } from './NewRecordVessel'
import { RecordHead } from './OperationRecordView'
import { recordHref, recordListHref, recordPageRoute, type RecordMode } from './operation-record-route'
import { PersonRef, usePersonLabels } from './person-directory'
import { Choice, DateInput, StepForm, TextInput } from './record-form'
import { useSession } from './record-session'
import { AboutNote } from '../components/patterns/AboutNote'

// NP-11 B: crew performance appraisals. The list shows who, when and in which state, never a rating. A row opens the appraisal; the server leaves the
// content out for a reader who may only know that it exists. An acknowledgement is always named as "seen", not as agreement.
const base = '/app/crew-appraisals', screen = 'crew-appraisals', inside = /^\/app\/crew-appraisals\/?(?:\?|$)/
const readRoute = (location: { pathname: string; search: string }) => recordPageRoute(screen, location)

export function CrewAppraisalsWorkspace() {
  const [language, setLanguage] = useAppLanguage(), c = appraisalCopy[language], w = wordsOf(language), t = hrCopy[language], offline = useOffline(), user = useSession()
  const [route, move] = usePageRoute(inside, readRoute)
  // UXF-10: a move inside this screen asks first while a form holds unsaved values (the menu and links ask by themselves).
  const go = useCallback((href: string) => leaveThen(() => move(href)), [move])
  useEffect(() => { document.title = `POSEIDON · ${c.title}` }, [c.title])
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} vessel={route.vessel} language={language} onLanguageChange={setLanguage} onNavigate={go} title={c.title} mainId="crew-appraisals-main"/>
    <main id="crew-appraisals-main" tabIndex={-1} className="record-page" data-testid="crew-appraisals">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={c.title} description={c.intro}/>
      <AboutNote><p>{c.boundary}</p></AboutNote>{offline && <p role="status" data-state="OFFLINE">{t.offline}</p>}
      {route.invalid ? <StateMessage kind="not-found" title={t.notFound}/>
        : route.record && route.vessel ? <AppraisalPage key={`${route.vessel}:${route.record}`} language={language} w={w} user={user} offline={offline} vessel={route.vessel} record={route.record} mode={route.mode} go={go}/>
        : <AppraisalList language={language} w={w} vessel={route.vessel} go={go}/>}
    </main>
  </div>
}

function AppraisalList({ language, w, vessel, go }: { language: Locale; w: Words; vessel: string | null; go: (href: string) => void }) {
  const t = hrCopy[language], open = opener(base, go)
  const columns = useMemo<GridColumn<AppraisalRow>[]>(() => {
    const x = wordsOf(language), h = hrCopy[language]
    return [
      { key: 'person', header: h.person, value: r => r.person.displayName ?? '', cell: r => r.own ? <Badge tone="info" data-own="true">{x('own')}</Badge> : <PersonName t={h} person={r.person}/>, sortable: true },
      { key: 'rank', header: h.f_rank, value: r => r.rank ?? '', cell: r => r.rank ?? h.notRecorded, sortable: true },
      { key: 'reason', header: x('reason'), value: r => r.reason, cell: r => x('re_' + r.reason), sortable: true, filter: { kind: 'select', options: appraisalReasons.map(value => ({ value, label: x('re_' + value) })) } },
      { key: 'period', header: x('period'), value: r => r.periodFrom, cell: r => <bdi>{r.periodFrom} – {r.periodTo}</bdi>, sortable: true },
      { key: 'state', header: x('status'), value: r => r.state, cell: r => <Mark w={x} state={r.state}/>, sortable: true, filter: { kind: 'select', options: appraisalStates.map(value => ({ value, label: stateWord(x, value) })) } },
      { key: 'acknowledgement', header: x('acknowledgement'), value: r => r.acknowledgement ?? '', cell: r => r.acknowledgement ? x('ak_' + r.acknowledgement) : h.none, sortable: true }, savedColumn(language)]
  }, [language])
  return <RecordGrid id={screen} label={w('title')} language={language} vessel={vessel} load={crewAppraisalApi.list} columns={columns} open={open} emptyText={t.empty} onVessel={v => go(`${base}?vessel=${v}`)}
    rowLabel={r => `${r.person.displayName ?? r.rank ?? t.person} · ${r.periodTo}`}
    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'withdraw', kind: 'delete', selection: 'one', label: w('a_WITHDRAW'), hidden: r => !r.canWithdraw, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}

type PageProps = { language: Locale; w: Words; user: Session | null; offline: boolean; vessel: string; record: string; mode: RecordMode; go: (href: string) => void }
function AppraisalPage({ language, w, user, offline, vessel, record, mode, go }: PageProps) {
  const t = useMemo(() => refusals(language), [language]), fresh = record === 'new', [reload, setReload] = useState(0), again = () => setReload(n => n + 1)
  const data = useHrData<Appraisal | null>(`${record}:${reload}`, signal => fresh ? Promise.resolve(null) : crewAppraisalApi.read(vessel, record, signal)), item = data.data
  const href = (id: string, next: RecordMode = 'view') => recordHref(base, window.location.search, vessel, id, next), back = recordListHref(base, window.location.search)
  // A saved form opens the record; a step reads the record again.
  const done = useCallback((id: string, to?: (id: string) => string) => { setReload(n => n + 1); if (to) go(to(id)) }, [go, setReload])
  const cmd = useHrCommand(user, offline, done, crewAppraisalApi.send), disabled = offline || cmd.busy
  if (!fresh && (data.loading || data.error || !item)) return <><RecordHead language={language} nav={{ back, go }} title={w('title')}/><HrState t={t} loading={data.loading} error={data.error} retry={again}/></>
  const editing = mode === 'edit' && item?.canSave === true
  return <article aria-label={w('title')}>
    <RecordHead language={language} nav={{ back, go }} title={item ? <PersonName t={t} person={item.person}/> : w('title')} edit={!editing && item?.canSave ? () => go(href(item.id, 'edit')) : null}
      badges={item && <><Mark w={w} state={item.state}/>{item.own && <Badge tone="info" data-own="true">{w('own')}</Badge>}</>}/>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={again}/>
    {!item ? <StartForm language={language} w={w} t={t} vessel={vessel} disabled={disabled} onCancel={() => go(back)} onSave={value => void cmd.run(crewAppraisalApi.create(vessel, value), id => href(id, 'edit'))}/>
      : editing && item.content ? <RatingForm key={item.version} language={language} w={w} t={t} item={item} onCancel={() => go(href(item.id))} content={item.content} disabled={disabled} onSave={value => void cmd.run(crewAppraisalApi.save(item, value), id => href(id))}/>
      : <AppraisalView language={language} w={w} t={t} item={item} disabled={disabled} removing={mode === 'remove'} self={user?.actorId ?? null} run={c => void cmd.run(c)}/>}
  </article>
}

// Who, when, why and with which template: fixed from the start, so that the person is always asked about the same thing.
type FormProps = { language: Locale; w: Words; t: HrCopy; disabled: boolean; onCancel: () => void }
// UXF-10: Cancel lets go of the form without the question; Save sends nothing while a required field is open and names it.
function useFormExit(dirty: boolean, onCancel: () => void) {
  const live = useRef(true), guard = useLeaveGuard(dirty, live)
  return { guard, cancel: () => { live.current = false; onCancel() } }
}
function StartForm({ language, w, t, vessel, disabled, onSave, onCancel }: FormProps & { vessel: string; onSave: (value: NewAppraisal) => void }) {
  const [reload, setReload] = useState(0), read = useHrData<AppraisalOptions>(`options:${vessel}:${reload}`, signal => crewAppraisalApi.options(vessel, signal)), options = read.data
  const [person, setPerson] = useState<string | null>(null), [template, setTemplate] = useState<string | null>(null), [reason, setReason] = useState<string | null>(null)
  const [from, setFrom] = useState<string | null>(null), [to, setTo] = useState<string | null>(null), id = useId()
  const ids = { person: id + '-person', template: id + '-template', reason: id + '-reason', from: id + '-from', to: id + '-to' }
  const check = useFormRules([!person && openField(ids.person, t.person, 'required', language), !template && openField(ids.template, w('template'), 'required', language),
    !reason && openField(ids.reason, w('reason'), 'required', language), !from && openField(ids.from, w('periodFrom'), 'required', language), !to && openField(ids.to, w('periodTo'), 'required', language)], language)
  const exit = useFormExit(!!(person || template || reason || from || to), onCancel)
  if (!options) return <HrState t={t} loading={read.loading} error={read.error} retry={() => setReload(n => n + 1)}/>
  // A person who served more than once is offered once, with every period.
  const people = [...new Set(options.people.map(p => p.person.id))].map(id => options.people.filter(o => o.person.id === id))
  return <form className="entry-form" noValidate aria-label={w('title')} onSubmit={e => { e.preventDefault(); if (check.pass() && person && template && reason && from && to) onSave({ personId: person, templateId: template, reason, periodFrom: from, periodTo: to }) }}>
    {exit.guard}{check.summary}
    {/* QA-007: the vessel is the first field of the new appraisal that New of the grid opened (record=new); this form starts only new ones. */}
    <NewRecordVesselField language={language}/>
    {options.templates.length === 0 && <p role="note" data-state="NO_TEMPLATE">{w('noTemplate')}</p>}{people.length === 0 && <p role="note" data-state="NO_PEOPLE">{w('noPeople')}</p>}{options.truncated && <p role="note" data-state="truncated">{t.truncated}</p>}
    <Choice label={t.person} id={ids.person} {...check.field(ids.person)} value={person} onChange={setPerson} required empty={t.choose} options={people.map(rows => [rows[0].person.id, [rows[0].person.displayName ?? (rows[0].rank ? null : t.person), rows[0].rank, rows.map(r => `${r.from} – ${r.to ?? ''}`).join(', ')].filter(Boolean).join(' · ')])}/>{check.error(ids.person)}
    <Choice label={w('template')} id={ids.template} {...check.field(ids.template)} value={template} onChange={setTemplate} required empty={t.choose} options={options.templates.map(x => [x.id, `${x.title} · ${x.versionNo}${x.allRanks ? '' : ` (${x.ranks.join(', ')})`}`])}/>{check.error(ids.template)}
    <div className="entry-form__columns"><Choice label={w('reason')} id={ids.reason} {...check.field(ids.reason)} value={reason} onChange={setReason} required empty={t.choose} options={appraisalReasons.map(r => [r, w('re_' + r)])}/>
      <DateInput label={w('periodFrom')} id={ids.from} {...check.field(ids.from)} value={from} onChange={setFrom} max={to ?? undefined} required/><DateInput label={w('periodTo')} id={ids.to} {...check.field(ids.to)} value={to} onChange={setTo} min={from ?? undefined} required/></div>
    {check.error(ids.reason)}{check.error(ids.from)}{check.error(ids.to)}
    {/* PO6-D form action standard: Cancel · Save at the bottom right; UXF-10: Cancel leaves without the question, a failed Save names the open fields. */}
    <FormActionBar language={language} label={w('title')} onCancel={exit.cancel} problems={check.shown} saveDisabled={disabled}/>
  </form>
}

function RatingForm({ language, w, t, item, content, disabled, onSave, onCancel }: FormProps & { item: Appraisal; content: AppraisalContent; onSave: (value: AppraisalContent) => void }) {
  const [v, setV] = useState(content), exit = useFormExit(v !== content, onCancel), set = (next: Partial<AppraisalContent>) => setV(old => ({ ...old, ...next })), planned = new Set(item.plans.map(p => p.needId))
  const answer = (question: string, next: Partial<Answer>) => {
    const old = v.answers.find(a => a.question === question) ?? { question, rating: null, remark: null, notRatedReason: null }
    set({ answers: item.template.questions.flatMap(q => q.code === question ? [{ ...old, ...next }] : v.answers.filter(a => a.question === q.code)) })
  }
  return <form className="entry-form" noValidate aria-label={w('title')} onSubmit={e => { e.preventDefault(); onSave(v) }}>{exit.guard}
    {item.template.sections.map(s => <fieldset key={s.code} data-section={s.code} disabled={disabled}><legend>{s.title}</legend>
      {item.template.questions.filter(q => q.section === s.code).map(q => {
        const a = v.answers.find(x => x.question === q.code), rating = a?.rating ?? null
        return <div key={q.code} className="entry-form" role="group" aria-label={q.text ?? q.code} data-question={q.code}><p className="record-text"><strong>{q.text}</strong> <small>{w(q.required ? 'required' : 'optional')}</small></p>
          <div className="entry-form__columns"><Choice label={w('rating')} value={rating === null ? null : String(rating)} empty={w('notRated')} options={item.template.scale.map(x => [String(x.value), `${x.value} · ${x.label}`])}
            onChange={x => answer(q.code, x === null ? { rating: null } : { rating: Number(x), notRatedReason: null })}/>
            {rating === null && <TextInput label={w('notRatedReason')} value={a?.notRatedReason ?? null} onChange={notRatedReason => answer(q.code, { notRatedReason })} max={200}/>}</div>
          <TextInput label={w('remarks')} value={a?.remark ?? null} onChange={remark => answer(q.code, { remark })} area/></div> })}</fieldset>)}
    <fieldset disabled={disabled} data-testid="appraisal-needs"><legend>{w('trainingNeeds')}</legend>
      {v.trainingNeeds.map(n => <div key={n.id} className="entry-form__columns" data-need={n.id}><TextInput label={w('trainingNeed')} value={n.title} onChange={title => set({ trainingNeeds: v.trainingNeeds.map(x => x.id === n.id ? { ...x, title } : x) })} max={200} hint={planned.has(n.id) ? w('planned') : undefined}/>
        <Button type="button" size="sm" variant="outline" disabled={planned.has(n.id)} onClick={() => set({ trainingNeeds: v.trainingNeeds.filter(x => x.id !== n.id) })}>{w('remove')}</Button></div>)}
      <EnterpriseActions aria-label={w('trainingNeeds')}><Button type="button" size="sm" variant="outline" disabled={v.trainingNeeds.length >= 20} onClick={() => set({ trainingNeeds: [...v.trainingNeeds, { id: crypto.randomUUID(), title: null }] })}>{w('add')}</Button></EnterpriseActions></fieldset>
    <TextInput label={w('summary')} value={v.summary} onChange={summary => set({ summary })} area hint={t.reasonHint} disabled={disabled}/>
    {/* PO6-D: Cancel drops the unsaved ratings and opens the appraisal again (UXF-10: without the leave question). */}
    <FormActionBar language={language} label={w('title')} onCancel={exit.cancel} saveDisabled={disabled}/>
  </form>
}

type ViewProps = { language: Locale; w: Words; t: HrCopy; item: Appraisal; disabled: boolean; removing: boolean; self: string | null; run: (command: ReturnType<typeof crewAppraisalApi.step>) => void }
function AppraisalView({ language, w, t, item, disabled, removing, self, run }: ViewProps) {
  const person = (id: string) => <PersonRef id={id} self={self} locale={language}/>, steps = removing ? item.steps.filter(s => s === 'WITHDRAW') : item.steps, ack = item.acknowledgement
  const overall: [string, ReactNode][] = item.overall ? [[w('overall'), <span key="o" data-overall={item.overall.state}>{item.overall.value === null ? w('ov_' + item.overall.state) : item.overall.value.toLocaleString(language)}</span>]] : []
  return <>
    {item.own && item.steps.includes('ACKNOWLEDGE') && <p role="note" data-state="OWN">{w('ownNote')}</p>}
    <Facts items={[[t.f_vesselId, <bdi key="v">{item.vesselCode} · {item.vesselName}</bdi>], [t.f_rank, item.rank ?? t.notRecorded], [w('reason'), w('re_' + item.reason)], [w('period'), <bdi key="p">{item.periodFrom} – {item.periodTo}</bdi>],
      [w('template'), <bdi key="t">{item.template.title} · {item.templateCode} · {item.templateVersion}</bdi>], [w('appraiser'), person(item.appraiserId)], [w('reviewer'), item.reviewerId ? person(item.reviewerId) : t.notRecorded], ...overall]}/>
    <Missing w={w} missing={item.missing}/>
    <section aria-label={w('acknowledgement')} data-testid="appraisal-acknowledgement"><h3>{w('acknowledgement')}</h3><p role="note">{w('ackNote')}</p>
      {ack && <><p data-acknowledgement={ack.kind}><strong>{w('ak_' + ack.kind)}</strong> · {person(ack.recordedBy)} · <DateTimeText value={ack.recordedAt}/></p>
        {ack.byAnother && <p>{w('witness')}: <bdi>{ack.witness}</bdi> · {w('signedOn')}: {ack.signedOn}</p>}{ack.comment && <><h4>{w('comment')}</h4><p className="record-text">{ack.comment}</p></>}</>}
      {item.statements.map(s => <div key={s.at} data-statement={s.afterClosure ? 'AFTER_CLOSURE' : 'OWN'}><p><strong>{w('ownWords')}</strong> · <DateTimeText value={s.at}/>{s.afterClosure && <> <Badge tone="info">{w('afterClosure')}</Badge></>}</p><p className="record-text">{s.comment ?? (item.content ? w('a_ACKNOWLEDGE') : '')}</p></div>)}</section>
    {item.steps.includes('REASSIGN') && <p role="note" data-state="ORPHAN">{w('orphanNote')}</p>}
    {steps.map(s => <AppraisalStepForm key={s + item.version} w={w} t={t} step={s} item={item} disabled={disabled} language={language} self={self} onRun={(reason, comment, paper, next) => run(crewAppraisalApi.step(item, s, reason, comment, paper, next))}/>)}
    {item.content === null ? <p role="note" data-state="CONTENT_HIDDEN">{w('contentHidden')}</p> : <Written w={w} t={t} item={item} content={item.content} disabled={disabled} run={run}/>}
    <details><summary>{w('history')}</summary><ul className="record-list">{item.history.map(h => <li key={h.revision}>{w('a_' + h.action)} · {person(h.actorId)} · <DateTimeText value={h.savedAt}/>
      {h.reason && <p className="record-text">{h.reason}</p>}{h.comment && <p className="record-text">{w('comment')}: {h.comment}</p>}</li>)}</ul></details>
  </>
}
// Every question of the template, also the ones without a rating.
function Written({ w, t, item, content, disabled, run }: Pick<ViewProps, 'w' | 't' | 'item' | 'disabled' | 'run'> & { content: AppraisalContent }) {
  return <>
    {item.template.sections.map(s => <section key={s.code} aria-label={s.title ?? s.code}><h3>{s.title}</h3><ul className="record-list">{item.template.questions.filter(q => q.section === s.code).map(q => {
      const a = content.answers.find(x => x.question === q.code), rated = item.template.scale.find(x => x.value === a?.rating)
      return <li key={q.code} data-question={q.code}><p className="record-text">{q.text}</p>{rated ? <strong data-rating={rated.value}>{rated.value} · {rated.label}</strong> : <Badge tone="unknown" data-status="NOT_RATED">{w('notRated')}</Badge>}
        {a?.notRatedReason && <p>{w('notRatedReason')}: {a.notRatedReason}</p>}{a?.remark && <p className="record-text">{a.remark}</p>}</li> })}</ul></section>)}
    <section aria-label={w('summary')}><h3>{w('summary')}</h3><p className="record-text">{content.summary ?? t.notRecorded}</p></section>
    <section aria-label={w('trainingNeeds')}><h3>{w('trainingNeeds')}</h3>{content.trainingNeeds.length === 0 ? <p>{t.none}</p> : <ul className="record-list">{content.trainingNeeds.map(n => <li key={n.id} data-need={n.id}><p className="record-text">{n.title ?? t.notRecorded}</p>
      {item.plans.some(p => p.needId === n.id) ? <Badge tone="info" data-status="PLANNED">{w('planned')}</Badge>
        : item.canPlan && n.title && <EnterpriseActions className="entry-form" aria-label={n.title}><Button type="button" size="sm" variant="outline" disabled={disabled} onClick={() => run(crewAppraisalApi.plan(item, n.id))}>{w('planTraining')}</Button></EnterpriseActions>}</li>)}</ul>}</section>
  </>
}

// The paper carries the local date, which can be one day before the UTC date of the showing.
const dayBefore = (day: string) => new Date(Date.parse(day) - 86400000).toISOString().slice(0, 10)
function AppraisalStepForm({ language, self, w, t, step, item, disabled, onRun }: Pick<ViewProps, 'language' | 'self' | 'w' | 't' | 'item' | 'disabled'> & { step: AppraisalStep; onRun: (reason: string | null, comment: string | null, paper: Paper | null, next: string | null) => void }) {
  const [comment, setComment] = useState<string | null>(null), [outcome, setOutcome] = useState<string | null>(null), [witness, setWitness] = useState<string | null>(null), [signedOn, setSignedOn] = useState<string | null>(null)
  const [present, setPresent] = useState<string | null>(null), [next, setNext] = useState<string | null>(null), label = usePersonLabels(step === 'REASSIGN' ? item.appraisers : [], { self, locale: language })
  // A person with an account can answer alone: then the paper needs a reason and a named witness.
  const paper = step === 'RECORD_PAPER', account = paper && item.paper?.hasAccount === true, spoken = item.acknowledgement?.kind === 'SELF' || item.statements.length > 0
  const note = ({ SHARE: 'shareHint', RECORD_PAPER: account ? 'paperAccountHint' : 'paperHint', ACKNOWLEDGE: 'ackNote', ADDENDUM: 'addendumHint' } as Record<string, string>)[step]
  return <StepForm name={step} label={w('a_' + step)} note={note && w(note)} reason={appraisalReasoned.includes(step) || account ? t.f_reason : null} reasonHint={t.reasonHint} disabled={disabled}
    blocked={step === 'SHARE' && item.missing.length > 0 || paper && (!outcome || !witness?.trim() || !signedOn || account && !present) || step === 'REASSIGN' && !next || step === 'ADDENDUM' && spoken && !comment?.trim()}
    onRun={reason => onRun(reason, comment?.trim() || null, paper ? { outcome, witness: witness?.trim() ?? null, signedOn, witnessPersonId: account ? present : null } : null, next)}>
    {step === 'REASSIGN' && <Choice label={w('newAppraiser')} value={next} onChange={setNext} required empty={t.choose} options={item.appraisers.map(id => [id, label(id)])}/>}
    {paper && <><Choice label={w('paperOutcome')} value={outcome} onChange={setOutcome} required empty={t.choose} options={[['PAPER', w('ak_PAPER')], ['REFUSED', w('ak_REFUSED')]]}/>
      {account && <Choice label={w('witnessPerson')} value={present} onChange={setPresent} required empty={t.choose} options={(item.paper?.witnesses ?? []).map(p => [p.id, p.displayName ?? `${t.person} ${(item.paper?.witnesses ?? []).indexOf(p) + 1}`])}/>}
      <TextInput label={w('witness')} value={witness} onChange={setWitness} max={200} required/><DateInput label={w('signedOn')} value={signedOn} onChange={setSignedOn} min={item.paper ? dayBefore(item.paper.sharedOn) : undefined} required/></>}
    {(paper || step === 'ACKNOWLEDGE' || step === 'ADDENDUM') && <TextInput label={w('comment')} value={comment} onChange={setComment} area disabled={disabled}/>}
  </StepForm>
}
