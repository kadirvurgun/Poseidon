# OPEN-CYBER-CREW — siber olay, siber hazırlık, kapsama listeleri ve rotasyon planının kapalı adımları

**Durum:** AUTHORED_UNVERIFIED. İlk teslim 1a7a384e bağımsız QA tarafından reddedildi; bulgular aşağıda düzeltildi. Yerel kontroller geçti; PostgreSQL testleri DEFERRED (yalnız CI). Kabul edilmedi.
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

## Test adımları (BT vakası iki hesap, gemi sistemi vakası üç hesap)

Hazırlık: A kuralları `/app/tenant-configuration/rules` sayfasında yazar (veya örnek taslağı kullanır), B onaylar. A kendi taslağını onaylayamamalıdır. Yetkiler tek tek verilir: `cyber.ot.authorize` (C), `crew.rotation.apply` ve onaylayan kişi için `crew.eligibility.read`. Kurgusal kapatma kuralının izleme süresi 60 dakikadır. Devir teslim kuralında "Seyahat ve vize" kabul edilebilir işaretlenmezse hiçbir plan onaylanamaz.

1. **Siber olay (gemi sistemi):** A olayı yazar ve kanıt bağlar. B dereceyi verir. A sınırlandırma önerir. Gemideki sorumlu C OT iznini kaydeder; vakayı yazan veya değiştiren kişi izin veremez, onaylayamaz, etkiyi doğrulayamaz. B onaylar, A uygular ve etkiyi kaydeder, B doğrular. Geri yükleme için A ayrıca "Elle geri yükle" önlemi önerir; C izin verir, B onaylar, A uygular, B doğrular. İzin süresi dolarsa önlem iptal edilip yeniden önerilir. A geri yüklemeyi en az bir kanıtla yazar, B kabul eder; 60 dakika sonra A kapatma ister, B kapatır.
2. **Siber olay (BT sistemi):** A ve B yeterlidir; OT izni istenmez. Etkisiz kalan bir önlem, aynı sistemde sonradan doğrulanan bir önlem olana kadar geri yüklemeyi durdurur.
3. **Siber hazırlık:** A geri yükleme testini yazar, B doğrular. Listedeki kontroller güncel ve doğrulanmış, okuyucunun açabildiği kanıtla onaylanana kadar sonuç UNKNOWN kalır; hedefi aşan yeni bir test sonucu FAIL yapar. Liste onaylandıktan sonra önemi düşürülen veya kaldırılan sistem, daha yeni bir liste onaylanana kadar sonucu UNKNOWN tutar (`SYSTEM_LOWERED_AFTER_LIST`).
4. **Kapsama:** Liste onaylanmadan `/app/statutory-readiness` ve `/app/evidence-quality` oran göstermez. Onaydan sonra eksik kayıtlar satır satır listelenir; doğrulanmamış belge sayılmaz.
5. **Rotasyon:** A planı yazar ve gönderir, A onaylayamaz. B soruları yanıtlar, bilinmeyen kaynakları kabul eder ve onaylar. 366 günden uzun bir dönem kendi nedeniyle reddedilir. `crew.rotation.apply` yetkili kişi uygular; "Uygula" düğmesi gelecek reddi önceden gösterir; mürettebat listesinde yeni bir taslak görevlendirme görünür.

## Bağımsız QA incelemesi (1a7a384e: REJECT) ve düzeltmeler

PostgreSQL koşusu 47443686830: persistence 144/144, yeni API testlerinden üçü kırmızıydı (üçü de test hatası).

| Bulgu | Sonuç |
|---|---|
| Test :83, :113, :154 | NO yanıtlarına not eklendi; `'{{}}'` kaçışı; `CrewPlanningActor` artık `crew.rotation.apply` yetkisini de kaldırır. Assertion gevşetilmedi. |
| H1 | `NeedsOt` öneride saklanır (DB kolonu, varsayılan true, değiştirilemez); karar "o zaman gerekli VEYA şimdi gerekli". MANUAL_OT_TASK, ISOLATE_MANUALLY ve RESTORE_MANUALLY her zaman OT izni ister; sınıfsız sistem OT sayılır. DB CK ve tetikleyici aynı kuralı uygular. API testi: öneriden sonra sistem BT yapılır, izin yine istenir. |
| M1 | Pinler okuyucudan bağımsız güncel kanıt başlığıyla karşılaştırılır (`CyberAccess.Held`); kaldırılmış, dosyası temiz olmayan veya değişmiş kanıt `evidence_changed`, karar verenden gizli kanıt `linked_resource_unavailable` verir. API testi gizli kanıtı kapsar; "değişmiş kanıt" yalnız domain/uç mantığı düzeyinde test edildi. Not: OT izni ve önlem onayı vaka kanıtını kontrol etmez (kanıt kuralı vaka adımlarına aittir). |
| M2 | NOT_EFFECTIVE önlem, aynı sistemde sonradan doğrulanan aynı türden bir önlem veya yeni bir "sınırlandırma gerekmez" kararı olana kadar geri yüklemeyi durdurur (`containment_not_effective`); sonraki öneri "gerekmez" kararını bitirir; RESTORE_MANUALLY sınırlandırma sayılmaz. API testi eklendi. |
| M3 | Vakayı yazan, düzelten, öneren veya önlemi uygulayan kişi Authorize, AuthorizeOt, Return, Reject, Confirm ve Deny yapamaz; komutta ve DB tetikleyicisinde. Üç hesaplı OT ve iki hesaplı BT vakasının sonuna kadar gittiği API testleriyle yazıldı; test adımları düzeltildi. |
| M4 | 366 günden uzun dönem `rotation_period_too_long` ile reddedilir; uygunluk satırı `PERIOD_TOO_LONG` gösterir. API ve domain testi. |
| M5 | Basit yol seçildi: liste onayından sonra önemi düşürülen veya kaldırılan sistem, daha yeni bir liste onaylanana kadar UNKNOWN (`SYSTEM_LOWERED_AFTER_LIST`). Ayrı bir onay adımı açılmadı. API testi: PASS, sonra FAIL, düşürme ile UNKNOWN, yeni liste ile PASS. |
| M6 | Kanıt öğe öğe `HumanReviewEndpoints.Visible` ile süzülür; gizli kanıt EVIDENCE_WITHHELD, doğrulanmamış EVIDENCE_NOT_VERIFIED, eskimiş EVIDENCE_NOT_CURRENT olur. |
| M7 | Down başta yeni durumlu satır varsa 55000 ile hiçbir şey değiştirmeden durur; kural kısıtı NOT VALID ile geri konur. PostgreSQL testi `CyberCrewRollbackTests` (DEFERRED). |
| M8 | 63.06 paragraf 232 ve 245: BT olmayan, entegre, sınıfsız sistem veya sistemsiz vaka için geri yükleme, gemide izinli ve doğrulanmış bir RESTORE_MANUALLY önlemi ister (`restoration_authorization_missing`) ve en az bir kanıt (`required_evidence_missing`); geri yükleme adımı kanıtı kendisi bağlar. İzin süresi dolunca çıkış: iptal ve yeni öneri. API testi. |
| L1 | Rotasyon ekranı `rule_changed` için kural ekranının metnini gösterir. |
| L2 | Önlem zamanı dakikaya yuvarlanarak karşılaştırılır (komut ve DB). |
| L3 | WORK_REST_NON_COMPLIANT her zaman NOT_SUITABLE verir. |
| L4 | Önem ölçeği kabul ve kapatma adımlarında yeniden kontrol edilir (`severity_rule_changed`). |
| L5 | Karar verenin CONFIRMED kişisel veri kararı yazanın NONE_IDENTIFIED yanıtıyla ezilemez (`privacy_impact_confirmed`); ekran yalnız CONFIRMED sunar. API testi. |
| L6 | INSERT tetikleyicileri (olay, önlem, geri yükleme testi, rotasyon planı); SAVE için PreparedBy=ActorId; ApprovalValidUntil, önem ve etkiler geçmiş satırı olmadan değişemez. Not: başka bir yazarın SUBMIT ve REVISE adımı PreparedBy'ı korur. |
| L7 | Onayda yalnız görülebilen çakışmalar sayılır; uygulamada gizli gemideki çakışma nötr `linked_resource_unavailable` verir, gemi veya kişi açıklanmaz. |
| L8 | "Uygula" adımı aynı ret kontrolünü kullanır ve reddi önceden gösterir. |
| L9 | Geri gönderilmiş en yeni test, daha yeni bir test kaydedilene kadar UNKNOWN verir; eşit zamanlar CompletedAt, RecordedAt, Id sırasıyla çözülür. |
| L10 | Düzeltmeden önceki izinle CARRY_OUT `containment_case_corrected` ile reddedilir; Cancel açık kalır. |
| UAT yardımı | Yetkilerin tek tek verildiği, 60 dakikalık örnek izleme süresi (kural en az 5 dakikaya izin verir), 366 gün sınırı, düşürülen sistemler ve "Seyahat ve vize" notu TR/EN yardımda; kural ekranında 17 dilde ipucu. |

Yeni ret kodları `SecurityEventCodes.Results` içinde ve 17 dilde: `containment_not_effective`, `restoration_authorization_missing`, `privacy_impact_confirmed`, `rotation_period_too_long`.
Ayrıca AI ve servis hesaplarının yeni adımların hiçbirini yapamadığı API testiyle yazıldı.

## Kontroller (QA düzeltmeleri sonrası)

Yerel, Release derleme 0 hata, 0 uyarı; bekleyen model değişikliği yok. Entegrasyon dışı .NET testleri: Domain 2157/2157, Persistence 267/267, Api 686/686.
Typecheck ve lint temiz; ilgili vitest dosyaları, `src/help` ve `src/i18n`: 1170/1170. i18n: eksik ve fazla anahtar 0. Gizli bilgi taraması: değişen dosyalarda bulgu yok (depodaki 172 eski bulgu değişmedi).
**DEFERRED:** PostgreSQL testleri (`OpenCyberCrewApiTests` 9 vaka, `CyberCrewRollbackTests`, güncellenen `CyberRecordTests`, `CrewPlanningTests`), migration'ın gerçek veritabanında ileri ve geri çalışması, tarayıcı testleri.

## Birleştirme notu

Kural listesi kısıtı (`CK_CompanyRule_State`) bu migration'da tüm türleri içerir; paralel bir paket tür eklerse liste birleştirilmelidir.
OpenAPI, `api.d.ts` ve rota görüntüsü bu pakette üretilmedi. S1 sayıları: 488 / 474 / 499, 14 gözlem.
