# PRODUCT-UX-14 — OFF-06 risk değerlendirmesi kalıcı çevrimdışı taslak (RAD-001-AC3)

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri yazıldı ama koşulmadı, **DEFERRED** (Docker yok). Bağımsız QA 13.12 14:45'te başladı. Push yok (kimlik dalı CI kırmızı).
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-001-AC3; plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-06.
Commit'ler: f1a56317 (backend, migration `20261213105903_RiskAssessmentOffline`), 5d3f97aa (UI); alt-ajan, birleştirme d99485eb.

## Teslim edilenler
- **Komut kutusu:** bellekteki `RiskAttempt` kaldırıldı, yerine `risk-command-outbox.ts` geldi. Dondurulmuş her komut gönderilmeden önce cihazda şifreli saklanır. Sayfa yenilense de aynı komut aynı `Idempotency-Key` ile yeniden sunulur. Bu, gerçek WebCrypto ve `fake-indexeddb` ile test edildi.
- **Çevrimdışı kuyruk:** `/api/v1/risk-assessment-offline` uçlarıyla çalışır. Yalnız DRAFT durumundaki değerlendirmede oluşturma ve düzenleme yapılabilir: tehlike satırları ve kontrol önlemleri. Kuyruk OFF-05 desenini izler:
  - kiracı, gemi, yetki, insan aktör, kira penceresi ve politika sunucuda yeniden denetlenir,
  - idempotent makbuz,
  - zincirli yakalama,
  - `MaterialConflict` durumunda gerekçeli açık insan seçimi.
- **Replay'in değiştiremedikleri:** replay değerlendirmenin durumunu ve onayını asla değiştirmez. Koruma ihlalinde denetimli 409 `offline_replay_refused` döner.
- **Kontrol etkinliği:** bir kontrolü yeni "etkin" (PASS) yapmak çevrimdışında reddedilir: cihazda engellenir, sunucu 422 döner. Bu işaret artık riskin kabulüne dayanak olan çevrimiçi bir insan beyanıdır.
- **Çevrimiçi kalan adımlar:** gönderme, inceleme, onay, iade, değişiklik ve okundu bilgisi çevrimdışında gerekçesiyle kapalıdır. Şablondan kopyalayarak oluşturma da yalnız çevrimiçi yapılır.
- **OFF-05 QA dersleri baştan uygulandı:**
  - iş kuralı kaynaklı 4xx yalnız o taslağı "reddedildi" yapar, kuyruk devam eder,
  - öncülü olmayan zincir kaydı `offline_predecessor_unavailable` ile işaretlenir,
  - çakışma görünümü bütün alanları gösterir, silinecek sunucu değişiklikleri için onay kutusu ister,
  - zincir için doğru "önce" değeri kullanılır,
  - durum metni doğrudur.
- **Ekler:** çakışma merkezi kaynağı `riskAssessment`; senkron domain'i `RiskAssessmentDraft`; 17 dil; yalnız tasarım token'ları.

## Birleştirme notu
- `offline_predecessor_pending` kodu artık izin ve risk dikeylerinde ortak kullanılıyor. Bu yüzden 17 dilde genel metin ("aynı kayıttaki önceki çevrimdışı değişiklik…") seçildi.
- `SecurityEventCodes` dosyasında iki tarafın kodları birlikte tutuldu.

## Sınırlar
- Cihaz kuyruğu yalnız çevrimiçi "hazırla" adımından sonra görünür.
- RETURNED durumundaki değerlendirme yalnız çevrimiçi düzenlenir.
- Komut kutusundan bir eylemi silmek yalnız cihazdaki kopyayı siler; komut sunucuya ulaşmışsa etkisi kalır. Onay metni bunu açıkça söyler.

## Doğrulama (birleşik dal d99485eb, gerçek)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0/0 |
| `has-pending-model-changes` | değişiklik yok (iki yeni migration birlikte) |
| Domain (tam) | 2712/2712 |
| API (Integration dışı) | 774/774 |
| Persistence Unit | 216/216 |
| Persistence `ApiSecurityAuditLiteralCode` + `MigrationIdOrdering` | 12/12 |
| `test_endpoint_profiles` + `test_s1_audit_contract` | OK |
| OpenAPI (954 yol) + `api.d.ts` | farksız |
| `tsc -b` | 0 |
| `eslint .` | 0 |
| i18n | 0 eksik / fazla |
| vitest (alt-ajan) risk, offline, çakışma, sync, PTW, i18n, tema | 391/392; tek hata OFF-05 409 metinleriydi, birleşik dalda düzeldi |
| vitest tam (birleşik d99485eb) | **5113/5113, 360 dosya** |
| PG `RiskAssessmentOfflineApiTests` | **DEFERRED** |

## Bağımsız QA (13.12, alt-ajan, yazar ≠ inceleyici, HEAD d99485eb)
Durum ve onay korumaları sağlam. Yeniden doğrulama, idempotens ve SERIALIZABLE davranışı doğru. OFF-05'in kusurları OFF-06'da yok. QA'nın koştuğu testler: Domain 14/14, Persistence 3/3, API 3/3, vitest 25/25.

| # | Bulgu | Durum |
|---|---|---|
| 1 | **BLOCKER:** ikinci çevrimdışı düzenleme ilkini sessizce siliyor. Düzenleyici sunucu kopyasından açılıyor; zincirleme koruyucu çakışmayı kaldırdığı için son yazan kazanıyor. | Düzeltildi (2cad1985/49555201); OFF-05'teki benzeri de vardı, düzeltildi |
| 2 | **Major:** kaydedilmiş bir çevrimdışı oluşturma kaydı kalıcı öncül sayılıyor ve sahte çakışmalar üretiyor. | Düzeltildi (2cad1985/49555201) |
| 3 | **Major:** çevrimdışında yeni PASS (etkin) yasağı aynı kontrol kimliği yeniden kullanılarak aşılabiliyor. | Düzeltildi (2cad1985/49555201) |
| 4 | **Major:** reddedilen kayıttaki çevrimdışı emek kayboluyor; kayıt yalnız silinebiliyor. | Düzeltildi (2cad1985/49555201) |
| 5 | **Minor:** "kendi kopyamı kullan" sunucunun geri çektiği bir PASS'ı geri getirebiliyor. | Düzeltildi (2cad1985/49555201) |
| 6 | **Minor:** komut kutusu etiketsiz ve süresiz; onay kararları yeniden teyit istemiyor. | Düzeltildi (2cad1985/49555201) |
| 7 | **Minor:** sonucu belirsiz komut (5xx) kutudan düşüyor. | Düzeltildi (2cad1985/49555201) |

## Bağımsız QA bulguları düzeltmesi (OFF-06 QA, 13.12)
Durum: **AUTHORED + yerel hedefli testler geçti**; PG testleri yazıldı, **DEFERRED** (Docker yok).
- **#1 BLOCKER (ikinci çevrimdışı düzenleme birinciyi siliyordu):** editör, kuyrukta bekleyen en yeni canlı yakalamadan açılır ve bunu etiketle söyler. Zincirli yakalama `predecessorDigest` (öncülün imzalı gövdesinin X-Offline-Hash'i) bildirir. Sunucu (`OfflineChainRules`) öncülü taban sayar yalnız özet eşleşirse; aksi halde kendi okumasına göre değerlendirir, ilerlemiş başlık `MaterialConflict` olur.
- **#2:** okumadan yeni olmayan öncül (çok önce işlenmiş create) zincirlenmez; istemci + sunucu.
- **#3:** PASS yalnız aynı tehlike altında, içeriği değişmemiş aynı kontrol için korunur. Kimliği yeniden kullanmak 422 döner; cihaz açık mesajla engeller.
- **#4:** reddedilen kaydın yakalanan içeriği okunur ve "yeni taslak olarak yeniden aç" ile kurtarılır (yeni numara, PASS→UNKNOWN, bağlantılar yeniden seçilir).
- **#5:** `useCaptured` güncel sunucu kopyasının söylemediği PASS'i reddeder (birleşim).
- **#6:** komut kutusundaki her girdi işlem, değerlendirme no ve dondurulma zamanıyla gösterilir.
  - 24 saat sonra gönderilmeden silinir (en uzun kira süresi).
  - Karar adımları ayrıca yeniden onay ister.
  - Bağ, oturum kapatınca (`risk-outbox-binding.ts`) silinir; başka kişiye hiçbir girdi sunulmaz.
- **#7:** 5xx, 503 `command_outcome_withheld`, 408/429/401 ve csrf yanıtlarında girdi korunur; yalnız kesin yanıtta silinir.
- **#8 PTW analoğu vardı:** form sunucu kopyasından açılıyordu. Aynı düzeltme uygulandı (kuyruktaki içerik + özet; gaz/izolasyon içerik değiştirmez, özet istemez).
