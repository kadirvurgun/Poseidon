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

## UAT entegrasyon kararı 23.12.2026: doğrulayanın ataması kişi belgelerinde de aranır

**Karar.** NP-02'de bağımsız emniyet QA'sıyla kabul edilmiş kural kişi belgelerine aynen uygulanır: bir doğrulama, doğrulayanın kararla birlikte kaydedilen `CredentialVerification` ataması (CrewAuthority; görev Crewing/DPA/Master) hâlâ tanımlı, geçerli ve aynı insan doğrulayanda olduğu sürece güncel sayılır. Atama biterse, kaldırılırsa ya da karar atamasız kaydedilmişse (bu kural öncesi kayıtlar: bağ bilinmiyor) belge `Verified` kalır ama güncel doğrulama değildir: uygunlukta `CREDENTIAL_VERIFICATION_NOT_CURRENT` / REVIEW_REQUIRED, asla PASS. QA8 kuralı da aynı ortak kontrolde: doğrulayan ve tüm beyan edenler (revizyon yazarları, oluşturan, sunan) onaylı İK bağlarıyla ayrı kişiler olmalı, doğrulayan belge sahibi olmamalı; bağsız hesap ya da kimlik olmayan hesap sayılmaz. Bu güvenli taraftır, onay uydurmaz.

**Kaynak locator'ları.**
- PO geri bildirimi 19.12.26 "Kişi bazlı belge (STCW) yönetimi değişiklik analizi" paragraph:50 (dosya ve farklı kişi kalır; gemide görevlendirme yerine belge doğrulama yetkisi, İK/crewing rolü) ve paragraph:252 (doğrulama yetkisi: İK, crewing). Kaynak, yetki bitince doğrulamanın güncel kalacağını söylemiyor.
- docs/phases/S7-WPA-20261120.md satır 38: DEV-048, sunucu tarafından verilen `CrewAuthority` (scope CredentialVerification, duty Crewing/DPA/Master).
- 53.01 paragraph:1239 "ANALYSIS53-T13 Belge doğrulama kesintisi".
- backend/Poseidon.Domain/CrewEligibility.cs:230 `Verified => (ReviewRequired, "CREDENTIAL_VERIFICATION_NOT_CURRENT")`.

**Uygulama.** `PersonCredentialVerification` kaydına `AuthorityId/AuthorityRoleId/AuthorityVesselId` eklendi (migration `20261223030413_PersonCredentialVerifierAuthority`; üçü birlikte boş ya da üçü dolu ve karar Verified). `POST hr/person-credentials/{id}/verifications` Verified kararda doğrulayanın tuttuğu atamayı kaydeder (isteğe bağlı `authorityId`; tutulmayan atama 403 `authority_not_current`, atama yoksa boş kaydedilir = güncel değil). Ortak kontrol `PersonCredentialFacts.AuthorizedAsync`: uygunluk değerlendiricisi (CrewEligibilityEvaluator), gemi uyum kaydı (CrewComplianceEndpoints), çevrimdışı belge özeti (CrewCertificateOfflineEndpoints) ve planlama (CrewPlanningEndpoints) aynı kontrolü kullanır.

**Testler.** Birim: `PersonCredentialFactsTests.A_verified_document_counts_only_while_the_appointment_of_its_verifier_holds`. PostgreSQL: `PersonCredentialVerifierApiTests` (geçen durum, aynı kişinin ikinci hesabı, bağsız doğrulayan, bağsız beyan eden, belge sahibinin kendi hesabı, atama biten doğrulayan, atamasız eski kayıt); `PersonCredentialApiTests` (tutulmayan atama 403, atamasız kayıt); `ReadinessEndToEndApiTests` kişi belgesi yoluna taşındı (belge kişi belgesi olarak beyan edilir, ayrı kişi atamasıyla doğrular; RELEASE ve GO verilebilir, atama bitince NOT_CURRENT).
