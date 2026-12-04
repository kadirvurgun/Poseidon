# SCREENS-CREW: Mürettebat ve yetkinlik ekranları

Dal: `feature/screens-crew`, taban `integration/full-screens-20261203`. Durum: **AUTHORED_UNVERIFIED**. Kod ve testler yazıldı; API projesi, testler ve frontend derlenmedi, hiçbir test çalıştırılmadı. Yalnız Domain ve Persistence, EF migration üretilirken derlendi.

Kaynak: 13.05 ekran sözleşmeleri; 53.02 Rev3 (paragraf 24-157, 187-274), 58.04 (74-160, 637-717), 61.02 (145-198, 2250-2278), 52.01 (1908-1980), 53.01 (799-800, 1998-2060), 90.01 (371).

## Açılan ekranlar

| Ekran | 13.05 kimliği | Rota | Okuma yetkisi (`crew.read` ile) |
|---|---|---|---|
| Personel yetkinlik havuzu | competency-pool | `/app/competency-pool`, `/new`, `/{id}` | crew.competence.read |
| Yetkinlik yönetimi | competency-management | `/app/competency-management/{gemi}` | crew.competence.read |
| Vardiya ve dinlenme | watchkeeping | `/app/watchkeeping/{gemi}` | crew.work_rest.read |
| Acil durum rol hazırlığı | emergency-role-readiness | `/app/emergency-role-readiness/{gemi}` | crew.emergency_role.read |
| Göreve uygunluk | crew-eligibility | `/app/crew-eligibility/{gemi}` | crew.eligibility.read |
| Mürettebat rotasyon planı | crew-rotation-planner | `/app/crew-rotation-planner/{gemi}` | crew.rotation.read |
| OCIMF mürettebat matrisi | ocimf-crew-matrix | `/app/ocimf-crew-matrix/{gemi}` | crew.competence.read |
| Yorgunluk ve çalışma/dinlenme | fatigue-intelligence | `/app/fatigue-intelligence/{gemi}` | crew.work_rest.read |

Gemi seçilmeden açılan adres gemi listesini gösterir.

- Yayımlama, doğrulama ve plan incelemesini kaydı hazırlamayan başka biri yapar. Kural sunucudadır.
- Yalnız başka birinin doğruladığı çalışma/dinlenme kaydı sayılır. Kaydı olmayan süre UNKNOWN kalır, dinlenme sayılmaz.
- Kullanılan iki sınır kaynakta yazanlardır: her 24 saatte en az 10 saat, her 7 günde en az 77 saat. 08.01 satır 32 hâlâ REVIEW ve onaylı kural paketi yok. Bu yüzden sınırın üstünde olmak "uyumlu" diye gösterilmez ve uygunluk sonucu REVIEW_REQUIRED kalır.
- Uygunluk ekranı gerekçeleri ve eksikleri gösterir, onay üretmez. Yorgunluk puanı, sağlık verisi, kişi sıralaması ve OCIMF eşiği yoktur.

## Yeni kayıtlar

`crew` şemasında yetkinlik tanımı ve sürümleri, çalışma/dinlenme kaydı ve sürümleri, acil durum görevi, rotasyon planı. Migration `20261204000100_CrewPlanning`. Sentetik örnekler yalnız taslaktır (`Seeding/CrewPlanningFixtures.cs`, `docs/seed-data.md`).

## Yeni uçlar

Hepsi `DirectoryRead` politikasındadır. GET profili NATIVE-READ-1, POST profili NATIVE-COMMAND-1. Yazma uçları CSRF, Idempotency-Key ve `expectedVersion` ister.

| Uç | operationId | Yetki |
|---|---|---|
| GET `/api/v1/competency-pool` | CompetencePoolList | crew.competence.read |
| POST `/api/v1/competency-pool` | CompetenceDefinitionSave | competence.catalog.edit (kiracı geneli) |
| GET `/api/v1/competency-pool/{id}` | CompetenceDefinitionDetail | crew.competence.read |
| POST `/api/v1/competency-pool/{id}/state` | CompetenceDefinitionState | edit veya competence.catalog.publish (kiracı geneli) |

`/api/v1/vessels/{vessel}/crew` altında:

| Uç | operationId | Yetki |
|---|---|---|
| GET `competency-management` | CompetenceManagement | crew.competence.read |
| GET `eligibility` | CrewEligibilityOverview | crew.eligibility.read |
| GET `emergency-roles` | CrewEmergencyRoles | crew.emergency_role.read |
| POST `emergency-roles` | CrewEmergencyDutySave | crew.emergency_role.write + crew.write |
| GET `ocimf-matrix` | OcimfCrewMatrix | crew.competence.read |
| GET `rotation-plans` | CrewRotationPlans | crew.rotation.read |
| POST `rotation-plans` | CrewRotationPlanSave | crew.rotation.write + crew.write |
| POST `rotation-plans/{id}/state` | CrewRotationPlanState | crew.rotation.write + crew.write veya crew.rotation.review |
| GET `work-rest` | CrewWorkRest | crew.work_rest.read |
| POST `work-rest/ledgers` | CrewDutyLedgerSave | crew.work_rest.write + crew.write |
| GET `work-rest/ledgers/{id}` | CrewDutyLedgerDetail | crew.work_rest.read |
| POST `work-rest/ledgers/{id}/state` | CrewDutyLedgerState | crew.work_rest.write + crew.write veya crew.work_rest.verify |

## Doğrulama

| Kontrol | Durum |
|---|---|
| `CrewPlanningPolicyTests` (Domain) | DEFERRED |
| `CrewPlanningTests` (API, PostgreSQL) | DEFERRED |
| `CrewPlanningWorkspace.test.tsx` | DEFERRED |
| API derleme, `tsc`, ESLint, Vite, i18n ve yardım kapıları, tarayıcı yolculuğu | DEFERRED |
| Migration'ın veritabanına uygulanması | DEFERRED |
| 14 dil çevirisi ve TR/EN kılavuzların insan incelemesi | Yapılmadı (`reviewed: false`) |

## Yapılmayanlar

- **Rotasyon planı onayı ve uygulaması kapalı.** Donatım bağlantısı, önerilen gemideki uygunluk, seyahat/vize kaynağı ve devir teslim kuralı yok. Ekran bu engelleri listeler.
- **Onaylı STCW/MLC kural paketi, muafiyet ve telafi dinlenmesi yok.** Kaynak onayı bekler.
- **Kişinin kendi teyidi, görev kabulü ve talim katılımı kaydedilmiyor.** Bu kontroller UNKNOWN kalır.
- **Planlanan vardiya çizelgesi ve planlı faaliyetten yorgunluk öngörüsü yok.**
- **OCIMF alanları eksik:** uyruk, yeterlik belgesi ülkesi/sınıfı, rütbe ve gemi tipi deneyimi, İngilizce, kural sonucu ve inceleme. Kaynağı olmadığı için ekranda "kayıtlı değil" listesindedir.
- **Yetkinlik havuzunda** toplu içe aktarma ve çok dilli tanım metni yok.

## Entegrasyon notları

- OpenAPI, `api.d.ts` ve rota anlık görüntüsü yeniden üretilmeli. Ekranlar yeni uçları `crew-planning-api.ts` içindeki çözücülerle okur.
- `contracts/security/s1-current-scope.v1.json`: 7 işlem eklendi; toplam sayılar entegrasyonda üretilecek.
- Migration sırası ve `PoseidonDbContextModelSnapshot` başka dallarla birleştirilmeli. Migration kimliği elle `20261204000100` yapıldı; 31 günlük sınır `744 hours` olarak yazıldı.
- Yeni yetkiler hiçbir rol paketine eklenmedi. Verilmezse vardiya, yorgunluk, acil durum ve rotasyon ekranlarının menü girişi görünmez.
- `ICrewWorkRestSource` artık doğrulanmış kayıtları okuyan `LedgerCrewWorkRestSource` ile kayıtlı. Sonuç durumu yine UNKNOWN, gerekçe daha açıktır.
- Sekiz anahtar `WorkspaceEndpoints`, `WorkspaceLensEndpoints`, `WorkspaceDestinationLabels` ve frontend menü listelerine eklendi. Başka dallar aynı satırları değiştirdiyse çakışma beklenir.
- `hr-api.ts` çözücü yardımcıları dışa açıldı; `HrForm` tarih, sayı ve çok satırlı alan türlerini destekler.

## Independent QA follow-up (2026-12-04, `5f1b4864`: ACCEPT-WITH-NOTES)

- Fixed: append-only and duty-separation triggers for `CompetenceDefinitionRevisions` and `DutyLedgerRevisions`; the OCIMF matrix refuses a future date and records `CrewProfileRead` per person whose protected fields were read.
- Decided: the rest evaluation joins the person's verified records on all vessels (58.04 is person based). A reader with only `crew.eligibility.read` sees the reason code, never the record or the vessel.
- Open: a rotation plan remembers only its last preparer and submitter. There is no approval step yet; a revision history is required before one is opened.
- Open: the new database guards are covered by PostgreSQL tests that run only in CI.

## Independent QA follow-up (wave 3, 2026-12-04)

- F3: reviews of rotation plans and duty ledgers, and the publish, return and retire steps of a competence definition, need exactly one human membership (403 `human_actor_required`). The `canReview`, `canVerify` and `canPublish` flags follow the same rule. PostgreSQL tests are written and DEFERRED.
- Fixed, duty ledger: everybody who ever recorded, submitted or reopened a record stays excluded from verifying or returning it, also after an earlier verification.
- Fixed, competence definition: the content being published is the current revision, whoever wrote its parts and whenever. A person is excluded after a save, submission or revision since the last publication; after any change of the title or the statement, because a later text builds on the earlier one; and as long as another field still has a value that this person set. A person whose value was replaced, or who only submitted or published an earlier version, wrote nothing of it and can publish. So three people are always enough when one of them never wrote.
- Both rules read the existing append-only history, so they also cover older records. Migration `20261204094324_CumulativeCrewAuthors` replaces only the two trigger functions `crew.guard_duty_ledger_review()` and `crew.guard_competence_definition_review()`.
- Risk assessment (same finding, DEV-105): authors and submitters come from the revision history, so an edit or an amendment does not make them independent reviewers. The safety work queue follows the same rule.
- Tests without a database: `CrewPlanningPolicyTests`, `RiskPolicyTests`, `DecisionActorPolicyTests`. PostgreSQL tests with three people in `CrewPlanningTests` and `RiskAssessmentApiTests` are written and DEFERRED.
- Open: a rotation plan still remembers only its last preparer and submitter (see above); its approval step is closed.
