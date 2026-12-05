import { afterEach, describe, expect, it } from 'vitest'
import { appearanceKey, getAppearance, hasPersonalAppearance, resetToTenantAppearance, setAppearance, setTenantDefaultAppearance } from './appearance-store'

// v6 system-branding: the tenant default applies until a person makes their own appearance choice in this browser.
describe('tenant default appearance', () => {
  afterEach(() => { window.localStorage.clear(); setTenantDefaultAppearance(null) })

  it('applies the tenant default without a personal choice', () => {
    window.localStorage.clear()
    setTenantDefaultAppearance({ mode: 'dark', palette: 'ocean' })
    expect(hasPersonalAppearance()).toBe(false)
    expect(getAppearance()).toMatchObject({ mode: 'dark', palette: 'ocean' })
    expect(document.documentElement.dataset.palette).toBe('ocean')
  })

  it('lets the personal choice win and returns to the tenant default on request', () => {
    setAppearance({ mode: 'light', palette: 'emerald' })
    setTenantDefaultAppearance({ mode: 'dark', palette: 'ocean' })
    expect(getAppearance()).toMatchObject({ mode: 'light', palette: 'emerald' })
    resetToTenantAppearance()
    expect(window.localStorage.getItem(appearanceKey)).toBeNull()
    expect(getAppearance()).toMatchObject({ mode: 'dark', palette: 'ocean' })
  })
})
