import { useEffect, useState } from 'react'
import { localizedCopy, localizedText } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import { Button } from '../components/ui/button'
import { EntityGrid, type GridColumn } from '../components/patterns'
import type { Locale } from '../i18n'
import { operationCopy } from './OperationGrid'
import { ApiError, session, vessels as listVessels, type Session, type Vessel } from './api'
import { reportingAreas } from './company-rule-api'
import { RuleLine } from './CompanyRuleParts'
import { EnterpriseChrome } from './EnterpriseChrome'
import { isGuid } from './identifiers'
import { CaptureChooser } from './SafetyQuickCapture'
import { EventDetail, FollowUpPanel, label, safetyCopy, sendCommand, type Failure } from './SafetyEventsWorkspace'
import { decodeEvent, readChannel, safetyApi, type ConfidentialChannel, type SafetyEvent } from './safety-events-api'
import type { Command } from './tug-readiness-api'
import './tug.css'
import { SystemValue } from '../components/CodeLabel'
import { CopyButton } from '../components/CopyButton'
import { BackToList } from '../components/BackToList'
import { navigateTo } from './app-navigation';
import { businessProblemMessage, isVersionConflict } from './request-problem';
import { seedText } from '../lib/seed-text'

// 13.05 confidential-reporting, 61.01 paragraph:755-758, 969-970. The report is a safety event in confidential mode: same store, same
// identity vault, same commands. This page reads no event list, number or blocker, and the address never holds a report or a code.
// UXF-10: the vessel step is the standard grid (search, sort, filter, pages, Open). It lists vessels only, never a report or a person, and offers
// no CSV export: nothing of this channel leaves the page as a file. Who may read what is unchanged and decided by the server.
const registryCopy = localizedCopy('VesselRegistryWorkspace_tsx_copy')
function VesselGrid({ vessels, language, title, empty, onChoose }: { vessels: readonly Vessel[]; language: Locale; title: string; empty: string; onChoose: (vessel: string) => void }) {
  const o = operationCopy(language), r = registryCopy[language], kindName = (kind: string) => kind === 'Tug' ? r.kindTug : r.kindShip
  const columns: GridColumn<Vessel>[] = [
    { key: 'vessel', header: o.vessel, value: v => `${v.code} · ${v.name}`, sortable: true, keep: true },
    { key: 'kind', header: r.colKind, value: v => v.kind, cell: v => kindName(v.kind), text: v => kindName(v.kind), filter: { kind: 'select', options: [...new Set(vessels.map(v => v.kind))].map(k => ({ value: k, label: kindName(k) })) } },
  ]
  return <EntityGrid id="confidential-vessels" label={title} language={language} rows={vessels} columns={columns} rowKey={v => v.id} rowLabel={v => `${v.code} ${v.name}`} selection="single"
    emptyText={empty} onOpen={v => onChoose(v.id)} commands={[{ key: 'view', kind: 'view', run: picked => onChoose(picked[0].id) }]}/>
}
const channelCopy = localizedCopy('ConfidentialReporting_tsx_copy')
export function confidentialRoute(href: string) {
  const url = new URL(href, 'http://local'), p = url.searchParams, vessel = p.get('vessel') ?? ''
  return { vessel, invalid: !/^\/app\/confidential-reporting\/?$/.test(url.pathname) || [...p.keys()].some(k => k !== 'vessel') || p.getAll('vessel').length > 1 || p.has('vessel') && !isGuid(vessel) }
}

export function ConfidentialReportingWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), t = safetyCopy[lang], c = channelCopy[lang], title = localizedText(lang, 'pairs.m_13a0000000000003')
  const [route, setRoute] = useState(() => confidentialRoute(window.location.href)), [reload, setReload] = useState(0)
  const [loaded, setLoaded] = useState<{ user: Session; vessels: Vessel[]; channel: ConfidentialChannel | null } | null>(null), [error, setError] = useState<number | null>(null)
  const [report, setReport] = useState<SafetyEvent | null>(null), [secret, setSecret] = useState<string | null>(null), [draft, setDraft] = useState(0)
  const [busy, setBusy] = useState(false), [failure, setFailure] = useState<Failure | null>(null), [pending, setPending] = useState<Command | null>(null), [offline, setOffline] = useState(!navigator.onLine)
  // What a person wrote stays in this page's memory only and is dropped with the report or the vessel.
  const clear = () => { setReport(null); setSecret(null); setFailure(null); setPending(null) }
  useEffect(() => {
    const on = () => setOffline(false), off = () => setOffline(true), pop = () => { clear(); setLoaded(null); setError(null); setRoute(confidentialRoute(window.location.href)) }
    addEventListener('online', on); addEventListener('offline', off); addEventListener('popstate', pop)
    return () => { removeEventListener('online', on); removeEventListener('offline', off); removeEventListener('popstate', pop) }
  }, [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  useEffect(() => {
    const controller = new AbortController(), { signal } = controller
    ;(async () => {
      if (route.invalid) throw new ApiError(400, 'invalid_route')
      const user = await session(signal)
      return { user, vessels: route.vessel ? [] : (await listVessels(0, '', signal)).items, channel: route.vessel ? await readChannel(route.vessel, signal) : null }
    })().then(value => { if (!signal.aborted) { setError(null); setLoaded(value) } }, e => { if (!signal.aborted) { setLoaded(null); setError(e instanceof ApiError ? e.status : 0) } })
    return () => controller.abort()
  }, [route, reload])
  const choose = (vessel: string) => { history.pushState(null, '', `/app/confidential-reporting?vessel=${vessel}`); clear(); setLoaded(null); setRoute(confidentialRoute(window.location.href)) }
  // A server answer releases the command; without an answer the same command is kept for an exact retry.
  const run = async (command: Command, after?: (value: unknown) => void) => {
    const csrf = loaded?.user.csrfToken
    if (!csrf || busy) return
    setBusy(true); setFailure(null); setPending(command)
    try {
      const value = await sendCommand(command, csrf, new AbortController().signal)
      setPending(null)
      if (after) after(value)
      else { const saved = decodeEvent(value, route.vessel); if (saved.followUpSecret) setSecret(saved.followUpSecret); setReport(saved) }
    } catch (e) {
      if (e instanceof ApiError) { setPending(null); setFailure({ status: e.status, code: e.code, missing: (e as ApiError & { missing?: string[] }).missing ?? [] }) }
      else setFailure({ status: 0, code: 'network', missing: [] })
    } finally { setBusy(false) }
  }
  const channel = loaded?.channel ?? null, open = channel?.state === 'AVAILABLE', blocked = busy || offline || failure?.status === 0
  return <div className="product-shell enterprise-shell tug-workspace safety-events">
    <EnterpriseChrome session={loaded?.user ?? null} vessel={route.invalid ? null : route.vessel || null} language={lang} onLanguageChange={setLanguage} onNavigate={h => navigateTo(h)} title={title} mainId="confidential-main"/>
    <main id="confidential-main" tabIndex={-1} aria-busy={busy || !loaded && error === null} data-testid="confidential-reporting">
      <div className="enterprise-page-heading"><div><h1>{title}</h1></div></div>
      <p className="tug-planning-boundary">{c.intro}</p>
      {offline && <p role="alert">{t.offline}</p>}
      {error !== null ? <div role="alert"><p>{[401, 403].includes(error) ? t.denied : error === 404 ? t.notFound : error === 400 ? t.invalidRoute : t.unavailable}</p>
        <Button type="button" variant="outline" onClick={() => setReload(n => n + 1)}>{t.retry}</Button>
        {[400, 404].includes(error) && <BackToList href="/app/confidential-reporting" go={h => { history.pushState(null, '', h); clear(); setLoaded(null); setError(null); setRoute(confidentialRoute(window.location.href)) }}/>}</div> : !loaded && <p role="status">{t.loading}</p>}
      {loaded && !route.vessel && <section aria-label={t.chooseVessel}><h2>{t.chooseVessel}</h2>{loaded.vessels.length === 0 ? <p role="status">{t.noVessels}</p> :
        <VesselGrid vessels={loaded.vessels} language={lang as Locale} title={t.chooseVessel} empty={t.noVessels} onChoose={choose}/>}</section>}
      {channel && <>
        <section aria-label={c.channel} data-state={channel.state}><h2>{c.channel}</h2><p>{open ? c.open : c.closed}</p>
          <ul>{(['anonymousChannel', 'privacyNotice', 'procedure'] as const).map(k => <li key={k} data-field={k}>{c[k]}: <strong>{channel[k] === 'UNAVAILABLE' ? t.b_UNAVAILABLE : channel[k] === 'AVAILABLE' ? c.shownBelow : c.notConfigured}</strong></li>)}</ul>
          <RuleLine rule={channel.rule} kind="CONFIDENTIAL_REPORTING_RULE" language={lang} go={h => navigateTo(h)}/>
          {channel.rule && reportingAreas.map(a => <section key={a} data-text={a}><h3>{a === 'PRIVACY_NOTICE' ? c.privacyNotice : c.procedure}</h3><ul>{channel.rule!.items.filter(i => i.area === a).map(i => <li key={i.key}><bdi>{seedText(i.text)}</bdi></li>)}</ul></section>)}</section>
        {failure && <div role="alert" data-code={failure.code}><p>{failure.status === 409 ? (isVersionConflict(failure.status, failure.code) ? t.conflict : businessProblemMessage(failure.code, lang)) : [401, 403].includes(failure.status) ? t.forbidden : failure.status === 422 ? t.blocked : failure.status === 0 ? t.uncertain : t.failed}{failure.status !== 409 && <> <SystemValue value={failure.code}/></>}</p>
          {failure.missing.length > 0 && <ul aria-label={t.missingHeading}>{failure.missing.map(m => <li key={m}>{label(t, 'f_' + m)}</li>)}</ul>}
          {failure.status === 0 && pending && <Button type="button" variant="outline" disabled={busy || offline} onClick={() => void run(pending)}>{t.retryExact}</Button>}</div>}
        {secret && <section role="alert" aria-label={t.secretHeading} className="safety-secret"><h2>{t.secretHeading}</h2><p>{t.secretBody}</p><code data-testid="follow-up-secret">{secret}</code> <CopyButton value={secret}/>
          <Button type="button" variant="outline" onClick={() => setSecret(null)}>{t.secretSaved}</Button></section>}
        {open && (report
          ? <EventDetail key={`${report.id}:${report.version}`} t={t} vessel={route.vessel} event={report} busy={blocked} run={run} back={clear}/>
          // PO6-D form action standard: Cancel drops what was written (it lives in this page's memory only) and opens an empty form again.
          : <CaptureChooser key={draft} t={t} confidential busy={blocked} onCancel={() => { setFailure(null); setPending(null); setDraft(n => n + 1) }} onCreate={(mode, fields, contact) => void run(safetyApi.create(route.vessel, crypto.randomUUID(), mode, fields, contact))}/>)}
        <p>{c.drafts} <a href={`/app/safety-events?vessel=${route.vessel}`}>{t.title}</a></p>
        {!report && <FollowUpPanel t={t} csrf={loaded?.user.csrfToken ?? null} busy={busy || offline}/>}
      </>}
    </main>
  </div>
}
