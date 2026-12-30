import { useCallback, useEffect, useRef, useState } from 'react'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterpriseField, EnterprisePageHeader, RefreshButton } from './EnterprisePatterns'
import { openField, useFormRules, useSavedSteps } from './form-rules'
import { ApiError, session as readSession, type Session } from './api'
import { OperationGrid, operationCopy } from './OperationGrid'
import { patternText, RecordForm, RecordFormActions, RecordFormSection, type GridColumn } from '../components/patterns'
import { leaveThen, releaseLeaveGuards } from './leave-guard'
import { useLeaveGuard } from './use-leave-guard'
import { DateTimeText } from '../components/DateTimeText'
import { isGuid } from './identifiers'
import { send, type Command } from './tug-readiness-api'
import { closeOutcomes, regulatoryReviewApi, reviewAuthorities, reviewOwnerRoles, reviewScopes, reviewVerdicts, type ReviewDetail, type ReviewItem,
  type ReviewList, type ReviewListItem, type ReviewScope, type ReviewVerdict } from './regulatory-review-api'
import { SystemValue } from '../components/CodeLabel'
import { businessProblemMessage, isVersionConflict, problemText } from './request-problem'
import { navigateTo } from './app-navigation';
import { AboutNote } from '../components/patterns/AboutNote'

// S11 WP-C DEV-073 (pilot regulatory SME review) and DEV-093 (tug source/applicability review). Ship/Tug tabs, the source
// ownership matrix and the open-item count (red while any open item is untracked, amber while items stay open). A confirmed
// item is never shown with a "go" tone; the review never activates a rule or permit and never claims class/type approval.
const copy = localizedCopy('RegulatoryReview_tsx_copy')
type Copy = (typeof copy)[AppLocale]
type Notice = '' | 'done' | 'uncertain' | 'conflict' | 'refused' | 'denied' | 'failed'
const word = (t: Copy, key: string) => (t as Record<string, string>)[key] ?? key

export type ReviewRoute = { vessel: string | null; scope: ReviewScope; invalid: boolean }
export function readReviewRoute(href: string): ReviewRoute {
  const url = new URL(href, 'http://local'), params = url.searchParams
  const match = /^\/app\/regulatory-review(?:\/([0-9a-fA-F-]{36}))?\/?$/.exec(url.pathname)
  const vessel = match?.[1]?.toLowerCase() ?? null
  const scope = params.get('scope') ?? 'SHIP'
  const invalid = !match || !!match[1] && !isGuid(vessel) || [...params.keys()].some(k => k !== 'scope' || params.getAll(k).length !== 1) ||
    !(reviewScopes as readonly string[]).includes(scope)
  return { vessel: vessel && isGuid(vessel) ? vessel : null, scope: (reviewScopes as readonly string[]).includes(scope) ? scope as ReviewScope : 'SHIP', invalid }
}
export const reviewHref = (scope: ReviewScope, vessel?: string) => `/app/regulatory-review${vessel ? `/${vessel}` : ''}?scope=${scope}`

function VerdictBadge({ verdict, t }: { verdict: ReviewVerdict; t: Copy }) {
  return <Badge tone={verdict === 'AMBIGUOUS' ? 'danger' : verdict === 'REVIEW_REQUIRED' ? 'warning' : 'info'} data-verdict={verdict}>{word(t, 'verdict_' + verdict)}</Badge>
}

export function RegulatoryReviewWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = copy[lang]
  const title = localizedText(lang, 'pairs.m_3c8e1f5a7b2d9e40')
  const [route, setRoute] = useState(() => readReviewRoute(window.location.href))
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0)
  const [loading, setLoading] = useState(true), [error, setError] = useState<ApiError | null>(null), [offline, setOffline] = useState(!navigator.onLine)
  const [fleet, setFleet] = useState<ReviewList | null>(null), [list, setList] = useState<ReviewList | null>(null), [detail, setDetail] = useState<ReviewDetail | null>(null)
  const [notice, setNotice] = useState<Notice>(''), [code, setCode] = useState(''), [business, setBusiness] = useState(false), [busy, setBusy] = useState(false), [retained, setRetained] = useState<Command | null>(null)
  const lock = useRef(false), mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true), pop = () => { setRoute(readReviewRoute(window.location.href)); setReload(n => n + 1) }
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop)
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop) }
  }, [])
  const move = useCallback((href: string) => {
    if (retained || busy) return
    if (!/^\/app\/regulatory-review(?:\/|\?|$)/.test(href)) { navigateTo(href); return }
    leaveThen(() => { history.pushState(null, '', href); setRoute(readReviewRoute(window.location.href)); setNotice(''); setReload(n => n + 1) })
  }, [retained, busy])
  useEffect(() => {
    const c = new AbortController()
    ;(async () => {
      await Promise.resolve()
      if (c.signal.aborted) return
      setLoading(true); setError(null); setFleet(null); setList(null); setDetail(null)
      if (route.invalid) throw new ApiError(400, 'invalid_route')
      const s = await readSession(c.signal); setUser(s)
      // OP-04: without a vessel the page opens on the reviews of every vessel of this scope in the reader's scope.
      if (!route.vessel) { setFleet(await regulatoryReviewApi.listAll(route.scope, c.signal)); return }
      const l = await regulatoryReviewApi.list(route.vessel, route.scope, c.signal); setList(l)
      const latest = l.items[0]
      if (latest) setDetail(await regulatoryReviewApi.detail(route.vessel, latest.id, c.signal))
    })().then(() => { if (!c.signal.aborted) setLoading(false) })
      .catch(e => { if (c.signal.aborted) return; setError(e instanceof ApiError ? e : new ApiError(0, 'network')); setLoading(false) })
    return () => c.abort()
  }, [route, reload])

  // One command at a time; an uncertain outcome keeps the exact key/body for an identical retry.
  const run = useCallback(async (command: Command) => {
    if (lock.current || offline || !navigator.onLine) return
    lock.current = true; setBusy(true); setNotice(''); setCode(''); setBusiness(false); setRetained(command)
    const c = new AbortController(), timeout = setTimeout(() => c.abort(), 15000)
    let sent = false
    try {
      const s = await readSession(c.signal)
      if (!s.authenticated || !s.csrfToken || user && `${s.tenantId}/${s.actorId}` !== `${user.tenantId}/${user.actorId}`) throw new ApiError(403, 'identity_boundary_changed')
      sent = true
      await send(command, s.csrfToken, c.signal)
      if (!mounted.current) return
      releaseLeaveGuards(); setRetained(null); setNotice('done'); setReload(n => n + 1)
    } catch (e) {
      if (!mounted.current) return
      const definite = e instanceof ApiError && [400, 401, 403, 404, 409, 422].includes(e.status)
      if (!sent || definite) setRetained(null)
      const failure = e instanceof ApiError ? e.code : ''
      setCode(/^[a-z0-9_]{1,64}$/.test(failure) ? failure : '')
      // UAT4 item 1: a business 409 reads its own sentence; only a version conflict offers "reload".
      const versionConflict = e instanceof ApiError && isVersionConflict(e.status, failure)
      setBusiness(e instanceof ApiError && e.status === 409 && !versionConflict)
      setNotice(sent && !definite ? 'uncertain' : versionConflict || failure === 'version_conflict' || failure === 'idempotency_key_reused' ? 'conflict'
        : e instanceof ApiError && [401, 403, 404].includes(e.status) ? 'denied' : e instanceof ApiError && [400, 409].includes(e.status) ? 'refused' : 'failed')
    } finally { clearTimeout(timeout); lock.current = false; if (mounted.current) setBusy(false) }
  }, [offline, user])

  const disabled = busy || offline || !!retained && notice !== 'uncertain'
  const message = notice === 'refused' && business ? businessProblemMessage(code, lang) : notice ? word(t, 'notice_' + notice) : ''
  return <div className="product-shell enterprise-shell regulatory-review-workspace">
    <EnterpriseChrome session={user} vessel={route.vessel} language={lang} onLanguageChange={setLanguage} onNavigate={href => move(href)} title={title} mainId="regulatory-review-main"
      // DESIGN-02 (no in-page tab rows): the review scopes are sub-pages listed under this screen in the sidebar; inert while a command runs.
      localViews={reviewScopes.map(s => ({ key: s, label: word(t, 'tab_' + s), href: reviewHref(s), current: route.scope === s, disabled: busy }))}/>
    <main id="regulatory-review-main" tabIndex={-1} aria-busy={loading || busy} data-testid="regulatory-review">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span>{t.boundary}</span>}
        actions={route.vessel ? <RefreshButton disabled={offline || busy} onClick={() => { setNotice(''); setReload(n => n + 1) }} label={t.refresh}/> : undefined}/>
      {route.scope === 'TUG' && <AboutNote><p data-state="tug-boundary">{t.tugBoundary}</p></AboutNote>}
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      {message && <div role={notice === 'done' ? 'status' : 'alert'} data-notice={notice}><p>{message}{code && notice !== 'done' && !business ? <> <SystemValue value={code}/></> : null}</p>
        {notice === 'uncertain' && retained && <Button type="button" disabled={busy || offline} onClick={() => void run(retained)}>{t.retry}</Button>}
        {notice === 'conflict' && <Button type="button" variant="outline" onClick={() => { setNotice(''); setReload(n => n + 1) }}>{t.reload}</Button>}</div>}
      {loading && <p role="status">{t.loading}</p>}
      {!loading && error && <div role="alert" data-state={error.status === 403 ? 'forbidden' : 'error'}>
        <p>{error.code === 'invalid_route' ? t.invalidRoute : error.status === 403 ? t.forbidden : error.status === 404 ? t.notFound : error.status === 0 ? t.offline : problemText(error, t.error)}</p>
        {error.code !== 'invalid_route' && <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.retry}</Button>}</div>}
      {!loading && !error && fleet && <FleetReviews fleet={fleet} t={t} language={lang} open={vessel => move(reviewHref(route.scope, vessel))}/>}
      {!loading && route.vessel && <p><Button variant="link" disabled={busy} onClick={() => move(reviewHref(route.scope))}>{operationCopy(lang).backToAll}</Button></p>}
      {!loading && !error && list && !detail && <section aria-label={t.campaign}>
        <p role="status" data-state="empty">{t.noCampaign}</p>
        {list.canManage ? <EnterpriseActions layout="form" aria-label={t.openCampaign}>
          <Button type="button" disabled={disabled} onClick={() => void run(regulatoryReviewApi.create(route.vessel!, route.scope))}>{t.openCampaign}</Button></EnterpriseActions>
          : <p data-state="read-only">{t.cannotManage}</p>}</section>}
      {!loading && !error && detail && <CampaignPanel detail={detail} t={t} disabled={disabled} run={run}/>}
    </main>
  </div>
}

function CampaignPanel({ detail, t, disabled, run }: { detail: ReviewDetail; t: Copy; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const c = detail.campaign
  const [selected, setSelected] = useState<string>(''), [typing, setTyping] = useState(false)
  const item = detail.items.find(i => i.id === selected) ?? null
  const terminal = c.state === 'CLOSED' || c.state === 'CLOSED_WITH_OPEN_ITEMS'
  const openTone = c.untrackedOpenItems > 0 ? 'danger' : c.openItems > 0 ? 'warning' : 'neutral'
  return <section aria-label={t.campaign}>
    <h2>{t.campaign}</h2>
    <p><Badge tone={terminal ? 'neutral' : 'warning'} data-state={c.state}>{word(t, 'state_' + c.state)}</Badge>{' '}
      <Badge tone={openTone} data-open-items={c.openItems}>{t.openItems}: {c.openItems}</Badge>{' '}
      <Badge tone={c.untrackedOpenItems > 0 ? 'danger' : 'neutral'} data-untracked={c.untrackedOpenItems}>{t.untrackedItems}: {c.untrackedOpenItems}</Badge>{' '}
      <Badge tone="neutral">{t.confirmedItems}: {c.confirmedItems}</Badge>{c.staleItems > 0 && <> <Badge tone="warning" data-stale-items={c.staleItems}>{t.staleItems}: {c.staleItems}</Badge></>}</p>
    <p>{t.profileRevision}: {c.profileRevision ?? '—'}{c.profileStale && <> · <Badge tone="warning" data-state="profile-stale">{t.profileStale}</Badge></>}</p>
    {c.blockers.length > 0 && <p>{t.blockers}: {c.blockers.map(b => <code key={b}>{b} </code>)}</p>}
    <h3>{t.ownerMatrix}</h3>
    <table className="regulatory-owner-matrix"><thead><tr><th scope="col">{t.colAuthority}</th><th scope="col">{t.colCategory}</th><th scope="col">{t.openItems}</th>
      <th scope="col">{t.confirmedItems}</th><th scope="col">{t.colOwners}</th></tr></thead>
      <tbody>{detail.ownerMatrix.map(r => <tr key={r.authority} data-authority={r.authority}><td><SystemValue value={r.authority}/></td><td>{word(t, 'cat_' + r.category)}</td>
        <td><Badge tone={r.open > 0 ? 'warning' : 'neutral'}>{r.open}</Badge></td><td>{r.confirmed}</td><td>{r.ownerRoles.map(o => <code key={o}>{o} </code>)}</td></tr>)}</tbody></table>
    <h3>{t.itemsTitle}</h3>
    <table className="regulatory-review-items"><thead><tr><th scope="col">{t.colSubject}</th><th scope="col">{t.colCategory}</th><th scope="col">{t.colVerdict}</th>
      <th scope="col">{t.colIssue}</th><th scope="col">{t.blockers}</th></tr></thead>
      <tbody>{detail.items.map(i => <tr key={i.id} data-item={i.subjectKey} data-kind={i.kind}>
        <td><label><input type="radio" name="review-item" value={i.id} checked={selected === i.id} disabled={!detail.canReview || terminal} onChange={() => leaveThen(() => setSelected(i.id))}/>
          <SystemValue value={i.subjectKey}/></label>{i.candidateUnverified && <> <Badge tone="warning">{t.candidate}</Badge></>}</td>
        <td>{word(t, 'cat_' + i.authorityCategory)}</td>
        <td><VerdictBadge verdict={i.effectiveVerdict} t={t}/>{i.stale && <> <Badge tone="warning" data-state="stale">{t.stale}</Badge></>}</td>
        <td>{i.trackedIssueId ? <SystemValue value={i.trackedIssueId}/> : '—'}</td>
        <td>{i.blockers.map(b => <code key={b}>{b} </code>)}</td></tr>)}</tbody></table>
    {!terminal && (detail.canReview ? item ? <VerdictForm onDirty={setTyping} key={item.id + item.version} campaign={c.id} item={item} detail={detail} t={t} disabled={disabled} run={run} cancel={() => leaveThen(() => setSelected(''))}/>
      : <p data-state="select-item">{t.selectItem}</p> : <p data-state="not-reviewer">{t.notReviewer}</p>)}
    {!terminal && detail.canManage && <CloseForm unsaved={typing} detail={detail} t={t} disabled={disabled} run={run}/>}
  </section>
}

function VerdictForm({ campaign, item, detail, t, disabled, run, cancel, onDirty }: { onDirty: (value: boolean) => void; cancel: () => void; campaign: string; item: ReviewItem; detail: ReviewDetail; t: Copy; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const grants = detail.reviewerAuthorities
  const [authority, setAuthority] = useState(grants.length === 1 ? grants[0].id : '')
  const grant = grants.find(g => g.id === authority)
  const [verdict, setVerdict] = useState<ReviewVerdict>('REVIEW_REQUIRED'), [label, setLabel] = useState(item.sourceAuthority ?? item.candidateAuthority ?? '')
  const [owner, setOwner] = useState<string>(item.ownerRole), [reference, setReference] = useState(item.sourceReference ?? ''), [edition, setEdition] = useState(item.sourceEdition ?? '')
  const [issue, setIssue] = useState(item.trackedIssueId ?? ''), [note, setNote] = useState('')
  // What was typed is asked for before another item is chosen or the page is left.
  const typed = note !== '' || verdict !== 'REVIEW_REQUIRED' || issue !== (item.trackedIssueId ?? '') || reference !== (item.sourceReference ?? '') || edition !== (item.sourceEdition ?? ''), leaving = useLeaveGuard(typed)
  useEffect(() => { onDirty(typed); return () => onDirty(false) }, [typed, onDirty])
  const confirming = verdict === 'CONFIRMED' || verdict === 'NOT_APPLICABLE_CONFIRMED'
  const check = useFormRules([(!grant || confirming && (!grant.qualificationVerified || item.stale)) && openField('review-authority', t.reviewer, grant ? 'invalid' : 'required'),
    confirming && !label && openField('review-label', t.fieldAuthority), confirming && owner === 'UNASSIGNED' && openField('review-owner', t.fieldOwner),
    confirming && item.sourceId === null && !reference.trim() && openField('review-reference', t.fieldReference), confirming && item.sourceId === null && !edition.trim() && openField('review-edition', t.fieldEdition),
    !confirming && !issue.trim() && openField('review-issue', t.fieldIssue), note.trim().length < 10 && openField('review-note', t.fieldNote, note.trim() ? 10 : 'required')])
  const blank = (v: string) => v.trim() === '' ? null : v.trim()
  // QA-007: New of the grid opens the campaign of a vessel; its verdict and close forms are steps of an existing campaign.
  return <RecordForm columns newRecord={false} label={t.review} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" noValidate aria-label={t.review} onSubmit={e => { e.preventDefault(); if (!disabled && check.pass()) void run(regulatoryReviewApi.verdict(campaign, item, authority,
    { verdict, sourceAuthority: blank(label), ownerRole: owner, sourceReference: blank(reference), sourceEdition: blank(edition), trackedIssueId: blank(issue), note: note.trim() })) }}>
    <RecordFormSection columns title={<>{t.review}: <SystemValue value={item.subjectKey}/></>}>
    {grant && !grant.qualificationVerified && <p role="note" className="form-section__note" data-state="unqualified">{t.unqualified}</p>}
    <EnterpriseField required htmlFor="review-authority" label={t.reviewer}>
    <select id="review-authority" {...check.field('review-authority')} required value={authority} onChange={e => setAuthority(e.target.value)}>
      <option value="">—</option>{grants.map(g => <option key={g.id} value={g.id}>{g.sourceAuthorities.join(', ')}</option>)}</select>{check.error('review-authority')}</EnterpriseField>
    <fieldset className="form-choices enterprise-form-full"><legend>{t.fieldVerdict}</legend>
      {reviewVerdicts.map(v => <label key={v}><input type="radio" name="review-verdict" value={v} checked={verdict === v}
        disabled={(v === 'CONFIRMED' || v === 'NOT_APPLICABLE_CONFIRMED') && (!grant?.qualificationVerified || item.stale)} onChange={() => setVerdict(v)}/>{word(t, 'verdict_' + v)}</label>)}
    </fieldset>
    <EnterpriseField htmlFor="review-label" label={t.fieldAuthority}>
    <select id="review-label" {...check.field('review-label')} value={label} onChange={e => setLabel(e.target.value)}><option value="">—</option>
      {reviewAuthorities.map(a => <option key={a} value={a} disabled={confirming && !grant?.sourceAuthorities.includes(a)}>{a}</option>)}</select>{check.error('review-label')}</EnterpriseField>
    <EnterpriseField htmlFor="review-owner" label={t.fieldOwner}>
    <select id="review-owner" {...check.field('review-owner')} value={owner} onChange={e => setOwner(e.target.value)}>{reviewOwnerRoles.map(o => <option key={o} value={o}>{o}</option>)}</select>{check.error('review-owner')}</EnterpriseField>
    {item.sourceId === null && <>
      <EnterpriseField htmlFor="review-reference" label={t.fieldReference}><input id="review-reference" {...check.field('review-reference')} maxLength={200} value={reference} onChange={e => setReference(e.target.value)}/>{check.error('review-reference')}</EnterpriseField>
      <EnterpriseField htmlFor="review-edition" label={t.fieldEdition}><input id="review-edition" {...check.field('review-edition')} maxLength={80} value={edition} onChange={e => setEdition(e.target.value)}/>{check.error('review-edition')}</EnterpriseField></>}
    <EnterpriseField htmlFor="review-issue" label={t.fieldIssue}><input id="review-issue" {...check.field('review-issue')} maxLength={64} value={issue} onChange={e => setIssue(e.target.value)}/>{check.error('review-issue')}</EnterpriseField>
    <EnterpriseField required size="full" htmlFor="review-note" label={t.fieldNote}>
    <textarea id="review-note" required minLength={10} maxLength={2000} {...check.field('review-note', 'review-note-hint')} value={note} onChange={e => setNote(e.target.value)}/>
    <small id="review-note-hint">{t.noteHint}</small>{check.error('review-note')}</EnterpriseField></RecordFormSection>
    <RecordFormActions sticky label={t.review} problems={check.shown} start={<Button type="button" variant="outline" onClick={cancel}>{patternText('entity.cancel')}</Button>} submit={<Button type="submit" disabled={disabled}>{t.record}</Button>}/>
  </form>{leaving}</RecordForm>
}

function CloseForm({ detail, t, disabled, run, unsaved }: { unsaved: boolean; detail: ReviewDetail; t: Copy; disabled: boolean; run: (c: Command) => Promise<void> }) {
  const c = detail.campaign
  const [outcome, setOutcome] = useState<typeof closeOutcomes[number]>(c.openItems > 0 ? 'CLOSED_WITH_OPEN_ITEMS' : 'CLOSED'), [reason, setReason] = useState('')
  const allowed = (o: string) => o === 'CLOSED' ? c.openItems === 0 : c.openItems > 0 && c.untrackedOpenItems === 0
  const steps = useSavedSteps(unsaved), check = useFormRules([reason.trim().length < 10 && openField('review-close-reason', t.closeReason, reason.trim() ? 10 : 'required')])
  return <RecordForm columns newRecord={false} label={t.close} errors={check.shown} errorAttempt={check.attempt}><form className="form-sheet" noValidate aria-label={t.close} onSubmit={e => { e.preventDefault(); if (allowed(outcome) && !disabled && !unsaved && check.pass()) void run(regulatoryReviewApi.close(c, outcome, reason.trim())) }}>
    <RecordFormSection columns title={t.close}>
    <fieldset className="form-choices enterprise-form-full"><legend>{t.outcome}</legend>
      {closeOutcomes.map(o => <label key={o}><input type="radio" name="review-outcome" value={o} checked={outcome === o} disabled={!allowed(o)} onChange={() => setOutcome(o)}/>{word(t, 'state_' + o)}</label>)}
    </fieldset>
    <EnterpriseField required size="full" htmlFor="review-close-reason" label={t.closeReason}>
    <textarea id="review-close-reason" required minLength={10} maxLength={2000} {...check.field('review-close-reason', 'review-close-hint')} value={reason} onChange={e => setReason(e.target.value)}/>
    <small id="review-close-hint">{t.closeHint}</small>{check.error('review-close-reason')}</EnterpriseField></RecordFormSection>
    <EnterpriseActions layout="form" aria-label={t.close}>{steps.reason}<Button type="submit" disabled={disabled || !allowed(outcome)} {...steps.step()}>{t.close}</Button></EnterpriseActions>
  </form></RecordForm>
}

// OP-04: every review campaign of the scope across the reader's vessels. A row opens its vessel, which shows that vessel's latest campaign;
// New leads to a vessel where a campaign may be opened (the server's canWrite per vessel). Open item counts are the server's, never derived.
function FleetReviews({ fleet, t, language, open }: { fleet: ReviewList; t: Copy; language: AppLocale; open: (vessel: string) => void }) {
  const o = operationCopy(language)
  const columns: GridColumn<ReviewListItem>[] = [
    { key: 'state', header: t.campaign, value: r => r.state, cell: r => <Badge tone={r.closedAt ? 'neutral' : 'warning'} data-state={r.state}>{word(t, 'state_' + r.state)}</Badge>,
      filter: { kind: 'select', options: [...new Set(fleet.items.map(r => r.state))].map(s => ({ value: s, label: word(t, 'state_' + s) })) } },
    { key: 'open', header: t.openItems, value: r => r.openItems, sortable: true, align: 'end' },
    { key: 'untracked', header: t.untrackedItems, value: r => r.untrackedOpenItems, sortable: true, align: 'end' },
    { key: 'confirmed', header: t.confirmedItems, value: r => r.confirmedItems, sortable: true, align: 'end' },
    { key: 'createdAt', header: o.savedAt, value: r => r.createdAt, sortable: true, cell: r => <DateTimeText value={r.createdAt}/> },
  ]
  return <section aria-label={t.campaign}>
    <OperationGrid id="regulatory-review" label={t.campaign} language={language} rows={fleet.items} vessels={fleet.vessels} columns={columns}
      rowLabel={r => `${r.vesselCode} ${word(t, 'state_' + r.state)}`} truncated={fleet.hasMore} emptyText={t.noCampaign}
      onOpen={r => open(r.vesselId)} onNew={vessel => open(vessel)}/>
  </section>
}
