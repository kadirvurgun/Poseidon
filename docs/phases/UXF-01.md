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

## UAT follow-up 23.12.2026 — "Copilot does not answer"
- Cause: the Claude 5 models think adaptively by default (the model decides per request whether and how much to think; Haiku 5.5 can also turn it off), and `max_tokens` covers the thinking and the text together. The chat sent `max_tokens` 4096
  (`Math.Min(MaxOutputTokens, 4096)`); the thinking could use it all, so Anthropic returned 200 with `stop_reason: max_tokens` and no text. `CopilotChat.Status`
  turned that into `EMPTY`, and the drawer showed "Bu soruyla eşleşen bir kayıt bulunamadı" although no record search had failed. The effort setting was sent
  only to the server default, so a model chosen with `manage.py copilot-model` thought at the API default (medium). The translation (UXF-02) had the same 4096 limit.
- Fix: the chat gets the whole operator limit (`Copilot:MaxOutputTokens`, default 16000) and `effort: low` for every Claude 5 family model
  (`CopilotPolicy.TakesEffort`; an operator-defined model still gets none). A reply cut before any text is `INCOMPLETE`, never `EMPTY`. Translation:
  `MaxOutputTokens` 8192, effort low for the family.
- Model IDs (platform models overview, 23.12.2026): server default `claude-sonnet-5-6` (fast, not a covered model with its own 30-day retention requirement;
  `claude-opus-5-6` is, and returns 400 for an organization without retention). Catalogue: `claude-haiku-5-5`, `claude-sonnet-5-5`, `claude-opus-5-5`,
  `claude-sonnet-5-6`, `claude-opus-5-6`; the 5.5 models stay so that an operator setting or an approved rule naming one keeps working (`CopilotSettings.Validate`
  would otherwise stop the API at start). New audit codes `MODEL_CLAUDE_SONNET_5_6`, `MODEL_CLAUDE_OPUS_5_6`. `infra/uat/manage.py copilot-model` accepts them.
- Policy decision (17.01 §32, this document): the one-shot answer (`/copilot/answers`) stays citation-only (ABSTAIN without sources). The conversation shows an
  uncited reply, but labelled "Genel bilgi: bu yanıt şirketinizin kayıtlarından hiçbirine dayanmıyor" (`general`), so it is never presented as a fact from the
  records; the guardrails (no safety decision, no approval, UNKNOWN stays unknown) are unchanged. An AI reply without text says so (`emptyAi`) and offers a retry;
  the "no record matches" wording stays for the test provider. TR/EN + 15 other catalogs translated.

## Upgrade note (operators) — 23.12.2026
The server default model changed from `claude-opus-5-5` to `claude-sonnet-5-6`. `CopilotSettings.Validate` requires the server default to stand in the catalogue.
An installation that sets `Copilot__Models` but not `Copilot__Model` now stops at start (`Invalid Copilot configuration.`) when its list does not contain
`claude-sonnet-5-6`. Set `Copilot__Model` explicitly to a model of the list (UAT: `infra/uat/manage.py copilot-model <model>`) or add `claude-sonnet-5-6` to the list
before deploying. Installations without `Copilot__Models` use the Claude 5 family and are not affected. Also in `docs/operations/uat-deployment.md` §6.

## QA follow-up 23.12.2026
- `AiTranslationProviderTests.The_effort_setting_is_sent_only_to_the_claude_5_family`: translation sends `effort: low` to Claude 5 family models
  (Sonnet 5.6, Haiku 5.5, Opus 5.6) and no effort to an operator-defined model.
- Comments in `Copilot.cs` (`TakesEffort`) and `CopilotProvider.cs` corrected: the family uses adaptive thinking by default, not "always thinks".
