import { useEffect, useState, type MouseEvent } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { Badge } from '../components/ui/badge'
import { StateMessage } from '../components/ui/state-message'
import { fillText } from '../components/manage/manage-copy'
import { ApiError } from './api'
import { parameterApi, type ChangePage, type Inventory } from './parameter-api'
import { companyRuleApi, type CompanyRules } from './company-rule-api'
import { parameterTitle } from './parameter-presentation'
import { ruleCopyOf, ruleWord } from './CompanyRuleParts'

/**
 * UAT5 (PO 020 "Ayarlar merkezi"): "Yayın bekleyen" and "Son değişiklikler" from the existing reads of the two settings sources that
 * have a draft → approval → published life: parameter changes (/parameter-changes, /parameter-inventory) and company rules
 * (/company-rules). Read-only: nothing is approved or published here; each row opens the owning screen, which re-checks every right.
 * A source that cannot be read is shown as UNKNOWN, never as an empty list; a refused source is named as not readable.
 */
export const publicationCopy = localizedCopy('SettingsPublication_tsx_copy')
type Copy = (typeof publicationCopy)['en']

type Source<T> = { state: 'loading' } | { state: 'ok'; data: T } | { state: 'denied' } | { state: 'unknown' }
type Params = { pending: ChangePage; all: ChangePage; inventory: Inventory }
export type Waiting = { id: string; kind: 'parameter' | 'rule'; title: string; status: 'youPrepared' | 'yourDecision' | 'readyToApprove' | 'draftIncomplete'; href: string }
export type Recent = { id: string; kind: 'parameter' | 'rule'; title: string; at: string; revision: number | null; href: string }
const changesHref = '/app/tenant-configuration/changes', rulesHref = '/app/tenant-configuration/rules'
const failedAs = <T,>(error: unknown): Source<T> => ({ state: error instanceof ApiError && error.status === 403 ? 'denied' : 'unknown' })

/** Pending parameter revisions the actor wrote or may decide (the inventory's approval right, never the author's own). */
export function waitingParameters(p: Params, actorId: string | null): Waiting[] {
  return p.pending.items.flatMap(change => {
    const pending = change.pending
    if (!pending || pending.state !== 'IN_REVIEW') return []
    const mine = actorId !== null && pending.authorId.toLowerCase() === actorId.toLowerCase()
    if (!mine && !p.inventory.canApprove) return []
    return [{ id: 'p:' + pending.id, kind: 'parameter' as const, title: parameterTitle(change.key) + (change.scopeLabel ? ` · ${change.scopeLabel}` : ''), status: mine ? 'youPrepared' as const : 'yourDecision' as const, href: changesHref }]
  })
}
/** Draft company rules the actor may approve (server flag) or wrote. */
export function waitingRules(r: CompanyRules, actorId: string | null, name: (kind: string) => string): Waiting[] {
  return r.items.flatMap(rule => {
    if (rule.state !== 'DRAFT') return []
    const mine = actorId !== null && rule.actorId?.toLowerCase() === actorId.toLowerCase()
    if (!rule.canApprove && !mine) return []
    const status = rule.canApprove && !mine ? 'yourDecision' as const : rule.missing.length === 0 ? 'readyToApprove' as const : 'draftIncomplete' as const
    return [{ id: 'r:' + rule.id, kind: 'rule' as const, title: rule.content.title ?? name(rule.kind), status, href: rulesHref }]
  })
}
/** Approved parameter revisions and approved company rules, the latest decision first. */
export function recentChanges(p: Params | null, r: CompanyRules | null, name: (kind: string) => string, limit = 5): Recent[] {
  const params: Recent[] = (p?.all.items ?? []).flatMap(change => [change.current, ...change.scheduled].flatMap(rev => rev?.decision?.outcome === 'APPROVED'
    ? [{ id: 'p:' + rev.id, kind: 'parameter' as const, title: parameterTitle(change.key), at: rev.decision.decidedAt, revision: rev.sequence, href: changesHref }] : []))
  const rules: Recent[] = (r?.items ?? []).flatMap(rule => rule.approvedAt && (rule.state === 'APPROVED' || rule.state === 'SUPERSEDED')
    ? [{ id: 'r:' + rule.id, kind: 'rule' as const, title: rule.content.title ?? name(rule.kind), at: rule.approvedAt, revision: rule.revision, href: rulesHref }] : [])
  return [...params, ...rules].sort((a, b) => b.at.localeCompare(a.at) || a.id.localeCompare(b.id)).slice(0, limit)
}

function useSources(actorKey: string) {
  const [params, setParams] = useState<{ key: string; value: Source<Params> } | null>(null)
  const [rules, setRules] = useState<{ key: string; value: Source<CompanyRules> } | null>(null)
  useEffect(() => {
    const controller = new AbortController(), signal = controller.signal
    Promise.all([parameterApi.changes({ state: 'PENDING' }, signal), parameterApi.changes({}, signal), parameterApi.inventory(signal)])
      .then(([pending, all, inventory]) => { if (!signal.aborted) setParams({ key: actorKey, value: { state: 'ok', data: { pending, all, inventory } } }) },
        error => { if (!signal.aborted) setParams({ key: actorKey, value: failedAs(error) }) })
    companyRuleApi.list(signal).then(data => { if (!signal.aborted) setRules({ key: actorKey, value: { state: 'ok', data } }) },
      error => { if (!signal.aborted) setRules({ key: actorKey, value: failedAs(error) }) })
    return () => controller.abort()
  }, [actorKey])
  const loading = { state: 'loading' } as const
  return { params: params?.key === actorKey ? params.value : loading, rules: rules?.key === actorKey ? rules.value : loading }
}

const timeText = (language: Locale, at: string) => new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(at))

function SourceNotes({ c, sources }: { c: Copy; sources: [string, Source<unknown>][] }) {
  return <>{sources.flatMap(([name, s]) => s.state === 'unknown' ? [<p key={name} className="settings-publication__note" data-source-state="UNKNOWN">{fillText(c.sourceUnknown, { source: name })}</p>]
    : s.state === 'denied' ? [<p key={name} className="settings-publication__note" data-source-state="ACCESS_REQUIRED">{fillText(c.sourceDenied, { source: name })}</p>] : [])}</>
}

/** The two sections under the settings cards. Shown only when the navigation grants the parameter screen that hosts both sources. */
export function SettingsPublication({ actorId, language, onNavigate, canOpenAudit }: { actorId: string | null; language: Locale; onNavigate: (href: string) => void; canOpenAudit: boolean }) {
  const c = publicationCopy[language], rc = ruleCopyOf(language), name = (kind: string) => ruleWord(rc, 'kind_' + kind)
  const { params, rules } = useSources(actorId ?? '')
  const sources: [string, Source<unknown>][] = [[c.kindParameter, params], [c.kindRule, rules]]
  const loading = params.state === 'loading' || rules.state === 'loading'
  const waiting = [...params.state === 'ok' ? waitingParameters(params.data, actorId) : [], ...rules.state === 'ok' ? waitingRules(rules.data, actorId, name) : []]
  const recent = recentChanges(params.state === 'ok' ? params.data : null, rules.state === 'ok' ? rules.data : null, name)
  const anyRead = params.state === 'ok' || rules.state === 'ok'
  const more = params.state === 'ok' && (params.data.pending.hasMore || params.data.all.hasMore)
  const open = (href: string) => (event: MouseEvent<HTMLAnchorElement>) => {
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
    event.preventDefault(); onNavigate(href)
  }
  return <div className="settings-publication" data-testid="settings-publication">
    <section className="settings-publication__panel" aria-labelledby="settings-waiting-title" data-testid="settings-waiting">
      <h3 id="settings-waiting-title">{c.waitingTitle}</h3>
      <p className="settings-publication__intro">{c.waitingIntro}</p>
      <ol className="settings-publication__stages" aria-hidden="true"><li>○ {c.stageDraft}</li><li>◷ {c.stageReview}</li><li>✓ {c.stagePublished}</li></ol>
      {loading ? <StateMessage kind="loading" title={c.loading}/> : <>
        {waiting.length > 0 ? <ul className="settings-publication__list">{waiting.map(w => <li key={w.id} data-waiting-kind={w.kind}>
          <a href={w.href} onClick={open(w.href)}>{w.title}</a>
          <span className="settings-publication__meta">{w.kind === 'parameter' ? c.kindParameter : c.kindRule} · <Badge tone={w.status === 'yourDecision' ? 'warning' : w.status === 'draftIncomplete' ? 'unknown' : 'info'}>{c[w.status]}</Badge></span>
        </li>)}</ul> : anyRead && <p>{c.nothingWaiting}</p>}
        <SourceNotes c={c} sources={sources}/>
        {more && <p className="settings-publication__note">{c.moreOnScreen}</p>}
        {anyRead && <a href={changesHref} onClick={open(changesHref)}>{c.openAll} →</a>}
      </>}
    </section>
    <section className="settings-publication__panel" aria-labelledby="settings-recent-title" data-testid="settings-recent">
      <h3 id="settings-recent-title">{c.recentTitle}</h3>
      {loading ? <StateMessage kind="loading" title={c.loading}/> : <>
        {recent.length > 0 ? <ul className="settings-publication__list">{recent.map(r => <li key={r.id} data-recent-kind={r.kind}>
          <a href={r.href} onClick={open(r.href)}>{r.title}</a>
          <span className="settings-publication__meta">{r.kind === 'parameter' ? c.kindParameter : c.kindRule} {c.recentPublished}{r.revision !== null && <> ({fillText(c.revision, { n: r.revision })})</>} · <time dateTime={r.at}>{timeText(language, r.at)}</time></span>
        </li>)}</ul> : anyRead && <p>{c.nothingRecent}</p>}
        <SourceNotes c={c} sources={sources}/>
        {canOpenAudit && <a href="/app/audit" onClick={open('/app/audit')}>{c.openAudit} →</a>}
      </>}
    </section>
  </div>
}
