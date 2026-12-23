import { describe, expect, it } from 'vitest'
import { changeAppLanguage, locales } from '../i18n'
import { localizedText } from '../i18n/messages'
import { menuPlace } from '../product/menu-v2'
import { commandTitles } from '../product/CommandDashboardWorkspace'
import { loadHelpDocument } from './help-content'

// PO UAT: the guide of the mobile task center still carried the former menu name "Mobil görevlerim". The route is the
// landing view of the "Gelen kutum" (My inbox) page, so the menu row, the page header and the guide title are one name.
const key = 'mobile-task-center'

describe('help title of the mobile task center', () => {
  it('is the landing view of the inbox page', () => {
    const place = menuPlace(key)
    expect(place?.page.id).toBe('inbox')
    expect(place?.page.views[0].key).toBe(key)
    expect(commandTitles[key]).toBe(place?.page.label)
  })

  it.each([...locales])('uses the menu and page title in %s', async locale => {
    await changeAppLanguage(locale, false)
    const menuTitle = localizedText(locale, menuPlace(key)!.page.label)
    const { document, fallback } = await loadHelpDocument(locale, key)
    expect(fallback).toBe(false)
    expect(document?.meta.title).toBe(menuTitle)
    expect(localizedText(locale, commandTitles[key])).toBe(menuTitle)
    expect(menuTitle).not.toBe('Mobil görevlerim')
    if (!locale.startsWith('en')) expect(menuTitle, `${locale} still reads the English title`).not.toBe('My inbox')
  })
})
