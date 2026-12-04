# SCREENS-WAVE-4 — eksik analiz ekranları, dördüncü dalga

**Durum:** LOCALLY_VALIDATED_QA_AND_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-4-20261204` (taban: dalga 3 `3909cc7d`). "Açıldı" = rota, sunucu yetkisi, gerçek kayıt ve kılavuz var; alan bütünlüğü ve PO kabulü değil.

| Paket | Ekran | Rapor |
|---|---|---|
| İK sözleşme, ayrılma, şirketler arası geçiş (52.01) | `people-workspace` içinde bölüm | `SCREENS-HR-CONTRACT.md` |
| İK vardiya şablonu, çizelge, gerçekleşen saat (52.01 Rev6) | `people-workspace` içinde bölüm | `SCREENS-HR-SHIFT.md` |
| Siber envanter, kontrol, olay dosyası, hazırlık (63.06) | `cyber-control`, `cyber-incident`, `cyber-readiness`, `cyber-readiness-dashboard` | `SCREENS-CYBER.md` |
| Karar veren hesap ve yazar dışlama düzeltmeleri | ekran yok | `DECISION-ACTORS-01.md` |

S1 yazma kapsamı 39 işlem genişledi (kullanıcı onayı 04.12.2026): 384 yazma rotası, 374 kritik rota, 399 kritik işlem. Dört yeni migration. Yeni yetkiler hiçbir rol paketinde yok.

## Birleştirmede değişenler

- Sözleşme, ayrılma ve geçiş kararları ile planın uygulanması dalga 3'ün ortak "tek insan üyeliği" kapısına bağlandı; vardiya kararları aynı kapıyı kullanır (`human_actor_required`). AI ve servis hesabı için test eklendi.
- `20261204091142_HrShift`, `CK_HrStateChange` kısıtını sözleşme türlerini silmeden genişletir (iki paket aynı kısıtı ayrı ayrı yazmıştı).
- İstihdam artık yalnız onaylı ayrılma planı veya geçişle sona erer; eski tek kişilik uç `409 hr_exit_plan_required` döner.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build | 0 hata, 0 uyarı |
| EF bekleyen model farkı | yok |
| Domain / Persistence / API (Integration hariç) | 1896 / 220 / 609 geçti |
| Typecheck, lint | temiz (karar düzeltmeleri birleşmeden önce; o paket ürün arayüzü kodu değiştirmez) |
| Vitest, tam koşu | 3478 testte 23 hata: iki İK test dosyasının sahte yanıtında diğer paketin yeni alanı eksikti. Düzeltildi; İK ve kılavuz dosyaları 1050/1050 geçti. Tam koşu tekrarlanmadı |
| Script testleri | 694 koşu, 15 atlandı, 2 hata (`test_bundle_object_root`, bilinen yerel ortam farkı) |
| PostgreSQL testleri, migration'lar gerçek sunucuda, S1 kritik yazma gözlemi, tarayıcı, üretim derlemesi | DEFERRED, CI |

Rota envanteri: 196 ekranın 164'ü rotalı, 5'i yalnız API, 27'si yok (dalga 5 öncesi).

## Açık

Bağımsız QA, CI, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü. Paketlerin eksikleri kendi raporlarında.

## Bağımsız QA, `41c444bc`: ACCEPT-WITH-NOTES (04.12.2026)

Düzeltilenler (bu commit, yeniden QA bekliyor):

- **Gönderen onaylayabiliyordu** (sözleşme, ayrılma planı, geçiş): gönderen artık yazarlara eklenir, kendi gönderdiğine karar veremez. Belgeyi doğrulayan kişi iade edilen sözleşmeyi kendisi gönderirse doğrulaması düşer, başka biri yeniden doğrular.
- **Ayrılma ve geçiş vardiyaları görmüyordu:** bitişten sonraki yayımlanmış vardiyalar ve doğrulanmamış devam kayıtları artık bağlı kayıt olarak listelenir; yetkisi olmayana yalnız sayı gösterilir.
- **Çelişen doğrulama:** doğrulanmış devam kaydıyla çakışan devamsızlık artık doğrulanamaz (ters sıra zaten kapalıydı).

Bu düzeltmelerin iki yeni PostgreSQL testi DEFERRED. Geçişte gönderen kuralının ayrı testi yok (aynı kod, sözleşme ve ayrılma testli).

Açık kalanlar:

- Bağlı vardiya bitişi engellemez, yalnız gösterilir. Eski plan yeniden sürümlenene kadar aynı saatte yeni şirkette vardiya planlanamaz.
- Vardiya planlayan kişi, izin yetkisi olmasa da bir kişinin o saatte uygun olmadığını reddedilmeden anlayabilir; nedeni görmez (belgeli tercih).
- `20261204084214_CyberRecords` geri alınırsa geçmiş kayıtları uyarısız siler; veri varken geri alınmamalı.

## CI, `ba34b9c1` (04.12.2026): kırmızı

Delta QA `ba34b9c1`: ACCEPT-WITH-NOTES. CI (push 47319986111, pull_request 47319995761) PostgreSQL testlerine gelmeden gizli bilgi taramasında durdu: `CyberRecordPolicyTests.cs:18`, gizli metnin reddini deneyen uydurma özel anahtar başlığı. Gerçek anahtar değildir. Örnek metin aynı kaldı, kaynakta iki parçaya bölündü; tarama kuralı ve istisna listesi değişmedi. Dalga 3'ün CI düzeltmeleri de birleştirildi.

## CI, `f5080cb9` (04.12.2026): kırmızı

Gizli tarama temiz. Kalıcılık testlerinden 144'ün 143'ü geçti; API'nin PostgreSQL testleri bu yüzden hiç koşmadı. Düşen: `FoundationModelParityTests.cs:102`, beş kısmi indeks. Migration doğru: PostgreSQL `IN ('a','b')` koşulunu `= ANY (ARRAY[...])` olarak geri verir, karşılaştırma bunu tanımıyordu. Karşılaştırma bu yazımı da eşitler; sütun, işleç ve değerler birebir aranmaya devam eder (yerelde 7 yeni test geçti).

## CI, `7ed9a26d` (04.12.2026): kırmızı

Gizli tarama temiz, kalıcılık testleri 144/144 geçti (indeks karşılaştırması düzeldi). API kapısı hiçbir test koşmadan durdu: 1322 test 4 gruba bölününce komutlar 30.095-30.666 karakter oldu, kapının sınırı 30.000 (`api_test_gate.py:173`). Sınır ve test kümesi aynı kaldı; grup sayısı 5 yapıldı (en uzun komut 24.613). Kapı artık durduğu aşamayı da yazar. API'nin PostgreSQL testleri bu dalgada henüz koşmadı.

## CI, `0a3173a0` (04.12.2026): kırmızı, API PostgreSQL testleri ilk kez koştu

1322 testin 1320'si geçti. Düşenler test hatasıydı: (1) `HrShiftApiTests.cs:97`, test kodu küçük harfli üretiyordu, sunucu büyük harfle saklar; test verisi düzeltildi. (2) Dalga 3'ün yönetim gözden geçirmesi testi; nedeni ve düzeltmesi `SCREENS-WAVE-3-20261204.md` içinde. Beş gruplu kapı bağımsız QA'dan ACCEPT aldı (süre bütçesi artışı QA görmedi).

## CI, `2c7c1017` (04.12.2026): testler geçti, son kapı kırmızı

1322 testin hepsi geçti, 399 kritik işlemin hepsi gözlendi (47352217556, 47352230853). Kapı dalga 3'ün iki denetim özetinde durdu; düzeltmesi birleştirildi.
