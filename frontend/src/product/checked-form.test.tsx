import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { changeAppLanguage } from '../i18n'
import { CheckedForm, openControls, useCheckedProblems } from './checked-form'

// UXF-10: the useFormAttempt rule for the NP record forms. Synthetic fields only.
beforeEach(async () => { await changeAppLanguage('en', false) })
afterEach(() => { document.body.innerHTML = '' })

function Bar() { const problems = useCheckedProblems(); return <p data-testid="bar">{problems.length}</p> }

it('keeps Save open, names the open fields on Save, sends nothing and follows the fields until they are right', async () => {
  const sent = vi.fn()
  render(<CheckedForm aria-label="Fictional form" onSubmit={sent}>
    <label htmlFor="f-title">Title <span className="form-field__required">(required)</span></label><input id="f-title" required defaultValue=""/>
    <label htmlFor="f-count">Count</label><input id="f-count" type="number" min={0} defaultValue=""/>
    <label htmlFor="f-note">Note</label><input id="f-note" defaultValue=""/>
    <Bar/><button type="submit">Save</button>
  </CheckedForm>)
  const save = screen.getByRole('button', { name: 'Save' }) as HTMLButtonElement
  expect(save.disabled).toBe(false); expect(document.querySelector('.form-error-summary')).toBeNull()
  fireEvent.change(screen.getByLabelText('Count'), { target: { value: '-2' } })
  fireEvent.click(save)
  const summary = await waitFor(() => { const node = document.querySelector('.form-error-summary'); expect(node).not.toBeNull(); return node as HTMLElement })
  expect(sent).not.toHaveBeenCalled()
  expect(summary.textContent).toContain('Title'); expect(summary.textContent).not.toContain('(required)'); expect(summary.textContent).toContain('Count')
  expect(summary.textContent).not.toContain('Note')
  expect(document.getElementById('f-title')?.getAttribute('aria-invalid')).toBe('true')
  expect(screen.getByTestId('bar').textContent).toBe('2')
  fireEvent.change(screen.getByLabelText(/^Title/), { target: { value: 'FICTIONAL' } })
  await waitFor(() => expect(document.querySelector('.form-error-summary')?.textContent ?? '').not.toContain('Title'))
  expect(document.getElementById('f-title')?.getAttribute('aria-invalid')).toBeNull()
  fireEvent.change(screen.getByLabelText('Count'), { target: { value: '3' } })
  fireEvent.click(save)
  expect(sent).toHaveBeenCalledTimes(1)
  await waitFor(() => expect(document.querySelector('.form-error-summary')).toBeNull())
})

it('adds the screen\'s own open points and ignores disabled or whitespace-free optional fields', () => {
  const sent = vi.fn()
  render(<CheckedForm aria-label="Lines" onSubmit={sent} extra={[{ fieldId: 'line-1', label: '1. FICTIONAL line', message: 'Required' }, false]}>
    <input id="line-1" type="checkbox" aria-label="Take line 1"/><input id="off" required disabled aria-label="Off"/>
    <button type="submit">Save</button>
  </CheckedForm>)
  fireEvent.click(screen.getByRole('button', { name: 'Save' }))
  expect(sent).not.toHaveBeenCalled()
  expect(document.querySelector('.form-error-summary')?.textContent).toContain('1. FICTIONAL line')
  expect(document.querySelector('.form-error-summary')?.textContent).not.toContain('Off')
})

it('reads a required field of only spaces as empty', () => {
  const form = document.createElement('form'), input = document.createElement('input')
  input.id = 'x'; input.required = true; input.value = '   '; input.setAttribute('aria-label', 'Reference'); form.append(input); document.body.append(form)
  expect(openControls(form).map(x => [x.fieldId, x.label])).toEqual([['x', 'Reference']])
})
