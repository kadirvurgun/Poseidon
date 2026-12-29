import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { DailyReportFields, dailyOptionLabel, legacyDateText } from './DailyReportFields'
import type { DailyFields } from './daily-report-fields'

function Harness({ seen }: { seen: DailyFields[] }) {
  const [fields, setFields] = useState<DailyFields>({})
  return <DailyReportFields kind="Deck" vessel="10000000-0000-4000-8000-000000000001" fields={fields} language="en" disabled={false} unavailableKeys={[]} errors={{}}
    onChange={(key, value) => setFields(current => { const next = { ...current, [key]: value }; seen.push(next); return next })}/>
}

describe('UAT QA-004 review: a log date saved as free text before it became a date', () => {
  it('shows the saved text, marks the date invalid and keeps a valid date as it is', async () => {
    await changeAppLanguage('en', false)
    render(<DailyReportFields kind="Deck" vessel="10000000-0000-4000-8000-000000000001" fields={{ log_date: { state: 'Known', value: 'FICTIONAL 3rd of May' } }} language="en"
      disabled={false} unavailableKeys={[]} errors={{}} onChange={() => undefined}/>)
    const legacy = screen.getByTestId('daily-field-legacy')
    expect(legacy).toHaveTextContent('FICTIONAL 3rd of May')
    expect(legacy).toHaveTextContent('not a valid date')
    const input = document.getElementById(legacy.id.replace(/-legacy$/, '')) as HTMLInputElement
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(input.getAttribute('aria-describedby')).toContain(legacy.id)
    expect(input.value).toBe('')
    expect(legacyDateText('date', { state: 'Known', value: '2026-05-03' })).toBeNull()
    expect(legacyDateText('date', { state: 'Missing', value: null })).toBeNull()
    expect(legacyDateText('time', { state: 'Known', value: '0930' })).toBe('0930')
    expect(legacyDateText('time', { state: 'Known', value: '09:30' })).toBeNull()
    expect(legacyDateText('text', { state: 'Known', value: 'anything' })).toBeNull()
  })
})

describe('T10 daily field value state', () => {
  it('makes a typed value Known, returns an empty value to Missing and keeps Unknown an explicit secondary choice', async () => {
    await changeAppLanguage('en', false)
    const seen: DailyFields[] = [], user = userEvent.setup()
    render(<Harness seen={seen}/>)
    const visibility = screen.getByLabelText('Visibility')
    expect(visibility).toBeEnabled()
    await user.type(visibility, '5')
    expect(seen.at(-1)!.visibility).toEqual({ state: 'Known', value: '5' })
    await user.clear(visibility)
    expect(seen.at(-1)!.visibility).toEqual({ state: 'Missing', value: null })
    await user.click(screen.getByLabelText('Visibility — Unknown'))
    expect(seen.at(-1)!.visibility).toEqual({ state: 'Unknown', value: null })
    expect(screen.getByLabelText('Visibility — Unknown')).toBeChecked()
    await user.type(visibility, '2')
    expect(seen.at(-1)!.visibility).toEqual({ state: 'Known', value: '2' })
    expect(screen.getByLabelText('Visibility — Unknown')).not.toBeChecked()
  })

  it('names the navigation status and review codes in Turkish and English instead of raw codes', async () => {
    expect(dailyOptionLabel('Underway', 'tr')).toBe('Seyirde')
    expect(dailyOptionLabel('At Anchor', 'tr')).toBe('Demirde')
    expect(dailyOptionLabel('PENDING', 'tr')).toBe('İnceleme bekliyor')
    await changeAppLanguage('en', false)
    expect(dailyOptionLabel('Moored', 'en')).toBe('Moored')
    expect(dailyOptionLabel('Pilotage', 'en')).toBe('Pilotage')
    expect(dailyOptionLabel('Restricted', 'en')).toBe('Restricted in ability to manoeuvre')
  })
})
