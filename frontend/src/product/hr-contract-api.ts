import { ApiError, request } from './api'
import { calendar } from './date-validation'
import { arr, bool, changeShape, decodeHr, guid, int, labelShape, listed, nul, one, optionalMember, rec, sourceKinds, text, time, type Check, type Listed, type PersonLabel, type StateChange } from './hr-api'

// SCREENS-HR-CONTRACT / 52.01 HR06-HR08. Closed shapes as in hr-api; which step is possible is decided only by the server (allowedActions).
export const contractStates = ['Draft', 'InReview', 'Active', 'EndRequested', 'Terminated', 'Superseded', 'Cancelled'] as const
export const ranks = ['Primary', 'Secondary'] as const
export const exitStates = ['Draft', 'InReview', 'Approved', 'Applied', 'Cancelled'] as const
export const transferStates = ['Draft', 'InReview', 'PartlyApproved', 'Approved', 'Applied', 'Cancelled'] as const
export const movementReasons = ['EnteredByMistake', 'DatesChanged', 'EvidenceMissing', 'AgreedByParties', 'PersonDecision', 'CompanyDecision', 'PeriodCompleted', 'Other'] as const
// A calendar day without a time. The server reads it in the company time zone stored with the contract.
const day: Check<string> = calendar

const typeActions = ['Active', 'Cancelled', 'Retired'] as const
export type ContractType = { id: string; legalEntityId: string; code: string; name: string; nameEn?: string | null; noticeDays: number | null; state: 'Draft' | 'Active' | 'Retired' | 'Cancelled'; approvedAt: string | null
  revision: number; version: number; allowedActions: typeof typeActions[number][]; stateChanges: StateChange[] | null }
export const contractTypeShape = optionalMember(rec<Omit<ContractType, 'nameEn'>>({ id: guid, legalEntityId: guid, code: text, name: text, noticeDays: nul(int), state: one(['Draft', 'Active', 'Retired', 'Cancelled']), approvedAt: nul(time),
  revision: int, version: int, allowedActions: arr(one(typeActions), 3), stateChanges: nul(arr(changeShape)) }), 'nameEn', nul(text))

const contractActions = ['Edit', 'Submit', 'Cancel', 'VerifyEvidence', 'RejectEvidence', 'Activate', 'Return', 'Reject', 'Renew', 'Correct', 'RequestEnd', 'ApproveEnd', 'RefuseEnd'] as const
export type ContractAction = typeof contractActions[number]
export type Contract = { id: string; employmentId: string; personId: string; legalEntityId: string; contractTypeId: string; contractTypeCode: string; contractTypeName: string
  previousContractId: string | null; replacedById: string | null; kind: 'Initial' | 'Renewal' | 'Correction'; code: string; rank: typeof ranks[number]; validFrom: string; lastDay: string | null
  effectiveLastDay: string | null; zoneId: string; sourceKind: typeof sourceKinds[number] | null; sourceRef: string | null; evidenceState: 'NotProvided' | 'PendingVerification' | 'Verified' | 'Rejected'
  state: typeof contractStates[number]; phase: 'Upcoming' | 'Running' | 'Past' | null; attention: 'Expired' | 'EndingSoon' | 'NoticeNotConfigured' | null; endLastDay: string | null; endSourceRef: string | null
  endReasonCode: typeof movementReasons[number] | null; submittedAt: string | null; activatedAt: string | null; documentFileId: string | null; revision: number; version: number; allowedActions: ContractAction[]
  person: PersonLabel | null; stateChanges: StateChange[] | null }
export const contractShape = rec<Contract>({ id: guid, employmentId: guid, personId: guid, legalEntityId: guid, contractTypeId: guid, contractTypeCode: text, contractTypeName: text,
  previousContractId: nul(guid), replacedById: nul(guid), kind: one(['Initial', 'Renewal', 'Correction']), code: text, rank: one(ranks), validFrom: day, lastDay: nul(day), effectiveLastDay: nul(day),
  zoneId: text, sourceKind: nul(one(sourceKinds)), sourceRef: nul(text), evidenceState: one(['NotProvided', 'PendingVerification', 'Verified', 'Rejected']), state: one(contractStates),
  phase: nul(one(['Upcoming', 'Running', 'Past'])), attention: nul(one(['Expired', 'EndingSoon', 'NoticeNotConfigured'])), endLastDay: nul(day), endSourceRef: nul(text),
  endReasonCode: nul(one(movementReasons)), submittedAt: nul(time), activatedAt: nul(time), documentFileId: nul(guid), revision: int, version: int, allowedActions: arr(one(contractActions), 13),
  person: nul(labelShape), stateChanges: nul(arr(changeShape)) })

export type Dependant = { kind: 'LeaveRequest' | 'Absence' | 'Assignment' | 'OpenCheckIn' | 'Contract' | 'ShiftRoster' | 'ShiftAttendance'
  | 'DepartmentHead' | 'ReportingPerson' | 'AccountLink'; recordId: string; state: string; from: string | null; to: string | null; blocks: boolean }
export type Impact = { items: Dependant[]; hidden: number; blocked: boolean; changedSinceSubmission: boolean }
const impactShape = rec<Impact>({ items: arr(rec<Dependant>({ kind: one(['LeaveRequest', 'Absence', 'Assignment', 'OpenCheckIn', 'Contract', 'ShiftRoster', 'ShiftAttendance',
  'DepartmentHead', 'ReportingPerson', 'AccountLink']), recordId: guid, state: text, from: nul(time), to: nul(time), blocks: bool })),
  hidden: int, blocked: bool, changedSinceSubmission: bool })

const exitActions = ['Edit', 'Submit', 'Withdraw', 'Approve', 'Return', 'Cancel', 'Apply'] as const
export type ExitAction = typeof exitActions[number]
export type ExitPlan = { id: string; employmentId: string; personId: string; legalEntityId: string; endAt: string; reasonCode: typeof movementReasons[number]; handoverRef: string | null
  state: typeof exitStates[number]; submittedAt: string | null; approvedAt: string | null; appliedAt: string | null; revision: number; version: number; allowedActions: ExitAction[]
  impact: Impact | null; person: PersonLabel | null; stateChanges: StateChange[] | null }
export const exitPlanShape = rec<ExitPlan>({ id: guid, employmentId: guid, personId: guid, legalEntityId: guid, endAt: time, reasonCode: one(movementReasons), handoverRef: nul(text), state: one(exitStates),
  submittedAt: nul(time), approvedAt: nul(time), appliedAt: nul(time), revision: int, version: int, allowedActions: arr(one(exitActions), 7), impact: nul(impactShape), person: nul(labelShape),
  stateChanges: nul(arr(changeShape)) })

const transferActions = ['Edit', 'Submit', 'Withdraw', 'ApproveSource', 'ApproveTarget', 'Return', 'Cancel', 'Apply'] as const
export type TransferAction = typeof transferActions[number]
export type Transfer = { id: string; personId: string; sourceEmploymentId: string; sourceLegalEntityId: string; targetEmploymentId: string; targetLegalEntityId: string; boundaryAt: string
  reasonCode: typeof movementReasons[number]; checklistRef: string | null; state: typeof transferStates[number]; submittedAt: string | null; sourceApprovedAt: string | null; targetApprovedAt: string | null
  appliedAt: string | null; revision: number; version: number; allowedActions: TransferAction[]; impact: Impact | null; person: PersonLabel | null; stateChanges: StateChange[] | null }
export const transferShape = rec<Transfer>({ id: guid, personId: guid, sourceEmploymentId: guid, sourceLegalEntityId: guid, targetEmploymentId: guid, targetLegalEntityId: guid, boundaryAt: time,
  reasonCode: one(movementReasons), checklistRef: nul(text), state: one(transferStates), submittedAt: nul(time), sourceApprovedAt: nul(time), targetApprovedAt: nul(time), appliedAt: nul(time),
  revision: int, version: int, allowedActions: arr(one(transferActions), 8), impact: nul(impactShape), person: nul(labelShape), stateChanges: nul(arr(changeShape)) })

const fileTypes = ['application/pdf', 'image/jpeg', 'image/png'] as const
export type ContractFile = { id: string; contractId: string; name: string; mime: typeof fileTypes[number]; length: number; state: 'Pending' | 'Receiving' | 'CleanTransport' | 'Abandoned'; current: boolean; createdAt: string; version: number }
export const contractFileShape = rec<ContractFile>({ id: guid, contractId: guid, name: text, mime: one(fileTypes), length: int, state: one(['Pending', 'Receiving', 'CleanTransport', 'Abandoned']), current: bool, createdAt: time, version: int })
export type ContractFiles = { items: ContractFile[]; canUpload: boolean; canOpen: boolean; available: boolean; maxBytes: number; allowedTypes: typeof fileTypes[number][] }
const contractFilesShape = rec<ContractFiles>({ items: arr(contractFileShape, 50), canUpload: bool, canOpen: bool, available: bool, maxBytes: int, allowedTypes: arr(one(fileTypes), 3) })
const sha256 = async (bytes: ArrayBuffer) => Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', bytes)), x => x.toString(16).padStart(2, '0')).join('').toUpperCase()
// The declared type, size and checksum are fixed first; then exactly these bytes are sent and scanned.
export async function sendContractFile(contract: string, file: File, csrf: string, signal: AbortSignal) {
  const path = `hr/contracts/${contract}/files`, bytes = await file.arrayBuffer()
  const staged = decodeHr(contractFileShape, await request<unknown>(path, signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': crypto.randomUUID() },
    body: JSON.stringify({ mime: file.type, length: bytes.byteLength, checksum: await sha256(bytes) }) }), x => x.contractId === contract)
  return decodeHr(contractFileShape, await request<unknown>(`${path}/${staged.id}/bytes`, signal, { method: 'PUT', headers: { 'Content-Type': file.type, 'X-CSRF-TOKEN': csrf }, body: bytes }), x => x.id === staged.id && x.state === 'CleanTransport')
}
export async function openContractFile(contract: string, file: ContractFile, csrf: string, signal: AbortSignal) {
  const path = `hr/contracts/${contract}/files/${file.id}`
  const access = decodeHr(rec<{ token: string; expiresAt: string }>({ token: text, expiresAt: time }), await request<unknown>(`${path}/access`, signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': csrf } }))
  const response = await fetch(`/api/v1/${path}/bytes`, { credentials: 'same-origin', signal, headers: { 'X-File-Capability': access.token } })
  if (!response.ok) throw new ApiError(response.status)
  const bytes = await response.arrayBuffer()
  if (bytes.byteLength !== file.length) throw new ApiError(502, 'invalid_hr_contract')
  return new Blob([bytes], { type: file.mime })
}

type Filters = { legalEntityId?: string; employmentId?: string; state?: string }
const list = async <T,>(shape: Check<T>, name: string, filters: Filters, signal: AbortSignal): Promise<Listed<T>> => {
  const p = new URLSearchParams(Object.entries(filters).filter(([, v]) => v)).toString()
  return decodeHr(listed(shape), await request<unknown>(`hr/${name}${p && '?' + p}`, signal))
}
const single = async <T extends { id: string; impact?: unknown }>(shape: Check<T>, name: string, id: string, signal: AbortSignal) =>
  // A detail always states what still depends on the employment; a missing list is never read as "nothing".
  decodeHr(shape, await request<unknown>(`hr/${name}/${id}`, signal), x => x.id.toLowerCase() === id.toLowerCase() && x.impact !== null)
export const contractApi = {
  files: async (id: string, signal: AbortSignal) => decodeHr(contractFilesShape, await request<unknown>(`hr/contracts/${id}/files`, signal), x => x.items.every(f => f.contractId.toLowerCase() === id.toLowerCase())),
  types: (legalEntityId: string, signal: AbortSignal) => list(contractTypeShape, 'contract-types', { legalEntityId }, signal),
  contracts: (filters: Filters, signal: AbortSignal) => list(contractShape, 'contracts', filters, signal),
  // Only what the company's own notice days ask for.
  due: (legalEntityId: string, signal: AbortSignal) => list(contractShape, 'contract-attention', { legalEntityId }, signal),
  contract: (id: string, signal: AbortSignal) => single(contractShape, 'contracts', id, signal),
  exits: (filters: Filters, signal: AbortSignal) => list(exitPlanShape, 'exit-plans', filters, signal),
  exit: (id: string, signal: AbortSignal) => single(exitPlanShape, 'exit-plans', id, signal),
  transfers: (filters: Filters, signal: AbortSignal) => list(transferShape, 'transfers', filters, signal),
  transfer: (id: string, signal: AbortSignal) => single(transferShape, 'transfers', id, signal),
}
