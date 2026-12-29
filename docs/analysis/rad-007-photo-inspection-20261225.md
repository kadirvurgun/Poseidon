# RAD-007 — Fotoğraf destekli AI denetim: boşluk ve tasarım notu (25.12.2026)

Durum: **Yalnız tasarım; kod ve test yok.** Bu not kod değiştirmez; ilk dilimin sınırını çizer.
Kaynak: `docs/requirements/po-rad-20261210.md:15` (RAD-007, P2, Dalga C), PO metni
`docs/requirements/sources/po-20261210-rakip-urun-firsatlari.txt:51-54` ("Kamera destekli teknik kontrol, ekipman etiketi
okuma, sayaç değerlerinin kaydedilmesi ve fotoğraftan denetim bulgusu taslağı… Modüller: PMS, saha denetimi, ekipman
yönetimi"). Bağlayıcı AI sınırları: `po-rad-20261210.md:48` (AI-INT-002 yetki dışı veri yok, -003/004 kaynak bağlantısı +
senkron zamanı, -007 denetim izi, -008 kullanıcı onayı olmadan kayıt değişmez). Rakip kullanım rakamları doğrulanmamıştır
(kaynak satır 53); ürün iddiası olarak kullanılmaz.

## 1. Bugünkü fotoğraf/dosya yolu

- **Tek güvenli dosya hattı:** `backend/Poseidon.Api/SecureFileEndpoints.cs`. Akış: `POST …/files` (stage, JSON:
  ad/mime/uzunluk/SHA-256) → `PUT …/files/{id}/bytes` (yükleme) → `POST …/{id}/access` (kısa ömürlü yetenek) →
  `GET …/{id}/bytes`. Gruplar: gemi dosyaları (`:32,40-45`), doküman sürüm dosyaları (`:33-39`), mürettebat kişisel dosya
  sürümleri (`:25-31`), masraf makbuzları (`:47-53`).
- **Alım sırası** `SecureFileEndpoints.cs:121-129` (`ReceiveAsync`): karantina spool → uzunluk + SHA-256 eşleşmesi →
  `DocumentBinaryPolicy.ValidateAsync` (PNG/JPEG yapı ve `MaxPixels`) → `ClamdScanner` (gerçek clamd; yapılandırma
  "temiz" sayılmaz). Çağıranın "temiz" beyanı kabul edilmez.
- **Sınırlar:** `SecureFileRuntime.cs:34-36` — `MaxBytes` ≤ 5 242 880 (5 MB), `MaxPixels` > 0, `ScanSeconds` ≤ 300,
  `RetentionReference` ve `ScannerReference` zorunlu; tipler yalnız `image/png`, `image/jpeg`, `application/pdf`
  (`Poseidon.Domain/DocumentBinaryPolicy.cs:9`).
- **Depolama:** yerel adaptör (yalnız Development, ContentRoot/WebRoot dışında ayrı kök, `SecureFileEndpoints.cs:109-119`)
  veya S3 (`S3FileObjects.cs`, `IfNoneMatch="*"`, `ChecksumSHA256`, okumada sürüm/ETag/uzunluk kontrolü `:112-118`).
  `docs/security-baseline.md:65`: üretim depolama sağlayıcı, kimlik, tarayıcı ve saklama politikası seçilene kadar kapalı.
- **EXIF/GPS:** sunucu tarafında silme yok. İstemci `frontend/src/product/image-metadata.ts` (NP-07) JPEG'den EXIF/XMP/IPTC/
  COM ve EOI sonrası baytları, PNG'den metin/EXIF/zaman chunk'larını yeniden kodlamadan çıkarır; kamera bileşeni
  `frontend/src/product/CameraCapture.tsx` (kullanım: `SafetyEventEvidence.tsx`). Sunucu, temizlenmemiş JPEG'i de kabul eder.
- **Saklama:** dosya satırı `RetentionReference` ile damgalanır (`SecureFileEndpoints.cs:268,300`); fiilî silme/saklama
  süresi operatör politikasıdır, ürün karar vermez.
- **Alan kanıtı örneği:** `AssuranceEvidence` (`backend/Poseidon.Persistence/AssuranceStorage.cs:133-150`) — CLEAN dosya pini
  (FileId+FileRevision+Checksum), `MediaKind=PHOTO`, `Origin` ONLINE/OFFLINE, `Verification=UNVERIFIED`. RAD-007 için
  doğru desen budur: fotoğraf kanıttır, doğrulama değildir.

## 2. AI sağlayıcı yolu

- `backend/Poseidon.Api/CopilotProvider.cs`: `CopilotSettings` (`:11-49`; `Enabled`, `Provider`, varsayılan model
  `claude-sonnet-5-6` `:14`, katalog `Models`, `ApiKeyReference` = ortam değişkeni adı, `TimeoutSeconds`, `MaxOutputTokens`,
  kişi/şirket saatlik sınır, paralel sınır). `AnthropicCopilotProvider` (`:100`) resmi `Anthropic` SDK 13.17.0
  (`Directory.Packages.props:4`) ile `MessageCreateParams` gönderir; içerik yalnız `DocumentBlockParam{PlainTextSource}` +
  citations (`:126,209`). Araç (tool) yok → yanıt yazamaz/karar veremez. Başlıklar yalnız key/version/Accept
  (`CopilotHeaders` `:220-226`), `RedactLoggedHeaders` (`:258`).
- **Kiracı kapısı:** `TenantAiSettings` (`backend/Poseidon.Persistence/TenantAiSettingStorage.cs`; `TranslationEnabled`,
  `ChatEnabled`), yönetim `PUT /api/v1/ai-settings` (`AiTranslation.cs:119`, `config.approve`). Copilot ayrıca onaylı şirket
  kuralı ister (`CopilotEndpoints.cs:131-136`).
- **Sınır ve denetim:** `CopilotRateLimiter` (`CopilotProvider.cs:231-246`, paylaşımlı `SharedRateLimiter`);
  `RiskCommands.Audit` ile `Attempted` → `CopilotModel` (kapalı model kodu) → grup başına `CopilotSend` → `Success/Failed`
  (`CopilotEndpoints.cs:96-120,164-196`). Soru/yanıt saklanmaz/loglanmaz (`security-baseline.md:146`).
- **Görüntü girdisi bugün YOK.** `grep ImageBlock` API'de sonuç vermez. SDK 13.17.0 `ImageBlockParam` ve
  `Base64ImageSource` tiplerini içeriyor (DLL'de doğrulandı). Gerekenler:
  1. `ICopilotProvider`'a ayrı yöntem: `Task<VisionDraftReply> DraftFromPhoto(byte[] image, string mime, VisionTask task,
     string? model, CancellationToken ct)`; içerik `[ImageBlockParam{Base64ImageSource{MediaType=image/jpeg|png}}, TextBlock]`.
     Görsel, metinden önce verilir.
  2. Bayt kaynağı yalnız **sunucudaki CLEAN `StoredFile`** (yeniden SHA-256 kontrolüyle okunur, `SecureFileEndpoints.cs:352`
     deseni); istemciden ham görsel AI'ya gitmez. 5 MB dosya sınırı API'nin görsel başına sınırına uyar; uzun kenar
     ~1568 px üzeri gecikme/maliyet getirir → `MaxPixels` ile birlikte ayrı `Vision:MaxLongEdge` parametresi (yeniden
     boyutlandırma kanıtı değiştirir; yalnız AI'ya giden kopya küçültülür, kanıt dosyası aynen kalır — açık karar §8).
  3. Çıktı **yapılandırılmış JSON** (JSON şeması / tek zorunlu araç `record_draft` ile `tool_choice` zorlaması): alan başına
     `value | null`, `status: READ | UNREADABLE | NOT_PRESENT`, `confidence 0..1`, `bbox?`. Serbest metin kabul edilmez;
     şema dışı yanıt = `vision_output_invalid`, taslak oluşmaz.
  4. Yeni kiracı anahtarı `TenantAiSetting.VisionEnabled` (null = kapalı; çeviri/sohbetten bağımsız) ve ayrı sınırlayıcı
     politikalar `vision.person` / `vision.company` (görsel istekleri pahalı).
  5. Denetim: `VisionAttempted` → `CopilotModel` → `CopilotSend(group=PHOTO_<task>)` → `VisionDraftCreated|Failed`;
     görsel, okunan değer ve yanıt metni audit/log'a yazılmaz; yalnız dosya kimliği, görev kodu, kapalı sonuç kodu.

## 3. Taslağın hedef kayıtları

| Hedef | Aggregate / yazma yolu | Yetki |
|---|---|---|
| Sayaç / çalışma saati | `MeasurementPoint` + append-only `MeasurementReading`; `POST /api/v1/equipment-hierarchy/{vessel}/measurement-points/{point}/readings` → `PmsCommands.Run` (alındı/idempotent, audited SaveChanges) (`MeasurementPointEndpoints.cs:47-49,191-211`). Komutta zaten `SourceType` (MANUAL/DEVICE/IMPORT, `PmsMeasurementPolicy.cs:47`) ve `EvidenceFileId` var (`:26,198`). Sayaç geri gidişi ve RUNNING_HOURS yayılımı mevcut (`:207,220`). | `equipment.read`+`maintenance.read`+`maintenance.measurement.write`+gemi düzenleme (`:35-37`) |
| Durum/sayaç gözlemi (yapılandırılmış kaynak) | `MaintenanceObservation`, `Provenance="UserDeclaredUnverified"` (`MaintenanceObservations.cs:18`); `POST …/{vessel}/{asset}/observations` (`MaintenanceObservationEndpoints.cs:35-37,70-97`); kaynak kuralı sunucu ayarından. | `maintenance.observation.write` + `maintenance.write` (`:46-48`) |
| Arıza/bulgu taslağı | `Defect` + `DefectRevisions`; `DefectWriter.Apply` (işlem içinde, sürüm kontrolü, `Provenance="UserDeclaredUnverified"`) (`DefectWriter.cs:11-33`); `POST /api/v1/defects` (`DefectEndpoints.cs:34`). | `defect.read`+`equipment.read`+`defect.write`+gemi düzenleme (`:38-39`) |
| Saha denetimi bulgusu | `AssuranceFinding` (her zaman OPEN/UNVERIFIED, DB CHECK, `AssuranceStorage.cs:112-131`) yalnız içe aktarmadan doğar (`IndustryAssuranceEndpoints.cs:297`); fotoğraf `AssuranceEvidence` olarak bağlanır (`:85`). | `AssurancePolicy.EvidencePermission`+`file.read` (`:54`) |
| Ekipman etiketi | `Asset.Maker/Model/SerialNumber/Code` (`TechnicalStorage.cs:9-26`), MD-04 yaşam döngüsü (`EquipmentLifecycleEndpoints.cs:25`). | ekipman yazma yetkisi |

Sonuç: ilk dilim için en dar ve en güvenli hedef **MeasurementReading** (tek sayı + birim + kanıt dosyası alanı hazır).
Etiket okuma ilk dilimde yalnız **eşleştirme önerisi** üretir (hangi ekipman olabilir), `Asset` alanlarını yazmaz.

## 4. Offline / PWA

- Şifreli offline kayıt deposu küçük metin kayıtları içindir (`frontend/src/product/offline-application.ts:30`,
  `plaintextBytes: 4096`); 5 MB fotoğraf sığmaz. Günlük kayıt outbox'ı yalnız bellekte (`FieldOpsWorkspace.tsx:113`).
- AI çağrısı sunucu tarafındadır → bağlantı yokken **AI taslağı üretilemez**. Kabul edilebilir davranış: fotoğraf çekilir,
  EXIF temizlenir, kullanıcı değeri **elle** girer (bugünkü MANUAL yol); bağlantı gelince fotoğraf yüklenip istenirse
  AI'dan "ikinci göz" taslağı alınır. Offline AI sonucu gösterilmez, tahmin edilmez.
- Kalıcı offline fotoğraf kuyruğu (IndexedDB'de şifreli blob, cihaz kotası, kilit/oturum bağlama) ayrı paket; ilk dilim
  dışında. `AssuranceEvidence.Origin=OFFLINE` deseni ileride yeniden kullanılır.

## 5. Önerilen ilk dilim: RAD-007-S1 "Sayaç fotoğrafından okuma taslağı"

**Veri modeli** (migration: `RadPhotoReadingDrafts`, şema `pms`):
- `PhotoReadingDraft : ITenantEntity` — `TenantId, VesselId, Id, PointId, FileId, FileRevision, FileChecksum`,
  `Task` (`METER_READING`), `ProviderCode`, `ModelCode` (kapalı kod), `PromptVersion`, `State`
  (`PENDING|SUGGESTED|UNREADABLE|FAILED|CONFIRMED|REJECTED|EXPIRED`), `SuggestedValue?` (decimal metin), `SuggestedUnit?`,
  `ReadStatus` (`READ|UNREADABLE|NOT_PRESENT`), `Confidence?` (0..1, numeric(4,3)), `RequestedBy, RequestedAt`,
  `DecidedBy?, DecidedAt?, DecisionReason?`, `ReadingId?` (onayla oluşan `MeasurementReading`), `Version` (xmin
  concurrency), `Revision`. Kompozit FK `(TenantId,VesselId,PointId)` ve `(TenantId,VesselId,FileId)` RESTRICT.
- DB CHECK: `State='CONFIRMED'` ⇔ `ReadingId IS NOT NULL AND DecidedBy IS NOT NULL`; `ReadStatus<>'READ'` ⇒
  `SuggestedValue IS NULL`; `DecidedBy <> 'AI'` (yapay aktör yok — karar veren her zaman Identity kullanıcısı).
- `TenantAiSetting.VisionEnabled bool?` (aynı migration). `MeasurementReading.SourceType` için yeni değer
  `PHOTO_CONFIRMED` + `SourceReference = draft id` (değer kullanıcının onayladığı/düzelttiği sayıdır, AI'nın değil).

**API** (hepsi `DirectoryRead` + antiforgery + `PmsCommands.Run` alındı/idempotent anahtarı):
| Yöntem | Yol | Yetki | Audit op |
|---|---|---|---|
| POST | `/api/v1/equipment-hierarchy/{vessel}/measurement-points/{point}/photo-drafts` (gövde: `id, fileId, fileRevision`) | `maintenance.measurement.write` + `file.read` + `ai.vision.use` + gemi düzenleme + `VisionEnabled=true` + sağlayıcı hazır | `VisionAttempted`, `CopilotModel`, `CopilotSend`, `PhotoReadingDraftCreate` |
| GET | `…/photo-drafts?state=` ve `…/photo-drafts/{id}` | `maintenance.read`+`equipment.read` | `PhotoReadingDraftRead` |
| POST | `…/photo-drafts/{id}/confirm` (gövde: `expectedVersion, value, measuredAt, reason?`) | ilk satırla aynı (AI izni olmadan da onaylanabilir) | `PhotoReadingDraftConfirm` + mevcut `MeasurementReadingRecord` |
| POST | `…/photo-drafts/{id}/reject` (gövde: `expectedVersion, reason`) | `maintenance.measurement.write` | `PhotoReadingDraftReject` |

AI çağrısı veritabanı işleminin **dışında** yapılır (Copilot deseni): önce `PENDING` satırı + `Attempted` audit commit,
sonra sağlayıcı, sonra yetki/dosya/nokta yeniden okunur ve `SUGGESTED|UNREADABLE|FAILED` yazılır. Kapalı hata kodları:
`vision_disabled` 422, `vision_unavailable` 503, `file_not_clean` 409, `vision_output_invalid` 502, `request_limit` 429.

**İnsan onayı akışı (AI-INT-008):**
1. Kullanıcı nokta ekranında fotoğrafı çeker/seçer (`CameraCapture`, EXIF temiz) → normal güvenli dosya hattı.
2. "Fotoğraftan oku" → taslak; UI fotoğrafı, önerilen değeri, birimi, güveni ve "AI önerisi — doğrulanmadı" etiketini
   gösterir; asla yeşil/hazır değil. `UNREADABLE`/`NOT_PRESENT` boş alan ve uyarıyla gösterilir, değer önerilmez.
3. Değer alanı **önceden doldurulmaz-kilitli değil**: kullanıcı öneriyi kabul eder veya düzeltir; onay butonu adlı kullanıcı
   (write attribution, impersonation yok) gerektirir. Onay aynı işlemde `MeasurementReading` oluşturur; sayaç geri
   gidişi/aralık kuralları mevcut doğrulamadan geçer (AI sonucu bu kuralları atlayamaz).
4. Birim uyuşmazlığı (AI `bar`, nokta `kPa`) → onay engellenir; dönüştürme yapılmaz.
5. Güven eşiği yalnız UI vurgusudur (`Vision:LowConfidence` parametresi); hiçbir eşik otomatik onay vermez.
6. 7 gün içinde karar verilmeyen taslak `EXPIRED` (zamanlanmış iş değil, okumada türetilir).

**Gizlilik:** istemci EXIF temizliği zorunlu kalır; sunucuda S1 için JPEG APPn/COM kontrolü ve EXIF içeren dosyada
`vision_metadata_present` reddi (dosya kendisi kanıt olarak durur). Sistem istemi: "Yalnız sayaç göstergesini oku; insan
yüzü, ad, belge numarası okuma/yazma" ve şema yalnız sayısal alan taşır → kişi verisi yanıta giremez. Fotoğraf, değer ve
yanıt log/audit'e girmez; key yalnız ortam değişkeninden. Kişi/yüz tespiti ve bulanıklaştırma S1'de yok (açık karar §8);
bu nedenle S1 yalnız ekipman ölçüm noktası fotoğrafıyla sınırlı, mürettebat/HSE fotoğrafı AI'ya gönderilmez.
Saklama: taslak satırı dosyanın `RetentionReference`'ını izler; harici servis saklaması/DPA şirket kararıdır
(`security-baseline.md:147`).

**Kapsam:** tenant `db.TenantId == actor.TenantId`; gemi `a.CanEditVessel(vessel)` ve `a.Scope(db.Vessels)`; nokta ve dosya
aynı gemiye ait olmalı (kompozit FK + sorgu); başka gemiden dosya kimliği = 404.

## 6. Test listesi

- **Domain unit** (`tests/Poseidon.Domain.Tests`, `PhotoReadingDraftPolicyTests`): şema ayrıştırma — `READ` + geçerli sayı;
  `UNREADABLE` değerle gelirse red; güven aralık dışı red; şema dışı alan red; UNKNOWN/boş asla `0` veya `READ` olmaz;
  durum geçişleri (CONFIRMED/REJECTED sonrası değişmez, EXPIRED onaylanamaz); birim uyuşmazlığı engeli.
- **Persistence unit**: model CHECK'leri ve kompozit FK'ler snapshot'ta.
- **PG integration** (`tests/Poseidon.Api.Tests`, Docker; yerelde DEFERRED, CI'da): sahte `ICopilotProvider` (TEST_EXTRACT
  benzeri `TestVisionProvider`) ile — kiracı kapalıyken 422; sağlayıcı yokken 503; yetkisiz rol 403; başka kiracı/gemi
  dosyası 404; CLEAN olmayan dosya 409; onay → tek `MeasurementReading` (`SourceType=PHOTO_CONFIRMED`, düzeltilmiş değer);
  aynı anahtarla tekrar → replay, çift okuma yok; eski `expectedVersion` 409; sayaç geri gidişi onayda reddedilir;
  audit satırları var ve değer/yanıt metni içermez; sınırlayıcı 429; AI çağrısı sırasında yetki geri alınırsa taslak yazılmaz.
- **Vitest**: taslak kartı — "doğrulanmadı" etiketi, düşük güven vurgusu, UNREADABLE'da boş alan, offline'da düğme kapalı +
  açıklama, onay düğmesi değer boşken pasif, 17 dil anahtarları.
- **Seed**: yalnız `VisionEnabled=null` (kapalı); sahte taslak, onaylı okuma veya AI çıktısı seed edilmez (`docs/seed-data.md`).

## 7. Kapsam dışı (S1)

Etiket/plaka okuma ile `Asset` alanlarının yazılması (S2: yalnız eşleştirme önerisi, onayla `Asset` revizyonu); fotoğraftan
`Defect` taslağı (S3, `DefectWriter` + serbest metin alanları, kaynak alıntısı zorunlu); `AssuranceFinding` üretimi (bulgu
yalnız içe aktarmadan doğar — değişmez); offline fotoğraf kuyruğu; video; çoklu görsel; cihaz üstü (on-device) model;
yüz bulanıklaştırma; otomatik onay; draft survey / su çekimi ölçümü (rakip DRFT MRKS benzeri — emniyet hesabı, uzman kapısı).

## 8. Açık insan/uzman kararları

1. Harici AI servisine gemi fotoğrafı gönderme için DPA, aktarım değerlendirmesi ve saklama (KVKK/GDPR) — şirket kararı.
2. Hangi ölçüm türlerinin fotoğraftan okunabileceği (RUNNING_HOURS/PRESSURE uygun; emniyet-kritik sınır değerleri,
   örn. yangın pompası basıncı, ikinci kişi onayı ister mi?) — teknik müdür/klas uzmanı.
3. Düşük güven eşiği ve taslak süre sınırı — müşteri parametresi (varsayım: 0,80 ve 7 gün).
4. AI'ya küçültülmüş kopya gönderilmesi kabul mü (kanıt dosyası değişmeden) — kanıt/denetim sorumlusu.
5. Yüz/kişi içeren fotoğraflar için tespit-ve-red mi, bulanıklaştırma mı — gizlilik sorumlusu.
6. Okuma onayında iki kişi kuralı (dört göz) gereken kiracılar — müşteri kuralı olarak ayarlanabilir olmalı.

## 9. RAD-007-S2 "Fotoğraftan arıza taslağı" (29.12.2026, uygulandı)

§7'deki sıra değiştirildi. Önce PO metnindeki "fotoğraftan denetim bulgusu taslağı" (L51-54) yapıldı. Etiket okuma S3'e kaldı.
- **Model:** `technical.PhotoDefectDrafts` (`PhotoDefectDraft`, migration `Rad007PhotoDefectDrafts`). Durumlar: PENDING, SUGGESTED, NOTHING_FOUND, UNREADABLE, FAILED, CONFIRMED ve REJECTED; EXPIRED okuma anında türetilir. YZ cevabı: `OBSERVED` + kapalı tür (CORROSION, LEAK, CRACK, DEFORMATION, WEAR, MISSING_PART, LOOSE_FASTENER, DAMAGED_INSULATION, CONTAMINATION, OTHER) + en çok 600 karakter metin, ya da `NOTHING_VISIBLE` / `UNREADABLE` (bu ikisinde tür ve metin yok). DB CHECK'leri bu kuralları zorlar. Dosya FK'si `AK_StoredFiles_Evidence`'a bağlıdır: kiracı, gemi, dosya, revizyon ve checksum.
- **API:** `/api/v1/defect-photo-drafts/{vessel}` — liste/tek kayıt, oluştur, `read`, `confirm`, `reject`. Taşıma S1 ile aynıdır: alındı + idempotent anahtar, YZ çağrısı işlem dışında, çağrıdan sonra yetki, şirket anahtarı ve dosya pini yeniden okunur. Yetki: istek için `defect.write` + `file.read` + `ai.copilot.read`; karar için `defect.write`. İkisi de yalnız insan yapabilir, impersonation olmaz.
- **İnsan onayı:** Kişi metni kendisi yazar (`photo_notes_required`). Onay `DefectWriter.Apply` ile tek bir `Defect` beyanı oluşturur. Bu beyanda yalnız `notes` ve isteğe bağlı `record_datetime` Known olur. Kritiklik, sonuç, emniyet önlemi, kısıt, geçici önlem, aksiyon ve aşama **Missing** kalır. YZ bunları önermez; şema bu alanları taşımaz, şema dışı cevap FAILED olur. NOTHING_VISIBLE "arıza yok" anlamına gelmez; arayüz bunu açıkça yazar.
- **Kota/ayar:** S1'in `PhotoReading` ayarları ve `vision.person` / `vision.company` sınırları ortak kullanılır.
- **S1 QA düzeltmeleri (aynı paket):** Görüntü göremeyen servis (TEST_EXTRACT) artık "yapılandırılmamış" sayılır (503); eskiden UNREADABLE cevap gibi kaydediliyordu. Dosya FK'si gemi ve revizyon pinlidir. Persistence guard geçiş sırasını zorlar: PENDING → cevap → karar. Kod adı `photo_draft_pending` oldu.
- **Açık:** Taslağa ekipman (asset) pini eklenmedi; kişi ekipmanı arıza ekranında bağlar. Eşzamanlı iki `/read` isteği servisi iki kez çağırabilir; yalnız biri yazar (QA #6, S1 ile ortak, kabul edilen yarış). `MeasuredAt` alt sınırı yok (QA #12).

## 10. RAD-007-S3 "Etiket/plaka okuma → ekipman eşleştirme önerisi" (29.12.2026, uygulandı)

- **Model:** `technical.PhotoNameplateDrafts` (`PhotoNameplateDraft`, migration `Rad007PhotoNameplateDrafts`). Durumlar: PENDING, SUGGESTED, UNREADABLE, NOT_FOUND, FAILED, CONFIRMED, REJECTED; EXPIRED okumada türetilir. YZ cevabı: `READ` + üretici/model/seri no (her biri en çok 80 karakter, yalnız harf, rakam, boşluk ve `- / . _ # ( ) + , :`), ya da `UNREADABLE` / `NOT_PRESENT` (değer yok). DB CHECK'leri bunu zorlar. Dosya FK'si S1/S2 gibi pinlidir; ekipman FK'si `(TenantId, VesselId, AssetId)` ile aynı gemiye bağlıdır.
- **Eşleştirme önerisi:** Sunucu yalnız aynı geminin ekipmanlarını listeler: seri no eşit (en güçlü), üretici+model eşit, yalnız model eşit. Karşılaştırma büyük harf, Türkçe İ/ı katlaması ve boşluk/`-._/` yok sayılarak yapılır. Yalnız üretici eşleşmesi öneri sayılmaz. En çok 10 aday; pasif ekipman durumu ile görünür. Aday asla önceden seçilmez.
- **İnsan onayı:** Kişi ekipmanı kendisi seçer (gördüğü sürümle) ve isterse değerleri kendisi yazar. Sunucu YZ cevabından hiçbir değer kopyalamaz. Yalnız kişinin yazdığı ve kayıtlıdan farklı alanlar yazılır; bu, aynı işlemde tek bir sıradan ekipman revizyonudur (`AssetRevisions`). Hangi alanların yazıldığı `AppliedFields`'ta kapalı kodla tutulur (`MAKER,MODEL,SERIAL` alt kümesi; boş = yalnız bağlandı). Değer yazmadan bağlama serbesttir.
- **API:** `/api/v1/equipment-photo-drafts/{vessel}` — liste/tek kayıt, oluştur, `read`, `confirm`, `reject`. Taşıma S1/S2 ile aynıdır. Yetki: istek için `equipment.write` + `file.read` + `ai.copilot.read`; karar için `equipment.write`; ikisi de yalnız insan, impersonation yok.
- **Varsayımlar:** Pasif ekipmana bağlama engellenmedi (ekipman kaydı da pasifken düzenlenebiliyor); aday listesinde durum görünür. Değer silme (alanı boşaltma) bu akışta yok; ekipman ekranından yapılır.
