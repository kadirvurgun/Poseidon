# RAD-008 — Uzaktan yönetilen / yarı otonom gemi operasyonu: tasarım notu (30.12.2026)

Durum: **TASARIM (ADAY)**. Kaynak: `docs/requirements/po-rad-20261210.md:16` (RAD-008, P2, Dalga C). PO metni `docs/requirements/sources/po-20261210-rakip-urun-firsatlari.txt` L55–L58: "Gelecekte uzaktan yönetilen ve yarı otonom gemiler için operasyon kayıtları, alarm entegrasyonu ve insan müdahalesi gerektiren durumların yönetimi." Modüller: filo, operasyon, alarm ve risk yönetimi.
Kaynak haber (L56) bağımsız doğrulanmadı. Bu madde canonical 121 iş / 970 SP sayımına girmez.

## 1. Mevzuat çerçevesi (bilgi amaçlı, kural değil)
- IMO MSC 111 (13–22 Mayıs 2026), MSC.595(111) kararıyla **zorunlu olmayan** MASS Code'u kabul etti. Code, uzaktan operasyon merkezini (ROC) de kapsıyor. Zorunlu sürümün 2030'da kabul edilmesi, 1 Ocak 2032'de yürürlüğe girmesi hedefleniyor. ROC sertifikası, işletme modları ve ROC kimliği konularındaki işler MSC 112'ye kaldı.
  Kaynaklar: imo.org MSC 111 özeti ve basın duyurusu, DNV ve ABS özetleri.
- Bu bilgiler sınıf kuruluşu özetlerinden alındı. ROC hükümleri karar metniyle karşılaştırılmadı.
- RAD-015 kuralı geçerlidir: Code "Yürürlükte (zorunlu)" durumda değildir. Bu yüzden zorunlu kontrol **üretmez**. Ürün en fazla gönüllü kontrol listesi sunabilir; bu liste de uzman onayı ister.

## 2. Kapsam ilkesi
POSEIDON gemiyi **yönetmez, uzaktan kumanda etmez, otonom karar vermez**. Ürün üç şey yapar:
1. **Kaydeder:** gemi/ROC operasyon olaylarını (mod değişimi, kontrol devri, bağlantı kaybı ve geri gelişi) değişmez bir olay günlüğüne yazar.
2. **Alır:** dış sistemden (ROC yazılımı, alarm yönetim sistemi) gelen alarmları mevcut entegrasyon altyapısıyla alır. Altyapı: UXF-05 entegrasyon profilleri, `IntegrationRunEngine`, idempotent alındı.
3. **Kuyruğa koyar:** insan müdahalesi gerektiren durumları, sahibi ve süresi belli bir müdahale kuyruğuna koyar. Kuyruktaki işi yalnız yetkili bir **kişi** üstlenir ve kapatır. Bildirim/yükseltme UXF-10 kurallarıyla yapılır.

Hiçbir alarm veya otomasyon bir müdahaleyi kendiliğinden kapatmaz. "Bilinmiyor" durumu REVIEW_REQUIRED olur; asla "normal" sayılmaz (POL-DEFAULT-01).

## 3. Model taslağı (RAD-008-S1)
- `RemoteOperationProfile` (gemi başına, revizyonlu, dört göz onaylı): gemi otonomi/uzaktan işletme sınıfı (MASS Code terimleri **müşteri ayarı**; varsayılan "tanımlanmadı" = özellik kapalı); bağlı ROC tanımı (ad, kimlik, iletişim — serbest metin, doğrulanmamış).
- `RemoteOperationEvent` (append-only): tür kapalı küme — `MODE_CHANGE`, `CONTROL_HANDOVER`, `LINK_LOST`, `LINK_RESTORED`, `ALARM_RAISED`, `ALARM_CLEARED_BY_SOURCE`, `OPERATOR_NOTE`. Her olay için kaynak (`INTEGRATION` / `PERSON`), kaynak zamanı ve alınış zamanı ayrı tutulur. Dış kimlik + kaynak ile tekilleştirilir (idempotent). Olay düzeltilmez; düzeltme yeni bir olaydır.
- `InterventionRequest`: `OPEN → CLAIMED → RESOLVED | HANDED_OVER`.
  - Açılış: kurala uyan bir olay (müşteri kuralı, örn. `LINK_LOST` > N dk ya da belirli bir alarm sınıfı) veya bir kişi.
  - `RESOLVED` için kişi, gerekçe ve yapılan iş kaydı zorunludur. Kaynak sistemin "alarm temizlendi" olayı yalnız not düşer, kaydı kapatmaz.
  - Süre aşımında UXF-10 yükseltmesi devreye girer.
  - Eşzamanlılık xmin ile korunur; üstlenme yarışında 409 döner.
- Yetki: `remoteops.read`, `remoteops.write` (olay notu, müdahale üstlenme/çözme), `remoteops.configure` (profil, dört göz). Gemi kapsamı sunucuda zorunlu. AI/impersonation karar veremez.

## 4. Kapsam dışı (S1)
Gerçek zamanlı telemetri akışı ve canlı harita; komut gönderme (gemiye/ROC'a yazma); çarpışma kaçınma ya da seyir kararı; ROC sertifikası üretme; MASS Code kontrol listesinin "uygun" sonucu vermesi; AI ile alarm önceliklendirme (ileride RAD-009/011 kapısıyla).

## 5. Açık insan/uzman kararları
1. Hangi otonomi derecesi/işletme modu terimleri kullanılacak (MASS Code nihai terimleri MSC 112 sonrası) — klas/hukuk uzmanı.
2. Müdahale açma kuralları ve süreleri — şirket emniyet yöneticisi (DPA); müşteri ayarı olarak açılır.
3. Alarm kaynağı protokolü (ör. IEC 61162-450 / NMEA ağ geçidi ya da ROC yazılımı API'si) — pilot müşteriyle belirlenir. S1 yalnız JSON entegrasyon profili alır.
4. Olay günlüğünün saklama süresi ve VDR/kaza soruşturmasıyla bağı (VDR modülü ile ilişki) — kanıt sorumlusu.

## 6. Kabul vakaları (S1, aday)
- Profil tanımlı değilse uç noktalar 422 `remote_operations_not_configured` döner; menü "yapılandırılmadı" gösterir, yeşil göstermez.
- Aynı dış olay iki kez gelirse tek kayıt oluşur. Başka kiracı/gemiye ait olay 404 olur.
- `LINK_LOST` kuralı bir müdahale açar. Kaynak "LINK_RESTORED" gönderdiğinde müdahale açık kalır, yalnız not eklenir.
- Müdahaleyi yalnız `remoteops.write` yetkili bir insan üstlenir ve çözer. Gerekçe boşsa 400 döner. AI principal 403 alır.
- Eşzamanlı üstlenmede biri kazanır, diğeri 409 alır.
- Audit kapalı kodlar içerir; operatör notu metni loglanmaz.
- Sentetik seed yalnız `RemoteOperationProfile` yok (kapalı) durumunu içerir; sahte olay veya müdahale seed edilmez.
