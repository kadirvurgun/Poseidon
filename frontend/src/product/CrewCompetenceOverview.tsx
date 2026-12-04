import type { ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { credentialTone, crewComplianceApi, eligibilityTone } from './crew-compliance-api'
import { crewPlanningApi } from './crew-planning-api'
import { GapBadge, hours, MemberHead, ReasonText, say, type Ctx } from './crew-planning-shared'
import { RestBadge } from './CrewDutyViews'
import { Facts, HrState, useHrData } from './hr-shared'

// 13.05 crew-competence (14.02 rows 383-406): what the product holds per person, on one page. Each source is read with its own
// permission and its own state. A source that may not be read is never shown as "no record", and no overall result is made from them.
type Source<T> = { data: T | null | undefined; error: Parameters<typeof HrState>[0]['error']; loading: boolean }
function Part<T>({ ctx, title, source, children }: { ctx: Ctx; title: string; source: Source<T>; children: (value: T) => ReactNode }) {
  return <section aria-label={title}><h4>{title}</h4>{source.data ? children(source.data) : <HrState t={ctx.t} loading={source.loading} error={source.error} retry={ctx.refresh}/>}</section>
}

export function CrewCompetenceOverview({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh } = ctx, key = `${vessel}:${w?.from}:${w?.to}:${reload}`
  const standing = useHrData(`overview-standing:${key}`, signal => crewPlanningApi.management(vessel, w, signal))
  const eligibility = useHrData(`overview-eligibility:${key}`, signal => crewPlanningApi.eligibility(vessel, w, signal))
  const certificates = useHrData(`overview-certificates:${vessel}:${reload}`, signal => crewComplianceApi.register(vessel, signal))
  const rest = useHrData(`overview-rest:${key}`, signal => crewPlanningApi.workRest(vessel, w, signal))
  if (!standing.data) return <HrState t={t} loading={standing.loading} error={standing.error} retry={refresh}/>
  const { members, rows, window } = standing.data
  const truncated = [standing.data, eligibility.data, certificates.data, rest.data].some(x => x?.truncated)
  return <section aria-label={t.members}><h2>{t.members}</h2><p>{t.dates}: <bdi>{window.from} – {window.to}</bdi></p>
    <p><a href={`/app/competency-management/${vessel}`}>{t.competenceTitle}</a> · <a href={`/app/training-position-matrix/${vessel}`}>{t.openCompetence}</a> · <a href={`/app/crew-certificates/${vessel}`}>{t.titleCertificates}</a> · <a href={`/app/safe-manning/${vessel}`}>{t.titleManning}</a></p>
    {truncated && <p role="status" data-state="truncated">{t.truncated}</p>}
    {members.length === 0 ? <p data-state="empty">{t.noMembers}</p> : <ul className="hr-list">{members.map(m => {
      const own = rows.filter(r => r.assignmentId === m.assignmentId), open = own.filter(r => !['SATISFIED', 'NOT_APPLICABLE'].includes(r.gapState))
      return <li key={m.assignmentId} data-assignment={m.assignmentId}><MemberHead t={t} m={m}/>
        <p><a href={`/app/crew-roster/${vessel}/crew-profile/${m.assignmentId}`}>{t.openProfile}</a></p>
        <section aria-label={t.ovRequirements}><h4>{t.ovRequirements}</h4>
          {own.length === 0 ? <p data-state="unknown">{t.noRequirements}</p> : open.length === 0 ? <p>{t.satisfiedItems}: {own.length}</p> : <ul className="hr-list">{open.map(r => <li key={r.requirementId} data-requirement={r.requirementId}>
            <strong>{say(t, 'type_' + r.requirementType)}: <bdi>{r.definitionTitle ?? r.reference}</bdi></strong> <GapBadge t={t} state={r.gapState}/> · <ReasonText t={t} code={r.reason}/></li>)}</ul>}</section>
        <Part ctx={ctx} title={t.colReasons} source={eligibility}>{value => {
          const row = value.rows.find(r => r.member.assignmentId === m.assignmentId)
          return !row ? <p data-state="unknown">{t.unknown}</p> : <><p><Badge tone={eligibilityTone(row.state)} data-eligibility={row.state}>{say(t, 'state_' + row.state)}</Badge></p>
            <ul className="hr-list">{row.reasons.filter(r => r.severity !== 'INFO').map((r, i) => <li key={i} data-reason={r.code}>{say(t, 'dim_' + r.dimension)}: <ReasonText t={t} code={r.code}/></li>)}</ul></> }}</Part>
        <Part ctx={ctx} title={t.titleCertificates} source={certificates}>{value => {
          const mine = value.items.filter(c => c.assignmentId === m.assignmentId)
          return mine.length === 0 ? <p data-state="empty">{t.r_missing}</p> : <ul className="hr-list">{mine.map(c => <li key={c.credentialId} data-credential={c.credentialId}>
            <bdi>{c.certificateTypeReference ?? t.unknown}</bdi> <Badge tone={credentialTone(c.status)}>{say(t, 'cert_' + c.status)}</Badge> · {t.colExpiry}: {c.expiryDate ?? t.notRecorded} · {t.colEndorsement}: {c.endorsementRequired === false ? t.notRequired : c.endorsementExpiry ?? t.notRecorded}</li>)}</ul> }}</Part>
        <Part ctx={ctx} title={t.ledgers} source={rest}>{value => {
          const row = value.rows.find(r => r.member.assignmentId === m.assignmentId)
          return !row ? <p data-state="unknown">{t.rs_NO_VERIFIED_RECORD}</p> : <><p><RestBadge t={t} state={row.result.state}/></p>
            <Facts items={row.result.measurements.map(x => [say(t, 'rule_' + x.code), <>{t.lowestRest}: {hours(x.lowestRestSeconds, t)}{!x.completeCoverage && <> · {t.missingNotRest}</>}</>])}/></> }}</Part>
      </li> })}</ul>}
    <section aria-label={t.fieldsUnavailable} data-state="missing"><p>{t.fieldsUnavailable}</p><ul>{(['ov_FITNESS', 'ov_MANNING_ROLE'] as const).map(f => <li key={f} data-field={f}>{t[f]}: <strong>{t.unknown}</strong></li>)}</ul></section>
  </section>
}
