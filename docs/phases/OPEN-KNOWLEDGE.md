# OPEN-KNOWLEDGE — yük, emniyet kültürü, müşteri değeri ve yardımcının kapalı adımları

**Durum:** AUTHORED_UNVERIFIED. Yerel hedefli kontroller geçti; PostgreSQL testleri DEFERRED (yalnız CI). Kabul edilmedi.
Dal `feature/open-knowledge`, taban `7787b9c4`. Dayanak: 04.12.2026 akşam kullanıcı kararı; 62.03 §4-7, 61.01 §14 ve §41-44, 63.05 §5-8, 17.01 §32-34.
Kurallar OPEN-GOVERNANCE'taki şirket kuralıdır: bir kişi girer, başka bir kişi onaylar, sonuç kullandığı sürümü saklar ve gösterir.

| Kural | Açtığı adım |
|---|---|
| `CARGO_RULE_SET` | Sınıflandırma onayı, gözlemin geçti sayılması, uygulanmaz beyanı, hazır sonucu. İnceleyen kişi yetkili olmalı ve kuralda o adım için yazılmalıdır |
| `SAFETY_CULTURE_METHOD` | Biten dönemin üç ölçümü. En az 10 farklı bildiren; üç değer birlikte görünür veya hiç görünmez |
| `CUSTOMER_VALUE_METHOD` | Başlangıç ve sonraki değerin kaydı, ikinci kişinin doğrulaması, karşılaştırma |
| `COPILOT_USE_RULE` | Yardımcı: izinli kayıt grupları ve izinli cevap servisi |
| `CONFIDENTIAL_REPORTING_RULE` | Gizli bildirim sayfasındaki gizlilik bildirimi ve prosedür metni |

Kural istemeyen yeni kayıt: öğrenme kartı (yaz, gönder, içerik ve gizlilik için iki farklı kişi, yayımla, etki kontrolü). `approved_lessons` listeleri artık bu kartları gösterir.

## Uçlar (`DirectoryRead`)

| Uç | İşlem | Yetki |
|---|---|---|
| `GET /api/v1/safety-culture-pulse`, `POST .../refresh` | SafetyCulturePulse, SafetyCultureRefresh | `incident.culture.read`, `incident.culture.refresh` |
| `GET /api/v1/learning-cards`, `POST`, `POST .../{id}/steps` | LearningCardList, LearningCardSave, LearningCardStepRecord | `incident.learning.read`, `.update`, `.approve`, `.publish`, `.verify` |
| `GET /api/v1/customer-value`, `POST .../measurements`, `POST .../measurements/{id}/review` | CustomerValue, ValueMeasurementRecord, ValueMeasurementReview | `value.dashboard.read`, `value.measurement.write`, `value.measurement.verify` |
| `GET /api/v1/copilot`, `POST /api/v1/copilot/answers` | CopilotStatus, CopilotAsk | `ai.copilot.read` |

Değişen yanıtlar: yük uçları (`rule`, yanıtlar, hazır sonucu), `confidential-reporting` (`rule`).
Migration'lar: `CargoRuleDecisions`, `SafetyCultureMeasures`, `CustomerValueMeasurements`, `ConfidentialReportingRule`, `KnowledgeReviewFixes`.

## Yardımcının sunucu ayarı

| Ayar (ortam değişkeni) | Değer |
|---|---|
| `Copilot__Enabled` | `true` |
| `Copilot__Provider` | `TEST_EXTRACT` (yapay zekâ yok, dışarıya veri gitmez) veya `ANTHROPIC` |
| `Copilot__ApiKeyReference` | Yalnız `ANTHROPIC`: anahtarı tutan ortam değişkeninin **adı** |
| `Copilot__Model`, `Copilot__TimeoutSeconds`, `Copilot__MaxOutputTokens`, `Copilot__QuestionsPerHour`, `Copilot__CompanyQuestionsPerHour`, `Copilot__ParallelQuestions` | İsteğe bağlı; varsayılan `claude-sonnet-5-6` (23.12.2026; önce `claude-opus-5-5`), 90, 16000, 30, 300, 4 |

Eksik ayarın adı ekranda yazar. Soru ve yanıt saklanmaz, günlüğe yazılmaz. Güvenlik sınırları: `docs/security-baseline.md`.

## Kaynaktan sapmalar ve sınırlar

- **Emniyet kültürü:** anket yok; 61.01 §43 anketi, duygu ölçümünü ve gizli bildirimi dışlar. Yayımlanan kart değiştirilemez, geri çekilip yeniden yazılır. Kartın olayla bağlantısı yok.
- **Müşteri değeri:** para, tasarruf veya neden hesabı yok. Sayıları kişi girer; pilot telemetrisi karıştırılmaz. Paket ve fiyat listesi (`package_catalogue`) kapalıdır: ticari karar ve sözleşme kaydı ister.
- **Yardımcı:** belgelerin tam metnini değil liste verisini kullanır (her listeden en yeni 25, toplam 40 kayıt). Emniyet olayı, mürettebat, sağlık ve güvenlik kayıtları kapsam dışıdır. `ai_suggestions` kapalıdır, çünkü saklanan makine önerisi yoktur.
- **Yük:** kural seti bir yayının (IMDG vb.) yerine geçmez; EmS/MFAG metni üründe yoktur.
- Anonim bildirim kanalı açılmadı: oturumsuz giriş kapısı ayrı bir güvenlik tasarımı ister.

## Yalnız kural eksikliğinden kapalı kalan, bu pakete sığmayan adımlar

| Ekran | Kapalı adım | Gerekenler |
|---|---|---|
| Siber olay | Önem derecesi (`severity_policy_missing`) | Önem ölçeği kuralı, olayda sürüm sabitleme, `CK` değişikliği |
| Siber olay | "Sınırlandırma gerekmez" ve sınırlandırma onayı (`containment_runbook_missing`, `operational_authorization_missing`) | Müdahale yöntemi kuralı; OT için gemideki yetkilinin onay kaydı; yeni durumlar |
| Siber olay | Kapatma (`closure_sources_missing`) | Kapatma kuralı ile etki, geri yükleme, izleme ve kişisel veri kararı kayıtları |
| Siber hazırlık | PASS sonucu | Gerekli kontrol kümesi, kurtarma hedefi ve geri yükleme testi kaydı |
| Sertifika hazırlığı, kanıt kalitesi | Kapsama oranı | Gemi başına gerekli sertifika, kontrol başına gerekli kanıt listesi |
| Rotasyon planı | Onay ve uygulama | Devir teslim kuralı yanında sürüm geçmişi, donatım bağlantısı, önerilen gemideki uygunluk ve seyahat kaynağı |

## Birleştirme notu

`CompanyRulePolicy.Kinds` ve `CK_CompanyRule_State` her yeni kural türünde değişir. Paralel dallar birleşince kısıt, model anlık görüntüsü ve S1 sayıları tek migration ile yeniden üretilmelidir. OpenAPI, `api.d.ts` ve rota anlık görüntüsü entegrasyonda üretilecek.

## Bağımsız QA düzeltmeleri (6a0e685e reddi)

| Bulgu | Yeni davranış |
|---|---|
| H1 | Yardımcı, ISPS kısıtlı dokümanları kişinin yetkisi ne olursa olsun okumaz ve göndermez |
| H2 | Kabul edilmemiş her kontrol HAZIR sonucunu engeller; başarısız kontrolü yalnız aynı kontrolün kabulü kaldırır |
| H3 | Bitiş tarihi bilinmeyen gerekli belge UNKNOWN verir; süresizlik açıkça yazılır. Bağlı doküman yürürlükte olmalıdır; ileri tarihli düzenleme günü reddedilir |
| M1, M2 | Servis yanıtından sonra üyelik, kural ve alıntılanan kayıtlar veritabanından yeniden okunur |
| M3 | Gönderimden önce `Attempted` ve grup başına `CopilotSend` kaydı; sonuç kaydı iptalden sonra da yazılır |
| M4 | Parçalar birleştirilir, yanıt bütün olarak gösterilir veya hiç gösterilmez (N1); alıntı yanında görünür |
| M5 | Ölçüm ve mod başına tek onaylı başlangıç, dönem başına tek onaylı sonraki değer; değiştirme gerekçe ve ikinci kişi ister, karşılaştırmada görünür |

Kararlar: başlangıç değeri dönem başına değil toplamda tektir, çünkü başka dönem aynı açığı bırakırdı. Düzenleme günü için en doğudaki saat dilimi kadar (14 saat) pay vardır. Aynı anda soru sınırını her API süreci kendisi sayar.

## Yerel sonuçlar

- Release derleme: 0 uyarı, 0 hata. Integration dışı testler: Domain 2066/2066, Persistence 257/257, Api 655/655 (QA düzeltmelerinden sonra).
- EF: bekleyen model değişikliği yok. Frontend typecheck ve lint: çıkış kodu 0. Gizli bilgi taraması: bu paketin dosyalarında bulgu yok.
- Vitest (tam): 3613 geçti, 9 kaldı. Kalanların hepsi `scripts/offline-shell-build.test.ts` içinde; yerel Node 22 için bilinen durum, CI'da doğrulanmalı.
- PostgreSQL testleri (`OpenKnowledgeApiTests`, güncellenen `CargoRecordTests` ve diğerleri): DEFERRED, yerelde çalıştırılmadı.
- Gerçek yapay zekâ servisi hiç çağrılmadı; istek ve yanıt sahte bir HTTP işleyicisiyle sınandı.

## Yeniden bağımsız QA, `982809c4` (04.12.2026): ACCEPT-WITH-NOTES

- Teşhis koşusu 47405456514: persistence 144/144, API 37/38. Düşen `Security_documents_are_never_sent_...` test hatasıydı: sahte tarayıcı tek bağlantı yanıtlıyordu, test iki dosya yükler. Düzeltildi; ISPS korumasının PostgreSQL kanıtı yeni koşuyu bekler.
- N2 düzeltildi: "bitiş tarihi yok" beyanı, aynı amaçta süresi geçmiş veya yürürlükte olmayan bir belge varken sayılmaz (`REQUIRED_PAPER_DATE_UNKNOWN`).
- **N1 düzeltildi:** kaynaksız bir satır, cümle veya sonradan değişen bir kayıt yanıtın tamamını kaldırır; ekran nedenini söyler. İstem, kaynaksız satırı, başlığı, girişi ve numarayı yasaklar. Gerçek serviste ne sıklıkta yanıt kaldığı ölçülmedi; ilk kullanımda izlenmelidir.
- N3 açık: migration boş tablolar varsayar. Bu paketin önceki bir sürümü çalışmış veritabanında önce satırlara bakılır (UAT'de hiç çalışmadı).
- N4 düzeltildi: liste numarası kaynak istemez; yanıttan sonra kaydın gönderilen başlığı ve metninin tamamı (durum ve tarihler dahil) karşılaştırılır; yeniden okumada veritabanı hatası 503 `service_unavailable` verir; `anthropic-version` başlığı açıklandı.
- Açık (isteğe bağlı): kural setinin hangi belgelerin süresiz olabileceğini söylemesi. Kural alanı, doğrulama ve ekran ister; küçük değildir.
- N1/N4 sonrası yerel: Domain 2068/2068, Persistence 257/257, Api 655/655; Release derleme 0 uyarı; EF bekleyen değişiklik yok. Güncellenen PostgreSQL testleri DEFERRED.

## Son bağımsız QA, `fca12c04` (05.12.2026): ACCEPT-WITH-NOTES

- P1 düzeltildi: yalnız listenin sıradaki numarası kaynaksız olabilir ve gösterilmez. "12." gibi başka bir sayı "kaç tane" sorusunun yanıtı olabilir; kaynak ister.
- **P2 açık:** bir parçası kaynaklı olan cümlenin kaynaksız kalan sözleri de gösterilir. Ekranda hangi sözlerin kaynağı olduğu işaretlenmeli; `\r`, `；` ve boşluksuz Arapça/Hintçe cümle sonları tanınmalı.
- **Gerçek servis:** yalnız uydurma veriyle sınırlı deneme için uygundur (yeni PostgreSQL testleri yeşil olunca). Gerçek şirket verisi için P2, gerçek modelle ölçülmüş bir deneme, kişisel veri kararı ve sağlayıcı sözleşmesi gerekir.
