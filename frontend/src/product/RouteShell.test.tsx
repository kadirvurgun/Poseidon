import { render } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { appRouteElement, matchAppRoute } from '../App'
import { analysisScreens } from './route-catalog'
import { missingRoutes } from './route-aliases'
import { settleAppRoute } from './route-registry'

// DESIGN-D4 / design-d2 finding: a page rendered without the shared `.product-shell .enterprise-shell` wrapper stacks the
// menu above the page and loses the layout and U-12 table rules. Every /app screen that opens a page is mounted here (no
// server: every request stays pending) and its top bar and menu must sit inside one shell wrapper.
const vessel = 'd1a00000-0000-4000-8000-000000000001'
function address(id: string): string | null {
  const { href, result } = settleAppRoute(`/app/${id}?vessel=${vessel}`)
  if (result.kind === 'screen') return href
  if (result.kind === 'pick-vessel') return settleAppRoute(result.target.replace('{vessel}', vessel)).href
  return null
}
const pages = analysisScreens.map(([id]) => id).filter(id => !Object.hasOwn(missingRoutes, id)).map(id => [id, address(id)] as const)

describe('every /app screen renders inside the shared shell', () => {
  it('covers the opened analysis screens', () => {
    expect(pages.length).toBeGreaterThan(200)
    for (const [id, href] of pages) { expect(href, id).not.toBeNull(); expect(matchAppRoute(href!.split('?')[0]), id).not.toBeNull() }
  })

  it.each(pages)('%s', (_id, href) => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})))
    window.history.replaceState(null, '', href!)
    const element = appRouteElement(window.location.pathname)
    expect(element).not.toBeNull()
    const { container } = render(element!)
    const header = container.querySelector('header.enterprise-topbar')
    const menu = container.querySelector('#workspace-navigation')
    expect(header, 'top bar').not.toBeNull()
    expect(menu, 'menu').not.toBeNull()
    const shell = header!.closest('.product-shell.enterprise-shell')
    expect(shell, 'shell wrapper').not.toBeNull()
    expect(menu!.closest('.product-shell.enterprise-shell')).toBe(shell)
    expect(shell!.querySelector('main')).not.toBeNull()
  }, 20000)
})
