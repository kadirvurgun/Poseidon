# OPEN-CYBER-CREW — siber olay, siber hazırlık, kapsama listeleri ve rotasyon planının kapalı adımları

**Durum:** AUTHORED_UNVERIFIED. Yerel kontroller geçti; PostgreSQL testleri DEFERRED (yalnız CI). Kabul edilmedi.
Dal `feature/open-cyber-crew`, taban `0ad0127e`. Dayanak: 04.12.2026 akşam kullanıcı kararı; 63.06 CYP-004…CYP-011, 52.01 paragraph:1908-1980.
Kurallar şirket kuralıdır (`/app/tenant-configuration/rules`): bir kişi girer, başka bir kişi onaylar, kayıt kullandığı sürümü saklar. Sınıf, bayrak veya hukuk onayı değildir.

| Kural | Açtığı adım | Ekran |
|---|---|---|
| `CYBER_SEVERITY_SCALE` | Önem derecesi; kullanılan ölçek sürümü olayda kalır | `/app/cyber-incident` |
| `CYBER_RESPONSE_METHOD` | Sınırlandırma onayı, gemideki sorumlunun OT izni, "sınırlandırma gerekmez" | `/app/cyber-incident` |
| `CYBER_CLOSURE_RULE` | Etki ve geri yükleme kaydı, kabulü, izleme süresi, kişisel veri kararı, kapatma, yeniden açma | `/app/cyber-incident` |
| `CYBER_REQUIRED_CONTROLS` | PASS sonucu: gerekli kontroller, kurtarma hedefleri, geri yükleme testi | `/app/cyber-control`, `/app/cyber-readiness`, `/app/cyber-readiness-dashboard` |
| `REQUIRED_CERTIFICATES` | Sertifika kapsama oranı | `/app/statutory-readiness`, `/app/cert-document-register` |
| `REQUIRED_EVIDENCE` | Kanıt kapsama oranı | `/app/evidence-quality` |
| `CREW_HANDOVER_RULE` | Rotasyon planının onayı ve uygulanması | `/app/crew-rotation-planner` |

## Uçlar (`/api/v1/vessels/{vessel}/…`)

| Uç | İşlem | Yetki |
|---|---|---|
| `POST cyber-incidents/{id}/step` | CyberIncidentStep | `cyber.incident.write` |
| `POST cyber-incidents/{id}/containment/{proposal}/ot-authorization` | CyberOtAuthorize | `cyber.ot.authorize` (yeni) |
| `POST cyber-incidents/{id}/containment/{proposal}/effect` | CyberContainmentEffect | `cyber.incident.write` |
| `GET`, `POST cyber-restore-tests`; `POST …/{id}/review` | CyberRestoreTestList, CyberRestoreTestRecord, CyberRestoreTestReview | `cyber.control.read`, `.write`, `.approve` |
| `GET crew/rotation-plans/{id}`; `POST …/approval` | CrewRotationPlanApprove | `crew.rotation.read`, `.review` |
| `POST crew/rotation-plans/{id}/application` | CrewRotationPlanApply | `crew.rotation.apply` (yeni) ve `crew.write` |

Değişen uçlar: `cyber-incidents/{id}/decision`, `…/containment/{proposal}/review` (kural ve yanıtlar).
Migration `20261205001000_CyberCrewSteps`: yeni tablolar `cyber.CyberRestoreTests`, `crew.RotationPlanRevisions`; geçmiş değişmez, hazırlayan kişi veritabanında da karar veremez, olay ve plan yalnız geçmiş satırıyla birlikte değişir.

## Kararlar ve sınırlar

- **Siber olay:** düzeltme veya yeniden açma yeni bir tur başlatır; önceki sınırlandırmalar sayılmaz. Ölçek değişirse derece yeniden verilir; kapatma kuralı değişirse olay geri gönderilir ve adım yeniden yazılır. Süresi geçen onay iptal edilir, yeni öneri yazılır. POSEIDON hiçbir sisteme komut göndermez.
- **Siber hazırlık:** sonuç her okumada hesaplanır; FAIL, UNKNOWN'dan, o da PASS'tan önce gelir. Eksik, eski, doğrulanmamış veya okuyucuya kapalı her kaynak PASS'ı engeller. Sistemin en yeni testi geçerlidir; geri gönderilen test sayılmaz.
- **Kapsama:** onaylı liste yoksa "yapılandırılmadı" görünür, oran yoktur. Sertifika kodu veya adı listedekiyle aynı (büyük/küçük harf farkı önemsiz), mevcut, süresi geçmemiş ve doğrulanmış olmalıdır. Kanıtta kontrol ve kanıt başlığı aynı, bağlantı güncel, kanıt doğrulanmış olmalıdır.
- **Rotasyon:** onay; kuralı, yanıtları ve kaynak sürümlerini saklar. Kural, kaynak veya süre değişirse uygulanamaz; plan geri alınır veya iptal edilir. Uygulama tek bir taslak görevlendirme açar, hiçbir görevlendirmeyi bitirmez: kişinin süren görevi önce mürettebat modülünde bitirilir.
- Uygunluk yalnız önerilen gemideki kayıtlardan hesaplanır. Seyahat ve vize verisinin kaynağı yoktur, hep "bilinmiyor" görünür; kural izin veriyorsa onaylayan kişi bunu adıyla kabul eder.
- Örnek kurallar FICTIONAL taslaktır ve isteğe bağlı yüklenir; onaylı kural, olay, test veya onay seed edilmez.

## Test adımları (iki hesap: A yazar, B karar verir)

Hazırlık: A kuralları `/app/tenant-configuration/rules` sayfasında yazar (veya örnek taslağı kullanır), B onaylar. A kendi taslağını onaylayamamalıdır.

1. **Siber olay:** A olayı yazar. B dereceyi verir. A OT sistemi için sınırlandırma önerir. Gemideki sorumlu OT iznini kaydeder (bu kişi öneriyi onaylayamaz: B izin verdiyse onay için üçüncü bir hesap gerekir). B onaylar, A uygulamayı, B etkiyi kaydeder. A geri yüklemeyi yazar, B kabul eder; süre dolunca A kapatma ister, B kapatır.
2. **Siber hazırlık:** A geri yükleme testini yazar, B doğrular. Listedeki kontroller ve kanıtları doğrulanana kadar sonuç UNKNOWN kalır; hedefi aşan yeni bir test sonucu FAIL yapar.
3. **Kapsama:** Liste onaylanmadan `/app/statutory-readiness` ve `/app/evidence-quality` oran göstermez. Onaydan sonra eksik kayıtlar satır satır listelenir; doğrulanmamış belge sayılmaz.
4. **Rotasyon:** A planı yazar ve gönderir, A onaylayamaz. B soruları yanıtlar, bilinmeyen kaynakları kabul eder ve onaylar. `crew.rotation.apply` yetkili kişi uygular; mürettebat listesinde yeni bir taslak görevlendirme görünür.

## Kontroller

Yerel, Release derleme 0 hata, 0 uyarı; bekleyen model değişikliği yok. Entegrasyon dışı .NET testleri: Domain 2153/2153, Persistence 267/267, Api 686/686.
Typecheck ve lint temiz; ilgili vitest dosyaları, `src/help` ve `src/i18n`: 1170/1170.
**DEFERRED:** PostgreSQL testleri (`OpenCyberCrewApiTests` 5 test, güncellenen `CyberRecordTests`, `CrewPlanningTests`), migration'ın gerçek veritabanında ileri ve geri çalışması, tarayıcı testleri.

## Birleştirme notu

Kural listesi kısıtı (`CK_CompanyRule_State`) bu migration'da tüm türleri içerir; paralel bir paket tür eklerse liste birleştirilmelidir.
OpenAPI, `api.d.ts` ve rota görüntüsü bu pakette üretilmedi. S1 sayıları: 488 / 474 / 499, 14 gözlem.
