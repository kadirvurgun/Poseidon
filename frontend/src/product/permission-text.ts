import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'

// PO6-B (PO UAT 23.12.2026, "Yetkiler ham kod; 'Bu kod için açıklama yok'"): every permission of ActorResolver.KnownPermissions
// (FoundationIdentity.cs) has a translated name and one sentence on what the holder can do, in all 17 catalogs. The code is
// support detail (Technical details). A code this catalogue does not know yet is spelled out as words, never "no description".
const names = localizedCopy('PermissionName_copy'), descriptions = localizedCopy('PermissionDescription_copy'), modules = localizedCopy('PermissionModule_copy')
// Catalog keys use "-" for the dots of the code (a dot is the key separator of the message resources).
const keyOf = (code: string) => code.replace(/\./g, '-')
const spelled = (code: string) => { const words = code.replace(/[._]/g, ' ').trim(); return words.charAt(0).toUpperCase() + words.slice(1) }
const read = (table: Readonly<Record<Locale, object>>, lang: Locale, key: string): string | undefined => (table[lang] as Record<string, string>)[key]

export const permissionKnown = (code: string) => read(names, 'en', keyOf(code)) !== undefined
export const permissionName = (code: string, lang: Locale) => read(names, lang, keyOf(code)) ?? spelled(code)
export const permissionDescription = (code: string, lang: Locale): string | null => read(descriptions, lang, keyOf(code)) ?? null
export const permissionModuleName = (module: string, lang: Locale) => read(modules, lang, module) ?? spelled(module)
