// DESIGN-06: help that several fields of one section share is said once, above them, and linked to each of them with aria-describedby.
export type SectionNote = Readonly<{ id: string; text: string; mark: string }>
export type FieldNote = Readonly<{ hint: string | null; describedBy?: string; mark?: string }>

/** Numbers, not asterisks: an asterisk reads as "required". */
const superscripts = ['¹', '²', '³', '⁴', '⁵', '⁶', '⁷', '⁸', '⁹']
/** `hints`: the help of each field of the section by field key. A note that does not hold for every field carries a mark, shown at its fields too. */
export function sectionNotes<K extends string>(id: string, hints: readonly (readonly [K, string | null])[]) {
  const count = new Map<string, number>()
  for (const [, text] of hints) if (text) count.set(text, (count.get(text) ?? 0) + 1)
  let marks = 0
  const notes: SectionNote[] = [...count].filter(([, n]) => n > 1).map(([text, n], i) => ({ id: `${id}-note-${i}`, text, mark: n < hints.length ? superscripts[marks++] ?? `(${marks})` : '' }))
  const of = (key: K): FieldNote => {
    const hint = hints.find(([k]) => k === key)?.[1] ?? null, note = notes.find(n => n.text === hint)
    return note ? { hint: null, describedBy: note.id, mark: note.mark || undefined } : { hint }
  }
  return { notes, of }
}
