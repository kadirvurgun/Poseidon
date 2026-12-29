import { readFileSync, readdirSync, statSync } from 'node:fs'
import { dirname, join, relative } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'

// QA-049..053 (UAT 29.12.2026): one shipped font family and the type scale of the UAT report §6. jsdom applies no cascade, so these
// guard the stylesheets themselves.
const src = join(dirname(fileURLToPath(import.meta.url)), '..')
const cssFiles = (dir: string): string[] => readdirSync(dir).flatMap(name => {
  const path = join(dir, name)
  return statSync(path).isDirectory() ? cssFiles(path) : name.endsWith('.css') ? [path] : []
})
const read = (path: string) => readFileSync(join(src, path), 'utf8')
const rootPx = 15 // styles.css :root font-size

describe('type scale', () => {
  it('ships Geist with the app and uses one family, mono only for technical codes', () => {
    const ds = read('design-system.css'), main = read('main.tsx')
    expect(main).toContain("import '@fontsource-variable/geist/wght.css'")
    expect(main).toContain("import '@fontsource-variable/geist-mono/wght.css'")
    expect(ds).toMatch(/--font-sans: "Geist Variable",/)
    expect(ds).toMatch(/--font-mono: "Geist Mono Variable",/)
    expect(ds).not.toMatch(/--font-sans:[^;]*\bInter\b/)
    // QA-053: dates are not drawn in the mono family.
    const shell = read('product/design-shell.css')
    expect(shell).not.toMatch(/:is\([^)]*\btime\b[^)]*\) \{ font-family: var\(--font-mono\)/)
    expect(shell).toMatch(/:is\(time, \.date-text\) \{ font-family: inherit; font-variant-numeric: tabular-nums; \}/)
  })

  it('defines the scale tokens of the report', () => {
    const ds = read('design-system.css')
    for (const [token, value] of [['page-title', 22], ['section', 14], ['body', 13], ['table-header', 12], ['label', 12], ['help', 12], ['button', 13], ['counter', 20]] as const)
      expect(ds, token).toMatch(new RegExp(`--text-${token}: ${value}px;`))
  })

  it('has no font size under 12px and no fractional pixel size in any stylesheet', () => {
    const bad: string[] = []
    for (const path of cssFiles(src)) {
      for (const m of readFileSync(path, 'utf8').matchAll(/font-size\s*:\s*([\d.]+)(px|rem)\b/g)) {
        const px = Number(m[1]) * (m[2] === 'rem' ? rootPx : 1)
        if (px < 12 || !Number.isInteger(px)) bad.push(`${relative(src, path)}: ${m[0]}`)
      }
    }
    expect(bad).toEqual([])
  })

  it('draws dashboard counters at 20px and a missing value at section size', () => {
    expect(read('components/insights/insights.css')).toMatch(/\.kpi-strip-value \{ font-size: var\(--text-counter\);/)
    expect(read('components/insights/insights.css')).toMatch(/\.kpi-strip-cell:not\(\[data-state="value"\]\) \.kpi-strip-value \{[^}]*font-size: var\(--text-section\)/)
  })

  it('makes the record name the one page title of a record detail (QA-050) and the success notice green (QA-039)', () => {
    const shell = read('product/design-shell.css')
    expect(shell).toMatch(/\.operation-record__title, \.tug-request-heading, \.technical-detail-heading\) h2 \{ font-size: var\(--text-page-title\); font-weight: 600;/)
    expect(shell).toMatch(/data-notice="saved"\][^{]*\{[^}]*background: var\(--success-surface\)/)
    expect(read('components/patterns/form-layout.css')).toMatch(/\.record-facts dd \{[^}]*font-size: var\(--text-body\)/)
  })
})
