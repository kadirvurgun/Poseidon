# PRODUCT-UX-DESIGN-02..05 — Profesyonel ERP arayüzü, tek grid yapısı, gerekçeli iptal (16.12.2026)

Kaynak: ürün sahibinin UAT geri bildirimleri, 14–16.12.2026 (menü, iç içe sekmeler, grid, responsive). Dal: `feature/product-ux-20261211`.

## Teslim edilen davranış
- **DESIGN-02/03 (UAT `uat-20261215-e4fda61`):** simgeli menü, giriş yapan kullanıcı görünür, gemi seçici kartları.
- **DESIGN-04 (PR #75, UAT `uat-20261216-7f3b272`):** menüde tek açık bölüm, "Ayarlar" altında Tanımlar/Organizasyon/Sistem, panolar Bugün'de sekme; sefer, günlük, kalkış ve varış ekranlarında grid ve kayıt sayfası; kullanılmayan tanımların silinmesi.
- **DESIGN-05 (bu paket):**
  - İş emri, arıza, günlük, iş izni, ekipman, sertifika, emniyet, risk, römorkör, personel, mevzuat, denetim ve siber ekranlarında aynı grid; gemi seçmeden tüm gemiler.
  - Gridin üstünde en fazla üç satır hedefi; görünüm düğmeleri tek satır; telefonda iki satırlık araç çubuğu ve altta sabit komut çubuğu.
  - Satır seçimi satırları kaydırmaz (çift tıklama hatası); arama, metin filtresi ve CSV ekranda görünen metinle çalışır.
  - UX-OPS-REMOVE: operasyon kaydı silinmez, gerekçeyle iptal edilir. Dokuz kayıt türü; imzalı, incelenmiş, kesinleşmiş, kısıt taşıyan veya canlı başka bir kaydın dayandığı kayıt iptal edilemez. Migration `20261215195541_RecordCancellations` (yalnız yeni tablo, korumalı Down).
  - Sunucu kodlarının 17 dilde cümlesi ve bunu koruyan test.

## Doğrulama
- Yerel, entegrasyon dışı: Domain 2863/2863, Persistence 360/360, API 849/849. Ön yüz: tsc ve eslint temiz; vitest 5395/5396, kalan tek CSS metin testi yeni kurala göre güncellendi ve yeniden koşuda geçti.
- DEFERRED: PostgreSQL entegrasyon testleri (CI), imzalı lab `register-specs`, yardım resimlerinin yeniden çekimi.
- Bağımsız QA yapılmadı. Bu belge kanonik sprint veya sürüm kapısı kabulü değildir.

## Açık konular
- Yardım resimleri eski tasarımı gösterir; lab çekimi gerekir.
- Yeni çeviriler ana dil incelemesi bekler.
- Düzenleme formları geniş ekranda tek sütun; ortak form düzeni sıradaki pakettir.
- `confidential-reporting` gizlilik nedeniyle listesizdir. Filo geneli römorkör ekipman listesi yoktur.
- `hr/people` araması gemi adını bulmaz.
