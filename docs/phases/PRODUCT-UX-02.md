# PRODUCT-UX-02 — Tanımlar ve tüm gemiler grid'i (12.12.2026)

Kaynak: `docs/analysis/product-ux-gap-20261211.md` (MD-02, MD-03, OP-01…06, §2.2 standart sayfa kalıbı). Dal: `feature/product-ux-20261211`.

Durum: **yerel doğrulanmış alt paket, PUSH EDİLMEDİ**. Kimlik taban dalı (`feature/local-identity-20261209`) CI'ı kırmızı olduğu için push durduruldu (bkz. handoff). CI, bağımsız QA ve PostgreSQL entegrasyon testleri bekleniyor. Bu bir canonical sprint kapısı değildir.

## Teslim edilen davranış

### Tanımlar
- **MD-02:** Filo grupları ve gemi tipleri sayfaları. Gemi kaydında sınıflandırma. Reddedilen sınıflandırma, hangi seçimin yanlış olduğunu söyler.
- **MD-03, Tanımlamalar altında ayrı grid sayfaları:**
  - Limanlar, Tedarikçiler, İş izni iş türleri, Zorunlu sertifikalar. Bunlar sürümlü şirket kuralı listeleridir; taslağı bir kişi hazırlar, başka bir kişi onaylar.
  - Şirketler sayfası: liste, kayıt, aktifleştir/pasife al (gerekçe ile). Eksik zorunlu alanlar adıyla gösterilir. Yeni ve Sil komutu yoktur, çünkü her kiracıda tek tüzel kişilik vardır.
  - Tanımlamalar merkezi eğitim/yetkinlik havuzuna da bağlanır.

### İşlem sayfaları (OP): gemi seçtirmeden tüm gemiler grid'iyle açılır
Ortak bileşen `OperationGrid` şunları sunar:
- Gemi sütunu ve süzgeci, sıralama, CSV dışa aktarım.
- Görüntüle; satır kendi geminin kaydını açar.
- Yeni: sunucunun yazılabilir dediği gemi tek ise doğrudan o geminin boş formu açılır, birden çoksa önce gemi sorulur.
- Sunucu, her satıra tek gemi okumasındaki yetki ve gizleme kurallarının aynısını uygular. Tüm gemiler listesi, tek gemi okumalarının birleşiminden fazla satır veya alan göstermez.

| Alan | Sayfalar |
|---|---|
| Emniyet (OP-01) | Risk değerlendirmeleri, emniyet olayları, aksiyon planı, değişiklik yönetimi (MOC), kontrol durumu |
| Teknik (OP-02) | İş havuzu, bakım geçmişi, yedek parça kataloğu, stok, sipariş takibi, kritik yedekler kaydı, servis raporları |
| Personel (OP-03) | Personel atamaları (gemi ve kara), mürettebat planlama gemi adımı grid |
| Uyum (OP-04) | Sörvey öncesi kontrol listeleri, mevzuat incelemeleri (kapsamdaki gemi türüne göre) |
| Kayıtlar (OP-06) | Öneri gelen kutusu, sesli olay taslakları |

Tüm gemiler görünümünde dürüstlük kuralları:
- Tek gemiye ait özetler (engel özeti, yetenekler, onaylı risk bağlantıları) gösterilmez ya da null olarak gelir. Hiçbiri "her şey yolunda" gibi gösterilmez.
- Tekrarlayan arıza bilgisi ve ERP sipariş durumu BİLİNMİYOR olarak kalır.
- Bakım geçmişi bir geminin geçmişini okuyamazsa sayfanın tamamı BİLİNMİYOR olur. Sessizce eksik liste gösterilmez.
- Mevzuat inceleme listesi 20 kayıtla sınırlıdır; fazlası varsa grid bunu söyler (`hasMore`).
- Öneri gelen kutusunda yeni takip için sunulan doğrulanmış servis raporları ve sesli taslaklarda tek gemi ölçümleri yalnız gemi sayfasında görünür.

### SET-01 (kısmi)
- UAT `po` profili artık tanım listelerinin taslağını hazırlar (`config.draft`); onay ikinci, adıyla atanmış hesapta kalır. Gemi/şirket tanımı (`directory.write` + kiracı geneli yönetim) `po` ve `admin`'de zaten açıktı; `esra`nın sorunu menüdeki yerdi (MD-01).

## Doğrulama (yerel, 12.12.2026)

| Kontrol | Sonuç |
|---|---|
| Backend Release build | 0 hata, 0 uyarı |
| Domain testleri | 2476/2476 |
| EndpointProfileRegistryTests | 4/4 (+1 MD-03 ile 5/5) |
| OperationVesselListTests (unit) | 5/5 |
| test_endpoint_profiles, test_s1_audit_contract | OK |
| Frontend tsc, eslint (değişen dosyalar) | temiz |
| Vitest: risk değerlendirmeleri | 14/14 |
| Vitest: emniyet olayları | 17/17 |
| Vitest: IdeasRisk | 16/16 |
| Vitest: MOC | 16/16 |
| Vitest: emniyet ekranları | 50/50 |
| Vitest: teknik, yedek parça, iş emirleri | 204/204 |
| Vitest: TechnicalRecords | 14/14 |
| Vitest: CriticalSpares | 9/9 |
| Vitest: personel | 104/104 |
| Vitest: yardım | 1045/1045 |
| Vitest: manual üretici | 14/14 |
| Vitest: ürün + bileşen tam koşu | 3547/3548 |
| Vitest: OP-04/OP-06 sayfaları + yardım (birleşik dal) | 1291/1291 |
| API birim: EndpointProfileRegistry + OperationVesselList | 11/11 |
| scripts/test_uat_deploy.py | 47/47 |

Tam koşudaki tek hata, koşu sırasında düzenlenen bir test dosyasındaydı; tekrar iki kez geçti. Makine paralel derleme altındayken bazı iş emri testleri 5 sn zaman aşımına düştü; tek başına koşulunca 11/11 geçti.

**DEFERRED (Docker 20 sn içinde yanıt vermedi, CI'da koşacak):**
- PostgreSQL entegrasyon testleri: `OperationVesselListApiTests` (risk, emniyet olayı, aksiyon, MOC ve 4 teknik vaka), `HrFoundationQaApiTests` (filtresiz atama listesi), `CompanyRegistryTests`, `OperationVesselListApiTests` (2 uyum vakası), `OperationVesselListRecordsApiTests` (2 vaka), `FollowUpApiTests` değişen iddia.
- Playwright.

## Bilinen riskler / açık kalanlar
- Dağıtım öncesinde saklanmış idempotency makbuzları yeni gemi alanları olmadan döner. Kesin çözücü bu tekrarları reddeder; risk yalnızca dağıtım anına özgüdür.
- Kalan işler:
  - Panolar Özet'e taşınacak.
  - MD-04: ekipman tipi ve parça kataloğu.
  - RPT-01, SET-01 (`esra` UAT yetkisi).
  - Bağımsız QA.
