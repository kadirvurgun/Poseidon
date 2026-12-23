import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { label as fieldLabel } from './import-api'
import { dateFormats, type DefinitionState, type Step } from './integration-definition-api'
import { errorCodes } from './integration-run-api'
import { missingName as reviewMissing, reviewCopyOf } from './management-review-view'
import { word } from './technical-screens-view'

// Words of the owning modules are reused; only new words live in Integration_tsx_copy.
const copy = localizedCopy('Integration_tsx_copy'), commandCopy = localizedCopy('CommandDashboard_tsx_copy')
export const integrationCopyOf = (language: Locale) => ({ ...reviewCopyOf(language), i: copy[language], eyebrow: commandCopy[language].group_ADMINISTRATION,
  titles: { 'connector-catalog': localizedText(language, 'pairs.m_1305000000000161'), 'integration-mapping': localizedText(language, 'pairs.m_1305000000000162') } })
export type IntegrationCopy = ReturnType<typeof integrationCopyOf>

// "Approved" here is a decision on the text, so it is never shown with the words of an active record.
export const definitionState = (state: DefinitionState, x: IntegrationCopy) => state === 'DRAFT' || state === 'IN_REVIEW' || state === 'RETURNED' ? word(x.r, 'st_', state) : word(x.i, 'st_', state)
// Names of protocols and standards are the same in every language.
const standard: Readonly<Record<string, string>> = { HTTPS_JSON: 'HTTPS / JSON', MTLS: 'mTLS', OAUTH2_CLIENT: 'OAuth 2.0' }
export const protocolName = (code: string, x: IntegrationCopy) => standard[code] ?? (code === 'CONTROLLED_FILE' ? x.i.ct_FILE_IMPORT : code)
export const authName = (code: string, x: IntegrationCopy) => standard[code] ?? word(x.i, 'au_', code)
export const schemaName = (code: string, x: IntegrationCopy) => word(x.i, 'ts_', code)
export const targetName = (key: string, x: IntegrationCopy) => `${fieldLabel(key, x.language)} (${key})`
export const stepName = (s: Step, x: IntegrationCopy) => s.op === 'CASE' ? `${word(x.i, 'op_', s.mode ?? '')} (${s.locale})`
  : s.op === 'PARSE_DATE' ? `${x.i.op_PARSE_DATE} (${dateFormats[s.format as keyof typeof dateFormats]})` : word(x.i, 'op_', s.op)
export const missingText = (code: string, x: IntegrationCopy) => {
  const { i } = x, [kind, field] = code.split(':')
  const names: Readonly<Record<string, string>> = { name: i.name, connector_type: i.connectorType, direction: i.direction, protocol: i.protocol, auth_type: i.authType, domains: i.domains, schedule: i.schedule, criticality: i.criticality, owner: x.e.owner,
    endpoint: i.endpoint, secret_ref: i.secretId, source_fields: i.sourceFields, identity_paths: i.identity, owner_account: x.m.personUnavailable }
  return Object.hasOwn(names, kind) ? names[kind] : field ? `${word(i, 'mi_', kind)}: ${targetName(field, x)}` : Object.hasOwn(i, 'mi_' + kind) ? word(i, 'mi_', kind) : reviewMissing(kind, x)
}
export const runtimeText = (state: string, x: IntegrationCopy) => state === 'NOT_CONFIGURED' ? x.i.notConfigured : word(x.i, 'rt_', state)
export const healthText = (state: string, x: IntegrationCopy) => state === 'UNKNOWN' ? x.t.unknown : word(x.i, 'hs_', state)
export const blockerText = (code: string, x: IntegrationCopy) => code === 'connector_domain' ? x.i.mi_connector_domain : word(x.i, 'ab_', code)
// Two causes of a failed run have the words of the same cause elsewhere. undefined: not a code of a run.
export const runErrorText = (code: string, i: IntegrationCopy['i']) => code === 'SECRET_UNAVAILABLE' ? i.ab_secret_broker : code === 'MAPPING_LIMIT_EXCEEDED' ? i.rc_MAPPING_LIMIT_EXCEEDED : errorCodes.some(c => c === code) ? word(i, 'er_', code) : undefined
export const rowCodeText = (code: string, x: IntegrationCopy) => { const at = code.indexOf(':'); return at < 0 ? word(x.i, 'rc_', code) : `${targetName(code.slice(0, at), x)}: ${word(x.i, 'rc_', code.slice(at + 1))}` }
export const eventName = (code: string, x: IntegrationCopy) => {
  const { r, i } = x, names: Readonly<Record<string, string>> = { CREATE: i.created, EDIT: r.edit, SUBMIT: r.submit, APPROVE: i.approveText, RETURN: r.returnAction, REJECT: r.reject, REVISE: i.revise, RETIRE: i.retire, SYNTHETIC_INCOMPLETE_DRAFT: i.created }
  return names[code] ?? code
}
// What a person can correct is said in words; every other refusal keeps the general text.
export const refusalText = (code: string | null, x: IntegrationCopy) => {
  const { i } = x, names: Readonly<Record<string, string>> = { duplicate_code: i.duplicateCode, person_unavailable: x.m.personUnavailable, linked_resource_unavailable: x.r.linkUnavailable, secret_material_not_allowed: i.re_secret,
    endpoint_not_allowed: i.ab_endpoint_not_listed, protected_target_field: i.re_protected, default_not_allowed: i.re_default, source_path_invalid: i.re_path, identity_source_invalid: i.re_identity, definition_in_use: i.re_inUse,
    integration_definition_incomplete: i.re_incomplete, integration_not_ready: i.re_notReady, integration_already_active: i.re_alreadyActive, integration_run_open: i.re_runOpen, integration_export_empty: i.re_exportEmpty, integration_export_too_large: i.re_exportLarge,
    separation_of_duties: i.re_ownRun, field_policy_denied: i.contentHidden, protected_storage_unavailable: i.er_PROTECTED_STORAGE_UNAVAILABLE }
  return code !== null && Object.hasOwn(names, code) ? names[code] : null
}
