# PRODUCT-UX-07 — RAD-004 personel–gemi atama uygunluğu

Durum: **AUTHORED + yerel hedefli testler geçti**. PostgreSQL entegrasyon testleri DEFERRED (Docker yanıt vermedi). Bağımsız QA yapılmadı. Push yok (kimlik dalı CI kırmızı).
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-004 (L39–L42, görsel 2).
Commit'ler: 038d7520 (backend), 5eb1d6ae (web); alt-ajan ae14fee3, birleştirme dalda.

## Teslim edilenler
- **Domain `CrewSuitabilityPolicy`:** mevcut uygunluk değerlendirmesini altı ölçüte indirger: STCW yeterlilik, sağlık, gemi tipi, zorunlu eğitim (aşinalık dahil), dinlenme süresi, pozisyon yetkinliği.
  - Her ölçüt PASS / FAIL / MISSING / UNKNOWN değerini, gerekçe kodlarını ve kaynakları taşır.
  - Genel sonuç ELIGIBLE yalnız altı ölçütün hepsi PASS ise. Bir FAIL varsa NOT_ELIGIBLE, aksi halde REVIEW_REQUIRED.
- **API:** `GET /api/v1/vessels/{vessel}/crew/{assignment}/suitability` (`crew.eligibility.read`, denetimli okuma). Sorgu dizesi verilirse 400, kapsam dışında 404.
- **Sunucu kapısı:** CrewSave'de (manuel, içe aktarma, çevrimdışı tekrar) gemide durumu bildirilirken ya da gemideki atamanın pozisyonu değişip süresi uzarken sonuç ELIGIBLE değilse 409 `crew_assignment_not_eligible` döner.
  - Taslak ve planlı kayıt serbesttir (POL-DEFAULT-01).
  - Atamayı bitirmek ya da kısaltmak hiçbir zaman engellenmez.
  - Otomatik atama yoktur.
- **Değerlendirici:** gemi tipi kapsamlı gereksinimler artık geminin MD-02 tip koduyla eşleşir. Önceden her zaman inceleme gerekiyordu.
- **Web:** personel profilinde `CrewSuitabilityPanel` vardır. Altı satır gösterir; yalnız PASS yeşildir. Her satır ilgili kayıt sayfasına bağlanır. "Uygun" sonucunun atama kararının yerine geçmediği açıkça yazar. 17 dil ve TR/EN yardım güncellendi.

## Önemli sonuç (karar)
Onaylı bir dinlenme saati kural paketi henüz yok, bu yüzden REST_HOURS her zaman UNKNOWN çıkar. Gereksinim "Eksik/UNKNOWN atamayı engeller" dediği için **gemide durumu bildirimleri şu an 409 ile reddedilir**. Müşteri şu ayarları yapınca bildirimler açılır:
- onaylı dinlenme kuralı;
- pozisyon gereksinim matrisi;
- gemi tipi gereksinimleri ve gemide tanımlı tip.

Eşik uydurulmadı. Bu ayarlar için kiracı ayarı ekranı açık iş olarak kayıtlıdır.

## Doğrulama (birleşik dal, gerçek)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata |
| Domain (tam) | 2529/2529 |
| API `EndpointProfileRegistry`, `S1AuditedWriteArchitecture`, `WorkspaceMenuLabel`, `ApiSecurityAuditLiteralCode` | 8/8 |
| `has-pending-model-changes` | değişiklik yok |
| `test_endpoint_profiles.py`, `test_s1_audit_contract.py`, `test_i18n_untranslated.py` | OK / OK / OK |
| OpenAPI (940 yol) + `api.d.ts` yeniden üretimi | fark yok |
| `tsc --noEmit` | temiz |
| vitest Crew*/crew*/Roster/OwningInputs/request-problem/Regulatory*/qualification/VesselRetired/help/i18n | 38 dosya, 1471/1471 |
| PG: `CrewSuitabilityTests` ve kurulum ana makinesi değişen 5 entegrasyon testi | AUTHORED, **DEFERRED** |

## Açık kalanlar
- Dinlenme kuralı, pozisyon matrisi ve gemi tipi gereksinimi için müşteri ayar ekranı.
- RAD-004 için bağımsız QA.
- PG testlerinin CI'da koşması.

## Bağımsız QA (HEAD 866862f0)
Kiracı ve gemi izolasyonu, yetki, denetim kaydı ve atlatma yolları (içe aktarma, çevrimdışı tekrar, rotasyon) incelendi; sorun bulunmadı. UNKNOWN hiçbir zaman PASS'e dönmüyor. QA'nın koştuğu kontroller: Domain 13/13 ve 27/27, API derlemesi 0 hata, vitest 3/3.

Bulgular:
1. YÜKSEK — Dinlenme kuralı onaylı olmadığı için kapı hiç geçilemiyor; bütün gemide bildirimleri 409 alıyor. **Karar:** `CrewAssignmentPolicy.SuitabilityGate` ayarı eklenecek. Varsayılan `Enforced` (gereksinim gereği). `Advisory` modunda kayıt engellenmez ama denetim kaydı yazılır ve panel uyarı gösterir. Kural onaylanana kadar UAT `Advisory` modunda çalışacak.
2. YÜKSEK — `CrewProfileTests` ana makinesinde kurulum kapısı eksik; PG testi 409 alır.
3. ORTA — Katalogda olmayan gemi tipi kapsamı sessizce NOT_APPLICABLE oluyor. Bunun yerine REVIEW_REQUIRED olmalı.
4–7. DÜŞÜK — Panel editör açıkken kayıtlı veriyi gösteriyor; tetikleyici boşlukları (From null, aynı durumla kısaltma); ASSIGNMENT gerekçeleri sonuca yansımıyor; çözücü tam katı değil.

Bulguların düzeltmesi alt-ajana verildi.
