// UAT3-DYNFIELD-CONDITIONS-20261207 (PO UAT-DYN-02 / AUD-04): the client twin of backend/Poseidon.Domain/DynamicFieldConditions.cs.
// Same closed predicate and the same three-valued table (09.01 §3/§7): EQUALS/NOT_EQUALS/IN with a missing input are UNKNOWN, FILLED/EMPTY are
// decided by the form; a referenced field hidden by its own condition reads as empty; UNKNOWN keeps the field visible and required and marks it
// for review. Both sides run contracts/dynamic-field-conditions.cases.v1.json. The server stays the authority for submission.
export const conditionMatches = ['ALL', 'ANY'] as const
export const conditionOperators = ['EQUALS', 'NOT_EQUALS', 'IN', 'FILLED', 'EMPTY'] as const
export type ConditionOperator = typeof conditionOperators[number]
export type ConditionClause = { field: string; operator: ConditionOperator; values: string[] | null }
export type FieldCondition = { match: typeof conditionMatches[number]; clauses: ConditionClause[] }
export type ConditionalField = { key: string; type: string; required: boolean; active: boolean; order: number; visibleWhen: FieldCondition | null; requiredWhen: FieldCondition | null }
export type FieldState = { visible: boolean; required: boolean; review: boolean; hiddenValue: boolean }
type Tri = 'TRUE' | 'FALSE' | 'UNKNOWN'
// UAT4-FIELDS-ATTR-20261207: a built-in attribute of the host record ("record.<key>"), e.g. the MOC change type. The server sends the per-host registry;
// the form supplies the live values. A null value is an unanswered attribute (UNKNOWN for a comparison); a missing key is not supplied (UNKNOWN).
export const attributePrefix = 'record.'
export type RecordAttribute = { key: string; type: string; listCode: string | null }
export type AttributeValues = Readonly<Record<string, { type: string; value: string | null }>>
export const isAttribute = (field: string) => field.startsWith(attributePrefix)

export const canonicalNumber = (value: string): string | null => {
  let s = value.trim()
  if (!/^[+-]?(\d+\.?\d*|\.\d+)$/.test(s)) return null
  const negative = s.startsWith('-'); s = s.replace(/^[+-]/, '')
  const [wholeRaw, fractionRaw = ''] = s.split('.')
  const whole = wholeRaw.replace(/^0+/, '') || '0', fraction = fractionRaw.replace(/0+$/, '')
  const text = fraction ? `${whole}.${fraction}` : whole
  return negative && text !== '0' ? `-${text}` : text
}
export const sameValue = (type: string, a: string, b: string) => type === 'NUMBER' ? canonicalNumber(a) !== null && canonicalNumber(a) === canonicalNumber(b) : a.trim() === b.trim()

export function evaluateFields(definitions: readonly ConditionalField[], values: Readonly<Record<string, string | null | undefined>>, attributes?: AttributeValues): Record<string, FieldState> {
  const fields = new Map<string, ConditionalField>()
  for (const f of definitions) if (!fields.has(f.key)) fields.set(f.key, f)
  const visibility = new Map<string, Tri>(), visiting = new Set<string>()
  const value = (key: string) => values[key] ?? null

  const visible = (key: string): Tri => {
    const known = visibility.get(key)
    if (known) return known
    const f = fields.get(key)!
    let result: Tri
    if (!f.active) result = value(key) !== null ? 'TRUE' : 'FALSE'
    else if (!f.visibleWhen) result = 'TRUE'
    else {
      if (visiting.has(key)) return 'UNKNOWN'
      visiting.add(key); result = condition(f.visibleWhen); visiting.delete(key)
    }
    visibility.set(key, result)
    return result
  }
  const attribute = (c: ConditionClause): Tri => {
    const a = attributes && Object.hasOwn(attributes, c.field.slice(attributePrefix.length)) ? attributes[c.field.slice(attributePrefix.length)] : undefined
    if (!a || !conditionOperators.includes(c.operator)) return 'UNKNOWN'
    const v = a.value, vals = c.values ?? []
    if (c.operator === 'FILLED') return v !== null ? 'TRUE' : 'FALSE'
    if (c.operator === 'EMPTY') return v === null ? 'TRUE' : 'FALSE'
    if (v === null) return 'UNKNOWN'
    if (c.operator === 'EQUALS') return vals.length === 1 && sameValue(a.type, v, vals[0]) ? 'TRUE' : 'FALSE'
    if (c.operator === 'NOT_EQUALS') return vals.length === 1 && sameValue(a.type, v, vals[0]) ? 'FALSE' : 'TRUE'
    return vals.some(x => sameValue(a.type, v, x)) ? 'TRUE' : 'FALSE'
  }
  const clause = (c: ConditionClause): Tri => {
    if (isAttribute(c.field)) return attribute(c)
    const target = fields.get(c.field)
    if (!target || !target.active || !conditionOperators.includes(c.operator)) return 'UNKNOWN'
    const hidden = visible(c.field) === 'FALSE'
    const v = hidden ? null : value(c.field), vals = c.values ?? []
    if (c.operator === 'FILLED') return v !== null ? 'TRUE' : 'FALSE'
    if (c.operator === 'EMPTY') return v === null ? 'TRUE' : 'FALSE'
    if (v === null) return hidden ? (c.operator === 'NOT_EQUALS' ? 'TRUE' : 'FALSE') : 'UNKNOWN'
    if (c.operator === 'EQUALS') return vals.length === 1 && sameValue(target.type, v, vals[0]) ? 'TRUE' : 'FALSE'
    if (c.operator === 'NOT_EQUALS') return vals.length === 1 && sameValue(target.type, v, vals[0]) ? 'FALSE' : 'TRUE'
    return vals.some(x => sameValue(target.type, v, x)) ? 'TRUE' : 'FALSE'
  }
  const condition = (c: FieldCondition): Tri => {
    if (!c.clauses.length || !conditionMatches.includes(c.match)) return 'UNKNOWN'
    const results = c.clauses.map(clause)
    return c.match === 'ALL'
      ? results.includes('FALSE') ? 'FALSE' : results.includes('UNKNOWN') ? 'UNKNOWN' : 'TRUE'
      : results.includes('TRUE') ? 'TRUE' : results.includes('UNKNOWN') ? 'UNKNOWN' : 'FALSE'
  }

  const states: Record<string, FieldState> = {}
  for (const [key, f] of fields) {
    const v = visible(key)
    const rule: Tri = !f.active ? 'FALSE' : f.required ? 'TRUE' : f.requiredWhen ? condition(f.requiredWhen) : 'FALSE'
    const shown = v !== 'FALSE'
    states[key] = { visible: shown, required: shown && rule !== 'FALSE', review: f.active && (v === 'UNKNOWN' || shown && rule === 'UNKNOWN'), hiddenValue: !shown && value(key) !== null }
  }
  return states
}

/** "extra_field:<key>" of every visible, required field without a value, in form order (the server's submission list). */
export function missingValues(definitions: readonly ConditionalField[], values: Readonly<Record<string, string | null | undefined>>, attributes?: AttributeValues): string[] {
  const states = evaluateFields(definitions, values, attributes)
  return definitions.filter(f => states[f.key]?.required && (values[f.key] ?? null) === null)
    .sort((a, b) => a.order - b.order || (a.key < b.key ? -1 : a.key > b.key ? 1 : 0)).map(f => 'extra_field:' + f.key)
}

/** Keys of the other fields a condition may refer to: active, not itself, and not depending (directly or not) on this field. */
export function referableFields<T extends ConditionalField>(definitions: readonly T[], self: string): T[] {
  const refs = (f: T) => [f.visibleWhen, f.requiredWhen].flatMap(c => c?.clauses.map(x => x.field) ?? [])
  const dependsOnSelf = (key: string, seen = new Set<string>()): boolean => {
    if (key === self) return true
    if (seen.has(key)) return false
    seen.add(key)
    const f = definitions.find(d => d.key === key)
    return !!f && refs(f).some(r => dependsOnSelf(r, seen))
  }
  return definitions.filter(f => f.active && f.key !== self && f.key !== '' && !dependsOnSelf(f.key))
}

/** The evaluation input from the registry and the host form's live values (unanswered stays null). */
export function attributeValues(registry: readonly RecordAttribute[], live: Readonly<Record<string, string | null | undefined>>): Record<string, { type: string; value: string | null }> {
  return Object.fromEntries(registry.map(a => [a.key, { type: a.type, value: live[a.key] ?? null }]))
}
