import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it, vi } from 'vitest'
import { render, screen, within } from '@testing-library/react'
import { localizedCopy } from '../i18n/messages'
import { FormActions, type PurchasingCopy } from './purchasing-view'

// PO UAT 23.12.2026, "Düğme düzeni bozuk formlar" (docs/design/form-actions-standard.md): the purchasing, finance, payroll and stock forms share
// FormActions; a whole record form ends with "Cancel · Save" at the bottom right, fixed to the window.
const c = { save: 'Save' } as PurchasingCopy
const here = dirname(fileURLToPath(import.meta.url)), css = (name: string) => readFileSync(join(here, name), 'utf8')
const purchasingCss = css('purchasing.css'), recordFormCss = css('record-form.css')
const bar = (form: HTMLElement) => form.querySelector(':scope > .record-form-actions') as HTMLElement

describe('PO6-D form action standard: shared purchasing bar', () => {
  it('a record form gets Cancel · Save, sticky, as a direct child of the form', () => {
    render(<form aria-label="record"><input/><FormActions c={c} language="en" busy={false} onCancel={vi.fn()}/></form>)
    const actions = bar(screen.getByRole('form', { name: 'record' }))
    expect(actions).toHaveClass('record-form-actions--sticky')
    expect(within(actions).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
    expect(within(actions).getByRole('button', { name: 'Save' })).toHaveAttribute('type', 'submit')
  })
  it('closes Save alone while nothing is chosen, without calling it saving', () => {
    render(<form aria-label="record"><FormActions c={c} language="en" busy={false} saveDisabled onCancel={vi.fn()}/></form>)
    expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Cancel' })).toBeEnabled()
  })
  it('a step inside a record keeps its own name and its row in place', () => {
    render(<form aria-label="step"><FormActions c={c} language="en" busy={false} label="Record payment"/></form>)
    const actions = bar(screen.getByRole('form', { name: 'step' }))
    expect(actions).not.toHaveClass('record-form-actions--sticky')
    expect(within(actions).getAllByRole('button').map(b => b.textContent)).toEqual(['Record payment'])
  })
  it('a form with a sticky bar spans the page, so the bar stands at its bottom right; the fields keep their width', () => {
    expect(purchasingCss).toContain('form.purchasing-form:has(> .record-form-actions--sticky) { max-width: none; }')
    expect(purchasingCss).toContain('form.purchasing-form:has(> .record-form-actions--sticky) > :not(.record-form-actions) { max-width: 960px; }')
    expect(recordFormCss).toContain('form.entry-form:has(> .record-form-actions--sticky) { max-inline-size: none; }')
  })
})

describe('PO6-D form action standard: names', () => {
  const tr = (copy: string, key: string) => (localizedCopy(copy as Parameters<typeof localizedCopy>[0]) as unknown as Record<string, Record<string, string>>).tr[key]
  it('every link back to a list says "Listeye dön"', () => {
    for (const [copy, key] of [['DataReconciliation_tsx_copy', 'back'], ['UserAdmin_tsx_copy', 'back'], ['Analytics_tsx_copy', 'backToReports'],
      ['VdrWorkspace_tsx_copy', 'backToCases'], ['IntegrationProfileWorkspace_tsx_copy', 'backToList']]) expect(tr(copy, key)).toBe('Listeye dön')
  })
  it('a retire without permanent deletion is "Pasife al", never "Kullanımdan kaldır"', () => {
    for (const [copy, key] of [['Hr_tsx_copy', 'retire'], ['HrShift_tsx_copy', 'a_Retire'], ['Integration_tsx_copy', 'retire'], ['TechnicalDetails_tsx_copy', 'retire'],
      ['HrTalent_tsx_copy', 'retire'], ['Reward_tsx_copy', 'act_retire'], ['IdentityAdmin_tsx_copy', 'retire'], ['CredentialTypes_tsx_copy', 'retire']]) expect(tr(copy, key)).toBe('Pasife al')
  })
  it('withdrawing an open parameter proposal is "Geri çek", not "Sil" (the record is kept)', () => {
    expect(tr('ParameterUx_tsx_copy', 'delete')).toBe('Geri çek')
  })
})
