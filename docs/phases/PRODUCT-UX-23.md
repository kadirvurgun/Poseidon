# PRODUCT-UX-23: RAD-012 emisyon mevzuatı uygulanabilirlik görünümü (14.12.2026)

Durum: **AUTHORED + yerel hedefli doğrulama**. PG DEFERRED (Docker yok). Bağımsız QA yapılmadı. Push yok. ADAY: canonical sayıma girmez.

Kaynak: `docs/analysis/rad-012-emission-applicability-20261214.md`; `docs/requirements/po-rad-20261210.md` RAD-012 + "Doğrulanmamış bilgiler"; PO belgesi L192–L228 (belirleyici L227).

## Teslim (alt-ajan 504b1940 backend + 35ca0dd6 web, birleştirme bu dalda)
- Paralel motor yok: `EmissionApplicability.cs` FuelEU Maritime, EU ETS, EU MRV, IMO DCS, IMO CII'yi sıradan `ApplicabilityRule` olarak tanımlar, `ApplicabilityEngine.Preview` ile değerlendirir. Hepsi DRAFT / ExampleOnly / PENDING / mandatory:false; locator "UNVERIFIED candidate, primary text not attached".
- Sonuç: APPLIES / DOES_NOT_APPLY / UNKNOWN + CANDIDATE|IN_FORCE + inceleme gerekli, zorunlu kontrol, bilinmeyen/doğrulanmamış girdiler, gerekçe ağacı. IN_FORCE yalnız RAD-015 zinciriyle (aynı `RAD012-*` ruleId'li kiracı kuralı, güncel niteleme IN_FORCE ve yürürlükte); DRAFT asla zorunlu kontrol üretmez.
- Eksik GT/tip/sefer, çelişen GT (profil ↔ MD-01 kayıt), kontrollü sözlükte olmayan tip → UNKNOWN + inceleme; asla "uygulanmaz" değil.
- Gemi/römorkör ayrımı kural verisinde (AB rejimleri `scope.modes:["SHIP"]`; IMO DCS/CII tonaja göre).
- Yeni kontrollü girdi alanı `voyage.euPortCall` (adaptörü yok → her zaman Unknown; FuelEU/ETS/MRV büyük gemide UNKNOWN kalır).
- `GET /api/v1/emission-applicability` (filo, gemisiz, sayfa 25 gemi) ve `/vessels/{id}`; okuma `LifecycleApplicabilityEndpoints.Read`, kapsam `actor.Scope`, denetimli okuma `EmissionApplicabilityRead`. Yazma/migration yok.
- Web Uyum › Mevzuat altında grid-first sayfa, filtreler, dışa aktarma, tüm durumlar; aday/bilinmeyen rozetleri yeşil değil. 17 dil, TR/EN yardım.

## Doğrulama (birleşik dal, gerçek)
| Kontrol | Sonuç |
|---|---|
| Release build | 0/0 |
| Domain tam | 2811/2811 |
| API Integration dışı | 827/827 (birleştirmede menü etiketi frontend çiftine eşitlendi: "Emission applicability") |
| Persistence Integration dışı | 356/356 |
| OpenAPI | 966 yol, birleşik dosyayla aynı |
| endpoint profilleri, S1 denetim, i18n, kritik yazma script'leri | OK |
| tsc | 0 |
| vitest (menü, EmissionApplicability, DigitalAssets, EquipmentType, SetupChecklist, route, navigation, lens, chrome, i18n, help, App, code-label-backend) | 26 dosya 1771/1771 |
| PG `EmissionApplicabilityTests` (2) | AUTHORED, **DEFERRED** |

## Varsayımlar (alt-ajan) ve açık insan kararları
- Eşikler genel mevzuat bilgisinden doğrulanmamış aday: 5000 GT; FuelEU/ETS/MRV yük/yolcu tipi listesi; CII tip listesi; AB liman çağrısı; yürürlük FuelEU 2025-01-01, ETS 2024-01-01, MRV 2018-01-01, DCS 2019-01-01, CII 2023-01-01; birincil metinler Reg. (EU) 2023/1805 Art. 2, Dir. 2003/87/EC (2023/959), Reg. (EU) 2015/757 (2023/957), MARPOL Annex VI Reg. 27/28. Muafiyetler, 2027 ETS offshore genişlemesi, MRV 400–5000 GT genişlemesi modellenmedi. **Uzman birincil metinle doğrulamadan hiçbir rejim yürürlükte gösterilmez.**
- Sefer girdisinin kaynağı (seyir planı / liman çağrısı) PO kararı.
- Türkçe serbest gemi tipi metni UNKNOWN olur (kontrollü sözlük İngilizce kodlar).
- Kiracı kuralı eşlemesi `RuleJson` üzerinde LIKE ile ruleId; `RegulatoryQualificationPolicy` girdi sınırı 23 iken katalog 24 alan (açık).
- Filo okuması gemi başına bağlam çözümler (sayfa başına en fazla 25 sorgu); ilk 200 gemi, "kısaltıldı" uyarısı.
