import { readdirSync, readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { expect, it } from 'vitest'

// PO6-C (PO UAT 23.12.2026): jsdom applies no cascade, so these guard the stylesheet rules behind the layout findings of the report.
// The browser measurement is re-checked on UAT.
const here = dirname(fileURLToPath(import.meta.url)), src = join(here, '..')
const read = (path: string) => readFileSync(join(here, path), 'utf8')
const cssFiles = (dir: string): string[] => readdirSync(dir, { withFileTypes: true }).flatMap(entry => {
  const path = join(dir, entry.name)
  return entry.isDirectory() ? (entry.name === 'node_modules' ? [] : cssFiles(path)) : entry.name.endsWith('.css') ? [path] : []
})

it('never colours an unknown, missing or out-of-scope state with the positive or link colour on any screen', () => {
  const bad: string[] = []
  for (const file of cssFiles(src)) {
    const css = readFileSync(file, 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')
    for (const [, selector, body] of css.matchAll(/([^{}]+)\{([^{}]*)\}/g))
      if (/UNKNOWN|NOT_COLLECTED|NO_DATA|OUT_OF_SCOPE|UNAVAILABLE|tone="unknown"|\bunknown\b/i.test(selector) && !/:not\(/.test(selector.replace(/:not\(\[data-state="VALUE"\]\)/g, ''))
        && /(^|;|\s)(color|background(-color)?|border-color)\s*:[^;]*var\(--(success|primary)\b/.test(body)) bad.push(`${file.slice(src.length)}: ${selector.trim()}`)
  }
  expect(bad).toEqual([])
})

it('gives a fleet matrix cell or bar without a value the unknown colour, also when it is a link', () => {
  expect(read('analytics.css')).toContain('.analytics-table td[data-state]:not([data-state="VALUE"]) [data-slot="button"], .analytics-bars li[data-state]:not([data-state="VALUE"]) .analytics-bar-value { color:var(--unknown-text); }')
})

it('keeps the add amount button of a record book at its own height', () => {
  const css = read('hr.css')
  expect(css).toContain('.hr-form form > fieldset[data-field="amounts"]:not(.enterprise-form-grid) > [data-slot="button"] { align-self: start; justify-self: start; }')
})

it('wraps the grid commands as one group at the end of the toolbar line', () => {
  expect(read('operation-grid.css')).toContain('@media (min-width: 641px) { .enterprise-shell .data-table__toolbar { justify-content: flex-end; } }')
  // The spacer takes the free space of its line, so the line of the filters is not moved.
  expect(read('../components/patterns/patterns.css')).toMatch(/\.data-table__toolbar > \.data-table__toolbar-spacer \{ flex: 1 1 0;/)
})

it('cuts long job numbers with an ellipsis and wraps audit correlation ids whole instead of overflowing', () => {
  expect(read('tug.css')).toMatch(/\.tug-job-number \{[^}]*text-overflow: ellipsis[^}]*white-space: nowrap/)
  // PO6-D (integration 24.12) supersedes the PO6-C ellipsis: the id is shown whole, wrapped inside its column, with a copy button; the title still carries it.
  expect(read('audit-enterprise.css')).toMatch(/\.audit-correlation \{[^}]*white-space:normal[^}]*overflow-wrap:anywhere/)
})

it('lets the company rule detail shrink to the page instead of scrolling sideways', () => {
  const css = read('hr.css')
  expect(css).toContain('.parameter-cards[data-testid="company-rule-detail"] { grid-template-columns: minmax(0, 1fr); min-inline-size: 0; }')
  expect(css).toMatch(/company-rule-detail"\] :is\([^)]*li[^)]*\) \{ overflow-wrap: anywhere/)
})
