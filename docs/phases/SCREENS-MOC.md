# SCREENS-MOC — Değişiklik yönetimi ekranı

**Durum:** AUTHORED_UNVERIFIED. Yerel hedefli kontroller geçti; PostgreSQL testleri DEFERRED. Kabul edilmedi.
Dal `feature/screens-moc`, taban `integration/full-screens-3-20261204` (`34329baa`). Kaynak paket: `feature/screens-safety` @ `bd57bdca`.
Gereksinim: 13.05 `management-of-change`; 50.01 Rev3 §14-15 (paragraf 178-207), onaya kadar.

## Teslim edilen

- `/app/management-of-change[/<gemi>][?id=<kayıt>]`: taslak, gönderme, teknik/emniyet/operasyon incelemesi, ayrı son onay, iptal, yeni revizyon. 17 dil, TR ve EN kılavuz, menü, arama ve gemi değiştirici.
- Tablolar `hse.MocRecords`, `MocVessels`, `MocRevisions`, `MocDecisions`. Migration bu tabanda EF ile yeniden üretildi: `20261204073426_ManagementOfChange`.
- Yetkiler `hse.moc.read|write|review|approve`. Hiçbir rol paketine eklenmedi.
- `MocFixtures`: isteğe bağlı, idempotent, gemi başına bir FICTIONAL eksik taslak.
- `safety-work` artık gerçek kaydı okur (`CHANGE` kaynağı). Beş ekrandaki "Değişiklik yönetimi: Bilinmiyor" satırı ve kılavuz uyarıları kaldırıldı. `hse.moc.read` yoksa kaynak "Erişim gerekli" görünür. Gizli bildirim kuralı değişmedi.
- S1 sözleşmesi: kullanıcının açık onayıyla yedi yazma işlemi eklendi. Mevcut kayıt veya denetim gevşetilmedi. Sayılar 315→322 rota, 305→312 kritik rota, 330→337 kritik işlem.

## Uçlar (`/api/v1/hse`, hepsinde `?vesselId=`)

| Uç | İşlem | Profil | Yetki |
|---|---|---|---|
| `GET mocs`, `GET mocs/{id}` | MocList, MocRead | NATIVE-READ-1 | `hse.moc.read` |
| `POST mocs`, `PUT mocs/{id}/draft` | MocCreate, MocUpdate | NATIVE-COMMAND-1 | `hse.moc.write` + gemi düzenleme |
| `POST mocs/{id}/submit`, `/cancel`, `/revise` | MocSubmit, MocCancel, MocRevise | NATIVE-COMMAND-1 | `hse.moc.write` + gemi düzenleme, insan |
| `POST mocs/{id}/reviews` | MocReview | NATIVE-COMMAND-1 | `hse.moc.review`, insan |
| `POST mocs/{id}/approve` | MocApprove | NATIVE-COMMAND-1 | `hse.moc.approve`, insan |

`GET safety-work` yanıtındaki satırlara `vesselId` eklendi.

## Kaynak pakete göre düzeltmeler

1. Beş ret kodu `SecurityEventCodes` içinde yoktu (`moc_incomplete`, `moc_reviews_incomplete`, `review_exists`, `risk_assessment_changed`, `scope_incomplete`); ret yanıtı denetimde hata verirdi. Eklendi.
2. Son onayı, inceleme yapmış kişi de verebiliyordu; ekran ve kılavuz "başka bir kişi" diyor. Artık reddedilir.
3. Yeni revizyon içeriği taşır ama yazar listesini siliyordu; ilk yazar kendi metnini inceleyebilirdi. Yazarlar artık korunur.
4. Sentetik taslağın iptali veritabanı kısıtına takılıyordu. Sentetik kayıt artık `DRAFT` veya `CANCELLED` olabilir.
5. `safety-work` yalnız ana geminin değişikliklerini listeliyordu. Artık etkilenen her gemide görünür ve ana gemide açılır. Etkilenen gemilerin hepsini görmeyen kişiye "sizin adımınız" denmez.

## Bilinen sınırlar

- **Kaynaktan sapma:** §14-15, etki anlık görüntüsü eksikse göndermeyi engeller. Bu üründe etki çözücüleri yok; gönderme açık, etki `UNCONFIGURED` gösterilir. Onay hiçbir şeyi uygulamaz ve iş izni değildir.
- Uygulama, gerçekleşme kaydı, doğrulama, kapatma ve geri alma yoktur.
- Üç inceleme tamamlandıktan sonra risk değerlendirmesi değişirse kayıt onaylanamaz; kaynak geçişlerine göre yalnız iptal edilebilir.
- TR/EN dışındaki diller makine taslağıdır; kılavuzlar `reviewed: false`, ekran görüntüsü yok.

## Doğrulama (yerel, 04.12.2026, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build | 0 hata, 0 uyarı |
| Domain `*MocPolicyTests`, `*Membership*` | 67 geçti |
| Persistence, Integration hariç | 204 geçti |
| Api `SafetyScreenPolicyTests`, `WorkspaceMenuLabelTests`, `S1AuditedWriteArchitectureTests`, `SerializableTransactionGuardTests` | 11 geçti |
| `dotnet ef migrations has-pending-model-changes` | Bekleyen değişiklik yok |
| Frontend typecheck; eslint (`src/product`, `src/App.tsx`) | Temiz |
| Vitest, etkilenen 34 dosya | 1417 geçti |
| `manual.test.ts` (Node 22, `--experimental-strip-types`) | 14 geçti |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_regression_inventory` | 6, 1, 4, 15 geçti |

**DEFERRED (CI):** bütün PostgreSQL testleri; `SafetyScreenApiTests` içindeki 9 test ve S1 rota envanteri dahil. Migration gerçek PostgreSQL'e uygulanmadı. Tarayıcı yolculuğu ve üretim derlemesi koşmadı.

## Entegrasyonda yapılacaklar

1. OpenAPI, `api.d.ts` ve `route-snapshot.v1.json` bir kez yeniden üretilecek.
2. Başka dalda migration veya S1 işlemi varsa `PoseidonDbContextModelSnapshot` ve S1 sayıları birlikte denetlenecek.
3. Bağımsız QA, CI ve PO kabulü bekliyor. Yetkiler rollere atanmadan ekran kimsenin menüsünde görünmez.
