# PRODUCT-UX-05 — Raporlar alanı (RPT-01) ve ilk kurulum kontrol listesi (SET-01), 13.12.2026

Kaynak: `docs/analysis/product-ux-gap-20261211.md` §2.1 (dört ana alan: İşlemler / Raporlar / Tanımlamalar / Altyapı; Altyapı altında "İlk kurulum") ve §3 (RPT-01, SET-01). Dal: `feature/product-ux-20261211`. SET-01 backend'ini alt-ajan yazdı (dal `worktree-agent-aef45932e4e248c39`, commit caaaa10c, birleştirme 09b60606). Birleştirmeyi ve doğrulamayı koordinatör yaptı.

Durum: **yerelde doğrulanmış alt paket, PUSH EDİLMEDİ.** Kimlik taban dalı (`feature/local-identity-20261209` @ 255a065f) CI'da hâlâ kırmızı. CI, bağımsız QA ve PostgreSQL testleri bekleniyor.

## Teslim edilen davranış

### RPT-01 Raporlar alanı (60e5202a)
- Menüdeki "Analiz" bölümünün adı **Raporlar** oldu. Bu bölümün "Raporlar" sayfası artık **Rapor kütüphanesi**. Değişiklik yalnız sunumdur; yetki projeksiyonu aynı kaldı.
- Rapor kütüphanesi kart listesi yerine `EntityGrid` ile gösteriliyor.
  - Sütunlar: kod, ad, sahip modül, kaynak, veri kümesi durumu.
  - Arama, sıralama, durum filtresi ve listenin CSV'si var. Grid durumu adres çubuğunda tutulur.
  - Veri kümesi etkin olmayan rapor listede kalır. **Raporu aç** pasif olur ve nedeni düğmenin üzerinde yazar. Çift tıklama bu raporu açmaz. Rapor hiçbir zaman boş sonuç gibi gösterilmez.
- **Panolar** görünümü (`?view=dashboards`): Bugün altındaki rol panoları ve filo analiz panoları tek grid'de listelenir. Sütunlar: pano, menüdeki yeri, tür.
  - Satırlar yalnız sunucunun `/api/v1/workspace` gezinme projeksiyonunda yer alan hedeflerden oluşur. Liste yetki vermez.
- `readReportRoute` grid anahtarlarını ve `view=dashboards` değerini yalnız kütüphane adresinde kabul eder. Rapor çalıştırma adresleri kapalı kalır.
- 15 yeni metin 17 dile eklendi. TR/EN yardım güncellendi.

### SET-01 İlk kurulum (8360ad11 web, caaaa10c API)
- `GET /api/v1/setup-checklist`, sözleşme `setup-checklist.v1`. Yanıt 13 adımı şu sabit sırayla verir: şirket, filo grupları, gemi tipleri, gemiler, pozisyonlar, personel, ekipman, parça kataloğu, limanlar, tedarikçiler, iş izni iş türleri, zorunlu sertifikalar, kullanıcılar.
  - Her adımın durumu `COMPLETE` (≥1), `MISSING` (0) veya `NOT_READABLE` (sayı yok).
  - Her adım kendi liste ucunun okuma kapısını kullanır: `hr.position.read`, `hr.person.read`, `equipment.read`, `config.read`, üyelik okuma, gemi kapsamı. Okunamayan veya içeriği çözülemeyen kaynak hiçbir zaman eksik ya da 0 gösterilmez.
  - Kural listesi adımları yalnız onaylı (yürürlükteki) sürümü sayar.
  - Erişim: yalnız kiracı geneli okuyucu veya yönetici; diğerlerine 403 döner. Sorgu anahtarı gelirse 400 döner. Yanıt `no-store`'dur.
  - Güvenlik denetim kodu `SetupChecklistRead`. Uçta SaveChanges yoktur.
- Web: `/app/setup-checklist`, Altyapı bölümünün ilk sayfası ve Ayarlar hub'ı erişim kategorisinin ilk öğesi.
  - Kapalı çözücü kullanılır.
  - "Sıradaki adım" ilk `MISSING` adımdır. Okunamayan adım atlanır, eksik sayılmaz.
  - Adımın sayfa bağlantısı yalnız gezinme o hedefi verdiyse gösterilir.
  - 17 dil, TR/EN yardım.
- Varsayımlar:
  - "Şirket tamam" = Active tüzel kişilik. `CK_Company_LegalEntityActive` kısıtı, Draft olmayan şirkette zorunlu alanları garanti eder.
  - Personel = tüm kişi kayıtları (Draft + Verified).
  - Ekipman = kapsamdaki gemilerin pasif olmayan kayıtları.

## Doğrulama (gerçek sonuçlar)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` (birleşik dal 09b60606) | 0 uyarı / 0 hata |
| API `WorkspaceMenuLabelTests` + `EndpointProfileRegistryTests` | 5/5 |
| Domain `SetupChecklistPolicyTests` | 9/9 |
| `py scripts/test_endpoint_profiles.py`, `test_s1_audit_contract.py` | OK / OK |
| `npx tsc -p frontend --noEmit`, eslint (değişen dosyalar) | temiz |
| vitest `AnalyticsWorkspaces` | 13/13 |
| vitest `SetupChecklistWorkspace` | 5/5 |
| vitest help + i18n + menu + sidebar + settings + analytics + App | 1186 test; menü sayım testleri (70 sayfa) güncellenip yeniden koşuldu: 23/23 |
| PG entegrasyon `SetupChecklist` testleri (3, `Requirement=SET-01`) | AUTHORED, **DEFERRED** (`docker info` 20 sn içinde yanıt vermedi) |

## Açık kalanlar
- Push, CI ve bağımsız QA (RPT-01, SET-01) bekliyor.
- MD-01/02 bağımsız QA yapıldı (HEAD 8360ad11): kritik bulgu yok. B2 ve B3 düzeltildi (6b8ddadf). B1 (pasif gemi operasyonda engellenmiyor) ayrı pakette. B4–B6 ve test boşlukları handoff'ta.
- Pasif gemi seed'i ve RAD-001/002/004/015 sırada.
