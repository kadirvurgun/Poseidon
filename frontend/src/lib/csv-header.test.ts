import { describe, expect, it } from 'vitest'
import { csvCells, localizeCsvHeader, localizeCsvHeaderText } from './csv-header'

// UAT3 B-12: the CSV header uses the screen's column names; the rows are untouched.
describe('localized CSV header', () => {
  const labels: Record<string, string> = { vesselCode: 'Gemi kodu', imo: 'IMO no', flag: 'Bayrak "devleti"', count: '=Adet' }
  const label = (c: string) => labels[c] ?? c
  it('replaces only the header row and keeps the rows as written', () => {
    const text = '\uFEFF"vesselCode","imo","flag"\r\n"FIC-1","9999999","TR"\r\n'
    expect(localizeCsvHeaderText(text, label)).toBe('\uFEFF"Gemi kodu","IMO no","Bayrak ""devleti"""\r\n"FIC-1","9999999","TR"\r\n')
  })
  it('neutralises a formula-like label and reads quoted commas', () => {
    expect(localizeCsvHeaderText('"count"\n"1"\n', label)).toBe('\uFEFF"\'=Adet"\n"1"\n')
    expect(csvCells('"a,b","c""d",e')).toEqual(['a,b', 'c"d', 'e'])
  })
  it('works on a downloaded blob', async () => {
    const blob = await localizeCsvHeader(new Blob(['"imo"\r\n"1"\r\n'], { type: 'text/csv' }), label)
    expect((await blob.text()).replace('\uFEFF', '')).toBe('"IMO no"\r\n"1"\r\n')
  })
})
