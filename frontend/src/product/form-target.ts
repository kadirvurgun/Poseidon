import { useEffect } from 'react'

// UX-LIST-GRID: Edit and Cancel in a row menu open the record with that one form open (`#form-id`). The record page still decides, from the
// server's answer, whether the form exists. The fragment is used once and then leaves the address.
export const formHref = (href: string, form: string) => `${href}#${form}`
// PO6-A: the address part and the form part (`#edit`) of a formHref; the address is read without the form part, which is put back after the move.
export const splitFormHref = (href: string) => { const at = href.indexOf('#'); return at < 0 ? { address: href, form: '' } : { address: href.slice(0, at), form: href.slice(at) } }
// `#record-<id>/<form>` opens a record of a list on the page of its vessel, and one of its forms with it (recordAnchor).
export const recordAnchor = (record: string, form?: string) => `record-${record}${form ? `/${form}` : ''}`
export const recordWanted = () => typeof window === 'undefined' ? null : /^#record-([0-9a-fA-F-]{36})(?:\/|$)/.exec(window.location.hash)?.[1].toLowerCase() ?? null
const wantedForm = () => window.location.hash.slice(1).split('/').at(-1) ?? ''
export const formWanted = (form: string) => typeof window !== 'undefined' && wantedForm() === form
export function showForm(element: HTMLElement | null) {
  if (!element) return
  if (element instanceof HTMLDetailsElement) element.open = true
  element.scrollIntoView?.({ block: 'center' })
  const field = 'input, select, textarea, button';
  (element.matches(field) ? element : element.querySelector<HTMLElement>(field))?.focus({ preventScroll: true })
  window.history.replaceState(window.history.state, '', window.location.pathname + window.location.search)
}
/** Shows the step that a row action named once the record is on the page (`#id` of the field or the box of that step). */
export function useFormTarget(shown: boolean) {
  useEffect(() => { const id = shown ? wantedForm() : ''; if (id) showForm(document.getElementById(id)) })
}
