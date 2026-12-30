import { createContext, type ComponentType } from 'react'
import type { Locale } from '../../i18n'

// QA-007 (UAT 30.12.2026): the first field of a new record form (the vessel of the record) is supplied by the product layer, so that this
// pattern layer does not import product code. The product registers it once (product/NewRecordVessel.tsx); RecordForm renders it at the
// top of its fields and tells the forms inside it (CheckedForm) that it already offers it.
export type RecordFormLeadProps = Readonly<{
  language?: Locale
  /** true: the screen opened this form as its new record form; false: an existing record (never shown); undefined: the address New opened decides. */
  newRecord?: boolean
}>
let lead: ComponentType<RecordFormLeadProps> | null = null
/** The product layer registers the lead field of record forms. */
export function registerRecordFormLead(component: ComponentType<RecordFormLeadProps>) { lead = component }
/** Set inside a RecordForm: the record form above already offers the lead field. */
export const RecordFormLeadScope = createContext<RecordFormLeadProps | null>(null)
/** The registered lead field (nothing when none is registered). */
export function RecordFormLead(props: RecordFormLeadProps) {
  const Lead = lead
  return Lead ? <Lead {...props}/> : null
}
