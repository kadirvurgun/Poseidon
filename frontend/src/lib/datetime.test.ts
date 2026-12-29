import { describe, expect, it } from 'vitest'
import { formatDatesInText, formatDay, formatInstant, fromLocalInputValue, parseInstant, toLocalInputValue } from './datetime'

// U-04 (PO UAT 05.12.2026): one formatter; local time with an explicit zone; no raw ISO; 1970 is no date.
describe('datetime presentation', () => {
  it('shows a server instant in Turkish local time with the TSİ label', () => {
    expect(formatInstant('2026-12-05T17:36:18.4154125+00:00', { locale: 'tr', timeZone: 'Europe/Istanbul' })).toBe('05.12.2026 20:36 TSİ')
    expect(formatInstant('2026-12-05T11:30:41.5830463+00:00', { locale: 'tr', timeZone: 'Europe/Istanbul' })).toBe('05.12.2026 14:30 TSİ')
  })
  it('labels UTC explicitly when UTC is requested', () => {
    expect(formatInstant('2026-12-05T17:36:00Z', { locale: 'tr', utc: true })).toBe('05.12.2026 17:36 UTC')
  })
  it('never shows the epoch placeholder, an empty or an unparsable value as a date', () => {
    for (const value of ['1970-01-01T00:00:00+00:00', '', null, undefined, 'not a date', '2026-12-05']) expect(formatInstant(value as string, { locale: 'tr' })).toBe('—')
    expect(parseInstant('1970-01-01T00:00:00Z')).toBeNull()
  })
  it('formats calendar days without shifting them by the zone', () => {
    expect(formatDay('2026-12-05', { locale: 'tr' })).toBe('05.12.2026')
    expect(formatDay('1970-01-01', { locale: 'tr' })).toBe('01.01.1970')
    // QA-036: English never reads 12/08/2026 (which day?); the month is a word.
    expect(formatDay('2026-12-08', { locale: 'en' })).toBe('08 Dec 2026')
    expect(formatInstant('2026-12-08T17:36:00Z', { locale: 'en', utc: true })).toBe('08 Dec 2026 17:36 UTC')
  })
  it('replaces instants embedded in text', () => {
    expect(formatDatesInText('saved 2026-12-05T17:36:00Z ok', { locale: 'tr', timeZone: 'Europe/Istanbul' })).toBe('saved 05.12.2026 20:36 TSİ ok')
  })
  it('converts a local picker value to UTC and back', () => {
    expect(fromLocalInputValue('2026-12-06T06:00', 'Europe/Istanbul')).toBe('2026-12-06T03:00:00Z')
    expect(toLocalInputValue('2026-12-06T03:00:00Z', 'Europe/Istanbul')).toBe('2026-12-06T06:00')
    expect(fromLocalInputValue('2026-03-29T02:30', 'Europe/Berlin')).toBeNull() // skipped by the DST change
    expect(fromLocalInputValue('', 'Europe/Istanbul')).toBeNull()
  })
})
