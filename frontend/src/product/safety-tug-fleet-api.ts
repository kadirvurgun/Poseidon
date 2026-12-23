import { bool, guid, int, nul, one, rec, text, time } from './hr-api'
import { renewalStates, temporalStates, type CertificateTemporalState, type RenewalState } from './certificates-api'
import { drydockStates, logStates, watches } from './field-ops-api'
import { code, day, fleet, named, type Named } from './operation-records-api'

// UX-SAFETY-GRID client contract: certificates, renewals, tug daily logs and drydock packages of every vessel the reader may see (or of one).
// Closed server shapes only; canEdit/canRenew/canCancel are the steps of the record in its present state and the server decides again.
export type CertificateRow = Named & { revision: number; version: number; typeReference: string | null; certificateNumber: string | null; documentName: string | null; issuer: string | null; issueDate: string | null; expiryDate: string | null
  temporalState: CertificateTemporalState; daysToExpiry: number | null; state: 'DRAFT' | 'SUPERSEDED'; blockers: string[]; verification: string | null; verificationCurrent: boolean; canEdit: boolean; canRenew: boolean; savedAt: string | null }
const words = (v: unknown): v is string[] => Array.isArray(v) && v.length <= 32 && v.every(x => code(x))
const signed = (v: unknown): v is number => typeof v === 'number' && Number.isSafeInteger(v)
const certificateRow0 = rec<CertificateRow>({ ...named, revision: int, version: int, typeReference: nul(text), certificateNumber: nul(text), documentName: nul(text), issuer: nul(text), issueDate: nul(day), expiryDate: nul(day),
  temporalState: one(temporalStates), daysToExpiry: nul(signed), state: one(['DRAFT', 'SUPERSEDED']), blockers: words, verification: nul(code), verificationCurrent: bool, canEdit: bool, canRenew: bool, savedAt: nul(time) })
// A superseded certificate is history: it is never edited or renewed again.
const certificateRow = (v: unknown): v is CertificateRow => certificateRow0(v) && (v.state !== 'SUPERSEDED' || !v.canEdit && !v.canRenew)
export type RenewalRow = Named & { revision: number; version: number; certificateId: string; typeReference: string | null; certificateNumber: string | null; certificateExpiry: string | null; renewalType: string | null; dueDate: string | null
  state: RenewalState; blockerCount: number; canEdit: boolean; canCancel: boolean; savedAt: string }
const renewalRow = rec<RenewalRow>({ ...named, revision: int, version: int, certificateId: guid, typeReference: nul(text), certificateNumber: nul(text), certificateExpiry: nul(day), renewalType: nul(text), dueDate: nul(day),
  state: one(renewalStates), blockerCount: int, canEdit: bool, canCancel: bool, savedAt: time })
export type LogRow = Named & { logDate: string; watch: typeof watches[number]; revision: number; version: number; state: typeof logStates[number]; missingCount: number; canEdit: boolean; savedAt: string }
const logRow = rec<LogRow>({ ...named, logDate: day, watch: one(watches), revision: int, version: int, state: one(logStates), missingCount: int, canEdit: bool, savedAt: time })
export type DrydockRow = Named & { revision: number; version: number; state: typeof drydockStates[number]; projectReference: string | null; yard: string | null; plannedStart: string | null; plannedFinish: string | null
  actualStart: string | null; actualFinish: string | null; items: number; canEdit: boolean; canCancel: boolean; savedAt: string }
const drydockRow = rec<DrydockRow>({ ...named, revision: int, version: int, state: one(drydockStates), projectReference: nul(text), yard: nul(text), plannedStart: nul(day), plannedFinish: nul(day), actualStart: nul(time), actualFinish: nul(time),
  items: int, canEdit: bool, canCancel: bool, savedAt: time })

export const safetyTugFleetApi = {
  certificates: (only: string | null, signal: AbortSignal) => fleet(certificateRow)('certificate-command-center/fleet', only, signal),
  renewals: (only: string | null, signal: AbortSignal) => fleet(renewalRow)('renewal-workflow/fleet', only, signal),
  dailyLogs: (only: string | null, signal: AbortSignal) => fleet(logRow)('tug-daily-logs/fleet', only, signal),
  drydock: (only: string | null, signal: AbortSignal) => fleet(drydockRow)('drydock-packages/fleet', only, signal),
}
