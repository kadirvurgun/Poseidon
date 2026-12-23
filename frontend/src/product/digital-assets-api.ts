import { request } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, type Check } from './hr-api'
import { ruleRef, type RuleRef } from './company-rule-api'
import { connectionStates, criticalities, cyberApi, cyberAssetShape, deviceClasses, digitalFields, itOtClasses, type AssetContent, type CyberAsset } from './cyber-records-api'

// RAD-005 (docs/requirements/po-rad-20261210.md, PO source L43-L46): the digital infrastructure inventory of every vessel in the reader's
// scope (GET /api/v1/cyber-assets, OP-01). The rows are the SCREENS-CYBER systems (CYP-004) with their device fields; there is no second
// asset store. Writes use the vessel's own system commands (CSRF, Idempotency-Key, expected version). Closed server shapes only.
export { connectionStates, criticalities, deviceClasses, itOtClasses, type AssetContent, type CyberAsset }
export type FleetVessel = { id: string; code: string; name: string; kind: string; canWrite: boolean; status: string }
const vessel = rec<FleetVessel>({ id: guid, code: text, name: text, kind: text, canWrite: bool, status: one(['Active', 'Retired']) })
export type DigitalAssetRow = { vesselId: string; vesselCode: string; vesselName: string; asset: CyberAsset }
const row = rec<DigitalAssetRow>({ vesselId: guid, vesselCode: text, vesselName: text, asset: cyberAssetShape })
// QA RAD-005 m1/m2: inventoryRule is the approved CYBER_INVENTORY_RULE (null: none). verificationMaxAgeDays null: no age limit, a check is never "old".
export type DigitalAssetPage = { items: DigitalAssetRow[]; truncated: boolean; equipmentState: 'AVAILABLE' | 'WITHHELD'; vessels: FleetVessel[]; coverage: string[]; canWrite: boolean
  deviceClasses: string[]; connectionStates: string[]; criticalities: string[]; inventoryRule: RuleRef | null; verificationMaxAgeDays: number | null; dottedVersionsAllowed: boolean }
const page0 = rec<DigitalAssetPage>({ items: arr(row, 500), truncated: bool, equipmentState: one(['AVAILABLE', 'WITHHELD']), vessels: arr(vessel, 500), coverage: arr(text, 10), canWrite: bool,
  deviceClasses: arr(text, 20), connectionStates: arr(text, 10), criticalities: arr(text, 10), inventoryRule: nul(ruleRef), verificationMaxAgeDays: nul(int), dottedVersionsAllowed: bool })
// Every row names a vessel of the list and is a vessel system, never a company one. A limit or an allowed case comes only with the approved rule it belongs to.
const page: Check<DigitalAssetPage> = (v): v is DigitalAssetPage => page0(v) && v.items.every(i => i.asset.companyId === null && v.vessels.some(x => x.id === i.vesselId)) &&
  (v.inventoryRule === null || v.inventoryRule.kind === 'CYBER_INVENTORY_RULE' && v.inventoryRule.state === 'APPROVED') &&
  (v.inventoryRule !== null || v.verificationMaxAgeDays === null && !v.dottedVersionsAllowed) &&
  // Same bounds as the server rule (CompanyRulePolicy.MaxIntervalDays).
  (v.verificationMaxAgeDays === null || v.verificationMaxAgeDays >= 1 && v.verificationMaxAgeDays <= 1830)

export type Outcome = { id: string; revision: number; version: number; replayed: boolean }
const outcome = rec<Outcome>({ id: guid, revision: int, version: int, replayed: bool })

export const listDigitalAssets = async (signal: AbortSignal) => decodeHr(page, await request<unknown>('cyber-assets', signal))
export const digitalAssetHistory = (vesselId: string, id: string, signal: AbortSignal) => cyberApi.assetHistory(vesselId, id, signal)
// Equipment of one vessel for the optional link (only when the reader may open the equipment register).
export const vesselEquipment = async (vesselId: string, signal: AbortSignal) => (await cyberApi.assets(vesselId, signal)).equipment

const headers = (csrf: string, key: string) => ({ 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key })
const path = (vesselId: string) => `vessels/${encodeURIComponent(vesselId)}/cyber-assets`

/** The form values (strings; empty is "not declared"). */
export type DigitalAssetDraft = { code: string; name: string; deviceClass: string; manufacturer: string; model: string; softwareVersion: string; typeApproval: string; connectionState: string
  lastVerifiedOn: string; itOt: string; criticality: string; zoneName: string; equipmentId: string; notes: string }
export const emptyDraft: DigitalAssetDraft = { code: '', name: '', deviceClass: '', manufacturer: '', model: '', softwareVersion: '', typeApproval: '', connectionState: '', lastVerifiedOn: '', itOt: '',
  criticality: 'UNKNOWN', zoneName: '', equipmentId: '', notes: '' }
export function draftOf(c: AssetContent): DigitalAssetDraft {
  return { code: c.code, name: c.name, deviceClass: c.deviceClass ?? '', manufacturer: c.manufacturer ?? '', model: c.model ?? '', softwareVersion: c.softwareVersion ?? '', typeApproval: c.typeApproval ?? '',
    connectionState: c.connectionState ?? '', lastVerifiedOn: c.lastVerifiedOn ?? '', itOt: c.itOt ?? '', criticality: c.criticality, zoneName: c.zoneName ?? '', equipmentId: c.equipmentId ?? '', notes: c.notes ?? '' }
}
const opt = (v: string) => v.trim() === '' ? null : v.trim()
/**
 * The content sent for a save. An empty field is sent as null (UNKNOWN), never as a default. Fields this page does not edit (function,
 * responsible role) are kept from the saved version, so saving here never drops them.
 */
export function contentOf(d: DigitalAssetDraft, saved: AssetContent | null): AssetContent {
  const base: AssetContent = {
    code: d.code.trim(), name: d.name.trim(), function: saved?.function ?? null, itOt: (opt(d.itOt) as AssetContent['itOt']), criticality: d.criticality as AssetContent['criticality'],
    zoneName: opt(d.zoneName), responsibleRole: saved?.responsibleRole ?? null, equipmentId: opt(d.equipmentId), notes: opt(d.notes),
    ...digitalFields({ deviceClass: opt(d.deviceClass) as AssetContent['deviceClass'], manufacturer: opt(d.manufacturer), model: opt(d.model), softwareVersion: opt(d.softwareVersion),
      typeApproval: opt(d.typeApproval), connectionState: opt(d.connectionState) as AssetContent['connectionState'], lastVerifiedOn: opt(d.lastVerifiedOn) }),
  }
  return base
}

export async function saveDigitalAsset(vesselId: string, id: string, expectedVersion: number | null, content: AssetContent, csrf: string, key: string, signal: AbortSignal) {
  return decodeHr(outcome, await request<unknown>(path(vesselId), signal, { method: 'POST', headers: headers(csrf, key), body: JSON.stringify({ id, expectedVersion, content }) }))
}
export async function setDigitalAssetState(vesselId: string, id: string, expectedVersion: number, action: 'RETIRE' | 'RESTORE', reason: string, csrf: string, key: string, signal: AbortSignal) {
  return decodeHr(outcome, await request<unknown>(`${path(vesselId)}/${encodeURIComponent(id)}/state`, signal, {
    method: 'POST', headers: headers(csrf, key), body: JSON.stringify({ expectedVersion, action, reason }) }))
}
