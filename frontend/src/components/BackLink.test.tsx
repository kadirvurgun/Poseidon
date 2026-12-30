import { fireEvent, render, screen } from '@testing-library/react'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { BackButton, BackLink } from './BackLink'

// QA-039 (UAT 29.12.2026): one "Geri" / "Back" link at the left of every record and form page; its name says where it goes.
describe('BackLink (QA-039)', () => {
  beforeEach(async () => { await changeAppLanguage('en', false) })

  it('reads "Back", is named "Back to list" and follows the address in place', () => {
    const go = vi.fn()
    render(<BackLink href="/app/vessel-registry" go={go} name="Back to list"/>)
    const link = screen.getByRole('link', { name: 'Back to list' })
    expect(link).toHaveTextContent(/^← Back$/)
    expect(link).toHaveAttribute('href', '/app/vessel-registry')
    expect(link.closest('.back-link')).not.toBeNull()
    fireEvent.click(link)
    expect(go).toHaveBeenCalledWith('/app/vessel-registry')
  })

  it('keeps a modified click for the browser and uses the shared name when a screen name lacks the visible word', () => {
    const go = vi.fn()
    render(<BackLink href="/app/x" go={go} name="Return to roster"/>)
    const link = screen.getByRole('link', { name: 'Back to list' })
    fireEvent.click(link, { ctrlKey: true })
    expect(go).not.toHaveBeenCalled()
  })

  it('reads "Geri" in Turkish and is named "Listeye geri dön"', async () => {
    await changeAppLanguage('tr', false)
    render(<BackLink href="/app/x" go={vi.fn()} name="Listeye dön"/>)
    expect(screen.getByRole('link', { name: 'Listeye geri dön' })).toHaveTextContent(/^← Geri$/)
  })

  it('is a button where the way back can be unavailable', () => {
    const back = vi.fn()
    const { rerender } = render(<BackButton onClick={back} disabled/>)
    expect(screen.getByRole('button', { name: 'Back to list' })).toBeDisabled()
    rerender(<BackButton onClick={back}/>)
    fireEvent.click(screen.getByRole('button', { name: 'Back to list' }))
    expect(back).toHaveBeenCalledTimes(1)
  })
})
