import { beforeEach, expect, it } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { positionLabel, readablePositions } from './position-label'

// PO6-D (PO UAT 23.12.2026): position codes such as ABLE_SEAFARER_DECK are shown by their readable name in the reader's language.
beforeEach(async () => { await changeAppLanguage('en', false) })

it('names a known position code and an English rank, and keeps an unknown code as written', async () => {
  expect(positionLabel('ABLE_SEAFARER_DECK', 'en')).toBe('Able Seafarer Deck')
  await changeAppLanguage('tr', false)
  expect(positionLabel('ABLE_SEAFARER_DECK', 'tr')).toBe('Usta gemici (güverte)')
  expect(positionLabel('Chief Officer', 'tr')).toBe('Birinci zabit')
  expect(positionLabel('CUSTOM_POSITION_X', 'tr')).toBeNull()
})

it('rewrites only the position parts of a person label and shows the same name once', async () => {
  await changeAppLanguage('tr', false)
  expect(readablePositions('FICTIONAL Seafarer · ABLE_SEAFARER_DECK · Able Seafarer Deck · 2026-11-01', 'tr')).toBe('FICTIONAL Seafarer · Usta gemici (güverte) · 2026-11-01')
  expect(readablePositions('FICTIONAL Person · CUSTOM_POSITION_X', 'tr')).toBe('FICTIONAL Person · CUSTOM_POSITION_X')
})
