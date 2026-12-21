import { ApiError, request, session as readSession } from './api'
import { arr, bool, decodeHr, guid, int, nul, one, rec, text, time, type Check } from './hr-api'

// UXF-01: the conversation of the Copilot side panel (POST /api/v1/copilot/chat). The browser keeps the turns of its session and sends the recent ones;
// the server stores none of them. Sources are links the server built from real quotations of a record.
export const chatStatuses = ['ANSWER', 'INCOMPLETE', 'BLOCKED', 'EMPTY'] as const
export type ChatRole = 'user' | 'assistant'
export type ChatTurn = { role: ChatRole; text: string }
export type ChatSource = { group: string; kind: string; title: string; vesselId: string | null; recordedAt: string | null; href: string }
export type ChatReply = { status: typeof chatStatuses[number]; provider: 'ANTHROPIC' | 'TEST_EXTRACT'; model: string | null; text: string; sources: ChatSource[]; recordsUsed: number; recordsLimited: boolean; answeredAt: string }

// Server limits (CopilotChat): at most 20 turns, a question of at most 2000 and a reply of at most 8000 characters, 40000 together.
export const maxTurns = 20, maxQuestion = 2000, maxAssistantTurn = 8000, maxConversation = 40000
const reply: Check<string> = (v): v is string => typeof v === 'string' && v.length <= 16000
const inside: Check<string> = (v): v is string => typeof v === 'string' && /^\/app\/[\w\-/?=&%.]{1,300}$/.test(v)
const decoder = rec<ChatReply>({ status: one(chatStatuses), provider: one(['ANTHROPIC', 'TEST_EXTRACT'] as const), model: nul(text), text: reply, recordsUsed: int, recordsLimited: bool, answeredAt: time,
  sources: arr(rec<ChatSource>({ group: text, kind: text, title: text, vesselId: nul(guid), recordedAt: nul(time), href: inside }), 40) })

// The recent turns that fit the limits of the server, starting with a question; older ones are left out, never cut in the middle.
export function recentTurns(turns: ChatTurn[]): ChatTurn[] {
  const fitted = turns.map(t => ({ role: t.role, text: t.text.trim().slice(0, t.role === 'user' ? maxQuestion : maxAssistantTurn) })).filter(t => t.text.length > 0)
  const out: ChatTurn[] = []; let total = 0
  for (let i = fitted.length - 1; i >= 0 && out.length < maxTurns; i--) {
    const t = fitted[i]
    if (out.length > 0 && out[0].role === t.role) continue
    if (total + t.text.length > maxConversation) break
    out.unshift(t); total += t.text.length
  }
  while (out.length > 0 && out[0].role !== 'user') out.shift()
  return out
}

export const copilotChatApi = {
  // Not a command: nothing is stored, so there is no key that could repeat it.
  send: async (turns: ChatTurn[], vesselId: string | null, signal: AbortSignal): Promise<ChatReply> => {
    const s = await readSession(signal); if (!s.authenticated || !s.csrfToken) throw new ApiError(403, 'permission_denied')
    return decodeHr(decoder, await request<unknown>('copilot/chat', signal, { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': s.csrfToken }, body: JSON.stringify({ turns: recentTurns(turns), vesselId }) }))
  },
}
