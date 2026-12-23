import { useState } from 'react'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { VesselAttachments } from './VesselAttachments'

vi.mock('./VesselFiles', () => ({ VesselFiles: ({ onDirty, onSaving }: { onDirty: (value: boolean) => void; onSaving: (value: boolean) => void }) => {
  const [draft, setDraft] = useState('')
  return <>
    <label>Synthetic file draft<input value={draft} onChange={event => { setDraft(event.target.value); onDirty(event.target.value.length > 0) }} /></label>
    <label>Synthetic transfer busy<input type="checkbox" onChange={event => onSaving(event.target.checked)} /></label>
  </>
} }))
vi.mock('./VesselDocuments', () => ({ VesselDocuments: ({ onDirty }: { onDirty: (value: boolean) => void }) => {
  const [draft, setDraft] = useState('')
  return <label>Synthetic document draft<input value={draft} onChange={event => { setDraft(event.target.value); onDirty(event.target.value.length > 0) }} /></label>
} }))

// DESIGN-02: files and document drafts are stacked sections (no mode tabs); a draft in either keeps the page guard armed.
it('stacks files and document drafts, retains drafts through a locale switch and reports one combined dirty/transfer state', async () => {
  const user = userEvent.setup(), onDirty = vi.fn(), onSaving = vi.fn()
  const props = { vessel: '11111111-1111-4111-8111-111111111111', csrf: 'synthetic-csrf', onDirty, onSaving }
  const { rerender } = render(<VesselAttachments {...props} language="en" />)
  expect(screen.queryByRole('button', { name: 'Vessel attachments' })).not.toBeInTheDocument()
  const file = screen.getByLabelText('Synthetic file draft'), documentDraft = screen.getByLabelText('Synthetic document draft')
  await user.type(file, 'SYNTHETIC unsaved file')
  await changeAppLanguage('it', false)
  rerender(<VesselAttachments {...props} language="it" />)
  expect(file).toHaveValue('SYNTHETIC unsaved file')
  expect(screen.getByRole('group', { name: 'Contesto degli allegati' })).toBeVisible()
  await user.type(documentDraft, 'x')
  await user.clear(file)
  // The document draft is still unsaved: clearing the file draft must not disarm the guard.
  expect(onDirty).toHaveBeenLastCalledWith(true)
  await user.clear(documentDraft)
  expect(onDirty).toHaveBeenLastCalledWith(false)
  await user.click(screen.getByLabelText('Synthetic transfer busy'))
  expect(onSaving).toHaveBeenLastCalledWith(true)
  await user.click(screen.getByLabelText('Synthetic transfer busy'))
  expect(onSaving).toHaveBeenLastCalledWith(false)
  await changeAppLanguage('tr', false)
})
