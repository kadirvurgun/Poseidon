import { useEffect, useState, type ReactNode } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { roster, type CrewPage } from './crew-api'
import { blockerText, healthText, protocolName, rowCodeText, runErrorText, runtimeText, schemaName, targetName, type IntegrationCopy } from './integration-definition-view'
import { activationPath, exchangePath, exportDomains, fileText, openStates, saveFile, type Activation, type ActivationPage, type Run, type RunOptions, type RunPage } from './integration-run-api'
import { Choice } from './IntegrationDefinitionForms'
import { personName } from './management-review-view'
import { RiskReason, reasonValid } from './RiskWorkspaceParts'
import { utc } from './safety-screens-view'
import { name, word } from './technical-screens-view'
import { SystemValue } from '../components/CodeLabel'
import { DefinitionGrid, DefinitionPanel, patternText } from '../components/patterns'

// 63.02 §9-14 and §18. One approved connector in use for one vessel, and the runs of all connections. Received rows change no record here: the
// person who accepts them gets an import and completes it on the page of imports.
export type Send = (path: string, body: unknown, back: string) => void
type Props = { x: IntegrationCopy; busy: boolean; send: Send; go: (href: string) => void }
export const runsHref = '/app/connector-catalog?tab=runs', runHref = (id: string) => `/app/connector-catalog?run=${id}`
const connectorHref = (id: string) => `/app/connector-catalog?id=${id}`
const Pager = ({ page, x, setOffset }: { page: { offset: number; limit: number; hasMore: boolean }; x: IntegrationCopy; setOffset: (offset: number) => void }) => page.offset === 0 && !page.hasMore ? null :
  <EnterpriseActions><Button variant="outline" disabled={page.offset === 0} onClick={() => setOffset(Math.max(0, page.offset - page.limit))}>{x.c.previous}</Button><Button variant="outline" disabled={!page.hasMore} onClick={() => setOffset(page.offset + page.limit)}>{x.c.next}</Button></EnterpriseActions>
// A download that fails says so; nothing was changed.
function Download({ path, file, label, x, busy }: { path: string; file: string; label: string; x: IntegrationCopy; busy: boolean }) {
  const [failed, setFailed] = useState(false)
  return <><Button variant="outline" disabled={busy} onClick={() => { setFailed(false); saveFile(path, file).catch(() => setFailed(true)) }}>{label}</Button>{failed && <span role="alert">{x.i.readFailed}</span>}</>
}

export function ConnectorUses({ options: o, page, setOffset, ...props }: Props & { options: RunOptions; page: ActivationPage; setOffset: (offset: number) => void }) {
  const { x, busy, send } = props, { i } = x, [id] = useState(() => crypto.randomUUID()), [vesselId, setVessel] = useState<string | null>(null), [target, setTarget] = useState<string | null>(null), [reason, setReason] = useState('')
  const outbound = o.direction === 'OUTBOUND', mapping = o.mappings.find(m => m.id === target)
  return <section aria-label={i.uses}><h3>{i.uses}</h3>
    {!page.items.length ? <p role="status">{x.r.empty}</p> : <ul className="risk-list">{page.items.map(a => <Use key={`${a.id}:${a.version}:${a.openRunId ?? ''}`} record={a} {...props}/>)}</ul>}
    <Pager page={page} x={x} setOffset={setOffset}/>
    {o.author && o.blockers.length === 0 && <p className="risk-note">{i.ownUse}</p>}
    {o.canActivate && o.revision !== null && <fieldset className="risk-rating"><legend>{i.putIntoUse}</legend>
      <Choice label={i.ts_vessel} value={vesselId} x={x} options={o.vessels.map(v => [v.id, name(v.code, v.name)])} onChange={setVessel}/>
      {outbound ? <Choice label={i.domains} value={target} x={x} options={o.domains.filter(d => exportDomains.includes(d)).map(d => [d, schemaName(d, x)])} onChange={setTarget}/>
        : <Choice label={i.entries} value={target} x={x} options={o.mappings.map(m => [m.id, `${m.code} · ${schemaName(m.targetSchema, x)} · ${i.versionNo} ${m.versionNo}`])} onChange={setTarget}/>}
      <RiskReason value={reason} onChange={setReason} t={x.r}/>
      <EnterpriseActions><Button disabled={busy || vesselId === null || target === null || !reasonValid(reason)} onClick={() => send(activationPath, { id, connectorId: o.connectorId, connectorRevision: o.revision, mappingId: mapping?.id ?? null, mappingRevision: mapping?.revision ?? null, vesselId, domain: outbound ? target : null,
        reason: reason.trim() }, connectorHref(o.connectorId))}>{i.putIntoUse}</Button></EnterpriseActions></fieldset>}
  </section>
}

function Use({ record: a, x, busy, send, go }: Props & { record: Activation }) {
  const { i } = x, [id] = useState(() => crypto.randomUUID()), [dryRun, setDryRun] = useState(true), [file, setFile] = useState<File | null>(null), [refused, setRefused] = useState(false), [reason, setReason] = useState(''), ready = !busy && reasonValid(reason)
  const change = (action: 'PAUSE' | 'RESUME' | 'END') => send(`${activationPath}/${a.id}/state`, { expectedVersion: a.version, action, reason: reason.trim() }, connectorHref(a.connectorId))
  const format = /\.json$/i.test(file?.name ?? '') ? 'JSON' : /\.xlsx$/i.test(file?.name ?? '') ? 'XLSX' : null
  const upload = async () => {
    const content = file && format ? await fileText(file).catch(() => null) : null
    setRefused(content === null); if (content !== null) send(`${activationPath}/${a.id}/file`, { id, dryRun, format, content }, runHref(id))
  }
  return <li data-activation={a.state}><strong>{name(a.vessel.code, a.vessel.name)}</strong> · {schemaName(a.category, x)} · {runtimeText(a.state, x)}
    <dl className="risk-facts"><dt>{i.connector}</dt><dd>{a.connectorCode} · {i.versionNo} {a.connectorVersionNo} · {protocolName(a.protocol, x)}</dd>{a.mappingCode && <><dt>{i.entries}</dt><dd>{a.mappingCode} · {i.versionNo} {a.mappingVersionNo}</dd></>}
      {a.state !== 'ENDED' && <><dt>{i.health}</dt><dd data-state={a.healthState}>{healthText(a.healthState, x)}</dd></>}
      <dt>{i.lastAttempt}</dt><dd>{a.lastAttemptAt ? <>{utc(a.lastAttemptAt)}{a.lastRunState && <> · {word(i, 'rs_', a.lastRunState)}</>}</> : x.t.notSet}</dd><dt>{i.lastSuccess}</dt><dd>{a.lastSuccessAt ? utc(a.lastSuccessAt) : x.t.notSet}</dd>
      {a.intervalSeconds !== null && <><dt>{i.interval}</dt><dd>{a.intervalSeconds}</dd></>}{a.nextRunAt && <><dt>{i.nextRun}</dt><dd>{utc(a.nextRunAt)}</dd></>}
      <dt>{i.putIntoUse}</dt><dd>{personName(a.activatedBy, a.people, x)} · {utc(a.activatedAt)} · {a.reason}</dd>{a.changedBy && <><dt>{runtimeText(a.state, x)}</dt><dd>{personName(a.changedBy, a.people, x)}{a.endedAt && <> · {utc(a.endedAt)}</>}{a.changeReason && <> · {a.changeReason}</>}</dd></>}</dl>
    {a.missing.length > 0 && <><h4>{i.re_notReady}</h4><ul>{a.missing.map(code => <li key={code} data-blocker={code}>{blockerText(code, x)}</li>)}</ul></>}
    {a.openRunId && <EnterpriseActions><Button variant="outline" onClick={() => go(runHref(a.openRunId!))}>{i.openRun}</Button></EnterpriseActions>}
    {(a.canStart || a.canUpload) && <div className="risk-rating" role="group" aria-label={i.startRun}>
      {a.canUpload && <label className="risk-field"><span>{i.chooseFile}</span><input type="file" accept=".json,.xlsx" onChange={e => { setFile(e.target.files?.[0] ?? null); setRefused(false) }}/></label>}
      <label><input type="checkbox" checked={dryRun} onChange={e => setDryRun(e.target.checked)}/> {i.checkOnly}</label>{refused && <p role="alert">{i.fileInvalid}</p>}
      <EnterpriseActions>{a.canUpload ? <Button disabled={busy || !file} onClick={() => void upload()}>{i.readFile}</Button> : <Button disabled={busy} onClick={() => send(`${activationPath}/${a.id}/start`, { id, dryRun }, runHref(id))}>{i.startRun}</Button>}
        {a.sampleFile && <Download path={`${activationPath}/${a.id}/sample-file`} file="FICTIONAL-equipment.json" label={i.sampleFile} x={x} busy={busy}/>}</EnterpriseActions></div>}
    {(a.canPause || a.canResume || a.canEnd) && <div className="risk-decision"><RiskReason value={reason} onChange={setReason} t={x.r}/><EnterpriseActions>{a.canPause && <Button variant="outline" disabled={!ready} onClick={() => change('PAUSE')}>{i.pause}</Button>}
      {a.canResume && <Button variant="outline" disabled={!ready} onClick={() => change('RESUME')}>{i.resume}</Button>}{a.canEnd && <Button variant="outline" disabled={!ready} onClick={() => change('END')}>{i.endUse}</Button>}</EnterpriseActions></div>}</li>
}

export function RunList({ page, current, x, go, setOffset, panel }: Pick<Props, 'x' | 'go'> & { page: RunPage; current: string | null; setOffset: (offset: number) => void; panel?: ReactNode }) {
  const { i } = x
  // DEF-GRID-20261215: the runs are evidence of what was exchanged, so the grid only offers "View".
  return <DefinitionGrid id="integration-runs" label={i.runs} language={x.language} rows={page.items} rowKey={r => r.id} rowTitle={r => name(r.connectorCode, r.connectorName)} titleHeader={i.connector} selected={current} onSelect={key => go(runHref(key))}
    empty={page.items.length ? undefined : x.r.empty} exportName={null} panel={panel} toolbar={<Pager page={page} x={x} setOffset={setOffset}/>}
    columns={[{ key: 'state', header: patternText('status', undefined, x.language), cell: r => <><span data-state={r.state}>{word(i, 'rs_', r.state)}</span>{r.dryRun && <> · {i.checkOnly}</>}{r.errorCode && <> · {runErrorText(r.errorCode, i)}</>}</> },
      { key: 'vessel', header: i.ts_vessel, cell: r => r.vessel.code }, { key: 'domain', header: i.domains, cell: r => `${schemaName(r.category, x)} · ${word(i, 'dir_', r.direction)}` },
      { key: 'trigger', header: i.trigger, cell: r => word(i, 'tr_', r.trigger) }, { key: 'at', header: i.lastAttempt, value: r => r.createdAt, cell: r => utc(r.createdAt) }]}/>
}

export function RunDetail({ record: d, x, busy, send, go, reload }: Props & { record: Run; reload: () => void }) {
  const { i, r: t } = x, { run: r, content } = d, [reason, setReason] = useState(''), [again] = useState(() => crypto.randomUUID()), [assignmentId, setAssignment] = useState<string | null>(null), ready = !busy && reasonValid(reason), path = `${exchangePath}/${r.id}`
  const outbound = r.direction === 'OUTBOUND', holder = d.canAccept && !outbound && r.category === 'certificate', open = openStates.some(s => s === r.state), findings = d.results.filter(v => v.outcome !== 'MAPPED'), base = { expectedVersion: d.version, reason: reason.trim() }
  const review = (decision: 'ACCEPT' | 'REJECT') => send(`${path}/review`, { ...base, decision, assignmentId: decision === 'ACCEPT' ? assignmentId : null }, runHref(r.id))
  return <DefinitionPanel title={name(r.connectorCode, r.connectorName)} eyebrow={i.runs} onClose={() => go(runsHref)} language={x.language} testId="integration-run"><p data-state={r.state}><strong>{word(i, 'rs_', r.state)}</strong>{r.errorCode && <> · <span data-error={r.errorCode}>{runErrorText(r.errorCode, i)}</span></>}</p>
    <dl className="risk-facts"><dt>{i.ts_vessel}</dt><dd>{name(r.vessel.code, r.vessel.name)}</dd><dt>{i.domains}</dt><dd>{schemaName(r.category, x)} · {word(i, 'dir_', r.direction)}{r.dryRun && <> · {i.checkOnly}</>}</dd>
      <dt>{i.connector}</dt><dd><Button variant="link" onClick={() => go(connectorHref(r.connectorId))}>{r.connectorCode}</Button> · {i.versionNo} {d.connectorVersionNo} · {protocolName(d.protocol, x)}</dd>{d.mappingCode && <><dt>{i.entries}</dt><dd>{d.mappingCode} · {i.versionNo} {d.mappingVersionNo}</dd></>}
      <dt>{i.trigger}</dt><dd>{word(i, 'tr_', r.trigger)} · {d.startedBy ? personName(d.startedBy, d.people, x) : i.system} · {utc(r.createdAt)}</dd><dt>{i.rowsUsable}</dt><dd>{r.mappedRows} / {r.totalRows}</dd>
      <dt>{i.attempts}</dt><dd>{r.attempts} / {d.maxAttempts}{d.httpStatus !== null && <> · HTTP {d.httpStatus}</>}{d.lastAttemptAt && <> · {utc(d.lastAttemptAt)}</>}</dd>{d.nextAttemptAt && <><dt>{i.nextRun}</dt><dd>{utc(d.nextAttemptAt)}</dd></>}
      {d.sourceHash && <><dt>SHA-256</dt><dd><SystemValue value={d.sourceHash}/></dd></>}</dl>
    <EnterpriseActions>{open && <Button variant="outline" disabled={busy} onClick={reload}>{t.reload}</Button>}{d.replayOfId && <Button variant="outline" onClick={() => go(runHref(d.replayOfId!))}>{i.replayOf}</Button>}{d.replayedById && <Button variant="outline" onClick={() => go(runHref(d.replayedById!))}>{i.replayedBy}</Button>}
      {d.importBatchId && <Button onClick={() => go(`/app/excel-migration/${r.vessel.id}?batch=${d.importBatchId}`)}>{i.toImport}</Button>}
      {d.canDownload && <Download path={`${path}/file`} file={`poseidon-${r.category}-${r.id.replaceAll('-', '')}.json`} label={i.download} x={x} busy={busy}/>}</EnterpriseActions>
    {findings.length > 0 && <><h3>{i.rowFindings}</h3><ul>{findings.map(v => <li key={v.number} data-row={v.number}>{i.rowNo} {v.number} · {word(i, 'ep_', v.outcome)} · {v.codes.map(c => rowCodeText(c, x)).join('; ')}</li>)}</ul></>}
    {content.state !== 'NONE' && <h3>{i.content}</h3>}{content.state === 'ACCESS_REQUIRED' && <p role="status" data-state="ACCESS_REQUIRED">{i.contentHidden}</p>}
    {content.document !== null && <pre tabIndex={0} style={{ maxHeight: '24rem', overflow: 'auto' }}>{pretty(content.document)}</pre>}
    {content.headers.length > 0 && <div tabIndex={0} role="region" aria-label={i.content} style={{ overflow: 'auto', maxHeight: '32rem' }}><table><thead><tr>{content.headers.map(h => <th key={h} scope="col">{targetName(h, x)}</th>)}</tr></thead>
      <tbody>{content.rows.map((row, at) => <tr key={at}>{row.map((v, k) => <td key={k}>{v}</td>)}</tr>)}</tbody></table></div>}
    {r.state === 'UNKNOWN' && <p className="risk-note">{i.unknownHelp}</p>}
    {(r.state === 'STAGED' || r.state === 'PREPARED') && <p className="risk-note">{outbound ? i.reviewOut : i.reviewIn} {i.starterRule}</p>}
    {(d.canAccept || d.canReject || d.canCancel || d.canReplay) && <div className="risk-decision">{holder && <Holder vessel={r.vessel.id} value={assignmentId} onChange={setAssignment} x={x}/>}<RiskReason value={reason} onChange={setReason} t={t}/><EnterpriseActions>
      {d.canAccept && <Button disabled={!ready || holder && assignmentId === null} onClick={() => review('ACCEPT')}>{i.accept}</Button>}{d.canReject && <Button variant="outline" disabled={!ready} onClick={() => review('REJECT')}>{t.reject}</Button>}
      {d.canReplay && <Button variant="outline" disabled={!ready} onClick={() => send(`${path}/replay`, { ...base, id: again }, runHref(again))}>{i.replay}</Button>}{d.canCancel && <Button variant="outline" disabled={!ready} onClick={() => send(`${path}/cancel`, base, runHref(r.id))}>{i.endRun}</Button>}</EnterpriseActions></div>}
    <details><summary>{t.revisions}</summary><ul>{d.history.map(e => <li key={e.revision}>{e.revision} · {word(i, 'rs_', e.state)} · {e.actorId ? personName(e.actorId, d.people, x) : i.system} · {utc(e.at)}{e.code && <> · {runErrorText(e.code, i)}</>}{e.reason && <> · {e.reason}</>}</li>)}</ul></details>
  </DefinitionPanel>
}
function pretty(document: string) { try { return JSON.stringify(JSON.parse(document), null, 2) } catch { return document } }

// Certificates of one file belong to one person of the vessel. The reviewer names that person; no name in the file decides it.
function Holder({ vessel, value, onChange, x }: { vessel: string; value: string | null; onChange: (value: string | null) => void; x: IntegrationCopy }) {
  const [offset, setOffset] = useState(0), [page, setPage] = useState<CrewPage | null>(null), [failed, setFailed] = useState(false)
  useEffect(() => {
    const controller = new AbortController()
    roster(vessel, offset, controller.signal).then(v => { if (!controller.signal.aborted) { setFailed(false); setPage(v) } }).catch(() => { if (!controller.signal.aborted) setFailed(true) })
    return () => controller.abort()
  }, [vessel, offset])
  return failed ? <p role="alert">{x.m.personUnavailable}</p> : !page ? <p role="status">{x.r.loading}</p> : <>
    <Choice label={x.i.holder} value={value} x={x} options={page.items.map((v, at) => [v.id, v.fullName ?? `${x.i.rowNo} ${offset + at + 1}`])} onChange={onChange}/>
    <Pager page={{ offset, limit: 25, hasMore: page.hasMore }} x={x} setOffset={v => { onChange(null); setOffset(v) }}/></>
}
