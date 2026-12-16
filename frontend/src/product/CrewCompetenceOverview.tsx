import { DateTimeText } from '../components/DateTimeText'
import type { ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { credentialTone, crewComplianceApi, eligibilityTone } from './crew-compliance-api'
import { crewPlanningApi } from './crew-planning-api'
import { GapBadge, hours, MemberHead, ReasonText, say, showInstant, type Ctx } from './crew-planning-shared'
import { RestBadge } from './CrewDutyViews'
import { Facts, HrState, useHrData } from './hr-shared'

// 13.05 crew-competence (14.02 rows 383-406): what the product holds per person, on one page. Each source is read with its own
// permission and its own state. A source that may not be read is never shown as "no record", and no overall result is made from them.
type Source<T> = { data: T | null | undefined; error: Parameters<typeof HrState>[0]['error']; loading: boolean }
function Part<T>({ ctx, title, source, children }: { ctx: Ctx; title: string; source: Source<T>; children: (value: T) => ReactNode }) {
  return <section aria-label={title}><h4>{title}</h4>{source.data ? children(source.data) : <HrState t={ctx.t} loading={source.loading} error={source.error} retry={ctx.refresh}/>}</section>
}

export function CrewCompetenceOverview({ ctx }: { ctx: Ctx }) {
  const { t, vessel, window: w, reload, refresh, language } = ctx, key = `${vessel}:${w?.from}:${w?.to}:${reload}`
  const standing = useHrData(`overview-standing:${key}`, signal => crewPlanningApi.management(vessel, w, signal))
  const eligibility = useHrData(`overview-eligibility:${key}`, signal => crewPlanningApi.eligibility(vessel, w, signal))
  const certificates = useHrData(`overview-certificates:${vessel}:${reload}`, signal => crewComplianceApi.register(vessel, signal))
  const rest = useHrData(`overview-rest:${key}`, signal => crewPlanningApi.workRest(vessel, w, signal))
  const period = standing.data?.window, manning = useHrData(`overview-manning:${vessel}:${period?.from}:${period?.to}:${reload}`, signal => period ? crewComplianceApi.evaluate(vessel, period.from, period.to, signal) : Promise.resolve(null))
  if (!standing.data) return <HrState t={t} loading={standing.loading} error={standing.error} retry={refresh}/>
  const { members, rows, window } = standing.data
  const truncated = [standing.data, eligibility.data, certificates.data, rest.data].some(x => x?.truncated)
  return <section aria-label={t.members}><h2>{t.members}</h2><p>{t.dates}: <bdi><DateTimeText value={window.from} language={language}/> – <DateTimeText value={window.to} language={language}/></bdi></p>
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
            <bdi>{c.certificateTypeReference ?? t.unknown}</bdi> <Badge tone={credentialTone(c.status)}>{say(t, 'cert_' + c.status)}</Badge> · {t.issueDate}: <DateTimeText value={c.issueDate} language={language} empty={t.notRecorded}/> · {t.colExpiry}: <DateTimeText value={c.expiryDate} language={language} empty={t.notRecorded}/> · {t.verifiedBy}: {c.assertionDuty === null ? t.notVerified : <><bdi>{c.assertionDuty}</bdi> · {showInstant(language, c.assertionAt, t)}</>} · {t.colEndorsement}: {c.endorsementRequired === false ? t.notRequired : <DateTimeText value={c.endorsementExpiry} language={language} empty={t.notRecorded}/>}</li>)}</ul> }}</Part>
        <Part ctx={ctx} title={t.ledgers} source={rest}>{value => {
          const row = value.rows.find(r => r.member.assignmentId === m.assignmentId)
          return !row ? <p data-state="unknown">{t.rs_NO_VERIFIED_RECORD}</p> : <><p><RestBadge t={t} state={row.result.state}/></p>
            <Facts items={row.result.measurements.map(x => [say(t, 'rule_' + x.code), <>{t.lowestRest}: {hours(x.lowestRestSeconds, t)}{!x.completeCoverage && <> · {t.missingNotRest}</>}</>])}/></> }}</Part>
        <Part ctx={ctx} title={t.ov_MANNING_ROLE} source={manning}>{value => {
          const post = value.evaluation.members.find(x => x.assignmentId === m.assignmentId)?.positionId, role = post ? value.evaluation.roles.find(r => r.positionId === post) : undefined, name = value.positions?.find(p => p.id === post)
          return !role ? <p data-state="unknown" data-field="ov_MANNING_ROLE">{value.evaluation.roles.length === 0 || !post ? t.unknown : t.none}</p>
            : <p data-field="ov_MANNING_ROLE"><bdi>{[name?.code, name?.rank].filter(Boolean).join(' · ') || t.unknown}</bdi> · {t.required}: {role.required} · {t.qualified}: {role.qualified} · {t.unknownCount}: {role.unknown}</p> }}</Part>
        <section aria-label={t.ov_FITNESS} data-field="ov_FITNESS"><p>{t.ov_FITNESS}: <strong>{t.unknown}</strong></p>
          {own.filter(r => r.requirementType === 'MEDICAL').map(r => <p key={r.requirementId}>{t.type_MEDICAL}: <bdi>{r.reference}</bdi> <GapBadge t={t} state={r.gapState}/> · <ReasonText t={t} code={r.reason}/></p>)}</section>
      </li> })}</ul>}
  </section>
}
