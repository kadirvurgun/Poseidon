// U-14 (PO UAT 05.12.2026, B-16): one reading of a failed request. Each status has its own message and its own way out:
// 400 marks the fields, 401 is the session (U-03), 403 permission, 404 not found, 409 conflict with the draft kept and
// a "load latest and reapply" choice, 422 a business rule, 502/503/504 a temporary service problem — never
// "not available with your access". 0 is the network. The server's errors map (field path → codes) is kept as is.
import type { Locale } from '../i18n'
import { currentLocale, hasPresentationText, presentationText } from '../i18n/presentation'
import { ApiError } from './api'

export type ProblemKind = 'validation' | 'session' | 'forbidden' | 'notFound' | 'conflict' | 'rule' | 'unavailable' | 'network' | 'unknown'
export type FieldProblem = { path: string; codes: string[]; message: string }
export type RequestProblem = { kind: ProblemKind; status: number; code: string; message: string; fields: FieldProblem[]; correlationId?: string; retryable: boolean }

export function problemKind(status: number): ProblemKind {
  if (status === 400) return 'validation'
  if (status === 401) return 'session'
  if (status === 403) return 'forbidden'
  if (status === 404 || status === 410) return 'notFound'
  if (status === 409 || status === 412) return 'conflict'
  if (status === 422) return 'rule'
  if (status === 408 || status === 429 || status === 502 || status === 503 || status === 504) return 'unavailable'
  if (status === 0) return 'network'
  return 'unknown'
}
const versionCodes = /version|conflict_changed|(?:^|_)changed$|(?:^|_)stale$|^stale_|_not_current$|sequence_conflict$|^lineage_conflict$|revision_conflict$/
/**
 * UAT3 B-08 (PO UAT 07.12.2026): a 409 is a version conflict ("the record changed, reload") only when the server says the
 * record or its basis changed (version_conflict, *_changed, *_stale, 412). Any other 409 code is a business rule
 * ("an active assignment already exists") and gets its own sentence, never the reload text.
 */
export function isVersionConflict(status: number, code: string | null | undefined): boolean {
  if (status === 412) return true
  if (status !== 409) return false
  const c = (code ?? '').trim()
  // UAT4: a newer decision, sequence, lineage or revision written by someone else is the same "reload" case (decision_not_current,
  // meter_sequence_conflict, lineage_conflict, control_revision_conflict).
  return c === '' || c === 'request_failed' || versionCodes.test(c)
}
/** The sentence for a business 409 (or any refused code): its own words when the code is known, else the general rule text. Never the raw code. */
export function businessProblemMessage(code: string | null | undefined, locale: Locale = currentLocale()): string {
  const key = 'problem.codes.' + (code ?? '').trim()
  return /^problem\.codes\.[a-z][a-z0-9_]*$/.test(key) && hasPresentationText(key, locale) ? presentationText(key, undefined, locale) : presentationText('problem.business', undefined, locale)
}
const kindMessage: Record<ProblemKind, string> = {
  validation: 'problem.validation', session: 'problem.session', forbidden: 'problem.forbidden', notFound: 'problem.notFound', conflict: 'problem.conflict',
  rule: 'problem.rule', unavailable: 'problem.unavailable', network: 'problem.network', unknown: 'problem.unknown',
}
/** Words for one server field code. The code stays available to the caller; unknown codes read "Invalid value". */
export function fieldCodeMessage(code: string, locale: Locale = currentLocale()): string {
  const c = code.toLowerCase()
  // "utc_offset_required" is a wrong time format, not an empty field.
  const key = /offset|utc/.test(c) ? 'invalid' : /required|missing|empty/.test(c) ? 'required'
    : /order|before|after|end_before|start_after|sequence/.test(c) ? 'order'
    : /negative/.test(c) ? 'negative'
    : /range|minimum|maximum|limit|bound|greater|less|min_|max_/.test(c) ? 'range'
    : /too_long|length|max_length/.test(c) ? 'tooLong' : 'invalid'
  return presentationText('problem.field.' + key, undefined, locale)
}
export function readProblem(error: unknown, locale: Locale = currentLocale()): RequestProblem {
  const api = error instanceof ApiError ? error : new ApiError(error instanceof TypeError ? 0 : -1, 'unexpected')
  // The page's own decoders raise 502 with a code (invalid_contract, invalid_hr_contract, …) for a response they could not
  // read; that is not a service outage. A real gateway 502 has no readable body (code request_failed).
  const kind = api.status === 502 && api.code !== 'request_failed' ? 'unknown' : api.status === 409 && !isVersionConflict(api.status, api.code) ? 'rule' : problemKind(api.status)
  const fields = Object.entries(api.errors ?? {}).filter(([, codes]) => Array.isArray(codes)).map(([path, codes]) => ({
    path, codes: codes.map(String), message: codes.length ? Array.from(new Set(codes.map(code => fieldCodeMessage(String(code), locale)))).join(' ') : fieldCodeMessage('invalid', locale),
  }))
  return {
    kind: fields.length && kind === 'rule' ? 'validation' : kind, status: api.status, code: api.code, correlationId: api.correlationId, fields,
    message: fields.length && kind === 'rule' ? presentationText(kindMessage.validation, undefined, locale)
      : api.status === 409 && kind === 'rule' ? businessProblemMessage(api.code, locale) : presentationText(kindMessage[kind], undefined, locale),
    retryable: kind !== 'forbidden' && kind !== 'notFound' && kind !== 'session',
  }
}
/** Field-level errors keyed by the last path segment as well ("fields.endAt" → "endAt"), for forms keyed by field name. */
export function fieldErrorsByName(problem: RequestProblem): Record<string, string[]> {
  const out: Record<string, string[]> = {}
  for (const field of problem.fields) {
    for (const key of new Set([field.path, field.path.split(/[.[\]]/).filter(Boolean).pop() ?? field.path])) out[key] = [...(out[key] ?? []), field.message]
  }
  return out
}
/**
 * U-14: the sentence for a failed read when the screen has its own words for "error". The screen's text stays for
 * kinds it already words (forbidden, network, unknown); a 401, 404, 409, 422 or 5xx gets its own sentence instead of
 * the screen's generic one (which in places said "not available with your access" for a 503).
 */
export function problemText(error: unknown, fallback: string, locale?: Locale): string {
  const problem = readProblem(error, locale)
  return ['session', 'unavailable', 'conflict', 'rule', 'notFound', 'validation'].includes(problem.kind) ? problem.message : fallback
}
