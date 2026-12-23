# UAT5-COPILOT-MODEL-20261207 — the assistant's model is chosen on screen from the configured service

Status: AUTHORED, LOCALLY PARTLY VALIDATED SUBPACKAGE (branch `feature/uat5-copilot-model-20261207`, base `deploy/uat-20261207` 2a47217f).
The PostgreSQL integration test was written but not run locally (no Docker); it is DEFERRED to CI. Independent QA has not run.
This is not a canonical sprint or release gate.

Traceability: `UAT5-COPILOT-MODEL` (user request 07.12.2026: "the assistant's model must be selectable on screen, from the models of
whichever AI service is configured"), builds on `OPEN-KNOWLEDGE` (17.01 §32, 60.03) and the COPILOT_USE_RULE company rule.

## Delivered behaviour

1. **Operator catalogue per provider** (`backend/Poseidon.Api/CopilotProvider.cs`, `backend/Poseidon.Domain/Copilot.cs`).
   `Copilot:Models` is an optional string list (ASCII letters/digits/`-._`, at most 128 characters each, 1–20 distinct entries).
   Without it, ANTHROPIC offers the Claude 5 family `claude-haiku-5-5`, `claude-sonnet-5-5`, `claude-opus-5-5`
   (`CopilotPolicy.AnthropicModels`). TEST_EXTRACT is built in and has no model. `Copilot:Model` stays the server default and must be
   in the catalogue, otherwise the configuration is invalid at start. A list given by configuration replaces the family; it is not added to it.
2. **Rule content** (`CompanyRuleContent.Model`, optional, omitted from JSON when null, so the hash of every existing rule is unchanged).
   Only COPILOT_USE_RULE may name a model (domain `ValidDraft`); null means server default and is never "missing".
   `GET /api/v1/company-rules` now returns `copilot: { provider, models, defaultModel }` (no new route). Saving a draft or approving a
   rule whose model is not in the current catalogue is refused with `409 copilot_model_unavailable` (registered in `SecurityEventCodes`,
   sentence in all 17 presentation files).
3. **Answer time** (`backend/Poseidon.Api/CopilotEndpoints.cs`). The approved rule's model is used while it is in the catalogue;
   otherwise the server default of the same service (`CopilotPolicy.Effective`). The provider never changes. `GET /api/v1/copilot`
   returns `model` (in effect), `modelSource` (`RULE`, `SERVER_DEFAULT`, `RULE_MODEL_UNAVAILABLE`), `ruleModel` and `models`; the answer
   carries `model` and `modelSource`. Before anything is sent, a `CopilotModel` audit entry with the rule id names the model by a closed
   code (`MODEL_CLAUDE_HAIKU_5_5`, `MODEL_CLAUDE_SONNET_5_5`, `MODEL_CLAUDE_OPUS_5_5`, `MODEL_OPERATOR_DEFINED`, `MODEL_BUILT_IN`); no question or answer text.
   The Anthropic provider sends only a catalogue model; anything else becomes the server default. The effort setting is still sent only to `claude-opus-5-5`.
4. **Screens**. Company rules › assistant rule: a select with exactly the catalogue models plus "Server default (model)"; a model that left
   the catalogue stays visible, is marked "no longer offered by the server" and blocks saving until replaced; the rule detail shows the
   chosen model. Copilot page: "Answer service" plus "Model in use" with its reason (chosen by the company rule / server default because
   the rule chooses none / server default because the server no longer offers the rule's model). TR and EN copy; the other 15 locales use the English text.

Limitation: a model the operator adds outside the Claude 5 family is audited as `MODEL_OPERATOR_DEFINED` (the audit result set is closed); the
rule id in the same entry and the rule content name the exact model.

## Verification (07.12.2026, local)

| Check | Result |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 warnings, 0 errors |
| Domain tests (`Poseidon.Domain.Tests`) | 2410/2410 passed |
| Persistence tests without Integration | 302/302 passed |
| API tests without Integration/Performance | 730/730 passed (incl. `CopilotProviderTests` 24/24; no SDK "Authorization multiple values" failure here) |
| `DiagnosticsTests`, `EndpointProfileRegistryTests`, `InviteRateLimitFollowupUnitTests` after the OpenAPI export | 31/31 passed |
| PG integration `The_model_of_the_approved_rule_is_the_one_sent_while_it_is_in_the_catalogue` | DEFERRED to CI (no Docker) |
| `npx tsc -b` | exit 0 |
| `npm run -s lint` | exit 0 (max-warnings 0) |
| vitest `CompanyRulesPanel`, `KnowledgePanels`, `ParameterWorkspace`, `src/i18n`, `code-label-backend` | 127/128; the one failure is `messages.test.ts` "preserves the source structure…", a 5 s timeout (≈9–11 s on this machine) that fails identically on the base commit without this change |
| OpenAPI export / `npm run generate:api` | regenerated (`CopilotCatalogueDto`, new status/answer/list fields, rule `model`) |

No route and no mutation route changed: endpoint profiles and S1 counters are unchanged. No persistence model change (rule content is JSON).

## Next step

CI runs the PG integration test; independent QA of the rule editor and the Copilot page on UAT with ANTHROPIC configured.
