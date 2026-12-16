import { request } from './api'
import { arr, bool, decodeHr, guid, int, labelShape, nul, one, rec, text, time, type Check, type PersonLabel } from './hr-api'
import { day, fleet, long, type Named } from './operation-records-api'
import { recordCommand, recordSender } from './record-command'

// NP-11 B /api/v1/crew-appraisals and /api/v1/appraisal-templates. Closed shapes: a closed appraisal without an acknowledgement, or an overall
// figure beside a required question without a rating, is refused instead of being shown.
export const templateStates = ['DRAFT', 'SUBMITTED', 'APPROVED', 'SUPERSEDED', 'WITHDRAWN'] as const
const templateSteps = ['SUBMIT', 'WITHDRAW', 'RETURN', 'APPROVE'] as const, overalls = ['NONE', 'AVERAGE'] as const
export type TemplateStep = typeof templateSteps[number]
export const appraisalStates = ['DRAFT', 'SHARED', 'ACKNOWLEDGED', 'CLOSED', 'WITHDRAWN'] as const
export const appraisalReasons = ['END_OF_CONTRACT', 'PERIODIC', 'PROMOTION'] as const
const acknowledgements = ['SELF', 'PAPER', 'REFUSED'] as const, steps = ['SHARE', 'WITHDRAW', 'ACKNOWLEDGE', 'RECORD_PAPER', 'RETURN', 'CLOSE', 'REASSIGN', 'DISCARD', 'ADDENDUM'] as const
export type AppraisalStep = typeof steps[number]
/** Steps that the server refuses without a reason. */
export const appraisalReasoned: readonly AppraisalStep[] = ['WITHDRAW', 'RETURN', 'REASSIGN', 'DISCARD'], templateReasoned: readonly TemplateStep[] = ['WITHDRAW', 'RETURN', 'APPROVE']

type ScaleStep = { value: number; label: string | null }
type TemplateSection = { code: string; title: string | null }
type Question = { code: string; section: string; text: string | null; required: boolean }
export type TemplateContent = { title: string | null; basis: string | null; scale: ScaleStep[]; sections: TemplateSection[]; questions: Question[]; allRanks: boolean; ranks: string[]; overall: typeof overalls[number] }
const templateContent = rec<TemplateContent>({ title: nul(text), basis: nul(long), scale: arr(rec<ScaleStep>({ value: int, label: nul(text) }), 10), sections: arr(rec<TemplateSection>({ code: text, title: nul(text) }), 20),
  questions: arr(rec<Question>({ code: text, section: text, text: nul(long), required: bool }), 100), allRanks: bool, ranks: arr(text, 100), overall: one(overalls) })
export const emptyTemplate: TemplateContent = { title: null, basis: null, scale: [], sections: [], questions: [], allRanks: false, ranks: [], overall: 'NONE' }
type TemplateRow = { id: string; code: string; versionNo: number; title: string | null; state: typeof templateStates[number]; version: number; questions: number; allRanks: boolean; ranks: string[]; canEdit: boolean; canWithdraw: boolean; savedAt: string }
export type TemplateList = { items: TemplateRow[]; truncated: boolean; canWrite: boolean }
const templateList = rec<TemplateList>({ items: arr(rec<TemplateRow>({ id: guid, code: text, versionNo: int, title: nul(text), state: one(templateStates), version: int, questions: int, allRanks: bool, ranks: arr(text, 100), canEdit: bool, canWithdraw: bool, savedAt: time }), 1000), truncated: bool, canWrite: bool })
type TemplateHistory = { revision: number; action: string; state: typeof templateStates[number]; actorId: string; reason: string | null; savedAt: string }
export type Template = { id: string; code: string; versionNo: number; state: typeof templateStates[number]; version: number; content: TemplateContent; createdBy: string; createdAt: string; approvedBy: string | null; approvedAt: string | null; savedAt: string
  missing: string[]; steps: TemplateStep[]; canSave: boolean; history: TemplateHistory[] }
const template0 = rec<Template>({ id: guid, code: text, versionNo: int, state: one(templateStates), version: int, content: templateContent, createdBy: guid, createdAt: time, approvedBy: nul(guid), approvedAt: nul(time), savedAt: time, missing: arr(text, 20), steps: arr(one(templateSteps), 4), canSave: bool,
  history: arr(rec<TemplateHistory>({ revision: int, action: text, state: one(templateStates), actorId: guid, reason: nul(long), savedAt: time }), 300) })
const template: Check<Template> = (v): v is Template => template0(v) && (v.state !== 'APPROVED' || v.approvedBy !== null && v.approvedBy !== v.createdBy)

export type Answer = { question: string; rating: number | null; remark: string | null; notRatedReason: string | null }
type TrainingNeed = { id: string; title: string | null }
export type AppraisalContent = { answers: Answer[]; trainingNeeds: TrainingNeed[]; summary: string | null }
type Overall = { state: 'NOT_USED' | 'WITHHELD' | 'SHOWN'; value: number | null }
export type AppraisalRow = Named & { person: PersonLabel; own: boolean; rank: string | null; template: string | null; reason: typeof appraisalReasons[number]; periodFrom: string; periodTo: string; state: typeof appraisalStates[number]; version: number
  acknowledgement: typeof acknowledgements[number] | null; canEdit: boolean; canWithdraw: boolean; savedAt: string }
const named = { id: guid, vesselId: guid, vesselCode: text, vesselName: text }
const row = rec<AppraisalRow>({ ...named, person: labelShape, own: bool, rank: nul(text), template: nul(text), reason: one(appraisalReasons), periodFrom: day, periodTo: day, state: one(appraisalStates), version: int, acknowledgement: nul(one(acknowledgements)), canEdit: bool, canWithdraw: bool, savedAt: time })
type Acknowledgement = { kind: typeof acknowledgements[number]; byAnother: boolean; recordedBy: string; recordedAt: string; witness: string | null; signedOn: string | null; comment: string | null }
const acknowledgement0 = rec<Acknowledgement>({ kind: one(acknowledgements), byAnother: bool, recordedBy: guid, recordedAt: time, witness: nul(text), signedOn: nul(day), comment: nul(long) })
// A paper is never shown as an act of the person.
const acknowledgement: Check<Acknowledgement> = (v): v is Acknowledgement => acknowledgement0(v) && v.byAnother === (v.kind !== 'SELF') && (v.kind === 'SELF' || v.witness !== null && v.signedOn !== null)
type History = { revision: number; action: string; state: typeof appraisalStates[number]; actorId: string; reason: string | null; comment: string | null; savedAt: string }
const content = rec<AppraisalContent>({ answers: arr(rec<Answer>({ question: text, rating: nul(int), remark: nul(long), notRatedReason: nul(text) }), 100), trainingNeeds: arr(rec<TrainingNeed>({ id: guid, title: nul(text) }), 20), summary: nul(long) })
const figure: Check<number> = (v): v is number => typeof v === 'number' && Number.isFinite(v)
const overall0 = rec<Overall>({ state: one(['NOT_USED', 'WITHHELD', 'SHOWN'] as const), value: nul(figure) }), overall: Check<Overall> = (v): v is Overall => overall0(v) && (v.value !== null) === (v.state === 'SHOWN')
type Statement = { at: string; afterClosure: boolean; comment: string | null }
type PaperNeeds = { sharedOn: string; hasAccount: boolean; witnesses: PersonLabel[] }
type TrainingPlan = { needId: string; itemId: string }
export type Appraisal = Named & { person: PersonLabel; own: boolean; rank: string | null; templateId: string; templateCode: string; templateVersion: number; template: TemplateContent; reason: typeof appraisalReasons[number]; periodFrom: string; periodTo: string
  state: typeof appraisalStates[number]; version: number; appraiserId: string; content: AppraisalContent | null; overall: Overall | null; acknowledgement: Acknowledgement | null; reviewerId: string | null; closedAt: string | null; missing: string[]; steps: AppraisalStep[]
  canSave: boolean; canPlan: boolean; plans: TrainingPlan[]; history: History[]; createdAt: string; savedAt: string
  /** What the person wrote alone after the first acknowledgement. */
  statements: Statement[]; paper: PaperNeeds | null; appraisers: string[] }
const appraisal0 = rec<Appraisal>({ ...named, person: labelShape, own: bool, rank: nul(text), templateId: guid, templateCode: text, templateVersion: int, template: templateContent, reason: one(appraisalReasons), periodFrom: day, periodTo: day, state: one(appraisalStates), version: int,
  appraiserId: guid, content: nul(content), overall: nul(overall), acknowledgement: nul(acknowledgement), reviewerId: nul(guid), closedAt: nul(time), missing: arr(text, 20), steps: arr(one(steps), 9), canSave: bool, canPlan: bool, plans: arr(rec<TrainingPlan>({ needId: guid, itemId: guid }), 20),
  history: arr(rec<History>({ revision: int, action: text, state: one(appraisalStates), actorId: guid, reason: nul(long), comment: nul(long), savedAt: time }), 300), createdAt: time, savedAt: time,
  statements: arr(rec<Statement>({ at: time, afterClosure: bool, comment: nul(long) }), 300), paper: nul(rec<PaperNeeds>({ sharedOn: day, hasAccount: bool, witnesses: arr(labelShape, 300) })), appraisers: arr(guid, 1000) })
const appraisal: Check<Appraisal> = (v): v is Appraisal => appraisal0(v) && (v.acknowledgement !== null) === (v.state === 'ACKNOWLEDGED' || v.state === 'CLOSED') && (v.content === null) === (v.overall === null) &&
  (v.overall?.state !== 'SHOWN' || v.template.questions.every(q => !q.required || v.content!.answers.some(a => a.question === q.code && a.rating !== null)))
type OptionPerson = { person: PersonLabel; rank: string | null; from: string; to: string | null }
type OptionTemplate = { id: string; code: string; versionNo: number; title: string; allRanks: boolean; ranks: string[] }
export type AppraisalOptions = { people: OptionPerson[]; templates: OptionTemplate[]; truncated: boolean }
const options = rec<AppraisalOptions>({ people: arr(rec<OptionPerson>({ person: labelShape, rank: nul(text), from: day, to: nul(day) }), 300), templates: arr(rec<OptionTemplate>({ id: guid, code: text, versionNo: int, title: text, allRanks: bool, ranks: arr(text, 100) }), 300), truncated: bool })

const path = (vessel: string, suffix = '') => `crew-appraisals${suffix}?vesselId=${encodeURIComponent(vessel)}`
export type NewAppraisal = { personId: string; templateId: string; reason: string; periodFrom: string; periodTo: string }
export type Paper = { outcome: string | null; witness: string | null; signedOn: string | null; witnessPersonId: string | null }
export const crewAppraisalApi = {
  list: (only: string | null, signal: AbortSignal) => fleet(row)('crew-appraisals', only, signal),
  read: async (vessel: string, id: string, signal: AbortSignal) => decodeHr(appraisal, await request<unknown>(path(vessel, '/' + id), signal), r => r.id === id && r.vesselId === vessel),
  options: async (vessel: string, signal: AbortSignal) => decodeHr(options, await request<unknown>(path(vessel, '/options'), signal)),
  create: (vessel: string, value: NewAppraisal) => recordCommand('POST', path(vessel), { id: crypto.randomUUID(), ...value }),
  save: (r: Appraisal, value: AppraisalContent) => recordCommand('PUT', path(r.vesselId, '/' + r.id), { expectedVersion: r.version, content: value }),
  step: (r: Appraisal, action: AppraisalStep, reason: string | null, comment: string | null, paper: Paper | null, appraiserId: string | null = null) => recordCommand('POST', path(r.vesselId, `/${r.id}/steps`),
    { action, expectedVersion: r.version, reason, comment, outcome: paper?.outcome ?? null, witness: paper?.witness ?? null, signedOn: paper?.signedOn ?? null, witnessPersonId: paper?.witnessPersonId ?? null, appraiserId }),
  plan: (r: Appraisal, need: string) => recordCommand('POST', path(r.vesselId, `/${r.id}/training-needs/${need}/plan`), { expectedVersion: r.version, dueDate: null }),
  send: recordSender(appraisal),
}
export const appraisalTemplateApi = {
  list: async (signal: AbortSignal) => decodeHr(templateList, await request<unknown>('appraisal-templates', signal)),
  read: async (id: string, signal: AbortSignal) => decodeHr(template, await request<unknown>('appraisal-templates/' + id, signal), r => r.id === id),
  create: (code: string, value: TemplateContent) => recordCommand('POST', 'appraisal-templates', { id: crypto.randomUUID(), code, content: value }),
  save: (r: Template, value: TemplateContent) => recordCommand('PUT', 'appraisal-templates/' + r.id, { expectedVersion: r.version, content: value }),
  step: (r: Template, action: TemplateStep, reason: string | null) => recordCommand('POST', `appraisal-templates/${r.id}/steps`, { action, expectedVersion: r.version, reason }),
  send: recordSender(template),
}
