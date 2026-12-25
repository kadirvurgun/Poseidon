# PRODUCT-UX-24: RAD-013/014 emisyon maliyet senaryosu (25.12.2026)

Durum: **Yazıldı, yerel hedefli doğrulama geçti.** Bağımsız QA yapılmadı. Bu bir ADAY iş: canonical sayıma girmez.

Kaynak: `docs/requirements/po-rad-20261210.md` RAD-013 (AI destekli FuelEU maliyet analizi) ve RAD-014 (emisyon maliyetinin sözleşme taraflarına dağılımı). PO belgesinde L206–L226, "Environmental Compliance Intelligence" tablosu: EU ETS tahmini maliyet, sözleşme analizi, senaryo analizi, AI önerileri.

## Teslim
- **Domain** `backend/Poseidon.Domain/EmissionScenarios.cs`. NP-05'in yıl hesabını (`EmissionCalculations.Year`) iki kez çalıştırır: bir kez raporlandığı gibi, bir kez senaryoyla.
  - ETS maliyeti = teslim edilecek izin × kullanıcının girdiği EUA fiyatı. Fiyat bir varsayımdır (`EUA_PRICE_ASSUMED`), piyasa verisi değildir. Fiyat girilmezse değer UNKNOWN olur ve nedeni `EUA_PRICE_NOT_GIVEN` olarak yazılır.
  - Toplam = ETS maliyeti + FuelEU cezası. NOT_APPLICABLE olan rejim 0 sayılır. İki rejim de uygulanmıyorsa toplam `NO_EU_REGIME_APPLIES` olur; römorkör bu durumdadır. Bir kalem UNKNOWN ise toplam da UNKNOWN olur.
  - Yakıt geçişi `FROM>TO:%` biçimindedir, en fazla 5 tane girilebilir ve aynı kaynak yakıt iki kez kullanılamaz. Geçiş aynı enerjiyle yapılır: kütle × LCV_kaynak / LCV_hedef. LCV'ler onaylı yakıt setinden okunur. Geçişler zincirlenmez. LCV eksikse senaryo UNKNOWN olur (`SCENARIO_FUEL_LCV_MISSING:<yakıt>`) ve raporlanan değerler değişmez.
  - Armatör/kiracı dağılımı ETS ve FuelEU için ayrı ayrı girilen kiracı yüzdesiyle yapılır. Pay girilmezse dağılım UNKNOWN olur (`CONTRACT_SHARE_NOT_GIVEN`).
  - İpuçları kurala bağlı kodlardır ve karar değildir: FuelEU fazlası biriktirilebilir, açıkta havuzlama veya borçlanma mümkün olabilir (md. 20–21), senaryo maliyeti düşürür veya artırır, CII derecesi değişir, sözleşme payı girilmedi. Varsayımlar listesi her zaman `FUEL_COST_NOT_INCLUDED` içerir.
  - Bir girdi PROVISIONAL ise (yıl henüz bitmedi ya da doğrulanmamış rapor var) sonuç da PROVISIONAL olur ve aynı nedenleri taşır.
- **API** `GET /api/v1/emissions/vessels/{id}/cost-scenario?year=&switches=&euaPrice=&chartererEts=&chartererFuelEu=` (`EmissionCostScenarioRead`, NATIVE-READ-1). Uç salt okunurdur ve hiçbir şey kaydetmez. Okuma izni, kiracı ve gemi kapsamı özet ucuyla aynıdır. Okuma denetim kaydına `EmissionReportRead` olarak yazılır. Geçersiz ya da bilinmeyen bir sorgu anahtarı 400 `invalid_query` döner. Sınırlar listesine üç madde eklendi: `NOT_A_SURRENDER_OR_POOLING_DECISION`, `NOT_A_CHARTER_PARTY_INTERPRETATION` ve `NO_MARKET_PRICE_FEED`. Özet ucu ile senaryo aynı yükleyiciyi (`LoadYear`) kullanacak şekilde yeniden düzenlendi; özet ucunun davranışı değişmedi.
- **Web** Enerji ve emisyon sayfasına "Maliyet senaryosu" görünümü eklendi. Form alanları: yıl, EUA fiyatı, iki kiracı payı ve yakıt geçişleri (ekle/kaldır). "Hesapla" ile sonuç alınır. Sonuçta şu tablolar ve listeler var:
  - Raporlanan / Senaryo / Fark tablosu
  - Armatör/kiracı tablosu
  - İpuçları (karar desteği notuyla birlikte), varsayımlar ve sınırlar

  Bilinmeyen değer hiçbir zaman 0 gösterilmez. Metinler 17 dilde var; 14 dili alt-ajan çevirdi.
- Sözleşmeler güncellendi: `contracts/openapi.v1.json` (1190 yol), `contracts/endpoint-profiles.v1.json` ve `frontend/src/generated/api.d.ts`.

## Doğrulama (gerçek, yerel)
| Kontrol | Sonuç |
|---|---|
| Domain `EmissionScenariosTests` | 20/20 |
| Domain tam | 3499/3499 |
| API Integration dışı | 966/966 |
| PG `The_cost_scenario_prices_...` (Docker çalışıyordu) | 1/1 |
| `Every_mapped_endpoint_has_exactly_one...` + NP-05 PG `A_fuel_report_is_verified...` | 2/2 |
| scripts `test_endpoint_profiles` / `test_pre_pilot_security_gate` / `test_regression_inventory` | 6/6, 16/16, 15/15 |
| tsc -b, eslint (değişen dosyalar) | temiz |
| vitest `EmissionsWorkspace.test.tsx` | 14/14 |
| vitest `src/i18n` | 86/86 |
| vitest tam | 425 dosya 6024/6024 |
| CI 51701681551 (e35d60e6) | 6/7 yeşil; Document import tests'te `test_i18n_untranslated` kırmızı (de `charterer` = EN). Düzeltildi, yerelde 6/6 |
| CI 51714131149 (cdfb11a4) | **7/7 yeşil** |

## Varsayımlar ve açık kararlar
- "AI önerileri" bu pakette deterministik ipucu kodları olarak karşılandı. LLM ile öneri, Copilot'un kaynak/yetki kurallarına (AI-INT-002/003/008) bağlanmalı. Bu sonraki iş olarak açık.
- Sözleşme payları kalıcı değil, kullanıcı her seferinde giriyor. Kalıcı bir çarter emisyon maddesi kaydı (taraf, dönem, pay, kaynak belge) için müşteri ayarı/ana veri gerekir; sonraki iş adayı.
- Yakıt fiyatları dahil değil. Yakıt geçişinin ticari maliyeti için bir fiyat girdisi sonradan eklenebilir.
- Biriktirme/havuzlama/ödünç alma hesaplanmaz, yalnızca ipucu olarak gösterilir. Kararı doğrulayıcı ve şirket verir.
