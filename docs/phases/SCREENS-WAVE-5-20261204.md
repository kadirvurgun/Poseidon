# SCREENS-WAVE-5 — eksik analiz ekranları, beşinci dalga

**Durum:** LOCALLY_VALIDATED_QA_AND_CI_PENDING, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-5-20261204` (taban: dalga 4). "Açıldı" = rota, sunucu yetkisi, gerçek kayıt ve kılavuz var; alan bütünlüğü ve PO kabulü değil.

| Paket | İçerik | Rapor |
|---|---|---|
| Kalan ekranlar A | 14 ekran kimliği, bir yeni okuma ucu, yazma yok | `SCREENS-REMAINING-A.md` |
| Entegrasyon (63.02) | `connector-catalog`, `integration-mapping`, `integration-events`, genişletilmiş `integration-hub` | `SCREENS-INTEGRATION.md` |

Bağlayıcılar yalnız tanımdır: gerçek bağlantı, test, webhook ve gönderim yoktur; çalışma durumu her zaman NOT_CONFIGURED, sağlık UNKNOWN.

S1 yazma kapsamı 13 uç genişledi (kullanıcı onayı 04.12.2026): 397 yazma rotası, 386 kritik rota, 411 kritik işlem. Bir yeni migration (`20261204095700_IntegrationDefinitions`). Yeni yetkiler hiçbir rol paketinde yok.

Dalga 4 QA notlarından ikisi burada kapandı: devam kaydı doğrulamak artık gönderilmiş ayrılma veya geçiş planını geçersiz kılmaz; çakışma metni devamsızlığı ve devam kaydını birlikte anar. Açık kalan: bitişi girilmemiş devamsızlık, sonraki günün doğrulanmış devam kaydıyla çakışır; bitişiyle yeniden girilmelidir.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

| Kontrol | Sonuç |
|---|---|
| Release build, EF model farkı | 0 hata, 0 uyarı; fark yok |
| Domain / Persistence / API (Integration hariç) | 1959 / 228 / 620 geçti |
| Typecheck, lint, OpenAPI ve rota dışa aktarımı | temiz |
| Vitest, tam koşu | 3524 geçti, 10 hata. Dokuzu `offline-shell-build`: bu bilgisayarda Node 22 var, proje 26.13 ister; dalga 4 dalında da aynı, CI'da geçiyor. Onuncusu (`WorkOrderWorkspace`) yük altında zaman aşımı, tek başına geçti |
| Script testleri | 694 koşu, 15 atlandı, hata yok |
| PostgreSQL testleri, migration gerçek sunucuda, S1 kritik yazma gözlemi, tarayıcı, üretim derlemesi | DEFERRED, CI |

Rota envanteri: 196 ekranın 181'i rotalı, 15'i yok.

## Açık

Bağımsız QA, CI, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü.

## Bağımsız QA, `68f47a40`: REJECT (04.12.2026)

- Engel, dalga 4'ten gelir: `FoundationModelParityTests` PostgreSQL'in `IN` yazımını tanımıyordu. Düzeltme dalga 4'ten (`c5a3519e`) alındı. Dalga 5 ürün kodunda engel bulunmadı.
- Düşük, kapatıldı: bağlayıcı kodu ve kaynak alan adı da gizli bilgi biçimine karşı denetlenir; gizli bildirim testi doğru denetim tablosuna bakar.
- Düşük, açık: içerik özeti (`ContentHash`) düz okuyucuya da gider; adres ve gizli kayıt adı için yapılan bir tahmin kuramsal olarak doğrulanabilir.
- Yeni uç için yeniden QA ve PostgreSQL kanıtı (CI) bekleniyor.

## Yeniden QA, `8d94f198` (04.12.2026): ACCEPT-WITH-NOTES, yeşil CI şartıyla

Aynı denetimde dalga 3 `3521c26a` ve dalga 4 `7ed9a26d` de aynı şartla kabul edildi. Şart gerçektir: yönetim gözden geçirmesi testinin nedeni bilinmiyor ve üç dalgada da var. Sunucu okuyucuya düzenleyici seçeneklerini veriyorsa bu bir erişim hatasıdır ve üç dalgayı da durdurur.
Açık, düşük: rastgele büyük harfli bir anahtar kod alanından geçebilir; denetim güvence değil, emniyet ağıdır. Bağlayıcı kodu için API testi eklendi (PostgreSQL, CI).

## CI, `24aad5da` (04.12.2026): kırmızı

Arayüz, Windows ve kurulum işleri yeşil; gizli tarama 0 bulgu; kalıcılık testleri 144/144. API kapısı dalga 4'teki komut uzunluğu sınırında durdu, hiçbir API PostgreSQL testi koşmadı. Beş gruplu kapı dalga 4'ten (`0a3173a0`) alındı.

## CI, `ecfb1f37` (04.12.2026): kırmızı, süre sınırı

İki koşu da (push 47337134018, pull_request 47337146207) 3000 sn sınırında kesildi; testlerin %85-90'ı başlamıştı, tam süre yaklaşık 3500-3700 sn hesaplandı. Sınır dalga 3'te 4200 sn oldu.

Teşhis dalında (47348090040 ve 47350693064; yalnız yeni veya değişen testler, sentetik veri, birleştirilmez) entegrasyon testleri ilk kez gerçek PostgreSQL'de koştu:

- **Ürün hatası:** isteğe bağlı kurgusal entegrasyon verisi geçmiş satırına sürüm numarası yazmıyordu; veri açılsaydı yükleme `CK_IntegrationDefinitionRevision_State` ile dururdu. Düzeltildi.
- Test hatası: sorumlu olarak sunulan test hesabı insan olarak işaretli değildi, sunucu onu doğru reddetti. Düzeltmeden sonra entegrasyon testleri geçti.

Tam kapı koşusu bu commit'in CI'ındadır.

## CI, `e7688878` (04.12.2026): kırmızı

Süre yetti (2396 ve 3675 sn). 1332 testin 1331'i geçti; düşen `Welfare_screen_...` test hatasıydı (kurgusal kişi gemiyle aynı kimliği taşır). Düzeltmesi yalnız dalga 6'ya yazılmıştı, buraya taşındı. Dalga 3'ün denetim özeti düzeltmesi de birleştirildi.
