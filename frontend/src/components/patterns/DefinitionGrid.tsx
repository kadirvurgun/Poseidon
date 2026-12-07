import { useCallback, useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from 'react'
import type { Locale } from '../../i18n'
import { Button } from '../ui/button'
import { DetailDrawer, DrawerLayout } from '../manage/drawer'
import { PublishFlow, type PublishStage } from '../manage/publish-flow'
import { DataTable } from './DataTable'
import { FieldError } from './RecordForm'
import { usePatternText } from './text'
import './patterns.css'

/**
 * UAT2-DEFS-20261207 (PO 022 "Parametreler ve tanımlar", 030 "Ayar ve tanım", 004 "Kayıt listesi ve detay"):
 * the definition grid. Category chips, one search field and optional filters above a compact grid; a row click opens the
 * side panel (view, edit, add, retire) next to the list. The grid is presentation only: rows, actions and their
 * permissions come from the screen, which takes them from the server (allowedActions / can* flags). An action the server
 * does not allow is not rendered at all (never shown and then refused).
 */
export type DefinitionColumn<T> = Readonly<{ key: string; header: ReactNode; cell: (row: T) => ReactNode; className?: string }>
export type DefinitionCategory = Readonly<{ key: string; label: ReactNode; count?: number }>

export function DefinitionGrid<T>({ id, label, rows, rowKey, rowTitle, rowMeta, titleHeader, columns, selected, onSelect, categories, category, onCategory,
  search, onSearch, searchPlaceholder, filters, toolbar, panel, empty, total, language }: {
  id: string; label: string; rows: readonly T[]; rowKey: (row: T) => string
  /** The name shown in the first column; it is also the row's button text. */
  rowTitle: (row: T) => ReactNode; rowMeta?: (row: T) => ReactNode; titleHeader: ReactNode
  columns: readonly DefinitionColumn<T>[]; selected?: string | null; onSelect: (key: string) => void
  categories?: readonly DefinitionCategory[]; category?: string; onCategory?: (key: string) => void
  search?: string; onSearch?: (value: string) => void; searchPlaceholder?: string
  filters?: ReactNode; toolbar?: ReactNode; panel?: ReactNode; empty?: ReactNode; total?: number; language?: Locale
}) {
  const t = usePatternText(language), searchId = useId()
  const pick = (event: { target: EventTarget }, key: string) => {
    // A control inside the row (a link or a button of its own) keeps its own behaviour.
    if (event.target instanceof Element && event.target.closest('a, input, select, textarea, [data-row-own]')) return
    onSelect(key)
  }
  const list = <div className="definition-grid" data-slot="definition-grid" data-grid-id={id}>
    {categories && categories.length > 0 && onCategory && <div className="definition-grid__chips" role="group" aria-label={t('grid.categories')}>
      {categories.map(c => <button key={c.key} type="button" className="definition-grid__chip" aria-pressed={c.key === category} onClick={() => onCategory(c.key)}>
        <span>{c.label}</span>{c.count !== undefined && <span className="definition-grid__chip-count">{c.count}</span>}
      </button>)}
    </div>}
    <DataTable id={id} label={label} language={language} filters={<>
      {onSearch && <span className="definition-grid__search"><label htmlFor={searchId} className="sr-only">{t('grid.search')}</label>
        <input id={searchId} type="search" value={search ?? ''} placeholder={searchPlaceholder ?? t('grid.searchPlaceholder')} onChange={e => onSearch(e.target.value)}/></span>}
      {filters}{toolbar}
    </>} footer={rows.length > 0 ? <>{t('grid.count', { shown: String(rows.length), total: String(total ?? rows.length) })} · {t('grid.rowHint')}</> : undefined}>
      {rows.length === 0 ? <div className="definition-grid__empty" role="status">{empty ?? t('grid.noMatch')}</div>
        : <table className="definition-grid__table">
          <thead><tr><th scope="col">{titleHeader}</th>{columns.map(c => <th key={c.key} scope="col" className={c.className}>{c.header}</th>)}</tr></thead>
          <tbody>{rows.map(row => { const key = rowKey(row), current = key === selected
            return <tr key={key} data-row-key={key} aria-current={current ? 'true' : undefined} onClick={event => pick(event, key)}>
              <td className="definition-grid__name"><button type="button" className="definition-grid__open" aria-expanded={current} onClick={event => { event.stopPropagation(); onSelect(key) }}>{rowTitle(row)}</button>
                {rowMeta && <span className="definition-grid__meta">{rowMeta(row)}</span>}</td>
              {columns.map(c => <td key={c.key} className={c.className}>{c.cell(row)}</td>)}
            </tr> })}</tbody>
        </table>}
    </DataTable>
  </div>
  return <DrawerLayout list={list} drawer={panel ?? null}/>
}

/**
 * The side panel of one definition: eyebrow, title, the mono key, the draft → approval → published strip (server facts
 * only; 'unknown' never reads as published), the body, and the action bar at the bottom.
 */
export function DefinitionPanel({ title, eyebrow, code, stage, onClose, children, actions, fourEyes = false, testId, language }: {
  title: ReactNode; eyebrow?: ReactNode; code?: ReactNode; stage?: PublishStage; onClose?: () => void; children: ReactNode
  actions?: ReactNode; fourEyes?: boolean; testId?: string; language?: Locale
}) {
  return <DetailDrawer title={title} eyebrow={eyebrow} onClose={onClose} focusOnOpen data-testid={testId}>
    <div className="definition-panel">
      {code && <p className="definition-panel__code">{code}</p>}
      {stage && <PublishFlow stage={stage} language={language}/>}
      {children}
      {fourEyes && <FourEyesNote language={language}/>}
      {actions && <div className="definition-panel__actions">{actions}</div>}
    </div>
  </DetailDrawer>
}

/** "Kendi önerinizi onaylayamazsınız": shown next to a decision; the server enforces the rule (separation_of_duties). */
export function FourEyesNote({ language, children }: { language?: Locale; children?: ReactNode }) {
  const t = usePatternText(language)
  return <p className="definition-panel__note" role="note" data-slot="four-eyes">{children ?? t('fourEyes')}</p>
}

/** Current value / allowed range tiles at the top of a panel. */
export function DefinitionFacts({ items }: { items: readonly Readonly<{ key: string; label: ReactNode; value: ReactNode }>[] }) {
  return <dl className="definition-facts">{items.map(i => <div key={i.key}><dt>{i.label}</dt><dd>{i.value}</dd></div>)}</dl>
}

/** A labelled field with its hint and its error right next to it (never only at the top of the page). */
export function FormField({ id, label, hint, error, required, children, language }: {
  id: string; label: ReactNode; hint?: ReactNode; error?: string | null; required?: boolean; children: ReactNode; language?: Locale
}) {
  const t = usePatternText(language)
  return <div className="form-field" data-invalid={error ? 'true' : undefined}>
    <label htmlFor={id}>{label}{required && <span className="form-field__required"> ({t('field.required')})</span>}</label>
    {children}
    {hint && <p id={`${id}-hint`} className="form-field__hint">{hint}</p>}
    <FieldError id={`${id}-error`} message={error}/>
  </div>
}
/** Props that tie an input to its hint and error (use with FormField). */
export const fieldProps = (id: string, error?: string | null, hint = false) => ({
  id, 'aria-invalid': error ? true as const : undefined,
  'aria-describedby': [hint ? `${id}-hint` : null, error ? `${id}-error` : null].filter(Boolean).join(' ') || undefined,
})

/**
 * A button for an irreversible command (publish, retire, reject, close). The first press opens a confirmation in place
 * (an alert dialog with Cancel and the named action); only the second, explicit press runs it. Escape cancels.
 */
export function ConfirmAction({ label, title, description, confirmLabel, onConfirm, disabled, variant = 'default', size, language }: {
  label: ReactNode; title?: ReactNode; description?: ReactNode; confirmLabel?: ReactNode; onConfirm: () => void; disabled?: boolean
  variant?: 'default' | 'outline' | 'destructive'; size?: 'sm' | 'default'; language?: Locale
}) {
  const t = usePatternText(language), [open, setOpen] = useState(false), titleId = useId(), bodyId = useId()
  const cancelRef = useRef<HTMLButtonElement>(null), openerRef = useRef<HTMLButtonElement>(null)
  useEffect(() => { if (open) cancelRef.current?.focus() }, [open])
  const close = () => { setOpen(false); openerRef.current?.focus() }
  const key = (event: KeyboardEvent) => { if (event.key === 'Escape') { event.stopPropagation(); close() } }
  return <span className="confirm-action">
    <Button ref={openerRef} variant={variant} size={size} disabled={disabled} aria-haspopup="dialog" aria-expanded={open} onClick={() => setOpen(true)}>{label}</Button>
    {open && <div className="confirm-action__dialog" role="alertdialog" aria-modal="false" aria-labelledby={titleId} aria-describedby={bodyId} onKeyDown={key}>
      <p id={titleId} className="confirm-action__title">{title ?? t('confirm.title')}</p>
      <p id={bodyId} className="confirm-action__body">{description ?? t('confirm.body')}</p>
      <span className="confirm-action__buttons">
        <Button ref={cancelRef} variant="outline" size="sm" onClick={close}>{t('confirm.cancel')}</Button>
        <Button variant={variant === 'destructive' ? 'destructive' : 'default'} size="sm" disabled={disabled} onClick={() => { setOpen(false); onConfirm() }}>{confirmLabel ?? label}</Button>
      </span>
    </div>}
  </span>
}

/** One success toast at a time (role=status, 5 s, Escape or × closes). Used after the server confirmed a command. */
export function useSuccessToast(language?: Locale) {
  const t = usePatternText(language)
  const [toast, setToast] = useState<{ id: number; message: ReactNode } | null>(null), counter = useRef(0)
  const show = useCallback((message: ReactNode) => setToast({ id: ++counter.current, message }), [])
  const close = useCallback(() => setToast(null), [])
  useEffect(() => {
    if (!toast) return
    const timer = setTimeout(close, 5000)
    return () => clearTimeout(timer)
  }, [toast, close])
  const node = <div className="undo-toast-region" aria-live="polite">{toast && <div key={toast.id} role="status" className="undo-toast success-toast" data-slot="success-toast"
    onKeyDown={event => { if (event.key === 'Escape') close() }}>
    <span className="undo-toast__mark" aria-hidden="true">✓</span><span className="undo-toast__text">{toast.message}</span>
    <button type="button" className="undo-toast__close" aria-label={t('dismiss')} onClick={close}>×</button>
  </div>}</div>
  return { show, close, node }
}

/** Case- and accent-insensitive match of a search text against several fields (Turkish İ/ı aware). */
export function matchesSearch(query: string, ...fields: readonly (string | null | undefined)[]): boolean {
  const fold = (value: string) => value.toLocaleLowerCase('tr').normalize('NFD').replace(/[̀-ͯ]/g, '').replace(/ı/g, 'i')
  const q = fold(query.trim())
  return !q || fields.some(f => f != null && fold(f).includes(q))
}
