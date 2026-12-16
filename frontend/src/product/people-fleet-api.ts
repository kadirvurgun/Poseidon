import { bool, guid, int, nul, one, rec, text, time } from './hr-api'
import { code, day, fleet, named, type Named } from './operation-records-api'

// UX-PEOPLE-GRID client contract: crew, crew certificates, cyber controls and cases, assurance inspections and controlled documents of every
// vessel the reader may see. Closed shapes only; a row holds what the list of one vessel shows. The server decides every step again.
const presences = ['Draft', 'Unknown', 'Stale', 'OutsidePeriod', 'PlannedDeclaration', 'OnboardDeclaration'] as const
export type CrewFleetRow = Named & { fullName: string | null; privacyScope: string; rank: string | null; capacity: string | null; department: string | null; nationality: string | null; nationalityState: string
  from: string | null; to: string | null; presenceState: typeof presences[number]; profileStatus: string; canEdit: boolean }
const crewRow0 = rec<CrewFleetRow>({ ...named, fullName: nul(text), privacyScope: text, rank: nul(text), capacity: nul(text), department: nul(text), nationality: nul(text), nationalityState: text, from: nul(day), to: nul(day),
  presenceState: one(presences), profileStatus: text, canEdit: bool })
// A name arrives only together with the right to see it.
const crewRow = (v: unknown): v is CrewFleetRow => crewRow0(v) && (v.fullName === null || v.privacyScope === 'IdentityPermitted')
const nameStates = ['Visible', 'NotRecorded', 'Restricted', 'Unavailable'] as const
export type CrewCertificateFleetRow = Named & { assignmentId: string; displayName: string | null; nameState: typeof nameStates[number]; positionCode: string | null; rank: string | null; certificateTypeReference: string | null; issueDate: string | null
  expiryDate: string | null; endorsementRequired: boolean | null; endorsementExpiry: string | null; status: string; assertionDuty: string | null; assertionAt: string | null; syncState: string }
const crewCertificateRow0 = rec<CrewCertificateFleetRow>({ ...named, assignmentId: guid, displayName: nul(text), nameState: one(nameStates), positionCode: nul(text), rank: nul(text), certificateTypeReference: nul(text), issueDate: nul(day),
  expiryDate: nul(day), endorsementRequired: nul(bool), endorsementExpiry: nul(day), status: text, assertionDuty: nul(text), assertionAt: nul(time), syncState: text })
const crewCertificateRow = (v: unknown): v is CrewCertificateFleetRow => crewCertificateRow0(v) && (v.nameState === 'Visible') === (v.displayName !== null)
export type CyberControlFleetRow = Named & { code: string; title: string; responsibleRole: string | null; implementationState: string; state: string; version: number; canEdit: boolean; canRevise: boolean; canRetire: boolean; savedAt: string }
const controlRow = rec<CyberControlFleetRow>({ ...named, code: text, title: text, responsibleRole: nul(text), implementationState: code, state: code, version: int, canEdit: bool, canRevise: bool, canRetire: bool, savedAt: time })
export type CyberCaseFleetRow = Named & { caseNo: string; summary: string; severity: string; observedAt: string | null; state: string; version: number; canEdit: boolean; savedAt: string }
const caseRow = rec<CyberCaseFleetRow>({ ...named, caseNo: text, summary: text, severity: code, observedAt: nul(time), state: code, version: int, canEdit: bool, savedAt: time })
export type InspectionFleetRow = Named & { referenceNo: string; inspectionDate: string; state: string; applicability: string; items: number; openFindings: number; pendingImport: boolean }
const inspectionRow = rec<InspectionFleetRow>({ ...named, referenceNo: text, inspectionDate: day, state: code, applicability: code, items: int, openFindings: int, pendingImport: bool })
export type DocumentFleetRow = Named & { code: string; title: string; classification: string; currentRevision: number | null; latestRevision: number; holdActive: boolean; retentionState: string; disposalState: string }
const documentRow = rec<DocumentFleetRow>({ ...named, code: text, title: text, classification: code, currentRevision: nul(int), latestRevision: int, holdActive: bool, retentionState: text, disposalState: text })

export const peopleFleetApi = {
  crew: (only: string | null, signal: AbortSignal) => fleet(crewRow)('crew-roster/fleet', only, signal),
  certificates: (only: string | null, signal: AbortSignal) => fleet(crewCertificateRow)('crew-certificates/fleet', only, signal),
  controls: (only: string | null, signal: AbortSignal) => fleet(controlRow)('cyber-controls/fleet', only, signal),
  cases: (only: string | null, signal: AbortSignal) => fleet(caseRow)('cyber-incidents/fleet', only, signal),
  inspections: (only: string | null, signal: AbortSignal) => fleet(inspectionRow)('industry-assurance/fleet', only, signal),
  documents: (only: string | null, signal: AbortSignal) => fleet(documentRow)('controlled-documents/fleet', only, signal),
}
