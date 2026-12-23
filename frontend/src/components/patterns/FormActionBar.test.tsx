import { fireEvent, render, screen, within } from '@testing-library/react'
import { beforeEach, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../../i18n'
import { FormActionBar, RecordFormActions } from './RecordForm'

// PO6-D (PO UAT 23.12.2026, "Düğme düzeni bozuk formlar"): one action bar, bottom right, fixed to the window, Cancel · Save draft · Save.
beforeEach(async () => { await changeAppLanguage('en', false) })

const names = (group: HTMLElement) => within(group).getAllByRole('button').map(b => b.textContent)

it('puts Cancel, Save draft and Save in this order in one sticky bar', () => {
  const cancel = vi.fn(), draft = vi.fn()
  render(<form><FormActionBar onCancel={cancel} onDraft={draft}/></form>)
  const bar = screen.getByRole('group', { name: 'Form actions' })
  expect(names(bar)).toEqual(['Cancel', 'Save draft', 'Save'])
  expect(bar).toHaveClass('record-form-actions--sticky')
  expect(bar.parentElement?.tagName).toBe('FORM')
  expect(within(bar).getByRole('button', { name: 'Save' })).toHaveAttribute('type', 'submit')
  fireEvent.click(within(bar).getByRole('button', { name: 'Cancel' })); fireEvent.click(within(bar).getByRole('button', { name: 'Save draft' }))
  expect(cancel).toHaveBeenCalledOnce(); expect(draft).toHaveBeenCalledOnce()
})

it('leaves the draft out of a form that keeps none and names the primary action Save in Turkish too', async () => {
  await changeAppLanguage('tr', false)
  const save = vi.fn()
  render(<FormActionBar onCancel={() => undefined} onSave={save}/>)
  const bar = screen.getByRole('group', { name: 'Form işlemleri' })
  expect(names(bar)).toEqual(['Vazgeç', 'Kaydet'])
  fireEvent.click(within(bar).getByRole('button', { name: 'Kaydet' }))
  expect(save).toHaveBeenCalledOnce()
})

it('closes every button while saving', () => {
  render(<FormActionBar onCancel={() => undefined} onDraft={() => undefined} busy/>)
  for (const button of screen.getAllByRole('button')) expect(button).toBeDisabled()
})

it('keeps the buttons of a bar that is not fixed together at its end', () => {
  const { container } = render(<RecordFormActions label="Old" start={<button>Back</button>} submit={<button>Save</button>}/>)
  const bar = container.querySelector('.record-form-actions')!
  expect(bar.firstElementChild).toHaveClass('record-form-actions__spacer')
})
