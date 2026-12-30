import type { ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { DateTimeText } from '../components/DateTimeText'
import type { Locale } from '../i18n'
import { AboutNote, RecordFacts, type FieldSize } from '../components/patterns'
import { isIsoDay } from '../lib/datetime'
import { localizedCopy, localizedLabel, localizedText, localizedTuple } from '../i18n/messages'
import { certificateListPath, certificateLocationPath, type CertificateLocation } from './certificate-location'
import { certificateTemporal, renewalFields, renewalRowStart } from './certificate-copy'
import { certificateMetadataLabels, declarationLabels } from './certificate-metadata'
import { CertificateRenewalWorkflowPanel, RENEWAL_ACTIONS, RenewalStateBadge } from './CertificateRenewalWorkflowPanel'
import { CertificateSummary } from './CertificateSummary'
import { RecordHead } from './OperationRecordView'
import type { CertificateDto, RenewalDto } from './certificates-api'
import type { CertificateWorkspaceSource } from './certificate-workspace-model'
import './hr.css'

// UX-SAFETY-GRID: one certificate or one renewal, read only. Its actions stand in the title row and open their own address; a superseded
// certificate and an older revision offer none. Nothing here says that a certificate is valid.
type Props = { route: CertificateLocation; source: CertificateWorkspaceSource; language: Locale; onNavigate: (href: string) => void }
const risk = localizedCopy('RiskWorkspace_tsx_copy')
type Rows = readonly (readonly [string, ReactNode, FieldSize?, boolean?])[]
const Facts = ({ groups }: { groups: readonly (readonly [string | undefined, Rows])[] }) => <RecordFacts groups={groups.map(([title, rows]) => ({ title, items: rows.map(([label, value, size, rowStart]) => ({ key: label, label, value, size, rowStart })) }))}/>
const words = (language: Locale, value: string | null) => value === null ? localizedText(language, 'pairs.m_ee32b29512abd890') : isIsoDay(value) ? <DateTimeText value={value}/> : <bdi>{value}</bdi>
const name = (row: CertificateDto, language: Locale) => row.content.documentName ?? row.content.metadata.declaration.certificateTypeReference ?? row.content.metadata.declaration.certificateNumber ?? localizedText(language, 'pairs.m_508a3af9057ca93b')

export function CertificateRecordHead({ route, source, language, onNavigate }: Props) {
  const en = language === 'en', nav = { back: certificateListPath(route), go: onNavigate }, at = (mode?: 'edit' | 'remove') => certificateLocationPath({ ...route, mode })
  const record = route.page === 'center' ? source.certificate : null, renewal = route.page === 'renewal' ? source.renewal : null
  if (renewal) return <RecordHead language={language} nav={nav} title={<>{localizedText(language, 'pairs.m_89e95c66ebe0bd3e')}{source.certificate && <> · <bdi>{name(source.certificate, language)}</bdi></>}</>} badges={<RenewalStateBadge state={renewal.state} language={language}/>}
    edit={route.mode !== 'edit' && renewal.canEdit && renewal.currentRevision ? () => onNavigate(at('edit')) : null}
    remove={route.mode !== 'remove' && renewal.allowedTransitions.includes('CANCEL') ? { label: localizedText(language, RENEWAL_ACTIONS.CANCEL), run: () => onNavigate(at('remove')) } : null}/>
  if (record) return <RecordHead language={language} nav={nav} title={<bdi>{name(record, language)}</bdi>}
    badges={<><Badge tone={record.calendar.state === 'EXPIRED' ? 'danger' : record.calendar.state === 'VALID' ? 'neutral' : 'warning'}>{certificateTemporal(record.calendar.state, en)}</Badge><Badge tone="neutral" data-status={record.state}>{record.state === 'SUPERSEDED' ? risk[language].st_SUPERSEDED : risk[language].st_DRAFT}</Badge></>}
    edit={route.mode !== 'edit' && record.canEdit && record.currentRevision ? () => onNavigate(at('edit')) : null}
    actions={source.renewalCaps?.canWrite && record.currentRevision && record.state !== 'SUPERSEDED' && <Button type="button" size="sm" variant="outline" onClick={() => onNavigate(certificateLocationPath({ page: 'renewal', vessel: route.vessel, id: null, certificateId: record.id, offset: 0 }))}>{localizedText(language, 'pairs.m_b562720e1bac5a5e')}</Button>}/>
  // A new certificate, or a renewal that is started for a certificate.
  return <RecordHead language={language} nav={nav} title={localizedText(language, route.page === 'center' ? 'pairs.m_cdb347fbf23ff713' : 'pairs.m_b562720e1bac5a5e')}/>
}

export function CertificateFacts({ record, language }: { record: CertificateDto; language: Locale }) {
  const en = language === 'en', c = record.content, m = c.metadata, label = (key: string) => localizedText(language, key)
  const available = c.availability === null ? label('pairs.m_a5a7675bd7000dbd') : label({ Available: 'pairs.m_234d28f884ac32b6', Missing: 'pairs.m_64db0f6687a1b350', Review: 'pairs.m_5c7e52f1cd883154' }[c.availability])
  return <section aria-label={label('pairs.m_ea03b2507d92ca14')}><h3>{label('pairs.m_ea03b2507d92ca14')}</h3>
    {/* The same sections and columns as the form. */}
    <Facts groups={[[label('pairs.m_1f53a4cdfbbf5985'), [[label('pairs.m_fd67fb611a66fe30'), words(language, c.documentName)], [label('pairs.m_9bfd71e78b494846'), words(language, c.regulatoryBasis)], [label('pairs.m_59684b2de6555add'), words(language, c.declaredFlag)],
        [label('pairs.m_628e6b3597efbb09'), words(language, c.surveyWindowStart), undefined, true], [label('pairs.m_1b853a028343f20e'), words(language, c.surveyWindowEnd)], [label('pairs.m_f5f657ff5920e9f4'), available]]],
      [label('pairs.m_fe2bd06e2567f248'), (['certificateTypeReference', 'certificateNumber', 'issuer', 'issueDate', 'expiryDate', 'limitations'] as const).map(key => [localizedTuple(declarationLabels[key], en, 0), words(language, m.declaration[key]), key === 'limitations' ? 'full' : undefined, key === 'issueDate'] as const)],
      [label('pairs.m_aeb22a0e4e9c686c'), (['sourceSystem', 'renewalLeadDaysNumeric', 'notes'] as const).map(key => [localizedTuple(certificateMetadataLabels[key], en, 0), words(language, m[key]), key === 'notes' ? 'full' : undefined] as const)]]}/>
    <CertificateSummary row={record} language={language} beside/>
  </section>
}

export function RenewalFacts({ renewal, certificate, vessel, owner, mode, language, onDirty, onApplied }: { renewal: RenewalDto; certificate: CertificateDto; vessel: string; owner: string; mode?: 'edit' | 'remove'; language: Locale; onDirty: (value: boolean) => void; onApplied: (receipt: RenewalDto) => void }) {
  const en = language === 'en', c = renewal.content, label = (key: string) => localizedText(language, key), yes = (v: boolean | null) => label(v === null ? 'pairs.m_a5a7675bd7000dbd' : v ? 'pairs.m_13ec430971cbc4d6' : 'pairs.m_2cd3fe348e592de7')
  const steps = <CertificateRenewalWorkflowPanel key={`${owner}/${renewal.id}/${renewal.version}/${mode ?? 'view'}`} first={mode === 'remove' ? 'CANCEL' : undefined} vessel={vessel} record={renewal} enabled language={language} onDirty={onDirty} onApplied={onApplied}/>
  return <>
    {/* The cancel address shows its step directly under the title. */}
    {mode === 'remove' && steps}
    <section aria-label={label('pairs.m_cd79c8e8146b7e1d')}><h3>{label('pairs.m_cd79c8e8146b7e1d')}</h3>
      <Facts groups={[[undefined, [...renewalFields.map(([key, e, t]) => [localizedLabel({ en: e, tr: t }, en), words(language, c[key]), undefined, renewalRowStart.includes(key)] as const), [label('pairs.m_62ed9a9257e07811'), label(c.ownerRoleId === null ? 'pairs.m_f0469a54ecf94f73' : 'pairs.m_757b3858bfe2b087')],
        [label('pairs.m_e92ed1891cbf5171'), yes(c.requiredSurvey)], [label('pairs.m_d8e071f454301dd3'), yes(c.requiredDocuments)], [label('pairs.m_46c645f01757020a'), yes(c.requiredActions)]]]]}/>
      {(renewal.certificateRevision !== certificate.revision || renewal.certificateVersion !== certificate.version) && <p role="alert">{label('pairs.m_fb88f406a071208b')}</p>}
    </section>
    {mode !== 'remove' && steps}
    <CertificateSummary row={certificate} language={language}/>
    {/* UAT-QA-031: standing explanation of replacement links, in the record's About note. */}
    <AboutNote language={language}>{label('pairs.m_7e4e96172f321199')}</AboutNote>
  </>
}
