# SCREENS-HR: İK ekranları (personel, istihdam, organizasyon, atama)

Dal: `feature/screens-hr`, taban `integration/full-screens-20261203`. Durum: **AUTHORED_UNVERIFIED**. Kod ve testler yazıldı; derleme, tip denetimi ve testler çalıştırılmadı.

Kaynak: 52.01 Rev6 (HR01, HR03, HR04, HR05; paragraf 404-418, 952-971) ve 13.05 ekran sözleşmeleri `people-workspace`, `crew-assignments`.

## Açılan ekranlar

| Ekran | 13.05 kimliği | Rota |
|---|---|---|
| Kişi listesi, kişi ekleme, kişi kartı | people-workspace | `/app/people-workspace`, `/new`, `/{personId}` |
| İstihdam kaydı | people-workspace | `/app/people-workspace/employment/{id}` |
| Şirket, departman, pozisyon | people-workspace | `/app/people-workspace/organization`, `/organization/{companyId}`, `/positions` |
| Atama planı, gerçekleşen giriş/çıkış | crew-assignments | `/app/crew-assignments`, `/new`, `/{id}` |

- Kişi tektir: İK ekranı `crew.Persons` satırını kullanır. Kişi kartı aynı kişinin mürettebat kartlarına bağlanır.
- Ad, mevcut `CrewIdentityPolicy` ile açılır. Yetki yoksa sunucu adı hiç göndermez; istihdam ve atama alanları da yetki yoksa `null` gelir.
- Arama metni adres çubuğuna ve denetim kaydına yazılmaz. Arama isteği GET sorgusudur; ters vekil sunucunun erişim kaydında sorgu metninin tutulmadığı entegrasyonda doğrulanmalıdır.
- Plan ile gerçekleşen ayrıdır. Giriş kaydı uygunluk veya gemide bulunma kanıtı sayılmaz.
- Pozisyonlar yalnız gemilerin mürettebat beyanlarıdır, onaylı katalog değildir.
- Sözleşme, değişim personeli, devir teslim, seyahat ve uygunluk alanlarının kaynağı yok; ekranda "kaydedilmiyor" yazar.

## Yeni uçlar (OpenAPI ve `api.d.ts` entegrasyonda üretilecek)

Hepsi `DirectoryRead` politikası ve kiracı genelinde kapsam ister.

| Uç | operationId | Profil | Yetki |
|---|---|---|---|
| GET `/api/v1/hr/workspace` | HrGetWorkspace | NATIVE-READ-1 | herhangi bir İK okuma yetkisi |
| GET `/api/v1/hr/people` | HrListPeople | NATIVE-READ-1 | hr.person.read (şirket süzgeci: ayrıca hr.employment.read) |
| POST `/api/v1/hr/people` | HrCreatePerson | NATIVE-COMMAND-1 | hr.person.write (ad için ayrıca mürettebat kimlik yazma) |
| GET `/api/v1/hr/departments` | HrListDepartments | NATIVE-READ-1 | hr.organization.read |
| GET `/api/v1/hr/departments/{id}` | HrGetDepartment | NATIVE-READ-1 | hr.organization.read |
| POST `/api/v1/hr/departments` | HrCreateDepartment | NATIVE-COMMAND-1 | hr.organization.write |
| PUT `/api/v1/hr/departments/{id}` | HrUpdateDepartment | NATIVE-COMMAND-1, BODY_EXPECTED_VERSION | hr.organization.write |
| POST `/api/v1/hr/departments/{id}/status` | HrChangeDepartmentStatus | NATIVE-COMMAND-1, BODY_EXPECTED_VERSION | hr.organization.write (onay/kapatma: ayrıca hr.organization.approve) |

Var olan kişi, istihdam ve atama okumalarına isteğe bağlı alanlar eklendi (`displayName`, `nameState`, `crewRecords`, `person`).

## Doğrulama

| Kontrol | Durum |
|---|---|
| `HrWorkspaceApiTests`, `HrPersistenceTests` (PostgreSQL) | DEFERRED |
| `HrFoundationPolicyTests`, `PostgresSeedTests` | DEFERRED |
| `hr-api.test.ts`, `PeopleWorkspace.test.tsx`, `CrewAssignmentsWorkspace.test.tsx` | DEFERRED |
| Backend derleme, `tsc`, ESLint, Vite, i18n/yardım kapıları, tarayıcı yolculuğu | DEFERRED |
| 14 dil çevirisi ve TR/EN kılavuzların insan incelemesi | Yapılmadı (`reviewed: false`) |

EF migration dosyası araçla üretildi; veritabanına uygulanmadı.

## Entegrasyon notları

- Migration `20261203204924_HrDepartments`: başka dallarda migration varsa sıra ve `PoseidonDbContextModelSnapshot` birleştirilmeli.
- `contracts/security/s1-current-scope.v1.json`: 4 işlem eklendi; `mutationRouteTemplates`, `criticalRouteTemplates`, `criticalOperations` sayıları entegrasyonda üretilecek.
- OpenAPI, `api.d.ts` ve `tests/fixtures/regression/route-snapshot.v1.json` yeniden üretilmeli.
- `PostgresSeedTests` sayıları 115/116 oldu; başka dal da seed eklerse toplanmalı.
- Yeni yetkiler: `hr.organization.read`, `.write`, `.approve`. Depoda `hr.*` yetkilerini veren bir rol paketi veya UAT profili yok; UAT kullanıcısına kiracı geneli okuma ve `hr.*` yetkileri verilmezse iki menü girişi de görünmez.
- Menüye iki giriş eklendi: `people-workspace`, `crew-assignments`.

## Sıradaki dilimler (başlanmadı)

| Dilim | Kaynak | Ölçek |
|---|---|---|
| İşyeri, lokasyon, ekip; pozisyon tanımı/revizyon/kadro; organizasyon değişiklik seti | HR02, HR03 | Büyük: yeni varlıklar, onaylı değişiklik akışı |
| Vardiya şablonu, çizelge, puantaj | 52.01 paragraf 599-782 | Çok büyük: yaklaşık 8 kaynak, 45 komut |
| İzin ve bakiye | HR09 | Büyük: politika ve bakiye defteri |
| Sözleşme | HR08 | Orta-büyük |
| Rotasyon planlama (`crew-rotation-planner`) | HR10 | Büyük |
| Transfer ve işten ayrılma | HR06, HR07 | Orta |
| Toplu aktarım; raporlar | HR11, HR12 | Orta |
| Kişi kısıtlama/arşiv/birleştirme, mürettebat kaydı olmayan kişinin adını düzeltme | HR04 | Orta |
| Kişinin kendi bildirimi (hesap-kişi bağı) ve şirket kapsamlı İK yetkisi | 52.02, 54.02 | Orta, önce yetki modeli gerekir |

## Independent QA follow-up (2026-12-04, `5f1b4864`: ACCEPT-WITH-NOTES)

- Decided: `HrDepartments` Down stops when department decisions exist; append-only history is not discarded (same rule as `Hr5201QaFollowUp`).
- Partly checked: the UAT Caddyfile configures no access log and the API disables hosting request diagnostics. Caddy can still write the request URI to its error log when the API is unreachable, so the `q` search text may appear there. Open before real personal data: filter the query in that log or move the search text to a request body.

## Independent QA follow-up (wave 3, 2026-12-04)

- F2: `hr.Departments` keeps every author of a draft in `Authors`. Activation and `CK_HrDepartment_State` refuse all of them, not only the creator and the last editor. Migration `20261204092035_CumulativeDecisionAuthors` fills existing rows from `CreatedBy` and `PreparedBy`.
- Known limit: an editor of an existing UAT draft whose name was already overwritten is in neither column. The migration cannot add that person; they are an author again as soon as they save the draft.
- F3: person verification and the approvals of employment, assignment and department need exactly one human membership (403 `human_actor_required`). The workspace flags follow the same rule.
- Every approver account needs `ActorKind` = `Human` in its membership. The UAT configuration (`infra/uat/manage.py`) already sets it.
- PostgreSQL tests are written and DEFERRED.
