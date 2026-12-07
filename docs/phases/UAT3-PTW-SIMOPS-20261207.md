# UAT3-PTW-SIMOPS-20261207: çakışan izin (SIMOPS) kapısı, iş türü lookup'ı, izin listesi 404

Durum: AUTHORED, `feature/uat3-ptw-20261207` dalında yerel olarak doğrulandı. Kabul edilmiş bir kapı değildir. PostgreSQL entegrasyon testleri yazıldı, CI'da koşacak. Bağımsız QA açık.

Kaynak: PO canlı test raporu 07.12.2026. Bulgular:
- B-03 / UAT-PTW-07 / GAP-V6-PTW-01 (P0)
- B-04 / GAP-DATA-03 / AUD-06 (P0)
- B-14

## Kaynak bulucular

`py scripts/query_sources.py "SIMOPS" | "simultaneous operations" | "çakışan izin" | "conflicting permits"` ile arandı. "çakışan izin" ve "conflicting permits" sonuç vermedi. Okunan bulucular:

- **50.01 Rev3** (`50.01_POSEIDON_HSE_Risk_Bariyer_MOC_PTW_Tam_Analiz_TR_Rev3(1).docx`, sha256 `6eee8e31…`):
  - `paragraph:175-177` (13 Eşzamanlı işler SIMOPS): örtüşen kaynaklar sunucuda sorgulanır, çağıranın listesi kapsam sayılmaz. İnceleme bağımsız koordinatör tarafından yapılır. Yeni operasyon, süre veya mahal değişimi üyelik hash'ini değiştirir ve inceleme REVIEW_REQUIRED olur. Eski onay kopyalanmaz.
  - `paragraph:455` (N21): mahal ve ekipman SIMOPS ile izolasyon etki alanını belirler.
  - `paragraph:463` (N29): aynı mahal, ekipman veya etki alanı kesişiminde çelişki bilinmiyorsa uygun sayılmaz.
  - `paragraph:639` (SIM-01): incelemeden sonra örtüşen yeni operasyon membership mismatch'tir ve yeniden SIMOPS incelemesi gerekir.
  - `paragraph:167`: karar sırasında SIMOPS adımı bulunur. Eksik kaynak hiçbir zaman NOT_APPLICABLE sayılmaz.
  - `paragraph:509` (PF01): ilgili komşu işler değerlendirilir.
  - `paragraph:722` (HSE-G03): kapı açık kalır.
- **59.04 Rev2**, `paragraph:111`: simultaneous-operations kısıtı iş başlatmadan önce okunur.

## Teslim edilenler

### B-03 SIMOPS kapısı

Kapıya yeni `simops` satırı eklendi: `PermitToWorkPolicy.SimopsConflicts / SimopsHash / SimopsCheck / SimopsReviewFailure`.

**Aday izinler**
- Aynı gemideki, bitmemiş her izin adaydır. Bitmiş durumlar REJECTED, CLOSED ve CANCELLED'dır.
- Penceresi `[from,to)` aralığıyla örtüşen izinler listelenir. Her biri için izin no, iş türü, pencere, mahal, durum ve eşleşme gösterilir.
- Eşleşme türleri: `SAME_LOCATION`, `SAME_EQUIPMENT`, `SAME_ISOLATION_POINT`, `LOCATION_UNKNOWN`, `SAME_VESSEL_WINDOW`.
- Metinler büyük/küçük harf ve boşluk farkı yok sayılarak karşılaştırılır.
- **Karar:** mahal metni farklı olsa bile örtüşen izin listelenir ve insan incelemesi ister. Serbest metin ("Makine dairesi" ile "E/R") ayrımı kanıtlamaz. Sistem kombinasyonun güvenli olduğuna kendisi karar vermez.

**Satır durumu**
- Pencere veya mahal yoksa satır UNKNOWN olur: `simops_window_unknown` veya `simops_location_unknown`.
- Okuma sınırı (1000 aday) aşılırsa satır UNKNOWN olur: `simops_source_incomplete`.
- İncelenmemiş örtüşme UNKNOWN'dır: `simops_review_required`.
- İncelemeden sonra küme değişirse satır UNKNOWN olur: `simops_review_stale`.

**Etkisi**
- APPROVE, RESUME ve ACTIVATE kapıyı yeniden değerlendirir ve UNKNOWN satırda 422 `permit_prerequisites_open` ile reddeder.
- ACTIVE bir iznin etkin yetkisi REVIEW_REQUIRED olur (N35 ve 177).

**İnceleme komutu**
- Yeni komut `POST /api/v1/hse/permits/{id}/simops-reviews` (`PermitSimopsReview`). Gövdesi: `expectedVersion`, `simopsHash`, `reason`.
- Gereken yetki: `hse.ptw.approve`, insan aktör ve bağımsızlık. İzni yazan ya da ekipte olan kişi inceleyemez.
- Gerekçe zorunludur.
- Hash, kullanıcıya gösterilen kümeye bağlıdır. Farklıysa 409 `simops_changed` döner.
- Örtüşme yoksa 422 `simops_no_overlap`, kapsam bilinmiyorsa 422 `simops_scope_unknown` döner.
- Kayıt `WorkPermit.SimopsReview*` sütunlarına ve `SIMOPS_REVIEW` olayına yazılır. Gerekçe CHECK ile zorunludur.
- Kayıt denetimli SaveChanges yolundan geçer. Audit `SimopsReviewHash` RevisionReference olarak tutulur, gerekçe ValuesWithheld'dir.

**Hash kapsamı**
- Hash şunları kapsar: bu iznin pencere, mahal ve ekipmanı; diğer izinlerin id, pencere, mahal ve eşleşmeleri.
- Diğer iznin durum değişikliği (ISSUED'dan ACTIVE'e geçiş gibi) hash'i değiştirmez.

**UI**
- `ptw-approval`: çakışan izinler tablosu (izin no bağlantılı), kapı satırı, inceleme gerekçesi ve "SIMOPS incelemesini kaydet" düğmesi. Düğme yalnız sunucu `canReview` verdiğinde gösterilir.
- Diğer kayıt ekranları: başlıkta uyarı ve "Çakışmaları incele" bağlantısı.
- `ptw-center`: satır rozeti ve yan panel uyarısı. Bunlar `simopsConflicts` ve `simopsState` alanlarından gelir.

### B-04 iş türü

`PUT .../draft` ve `POST` kodları onaylı `PTW_WORK_TYPES` listesine karşı denetlenir.

- Kod listede değilse veya onaylı liste yoksa yanıt 422 `work_type_not_in_lookup` olur ve `missing: ["work_type"]` döner. Boş string null sayılır.
- Liste yokken kapının `work_type` satırı UNKNOWN `work_type_rule_missing` olur.
- Mevcut geçersiz kodlu taslaklarda `missing` alanına `work_type_invalid` eklenir. SUBMIT önerilmez ve 422 `required_fields_missing` ile reddedilir. Kapının application satırı MISSING olur.
- UI alanın altında çeviriyle "Onaylı şirket listesinden bir iş türü seçin" yazar.

### B-14 liste kapsamı

`GET hse/permits?vesselId=` kapsam dışı ya da bilinmeyen gemi için 404 `resource_not_found` döner. Bu, diğer izin uçlarıyla aynı yanıttır ve gövde iki durumda da aynıdır.

### Diğer değişiklikler

- EF migration `20261207123331_PermitSimopsReview`: 3 sütun ve iki CHECK kısıtının yenilenmesi.
- Sözleşmeler güncellendi:
  - S1 scope: 548 / 533 / 558
  - endpoint-profiles
  - audit vocabulary
  - `RiskOperations`
  - `SecurityEventCodes`
  - OpenAPI
  - `api.d.ts`
- 17 katalogda TR/EN metin var. Diğer 15 katalog EN kopyasını kullanır.
- `SecurityEventCodes` listesine ayrıca önceden kayıtsız olan `defect_closed` eklendi. Bu tabandaki RefusalCodeTests kırmızısını kapatır.
- Seed: yeni varlık yok. Sentetik taslağa inceleme yazılmaz; imzalı karar seed'lenmez.

## Doğrulama (yerel)

- `dotnet build Poseidon.slnx -c Release`: 0 uyarı, 0 hata.
- Domain testleri: 2283/2283 geçti. Bunların 20'si `PermitToWorkPolicyTests`, 6'sı yeni.
- API testleri (Integration ve Performance hariç): 710/710 geçti.
- Persistence testleri (Integration ve Performance hariç): 289/289 geçti.
- `py -m unittest scripts.test_s1_audit_contract` ve `test_endpoint_profiles`: OK.
- Frontend:
  - `npx tsc --noEmit -p .`: OK
  - `npm run lint`: 0
  - vitest `PermitToWorkWorkspace` + i18n + route-registry + Towage: 401/401
- PostgreSQL entegrasyon testleri DEFERRED, CI'da koşacak (Docker başka oturumda):
  - `PermitSimopsApiTests` (2 test)
  - `PermitToWorkApiTests` (B-04 ve B-14 adımları güncellendi)

## Açık kararlar

- "Aynı alan" şu an serbest metin mahal, ekipman ve izolasyon noktası eşitliğidir. Yapısal mahal ve ekipman referansları (N21 `location_id` / `equipment_ids[]`) yoktur. Bu yüzden her zaman-örtüşmesi inceleme ister. Yapısal referans gelirse eşleşme sınıflandırması daraltılabilir, ama otomatik "güvenli" kararı yine verilmez.
- İncelemeyi şu an `hse.ptw.approve` yetkisi yapar. Ayrı bir `hse.simops.review.approve` rolü ve SimopsReview kaydı (50.01 p831-838) sonraki iştir.
- Penceresi olmayan taslaklar aday sayılmaz. Pencere girildiğinde diğer izinlerin hash'i değişir ve onların incelemesi stale olur.
