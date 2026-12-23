# STCW-PERSON-CREDENTIALS-01 — Personel belgeleri kişiye bağlı (STCW-01)

Tarih: 21.12.2026 · Dal: `feature/stcw-person-credentials-20261221` (taban `origin/feature/product-ux-20261211` 7687b367)
Durum: **YEREL DOĞRULANDI, CI BEKLİYOR, KABUL EDİLMEDİ.** Yerel alt paket; canonical sprint veya sürüm kapısı değildir, canonical sayım değişmez.

## Kaynak
- PO e-postası (UAT, 19.12.2026): STCW ve diğer personel belgeleri kişiye bağlı olmalı; işe girişte teslim edilir, kişi gemi/römorkör değiştirse de (römorkörde haftalık) geçerlidir. Uygulamada belgeler gemi kartına serbest metin olarak bağlanmıştı; analizden sapma.
- Yeni kaynaklar kayda alındı (`docs/sources/2026-12-19/po-manifest.json`, `docs/sources/active.json` › `po_supplements`): PO-20261219-01 "Personel belge (STCW) uyum analizi", PO-20261219-02 "Kişi bazlı belge yönetimi değişiklik analizi (OPSİYONEL)". 52.01/53.01/58.04 ekleri 15.11 setiyle bayt bayt aynı.
- Gereksinim: 53.01 §11–13 (PersonCredential, kişiye köklü, sahip değiştirilemez), §24 (mürettebat sertifika sicili), §26 (alert_state). Plan ve PO yanıtları: `docs/analysis/stcw-person-credentials-20261221.md` (STCW-01..05).

## Teslim edilen davranış (STCW-01)
- **Kişi belgesi** `crew.PersonCredentials` + yalnız eklenen geçmiş, doğrulama kararları ve taranmış kopya (güvenli dosya hattı). Taslak → Gönderildi → Doğrulandı/Reddedildi; yenileme yeni kayıttır (eskisi, yenisi doğrulanınca Superseded); iptal yalnız taslakta.
- Eksik taslak saklanır; gönderimde her eksik alan adıyla reddedilir: ileri tarihli düzenleme, düzenlemeden önce bitiş, bilinmeyen bitiş, katalog izni olmadan süresiz, ana belgeden sonra biten onay (endorsement).
- Bildirim kademeleri 90/60/30/7/0 (kiracı değiştirebilir); rozet önce zaman durumunu söyler ("Kritik (20 gün) · doğrulanmadı"), ≤30 gün kritik. UNKNOWN asla "geçerli" görünmez.
- Doğrulama: İK/crewing (`crew.credential.verify`), insan aktör zorunlu; kaydı giren veya düzenleyen doğrulayamaz; güncel taranmış kopya zorunlu.
- **API** `/api/v1/hr` altında 12 rota (kişi bazlı liste/detay; oluştur, düzenle, gönder, yenile, iptal, doğrulama; dosya hazırlama/yükleme/erişim/indirme). Endpoint profilleri, S1 kapsamı, denetim sözlüğü, ret kodları, OpenAPI ve üretilen istemci güncellendi.
- **Kişiden okuyan yerler:** mürettebat uygunluğu (CrewEligibilityEvaluator), OCIMF matrisi, çevrimdışı sertifika kopyası, mürettebat sertifika sicili ve filo listesi, İK yetenek metrikleri. Tür eşleşmesi büyük/küçük harf duyarsız; süresiz belge geçerli sayılır.
- **Arayüz:** kişi kartında "Belgeler ve sertifikalar" bölümü (liste, taslak formu, gönder, yenile, iptal, taranmış kopya, doğrulama). Gemi mürettebat kartında serbest metin beyan formu kaldırıldı; yerine salt okunur "Belgeler (kişiden)" özeti ve "Kişi kartında aç" bağlantısı. Kayıt kimliği URL'de tutulur (`?credential=`).
- **Eski gemi kartı şablonu** (`/vessels/{v}/crew/{a}/certificates`): arayüzde sunulmuyor. İçe aktarma, entegrasyon ve API istemcileri gönderebilir. Satır, düzenleyici girdi zincirinin (römorkör hazırlığı, ekipman değerlendirmesi, uyum girdisi, kontrollü doküman zinciri) görev kapsamlı kanıt bağı olarak kalır. Her kayıt kişiye bir taslak olarak yazılır; İK taslağı devralmadıysa eşitlenir. Orada asla doğrulanmaz.
- **Geçiş:** 4 tablo + `Credential.PersonCredentialId`. DbMigrator mevcut gemi kartı kayıtlarını kişiye taşır: özdeş kopyalar birleşir, çelişenler ayrı kalır ("inceleme gerekli"), doğrulama taşınmaz. İşlem idempotent; geçişi asla düşürmez.
- **Demo fikstür** (isteğe bağlı): kiracı başına bir KURGUSAL eksik taslak.

## Doğrulama (yerel, gerçek)
| Kontrol | Sonuç |
|---|---|
| Release build Api/DbMigrator | 0 hata, 0 uyarı |
| Domain unit | 2892/2892 (PersonCredentialPolicyTests dahil) |
| API unit (Integration hariç) | 853/853 |
| Persistence unit (Integration hariç) | 360/360 |
| Kaynak ve sözleşme betikleri (query_sources 9/9, s1_audit, critical_write, endpoint_profiles) | OK |
| Ön yüz tsc | 0 |
| İlgili vitest (13 dosya + HrPersonCredentials) | 185/185 + 3/3 |
| PostgreSQL entegrasyon (PersonCredentialApiTests, güncellenen CrewCompliance/OfflineSnapshot, DemoFixture) | **DEFERRED → CI** (Docker başka oturumda) |
| Bağımsız QA | BEKLİYOR |

Not: koşu sırasında makine %100 CPU'daydı (başka oturum). `code-option-labels.test.ts` 5 sn'de zaman aşımına uğradı, 30 sn sınırla 11,5 sn'de geçti; test değişmedi, neden yük.

## Açık, bilinen boşluklar
- **İki doğrulama anlamı:** eski gemi kartı onayı (CrewCredentialAssertion) düzenleyici girdi zincirini niteler, kişi kaydını doğrulanmış yapmaz. Bu zincirler (TugReadinessConsumer, OperationEquipmentCommands, ComplianceInputContext, CrewOwningInputEndpoints, CertificateReader, Import/IntegrationRun) hâlâ eski satırı okur; kişiye taşınması sıradaki iştir.
- **Çeviriler:** yeni metinler TR ve EN yazıldı; diğer 15 dil geçici olarak İngilizce metni taşır (`scripts/i18n_untranslated.py` raporlar).
- **STCW-02..05 yapılmadı:** belge türü kataloğu ve matris–pozisyon bağı; bildirimler (90/60/30/7/0, 30 günde kaptan, 7 günde DPA ve filo müdürü, haftalık e-posta); Advisory modda aşılamayan yasal kapı ve formda uygunluk özeti; römorkör haftalık planı; mobil öz beyan; İK pano sayaçları.

## Sıradaki adım
Push → entegrasyon dalına PR → CI (PostgreSQL) → bağımsız QA → UAT. Paralelde STCW-02 (katalog + matris) ve düzenleyici girdi zincirinin kişiye taşınması.
