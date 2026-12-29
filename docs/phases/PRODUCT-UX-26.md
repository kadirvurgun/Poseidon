# PRODUCT-UX-26: RAD-007-S2 fotoğraftan arıza taslağı + RAD-007-S1 QA düzeltmeleri

Durum: **YAZILDI; yerel hedefli testler geçti; S2 bağımsız QA yapıldı (29.12), blocker yok, 2 major düzeltildi. PG integration testleri yerelde DEFERRED (Docker yok); CI 52439709074 (7474a76e) 7/7 yeşil, PG testleri CI'da geçti.** Kabul için bundle PR + main CI gerekir. Bu iş henüz kabul edilmiş değildir.
Dal: `feature/product-ux-20261211`. Kaynak: `docs/requirements/po-rad-20261210.md:15` (RAD-007), PO metni L51-54. Tasarım: `docs/analysis/rad-007-photo-inspection-20261225.md` §9.

## Teslim edilen davranış
- **Backend (acc42a0e + bu commit):**
  - `PhotoDefectDraft` (migration `Rad007PhotoDefectDrafts`). Temiz bir gemi fotoğrafı gemi, revizyon ve SHA-256 ile pinlenerek PENDING bir arıza taslağına bağlanır.
  - Taslağı yapay zekâ tarif eder. Cevap katı JSON'dur: OBSERVED ise kapalı bir tür ve kısa bir metin içerir; diğer durumlar NOTHING_VISIBLE ve UNREADABLE'dır.
  - Onayı yalnız adı belli bir kişi verir. Metni de o kişi yazar. Onay `DefectWriter` ile tek bir `Defect` beyanı oluşturur: UserDeclaredUnverified / REVIEW_REQUIRED. Kritiklik ve diğer bütün değerlendirme alanları Missing kalır.
  - YZ kritiklik, sebep veya aksiyon önermez. Cevap şeması bu alanları taşımaz; şemaya uymayan cevap FAILED olur.
  - NOTHING_VISIBLE "arıza yok" demek değildir.
  - Kişi reddederse gerekçe yazması gerekir.
  - S1'in anahtarı (`ai.vision.enabled`, varsayılan kapalı) ve kotası bu iş için de geçerlidir.
- **S1 QA düzeltmeleri (bağımsız QA 29.12; blocker çıkmadı):**
  - #1: Görüntü göremeyen servis 503 döner (`SeesImages`). Eskiden UNREADABLE cevap gibi kaydediliyordu.
  - #2: YZ çağrısından sonra şirket anahtarı, nokta tanımı ve dosya pini yeniden okunur.
  - #3: Dosya FK'si gemi ve revizyonla pinlidir (`AK_StoredFiles_Evidence`).
  - #5: Onay ve ret düğmeleri çevrimdışıyken kapalıdır.
  - #7: Guard, PENDING → cevap → karar sırasını zorlar.
  - #8: `photo_draft_pending`.
  - #9: `PHOTO_CONFIRMED` etiketi eklendi.
  - #10: Provenance çözümlemesi düzeltildi.
  - #11: Yalnız gerçekten gönderilen fotoğraf kotadan düşer.
  - #13: Değer artık önceden doldurulmaz; değer "Öneriyi kullan" düğmesiyle alınır.
- **Web:**
  - `PhotoDefectPanel` + `photo-defect-api` (kapalı çözümleme).
  - Arıza ekranına "Fotoğraftan arıza taslağı" bölümü eklendi.
  - "YZ önerisi — doğrulanmadı" rozeti gösterilir. Metin önceden doldurulmaz; öneri "Öneriyi metne ekle" düğmesiyle eklenir.
  - Onaydan sonra kayda giden bağlantı `?id=` ile URL'de gösterilir.
  - 17 dil.

## Gerçek doğrulama (29.12.2026, yerel)
| Kontrol | Sonuç |
|---|---|
| Solution build (Release) | 0 uyarı / 0 hata |
| `has-pending-model-changes` | değişiklik yok |
| Domain `PhotoDefectPolicyTests` + `PhotoReadingPolicyTests` | 75/75 |
| Persistence unit | 389/389 |
| API unit (Integration dışı) | 966/966 (ilk koşuda `RecordCancellationReaderGuardTests` kırmızıydı; kimlik kontrolü bilinçli bir okuma olarak kaydedildi) |
| Script: endpoint_profiles, pre_pilot_security_gate, regression_inventory, s1_audit_contract | 38/38 OK |
| vitest PhotoDefectPanel, PhotoReadingPanel, DefectWorkspace | 25/25 |
| vitest i18n + PmsPanels (alt-ajan) | 79/79 |
| `tsc -b` | exit 0 |
| eslint (değişen dosyalar) | temiz |
| i18n_untranslated | 6/6 OK |
| `PhotoDefectApiTests` / `PhotoReadingApiTests` (gerçek PG) | yerelde DEFERRED; **CI 52439709074'te geçti** (önce 52411408572 ve 52425722891 kırmızıydı: S1 kapsam sayıları, test izin kurgusu, tek atımlık tarayıcı — hepsi test kurgusu, ürün kodu değil) |

Not: alt-ajan Node v22.15.0 ile koştu (`C:\Program Files\nodejs`). Pinli Node 26 bu makinede yok.

## S2 bağımsız QA (29.12) ve düzeltmeler
- Major #1 düzeltildi: gözlem zamanı artık yükleme zamanıyla önceden doldurulmuyor. Alan boş başlıyor ve isteğe bağlı. Boş bırakılırsa beyanda `record_datetime` Missing kalıyor. Bunu bir vitest vakası doğruluyor.
- Major #2 düzeltildi: `PhotoDraftStorageGuardTests` eklendi (Persistence unit, Docker'sız, 4/4 geçti). Testler iki taslak türünde guard geçiş kurallarını sınıyor.
- Minor #5 düzeltildi: onayda fotoğraf pini yeniden kontrol ediliyor. Minor #6 düzeltildi: gerekçe kırpıldıktan sonra doğrulanıyor.
- Açık kalan minor'lar:
  - #3: Onay yolunda yetki, commit öncesinde değil commit sonrasında yeniden okunuyor. Diğer PMS komutlarında da durum aynı.
  - #4: Arıza kaydından taslağa geri bağ yok.
  - #7: Karar vermek `file.read` istemiyor; metni kişi yazdığı için bu kabul edildi.
- QA sonrası yeniden koşulan kontroller: vitest PhotoDefectPanel 7/7, eslint temiz, `tsc -b` exit 0, solution build 0/0.

## Açık
- S2 bağımsız QA, PG testleri ve CI.
- Kalan QA bulguları:
  - #4 test boşlukları: 429, EXPIRED ve metadata uçtan uca testleri yok.
  - #6 eşzamanlı iki `/read` servisi iki kez çağırabilir; yalnız biri yazar. Kabul edilen yarış olarak duruyor.
  - #12 `MeasuredAt` için alt sınır yok.
- Taslağa ekipman pini yok; ekipman arıza ekranında bağlanır.
- RAD-007-S3 (etiket okuma → ekipman eşleştirme önerisi) ve RAD-008 bekliyor.
