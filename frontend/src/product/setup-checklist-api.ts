import { ApiError, request } from './api'

// SET-01 (docs/analysis/product-ux-gap-20261211.md §1.5, §2.1 Altyapı "İlk kurulum"): which master data the tenant still lacks,
// in the setup order company → fleet groups → vessel types → vessels → positions → training types → crew → equipment types → equipment → part catalog → company
// lists → users. Closed contract: a step the caller may not read is NOT_READABLE with no count; it is never shown as missing or 0.
export const setupStepKeys = ['company', 'fleet-groups', 'vessel-types', 'vessels', 'positions', 'training-types', 'crew', 'equipment-types', 'equipment', 'part-catalog',
  'ports', 'suppliers', 'ptw-work-types', 'required-certificates', 'users'] as const
export type SetupStepKey = (typeof setupStepKeys)[number]
export type SetupStepState = 'COMPLETE' | 'MISSING' | 'NOT_READABLE'
export type SetupStep = Readonly<{ key: SetupStepKey; state: SetupStepState; count: number | null }>
export type SetupChecklist = Readonly<{ asOf: string; steps: readonly SetupStep[] }>

/** The navigation destination that holds each step's own list (its page re-checks access on the server). */
export const setupStepDestination: Readonly<Record<SetupStepKey, string>> = Object.freeze({
  company: 'companies', 'fleet-groups': 'fleet-groups', 'vessel-types': 'vessel-types', vessels: 'vessel-registry', positions: 'position-definitions', 'training-types': 'training-types', 'equipment-types': 'equipment-types',
  crew: 'people-workspace', equipment: 'technical-workspace', 'part-catalog': 'part-catalog', ports: 'ports', suppliers: 'suppliers', 'ptw-work-types': 'ptw-work-types',
  'required-certificates': 'required-certificates', users: 'user-admin',
})

const object = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)
const exact = (v: Record<string, unknown>, keys: readonly string[]) => Object.keys(v).length === keys.length && keys.every(k => Object.hasOwn(v, k))
function fail(): never { throw new ApiError(502, 'invalid_contract') }

export function decodeSetupChecklist(value: unknown): SetupChecklist {
  if (!object(value) || !exact(value, ['contractVersion', 'asOf', 'steps']) || value.contractVersion !== 'setup-checklist.v2' ||
    typeof value.asOf !== 'string' || Number.isNaN(Date.parse(value.asOf)) || !Array.isArray(value.steps) || value.steps.length !== setupStepKeys.length) fail()
  const steps = (value.steps as unknown[]).map((row, index): SetupStep => {
    if (!object(row) || !exact(row, ['key', 'state', 'count']) || row.key !== setupStepKeys[index]) fail()
    const r = row as Record<string, unknown>
    const count = r.count
    if (r.state === 'NOT_READABLE') { if (count !== null) fail() }
    else if (r.state === 'COMPLETE') { if (!Number.isSafeInteger(count) || (count as number) < 1) fail() }
    else if (r.state === 'MISSING') { if (count !== 0) fail() }
    else fail()
    return { key: setupStepKeys[index], state: r.state as SetupStepState, count: count as number | null }
  })
  return { asOf: value.asOf as string, steps }
}

export async function loadSetupChecklist(signal: AbortSignal): Promise<SetupChecklist> {
  return decodeSetupChecklist(await request<unknown>('setup-checklist', signal))
}

/** First step that is still missing; an unreadable step is skipped (it is unknown, not missing). */
export function nextSetupStep(checklist: SetupChecklist): SetupStepKey | null {
  return checklist.steps.find(step => step.state === 'MISSING')?.key ?? null
}
