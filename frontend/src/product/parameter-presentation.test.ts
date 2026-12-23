import { describe, expect, it } from 'vitest'
import { documentTitle, parameterTitle, selectorLabel } from './parameter-presentation'
import { presentText } from '../lib/present-value'
import { syntheticText } from '../lib/synthetic-text'

// U-06/U-08 (PO UAT 05.12.2026): business words instead of analysis file names, keys and English test labels.
describe('business presentation of technical values', () => {
  it('turns an analysis file name into a readable title', () => {
    expect(documentTitle('58.02_POSEIDON_Kontrollu_Dokuman_ve_Kanit_Yonetimi_Tam_Analiz_TR_Rev4(1).docx')).toBe('Kontrollü Doküman ve Kanıt Yönetimi')
    expect(documentTitle(null)).toBeNull()
  })
  it('names selectors and keys without raw field names', () => {
    expect(selectorLabel('jurisdictionId', 'tr')).toBe('Yetki alanı')
    expect(selectorLabel('recordClass', 'tr')).toBe('Kayıt sınıfı')
    expect(selectorLabel('stockAccountId', 'tr')).toBe('Stock account')
    expect(parameterTitle('retention.policy_ref')).toBe('Policy ref')
  })
  it('translates legacy fictional seed titles and keeps the fictional mark', () => {
    expect(syntheticText('FICTIONAL training source — unverified', 'tr')).toBe('KURGUSAL eğitim kaynağı — doğrulanmamış')
    expect(syntheticText('FICTIONAL incomplete Control draft', 'tr')).toBe('KURGUSAL eksik kontrol taslağı')
    expect(syntheticText('FICTIONAL equipment export', 'tr')).toBe('KURGUSAL equipment export')
    expect(syntheticText('FICTIONAL-FILE-OUT', 'tr')).toBe('FICTIONAL-FILE-OUT')
    expect(presentText('2026-12-05T17:36:00Z', 'tr')).toMatch(/^05\.12\.2026 /)
    expect(presentText('OWNER_MISSING', 'tr')).toBe('Sorumlu atanmamış')
    expect(presentText('ordinary text', 'tr')).toBe('ordinary text')
  })
})
