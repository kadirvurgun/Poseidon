import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'
import { long } from './operation-records-api'
import { recordCommand, recordSender } from './record-command'

// NP-09 /api/v1/hse/risk-starters. A starter is a POSEIDON proposal with its sources; a copy is only a DRAFT of the company that a
// second person publishes in the risk method or template library. Never an approved catalog (docs 49/50).
export const starterKinds = ['METHOD', 'TEMPLATE'] as const
export const starterQualification = 'STARTER_PROPOSAL_COPY_IS_A_DRAFT_SECOND_PERSON_PUBLISHES'
type Content = Record<string, unknown>
const content: Check<Content> = (v): v is Content => !!v && typeof v === 'object' && !Array.isArray(v)
export type RiskStarter = { code: string; kind: typeof starterKinds[number]; version: string; title: string; workType: string; sourceNotes: string[]; likelihoods: number; severities: number; hazardCount: number
  method: Content | null; template: Content | null }
export type RiskStarterCopy = { id: string; starterCode: string; starterVersion: string; targetKind: typeof starterKinds[number]; targetId: string; targetCode: string | null; targetRevision: number | null
  targetStatus: string | null; actorId: string; copiedAt: string }
export type RiskStarterList = { items: RiskStarter[]; copies: RiskStarterCopy[]; canCopyMethods: boolean; canCopyTemplates: boolean; qualification: string }
// PO6-A: a matrix starter has no work type; the server sends an empty text for it, a template always names one.
const workType: Check<string> = (v): v is string => typeof v === 'string' && v.length <= 1024
const starter0 = rec<RiskStarter>({ code: text, kind: one(starterKinds), version: text, title: text, workType, sourceNotes: arr(long, 20), likelihoods: int, severities: int, hazardCount: int,
  method: nul(content), template: nul(content) })
// The preview is the content of its own kind, and every starter says it is a proposal.
const starter: Check<RiskStarter> = (v): v is RiskStarter => starter0(v) && (v.kind === 'METHOD' ? v.method !== null && v.template === null : v.template !== null && v.method === null && v.workType.trim() !== '') && v.sourceNotes.length > 0
export const copyShape = rec<RiskStarterCopy>({ id: guid, starterCode: text, starterVersion: text, targetKind: one(starterKinds), targetId: guid, targetCode: nul(text), targetRevision: nul(int),
  targetStatus: nul(text), actorId: guid, copiedAt: time })
const list0 = rec<RiskStarterList>({ items: arr(starter, 50), copies: arr(copyShape, 500), canCopyMethods: bool, canCopyTemplates: bool, qualification: text })
export const starterListShape: Check<RiskStarterList> = (v): v is RiskStarterList => list0(v) && v.qualification === starterQualification

export const riskStarterApi = {
  list: async (signal: AbortSignal) => decodeHr(starterListShape, await request<unknown>('hse/risk-starters', signal)),
  copy: (starterCode: string, code: string) => recordCommand('POST', 'hse/risk-starters/copy', { id: crypto.randomUUID(), starterCode, code }),
  send: recordSender(copyShape),
}
/** Where the copy is reviewed and published by another person. */
export const copyHref = '/app/risk-template-library'
