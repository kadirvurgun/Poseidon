import { useId } from 'react'
import { ChevronLeft, ChevronRight, ChevronsLeft } from 'lucide-react'
import { gridPageSizes, usePatternText, type GridQuery } from '../components/patterns'
import { Button } from '../components/ui/button'
import type { Locale } from '../i18n'

/**
 * PO6-D (PO UAT 23.12.2026 "Sayfalama yok"): the standard page size choice and page navigator of the record grid (same classes and
 * words as EntityGrid's footer) for a list whose footer must not show a record count (64.01: a number of safety records reads as an
 * unpublished metric). It always stays in sight, also when the list fits on one page.
 */
export function GridPager({ language, query, onQueryChange, count, label }: {
  language: Locale; query: GridQuery; onQueryChange: (query: GridQuery) => void
  /** Rows after search and filters; only the number of pages is derived from it, the count itself is never shown. */
  count: number; label?: string
}) {
  const t = usePatternText(language), sizeId = useId()
  const pages = Math.max(1, Math.ceil(count / query.pageSize)), page = Math.min(Math.max(1, query.page), pages)
  const go = (next: number) => onQueryChange({ ...query, page: next })
  return <div className="entity-grid__footer" data-testid="grid-pager">
    <span className="data-table__toolbar-spacer"/>
    <label htmlFor={sizeId}>{t('entity.pageSize')}</label>
    <select id={sizeId} value={query.pageSize} onChange={e => onQueryChange({ ...query, page: 1, pageSize: Number(e.target.value) })}>{gridPageSizes.map(s => <option key={s} value={s}>{s}</option>)}</select>
    <nav className="entity-grid__pager" aria-label={label ? `${label} · ${t('entity.paging')}` : t('entity.paging')}>
      <Button type="button" variant="ghost" size="icon-sm" aria-label={t('entity.first')} title={t('entity.first')} disabled={page <= 1} onClick={() => go(1)}><ChevronsLeft aria-hidden="true"/></Button>
      <Button type="button" variant="ghost" size="icon-sm" aria-label={t('entity.previous')} title={t('entity.previous')} disabled={page <= 1} onClick={() => go(page - 1)}><ChevronLeft aria-hidden="true"/></Button>
      {/* Only the page number: the number of pages would tell the size of the list (64.01). */}
      <span className="entity-grid__page">{t('entity.pageOnly', { page: String(page) })}</span>
      <Button type="button" variant="ghost" size="icon-sm" aria-label={t('entity.next')} title={t('entity.next')} disabled={page >= pages} onClick={() => go(page + 1)}><ChevronRight aria-hidden="true"/></Button>    </nav>
  </div>
}
