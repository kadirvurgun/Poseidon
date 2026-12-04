# SCREENS-REMAINING-A — Rotası olmayan 14 ekran

**Durum:** AUTHORED_UNVERIFIED. Yerel Docker'sız kontroller geçti; PostgreSQL testleri DEFERRED. Kabul edilmedi.
Dal `feature/screens-remaining-a`, taban `b5ed4362`.
Gereksinim: 13.05 "Modül Ağacı - 196 Ekran" satırları (aşağıda) ve 14.02 alan satırları.

## Sonuç

`regression_inventory.py`: 196 ekranın 175'i rotalı, 21'i eksik; API-only ekran kalmadı. Bu sayı ekranın tam olduğunu değil, rotasının bulunduğunu gösterir.
Karar türleri: **a)** var olan sayfaya giriş, **b)** var olan veriyle yeni sayfa, **c)** kaynağın istediği kaydın bir kısmı üründe yok ve ekranda adıyla yazılı.

| Ekran | 13.05 | Karar | Yapılan |
|---|---|---|---|
| `poseidon-today` | r3; 61.03 p401 | a | `/app/today[/gemi]` |
| `fleet-vessels` | r18; 59.01 p36-40 | a | `/app/fleet[/gemi...]` |
| `vessel-compliance-passport` | r163; 62.04 p345-347 | a | `/app/fleet/{gemi}/passport` |
| `departure-readiness` | r32; 60.01 p573, 959 | a | `/app/departure-signoff...` |
| `evidence-graph` | r171; 58.02 p1004 (CK-T16) | a | `/app/regulatory-trace`. Kaynak ikinci bir grafik istemez. Römorkör kanıt panelindeki ölü bağlantı da çalışır |
| `work-order-detail` | r80; 59.04 p2216-2250 | a | `/app/work-order-detail/{gemi}/{iş emri}` → iş emri merkezindeki kayıt |
| `crew-profile` | r58; 52.01 p2010-2022 | a | `/app/crew-profile/{gemi}/{atama}` → mürettebat profili |
| `events-learning` | r101; 14.02 r424-442 | a | `/app/safety-events`. Eklenen alanlar: kapanış gerekçesi ve her aksiyon adımının tarihi |
| `technical-requisition` | r89; 63.01, 14.02 r1854-1871 | a | Kritik yedeklerin talep sekmesi. Eklenen alanlar: öneri ve karar tarihi, stok durumu, öngörülen stok, alt ve üst sınır |
| `crew-competence` | r64; 14.02 r383-406 | b + c | Kişi başına açık gereklilik, uygunluk gerekçesi, sertifika, çalışma/dinlenme. Göreve uygunluk kararı ve donatım görevi kayıtlı değil |
| `confidential-reporting` | r100; 61.01 p755-758, 969-970 | b + c | Gizli bildirim sayfası. Anonim kanal, gizlilik bildirimi ve prosedür yapılandırılmadı |
| `qr-asset-scan` | r182; 63.03 p111-135 | b + c | Ekipman koduyla bulma ve isteğe bağlı kamera. İmzalı etiket ve tarama kaydı yok |
| `mobile-task-center` | r181; 63.03 p130, 14.02 r1836-1845 | b + c | Kişinin kendi işleri tek sırada. Kişiye atanan iş emri, eğitim ve cihaz kuyruğu yok |
| `seafarer-welfare` | r148; 14.02 r929-951 | b + c | Gemi için MLC sertifikası, sözleşme tarihi, çalışma/dinlenme kaydı. İş sözleşmesi, ücret, şikâyet, refah denetimi, tıbbi bakım, DMLC yok |

Girişler (`frontend/src/product/screen-id-routes.ts`) adresi hedef sayfaya çevirir: ikinci sayfa, okuma veya yazma yolu yoktur. Hatalı parametreyi hedef sayfa reddeder. Menüye ikinci satır eklenmedi.

## Kurallar

- **Gizli bildirim:** kayıt aynı `SafetyEvent` akışı ve kimlik kasasıdır. Sayfa liste, sayı veya engel okumaz; adreste bildirim veya kod bulunmaz. Metin yalnız sayfanın belleğindedir. Kanalı açmak, genel emniyet okuması olarak denetlenir; denetim listesi kimin gizlilik aradığını göstermez.
- **Tarama:** kod kayıttaki kodla birebir aynı olmalıdır. Etiketteki adres açılmaz; kare veya tarama saklanmaz ve gönderilmez. Kamera yalnız düğmeye basınca istenir; kod bulununca, sayfa gizlenince ve kapanınca durur. Sayfa, kodun kimlik, konum veya iş kanıtı olmadığını yazar.
- **Refah:** satırlarda kişi adı ve kimliği yoktur. Sağlık veya şikâyet deposu açılmadı. Sözleşme tarihi beyandır; imzalı iş sözleşmesi sayılmaz.
- **Yeterlilik özeti:** dört kaynak kendi yetkisiyle ayrı okunur. Yetkisiz bölüm "yetkiniz yok" der, boş görünmez. Genel sonuç üretilmez.

## Uç, yetki, şema

- Yeni uç: `GET /api/v1/confidential-reporting?vesselId=` (`ConfidentialReportingChannelRead`, `NATIVE-READ-1`, `hse.safety_event.report`).
- `GET /api/v1/command-dashboards/{screen}` iki yeni ekran ve iki yeni liste (`crew_terms`, `rest_records`) tanır; yanıt şekli değişmedi.
- Yeni yazma, yetki, migration, denetim kodu veya bağımlılık yok. S1 sözleşmesi değişmedi.

## Davranış değişikliği

`crew-competence` menü anahtarı önceden gereklilik matrisini açıyordu. Artık kişi özetini açar; matrisin anahtarı `training-position-matrix` oldu. Rol menüsünde yalnız `crew-competence` eşlenmişse matris için yeni anahtar da eklenmelidir.

## Kaynaktan sapmalar ve yapılmayanlar

1. 14.02'nin genel "Regulatory Control" alanları (kayıt numarası, doğrulayan, kanıt) `crew-competence` için ayrı form olmadı; sahibi olan kayıtlarda durur. Sertifika ve tasdik numarası özette gösterilmez.
2. Sertifika listesi sunucunun gününe göredir; seçilen tarih aralığını izlemez.
3. 61.01 anonim bildirim, acil kanal ve kanal prosedürü ister. Genel giriş kapısı ve bağlı kontrollü metin yok.
4. 63.03 imzalı (JWS) etiket, etiket iptali, çevrimdışı tarama ve tarama makbuzu ister. Hiçbiri yok. Kamera yalnız `BarcodeDetector` destekleyen tarayıcıda çalışır; diğerlerinde kod yazılır.
5. İş emirleri role atanır, kişiye değil. Bu yüzden görev merkezinde listelenmez. Görev merkezi iş başlatmaz veya bitirmez.
6. `events-learning` için onaylı ders ve dağıtım kaydı yok; `fleet-learning` ekranı bunu ayrıca yazar.
7. Talep ekranında tedarikçi, fiyat, bütçe ve sipariş alanları yok; ERP'nin alanıdır.
8. TR ve EN dışındaki diller makine taslağıdır. Kılavuzlar `reviewed: false`, ekran görüntüsü yok.

## Doğrulama (yerel, 04.12.2026, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build (`Poseidon.slnx`) | 0 hata, 0 uyarı |
| Domain, Persistence, Api testleri, Integration hariç | 1838, 214, 572 geçti |
| Frontend typecheck; değişen dosyalarda eslint | Temiz |
| Vitest, etkilenen 37 dosya | 1394 geçti |
| `manual.test.ts` (`--experimental-strip-types`) | 14 geçti |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_regression_inventory` | 6, 1, 4, 15 geçti |

Model değişmediği için `has-pending-model-changes` koşulmadı.

**DEFERRED (CI):** `RemainingScreensApiTests` içindeki 3 PostgreSQL testi ve diğer bütün PostgreSQL testleri. Gerçek kamera ve tarayıcı yolculuğu koşmadı.

## Entegrasyonda yapılacaklar

- OpenAPI, `api.d.ts` ve rota anlık görüntüsü dışa aktarılmalı (1 yeni GET).
- Başka dal da gösterge ekranı eklerse `CommandDashboardsTests` içindeki 51 sayısı ve gemisiz ekran listesi güncellenmeli.
- Yeni başlık anahtarları: `pairs.m_13a0000000000001` - `5`.
