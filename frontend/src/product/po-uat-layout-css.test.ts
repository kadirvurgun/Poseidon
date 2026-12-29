import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { expect, it } from 'vitest'

// PO UAT 23.12.2026: jsdom applies no cascade, so these guard the stylesheet rules; the measured layout is checked by
// tests/Poseidon.Browser.Tests/specs/copilot-panel-layout.spec.ts.
const here = dirname(fileURLToPath(import.meta.url))
const read = (path: string) => readFileSync(join(here, path), 'utf8')

it('lays the assistant panel over the content instead of pushing the page aside (QA-028)', () => {
  const css = read('copilot-chat.css')
  // QA-028 (UAT 29.12.2026): making room for the panel squeezed the page to ~610 px; the panel is a fixed overlay under the top bar.
  expect(css).not.toMatch(/data-copilot-open\] \.product-shell \{ padding-right/)
  expect(css).toMatch(/\.copilot-drawer \{\s*position: fixed;[^}]*top: var\(--shell-sticky-offset, 0px\)/)
  // The person menu still comes above the panel while it is in use (PO6-A).
  expect(css).toContain(':has(.user-menu[data-open])) { z-index: 56; }')
})

it('centres a checkbox filter on the line of the filter chips', () => {
  const css = read('app-shell.css')
  expect(css).toMatch(/\.enterprise-shell \.erp-filter-chips \{ display: flex; flex-wrap: wrap; align-items: center;/)
  expect(css).toMatch(/\.enterprise-shell \.erp-filter-chips > label \{ display: inline-flex; align-items: center;/)
})
