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

- **Gönderme ve onay kapalı:** 50.01 Rev3 paragraf 180, 191 ve 195, etki bilinmiyorken gönderme ve onayı engeller. Bu üründe etki çözücüsü yok; etki her zaman `UNKNOWN`. Sunucu göndermeyi `moc_incomplete` + `impact_snapshot` ile reddeder, onayda etkiyi yeniden denetler. İlk sürümdeki "gönderme açık" sapması kapatıldı. Taslak, düzenleme, listeleme ve iptal açıktır.
- Tek sunucu bağlantı noktası `IMocImpactSource`; üründeki tek uygulaması `UnavailableMocImpactSource`. İstek alanı, kişi seçimi veya yapılandırma onu değiştirmez. İnceleme ve onay kodunu yalnız PostgreSQL testleri, test sunucusunda sentetik kaynakla çalıştırır.
- Gerçek çözücü geldiğinde §14 anlık görüntüsü (`impactHash`, kapsam, bağımlılıklar) saklanmalı; gönderme, inceleme ve onay ona bağlanmalıdır. Bugün böyle bir kayıt yoktur.
- `safety-work`: tek eksiği etki hesabı olan değişiklik `AWAIT_IMPACT` adımıyla görünür ve kimsenin adımı sayılmaz.
- Uygulama, gerçekleşme kaydı, doğrulama, kapatma ve geri alma yoktur.
- Üç inceleme tamamlandıktan sonra risk değerlendirmesi değişirse kayıt onaylanamaz; kaynak geçişlerine göre yalnız iptal edilebilir.
- TR/EN dışındaki diller makine taslağıdır; kılavuzlar `reviewed: false`, ekran görüntüsü yok.

## Doğrulama (yerel, 04.12.2026, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build | 0 hata, 0 uyarı |
| Domain `*MocPolicyTests`, `*Membership*` | 68 geçti |
| Persistence, Integration hariç (etki kapısından önceki commit) | 204 geçti; etki kapısından sonra `*MocStorageGuardTests` 4 geçti |
| Api `SafetyScreenPolicyTests`, `WorkspaceMenuLabelTests`, `S1AuditedWriteArchitectureTests`, `SerializableTransactionGuardTests` | 12 geçti |
| `dotnet ef migrations has-pending-model-changes` | Bekleyen değişiklik yok |
| Frontend typecheck; eslint (`src/product`, `src/App.tsx`) | Temiz |
| Vitest, etkilenen 34 dosya (etki kapısından önceki commit) | 1417 geçti |
| Vitest, etki kapısından sonra MoC, emniyet ekranları, `src/help`, `src/i18n` (12 dosya) | İlk koşu 1127 geçti, 1 kaldı (yeni testte yanlış düğme adı). Test düzeltildi; iki ekran dosyası yeniden koştu, 57 geçti |
| `manual.test.ts` (Node 22, `--experimental-strip-types`) | 14 geçti |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_regression_inventory` | 6, 1, 4, 15 geçti |

**DEFERRED (CI):** bütün PostgreSQL testleri; `SafetyScreenApiTests` içindeki 10 test ve S1 rota envanteri dahil. Migration gerçek PostgreSQL'e uygulanmadı. Tarayıcı yolculuğu ve üretim derlemesi koşmadı.

## Entegrasyonda yapılacaklar

1. OpenAPI, `api.d.ts` ve `route-snapshot.v1.json` bir kez yeniden üretilecek.
2. Başka dalda migration veya S1 işlemi varsa `PoseidonDbContextModelSnapshot` ve S1 sayıları birlikte denetlenecek.
3. Bağımsız QA, CI ve PO kabulü bekliyor. Yetkiler rollere atanmadan ekran kimsenin menüsünde görünmez.

## Bağımsız QA düzeltmesi (dalga 3, 04.12.2026)

- **F5:** gönderen kişi gönderdiği anda `AuthorsJson` kümesine eklenir. Düzenleme, yeni revizyon veya yeniden gönderme `SubmittedBy` alanını değiştirse de eski gönderen sonraki turlarda inceleme yapamaz ve onay veremez.
- Testler: `DecisionActorPolicyTests` (veritabanısız) ve `SafetyScreenApiTests.An_earlier_submitter_of_a_change_does_not_review_it_in_a_later_cycle`. PostgreSQL testleri yazıldı, çalıştırılmadı (**DEFERRED**).
