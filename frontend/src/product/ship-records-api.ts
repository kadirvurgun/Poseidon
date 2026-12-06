import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check, type HrCommand } from './hr-api'
import { isReferenceToken } from './record-reference-api'

// SHIP-RECORD-BOOKS client contract (62.02 §4-5, 62.01 §13-14, 60.01, 59.03). Closed server shapes only: an unknown state, kind or
// member is a contract failure. A verified record without its verified revision, a load line result on another kind and a book
// acceptance without its document are contract failures, never shown.
export const bookKinds = ['OIL_PART_I', 'OIL_PART_II', 'NLS', 'GARBAGE', 'BWM', 'OTHER_ENVIRONMENTAL'] as const
export const recordKinds = [...bookKinds, 'BWM_CONTEXT', 'BOOK_ACCEPTANCE', 'SECURITY', 'LOADLINE', 'NAVIGATION', 'OPERATION', 'WELFARE', 'DMLC'] as const
export type RecordKind = typeof recordKinds[number]
export const isBook = (kind: string) => (bookKinds as readonly string[]).includes(kind)
export const recordStates = ['DRAFT', 'SUBMITTED', 'RETURNED', 'VERIFIED', 'INCONCLUSIVE', 'RETRACTION_REQUESTED', 'RETRACTED', 'WITHDRAWN'] as const
export const recordSteps = ['SUBMIT', 'RECALL', 'CORRECT', 'WITHDRAW', 'RETRACT', 'VERIFY', 'INCONCLUSIVE', 'RETURN', 'ACCEPT_RETRACTION', 'REJECT_RETRACTION', 'SIGN_PAGE'] as const
export const reasonSteps: readonly string[] = ['INCONCLUSIVE', 'RETURN', 'CORRECT', 'WITHDRAW', 'RETRACT', 'ACCEPT_RETRACTION', 'REJECT_RETRACTION']
export const confirmedSteps: readonly string[] = ['SUBMIT', 'VERIFY', 'SIGN_PAGE']
export const causes = ['DUPLICATE', 'WRONG_VESSEL', 'NOT_OCCURRED', 'ERRONEOUS_SOURCE'] as const
export const qualities = ['MEASURED', 'REPORTED', 'MISSING', 'DISPUTED'] as const
export const fieldTypes = ['Text', 'Narrative', 'Select', 'Number', 'Instant', 'Date', 'Reference'] as const
// Why a book entry has no total. UNKNOWN is never zero.
export const totalGaps = ['NO_AMOUNTS', 'OPERATION_UNKNOWN', 'CIRCULATION', 'MISSING_PART', 'DISPUTED_PART', 'MIXED_UNITS'] as const
const historyActions = ['SAVE', ...recordSteps.filter(s => s !== 'SIGN_PAGE')] as const

const long: Check<string> = (v): v is string => typeof v === 'string' && v.length > 0 && v.length <= 4000
const code: Check<string> = (v): v is string => typeof v === 'string' && /^[A-Z0-9_]{1,80}$/.test(v)
const key: Check<string> = (v): v is string => typeof v === 'string' && /^[a-z][a-z_]{1,63}$/.test(v)
const decimal: Check<string> = (v): v is string => typeof v === 'string' && /^-?(0|[1-9]\d{0,11})(\.\d{1,6})?$/.test(v)
const day: Check<string> = (v): v is string => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(v)
const hash: Check<string> = (v): v is string => typeof v === 'string' && /^[0-9a-f]{64}$/.test(v)
const token: Check<string> = (v): v is string => isReferenceToken(v)
const number: Check<number> = (v): v is number => typeof v === 'number' && Number.isFinite(v)

// Known carries a value; Unknown carries the reason why nobody knows it. A field that is not in the record was not answered.
export type ShipFact = { state: 'Known' | 'Unknown'; value: string | null; reason: string | null }
const fact0 = rec<ShipFact>({ state: one(['Known', 'Unknown']), value: nul(long), reason: nul(long) })
const fact: Check<ShipFact> = (v): v is ShipFact => fact0(v) && (v.state === 'Known' ? v.value !== null && v.reason === null : v.value === null)
// One tank (a link) or one named amount. A missing quantity is null, never zero.
export type ShipAmount = { tankId: string | null; name: string | null; quantity: string | null; unit: string | null; quality: typeof qualities[number] }
const amount0 = rec<ShipAmount>({ tankId: nul(token), name: nul(text), quantity: nul(decimal), unit: nul(text), quality: one(qualities) })
const amount: Check<ShipAmount> = (v): v is ShipAmount => amount0(v) && !(v.tankId !== null && v.name !== null) && (v.quality !== 'MISSING' || v.quantity === null)
export type ShipContent = { fields: Record<string, ShipFact>; amounts: ShipAmount[] }
const fields: Check<Record<string, ShipFact>> = (v): v is Record<string, ShipFact> => typeof v === 'object' && v !== null && !Array.isArray(v) &&
  Object.keys(v).length <= 80 && Object.entries(v).every(([k, f]) => key(k) && fact(f))
const content = rec<ShipContent>({ fields, amounts: arr(amount, 100) })

export type FieldDef = { key: string; type: typeof fieldTypes[number]; need: 'REQUIRED' | 'EXPLAINED' | 'OPTIONAL'; options: string[]; unit: string | null; min: number | null; max: number | null
  whenField: string | null; whenValues: string[] | null }
const fieldDef0 = rec<FieldDef>({ key, type: one(fieldTypes), need: one(['REQUIRED', 'EXPLAINED', 'OPTIONAL']), options: arr(code, 40), unit: nul(text), min: nul(number), max: nul(number), whenField: nul(key), whenValues: nul(arr(code, 20)) })
const fieldDef: Check<FieldDef> = (v): v is FieldDef => fieldDef0(v) && (v.type === 'Select') === (v.options.length > 0) && (v.whenField === null) === (v.whenValues === null)

export type Entry = { sequence: number; entryKind: 'ORIGINAL' | 'CORRECTION' | 'RETRACTION_NOTICE'; correctsSequence: number | null; revision: number; hash: string; postedAt: string; postedByYou: boolean; signedAt: string | null; signedByYou: boolean }
const entry0 = rec<Entry>({ sequence: int, entryKind: one(['ORIGINAL', 'CORRECTION', 'RETRACTION_NOTICE']), correctsSequence: nul(int), revision: int, hash, postedAt: time, postedByYou: bool, signedAt: nul(time), signedByYou: bool })
const entry: Check<Entry> = (v): v is Entry => entry0(v) && v.sequence > 0 && (v.entryKind === 'ORIGINAL') === (v.correctsSequence === null) && (v.signedAt !== null || !v.signedByYou)
export type ShipRecord = { id: string; kind: RecordKind; revision: number; version: number; state: typeof recordStates[number]; category: string | null; occurredAt: string | null; content: ShipContent
  total: { quantity: string; unit: string } | null; totalGap: typeof totalGaps[number] | null; componentResult: 'READY' | 'NO_GO' | 'UNKNOWN' | null; acceptedRevision: number | null; accepted: ShipContent | null; missing: string[]; unknowns: string[]
  actions: typeof recordSteps[number][]; canEdit: boolean; savedAt: string; entries: Entry[] }
const record0 = rec<ShipRecord>({ id: guid, kind: one(recordKinds), revision: int, version: int, state: one(recordStates), category: nul(code), occurredAt: nul(time), content,
  total: nul(rec<{ quantity: string; unit: string }>({ quantity: decimal, unit: text })), totalGap: nul(one(totalGaps)), componentResult: nul(one(['READY', 'NO_GO', 'UNKNOWN'])), acceptedRevision: nul(int), accepted: nul(content),
  missing: arr(key, 80), unknowns: arr(key, 80), actions: arr(one(recordSteps), 12), canEdit: bool, savedAt: time, entries: arr(entry, 200) })
// A verified record names its verified revision; a total exists only in a book and only when nothing in it is missing, otherwise the book says why;
// a load line result belongs to the load line record and only to its verified version in force (never a draft, a returned, withdrawn or retracted record).
const inForce = (v: ShipRecord) => v.acceptedRevision !== null && v.state !== 'RETRACTED' && v.state !== 'WITHDRAWN'
const record: Check<ShipRecord> = (v): v is ShipRecord => record0(v) && (!['VERIFIED', 'RETRACTION_REQUESTED', 'RETRACTED'].includes(v.state) || v.acceptedRevision !== null) &&
  (v.total === null || isBook(v.kind) && v.content.amounts.every(a => a.quality !== 'MISSING' && a.quality !== 'DISPUTED' && a.quantity !== null)) &&
  (v.totalGap === null || isBook(v.kind) && v.total === null) && (!isBook(v.kind) || (v.total === null) === (v.totalGap !== null)) &&
  (v.componentResult !== null) === (v.kind === 'LOADLINE' && inForce(v)) && (v.componentResult === null || v.state === 'VERIFIED' || v.componentResult === 'UNKNOWN') && (v.entries.length === 0 || isBook(v.kind)) && (v.state !== 'VERIFIED' || !v.actions.includes('VERIFY'))

export type HistoryRow = { revision: number; action: typeof historyActions[number]; state: typeof recordStates[number]; cause: typeof causes[number] | null; reason: string | null; content: ShipContent; actorIsYou: boolean; savedAt: string }
const historyRow = rec<HistoryRow>({ revision: int, action: one(historyActions), state: one(recordStates), cause: nul(one(causes)), reason: nul(long), content, actorIsYou: bool, savedAt: time })
export type RecordDetail = { id: string; record: ShipRecord; history: HistoryRow[] }
const detail0 = rec<RecordDetail>({ id: guid, record, history: arr(historyRow, 200) })
const detail: Check<RecordDetail> = (v): v is RecordDetail => detail0(v) && v.id === v.record.id

// The book header. The company may record the acceptance of an electronic book as its own document; otherwise none is claimed.
export type Book = { acceptanceState: 'NOT_RECORDED' | 'RECORDED_BY_COMPANY'; acceptedBy: string | null; acceptanceDocument: string | null; conditions: string | null; acceptedFrom: string | null; acceptedUntil: string | null
  lines: number; signedLines: number; lastSignedAt: string | null }
const book0 = rec<Book>({ acceptanceState: one(['NOT_RECORDED', 'RECORDED_BY_COMPANY']), acceptedBy: nul(text), acceptanceDocument: nul(token), conditions: nul(long), acceptedFrom: nul(day), acceptedUntil: nul(day),
  lines: int, signedLines: int, lastSignedAt: nul(time) })
const book: Check<Book> = (v): v is Book => book0(v) && v.signedLines <= v.lines && (v.signedLines === 0) === (v.lastSignedAt === null) &&
  (v.acceptanceState === 'NOT_RECORDED' ? v.acceptedBy === null && v.acceptanceDocument === null && v.acceptedFrom === null : v.acceptedBy !== null && v.acceptanceDocument !== null && v.acceptedFrom !== null)
export type RecordList = { vesselId: string; kind: RecordKind; fields: FieldDef[]; items: ShipRecord[]; hasMore: boolean; canWrite: boolean; canVerify: boolean; canExport: boolean; book: Book | null }
const list0 = rec<RecordList>({ vesselId: guid, kind: one(recordKinds), fields: arr(fieldDef, 80), items: arr(record, 25), hasMore: bool, canWrite: bool, canVerify: bool, canExport: bool, book: nul(book) })
const list: Check<RecordList> = (v): v is RecordList => list0(v) && v.fields.length > 0 && (v.book !== null) === isBook(v.kind) && (!v.canExport || isBook(v.kind)) && v.items.every(i => i.kind === v.kind)

const path = (kind: string, rest = '') => `ship-records/${encodeURIComponent(kind)}${rest}`
const q = (vessel: string, more: Record<string, string | null | undefined> = {}) => {
  const p = new URLSearchParams({ vesselId: vessel })
  for (const [k, v] of Object.entries(more)) if (v) p.set(k, v)
  return '?' + p.toString()
}
// An answer for another ship, book or record is a contract failure, never shown under the requested one.
export const shipRecordsApi = {
  list: async (vessel: string, kind: RecordKind, offset: number, signal: AbortSignal) =>
    decodeHr(list, await request<unknown>(path(kind) + q(vessel, { offset: offset > 0 ? String(offset) : null }), signal), v => v.vesselId.toLowerCase() === vessel.toLowerCase() && v.kind === kind),
  detail: async (vessel: string, kind: RecordKind, id: string, signal: AbortSignal) =>
    decodeHr(detail, await request<unknown>(path(kind, '/' + encodeURIComponent(id)) + q(vessel), signal), v => v.id === id && v.record.kind === kind),
  exportHref: (vessel: string, kind: RecordKind, from: string | null = null, to: string | null = null) => '/api/v1/' + path(kind, '/export') + q(vessel, { from, to }),
}
export const shipRecordSave = (vessel: string, kind: RecordKind, id: string, expectedVersion: number | null, body: ShipContent): HrCommand =>
  ({ key: crypto.randomUUID(), method: 'POST', path: path(kind) + q(vessel), body: { id, expectedVersion, content: body } })
export const shipRecordStep = (vessel: string, kind: RecordKind, id: string, expectedVersion: number, action: string, cause: string | null, reason: string | null, confirmed: boolean): HrCommand =>
  ({ key: crypto.randomUUID(), method: 'POST', path: path(kind, `/${encodeURIComponent(id)}/steps`) + q(vessel), body: { expectedVersion, action, cause, reason, confirmed } })
