# UAT5-RISK-WORKFLOW-20261207: risk control matrix, risk-based routing, deputies, version compare, process links

Status: AUTHORED, locally validated subpackage (see Verification). This is not a canonical sprint or release gate. The PostgreSQL
integration tests are written for CI and were not run locally, because Docker is unavailable. Branch: `feature/uat5-risk-wf-20261207`
(from `integration/po-uat2-20261207` @89a26e04).

## PO findings

1. **UAT-RISK-02 / UAT-RISK-03.** A risk control had no barrier type, no effectiveness assessment and no evidence reference. The residual
   risk did not say what it rests on.
2. **UAT-WF-02 + design page 023.** The workflow designer had no risk-based extra approver. The labels are "Koşul: Risk ≥ Yüksek ise
   ayrıca DPA", "Vekâlet: Kaptan izindeyse 1. Zabit" and "Sürümleri karşılaştır".
3. **AUD-11.** Workflow record types were not linked to the source process IDs P-01 … P-24.

## Source locators

All docx files are under `analiz/POSEIDON GUNCEL 30.10.2026/son analizler 15.11.26/`. The locators follow `scripts/query_sources.py`.

**50.01 HSE Rev3** (`50.01_POSEIDON_HSE_Risk_Bariyer_MOC_PTW_Tam_Analiz_TR_Rev3(1).docx`)
- paragraph:38: the score is a lookup only. "Residual skor kontrolün gerçekleştiğini kanıtlamaz" (a residual score does not prove the
  control was carried out).
- paragraph:368-370: residual_risk.
- paragraph:986 and paragraph:1032: barrier type PREVENTIVE|MITIGATIVE.
- Barrier-criterion block (BarrierDefinitionDraft `type`, CriterionResult `PASS|FAIL|UNKNOWN` + `evidenceRefs`; effectiveness ratio
  PASS/(PASS+FAIL), with zero giving null): §7 in the paragraph dump, around paragraphs 101-117.
- Legacy adaptation (residual is a computed matrix result, editable=false; evidence_ref is a versioned EvidenceRef list): §19, around
  paragraph 431.

**54.03 Rev4** (`54.03_POSEIDON_Yapilandirilabilir_Is_Akisi_ve_Yonetim_Ekrani_Tam_Analiz_TR_Rev4(1).docx`)
- §4, paragraphs 134-148: the condition AST. A NULL comparison gives UNKNOWN, and the run stops.
- §8, paragraph 194: a deputy votes in the principal's slot; there is no second slot.
- paragraph:311: "Vekâlet 52.02 kaydını kullanır ve görev sahibini değiştirmez … alt vekâlet yoktur … gerçek actor, asıl actor" (delegation
  uses the 52.02 record and does not change the task owner; there is no sub-delegation; the audit names the real actor and the principal).
- paragraph:388: the review screen "Diff, risk, scope …".

**13.06 xlsx** (`04_UX_PRODUCT_DESIGN/13.06_POSEIDON_v46.3_Modul_Isleyis_Surec_ve_Veri_Master_Katalogu_TR.xlsx`)
- Sheet "Süreç Master", rows 2-25, lists P-01 … P-24. P-16 … P-24 are marked "PROPOSED — REVIEW_REQUIRED".
- Sheet "Modül - Ekran - Veri", column L, holds the process IDs per screen. The rows used are listed in `WorkflowProcessMap.cs`.

**Design:** `.runtime/po-uat-20261207/shots/023.png/.txt`.

## Delivered behavior

### Risk control matrix (UAT-RISK-02/03)

**Control fields.** `RiskControl` gained three optional fields. They default to empty, so stored JSON stays readable:
- `BarrierType`: PREVENTIVE or MITIGATIVE.
- `Effectiveness`: PASS, FAIL or UNKNOWN. A blank value is UNKNOWN and is never treated as effective.
- `EvidenceRefs`: at most 20 distinct, non-empty IDs.

**Evidence rule.** Every evidence reference must be one of the assessment's own pinned `Evidence` links. The existing control-evidence
register and record-reference picker supply them. Create and update refuse anything else with 400 `linked_resource_unavailable`
[`evidence_ref`].

**Residual basis.** The server computes the residual with `RiskPolicy.Residual`, as a lookup in the published tenant method only. It adds
`ResidualBasis` and `ResidualReviewRequired`. The basis is the first of these that applies:
1. METHOD_UNCONFIGURED
2. NOT_ASSESSED
3. NO_CONTROLS
4. CONTROL_NOT_EFFECTIVE
5. CONTROL_EFFECTIVENESS_UNKNOWN
6. CONTROL_EVIDENCE_MISSING
7. CONTROLS_EVIDENCED

Review stays required unless every control is a stated PASS with evidence. Without a published method the residual is
METHOD_UNCONFIGURED/REVIEW_REQUIRED.

**Submission.** A stated PASS without evidence blocks submission with `control_effectiveness_evidence_missing`. UNKNOWN does not block it.

**UI.**
- The detail view shows a per-hazard control matrix: control, barrier type, effectiveness, evidence names and owner, plus the server's
  residual and basis badge.
- UNKNOWN and missing evidence use the dashed "unknown" badge. Nothing is green.
- The editor has a barrier-type select, an effectiveness select (blank = UNKNOWN) and evidence checkboxes taken from the assessment's
  Evidence links.
- A live residual preview is labelled "not saved". On save, evidence that is no longer linked is pruned.

### Risk-based routing (UAT-WF-02, "Risk ≥ Yüksek ise ayrıca DPA")

- **Fact.** New INTEGER subject field `residual_risk_rank` on RISK_ASSESSMENT and MANAGEMENT_OF_CHANGE (for MoC, through the linked risk
  assessment). The value is the highest residual rank from the published method's lookup. If the method is missing, any hazard is
  unrated, or the MoC has no link, the value is UNKNOWN (null).
- **Routing.** An `IF residual_risk_rank AT_LEAST n` edge from a ROUTE node sends the run to an extra APPROVAL node, such as a DPA. An
  unknown rank stops the run with CONDITION_UNRESOLVED.
- **Thresholds.** There is no universal "HIGH" threshold. The rank numbers come from the tenant's own published matrix (50.01
  paragraph:38). The designer shows the field label "Residual risk rank (published method)".

### Deputies (UAT-WF-02, "Vekâlet")

**The rule.** The approver mapping, a company setting approved with four eyes, gained `Deputies[]`. Each entry holds
(principal, deputy, from, until). The checks:
- no self-deputy;
- no deputy of a deputy;
- the window must have until > from and last at most 90 days (`DelegationPolicy.MaximumWindow`);
- no duplicates;
- at most 32 entries.

**Run behavior.** A run pins the approvers revision, so the rule in force is the one that was approved.

**Deputy vote.** The vote command gained `AsDeputy`. The deputy decides in the principal's slot only when all of these hold:
- the rule is in its [from, until) window;
- the deputy holds their own current membership with the task right in the vessel;
- the deputy is not an author of the record and not an earlier decider;
- neither the deputy nor the principal wrote the record.

The refusal codes are `deputy_not_effective` and `deputy_self` (both registered in SecurityEventCodes) and `separation_of_duties`.

**Recording the decision.**
- The task keeps its owner (`AssigneeId`). The new column `WorkflowTask.DecidedAsDeputy` is set.
- The check constraint allows `DecidedBy <> AssigneeId` only together with `DecidedAsDeputy`, and only on additional (non-module) tasks.
- The EF guard and the audit metadata include the flag.
- The VOTED event names the principal (`PersonId`) and the actual actor (`ActorId`).
- Migration: `20261207164245_WorkflowTaskDeputyDecision`.

**Task list.** "My tasks" lists covered tasks with role DEPUTY. Listing gives no right: the vote is checked again.

**UI.**
- The settings editor and view have a deputy section with client-side checks mirroring the server.
- In a run, the task row says "You decide as deputy of …" and the vote is sent with `asDeputy: true`.
- A decided deputy vote shows "… (as deputy of …)".

### Version compare (design page 023 "Sürümleri karşılaştır"; 54.03 paragraph:388 "Diff")

- The definition detail has a "Compare versions" section.
- It shows any two of the current and earlier versions side by side: general fields, steps and ways, each added, removed or changed.
  Conditions and the risk rank are written in words.
- The diff is a pure function (`compareVersions`) and is read-only.

### Source process links (AUD-11)

- `WorkflowProcessMap` is static reference data. It holds P-01 … P-24 with their source titles and SOURCE/PROPOSED status, and links every
  definable record type to its process IDs with the 13.06 row locator.
- Every link is always `REVIEW_REQUIRED`. Nothing marks a mapping as approved.
- Exposed as `Processes` on the workflow subject and definition DTOs, and shown as "Source processes" with a "REVIEW REQUIRED" badge.

### Seed

No seed change. A deputy rule needs real named approvers, and the existing approver-mapping fixture is an intentionally empty
FICTIONAL draft. Seeding deputies would fabricate appointments.

## Contracts

- `contracts/openapi.v1.json` was re-exported (844 paths, 1721 schemas; new schemas `WorkflowDeputy` and `WorkflowProcessLink`).
- `frontend/src/generated/api.d.ts` was regenerated.
- No new routes, so the S1 scope contract and the endpoint profiles are unchanged.
- The strict frontend decoders were updated: risk results, process links, approvers `deputies`, task `decidedAsDeputy`/`asDeputy`, and
  my-tasks role `DEPUTY`.

## Tests

| Layer | File | Content |
|---|---|---|
| Domain | `tests/Poseidon.Domain.Tests/UatRiskWorkflowTests.cs` | 8 facts: vocabularies, evidence linkage, residual basis order, submit blocker, residual rank, routing simulation (unknown → CONDITION_UNRESOLVED), deputy rules and failures, process map always REVIEW_REQUIRED and covering every subject |
| Persistence | `WorkflowStorageGuardTests` | the deputy flag of a decided task cannot be rewritten |
| API integration (PG, CI) | `tests/Poseidon.Api.Tests/UatRiskWorkflowApiTests.cs` | see list below |
| Frontend | `RiskControlMatrix.test.tsx` | preview, basis, prune, UNKNOWN badges, evidence pick |
| Frontend | `WorkflowVersionCompare.test.tsx` | diff, side by side, process links |
| Frontend | `WorkflowRuns.test.tsx` | 5 deputy cases |
| Frontend | `risk-api.test.ts` | residual-basis decoder |

The API integration file holds three cases:
1. Evidence must be linked; UNKNOWN and REVIEW_REQUIRED; a PASS without evidence blocks submit; update keeps the rule; the audit has no
   content.
2. Positive deputy vote: the flag, both actors and audit; the run pins `residual_risk_rank`; processes appear on the definition.
3. A deputy outside the window is refused and nothing is written.

## Verification (local, Windows; dotnet from `.claude/worktrees/agent-a6341115a84cdbbf4/.tools/dotnet`)

- `dotnet build Poseidon.slnx -c Release`: 0 warnings, 0 errors.
- Domain tests: 2361 total, 0 failed.
- Persistence tests (`-trait- Category=Integration -trait- Category=Performance`): 298 total, 0 failed. The first run caught 2
  unregistered refusal codes; they were fixed by registering `deputy_self` and `deputy_not_effective`.
- API tests (same filter): 716 total, 0 failed.
- `dotnet-ef migrations has-pending-model-changes`: "No changes have been made to the model since the last migration."
- `py -m unittest scripts.test_s1_audit_contract`: OK.
- Frontend:
  - `npx tsc -b`: clean.
  - `npm run lint` (`--max-warnings 0`): clean.
  - Vitest on the touched files plus `src/i18n` and `src/theme`: 202 tests in 20 files, with 1 timeout. That timeout is
    `src/i18n/messages.test.ts` "preserves the source structure …", which took 5.5 s against the 5 s default under parallel load. Re-run
    alone with `--testTimeout=30000` it passes (12/12; the test takes 4.7 s). Its content passes; the timing is borderline. All 17
    locale files have identical keys (TR and EN written; the other locales use the English fallback).
- **DEFERRED:** the PostgreSQL integration tests (`Category=Integration`) run in CI.

## Open decisions

1. **Deputy record.** 54.03 paragraph:311 says delegation uses the 52.02 `MembershipDelegation` record. This package implements deputies as
   windows in the four-eyes-approved approver mapping instead. The task owner stays the same, there is no sub-delegation and the real and
   principal actors are both recorded, but there is no `delegationId`. Reason: 52.02 delegations resolve only for persisted memberships,
   and the workflow approvers are mapping-based. The PO should confirm the mapping approach or ask for a bridge to 52.02 records.
2. **Effectiveness scale.** PASS/FAIL/UNKNOWN follows the 50.01 CriterionResult scale. The PO should confirm that a graded scale
   (e.g. partially effective) is not wanted.
3. **Process sheet.** The task named a "07_SUREC_24" sheet, which does not exist in the indexed sources. The 13.06 "Süreç Master" sheet
   holds P-01 … P-24 and was used instead. All links stay REVIEW_REQUIRED until a process owner reviews them.
4. **Risk threshold.** "Risk ≥ Yüksek" is expressed as a rank threshold of the tenant's published matrix. The tenant decides which rank
   means "high"; no universal threshold is shipped.
