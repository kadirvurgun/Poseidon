import { beforeEach, describe, expect, it } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { codeLabel } from './code-label'
import { personLabel } from './person-label'

// UAT2-DEFS-20261207 (PO E2E): names instead of identifiers, business words instead of raw codes. Synthetic values only.
beforeEach(async () => { await changeAppLanguage('tr', false) })
const id = '95bc8b5b-1111-4222-8333-444455556666'

describe('personLabel', () => {
  it('shows the name the server sends and never the identifier', () => {
    expect(personLabel({ id, displayName: 'Örnek Kişi', nameState: 'Visible' })).toBe('Örnek Kişi')
  })
  it('says "Siz" for the signed-in person', () => {
    expect(personLabel(id, { self: id.toUpperCase() })).toBe('Siz')
  })
  it('keeps a hidden name hidden', () => {
    expect(personLabel({ id, displayName: null, nameState: 'Restricted' })).toBe('Adı gizli kişi')
  })
  it('falls back to a plain sentence plus a short reference only when no name exists', () => {
    expect(personLabel(id)).toBe('Adı tanımsız kişi · 95bc8b5b')
    expect(personLabel(id, { fallbackLabel: 'Kaptan' })).toBe('Kaptan · 95bc8b5b')
    expect(personLabel(null)).toBe('Adı tanımsız kişi')
  })
})

describe('raw codes from the PO E2E report', () => {
  it('reads as Turkish business words', () => {
    expect(codeLabel('control_missing', 'tr')).toBe('Kontrol eksik')
    expect(codeLabel('UNSAFE_ACT', 'tr')).toBe('Emniyetsiz davranış')
    expect(codeLabel('Underway', 'tr')).toBe('Seyirde')
    expect(codeLabel('Moored', 'tr')).toBe('Bağlı (rıhtımda)')
    expect(codeLabel('SeverityPolicyUnconfigured', 'tr')).toBe('Şiddet politikası tanımlanmamış')
    expect(codeLabel('daily.deck.review', 'tr')).toBe('Güverte günlüğü incelemesi')
    expect(codeLabel('tug-master', 'tr')).toBe('Römorkör kaptanı')
    expect(codeLabel('dpa-hseq', 'en')).toBe('DPA / HSEQ')
    expect(codeLabel('CRITICALITY_NOT_ASSESSED', 'en')).toBe('Criticality not assessed')
  })
})
