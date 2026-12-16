import { DateTimeText } from '../components/DateTimeText'
import { useCallback, useEffect, useMemo, useState } from 'react'
import type { GridColumn } from '../components/patterns'
import { Badge } from '../components/ui/badge'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { session as readSession } from './api'
import { navigateTo } from './app-navigation'
import { ContextLine, PageActions, shortNotice } from './ContextLine'
import { credentialTone } from './crew-compliance-api'
import { planningCopy, showInstant } from './crew-planning-shared'
import { crewRosterNote, crewPresenceLabel, crewPresences } from './CrewEnterpriseRoster'
import type { Session } from './directory-contract'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { formHref } from './form-target'
import { PersonName } from './hr-shared'
import { RecordGrid } from './OperationRecordGrids'
import { peopleFleetApi, type CrewCertificateFleetRow, type CrewFleetRow } from './people-fleet-api'
import './crew-enterprise.css'

// UX-PEOPLE-GRID: without a vessel the crew roster and the crew certificates open on the records of every vessel the reader may see. A row
// shows what the list of one vessel shows, no more; a name the reader may not see stays withheld. The record itself opens on its vessel.
const roster = localizedCopy('CrewWorkspace_tsx_words'), compliance = localizedCopy('CrewCompliance_tsx_copy')
const text = (language: Locale, key: string) => localizedText(language, 'pairs.m_' + key)
export type CrewFleetView = 'roster' | 'certificates'

function RosterGrid({ language, go }: { language: Locale; go: (href: string) => void }) {
  const unknown = text(language, 'a5a7675bd7000dbd'), withheld = text(language, '1b161b9f4d3717c7'), t = roster[language]
  const profile = (r: CrewFleetRow) => `/app/crew-roster/${r.vesselId}/crew-profile/${r.id}`
  const columns = useMemo<GridColumn<CrewFleetRow>[]>(() => [
    { key: 'name', keep: true, header: text(language, 'f04dc1ac65b41999'), value: r => r.fullName, cell: r => r.fullName ?? withheld, sortable: true },
    { key: 'rank', header: text(language, '2a71ee9d575cc57d'), value: r => r.rank, cell: r => r.rank ?? unknown, sortable: true },
    { key: 'capacity', header: text(language, 'be47e945be197f43'), value: r => r.capacity, cell: r => r.capacity ?? unknown, sortable: true },
    { key: 'department', header: text(language, '3b1cbbb26d2a528c'), value: r => r.department, cell: r => r.department ?? unknown, sortable: true, filter: { kind: 'text' } },
    { key: 'nationality', header: text(language, '772cc086671705f3'), value: r => r.nationality, cell: r => r.nationality ?? (r.nationalityState === 'Withheld' ? withheld : unknown) },
    { key: 'period', header: text(language, '20c8fd7c94a7ce75'), value: r => r.from, cell: r => <span><DateTimeText value={r.from} language={language} empty={unknown}/> – <DateTimeText value={r.to} language={language} empty={unknown}/></span>, sortable: true },
    { key: 'presence', header: text(language, 'ce23a5bf1cb267e3'), keep: true, value: r => r.presenceState, sortable: true, filter: { kind: 'select', options: crewPresences.map(value => ({ value, label: crewPresenceLabel(value, language) })) },
      cell: r => <Badge tone={r.presenceState === 'Stale' || r.presenceState === 'Unknown' ? 'warning' : 'neutral'}>{crewPresenceLabel(r.presenceState, language)}</Badge> },
  ], [language, unknown, withheld])
  return <RecordGrid id="crew-roster-fleet" label={t.title} language={language} vessel={null} load={peopleFleetApi.crew} columns={columns} rowLabel={r => `${r.fullName ?? withheld} · ${r.vesselCode}`}
    open={(vessel, record) => go(record === 'new' ? formHref(`/app/crew-roster/${vessel}`, 'new-assignment') : `/app/crew-roster/${vessel}/crew-profile/${record}`)} onVessel={vessel => go(`/app/crew-roster/${vessel}`)}
    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => go(formHref(profile(r), 'edit-assignment')) }]}/>
}

function CertificateFleetGrid({ language, go }: { language: Locale; go: (href: string) => void }) {
  const t = useMemo(() => ({ ...planningCopy(language), ...compliance[language] }), [language]), unknown = t.unknown
  const columns = useMemo<GridColumn<CrewCertificateFleetRow>[]>(() => { const status = (code: string) => (t as unknown as Record<string, string>)['cert_' + code] ?? code
    return [
      { key: 'person', keep: true, header: t.crewMember, value: r => r.displayName, sortable: true, cell: r => <PersonName t={t} person={{ id: r.assignmentId, displayName: r.displayName, nameState: r.nameState }}/> },
      { key: 'position', header: t.colPosition, value: r => [r.positionCode, r.rank].filter(Boolean).join(' · '), cell: r => [r.positionCode, r.rank].filter(Boolean).join(' · ') || unknown, sortable: true },
      { key: 'type', header: t.colType, value: r => r.certificateTypeReference, cell: r => r.certificateTypeReference ?? unknown, sortable: true, filter: { kind: 'text' } },
      { key: 'issued', header: t.issueDate, value: r => r.issueDate, cell: r => <DateTimeText value={r.issueDate} language={language} empty={unknown}/>, sortable: true },
      { key: 'expiry', header: t.colExpiry, value: r => r.expiryDate, cell: r => <DateTimeText value={r.expiryDate} language={language} empty={unknown}/>, sortable: true },
      { key: 'endorsement', header: t.colEndorsement, value: r => r.endorsementRequired === false ? t.notRequired : r.endorsementExpiry, cell: r => r.endorsementRequired === false ? t.notRequired : <DateTimeText value={r.endorsementExpiry} language={language} empty={unknown}/> },
      { key: 'status', header: t.colStatus, keep: true, value: r => r.status, sortable: true, cell: r => <Badge tone={credentialTone(r.status)}>{status(r.status)}</Badge>,
        filter: { kind: 'select', options: Object.keys(t).filter(k => k.startsWith('cert_')).map(k => ({ value: k.slice(5), label: status(k.slice(5)) })) } },
      { key: 'verifiedBy', header: t.verifiedBy, value: r => r.assertionAt, cell: r => r.assertionDuty === null ? t.notVerified : <><bdi>{r.assertionDuty}</bdi> · {showInstant(language, r.assertionAt, t)}</> },
      { key: 'sync', header: t.syncState, value: r => r.syncState, cell: r => r.syncState === 'Unknown' ? unknown : r.syncState },
    ] }, [language, t, unknown])
  // A certificate is written in the profile of its holder, so this list offers no New.
  return <RecordGrid id="crew-certificates-fleet" label={t.titleCertificates} language={language} vessel={null} load={peopleFleetApi.certificates} columns={columns} canNew={false} emptyText={t.empty}
    rowLabel={r => `${r.displayName ?? t.crewMember} · ${r.certificateTypeReference ?? unknown} · ${r.vesselCode}`} open={(vessel, record) => go(formHref(`/app/crew-certificates/${vessel}`, `record-${record}`))} onVessel={vessel => go(`/app/crew-certificates/${vessel}`)}/>
}

export function CrewFleetWorkspace({ view }: { view: CrewFleetView }) {
  const [language, setLanguage] = useAppLanguage(), [user, setUser] = useState<Session | null>(null), [generation, setGeneration] = useState(0)
  useEffect(() => { const c = new AbortController(); readSession(c.signal).then(setUser, () => setUser(null)); return () => c.abort() }, [])
  const title = view === 'roster' ? roster[language].title : compliance[language].titleCertificates, go = useCallback((href: string) => navigateTo(href), [])
  useEffect(() => { document.title = `POSEIDON · ${title}` }, [title])
  return <div className="product-shell enterprise-shell crew-shell">
    <EnterpriseChrome session={user} vessel={null} language={language} onLanguageChange={setLanguage} onNavigate={go} title={title} mainId="crew-fleet-main"/>
    <main id="crew-fleet-main" tabIndex={-1}>
      <EnterprisePageHeader title={title} description={view === 'roster' ? roster[language].privacy : compliance[language].introCertificates} actions={<PageActions language={language} onRefresh={() => setGeneration(n => n + 1)}/>}/>
      <ContextLine language={language} details={view === 'roster' ? <p>{roster[language].privacy} {crewRosterNote(language)}</p> : <p>{compliance[language].introCertificates} {compliance[language].advisory}</p>}>
        <span>{shortNotice('declared', language)}</span></ContextLine>
      {view === 'roster' ? <RosterGrid key={generation} language={language} go={go}/> : <CertificateFleetGrid key={generation} language={language} go={go}/>}
    </main>
  </div>
}
