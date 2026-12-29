import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { AboutNote } from './AboutNote'

// UAT-QA-031: a page's standing explanation is closed under "About", not a yellow box.
describe('AboutNote', () => {
  it('keeps the explanation closed under a localized summary and opens it on demand', async () => {
    const { container } = render(<AboutNote language="tr">FICTIONAL explanation</AboutNote>)
    const details = container.querySelector('details[data-slot="about-note"]') as HTMLDetailsElement
    expect(details.open).toBe(false)
    expect(screen.getByText('Hakkında').tagName).toBe('SUMMARY')
    expect(container.querySelector('.technical-banner, [role="alert"]')).toBeNull()
    await userEvent.setup().click(screen.getByText('Hakkında'))
    expect(details.open).toBe(true)
    expect(screen.getByText('FICTIONAL explanation')).toBeVisible()
  })
})
