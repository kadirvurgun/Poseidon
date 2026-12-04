# SCREENS-SAFETY-READONLY — Emniyet, Risk ve Acil Durum ekranları (yalnız okuma)

**Durum:** LOCALLY_VALIDATED_QA_AND_CI_PENDING, kabul edilmedi.
Dal `feature/screens-safety-readonly`, taban `74186762` (dalga 2). Kaynak paket: `feature/screens-safety` @ `bd57bdca`.
Gereksinim: 13.05 "Emniyet, Risk ve Acil Durum"; 61.01, 61.02, 61.03, 64.01, 60.03, 50.01 Rev3.

## Açılan 14 ekran (`/app/<screen-id>[/<gemi>]`)

| Ekran | Uç (hepsi GET, `NATIVE-READ-1`) |
|---|---|
| `safety-inbox`, `safety-workspace`, `safety-command`, `dpa-bridge`, `masters-command` | `/api/v1/hse/safety-work` |
| `safety-barrier-health`, `control-effectiveness` (menüde yok, bariyer ekranından açılır) | `/api/v1/hse/safety-controls` |
| `safety-performance`, `fleet-risk-clusters`, `fleet-learning` | `/api/v1/hse/fleet-safety` |
| `fleet-control-tower`, `safety-intelligence` | `/api/v1/hse/control-status` |
| `my-safety-impact` | `/api/v1/hse/my-safety-impact` |
| `emergency-readiness` | Mevcut ekipman okuması; yeni uç yok |

Menüdeki 13 ekranın TR ve EN kılavuzu var; metinler 17 dilde. Yeni yetki, rol paketi kaydı, migration ve yazma ucu yok. `contracts/security/s1-current-scope.v1.json` ve `S1ScopeCoverageTests.cs` değişmedi.

Gizli bildirimler hiçbir listede ve sayıda yer almaz; bildiren kişi için de istisna yoktur. Kaynak paketin gizlilik testi korundu.

## Dışarıda bırakılan: değişiklik yönetimi

Değişiklik yönetimi yedi yazma işlemi içerir. Bunların S1 güvenlik sözleşmesine eklenmesi kullanıcının açık onayını gerektirir ve onay verilmedi. Bu nedenle kayıtları, tabloları, yetkileri, denetim kodları, ekranı, kılavuzu ve `safety-work` içindeki satırları bu dalda yoktur.

`safety-work` kullanan beş ekran bunu açıkça söyler: "Bu üründe tutulmayanlar" bölümünde "Değişiklik yönetimi: Bilinmiyor" yazar. Boş liste veya sıfır gösterilmez. Kılavuzlarda aynı uyarı vardır.

Kaynak pakette de yazılmayanlar: `safety-culture-pulse`, `recognition-review`, `dangerous-goods-response`, `safety-digital-twin`.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build | 0 hata, 0 uyarı |
| .NET testleri, Integration hariç | Domain 1789, Persistence 200, API 555 geçti |
| Frontend | typecheck ve lint temiz; `vitest run src` 3387 geçti (245 dosya) |
| Kılavuz üretici (`manual.test.ts`, Node 22) | 14/14 |
| `scripts/test_uat_deploy.py` | 13/13; menü çıkarımı 13 yeni anahtarı görüyor |
| `test_regression_inventory`, `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated` | 15, 6, 1, 4 geçti |
| OpenAPI, `api.d.ts`, rota anlık görüntüsü | Depo betikleriyle üretildi: 534 yol, 1080 şema |

Yeni yerel test `SafetyScreenPolicyTests` (2): her ekran yalnız kendi verisinin okuma yetkisiyle menüde görünür; gemi adresi yalnız gemi ekranlarında taşınır.

**DEFERRED (CI):** bütün PostgreSQL testleri, `SafetyScreenApiTests` içindeki 4 test dahil (gizlilik, kaynak başına yetki, gemi kapsamı, menü). Yeni EF sorguları gerçek PostgreSQL'de henüz çalışmadı. Tarayıcı yolculuğu ve üretim derlemesi de koşmadı.

## Notlar

- **Tabanda CI engeli (bu paketten değil):** `Dev022_search_label_map_matches_frontend_tr_en_catalog` (`WorkspaceMenuAuthorizationTests.cs:156`) menü anahtarlarını `WorkspaceEndpoints.cs` içinde açık metin olarak arar. Dalga 2 (`cd42cb29`) `CommandDashboards` menüsünü kayıt listesinden üretmeye başladı; 49 anahtar artık bulunmaz. Test PostgreSQL sınıfında olduğu için yerelde görünmedi; dalga 2 CI'ında kırmızı olması beklenir. Bu paketin 13 anahtarı açık yazılıdır ve etiketleri eşleşir.
- Rota anlık görüntüsü dalga 2'de yenilenmemişti; bu dalda dalga 2 rotaları da eklendi. Yalnız ekleme var.
- TR/EN dışındaki diller makine taslağıdır; kılavuzlar `reviewed: false`.
- Bağımsız QA, CI, UAT ve PO kabulü bekliyor.
