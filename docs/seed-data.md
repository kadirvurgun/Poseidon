## MD-03 — tenant equipment type catalog (`core.EquipmentTypes`), opt-in

`EquipmentTypeFixtures` is loaded only with `--demo-fixtures`, after the MD-03 training type fixtures. Per seeded tenant it adds five
Active FICTIONAL equipment types (KURGUSAL-EQT-ME main engine, KURGUSAL-EQT-GEN generator, KURGUSAL-EQT-PUMP pump, KURGUSAL-EQT-CRANE
crane, KURGUSAL-EQT-TWINCH towing winch; categories Propulsion/Electrical/Auxiliary/Deck/Towing are the company's own grouping).
**The entries are not a class-approved equipment list or a maker catalog; no equipment record is linked to them by the fixture, and no
equipment is verified or declared fit for service because of them.** Add-missing by deterministic id and code; an operator row with the
same code (also an inactive one) is kept. Default seed and audit totals are unchanged. Existing free-text `technical.Assets.EquipmentType`
values are linked only by the DbMigrator backfill (`EquipmentTypeLinkBackfill`, audited SaveChanges, system actor
`system:equipment-type-link-backfill`) when the text is exactly the code, or exactly the name of exactly one type, of the same tenant;
everything else stays unlinked and is shown as review required. Unit tests `EquipmentTypeFixtureTests` were executed; the real-PostgreSQL
API tests `EquipmentTypeTests` and `DemoFixtureCommandPostgresTests` are AUTHORED, execution DEFERRED (CI).
## RAD-005 — digital infrastructure inventory (`cyber.CyberAssets`), opt-in

`DigitalAssetFixtures` is loaded only with `--demo-fixtures`, last, and only on vessels that are not retired. Per synthetic vessel it
adds three FICTIONAL declared systems with a device class (KURGUSAL-NET-SW `NETWORK_DEVICE`/IT, KURGUSAL-SAT-TERM `SATELLITE_TERMINAL`,
KURGUSAL-NAV-WS `NAVIGATION`/OT) and a FICTIONAL maker. **No software version, connection state, check day or type approval is
asserted and criticality stays UNKNOWN, so every entry stays REVIEW_REQUIRED; no network address, credential or verification is
seeded.** Each row has its first SAVE revision; writes go through the audited administrative SaveChanges path. Add-missing by
deterministic id and vessel code; operator edits are kept. Unit test of the guard (`RetiredVesselGuardTests`) was executed; the
real-PostgreSQL API tests `DigitalAssetInventoryTests` are AUTHORED, execution DEFERRED (CI).

## PS-VDR-AN-01 — VDR profiles (`vdr.Devices`), opt-in

`VdrFixtures` is loaded only with `--demo-fixtures`, after the digital inventory. Per synthetic vessel it adds one FICTIONAL, incomplete
VDR profile and its first SAVE revision: a ship declares `VDR` with a FICTIONAL maker and model (`KURGUSAL VR-1`) and six channels
marked `UNVERIFIED`; a tug declares `UNKNOWN` with an explanation. **No serial number, installation date, file profile, annual test,
certificate, preservation task, package, sample, statement or review is seeded; applicability stays `REVIEW_REQUIRED` (a CHECK
constraint forbids anything else on a synthetic row).** Add-missing by vessel; operator edits are kept. Real-PostgreSQL API tests
`VdrApiTests` are AUTHORED, execution DEFERRED (CI).

## MD-03 — tenant training type catalog (`core.TrainingTypes`), opt-in

`TrainingTypeFixtures` is loaded only with `--demo-fixtures`, after the MD-04 part catalog fixtures. Per seeded tenant it adds three
Active FICTIONAL training types (KURGUSAL-TRN-001 `Stcw`, KURGUSAL-TRN-002 `Company`, KURGUSAL-FAM-003 `Familiarization`). The category is
the company's own grouping; **the entries are not an approved STCW or company catalog, no validity is asserted (`ValidityMonths` stays
null = not recorded), and nobody is trained, competent or fit for duty because of them. No matrix requirement or training plan item
refers to them.** There was no approved training rule list to migrate (CompanyRulePolicy has no training list kind). Add-missing by
deterministic id and code; an operator row with the same code (also an inactive one) is kept. Default seed and audit totals are
unchanged. Unit tests `TrainingTypeFixtureTests` were executed; the real-PostgreSQL API tests `TrainingTypeTests` are AUTHORED,
execution DEFERRED (CI).

## MD-04 — tenant part catalog (`PartCatalogItems`), opt-in

`PartCatalogFixtures` is loaded only with `--demo-fixtures`, after the MD-02 classification fixtures. Per seeded tenant it adds four
Active FICTIONAL catalog parts (KURGUSAL-FLT-001, KURGUSAL-GSK-002, KURGUSAL-IMP-003, KURGUSAL-OIL-004) with invented maker names and
part numbers. A catalog part says what a part is; **nothing is stocked, requisitioned, approved or declared fit for any equipment, and
no equipment, spare or plan references the parts.** Add-missing by deterministic id and code; an operator row with the same code (also
an inactive one) is kept. Default seed and audit totals are unchanged. Unit tests `PartCatalogFixtureTests` were executed; the
real-PostgreSQL API tests `PartCatalogTests` are AUTHORED, execution DEFERRED (CI).

## MD-02 — fleet groups and a starter vessel type catalog (`core.FleetGroups`, `core.VesselTypes`), opt-in

`FleetClassificationFixtures` is loaded only with `--demo-fixtures`, after the identity organization fixtures. Per seeded tenant it adds two
FICTIONAL fleet groups (KURGUSAL-DOGU, KURGUSAL-LIMAN) and six Active vessel types (BULK, TANKER-OC, CONTAINER, GENERAL-CARGO for ships;
HARBOUR-TUG, ASD-TUG for tugs). A type is the company's own classification for lists and filters, not a class, flag or survey fact:
**no vessel is classified, no regulatory profile ShipType is written, and nothing is verified, approved or receipted.** Add-missing by
deterministic id and code; an operator row with the same code (also a retired one) is kept. Default seed and audit totals are unchanged.
Unit tests `FleetClassificationFixtureTests` were executed; the real-PostgreSQL API tests `FleetGroupAndVesselTypeTests` are AUTHORED,
execution DEFERRED (CI).

## PO-UAT2 blockers 2 and 4 — active synthetic operator and FICTIONAL master data (`--demo-fixtures`, optional)

`UatMasterDataFixtures` (called by `DemoFixtureCommand`, Development/Test and the documented UAT exception) adds, add-missing by deterministic ids:
- **The synthetic operator company.** Only a **Draft** company is changed, and only its **null** core fields are filled. Values: legal name `KURGUSAL <name> Denizcilik A.S.`, TR, Europe/Istanbul, tr-TR, effective from 2020-01-01 UTC. The company is then set **Active** when complete.
  - This follows the same steps as `HrEndpoints.UpdateLegalEntity`/`LegalEntityStatus`: one `LegalEntityFieldRevision` per field (source kind `Synthetic`, source reference `synthetic-demo/po-uat2-master-data-v1`), then a status revision with a reason.
  - In the product, company activation is single-actor master data. It is not an approval, a verification or a safety decision.
  - An operator value or an Active/Inactive state is never changed.
- **People and crew, all unverified drafts.** Per ship: Master, Chief Officer, Chief Engineer, Second Engineer and Able Seafarer. Per tug: Tug Master, Tug Engineer and Deckhand. For each of them the fixture adds:
  - a `Seafarer` person, Draft, without a name (protected identity is encrypted by the API only);
  - a Draft employment on the operator;
  - a Planned HR vessel assignment;
  - a crew position;
  - a Draft crew assignment from 2026-12-01.
  - The declaring actor is the synthetic system actor, so a human tester can verify, activate or approve. Nothing is verified, activated or approved by the seed.
- **Equipment.** One FICTIONAL System > Equipment > Component hierarchy per ship (main engine, generators, steering gear, lifeboat…) and per tug (engines, thrusters, towing winch, tow hook, FiFi…). Criticality stays null (UNKNOWN): designating critical equipment is a company decision.
- **Voyage.** One Draft voyage `KURGUSAL-SFR-001` per ship, with declared port names.
- **Port list.** The untouched FICTIONAL port-list **DRAFT** example becomes a draft of Turkish ports with UN/LOCODE codes. It is still unapproved. A saved, approved or ended list is never touched.

`DemoFixtureCommand` now also runs the existing `TowEquipmentFixtures` (towline included, condition Unknown) and `VoyageRecordFixtures`.

UAT:
- `infra/uat/deploy.sh` seed set is `fleet-v2`. It runs `--seed` and `--demo-fixtures` again once, which upgrades the existing Draft DEMO-OP without duplicates.

Tests:
- Unit tests `UatMasterDataFixtureTests` were executed.
- The real-PostgreSQL tests are extended in `DemoFixtureCommandPostgresTests`: activation, idempotency, kept operator value, no reactivation of an Inactive company. Their execution is DEFERRED (CI).

## UAT-PO-20261205 U-13/U-18 — richer fictional fleet and module records (optional)

`backend/seed/synthetic-fleet.json` is a second manifest of the same `synthetic-demo` dataset: tenant DEMO-A gets four more FICTIONAL vessels (DEMO-CHEM chemical tanker GT 4200, DEMO-BULK bulk carrier GT 28500, DEMO-ROPAX ro-ro passenger GT 2950, DEMO-TUG2 harbour tug GT 290). `synthetic-demo.json` is unchanged, so the default seed counts stay exact. The `--demo-fixtures` command now also runs `VesselProfileFixtures`: an untouched synthetic profile (revision 1, provenance `Synthetic`) gets revision 2 with FICTIONAL particulars (made-up IMO 1000xxx with a valid check digit, flag, type, fictional class society, GT spread below 500 / 500-3000 / above 3000, build date, trading area, cargo context). Provenance stays `Synthetic`, the declaration and the source reference say FICTIONAL/KURGUSAL and the observation time stays Unknown, so applicability reads every field as Unverified; an operator-edited profile is never touched. It also runs the existing incomplete `DefectFixtures`, `WorkOrderFixtures`, `CriticalSpareFixtures` and `VesselCertificateFixtures` drafts, so dashboards read a module instead of "no record": nothing is released, closed, verified or given an expiry. UAT: `infra/uat/deploy.sh` loads both manifests with `--seed` and `--demo-fixtures` once per seed set name (`state/seed-set`, now `fleet-v1`), also on a database seeded by an older build; `manage.py` gives the approval profiles the same FICTIONAL duties on the new vessels (earlier appointment ids unchanged). Unit tests `VesselProfileFixtureTests` executed; real-PostgreSQL `DemoFixtureCommandPostgresTests` extended, execution DEFERRED (CI).

MD-01 registry particulars: `--demo-fixtures` also runs `VesselRegistryParticularsFixtures` after `VesselProfileFixtures`. A synthetic demo vessel whose registry particulars are all empty gets FICTIONAL declared values: the same made-up IMO 1000xxx numbers as its profile fixture (valid check digit), an MMSI on MID 200 (not allocated to any administration, so never a real ship station), an `FIC000n` call sign, a `KURGUSAL Liman` port of registry, the fictional profile GT/NT/DWT and build year, and a bollard pull only for DEMO-TUG (65 t, the existing tug profile value; DEMO-TUG2 stays unknown). A vessel with any operator-entered registry value, or an IMO number already used in the tenant, is skipped; nothing is verified. Unit test `VesselRegistryParticularsFixtureTests` executed; the real-PostgreSQL run stays DEFERRED (CI).

## USER-GUIDE-01 UG-2 — demo fixture command for documentation screenshots (optional)

`dotnet run --project backend/Poseidon.DbMigrator -- --demo-fixtures backend/seed/synthetic-demo.json` (`DemoFixtureCommand`) is the explicit administrative command that loads opt-in FICTIONAL demo fixtures into an already seeded database. It runs only when `DOTNET_ENVIRONMENT` is exactly `Development` or `Test` (checked before any connection is opened), refuses a database without the synthetic seed vessels, and is never wired into startup, normal seed import or an HTTP endpoint. In one audited administrative transaction (actor `system:synthetic-demo-fixture`) it composes `TugDemoFixtures` (towage plan DRAFT, briefing DRAFT, tug daily log DRAFT) and `AccountMembershipFixtures` (one grant-less FICTIONAL member per tenant on the reserved `.invalid` issuer). No readiness GO, release, execution, acknowledgement, review, verification, signature, grant, credential or receipt is seeded (D5): screenshots show pending/UNKNOWN states only. Add-missing; a second run adds nothing. The lab exposes it as `py -3.13 scripts/help_screenshots_lab.py prepare_screenshots`. Unit test `DemoFixtureCommandTests` (environment guard) executed; the composed fixtures keep their existing real-PostgreSQL tests.

## S11-WPA DEV-070 — reconciliation report fixture (optional)

`ImportReconciliationFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). Per vessel without a current report it adds one FICTIONAL, empty reconciliation report `AWAITING_SIGN_OFF` (`SyntheticUnverified`; no pinned batch, all counts zero, no sample). No import provenance, data owner sign-off or receipt is seeded; the DB CHECK rejects a synthetic report that carries a sign-off. Add-missing; operator reports are preserved. Real-PostgreSQL test `Reconciliation_fixture_is_opt_in_idempotent_fictional_and_seeds_no_sign_off` is AUTHORED, execution DEFERRED to CI.

## S11-WPC DEV-073/093 — regulatory SME review fixture (optional)

`RegulatoryReviewFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). Per synthetic vessel without an active campaign for its scope it adds one FICTIONAL `OPEN` review campaign (`SHIP` for ships, `TUG` for tugs; `Provenance = SyntheticUnverified`) whose items are the DEV-008 candidate sources from `contracts/sources/pilot-ownership.v1.json` (UNVERIFIED kept), the towage limit parameters (tug only) and the unowned ownership slots. Every item is `REVIEW_REQUIRED` with no reviewer, verdict, tracked issue, source reference or closure; no reviewer appointment or qualification is seeded. DB CHECKs reject synthetic verdicts (`VerdictCount = 0`, `REVIEW_REQUIRED`) and synthetic campaigns in any state but `OPEN`. Add-missing; operator records are preserved. The real-PostgreSQL test `Tug_review_never_presents_an_unsourced_limit_as_a_legal_default_and_tags_guidance_apart_from_law` covers idempotency; it is AUTHORED, execution DEFERRED to CI.

## S9-WPB DEV-060 — safety event fixture (optional)

`SafetyEventFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). Per seeded vessel it adds one FICTIONAL incomplete NEAR_MISS draft (no occurrence time, context, narrative or immediate action) reported NAMED by a deterministic synthetic actor id without membership, with one `SYNTHETIC_INCOMPLETE_DRAFT` revision. No submission, triage, severity, investigation, action, verification, effectiveness, closure, identity vault entry or receipt is seeded; DB CHECKs reject a synthetic non-DRAFT event. Add-missing; operator edits are preserved. Real-PostgreSQL test `Safety_event_fixture_is_opt_in_idempotent_fictional_and_seeds_no_submission_or_decision` is AUTHORED, execution DEFERRED to CI.

`MocFixtures.AddMissingAsync` is an explicit administrative fixture in the same way (not wired into normal startup/seed import; default seed and audit totals unchanged). Per seeded vessel it adds one FICTIONAL incomplete management of change draft with one `SYNTHETIC_INCOMPLETE_DRAFT` revision and its vessel link: no type, period, risk link, submission, review, approval or receipt. DB CHECKs reject a synthetic change outside DRAFT or CANCELLED. Add-missing; operator edits are preserved. Real-PostgreSQL test `Change_fixture_is_opt_in_idempotent_fictional_and_seeds_no_decision` is AUTHORED, execution DEFERRED.

`ManagementReviewFixtures.AddMissingAsync` is an explicit administrative fixture in the same way (not wired into normal startup/seed import; default seed and audit totals unchanged). Per seeded company it adds one FICTIONAL management review draft with one `SYNTHETIC_INCOMPLETE_DRAFT` event: no plan, meeting, attendance, minutes, decision, commitment or receipt. DB CHECKs reject a synthetic review outside DRAFT or CANCELLED. Add-missing; operator edits are preserved. Real-PostgreSQL test `Management_review_fixture_is_opt_in_idempotent_fictional_and_holds_no_meeting` is AUTHORED, execution DEFERRED.

`IntegrationFixtures.AddMissingAsync` is an explicit administrative fixture in the same way (not wired into normal startup/seed import; default seed and audit totals unchanged). Per seeded company it adds one FICTIONAL connector draft and one FICTIONAL field mapping draft, each with one `SYNTHETIC_INCOMPLETE_DRAFT` revision: no address, secret reference, owner, source field, submission, decision, delivery or connection state. DB CHECKs reject a synthetic definition outside DRAFT or RETIRED. Add-missing; operator edits are preserved. Real-PostgreSQL test `Integration_fixture_is_opt_in_idempotent_fictional_and_stays_a_draft` is AUTHORED, execution DEFERRED.

`IntegrationFixtures.AddMissingSamplesAsync` is part of the opt-in `--demo-fixtures` command. Per seeded company it adds five FICTIONAL drafts: an equipment file import, an HTTPS source at the address `https://fictional-partner.invalid/feed`, an equipment export file, and one field mapping for each of the two sources. The address is answered only inside the process and only with `Integration:TestPartner:Enabled=true`, which stops the startup in Production. The drafts have no owner, author, submission, decision or activation, and the secret reference is a name without a value. A person must save each draft before it can be sent for review. Add-missing; operator edits are preserved. Real-PostgreSQL test `Integration_samples_are_opt_in_idempotent_drafts_without_a_person` is AUTHORED, execution DEFERRED.

`FollowUpFixtures.AddMissingAsync` is an explicit administrative fixture in the same way (not wired into normal startup/seed import; default seed and audit totals unchanged). Per seeded company it adds one FICTIONAL recognition programme draft without a period or criteria, and per seeded vessel one FICTIONAL open recommendation without an owner or date. It adds no nomination, person, submission, decision or publication. Add-missing; operator edits are preserved. Real-PostgreSQL test `Follow_up_fixture_is_opt_in_idempotent_and_holds_no_person_or_decision` is AUTHORED, execution DEFERRED.
`WorkflowFixtures.AddMissingAsync` is an explicit administrative fixture in the same way (not wired into normal startup/seed import; default seed and audit totals unchanged). Per seeded company it adds one FICTIONAL workflow draft for the risk assessment type with one `SYNTHETIC_INCOMPLETE_DRAFT` revision: no step, owner, submission or decision. DB CHECKs reject a synthetic definition outside DRAFT or RETIRED. Add-missing; operator edits are preserved. Real-PostgreSQL test `Workflow_fixture_is_opt_in_idempotent_fictional_and_stays_a_draft` is AUTHORED, execution DEFERRED.

`WorkflowFixtures.AddMissingSettingsAsync` is part of the opt-in `--demo-fixtures` command. Per seeded company it adds two FICTIONAL setting drafts: a working calendar (Monday to Friday, Europe/Istanbul, one invented holiday) and an approver mapping for the risk assessment type with durations and without people. Nothing is submitted or approved: a person completes the mapping, submits both, and a second account approves them on the workflow page. DB CHECKs reject a synthetic setting outside DRAFT or RETIRED. A setting that a company already made is kept.

## S9-WPC DEV-062 — voice event draft fixture (optional)

`VoiceEventDraftFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). Per vessel it adds one FICTIONAL typed voice-event DRAFT whose candidate comes from the real deterministic extractor, with one CREATE revision. No speech provenance, audio, confirmation, rejection, correction record, evidence pin, receipt or safety event is seeded; DB CHECKs reject a synthetic non-DRAFT draft and any retained audio. Add-missing; operator edits are preserved. Real-PostgreSQL test `Voice_draft_fixture_is_opt_in_idempotent_fictional_and_seeds_no_confirmation` is AUTHORED, execution DEFERRED to CI.

## S9-WPD DEV-089/090/111 — field operation fixture (optional)

`FieldOperationsFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). Per synthetic tug it adds one FICTIONAL tug daily log DRAFT (2026-01-01, watch OTHER; no time zone, meters, fuel, links or summary); per synthetic vessel one FICTIONAL drydock package DRAFT (no dates, yard, scope items, links or evidence), each with one `SYNTHETIC_INCOMPLETE_DRAFT` revision. No towage execution is seeded at all (an execution needs a human GO record and a Tug Master start; the DB CHECK allows only `UserDeclaredUnverified` executions), and no submission, Master review, start, completion, verification or receipt; DB CHECKs reject synthetic non-DRAFT logs/packages. Add-missing; operator edits are preserved. Real-PostgreSQL test `Field_operation_fixture_is_opt_in_idempotent_fictional_and_seeds_no_execution_review_or_verification` is AUTHORED, execution DEFERRED to CI.

`TugDemoFixtures.AddMissingAsync` (S10 WP-B DEV-119) is an explicit administrative demo fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). It only composes the existing opt-in FICTIONAL drafts for each synthetic tug: the default synthetic tug job, its towage plan DRAFT and briefing DRAFT (`TowageFixtures`) and one tug daily log DRAFT (`FieldOperationsFixtures`). No readiness GO, Master release, execution, briefing acknowledgement, review, verification, offline snapshot or receipt is seeded, so the demo journey shows every gate as UNKNOWN/UNVERIFIED instead of passing it. Add-missing; operator edits are preserved. Real-PostgreSQL test `Tug_demo_fixture_is_opt_in_idempotent_fictional_and_seeds_no_decision_execution_or_acknowledgement` is AUTHORED, execution DEFERRED to CI. Tug offline snapshots/outcomes (DEV-092) are never seeded.

## S8-WPD DEV-087/088 — towage plan and briefing fixture (optional)

`TowageFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). For each seeded synthetic tug job it adds one FICTIONAL towage plan DRAFT (no tug roles, limits, channels, emergency release, contingency or snap-back control) and one FICTIONAL briefing DRAFT (no conditions, hazards, barriers, risk link or participants), each with one `SYNTHETIC_INCOMPLETE_DRAFT` revision. No submission, Master/Tug Master approval, issue, acknowledgement or receipt is seeded; DB CHECKs reject a synthetic non-DRAFT plan/briefing. Readiness therefore keeps communication UNKNOWN and the briefing FAIL. Add-missing; operator edits are preserved. Real-PostgreSQL test `Towage_fixture_is_opt_in_idempotent_fictional_and_seeds_no_approval_issue_or_acknowledgement` is AUTHORED, execution DEFERRED to CI.

## S5-WPA DEV-040 — applicability override fixture (optional)

`ApplicabilityOverrideFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import. Per vessel it adds one FICTIONAL REQUIRE_ADDITIONAL_CONTROL proposal already withdrawn by its synthetic author (REVOKED, two append-only events) pinned to a synthetic non-existent evaluation, so it can never be approved, become ACTIVE or read as CURRENT. No approval, approver, authority grant, OVERRIDE_AUTHORITY policy, evidence or receipt is seeded; a second run adds nothing. Real-PostgreSQL test `ApplicabilityOverridePersistenceTests` is AUTHORED, execution DEFERRED.

## S2-DEV020-01 — profile field provenance fixture (optional)

`VesselProfileFieldSourceFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (normal seed and audit totals unchanged). For each vessel whose profile is still the untouched synthetic import revision 1 and has no field sources, it adds one `imo` declaration: `SyntheticUnverified`, source kind `UNKNOWN`, reference and observation `Unknown`, value state copied from the draft (Missing), declarer empty GUID (allowed only for synthetic rows by the DB trigger). Operator-edited profiles and existing provenance are skipped; a second run adds nothing. It never seeds a declared, verified or fresh source, a policy or a credential. Real-PostgreSQL idempotency/preservation test: `VesselProfileFieldSourcePersistenceTests`.

## RULE-COMPLIANCE-INPUTS-01 — AUTHORED / NOT RUN

Optional administrative `ComplianceInputFixtures.AddMissingAsync` adds only incomplete fictional ClassPack, Msmd and CrewRoleAssessment Evidence/head/binding records. It is not startup data or normal seed activation. Add-missing behavior preserves operator revisions and ordinary receipts. It supplies no files, class pack, role/count values, observed outcome, source qualification, authority, verification, approval or credential. MSMD role and upstream/evaluation references arise from ordinary commands only. Migration, reseed/operator-preservation and composite-FK/rollback test sources are authored; none executed. Normal seed evidence/totals remain historical until the combined gate.

# RULE-OWNING-ADAPTERS-01 — AUTHORED / NOT RUN

Existing incomplete profile fixtures acquire default Missing propulsion/contract-date/reference fields and null construction file only on fresh add-missing import. No extra entity, qualified profile, clean file, attestation or approval is seeded. Historical/operator JSON and immutable history are never reseeded over. Nullable file-binding and exact-outcome receipt columns remain empty for historical rows; no backfill. Actual commands alone create file relationships/receipts. Existing audit totals stay unchanged; PostgreSQL reseed/operator-preservation/immutability test source is authored, not executed.

# EF Core ve seed import

## TUG-OWNING-CONSUMERS-01 — AUTHORED / NOT RUN

Adds an incomplete fictional Tug capability Evidence draft/head/revision/binding
through the existing attributed add-missing importer. Existing operator revisions
are preserved. Exactly three new inserts are expected for the one synthetic Tug;
existing100/101 audit expectations become103/104, unexecuted. Relational/idempotent/
operator-preservation tests accompany it. No measurement, condition factor,
source-qualified calculation policy, certificate file, independent verification,
human authority/decision, device enrollment/key, replay receipt/outcome or lifecycle
is seeded. Offline tables stay empty until genuine authenticated commands.

## REG-SOURCE-DRAFT-01 — AUTHORED / NOT RUN

The existing synthetic import additionally authors one explicitly FICTIONAL Source draft and one FICTIONAL Requirement draft per tenant, each with an immutable initial revision. Deterministic tenant-derived IDs and add-missing behavior preserve operator edits/history. Requirement fixtures cite that tenant's source revision1; they never follow a later source edit. ObservedAt/declaration remain Unknown; provenance is SyntheticUnverified. There is no law text, signature, credential or approved catalog fixture. Eight actual additional entity imports produce eight attributed audit observations (initial total17→25); no-op reseed adds no audits/history/receipts. New PostgreSQL reseed/lineage/rollback tests and adjusted prior seed expectations are AUTHORED ONLY. Migration and test execution are deferred to CORE-BUNDLE-01.

İlk entity'ler: Tenant, Company, Vessel, VesselProfile, TugProfile. AuditEvent seed JSON'dan yüklenmez; importer'ın gerçek yazma işlemleri tarafından üretilir. Bunlar bütün ürün ERD'sinin tamamı değildir.

## Veri sözleşmesi

`backend/seed/synthetic-demo.json`: iki tenant, iki company, üç vessel, üç vessel profile ve bir tug profile. Veriler sentetiktir; gerçek müşteri/crew/PII, kullanıcı veya parola içermez. GT/BP örnekleri yasal uygunluk ya da READY kararı oluşturmaz.

- Manifest sürümlüdür, sabit GUID kullanır, tüm koleksiyonlar zorunludur. Bilinmeyen alanlar, mükerrer kimlik/kod ve tenant dışına çıkan parent ilişkileri reddedilir.
- Her vessel için profile gerekir; yalnız Tug türünde tug profile olur.
- Parent → child sırasıyla eksik kayıtlar eklenir. Mevcut kayıtlar güncellenmez/silinmez; kullanıcının düzenlemesi korunur. Yeni sürümde değişmesi gereken master-data ayrıca migration/change control ile yönetilir.
- Import tek transaction'dır. FK/index/concurrency kontrolü PostgreSQL'dedir. Tenant-scoped compound FK başka tenant'ın company/vessel'ına referansı engeller.
- EF `UseSeeding` ve `UseAsyncSeeding` birlikte tanımlıdır; migration kilidi eşzamanlı initializer'ları serileştirir. Normal API başlangıcında otomatik schema/seed uygulanmaz; ayrı migrator çalışır.
- Üretimde demo import reddedilir. Production varsayılandır; demo için Development veya Test açıkça seçilmelidir. Migration seed olmadan çalıştırılabilir.
- Her yeni operasyonel entity için ilgili fixture/seed ve doğrulama testleri eklenir. Audit, legal evidence, doğrulanmış mevzuat, imzalı karar ve credential gibi kayıtlar sırf tablo boş kalmasın diye sahte “doğrulanmış” veriyle doldurulmaz.

## Windows üzerinde çalıştırma

Güncel SDK kuruluysa `dotnet`; bu çalışma alanındaki yerel SDK için `./.tools/dotnet/dotnet.exe` kullanılır. Yerel SDK komutlarını çalıştırmadan önce:

```powershell
$env:DOTNET_ROOT = Join-Path (Get-Location) '.tools/dotnet'
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
dotnet tool restore
dotnet restore Poseidon.slnx --locked-mode
dotnet build Poseidon.slnx --no-restore
```

Migration ve seed için ayrı geliştirme PostgreSQL veritabanına ait connection string'i process secret/config aracılığıyla `POSEIDON_DATABASE` değişkenine verin; repoya veya loga yazmayın:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run --project backend/Poseidon.DbMigrator -- --seed backend/seed/synthetic-demo.json
```

İkinci çalıştırma eksik yeni kayıt yoksa business ve audit satırı eklemez. Demo olmadan yalnız migration:

```powershell
dotnet run --project backend/Poseidon.DbMigrator
```

Yeni entity/migration ekleme:

```powershell
dotnet ef migrations add ChangeName --context PoseidonDbContext --project backend/Poseidon.Persistence --startup-project backend/Poseidon.DbMigrator
```

## Testler

```powershell
dotnet test --solution Poseidon.slnx --filter-not-trait 'Category=Integration'
dotnet test --solution Poseidon.slnx --filter-trait 'Category=Integration'
```

İkinci komut Docker gerektirir; gerçek PostgreSQL container'ı açar. Docker eksikse integration testleri başarılı/skip sayılmaz, başarısız olur. Kapsam: tekrar import, kullanıcı düzenlemesini koruma, tenant isolation/FK, audit transaction'ı ve mutasyon yasağı; ayrıca senkron migration seed yolu. Henüz HTTP API/React/Playwright senaryosu yoktur.

.NET 10/xUnit v3 için global.json Microsoft.Testing.Platform çalıştırıcısını seçer; eski VSTest `--filter` biçimi kullanılmaz. Backend foundation workflow'u push/PR'da bu iki test grubunu, migration model kontrolünü ve belge aktarım testlerini çalıştıracak şekilde yazıldı. Henüz remote'da çalıştırıldığı doğrulanmadı; frontend/Playwright kapsamını içermez.

Kaynak: [EF Core Data Seeding](https://learn.microsoft.com/en-us/ef/core/modeling/data-seeding).

## DIR-WORKSPACE-01 preparation — NOT RUN

Online company/vessel create does not seed regulatory measurements or profiles. A newly created basic vessel has unknown regulatory data; zero GT/BP, verified evidence or approval is not fabricated. The existing complete synthetic profile manifest and idempotent importer are unchanged.

`core.CommandReceipts` records actual executed online commands; it is an observation/retry record, not an operational catalog to prepopulate. No receipt fixture is imported. API and persistence tests author actual synthetic operations and assert empty initial receipts, atomic write/audit/receipt behavior, tenant scope, append-only protection and reseed preservation. These tests are NOT RUN pending the parent integrated gate. Retention and controlled archive policy remain open; no production cleanup bypass is added.

## VESSEL-PROFILE-DRAFT-01

The existing manifest's vessels receive idempotent regulatory draft fixtures during actual synthetic import. These are separate from legacy VesselProfile/TugProfile measurements: all regulatory fields start Missing, declaration/source observation Unknown, reference `synthetic-demo/draft-v1`, provenance Synthetic. Save time describes the import operation only. Each actual draft insertion produces its immutable initial revision and attributed audit; no approval/verification/signature is seeded. Reseed does not update drafts or add history for existing rows. Three drafts and three revisions add six real audit observations (initial manifest total17). Command receipts remain empty until actual API commands. Gate evidence: [phase report](phases/VESSEL-PROFILE-DRAFT-01.md).

## AUDIT-TRACE-01 authoring — execution DEFERRED

No new historic audit/receipt fixtures or credentials. Existing synthetic imports produce metadata only for their actual audited writes; SeedImport source is explicit and old metadata is never backfilled. The directory API test collection owns one ephemeral PostgreSQL container and creates a distinct registered UUID database for each test, each with real current migrations and a fresh synthetic import. It never substitutes a shared mutable schema/InMemory database or imports a fake successful audit. Ownership, independent migration/row/receipt/trigger/audit isolation and rollback tests are authored, not executed; timings and all verification wait for AUDIT-FILES-BUNDLE-01. [Task/fixture safety contract](tasks/audit-trace-01.md).

## SECURE-FILES-01 authoring — NOT RUN

Each of the three existing synthetic vessels now authors one deterministic metadata-only FileStage with state SyntheticUnverified, empty actor assignment, zero length and explicitly synthetic zero digest placeholders. No byte object, actual scan, StoredFile, signed capability, evidence verification or command receipt is seeded. Import is add-missing, tenant-bound, idempotent and preserves intent/operator state. The three actual inserts add three real write audit observations: initial25→28; one later operation26→29. Existing seed negative assertions remain; revised count and fixture regressions are DEFERRED. These placeholders never satisfy the normal upload metadata policy or become downloadable.


## CREW-ROSTER-01 — AUTHORED / execution DEFERRED

Each existing synthetic vessel additionally receives one FICTIONAL/unverified tenant Person, vessel-local Position (rank/capacity unknown), incomplete Draft Assignment and immutable initial safe revision. IDs are deterministic per entity type and tenant/vessel; add-missing import preserves operator edits. No actual employment period, qualification, credential, medical decision, operational appointment or receipt is seeded. Twelve actual inserts for three vessels add twelve attributed writes (existing fixture34→46); related seed expectations and PostgreSQL reseed/tenant/rollback tests are authored, not run. No change to production import prohibition or normal-request context boundaries.

## EQUIPMENT-MAINTENANCE-01 — AUTHORED / execution DEFERRED

Each existing synthetic vessel additionally authors one FICTIONAL/unverified Asset and initial AssetRevision, one immutable synthetic PMS MaintenanceJob (not TugJob), one incomplete Draft MaintenancePlan and immutable initial calculation/input revision. Deterministic type-scoped IDs; add-missing only, preserving all operator changes. No owners, meter readings, condition observations, completed/verified maintenance, approvals or receipts are seeded. Five actual inserts per vessel author fifteen additional attributed writes: current fixture46→61, one later operation47→62. Counts are expectations, not executed observations. Related current model/migration/reseed/tenant/rollback tests are authored and DEFERRED. Normal API startup and production import prohibition remain unchanged. [Task/source/gate contract](tasks/equipment-maintenance-01.md).

## TUG-FOUNDATION-01 — AUTHORED / execution DEFERRED

The existing synthetic Tug receives one deterministic entirely incomplete draft
TugJob plus its immutable initial source-versioned revision, add-missing only.
Ship fixtures receive no TugJob. Operator edits are preserved. No owner, assignment,
measurement, receipt, dispatch approval, signed decision or credential is seeded.
Two additional real insert audit expectations change63/64 total after the prior61/62;
these totals are authored expectations, not observed execution. Migration/designer/
snapshot and independent PostgreSQL reseed/kind/tenant/immutability cases are authored,
all DEFERRED. [Task and acceptance gaps](tasks/tug-foundation-01.md).


## IMPORT-FOUNDATION-01 — AUTHORED / execution DEFERRED

Each existing fictional crew assignment receives one deterministic incomplete private
Credential declaration and one metadata-only initial CredentialRevision, add-missing
only. Composite tenant/vessel/assignment/person relationships are preserved. No
certificate number, issuer, dates, country, controlled lookup, real PII, verification,
signature, receipt, preview or successful import is seeded. Operator edits are never
updated by reseed. Six additional actual insert expectations change63/64→69/70;
these are authored test expectations, not executed counts. Source numeric precision
remains unresolved, and imported declarations cannot grant eligibility/readiness.
Migration/designer/snapshot, real PostgreSQL preservation/isolation/rollback and actual
API consumers are authored; all execution waits for the larger foundation gate.
[Task/source/remaining gates](tasks/import-foundation-01.md).

## DOMAIN-COMPLETION-01 checkpoint A — AUTHORED / execution DEFERRED

Each existing fictional Person receives an add-missing empty PersonalProfile and metadata-only initial revision. No private values, fake ciphertext, actual keys, files, qualification or effective appointment are seeded. Reseed preserves all columns/operator changes. Six additional insert audit expectations change69/70→75/76; these are authored expectations only. See the DOMAIN-COMPLETION-01 phase report for remaining software and separate deployment/source decisions.

## DOMAIN-COMPLETION-01 checkpoint B — AUTHORED / execution DEFERRED

Each existing synthetic Asset receives one add-missing empty unverified Observation, with no reading/value or observation timestamp. It cannot supply valid current PMS input or verified equipment evidence. Reseed preserves actual operator observations/revocations. Three new insert audit expectations change75/76→78/79; none was executed or observed. Production source/freshness/unit/calibration policy remains external; normalized adapter software is authored.


## FOUNDATION checkpoint F — photo_ref selection, AUTHORED / execution DEFERRED

Existing add-missing empty PersonalProfiles and safe PersonalProfileRevisions receive nullable photo columns only. They remain null; IsPhotoSelection is false for synthetic revisions. No new entity or synthetic active photo, object, clean scan, identity verification or binding is seeded. Current audit expectations78/79 are unchanged and unobserved. New actual API/PostgreSQL authored coverage selects/clears an ordinary scanned synthetic photo, reseeds and asserts operator state and two immutable selection revisions/receipts remain unchanged. Migration/designer/snapshot and all execution remain DEFERRED. [Exact report](phases/FOUNDATION-ACCEPTANCE-BUNDLE-01.md).


## CREW-IDENTITY-CLOSURE-01 — AUTHORED / NOT RUN

New add-missing synthetic Persons now contain no name/employee values, protected ciphertext or identity verification. Existing historical/operator Person rows are never reseeded over. Separate controlled current-rights conversion may encrypt historical values atomically; reseed preserves that state and receipt/history. No new seed entity/verified identity/qualification/photo/key or identity revision is fabricated; prior audit expectations78/79 remain unchanged and unobserved. New API/PostgreSQL and DB-guard/reseed test source is authored, not executed. Migration100000/designer/snapshot require later real generation/parity/application. [Scope](tasks/crew-identity-closure-01.md).

## CREW-LEGACY-CLOSURE-01 — AUTHORED / NOT RUN

Normal add-missing synthetic seed and its unobserved78/79 audit expectations are unchanged. Migration110000 adds nullable protection metadata and immutable reference/source guards without rewriting any historical/operator data or manufacturing capture authority. A separate explicit Test-only `--legacy-crew-browser-fixture` command authors one fictional unsupported old-format batch in fixed synthetic scope through ordinary tenant-scoped System/SyntheticFixture SaveChanges; it accepts no caller actor/scope/content and performs no schema/provider/auth setup. This is an opt-in disposable gate fixture, not normal seed/startup/production data. Add-missing retry preserves prior conversion/operator edits. Attribution/idempotency/preservation/environment-denial tests are authored, never run. No verified evidence/credential/consent/receipt/key is seeded. [Contract](tasks/crew-legacy-closure-01.md).


## OFFLINE-APPLICATION-01 — AUTHORED_UNVERIFIED

Normal add-missing seed creates no enrolled device/key/authority, replay receipt, conflict or resolution. Those are real user-context lifecycle facts and cannot be fabricated by seed. Explicit fictional integration fixtures provision policy only inside test host setup and use ordinary authenticated enrollment/key/replay endpoints. A real PostgreSQL test authors reseed twice preserving these actual synthetic-session mutations and tenant isolation. No real evidence/signature/credential is seeded; prior78/79 expectations unchanged and unobserved. Migration120000/model/designer, all fixtures/tests and provider execution DEFERRED. [Source/contract](tasks/offline-application-01.md).


## TUG-PLANNING-01 — AUTHORED_UNVERIFIED / execution DEFERRED

One add-missing empty SyntheticUnverified DraftPlan and immutable initial revision
now belong to the existing synthetic Tug job. No requested time is copied, and no
assigned Tug, measurement, verified capacity/evidence, appointment, receipt, permit,
decision or credential is seeded. Reseed preserves all operator revisions/links.
Two additional insert-audit expectations change78/79→80/81, never observed counts.
Real PostgreSQL seed/preservation/tenant/kind/history tests are authored, not run.
Migration130000/designer/snapshot and all generation/application wait for the larger
gate. [Task/source and actual remaining gaps](tasks/tug-planning-01.md).


## LIFECYCLE-APPLICABILITY-01 — AUTHORED_UNVERIFIED / NOT RUN

Add-missing fixture adds one incomplete tenant-local DRAFT RuleDraft/RuleRevision
per synthetic tenant. The seed actor remains system:seed-import through audited
SaveChanges; the empty ActorId and SystemSyntheticFixture context in the authoring
row explicitly mean no human appointment/signature. No DSL/legal catalog, observed
input, review, authority, evaluation, receipt, credential or evidence is fabricated.
Reseed preserves operator revisions. Two-tenant authored insert-audit expectations
80/81 become84/85; these are not observed counts or passing evidence. Persistence/
API/domain fixture tests and migration application/parity remain DEFERRED to the
combined gate. [Task and limits](tasks/lifecycle-applicability-01.md).


## HUMAN-DECISION-TRACE-01 — AUTHORED / NOT RUN

Human review events/receipts/appointments and retained evaluations are real lifecycle
facts, not seed catalogs. Normal add-missing seed inserts none; no verified/effective
evidence, decision, authority, signature, credential or fake observed audit is seeded.
Existing incomplete control/evidence fixtures remain unchanged. PostgreSQL reseed
coverage authors a fictional pending review via ordinary audited SaveChanges, reseeds
twice and asserts the actual synthetic-session event/rationale and audit count remain
unchanged. The independent-human API branch explicitly inserts a fictional test-only
pinned evaluation/rule fixture in the disposable owned database, then uses real HTTP
review commands and scanner/file transport. It is neither normal seed nor production
source/sign-off evidence. All generation/migration/fixtures/tests remain DEFERRED to
REGULATORY-CHAIN-BUNDLE-01. [Task](tasks/human-decision-trace-01.md).


## RULE-OPERATION-EQUIPMENT-01 — AUTHORED / NOT RUN

`OperationEquipmentFixtures.AddMissingAsync` is an optional administrative owned-lab fixture: deterministic incomplete CargoPlan/WinchFitment Evidence head/revision/binding per supplied synthetic vessel, plus Operation/ServiceAuthorization drafts for supplied Tugs. The caller uses an explicit transaction and ordinary attributed SaveChanges. It is not wired into normal import/startup, and no API exposes its context. Existing normal seed data/audit expectations are unchanged. Reseed preserves operator heads/revisions and does not backfill a missing relation on an operator record. No file, verified cargo/fitment, issued service authorization, active operation, qualification/catalog, appointment, review, receipt or approval is seeded. EvaluationOwningReferences record real evaluation commands and are never preseeded. Optional fixture idempotency/preservation, real PostgreSQL FK/immutability and command-driven positive/negative tests are authored only. All migration/seed/test execution is NOT RUN. [Exact task contract](tasks/rule-operation-equipment-01.md).


## S2-FLEET-CATALOG-DRAFT-01 — 18.11.2026, AUTHORED / NOT RUN

FleetCatalogDraftFixtures.AddMissingAsync yalnız explicit administrative context ve caller-owned audited SaveChanges ile iki tenant için boş FICTIONAL/SyntheticUnverified katalog draftı/history ekleyebilir. Pending/persisted tekrarlar atlanır; operator revizyonu korunur. Normal SeedImporter/startup çağrısına bağlanmadı; önceki normal seed/audit sayımları değiştirilmedi. Member, accepted katalog/source/schema, vessel type ataması, approval veya legal/operational karar seed edilmez. PostgreSQL fixture/operator-preservation/tenant/immutability testleri yazıldı; koşulmadı. Migration snapshot/designer ve gerçek apply birleşik kapıda uzlaştırılacak.


## PLAN-1511-5201-01 — 18.11.2026, normal seed'e bağlandı

`HrFixtures.AddMissingAsync` normal `SeedImporter` içinde `CrewFixtures` sonrasında çalışır ve yalnız eksik deterministik kayıtları ekler (operatör düzenlemeleri yeniden yazılmaz): her sentetik şirket için `Other / SYNTHETIC-FIXTURE` tanımlayıcısı ve `Employer` rolü (`Synthetic`, `Unverified`); her sentetik gemi için o geminin sentetik Person kaydına (Person.Id = Vessel.Id) bağlı `Draft` employment (`SYN-<gemi kodu>`) ve `Planned` gemi ataması. SCREENS-HR (03.12.2026) her sentetik şirkete bir `Draft` departman (`SYN-OPS`, başlangıç tarihi yok) ekler; onaylı departman seed edilmez, normal seed audit sayısı 113→115 olur. Tüzel kişiler incomplete `Draft` kalır (legal name/ülke/saat dilimi seed edilmez). Doğrulanmış kişi, aktif employment, onaylı atama, fiilî olay, operator/sahip rolü, gerçek sicil numarası veya kişi verisi seed edilmez. Tekrar import satır/audit sayısını değiştirmez (`HrPersistenceTests.Seed_is_idempotent_unverified_and_contains_no_approved_or_actual_records`). [Görev](tasks/plan-1511-5201-01.md).

ControlledDocumentFixtures.AddMissingAsync (PLAN-1511-5802) yalnız explicit administrative context ve caller-owned audited SaveChanges ile her gemi için bir boş FICTIONAL/SyntheticUnverified kontrollü belge kabuğu ve tek SYNTHETIC_SEED CREATED custody olayı ekler. Pending/persisted tekrarlar atlanır. Revizyon, dosya, karantina çıkışı, yayın, doğrulama, legal hold, saklama politikası, imha kararı veya domain bağlantısı seed edilmez; saklama UNCONFIGURED kalır ve imha kapalıdır. Normal SeedImporter/startup çağrısına bağlanmadı; mevcut seed/audit sayımları değişmedi.

## S6 WP-A DEV-044 renewal workflow — no new seed rows

CertificateRenewalFixtures still seeds only one incomplete SyntheticUnverified DRAFT
renewal (State column defaults to DRAFT). No transition, application, issued candidate,
human verification, completion or CertificateSupersession row is ever seeded: those are
attributable human workflow decisions and must come from real audited commands.

## S7 WP-D DEV-104 pre-survey checklist — optional fixture, AUTHORED / PG DEFERRED

`PreSurveyChecklistFixtures.AddMissingAsync` is an explicit administrative fixture and is not
wired into `SeedImporter`. It adds one FICTIONAL `SyntheticUnverified` checklist per supplied
vessel from the `STARTER_UNAPPROVED` annual template, linked to the synthetic certificate. All
items stay OPEN. No owner, due date, evidence, finding, plan date, port call, verification or
receipt is seeded. Persisted or pending repeats are skipped, and operator revisions are never rewritten.

## S7-WPB-20261120 — TowEquipmentFixtures (AUTHORED / PG DEFERRED)

Each synthetic Tug receives one FICTIONAL tow equipment declaration per kind (Winch, TowHook,
Towline, EmergencyRelease, FiFi) with its initial immutable revision: condition Unknown,
criticality not assessed, no SWL/test dates/PMS or certificate links, provenance
SyntheticUnverified, deterministic IDs, add-missing only. One Tug adds ten attributed seed
writes. No assignment proposal, Tug Master acknowledgement, Chief Engineer verification,
GO/NO_GO decision or receipt is ever seeded; every seeded item stays UNKNOWN (REVIEW_REQUIRED).
Any exact seeded audit-count expectation in deferred PostgreSQL tests must add these ten writes.

## S8 WP-B DEV-110 critical spare — optional fixture, AUTHORED / PG DEFERRED

`CriticalSpareFixtures.AddMissingAsync` is an explicit administrative fixture and is not wired into
`SeedImporter` (default seed audit counts are unchanged). It adds one FICTIONAL `SyntheticUnverified`
critical spare per supplied vessel with criticality `UNKNOWN`, no stock count and no min/max, so its
projection is `STOCK_UNKNOWN` (review required). No technical requisition, approval, work order
release/execution, evidence or receipt is seeded: release, verification, closure and requisition
decisions are attributed human records. DB CHECKs reject synthetic execution rows beyond
RELEASED/IN_PROGRESS and synthetic requisition rows beyond PROPOSED.

## S9 WP-A DEV-058/059 departure readiness — no fixture by design

DEV-058 readiness is a computed projection over owning sources and stores nothing. DEV-059 Master
departure decisions (`ship.DepartureDecisions`) and their receipts are signed human safety records and
are never seeded: no RELEASE, HOLD or DENY, no receipt and no Master appointment exist in any fixture.
DB CHECKs allow RELEASE only against a CURRENT READY assessment by the Master duty. Default seed audit
counts are unchanged.

## S10-WPA DEV-113 — industry assurance fixture (optional)

`AssuranceFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default seed and audit totals unchanged). Per seeded SHIP vessel it adds one FICTIONAL empty DRAFT SIRE 2.0 inspection header with `Provenance=SyntheticUnverified`, classification `UNKNOWN` and applicability `REVIEW_REQUIRED` (the synthetic vessel declares no ship type). No mapping version, staged import, accepted item, finding, field evidence, acceptance, finding→action link or audit pack is seeded. DB checks keep every finding `OPEN`/`UNVERIFIED`, every evidence row `UNVERIFIED`, every audit pack labelled `SYSTEM_COMPILATION_NOT_OFFICIAL_RECORD` and an import decision by someone other than its importer. Add-missing; operator edits are kept.

## S11-WPD DEV-074/094/075 — UAT run fixture (optional)

`UatFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import
(default seed and audit totals unchanged). Per tenant it adds one FICTIONAL OPEN ship UAT run (role MASTER) and one
FICTIONAL OPEN tug UAT run (role TUG_MASTER) with pseudonym `FICTIONAL-<SCOPE>-01`, environment LAB, facilitated by a
deterministic synthetic actor id without membership, provenance `SyntheticUnverified`. No outcome, finding, UAT
threshold, submission, attestation, support check, pilot gate decision, Product Owner appointment or receipt is seeded;
DB CHECK `CK_UatRun_Synthetic` rejects a synthetic run leaving OPEN. UAT thresholds, attestations and go/no-go decisions
are human records and are never seeded. Add-missing; operator edits are preserved. Real-PostgreSQL test
`Readers_without_permission_are_denied_unknown_runs_are_not_found_and_the_uat_fixture_is_opt_in_fictional_and_open` is
AUTHORED, execution DEFERRED to CI.

## SCREENS-CREW — crew planning fixture (optional)

`CrewPlanningFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default
seed and audit totals unchanged). Per tenant it adds one incomplete FICTIONAL competence definition (`DRAFT`). Per synthetic crew
assignment it adds one unverified work/rest draft for 2026-01-01 (4 h of work, the remaining 20 h are not recorded), one vacant
emergency duty and one incomplete rotation plan. Nothing is submitted, verified, published or acknowledged. Add-missing; operator
edits are preserved. Real-PostgreSQL test `Crew_planning_fixture_is_add_missing_and_seeds_only_drafts` is AUTHORED, execution DEFERRED.

## SCREENS-VOYAGE — voyage record fixture (optional)

`VoyageRecordFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default
seed and audit totals unchanged). Per synthetic ship it adds one incomplete FICTIONAL watch handover draft and one incomplete
FICTIONAL voyage draft (`FICTIONAL-V001`). Nothing is offered, accepted, planned, assessed or decided. Add-missing; operator edits
are preserved. Real-PostgreSQL test `Voyage_fixture_is_add_missing_and_seeds_only_drafts` is AUTHORED, execution DEFERRED.

## SCREENS-CYBER — cyber record fixture (optional)

`CyberRecordFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default
seed and audit totals unchanged). Per synthetic vessel it adds one unclassified FICTIONAL system (`FICTIONAL-SYSTEM`) and one
incomplete FICTIONAL control draft (`FICTIONAL-CONTROL`), and per company of these vessels one unclassified FICTIONAL system.
Nothing is submitted or reviewed, no evidence is linked and no case is opened. Add-missing; operator edits are preserved.
Real-PostgreSQL test `Cyber_fixture_is_add_missing_and_seeds_only_drafts` is AUTHORED, execution DEFERRED.

## SCREENS-CARGO — cargo record fixture (optional)

`CargoRecordFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import (default
seed and audit totals unchanged). Per synthetic ship it adds one incomplete FICTIONAL cargo declaration draft (`FICTIONAL-C001`)
of unknown form, without a UN number, class, group, quantity or document. Nothing is submitted, observed or reviewed. Add-missing;
operator edits are preserved. Real-PostgreSQL test `Cargo_fixture_is_add_missing_and_seeds_only_drafts` is AUTHORED, execution DEFERRED.

## PILOT-KIT DEV-076..079/095/096/121 — pilot program fixture (optional)

`PilotProgramFixtures.AddMissingAsync` is an explicit administrative fixture, not wired into normal startup/seed import
(default seed and audit totals unchanged). Per tenant with a ship vessel it adds one FICTIONAL pilot program header (first
ship and first tug by code, start 2026-12-01, time zone UTC) with provenance `SyntheticUnverified`, created by a
deterministic synthetic actor id without membership. No checklist link, feedback, issue, measurement, week close, program
decision, Product Owner appointment or receipt is seeded. The API refuses week close and program decisions on a synthetic
program (`synthetic_program_not_decidable`) and refuses to link any `SyntheticUnverified` record as pilot evidence.
Add-missing; operator edits are preserved. Real-PostgreSQL test
`Pilot_program_readers_without_permission_are_denied_feedback_needs_retention_and_the_fixture_is_opt_in_fictional` is
AUTHORED, execution DEFERRED to CI.

## USER-ADMIN-01 — runtime membership administration — no new seed rows by design

`identity.MembershipGrantRevisions` / `identity.MembershipGrantVessels` and admin-provisioned accounts/memberships
(`Source = AdminProvisioned`) get **no seed fixture**. A grant revision is an attributed administrator decision that
confers authority (role bundles, permissions, tenant-wide/vessel scope); seeding one would fabricate an authorization
decision and, for a real IdP subject, a working login. No IdP account, password, hash, token or credential is seeded
(the account stays in the IdP). The existing optional `AccountMembershipFixtures` (`.invalid` issuer,
`SyntheticUnverified`, no grant) is unchanged and still confers nothing: only `AdminProvisioned` rows with a grant
revision resolve to an actor. Demo use: an administrator creates memberships through `/app/user-admin`; every row is
then attributed and EF-audited. Default seed import and its audit totals are unchanged.

## USER-ADMIN-02 — membership invitations — no new seed rows by design

`identity.MembershipInvitations` and `Invited` memberships get **no seed fixture**. An invitation row carries the hash of a
live single-use credential (the link token); seeding one would fabricate a usable acceptance path or an administrator
decision. Existing `AdminProvisioned` rows from USER-ADMIN-01 are not rewritten: they keep their subject and state and are
treated as already accepted (migration `20261124100002_UserAdministrationInvitations`). Default seed import and its audit
totals are unchanged.

## USER-ADMIN-03 — invitation e-mail outbox and tenant invitation lifetime — no new seed rows by design

`identity.InvitationDeliveries` gets **no seed fixture**: a queued row carries a live invitation token ciphertext and a
terminal row claims a delivery outcome (`SENT`) that never happened. `identity.TenantInvitationSettings` gets none
either: a tenant lifetime is an attributed administrator setting; without a row the 24 h 54.01 source default applies.
No SMTP host, user or password is seeded or committed (operator secret reference only). Default seed import and its
audit totals are unchanged.

## OPEN-GOVERNANCE — company rules (`config.CompanyRules`), opt-in

`CompanyRuleFixtures` is loaded only with `--demo-fixtures`. It adds one complete **DRAFT** per tenant and rule kind that has no rule yet. Every
title and basis says FICTIONAL, the provenance is `SyntheticUnverified`, and the rules tab shows "Fictional example for testing". No approval is
seeded: a person approves the draft, and only then the step it belongs to opens. The import adds missing rows only and never overwrites a rule of
the company. Impact assessments, steps, closings, releases and approvals get no seed rows, because each of them is a record of a person.

## OPEN-KNOWLEDGE — five more rule kinds, opt-in

`CompanyRuleFixtures` also adds one FICTIONAL **DRAFT** for `CARGO_RULE_SET`, `SAFETY_CULTURE_METHOD`, `CUSTOMER_VALUE_METHOD`, `COPILOT_USE_RULE` and
`CONFIDENTIAL_REPORTING_RULE`. The assistant draft allows only the test service without AI. Learning cards, published measures, measured values, cargo
reviews and answers get no seed rows: each of them is a record or a decision of a person, and answers are never stored.

## OPEN-CYBER-CREW — seven more rule kinds, opt-in

`CompanyRuleFixtures` also adds one FICTIONAL **DRAFT** for `CYBER_SEVERITY_SCALE`, `CYBER_RESPONSE_METHOD`, `CYBER_CLOSURE_RULE`, `CYBER_REQUIRED_CONTROLS`,
`CREW_HANDOVER_RULE`, `REQUIRED_CERTIFICATES` and `REQUIRED_EVIDENCE`. The synthetic rotation draft gets its first history row with it. Cyber steps, restore
tests, authorisations and approvals get no seed rows: each of them is a record or a decision of a person.
## CONFIG-REPORTS — tenant code list and added fields (`config.TenantDefinitions`), opt-in

`TenantDefinitionFixtures` (v6 system-lookups / dynamic-fields) is loaded only with `--demo-fixtures`. Per tenant it adds one FICTIONAL **DRAFT** code
list `KURGUSAL_ONCELIK` (three KURGUSAL values) and one FICTIONAL **DRAFT** set of added fields for the management of change form (`MOC`: a required
choice from that list, a cost number, a target date and a conditional text `kurgusal_gerekce` shown and required only when the priority is `HIGH`
— UAT3-DYNFIELD-CONDITIONS-20261207), both `SyntheticUnverified` with no author. Nothing is published: a second account with
`config.approve` publishes the list and then the fields. A tenant definition of the same kind and code (any revision) always wins over the example.
No saved report, schedule, report run or tenant branding is seeded: they belong to a person or are a tenant decision.

## FIELDS-SAFETY — muster list draft (`hse.SafetyRecords`), opt-in

`SafetyRecordFixtures` is loaded only with `--demo-fixtures`. It adds one FICTIONAL, incomplete muster list **DRAFT** per seeded ship (scenario fire,
two duties without a person, no date). It cannot be submitted before a tester chooses the people, and a second account approves it. Drills, support
requests, acknowledgements, departure information and event files get no seed rows, because each of them is a record of a person. Add-missing only.

`PermitToWorkFixtures` (PTW, 50.01 Rev3 N19-N39) is loaded only with `--demo-fixtures`. Per seeded vessel it adds one FICTIONAL, incomplete permit-to-work **DRAFT** (title and location only) with one `CREATE` event: no work type, team, risk link, period, isolation point, gas reading, submission, approval, activation, handback or receipt. DB CHECKs reject a synthetic permit outside DRAFT or CANCELLED or with a submitter/approver. `CompanyRuleFixtures` adds unapproved FICTIONAL drafts of `PTW_WORK_TYPES` and `PTW_GAS_LIMITS`; the gas numbers are test values, not expert thresholds, and no permit gate opens until another person approves the company's own values. Add-missing; operator edits are preserved.

## IDEAS-RISK — employee idea draft (`ideas.Ideas`), opt-in

`IdeaFixtures` is loaded only with `--demo-fixtures`. It adds one FICTIONAL, incomplete idea **DRAFT** per seeded company (no topic and no
proposal, so it cannot be sent as it is). No submission, evaluation, score, benefit measurement, recognition nomination or periodic risk review is
seeded: each of them is a record of a person. `CompanyRuleFixtures` adds one unapproved FICTIONAL draft each of `IDEA_EVALUATION_METHOD` (three
criteria, anonymous sending allowed) and `RISK_REVIEW_INTERVAL` (hot work and enclosed space 180 days, maintenance 365 days); nothing can be
evaluated and no review date exists until a second account approves them. Add-missing only.

`CompanyRuleFixtures` also adds one unapproved FICTIONAL `CYBER_INVENTORY_RULE` draft (QA RAD-005 m1/m2) with a title and a basis only: no age limit
for the last check of a digital system and no allowed dotted software version. No number of days is invented; until the company enters its own and a
second account approves it, no inventory entry is old and a four-part dotted version stays refused as a network address. Add-missing only.

## HR-PARTIAL-SCREENS — position catalog, training plan item, qualification review (`hr.PositionDefinitions`, `hr.TrainingPlanItems`, `hr.QualificationReviews`), opt-in

`HrTalentFixtures` is loaded only with `--demo-fixtures`. Per seeded tenant it adds one FICTIONAL catalog position `FIC-DECK-RATING` (Active,
revision 1 `Create`, no certificate or competence reference: the company enters its own). When the tenant already has a person, it adds one
FICTIONAL training plan item in **Planned** (no due date, no planned date, no provider, `Manual`, one `Create` event) and one FICTIONAL
qualification review in **Open** (no decision). No completion, verification, fitness-for-duty statement, review decision, evidence reference or
vessel position link is seeded: each of them is a record of a person. Deterministic ids; add-missing only, operator edits are kept. Real-PostgreSQL
execution of the fixture is DEFERRED to the bundle gate (CI).

## REWARD-INCENTIVE — rubric and catalog drafts (`reward.RewardDefinitions`), opt-in

`RewardFixtures` is loaded only with `--demo-fixtures`. Per seeded tenant it adds one FICTIONAL rubric **draft** `FIC-RUBRIC-STARTER` (three
criteria, weights 0.4/0.4/0.2, scores 0-5) and one FICTIONAL catalog **draft** `FIC-CATALOG-CERTIFICATE` (NON_MONETARY, 0 EUR, FINITE stock 10).
Nothing is submitted or published: a second person must approve. No program setting, review, verified evidence, decision, ledger entry,
budget, award or appeal is seeded: each of them is a record of a person. Deterministic ids; add-missing only, operator edits are kept.
Real-PostgreSQL execution of the fixture is DEFERRED to the bundle gate (CI).

## UAT5-ACCESS — tenant role draft (`identity.TenantRoles`, `identity.TenantRoleRevisions`), opt-in

`TenantRoleFixtures` is loaded only with `--demo-fixtures`. Per seeded tenant it adds one FICTIONAL tenant role `KURGUSAL_ORNEK_ROL`
("KURGUSAL örnek rol (taslak)") with a single **Draft** revision (Today and Fleet: View). Provenance is `SyntheticUnverified`, so the role can never
be published (CHECK `CK_TenantRoles_Closed`, the storage guard and the publish command refuse it), never assigned (assignment needs a published
role) and never edited or revised by a person. No publication, assignment, approval or command receipt is seeded. Deterministic id
(`TenantRoleFixtures.RoleId(tenant)`); add-missing only, an existing role with the same id or code is kept. Real-PostgreSQL execution of the fixture
(`DirectoryWorkspaceTests.Tenant_role_fixture_is_add_missing_and_never_published`) runs in CI.

## IDENTITY-LOCAL-01 — job titles and fictional user groups (`identity.JobTitles`, `identity.UserGroups`), opt-in

`IdentityOrganizationFixtures` is loaded only with `--demo-fixtures`, after the tenant-role fixtures. Per seeded tenant it adds three job titles
(FLEET_MANAGER "Filo Müdürü", SUPERINTENDENT "Teknik Süpervizör", CREWING_OFFICER "Personel Sorumlusu") and two FICTIONAL, empty user groups
(KURGUSAL_FILO_OFISI, KURGUSAL_TEKNIK_EKIP) with no member, role or permission link. **No account, login credential, password hash, TOTP secret,
recovery code, token, session, external login, profile, identity policy revision, platform setting or command receipt is seeded**: a sign-in
credential is only ever set by a person (invitation acceptance, a reset link) or by the operator CLI `identity set-password`, which reads the
password from stdin. Deterministic ids (SHA-256 of tenant + code); add-missing only, operator edits are kept. Real-PostgreSQL execution of the
fixture is DEFERRED to the bundle gate (CI).

## NP-02 — towage weather example (`tug.WeatherRecords`, `tug.WeatherRevisions`), opt-in

`TugWeatherFixtures` is loaded only with `--demo-fixtures`. For the synthetic towage job of each seeded tug it adds one FICTIONAL forecast whose
window lies in the past and whose visibility and current are empty, so it can never make a weather check pass; it is a DRAFT that nobody verified. `CompanyRuleFixtures` adds one
FICTIONAL **draft** each of `TUG_WEATHER_LIMITS` and `CREW_REST_RULE` (the latter with a counting method, a shortest rest period of 1 hour and a FICTIONAL reference); nothing is approved. No GO, no verified evidence. Deterministic id; add-missing only, a corrected or
withdrawn record is kept. Real-PostgreSQL execution: `DemoFixtureCommandPostgresTests`.

## NP-03 — due date reminder rules (`engagement.DueNoticeRules`), opt-in

`DueNoticeFixtures` is loaded only with `--demo-fixtures`. Per seeded tenant it adds five clearly FICTIONAL rules, one for each source (vessel
certificate, crew certificate, drill, planned training, temporary change), all as incomplete **Draft** revisions with provenance
`SyntheticUnverified` and no writer. The unanswered questions stay unanswered, so a person has to complete a rule and a second person has to approve
it before anything is sent. **No approval, raised reminder, delivery, e-mail address, preference or command receipt is seeded.** Deterministic ids;
add-missing only, an existing rule is kept.

## NP-11 — Master's SMS review and crew appraisal templates, opt-in

With `--demo-fixtures` only. `SmsReviewFixtures` adds one FICTIONAL, unfinished review draft per vessel (no section answered, nothing submitted, acknowledged or
accepted). `CrewAppraisalFixtures` adds one FICTIONAL appraisal template draft `FIC-APPRAISAL` per tenant, without a company basis, so it cannot be submitted as it is.
No appraisal of a person, rating, comment, acknowledgement, approval or interval approval is seeded. Deterministic ids (SHA-256); add-missing only, operator edits are kept.

## NP-06 / NP-09 — Crew self-service and starter risk templates, opt-in

With `--demo-fixtures` only. `SelfServiceFixtures` adds, for each synthetic crew person of `CrewFixtures`, one FICTIONAL certificate DRAFT without a document and
one FICTIONAL open correction request (`SyntheticUnverified`). No account link, file, review, verification or answer is seeded, so no draft ever counts as a certificate.
Per tenant it copies the starter proposal `RT-STARTER-HOT-WORK` into one FICTIONAL risk template DRAFT `FICTIONAL-STARTER-HOT-WORK` with its `RiskStarterCopies` record;
it has no approval owner, so it cannot be submitted as it is, and nothing is published. No risk method (matrix) is seeded. Deterministic ids (SHA-256); add-missing only.
