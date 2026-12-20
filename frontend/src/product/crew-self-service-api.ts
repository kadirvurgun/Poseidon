import { ApiError, request } from './api'
import { arr, bool, decodeHr, guid, int, labelShape, nul, one, rec, text, time, type Check, type PersonLabel } from './hr-api'
import { day, long } from './operation-records-api'
import { recordCommand, recordSender } from './record-command'

// NP-06 /api/v1/me/profile and /api/v1/crew-self-service. Closed shapes: a draft shown as verified without a review, or a
// certificate counted as current without a verification, is refused instead of being shown.
export const linkStates = ['LINKED', 'NOT_LINKED', 'AMBIGUOUS'] as const
export const draftStates = ['DRAFT', 'VERIFIED', 'REJECTED', 'WITHDRAWN'] as const
export const requestStates = ['OPEN', 'DONE', 'DECLINED', 'WITHDRAWN'] as const
export const expiryStates = ['NOT_VERIFIED', 'UNKNOWN', 'EXPIRED', 'CURRENT'] as const
export const fileStates = ['NotProvided', 'Pending', 'Receiving', 'CleanTransport', 'Abandoned'] as const
export const reviewDecisions = ['VERIFY', 'REJECT'] as const
export const requestDecisions = ['DONE', 'DECLINED'] as const
const visibility = ['Visible', 'NotRecorded', 'Restricted', 'Unavailable'] as const

export type SelfPersonal = { nameState: typeof visibility[number]; fullName: string | null; employeeNo: string | null; detailState: typeof visibility[number]; nationality: string | null
  dateOfBirth: string | null; passportExpiry: string | null; seamanBookExpiry: string | null; medicalExpiry: string | null; preferredLanguage: string | null; contactPhone: string | null
  email: string | null; emergencyContact: string | null }
export type SelfCredential = { id: string; certificateType: string | null; issueDate: string | null; expiryDate: string | null; verification: string; expiry: typeof expiryStates[number]; daysLeft: number | null }
export type SelfDraft = { id: string; certificateType: string; certificateNumber: string | null; issuer: string | null; issueDate: string | null; expiryDate: string | null; state: typeof draftStates[number]
  expiry: typeof expiryStates[number]; fileState: typeof fileStates[number]; reviewReason: string | null; reviewedAt: string | null; createdAt: string; version: number; canWithdraw: boolean; canUpload: boolean }
export type SelfRequest = { id: string; field: string; requested: string; state: typeof requestStates[number]; decisionNote: string | null; decidedAt: string | null; createdAt: string; version: number }
export type SelfRest = { id: string; vesselCode: string; coverageStart: string; coverageEnd: string; state: string; workSeconds: number; restSeconds: number; unknownSeconds: number }
export type SelfAppraisal = { id: string; vesselId: string; periodFrom: string; periodTo: string; state: string; acknowledgement: string | null }
export type SelfAssignment = { id: string; vesselCode: string; vesselName: string; positionCode: string | null; rank: string | null; from: string | null; to: string | null; status: string }
export type SelfRotation = { id: string; vesselCode: string; planningReason: string; plannedReliefOn: string | null; proposedFrom: string | null; proposedTo: string | null; state: string }
export type SelfProfile = { linkState: typeof linkStates[number]; personal: SelfPersonal | null; credentials: SelfCredential[]; drafts: SelfDraft[]; requests: SelfRequest[]; rest: SelfRest[]
  appraisals: SelfAppraisal[]; assignments: SelfAssignment[]; rotation: SelfRotation[]; canUploadFiles: boolean; maxBytes: number; allowedTypes: string[]; correctionFields: string[]; qualifications: string[] }

const personal = rec<SelfPersonal>({ nameState: one(visibility), fullName: nul(text), employeeNo: nul(text), detailState: one(visibility), nationality: nul(text), dateOfBirth: nul(day),
  passportExpiry: nul(day), seamanBookExpiry: nul(day), medicalExpiry: nul(day), preferredLanguage: nul(text), contactPhone: nul(text), email: nul(text), emergencyContact: nul(text) })
const credential0 = rec<SelfCredential>({ id: guid, certificateType: nul(text), issueDate: nul(day), expiryDate: nul(day), verification: text, expiry: one(expiryStates), daysLeft: (v): v is number | null => v === null || typeof v === 'number' && Number.isSafeInteger(v) })
// A register certificate counts only when its current revision is verified.
const credential: Check<SelfCredential> = (v): v is SelfCredential => credential0(v) && (v.expiry === 'NOT_VERIFIED') === (v.verification !== 'Verified')
const draft0 = rec<SelfDraft>({ id: guid, certificateType: text, certificateNumber: nul(text), issuer: nul(text), issueDate: nul(day), expiryDate: nul(day), state: one(draftStates), expiry: one(expiryStates),
  fileState: one(fileStates), reviewReason: nul(long), reviewedAt: nul(time), createdAt: time, version: int, canWithdraw: bool, canUpload: bool })
// A draft is never counted before it was verified, and a decision always carries its time.
const draft: Check<SelfDraft> = (v): v is SelfDraft => draft0(v) && (v.state === 'VERIFIED' || v.expiry === 'NOT_VERIFIED') && (v.state === 'DRAFT' || v.state === 'WITHDRAWN' || v.reviewedAt !== null)
  && (!v.canWithdraw || v.state === 'DRAFT')
const request0 = rec<SelfRequest>({ id: guid, field: text, requested: long, state: one(requestStates), decisionNote: nul(long), decidedAt: nul(time), createdAt: time, version: int })
const requestRow: Check<SelfRequest> = (v): v is SelfRequest => request0(v) && (v.state === 'OPEN' || v.state === 'WITHDRAWN' || v.decidedAt !== null)
const seconds: Check<number> = int
const rest = rec<SelfRest>({ id: guid, vesselCode: text, coverageStart: time, coverageEnd: time, state: text, workSeconds: seconds, restSeconds: seconds, unknownSeconds: seconds })
const appraisal = rec<SelfAppraisal>({ id: guid, vesselId: guid, periodFrom: day, periodTo: day, state: text, acknowledgement: nul(text) })
const assignment = rec<SelfAssignment>({ id: guid, vesselCode: text, vesselName: text, positionCode: nul(text), rank: nul(text), from: nul(day), to: nul(day), status: text })
const rotation = rec<SelfRotation>({ id: guid, vesselCode: text, planningReason: text, plannedReliefOn: nul(day), proposedFrom: nul(day), proposedTo: nul(day), state: text })
const profile0 = rec<SelfProfile>({ linkState: one(linkStates), personal: nul(personal), credentials: arr(credential, 100), drafts: arr(draft, 100), requests: arr(requestRow, 50), rest: arr(rest, 60),
  appraisals: arr(appraisal, 100), assignments: arr(assignment, 100), rotation: arr(rotation, 100), canUploadFiles: bool, maxBytes: int, allowedTypes: arr(text, 10), correctionFields: arr(text, 20), qualifications: arr(text, 10) })
// Without one linked person nothing of a person is sent.
export const profileShape: Check<SelfProfile> = (v): v is SelfProfile => profile0(v) && (v.linkState === 'LINKED' ? v.personal !== null
  : v.personal === null && [v.credentials, v.drafts, v.requests, v.rest, v.appraisals, v.assignments, v.rotation].every(x => x.length === 0))

export type ReviewDraft = { id: string; person: PersonLabel; certificateType: string; certificateNumber: string | null; issuer: string | null; issueDate: string | null; expiryDate: string | null
  state: typeof draftStates[number]; fileState: typeof fileStates[number]; createdAt: string; version: number; canReview: boolean; canOpenFile: boolean }
export type ReviewRequest = { id: string; person: PersonLabel; field: string; requested: string; state: typeof requestStates[number]; createdAt: string; version: number; canDecide: boolean }
export type ReviewPage = { drafts: ReviewDraft[]; requests: ReviewRequest[]; readsDrafts: boolean; readsRequests: boolean }
const reviewDraft0 = rec<ReviewDraft>({ id: guid, person: labelShape, certificateType: text, certificateNumber: nul(text), issuer: nul(text), issueDate: nul(day), expiryDate: nul(day), state: one(draftStates),
  fileState: one(fileStates), createdAt: time, version: int, canReview: bool, canOpenFile: bool })
const reviewDraft: Check<ReviewDraft> = (v): v is ReviewDraft => reviewDraft0(v) && (!v.canReview || v.state === 'DRAFT') && (!v.canOpenFile || v.fileState === 'CleanTransport')
const reviewRequest0 = rec<ReviewRequest>({ id: guid, person: labelShape, field: text, requested: long, state: one(requestStates), createdAt: time, version: int, canDecide: bool })
const reviewRequest: Check<ReviewRequest> = (v): v is ReviewRequest => reviewRequest0(v) && (!v.canDecide || v.state === 'OPEN')
const reviewPage0 = rec<ReviewPage>({ drafts: arr(reviewDraft, 500), requests: arr(reviewRequest, 500), readsDrafts: bool, readsRequests: bool })
export const reviewPageShape: Check<ReviewPage> = (v): v is ReviewPage => reviewPage0(v) && (v.readsDrafts || v.drafts.length === 0) && (v.readsRequests || v.requests.length === 0)

export const sha256Hex = async (file: Blob) => Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256', await file.arrayBuffer())), b => b.toString(16).padStart(2, '0')).join('').toUpperCase()
export type DraftFields = { certificateType: string; certificateNumber: string | null; issuer: string | null; issueDate: string | null; expiryDate: string | null }

export const crewSelfServiceApi = {
  profile: async (signal: AbortSignal) => decodeHr(profileShape, await request<unknown>('me/profile', signal)),
  reviews: async (signal: AbortSignal) => decodeHr(reviewPageShape, await request<unknown>('crew-self-service/reviews', signal)),
  createDraft: (fields: DraftFields, file: { mime: string; length: number; checksum: string }) =>
    recordCommand('POST', 'me/credential-drafts', { id: crypto.randomUUID(), ...fields, mime: file.mime, length: file.length, checksum: file.checksum }),
  withdraw: (d: SelfDraft) => recordCommand('POST', `me/credential-drafts/${d.id}/withdraw`, { expectedVersion: d.version }),
  correction: (field: string, requested: string) => recordCommand('POST', 'me/correction-requests', { id: crypto.randomUUID(), field, requested }),
  review: (d: ReviewDraft, decision: typeof reviewDecisions[number], reason: string) => recordCommand('POST', `crew-self-service/credential-drafts/${d.id}/review`, { expectedVersion: d.version, decision, reason }),
  decide: (r: ReviewRequest, decision: typeof requestDecisions[number], note: string) => recordCommand('POST', `crew-self-service/correction-requests/${r.id}/decision`, { expectedVersion: r.version, decision, note }),
  sendDraft: recordSender(draft), sendRequest: recordSender(requestRow), sendReview: recordSender(reviewDraft), sendDecision: recordSender(reviewRequest),
  /** Sends the declared bytes of the own draft; the server scans them before the draft can be reviewed. */
  upload: async (d: { id: string }, file: Blob, csrf: string, signal: AbortSignal): Promise<SelfDraft> => {
    const response = await fetch(`/api/v1/me/credential-drafts/${d.id}/bytes`, { method: 'PUT', credentials: 'same-origin', signal, headers: { Accept: 'application/json', 'Content-Type': file.type, 'X-CSRF-TOKEN': csrf }, body: file })
    const body: unknown = await response.json().catch(() => null)
    if (!response.ok) throw new ApiError(response.status, typeof (body as { code?: unknown } | null)?.code === 'string' ? (body as { code: string }).code : 'file_attempt_unknown')
    return decodeHr(draft, body, x => x.id === d.id)
  },
  /** One-time access to the scanned document of another person's draft. */
  openFile: async (d: ReviewDraft, csrf: string, signal: AbortSignal): Promise<Blob> => {
    const access = await request<unknown>(`crew-self-service/credential-drafts/${d.id}/file-access`, signal, { method: 'POST', headers: { 'X-CSRF-TOKEN': csrf } })
    const token = (access as { token?: unknown } | null)?.token
    if (typeof token !== 'string' || token.length === 0 || token.length > 2048) throw new ApiError(502, 'invalid_hr_contract')
    const response = await fetch(`/api/v1/crew-self-service/credential-drafts/${d.id}/file`, { credentials: 'same-origin', signal, headers: { 'X-File-Capability': token } })
    if (!response.ok) throw new ApiError(response.status)
    return response.blob()
  },
}
