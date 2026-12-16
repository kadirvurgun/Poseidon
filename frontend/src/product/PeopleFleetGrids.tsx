import { useMemo, type ReactNode } from 'react'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { presentTitle } from '../lib/synthetic-text'
import { RecordState, say, showInstant } from './crew-planning-shared'
import { caseStates, controlStates, implementations, severities } from './cyber-records-api'
import { cyberCopy } from './CyberRecordsPanel'
import { formHref, recordAnchor } from './form-target'
import { operationCopy } from './OperationGrid'
import { RecordGrid } from './OperationRecordGrids'
import { peopleFleetApi, type CyberCaseFleetRow, type CyberControlFleetRow, type DocumentFleetRow, type InspectionFleetRow } from './people-fleet-api'

// UX-PEOPLE-GRID: cyber controls, cyber cases, assurance inspections and controlled documents of every vessel the reader may see. The page of
// one vessel owns the record and its steps; a row only leads there with the record, or one of its forms, open.
const s9 = localizedCopy('S9Wpc_tsx_copy'), dashboard = localizedCopy('CommandDashboard_tsx_copy'), shipOps = localizedCopy('ShipOpsFleet_tsx_copy'), assurance = localizedCopy('IndustryAssurance_tsx_copy')
type Props = { language: Locale; go: (href: string) => void; fallback?: ReactNode }
const codes = <T extends { code: string }>(language: Locale): GridColumn<T> => ({ key: 'code', keep: true, header: cyberCopy(language).f_code, value: r => r.code, cell: r => <bdi>{r.code}</bdi>, sortable: true })
const on = (path: string, vessel: string) => `${path}?vessel=${vessel}`

export function CyberControlFleet({ language, go, fallback }: Props) {
  const v = useMemo(() => cyberCopy(language), [language]), path = '/app/cyber-control'
  const open = (vessel: string, record: string, form?: string) => go(formHref(on(path, vessel), recordAnchor(record, form)))
  const columns = useMemo<GridColumn<CyberControlFleetRow>[]>(() => [codes(language),
    { key: 'title', header: v.f_title, value: r => r.title, cell: r => <bdi>{presentTitle(r.title) ?? r.title}</bdi>, sortable: true },
    { key: 'responsible', header: v.f_responsibleRole, value: r => r.responsibleRole, cell: r => r.responsibleRole === null ? v.notRecorded : <bdi>{r.responsibleRole}</bdi>, sortable: true },
    { key: 'implementation', header: v.f_implementationState, value: r => r.implementationState, cell: r => say(v, 'val_' + r.implementationState, r.implementationState), sortable: true, filter: { kind: 'select', options: implementations.map(value => ({ value, label: say(v, 'val_' + value, value) })) } },
    { key: 'state', header: v.status, keep: true, value: r => r.state, cell: r => <RecordState t={v} state={r.state}/>, sortable: true, filter: { kind: 'select', options: controlStates.map(value => ({ value, label: say(v, 'st_' + value) })) } },
    { key: 'savedAt', header: operationCopy(language).savedAt, value: r => r.savedAt, cell: r => <DateTimeText value={r.savedAt}/>, sortable: true }], [language, v])
  return <RecordGrid id="cyber-controls-fleet" label={dashboard[language].sec_cyber_controls} language={language} vessel={null} load={peopleFleetApi.controls} columns={columns} rowLabel={r => `${r.code} · ${r.vesselCode}`} fallback={fallback}
    open={(vessel, record) => record === 'new' ? go(formHref(on(path, vessel), 'control-new')) : open(vessel, record)} onVessel={vessel => go(on(path, vessel))}
    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'control-' + r.id) },
      { key: 'revise', kind: 'custom', selection: 'one', label: say(v, 'a_REVISE'), hidden: r => !r.canRevise, run: ([r]) => open(r.vesselId, r.id, 'REVISE-' + r.id) },
      { key: 'retire', kind: 'retire', selection: 'one', label: say(v, 'a_RETIRE'), hidden: r => !r.canRetire, run: ([r]) => open(r.vesselId, r.id, 'RETIRE-' + r.id) }]}/>
}

export function CyberCaseFleet({ language, go, fallback }: Props) {
  const v = useMemo(() => cyberCopy(language), [language]), path = '/app/cyber-incident'
  const open = (vessel: string, record: string, form?: string) => go(formHref(on(path, vessel), recordAnchor(record, form)))
  const columns = useMemo<GridColumn<CyberCaseFleetRow>[]>(() => [
    { key: 'caseNo', keep: true, header: v.f_code, value: r => r.caseNo, cell: r => <bdi>{r.caseNo}</bdi>, sortable: true },
    { key: 'summary', header: v.f_summary, value: r => r.summary, cell: r => <bdi>{presentTitle(r.summary) ?? r.summary}</bdi> },
    { key: 'severity', header: v.f_severity, value: r => r.severity, cell: r => say(v, 'val_' + r.severity, r.severity), sortable: true, filter: { kind: 'select', options: severities.map(value => ({ value, label: say(v, 'val_' + value, value) })) } },
    { key: 'observedAt', header: v.f_observedAt, value: r => r.observedAt, cell: r => r.observedAt ? showInstant(language, r.observedAt, v) : v.unknown, sortable: true },
    { key: 'state', header: v.status, keep: true, value: r => r.state, cell: r => <RecordState t={v} state={r.state}/>, sortable: true, filter: { kind: 'select', options: caseStates.map(value => ({ value, label: say(v, 'st_' + value) })) } }], [language, v])
  return <RecordGrid id="cyber-cases-fleet" label={dashboard[language].sec_cyber_case} language={language} vessel={null} load={peopleFleetApi.cases} columns={columns} rowLabel={r => `${r.caseNo} · ${r.vesselCode}`} fallback={fallback}
    open={(vessel, record) => record === 'new' ? go(formHref(on(path, vessel), 'case-new')) : open(vessel, record)} onVessel={vessel => go(on(path, vessel))}
    commands={[{ key: 'edit', kind: 'edit', label: v.a_CORRECT, hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'case-' + r.id) }]}/>
}

/** An inspection arrives as an import of another party and is never edited or removed; New stages an import on the chosen vessel. */
export function InspectionFleet({ language, go }: Props) {
  const t = assurance[language], words = t as Record<string, string>, path = '/app/industry-assurance'
  const columns = useMemo<GridColumn<InspectionFleetRow>[]>(() => [
    { key: 'reference', keep: true, header: t.reference, value: r => r.referenceNo, cell: r => <bdi>{r.referenceNo}</bdi>, sortable: true }, { key: 'date', header: t.date, value: r => r.inspectionDate, cell: r => <DateTimeText value={r.inspectionDate}/>, sortable: true },
    { key: 'applicability', header: t.applicability, value: r => r.applicability, sortable: true, cell: r => <Badge tone={r.applicability === 'APPLICABLE' ? 'neutral' : 'warning'}>{words['app_' + r.applicability] ?? r.applicability}</Badge>,
      filter: { kind: 'select', options: ['APPLICABLE', 'NOT_APPLICABLE', 'REVIEW_REQUIRED'].map(value => ({ value, label: words['app_' + value] })) } },
    { key: 'items', header: t.items, value: r => r.items, sortable: true, align: 'end' }, { key: 'openFindings', header: t.openFindings, value: r => r.openFindings, sortable: true, align: 'end' },
    { key: 'pending', header: t.pendingImport, keep: true, value: r => r.pendingImport ? t.import_PENDING_REVIEW : '', cell: r => r.pendingImport ? <Badge tone="warning">{t.import_PENDING_REVIEW}</Badge> : '—', sortable: true }], [t, words])
  return <RecordGrid id="assurance-inspections-fleet" label={t.inspections} language={language} vessel={null} load={peopleFleetApi.inspections} columns={columns} rowLabel={r => `${r.referenceNo} · ${r.vesselCode}`} emptyText={t.noInspections}
    open={(vessel, record) => go(record === 'new' ? formHref(on(path, vessel), 'import-new') : `${on(path, vessel)}&inspection=${record}`)} onVessel={vessel => go(on(path, vessel))}/>
}

/** A document is written and published in document control; here it is only opened for reading, through its recorded access. */
export function DocumentFleet({ language, go, vessel, onVessel }: Props & { vessel: string | null; onVessel: (vessel: string) => void }) {
  const t = s9[language], words = t as unknown as Record<string, string>
  const columns = useMemo<GridColumn<DocumentFleetRow>[]>(() => [codes(language),
    { key: 'title', header: operationCopy(language).title, value: r => r.title, cell: r => <bdi>{presentTitle(r.title) ?? r.title}</bdi>, sortable: true },
    { key: 'classification', header: localizedCopy('VesselRegistryWorkspace_tsx_copy')[language].classificationTitle, value: r => r.classification, cell: r => <Badge tone="neutral">{words['cl_' + r.classification] ?? r.classification}</Badge>, sortable: true,
      filter: { kind: 'select', options: ['INTERNAL', 'CONFIDENTIAL', 'RESTRICTED'].map(value => ({ value, label: words['cl_' + value] })) } },
    { key: 'latest', header: shipOps[language].revision, value: r => r.latestRevision, sortable: true, align: 'end' },
    { key: 'current', header: t.ps_EFFECTIVE, keep: true, value: r => r.currentRevision, sortable: true, cell: r => r.currentRevision === null ? <Badge tone="warning">{t.dcNotOperational}</Badge> : <Badge tone="neutral">r{r.currentRevision}</Badge> }], [language, t, words])
  return <RecordGrid id="controlled-documents-fleet" label={t.dcDocuments} language={language} vessel={vessel} load={peopleFleetApi.documents} columns={columns} canNew={false} rowLabel={r => `${r.code} · ${r.vesselCode}`} fallback={null}
    open={(to, record) => go(`/app/document-compare/${to}?document=${record}`)} onVessel={onVessel}/>
}
