import { localizedText } from '../i18n/messages'
import { useAppLanguage, type Locale as AppLocale } from '../i18n'
import { useCallback, useEffect, useState } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { EnterpriseChrome } from './EnterpriseChrome'
import { ApiError, session as readSession, type Session } from './api'
import { isGuid } from './identifiers'
import { decodeRiskTemplate, emptyTemplate, failureKind, freezeRiskCommand, riskApi, riskWorkTypes, sendRiskCommand, splitList, textOrNull,
  type RiskAttempt, type RiskMethod, type RiskMethodContent, type RiskMethodList, type RiskTemplateContent, type RiskTemplateDetail, type RiskTemplatePage } from './risk-api'
import { RiskBanner, RiskField, RiskReason, RiskState, reasonValid, riskCopy, type RiskCopy, type RiskIssue } from './RiskWorkspaceParts'
import './risk-workspace.css'
import { SystemValue } from '../components/CodeLabel'
import { codeLabel } from '../lib/code-label'
import { RequestProblemNotice } from './RequestProblemNotice'
import { presentTitle } from '../lib/synthetic-text'
import { navigateTo } from './app-navigation';
import { ConfirmAction, DefinitionGrid, DefinitionPanel, FormActionBar, matchesSearch, patternText } from '../components/patterns'
import { formatDay, formatInstant } from '../lib/datetime'

// DEV-106 / T-RISK2-002 risk-template-library screen (18.01 row 107; 50.01 Rev3 §3-4).
// Publication is a separate HSEQ human record; superseded revisions stay listed.
export function readTemplateRoute(location: { pathname: string; search: string }) {
  if (!/^\/app\/risk-template-library\/?$/.test(location.pathname)) return { id: null as string | null, invalid: true }
  const id = new URLSearchParams(location.search).get('id')
  return { id: id && isGuid(id.toLowerCase()) ? id.toLowerCase() : null, invalid: false }
}

type Loaded = { user: Session; page: RiskTemplatePage; detail?: RiskTemplateDetail; methods: RiskMethodList | null }
export type Draft = { id: string; code: string; revision: number | null; version: number | null; content: RiskTemplateContent }

export function RiskTemplateLibraryWorkspace() {
  const [language, setLanguage] = useAppLanguage()
  const [route, setRoute] = useState(() => readTemplateRoute(window.location))
  useEffect(() => { const pop = () => setRoute(readTemplateRoute(window.location)); window.addEventListener('popstate', pop); return () => window.removeEventListener('popstate', pop) }, [])
  const navigate = useCallback((target: string) => {
    if (target !== '/app' && !target.startsWith('/app/') || /[\\\p{Cc}]/u.test(target)) return
    if (/^\/app\/risk-template-library(?:\/|$|\?)/.test(target)) { window.history.pushState(null, '', target); setRoute(readTemplateRoute(window.location)) }
    else navigateTo(target)
  }, [])
  return <TemplateSurface route={route} language={language} onLanguage={setLanguage} onNavigate={navigate}/>
}

function TemplateSurface({ route, language, onLanguage, onNavigate }: { route: { id: string | null; invalid: boolean }; language: AppLocale; onLanguage: (v: AppLocale) => void; onNavigate: (href: string) => void }) {
  const t = riskCopy[language], title = localizedText(language, 'pairs.m_c086860d120fa851')
  const [loaded, setLoaded] = useState<Loaded | null>(null), [failed, setFailed] = useState<ApiError | null>(null), [attempt, setAttempt] = useState(0)
  const [draft, setDraft] = useState<Draft | null>(null), [methodDraft, setMethodDraft] = useState(false), [issue, setIssue] = useState<RiskIssue>(null)
  const [busy, setBusy] = useState(false), [pending, setPending] = useState<RiskAttempt | null>(null), [offline, setOffline] = useState(typeof navigator !== 'undefined' && navigator.onLine === false)
  useEffect(() => { const on = () => setOffline(false), off = () => setOffline(true); window.addEventListener('online', on); window.addEventListener('offline', off)
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off) } }, [])
  useEffect(() => {
    const controller = new AbortController()
    ;(async () => {
      const [user, page, methods] = await Promise.all([readSession(controller.signal), riskApi.templates(0, controller.signal), riskApi.methods(controller.signal).catch(() => null)])
      const detail = route.id ? await riskApi.template(route.id, controller.signal) : undefined
      return { user, page, detail, methods }
    })().then(value => { if (!controller.signal.aborted) { setFailed(null); setLoaded(value) } })
      .catch(error => { if (!controller.signal.aborted) setFailed(error instanceof ApiError ? error : new ApiError(0, 'network')) })
    return () => controller.abort()
  }, [route.id, attempt])
  const reload = () => { setFailed(null); setIssue(null); setPending(null); setDraft(null); setMethodDraft(false); setAttempt(n => n + 1) }
  const execute = async (frozen: RiskAttempt, method = false) => {
    if (!loaded?.user.csrfToken) return
    setBusy(true); setPending(frozen); setIssue(null)
    try {
      const saved = await sendRiskCommand<unknown>(frozen, loaded.user.csrfToken, new AbortController().signal)
      setPending(null); setDraft(null); setMethodDraft(false)
      if (!method) { const detail = decodeRiskTemplate(saved); onNavigate('/app/risk-template-library?id=' + detail.id) }
      setAttempt(n => n + 1)
    } catch (error) { const kind = failureKind(error); setIssue(kind); if (kind !== 'offline') setPending(null) }
    finally { setBusy(false) }
  }
  const command = (method: 'POST' | 'PUT', path: string, body: unknown, isMethod = false) => execute(freezeRiskCommand(method, path, body, 'tenant'), isMethod)
  const detail = loaded?.detail
  // DESIGN-D4: the shared shell wrapper (layout, rail and U-12 table rules apply only inside .product-shell/.enterprise-shell).
  return <div className="product-shell enterprise-shell">
    <EnterpriseChrome session={loaded?.user ?? null} language={language} onLanguageChange={onLanguage} onNavigate={onNavigate} title={title} mainId="risk-template-main"/>
    <main id="risk-template-main" tabIndex={-1} className="risk-workspace">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={title} description={<span className="risk-gate-notice">{t.gateNotice}</span>}
        actions={loaded?.page.canWrite && !draft && !offline ? <Button onClick={() => setDraft({ id: crypto.randomUUID(), code: '', revision: null, version: null, content: emptyTemplate() })}>{t.newTemplate}</Button> : undefined}/>
      {offline && <RiskBanner issue="offline" t={t}/>}
      {pending && issue === 'offline' && <Button variant="outline" disabled={busy || offline} onClick={() => execute(pending)}>{t.retry}</Button>}
      <RiskBanner issue={issue === 'offline' ? null : issue} t={t} onReload={reload}/>
      {route.invalid ? <p role="alert">{t.error}</p>
        // U-14: a 503 is a temporary service problem, not "not available with your access"; only a 403 says so.
        : failed ? failed.status === 403 ? <div role="alert" className="risk-banner risk-banner-error"><p>{t.error}</p></div>
          : <div className="risk-banner risk-banner-error"><RequestProblemNotice error={failed} language={language} onRetry={reload}/></div>
        : !loaded ? <p role="status">{t.loading}</p>
        : draft ? <TemplateEditor draft={draft} t={t} busy={busy || offline} onCancel={() => setDraft(null)} onSave={next => next.revision === null
            ? command('POST', 'hse/risk-templates', { id: next.id, templateCode: next.code, content: next.content })
            : command('PUT', 'hse/risk-templates/' + next.id, { revision: next.revision, expectedVersion: next.version, content: next.content })}/>
        : <div className="risk-layout">
            <section className="risk-panel">{loaded.page.items.length === 0 ? <p role="status">{t.templateEmpty}</p> : <ul className="risk-list">{loaded.page.items.map(item =>
              <li key={item.id} aria-current={item.id === route.id ? 'true' : undefined}><Button variant="link" onClick={() => onNavigate('/app/risk-template-library?id=' + item.id)}>{item.templateCode} · {presentTitle(item.title) ?? t.unknown}</Button>
                <RiskState value={item.latestStatus} t={t}/> {item.currentRevision ? <span className="risk-badge risk-badge-recorded">{t.st_CURRENT} r{item.currentRevision}</span> : null}
                <span> {t.suggestionCount.replace('{{count}}', String(item.suggestionCount))}</span></li>)}</ul>}</section>
            {detail && <TemplateDetail detail={detail} t={t} busy={busy || offline} onEdit={revision => setDraft({ id: detail.id, code: detail.templateCode, revision: revision.revision, version: revision.version, content: structuredClone(revision.content) })}
              onCommand={(suffix, body) => command('POST', 'hse/risk-templates/' + detail.id + suffix, body)}/>}
          </div>}
      {loaded && !draft && <MethodsPanel methods={loaded.methods} t={t} busy={busy || offline} open={methodDraft} onOpen={setMethodDraft}
        onCreate={content => command('POST', 'hse/risk-methods', { id: crypto.randomUUID(), content }, true)}
        onUpdate={(m, content) => command('PUT', 'hse/risk-methods/' + m.id, { expectedVersion: m.version, contentHash: m.hash, content }, true)}
        onPublish={(m, reason) => command('POST', 'hse/risk-methods/' + m.id + '/publish', { expectedVersion: m.version, contentHash: m.hash, reason }, true)}/>}
    </main>
  </div>
}

function TemplateDetail({ detail, t, busy, onEdit, onCommand }: { detail: RiskTemplateDetail; t: RiskCopy; busy: boolean; onEdit: (revision: RiskTemplateDetail['revisions'][number]) => void;
  onCommand: (suffix: string, body: unknown) => void }) {
  const [reason, setReason] = useState(''), [effective, setEffective] = useState(''), [suggestion, setSuggestion] = useState('')
  const latest = detail.revisions.find(r => r.revision === detail.latestRevision)!
  const publishedTarget = detail.revisions.find(r => r.effectiveState === 'CURRENT') ?? detail.revisions.find(r => r.status === 'PUBLISHED' || r.status === 'SUPERSEDED')
  const effectiveIso = effective ? new Date(effective).toISOString() : null
  return <section className="risk-panel risk-detail" aria-labelledby="risk-template-title">
    <h2 id="risk-template-title">{detail.templateCode}</h2>
    <p>{t.suggestionCount.replace('{{count}}', String(detail.suggestionCount))}</p>
    {detail.revisions.map(r => <article key={r.revision} className="risk-revision" data-status={r.status}>
      <h3>{t.revision} {r.revision} · <RiskState value={r.status} t={t}/> <RiskState value={r.effectiveState} t={t}/></h3>
      <dl className="risk-facts"><dt>{t.fieldTitle}</dt><dd>{presentTitle(r.content.title) ?? t.unknown}</dd><dt>{t.workType}</dt><dd>{r.content.workType ? codeLabel(r.content.workType) : t.unknown}</dd>
        <dt>{t.vesselKinds}</dt><dd>{r.content.vesselKinds.map(k => codeLabel(k)).join(', ') || t.unknown}</dd><dt>{t.approvalOwner}</dt><dd>{r.content.approvalOwner ?? t.unknown}</dd>
        <dt>{t.effectiveFrom}</dt><dd>{r.effectiveFrom ? formatDay(r.effectiveFrom) : t.unknown}</dd>{r.content.changeReason && <><dt>{t.changeReason}</dt><dd>{r.content.changeReason}</dd></>}</dl>
      <ol>{r.content.hazards.map(h => <li key={h.id}>{h.description}<ul>{h.defaultControls.map(x => <li key={x.id}>{x.description}</li>)}</ul></li>)}</ol>
      {r.blockers.length > 0 && ['DRAFT', 'RETURNED'].includes(r.status) && <ul aria-label={t.blockers}>{r.blockers.map(b => <li key={b}><SystemValue value={b}/></li>)}</ul>}
      <EnterpriseActions>
        {r.canEdit && <Button variant="outline" disabled={busy} onClick={() => onEdit(r)}>{t.edit}</Button>}
        {r.canSubmit && <Button disabled={busy} onClick={() => onCommand('/submit', { revision: r.revision, expectedVersion: r.version, contentHash: r.hash })}>{t.submit}</Button>}
      </EnterpriseActions>
      {r.canPublish && <div className="risk-decision">
        <RiskField label={t.effectiveFrom}><input type="datetime-local" value={effective} onChange={e => setEffective(e.target.value)}/></RiskField>
        <RiskReason value={reason} onChange={setReason} t={t}/>
        <EnterpriseActions>
          <Button disabled={busy || !reasonValid(reason) || !effectiveIso} onClick={() => onCommand('/review', { revision: r.revision, expectedVersion: r.version, contentHash: r.hash, decision: 'PUBLISH', reason, effectiveFrom: effectiveIso })}>{t.publish}</Button>
          <Button variant="outline" disabled={busy || !reasonValid(reason)} onClick={() => onCommand('/review', { revision: r.revision, expectedVersion: r.version, contentHash: r.hash, decision: 'RETURN', reason, effectiveFrom: null })}>{t.returnAction}</Button>
        </EnterpriseActions></div>}
    </article>)}
    {detail.canRevise && <div className="risk-decision"><RiskReason value={reason} onChange={setReason} t={t}/>
      <Button variant="outline" disabled={busy || !reasonValid(reason)} onClick={() => onCommand('/revise', { baseRevision: latest.revision, expectedVersion: detail.version, reason })}>{t.revise}</Button></div>}
    <h3>{t.suggestions}</h3>
    {detail.suggestions.length === 0 ? <p>{t.empty}</p> : <ul>{detail.suggestions.map(s => <li key={s.id} data-status={s.status}>r{s.revision} · {s.text} · {s.status}
      {s.canReview && <span> <Button size="sm" variant="outline" disabled={busy || !reasonValid(reason)} onClick={() => onCommand(`/suggestions/${s.id}/review`, { expectedVersion: s.version, decision: 'ACCEPT', reason })}>{t.accept}</Button>
        <Button size="sm" variant="ghost" disabled={busy || !reasonValid(reason)} onClick={() => onCommand(`/suggestions/${s.id}/review`, { expectedVersion: s.version, decision: 'REJECT', reason })}>{t.reject}</Button></span>}</li>)}</ul>}
    {detail.canSuggest && publishedTarget && <div className="risk-decision">
      <RiskField label={t.suggest}><textarea rows={2} maxLength={4000} value={suggestion} onChange={e => setSuggestion(e.target.value)}/></RiskField>
      <Button disabled={busy || suggestion.trim().length === 0} onClick={() => onCommand('/suggestions', { id: crypto.randomUUID(), revision: publishedTarget.revision, text: suggestion })}>{t.suggest}</Button></div>}
  </section>
}

const hazardWords = {
  tr: { hazard: 'Tehlike', add: 'Tehlike ekle', remove: 'Kaldır', none: 'Henüz tehlike eklenmedi.', consequences: 'Olası sonuçlar (satır başına bir)', controls: 'Varsayılan kontroller (satır başına bir)' },
  en: { hazard: 'Hazard', add: 'Add hazard', remove: 'Remove', none: 'No hazard added yet.', consequences: 'Possible consequences (one per line)', controls: 'Default controls (one per line)' },
} as const
export function TemplateEditor({ draft, t, busy, onCancel, onSave }: { draft: Draft; t: RiskCopy; busy: boolean; onCancel: () => void; onSave: (draft: Draft) => void }) {
  const [state, setState] = useState(draft), [language] = useAppLanguage()
  const c = state.content, hw = hazardWords[language === 'tr' ? 'tr' : 'en']
  const set = (patch: Partial<RiskTemplateContent>) => setState(s => ({ ...s, content: { ...s.content, ...patch } }))
  // UAT-QA-061 (29.12.2026): hazards are rows ("Tehlike ekle"), not a "hazard | consequence | control" text line to type.
  const hazard = (i: number, patch: Partial<RiskTemplateContent['hazards'][number]>) => set({ hazards: c.hazards.map((h, j) => j === i ? { ...h, ...patch } : h) })
  const valid = (state.revision !== null || /^[A-Za-z0-9._-]{1,50}$/.test(state.code)) && c.hazards.every(h => h.description)
  return <section className="risk-panel risk-editor" aria-label={t.edit}>
    {state.revision === null && <RiskField label={t.templateCode}><input value={state.code} maxLength={50} required onChange={e => setState(s => ({ ...s, code: e.target.value }))}/></RiskField>}
    <RiskField label={t.fieldTitle}><input value={c.title ?? ''} maxLength={200} onChange={e => set({ title: textOrNull(e.target.value) })}/></RiskField>
    <RiskField label={t.workType}><select value={c.workType ?? ''} onChange={e => set({ workType: textOrNull(e.target.value) })}><option value="">{t.unknown}</option>{riskWorkTypes.map(w => <option key={w} value={w}>{codeLabel(w)}</option>)}</select></RiskField>
    <fieldset><legend>{t.vesselKinds}</legend>{['SHIP', 'TUG'].map(k => <label key={k} className="risk-check"><input type="checkbox" checked={c.vesselKinds.includes(k)}
      onChange={e => set({ vesselKinds: e.target.checked ? [...c.vesselKinds, k] : c.vesselKinds.filter(x => x !== k) })}/>{codeLabel(k)}</label>)}</fieldset>
    <RiskField label={t.approvalOwner}><input value={c.approvalOwner ?? ''} maxLength={200} onChange={e => set({ approvalOwner: textOrNull(e.target.value) })}/></RiskField>
    <RiskField label={t.changeReason}><textarea rows={2} value={c.changeReason ?? ''} maxLength={1000} onChange={e => set({ changeReason: textOrNull(e.target.value) })}/></RiskField>
    <RiskField label={t.requiredBarriers}><textarea rows={2} value={c.requiredBarriers.join('\n')} onChange={e => set({ requiredBarriers: splitList(e.target.value) })}/></RiskField>
    <RiskField label={t.sourceRefs}><textarea rows={2} value={c.sourceRefs.join('\n')} onChange={e => set({ sourceRefs: splitList(e.target.value) })}/></RiskField>
    <fieldset className="risk-hazard-rows"><legend>{t.hazards}</legend>
      {c.hazards.length === 0 && <p>{hw.none}</p>}
      {c.hazards.map((h, i) => <div key={h.id} className="form-row" role="group" aria-label={`${hw.hazard} ${i + 1}`}>
        <RiskField label={`${hw.hazard} ${i + 1}`}><input maxLength={1000} required value={h.description} aria-invalid={!h.description || undefined} onChange={e => hazard(i, { description: e.target.value })}/></RiskField>
        <RiskField label={hw.consequences}><textarea rows={2} defaultValue={h.consequences.join('\n')} onBlur={e => hazard(i, { consequences: splitList(e.target.value) })}/></RiskField>
        <RiskField label={hw.controls}><textarea rows={2} defaultValue={h.defaultControls.map(x => x.description).join('\n')} onBlur={e => hazard(i, { defaultControls: splitList(e.target.value).map((x, j) =>
          ({ ...(h.defaultControls[j] ?? { id: crypto.randomUUID(), kind: 'EXISTING', ownerRole: null, required: false, barrierRefs: [] }), description: x })) })}/></RiskField>
        <Button type="button" variant="ghost" size="sm" aria-label={`${hw.remove}: ${hw.hazard} ${i + 1}`} onClick={() => set({ hazards: c.hazards.filter((_, j) => j !== i) })}>{hw.remove}</Button>
      </div>)}
      <div><Button type="button" variant="outline" size="sm" onClick={() => set({ hazards: [...c.hazards, { id: crypto.randomUUID(), step: null, description: '', consequences: [], defaultControls: [], barrierRefs: [] }] })}>{hw.add}</Button></div>
    </fieldset>
    {/* PO6-D form action standard: Cancel · Save at the bottom right, fixed to the window while the editor is longer than it. */}
    <FormActionBar language={language} label={t.edit} onCancel={onCancel} onSave={() => onSave(state)} busy={busy} saveDisabled={!valid}/>
  </section>
}

// Matrix configuration: no default is offered. Lines are "CODE label" and cells "L S RESULT RANK".
export function parseMethod(code: string, title: string, likelihoods: string, severities: string, cells: string, sources: string, reason: string): RiskMethodContent {
  const codes = (text: string) => splitList(text).map(line => { const [first, ...rest] = line.split(/\s+/); return { code: first, label: rest.join(' ') || first } })
  return { code: code.trim(), title: title.trim(), likelihoods: codes(likelihoods), severities: codes(severities), sourceRefs: splitList(sources), changeReason: reason,
    cells: splitList(cells).map(line => { const [likelihood = '', severity = '', result = '', rank = ''] = line.split(/\s+/); return { likelihood, severity, result, rank: Number.parseInt(rank, 10) } }) }
}
/** The editor's text form of a saved method (the inverse of parseMethod). */
export function methodForm(content: RiskMethodContent | null) {
  if (!content) return { code: '', title: '', likelihoods: '', severities: '', cells: '', sources: '', reason: '' }
  return { code: content.code, title: content.title, likelihoods: content.likelihoods.map(c => `${c.code} ${c.label}`).join('\n'), severities: content.severities.map(c => `${c.code} ${c.label}`).join('\n'),
    cells: content.cells.map(c => `${c.likelihood} ${c.severity} ${c.result} ${c.rank}`).join('\n'), sources: content.sourceRefs.join('\n'), reason: content.changeReason }
}
type MethodSelection = { id: string | null; mode: 'view' | 'edit' | 'create' }

// UAT2-DEFS-20261207 (PO E2E T02): the risk methods as a definition grid. A draft opens in the side panel; its preparer edits it
// (PUT, same code and revision) and another authorised person publishes it. Nothing is seeded and no default matrix is offered.
function MethodsPanel({ methods, t, busy, open, onOpen, onCreate, onUpdate, onPublish }: { methods: RiskMethodList | null; t: RiskCopy; busy: boolean; open: boolean; onOpen: (open: boolean) => void;
  onCreate: (content: RiskMethodContent) => void; onUpdate: (method: RiskMethod, content: RiskMethodContent) => void; onPublish: (method: RiskMethod, reason: string) => void }) {
  const [selection, setSelection] = useState<MethodSelection | null>(null), [query, setQuery] = useState('')
  if (!methods) return null
  const mode = open ? 'create' : selection?.mode ?? 'view'
  const chosen = open ? null : methods.items.find(m => m.id === selection?.id) ?? null
  const rows = methods.items.filter(m => matchesSearch(query, m.code, m.content.title))
  const close = () => { setSelection(null); onOpen(false) }
  const stage = (m: RiskMethod) => m.status === 'PUBLISHED' ? 'published' as const : m.status === 'DRAFT' ? 'review' as const : 'unknown' as const
  return <section className="risk-panel" aria-labelledby="risk-methods-title"><h2 id="risk-methods-title">{t.methods}</h2>
    {methods.items.length === 0 && <p className="risk-note">{t.methodUnconfigured}</p>}
    <DefinitionGrid id="risk-methods" label={t.methods} rows={rows} total={methods.items.length} rowKey={m => m.id} rowTitle={m => presentTitle(m.content.title) ?? m.code}
      rowMeta={m => `${m.code} · r${m.revision}`} titleHeader={t.fieldTitle} selected={chosen?.id ?? null} onSelect={id => { onOpen(false); setSelection({ id, mode: 'view' }) }}
      search={query} onSearch={setQuery} empty={methods.items.length === 0 ? t.methodUnconfigured : undefined}
      toolbar={methods.canWrite ? <Button variant="outline" disabled={busy} onClick={() => { setSelection(null); onOpen(true) }}>{t.newMethod}</Button> : undefined}
      columns={[{ key: 'status', header: patternText('status'), cell: m => <RiskState value={m.status} t={t}/> },
        { key: 'size', header: t.matrixCells, cell: m => `${m.content.likelihoods.length} × ${m.content.severities.length}` },
        { key: 'saved', header: t.effectiveFrom, cell: m => formatInstant(m.publishedAt ?? m.savedAt) }]}
      panel={mode === 'create' ? <DefinitionPanel title={t.newMethod} stage="draft" onClose={close} testId="risk-method-new">
          <MethodEditor initial={null} t={t} busy={busy} onCancel={close} onSave={onCreate}/></DefinitionPanel>
        : chosen && <DefinitionPanel key={`${chosen.id}:${chosen.version}`} title={presentTitle(chosen.content.title) ?? chosen.code} eyebrow={t.methods} code={`${chosen.code} · r${chosen.revision}`}
            stage={stage(chosen)} onClose={close} testId="risk-method-detail" fourEyes={chosen.status === 'DRAFT'}>
          {mode === 'edit' && chosen.canEdit ? <MethodEditor initial={chosen.content} t={t} busy={busy} onCancel={() => setSelection({ id: chosen.id, mode: 'view' })} onSave={content => onUpdate(chosen, content)}/>
            : <MethodView method={chosen} t={t} busy={busy} onEdit={() => setSelection({ id: chosen.id, mode: 'edit' })} onPublish={reason => onPublish(chosen, reason)}/>}
        </DefinitionPanel>}/>
  </section>
}

function MethodView({ method: m, t, busy, onEdit, onPublish }: { method: RiskMethod; t: RiskCopy; busy: boolean; onEdit: () => void; onPublish: (reason: string) => void }) {
  const [reason, setReason] = useState('')
  const cell = (l: string, s: string) => m.content.cells.find(c => c.likelihood === l && c.severity === s)
  return <>
    <p><RiskState value={m.status} t={t}/> · {formatInstant(m.publishedAt ?? m.savedAt)}</p>
    <table className="config-table risk-method-matrix"><caption className="sr-only">{t.matrixCells}</caption>
      <thead><tr><th scope="col">{t.likelihoodCodes} \ {t.severityCodes}</th>{m.content.severities.map(s => <th key={s.code} scope="col">{s.label} <small>({s.code})</small></th>)}</tr></thead>
      <tbody>{m.content.likelihoods.map(l => <tr key={l.code}><th scope="row">{l.label} <small>({l.code})</small></th>
        {m.content.severities.map(s => { const c = cell(l.code, s.code); return <td key={s.code}>{c ? `${c.result} · ${c.rank}` : t.unknown}</td> })}</tr>)}</tbody></table>
    <dl className="risk-facts"><dt>{t.sourceRefs}</dt><dd>{m.content.sourceRefs.join(', ') || t.unknown}</dd><dt>{t.changeReason}</dt><dd>{m.content.changeReason}</dd></dl>
    {(m.canEdit || m.canPublish) && <div className="risk-decision">
      {m.canEdit && <EnterpriseActions><Button variant="outline" disabled={busy} onClick={onEdit}>{t.edit}</Button></EnterpriseActions>}
      {m.canPublish && <><RiskReason value={reason} onChange={setReason} t={t}/>
        <EnterpriseActions><ConfirmAction label={t.publishMethod} disabled={busy || !reasonValid(reason)} onConfirm={() => onPublish(reason)}/></EnterpriseActions></>}
    </div>}
  </>
}

function MethodEditor({ initial, t, busy, onCancel, onSave }: { initial: RiskMethodContent | null; t: RiskCopy; busy: boolean; onCancel: () => void; onSave: (content: RiskMethodContent) => void }) {
  const [form, setForm] = useState(() => methodForm(initial)), [language] = useAppLanguage()
  const content = parseMethod(form.code, form.title, form.likelihoods, form.severities, form.cells, form.sources, form.reason)
  const complete = content.code && content.title && content.likelihoods.length >= 2 && content.severities.length >= 2 && content.sourceRefs.length > 0 && reasonValid(form.reason) &&
    content.cells.length === content.likelihoods.length * content.severities.length && content.cells.every(c => Number.isInteger(c.rank) && c.rank >= 0 && c.result)
  return <div className="risk-editor">
    {/* The code of a saved draft stays: an edit keeps the same method and revision. */}
    <RiskField label={t.methodCode}><input value={form.code} maxLength={40} readOnly={initial !== null} onChange={e => setForm({ ...form, code: e.target.value })}/></RiskField>
    <RiskField label={t.fieldTitle}><input value={form.title} maxLength={200} onChange={e => setForm({ ...form, title: e.target.value })}/></RiskField>
    <RiskField label={t.likelihoodCodes}><textarea rows={3} value={form.likelihoods} onChange={e => setForm({ ...form, likelihoods: e.target.value })}/></RiskField>
    <RiskField label={t.severityCodes}><textarea rows={3} value={form.severities} onChange={e => setForm({ ...form, severities: e.target.value })}/></RiskField>
    <RiskField label={t.matrixCells}><textarea rows={5} value={form.cells} onChange={e => setForm({ ...form, cells: e.target.value })}/></RiskField>
    <RiskField label={t.sourceRefs}><textarea rows={2} value={form.sources} onChange={e => setForm({ ...form, sources: e.target.value })}/></RiskField>
    <RiskField label={t.changeReason}><textarea rows={2} value={form.reason} onChange={e => setForm({ ...form, reason: e.target.value })}/></RiskField>
    <FormActionBar language={language} label={t.methods} onCancel={onCancel} onSave={() => onSave(content)} busy={busy} saveDisabled={!complete}/>
  </div>
}
