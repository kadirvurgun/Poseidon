import { useMemo } from 'react'
import type { GridColumn } from '../components/patterns'
import { DateTimeText } from '../components/DateTimeText'
import { Badge } from '../components/ui/badge'
import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { certificateTemporal } from './certificate-copy'
import { renewalStates, temporalStates } from './certificates-api'
import { RENEWAL_ACTIONS, RENEWAL_STATES, RenewalStateBadge } from './CertificateRenewalWorkflowPanel'
import { operationCopy } from './OperationGrid'
import { RecordGrid } from './OperationRecordGrids'
import type { RecordMode } from './operation-record-route'
import { safetyTugFleetApi, type CertificateRow, type RenewalRow } from './safety-tug-fleet-api'

// UX-SAFETY-GRID: the certificate pages open on their records, those of every vessel the reader may see or of the chosen one. The calendar
// state is the declared date against today, never a statement that a certificate is valid. A superseded certificate is viewed only.
const survey = localizedCopy('SurveyWorkspace_tsx_copy'), shipOps = localizedCopy('ShipOpsFleet_tsx_copy'), risk = localizedCopy('RiskWorkspace_tsx_copy'), operationState = localizedCopy('ShipOpsLifecyclePanel_tsx_copy')
const typeKey = 'pairs.m_02bf68d3d0c738c1', numberKey = 'pairs.m_c7de1be23dbdbf03', unknownKey = 'pairs.m_ee32b29512abd890'
type Open = (vessel: string, record: string, mode?: RecordMode) => void
const saved = <T extends { savedAt: string | null }>(language: Locale): GridColumn<T> => ({ key: 'savedAt', header: operationCopy(language).savedAt, value: r => r.savedAt ?? '', cell: r => r.savedAt ? <DateTimeText value={r.savedAt}/> : shipOps[language].unknown, sortable: true })
const certificateName = (r: CertificateRow, language: Locale) => r.documentName ?? r.typeReference ?? r.certificateNumber ?? localizedText(language, 'pairs.m_508a3af9057ca93b')

export function CertificateGrid({ vessel, label, language, open, renew, onVessel }: { vessel: string | null; label: string; language: Locale; open: Open; renew: (vessel: string, certificate: string) => void; onVessel: (vessel: string) => void }) {
  const en = language === 'en'
  const columns = useMemo<GridColumn<CertificateRow>[]>(() => { const unknown = localizedText(language, unknownKey), words = (v: string | null) => v === null ? unknown : <bdi>{v}</bdi>
    const states = { DRAFT: risk[language].st_DRAFT, SUPERSEDED: risk[language].st_SUPERSEDED }
    return [
      // QA-043: the name, number and expiry of the certificate stay in sight (the list showed only vessel, calendar and state); type and issuer
      // wait in the column chooser.
      { key: 'name', keep: true, header: localizedText(language, 'pairs.m_fd67fb611a66fe30'), value: r => certificateName(r, language), cell: r => <bdi>{certificateName(r, language)}</bdi>, sortable: true },
      { key: 'type', defaultHidden: true, header: localizedText(language, typeKey), value: r => r.typeReference ?? '', cell: r => words(r.typeReference), sortable: true, filter: { kind: 'text' } },
      { key: 'number', keep: true, header: localizedText(language, numberKey), value: r => r.certificateNumber ?? '', cell: r => words(r.certificateNumber), sortable: true },
      { key: 'issuer', defaultHidden: true, header: survey[language].issuer, value: r => r.issuer ?? '', cell: r => words(r.issuer), sortable: true },
      { key: 'expiry', keep: true, header: survey[language].expiry, value: r => r.expiryDate ?? '', cell: r => r.expiryDate ? <DateTimeText value={r.expiryDate}/> : words(null), sortable: true },
      { key: 'calendar', keep: true, header: localizedText(language, 'pairs.m_74edb9597529c78a'), value: r => r.temporalState, sortable: true, filter: { kind: 'select', options: temporalStates.map(value => ({ value, label: certificateTemporal(value, en) })) },
        cell: r => <Badge tone={r.temporalState === 'EXPIRED' ? 'danger' : r.temporalState === 'VALID' ? 'neutral' : 'warning'} data-calendar={r.temporalState}>{certificateTemporal(r.temporalState, en)}</Badge> },
      { key: 'state', keep: true, header: operationState[language].state, value: r => r.state, cell: r => <Badge tone="neutral" data-status={r.state}>{states[r.state]}</Badge>, sortable: true, filter: { kind: 'select', options: Object.entries(states).map(([value, text]) => ({ value, label: text })) } },
      saved(language)] }, [en, language])
  return <RecordGrid id="certificates" label={label} language={language} vessel={vessel} load={safetyTugFleetApi.certificates} columns={columns} rowLabel={r => `${certificateName(r, language)} · ${r.vesselCode}`} open={open} onVessel={onVessel}

    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'renew', kind: 'custom', selection: 'one', label: localizedText(language, 'pairs.m_b562720e1bac5a5e'), hidden: r => !r.canRenew, run: ([r]) => renew(r.vesselId, r.id) }]}/>
}

// A renewal starts at its certificate, so the list offers no New. Cancel is the CANCEL step of the workflow, only before an application was recorded.
export function RenewalGrid({ vessel, label, language, open, onVessel }: { vessel: string | null; label: string; language: Locale; open: Open; onVessel: (vessel: string) => void }) {
  const columns = useMemo<GridColumn<RenewalRow>[]>(() => { const unknown = localizedText(language, unknownKey), words = (v: string | null) => v === null ? unknown : <bdi>{v}</bdi>, fields = localizedCopy('S10Wpc_tsx_copy')[language].renewalOffline.fields
    return [
      { key: 'type', header: localizedText(language, typeKey), value: r => r.typeReference ?? '', cell: r => words(r.typeReference), sortable: true, filter: { kind: 'text' } },
      { key: 'number', header: localizedText(language, numberKey), value: r => r.certificateNumber ?? '', cell: r => words(r.certificateNumber), sortable: true },
      { key: 'expiry', header: survey[language].expiry, value: r => r.certificateExpiry ?? '', cell: r => r.certificateExpiry ? <DateTimeText value={r.certificateExpiry}/> : words(null), sortable: true },
      { key: 'due', header: fields.dueDate, value: r => r.dueDate ?? '', cell: r => r.dueDate ? <DateTimeText value={r.dueDate}/> : words(null), sortable: true },
      { key: 'state', keep: true, header: operationState[language].state, value: r => r.state, cell: r => <RenewalStateBadge state={r.state} language={language}/>, sortable: true, filter: { kind: 'select', options: renewalStates.map(value => ({ value, label: localizedText(language, RENEWAL_STATES[value]) })) } },
      { key: 'blockers', header: shipOps[language].blockers, value: r => r.blockerCount, align: 'end', sortable: true }, saved(language)] }, [language])
  return <RecordGrid id="certificate-renewals" label={label} language={language} vessel={vessel} load={safetyTugFleetApi.renewals} columns={columns} canNew={false} open={open} onVessel={onVessel}
    rowLabel={r => `${r.typeReference ?? r.certificateNumber ?? localizedText(language, 'pairs.m_89e95c66ebe0bd3e')} · ${r.vesselCode}`} emptyText={localizedText(language, 'pairs.m_a9d17cd187701742')}
    commands={[{ key: 'edit', kind: 'edit', hidden: r => !r.canEdit, run: ([r]) => open(r.vesselId, r.id, 'edit') },
      { key: 'cancel', kind: 'delete', selection: 'one', label: localizedText(language, RENEWAL_ACTIONS.CANCEL), hidden: r => !r.canCancel, run: ([r]) => open(r.vesselId, r.id, 'remove') }]}/>
}
