import { useState } from 'react'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import { openField, useFormRules, useSavedSteps } from './form-rules'

const send = vi.fn()
function Probe({ unsaved = false }: { unsaved?: boolean }) {
  const [note, setNote] = useState(''), steps = useSavedSteps(unsaved, 'en')
  const check = useFormRules([note.trim().length < 10 && openField('note', 'Note', note.trim() ? 10 : 'required', 'en')], 'en')
  return <form noValidate onSubmit={e => { e.preventDefault(); if (check.pass()) send(note) }}>{check.summary}
    <label htmlFor="note">Note</label><input id="note" {...check.field('note', 'help')} value={note} onChange={e => setNote(e.target.value)}/><small id="help">Help text</small>{check.error('note')}
    {steps.reason}<button type="submit" {...steps.step()}>Close</button></form>
}

it('warns about nothing until the button is pressed, then names the field and sends nothing until it is right', async () => {
  send.mockReset(); const user = userEvent.setup(); render(<Probe/>); const field = screen.getByLabelText('Note')
  expect(screen.getByRole('button')).toBeEnabled(); expect(field).not.toHaveAttribute('aria-invalid'); expect(screen.queryByText('Fix 1 field')).toBeNull()
  await user.click(screen.getByRole('button')); expect(screen.getByRole('group', { name: 'Fix 1 field' })).toHaveFocus(); expect(field).toHaveAccessibleDescription('Help text ! This field is required.'); expect(send).not.toHaveBeenCalled()
  await user.type(field, 'short'); expect(field).toHaveAccessibleDescription('Help text ! Write at least 10 characters.')
  await user.type(field, ' but longer'); expect(screen.queryByText('Fix 1 field')).toBeNull(); await user.click(screen.getByRole('button')); expect(send).toHaveBeenCalledExactlyOnceWith('short but longer')
})

it('holds a step while something is not saved: focusable, with its reason, and Enter in a field sends nothing either', async () => {
  send.mockReset(); const user = userEvent.setup(); render(<Probe unsaved/>); const step = screen.getByRole('button')
  await user.type(screen.getByLabelText('Note'), 'long enough text{Enter}'); step.focus(); expect(step).toHaveFocus(); await user.keyboard('{Enter}'); await user.click(step)
  expect(send).not.toHaveBeenCalled(); expect(step).toHaveAccessibleDescription('Save the draft first'); expect(screen.getByText('Save the draft first')).toBeVisible()
})
