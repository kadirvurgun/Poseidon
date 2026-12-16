import { isValidElement, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { formatDay, formatInstant, isIsoDay, isIsoInstant, parseInstant } from '../../lib/datetime'
import { DateTimeText } from '../DateTimeText'
import { Badge } from '../ui/badge'
import type { GridColumn, GridValue } from './EntityGrid'

// PO 16.12.2026: search, text filters and the CSV work on what the reader sees in a cell, not only on the value behind it
// (a vessel is an identifier, a state is a code, a date is ISO).
const guid = /^\{?[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\}?$/i
const isGuid = (value: string) => guid.test(value.trim())
const isDate = (value: string) => isIsoDay(value) || isIsoInstant(value)

export function textOf(value: GridValue): string {
  if (value === null || value === undefined) return ''
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? '' : value.toISOString()
  return String(value)
}

const block = new Set(['br', 'div', 'dd', 'dt', 'li', 'p', 'small'])
/** The words of a cell, or null when a part of it is a component whose words are not known without rendering it. */
function words(node: ReactNode, language?: Locale): string | null {
  if (node === null || node === undefined || typeof node === 'boolean') return ''
  if (typeof node === 'string' || typeof node === 'number' || typeof node === 'bigint') return String(node)
  if (Array.isArray(node)) {
    const parts = node.map(part => words(part as ReactNode, language))
    return parts.includes(null) ? null : parts.join('')
  }
  if (!isValidElement<{ children?: ReactNode }>(node)) return null
  if (node.type === DateTimeText) {
    const { value, day, empty, language: own, ...zone } = node.props as Parameters<typeof DateTimeText>[0], locale = own ?? language
    if (!value || isDate(value) && !isIsoDay(value) && !parseInstant(value)) return empty ?? ''
    return isDate(value) ? (day || isIsoDay(value) ? formatDay : formatInstant)(value, { ...zone, locale }) : value
  }
  // Markup, fragments and a badge show their children as they are.
  if (typeof node.type === 'function' && node.type !== Badge) return null
  const inner = words(node.props.children, language)
  return inner !== null && typeof node.type === 'string' && block.has(node.type) ? ` ${inner} ` : inner
}

/** What the reader sees: the column's own text, the label of the matching choice, the words of the cell, or the plain value. */
export function readableText<T>(column: GridColumn<T>, row: T, language?: Locale): string {
  const raw = textOf(column.value?.(row)), own = column.text?.(row)
  if (own !== undefined && own !== null) return own
  const option = raw && column.filter?.kind === 'select' ? column.filter.options.find(o => o.value === raw)?.label : undefined
  if (option !== undefined) return option
  const shown = column.cell ? words(column.cell(row), language)?.replace(/\s+/g, ' ').trim() : undefined
  return shown || raw
}

/** Everything a search or a text filter may match in one cell. An identifier never matches. */
export function searchTexts<T>(column: GridColumn<T>, row: T, language?: Locale): string[] {
  const raw = textOf(column.value?.(row)), all = [readableText(column, row, language), raw]
  if (isDate(raw)) all.push(formatDay(raw, { locale: language }), ...(isIsoInstant(raw) ? [formatInstant(raw, { locale: language })] : []))
  return [...new Set(all)].filter(text => text && !isGuid(text))
}

/** An identifier has no order of its own: such a column (the vessel) sorts by its readable text. */
export function sortValue<T>(column: GridColumn<T>, row: T, language?: Locale): GridValue {
  const value = column.value!(row)
  return typeof value === 'string' && isGuid(value) ? readableText(column, row, language) : value
}

/** A spreadsheet gets readable text, but numbers stay numbers and dates stay ISO. A dash that only marks an empty cell stays empty. */
export function exportText<T>(column: GridColumn<T>, row: T, language?: Locale): string {
  const value = column.value?.(row), raw = textOf(value)
  if (isDate(raw) || value instanceof Date || typeof value === 'number' && !column.text) return raw
  const text = readableText(column, row, language)
  return !raw && /^[-–—]$/.test(text) ? '' : text
}
