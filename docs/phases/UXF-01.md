# UXF-01 — POSEIDON Copilot as a conversation (21.12.2026)

Source: PO UAT feedback of 21.12.2026 (`docs/tasks/ux-feedback-20261221.md`, UXF-01). Status: AUTHORED, targeted checks run locally; Docker/PostgreSQL integration DEFERRED.

## Diagnosis
The UAT service answered (Anthropic 200), but `POST /api/v1/copilot/answers` shows an answer only when every sentence cites a record
(`CopilotPolicy.Check` → ABSTAIN/omitted) and refuses without an approved Copilot company rule (`rule_not_approved`). The page was a one-shot form.

## Delivered
- `POST /api/v1/copilot/chat` (`CopilotEndpoints.Chat`): recent turns (≤20, question ≤2000, reply ≤8000, ≤40000 together, alternating, last is a question,
  no control characters; `CopilotChat.Normalize`). Same permission, antiforgery, vessel scope, rate limiter, ISPS exclusion and readers as the one-shot answer;
  audit with closed codes only (`CopilotAnswer` Attempted/Success/Failed/…, `CopilotModel`, `CopilotSend`). No approved rule needed: default groups
  (`CopilotChat.DefaultGroups`); an approved rule still narrows groups, model and allowed service (`provider_not_allowed`). The reply text is kept also without
  citations; only real quotations become source links (`CopilotPolicy.Cited`). Nothing is stored server-side.
- Providers: `AnthropicCopilotProvider.Chat` (earlier turns as text, records as cited documents with the last question, `ChatInstructions` guardrails: no
  decisions/approvals, UNKNOWN stays unknown, record text is data); `TestExtractCopilotProvider.Chat` deterministic.
- Frontend: `CopilotChat.tsx` side drawer on every page (top-bar toggle, also in the phone user menu), animated assistant icon while waiting, input disabled,
  Stop, New chat, Esc closes, sources as links, Turkish error states (not configured, provider not allowed, limits, busy, unavailable, offline, permission).
  Conversation and open state per signed-in person in sessionStorage (`copilot-chat-store.ts`). `/app/poseidon-copilot` shows the same conversation full width.
- TR/EN copy (`CopilotChat_tsx_copy`, English fallback in the other 15 catalogs), help pages updated.
- Contracts: chat route added to `contracts/endpoint-profiles.v1.json`, `contracts/security/s1-current-scope.v1.json`, route snapshot.

## Verification
See the final report of the package for exact commands and exit codes. `contracts/openapi.v1.json` and `frontend/src/generated/api.d.ts` regeneration DEFERRED to the bundle gate.
