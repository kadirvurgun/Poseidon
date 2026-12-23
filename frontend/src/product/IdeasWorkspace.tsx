import { useEffect, useMemo, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { EnterpriseActions, EnterpriseField, EnterpriseFormGrid, EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { useCommand, useOffline, usePageRoute } from './follow-up-view'
import { benefitUnits, decodeIdea, emptyBenefit, emptyIdea, ideaAreas, ideaDecisions, ideaStates, maxScore, minScore, readIdeas, type Idea, type IdeaBenefit, type IdeaContent, type Ideas } from './ideas-risk-api'
import { DefinitionPanel, FieldError, fixFieldsText, invalidProps, useFormAttempt, RecordFacts, RecordForm, RecordFormActions, RecordSummaryPanel, RecordTypeTile, patternText, useGridQueryState, type GridQuery } from '../components/patterns'
import { leaveThen, releaseLeaveGuards } from './leave-guard'
import { ListGrid } from './ListGrid'
import { FormErrorSummary } from '../components/a11y/FormErrorSummary'
import { useSavedSteps } from './FormField'
import { useLeaveGuard } from './use-leave-guard'
import { CommandState, Facts, ReadState, showDay, showInstant, showNumber, StatusBadge, Steps, ideasRiskCopy, word, type IdeasRiskCopy } from './ideas-risk-view'
import { seedText } from '../lib/seed-text'

// idea-inbox (KayitListe), idea-new (KayitForm; tablet: TabletRamak), idea-evaluation (KararKapisi), idea-benefit (Olcum) and idea-history
// (zaman çizelgesi). v6 IDEA-01..07; 05.01 paragraph:318; 57.01 paragraph:94 (IMPROVEMENT recognition). The server decides who sees what,
// who may decide and whether a name is hidden; this page only shows its answer. Nothing is accepted, scored or measured by the page itself.
export const ideaViews = ['inbox', 'new', 'evaluation', 'benefit', 'history'] as const
export type IdeaView = typeof ideaViews[number]
type Route = { view: IdeaView; id: string | null; state: string | null; area: string | null; invalid: boolean }
export function readIdeaRoute(location: { pathname: string; search: string }): Route {
  const match = /^\/app\/idea-(inbox|new|evaluation|benefit|history)\/?$/.exec(location.pathname), params = new URLSearchParams(location.search)
  const id = params.get('id')?.toLowerCase() ?? null, state = params.get('state'), area = params.get('area'), allowed = match?.[1] === 'inbox' ? ['id', 'state', 'area'] : ['id']
  const invalid = !match || [...params.keys()].some(k => !allowed.includes(k) || params.getAll(k).length > 1) || id !== null && !isGuid(id) ||
    state !== null && !(ideaStates as readonly string[]).includes(state) || area !== null && !(ideaAreas as readonly string[]).includes(area)
  return { view: (match?.[1] ?? 'inbox') as IdeaView, id: invalid ? null : id, state: invalid ? null : state, area: invalid ? null : area, invalid }
}
const inside = /^\/app\/idea-(inbox|new|evaluation|benefit|history)(?:\/|$|\?)/
export const ideaHref = (view: IdeaView, id?: string | null, extra: Record<string, string> = {}) => {
  const q = new URLSearchParams({ ...(id ? { id } : {}), ...extra }); return `/app/idea-${view}${q.size ? `?${q}` : ''}`
}
const lifecycle = ['DRAFT', 'SUBMITTED', 'DECIDED', 'IMPLEMENTED'] as const
const stepOf = (state: string) => state === 'DRAFT' ? 0 : state === 'SUBMITTED' || state === 'DEFERRED' ? 1 : state === 'IMPLEMENTED' ? 3 : 2
type Send = (method: 'POST' | 'PUT', path: string, body: unknown) => void

export function IdeasWorkspace() {
  const [language, setLanguage] = useAppLanguage(), t = ideasRiskCopy[language], offline = useOffline()
  const [route, goNow] = usePageRoute(inside, readIdeaRoute), go = (href: string) => leaveThen(() => goNow(href)), { view, id } = route, title = word(t, 'view_', view)
  const [user, setUser] = useState<Session | null>(null), [loaded, setLoaded] = useState<{ data: Ideas } | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  // UAT4 (B-13 follow-up): the session is read on its own, so the top context bar (fleet, company, role, sign out) stays when the data read fails.
  useEffect(() => {
    const controller = new AbortController()
    readSession(controller.signal).then(who => { if (!controller.signal.aborted) setUser(who) }).catch(() => { /* The chrome stays signed-out; the page shows its own read failure. */ })
    return () => controller.abort()
  }, [attempt])
  useEffect(() => {
    if (route.invalid) return
    const controller = new AbortController(), signal = controller.signal
    readIdeas(signal).then(data => { if (!signal.aborted) { setFailed(null); setLoaded({ data }) } })
      .catch(error => { if (!signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [route.invalid, attempt])
  const command = useCommand(user?.csrfToken, answer => {
    const saved = decodeIdea(answer); releaseLeaveGuards(); setAttempt(n => n + 1)
    if (saved.id !== id || view === 'new' && saved.state !== 'DRAFT') go(ideaHref(view === 'new' && saved.state !== 'DRAFT' ? 'inbox' : view, saved.id))
  })
  const reload = () => { command.clear(); setFailed(null); setAttempt(n => n + 1) }
  const send: Send = (method, path, body) => command.send(method, 'ideas/' + path, body, '')
  const data = loaded?.data, idea = data?.items.find(i => i.id === id) ?? null, busy = command.busy || offline || command.pending !== null
  const me = user?.actorId ?? null

  // DESIGN-D2: the shared shell wrapper (layout + U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="ideas-main"
      // DESIGN-02 (no in-page tab rows): the views of this screen are sub-pages listed under it in the sidebar.
      localViews={ideaViews.map(v => ({ key: v, label: word(t, 'view_', v), href: ideaHref(v, v === 'new' ? null : id), current: v === view }))}/>
    <main id="ideas-main" tabIndex={-1} className="ir-page" data-testid={`idea-${view}`}>
      <EnterprisePageHeader eyebrow={t.ideasEyebrow} title={title} description={word(t, 'viewText_', view)} actions={data && <EnterpriseActions>
        {view !== 'inbox' && <Button variant="outline" onClick={() => go(ideaHref('inbox', id))}>{t.toInbox}</Button>}</EnterpriseActions>}/>
      <CommandState t={t} command={command} offline={offline} onReload={reload}/>
      {route.invalid ? <StateMessage kind="not-found" title={t.invalidAddress}>{t.invalidAddressText}</StateMessage>
        : !data ? <ReadState t={t} failed={failed} onRetry={reload}/>
        : view === 'new' ? <IdeaForm key={idea ? `${idea.id}:${idea.version}` : 'new'} t={t} language={language} data={data} record={idea?.canEdit ? idea : null} busy={busy} send={send} cancel={() => go(ideaHref('inbox', id))}/>
        : view === 'inbox' ? <Inbox t={t} language={language} data={data} route={route} me={me} go={go} busy={busy} send={send}/>
        : !idea ? <Chooser key={view} t={t} language={language} data={data} route={route} me={me} go={go} missing={id !== null}/>
        : view === 'evaluation' ? <Evaluation key={`${idea.id}:${idea.version}`} t={t} language={language} data={data} idea={idea} busy={busy} send={send}/>
        : view === 'benefit' ? <Benefit key={`${idea.id}:${idea.version}`} t={t} language={language} idea={idea} busy={busy} send={send}/>
        : <History t={t} language={language} idea={idea} me={me} go={go}/>}
    </main>
  </div>
}

const who = (t: IdeasRiskCopy, id: string | null, me: string | null) => id === null ? t.hiddenName : id === me ? t.you : t.anotherPerson

// One grid for the inbox, the evaluation, the benefit and the history view; a view only presets which ideas are listed and what View opens.
function IdeaGrid({ t, language, data, route, me, go, panel }: { t: IdeasRiskCopy; language: Locale; data: Ideas; route: Route; me: string | null; go: (href: string) => void; panel?: ReactNode }) {
  const { view } = route, rows = data.items.filter(i => view === 'evaluation' ? i.canEvaluate : view === 'benefit' ? i.state !== 'WITHDRAWN' && i.state !== 'REJECTED' : true)
  const [own, setOwn] = useGridQueryState({ url: false, initial: { sort: 'changed', dir: 'desc' } })
  // The state and area filters of the inbox stay in its address, so a link to a filtered list keeps working.
  const kept = (filters: Readonly<Record<string, string>>): Record<string, string> => view !== 'inbox' ? {} : Object.fromEntries(['state', 'area'].filter(k => filters[k]).map(k => [k, filters[k]]))
  const asked = { ...(route.state ? { state: route.state } : {}), ...(route.area ? { area: route.area } : {}) }
  const others = Object.fromEntries(Object.entries(own.filters).filter(([k]) => k !== 'state' && k !== 'area')), query = view === 'inbox' ? { ...own, filters: { ...others, ...asked } } : own
  const change = (next: GridQuery) => { setOwn(next); if (view === 'inbox' && JSON.stringify(kept(next.filters)) !== JSON.stringify(kept(asked))) go(ideaHref('inbox', route.id, kept(next.filters))) }
  const open = (i: Idea, form?: string) => go(ideaHref(form ? 'inbox' : view, i.id, form ? {} : kept(asked)) + (form ? '#' + form : ''))
  return <ListGrid id={`idea-${view}`} label={t.ideaList} language={language} rows={rows} rowKey={i => i.id} rowLabel={i => `${i.code} · ${i.content.title ?? t.untitled}`} query={query} onQueryChange={change} activeKey={route.id} panel={panel}
    emptyText={view === 'evaluation' ? t.nothingToEvaluate : data.canSubmit ? <>{t.noIdeas} {t.noIdeasText}</> : t.noIdeas} onOpen={i => open(i)} openOnClick create={data.canSubmit && { label: t.newIdea, run: () => go(ideaHref('new')) }}
    columns={[{ key: 'code', header: t.code, value: i => i.code, cell: i => <span className="record-cell"><RecordTypeTile kind="idea"/>{i.code}</span>, sortable: true }, { key: 'title', header: t.titleField, value: i => i.content.title ?? t.untitled, sortable: true },
      { key: 'area', header: t.area, value: i => i.content.area, cell: i => word(t, 'ar_', i.content.area), sortable: true, filter: { kind: 'select', options: ideaAreas.map(a => ({ value: a, label: word(t, 'ar_', a) })) } },
      { key: 'submitter', header: t.submitter, value: i => who(t, i.submitterId, me) }, { key: 'state', header: t.state, value: i => i.state, cell: i => <StatusBadge t={t} prefix="st_" code={i.state}/>, sortable: true, filter: { kind: 'select', options: ideaStates.map(s => ({ value: s, label: word(t, 'st_', s) })) } },
      { key: 'changed', header: t.updated, value: i => i.history[0]?.savedAt ?? null, cell: i => showInstant(language, i.history[0]?.savedAt ?? ''), sortable: true }]}
    // Only a draft may be edited; a decided or implemented idea is viewed only.
    commands={[{ key: 'edit', kind: 'edit', hidden: i => !i.canEdit, run: ([i]) => go(ideaHref('new', i.id)) }, ...(view === 'evaluation' ? [] : [{ key: 'evaluate', kind: 'custom' as const, label: t.evaluate, selection: 'one' as const, hidden: (i: Idea) => !i.canEvaluate, run: ([i]: readonly Idea[]) => go(ideaHref('evaluation', i.id)) }]),
      { key: 'withdraw', kind: 'retire', selection: 'one', label: t.withdraw, hidden: i => !i.canWithdraw, run: ([i]) => open(i, 'idea-withdraw') }]}
    footer={data.more ? <p className="ir-note">{t.newestOnly}</p> : undefined}/>
}

function Inbox({ t, language, data, route, me, go, busy, send }: { t: IdeasRiskCopy; language: Locale; data: Ideas; route: Route; me: string | null; go: (href: string) => void; busy: boolean; send: Send }) {
  const chosen = data.items.find(i => i.id === route.id), filters = { ...(route.state ? { state: route.state } : {}), ...(route.area ? { area: route.area } : {}) }
  return <IdeaGrid t={t} language={language} data={data} route={route} me={me} go={go} panel={chosen ? <DefinitionPanel key={`${chosen.id}:${chosen.version}`} title={`${chosen.code} · ${chosen.content.title ?? t.untitled}`} eyebrow={t.ideaList} language={language}
      onClose={() => go(ideaHref('inbox', null, filters))}>
      <Steps t={t} steps={lifecycle} current={stepOf(chosen.state)} label={t.lifecycle}/><p><StatusBadge t={t} prefix="st_" code={chosen.state}/></p>
      <Facts rows={[[t.company, chosen.company.name], [t.vessel, data.vessels.find(v => v.id === chosen.vesselId)?.name ?? t.wholeCompany], [t.area, word(t, 'ar_', chosen.content.area)],
        [t.submitter, chosen.content.anonymous && chosen.submitterId !== null ? `${who(t, chosen.submitterId, me)} (${t.anonymousToOthers})` : who(t, chosen.submitterId, me)],
        [t.problem, chosen.content.problem], [t.proposal, chosen.content.proposal]]}/>
      <EnterpriseActions align="start">
        {chosen.canEdit && <Button variant="outline" onClick={() => go(ideaHref('new', chosen.id))}>{t.editDraft}</Button>}
        {chosen.canEvaluate && <Button onClick={() => go(ideaHref('evaluation', chosen.id))}>{t.evaluate}</Button>}
        <Button variant="outline" onClick={() => go(ideaHref('benefit', chosen.id))}>{word(t, 'view_', 'benefit')}</Button>
        <Button variant="outline" onClick={() => go(ideaHref('history', chosen.id))}>{word(t, 'view_', 'history')}</Button>
        {chosen.recognisable && <Button variant="outline" onClick={() => go(`/app/idea-recognition?idea=${chosen.code}`)}>{t.toRecognition}</Button>}
      </EnterpriseActions>
      {chosen.canWithdraw && <WithdrawBox key={`${chosen.id}:${chosen.version}`} t={t} idea={chosen} busy={busy} send={send}/>}
    </DefinitionPanel> : null}/>
}

function Chooser({ missing, t, ...props }: Parameters<typeof IdeaGrid>[0] & { missing: boolean }) {
  return <>{missing && <StateMessage kind="not-found" title={t.notFound}>{t.notFoundIdea}</StateMessage>}<IdeaGrid t={t} {...props}/></>
}

// Field errors in the errors: {fieldPath: [code]} shape; a draft is saved with gaps, sending needs every field (POL-DEFAULT-01).
export function ideaErrors(content: IdeaContent, anonymityAllowed: boolean): Record<string, string[]> {
  const errors: Record<string, string[]> = {}
  for (const [field, value] of [['title', content.title], ['area', content.area], ['problem', content.problem], ['proposal', content.proposal]] as const) if (!value?.trim()) errors[field] = ['required']
  if (content.anonymous && !anonymityAllowed) errors.anonymous = ['not_allowed']
  return errors
}
const tidy = (v: string | null) => v?.trim() ? v.trim() : null

function IdeaForm({ t, language, data, record, busy, send, cancel }: { t: IdeasRiskCopy; language: string; data: Ideas; record: Idea | null; busy: boolean; send: Send; cancel: () => void }) {
  const [id] = useState(() => record?.id ?? crypto.randomUUID()), [content, setContent] = useState<IdeaContent>(record?.content ?? emptyIdea()), [estimate, setEstimate] = useState<IdeaBenefit>(record?.benefit ?? emptyBenefit())
  const [company, setCompany] = useState(record?.company.id ?? (data.companies.length === 1 ? data.companies[0].id : '')), [vessel, setVessel] = useState(record?.vesselId ?? ''), [tried, setTried] = useState(false), [attempt, setAttempt] = useState(0)
  const now = JSON.stringify([content, estimate, vessel]), [first] = useState(now), dirty = now !== first, guard = useLeaveGuard(dirty), saved = useSavedSteps(!!record && dirty), noCompany = !company ? [{ fieldId: 'idea-company', label: t.company, message: patternText('field.required') }] : [], check = useFormAttempt(noCompany)
  const set = (part: Partial<IdeaContent>) => setContent(c => ({ ...c, ...part })), errors = useMemo(() => ideaErrors(content, data.anonymityAllowed), [content, data.anonymityAllowed])
  const shown = (field: string) => tried && errors[field] ? errors[field] : null, vessels = data.vessels.filter(v => v.companyId === company)
  const body = (version: number) => ({ expectedVersion: version, companyId: company, vesselId: vessel || null, content: { ...content, title: tidy(content.title), problem: tidy(content.problem), proposal: tidy(content.proposal), expectedBenefit: tidy(content.expectedBenefit) },
    benefit: { ...estimate, realised: null, measuredOn: null } })
  if (!data.canSubmit) return <StateMessage kind="denied" title={t.denied}>{t.noSubmitRight}</StateMessage>
  const error = (field: string) => <FieldError id={`idea-${field}-error`} message={shown(field) && word(t, 'err_', shown(field)![0])}/>
  const aria = (field: string) => ({ 'aria-invalid': shown(field) ? true : undefined, 'aria-describedby': shown(field) ? `idea-${field}-error` : undefined })
  // Field error summary on top (errors: {fieldPath: [code]}), each entry linked to its field.
  const fieldLabels: Record<string, string> = { title: t.titleField, area: t.area, problem: t.problem, proposal: t.proposal, anonymous: t.anonymous }
  const summary = tried ? Object.entries(errors).map(([field, codes]) => ({ fieldId: `idea-${field}`, label: fieldLabels[field] ?? field, message: word(t, 'err_', codes[0]) })) : []
  return <RecordForm columns label={t.ideaForm} errors={check.shown.length ? check.shown : summary} errorAttempt={attempt + check.attempt}
    status={record ? { text: <>{patternText('savedAt')} · {showInstant(language, record.history[0]?.savedAt ?? '')}</>, tone: 'success' } : { text: patternText('notSaved'), tone: 'unknown' }}
    aside={<RecordSummaryPanel title={patternText('checks')} items={[
      Object.keys(errors).length ? { key: 'missing', text: patternText('missingCount', { count: Object.keys(errors).length }), tone: 'warning' } : { key: 'ready', text: patternText('readyToSubmit'), tone: 'info' },
      { key: 'anonymous', text: data.anonymityAllowed ? t.anonymousAllowed : t.anonymousNotAllowed, tone: 'neutral' }]}/>}>
  <form className="form-sheet" aria-label={t.ideaForm} onSubmit={e => e.preventDefault()} noValidate>{guard}
    <Steps t={t} steps={lifecycle} current={0} label={t.lifecycle}/>
    <p className="ir-note" role="note">{t.ideaFormNote}</p>
    <EnterpriseFormGrid columns disabled={busy}><legend>{patternText('details')}</legend>
      {!record && <EnterpriseField required label={t.company} htmlFor="idea-company"><select id="idea-company" {...invalidProps(check.of('idea-company'), 'idea-company-error')} value={company} onChange={e => { setCompany(e.target.value); setVessel('') }}>
        <option value="">{t.choose}</option>{data.companies.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select><FieldError id="idea-company-error" message={check.of('idea-company')}/></EnterpriseField>}
      {!record && <EnterpriseField label={t.vesselOptional} htmlFor="idea-vessel"><select id="idea-vessel" value={vessel} onChange={e => setVessel(e.target.value)} disabled={!company}>
        <option value="">{t.wholeCompany}</option>{vessels.map(v => <option key={v.id} value={v.id}>{v.name}</option>)}</select></EnterpriseField>}
      <EnterpriseField label={t.area} htmlFor="idea-area"><select id="idea-area" value={content.area ?? ''} onChange={e => set({ area: e.target.value || null })} {...aria('area')}>
        <option value="">{t.choose}</option>{ideaAreas.map(a => <option key={a} value={a}>{word(t, 'ar_', a)}</option>)}</select>{error('area')}</EnterpriseField>
      <EnterpriseField size="full" label={t.titleField} htmlFor="idea-title"><input id="idea-title" maxLength={200} value={content.title ?? ''} onChange={e => set({ title: e.target.value })} {...aria('title')}/>{error('title')}</EnterpriseField>
      <EnterpriseField size="full" label={t.problem} htmlFor="idea-problem"><textarea id="idea-problem" rows={4} maxLength={4000} value={content.problem ?? ''} onChange={e => set({ problem: e.target.value })} {...aria('problem')}/>{error('problem')}</EnterpriseField>
      <EnterpriseField size="full" label={t.proposal} htmlFor="idea-proposal"><textarea id="idea-proposal" rows={4} maxLength={4000} value={content.proposal ?? ''} onChange={e => set({ proposal: e.target.value })} {...aria('proposal')}/>{error('proposal')}</EnterpriseField>
    </EnterpriseFormGrid>
    <EnterpriseFormGrid columns disabled={busy}><legend>{t.expectedBenefit}</legend>
      <EnterpriseField size="full" label={t.expectedBenefit} htmlFor="idea-expected"><textarea id="idea-expected" rows={2} maxLength={1000} value={content.expectedBenefit ?? ''} onChange={e => set({ expectedBenefit: e.target.value })}/></EnterpriseField>
      <EnterpriseField label={t.unit} htmlFor="idea-unit"><select id="idea-unit" value={estimate.unit ?? ''} onChange={e => setEstimate(b => ({ ...b, unit: e.target.value || null }))}>
        <option value="">{t.notRecorded}</option>{benefitUnits.map(u => <option key={u} value={u}>{word(t, 'unit_', u)}</option>)}</select></EnterpriseField>
      <EnterpriseField size="short" label={t.estimated} htmlFor="idea-estimated"><input id="idea-estimated" type="number" inputMode="decimal" min={0} step="any" value={estimate.estimated ?? ''}
        onChange={e => setEstimate(b => ({ ...b, estimated: e.target.value === '' ? null : Math.max(0, Number(e.target.value)) }))}/></EnterpriseField>
      <div data-size="full">
        <label><input id="idea-anonymous" type="checkbox" checked={content.anonymous} disabled={!data.anonymityAllowed && !content.anonymous} onChange={e => set({ anonymous: e.target.checked })} {...aria('anonymous')}/> {t.anonymous}</label>
        <small>{data.anonymityAllowed ? t.anonymousAllowed : t.anonymousNotAllowed}</small>{error('anonymous')}
      </div>
    </EnterpriseFormGrid>
    {record && record.missing.length > 0 && <StateMessage kind="info" title={t.stillMissing}>{record.missing.map(m => word(t, 'miss_', m)).join(', ')}</StateMessage>}
    <RecordFormActions sticky label={t.ideaForm} note={dirty && patternText('unsaved') || !record && t.saveFirst} start={<Button variant="outline" disabled={busy} onClick={cancel}>{patternText('entity.cancel')}</Button>}
      draft={<Button variant={record ? 'outline' : 'default'} disabled={busy} onClick={() => check.pass() && send('PUT', id, body(record?.version ?? 0))}>{t.saveDraft}</Button>}
      submit={record && <>{saved.note}<Button {...saved.step(busy, () => { setTried(true); setAttempt(n => n + 1); if (Object.keys(errors).length === 0 && record.canSubmit) send('POST', `${id}/submit`, { expectedVersion: record.version }) })}>{t.send}</Button></>}/>
  </form></RecordForm>
}

function Evaluation({ t, language, data, idea, busy, send }: { t: IdeasRiskCopy; language: string; data: Ideas; idea: Idea; busy: boolean; send: Send }) {
  const criteria = data.method?.items ?? [], [scores, setScores] = useState<Record<string, number | null>>(() => Object.fromEntries(criteria.map(c => [c.key, null])))
  const [reason, setReason] = useState(''), scored = criteria.length > 0 && criteria.every(c => scores[c.key] !== null), ready = !busy && reason.trim().length >= 10 && scored
  const decide = (decision: string) => send('POST', `${idea.id}/evaluate`, { expectedVersion: idea.version, decision, reason: reason.trim(), scores: criteria.map(c => ({ key: c.key, score: scores[c.key] })) })
  return <div className="ir-layout">
    <section className="ir-panel" aria-labelledby="idea-eval-title">
      <h2 id="idea-eval-title">{idea.code} · {idea.content.title ?? t.untitled}</h2>
      <Steps t={t} steps={lifecycle} current={stepOf(idea.state)} label={t.lifecycle}/>
      <div className="record-plain"><RecordFacts groups={[{ items: [{ label: t.area, value: word(t, 'ar_', idea.content.area) },
        { label: t.estimated, value: idea.benefit.estimated === null ? '—' : `${showNumber(language, idea.benefit.estimated)} ${word(t, 'unit_', idea.benefit.unit)}` },
        { label: t.problem, value: idea.content.problem ?? '—', size: 'full' }, { label: t.proposal, value: idea.content.proposal ?? '—', size: 'full' }, { label: t.expectedBenefit, value: idea.content.expectedBenefit ?? '—', size: 'full' }] }]}/></div>
    </section>
    <section className="ir-panel ir-side ir-gate" aria-labelledby="idea-gate-title">
      <h2 id="idea-gate-title">{t.decisionGate}</h2>
      <p className="ir-note" role="note">{t.humanDecision}</p>
      {data.method === null ? <StateMessage kind="unknown" title={t.methodMissing}>{t.methodMissingText}</StateMessage>
        : !idea.canEvaluate ? <StateMessage kind="info" title={t.cannotEvaluate}>{idea.mine ? t.ownIdea : t.notOpenForDecision}</StateMessage>
        : <fieldset disabled={busy} className="ir-scores"><legend>{t.scoresLegend} ({t.methodRevision} {data.method.revision})</legend>
          {criteria.map(c => <div key={c.key} className="ir-score" role="radiogroup" aria-label={seedText(c.text) ?? c.key}><span>{seedText(c.text) ?? c.key}</span>
            {Array.from({ length: maxScore - minScore + 1 }, (_, n) => n + minScore).map(n => <label key={n}><input type="radio" name={`score-${c.key}`} checked={scores[c.key] === n} onChange={() => setScores(s => ({ ...s, [c.key]: n }))}/> {n}</label>)}</div>)}
          <p className="ir-note">{t.scaleNote}</p>
          <div className="form-sheet"><EnterpriseFormGrid columns><EnterpriseField size="full" label={t.reason} htmlFor="idea-reason"><textarea id="idea-reason" rows={3} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)} aria-describedby="idea-reason-hint"/>
            <small id="idea-reason-hint">{t.reasonHint}</small></EnterpriseField></EnterpriseFormGrid></div>
          <EnterpriseActions>{ideaDecisions.map(d => <Button key={d} variant={d === 'ACCEPT' ? 'default' : 'outline'} disabled={!ready} onClick={() => decide(d)}>{word(t, 'dec_', d)}</Button>)}</EnterpriseActions>
        </fieldset>}
      {idea.evaluations.length > 0 && <><h3>{t.earlierDecisions}</h3><ul className="ir-list">{idea.evaluations.map(e => <li key={e.revision}><StatusBadge t={t} prefix="dec_" code={e.decision}/> {showInstant(language, e.decidedAt)} · {e.reason}
        <small> · {e.scores.map(s => `${criteria.find(c => c.key === s.key)?.text ?? s.key}: ${s.score}`).join(', ')}</small></li>)}</ul></>}
    </section>
  </div>
}

function Benefit({ t, language, idea, busy, send }: { t: IdeasRiskCopy; language: string; idea: Idea; busy: boolean; send: Send }) {
  const [value, setValue] = useState<IdeaBenefit>(idea.benefit), b = idea.benefit, measurable = idea.state === 'ACCEPTED' || idea.state === 'IMPLEMENTED'
  const halfMeasured = (value.realised === null) !== (value.measuredOn === null), changed = JSON.stringify(value) !== JSON.stringify(idea.benefit), guard = useLeaveGuard(changed && idea.canRecordBenefit), today = new Date().toISOString().slice(0, 10)
  const check = useFormAttempt([...value.unit === null ? [{ fieldId: 'benefit-unit', label: t.unit, message: patternText('field.required') }] : [], ...halfMeasured ? [{ fieldId: value.realised === null ? 'benefit-realised' : 'benefit-date', label: value.realised === null ? t.realised : t.measuredOn, message: t.measuredNeedsDate }] : []])
  const difference = b.realised !== null && b.estimated !== null ? b.realised - b.estimated : null
  return <div className="ir-layout">
    <section className="ir-panel" aria-labelledby="idea-benefit-title">
      <h2 id="idea-benefit-title">{idea.code} · {idea.content.title ?? t.untitled}</h2><p><StatusBadge t={t} prefix="st_" code={idea.state}/></p>
      <div className="ir-measures">
        <div className="ir-measure"><span>{t.estimated}</span><strong>{b.estimated === null ? t.notRecorded : showNumber(language, b.estimated)}</strong><small>{word(t, 'unit_', b.unit)}</small></div>
        <div className="ir-measure" data-state={b.realised === null ? 'UNKNOWN' : 'MEASURED'}><span>{t.realised}</span><strong>{b.realised === null ? t.notMeasured : showNumber(language, b.realised)}</strong>
          <small>{b.measuredOn ? `${t.measuredOn} ${showDay(language, b.measuredOn)}` : t.notMeasuredText}</small></div>
        <div className="ir-measure"><span>{t.difference}</span><strong>{difference === null ? '—' : showNumber(language, difference)}</strong><small>{t.differenceNote}</small></div>
      </div>
      {idea.benefitMissing.length > 0 && <StateMessage kind="unknown" title={t.benefitIncomplete}>{idea.benefitMissing.map(m => word(t, 'miss_', m)).join(', ')}</StateMessage>}
    </section>
    <section className="ir-panel ir-side" aria-labelledby="idea-measure-title">
      <h2 id="idea-measure-title">{t.recordBenefit}</h2>
      {!idea.canRecordBenefit ? <StateMessage kind="info" title={t.cannotRecordBenefit}>{measurable ? t.benefitRight : t.benefitAfterAcceptance}</StateMessage>
        : <form className="form-sheet" onSubmit={e => e.preventDefault()} noValidate>{guard}<FormErrorSummary title={fixFieldsText(patternText, check.shown.length)} errors={check.shown} attempt={check.attempt}/><EnterpriseFormGrid columns disabled={busy}>
          <EnterpriseField label={t.unit} htmlFor="benefit-unit"><select id="benefit-unit" {...invalidProps(check.of('benefit-unit'), 'benefit-unit-error')} value={value.unit ?? ''} onChange={e => setValue(v => ({ ...v, unit: e.target.value || null }))}>
            <option value="">{t.choose}</option>{benefitUnits.map(u => <option key={u} value={u}>{word(t, 'unit_', u)}</option>)}</select><FieldError id="benefit-unit-error" message={check.of('benefit-unit')}/></EnterpriseField>
          <EnterpriseField size="short" label={t.estimated} htmlFor="benefit-estimated"><input id="benefit-estimated" type="number" min={0} step="any" value={value.estimated ?? ''} onChange={e => setValue(v => ({ ...v, estimated: e.target.value === '' ? null : Number(e.target.value) }))}/></EnterpriseField>
          {measurable && <><EnterpriseField size="short" label={t.realised} htmlFor="benefit-realised"><input id="benefit-realised" type="number" min={0} step="any" value={value.realised ?? ''} onChange={e => setValue(v => ({ ...v, realised: e.target.value === '' ? null : Number(e.target.value) }))}/></EnterpriseField>
            <EnterpriseField size="short" label={t.measuredOn} htmlFor="benefit-date"><input id="benefit-date" aria-invalid={halfMeasured || undefined} aria-describedby={halfMeasured ? 'benefit-date-error' : undefined} type="date" max={today} value={value.measuredOn ?? ''} onChange={e => setValue(v => ({ ...v, measuredOn: e.target.value || null }))}/></EnterpriseField></>}
          <EnterpriseField size="full" label={t.note} htmlFor="benefit-note"><textarea id="benefit-note" rows={2} maxLength={1000} value={value.note ?? ''} onChange={e => setValue(v => ({ ...v, note: e.target.value || null }))}/></EnterpriseField>
        </EnterpriseFormGrid>
        {halfMeasured && <p className="ir-field-error" id="benefit-date-error" role="alert">{t.measuredNeedsDate}</p>}
        <RecordFormActions submit={<Button disabled={busy} onClick={() => check.pass() && send('POST', `${idea.id}/benefit`, { expectedVersion: idea.version, benefit: { ...value, note: tidy(value.note) } })}>{t.saveBenefit}</Button>}/></form>}
      {idea.canImplement && <ImplementBox t={t} idea={idea} busy={busy} unsaved={changed && idea.canRecordBenefit} send={send}/>}
    </section>
  </div>
}

function WithdrawBox({ t, idea, busy, send }: { t: IdeasRiskCopy; idea: Idea; busy: boolean; send: Send }) {
  const [reason, setReason] = useState('')
  return <details className="ir-gate" id="idea-withdraw"><summary>{t.withdraw}</summary>
    <div className="form-sheet"><EnterpriseFormGrid columns><EnterpriseField size="full" label={t.reason} htmlFor="idea-withdraw-reason"><textarea id="idea-withdraw-reason" rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></EnterpriseField></EnterpriseFormGrid></div>
    <EnterpriseActions><Button variant="outline" disabled={busy || reason.trim().length < 10} onClick={() => send('POST', `${idea.id}/withdraw`, { expectedVersion: idea.version, reason: reason.trim() })}>{t.withdraw}</Button></EnterpriseActions></details>
}

function ImplementBox({ t, idea, busy, unsaved, send }: { t: IdeasRiskCopy; idea: Idea; busy: boolean; unsaved: boolean; send: Send }) {
  const [reason, setReason] = useState(''), saved = useSavedSteps(unsaved)
  return <div className="ir-gate"><h3>{t.implementTitle}</h3><p className="ir-note">{t.implementNote}</p>
    <div className="form-sheet"><EnterpriseFormGrid columns><EnterpriseField size="full" label={t.reason} htmlFor="idea-implement-reason"><textarea id="idea-implement-reason" rows={2} maxLength={1000} value={reason} onChange={e => setReason(e.target.value)}/></EnterpriseField></EnterpriseFormGrid></div>
    <EnterpriseActions>{saved.note}<Button {...saved.step(busy || reason.trim().length < 10, () => send('POST', `${idea.id}/implement`, { expectedVersion: idea.version, reason: reason.trim() }))}>{t.markImplemented}</Button></EnterpriseActions></div>
}

function History({ t, language, idea, me, go }: { t: IdeasRiskCopy; language: string; idea: Idea; me: string | null; go: (href: string) => void }) {
  return <section className="ir-panel" aria-labelledby="idea-history-title">
    <h2 id="idea-history-title">{idea.code} · {idea.content.title ?? t.untitled}</h2>
    <Steps t={t} steps={lifecycle} current={stepOf(idea.state)} label={t.lifecycle}/>
    <ol className="ir-timeline">{idea.history.map(e => <li key={e.revision} data-code={e.reasonCode}>
      <time dateTime={e.savedAt}>{showInstant(language, e.savedAt)}</time>
      <div><strong>{word(t, 'ev_', e.reasonCode)}</strong> · <StatusBadge t={t} prefix="st_" code={e.state}/> · {who(t, e.actorId, me)}{e.reason && <p>{e.reason}</p>}</div></li>)}</ol>
    {idea.recognisable && <EnterpriseActions align="start"><Button variant="outline" onClick={() => go(`/app/idea-recognition?idea=${idea.code}`)}>{t.toRecognition}</Button></EnterpriseActions>}
  </section>
}
