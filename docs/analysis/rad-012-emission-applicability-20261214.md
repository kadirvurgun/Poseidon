# RAD-012 — emisyon mevzuatı uygulanabilirlik motoru: paket planı (14.12.2026)

Kaynak: `docs/requirements/po-rad-20261210.md` RAD-012 (P1, Dalga B, RAD-015 sonrası); PO belgesi `docs/requirements/sources/po-20261210-rakip-urun-firsatlari.txt` L192–L228. Belirleyici cümle (L227): "Her gemiye bütün emisyon düzenlemeleri otomatik uygulanmamalı; gemi tipi, tonaj, operasyon bölgesi, sefer ve ilgili muafiyetler üzerinden mevzuat uygulanabilirlik motoru oluşturulmalı." Gemi/römorkör ayrımı korunur.

Durum: ADAY. Canonical 121 iş / 970 SP sayımına girmez.

## Mevcut temel
- `backend/Poseidon.Domain/ApplicabilityEngine.cs` (LA-01..06): kural kaynağı, yaşam döngüsü (`DRAFT … IN_FORCE … SUPERSEDED`), üç değerli doğruluk (Unknown/False/True), `UnknownPolicy`, `RequiresHumanReview`, `ExampleOnly`, `SourceVerificationStatus`. Girdi kataloğunda `vessel.gt`, `vessel.type`, `vessel.flag`, `vessel.tradingArea`, `vessel.operatingArea`, `operation.profile` var.
- RAD-015 (PRODUCT-UX-06): yalnız `IN_FORCE` kural zorunlu kontrol üretir; geçiş ikinci kişi + PRIMARY kaynak kanıtı ister.
- MD-01 (PRODUCT-UX-08): GT/NT/DWT, gemi tipi, bayrak kaydı.

## Kapsam (önerilen paket PRODUCT-UX-2x)
1. **Emisyon rejimi kataloğu** (FuelEU Maritime, EU ETS, EU MRV, IMO DCS, IMO CII): her rejim motorun kural biçiminde **DRAFT, ExampleOnly, SourceVerificationStatus=PENDING** örnek kural olarak; eşikler (ör. 5000 GT) kaynak locator'ıyla birlikte "doğrulanmamış aday" olarak tutulur. Birincil IMO/AB metni bağlanmadan `IN_FORCE` yapılamaz (RAD-015 zinciri).
2. **Gemi başı emisyon uygulanabilirlik görünümü**: her rejim için Uygulanır / Uygulanmaz / Bilinmiyor + gerekçe ağacı. Eksik GT, tip veya sefer bölgesi → Bilinmiyor → REVIEW_REQUIRED; asla "Uygulanmaz" veya yeşil "hazır" değil (POL-DEFAULT-01).
3. **Sefer girdisi**: FuelEU/ETS AB limanı seferine bağlı; girdi kataloğunda sefer alanı yok. Yeni alan (`voyage.euPortCall` vb.) ekleme kontrollü girdi kataloğu değişikliğidir (09.02); eklenene kadar sonuç Bilinmiyor kalır.
4. Yalnız `IN_FORCE` kural zorunlu kontrol/aksiyon üretir; DRAFT kural "aday/bilgi" olarak görünür.
5. Filo listesi (gemisiz grid): gemi × rejim matrisi, filtre (rejim, sonuç), römorkörler ayrı tür filtresi.

## Kapsam dışı (ayrı RAD'lar)
FuelEU/ETS maliyet hesabı ve AI önerileri (RAD-013), sözleşme dağılımı (RAD-014), hesaplanmış emisyon (ledger `NO_COMPUTED_EMISSIONS` ilkesi korunur).

## İnsan/PO kararları (açık)
- Eşiklerin ve muafiyetlerin birincil metinle doğrulanması (uzman); bu yapılmadan hiçbir rejim yürürlükte gösterilmez.
- Sefer bölgesi kaynağı (seyir planı mı, liman çağrısı kaydı mı).
