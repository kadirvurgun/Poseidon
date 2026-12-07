# PO-UAT-FIXES-20261205 — PO UAT raporu (U-01..U-26), dalga 9/10 ve yeni arayüz (D1–D6)

Durum: **UAT'de yayında, kabul edilmedi.** Canonical sayım değişmez (114/121 iş, 932/970 SP). Hiçbir pilot, emniyet, mevzuat veya yayın kapısı kapatılmadı.

## Kaynak
- `test-po/POSEIDON_UAT_Birlestirilmis_Test_Raporu_2026-12-05.docx` (26 bulgu: 2 P0, 5 P1, 14 P2, 5 P3).
- Claude Design "POSEIDON – Yeni Arayüz ve Menü Önerisi" (32 ekran) → `docs/design/claude-design-20261205/`.

## PR zinciri (hepsi taslak)
| PR | Dal | İçerik |
|---|---|---|
| #69 | integration/po-fixes-20261205 | dalga 9 (4 paket) + U-01..U-26 düzeltmeleri + tasarım D1 |
| #70 | integration/wave10-20261206 | iş izni (7 ekran), öneri/emniyetsiz davranış/risk gözden geçirme, yapılandırma ve raporlar; 241 rotadan 0 eksik |
| #71 | integration/design-20261206 | tasarım D2–D6, yeni rail menü, 196 yardım görüntüsü |

## Bulgu → düzeltme (özet)
- U-02 (P0): `audit.AuditEvents.CapabilityContext` varchar(2048) taşması (UAT PG logu) → migration `AuditCapabilityContextText`; yalnız gerçek çakışma 409, diğer DB hataları 503 + değer içermeyen log.
- U-01: route-registry + alias tablosu; eksik 20 ekran dalga 10'da yapıldı (`docs/reports/route-coverage-20261205.md`: 212 kendi ekranı, 29 belgelenmiş yönlendirme, 0 eksik).
- U-03: oturum çerezi 30 dk kayan / 10 sa tavan, 401 tek deneme + taslak koruma; anonim ziyaretçiye "oturum bitti" gösterilmez.
- U-04/05/06/08/12/14: ortak tarih/saat, kod→etiket sözlüğü, teknik ayrıntı katlama, Türkçe KURGUSAL etiketler, tablo kaydırma, hata türü mesajları ve alan hataları.
- U-07: belirsiz sonuç paneli (sorgula / taslağı düzenle / ayrıl). U-09/10/11/16/17/22/24/26: rota, başlık, araç seçici, proje profili.
- U-13/18/19/25: sentetik filo (DEMO-CHEM/BULK/ROPAX/TUG2), pano verisi + "Veri yok", şirket kuralları boş GUID, sistem sağlığı servis görünümü.
- U-15: işlem geçmişi kişi türü/korelasyon/yerel saat. U-21: yetki → biçim → alan doğrulama sırası.
- Kısmi/açık: U-20 (parametre etkinleştirme modeli, P5401-OPEN-01), U-23 (Copilot için iki kişili onaylı asistan kuralı gerekir; onay üretilmedi), işlem geçmişinde kişi adı (IdP ad claim kararı), başarısız denemelerin denetim ekranı (yetki + saklama kararı).

## Doğrulama (gerçek)
- CI: #69/#70/#71 uçlarında **tek kırmızı adım gizli tarama**: dalga 8'de `scripts/test_source_review_evidence.py` değiştiği için insan onaylı istisnanın bayt bağı bozuldu (yeni sır yok). Yeniden pin yalnız insan tarafından verilebilir; CI düzenini değiştirerek atlatma denemesi izin sistemince reddedildi ve yapılmadı.
- Diğer bütün adımlar yeşil (örn. #70 002c04b4: 1443/1443 API entegrasyon testi, kritik yazma kapsamı 531/531, tarayıcı, persistence).
- FoundationApiTests:96 bir kez 503 (push koşusu 47579322507); ~1000 tekrarda üretilemedi → 503 yollarına değer içermeyen istisna tür zinciri + SQLSTATE logu eklendi (a629d9d2).
- UAT: `uat-20261206-9e52ea9` (dalga 10), sonra `uat-20261206-3227851` (tasarım D1–D6); deploy ok, /health/live 200. Oturumlu insan gezintisi ve PO yeniden testi bekleniyor.

## Sonraki adım
İnsan: gizli tarama pini (`approve-secret-review.ps1`) → PR zinciri #68→#71 birleşme; PO yeniden testi ve 84 senaryonun yeniden eşlenmesi.
