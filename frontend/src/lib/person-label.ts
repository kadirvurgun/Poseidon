// UAT2-DEFS-20261207 (PO E2E "Kişi adı yerine kimlik"): one way to show a person or actor.
// A name the server sends (displayName with nameState "Visible", or a resolvable label) is shown as is. The signed-in
// person reads "You". A hidden name stays hidden. When no name exists the screen's own description (role, staff number) is
// shown, else the plain sentence. UAT-QA-015 (29.12.2026): no fragment of the identifier is ever shown, not even as a reference.
import type { Locale } from '../i18n'
import { currentLocale, presentationText } from '../i18n/presentation'

export type PersonInput = Readonly<{ id?: string | null; displayName?: string | null; nameState?: string | null; label?: string | null }>

export type PersonText = { label: string; reference: string | null; named: boolean }

/**
 * person: what the server knows about the person (or just the identifier). `self` is the signed-in actor's id
 * (Session.actorId); `fallbackLabel` is a non-name description the screen already has (for example the person's roles).
 */
export function personText(person: PersonInput | string | null | undefined, options: { self?: string | null; fallbackLabel?: string | null; locale?: Locale } = {}): PersonText {
  const locale = options.locale ?? currentLocale()
  const value: PersonInput = typeof person === 'string' ? { id: person } : person ?? {}
  const id = value.id?.trim() || null
  const name = value.displayName?.trim() || value.label?.trim() || null
  if (id && options.self && id.toLowerCase() === options.self.toLowerCase()) return { label: name ? `${name} (${presentationText('person.self', undefined, locale)})` : presentationText('person.self', undefined, locale), reference: null, named: true }
  if (name && (value.nameState == null || value.nameState === 'Visible')) return { label: name, reference: null, named: true }
  // UAT5: NotRecorded / NotLinked mean that no name exists (the plain sentence below), not that one is hidden.
  if (value.nameState && !['Visible', 'Missing', 'Unknown', 'NotRecorded', 'NotLinked'].includes(value.nameState))
    return { label: presentationText('person.hidden', undefined, locale), reference: null, named: false }
  const fallback = options.fallbackLabel?.trim() || null
  return { label: fallback ?? presentationText('person.unnamed', undefined, locale), reference: null, named: !id && !!fallback }
}

/** Plain text form: "Ayşe Demir", "Siz", "Kaptan, DPA" or "Adı tanımsız kişi". */
export function personLabel(person: PersonInput | string | null | undefined, options: { self?: string | null; fallbackLabel?: string | null; locale?: Locale } = {}): string {
  const text = personText(person, options)
  return text.reference ? `${text.label} · ${text.reference}` : text.label
}
