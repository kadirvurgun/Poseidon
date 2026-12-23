import { describe, expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { attributeValues, canonicalNumber, evaluateFields, missingValues, referableFields, type AttributeValues, type ConditionalField, type FieldState } from './dynamic-field-conditions'

// UAT3-DYNFIELD-CONDITIONS-20261207: the same cases as tests/Poseidon.Domain.Tests/DynamicFieldConditionTests.cs, so the live form and the
// server's submission gate agree on every state.
type SharedCase = { id: string; description: string; fields: ConditionalField[]; values: Record<string, string | null>; expected: Record<string, FieldState>; missing: string[]
  recordType?: string; attributes?: AttributeValues }
// Read at run time: the web image copies only frontend/, so a static import of a repository contract would break its tsc -b.
const shared = JSON.parse(readFileSync(resolve(__dirname, '../../../contracts/dynamic-field-conditions.cases.v1.json'), 'utf8')) as { version: number; cases: SharedCase[] }
const cases = shared.cases

describe('dynamic field conditions (shared cases)', () => {
  it('loads the shared case file', () => { expect(cases.length).toBeGreaterThanOrEqual(20) })
  it.each(cases.map(c => [c.id, c] as const))('%s', (_, c) => {
    const states = evaluateFields(c.fields, c.values, c.attributes)
    for (const [key, expected] of Object.entries(c.expected)) expect({ key, ...states[key] }).toEqual({ key, ...expected })
    expect(missingValues(c.fields, c.values, c.attributes)).toEqual(c.missing)
  })
})

describe('dynamic field conditions (client helpers)', () => {
  it('covers record attributes in the shared cases (UAT4-FIELDS-ATTR)', () => { expect(cases.filter(c => c.attributes || c.recordType).length).toBeGreaterThanOrEqual(8) })
  it('builds attribute values from the live form and keeps unanswered as null', () => {
    const registry = [{ key: 'type', type: 'LOOKUP', listCode: 'SYS_MOC_TYPES' }, { key: 'temporary', type: 'BOOLEAN', listCode: null }]
    expect(attributeValues(registry, { type: 'SOFTWARE' })).toEqual({ type: { type: 'LOOKUP', value: 'SOFTWARE' }, temporary: { type: 'BOOLEAN', value: null } })
  })
  it('compares numbers by value', () => {
    expect(canonicalNumber('+01.50')).toBe('1.5')
    expect(canonicalNumber('-0')).toBe('0')
    expect(canonicalNumber('-.5')).toBe('-0.5')
    expect(canonicalNumber('1,5')).toBeNull()
  })
  it('offers only fields that do not already depend on the edited one', () => {
    const f = (key: string, visibleWhen: ConditionalField['visibleWhen'] = null, active = true): ConditionalField =>
      ({ key, type: 'TEXT', required: false, active, order: 0, visibleWhen, requiredWhen: null })
    const on = (field: string) => ({ match: 'ALL' as const, clauses: [{ field, operator: 'FILLED' as const, values: null }] })
    const fields = [f('fa'), f('fb', on('fa')), f('fc', on('fb')), f('fd', null, false)]
    expect(referableFields(fields, 'fa').map(x => x.key)).toEqual([])
    expect(referableFields(fields, 'fc').map(x => x.key)).toEqual(['fa', 'fb'])
  })
})
