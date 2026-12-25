import { readFileSync, readdirSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'
import { permissionDescription, permissionKnown, permissionModuleName, permissionName } from './permission-text'

// PO6-B (PO UAT 23.12.2026, user administration): every permission the server knows has a translated name and a
// one-sentence description in all 17 catalogs, so the editor never falls back to the raw code or "no description".
const here = dirname(fileURLToPath(import.meta.url))
const identity = readFileSync(join(here, '../../../backend/Poseidon.Api/FoundationIdentity.cs'), 'utf8')
const block = identity.slice(identity.indexOf('KnownPermissions'), identity.indexOf('];', identity.indexOf('KnownPermissions')))
const codes = [...block.matchAll(/"([a-z0-9_]+(?:\.[a-z0-9_]+)+)"/g)].map(m => m[1])
const messages = join(here, '../i18n/messages')
const catalogs = readdirSync(messages).filter(f => f.endsWith('.json')).map(f => [f, JSON.parse(readFileSync(join(messages, f), 'utf8')).copies] as const)
const key = (code: string) => code.replace(/\./g, '-')

describe('permission names and descriptions', () => {
  it('reads the server catalogue of permissions', () => {
    expect(codes.length).toBeGreaterThan(400)
    expect(new Set(codes).size).toBe(codes.length)
  })

  it('names and describes every server permission and every module in every catalog', () => {
    expect(catalogs).toHaveLength(17)
    const modules = [...new Set(codes.map(c => c.split('.')[0]))]
    for (const [file, copies] of catalogs) {
      const missing = codes.filter(c => !copies.PermissionName_copy?.[key(c)]?.trim() || !copies.PermissionDescription_copy?.[key(c)]?.trim())
      expect(missing, file).toEqual([])
      expect(modules.filter(m => !copies.PermissionModule_copy?.[m]?.trim()), file).toEqual([])
    }
  })

  it('gives the reader a name and a sentence, never the code', () => {
    expect(permissionKnown('departure.decide')).toBe(true)
    expect(permissionName('departure.decide', 'en')).toBe('Decide departure')
    expect(permissionName('departure.decide', 'tr')).not.toContain('departure')
    expect(permissionDescription('departure.decide', 'en')).toMatch(/\w+ \w+ \w+/)
    expect(permissionModuleName('departure', 'en')).not.toBe('departure')
    // A code this client does not know yet is spelled out as words and has no invented description.
    expect(permissionName('future_module.read_all', 'en')).toBe('Future module read all')
    expect(permissionDescription('future_module.read_all', 'en')).toBeNull()
  })
})
