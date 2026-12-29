import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { locales } from '../i18n'
import { localizedText } from '../i18n/messages'
import { hasPresentationText } from '../i18n/presentation'
import { codeText, codeWord, compositeCodeWord } from './code-label'
import { crewRoleText } from './crew-role'
import { planTopic, scenarioSourceTexts, scenarioText, seedText } from './seed-text'
import { presentTitle } from './synthetic-text'
import { commandTitles } from '../product/CommandDashboardWorkspace'
import { menuPages } from '../product/menu-v2'
import { render, screen } from '@testing-library/react'
import { JobNumber } from '../product/TugJobNumber'

// PO6-C (PO UAT 23.12.2026): raw codes and English text on the screens. These guard the shared code->label layer, the catalog of the
// synthetic example rule texts and the plan/scenario texts the server keeps in English, and the page titles that differed from the menu.
const backend = (file: string) => readFileSync(resolve(process.cwd(), '../backend', file), 'utf8')
const nonEnglish = locales.filter(l => l !== 'en' && l !== 'en-GB')

// The example rule texts written by CompanyRuleFixtures.cs (titles, check/new items, evidence controls, basis) and the MOC impact questions.
function fixtureTexts(): string[] {
  const src = backend('Poseidon.Persistence/Seeding/CompanyRuleFixtures.cs'), policy = backend('Poseidon.Domain/CompanyRulePolicy.cs')
  const out = new Set<string>()
  for (const m of src.matchAll(/Title = "([^"]+)"/g)) out.add(m[1])
  for (const m of src.matchAll(/(?:Check|new)\("[A-Z0-9_-]+", "([^"]+)"/g)) out.add(m[1])
  for (const m of src.matchAll(/null, null, null, "([^"]+)"\)/g)) out.add(m[1])
  const basis = /const string Basis = "([^"]+)"/.exec(src); if (basis) out.add(basis[1])
  for (const area of /MocAreas = \[([^\]]+)\]/.exec(policy)![1].match(/"([A-Z_]+)"/g)!.map(x => x.slice(1, -1))) out.add(`Does the change affect this area: ${area.toLowerCase()}?`)
  return [...out].filter(s => /[a-z]{3}/.test(s))
}

describe('synthetic example rule texts', () => {
  it('translates every English example text of the rule fixtures in all 17 languages', () => {
    const texts = fixtureTexts(), missing: string[] = []
    expect(texts.length).toBeGreaterThan(100)
    for (const text of texts) for (const locale of nonEnglish) if (seedText(text, locale) === text) missing.push(`${locale}: ${text}`)
    expect(missing).toEqual([])
  })
  it('shows the MOC questions and rule titles in the reader language and keeps other texts as written', () => {
    expect(seedText('Does the change affect this area: permits?', 'tr')).toBe('Değişiklik şu alanı etkiliyor mu: izinler?')
    expect(seedText('Does the change affect this area: permits?', 'en')).toBe('Does the change affect this area: permits?')
    expect(seedText('A rule my company wrote itself', 'tr')).toBe('A rule my company wrote itself')
    expect(seedText(null, 'tr')).toBeNull()
    // The fictional mark stays visible in the translation.
    expect(seedText('FICTIONAL impact questions', 'tr')).toMatch(/^KURGUSAL/)
    // presentTitle no longer translates a title only because it equals an example text; rule screens call seedText themselves.
    expect(presentTitle('Safety performance')).toBe('Safety performance')
  })
})

describe('regulatory plan topics and UAT scenarios', () => {
  it('translates every regulatory plan topic by id and keeps an unknown id as stored', () => {
    const ids = [...backend('Poseidon.Domain/RegulatoryPlan.cs').matchAll(/new\("([A-Z0-9.-]+)", "SRC-[^"]+", (?:"[^"]*"|null), (?:"[^"]*"|null), "[^"]*", "([^"]+)"/g)].map(m => [m[1], m[2]] as const)
    expect(ids.length).toBeGreaterThan(50)
    // A topic can be the same word in a language; each id has its own entry in every language and Turkish differs from the stored English.
    for (const [id] of ids) {
      for (const locale of locales) expect(hasPresentationText('regPlan.' + id.replace(/\./g, '_'), locale), `${locale}/${id}`).toBe(true)
    }
    // Topics that are only an instrument name ("IX ISM") read the same; the worded ones are Turkish.
    expect(ids.filter(([id, topic]) => planTopic(id, topic, 'tr') !== topic).length).toBeGreaterThan(ids.length * 0.8)
    expect(planTopic('NEW-1', 'New topic', 'tr')).toBe('New topic')
    expect(planTopic(ids[0][0], 'A changed topic', 'tr')).toBe('A changed topic')
  })
  it('translates the journey and pass proof of every role UAT scenario', () => {
    const scenarios = [...backend('Poseidon.Domain/PilotGateEngine.cs').matchAll(/"([ST]-UAT-\d+)", \w+, "([^"]+)", "([^"]+)"/g)]
    expect(scenarios.length).toBe(16)
    for (const [, id, journey, proof] of scenarios) {
      for (const locale of locales) for (const field of ['journey', 'passProof']) expect(hasPresentationText(`uatScenario.${id.replace(/-/g, '_')}.${field}`, locale), `${locale}/${id}`).toBe(true)
      expect(scenarioText(id, 'journey', journey, 'tr'), id).not.toBe(journey)
      expect(scenarioText(id, 'passProof', proof, 'tr'), id).not.toBe(proof)
    }
    expect(scenarioText('X-UAT-99', 'journey', 'Stored', 'tr')).toBe('Stored')
    // The known source texts are the ones the server writes; a changed scenario text is shown as stored until it is translated again.
    expect(Object.fromEntries(scenarios.map(([, id, journey, proof]) => [id, [journey, proof]]))).toEqual(scenarioSourceTexts)
    expect(scenarioText('S-UAT-01', 'passProof', 'A changed pass proof', 'tr')).toBe('A changed pass proof')
  })
})

describe('shared code words', () => {
  it('words a known code, a code without a label and plain text', () => {
    expect(codeWord('MAINTENANCE_REVIEW_REQUIRED', 'tr')).toBe('Bakım incelemesi gerekli')
    // QA-017: an unknown code reads as its own words, marked unknown, and the code itself is kept for the tooltip.
    expect(codeWord('SOME_FUTURE_CODE', 'tr')).toBe('Some future code')
    expect(codeWord('SOME_FUTURE_CODE', 'tr')).not.toBe('SOME_FUTURE_CODE')
    expect(codeText('SOME_FUTURE_CODE', 'tr')).toEqual({ code: 'SOME_FUTURE_CODE', label: 'Some future code', known: false })
    expect(codeWord('Plain words', 'tr')).toBe('Plain words')
    expect(compositeCodeWord('DATE_EXPLICIT+CLOCK', 'tr')).toBe('Tarih notta belirtilmiş + Saat bilgisi nottan alındı')
  })
  it('words a crew position, falls back to the rank and never shows the raw position code', () => {
    expect(crewRoleText('ABLE_SEAFARER_DECK', null, 'tr')).toBe('Usta gemici')
    expect(crewRoleText('TUG_ENGINEER', 'Chief Engineer', 'tr')).toBe('Römorkör mühendisi · Başmühendis')
    expect(crewRoleText('TUG_ENGINEER', 'Chief Engineer', 'en')).not.toMatch(/TUG_ENGINEER/)
    // A company's own position code without a word is never shown bare.
    expect(crewRoleText('OWN_POSITION_X', null, 'tr')).not.toBe('OWN_POSITION_X')
    expect(crewRoleText('OWN_POSITION_X', 'Bosun', 'tr')).toBe('Bosun')
  })
})

describe('copy of the pages named in the report', () => {
  const catalog = (locale: string) => JSON.parse(readFileSync(resolve(process.cwd(), `src/i18n/messages/${locale}.json`), 'utf8')).copies as Record<string, Record<string, string>>
  const registry = Object.fromEntries(locales.map(l => [l, catalog(l).VesselRegistryWorkspace_tsx_copy])), hr = Object.fromEntries(locales.map(l => [l, catalog(l).HrTalent_tsx_copy]))
  it('names the two ship type columns of the vessel registry differently in every language', () => {
    for (const locale of locales) expect(registry[locale].colType, locale).not.toBe(registry[locale].colVesselType)
  })
  it('does not show an address parameter in the training plan hint', () => {
    for (const locale of locales) expect(hr[locale].gapText_NotRequested, locale).not.toMatch(/\?vessel=/)
    for (const locale of nonEnglish) expect(hr[locale].gapText_NotRequested, locale).not.toBe(hr.en.gapText_NotRequested)
  })
  it('titles the inbox and vessel workspace pages with the words of their menu entry', () => {
    const menuLabel = (page: string) => menuPages.find(p => p.id === page)!.label
    expect(commandTitles['mobile-task-center']).toBe(menuLabel('inbox'))
    expect(commandTitles['my-vessel']).toBe(menuLabel('vessel-workspace'))
    expect(localizedText('tr', commandTitles['mobile-task-center'])).toBe('Gelen kutum')
  })
})

describe('long tug job numbers', () => {
  it('keeps the whole job number as text and title while the cell cuts it on screen', () => {
    const value = 'RMK-SYN-FICTIONAL-HARBOUR-TUGL-3a1b2c4d5'
    render(<JobNumber value={value}/>)
    const shown = screen.getByText(value)
    expect(shown).toHaveAttribute('title', value)
    expect(shown).toHaveClass('tug-job-number')
  })
})
