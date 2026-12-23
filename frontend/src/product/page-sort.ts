import { useMemo, useState } from 'react'
import { applyGridQuery, defaultGridQuery, type GridColumn, type GridQuery } from '../components/patterns'
import type { Locale } from '../i18n'

/**
 * PO6-D (PO UAT 23.12.2026 "Sıralama yok"): sorting for a grid whose server pages but has no sort order of its own (the member list,
 * the people list whose names are stored encrypted). The grid's column headers sort the rows of the page in view; paging, search and
 * filters stay on the server. The order is kept while the reader moves between pages.
 */
export function usePageSort<T>(rows: readonly T[], columns: readonly GridColumn<T>[], language?: Locale) {
  const [order, setOrder] = useState<{ sort: string | null; dir: 'asc' | 'desc' }>({ sort: null, dir: 'asc' })
  const sorted = useMemo(() => order.sort ? applyGridQuery(rows, columns, { ...defaultGridQuery, sort: order.sort, dir: order.dir }, language) : rows,
    [rows, columns, order, language])
  /** Takes the sort of the grid's next query; true when only the order changed. */
  const take = (next: GridQuery) => {
    if (next.sort === order.sort && next.dir === order.dir) return false
    setOrder({ sort: next.sort, dir: next.dir })
    return true
  }
  return { rows: sorted, sort: order.sort, dir: order.dir, take }
}
