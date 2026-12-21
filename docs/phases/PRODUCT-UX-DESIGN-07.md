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
