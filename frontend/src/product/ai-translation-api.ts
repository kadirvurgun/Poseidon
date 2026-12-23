import { ApiError, request } from './api'

// UXF-02 (user feedback 21.12.2026): the tenant switch ai.translation.enabled ("Yapay zekâ ile çeviri") and the translation of one
// definition text (POST /api/v1/translations). The server gates both; the hidden button is only a convenience. Nothing is stored by
// the service: the proposal fills the English field and the person saves it with the definition.
export const aiTranslationKey = 'ai.translation.enabled'
export const aiTranslationMaxText = 2000
export type AiSettings = Readonly<{
  key: string; translationEnabled: boolean; providerReady: boolean; tenantChoice: boolean | null; source: 'DEFAULT' | 'TENANT'
  canManage: boolean; canTranslate: boolean; version: number | null; maxText: number
  // QA PR #82: the consent switch of the Copilot conversation (ai.chat.enabled), same default rule as translation.
  chatEnabled: boolean; chatChoice: boolean | null; chatSource: 'DEFAULT' | 'TENANT'
}>
const isObject = (v: unknown): v is Record<string, unknown> => !!v && typeof v === 'object' && !Array.isArray(v)

export function decodeAiSettings(value: unknown): AiSettings {
  if (!isObject(value) || value.key !== aiTranslationKey || typeof value.translationEnabled !== 'boolean' || typeof value.providerReady !== 'boolean' ||
      (value.tenantChoice !== null && value.tenantChoice !== undefined && typeof value.tenantChoice !== 'boolean') || (value.source !== 'DEFAULT' && value.source !== 'TENANT') ||
      typeof value.canManage !== 'boolean' || typeof value.canTranslate !== 'boolean' ||
      (value.version !== null && value.version !== undefined && (typeof value.version !== 'number' || !Number.isSafeInteger(value.version))) ||
      typeof value.maxText !== 'number' || !Number.isSafeInteger(value.maxText) || value.maxText < 1 || typeof value.chatEnabled !== 'boolean' ||
      (value.chatChoice !== null && value.chatChoice !== undefined && typeof value.chatChoice !== 'boolean') || (value.chatSource !== 'DEFAULT' && value.chatSource !== 'TENANT')) throw new ApiError(502, 'invalid_contract')
  return { key: value.key, translationEnabled: value.translationEnabled, providerReady: value.providerReady, tenantChoice: (value.tenantChoice as boolean | null | undefined) ?? null,
    source: value.source, canManage: value.canManage, canTranslate: value.canTranslate, version: (value.version as number | null | undefined) ?? null, maxText: value.maxText,
    chatEnabled: value.chatEnabled, chatChoice: (value.chatChoice as boolean | null | undefined) ?? null, chatSource: value.chatSource }
}

export const readAiSettings = async (signal: AbortSignal) => decodeAiSettings(await request<unknown>('ai-settings', signal))
// chatEnabled undefined: the assistant switch stays as it is.
export async function saveAiSettings(translationEnabled: boolean, expectedVersion: number | null, csrf: string, signal: AbortSignal, chatEnabled?: boolean) {
  return decodeAiSettings(await request<unknown>('ai-settings', signal, {
    method: 'PUT', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf }, body: JSON.stringify(chatEnabled === undefined ? { translationEnabled, expectedVersion } : { translationEnabled, expectedVersion, chatEnabled }),
  }))
}

export type TranslationLanguage = 'tr' | 'en'
export async function translateText(text: string, from: TranslationLanguage, to: TranslationLanguage, csrf: string, signal: AbortSignal): Promise<string> {
  const result = await request<unknown>('translations', signal, {
    method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf }, body: JSON.stringify({ text, from, to }),
  })
  if (!isObject(result) || typeof result.text !== 'string' || result.text.trim() === '') throw new ApiError(502, 'invalid_contract')
  return result.text
}

// One read per page load, shared by every field of every form; a failed read hides the button (no retry storm) until the next load.
let cached: Promise<AiSettings | null> | null = null
export function loadAiSettingsOnce(): Promise<AiSettings | null> {
  cached ??= readAiSettings(new AbortController().signal).catch(() => null)
  return cached
}
export function resetAiSettingsCache(value?: AiSettings | null) { cached = value === undefined ? null : Promise.resolve(value) }
