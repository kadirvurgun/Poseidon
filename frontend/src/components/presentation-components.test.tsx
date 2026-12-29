import { describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { CodeLabel, SystemValue } from './CodeLabel'
import { DateTimeInput } from './DateTimeInput'
import { DateTimeText } from './DateTimeText'
import { TechnicalDetails } from './TechnicalDetails'

// U-04/U-05/U-06 shared display components.
describe('presentation components', () => {
  it('DateTimeText shows the local time and keeps the machine value', () => {
    render(<DateTimeText value="2026-12-05T17:36:18.4154125+00:00" language="tr" timeZone="Europe/Istanbul"/>)
    const node = screen.getByText('05.12.2026 20:36 TSİ')
    expect(node.tagName).toBe('TIME')
    expect(node).toHaveAttribute('datetime', '2026-12-05T17:36:18.4154125+00:00')
  })
  it('DateTimeText shows no fake 1970 date', () => {
    render(<DateTimeText value="1970-01-01T00:00:00+00:00" language="tr"/>)
    expect(screen.getByTitle('Tarih yok')).toHaveTextContent('—')
    expect(screen.queryByText(/1970/)).toBeNull()
  })
  it('CodeLabel shows the business word with the code as secondary title', () => {
    render(<CodeLabel code="OWNER_MISSING" language="tr"/>)
    expect(screen.getByText('Sorumlu atanmamış')).toHaveAttribute('title', 'Teknik kod: OWNER_MISSING')
  })
  it('CodeLabel shows an unknown code as its own words, marked unknown, with the code in the title (QA-017)', () => {
    render(<CodeLabel code="BRAND_NEW_CODE" language="tr"/>)
    const label = screen.getByText('Brand new code')
    expect(label).toHaveClass('code-label--unknown')
    expect(label).toHaveAttribute('title', 'Teknik kod: BRAND_NEW_CODE')
    expect(screen.queryByText('Bu kod için açıklama yok')).toBeNull()
  })
  it('SystemValue relabels codes and dates but keeps identifiers in code', () => {
    render(<><SystemValue value="NO_QUALIFIED_RULE" language="tr"/><SystemValue value="a1b2c3" language="tr"/></>)
    expect(screen.getByText('Uzman onaylı kural yok')).toBeInTheDocument()
    expect(screen.getByText('a1b2c3').tagName).toBe('CODE')
  })
  it('DateTimeInput takes local time and emits UTC, naming the zone', () => {
    const change = vi.fn()
    render(<DateTimeInput aria-label="Başlangıç" value="2026-12-06T03:00:00Z" timeZone="Europe/Istanbul" onChange={change}/>)
    const input = screen.getByLabelText('Başlangıç') as HTMLInputElement
    expect(input.type).toBe('datetime-local')
    expect(input.value).toBe('2026-12-06T06:00')
    expect(screen.getByText(/Yerel saat \(TSİ\)/)).toBeInTheDocument()
    fireEvent.change(input, { target: { value: '2026-12-06T08:00' } })
    expect(change).toHaveBeenCalledWith('2026-12-06T05:00:00Z')
  })
  it('TechnicalDetails folds technical identifiers', () => {
    render(<TechnicalDetails language="tr"><span>retention.policy_ref</span></TechnicalDetails>)
    expect(screen.getByText('Teknik ayrıntı').closest('details')).not.toHaveAttribute('open')
  })
})
