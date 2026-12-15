import { labRuntimeFromEnvironment } from '../tests/Poseidon.Browser.Tests/lab/lab-runtime.ts'
// OFF-10-F3: actual isolated HTTPS + provider + audited API only. Per viewport lane one synthetic work order is
// drafted by the lab writer, RELEASED by the separate lab reviewer (maker != checker) and STARTED by the writer,
// so the OFF-10 journey finds it IN_PROGRESS. No evidence, verification, closure, signed decision, copied session
// or fulfilled response. Deterministic ids/Idempotency-Keys make a retry replay the same audited receipts.
import { createHash, randomUUID } from 'node:crypto'
import { spawnSync } from 'node:child_process'
import { existsSync, lstatSync, readFileSync, realpathSync, writeFileSync } from 'node:fs'
import { isAbsolute, relative, resolve, sep } from 'node:path'
import { strictContext } from '../tests/Poseidon.Browser.Tests/lab/strict-browser.ts'
import { login } from '../tests/Poseidon.Browser.Tests/lab/journeys.ts'
import { canonical } from './bundle_fixture_journal.ts'

const runtime = labRuntimeFromEnvironment()
const privateRoot = realpathSync(process.env.POSEIDON_LAB_PRIVATE!)
if (privateRoot !== realpathSync(resolve(import.meta.dirname, '../.runtime/oidc-lab'))) throw new Error('fixture_boundary')
const readPrivate = (name: string) => JSON.parse(readFileSync(resolve(privateRoot, name), 'utf8'))
const bundle = readPrivate('source-bundle-plan.json'), plan = readPrivate('offline-acceptance-fixture-plan.json')
const uuid = (v: unknown): v is string => typeof v === 'string' && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/.test(v) && v !== '00000000-0000-0000-0000-000000000000'
const lanes = ['desktop', 'narrow'] as const
if (bundle.schemaVersion !== 'poseidon.bundle-fixture-plan.v1' || plan.schemaVersion !== 'poseidon.offline-acceptance-fixture-plan.v1' ||
    !['runId', 'tenantId', 'vesselId', 'writerActorId', 'reviewerActorId'].every(k => uuid(plan[k]) && plan[k] === bundle[k]) ||
    !lanes.every(lane => uuid(plan.workOrders?.[lane])) || plan.workOrders.desktop === plan.workOrders.narrow || bundle.reviewerAccount !== 'lab-reviewer')
  throw new Error('fixture_plan_invalid')
const report = { schemaVersion: 'poseidon.offline-acceptance-preparation.v1', status: 'RUNNING', stage: 'begin', httpChecks: [] as { stage: string; status: number }[] }
const persist = (name: string, value: unknown) => {
  if (!/^[a-z][a-z0-9-]*\.json$/.test(name)) throw new Error('fixture_name_invalid')
  const file = resolve(privateRoot, name), child = relative(privateRoot, file)
  if (!child || isAbsolute(child) || child.startsWith('..' + sep)) throw new Error('fixture_path_invalid')
  if (existsSync(file)) {
    if (lstatSync(file).isSymbolicLink() || !lstatSync(file).isFile() || lstatSync(file).size > 8192 || !realpathSync(file).startsWith(privateRoot + sep)) throw new Error('fixture_publication_boundary')
    if (canonical(JSON.parse(readFileSync(file, 'utf8'))) !== canonical(value)) throw new Error('fixture_publication_changed')
    return file
  }
  const pending = resolve(privateRoot, '.' + randomUUID() + '.json')
  writeFileSync(pending, JSON.stringify(value), { flag: 'wx', mode: 0o600, flush: true })
  const published = spawnSync(process.env.POSEIDON_LAB_PYTHON!, [resolve(import.meta.dirname, 'bundle_private.py'), 'publish-temp', '--source', pending, '--target', file], { stdio: 'ignore', windowsHide: true, timeout: 30000 })
  if (published.status !== 0) throw new Error('fixture_new_publication_failed')
  return file
}
// Same deterministic form for every retry of this run/lane/purpose (never random hidden state).
const key = (lane: string, purpose: string) => {
  const h = createHash('sha256').update(`poseidon.offline-acceptance.v1:${plan.runId}:${lane}:${purpose}`).digest('hex')
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-4${h.slice(13, 16)}-8${h.slice(17, 20)}-${h.slice(20, 32)}`
}
type Session = { actorId: string; tenantId: string; csrfToken: string }
type APIRequestContext = Awaited<ReturnType<typeof strictContext>>['context']['request']
async function json(api: APIRequestContext, method: 'GET' | 'POST', path: string, stage: string, session?: Session, idempotency?: string, data?: unknown) {
  report.stage = stage
  const response = method === 'GET' ? await api.get(path)
    : await api.post(path, { headers: { 'X-CSRF-TOKEN': session!.csrfToken, 'Idempotency-Key': idempotency! }, data })
  report.httpChecks.push({ stage, status: response.status() })
  if (response.status() !== 200) throw new Error('fixture_http_failed')
  return await response.json()
}
async function signedSession(account: string, actor: string) {
  const owned = await strictContext({ baseURL: runtime.appOrigin })
  const page = await owned.context.newPage(); page.setDefaultTimeout(15000)
  report.stage = 'actual_' + account + '_login'; await login(page, account, '/app/today')
  const user = await json(page.request, 'GET', '/api/v1/auth/session', 'actual_' + account + '_session')
  if (user.authenticated !== true || user.actorId !== actor || user.tenantId !== plan.tenantId || typeof user.csrfToken !== 'string' || user.csrfToken.length < 16) throw new Error('fixture_actual_actor_mismatch')
  return { owned, api: page.request, user: user as Session }
}

const vessel = plan.vesselId, query = '?vessel=' + vessel
const sessions: Awaited<ReturnType<typeof signedSession>>[] = []
try {
  const writer = await signedSession('lab-manager', plan.writerActorId); sessions.push(writer)
  // Configuration alone is never proof: the running host must expose every OFF-10 offline policy to this writer.
  const caps = await json(writer.api, 'GET', '/api/v1/work-orders/capabilities' + query, 'actual_work_order_capability')
  if (caps.vesselId !== vessel || caps.canWrite !== true || !Array.isArray(caps.schema) || typeof caps.sourceVersion !== 'string') throw new Error('fixture_writer_capability_required')
  const permit = await json(writer.api, 'GET', '/api/v1/hse/permits/options?vesselId=' + vessel, 'actual_permit_offline_policy')
  const risk = await json(writer.api, 'GET', '/api/v1/hse/risk-assessments/capabilities?vesselId=' + vessel, 'actual_risk_offline_policy')
  const daily = await json(writer.api, 'GET', '/api/v1/deck-daily-logs/capabilities?vesselId=' + vessel, 'actual_daily_offline_policy')
  if (permit.canWrite !== true || permit.offlineDraft !== 'CONFIGURED_UNVERIFIED' || risk.canWrite !== true || risk.offlineDraft !== 'CONFIGURED_UNVERIFIED' ||
      daily.canWrite !== true || daily.offline?.state !== 'CONFIGURED_UNVERIFIED') throw new Error('fixture_offline_policy_required')
  const reviewer = await signedSession(bundle.reviewerAccount, plan.reviewerActorId); sessions.push(reviewer)
  for (const lane of lanes) {
    const id = plan.workOrders[lane], tag = (lane === 'narrow' ? 'N' : 'D') + '-' + plan.runId.slice(0, 8).toUpperCase()
    const fields: Record<string, { state: 'Known' | 'Missing' | 'Unknown'; value: string | null }> = Object.fromEntries(caps.schema.map((field: { key: string }) => [field.key, { state: 'Missing', value: null }]))
    if (!Object.hasOwn(fields, 'work_order_no')) throw new Error('fixture_work_order_schema_changed')
    fields.work_order_no = { state: 'Known', value: 'SYNTHETIC-UNAPPROVED-OFF10-' + tag }
    const draft = await json(writer.api, 'POST', '/api/v1/work-orders' + query, 'create_actual_' + lane + '_work_order', writer.user, key(lane, 'draft'),
      { id, expectedVersion: 0, fields, plan: null, sourceVersion: caps.sourceVersion })
    if (draft.id !== id || draft.state !== 'DRAFT' || !Number.isSafeInteger(draft.revision) || !Number.isSafeInteger(draft.version)) throw new Error('fixture_work_order_draft_required')
    const transitions = '/api/v1/work-orders/' + id + '/execution/transitions' + query
    const released = await json(reviewer.api, 'POST', transitions, 'release_actual_' + lane + '_work_order', reviewer.user, key(lane, 'release'),
      { workOrderId: id, action: 'RELEASE', expectedVersion: 0, expectedRevision: 0, workOrderRevision: draft.revision, workOrderVersion: draft.version })
    if (released.workOrderId !== id || released.state !== 'RELEASED') throw new Error('fixture_work_order_release_required')
    const started = await json(writer.api, 'POST', transitions, 'start_actual_' + lane + '_work_order', writer.user, key(lane, 'start'),
      { workOrderId: id, action: 'START', expectedVersion: released.version, expectedRevision: released.revision })
    if (started.workOrderId !== id || started.state !== 'IN_PROGRESS' || started.executedByCurrentActor !== true) throw new Error('fixture_work_order_start_required')
    const view = await json(writer.api, 'GET', '/api/v1/work-orders/' + id + '/execution' + query, 'read_actual_' + lane + '_in_progress')
    if (view.current?.state !== 'IN_PROGRESS' || view.current?.evidenceHash === undefined || view.capabilities?.offline?.supported !== true ||
        view.capabilities.offline.state !== 'CONFIGURED_UNVERIFIED' || view.current.verifiedAt != null || view.current.closedAt != null) throw new Error('fixture_in_progress_required')
  }
  report.stage = 'publish_descriptor'
  persist('offline-acceptance-fixture.json', { schemaVersion: 'poseidon.offline-acceptance.signed-fixture.v1', runId: plan.runId, tenantId: plan.tenantId,
    vesselId: plan.vesselId, writerActorId: plan.writerActorId, workOrders: { desktop: plan.workOrders.desktop, narrow: plan.workOrders.narrow } })
  report.status = 'PRECONDITIONS_ONLY'; report.stage = 'complete'
} catch { report.status = 'FAILED' }
finally {
  for (const session of sessions) await session.owned.close()
  persist('offline-acceptance-preparation-' + randomUUID() + '.json', report)
}
process.exitCode = report.status === 'PRECONDITIONS_ONLY' ? 0 : 1
