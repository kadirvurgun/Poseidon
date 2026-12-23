import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { expect, it } from 'vitest'

// PO UAT 23.12.2026: jsdom applies no cascade, so these guard the stylesheet rules; the measured layout is checked by
// tests/Poseidon.Browser.Tests/specs/copilot-panel-layout.spec.ts.
const here = dirname(fileURLToPath(import.meta.url))
const read = (path: string) => readFileSync(join(here, path), 'utf8')

it('runs the assistant panel from the top of the viewport wherever the shell makes room for it', () => {
  const css = read('copilot-chat.css')
  expect(css).toMatch(/@media \(min-width: 1100px\) \{ html\[data-copilot-open\] \.product-shell \{ padding-right: min\(420px, 100vw\); \} \}/)
  expect(css).toMatch(/@media \(min-width: 1100px\) \{ html:has\(\.product-shell\) \.copilot-drawer \{ top: 0; \} \}/)
  // The person menu still comes above the panel while it is in use (PO6-A).
  expect(css).toContain(':has(.user-menu[data-open])) { z-index: 56; }')
})

it('centres a checkbox filter on the line of the filter chips', () => {
  const css = read('app-shell.css')
  expect(css).toMatch(/\.enterprise-shell \.erp-filter-chips \{ display: flex; flex-wrap: wrap; align-items: center;/)
  expect(css).toMatch(/\.enterprise-shell \.erp-filter-chips > label \{ display: inline-flex; align-items: center;/)
})
