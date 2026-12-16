import type { GridCommand } from '../components/patterns'
import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import type { CriticalSpare } from './critical-spares-api'
import { pathRecordHref, type ListState, type RecordMode } from './operation-record-route'

// UX-OPS-GRID: the address and the row steps of one part of the spare register. A part is not deleted: it is taken out of use, its counts stay.
export const sparesPage = '/app/critical-spares'
export const deactivateLabel = (language: Locale) => localizedCopy('EquipmentLifecyclePanel_tsx_copy')[language].deactivate
export const spareHref = (vessel: string, part: string, mode: RecordMode | boolean = 'view', all = false, list?: ListState) =>
  pathRecordHref(sparesPage, { vessel, id: part, ...(mode === true ? { mode: 'edit' as const } : mode === 'edit' || mode === 'remove' ? { mode } : {}), list: { ...list, ...(all ? { all: true } : {}) } })
export const spareSteps = (language: Locale, open: (spare: CriticalSpare, mode: 'edit' | 'remove') => void): GridCommand<CriticalSpare>[] => [
  { key: 'edit', kind: 'edit', hidden: s => !s.canEdit, run: ([s]) => open(s, 'edit') },
  { key: 'retire', kind: 'retire', selection: 'one', label: deactivateLabel(language), hidden: s => !s.canEdit || s.definition.status === 'RETIRED', run: ([s]) => open(s, 'remove') }]
