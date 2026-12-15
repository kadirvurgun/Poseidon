# RAD-001 / RAD-002 çevrimdışı kabul vakaları — kapsayan testler ve durum (13.12.2026)

Kaynak: `docs/requirements/po-rad-20261210.md` (RAD-001-AC1…AC7, RAD-002-AC1…AC3); plan `docs/analysis/rad-001-002-gap-20261213.md` (OFF-01…OFF-10, §5–§7).
Dal `off10`, taban `ebc9f6ba`. Canonical 121 iş / 970 SP sayımına girmez (ADAY).

> **Bu belge sentetik laboratuvar kanıtını izler; gemi, pilot veya saha kabulü değildir.** Buradaki hiçbir satır gerçek gemide, gerçek cihaz ve bağlantıyla yapılmış bir 24 saatlik kesinti kabulünün yerine geçmez (gap §7.7). Testler sentetik seed, sentetik operatör politikası ve kurgusal hesaplarla çalışır; sahte doğrulanmış kanıt, imzalı emniyet kararı veya kimlik bilgisi içermez.

## Durum sözlüğü

| Durum | Anlamı |
|---|---|
| **DEFERRED** | Test yazıldı, gerekli altyapı (Docker/PostgreSQL, imzalı lab host) bu ortamda yok; koşulmadı. |
| **AUTHORED_UNVERIFIED** | Test veya davranış yazıldı ama hiçbir koşuyla doğrulanmadı. |
| **ÖNCEKİ YEREL GEÇİŞ** | Hedefli birim/vitest testi önceki paket raporunda yerelde geçti (rapor adı verilir); bu pakette yeniden koşulmadı. CI veya bağımsız QA kanıtı değildir. |
| **BU PAKETTE GEÇTİ** | Bu pakette gerçekten koşuldu ve geçti (yalnız aşağıda açıkça yazılanlar). |

Hiçbir vaka **PASS / kabul edildi** değildir: kabul = gerçek test + CI + bağımsız QA.

## Vaka tablosu

| AC | Beklenen | Kapsayan testler (dosya:satır) | Durum |
|---|---|---|---|
| RAD-001-AC1 | 24 saat bağlantısızlıkta kritik modüller çalışır | **Playwright (OFF-10, gerçek build + gerçek SW + gerçek API/PG, imzalı lab):** `tests/Poseidon.Browser.Tests/register-specs/offline-acceptance-cases.ts:45` (adımlar: hazırlık :64, kopma :120, yakalamalar :123, okuma kopyaları :156, +24 saat :165, çevrimdışı yenileme :183, yeniden bağlanma :193, yarıda kesilen senkron :217, sonuç denetimleri :254, iş emri :283). Manifest/fixture: `tests/Poseidon.Browser.Tests/lab/offline-acceptance-manifest.test.ts:15,27`. SW kapsamı: `frontend/scripts/offline-shell-build.test.ts:126,149` (vitest). | Yolculuk **DEFERRED** (Docker ve imzalı lab yok). Manifest/fixture testi **BU PAKETTE GEÇTİ** (2/2). offline-shell-build **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-11). Bilinen beklenen kırmızı: OFF-10-F1 (aşağıda). |
| RAD-001-AC2 | İş izni sırasında kopma: veri kaybı yok, taslak yerel kuyrukta | PG: `tests/Poseidon.Api.Tests/PermitToWorkOfflineApiTests.cs:68,117,150,169`. Vitest: `frontend/src/product/permit-to-work-offline.test.ts:22,30,62`, `PermitToWorkOfflinePanel.test.tsx`, `PermitToWorkOffline.test.tsx`. Domain: `tests/Poseidon.Domain.Tests/PermitToWorkOfflineRulesTests.cs`. Playwright: `offline-acceptance-cases.ts:81-92,130-134,246-252`. | PG **DEFERRED**; vitest/domain **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-13); Playwright **DEFERRED**. |
| RAD-001-AC3 | Risk değerlendirmesi kesintisinde taslak korunur | PG: `tests/Poseidon.Api.Tests/RiskAssessmentOfflineApiTests.cs:71,114,144,184`. Vitest: `frontend/src/product/risk-assessment-offline.test.ts:25,32,47`, `RiskAssessmentOffline.test.tsx`. Domain: `RiskAssessmentOfflineRulesTests.cs`. Playwright: `offline-acceptance-cases.ts:94-100,136-143,217-244`. | PG **DEFERRED**; vitest/domain **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-14); Playwright **DEFERRED**. |
| RAD-001-AC4 | Sertifika sorgusu son senkron yerel veriden, senkron zamanıyla | PG: `tests/Poseidon.Api.Tests/CrewCertificateOfflineSnapshotTests.cs:21,61,82`. Domain: `CrewCertificateOfflineSnapshotPolicyTests.cs`. Vitest: `frontend/src/product/crew-certificate-offline.test.ts:19,56,63`, `CrewCertificateOfflinePanel.test.tsx`, `offline-storage-roundtrip.test.ts:78,96`, `OfflineSyncStrip.test.tsx:10,23,36`. Playwright: `offline-acceptance-cases.ts:109-112,157-161,176-179`. | PG **DEFERRED**; domain/vitest **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-11, -12); Playwright **DEFERRED**. |
| RAD-001-AC5 | Bakım kaydı yerelde tamamlanır, bağlantıda gönderilir | PG: `tests/Poseidon.Api.Tests/WorkOrderOfflineApiTests.cs:59,100`, `WorkOrderCompletionRequestApiTests.cs:28,76,103`. Vitest: `frontend/src/product/work-order-completion-offline.test.tsx:35,44,52,64`. Playwright: `offline-acceptance-cases.ts:102-106,145-154,283-297`. | PG **DEFERRED**; vitest **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-16); Playwright **DEFERRED**, OFF-10-F1 nedeniyle iş emri adımı beklenen kırmızıdır. |
| RAD-001-AC6 | Son senkron yetki kopyasıyla yetkisiz işlem engellenir; süresi dolmuş kopya yazma vermez | PG: `tests/Poseidon.Api.Tests/OfflineLeaseWindowApiTests.cs:20,103,121`, `OfflineApplicationTests.cs:116,130`, `OfflinePolicySettingApiTests.cs:51`. Domain: `OfflineLeaseWindowsTests.cs:23,27`, `OfflineReplayPolicyTests.cs`. Vitest: `frontend/src/product/offline-lease-clock.test.ts:14,29,36`, `OfflineAuthorityBadge.test.tsx`. Playwright (24 saat ileri, yazma kapalı): `offline-acceptance-cases.ts:165-174`. | PG **DEFERRED**; domain/vitest **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-10, -17); Playwright **DEFERRED**. |
| RAD-001-AC7 | Çevrimdışı doküman: son senkron kontrollü revizyon, revizyon ve senkron tarihiyle | PG: `tests/Poseidon.Api.Tests/ControlledDocumentOfflineSnapshotTests.cs:39`. Domain: `ControlledDocumentOfflineSnapshotPolicyTests.cs`. Vitest: `frontend/src/product/controlled-document-offline.test.ts:36,44,52`, `OfflineDocumentShelf.test.tsx`. Playwright: `offline-acceptance-cases.ts:113-116,162-163,180-181`. | PG **DEFERRED**; domain/vitest **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-12); Playwright **DEFERRED**. |
| RAD-002-AC1 | Senkron kesintisinde idempotent anahtarla güvenli yeniden başlama | PG: `tests/Poseidon.Api.Tests/SyncOperationTests.cs:26,55`, `OfflineApplicationTests.cs:58,78`, `SameKeyReplayRaceTests.cs:65,85`, `PermitToWorkOfflineApiTests.cs:68`, `RiskAssessmentOfflineApiTests.cs:71`. Vitest: `frontend/src/product/offline-chaos.test.ts:131,142`. Playwright (gerçek commit sonrası yanıt kaybı, aynı gövde ve anahtarla yeniden deneme): `offline-acceptance-cases.ts:217-244`. | PG **DEFERRED**; vitest **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-15); Playwright **DEFERRED**. |
| RAD-002-AC2 | Gemi ve karada aynı kayıt değişir → çakışma merkezi, sessiz üzerine yazma yok | PG: `tests/Poseidon.Api.Tests/SyncConflictCenterTests.cs:203,236,283,338`, `PermitToWorkOfflineApiTests.cs:117`, `RiskAssessmentOfflineApiTests.cs:114`, `WorkOrderOfflineApiTests.cs:100`, `DailyOfflineTests.cs:96`. Unit: `SyncConflictCenterTests.cs:41,86,131`. Vitest: `frontend/src/product/ConflictCenterWorkspace.test.tsx:54,64`, `offline-chaos.test.ts`. Playwright (kara tarafı değişikliği → `permitToWork` Open → "Keep server copy" → Resolved): `offline-acceptance-cases.ts:199-205,246-281`. | PG **DEFERRED**; unit/vitest **ÖNCEKİ YEREL GEÇİŞ** (PRODUCT-UX-15); Playwright **DEFERRED**. |
| RAD-002-AC3 | Bağlantı geri gelince mükerrer kayıt yok | PG: `tests/Poseidon.Api.Tests/OfflineApplicationTests.cs:58`, `DailyOfflineTests.cs`, `SyncOperationTests.cs:26`, `WorkOrderCompletionRequestApiTests.cs:28`. Vitest: `offline-chaos.test.ts:153,163`. Playwright (günlük 1 makbuz/1 revizyon, risk 1 kayıt, 1 tamamlanma talebi): `offline-acceptance-cases.ts:255-264,294-296`. | PG **DEFERRED**; vitest **ÖNCEKİ YEREL GEÇİŞ**; Playwright **DEFERRED**. |

Satır numaraları `off10` dalının bu commit'indeki dosyalara aittir.

## OFF-10 yolculuğunun bulduğu boşluklar (koşmadan, kaynak okumasıyla)

| Kimlik | Bulgu | Etki | Yer |
|---|---|---|---|
| **OFF-10-F1** | İş emri çevrimdışı paneli her "Prepare for offline" tıklamasında **yeni** bir enrollment açıyor (`authorize(vessel, workOrder, null, …)`); kayıtlı bağlamı bulma/yeniden yetkilendirme yolu yok. Anahtar yuvası enrollment kimliğine bağlı olduğundan, çevrimdışı yenilemeden sonra eski kuyruktaki kanıt ve tamamlanma beyanı arayüzden açılamıyor (veri cihazda duruyor ama gönderilemiyor). PTW ve risk dikeyleri `prepare()` ile mevcut enrollment'ı yeniliyor; günlükte "Find retained contexts" var. | RAD-001-AC1/AC5: yenileme sonrası bakım kaydı gönderilemez. Yolculuk `offline-acceptance-cases.ts:288` satırında bu nedenle kırmızı olmalıdır. | `frontend/src/product/WorkOrderOfflinePanel.tsx:51` |
| **OFF-10-F2** | İş emri panelindeki çakışma bağlantısı `/app/offline-conflict-center/{vessel}` adresine gidiyor; uygulama yalnız `/app/offline-conflict-center` (+ `?vessel=`) yolunu tanıyor. | Bağlantı "bulunamadı" ekranına düşer. | `frontend/src/product/WorkOrderOfflinePanel.tsx:113`, `frontend/src/App.tsx:134` |
| **OFF-10-F3** | Hazırlık yazıldı (AUTHORED_UNVERIFIED): `scripts/bundle_offline_acceptance_fixture.py` (politikalar yalnız lab yazarı + fixture gemisine kapsanır, operatör politikası üzerine yazılmaz), `scripts/bundle_offline_acceptance_provision.ts` (yazar taslak → ayrı gözden geçiren RELEASE → yazar START = IN_PROGRESS; fixture dosyası), `bundle_oidc_lab.py` eylemleri. Saf testler `scripts/test_bundle_offline_acceptance_fixture.py`. | Gerçek lab koşusu DEFERRED (Docker yok). | `tests/Poseidon.Browser.Tests/register-specs/offline-acceptance-fixture.ts:7-15` |

## Açık insan / pilot kararları (gap §7) — hepsi AÇIK

1. Mimari: gemide sunucu düğümü veya replika gerekli mi (PO metni "gemi-kara veri senkronizasyonu")? Ayrı ADR, altyapı ve müşteri kararı.
2. Kira üst sınırı: 24 saatlik kesintiyi güvenle kapsayan süre (ör. 36–72 saat) ve modül bazında farklılaşma. Bugün üst sınır 86400 sn; lab politikası 3600 sn. Emniyet ve müşteri kararı.
3. Yeniden başlatmada yetki: cihaz kilidi/PIN ile süreli yetki kopyası. Karar verilene kadar fail-closed davranış korunur (yolculuk bunu doğrular, adım 5).
4. Sertifika snapshot içeriği: hangi alanların çevrimdışı tutulabileceği; KVKK veri minimizasyonu (sertifika numarası şu an hariç). Hukuk/gizlilik kararı.
5. D-STATE-01: iş emri tamamlanma durum sözlüğü (OFF-07 yalnız "tamamlanma talebi bekliyor" üretir).
6. Çevrimdışı kanıt geçerliliği: çevrimdışı yakalanan gaz ölçümü ve izolasyon kaydını çevrimiçi dönüşte kimin, nasıl doğrulayacağı. Marine SME kararı.
7. Saha kabulü: 24 saatlik kesintinin gerçek gemide, gerçek cihaz ve bağlantıyla pilot kabulü. OFF-10 yalnız sentetik laboratuvar kanıtıdır.
