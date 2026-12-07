import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { safetyCopy } from './SafetyEventsWorkspace'
import { CaptureChooser, QuickCaptureForm } from './SafetyQuickCapture'

// DESIGN-D6-20261206 (TabletRamak): the quick report writes the same incomplete-allowed draft; anonymity is offered only by a company rule.
beforeEach(async () => { await changeAppLanguage('en', false); localStorage.clear() })

describe('QuickCaptureForm', () => {
  it('saves an incomplete named draft from tiles and chips, and keeps anonymous reporting closed', async () => {
    const create = vi.fn(), user = userEvent.setup()
    render(<QuickCaptureForm t={safetyCopy.en} busy={false} onCreate={create}/>)
    const form = screen.getByRole('form', { name: 'Quick report' })
    await user.click(within(screen.getByRole('group', { name: /What happened\?/ })).getByRole('radio', { name: safetyCopy.en.cat_NEAR_MISS }))
    await user.click(within(screen.getByRole('group', { name: /During which operation\?/ })).getByRole('radio', { name: safetyCopy.en.ctx_MOORING }))
    await user.click(within(screen.getByRole('group', { name: /When\?/ })).getByRole('radio', { name: 'Today, time unknown' }))
    await user.type(screen.getByLabelText('Tell it briefly'), 'FICTIONAL slip on the aft deck')
    expect(screen.getByText('Progress: 3 of 3 steps done')).toBeInTheDocument()
    const anonymous = screen.getByRole('switch', { name: 'Report anonymously' })
    expect(anonymous).toBeDisabled(); expect(anonymous).toHaveAttribute('aria-checked', 'false')
    expect(screen.getByRole('note')).toHaveTextContent('A draft may be incomplete.')
    await user.click(within(form).getByRole('button', { name: safetyCopy.en.saveDraft }))
    expect(create).toHaveBeenCalledTimes(1)
    const [mode, fields, contact] = create.mock.calls[0]
    expect(mode).toBe('NAMED'); expect(contact).toBeNull()
    expect(fields).toMatchObject({ category: 'NEAR_MISS', operationContext: 'MOORING', occurrencePrecision: 'DATE_ONLY', summary: 'FICTIONAL slip on the aft deck', immediateActionTaken: null })
  })
  it('a confidential quick report keeps the confidential mode and the in-app follow-up', async () => {
    const create = vi.fn(), user = userEvent.setup()
    render(<QuickCaptureForm t={safetyCopy.en} busy={false} confidential onCreate={create}/>)
    await user.click(screen.getByRole('button', { name: safetyCopy.en.saveDraft }))
    expect(create.mock.calls[0][0]).toBe('CONFIDENTIAL'); expect(create.mock.calls[0][2]).toBe('IN_APP_FOLLOW_UP')
  })
})

describe('CaptureChooser', () => {
  it('opens the full form by default on a non-touch device and remembers the quick layout on this device', async () => {
    const user = userEvent.setup()
    const { unmount } = render(<CaptureChooser t={safetyCopy.en} busy={false} onCreate={vi.fn()}/>)
    expect(screen.queryByTestId('quick-capture')).toBeNull()
    await user.click(screen.getByRole('radio', { name: 'Quick report (tablet)' }))
    expect(screen.getByTestId('quick-capture')).toBeInTheDocument()
    unmount()
    render(<CaptureChooser t={safetyCopy.en} busy={false} onCreate={vi.fn()}/>)
    expect(screen.getByTestId('quick-capture')).toBeInTheDocument()
  })
})
