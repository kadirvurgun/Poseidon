# PRODUCT-UX-18 — OFF-10 24 saatlik çevrimdışı kabul yolculuğu (RAD-001-AC1 kapısı)

Durum: **AUTHORED_UNVERIFIED**. Yolculuk yazıldı ama koşulmadı, **DEFERRED**: Docker yok; imzalı lab (Keycloak + PostgreSQL + gerçek API) başlatılamadı. Bağımsız QA yapılmadı. Push yok.
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-001-AC1; plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-10, §5–§7.
Dal: `off10`, taban `ebc9f6ba` (OFF-01…OFF-09 birleşik).

> Bu paket **sentetik laboratuvar kanıtı** üretmek içindir. Gemi, pilot veya saha kabulü değildir (gap §7.7).

## Teslim edilenler
- **Yolculuk** `tests/Poseidon.Browser.Tests/register-specs/offline-acceptance-cases.ts`. İmzalı lab'daki gerçek production build, gerçek statik kabuk service worker'ı (`/offline-shell.js`) ve sentetik seed'li gerçek API/PostgreSQL üzerinde çalışır. İş yanıtı taklit edilmez. Tek ağ müdahalesi, sunucu gerçekten commit ettikten sonra yanıtın kaybedilmesidir.
  - Her modül ayrı sekmede açılır, çünkü çevrimdışı yetki bellektedir ve sayfa yüklemesinde düşer. Her sekmede `page.clock` kuruludur.
  1. Çevrimiçi hazırlık:
     - service worker kaydı,
     - günlük (güverte) kaydı yetkisi,
     - online oluşturulan bir iş izni taslağı ve cihaz kuyruğu,
     - risk cihaz kuyruğu,
     - IN_PROGRESS iş emri bağlamı,
     - sertifika ve kontrollü doküman okuma kopyaları.

     Her sekmenin SW tarafından kontrol edildiği doğrulanır.
  2. `context.setOffline(true)`.
  3. Çevrimdışı yakalamalar:
     - günlük alanı,
     - iş izni taslak değişikliği,
     - yeni risk taslağı (tehlike satırıyla),
     - iş emri okuması ve "yerelde tamamlandı" beyanı (`pendingSync`, asla "tamamlandı" değil).
  4. Sertifika ve doküman sorgusu çevrimdışı yenilemeyle yapılır. Şerit `offline` durumunda kalır, senkron zamanı bilinir, kopya `current` görünür. Şerit hiçbir zaman `synced` göstermez.
  5. Bütün yakalama sekmeleri çevrimdışı yenilenir. Kabuk SW'den gelir. Yazma kontrolleri kapalıdır (fail-closed), veri cihazda kalır.
  6. Cihaz saati +24 saat ileri alınır. Süresi dolmuş kopya yazma vermez: iş izni alanları kapanır ve uyarı çıkar, iş emri yakalaması "yeniden yetkilendirme gerekli" der ve bekleyen sayı değişmez. Okuma kopyaları `expired` olur, sertifika satırları "süresi doldu, doğrulanmamış" görünür.
     - **Sıra notu:** 24 saat, yenilemeden **önce** uygulanır. Yenileme yetkiyi bilerek düşürür (§7.3); yetki düştükten sonra süre dolumu sınanamaz.
  7. Senkron yarıda kesilir: risk replay'i sunucuda commit olur, yanıt `connectionreset` ile kaybedilir. Kuyruk satırı bekler. İkinci gönderimde aynı gövde ve aynı `Idempotency-Key` kullanılır; sunucu kayıtlı makbuzu döner.
  8. Yeniden bağlanma:
     - Cihaz saati sunucu saatine hizalanır. Lab sunucusu ileri alınamadığı için bu, NTP'nin yapacağını taklit eder.
     - Kara tarafında aynı iş izni taslağı olağan, denetimli bir komutla değiştirilir.
     - Günlük kaydı açıkça yeniden yetkilendirilir ve gönderilir.
  9. Denetimler:
     - Tek etki: günlükte 1 makbuz ve 1 revizyon (DRAFT/PENDING); riskte 1 Committed makbuz ve 1 DRAFT kayıt.
     - İş izni `MaterialConflict` üretir. Çakışma merkezinde (API ve `/app/offline-conflict-center?vessel=&view=own`) `permitToWork` satırı Open görünür.
     - "Keep server copy" kararından sonra sunucu sürümü ve başlık kara değerinde kalır, izin ACTIVE olmaz, çakışma kapanır.
     - İş emri en sona konmuştur: kuyruk geri gelmeli, tamamlanma yalnız "Completion requested – awaiting review" olmalı, tek talep oluşmalı, yürütme IN_PROGRESS kalmalı.
- **Fixture** `register-specs/offline-acceptance-fixture.ts` (`poseidon.offline-acceptance.signed-fixture.v1`).
  - Lab private dizini içinde olmalı. Kapalı şemadır: kiracı, gemi, yazar ve şerit başına bir IN_PROGRESS iş emri.
  - Fixture yetki vermez. Her ön koşul HTTP ile yeniden kanıtlanır. Eksikse yolculuk başarısız olur, atlanmaz.
- **Sentetik operatör politikası şablonu** `docs/examples/offline-acceptance.synthetic.json`.
  - PTW, risk ve iş emri (`AllowCompletionRequest`) politikalarını içerir. Bütün alanlar `RestrictedOperationalDraft`, referanslar `SYNTHETIC-UNAPPROVED`.
  - `Scopes: []` olduğu için şablon kendi başına hiçbir şeyi açmaz. Kira 3600 sn'dir; 24 saatlik dolum bu yüzden sınanabilir.
- **Kayıt:** yolculuk ayrı bir manifesttir (`offlineAcceptanceCases`), ortak register manifestine eklenmedi. `lab/register-run.ts`, `POSEIDON_REGISTER_MANIFEST=offline-acceptance` ile bu manifesti seçer; bilinmeyen ad kapalı başarısız olur. Varsayılan hızlı suite (`specs/`) etkilenmez.
- **Native manifest/fixture testi** `lab/offline-acceptance-manifest.test.ts`. CI'da "Native whole register manifest import before provider" adımına eklendi (`.github/workflows/backend-foundation.yml`).
- **Kabul tablosu** `docs/qa/rad-001-002-acceptance.md`: RAD-001-AC1…AC7 ve RAD-002-AC1…AC3 için kapsayan testler (dosya:satır), durumlar, bulgular ve açık insan kararları.

## Bulgular (kaynak okumasıyla; koşu yok)
- **OFF-10-F1 (major):** `WorkOrderOfflinePanel.tsx:51` her hazırlıkta yeni enrollment açıyor. Çevrimdışı yenilemeden sonra iş emri kuyruğu (kanıt ve tamamlanma beyanı) arayüzden geri açılamıyor. Yolculuk bu noktada (`offline-acceptance-cases.ts:288`) kırmızı olmalıdır. Düzeltme ayrı bir paket olarak ele alınmalı: PTW/risk `prepare()` deseniyle mevcut enrollment yenilenmeli.
- **OFF-10-F2 (minor):** `WorkOrderOfflinePanel.tsx:113` çakışma merkezi bağlantısı `/app/offline-conflict-center/{vessel}` adresine gidiyor; bu rota yok (`App.tsx:134`).
- **OFF-10-F3 (hazırlık yazıldı, lab koşusu DEFERRED):** lab hazırlığı genişletildi.
  - `scripts/bundle_offline_acceptance_fixture.py` (saf): şablonu backend `Configured` korumalarına ve kaynak sürümlerine karşı doğrular (`Scopes: []` zorunlu), koşu başına plan (`offline-acceptance-fixture-plan.json`, 8 saat pencere, şablon özeti, deterministik iş emri kimlikleri) üretir. PTW/risk/iş emri (`AllowCompletionRequest`) politikalarını yalnız lab yazarı + fixture gemisine kapsar. Operatörün mevcut/kısmi/başka koşu politikası üzerine yazılmaz, reddedilir. Yazara yalnız taslak/yürütme izinleri (`hse.ptw.*`, `hse.risk.*` read/write, `workorder.execute`, `crew.certificate.read`); ayrı lab gözden geçireni yalnız `workorder.release` (+ okuma). Onay/doğrulama/kapama yetkisi verilmez; yazarda release, gözden geçirende execute varsa reddedilir.
  - `scripts/bundle_offline_acceptance_provision.ts`: gerçek oturum + denetimli API. Şerit başına yazar taslak açar, ayrı gözden geçiren RELEASE eder, yazar START eder; IN_PROGRESS ve çevrimdışı politika HTTP ile yeniden okunur, sonra kapalı fixture (`offline-acceptance-fixture.json`) yayımlanır. Kanıt, doğrulama, imza yok.
  - `scripts/bundle_oidc_lab.py`: `prepare_offline_acceptance_policies`, `prepare_offline_acceptance_work_orders`; `register_browser` `POSEIDON_REGISTER_MANIFEST=offline-acceptance` için doğrulanmış fixture'ı verir, bilinmeyen manifest adını reddeder; ortamdan gelen PTW/risk/iş emri politika değişkenleri ve fixture değişkeni ayıklanır.
  - Not: düz `oidc_lab.py register_browser` bu yolculuğu barındıramaz (şerit fixture'ı ve config nesli yok, Deck günlük politikası yok); giriş noktası `bundle_oidc_lab.py`.
- **OFF-10-F4 (düzeltildi):** yolculuk iş emri durumunu `execution.state` olarak okuyordu; API görünümünde durum `current.state` alanında (`WorkOrderExecutionViewDto`). İki satır düzeltildi.

## Doğrulama (bu pakette gerçekten koşulanlar)
| Komut | Sonuç |
|---|---|
| `node --experimental-strip-types --test tests/Poseidon.Browser.Tests/lab/offline-acceptance-manifest.test.ts tests/Poseidon.Browser.Tests/lab/register-manifest.test.ts` (Node 22.15) | 3/3 geçti, exit 0 |
| `tsc --noEmit --strict --skipLibCheck --allowImportingTsExtensions --module nodenext --moduleResolution nodenext --target es2023 --lib es2024,dom --types node` (yeni 3 dosya; frontend TypeScript 5.9.3) | Yeni dosyalarda 0 hata. Çıkış 2, nedeni yalnız `register-specs/daily-cases.ts:116,173` içindeki önceden var olan 2 hata (içe aktarma zinciriyle geliyor) |
| Aynı `tsc`, `lab/register-run.ts` için | Önceden var olan TS2345 hatası (`Promise<Locator>` döndüren bir register vakası), HEAD sürümünde de aynen var; yeni hata yok |
| `npx playwright test -c <geçici config> --list` (yolculuğu saran geçici spec, firefox-desktop + firefox-narrow-responsive; geçici dosyalar silindi) | "Total: 2 tests in 1 file", exit 0; spec Playwright yükleyicisiyle ayrıştı |
| `py -c json.load(docs/examples/offline-acceptance.synthetic.json)` | geçerli JSON |
| ESLint | Tarayıcı test projesi için ESLint yapılandırması yok; koşulmadı |
| **OFF-10 Playwright yolculuğu (imzalı lab)** | **DEFERRED**: Docker/PostgreSQL yok, lab başlatılamadı |
| PG entegrasyon testleri (OFF-01…09) | **DEFERRED** (önceki paketlerden devam) |

## Sıradaki adım
1. OFF-10-F1 ve OFF-10-F2 düzeltilmeli.
2. OFF-10-F3 hazırlığı yazıldı; gerçek lab'da koşulmadı (DEFERRED).
3. Docker geri gelince sıra: `bundle_oidc_lab.py init_source_bundle` → `prepare_bundle` → `prepare_crew_fixture` → `prepare_foundation_policy_fixtures` → `prepare_offline_acceptance_policies` → `start` → `prepare_source_fixtures` → `prepare_qualified_fixtures` → `prepare_offline_acceptance_work_orders` → `POSEIDON_REGISTER_MANIFEST=offline-acceptance py scripts/bundle_oidc_lab.py register_browser`. Politika penceresi 8 saattir; fixture tek kullanımlıktır (her koşu yeni tek kullanımlık lab).
4. PG paketleri ve bağımsız QA.
5. §7'deki insan kararları açıktır.
