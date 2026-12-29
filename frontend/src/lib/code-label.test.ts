import { describe, expect, it } from 'vitest'
import { codeLabel, codeText, knownCodeOr, looksLikeCode, normalizeCode } from './code-label'
import { locales } from '../i18n'
import { hasPresentationText } from '../i18n/presentation'

// U-05 (PO UAT 05.12.2026): codes from the UAT report read as business words in Turkish; unknown codes are marked.
const reported = ['OWNER_MISSING', 'REQUIREMENT_LINK_MISSING', 'FREQUENCY_UNSPECIFIED', 'EVIDENCE_POLICY_MISSING', 'VERIFICATION_POLICY_MISSING', 'CRITICALITY_UNKNOWN',
  'AUTHORITATIVE_EVALUATION_UNAVAILABLE', 'NO_QUALIFIED_RULE', 'QUALIFIED_EVALUATION_UNAVAILABLE', 'REVISION_REF', 'ENUM_SET', 'UUID_LIST', 'RELEASE', 'HOLD', 'DENY', 'GO', 'NO_GO',
  'CREW_MEMBER_REVIEW_REQUIRED', 'DATA_TRUST_ORPHAN', 'Winch:EquipmentRoleMissing', 'TowHook:EquipmentRoleMissing', 'MaintenancePlan r1', 'MissingProvenance', 'OTHER', 'CEL', 'KEL', 'HOUR',
  'MAINTENANCE', 'HOT_WORK', 'SHIP', 'TUG']
describe('code dictionary', () => {
  it('knows every code named in the UAT report, in Turkish', () => {
    for (const code of reported) { const value = codeText(code, 'tr'); expect(value.known, code).toBe(true); expect(value.label).not.toContain('_') }
    expect(codeText('Winch:EquipmentRoleMissing', 'tr').label).toBe('Çekme vinci: Ekipman kaydı tanımlı değil')
    expect(codeText('MaintenancePlan r1', 'tr').label).toBe('Bakım planı · rev. 1')
    expect(codeText('HOT_WORK', 'tr').label).toBe('Sıcak çalışma')
  })
  it('has every code in all 17 languages', () => {
    for (const locale of locales) for (const code of reported.filter(c => !c.includes(':') && !c.includes(' '))) expect(hasPresentationText('codes.' + normalizeCode(code), locale), `${locale}/${code}`).toBe(true)
  })
  // QA-017 (UAT 29.12.2026): an unknown code reads as its own words, still marked unknown; a value without words keeps the sentence.
  it('marks an unknown code and shows it as its own words instead of a sentence that says nothing', () => {
    expect(codeText('SOME_NEW_CODE', 'tr')).toEqual({ code: 'SOME_NEW_CODE', label: 'Some new code', known: false })
    expect(codeLabel('SOME_NEW_CODE', 'tr')).toBe('Some new code')
    expect(codeText('UatRecords', 'en').label).toBe('UAT records')
    expect(codeText('ROLE_NOT_COVERED:CHIEF_ENGINEER', 'tr').label).toBe('Bu rol için UAT koşusu yok: Başmühendis')
    expect(codeText('DeferredSource', 'tr')).toEqual({ code: 'DeferredSource', label: 'Kaynak henüz bağlanmadı (ertelendi)', known: true })
    expect(codeLabel('#42', 'tr')).toBe('Bu kod için açıklama yok (#42)')
    expect(knownCodeOr('Free text', 'tr')).toBe('Free text')
  })
  it('recognises code-shaped text only', () => {
    expect(looksLikeCode('OWNER_MISSING')).toBe(true)
    expect(looksLikeCode('Winch:EquipmentRoleMissing')).toBe(true)
    expect(looksLikeCode('Ana makine')).toBe(false)
    expect(looksLikeCode('DEMO-TUG')).toBe(false)
  })
})
