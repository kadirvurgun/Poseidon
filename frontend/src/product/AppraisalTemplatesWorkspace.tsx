import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { DateTimeText } from '../components/DateTimeText'
import { DefinitionGrid } from '../components/patterns'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { FormActionBar } from '../components/patterns'
import { StateMessage } from '../components/ui/state-message'
import type { Session } from './api'
import { appraisalTemplateApi, emptyTemplate, templateReasoned, templateStates, type Template, type TemplateContent, type TemplateList } from './crew-appraisal-api'
import { Mark, Missing } from './crew-appraisal-view'
import { appraisalCopy, refusals, stateWord, wordsOf, type Words } from './crew-appraisal-words'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterpriseActions, EnterprisePageHeader } from './EnterprisePatterns'
import { useOffline, usePageRoute } from './follow-up-view'
import { Facts, hrCopy, HrNotice, HrState, useHrCommand, useHrData, type HrCopy } from './hr-shared'
import { isGuid } from './identifiers'
import { RecordHead } from './OperationRecordView'
import { PersonRef } from './person-directory'
import { Choice, StepForm, TextInput } from './record-form'
import { useSession } from './record-session'

// NP-11 B: the appraisal templates of the company. A draft is written by one person and approved by another; an approved version is never edited, a
// change is a new version of the same code.
const base = '/app/appraisal-templates', inside = /^\/app\/appraisal-templates\/?(?:\?|$)/
type Route = { record: string | null; edit: boolean; from: string | null; invalid: boolean }
function readRoute(location: { pathname: string; search: string }): Route {
  const params = new URLSearchParams(location.search), record = params.get('record'), mode = params.get('mode'), from = params.get('from'), bad: Route = { record: null, edit: false, from: null, invalid: true }
  if (location.pathname.replace(/\/$/, '') !== base || [...params.keys()].some(k => !['record', 'mode', 'from'].includes(k) || params.getAll(k).length > 1)) return bad
  if (record !== null && record !== 'new' && !isGuid(record) || mode !== null && (mode !== 'edit' || !record || record === 'new') || from !== null && (record !== 'new' || !isGuid(from))) return bad
  return { record: record?.toLowerCase() ?? null, edit: mode === 'edit', from: from?.toLowerCase() ?? null, invalid: false }
}
const href = (id: string, extra = '') => `${base}?record=${id}${extra}`

export function AppraisalTemplatesWorkspace() {
  const [language, setLanguage] = useAppLanguage(), c = appraisalCopy[language], w = wordsOf(language), t = hrCopy[language], offline = useOffline(), user = useSession()
  const [route, go] = usePageRoute(inside, readRoute)
  useEffect(() => { document.title = `POSEIDON · ${c.templatesTitle}` }, [c.templatesTitle])
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={c.templatesTitle} mainId="appraisal-templates-main"/>
    <main id="appraisal-templates-main" tabIndex={-1} className="record-page" data-testid="appraisal-templates">
      <EnterprisePageHeader eyebrow={t.eyebrow} title={c.templatesTitle} description={c.templatesIntro}/>{offline && <p role="status" data-state="OFFLINE">{t.offline}</p>}
      {route.invalid ? <StateMessage kind="not-found" title={t.notFound}/>
        : route.record ? <TemplatePage key={route.record + route.from} language={language} w={w} user={user} offline={offline} route={route} go={go}/> : <Templates language={language} w={w} go={go}/>}
    </main>
  </div>
}

function Templates({ language, w, go }: { language: Locale; w: Words; go: (href: string) => void }) {
  const t = hrCopy[language], [reload, setReload] = useState(0), [state, setState] = useState(''), list = useHrData<TemplateList>(`templates:${reload}`, signal => appraisalTemplateApi.list(signal)), data = list.data
  if (!data) return <HrState t={t} loading={list.loading} error={list.error} retry={() => setReload(n => n + 1)}/>
  return <section aria-label={w('templatesTitle')}>{data.truncated && <p role="note" data-state="truncated">{t.truncated}</p>}
    <DefinitionGrid id="appraisal-templates" label={w('templatesTitle')} language={language} rows={data.items.filter(x => !state || x.state === state)} rowKey={x => x.id} onSelect={id => go(href(id))}
      titleHeader={w('templateName')} rowTitle={x => x.title ?? x.code} rowMeta={x => `${x.code} · ${x.versionNo}`} empty={data.items.length === 0 ? <StateMessage kind="empty" title={t.empty}/> : undefined}
      categories={[{ key: '', label: t.all }, ...templateStates.map(s => ({ key: s, label: stateWord(w, s) }))]} category={state} onCategory={setState}
      columns={[{ key: 'versionNo', header: w('versionNo'), cell: x => x.versionNo, value: x => x.versionNo, align: 'end' }, { key: 'questions', header: w('questions'), cell: x => x.questions, value: x => x.questions, align: 'end' },
        { key: 'ranks', header: t.f_rank, cell: x => x.allRanks ? w('allRanks') : x.ranks.length > 0 ? x.ranks.join(', ') : t.notRecorded }, { key: 'state', header: w('status'), cell: x => <Mark w={w} state={x.state}/>, value: x => stateWord(w, x.state) }]}
      commands={[...(data.canWrite ? [{ key: 'new', kind: 'new' as const, run: () => go(href('new')) }] : []), { key: 'edit', kind: 'edit', hidden: x => !x.canEdit, run: ([x]) => go(href(x.id, '&mode=edit')) },
        { key: 'withdraw', kind: 'delete', selection: 'one', label: w('a_WITHDRAW'), hidden: x => !x.canWithdraw, run: ([x]) => go(href(x.id)) }]}/>
  </section>
}

function TemplatePage({ language, w, user, offline, route, go }: { language: Locale; w: Words; user: Session | null; offline: boolean; route: Route; go: (href: string) => void }) {
  const t = useMemo(() => refusals(language), [language]), fresh = route.record === 'new', source = fresh ? route.from : route.record, [reload, setReload] = useState(0), again = () => setReload(n => n + 1)
  const data = useHrData<Template | null>(`${source}:${reload}`, signal => source ? appraisalTemplateApi.read(source, signal) : Promise.resolve(null)), item = data.data
  const rights = useHrData<TemplateList>('rights', signal => appraisalTemplateApi.list(signal)).data
  const done = useCallback((id: string, to?: (id: string) => string) => { setReload(n => n + 1); if (to) go(to(id)) }, [go, setReload])
  const cmd = useHrCommand(user, offline, done, appraisalTemplateApi.send), disabled = offline || cmd.busy, nav = { back: base, go }
  if (data.loading || data.error || source && !item) return <><RecordHead language={language} nav={nav} title={w('template')}/><HrState t={t} loading={data.loading} error={data.error} retry={again}/></>
  const editing = fresh || route.edit && item?.canSave === true
  return <article aria-label={w('template')}>
    <RecordHead language={language} nav={nav} title={fresh || !item ? w('template') : item.content.title ?? item.code} edit={!editing && item?.canSave ? () => go(href(item.id, '&mode=edit')) : null}
      badges={!fresh && item && <><Mark w={w} state={item.state}/><Badge tone="neutral">{w('versionNo')} {item.versionNo}</Badge></>}
      actions={!fresh && item && rights?.canWrite && ['APPROVED', 'SUPERSEDED', 'WITHDRAWN'].includes(item.state) && <Button type="button" size="sm" variant="outline" onClick={() => go(href('new', '&from=' + item.id))}>{w('newVersion')}</Button>}/>
    <HrNotice t={t} cmd={cmd} offline={offline} reload={again}/>
    {editing ? <TemplateForm key={item?.version ?? 'new'} language={language} onCancel={() => go(fresh || !item ? route.from ? href(route.from) : base : href(item.id))} w={w} t={t} code={item?.code ?? null} content={item?.content ?? emptyTemplate} disabled={disabled}
      onSave={(code, value) => void cmd.run(fresh || !item ? appraisalTemplateApi.create(code, value) : appraisalTemplateApi.save(item, value), id => href(id))}/>
      : item && <TemplateView language={language} w={w} t={t} item={item} disabled={disabled} self={user?.actorId ?? null} run={c => void cmd.run(c)}/>}
  </article>
}

function TemplateView({ language, w, t, item, disabled, self, run }: { language: Locale; w: Words; t: HrCopy; item: Template; disabled: boolean; self: string | null; run: (command: ReturnType<typeof appraisalTemplateApi.step>) => void }) {
  const person = (id: string) => <PersonRef id={id} self={self} locale={language}/>, c = item.content
  const approved: [string, ReactNode][] = item.approvedBy && item.approvedAt ? [[w('st_APPROVED'), <span key="a">{person(item.approvedBy)} · <DateTimeText value={item.approvedAt}/></span>]] : []
  return <>
    <Facts items={[[t.f_code, <bdi key="c">{item.code}</bdi>], [w('basis'), c.basis ?? t.notRecorded], [t.f_rank, c.allRanks ? w('allRanks') : c.ranks.join(', ') || t.notRecorded], [w('overall'), w(c.overall === 'AVERAGE' ? 'ov_AVERAGE' : 'ov_NOT_USED')],
      [w('createdBy'), <span key="b">{person(item.createdBy)} · <DateTimeText value={item.createdAt}/></span>], ...approved]}/>
    <Missing w={w} missing={item.missing}/>
    {item.steps.map(s => <StepForm key={s + item.version} name={s} label={w('a_' + s)} reason={templateReasoned.includes(s) ? t.f_reason : null} reasonHint={t.reasonHint} disabled={disabled} blocked={s === 'SUBMIT' && item.missing.length > 0}
      onRun={reason => run(appraisalTemplateApi.step(item, s, reason))}/>)}
    <section aria-label={w('scale')}><h3>{w('scale')}</h3>{c.scale.length === 0 ? <p>{t.notRecorded}</p> : <ul className="record-list">{c.scale.map(s => <li key={s.value}><strong>{s.value}</strong> · {s.label ?? t.notRecorded}</li>)}</ul>}</section>
    {c.sections.map(s => <section key={s.code} aria-label={s.title ?? s.code}><h3>{s.title ?? t.notRecorded}</h3><ul className="record-list">{c.questions.filter(q => q.section === s.code).map(q => <li key={q.code} data-question={q.code}>
      <p className="record-text">{q.text ?? t.notRecorded}</p><small>{w(q.required ? 'required' : 'optional')}</small></li>)}</ul></section>)}
    <details><summary>{w('history')}</summary><ul className="record-list">{item.history.map(h => <li key={h.revision}>{w('a_' + h.action)} · {person(h.actorId)} · <DateTimeText value={h.savedAt}/>{h.reason && <p className="record-text">{h.reason}</p>}</li>)}</ul></details>
  </>
}

// The next free short key of a section or question. An answer points to it, so it never changes inside a template.
const nextKey = (prefix: string, used: string[]) => { let n = used.length + 1; while (used.includes(prefix + n)) n++; return prefix + n }
const scaleValues = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 0]
function TemplateForm({ language, w, t, code: given, content, disabled, onCancel, onSave }: { language: Locale; w: Words; t: HrCopy; code: string | null; content: TemplateContent; disabled: boolean; onCancel: () => void; onSave: (code: string, content: TemplateContent) => void }) {
  const [v, setV] = useState(content), [code, setCode] = useState(given), [ranks, setRanks] = useState<string | null>(content.ranks.join('\n') || null), set = (next: Partial<TemplateContent>) => setV(old => ({ ...old, ...next }))
  const save = () => { if (code) onSave(code, { ...v, ranks: v.allRanks ? [] : [...new Set((ranks ?? '').split('\n').map(r => r.trim()).filter(Boolean))] }) }
  return <form className="entry-form" aria-label={w('template')} onSubmit={e => { e.preventDefault(); save() }}>
    <fieldset disabled={disabled}><legend>{w('template')}</legend>
      <div className="entry-form__columns"><TextInput label={t.f_code} value={code} onChange={setCode} max={32} required disabled={given !== null} hint={t.codeHint}/><TextInput label={w('templateName')} value={v.title} onChange={title => set({ title })} max={200}/></div>
      <TextInput label={w('basis')} value={v.basis} onChange={basis => set({ basis })} area/>
      <label className="entry-form__check"><input type="checkbox" checked={v.allRanks} onChange={e => set({ allRanks: e.target.checked })}/><span>{w('allRanks')}</span></label>{!v.allRanks && <TextInput label={w('ranks')} value={ranks} onChange={setRanks} area/>}
      <label className="entry-form__check"><input type="checkbox" checked={v.overall === 'AVERAGE'} onChange={e => set({ overall: e.target.checked ? 'AVERAGE' : 'NONE' })}/><span>{w('ov_AVERAGE')}</span></label></fieldset>
    <fieldset disabled={disabled} data-testid="template-scale"><legend>{w('scale')}</legend>
      {v.scale.map((s, i) => { const patch = (next: object) => set({ scale: v.scale.map((o, j) => j === i ? { ...o, ...next } : o) })
        return <div key={i} className="entry-form__columns"><Choice label={w('scaleValue')} value={String(s.value)} empty={t.choose} required options={[...new Set([...scaleValues, s.value])].filter(n => n === s.value || !v.scale.some(x => x.value === n)).sort((a, b) => a - b).map(n => [String(n), String(n)])}
          onChange={x => { if (x !== null) patch({ value: Number(x) }) }}/>
          <TextInput label={w('scaleLabel')} value={s.label} onChange={label => patch({ label })} max={200}/><Button type="button" size="sm" variant="outline" onClick={() => set({ scale: v.scale.filter((_, j) => j !== i) })}>{w('remove')}</Button></div> })}
      <EnterpriseActions aria-label={w('scale')}><Button type="button" size="sm" variant="outline" disabled={v.scale.length >= 10} onClick={() => set({ scale: [...v.scale, { value: scaleValues.find(n => !v.scale.some(s => s.value === n)) ?? 0, label: null }] })}>{w('add')}</Button></EnterpriseActions></fieldset>
    {v.sections.map(s => <fieldset key={s.code} disabled={disabled} data-section={s.code}><legend>{s.title ?? w('section')}</legend>
      <TextInput label={w('section')} value={s.title} onChange={title => set({ sections: v.sections.map(x => x.code === s.code ? { ...x, title } : x) })} max={200}/>
      {v.questions.filter(q => q.section === s.code).map(q => { const patch = (next: object) => set({ questions: v.questions.map(x => x.code === q.code ? { ...x, ...next } : x) })
        return <div key={q.code} className="entry-form" data-question={q.code}><TextInput label={w('question')} value={q.text} onChange={text => patch({ text })} area/>
          <label className="entry-form__check"><input type="checkbox" checked={q.required} onChange={e => patch({ required: e.target.checked })}/><span>{w('required')}</span></label>
          <EnterpriseActions aria-label={w('question')}><Button type="button" size="sm" variant="outline" onClick={() => set({ questions: v.questions.filter(x => x.code !== q.code) })}>{w('remove')}</Button></EnterpriseActions></div> })}
      <EnterpriseActions aria-label={s.title ?? w('section')}><Button type="button" size="sm" variant="outline" disabled={v.questions.length >= 100}
        onClick={() => set({ questions: [...v.questions, { code: nextKey('Q', v.questions.map(q => q.code)), section: s.code, text: null, required: true }] })}>{w('addQuestion')}</Button>
        <Button type="button" size="sm" variant="outline" onClick={() => set({ sections: v.sections.filter(x => x.code !== s.code), questions: v.questions.filter(q => q.section !== s.code) })}>{w('removeSection')}</Button></EnterpriseActions></fieldset>)}
    <EnterpriseActions align="start" aria-label={w('addSection')}><Button type="button" variant="outline" disabled={disabled || v.sections.length >= 20} onClick={() => set({ sections: [...v.sections, { code: nextKey('S', v.sections.map(s => s.code)), title: null }] })}>{w('addSection')}</Button></EnterpriseActions>
    {/* PO6-D form action standard: Cancel · Save at the bottom right; "Add section" belongs to the form body, not to its action bar. */}
    <FormActionBar language={language} label={w('template')} onCancel={onCancel} saveDisabled={disabled || !code?.trim()}/>
  </form>
}
