# SCREENS-REMAINING-B — Öneri, emniyet durumu, kural denemesi, takdir ve sınır ekranları

**Durum:** AUTHORED_UNVERIFIED. Yerel Docker'sız kontroller aşağıda; PostgreSQL testleri DEFERRED. Kabul edilmedi.
Dal `feature/screens-remaining-b`, taban `68f47a40`.
Gereksinim: 13.02 ekran kataloğu paragrafları (aşağıda) ve sahibi olan analiz belgeleri.

## Sonuç

`regression_inventory.py`: 196 ekranın 191'i rotalı, 5'i eksik (`workflow-engine` ve dört yük ekranı; bu paketin konusu değil). Rota, ekranın tam olduğu anlamına gelmez.
Karar türleri: **a)** var olan sayfaya giriş, **b)** var olan veriyle sayfa, **c)** insanların yazdığı yeni kayıt, **d)** kapalı kalan bölüm ekranda açıklanır.

| Ekran | 13.02 | Karar | Yapılan |
|---|---|---|---|
| `recommendation-inbox` | p1023; 17.01 §34 | c + d | Doğrulanmış servis raporundaki veya bir kişinin yazdığı önerinin takibi: sorumlu, öncelik, termin, erteleme, sonuç. Yapay zekâ kaynağı kapalı |
| `safety-digital-twin` | p771; 64.01 §5, §25 | b + d | Bir gemi veya römorkörün 15 listelik kayıtlı durumu. Dört eksik kaynak adıyla yazılı. Simülasyon ve tahmin yok |
| `future-regulation-sandbox` | p285; 60.03 | b | Kayıtlı kuralların bir gemide bugün ve ileri bir tarihte verdiği sonuç yan yana. Değerlendirme saklanmaz |
| `regulatory-ai-governance` | p291; 60.03 | b + d | İnsan incelemeleri ve makine yardımının sınırları. Onaylı kullanım alanı ve model yok |
| `recognition-review` | p189; 57.01 | c + d | Takdir programı ve öneri; bağımsız karar. Puan, para, sıralama yok |
| `safety-culture-pulse` | p195; 61.01 §43-44 | d | Üç ölçümün adı ve neden bilinmediği. Sayı ve anket yok |
| `customer-value` | p333; 63.05 | b + d | Pilot kayıtları. Başlangıç değeri, yöntem, paket ve fiyat yapılandırılmadı |
| `commercial-packages` | p417 | a | `/app/customer-value`. Onaylı paket veya fiyat olmadığı için ayrı sayfa boş kalırdı |
| `seven-minute-demo` | p423 | a | Var olan sentetik gemi yolculuğu `/app/ship-demo` |
| `poseidon-copilot` | p1011; 17.01 §32-33 | b + d | Okuyucunun açabildiği geçerli belgeler ve sınırlar. Soru alanı kapalı; hiçbir şey gönderilmez |

## Kurallar

- **Öneri metni kaynağındadır.** Servis raporu metni kopyalanmaz; kimlik ve sürüm sabitlenir. Rapor değişirse metin gösterilmez ve takip yalnız iptal edilebilir. Rapor okuma yetkisi olmayan kişi için satır yoktur.
- Öneriyi veya raporun herhangi bir sürümünü yazan ya da gönderen kişi takibin sorumlusu olamaz. Adımları yalnız sorumlu atar. Kural komutta, ekranda ve veritabanı CHECK'indedir.
- **Takdir önerisi gizlidir.** Yazan ve değerlendiren görür; önerilen kişi yalnız onaydan sonra ve yalnız onay satırını görür. Hiçbir yanıtta öneri sayısı yoktur. Değerlendirme ve program yetkileri bütün kiracı kapsamı ister.
- Yazan, gönderen ve önerilen kişi karar veremez; iade sonrasında da. Veritabanı da reddeder. Değerlendiren her ölçütü yanıtlar ve çıkar çatışması olmadığını işaretler.
- Takdir kayıtlarında emniyet olayı bağlantısı, puan veya para sütunu yoktur.
- **Kural denemesi** var olan `applicability/simulate` ucunu iki kez çağırır. Bugünkü kuralları ve gemi bilgilerini kullanır; gelecekteki mevzuatı tahmin etmez.

## Uç, yetki, şema

| Uç | Profil | Yetki |
|---|---|---|
| `GET /api/v1/recommendation-inbox?vesselId=&offset=` | NATIVE-READ-1 | `recommendation.read` |
| `GET /api/v1/recommendation-reviews/{id}?vesselId=` | NATIVE-READ-1 | `recommendation.read` |
| `POST /api/v1/recommendation-reviews`, `.../{id}/plan`, `.../{id}/step` (`?vesselId=`) | NATIVE-COMMAND-1 | `recommendation.write` |
| `GET /api/v1/recognition` | NATIVE-READ-1 | dört `reward.*` yetkisinden biri |
| `PUT /api/v1/recognition/programs/{id}`, `POST .../submit`, `.../close` | NATIVE-COMMAND-1 | `reward.program.manage` |
| `POST /api/v1/recognition/programs/{id}/decision` | NATIVE-COMMAND-1 | `reward.program.publish` |
| `PUT /api/v1/recognition/nominations/{id}`, `POST .../submit`, `.../withdraw` | NATIVE-COMMAND-1 | `reward.nomination.create` |
| `POST /api/v1/recognition/nominations/{id}/decision` | NATIVE-COMMAND-1 | `reward.review.decide` |

- Servis raporundan gelen satırlar ayrıca servis raporu okuma yetkisi ister.
- `GET /api/v1/command-dashboards/{screen}` beş yeni ekran ve dokuz yapılandırılmamış liste tanır; yanıt şekli değişmedi.
- `POST /api/v1/applicability/simulate` artık en çok 10 yıl ileri tarih kabul eder. `evaluate` değişmedi; yalnız sunucu saatini kullanır.
- Migration: `20261204120026_RecommendationsAndRecognition` (5 tablo; `recommendation` ve `recognition` şemaları).
- S1 sözleşmesi: 408 rota, 397 kritik rota, 422 kritik işlem kimliği, 11 kritik olmayan.
- Altı yeni yetki hiçbir role kendiliğinden verilmez.

## Kaynaktan sapmalar ve yapılmayanlar

1. 17.01 önerinin yapay zekâ çıktısı olmasını bekler. Onaylı model yok; kaynak servis raporu ve kişidir. `recommendation_type`, `why` ve `dueTimezone` alanları yok. Termin, sunucunun UTC gününe göre değerlendirilir.
2. `TRANSFERRED_TO_DRAFT` sonucu yok: hedef taslağın makbuzu üretilmediği için aktarım iddiası yanlış olurdu. İş kendi sayfasında açılır.
3. `safety-digital-twin` kaydının doğrulayan, not ve durum alanları ayrı form olmadı; sahibi olan kayıtlarda durur. Kıyı desteği, koordinasyon kaydı, DPA teslim alma ve anlık konum yok.
4. `recognition-review`: puan, bütçe, ödül, itiraz, kanıt doğrulama aşaması, ekip ve gemi alanı yok. Belge yalnız adıyla yazılır; ekran "denetlenmedi" der. `ai_impact` ve `suggested_points` her zaman "Yok".
5. `safety-culture-pulse`: ölçüm tanımları onaylanmadı. Küçük grup sınırı uygulanacak bir sonuç üretilmediği için hesap kodu da yazılmadı.
6. `seven-minute-demo`: ayrı, süreli ve yalıtılmış demo oturumu yapılmadı.
7. Copilot isteği, yanıtı, alıntısı ve insan işlemi için depo açılmadı.
8. TR ve EN dışındaki diller makine taslağıdır. Kılavuzlar `reviewed: false`, ekran görüntüsü yok.

## Doğrulama (yerel, 04.12.2026, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build (`Poseidon.slnx`) | 0 hata, 0 uyarı |
| `dotnet ef migrations has-pending-model-changes` | Değişiklik yok |
| Domain, Persistence, Api testleri, Integration hariç | 1982, 233, 622 geçti |
| Frontend typecheck; değişen dosyalarda eslint | Temiz |
| Vitest, bütün dosyalar | Tam koşu: 3556 testin 3544'ü geçti, 12'si kaldı. 3'ü bu paketin test verisi ve beklentisiydi; düzeltildi ve üç dosya yeniden koştu (46 geçti). Kalan 9, yerel Node 22 kaynaklı `offline-shell-build` hatasıdır. Tam koşu yinelenmedi |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_critical_write_coverage`, `test_i18n_untranslated`, `test_regression_inventory` | 6, 1, 31, 4, 15 geçti |
| `secret_scan.py --mode repository` | 172 bulgu (çıkış 1); hiçbiri bu paketin dosyasında değil |

**DEFERRED (CI):** `FollowUpApiTests` içindeki 8 PostgreSQL testi ve diğer bütün PostgreSQL testleri. Bu testler 11 yeni yazmanın her birinden 2xx bekler. Migration gerçek veritabanında çalıştırılmadı. Tarayıcı yolculuğu koşmadı.

## Entegrasyonda yapılacaklar

- OpenAPI, `api.d.ts` ve rota anlık görüntüsü dışa aktarılmalı (14 yeni işlem).
- Başka dal da yazma ekler veya gösterge ekranı eklerse S1 sayıları ve `CommandDashboardsTests` içindeki 60 sayısı birlikte güncellenmeli.
- Migration anlık görüntüsü başka bir migration ile çakışırsa yeniden üretilmeli.
- UAT rollerine altı yeni yetki ayrıca eklenmeli. Takdir için üç ayrı kişi, program için de yazan ve yayımlayan ayrı olmalı.
- Yeni başlık anahtarları: `pairs.m_13b0000000000001` - `8`; metin grubu `FollowUp_tsx_copy`.
