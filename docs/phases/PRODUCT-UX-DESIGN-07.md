# PRODUCT-UX-DESIGN-07 — Karar formları ortak düzende, "önce taslağı kaydedin" kuralı kalan ekranlarda (21.12.2026)

Kaynak: ürün sahibinin profesyonel ERP tasarım talebi (tek form düzeni, düğmeler hep aynı yerde) ve DESIGN-06 bağımsız QA notları (L1–L3). Dal: `feature/product-ux-20261211`. Önceki paket: `docs/phases/PRODUCT-UX-DESIGN-06.md` (PR #78, `59f6818f`).

## Teslim edilen davranış
- **Karar formları ortak düzende** (`frontend/src/product/decision-form.tsx`: `useDecisionForm`, `DecisionForm`, `RequiredMark`): pilot kapısı, pilot programı, UAT, İK yetenek, parametre ve mürettebat uyum ekranlarının karar/düzenleme formları `RecordForm` + `RecordFormSection` + yapışkan `RecordFormActions` ile. Zorunlu alan "X (required)" adıyla; düğmeler meşgul/çevrimdışı/yetkisiz değilse açık, eksik alanla basınca hiçbir şey gönderilmez, odak "Fix N fields" özetinde; dokunulmamış formda hata yok; kaydedilmemiş girişte sayfadan ayrılırken soru. İstek gövdeleri, yetki kontrolleri ve insan karar kuralları aynı; hiçbir karar/sonuç önceden seçilmez, GO/ACCEPTED/EXPAND sunucu izin vermedikçe kapalı.
  - Davranış değişiklikleri: UAT bulgu formu kendi senaryo alanına sahip (önce sonuç formundaki senaryoyu sessizce kullanıyordu); İK eğitim düzenlemesinde boş başlık basınca reddedilir; mürettebat uyumunda Vazgeç ortak "Vazgeç" metnini kullanır.
- **"Önce taslağı kaydedin" kuralı** (`FormField.tsx` `useSavedSteps`, ortak `pattern.saveDraftFirst` metni): değişiklik yönetiminde (eklenen alanlar kaydedilmemişken gönder, inceleme, son onay, revizyon, etki değerlendirmesi, onay sonrası adımlar bekler; değişiklik iptali beklemez), SOF kesinleştirme, içe aktarma onayı (eşleme değişince düğme görünür kalır, gerekçeyle bekler), kontrol kanıtı (tamamlama ve yaşam döngüsü adımları bekler; emekliye ayırma ve yerel değişiklikleri atma beklemez — emekliye ayırma artık kaydedilmemiş değişiklikte de çalışır). Yük kaydı gönderimi değişmedi: düzenleme modunda gönder düğmesi yok.
- **DESIGN-06 QA notları kapandı:** L1/L2 regresyon testleri (ikisi de düzeltme geri alınınca kırmızı olduğu doğrulandı); L3 siber geri yükleme sıralama alt sorgusu gemi kimliğiyle `(TenantId, VesselId, AssetId, CompletedAt)` dizinini kullanır (test her zaman varlığın gemisinde kaydedilir, sonuç değişmez); imzalı lab `register-specs` "Name (required)" etiketi.

## Doğrulama (21.12.2026, yerel)
- Sunucu: API Release derleme 0 uyarı/0 hata; siber birim testleri 25/25.
- Ön yüz: birleşik dalda `tsc -b` ve `eslint .` temiz.
- Ajan B: 17 dosya 515/515 (altı ekranın testleri, patterns, i18n). Ajan A: değişen beş test dosyası 59/59 (MOC 21, SOF 6, ControlLifecycle 13, ControlEvidence 10, Import 9); yüklü makinede üç 5 sn zaman aşımı, tek başına geçti.
- Tam vitest (birleşik dal, yüklü makine, diğer oturumlar çalışırken): 5460/5469; 9 başarısızlığın 6'sı 5 sn zaman aşımı, 3'ü DESIGN-07'nin dokunmadığı CrewPlanning'de. Başarısız 7 dosya tek başına 65/65 geçti. Tam paketin temiz sonucu CI'de.
- DEFERRED: tam PostgreSQL paketi (CI), Playwright (CI), 390/768/1024/1440 px görsel kontrol, imzalı lab `register-specs`, bağımsız QA.

Bu belge kanonik sprint veya sürüm kapısı kabulü değildir.

## CI, bağımsız QA ve birleştirme (21.12.2026)
- PR #80 → `integration/po-uat2-20261207`, birleştirme `4d09e3d8` (baş `cf0458fb`).
- Bağımsız QA: `7080980d` ACCEPT WITH NOTES (High/Medium yok, 16 dosya 203/203). L3 (kontrol kanıtı tamamlama gerekçesi) ve L4 (Safe Manning yeniden değerlendirmede ayrılma uyarısı) `074eecab` ile kapandı; delta QA `2b4ead43` ve `cf0458fb` ACCEPT WITH NOTES (13 dosya 166/166; 5 dosya 46/46; L4 testi düzeltme geri alınınca kırmızı). QA notu 1 (yeniden yüklemede kaydedilmiş formun kirli kalma riski) `c5558ee2` ile kapandı.
- CI geçmişi:
  - `7080980d`: iki koşu kırmızı. Tarayıcı paketi (386 test, hiçbiri başarısız değil) yavaş koşucuda `scripts/browser_gate.py` 600 sn bütçesini aştı (testler ortalama 1,4 kat yavaş).
  - `2b4ead43`: bütçe 900 sn yapılınca tarayıcı geçti, fakat incelenmiş ve özetle sabitlenmiş `browser_gate.py` değiştiği için depo gizli bilgi taraması kırmızı. Dosya bayt bayt geri alındı.
  - `cf0458fb`: tarayıcı kapısı iş akışında proje başına iki adım (`--project=chromium`, `--project=mobile-chromium`), her biri kendi veritabanı ve incelenmiş 600 sn bütçesiyle; iş süresi sınırı 40 dk. Push koşusu tamamen yeşil. pull_request koşusunda tek bileşen testi kırmızı: `VoyageRecordsPanel.test.tsx:209` ("Back to list" sonrası adres kayıt sayfasında kaldı; günlükte jsdom "navigation to another Document"). Bu paket o kodu ve testi değiştirmiyor, taban ilerlemedi; yerelde 80+ koşuda tekrarlanmadı. Kullanıcı onayıyla yalnız düşen iş bir kez yeniden çalıştırıldı (deneme 2): tüm işler yeşil.
- AÇIK SORUN (DESIGN-07 dışı, önceden var): sefer kaydında iptal sonrası "Back to list" tıklaması nadiren uygulama içi gezinme yerine tam sayfa gezinmesine düşüyor (test yarışı ya da ürün yarışı; kök neden bulunamadı). Sonraki pakette ele alınacak.
- Kalan düşük notlar: UAT bulgu senaryosu testi, kaydetme sonrası ayrılma uyarısının kalktığını sınayan test, ControlLifecycle emekliye ayırma testi, MOC eklenen alanlar için "değişiklikleri at", Safe Manning kaydet+yeniden yükleme regresyon testi.
- UAT: `uat-20261216-cf0458f` dağıtıldı (21.12.2026 14:51 UTC, deploy ok, `/app` 200).

## Kapanış paketi (21.12.2026, PR #80 sonrası)
- QA L5: değişiklik yönetiminde eklenen alanlar için "Değişiklikleri at" düğmesi (`DynamicFieldsSection.tsx`, ortak `pattern.discardChanges`, 17 katalog); test düzeltme geri alınınca kırmızı.
- QA L1: UAT bulgusu kendi senaryosunu gönderir, sonuç formundaki seçimi devralmaz (test). QA L2: emekliye ayırma testi, aynı anda yayımlamanın beklediğini de doğrular.
- Yerel: `tsc -b` ve değişen dosyalarda `eslint` temiz; ConfigReports dynamic-fields 6/6, UatWorkspace 8/8, ControlLifecycle 13/13, i18n + MOC 102/102.
- Açık kalan: kaydetmeden sonra ayrılma sorusunun kalktığını sınayan test (DEFERRED); `VoyageRecordsPanel.test.tsx:209` geri dönüş yarışı (önceden var, kök neden bulunamadı).
- PR #81: CI push ve pull_request koşuları `db89165e` için yeşil, bağımsız QA ACCEPT WITH NOTES (152/152); `c6fb4d1a` olarak birleştirildi. UAT `uat-20261216-db89165` 21.12.2026 21:59 UTC deploy ok, /app 200.
