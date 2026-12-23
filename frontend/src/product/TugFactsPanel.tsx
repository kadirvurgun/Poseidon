import { useState, type ReactNode } from 'react'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { formatDay } from '../lib/datetime'
import { Facts, hrCopy, HrState, showTime, useHrData, word } from './hr-shared'
import { planningCopy, say } from './crew-planning-shared'
import { tugReadinessApi, type TowEquipment } from './tug-readiness-api'
import { tugRecordApi } from './tug-record-api'
import { tugRecordCopy } from './tug-names'
import { tugLifecycleCopy } from './TugJobLifecycle'
import { crewRoleText } from '../lib/crew-role'

// What the records of one tug say now: fuel as last stated, crew on the list, open jobs and the equipment checks. Nothing here is a readiness decision.
const readiness = localizedCopy('TugReadiness_tsx_copy'), ops = localizedCopy('FieldOps_tsx_copy'), technical = localizedCopy('TechnicalRecords_tsx_copy'), towage = localizedCopy('Towage_tsx_copy')
export type FactPart = 'fuel' | 'crew' | 'jobs' | 'equipment'
export function TugFactsPanel({ vessel, language, parts = ['jobs', 'fuel', 'crew', 'equipment'] }: { vessel: string; language: Locale; parts?: FactPart[] }) {
  const t = tugRecordCopy(language), h = hrCopy[language], r = readiness[language], o = ops[language], p = planningCopy(language), has = (x: FactPart) => parts.includes(x)
  const [reload, setAgain] = useState(0)
  const facts = useHrData(`${vessel}:${reload}`, signal => tugRecordApi.facts(vessel, signal)), v = facts.data
  const equipment = useHrData(`${vessel}:${reload}:${has('equipment')}`, (signal): Promise<TowEquipment | null> => has('equipment') ? tugReadinessApi.equipment(vessel, signal) : Promise.resolve(null))
  const next = v?.jobs.nextId ?? '', job = useHrData(`${vessel}:${has('jobs')}:${next}:${reload}`, signal => next && has('jobs') ? tugRecordApi.record(vessel, next, signal) : Promise.resolve(null))
  const at = (iso: string | null) => showTime(language, iso, 'UTC', h), hidden = technical[language].sst_ACCESS_REQUIRED
  if (!v) return <section aria-label={t.facts}><h2>{t.facts}</h2><HrState t={h} loading={facts.loading} error={facts.error} retry={() => setAgain(n => n + 1)}/></section>
  const items: [string, ReactNode][] = []
  if (has('jobs')) items.push([t.openJobs, v.jobs.open], [tugLifecycleCopy(language).next4h, v.jobs.nextFourHours], [t.nextJob, v.jobs.nextId ? <a href={`/app/tug-job-detail/${v.jobs.nextId}?vessel=${vessel}`}>{v.jobs.nextNumber} · {at(v.jobs.nextStart)}</a> : h.none],
    [towage[language].weather, job.error ? h.hidden : [job.data?.weather, job.data?.wind, job.data?.seaState].filter(Boolean).join(' · ') || h.notRecorded])
  if (has('fuel')) items.push([t.fuel, v.fuel.state === 'RECORDED' ? `${v.fuel.quantity} ${v.fuel.unit ?? ''} · ${formatDay(v.fuel.logDate, { locale: language })} · ${(o as Readonly<Record<string, string>>)['state_' + v.fuel.logState] ?? v.fuel.logState}` : h.notRecorded])
  if (has('crew')) items.push([p.currentCrew, v.crew.state === 'ACCESS_REQUIRED' ? hidden : v.crew.people.length], [t.crewAttention, v.crew.attention ?? hidden])
  if (has('equipment')) { const e = equipment.data?.assessment, open = e?.items.filter(i => i.check.result !== 'PASS') ?? []
    items.push([t.equipmentAttention, e ? `${open.length} / ${e.items.length}` : equipment.loading ? h.loading : h.hidden], [r.criticalBlockers, e ? [...new Set(e.checks.filter(c => c.critical && c.result === 'FAIL').map(c => c.reason))].map(x => <code key={x}>{x} </code>) : h.hidden]) }
  items.push([t.lastSync, at(v.lastSyncAt)], [p.assessedAt, at(v.observedAt)])
  return <section className="tug-facts" aria-label={t.facts} data-testid="tug-facts"><h2>{t.facts}</h2><Facts items={items}/>
    {has('crew') && v.crew.state === 'AVAILABLE' && v.crew.people.length > 0 && <ul aria-label={p.currentCrew}>{v.crew.people.map(m => <li key={m.assignmentId}><bdi>{m.name ?? `${word(h, 'v_Name' + m.nameState)} ${m.assignmentId.slice(0, 8)}`}</bdi> · {crewRoleText(m.position, m.rank, language) || h.notRecorded} · {say(p, 'presence_' + m.presence)}</li>)}</ul>}
    {has('crew') && v.crew.truncated && <p role="note">{h.truncated}</p>}</section>
}
